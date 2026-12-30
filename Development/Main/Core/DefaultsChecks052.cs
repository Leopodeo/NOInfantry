using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using BepInEx.Configuration;
using Newtonsoft.Json.Linq;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace NOInfantry.Squads
{
    internal static class DefaultsChecks052
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"defaults052.txt"),text+"\n");Plugin.Log.LogInfo("DEFAULTS052 "+text);}
        private static Squad Fresh(int type,FactionHQ hq,float y)
        {
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[type].unitPrefab,new Vector3(600+type*8,y+.2f,350).ToGlobalPosition(),Quaternion.identity,Vector3.zero,hq,"Default behavior052",1,true,null);
            UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);var squad=unit.GetComponent<Squad>();squad.Initialize();return squad;
        }
        private static void AgreedConfig()
        {
            var root=JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("NOINF_DEFAULTS052_JSON")));int count=0;
            foreach(var section in root.Properties())foreach(var key in ((JObject)section.Value).Properties())
            {
                var entry=Plugin.Instance.Config[new ConfigDefinition(section.Name,key.Name)];Check(entry!=null,"Missing "+section.Name+"/"+key.Name);
                if(key.Value.Type==JTokenType.Boolean)Check((bool)entry.BoxedValue==(bool)key.Value,"Wrong boolean "+key.Name);
                else Check(Math.Abs(Convert.ToDouble(entry.BoxedValue)-(double)key.Value)<.0001,"Wrong value "+key.Name+"="+entry.BoxedValue+" expected="+key.Value);
                count++;
            }
            Record("PASS "+count+" independent agreed config assertions on actual BepInEx bindings.");
        }
        internal static async UniTask Run(Player player,FactionHQ own,float y)
        {
            bool upgrade=Environment.GetCommandLineArgs().Contains("--infantry-upgrade-defaults052");
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"defaults052.txt"),"Actual config initialization, native15-team equipment and cargo UI; upgrade="+upgrade+"\n");
            if(upgrade)
            {
                Check(!CombatBalance.Enabled&&Plugin.BalanceRevision.Value==1&&Plugin.DefaultDoorMode.Value==-1,"Old configuration silently opted into new profile/doors");
                Check(Plugin.TarantulaSeats.Value==50&&Plugin.IbisSeats.Value==36&&Plugin.PickupRadius.Value==100&&Plugin.F6LowUI.Value&&!Plugin.SARFieldRescueDefault.Value,"Saved capacities/UI/rescue defaults overwritten");
                Check(Plugin.RifleMagazines.Value==7&&Plugin.MGRange.Value==900&&Plugin.MortarRange.Value==2000&&Plugin.InfantrySlopeLimit.Value==36&&Plugin.GunTracerEveryNRounds.Value==3&&Mathf.Approximately(Plugin.GunTracerSize.Value,.22f),"Old default-like explicit choices were migrated");
                Check(!Plugin.NavigationDiagnostics.Value&&!Plugin.RocketFireDebug.Value&&!Plugin.MortarDebug.Value,"Saved logging choices overwritten");
                Record("PASS old config auto-preserves profile, price semantics, capacity/UI/rescue, weapon counts and explicit old-default-like range/slope/tracer/logging choices.");
            }
            else{Check(CombatBalance.Agreed,"New/restarted config did not use agreed profile");AgreedConfig();}
            await BalanceChecks051.Run(player,own,y);
            var teams=Squad.Live.Where(s=>s!=null&&s.Vehicle.HQ.Value==own).ToArray();
            if(!upgrade)
            {
                var standard=teams.First(s=>s.SpecIndex==6);var airborne=teams.First(s=>s.SpecIndex==10);
                Check(standard.Members.Single(m=>m.Role==Role.Sniper).Weapon.info.targetRequirements.maxRange==1500,"Embedded DMR range remained hardcoded1400");
                Check(airborne.Members.Where(m=>LightGuidedLauncher.Is(m.Secondary)).All(m=>m.Secondary.info.targetRequirements.maxRange==300),"L-ATGM range remained900");
                Check(airborne.Members.Where(m=>m.Weapon.info.shortName=="7.62 DMR").All(m=>m.Weapon.GetFullAmmo()==80),"Airborne DMR inventory incorrect");
                Check(airborne.Members.Where(m=>m.Weapon.info.shortName=="5.56").All(m=>m.Weapon.GetFullAmmo()==120),"Airborne carbine inventory incorrect");
                Check(teams.First(s=>s.SpecIndex==5).Members.Single(m=>m.Role==Role.Mortar).Weapon.GetFullAmmo()==20&&teams.First(s=>s.SpecIndex==12).Members.Single(m=>m.Role==Role.Mortar).Weapon.GetFullAmmo()==40,"Mortar ammunition incorrect");
                // The inventory fixture deliberately issues HOLD, which also
                // cancels rescue. Check startup policy on fresh unordered units.
                var sar=Fresh(14,own,y);var sf=Fresh(8,own,y);var mortar=Fresh(12,own,y);var regular=Fresh(6,own,y);
                Check(sar.AutoRescue&&sar.FieldRescueCredit&&!sf.AutoRescue&&!sf.FieldRescueCredit,"SAR-only instant rescue defaults incorrect");
                Check(!mortar.AutonomousObjectives&&mortar.MortarAutomatic&&regular.AutonomousObjectives,"Ground objective/mortar defaults incorrect");
                foreach(var squad in new[]{sar,sf,mortar,regular})NavigationPolicy.Hold(squad);
                Record("PASS live embedded/airborne ranges, airborne80/120 ammo, ground40/airborne20 shells and SAR-only instant rescue defaults.");
            }
            // Actual native-styled retained UI, invoking callbacks after sorting.
            var owner=new GameObject("Cargo ordering052 fixture");var f6=NativeTransportView.Build(owner.transform,()=>{},_=>{},()=>{});
            int changed=-1;var cargo=NativeCargoView.Build(owner.transform,f6.CanvasObject.GetComponent<Canvas>(),f6.Navigation,f6.Policy,f6.Root.GetComponentInChildren<Image>(true),(index,delta)=>changed=index,()=>{},()=>{},()=>{},_=>{});
            cargo.Root.SetActive(true);f6.Root.SetActive(false);Canvas.ForceUpdateCanvases();
            var rows=cargo.PlusButtons.Where(b=>b!=null).OrderBy(b=>b.transform.parent.GetSiblingIndex()).Select(b=>Array.IndexOf(cargo.PlusButtons,b)).ToArray();
            Check(rows.SequenceEqual(new[]{6,0,7,15,16,1,2,3,12,20,22,18,21,4,9,8,14,10,13,19,17,5,11}),"Actual cargo row hierarchy order wrong");
            cargo.PlusButtons[0].onClick.Invoke();Check(changed==0,"Sorted rifle button changed a different native index");
            cargo.PlusButtons[6].onClick.Invoke();Check(changed==6,"Sorted standard button changed a different index");
            cargo.PlusButtons[11].onClick.Invoke();Check(changed==11,"Airborne team row lost AA preset identity");
            if(!upgrade)await CargoStyleChecks.Capture(f6.CanvasObject.GetComponent<Canvas>(),"cargo-order052.png");
            cargo.Destroy();f6.Destroy();UnityEngine.Object.Destroy(owner);
            Record("PASS actual retained cargo hierarchy grouped/sorted, rifle/standard callbacks retain native IDs and airborne support switch still selects index11.");
            if(upgrade)
            {
                var original=teams.SelectMany(s=>s.Members).SelectMany(m=>new[]{m.Weapon,m.Secondary}).Where(w=>w!=null).ToDictionary(w=>w,w=>w.GetAmmoTotal());
                bool save=Plugin.Instance.Config.SaveOnConfigSet;Plugin.Instance.Config.SaveOnConfigSet=false;
                try{Plugin.RecommendedBalance.Value=true;Check(CombatBalance.Agreed,"Explicit profile toggle selected the old draft instead of agreed balance");Plugin.RecommendedBalance.Value=false;Plugin.BalanceRevision.Value=1;}
                finally{Plugin.Instance.Config.SaveOnConfigSet=save;}
                Plugin.ApplyFullDefaults.Value=true;AgreedConfig();
                Check(original.All(p=>p.Key.GetAmmoTotal()==p.Value),"Applying settings refilled or rebuilt existing soldiers");
                var backup=File.ReadAllText(CombatBalance.LastPresetBackup);Check(backup.Contains("ApplyAllAgreedDefaults = false")&&backup.Contains("MortarRange = 2000"),"Backup lost old values or retained action trigger");
                File.Copy(Plugin.Instance.Config.ConfigFilePath,Path.Combine(BepInEx.Paths.GameRootPath,"adopted-defaults052.cfg"),true);
                Record("PASS explicit full-defaults adoption backed up old values, reset both action flags, retained living ammunition and saved restart fixture.");
            }
        }
    }
}
