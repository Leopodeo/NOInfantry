using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Catalogue-time policy only. Never refill or replace living squads when
    // settings change, and never modify native aircraft/vehicle definitions.
    internal static class CombatBalance
    {
        internal static readonly int[] Prices={150000,400000,100000,275000,250000,450000,500000,600000,850000,300000,1050000,550000,350000,1000000,200000,650000,450000,350000,250000,850000,750000,650000,15000,560000,320000,340000,32000,64000,82000,192000,75000,245000,205000,185000,55000,59000,68000,340000,250000,3500000,375000,1800000,575000};
        internal static readonly int[] Draft051Prices={14000,42000,10000,28000,24000,48000,52000,60000,88000,32000,110000,58000,38000,105000,26000,650000,450000,350000,250000,850000,750000,650000,15000,68000,36000,34000,4000,8000,14000,23000,12000,27000,24000,30000,6500,8500,8700,52000,250000,3500000,42000,1800000,65000};
        internal static string LastPresetBackup;
        internal static bool Agreed=>Enabled&&Plugin.BalanceRevision.Value>=2;
        internal static bool HasSettings(string text)=>!string.IsNullOrEmpty(text)&&Regex.IsMatch(text,@"(?m)^[ \t]*[A-Za-z0-9_][A-Za-z0-9_ .-]*[ \t]*=");
        internal static bool Enabled=>Plugin.RecommendedBalance!=null&&Plugin.RecommendedBalance.Value;
        internal static int SupportRounds(TeamSpec spec)=>spec.Key==Crockett.Key?1:SupportTeams.Cannon(spec)?25:
            spec.Key=="MORTAR"?Plugin.AirborneMortarRounds.Value:Plugin.MortarRounds.Value;
        internal static bool PreserveExisting(string text)
            =>!string.IsNullOrEmpty(text)&&!Regex.IsMatch(text,@"(?m)^\s*RecommendedCombatBalance\s*=")&&
              Regex.IsMatch(text,@"(?m)^[ \t]*[A-Za-z0-9_][A-Za-z0-9_ .-]*[ \t]*=");
        internal static bool PreserveExistingFile(string path)
        {return File.Exists(path)&&PreserveExisting(File.ReadAllText(path));}

        internal static ConfigEntryBase[] PresetEntries()=>new ConfigEntryBase[]{
            Plugin.RifleRange,Plugin.MGRange,Plugin.RifleMagazineSize,Plugin.RifleMagazines,Plugin.MGMagazineSize,Plugin.MGMagazines,
            Plugin.MortarRounds,Plugin.ATMissiles,Plugin.AAMissiles,Plugin.ShortATRounds,Plugin.AssaultRPGRounds,Plugin.ShortATRange,Plugin.ATRange,Plugin.AARange,
            Plugin.ParaCarbineMagazines,Plugin.ParaLMGBelts,Plugin.ParaGrenades,Plugin.ParaRockets,Plugin.ParaMissiles,Plugin.ParaCharges,Plugin.ParaGuidedRounds,
            Plugin.GroundGrenades,Plugin.GroundCharges,Plugin.HeavySniperMagazines,Plugin.MarksmanMagazines,Plugin.AirborneMortarRounds,
            Plugin.AirborneAT145Rounds,Plugin.CarbineRange,Plugin.LightMGRange,Plugin.SquadPriceMultiplier,Plugin.MarksmanRange,Plugin.LightGuidedRange
        };
        internal static void ApplyPreset(bool all=false)
        {
            var config=Plugin.Instance.Config;bool save=config.SaveOnConfigSet;config.SaveOnConfigSet=false;
            try
            {
                if(File.Exists(config.ConfigFilePath))
                {
                    var folder=Path.Combine(Path.GetDirectoryName(config.ConfigFilePath),"NOInfantryBackups");Directory.CreateDirectory(folder);
                    LastPresetBackup=Path.Combine(folder,"before-defaults-0.6.52-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"Z-"+Guid.NewGuid().ToString("N").Substring(0,8)+".cfg");
                    // BepInEx may have saved the one-shot checkbox already.
                    // Restoring this backup must never re-trigger the action.
                    var previous=Regex.Replace(File.ReadAllText(config.ConfigFilePath),@"(?m)^([ \t]*(?:ApplyRecommendedDefaults|ApplyAllAgreedDefaults)[ \t]*=).*$","$1 false");
                    File.WriteAllText(LastPresetBackup,previous);Plugin.Log.LogInfo("Before-preset configuration backup: "+LastPresetBackup);
                }
                var entries=all?config.Where(p=>p.Key.Section!="Compatibility").Select(p=>p.Value).ToArray():PresetEntries();
                foreach(var entry in entries)if(entry!=Plugin.ApplyBalancePreset&&entry!=Plugin.ApplyFullDefaults)entry.BoxedValue=entry.DefaultValue;
                Plugin.RecommendedBalance.Value=true;Plugin.BalanceRevision.Value=2;Plugin.ApplyBalancePreset.Value=false;Plugin.ApplyFullDefaults.Value=false;
            }
            finally{config.SaveOnConfigSet=save;}
            config.Save();
            TransportUI.Notice(all?"All agreed infantry defaults saved with a backup. Restart to apply catalogue changes.":"Agreed weapon balance saved with a backup. Restart to apply equipment and prices; other preferences retained.");
        }
        // Counts always include the loaded magazine in the recommended profile.
        private static void GunBudget(Gun gun,int size,int total)
        {
            size=Mathf.Max(1,size);int reserve=Mathf.Max(0,total-1);
            F.Set(gun,"magazineCapacity",size);F.Set(gun,"magazines",reserve);F.Set(gun,"maxMagazines",reserve);
            F.Set(gun,"bulletsLoaded",size);F.Set(gun,"startLoaded",true);F.Set(gun,"timeUntilReload",0f);gun.ammo=size*(reserve+1);
        }
        internal static void Apply(Squad squad)
        {
            if(!Enabled)return;
            bool airborne=ParachutePlan.Capable(squad.Spec);
            foreach(var member in squad.Members)
            {
                var gun=member.Weapon as Gun;
                if(gun!=null)
                {
                    var info=gun.info;string name=info.shortName;
                    if(AirDefense.HasCannon(squad.Spec,member.Role))GunBudget(gun,50,4);
                    else if(member.Role==Role.Mortar)GunBudget(gun,1,SupportRounds(squad.Spec));
                    else if(PrecisionWeapons.Twenty(squad.Spec.Key)&&member.Role==Role.Sniper)
                    {GunBudget(gun,3,Plugin.HeavySniperMagazines.Value);info.costPerRound=Economy.Dollars(70);}
                    else if(name=="7.62 DMR")
                    {GunBudget(gun,20,airborne?Plugin.ParaCarbineMagazines.Value:Plugin.MarksmanMagazines.Value);if(Agreed&&!airborne){var req=info.targetRequirements;req.maxRange=Plugin.MarksmanRange.Value;info.targetRequirements=req;}}
                    else if(name=="5.56 LMG")
                    {GunBudget(gun,60,Plugin.ParaLMGBelts.Value);var req=info.targetRequirements;req.maxRange=Plugin.LightMGRange.Value;info.targetRequirements=req;}
                    else if(name=="5.56")
                    {GunBudget(gun,30,Plugin.ParaCarbineMagazines.Value);var req=info.targetRequirements;req.maxRange=Plugin.CarbineRange.Value;info.targetRequirements=req;}
                    else if(member.Role==Role.MachineGun)GunBudget(gun,Plugin.MGMagazineSize.Value,Plugin.MGMagazines.Value);
                    else GunBudget(gun,Plugin.RifleMagazineSize.Value,Plugin.RifleMagazines.Value);
                }
                if(member.Secondary is DemolitionWeapon charge)
                    charge.SetCapacity(squad.Spec.Key=="GREEN_LIGHT"?1:airborne?Plugin.ParaCharges.Value:Plugin.GroundCharges.Value);
                else if(member.Secondary is Gun grenade&&member.Role==Role.Grenadier)
                    GunBudget(grenade,1,airborne?Plugin.ParaGrenades.Value:Plugin.GroundGrenades.Value);
                else if(member.Secondary is Gun rocket)
                    GunBudget(rocket,1,F.Get<int>(rocket,"magazines")+1);
                else if(member.Secondary is MissileLauncher missile)
                {
                    int count=LightGuidedLauncher.Is(missile)?Plugin.ParaGuidedRounds.Value:
                        member.Role==Role.Manpads?(airborne?Plugin.ParaMissiles.Value:Plugin.AAMissiles.Value):
                        airborne?Plugin.AirborneAT145Rounds.Value:Plugin.ATMissiles.Value;
                    missile.ammo=count;F.Set(missile,"maxAmmo",count);
                    if(Agreed&&LightGuidedLauncher.Is(missile)){var req=missile.info.targetRequirements;req.maxRange=Plugin.LightGuidedRange.Value;missile.info.targetRequirements=req;}
                }
            }
        }
        internal static string Equipment(Squad squad)
        {
            var groups=new Dictionary<string,int>();
            string key=squad.Spec.Key;
            if(FpvSquad.Supports(key))groups[key==FpvSquad.WingKey?"Kestrel":"FPV"]=FpvSquad.MaxFor(key);
            else if(key==GroundDroneLauncher.TeamKey)groups["Rail drone"]=1;
            foreach(var member in squad.Members)
                foreach(var weapon in new[]{member.Weapon,member.Secondary})
                {if(weapon?.info==null)continue;string name=weapon.info.shortName;int n;groups.TryGetValue(name,out n);groups[name]=n+1;}
            return string.Join(", ",groups.Select(p=>p.Value+"x "+p.Key).ToArray());
        }
        internal static string Summary(int index)
        {
            if(index<0||index>=Catalog.Specs.Length)return "";
            if(index>=Catalog.Definitions.Count)return Catalog.Specs[index].Description;
            var definition=Catalog.Definitions[index];var squad=definition.unitPrefab.GetComponent<Squad>();
            string capabilities=ParachutePlan.Capable(squad.Spec)?"HALO / HAHO":"Ground deployment";
            if(squad.Spec.HasMortar)capabilities+=" | HOLD by default";
            if(ReconGSR.Eligible(squad.Spec.Key))capabilities+=" | GSR";
            if(SFRescue.Capable(squad))capabilities+=" | Pilot rescue";
            return "$"+(definition.value*1000000f).ToString("N0",CultureInfo.InvariantCulture)+" | "+capabilities+"\n"+Equipment(squad);
        }
    }
}
