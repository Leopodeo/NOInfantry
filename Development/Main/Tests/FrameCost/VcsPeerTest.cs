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
[BepInPlugin("leo.vcs.firstloss","Private damage timing bands","1.0.0")]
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
    // Sum wall time for the Unity phases and known shared tasks separately.
    // These are inclusive timings; never add a child to its parent.
    static readonly Dictionary<MethodBase,int> tags=new();
    static readonly List<string> labels=new();
    const int N=1280,B=48;
    static readonly long[] ticks=new long[B*N];
    readonly double[] total=new double[N];
    readonly int[] damage=new int[N],gc=new int[N];
    static int since=-1;
    double checkpoint;
    BepInEx.Configuration.ConfigEntry<int> delay;
    BepInEx.Configuration.ConfigEntry<int> prepare;
    int logged;
    void WarmCheck()
    {
        if(prepare.Value==0)return;
        var a=AppDomain.CurrentDomain.GetAssemblies().First(x=>x.GetName().Name=="NOInfantry");
        var first=Clock.GetTimestamp();
        int n=0;
        foreach(var type in new[]{"GroundMovement","MemberNavigation","MemberNavigation+Trail","StrideSteering","WalkSurface","WalkerClearance","StreetSpacing","GroundFormation","GroundAircraftClearance","StragglerRecovery","RegroupRecovery","MapRoutes","LocalPaths","LocalPaths+Query","RoadRoute","RouteObstacleStamp","EngagementLocomotion","NavigationPolicy","ThreatDetour","MortarFireControl","VehicleEngagement"})
        {
            var t=a.GetType("NOInfantry.Squads."+type);
            if(t==null)continue;
            int touched=0;var stamp=Clock.GetTimestamp();
            foreach(var method in t.GetMethods(BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly))
            {
                if(method.IsAbstract||method.GetMethodBody()==null||method.ContainsGenericParameters||method.IsSpecialName)continue;
                if(prepare.Value==1)System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(method.MethodHandle);
                else _=method.MethodHandle.GetFunctionPointer();
                n++;touched++;
            }
            Logger.LogInfo($"PREP group={type} n={touched} time={1e3*(Clock.GetTimestamp()-stamp)/Clock.Frequency:F3}");
        }
        Logger.LogInfo($"PREP step={prepare.Value} count={n} time={1e3*(Clock.GetTimestamp()-first)/Clock.Frequency:F3}");
    }
    static void Census(MethodBase __originalMethod,long __state)
    {
        if(since<0)return;
        int n=Time.frameCount-since;
        if(n>=0&&n<N&&tags.TryGetValue(__originalMethod,out var index))
            ticks[n*B+index]+=Clock.GetTimestamp()-__state;
    }
    void Inspect(Assembly a,string name,string list)
    {
        var t=a.GetType(name);
        if(t==null)return;
        foreach(var label in list.Split(' '))
        {
            var f=t.GetMethods(BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly).FirstOrDefault(m=>m.Name==label&&m.GetMethodBody()!=null);
            if(f==null||tags.Count>=B)continue;
            tags.Add(f,labels.Count);labels.Add(t.Name+"."+label);
            hooks.Patch(f,prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Pre)),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Census)));
        }
    }
    void Attach()
    {
        prepare=Config.Bind("Probe","MethodCheck",0,"Offline development load comparison.");
        delay=Config.Bind("Probe","QuietFrames",140,"Frames before the first loss.");
        var game=typeof(Unit).Assembly;
        Inspect(game,"BlastManager","Update FixedUpdate LateUpdate");
        Inspect(game,"Unit","Update FixedUpdate LateUpdate OnDestroy ServerDisableUnit");
        Inspect(game,"GroundVehicle","Update LateUpdate FixedUpdate OnDestroy");
        Inspect(game,"DamageEffects","Update FixedUpdate");
        foreach(var a in AppDomain.CurrentDomain.GetAssemblies())
        {
            if(a.GetName().Name=="NOInfantry")
            {
                foreach(var name in new[]{"Plugin","Squad","AirfieldCrew","AirfieldGuards","RocketFireControl","SquadNet","FrameHitchCapture","AICargoLogistics0912","TargetReservations","GroundMovement","CombatIdleBudget","NavigationProfiling","LocalPaths","MemberNavigation","InfantryDiagnostics"})
                    Inspect(a,"NOInfantry.Squads."+name,"Update LateUpdate FixedUpdate Tick Discover RecordFrame");
            }
            if(a.GetName().Name=="VCSInfantry")Inspect(a,"NOInfantry.Squads.Vcs","Update OnGUI LateUpdate");
        }
        Logger.LogInfo("TIMING active="+string.Join(",",labels));
    }
    void Snapshot()
    {
        if(since<0)return;
        int n=Time.frameCount-since;
        if(n<0||n>=N)return;
        double now=Time.realtimeSinceStartupAsDouble;
        total[n]=(now-checkpoint)*1000;checkpoint=now;gc[n]=GC.CollectionCount(0);logged=n;
    }
    void Digest()
    {
        double unit=1000.0/Clock.Frequency;
        for(int i=1;i<=logged;i++)
        {
            if(total[i]<26&&damage[i-1]==0&&gc[i]==gc[i-1])continue;
            var details="";
            for(int j=0;j<labels.Count;j++)
            {
                double v=ticks[i*B+j]*unit,prior=ticks[(i-1)*B+j]*unit;
                if(v>=1||prior>=1)details+=$" {labels[j]}={prior:F1}/{v:F1}";
            }
            Logger.LogInfo($"TIMING n={i} dt={total[i]:F2} truck={damage[i-1]} gc={gc[i]-gc[i-1]} prev/current{details}");
        }
    }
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
        Attach();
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
        try{Snapshot();Frame();}catch(Exception e){Logger.LogError(e);errors++;}
    }
    void Frame()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out pilot)||!pilot||!pilot.HQ||!pilot.Aircraft||
                !pilot.Aircraft.IsLanded()||pilot.Aircraft.rb.linearVelocity.sqrMagnitude>1){stable=0;return;}
            if(stable==0)stable=Time.time;
            if(Time.time-stable<2)return;
            WarmCheck();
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
            ready=true;wait=Time.frameCount+delay.Value;
            since=Time.frameCount;gc[0]=GC.CollectionCount(0);checkpoint=Time.realtimeSinceStartupAsDouble;return;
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
            damage[Time.frameCount-since]=done+1;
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
        done++;if(done==4)Digest();index=-1;wait=Time.frameCount+83;
    }
    double lastCall;
    int peakOffset;
}
