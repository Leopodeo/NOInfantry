using HarmonyLib;

namespace NOInfantry.Squads
{
    // Do not hide the aircraft from the faction or invalidate a visible
    // optical gun track. Eligibility is a property of the selected store.
    internal static class FpvDefence
    {
        static bool NeedsSensor(Weapon weapon)=>weapon&&weapon.info&&
            (weapon.info.targetRequirements.minIR>0||weapon.info.targetRequirements.minRadar>0);
        internal static bool Blocked(Weapon weapon,Unit candidate)
        {
            if(!ReconDroneAirframe.IsFpv(candidate)||!weapon)return false;
            if(NeedsSensor(weapon))return true;
            if(!(weapon is MissileLauncher l))return false;
            if(l.attachedUnit&&l.attachedUnit.definition is VehicleDefinition hull&&hull.vehicleType==VehicleType.R_SAM)return true;
            var prefab=l.missile?l.missile.unitPrefab:null;
            return prefab&&(prefab.GetComponent<IRSeeker>()||prefab.GetComponent<ARHSeeker>()||
                prefab.GetComponent<SARHSeeker>()||prefab.GetComponent<ARMSeeker>());
        }
        [HarmonyPatch(typeof(CombatAI),"AnalyzeTarget")]
        static class Allocation
        {
            static bool Prefix(WeaponStation __0,TrackingInfo __2,ref OpportunityThreat __result)
            {
                if(__0?.Weapons==null||__0.Weapons.Count==0||
                   !(__0.Weapons[0] is MissileLauncher)&&!NeedsSensor(__0.Weapons[0])||
                   __2==null||!__2.TryGetUnit(out var unit)||!Blocked(__0.Weapons[0],unit))return true;
                __result=default;
                return false;
            }
        }
        [HarmonyPatch(typeof(MissileLauncher),"Fire")]
        static class Firing
        {
            static bool Prefix(MissileLauncher __instance,Unit __1)=>!Blocked(__instance,__1);
        }
        [HarmonyPatch(typeof(Missile),"SetTarget")]
        static class Handoff
        {
            static bool Prefix(Unit __0,MissileSeeker ___seeker)
                =>!ReconDroneAirframe.IsFpv(__0)||!(___seeker is IRSeeker||___seeker is SARHSeeker||
                    ___seeker is ARHSeeker||___seeker is ARMSeeker);
        }
        [HarmonyPatch(typeof(SARHSeeker),"GetTrackingStrength")]
        static class Illumination
        {
            static bool Prefix(Unit __0,ref float __result)
            {
                if(!ReconDroneAirframe.IsFpv(__0))return true;
                __result=0;return false;
            }
        }
    }
}
