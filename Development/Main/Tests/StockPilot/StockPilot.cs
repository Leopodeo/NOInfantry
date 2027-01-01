using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin("leo.test.stockpilot","Stock NOInfantry pilot brief check","1.0.0")]
[BepInDependency("leo.no.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class StockPilotCheck:BaseUnityPlugin
{
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static;
    ConfigEntry<int> step;
    Harmony hooks;
    Type brief;
    Player user;
    Aircraft plane;
    object initialStation;
    bool ready,stock,received,replied,accepted,cleared,retained=true;
    int station=-1,errors;
    string weapon="",point="",error="";
    float stable,acceptedAt,nextLog;
    GlobalPosition initialPoint;

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"1 accept the host's named air support request");
        hooks=new Harmony("leo.test.stockpilot");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(StockPilotCheck),nameof(BriefCatalogue)));
    }
    void OnDestroy()=>hooks?.UnpatchSelf();
    static void BriefCatalogue(string type,Dictionary<string,object> __result)
    {
        // Keep only the real mounted ATGM option in the framework's diagnostic
        // sample. This leaves the native aircraft and loadout unchanged.
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var sets)||
           !(sets is List<Dictionary<string,object>> rows))return;
        foreach(var row in rows)
            if(row.TryGetValue("mounts",out var value)&&value is List<Dictionary<string,object>> mounts)
                mounts.RemoveAll(m=>!m.TryGetValue("key",out var key)||!Equals(key,"ATGM1_quad"));
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"stock",stock},{"received",received},{"replied",replied},{"accepted",accepted},
        {"cleared",cleared},{"retained",retained},{"station",station},{"weapon",weapon},{"point",point},
        {"errors",errors},{"error",error}
    };
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception e){errors++;error=e.GetBaseException().Message;Logger.LogError(e);}
    }
    static bool StockOnly()=>!Chainloader.PluginInfos.ContainsKey("leo.vcs.infantry")&&
        !AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="VCSInfantry");
    T Read<T>(string property)=>(T)brief.GetProperty(property,Flags).GetValue(null);
    object Station()=>AccessTools.Field(typeof(WeaponManager),"currentWeaponStation").GetValue(plane.weaponManager);
    void StartTrial()
    {
        if(!GameManager.GetLocalPlayer<Player>(out user)||!user?.Aircraft||!user.HQ||user.AircraftSpawnPending||
           !user.Aircraft.rb||!user.Aircraft.IsLanded()||user.Aircraft.rb.linearVelocity.sqrMagnitude>4f)
        {stable=0;return;}
        if(stable==0)stable=Time.unscaledTime;
        if(Time.unscaledTime-stable<1.6f)return;
        plane=user.Aircraft;
        if(plane.IsServer||plane.Player!=user||!plane.weaponManager||plane.weaponStations==null||
           !plane.weaponStations.Any(w=>w!=null&&w.Ammo>0&&w.WeaponInfo&&w.WeaponInfo.missile))return;
        stock=StockOnly();
        if(!stock)throw new Exception("Stock pilot must not load BattleSpace");
        var core=Chainloader.PluginInfos["leo.no.infantry"].Instance.GetType().Assembly;
        brief=core.GetType("NOInfantry.Squads.SupportBrief",true);
        initialStation=Station();ready=true;
    }
    void Frame()
    {
        if(!ready){StartTrial();return;}
        retained&=plane&&user&&user.Aircraft==plane&&plane.Player==user&&!plane.disabled&&
            !plane.HasEjected()&&Equals(initialStation,Station());
        bool offered=Read<bool>("HasOffer"),active=Read<bool>("PilotActive");
        if((offered||active)&&Read<bool>("Embedded"))throw new Exception("Offer unexpectedly forwarded through the extension");
        var args=new object[]{default(GlobalPosition)};
        bool marked=(bool)brief.GetMethod("PilotMark",Flags).Invoke(null,args);
        var pin=(GlobalPosition)args[0];
        if(offered&&!received)
        {
            if(active||!marked||Read<int>("PilotTargets")!=0||
               (uint)brief.GetMethod("PilotTarget",Flags).Invoke(null,new object[]{0})!=0)
                throw new Exception("Expected a single search area and a pending invitation");
            station=Read<int>("PilotWeapon");
            if((uint)station>=plane.weaponStations.Count)throw new Exception("Unknown requested station");
            var store=plane.weaponStations[station];
            if(store==null||!store.WeaponInfo||!store.WeaponInfo.missile||store.Ammo<=0)
                throw new Exception("Requested weapon is not aboard this Ibis");
            weapon=store.WeaponInfo.shortName;
            if(string.IsNullOrWhiteSpace(weapon))weapon=store.WeaponInfo.weaponName;
            initialPoint=pin;point=$"{pin.x:0.0}, {pin.y:0.0}, {pin.z:0.0}";
            var distance=Vector3.Distance(pin.ToLocalPosition(),plane.transform.position);
            if(!(distance>20&&distance<350&&Mathf.Abs(pin.y-139f)<20))
                throw new Exception("Marker outside the host's runway area");
            received=true;
        }
        if(step.Value==1&&!replied)
        {
            if(!received||!offered)throw new Exception("Offer vanished before response");
            replied=(bool)brief.GetMethod("Answer",Flags).Invoke(null,new object[]{true});
            if(!replied)throw new Exception("Stock reply was not submitted");
        }
        if(active)
        {
            if(!replied||offered||!marked||Read<int>("PilotWeapon")!=station||
               Read<int>("PilotTargets")!=0||(pin-initialPoint).sqrMagnitude>.25f)
                throw new Exception("Pilot approval changed the original station or mark");
            if(acceptedAt==0)acceptedAt=Time.unscaledTime;
            if(Time.unscaledTime-acceptedAt>=1.15f)accepted=stock&&retained;
        }
        if(accepted&&!offered&&!active&&!marked&&!cleared)
        {
            stock=StockOnly();
            cleared=stock&&retained&&Read<int>("PilotWeapon")==-1&&Read<int>("PilotTargets")==0;
        }
        if(Time.unscaledTime>=nextLog)
        {
            nextLog=Time.unscaledTime+2;
            Logger.LogInfo($"Stock pilot pending={offered} active={active} selected={weapon} pin={point} retained={retained} clean={cleared}");
        }
    }
}
