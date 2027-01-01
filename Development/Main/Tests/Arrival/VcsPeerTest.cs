using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin(Guid,"BattleSpace rotor approach","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.arrival";

    Harmony hooks;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    void OnDestroy()=>hooks?.UnpatchSelf();
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        foreach(var row in rows)row.Remove("mounts");
    }
    Aircraft ride;
    bool ready,rope,delivered,sawPlan;
    int alive;
    float start,enter=-1,near=-1,valid=-1,error=1e5f,peakSlip,bank;
    Vector3 delta,velocity;
    string pilot="",problem="";
    float neutral=-1,hcmd,gate;
    static float Round(float x)=>Mathf.Round(x*100)/100f;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready&&sawPlan},{"time",Round(Time.time-start)},{"pilot",pilot},{"note",problem},
        {"r",Round(new Vector2(delta.x,delta.z).magnitude)},{"h",Round(delta.y)},{"x",Round(delta.x)},{"z",Round(delta.z)},
        {"agl",ride?Round(ride.radarAlt):0},{"v",Round(new Vector2(velocity.x,velocity.z).magnitude)},
        {"vy",Round(velocity.y)},{"rpm",ride?Round(ride.GetInputs().throttle):0},
        {"roll",ride?Round(Mathf.DeltaAngle(0,ride.transform.eulerAngles.z)):0},{"hdg",ride?Round(ride.transform.eulerAngles.y):0},
        {"neutral",Round(neutral)},{"cmd",Round(hcmd)},{"gate",Round(gate)},{"bank",Round(bank)},{"lateral",Round(peakSlip)},
        {"enter",Round(enter)},{"near",Round(near)},{"valid",Round(valid)},{"rope",rope},{"delivered",delivered},
        {"error",Round(error)},{"alive",alive},{"intact",ride&&!ride.disabled}
    };
    void LateUpdate()
    {
        if(!MissionManager.IsRunning||delivered||!NetworkManagerNuclearOption.IsLoaded||problem!="")return;
        try
        {
            if(!ready)
            {
                if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.Aircraft||!p.HQ)return;
                ride=FindObjectsOfType<Aircraft>().FirstOrDefault(a=>a&&a!=p.Aircraft&&a.HQ.Value==p.HQ&&Transport.SeatsUsed(a)>0);
                if(!ride)return;
                start=Time.time;ready=true;
            }
            if(!ride||ride.disabled){problem="lost";return;}
            var state=F.Get<PilotBaseState>(ride.pilots[0],"currentState");
            pilot=state?.GetType().Name??"none";
            if(state is InfantryTransportPilotState arrival)
            {
                sawPlan=true;
                neutral=F.Get<float>(arrival,"neutralCollective");
                hcmd=F.Get<float>(arrival,"hoverHeight");
                gate=F.Get<float>(arrival,"hookRange");
            }
            var site=new GlobalPosition(27877,139.35f,-19100);
            delta=ride.transform.position.ToGlobalPosition()-site;
            velocity=ride.rb.linearVelocity;
            float radius=new Vector2(delta.x,delta.z).magnitude;
            float t=Time.time-start;
            if(enter<0&&radius<=800)enter=t;
            if(near<0&&radius<=100)near=t;
            if(valid<0)
            {
                peakSlip=Mathf.Max(peakSlip,Mathf.Abs(delta.x));
                bank=Mathf.Max(bank,Mathf.Abs(Mathf.DeltaAngle(0,ride.transform.eulerAngles.z)));
            }
            if(radius>95f)return;
            foreach(var s in Squad.Live)
            {
                if(!s||!s.Initialized||s.Spec.Key!="RIFLE_SQUAD"||s.Vehicle.NetworkHQ!=ride.NetworkHQ)continue;
                rope|=s.Flight?.RopeMode==true&&s.Mode==SquadMode.Paradropping;
                if(!rope&&(!ride.IsLanded()||Transport.SeatsUsed(ride)>0))continue;
                if((s.Members[0].Part.transform.position-site.ToLocalPosition()).sqrMagnitude>10000f)continue;
                if(valid<0&&(rope||s.Mode==SquadMode.Ground||s.Mode==SquadMode.Deploying))
                {valid=t;error=radius;}
                if(s.Mode==SquadMode.Ground&&valid>=0){delivered=true;alive=s.AliveCount;}
            }
        }
        catch(Exception ex){problem=ex.ToString();Logger.LogError(ex);}
    }
}
