using System;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    public sealed class DemolitionWeapon : Weapon
    {
        [SerializeField] private int capacity;
        internal void SetCapacity(int count) { capacity=count; ammo=count; }
        public override int GetAmmoLoaded()=>ammo;
        public override int GetAmmoTotal()=>ammo;
        public override int GetFullAmmo()=>capacity;
        public override float GetMass()=>ammo*info.massPerRound;
        public override void Rearm(int quantity,WeaponStation station)
        {
            ammo=Mathf.Clamp(ammo+quantity,0,capacity);
            station.AccountAmmo();station.Updated();SquadNet.Dirty=true;
        }

        // The inventory is visible in native stations. Planting is an explicit
        // squad order, so native turret AI has no trigger for this equipment.
        public override void Fire(Unit owner,Unit target,Vector3 velocity,WeaponStation station,GlobalPosition aimpoint){}

        internal bool Plant(Squad squad,Building target,Vector3 point)
        {
            if(!squad.Server||ammo<=0||InfantryProjectiles.Charge==null||!BuildingDamage.CanDamage(this,target))return false;
            var planted=Spawner.i.SpawnMissile(InfantryProjectiles.Charge,point,Quaternion.identity,Vector3.zero,target,squad.Vehicle);
            if(planted==null)return false;
            var fuse=planted.GetComponent<DemolitionFuse>();fuse.StartFuse();
            float seconds=Mathf.Max(DemolitionFuse.Delay,Demolition.WithdrawalDistance/Mathf.Max(1f,Plugin.MoveSpeed.Value)*1.5f+8f);
            fuse.Extend(seconds);
            InfantryDiagnostics.Event("charge_fuse",squad,"native Auger power; fuse_s="+seconds.ToString("F0")+" withdrawal_m="+Demolition.WithdrawalDistance.ToString("F0"));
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
        private float expires;
        private bool armed;

        public override void Initialize(Unit target,GlobalPosition point)=>StartFuse();
        public override void Seek(){}

        internal void StartFuse()
        {
            if(armed)return;
            round=GetComponent<Missile>();
            if(round.rb==null)return;
            // The spawn position is synchronized. Native missile initialization
            // may first place a late joiner's copy relative to the moving owner.
            anchor=F.Get<GlobalPosition>(round,"startPosition");
            round.rb.velocity=Vector3.zero;
            round.rb.useGravity=false;
            round.rb.constraints=RigidbodyConstraints.FreezeAll;
            if(round.IsServer)round.Arm();
            expires=Time.time+Delay;
            armed=true;
        }

        internal void Extend(float seconds){expires=Mathf.Max(expires,Time.time+seconds);}

        private void FixedUpdate()
        {
            if(!armed||round==null||round.disabled)return;
            var point=anchor.ToLocalPosition();
            if((round.rb.position-point).sqrMagnitude>.01f)round.rb.position=point;
            if(!round.IsServer||Time.time<expires)return;
            armed=false;
            detonate.Invoke(round,new object[]{point,true,false});
        }
    }

    [HarmonyPatch(typeof(Missile),"ServerFixedUpdate")]
    internal static class PlantedChargePhysics
    {
        private static bool Prefix(Missile __instance)=>__instance.definition!=InfantryProjectiles.Charge;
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
            var fallback=support+away*WithdrawalDistance;
            // Withdrawal is best effort, not a precondition for planting on
            // hillsides. Retain the last supported staging point as fallback.
            if(!WalkSurface.GroundNear(fallback,squad.Vehicle,null,Plugin.GroundHeight.Value,8f,12f,out var safeRetreat)||!WalkSurface.Free(safeRetreat,squad.Vehicle,null))safeRetreat=support;

            NavigationPolicy.Hold(squad);
            if(!GroundMovement.SetDestination(squad,support.ToGlobalPosition(),true))
                return "The squad could not start its demolition approach.";
            squad.ChargeOrder=new Demolition(building,member){retreat=safeRetreat.ToGlobalPosition()};
            CombatIdleBudget.WakeNow(squad);
            return "Demolition ordered at "+target.unitName+". Auger-power charge: longer fuse and "+WithdrawalDistance.ToString("F0")+"m best-effort withdrawal after planting.";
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
            if(!weapon.Plant(squad,task.target,chargePoint)){NavigationPolicy.Hold(squad);return;}
            squad.ChargeOrder=null;
            GroundMovement.SetDestination(squad,task.retreat,true);
            InfantryDiagnostics.Event("demolition_planted",squad,"planted one native charge; withdrawal ordered");
        }
    }
}
