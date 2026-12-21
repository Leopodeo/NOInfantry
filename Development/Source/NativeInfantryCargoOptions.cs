using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.SavedMission;
using TMPro;

namespace NOInfantry.Squads
{
    internal static class NativeInfantryCargoOptions
    {
        internal static bool Infantry(WeaponMount mount)
        {return mount!=null&&(mount.Troops||Catalog.InfantryMount(mount));}

        private static bool PlayerLoadoutBay(WeaponSelector row)
        {
            // The mission editor uses the other WeaponSelector initializer,
            // which has no aircraft. The custom menu uses hidden extra rows.
            var aircraft=F.Get<Aircraft>(row,"aircraft");
            return aircraft!=null&&Transport.Supported(aircraft.definition)&&
                !CargoConfiguration.Extra(F.Get<HardpointSet>(row,"hardpointSet"));
        }

        internal static void RestoreSavedManifest(Aircraft aircraft)
        {
            if(aircraft==null||!Transport.Supported(aircraft.definition))return;
            var presets=(IDictionary)AccessTools.Field(typeof(GameManager),"aircraftCustomization").GetValue(null);
            var preset=presets?[aircraft.definition];
            if(preset!=null)
            {
                var loadout=F.Get<Loadout>(preset,"loadout");
                MoveLegacySelections(aircraft,loadout);
                NormalizeSavedCargoSlots(aircraft,loadout);
            }
        }

        // A preset saved before fixed cargo slots may have fewer trailing rows.
        // Add only empty synthetic rows; never move or replace a native selection.
        internal static void NormalizeSavedCargoSlots(Aircraft aircraft,Loadout loadout)
        {
            if(aircraft==null||loadout==null)return;
            var sets=aircraft.weaponManager.hardpointSets;
            var mounts=loadout.WeaponSlots();
            if(mounts.Count>=sets.Length)return;
            for(int i=mounts.Count;i<sets.Length;i++)
                if(!CargoConfiguration.Extra(sets[i]))return;
            while(mounts.Count<sets.Length)mounts.Add(null);
        }
        internal static void MoveLegacySelections(Aircraft aircraft,Loadout loadout)
        {
            if(loadout==null)return;
            var sets=aircraft.weaponManager.hardpointSets;
            var mounts=loadout.WeaponSlots();
            List<WeaponMount> legacy=null;
            for(int i=0;i<sets.Length&&i<mounts.Count;i++)
            {
                if(CargoConfiguration.Extra(sets[i])||!Infantry(mounts[i]))continue;
                if(Catalog.InfantryMount(mounts[i]))
                {
                    if(legacy==null)legacy=new List<WeaponMount>();
                    legacy.Add(mounts[i]);
                }
                mounts[i]=null;
            }
            if(legacy==null)return;

            int index=0;
            for(int i=0;i<sets.Length&&index<legacy.Count;i++)
            {
                if(!CargoConfiguration.Extra(sets[i]))continue;
                if(i<mounts.Count&&mounts[i]!=null)continue;
                while(mounts.Count<=i)mounts.Add(null);
                mounts[i]=legacy[index++];
            }
        }

        [HarmonyPatch(typeof(WeaponSelector),"PopulateOptions")]
        private static class VisibleOptions
        {
            private static void Postfix(WeaponSelector __instance)
            {
                if(!PlayerLoadoutBay(__instance))return;
                var choices=F.Get<IList>(__instance,"dropdownOptions");
                var dropdown=F.Get<TMP_Dropdown>(__instance,"dropdown");
                int originalCount=choices.Count;
                // The native dropdown and its mount table use the same indices.
                for(int i=choices.Count-1;i>=0;i--)
                {
                    if(!Infantry(F.Get<WeaponMount>(choices[i],"Item2")))continue;
                    choices.RemoveAt(i);
                    dropdown.options.RemoveAt(i);
                }
                if(choices.Count!=originalCount)dropdown.RefreshShownValue();
            }
        }

        [HarmonyPatch(typeof(WeaponSelector),nameof(WeaponSelector.SetValue))]
        private static class VisibleSelection
        {
            private static void Prefix(WeaponSelector __instance,ref WeaponMount __0)
            {
                if(Infantry(__0)&&PlayerLoadoutBay(__instance))__0=null;
            }
        }
    }
}
