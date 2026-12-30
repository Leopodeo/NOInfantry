using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Identical binary under both profiles. No reference to VCSInfantry.
[BepInPlugin(Guid,"NO Infantry native definition comparison","1.0.0")]
[BepInDependency("leo.no.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class CatalogSnapshot:BaseUnityPlugin
{
    const string Guid="leo.vcs.catalogsnapshot";
    Harmony hooks;
    bool complete;
    int count,stations,extras,errors;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(CatalogSnapshot),nameof(CountOnly)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        foreach(var row in rows)row.Remove("mounts");
    }
    public Dictionary<string,object> AgenticState()=>new(){
        {"complete",complete},{"errors",errors},{"count",count},{"stations",stations},{"extras",extras}
    };
    void LateUpdate()
    {
        if(complete||hooks==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||
            !GameManager.GetLocalPlayer<Player>(out var player)||!player||!player.Aircraft||!Catalog.Ready)return;
        try
        {
            var e=Encyclopedia.i;
            for(int i=0;i<e.IndexLookup.Count;i++)
            {
                var id=e.IndexLookup[i];
                if(id.LookupIndex!=i)
                    throw new InvalidOperationException("Reverse lookup mismatch at "+i+" -> "+id.LookupIndex);
                string key=(id as UnityEngine.Object)?.name;
                int hash=0;
                if(id is UnitDefinition u)
                {
                    key=u.jsonKey;
                    if(u.unitPrefab&&u.unitPrefab.TryGetComponent<Mirage.NetworkIdentity>(out var network))
                        hash=network.PrefabHash;
                }
                else if(id is WeaponMount m)key=m.jsonKey;
                if(key=="LEO_FIELD_VCS_VR96"||key=="VCS_VR96_HEAT"||key?.StartsWith("LEO_INF_RCL_TEAM")==true)extras++;
                Logger.LogInfo("INF-INDEX|D|"+i+"|"+id.GetType().Name+"|"+key+"|"+hash);
                count++;
            }
            foreach(var d in e.aircraft)
            {
                if(!d||!d.unitPrefab||!d.unitPrefab.TryGetComponent<Aircraft>(out var a)||
                    !a.weaponManager||a.weaponManager.hardpointSets==null)continue;
                int n=0;
                foreach(var set in a.weaponManager.hardpointSets)
                {
                    var opts=set?.weaponOptions;
                    string options=opts==null?"null":string.Join(",",opts.Select(m=>m?((INetworkDefinition)m).LookupIndex:-1));
                    Logger.LogInfo("INF-INDEX|H|"+d.jsonKey+"|"+n+++"|"+options);
                    stations++;
                }
            }
            if(count<100||stations<30)throw new InvalidOperationException("Native catalog appears incomplete");
            Logger.LogInfo("INF-INDEX|END|"+count+"|"+stations+"|"+extras);
            complete=true;
        }
        catch(Exception ex){errors++;Logger.LogError(ex);}
    }
}
