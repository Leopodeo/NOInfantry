using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Smoke affects observation, not collisions. In particular, never patch
    // ShotPath or the physics queries that a round uses after leaving the gun.
    [HarmonyPatch]
    internal static class VcsSmokeSight
    {
        [HarmonyPostfix,HarmonyPatch(typeof(Unit),"LineOfSight")]
        static void Observe(Unit __instance,Vector3 __0,ref bool __result)
        {
            if(__result&&VcsGrenades.HasSmoke&&__instance&&VcsGrenades.Blocked(__0,__instance.transform.position))
                __result=false;
        }

        static bool Direct(WeaponStation station)
            =>station!=null&&station.WeaponInfo&&station.WeaponInfo.targetRequirements.lineOfSight;

        [HarmonyPrefix,HarmonyPatch(typeof(Turret),"AssessTargetPriority")]
        static bool Acquire(Turret __instance,Unit __0,bool ___manual,WeaponStation[] ___weaponStations)
        {
            if(!VcsGrenades.HasSmoke||___manual||!__0||___weaponStations==null||___weaponStations.Length==0)return true;
            // A mixed mount can still select an indirect station. Check the
            // actual station separately at aim time.
            foreach(var station in ___weaponStations)if(!Direct(station))return true;
            return !VcsGrenades.Blocked(__instance.transform.position,RocketFireControl.TargetPoint(__0));
        }

        [HarmonyPrefix,HarmonyPatch(typeof(Turret),"AimTurret",new[]{typeof(WeaponStation)})]
        static bool Aim(WeaponStation __0,bool ___manual,Unit ___target,Transform ___elevationTransform,ref bool __result)
        {
            if(!VcsGrenades.HasSmoke||___manual||!___target||!___elevationTransform||!Direct(__0)||
                !VcsGrenades.Blocked(___elevationTransform.position,RocketFireControl.TargetPoint(___target)))return true;
            // A failed aim resets the native lock timer. Leave the existing
            // target and station alone so normal reacquisition can resume.
            if(__0.Weapons!=null)foreach(var weapon in __0.Weapons)
                if(weapon is Gun gun&&gun)CombatSafety.ReleaseTrigger(gun);
            __result=false;
            return false;
        }

        // Infantry also has firing paths outside Turret.FixedUpdate.
        [HarmonyPostfix,HarmonyPatch(typeof(Squad),"CanFire")]
        static void Soldier(Weapon __0,ref bool __result)
        {
            if(!__result||!VcsGrenades.HasSmoke||!__0||!__0.info||!__0.info.targetRequirements.lineOfSight)return;
            var m=InfantryTurretIndex.Shooter(__0);
            if(m==null||VcsMotor.Driver(m)!=null)return;
            // Occupants have a separate, exterior firing origin and can be
            // aiming at a different contact than the disabled ground turret.
            // UrbanWindowFire.Clear already tests that exact line below.
            if(m.Owner&&UrbanShelter.Inside(m.Owner,m.RuntimeIndex))return;
            var turret=m.Secondary==__0?m.SecondaryTurret:m.Turret;
            var target=turret?turret.GetTarget():null;
            if(target&&VcsGrenades.Blocked(__0.transform.position,RocketFireControl.TargetPoint(target)))__result=false;
        }

        [HarmonyPostfix,HarmonyPatch(typeof(UrbanWindowFire),"Clear")]
        static void Window(Vector3 __0,Vector3 __1,ref bool __result)
        {
            if(__result&&VcsGrenades.Blocked(__0,__1))__result=false;
        }
    }
}
