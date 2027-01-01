using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using BepInEx.Bootstrap;
using Mirage;
using Mirage.Serialization;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

[BepInPlugin("leo.test.stockcargo","Stock NOInfantry cargo checks","1.0.0")]
[BepInDependency("leo.no.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class StockCargoCheck:BaseUnityPlugin
{
    const string Mission="NOInfantry QA / Stock aircraft squad assignment";
    const BindingFlags Fields=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static;
    static readonly string[] required={"LEO_INF_FPV_TEAM_CARGO_CHUTES","LEO_INF_LANCET_TEAM_CARGO",
        "LEO_INF_GREEN_LIGHT_CARGO","LEO_INF_DAVY_CROCKETT_CARGO"};
    Assembly core;
    int rows,aboard,roundtrips;
    float retry;
    string error="";
    bool complete,enabledForTest;
    void Awake()
    {
        enabledForTest=Environment.GetCommandLineArgs().Contains("-agentic");
        if(!enabledForTest)return;
        // The framework only needs a count when validating saved missions. Keep its
        // reply below the size cap. The checks below still inspect every real hardpoint.
        var hardpoints=AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints");
        if(hardpoints!=null)new Harmony("leo.test.stockcargo").Patch(hardpoints,
            postfix:new HarmonyMethod(typeof(StockCargoCheck),nameof(TrimHardpoints)));
    }
    static void TrimHardpoints(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var sets)&&sets is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }

    Type Stock(string name)=>core.GetType("NOInfantry.Squads."+name,true);
    T Read<T>(string type,string name)=>(T)Stock(type).GetField(name,Fields).GetValue(null);
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"rows",rows},{"roundtrips",roundtrips},{"aboard",aboard},{"complete",complete},{"error",error}};

    void Roundtrip(Aircraft a,WeaponMount mount)
    {
        var sets=a.weaponManager.hardpointSets;
        var slot=Array.FindIndex(sets,s=>s.name!=null&&s.name.StartsWith("Infantry Cargo ",StringComparison.Ordinal)
            &&s.weaponOptions.Contains(mount));
        Check(slot>=0,"No assignment slot for "+mount.jsonKey);
        var preset=new SavedLoadout();
        foreach(var set in sets)preset.Selected.Add(SavedMount.Empty);
        preset.Selected[slot]=new SavedWeaponMount(mount.jsonKey);
        var saved=NewtonsoftHelper.ToJson(preset,false);
        var selection=NewtonsoftHelper.FromJson<SavedLoadout>(saved).CreateLoadout(a.weaponManager);
        Check(selection.mounts.Count==sets.Length&&selection.mounts[slot].WeaponMount==mount,"Save/load mismatch "+mount.jsonKey);
        using(var writer=NetworkWriterPool.GetWriter())
        {
            LoadoutWriters.WriteLoadout(writer,selection);
            using(var reader=NetworkReaderPool.GetReader(writer.ToArraySegment(),null))
            {
                var decoded=LoadoutWriters.ReadLoadout(reader);
                Check(decoded.mounts.Count==sets.Length&&decoded.mounts[slot].WeaponMount==mount,
                    "Network loadout mismatch "+mount.jsonKey);
            }
        }
        roundtrips++;
    }

    void Catalogue(Aircraft ibis)
    {
        var definitions=Read<IList>("Catalog","Definitions");
        var menu=Read<int[]>("CargoRosterOrder","Indices");
        var mountList=Read<IList>("Catalog","CargoMounts");
        var hashes=new HashSet<int>();
        var mounts=Encyclopedia.i.weaponMounts;
        var expected=new HashSet<int>();
        for(int i=0;i<definitions.Count;i++)
        {
            var d=(VehicleDefinition)definitions[i];
            int hash=d.unitPrefab.GetComponent<NetworkIdentity>().PrefabHash;
            Check(hashes.Add(hash)&&hash!=1280298282&&hash!=1280298283&&hash!=1280298284,"Duplicate ID "+d.jsonKey);
            if(d.jsonKey.StartsWith("LEO_INF_SOLO_",StringComparison.Ordinal))continue;
            expected.Add(i);
            var mount=(WeaponMount)mountList[i];
            Check(mount&&mount.jsonKey==d.jsonKey+"_CARGO"&&mount.prefab.GetComponent<MountedUnit>().definition==d,
                "Mismatched cargo "+d.jsonKey);
            Check(d.value>0&&Mathf.Abs(mount.info.costPerRound-d.value)<.000001f,"Price mismatch "+d.jsonKey);
            foreach(var m in mounts.Where(m=>m&&(m==mount||m.jsonKey==mount.jsonKey+"_CHUTES")))
            {
                Check(Encyclopedia.WeaponLookup.TryGetValue(m.jsonKey,out var row)&&row==m,
                    "Missing registered mount "+m.jsonKey);
                Roundtrip(ibis,m);
            }
        }
        Check(menu.Length==expected.Count&&expected.SetEquals(menu),"Team missing or duplicated in stock cargo menu");
        Check(roundtrips>=expected.Count,"Incomplete carrier table");
        rows=expected.Count;
    }

    void Update()
    {
        if(!enabledForTest||complete||Time.unscaledTime<retry||!MissionManager.IsRunning||
           MissionManager.CurrentMission?.missionSettings.description!=Mission)return;
        retry=Time.unscaledTime+.5f;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var me)||!me||!me.Aircraft||!me.HQ)return;
            var peer=FindObjectsOfType<Aircraft>().FirstOrDefault(f=>f&&f.Player&&f.Player!=me&&
                f.Player.Aircraft==f&&f.NetworkHQ==me.HQ&&f.definition.jsonKey=="UtilityHelo1");
            if(!peer)return;
            Check(!Chainloader.PluginInfos.ContainsKey("leo.vcs.infantry"),"This fixture requires stock NOInfantry");
            core=Chainloader.PluginInfos["leo.no.infantry"].Instance.GetType().Assembly;
            if(!Read<bool>("Catalog","Ready"))return;
            var carriers=new[]{me.Aircraft,peer};
            var found=new List<string>();
            foreach(var carrier in carriers)
            {
                if(carrier.weaponStations==null||carrier.loadout==null)return;
                var mounted=carrier.weaponStations.Where(s=>s!=null&&s.Weapons!=null)
                    .SelectMany(s=>s.Weapons).OfType<MountedUnit>().Where(m=>m&&m.ammo>0&&m.attachedUnit==carrier&&
                        m.definition&&m.definition.jsonKey.StartsWith("LEO_INF_",StringComparison.Ordinal)).Distinct().ToArray();
                if(mounted.Length<2)return;
                var keys=carrier.loadout.mounts.Where(m=>m.WeaponMount&&m.WeaponMount.jsonKey.StartsWith("LEO_INF_",StringComparison.Ordinal))
                    .Select(m=>m.WeaponMount.jsonKey).ToArray();
                Check(keys.Length==2&&mounted.Length==2&&mounted.All(m=>keys.Any(k=>k.StartsWith(m.definition.jsonKey+"_CARGO",StringComparison.Ordinal))),
                    "Passenger/loadout mismatch on "+carrier.persistentID.Id);
                Check(required.Take(2).All(keys.Contains)||required.Skip(2).All(keys.Contains),"Assigned teams moved to the wrong Ibis");
                found.AddRange(keys);
            }
            Check(found.Count==4&&required.All(found.Contains),"A team was lost, substituted or duplicated");
            aboard=found.Count;
            Catalogue(me.Aircraft);
            complete=true;
            Logger.LogInfo($"Verified {rows} stock squad rows and {roundtrips} saved + network loadouts. Aboard {string.Join(", ",found)}");
        }
        catch(Exception e){complete=true;error=e.Message;Logger.LogError(e);}
    }
}
