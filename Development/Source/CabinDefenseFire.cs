using System;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Only the specific mounted cargo owns this debit. No weapon, ammo or
    // transform on the shared unit prefab may ever be changed.
    internal sealed class CabinExpenditure:MonoBehaviour
    {
        internal int[] spent;
        internal float[] next;
        internal void Init(int n){spent=new int[2*n];next=new float[n];}
        internal void Commit(Squad squad)
        {
            if(spent==null)return;
            for(int i=0;i<squad.Members.Length&&i<next.Length;i++)
            {
                var m=squad.Members[i];
                if(spent[i*2]>0&&m.Weapon is Gun g)
                    CabinDefense.SetRounds(g,Mathf.Max(0,SquadSupply.GunAmmo(g)-spent[i*2]));
                if(spent[i*2+1]>0&&m.Secondary is Gun rocket&&InfantryProjectiles.IsRocket(rocket.info))
                    ShortAT.Restore(rocket,Mathf.Max(0,ShortAT.Remaining(rocket)-spent[i*2+1]));
            }
            spent=null;next=null;
            foreach(var station in squad.Vehicle.weaponStations)if(station!=null){station.AssessAmmo();station.AccountAmmo();}
            SquadNet.Dirty=true;
        }
    }
    internal sealed partial class CabinDefense
    {
        internal static void Handoff(Aircraft a,MountedUnit mount,Squad squad)
        {
            if(a.IsServer&&mount&&mount.TryGetComponent<CabinExpenditure>(out var ledger))ledger.Commit(squad);
            var watch=For(a);
            if(watch!=null)
            {
                if(watch.Rise>=.99f)watch.transitionUntil=Time.time+.75f;
                watch.Stop();
            }
        }
        internal static void SetRounds(Gun gun,int remaining)
        {
            int size=Mathf.Max(1,F.Get<int>(gun,"magazineCapacity"));
            int reserve=Mathf.Max(0,remaining-1)/size;
            F.Set(gun,"magazines",reserve);F.Set(gun,"bulletsLoaded",remaining-reserve*size);
            F.Set(gun,"timeUntilReload",0f);gun.ammo=remaining;
        }
        internal static Gun Personal(Member m,bool rocket)
        {
            var g=(rocket?m.Secondary:m.Weapon) as Gun;
            if(!g||g.info==null||g.info.muzzleVelocity<=0)return null;
            var round=F.Get<MissileDefinition>(g,"guidedProjectile");
            if(rocket)return InfantryProjectiles.IsRocket(g.info)&&round&&
                (round==InfantryProjectiles.Rocket||round==InfantryProjectiles.LightRocket)?g:null;
            return !round&&g.info.shortName!="40mm"&&!InfantryProjectiles.IsRocket(g.info)?g:null;
        }
        private static int Rounds(Passenger actor,bool rocket)
        {
            var gun=Personal(actor.Soldier,rocket);
            if(!gun)return 0;
            if(!actor.Mount)return SquadSupply.GunAmmo(gun);
            int total=gun.GetFullAmmo();
            if(ParachuteKit.Equipped(actor.Mount)&&!ParachutePlan.Capable(actor.Team.Spec))
            {
                int size=Mathf.Max(1,F.Get<int>(gun,"magazineCapacity"));
                total/=2;
                int minimum=Mathf.Max(1,size/2);
                size=Mathf.Min(total,size);
                while(size>minimum&&total%size!=0)size--;
                if(size>0)total-=total%size;
            }
            var ledger=actor.Mount.GetComponent<CabinExpenditure>();
            return total-(ledger?.spent?[actor.Index*2+(rocket?1:0)]??0);
        }
        private void Spend(Post post,Gun gun,bool rocket)
        {
            var actor=post.Person;
            int remaining=Rounds(actor,rocket)-1;
            if(actor.Mount)
            {
                var ledger=actor.Mount.GetComponent<CabinExpenditure>();
                if(!ledger)ledger=actor.Mount.gameObject.AddComponent<CabinExpenditure>();
                if(ledger.spent==null)ledger.Init(actor.Team.Members.Length);
                ledger.spent[actor.Index*2+(rocket?1:0)]++;
                ledger.next[actor.Index]=post.NextShot;
            }
            else
            {
                if(rocket)ShortAT.Restore(gun,remaining);
                else SetRounds(gun,remaining);
                var station=F.Get<WeaponStation>(gun,"weaponStation");
                if(station!=null){station.AssessAmmo();station.AccountAmmo();}
                actor.Team.PushWeaponState=true;SquadNet.Dirty=true;
            }
        }
        private Transform emitter;
        private BulletSim Simulator(Gun gun)
        {
            // Mounted cargo references an inactive template. Gun.Awake has never
            // populated its impact table. Supply the game's original four surface
            // effects on an inert source scoped to this BulletSim, never on a rail.
            Gun source=gun;
            GameObject holder=null;
            if(gun.ImpactEffectsPrefabs==null||gun.ImpactEffectsPrefabs.Length<5)
            {
                holder=new GameObject("Cabin projectile profile");
                holder.SetActive(false);
                source=holder.AddComponent<Gun>();
                source.info=gun.info;
                source.attachedUnit=a;
                F.Set(source,"<ImpactEffectsPrefabs>k__BackingField",new GameObject[]{
                    F.Get<GameObject>(gun,"impactEffectGround"),F.Get<GameObject>(gun,"impactEffectConcrete"),
                    F.Get<GameObject>(gun,"impactEffectArmor"),F.Get<GameObject>(gun,"impactEffectWater"),null});
            }
            try
            {
                var sim=BulletSim.Create(a,source,null);
                if(holder)holder.transform.SetParent(sim.transform,false);
                return sim;
            }
            catch{if(holder)UnityEngine.Object.Destroy(holder);throw;}
        }
        private static readonly RaycastHit[] near=new RaycastHit[32];
        private bool ClearHull(Vector3 origin,Vector3 direction,Unit target)
        {
            int count=Physics.RaycastNonAlloc(origin,direction,near,14f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
            if(count==near.Length)return false;
            for(int i=0;i<count;i++)
                if(WalkSurface.Owner(near[i].collider)!=target)return false;
            return true;
        }
        private bool TryPoint(Unit target,Vector3 origin,out Vector3 point)
        {
            if(!target.TryGetComponent<Squad>(out var team)){point=RocketFireControl.TargetPoint(target);return true;}
            float best=float.MaxValue;point=default;
            foreach(var m in team.Members)
            {
                if(!m.Part||m.Part.hitPoints<=0||m.Model.Dead||!m.Hitbox||!m.Hitbox.enabled)continue;
                var center=m.Hitbox.bounds.center;float score=(center-origin).sqrMagnitude;
                if(score>=best||!ShotPath.Segment(origin,center,a,target))continue;
                point=center;best=score;
            }
            return best<float.MaxValue;
        }
        private Vector3 Eye(Post post)=>a.transform.TransformPoint(post.Foot)+a.transform.up*
            (CompactAirTransport.Is(a.definition)?.92f:1.28f);
        private void Engage(Post p,Unit[] contacts)
        {
            if(Time.time<p.NextShot||!p.Person.Valid(a)||!DoorRouting.Ready(a,p.Side))return;
            var actor=p.Person;
            if(actor.Mount&&actor.Mount.TryGetComponent<CabinExpenditure>(out var ledger)&&ledger.next!=null&&Time.time<ledger.next[actor.Index])return;
            var m=actor.Soldier;
            bool rpg=Rounds(actor,true)>0,gunReady=Rounds(actor,false)>0;
            var outward=Out(p.Side);
            var origin=Eye(p)+outward*.38f;
            float radius=Plugin.CabinDefenseRadius.Value;
            Unit target=null;Vector3 dir=default;Gun gun=null;bool rocket=false;
            float best=float.MaxValue;
            foreach(var u in contacts)
            {
                if(!u||u.disabled||(u.transform.position-origin).sqrMagnitude>radius*radius||!Hostile(a,u))continue;
                var offset=u.transform.position-origin;
                if(Vector3.Dot(offset,outward)<-18||!TryPoint(u,origin,out var point))continue;
                var delta=point-origin;
                float distance=delta.magnitude;
                if(distance<15f||Vector3.Dot(delta.normalized,outward)<.5f)continue;
                bool explosive=rpg&&u is GroundVehicle&&!u.GetComponent<Squad>()&&distance>=45f&&
                    distance<=Personal(m,true).info.targetRequirements.maxRange;
                if(!explosive&&!gunReady)continue;
                Gun choice=Personal(m,explosive);
                float score=distance*(explosive?.18f:1f);
                if(!choice||score>=best||choice.info.targetRequirements.maxRange>0&&distance>choice.info.targetRequirements.maxRange)continue;
                if(!explosive&&u.definition&&u.definition.armorTier>choice.info.armorTierEffectiveness+1f)continue;
                if(F.Get<float>(choice,"timeUntilReload")>0)continue;
                if(!ShotPath.Segment(origin,origin+delta,a,u))continue;
                if(explosive&&!CombatSafety.FriendlyImpactClear(a, (origin+delta).ToGlobalPosition()))continue;
                Vector3 v=(u.rb?u.rb.velocity:Vector3.zero)-a.rb.velocity;
                float speed=choice.info.muzzleVelocity;
                Vector3 axis;
                if(explosive)
                {
                    if(!RocketFireControl.DirectLead(delta,v,speed,out axis))continue;
                }
                else
                {
                    float time=distance/speed;
                    axis=(delta+v*time+Vector3.up*(4.905f*choice.info.gravMult*time*time)).normalized;
                }
                // Validate the actual launch axis too. An open door alone does
                // not guarantee clearance past a sponson, wheel or tail.
                var muzzle=origin+axis*.53f;
                if(Vector3.Dot(axis,outward)<.45f||!ClearHull(muzzle,axis,u)||
                    !ShotPath.Segment(muzzle,muzzle+axis*distance,a,u))continue;
                best=score;target=u;dir=axis;gun=choice;rocket=explosive;
            }
            if(!target){p.Raising=false;return;}
            if(rocket&&!p.Raising){p.Raising=true;p.NextShot=Time.time+.3f;return;}
            p.Raising=rocket;
            var local=a.transform.InverseTransformDirection(dir);
            if(p.Axis==Vector3.zero)p.Axis=a.transform.InverseTransformDirection(outward);
            p.Axis=Vector3.RotateTowards(p.Axis,local,.39f,0f);
            if(Vector3.Dot(p.Axis,local)<.998f)return;
            var at=origin+dir*.53f;var rotation=Quaternion.LookRotation(dir,a.transform.up);
            var velocity=a.rb.velocity+dir*gun.info.muzzleVelocity;
            if(rocket)
            {
                if(!Spawner.i||!Spawner.i.SpawnMissile(F.Get<MissileDefinition>(gun,"guidedProjectile"),at,rotation,velocity,target,a))return;
                Rockets++;p.NextShot=Time.time+Mathf.Max(4f,gun.info.fireInterval);
            }
            else
            {
                if(!emitter)
                {
                    emitter=new GameObject("Cabin gun muzzle").transform;
                    emitter.SetParent(a.transform,false);
                }
                emitter.SetPositionAndRotation(at,rotation);
                if(!p.Sim||p.Source!=gun)
                {
                    p.Source=gun;p.Sim=Simulator(gun);
                    // The aircraft can be client flown. Only the server creates
                    // these BulletSims. Remote pilot ownership must not mute damage.
                    F.Set(p.Sim,"visualOnly",false);
                }
                p.Sim.AddBullet(emitter,velocity,1.3f,3f,true,.09f,new Color(1f,.79f,.38f),0,target);
                Bullets++;
                bool reload=(Rounds(actor,false)-1)%Mathf.Max(1,F.Get<int>(gun,"magazineCapacity"))==0;
                float delay=Mathf.Max(.11f,gun.info.fireInterval);
                if(++p.Burst>=4){delay=Mathf.Max(delay,.65f);p.Burst=0;}
                p.NextShot=Time.time+(reload?Mathf.Max(delay,2.2f):delay);
            }
            p.Raising=false;Spend(p,gun,rocket);
            p.Flash=Time.time;
            p.Sound=rocket?Recording.Launcher:m.Role==Role.MachineGun||m.Role==Role.LightMachineGun?Recording.MachineGun:
                m.Role==Role.Sniper?Recording.Marksman:Recording.Rifle;
            if(!GameManager.IsHeadless)FieldAudio.Report(p.Sound,at,true);
        }
    }
}
