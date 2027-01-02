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
    string obstacle;
    GameObject fixture;
    void PlaceObstacle()
    {
        if(string.IsNullOrEmpty(obstacle)||fixture)return;
        // Only used by the blocked-strip and automatic confined regressions.
        bool wall=obstacle=="Wall";
        var pad=new GlobalPosition(27877,139.35f,-19100).ToLocalPosition();
        fixture=new GameObject("Arrival probe obstruction");
        int mask=PhysicsLayers.StaticsMask;
        for(int i=0;i<32;i++)if((mask&(1<<i))!=0){fixture.layer=i;break;}
        fixture.transform.position=pad+(wall?new Vector3(26,9,0):new Vector3(0,2,43));
        var box=fixture.AddComponent<BoxCollider>();
        box.size=wall?new Vector3(7,19,15):new Vector3(6,5,6);
        Physics.SyncTransforms();
    }
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        obstacle=Config.Bind("Probe","Obstacle","","Single test obstruction").Value;
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    void OnDestroy(){if(fixture)Destroy(fixture);hooks?.UnpatchSelf();}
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
    float launch=-1,lift=-1,arrive=-1,touch=-1,complete=-1,initialRange;
    bool grounded;
    string style="";
    LandingGear[] gear;
    float pitchUp,wheelSpeed=-1,wheelRange=-1;
    static float Round(float x)=>Mathf.Round(x*100)/100f;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"style",style},{"pitchUp",Round(pitchUp)},{"wheelSpeed",Round(wheelSpeed)},{"wheelRange",Round(wheelRange)},
        {"lift",Round(lift)},{"touch",Round(touch)},{"arrive",Round(arrive)},{"complete",Round(complete)},
        {"rolled",grounded},{"startRange",Round(initialRange)},{"launch",Round(launch)},{"ready",ready&&sawPlan},{"time",Round(Time.time-start)},{"pilot",pilot},{"note",problem},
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
                PlaceObstacle();
                if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.Aircraft||!p.HQ)return;
                ride=FindObjectsOfType<Aircraft>().FirstOrDefault(a=>a&&a!=p.Aircraft&&a.HQ.Value==p.HQ&&Transport.SeatsUsed(a)>0);
                if(!ride)return;
                gear=ride.GetComponentsInChildren<LandingGear>(true);start=Time.time;ready=true;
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
                style=arrival.SelectedStyle.ToString();
            }
            var site=new GlobalPosition(27877,139.35f,-19100);
            delta=ride.transform.position.ToGlobalPosition()-site;
            velocity=ride.rb.linearVelocity;
            float radius=new Vector2(delta.x,delta.z).magnitude;
            float t=Time.time-start;
            if(radius<300f)pitchUp=Mathf.Max(pitchUp,-Mathf.DeltaAngle(0f,ride.transform.eulerAngles.x));
            if(radius<90f&&wheelSpeed<0f)
                foreach(var wheel in gear)if(wheel&&wheel.WeightOnWheel(.015f))
                {wheelSpeed=new Vector2(velocity.x,velocity.z).magnitude;wheelRange=radius;break;}
            if(launch<0){launch=Time.time;initialRange=radius;}
            // Ground spawns can bounce before spool-up. Only the last
            // liftoff before sustained flight counts toward the trip.
            if(radius>4500&&ride.IsLanded()){grounded=true;lift=-1;}
            else if(lift<0&&grounded&&velocity.y>0&&ride.radarAlt>.2f)lift=t;
            if(arrive<0&&radius<20f)arrive=t;
            if(touch<0&&radius<40&&ride.IsLanded())touch=t;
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
                if(s.Mode==SquadMode.Ground&&valid>=0){delivered=true;alive=s.AliveCount;complete=t;}
            }
        }
        catch(Exception ex){problem=ex.ToString();Logger.LogError(ex);}
    }
}
