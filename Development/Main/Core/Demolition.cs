using System;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    public sealed class DemolitionWeapon : Weapon
    {
        [SerializeField] private int capacity;
        internal bool Special=>info!=null&&info.shortName=="GL-PACK";
        internal MissileDefinition Projectile=>Special?InfantryProjectiles.GreenPack:InfantryProjectiles.Charge;
        internal float Withdrawal=>Special?Demolition.WithdrawalDistance*1.65f:Demolition.WithdrawalDistance;
        internal void SetCapacity(int count) { capacity=count; ammo=count; }
        public override int GetAmmoLoaded()=>ammo;
        public override int GetAmmoTotal()=>ammo;
        public override int GetFullAmmo()=>capacity;
        public override float GetMass()=>ammo*info.massPerRound;
        public override void Rearm(int quantity,WeaponStation station)
        {
            if(Special)return;
            ammo=Mathf.Clamp(ammo+quantity,0,capacity);
            station.AccountAmmo();station.Updated();SquadNet.Dirty=true;
        }

        // The inventory is visible in native stations. Planting is an explicit
        // squad order, so native turret AI has no trigger for this equipment.
        public override void Fire(Unit owner,Unit target,Vector3 velocity,WeaponStation station,GlobalPosition aimpoint){}

        internal bool Plant(Squad squad,Building target,Vector3 point,Vector3 surfaceNormal=default)
        {
            if(Special&&!Crockett.Allowed)return false;
            if(!squad.Server||ammo<=0||Projectile==null||!BuildingDamage.CanDamage(this,target))return false;
            var planted=Spawner.i.SpawnMissile(Projectile,point,Quaternion.identity,Vector3.zero,target,squad.Vehicle);
            if(planted==null)return false;
            var fuse=planted.GetComponent<DemolitionFuse>();fuse.StartFuse();
            fuse.SetSurfaceNormal(surfaceNormal);
            float seconds=Mathf.Max(DemolitionFuse.Delay,Withdrawal/Mathf.Max(1f,Plugin.MoveSpeed.Value)*1.5f+8f);
            fuse.Extend(seconds);
            InfantryDiagnostics.Event("charge_fuse",squad,(Special?"Green Light; fuse_s=":"native Auger power; fuse_s=")+seconds.ToString("F0")+" withdrawal_m="+Withdrawal.ToString("F0"));
            ammo--;
            var station=F.Get<WeaponStation>(this,"weaponStation");
            station?.AccountAmmo();station?.Updated();SquadNet.Dirty=true;
            return true;
        }
    }

    public sealed class DemolitionFuse : MissileSeeker
    {
        internal const float Delay=14f;
        private static readonly System.Reflection.MethodInfo detonate=AccessTools.Method(typeof(Missile),"Detonate");
        private Missile round;
        private GlobalPosition anchor;
        private Vector3 wallNormal=Vector3.up;
        private float expires;
        private bool armed;

        public override void Initialize(Unit target,GlobalPosition point)=>StartFuse();
        public override void Seek(){}

        internal void StartFuse()=>StartFuse(transform.position.ToGlobalPosition());

        internal void StartFuse(GlobalPosition spawn)
        {
            if(armed)return;
            round=GetComponent<Missile>();
            if(round==null||round.rb==null)return;
            // 0.35 no longer has Missile.startPosition. LocalStart's aim point
            // is far ahead of the owner, so use the actual spawn pose instead.
            anchor=spawn;
            if(!round.rb.isKinematic)round.rb.linearVelocity=Vector3.zero;
            round.rb.useGravity=false;
            round.rb.constraints=RigidbodyConstraints.FreezeAll;
            PinToWall();
            if(round.IsServer)round.Arm();
            expires=Time.time+Delay;
            armed=true;
            if(round.IsServer)AfterNativeLaunch().Forget();
        }

        // StartMissile queues a second owner-relative launch correction on
        // the next fixed step. The squad can already be withdrawing there.
        // Queue after that correction and replace both the immediate pose
        // and the pending MovePosition before physics commits it.
        private async UniTask AfterNativeLaunch()
        {
            await UniTask.Yield(PlayerLoopTiming.FixedUpdate);
            if(this!=null&&armed&&round!=null&&!round.disabled&&round.rb!=null)PinToWall();
        }

        private void PinToWall()
        {
            var point=anchor.ToLocalPosition();
            round.transform.position=point;
            round.rb.position=point;
            round.rb.MovePosition(point);
        }

        internal void Extend(float seconds){expires=Mathf.Max(expires,Time.time+seconds);}
        internal void SetSurfaceNormal(Vector3 normal)
        {
            if(normal.sqrMagnitude>.0001f)wallNormal=normal.normalized;
        }

        private void FixedUpdate()
        {
            if(!armed||round==null||round.disabled||round.rb==null)return;
            var point=anchor.ToLocalPosition();
            if((round.rb.position-point).sqrMagnitude>.0001f)PinToWall();
            if(!round.IsServer||Time.time<expires)return;
            armed=false;
            // Detonate takes a contact normal. The game reads the blast
            // position from the missile itself, relative to the structure.
            detonate.Invoke(round,new object[]{wallNormal,true,false});
        }
    }

    // Non-authoritative clients don't run Missile.LocalStart. The game also
    // moves a new missile next to its owner in StartMissile. Preserve the
    // replicated wall position before that happens, including on late join.
    [HarmonyPatch(typeof(Missile),"StartMissile")]
    internal static class PlantedChargeSpawn
    {
        private static void Prefix(Missile __instance,out GlobalPosition? __state)
        {
            __state=__instance.definition!=null&&(__instance.definition==InfantryProjectiles.Charge||__instance.definition==InfantryProjectiles.GreenPack)&&!__instance.IsServer
                ?__instance.transform.position.ToGlobalPosition():(GlobalPosition?)null;
        }
        private static void Postfix(Missile __instance,GlobalPosition? __state)
        {
            if(__state.HasValue&&__instance.TryGetComponent<DemolitionFuse>(out var fuse))fuse.StartFuse(__state.Value);
        }
    }

    [HarmonyPatch(typeof(Missile),"ServerFixedUpdate")]
    internal static class PlantedChargePhysics
    {
        private static bool Prefix(Missile __instance)=>__instance.definition!=InfantryProjectiles.Charge&&__instance.definition!=InfantryProjectiles.GreenPack;
    }

    internal sealed class Demolition
    {
        private readonly Building target;
        private readonly Member planter;
        private GlobalPosition foot,retreat;
        private float plantSince=-1;
        private bool approachingWall;
        private Demolition(Building target,Member planter)
        {this.target=target;this.planter=planter;}

        private static Member Planter(Squad squad)
        {
            if(squad.Members==null)return null;
            foreach(var m in squad.Members)
                if(m.Part.hitPoints>0&&!m.Model.Dead&&m.Secondary is DemolitionWeapon charge&&charge.ammo>0)return m;
            return null;
        }
        internal static bool Capable(Squad squad)=>squad.Mode==SquadMode.Ground&&Planter(squad)!=null;
        internal static bool Planting(Squad squad,Member member)=>squad.ChargeOrder!=null&&
            squad.ChargeOrder.planter==member&&squad.ChargeOrder.plantSince>=0;

        internal static bool Wall(Building building,Vector3 from,out Vector3 point,out Vector3 normal)
        {
            point=building.transform.position;normal=Vector3.zero;float best=float.PositiveInfinity;
            foreach(var collider in building.GetComponentsInChildren<Collider>())
            {
                if(!collider.enabled||collider.isTrigger||WalkSurface.Owner(collider)!=building)continue;
                var aim=collider.bounds.ClosestPoint(from);var direction=aim-from;
                if(direction.sqrMagnitude<.0001f)direction=collider.bounds.center-from;
                if(direction.sqrMagnitude<.0001f)continue;
                if(!collider.Raycast(new Ray(from,direction.normalized),out var hit,direction.magnitude+collider.bounds.size.magnitude+1f))continue;
                // Plant on a wall, not the top of a slab under the target.
                if(Mathf.Abs(hit.normal.y)>.75f)continue;
                float distance=(hit.point-from).sqrMagnitude;
                if(distance<best){best=distance;point=hit.point;normal=hit.normal;}
            }
            return best<float.PositiveInfinity;
        }
        private static Vector3 Contact(Building building,Vector3 from)
        {Vector3 point,normal;Wall(building,from,out point,out normal);return point;}

        internal static float WithdrawalDistance=>Mathf.Max(22f,12f*Mathf.Pow(InfantryProjectiles.Charge.unitPrefab.GetComponent<Missile>().GetYield(),1f/3f));

        private static Vector3 Away(Vector3 from,Vector3 contact,Vector3 fallback)
        {
            var flat=from-contact;flat.y=0;
            return flat.sqrMagnitude>.01f?flat.normalized:fallback;
        }

        internal static string Designate(Squad squad,Unit target)
        {
            var member=Planter(squad);
            if(squad.Mode!=SquadMode.Ground||member==null)
                return "Select a deployed squad with a living demolition specialist and charges.";
            if(member.Secondary is DemolitionWeapon special&&special.Special&&!Crockett.Allowed)return Crockett.Locked;
            if(!(target is Building building)||!NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value,target))
                return "Choose a reported hostile building.";

            var from=squad.transform.position;
            var wall=Contact(building,from+Vector3.up*.8f);
            var away=Away(from,wall,-squad.transform.forward);
            var approach=wall+away*5f;
            approach.y=from.y;
            if(!WalkSurface.GroundNear(approach,squad.Vehicle,null,Plugin.GroundHeight.Value,3f,5f,out var support)||
                !WalkSurface.Free(support,squad.Vehicle,null))
                return "No walkable staging point near the building.";
            var pack=(DemolitionWeapon)member.Secondary;
            var fallback=support+away*pack.Withdrawal;
            // Withdrawal is best effort, not a precondition for planting on
            // hillsides. Retain the last supported staging point as fallback.
            if(!WalkSurface.GroundNear(fallback,squad.Vehicle,null,Plugin.GroundHeight.Value,8f,12f,out var safeRetreat)||!WalkSurface.Free(safeRetreat,squad.Vehicle,null))safeRetreat=support;

            NavigationPolicy.Hold(squad);
            if(!GroundMovement.SetDestination(squad,support.ToGlobalPosition(),true))
                return "The squad could not start its demolition approach.";
            squad.ChargeOrder=new Demolition(building,member){retreat=safeRetreat.ToGlobalPosition()};
            CombatIdleBudget.WakeNow(squad);
            return "Demolition ordered at "+target.unitName+(pack.Special?". Green Light SADM, ":". Auger-power charge: longer fuse and ")+pack.Withdrawal.ToString("F0")+"m best-effort withdrawal after planting.";
        }

        internal static bool PlanterGoal(Squad squad,Member member,out Vector3 position)
        {
            var task=squad.ChargeOrder;
            if(task!=null&&task.approachingWall&&task.planter==member)
            {position=task.foot.ToLocalPosition();return true;}
            position=Vector3.zero;return false;
        }

        internal static void Tick(Squad squad)
        {
            var task=squad.ChargeOrder;
            if(task==null)return;
            var weapon=task.planter.Secondary as DemolitionWeapon;
            if(weapon==null||weapon.ammo<=0||task.planter.Model.Dead||
                task.planter.Part.hitPoints<=0||!NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value,task.target))
            {
                NavigationPolicy.Hold(squad);
                InfantryDiagnostics.Event("demolition_cancelled",squad,"contact, specialist or approach no longer valid");
                return;
            }
            if(squad.HasDestination||squad.BlockedRetryAt>0)return;
            if(!task.approachingWall)
            {
                var staging=squad.transform.position;
                var wall=Contact(task.target,staging+Vector3.up*.8f);
                var away=Away(staging,wall,-squad.transform.forward);
                var guess=wall+away*1.2f;guess.y=staging.y;
                if(!WalkSurface.GroundNear(guess,squad.Vehicle,null,0,2f,3f,out var foot)||
                    !WalkSurface.Free(foot,squad.Vehicle,null)){NavigationPolicy.Hold(squad);return;}
                task.foot=foot.ToGlobalPosition();
                task.approachingWall=true;
                MemberNavigation.Wake(squad);
            }
            var at=task.planter.Part.transform.position;
            if((at-task.foot.ToLocalPosition()).sqrMagnitude>.55f*.55f)return;
            if(task.plantSince<0){task.plantSince=Time.time;CombatSafety.ReleaseTrigger(task.planter.Weapon);return;}
            if(Time.time-task.plantSince<2f)return;
            var hand=at+Vector3.up*.65f;
            Vector3 contact,normal;if(!Wall(task.target,hand,out contact,out normal)){NavigationPolicy.Hold(squad);return;}
            if((hand-contact).sqrMagnitude>3f*3f||!ShotPath.Segment(hand,contact,squad.Vehicle,task.target))
            {NavigationPolicy.Hold(squad);return;}
            var chargePoint=contact-normal*.03f;
            // Consume the order before spawning. Even if a native callback
            // fails after the spawn, the following tick must not plant again.
            squad.ChargeOrder=null;
            if(!weapon.Plant(squad,task.target,chargePoint,normal)){NavigationPolicy.Hold(squad);return;}
            GroundMovement.SetDestination(squad,task.retreat,true);
            InfantryDiagnostics.Event("demolition_planted",squad,"planted one native charge; withdrawal ordered");
        }
    }
}
