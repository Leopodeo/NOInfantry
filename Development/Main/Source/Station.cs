using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Crew assignment, walk-in, casualty handling, traverse, safety and rearming
    // are owned by the original emplacement. Only the gunner supplies a new aim.
    [HarmonyPatch]
    internal static class VcsStation
    {
        static readonly Dictionary<Turret,VcsMotor.Drive> manual=new();
        static readonly Action<Turret,Vector3> aim=(Action<Turret,Vector3>)Delegate.CreateDelegate(
            typeof(Action<Turret,Vector3>),AccessTools.Method(typeof(Turret),"AimTurret",new[]{typeof(Vector3)}));
        [ThreadStatic] static Member volunteer;

        internal static FieldWeapon Nearest(Squad s,Member m)
        {
            if(m==null||!m.Part||FieldOperators.Detached(m))return null;
            var here=m.Part.transform.position;
            FieldWeapon choice=null;float best=8f*8;
            foreach(var field in FieldEmplacements.Live)
            {
                if(!field||!field.Vehicle||field.Vehicle.disabled||field.Vehicle.HQ.Value!=s.Vehicle.HQ.Value||
                   field.AssignedCrew>=field.RequiredCrew||field.Vehicle.IsSlung()||field.Mobility?.Carried==true)continue;
                float distance=(field.transform.position-here).sqrMagnitude;
                // The bunker hatch can be more than twelve metres aft of
                // the building's pivot. Use the actual door as an access point.
                if(VcsFortification.Is(field)&&distance<48f*48)
                    distance=Mathf.Min(distance,(FieldDefenseAccess.Entrance(field)-here).sqrMagnitude);
                if(distance>=best)continue;
                best=distance;choice=field;
            }
            return choice;
        }

        // Pin only this explicit request. Map-issued AI crew orders retain the
        // regular candidate priority and cannot accidentally recruit a player.
        [HarmonyPostfix,HarmonyPatch(typeof(FieldOperators),"Candidates")]
        static void First(Squad __0,ref IEnumerable<int> __result)
        {
            if(!__0||__0.Members==null)return;
            int index=volunteer?.Owner==__0?Array.IndexOf(__0.Members,volunteer):-1;
            var filtered=__result.Where(i=>i==index||!VcsLink.Active(__0,i));
            __result=index<0?filtered:filtered.OrderBy(i=>i==index?0:1);
        }

        internal static string Assign(Player player,Squad squad,Member m,uint id,out bool done)
        {
            done=false;
            var current=FieldOperators.For(m);
            if(current!=null)
            {
                if(!current.Field||current.Returning||current.Field.Vehicle.persistentID.Id!=id)
                    return "Crew assignment changed";
                done=current.Field.ReleaseCrew(squad,player)>0;
                return done?"Crew returning to squad":"Cannot release crew";
            }
            var gun=Nearest(squad,m);
            if(!gun||gun.Vehicle.persistentID.Id!=id||!gun.Vehicle.IsServer||
               (gun.transform.position-squad.transform.position).sqrMagnitude>500f*500f)return "Move closer to a friendly emplacement";
            if(!VcsFollow.TaskAvailable(squad))return "Crew unavailable during transport or rescue";
            if(squad.HoldFire)return "Squad is holding fire";
            if(Emplacements.CrewServed(squad,m))return "Switch to a free rifleman to crew another gun";
            try
            {
                volunteer=m;
                var text=gun.Assign(squad,player);
                done=FieldOperators.For(m)?.Field==gun;
                if(done)VcsFollow.HoldForTask(squad);
                return text;
            }
            finally{volunteer=null;}
        }

        internal static bool Eye(Member m,out Vector3 eye)
        {
            eye=default;
            var a=FieldOperators.For(m);
            if(a==null||!a.Ready||a.Slot!=0||a.Returning||!a.Field||!a.Field.Turret)return false;
            var at=m.Part.transform.position;
            // Keep the eye on the gunner side of the breech. Buildings use the
            // assigned firing port, with no free camera outside the position.
            var field=a.Field;
            var turret=field.Turret.transform;
            eye=field.Vehicle is Building?at+Vector3.up*1.35f:
                turret.position+turret.up*.38f-turret.forward*.24f-turret.right*.19f;
            return (eye-at).sqrMagnitude<10f;
        }
        internal static void Release(VcsMotor.Drive d)
        {
            VcsFortification.Release(d);
            var field=d.Mount;
            d.Mount=null;
            if(ReferenceEquals(field,null))return;
            var turret=field.Turret;
            if(!ReferenceEquals(turret,null)&&manual.TryGetValue(turret,out var owner)&&owner==d)
            {
                manual.Remove(turret);
                if(field&&field.Gun)CombatSafety.ReleaseTrigger(field.Gun);
                if(field&&turret){field.nextAcquire=0;turret.enabled=field.CanFire&&field.Kind!=3;}
            }
        }
        [HarmonyPrefix,HarmonyPatch(typeof(FieldWeapon),"Update")]
        static void Reserve(FieldWeapon __instance)
        {
            if(VcsFortification.Owned(__instance.Turret)||manual.Count!=0&&__instance.Turret&&manual.ContainsKey(__instance.Turret))
                __instance.nextAcquire=Time.time+.2f;
        }
        [HarmonyPrefix,HarmonyPatch(typeof(Turret),"FixedUpdate")]
        static bool StationAim(Turret __instance)
        {
            if(VcsFortification.Manual(__instance,out var direction))
            {
                if(direction.sqrMagnitude>.5f)aim(__instance,direction*1000f);
                return false;
            }
            if(manual.Count==0||!manual.TryGetValue(__instance,out var d))return true;
            if(!d.Mount||!d.Mount.CanFire)return true;
            aim(__instance,Direction(d)*1000f);
            return false;
        }
        static Vector3 Direction(VcsMotor.Drive d)=>Quaternion.Euler(d.Input.Pitch,d.Input.Yaw,0)*Vector3.forward;

        internal static void Tick(Member m,VcsMotor.Drive d)
        {
            var a=FieldOperators.For(m);
            var field=a?.Field;
            if(VcsFortification.Is(field)){VcsFortification.Tick(m,d,a);return;}
            if(d.Fort!=null)VcsFortification.Release(d);
            if(d.Mount!=field||a==null||!field||!field.Turret||!a.Ready||a.Slot!=0||
               a.Returning||field.Kind==3||field.Vehicle.HQ.Value!=m.Owner.Vehicle.HQ.Value||
               !field.Vehicle.IsServer||!field.CanFire||m.Owner.HoldFire)
            {
                Release(d);VcsLauncher.Release(m);
                if(a==null||!field||!a.Ready||a.Slot!=0||a.Returning||field.Kind==3||!field.Turret||
                    field.Vehicle.HQ.Value!=m.Owner.Vehicle.HQ.Value||!field.Vehicle.IsServer||
                    !field.CanFire||m.Owner.HoldFire)return;
            }
            if(!d.Mount)
            {
                if(manual.ContainsKey(field.Turret))return;
                d.Mount=field;manual.Add(field.Turret,d);
                if(field.Gun){CombatSafety.ReleaseTrigger(field.Gun);field.Gun.SetTarget(null);}
                F.Set<Unit>(field.Turret,"target",null);
                d.ReadyAt=Time.time+.3f;
            }
            var dir=Direction(d);
            field.Turret.SetVector(dir);
            if(field.Kind==2)
            {
                if(!Eye(m,out var eye))eye=m.Part.transform.position+Vector3.up*1.4f;
                VcsBore.Launch(field,m,d,eye,dir);
                return;
            }
            var gun=field.Gun;
            if(!gun)return;
            var station=F.Get<WeaponStation>(gun,"weaponStation")??field.Turret.GetWeaponStation();
            var muzzle=F.Get<Transform[]>(gun,"muzzles");
            if(station==null||!d.Input.Fire||Time.time<d.ReadyAt||muzzle==null||muzzle.Length==0||
                !muzzle[0]||Vector3.Angle(dir,muzzle[0].forward)>2.0f||gun.GetAmmoLoaded()<=0||
                gun.GetReloadProgress()>0||!VcsBore.Clear(d))
            {CombatSafety.ReleaseTrigger(gun);return;}
            gun.Safety=false;
            gun.Fire(field.Vehicle,null,Vector3.zero,station,default);
        }
        [HarmonyPatch(typeof(Gun),"SpawnBullet")]
        static class PlayerStation
        {
            static void Prefix(Gun __instance,out float? __state)
            {
                __state=null;
                if(VcsFortification.Driver(__instance) is VcsMotor.Drive op)
                {
                    __state=F.Get<float>(__instance,"bulletSpread");
                    F.Set(__instance,"bulletSpread",__state.Value*VcsMotor.PlayerSpread(op));
                    return;
                }
                if(manual.Count==0)return;
                var field=FieldWeapon.ForStation(__instance.attachedUnit);
                if(!field||field.Gun!=__instance||!field.Turret||
                    !manual.TryGetValue(field.Turret,out var d)||!d.Input.Fire)return;
                __state=F.Get<float>(__instance,"bulletSpread");
                F.Set(__instance,"bulletSpread",__state.Value*VcsMotor.PlayerSpread(d));
            }
            static void Finalizer(Gun __instance,float? __state)
            {
                if(__state.HasValue)F.Set(__instance,"bulletSpread",__state.Value);
            }
        }
        [HarmonyPostfix,HarmonyPatch(typeof(Gun),"SpawnBullet")]
        static void Discharged(Gun __instance)
        {
            if(VcsFortification.Driver(__instance) is VcsMotor.Drive op)
            {op.Shots++;op.PressUntil=0;return;}
            if(manual.Count==0)return;
            var f=FieldWeapon.ForStation(__instance.attachedUnit);
            if(f&&f.Gun==__instance&&f.Turret&&manual.TryGetValue(f.Turret,out var d))d.Shots++;
        }
    }
}
