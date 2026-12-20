using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class BalanceChecks051
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"balance051.txt"),text+"\n");Plugin.Log.LogInfo("BALANCE051 "+text);}
        internal static void Configure(bool legacy)
        {
            var config=Plugin.RecommendedBalance.ConfigFile;bool save=config.SaveOnConfigSet;config.SaveOnConfigSet=false;
            try
            {
                foreach(var entry in CombatBalance.PresetEntries())entry.BoxedValue=entry.DefaultValue;
                Plugin.RecommendedBalance.Value=!legacy;Plugin.BalanceRevision.Value=legacy?1:2;Plugin.ApplyBalancePreset.Value=false;
                if(legacy){Plugin.ATMissiles.Value=4;Plugin.MGRange.Value=900;Plugin.AssaultRPGRounds.Value=12;Plugin.RifleMagazines.Value=7;Plugin.MGMagazines.Value=5;}
            }
            finally{config.SaveOnConfigSet=save;}
        }
        private static Squad Spawn(int i,Vector3 at,FactionHQ hq)
        {
            var v=Spawner.i.SpawnVehicle(Catalog.Definitions[i].unitPrefab,at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,hq,"Balance051 "+i,1,true,null);
            UnitRegistry.persistentUnitLookup[v.persistentID]=new PersistentUnit(v,v.persistentID);var s=v.GetComponent<Squad>();s.Initialize();NavigationPolicy.Hold(s);
            foreach(var m in s.Members){m.Turret.enabled=false;m.Weapon.Safety=true;if(m.Secondary!=null){m.SecondaryTurret.enabled=false;m.Secondary.Safety=true;}}
            return s;
        }
        internal static async UniTask Run(Player player,FactionHQ own,float y)
        {
            bool balanced=CombatBalance.Enabled;
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"balance051.txt"),"Native spawned catalogue, ammunition capacities, rearm and opt-in profile. Recommended="+balanced+"\n");
            Check(CombatBalance.PreserveExisting("[Weapons]\nRifleMagazines = 9\n")&&
                 CombatBalance.PreserveExisting("[Transport]\nTarantulaSeats = 50\n")&&
                 !CombatBalance.PreserveExisting("[Combat Balance]\nRecommendedCombatBalance = false\n[Weapons]\nRifleMagazines = 9")&&
                 !CombatBalance.PreserveExisting(""),"Existing/fresh/explicit profile migration detection changed");
            var nativePrices=Encyclopedia.i.vehicles.Where(d=>!Catalog.Is(d)).ToDictionary(d=>d,d=>d.value);
            var aircraftPrices=Encyclopedia.i.aircraft.ToDictionary(d=>d,d=>d.value);
            var sizes=new[]{6,4,3,2,4,5,8,8,8,2,10,5,4,6,3};var teams=new List<Squad>();
            for(int i=0;i<15;i++)teams.Add(Spawn(i,new Vector3((i%5)*90-300,y+.2f,(i/5)*90-300),own));
            await UniTask.Delay(180);
            for(int i=0;i<teams.Count;i++)
            {
                var s=teams[i];Check(s.Members.Length==sizes[i]&&s.Vehicle.GetComponent<Mirage.NetworkIdentity>().PrefabHash==1280198240+i,"Existing identity/count changed "+s.Spec.Key);
                Check(Catalog.CargoMounts[i].info.costPerRound==s.Vehicle.definition.value,"Cargo and ground squad price differ");
                foreach(var m in s.Members)
                    foreach(var w in new[]{m.Weapon,m.Secondary})
                    {
                        if(w==null)continue;Check(w.GetAmmoTotal()>0||w is DemolitionWeapon&&w.GetFullAmmo()==0,"Spawned empty equipment "+s.Spec.Key+" "+w.info.shortName);
                        Check(w.GetAmmoTotal()==w.GetFullAmmo(),"Native Awake lost or added ammunition "+s.Spec.Key+" "+w.info.shortName+": "+w.GetAmmoTotal()+"/"+w.GetFullAmmo());
                    }
                Record(s.Spec.Key+" $"+(s.Vehicle.definition.value*1000000f).ToString("F0")+" "+string.Join("; ",s.Members.Select(m=>m.Weapon.info.shortName+":"+m.Weapon.GetFullAmmo()+(m.Secondary==null?"":" + "+m.Secondary.info.shortName+":"+m.Secondary.GetFullAmmo()))));
            }
            var standard=teams[6];var rifle=(Gun)standard.Members.First(m=>m.Role==Role.Rifle).Weapon;var mg=(Gun)standard.Members.First(m=>m.Role==Role.MachineGun).Weapon;
            Check(rifle.GetFullAmmo()==30*(Plugin.RifleMagazines.Value+(balanced?0:1))&&mg.GetFullAmmo()==100*(Plugin.MGMagazines.Value+(balanced?0:1)),"Loaded-plus-reserve semantics are wrong");
            var sniper=(Gun)teams[9].Members.First(m=>m.Role==Role.Sniper).Weapon;
            Check(!balanced||sniper.GetFullAmmo()==30&&F.Get<int>(sniper,"magazineCapacity")==5&&sniper.info.targetRequirements.maxRange==2700,"Dedicated heavy sniper lost its limited 5-round magazines or range");
            var assault=teams[7];var para=teams[10];var mortar=teams[5];
            Check(assault.Members.Count(m=>m.Secondary is Gun&&m.Role==Role.AntiTank)==1,"Assault RPG specialist count changed");
            if(balanced)
            {
                Check(assault.Members.Single(m=>m.Role==Role.Grenadier).Secondary.GetFullAmmo()==Plugin.GroundGrenades.Value&&assault.Members.Single(m=>m.Role==Role.Demolition).Secondary.GetFullAmmo()==Plugin.GroundCharges.Value,"Ground support inventory wrong");
                Check(para.Members.Single(m=>m.Role==Role.Grenadier).Secondary.GetFullAmmo()==Plugin.ParaGrenades.Value&&para.Members.Single(m=>m.Role==Role.Demolition).Secondary.GetFullAmmo()==Plugin.ParaCharges.Value,"Airborne support inventory wrong");
                Check(mortar.Members.Single(m=>m.Role==Role.Mortar).Weapon.GetFullAmmo()==Plugin.AirborneMortarRounds.Value&&teams[12].Members.Single(m=>m.Role==Role.Mortar).Weapon.GetFullAmmo()==Plugin.MortarRounds.Value,"Ground/airborne mortar inventories not separated");
                Check(teams[11].Members.Single(m=>m.Role==Role.MachineGun).Weapon.GetFullAmmo()==200,"AA cannon did not retain200 rounds");
                Check(teams[1].Members.Count(m=>m.Secondary.info.shortName=="AT-145")==2&&teams[1].Members.Count(m=>m.Secondary.info.shortName=="RPG")==2,"AT squad loadout changed");
            }
            // Genuine native rearm uses real loaded/reserve bookkeeping. No
            // helper supplies replacement rounds or recreates a living unit.
            foreach(var w in teams.SelectMany(s=>s.Members).SelectMany(m=>new[]{m.Weapon,m.Secondary}).Where(w=>w!=null).Distinct())
            {
                int capacity=w.GetFullAmmo();var station=F.Get<WeaponStation>(w,"weaponStation");Check(station!=null,"Unregistered native weapon");
                if(w is Gun gun){F.Set(gun,"bulletsLoaded",0);F.Set(gun,"magazines",0);F.Set(gun,"timeUntilReload",0f);gun.ammo=0;}
                else w.ammo=0;
                w.Rearm(capacity,station);station.AccountAmmo();
                Check(w.GetAmmoTotal()==capacity&&(!(w is Gun g)||SquadSupply.GunAmmo(g)==capacity),"Native rearm differs from the profile capacity for "+w.info.shortName);
            }
            Record("PASS native full rearm for every primary/secondary type and both mortar teams; actual inventory equals declared finite capacity.");
            var optional=Spawn(7,new Vector3(280,y+.2f,180),own);var before=optional.Members.SelectMany(m=>new[]{m.Weapon,m.Secondary}).Where(w=>w!=null).ToDictionary(w=>w,w=>w.GetFullAmmo());
            ParachuteKit.Equip(optional);ParachuteKit.Equip(optional);
            foreach(var pair in before)Check(pair.Key.GetFullAmmo()<=pair.Value/2&&pair.Key.GetAmmoTotal()<=pair.Value/2,"Optional kit did not halve a weapon/charge, or refilled it");
            var natural=teams[10];var naturalAmmo=natural.Members.Select(m=>m.Weapon.GetFullAmmo()).ToArray();ParachuteKit.Equip(natural);Check(natural.Members.Select(m=>m.Weapon.GetFullAmmo()).SequenceEqual(naturalAmmo),"Natural paratroopers got the optional-kit penalty");
            Check(nativePrices.All(p=>Mathf.Approximately(p.Key.value,p.Value))&&aircraftPrices.All(p=>Mathf.Approximately(p.Key.value,p.Value)),"Balance changed another vehicle/aircraft price");
            if(balanced&&!Environment.GetCommandLineArgs().Any(a=>a.Contains("defaults052")))
            {
                int seats=Plugin.TarantulaSeats.Value;float corridor=Plugin.RoadCorridor.Value;bool field=Plugin.SARFieldRescueDefault.Value;
                var configPath=Plugin.Instance.Config.ConfigFilePath;var previous=File.ReadAllBytes(configPath);
                try
                {
                    Plugin.ATMissiles.Value=7;Plugin.ApplyBalancePreset.Value=true;
                    Check(Plugin.RecommendedBalance.Value&&!Plugin.ApplyBalancePreset.Value&&Plugin.ATMissiles.Value==(CombatBalance.Agreed?4:2)&&Plugin.TarantulaSeats.Value==seats&&Plugin.RoadCorridor.Value==corridor&&Plugin.SARFieldRescueDefault.Value==field,"F1 preset reset unrelated preferences or failed to adopt defaults");
                    Check(File.Exists(CombatBalance.LastPresetBackup)&&File.ReadAllText(CombatBalance.LastPresetBackup).Contains("ApplyRecommendedDefaults = false"),"Preset backup would repeat the action on restore");
                }
                finally{File.WriteAllBytes(configPath,previous);}
            }
            Record("PASS stable15 squad identities/compositions, price parity, native ammo initialization/rearm, optional half-ammo including charges, natural airborne exemption, unrelated native price invariance and explicit preset scope. Battlefield balance and remote acceptance remain open.");
        }
    }
}
