using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsRecoilless
    {
        internal static int Recipe { get; private set; }=-1;
        internal const int ConstructionCost=100;
        internal const float ConstructionTime=18f;
        static void RegisterProject()
        {
            if(Recipe>=0)return;
            Recipe=EngineerRecipes.Names.Length;
            Extend(typeof(EngineerRecipes),nameof(EngineerRecipes.Costs),ConstructionCost,Recipe);
            Extend(typeof(EngineerRecipes),nameof(EngineerRecipes.Seconds),ConstructionTime,Recipe);
            Extend(typeof(EngineerRecipes),nameof(EngineerRecipes.Names),"VR-96 Recoilless Rifle",Recipe);
        }

        // The core reserves recipe IDs from 7 onward for large buildings.
        // Our project has the light field carriage's footprint. Pass only
        // the footprint selector by reference, leaving the order itself alone.
        [HarmonyPrefix,HarmonyPatch(typeof(EngineeringWork),"ValidGunSite")]
        static void Footprint(ref int __4)
        {
            if(Recipe>=0&&__4==Recipe)__4=1;
        }

        // EngineeringWork already validates the commander, crew, range and
        // supplies, walks to the site, holds for the full timer, checks the
        // ground again and debits supplies only after a successful spawn.
        // Override only the prefab selection for the added project.
        [HarmonyPrefix,HarmonyPatch(typeof(FieldDefenses),"Spawn")]
        static bool Construct(int __0,Squad __1,Vector3 __2,ref Unit __result)
        {
            if(Recipe<0||__0!=Recipe-7)return true;
            __result=null;
            if(!__1||!__1.Server||!__1.Vehicle||__1.Vehicle.disabled||!Emplacement||
               !__1.TryGetComponent<EngineeringWork>(out var work)||work.recipe!=Recipe||
               work.ordered||SupportTeams.Materials(__1)<ConstructionCost)return false;
            var f=FieldEmplacements.Spawn(FieldKind,__1.Vehicle.HQ.Value as FactionHQ,__2,__1.transform.rotation);
            if(f){work.LastGun=f;__result=f.Vehicle;}
            return false;
        }
    }
}
