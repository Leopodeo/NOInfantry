using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class AirDefense
    {
        internal const int BeltSize=50;
        internal const float RoundCost=.000025f;

        internal static bool HasCannon(TeamSpec spec,Role role)=>spec.Key=="PARA_AA"&&role==Role.MachineGun;

        internal static void ConfigureCannon(Gun gun,Turret turret,Transform elevation)
        {
            var info=gun.info;
            info.name=info.weaponName="Infantry 23 mm AA cannon";
            info.shortName="23mm";
            info.description="Crew-served 23 mm anti-aircraft cannon deployed by the airborne AA team.";
            info.muzzleVelocity=970f;
            info.pierceDamage=105f;
            info.blastDamage=1.5f;
            info.massPerRound=.185f;
            info.costPerRound=RoundCost;
            info.fireInterval=.12f;
            info.armorTierEffectiveness=1;
            info.effectiveness=new RoleIdentity{antiSurface=.6f,antiAir=1f};
            var range=info.targetRequirements;
            range.maxRange=1700f;
            info.targetRequirements=range;
            F.Set(gun,"magazineCapacity",BeltSize);
            F.Set(gun,"magazines",3);
            F.Set(gun,"fireRate",500f);
            F.Set(gun,"reloadTime",5f);
            F.Set(gun,"bulletSpread",.0019f);
            F.Set(gun,"bulletSelfDestruct",4f);
            F.Set(gun,"tracerSize",Mathf.Max(.22f,Plugin.GunTracerSize.Value));
            var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];
            muzzle.SetParent(elevation,false);
            muzzle.localPosition=Vector3.forward*1.26f;
            CannonPresentation.Configure(gun,muzzle);
            F.Set(turret,"maxElevation",82f);
            F.Set(turret,"minElevation",-8f);
            F.Set(turret,"traverseRate",150f);
            F.Set(turret,"elevationRate",120f);
        }

        internal static bool NearbyAircraft(Squad squad,float range)
        {
            float limit=(range+500f)*(range+500f);
            foreach(var target in NativeContacts.For(squad.Vehicle.HQ.Value))
                if(target is Aircraft&&!target.disabled&&(target.transform.position-squad.transform.position).sqrMagnitude<=limit)return true;
            return false;
        }

        private sealed class Motion
        {
            internal float SampleAt,NextHullCheck;
            internal Vector3 Velocity,Acceleration;
            internal readonly List<Collider> Hull=new List<Collider>();
        }
        private sealed class AimSelection
        {
            internal Aircraft Aircraft;
            internal Collider Part;
            internal Vector3 Bearing;
            internal float NextCheck;
        }
        private static readonly ConditionalWeakTable<Aircraft,Motion> samples=new ConditionalWeakTable<Aircraft,Motion>();
        private static readonly ConditionalWeakTable<AimSolver,AimSelection> selections=new ConditionalWeakTable<AimSolver,AimSelection>();

        private static bool DamageableCollider(Aircraft aircraft,Collider collider)
        {
            if(collider==null||!collider.enabled||collider.isTrigger||!collider.gameObject.activeInHierarchy)return false;
            if((PhysicsLayers.ExclusionZonesMask.value&(1<<collider.gameObject.layer))!=0)return false;
            var damageable=collider.GetComponent<IDamageable>();
            var part=damageable as UnitPart;
            return damageable!=null&&damageable.GetUnit()==aircraft&&(part==null||part.hitPoints>0);
        }

        private static float Size(Collider collider)
        {
            var box=collider.bounds.size;
            return box.x*box.y*box.z;
        }

        private static Vector3 HullCenter(Aircraft aircraft,Motion motion,AimSolver solver,Transform muzzle,WeaponInfo info,float now)
        {
            if(now>=motion.NextHullCheck)
            {
                motion.NextHullCheck=now+4f;
                motion.Hull.Clear();
                // Native aircraft parts can live under separate physics roots.
                foreach(var part in aircraft.GetAllParts())
                {
                    if(part==null||part.hitPoints<=0)continue;
                    foreach(var collider in part.GetComponentsInChildren<Collider>())
                        if(DamageableCollider(aircraft,collider)&&!motion.Hull.Contains(collider))motion.Hull.Add(collider);
                }
                motion.Hull.Sort((a,b)=>Size(b).CompareTo(Size(a)));
            }
            var center=aircraft.rb.worldCenterOfMass;
            if(muzzle==null||motion.Hull.Count==0)return center;
            var selection=selections.GetOrCreateValue(solver);
            var bearing=(center-muzzle.position).normalized;
            bool partStillUsable=selection.Part!=null&&selection.Part.enabled&&selection.Part.gameObject.activeInHierarchy;
            if(selection.Aircraft==aircraft&&now<selection.NextCheck&&
                Vector3.Dot(bearing,selection.Bearing)>.96f&&partStillUsable)return selection.Part.bounds.center;
            selection.Aircraft=aircraft;selection.Bearing=bearing;selection.NextCheck=now+.8f;
            selection.Part=null;
            float bestScore=0;
            Collider fallback=null;
            int probes=0;
            foreach(var candidate in motion.Hull)
            {
                if(!DamageableCollider(aircraft,candidate))continue;
                if(fallback==null)fallback=candidate;
                var candidatePart=candidate.GetComponent<IDamageable>();
                if(candidatePart.GetArmorProperties().pierceArmor>=info.pierceDamage||
                    candidate.name.StartsWith("blade",System.StringComparison.OrdinalIgnoreCase))continue;
                var delta=candidate.bounds.center-muzzle.position;
                float distance=delta.magnitude;
                if(distance<.5f)continue;
                if(++probes>16)break;
                var direction=delta/distance;
                if(!Physics.Raycast(muzzle.position,direction,out var hit,distance+.2f,
                    ~PhysicsLayers.ExclusionZonesMask.value,QueryTriggerInteraction.Ignore))continue;
                var impact=hit.collider.GetComponent<IDamageable>();
                if(impact==null||impact.GetUnit()!=aircraft)continue;
                float incidence=Mathf.Max(.5f,Vector3.Dot(direction,-hit.normal));
                float speedFraction=Mathf.Exp(-info.dragCoef*distance/info.muzzleVelocity);
                float penetration=info.pierceDamage*incidence*speedFraction-impact.GetArmorProperties().pierceArmor;
                if(penetration<=0)continue;
                // Prefer a substantial target with a visible, penetrable path.
                // The native bullet and armor solver still decide every hit.
                float score=Mathf.Sqrt(Size(candidate))*Mathf.Min(12f,penetration);
                if(score<=bestScore)continue;
                bestScore=score;
                selection.Part=candidate;
            }
            if(selection.Part==null)selection.Part=fallback;
            return selection.Part==null?center:selection.Part.bounds.center;
        }

        internal static bool AimPoint(Unit target,AimSolver solver,bool prediction,out Vector3 aim)
        {
            aim=Vector3.zero;
            if(!(target is Aircraft aircraft)||aircraft.rb==null)return false;
            var info=F.Get<WeaponInfo>(solver,"weaponInfo");
            if(info==null||!info.gun||info.muzzleVelocity<100f)return false;
            var owner=F.Get<Unit>(solver,"attachedUnit");
            var squad=owner==null?null:owner.GetComponent<Squad>();
            if(squad==null||!squad.Initialized)return false;
            bool bulletGun=false;
            foreach(var member in squad.Members)
            {
                if(member.Role==Role.Mortar||!(member.Weapon is Gun)||member.Weapon.info!=info)continue;
                bulletGun=true;
                break;
            }
            if(!bulletGun)return false;
            var velocity=DroneWeaponVelocity.Read(aircraft.rb);
            var now=Time.time;
            var motion=samples.GetValue(aircraft,_=>new Motion{SampleAt=now,Velocity=velocity});
            var muzzle=F.Get<Transform>(solver,"firingTransform");
            aim=HullCenter(aircraft,motion,solver,muzzle,info,now);
            if(!prediction||muzzle==null)return true;
            var elapsed=now-motion.SampleAt;
            if(elapsed>=.08f)
            {
                motion.Acceleration=elapsed>.4f?Vector3.zero:
                    Vector3.Lerp(motion.Acceleration,Vector3.ClampMagnitude((velocity-motion.Velocity)/elapsed,38f),.45f);
                motion.Velocity=velocity;
                motion.SampleAt=now;
            }
            var line=aim-muzzle.position;
            float receding=Vector3.Dot(velocity,line.normalized);
            float time=Mathf.Min(1.25f,line.magnitude/Mathf.Max(info.muzzleVelocity*.45f,info.muzzleVelocity-receding));
            // Native AimSolver still handles velocity lead, projectile drag,
            // gravity and observed-shot corrections. Supply only a bounded
            // adjustment for aircraft changing velocity during the time of flight.
            aim+=Vector3.ClampMagnitude(motion.Acceleration*(.5f*time*time),24f);
            return true;
        }

        internal static void Model(Transform mount,Transform yaw,Transform elevation,MeshFilter stand)
        {
            mount.localPosition=new Vector3(0,.12f-yaw.localPosition.y,0);
            stand.sharedMesh=ModelAssets.Get("23 mm deployed mount",b=>{
                b.Box(new Vector3(0,.04f,0),new Vector3(.58f,.13f,.62f),2);
                b.Cylinder(new Vector3(0,.10f,0),new Vector3(0,.50f,0),.16f,1,12);
                for(int side=-1;side<=1;side+=2)
                {
                    var foot=new Vector3(side*.62f,.025f,.37f);
                    b.Beam(new Vector3(0,.19f,0),foot,.085f,1);
                    b.Box(foot,new Vector3(.24f,.055f,.21f),2);
                }
                b.Beam(new Vector3(0,.15f,0),new Vector3(0,.025f,-.68f),.085f,1);
                b.Box(new Vector3(0,.70f,0),new Vector3(.42f,.39f,.48f),1);
                b.Box(new Vector3(.26f,.76f,-.07f),new Vector3(.25f,.24f,.32f),0);
                b.Box(new Vector3(0,.92f,-.15f),new Vector3(.56f,.24f,.075f),0);
            });
            var barrel=ModelAssets.MeshObject("Elevating 23 mm barrel",mount,Vector3.zero,
                ModelAssets.Get("23 mm AA barrel",b=>{
                    b.Box(new Vector3(0,0,.06f),new Vector3(.23f,.22f,.43f),1);
                    b.Cylinder(Vector3.forward*.22f,Vector3.forward*1.20f,.044f,2,12);
                    b.Cylinder(Vector3.forward*.26f,Vector3.forward*.61f,.071f,1,12);
                    b.Cylinder(Vector3.forward*1.10f,Vector3.forward*1.26f,.069f,2,12);
                    b.Cylinder(Vector3.forward*1.258f,Vector3.forward*1.263f,.032f,15,12);
                })).transform;
            var view=mount.gameObject.AddComponent<AntiAircraftGunView>();
            view.Barrel=barrel;
            view.Elevation=elevation;
        }
    }

    internal sealed class AntiAircraftGunView : MonoBehaviour
    {
        public Transform Barrel,Elevation;
        private void LateUpdate()
        {
            if(Barrel!=null&&Elevation!=null)
                Barrel.SetPositionAndRotation(Elevation.position,Elevation.rotation);
        }
    }
}
