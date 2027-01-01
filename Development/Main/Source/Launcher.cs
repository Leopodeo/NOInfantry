using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One sight per existing member. Target, authorization and trigger are resolved
    // exclusively on the host. A replica has only display data and cannot fire.
    internal static partial class VcsLauncher
    {
        enum Phase:byte { None, Aim, Scan, Acquire, Locked, Out, Obstructed, Unsafe, Empty, Cycling, Moving, Ready, TooClose, Busy, Fired, Deploy }
        sealed class Sight
        {
            internal Weapon Weapon;
            internal WeaponStation Station;
            internal Unit Target;
            internal Transform Muzzle;
            internal FieldWeapon Field;
            internal Vector3 Axis;
            internal bool Down, Pending, Issuing, SavedSafety;
            internal uint Id;
            internal Phase Phase;
            internal float ScanAt, Progress, Expires, FlashUntil, AlertUntil;
            internal Phase Alert;
            internal VcsMotor.Drive Driver;
        }
        static readonly ConditionalWeakTable<Member,Sight> sights=new ConditionalWeakTable<Member,Sight>();

        internal static bool Available(Member m)=>m!=null&&m.SecondaryTurret&&m.Secondary&&m.Secondary.info&&
            (m.Secondary is MissileLauncher||m.Secondary is Gun);
        internal static string Name(Member m)
        {
            if(!Available(m))return "";
            if(CannonRules.IsLauncher(m))return "AT-145";
            if(m.Role==Role.Manpads)return "MANPADS";
            if(m.Role==Role.Grenadier)return "M32A1  /  40 MM";
            if(LightGuidedLauncher.Is(m.Secondary))return "L-ATGM";
            if(m.Secondary is MissileLauncher)return "AT-145";
            return InfantryProjectiles.IsLightRocket(m.Secondary.info)?"LIGHT RPG":"RPG";
        }

        static float Cycle(Weapon w)=>VcsSupply.Recovery(w);
        internal static void Read(Member m,out int ammo,out int reserve,out bool reloading)
        {
            ammo=reserve=0;reloading=false;
            if(!Available(m))return;
            var w=m.Secondary;
            int total=Mathf.Max(0,ShortAT.Remaining(w));
            var breech=VcsCannon.For(m);
            bool loading=breech!=null?breech.Spent||!breech.Matches(1):
                m.Role==Role.Grenadier?w.GetAmmoLoaded()<=0:Cycle(w)>0;
            reloading=total>0&&(w.GetReloadProgress()>0f||loading);
            ammo=w is MissileLauncher?(reloading?0:Mathf.Min(1,total)):Mathf.Max(0,w.GetAmmoLoaded());
            reserve=Mathf.Max(total-ammo,0);
        }

        internal static void Status(Member m,out byte state,out uint id,out byte progress)
        {
            state=0;id=0;progress=0;
            if(m==null||!sights.TryGetValue(m,out var sight))return;
            state=(byte)Visible(sight);
            id=sight.Id;
            progress=(byte)Mathf.RoundToInt(Mathf.Clamp01(sight.Progress)*255);
        }
        static Phase Visible(Sight sight)=>Time.time<sight.FlashUntil?Phase.Fired:
            Time.time<sight.AlertUntil?sight.Alert:sight.Phase;
        internal static void Sync(Member m,byte state,uint id,byte progress)
        {
            if(m==null||!m.Owner||m.Owner.Server)return;
            if(state==0||state>(byte)Phase.Deploy){sights.Remove(m);return;}
            var sight=sights.GetOrCreateValue(m);
            sight.Phase=(Phase)state;sight.Id=id;sight.Progress=progress/255f;
        }
        internal static bool Permitted(Member m,Weapon weapon)=>m!=null&&weapon&&m.Secondary==weapon&&
            sights.TryGetValue(m,out var sight)&&sight.Weapon==weapon&&sight.Issuing&&
            sight.Driver!=null&&VcsMotor.Driver(m)==sight.Driver&&sight.Driver.Slot==1;

        internal static void Release(Member m)
        {
            if(m==null||!sights.TryGetValue(m,out var sight))return;
            sights.Remove(m);
            if(!sight.Weapon)return;
            if(sight.Weapon is Gun g){CombatSafety.ReleaseTrigger(g);g.SetTarget(null);}
            if(!sight.Field)sight.Weapon.Safety=sight.SavedSafety;
            if(!sight.Field&&m.Owner&&m.Owner.Mode!=SquadMode.Ground&&sight.Weapon==m.Secondary)
            {
                sight.Weapon.enabled=false;
                if(m.SecondaryTurret)m.SecondaryTurret.SetStowed(true);
            }
        }

        static Sight Prepare(Member m,VcsMotor.Drive d,Weapon w,Turret turret,FieldWeapon field=null)
        {
            if(sights.TryGetValue(m,out var old))
            {
                if(old.Weapon==w&&old.Driver==d&&old.Field==field&&old.Muzzle)return old;
                Release(m);
            }
            var muzzle=F.Get<Transform[]>(w,w is Gun?"muzzles":"launchTransforms");
            var point=muzzle!=null&&muzzle.Length>0?muzzle[0]:F.Get<Transform>(w,"launchTransform");
            var stations=F.Get<WeaponStation[]>(turret,"weaponStations");
            if(stations==null||stations.Length==0||stations[0]==null||!point)return null;
            if(!field&&m.Owner.Mode!=SquadMode.Ground&&w==m.Secondary)
            {
                w.enabled=true;turret.SetStowed(false);
            }
            var sight=new Sight{Weapon=w,Field=field,Muzzle=point,Station=stations[0],
                Driver=d,SavedSafety=w.Safety,Down=d.Input.Fire};
            sights.Add(m,sight);
            return sight;
        }

        static void SetTarget(Sight sight,Unit target)
        {
            if(!target||target!=sight.Target)sight.Progress=0;
            sight.Target=target;
            sight.Id=target?target.persistentID.Id:0;
        }
        static void Alert(Sight sight,Phase phase)
        {
            sight.Alert=phase;sight.AlertUntil=Time.time+.45f;
        }
        static void Fired(Member m,Sight sight)
        {
            sight.FlashUntil=Time.time+.38f;
            sight.AlertUntil=0;
            sight.Driver.Shots++;
            SetTarget(sight,null);
            m.Owner.PushWeaponState=true;
            SquadNet.Dirty=true;
        }

        internal static void Tick(Squad s,int index,VcsMotor.Drive d,Vector3 eye,Vector3 aim,float dt)
        {
            var m=s.Members[index];
            if(!s.Server||!Available(m)||d.Slot!=1||m.Model.Dead||m.Part.hitPoints<=0||
                FieldOperators.Detached(m)||!VcsTransit.OnFoot(s,index)){Release(m);return;}
            var sight=Prepare(m,d,m.Secondary,m.SecondaryTurret);
            if(sight==null)return;
            Run(m,sight,eye,aim,dt);
        }
        internal static bool FireField(FieldWeapon field,Member m,VcsMotor.Drive d,Vector3 eye,Vector3 aim)
        {
            if(m==null||!m.Owner||!m.Owner.Server||!field||field.Kind!=2||!field.Launcher||!field.Turret||
                !field.Vehicle||!field.Vehicle.IsServer||!field.CanFire||m.Model.Dead||m.Part.hitPoints<=0||
                field.Vehicle.HQ.Value!=m.Owner.Vehicle.HQ.Value||d.Slot!=2)return false;
            var crew=FieldOperators.For(m);
            if(crew==null||!crew.Ready||crew.Returning||crew.Field!=field)return false;
            var sight=Prepare(m,d,field.Launcher,field.Turret,field);
            return sight!=null&&Run(m,sight,eye,aim,Time.deltaTime);
        }

        static bool Run(Member m,Sight sight,Vector3 eye,Vector3 aim,float dt)
        {
            var d=sight.Driver;
            var input=d.Input;
            bool trigger=input.Fire&&!sight.Down;
            sight.Down=input.Fire;
            if(dt<=0||aim.sqrMagnitude<.8f)return false;
            aim.Normalize();
            var weapon=sight.Weapon;
            bool cannon=CannonRules.IsLauncher(m)&&!sight.Field;
            var s=m.Owner;
            var wait=ShortAT.Remaining(weapon)<=0?Phase.Empty:
                Cycle(weapon)>0||weapon.GetReloadProgress()>0||weapon.GetAmmoLoaded()<=0?Phase.Cycling:
                cannon&&(!s.DugIn||s.HasDestination||s.WalkingSpeed>.02f||s.HoldFire)?Phase.Deploy:
                input.Sprint||d.Velocity.magnitude>(weapon is Gun?3.9f:2.4f)?Phase.Moving:Phase.None;
            if(wait!=Phase.None)
            {
                sight.Phase=wait;sight.Pending=false;
                SetTarget(sight,null);return false;
            }
            if(weapon is Gun gun)
            {
                sight.Phase=Phase.Ready;
                if(!trigger)return false;
                // Keep one trigger edge until the native weapon's next physics step.
                sight.Axis=aim;sight.Pending=true;sight.Expires=Time.time+.15f;
                gun.enabled=true;
                return false;
            }
            if(!input.Aim)
            {
                SetTarget(sight,null);
                sight.Phase=Phase.Aim;return false;
            }
            var launcher=(MissileLauncher)weapon;
            if(!Track(m,sight,eye,aim,dt)||!trigger)return false;
            Unit target=sight.Target;
            var point=RocketFireControl.TargetPoint(target);
            if(!CombatSafety.FriendlyImpactClear(s,point.ToGlobalPosition()))
            {Alert(sight,Phase.Unsafe);return false;}
            int before=ShortAT.Remaining(launcher);
            var source=sight.Field?sight.Field.Vehicle:s.Vehicle;
            var nozzle=sight.Muzzle;var home=nozzle.localRotation;var offset=nozzle.localPosition;
            bool safe=launcher.Safety;
            try
            {
                sight.Issuing=true;
                if(cannon)
                {
                    if(!VcsCannon.Missile(m)||!CannonRules.TryPlayerMissile(s,m,target)){Alert(sight,Phase.Busy);return false;}
                }
                else
                {
                    if(!sight.Field)nozzle.position=Shoulder(eye,point);
                    nozzle.rotation=Quaternion.LookRotation(point-nozzle.position);
                    if(!Clear(m,sight,target,source,eye)||!NativeContacts.KnownEnemy(source.HQ.Value,target))
                    {Alert(sight,Phase.Obstructed);return false;}
                    if(!sight.Field&&!TargetReservations.Authorize(s,m,target))
                    {Alert(sight,Phase.Busy);return false;}
                    launcher.Safety=false;
                    sight.Station.AssessAmmo();
                    launcher.Fire(source,target,Vector3.zero,sight.Station,point.ToGlobalPosition());
                }
            }
            finally
            {
                sight.Issuing=false;launcher.Safety=safe;
                if(nozzle&&!cannon){nozzle.localPosition=offset;nozzle.localRotation=home;}
            }
            if(ShortAT.Remaining(launcher)>=before){Alert(sight,Phase.Busy);return false;}
            if(cannon)VcsCannon.Spent(m,true);
            Fired(m,sight);return true;
        }

        static bool Suitable(Member m,Sight sight,Unit u)
        {
            if(!u||!u.gameObject.activeInHierarchy||!NativeContacts.KnownEnemy(m.Owner.Vehicle.HQ.Value,u))return false;
            if(FpvDefence.Blocked(sight.Weapon,u)||m.Role==Role.Manpads&&ReconDroneAirframe.IsFpv(u))return false;
            // The player can hold a reported aircraft in a guided AT sight.
            // Keep the squad's autonomous target selection and RPGs unchanged.
            if(u is Aircraft&&sight.Weapon is MissileLauncher&&(sight.Field||m.Role!=Role.Manpads))return u.definition;
            return sight.Field?u is GroundVehicle&&!u.GetComponent<Squad>():
                LauncherLoadout.Appropriate(m,u);
        }

        static Vector3 Shoulder(Vector3 eye,Vector3 point)
            =>eye+Quaternion.LookRotation(point-eye)*new Vector3(.105f,-.08f,.57f);

        static bool Clear(Member m,Sight sight,Unit target,Unit from,Vector3 eye)
        {
            var point=RocketFireControl.TargetPoint(target);
            if(VcsGrenades.Blocked(eye,point))return false;
            bool portable=!sight.Field&&!CannonRules.IsLauncher(m);
            Vector3 muzzle=portable?Shoulder(eye,point):sight.Muzzle.position,delta=point-muzzle;
            if(delta.sqrMagnitude<1f)return false;
            if(portable&&!ShotPath.Segment(eye,muzzle,from,null))return false;
            if(!ShotPath.Segment(muzzle,point,from,target))return false;
            if(CannonRules.IsLauncher(m)&&!sight.Field)return CannonRules.PlayerMissileReady(m,target);
            var kick=F.Get<Vector3>(sight.Weapon,"ejectionVelocity");
            var outAxis=kick.sqrMagnitude>.01f?Quaternion.LookRotation(delta)*kick.normalized:delta.normalized;
            return ShotPath.Segment(muzzle,muzzle+outAxis*Mathf.Min(18,delta.magnitude),from,target);
        }

        static bool Track(Member m,Sight sight,Vector3 eye,Vector3 aim,float dt)
        {
            var owner=sight.Field?sight.Field.Vehicle:m.Owner.Vehicle;
            var target=sight.Target;
            // Keep a narrow hysteresis band around an acquired contact. It can
            // only be retained while it remains a real, reported hostile.
            if(!Suitable(m,sight,target)||Vector3.Dot(aim,(RocketFireControl.TargetPoint(target)-eye).normalized)<.99255f||
               VcsGrenades.Blocked(eye,RocketFireControl.TargetPoint(target)))
            {
                SetTarget(sight,null);
                if(Time.time>=sight.ScanAt)
                {
                    sight.ScanAt=Time.time+.085f;
                    float best=.99756f;
                    Unit picked=null;
                    foreach(var u in NativeContacts.For(owner.HQ.Value))
                    {
                        if(!u||u.disabled)continue;
                        var offset=RocketFireControl.TargetPoint(u)-eye;
                        float match=Vector3.Dot(aim,offset.normalized);
                        if(match<=best||!Suitable(m,sight,u)||VcsGrenades.Blocked(eye,eye+offset))continue;
                        best=match;picked=u;
                    }
                    SetTarget(sight,picked);
                }
            }
            target=sight.Target;
            if(!target){sight.Phase=Phase.Scan;return false;}
            Vector3 point=RocketFireControl.TargetPoint(target);
            float distance=(point-sight.Muzzle.position).magnitude;
            var limits=sight.Weapon.info.targetRequirements;
            var blocked=distance<Mathf.Max(1f,limits.minRange)?Phase.TooClose:
                distance>limits.maxRange?Phase.Out:
                !ShotPath.Segment(eye,point,owner,target)||!Clear(m,sight,target,owner,eye)?Phase.Obstructed:Phase.None;
            if(blocked!=Phase.None)
            {
                sight.Progress=0;sight.Phase=blocked;return false;
            }
            float settle=m.Role==Role.Manpads?1.1f:sight.Field?.75f:.9f;
            sight.Progress=Mathf.Clamp01(sight.Progress+Mathf.Min(.1f,dt)/settle);
            sight.Phase=sight.Progress>=1?Phase.Locked:Phase.Acquire;
            return sight.Phase==Phase.Locked;
        }

        // Unguided launchers use the player's sight line. A terrain point is
        // legitimate without a CPU target. Check the actual arc for obstruction
        // and friendly proximity, then issue one native Fire on the physics tick.
        static Phase CheckArc(Member m,Gun gun,Vector3 origin,Vector3 aim)
        {
            var squad=m.Owner;
            var spec=gun.info;
            float speed=spec.muzzleVelocity, minimum=Mathf.Max(15,spec.targetRequirements.minRange);
            float span=Mathf.Clamp(spec.targetRequirements.maxRange,minimum,1400);
            if(speed<=0)return Phase.Obstructed;
            int steps=Mathf.Clamp(Mathf.CeilToInt(span/12f),8,120);
            Vector3 last=origin;
            for(int i=1;i<=steps;i++)
            {
                float t=span*i/(speed*steps);
                var next=origin+aim*(t*speed)+Physics.gravity*(.5f*t*t*spec.gravMult);
                if(ShotPath.FirstContact(last,(next-last).normalized,(next-last).magnitude,squad.Vehicle,
                    out var hit,out var unit))
                {
                    if((hit.point-origin).sqrMagnitude<minimum*minimum)return Phase.TooClose;
                    if(unit&&unit.HQ.Value==squad.Vehicle.HQ.Value||
                        !CombatSafety.FriendlyImpactClear(squad,hit.point.ToGlobalPosition()))return Phase.Unsafe;
                    break;
                }
                last=next;
            }
            return Phase.Ready;
        }

        [HarmonyPatch(typeof(Gun),"FixedUpdate")]
        static class ManualTube
        {
            [HarmonyPriority(Priority.Last)]
            static void Prefix(Gun __instance)
            {
                if(!(__instance.attachedUnit is GroundVehicle)||!__instance.info||
                    !InfantryProjectiles.IsRocket(__instance.info)&&__instance.info.shortName!="40mm")return;
                var m=InfantryTurretIndex.Shooter(__instance);
                if(m==null||!sights.TryGetValue(m,out var sight)||!sight.Pending||sight.Weapon!=__instance)return;
                sight.Pending=false;
                var d=VcsMotor.Driver(m);var s=m.Owner;
                if(d==null||d!=sight.Driver||d.Slot!=1||d.Input.Sprint||!s||!s.Server||s.Vehicle.disabled||
                    !VcsTransit.OnFoot(s,m.RuntimeIndex)||m.Model.Dead||m.Part.hitPoints<=0||Time.time>sight.Expires||
                    __instance.GetAmmoLoaded()<=0||__instance.GetReloadProgress()>0||Cycle(__instance)>0)return;
                var origin=m.Part.transform.position+Vector3.up*(1.62f-.48f*d.Low);
                var muzzle=origin+Quaternion.LookRotation(sight.Axis)*new Vector3(.045f,-.062f,.37f);
                if(!ShotPath.Segment(origin,muzzle,s.Vehicle,null)){Alert(sight,Phase.Obstructed);return;}
                var gate=CheckArc(m,__instance,muzzle,sight.Axis);
                if(gate!=Phase.Ready){Alert(sight,gate);return;}
                try
                {
                    sight.Issuing=true;
                    __instance.Safety=false;
                    __instance.SetTarget(null);
                    sight.Station.AssessAmmo();
                    __instance.Fire(s.Vehicle,null,Vector3.zero,sight.Station,default);
                }
                finally{sight.Issuing=false;}
            }
        }

        [HarmonyPatch(typeof(Gun),"SpawnBullet")]
        static class TubeEmission
        {
            struct Pose
            {
                internal Transform Point;
                internal Vector3 Home;
                internal Quaternion Rotation;
                internal float Spread;
            }
            [HarmonyPriority(Priority.Last)]
            static void Prefix(Gun __instance,out Pose __state)
            {
                __state=default;
                if(!(__instance.attachedUnit is GroundVehicle)||!__instance.info||
                    !InfantryProjectiles.IsRocket(__instance.info)&&__instance.info.shortName!="40mm")return;
                var m=InfantryTurretIndex.Shooter(__instance);
                if(m==null||!m.Owner||!m.Owner.Server||!sights.TryGetValue(m,out var sight)||
                    sight.Weapon!=__instance||sight.Driver==null||sight.Driver.Slot!=1)return;
                var muzzle=sight.Muzzle;
                __state=new Pose{Point=muzzle,Home=muzzle.localPosition,Rotation=muzzle.localRotation,
                    Spread=F.Get<float>(__instance,"bulletSpread")};
                F.Set(__instance,"bulletSpread",__state.Spread*VcsMotor.PlayerSpread(sight.Driver));
                var rotation=Quaternion.LookRotation(sight.Axis);
                var eye=m.Part.transform.position+Vector3.up*(1.62f-.48f*sight.Driver.Low);
                muzzle.SetPositionAndRotation(eye+rotation*new Vector3(.045f,-.062f,.37f),rotation);
                Fired(m,sight);
            }
            static void Finalizer(Gun __instance,Pose __state)
            {
                if(ReferenceEquals(__state.Point,null))return;
                F.Set(__instance,"bulletSpread",__state.Spread);
                if(!__state.Point)return;
                __state.Point.localPosition=__state.Home;
                __state.Point.localRotation=__state.Rotation;
            }
        }
    }
}
