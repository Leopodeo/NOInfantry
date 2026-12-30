using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using Clock=System.Diagnostics.Stopwatch;

// Private comparison in clean Agentic profiles. Apply the same synthetic fatal
// damage to a previously undamaged native part on each of four test trucks.
// Independent of either gameplay DLL. Run without infantry mods, with
// NOInfantry alone, then with both. Same vehicle and terrain ray in all three.
[BepInPlugin("leo.vcs.firstloss","Private first damage measurement","1.0.0")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    readonly List<GroundVehicle> trucks=new();
    readonly List<UnitPart> parts=new();
    Player pilot;
    float stable;
    int wait,seen,errors,done;
    bool ready,loaded,core;
    static long apply,report,breakage,blast;
    double[] intervals=new double[48];
    int index=-1,original;
    double time;
    Harmony hooks;
    static void Pre(out long __state){__state=Clock.GetTimestamp();}
    static void Post(MethodBase __originalMethod,long __state)
    {
        long dt=Clock.GetTimestamp()-__state;
        switch(__originalMethod.Name)
        {
            case "ApplyDamage":apply+=dt;break;
            case "ReportKilled":report+=dt;break;
            case "BreakPart":breakage+=dt;break;
            case "BlastFrag":blast+=dt;break;
        }
    }
    void Measure(MethodBase m)
    {
        if(m==null)return;
        hooks.Patch(m,prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Pre)),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Post)));
    }
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        hooks=new Harmony("leo.vcs.firstloss");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(SmallReply)));
        Measure(AccessTools.Method(typeof(UnitPart),"ApplyDamage"));
        Measure(AccessTools.Method(typeof(Unit),"ReportKilled",new[]{typeof(KillCause)}));
        Measure(AccessTools.Method(typeof(Unit),"BreakPart"));
        Measure(AccessTools.Method(typeof(DamageEffects),"BlastFrag"));
    }
    void OnDestroy(){hooks?.UnpatchSelf();}
    static void SmallReply(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var a)&&a is List<Dictionary<string,object>> rows)
            foreach(var r in rows)r.Remove("mounts");
    }
    public Dictionary<string,object> AgenticState()=>new(){
        {"core",core},{"loaded",loaded},{"ready",ready},{"seen",seen},{"done",done},{"errors",errors}
    };
    void LateUpdate()
    {
        if(hooks==null||errors!=0||done>=4||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception e){Logger.LogError(e);errors++;}
    }
    void Frame()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out pilot)||!pilot||!pilot.HQ||!pilot.Aircraft||
                !pilot.Aircraft.IsLanded()||pilot.Aircraft.rb.linearVelocity.sqrMagnitude>1){stable=0;return;}
            if(stable==0)stable=Time.time;
            if(Time.time-stable<2)return;
            core=AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="NOInfantry");
            loaded=AppDomain.CurrentDomain.GetAssemblies().Any(a=>a.GetName().Name=="VCSInfantry");
            var d=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="Truck2-M");
            for(int i=0;i<32&&trucks.Count<4;i++)
            {
                var point=new GlobalPosition(27877f+90f*((i%4)-1.5f),139f,-19300f+680f+(i/4)*112f);
                var at=point.ToLocalPosition();
                if(!Physics.Raycast(new Vector3(at.x,Datum.LocalSeaY+30000,at.z),Vector3.down,out var hit,60000,
                    PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore)||hit.point.y<Datum.LocalSeaY-.05f)continue;
                var ground=(hit.point+Vector3.up*1.45f).ToGlobalPosition();
                var u=Spawner.i.SpawnVehicle(d.unitPrefab,ground,Quaternion.identity,Vector3.zero,pilot.HQ,"Test "+i,1f,true,null);
                u.rb.constraints=RigidbodyConstraints.FreezeAll;
                trucks.Add(u);
            }
            if(trucks.Count!=4)throw new Exception("Test lane unavailable");
            ready=true;wait=Time.frameCount+140;return;
        }
        if(Time.frameCount<wait)return;
        if(parts.Count==0)
            foreach(var u in trucks)
                parts.Add(u.GetComponentsInChildren<UnitPart>(true).First(p=>p.parentUnit==u&&(bool)AccessTools.Field(p.GetType(),"criticalPart").GetValue(p)&&p.hitPoints>0));
        if(index<0)
        {
            if(!parts[done]||!trucks[done]||trucks[done].disabled)throw new Exception("Range vehicle was lost before sample");
            peakOffset=0;
            apply=report=breakage=blast=0;original=GC.CollectionCount(0);index=0;
            time=Time.realtimeSinceStartupAsDouble;
            var stamp=Clock.GetTimestamp();
            parts[done].TakeDamage(10000f,0f,1f,0f,0f,PersistentID.None);
            lastCall=(Clock.GetTimestamp()-stamp)*1e3/Clock.Frequency;
            if(!trucks[done]||trucks[done].disabled)seen++;
            return;
        }
        var now=Time.realtimeSinceStartupAsDouble;
        intervals[index++]=(now-time)*1000;
        if(intervals[index-1]>intervals[peakOffset])peakOffset=index-1;
        time=now;
        if(index<intervals.Length)return;
        Array.Sort(intervals);double unit=1e3/Clock.Frequency;
        Logger.LogInfo($"LOSS vcs={loaded} truck={done+1} call={lastCall:F3} framePeak={intervals[47]:F2} med={intervals[24]:F2} p95={intervals[45]:F2} apply={apply*unit:F2} report={report*unit:F2} break={breakage*unit:F2} blast={blast*unit:F2} gc={GC.CollectionCount(0)-original} dead={seen} core={core} offset={peakOffset}");
        done++;index=-1;wait=Time.frameCount+83;
    }
    double lastCall;
    int peakOffset;
}
