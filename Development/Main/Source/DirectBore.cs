using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // The host may have no close-up model or camera at all. Derive the
    // firing frame from the same native trunnions used to mount the art.
    // Only the cosmetic recoil and rotor phase come from a rendered model.
    internal static class VcsBore
    {
        static readonly Dictionary<Gun,Station> guns=new();
        static readonly RaycastHit[] contacts=new RaycastHit[48];
        static readonly Vector3 X=Vector3.right,Z=Vector3.forward;

        internal sealed class Station
        {
            internal Member Member;
            internal VcsMotor.Drive Drive;
            internal FieldWeapon Field;
            internal Gun Gun;
            internal Transform Base,Yaw,Axis;
            internal Quaternion YawRest,AxisRest;
            internal int Kind;
            internal Vector3 Seat,Optic;
            internal float Length;
            internal int ReplicaShots;
            internal float LastReplica;
            internal Transform[] Ports,Cells;

            internal bool Valid=>Axis&&Base&&Member.Part&&Member.Owner&&Drive.Slot==2&&
                (ReferenceEquals(Field,null)||Field&&Field.Turret&&Field.Vehicle&&!Field.Vehicle.disabled);
            internal bool Firing=>Valid&&(Member.Owner.Server?
                (Field?Drive.Mount==Field&&Drive.Input.Fire:Drive.Pulling):
                VcsDirect.For(Member)?.Deployed==true);
            internal Quaternion Level=>DirectModel.Level(Base,Axis);
            internal Vector3 Pivot=>Axis.position+Level*(Kind==4?X*.12f:
                Kind==VcsRecoilless.FeedKind&&!Field&&Axis==Yaw?VcsRecoilless.Offset:Vector3.zero);
            internal Vector3 Eye(bool aim)=>Pivot+(aim?Axis.rotation*Optic:(Kind==4?Axis.rotation:Level)*Seat);
            internal Vector3 Tip(int shot)=>Pivot+Axis.rotation*(Z*Length+X*(Kind switch
            {
                0=>(shot&1)==0?-.095f:.095f,
                1=>.079f,
                _=>0f
            }));

            // These have no colliders, renderers, particles or networking.
            // Keep the donor hierarchy intact, including native particle mounts.
            internal void Prepare(int count)
            {
                if(Ports!=null&&Ports.Length==count&&Ports[0])return;
                Drop();
                Ports=new Transform[count];
                for(int i=0;i<count;i++)
                {
                    var go=new GameObject("VCS / Emission "+i){hideFlags=HideFlags.DontSave};
                    Ports[i]=go.transform;
                    Ports[i].SetParent(Base,false);
                }
            }
            internal void Drop()
            {
                if(Ports==null)return;
                foreach(var port in Ports)if(port)Object.Destroy(port.gameObject);
                Ports=Cells=null;
            }
        }

        internal static int Kind(Gun gun)=>guns.Count!=0&&gun&&guns.TryGetValue(gun,out var s)&&s.Firing?s.Kind:-1;
        internal static void Release(VcsMotor.Drive d)
        {
            var s=d.Bore;
            if(s==null)return;
            d.Bore=null;
            if(!ReferenceEquals(s.Gun,null)&&guns.TryGetValue(s.Gun,out var current)&&current==s)guns.Remove(s.Gun);
            if(ReferenceEquals(s.Field,null))
            {
                if(s.Yaw)s.Yaw.localRotation=s.YawRest;
                if(s.Axis)s.Axis.localRotation=s.AxisRest;
            }
            s.Drop();
        }
        internal static void Sync(Member m,VcsMotor.Drive d)
        {
            if(d.Slot!=2||!VcsDirect.Resolve(m,d.Slot,out var field,out int kind)||field&&field.Vehicle is Building)
            {Release(d);return;}
            if(kind==VcsRecoilless.FeedKind&&VcsDirect.For(m)?.Deployed==true)
                d.Input.Pitch=VcsRecoilless.LimitPitch(d.Input.Pitch,d.Input.Yaw,
                    field?field.transform.up:m.Part.transform.up);
            var old=d.Bore;
            if(old!=null&&old.Valid&&ReferenceEquals(old.Field,field)&&old.Kind==kind)
            {
                // Native remote fire and lease snapshots are independent.
                // Reconcile between bursts, never count a late snapshot as
                // another shot half way through a burst.
                if(!m.Owner.Server&&!d.Input.Fire&&Time.time-old.LastReplica>.3f)
                    old.ReplicaShots=VcsLink.ShotsFor(m);
                return;
            }
            Release(d);
            var turret=field?field.Turret:m.Turret;
            if(!turret)return;
            var axis=F.Get<Transform>(turret,"elevationTransform");
            if(!axis)axis=turret.transform;
            var weapon=field?field.Armament:m.Weapon;
            var ports=F.Get<Transform[]>(weapon,kind==2?"launchTransforms":"muzzles");
            var nozzle=ports!=null&&ports.Length>0?ports[0]:null;
            if(!nozzle&&kind==2)nozzle=F.Get<Transform>(weapon,"launchTransform");
            if(!nozzle)return;
            float z=axis.InverseTransformPoint(nozzle.position).z;
            var s=new Station
            {
                Member=m,Drive=d,Field=field,Gun=weapon as Gun,Kind=kind,ReplicaShots=VcsLink.ShotsFor(m),
                Base=field?field.transform:m.Part.transform,Yaw=turret.transform,Axis=axis,
                YawRest=turret.transform.localRotation,AxisRest=axis.localRotation
            };
            switch(kind)
            {
                case 0:
                    s.Length=z>.92f&&z<2.4f?z:1.26f;
                    s.Seat=new Vector3(-.071f,.358f,-.985f);s.Optic=new Vector3(0,.249f,-.663f);break;
                case 1:
                    s.Length=1.557f;
                    s.Seat=new Vector3(-.109f,.38f,-1.012f);s.Optic=new Vector3(-.081f,.289f,-.724f);break;
                case 2:
                    s.Length=z>.68f&&z<1.46f?z:1.04f;
                    s.Seat=new Vector3(-.246f,.331f,-.946f);s.Optic=new Vector3(-.245f,.093f,-.574f);break;
                case VcsRecoilless.FeedKind:
                    s.Length=VcsRecoilless.Length;
                    s.Seat=VcsRecoilless.Seat;s.Optic=VcsRecoilless.Aperture;break;
                default:
                    s.Length=.85f;
                    s.Seat=DirectModel.HeavyEye;s.Optic=DirectModel.HeavyAperture;break;
            }
            d.Bore=s;
            if(s.Gun)guns[s.Gun]=s;
        }

        // A portable crew-served turret is disabled while directly controlled.
        // Elevate its visible tube, not just the old invisible rifle socket.
        internal static bool Pose(VcsMotor.Drive d,Quaternion aim)
        {
            var s=d.Bore;
            if(s==null||s.Field||!s.Valid)return false;
            s.Yaw.localRotation=Quaternion.identity;
            s.Axis.rotation=aim;
            return true;
        }
        internal static bool Clear(VcsMotor.Drive d)
        {
            var s=d.Bore;
            return s==null||s.Valid&&ShotPath.Segment(s.Pivot,s.Tip(d.Shots+1),
                s.Field?s.Field.Vehicle:s.Member.Owner.Vehicle,null);
        }

        internal static bool Sight(Member m,bool aim,out Vector3 eye,out Vector3 forward)
        {
            eye=forward=default;
            var s=VcsMotor.Driver(m)?.Bore;
            if(s==null||!s.Valid)return false;
            eye=s.Eye(aim);forward=s.Axis.forward;
            return true;
        }
        internal static bool Visual(Member m,int shot,out Vector3 tip,out Vector3 direction)
        {
            if(VcsFortification.Visual(m,out tip,out direction))return true;
            var d=VcsMotor.Driver(m);
            if(d==null)return false;
            var s=d.Bore;
            if(s!=null&&s.Valid)
            {
                tip=s.Tip(shot);direction=s.Axis.forward;
                if(DirectModel.Motion(m,shot,out var delta))tip+=s.Axis.rotation*delta;
                return true;
            }
            // The 120 and 155 already emit from their own physical sockets.
            var field=FieldOperators.For(m)?.Field;
            var gun=field&&field.Kind==3?field.Gun:CannonRules.IsGun(m.Weapon)?d.Gun:null;
            if(!gun)return false;
            var ports=F.Get<Transform[]>(gun,"muzzles");
            if(ports==null||ports.Length==0||!ports[0])return false;
            tip=ports[0].position;direction=ports[0].forward;
            return true;
        }

        // Converge to what the gunner is actually looking at. Ignore the
        // carriage, gun crew and launcher, never geometry along the barrel.
        static Vector3 Point(Station s)
        {
            var origin=s.Eye(s.Drive.Input.Aim);
            var forward=s.Axis.forward;
            var intent=Quaternion.Euler(s.Drive.Input.Pitch,s.Drive.Input.Yaw,0)*Z;
            if((s.Kind!=VcsRecoilless.FeedKind||!s.Drive.Input.Aim)&&
                Vector3.Dot(intent,forward)>.99938f)forward=intent;
            float distance=1200;
            int n=Physics.RaycastNonAlloc(origin,forward,contacts,distance,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
            {
                var hit=contacts[i];
                if(hit.distance>=distance)continue;
                var unit=WalkSurface.Owner(hit.collider);
                if(unit&&(unit==s.Member.Owner.Vehicle||s.Field&&unit==s.Field.Vehicle||unit is Missile))continue;
                distance=hit.distance;
            }
            return origin+forward*distance;
        }
        static Vector3 Converge(Station s,Vector3 tip,Vector3 point)
        {
            var along=s.Axis.forward;
            var delta=point-tip;
            if(Vector3.Dot(along,delta)<.1f)return along;
            return Vector3.RotateTowards(along,delta.normalized,.16f,0f);
        }
        internal static bool Solution(Member m,int shot,out Vector3 tip,out Vector3 direction)
        {
            var s=VcsMotor.Driver(m)?.Bore;
            tip=direction=default;
            if(s==null||!s.Valid)return false;
            tip=s.Tip(shot);direction=Converge(s,tip,Point(s));
            return true;
        }

        // Native Fire only requests a shot. The later SpawnBullet tick reads
        // every socket before calling BulletSim. Substitute the exact same
        // number of sockets for that call only, on both host and spectators.
        [HarmonyPatch(typeof(Gun),"SpawnBullet")]
        static class Origins
        {
            [HarmonyPriority(Priority.First)]
            static void Prefix(Gun __instance,ref Transform[] ___muzzles,out Transform[] __state)
            {
                __state=null;
                if(guns.Count==0||!guns.TryGetValue(__instance,out var s)||!s.Firing||
                    ___muzzles==null||___muzzles.Length==0)return;
                s.Prepare(___muzzles.Length);
                var point=Point(s);
                int serial=s.Drive.Shots+1;
                if(!s.Member.Owner.Server)
                {
                    serial=++s.ReplicaShots;
                    s.LastReplica=Time.time;
                }
                for(int i=0;i<s.Ports.Length;i++)
                {
                    var tip=s.Tip(serial+i);
                    s.Ports[i].SetPositionAndRotation(tip,Quaternion.LookRotation(Converge(s,tip,point),s.Axis.up));
                }
                __state=___muzzles;
                ___muzzles=s.Ports;
            }
            static void Finalizer(ref Transform[] ___muzzles,Transform[] __state)
            {
                if(__state!=null)___muzzles=__state;
            }
        }

        // An AT-145 has one physical launch tube. Keep the donor's cell
        // count and cycling sequence, but issue each round from that tube.
        // VcsLauncher still owns lock, clearance, safety and the firing edge.
        internal static void Launch(FieldWeapon field,Member m,VcsMotor.Drive d,Vector3 eye,Vector3 aim)
        {
            var s=d.Bore;
            if(s==null||!s.Valid||s.Field!=field||s.Kind!=2||!field.Launcher)
            {VcsLauncher.FireField(field,m,d,eye,aim);return;}
            var launcher=field.Launcher;
            var ports=F.Get<Transform[]>(launcher,"launchTransforms");
            var original=F.Get<Transform>(launcher,"launchTransform");
            s.Prepare(1);
            if(s.Cells==null)
            {
                int count=ports!=null&&ports.Length>0?ports.Length:
                    Mathf.Max(1,F.Get<int>(launcher,"cellRows")*F.Get<int>(launcher,"cellColumns"));
                count=Mathf.Max(count,F.Get<int>(launcher,"currentCell")+1);
                s.Cells=new Transform[count];
                // The lock code steers the first socket. The native launcher
                // chooses currentCell, so all indices must share that socket.
                for(int i=0;i<count;i++)s.Cells[i]=s.Ports[0];
            }
            s.Ports[0].SetPositionAndRotation(s.Tip(0),s.Axis.rotation);
            // Releasing the lock consumes this trigger edge, so clearing
            // an obstruction while holding fire cannot launch on its own.
            if(d.Input.Fire&&!Clear(d)){VcsLauncher.Release(m);return;}
            try
            {
                F.Set(launcher,"launchTransforms",s.Cells);
                F.Set(launcher,"launchTransform",s.Ports[0]);
                VcsLauncher.FireField(field,m,d,s.Eye(d.Input.Aim),aim);
            }
            finally
            {
                F.Set(launcher,"launchTransform",original);
                F.Set(launcher,"launchTransforms",ports);
            }
        }
    }
}
