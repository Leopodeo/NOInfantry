using System;
using System.Reflection;
using Clock=System.Diagnostics.Stopwatch;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.actioncost","Private action cost","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    // Keep the actual saved loadout and stock spawner. Only trim optional
    // weapon lists from the framework's oversized hardpoint-count reply.
    static int sets;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        stage=Config.Bind("Probe","Stage",0,"1 Standing 2 Running 3 Aim 4 Fire 5 Contacts");
        var h=probes=new Harmony("leo.vcs.actioncost");
        h.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        h.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        h.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        sets=rows.Count;
        foreach(var row in rows)row.Remove("mounts");
    }
    // The minimized runner sends the ordinary key events without OS focus.
    // Leave all menu, map, pause and text-entry guards in place.
    static IEnumerable<CodeInstruction> AllowFrameworkKeys(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }

    static readonly Func<long> AlignedBytes=GetCounter();
    static Func<long> GetCounter()
    {
        var counter=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",BindingFlags.Public|BindingFlags.Static);
        if(counter!=null)try{
            var fn=(Func<long>)counter.CreateDelegate(typeof(Func<long>));fn();return fn;
        }catch{}
        return ()=>0;
    }
    sealed class BudgetRow
    {
        public long Sum,Bytes,Peak;
        public int Calls;
    }
    struct StartSample
    {
        public long Time,Bytes;
    }
    static bool sampling;
    static readonly Dictionary<MethodBase,BudgetRow> timings=new();
    static void PreBudget(out StartSample __state)
    {
        __state=default;
        if(!sampling)return;
        __state.Bytes=AlignedBytes();__state.Time=Clock.GetTimestamp();
    }
    static void PostBudget(MethodBase __originalMethod,StartSample __state)
    {
        if(__state.Time==0)return;
        long cost=Clock.GetTimestamp()-__state.Time;
        if(!timings.TryGetValue(__originalMethod,out var row))return;
        row.Calls++;row.Sum+=cost;row.Bytes+=AlignedBytes()-__state.Bytes;
        if(row.Peak<cost)row.Peak=cost;
    }
    void WatchBudget(Type actor,string name)
    {
        var m=AccessTools.Method(actor,name);
        Require(m!=null,"Missing sampler "+name);
        timings.Add(m,new BudgetRow());
        probes.Patch(m,prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(PreBudget)),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(PostBudget)));
    }

    Harmony probes;
    BepInEx.Configuration.ConfigEntry<int> stage;
    int seen,done,errors,shots;
    bool ready,restored,run,aim,possessed;
    float warm,started,refreshAt,parkedAt;
    int waiting=-1;
    int linked;
    Player pilot;
    Squad team;
    readonly List<float> frames=new(400);
    readonly List<GroundVehicle> trucks=new(60);
    readonly List<TrackingInfo> reports=new(60);
    static void Require(bool good,string reason){if(!good)throw new InvalidOperationException(reason);}
    public Dictionary<string,object> AgenticState()=>new(){
        {"ready",ready},{"waiting",waiting},{"notice",Vcs.Notice??""},{"leased",VcsLink.Local!=null},{"restored",restored},{"done",done},{"errors",errors},{"run",run},
        {"linked",linked},{"shots",shots},{"aim",aim},{"active",VcsView.Active}
    };
    void SetUp()
    {
        if(!GameManager.GetLocalPlayer<Player>(out pilot)||pilot?.HQ==null||!pilot.Aircraft||!pilot.Aircraft.IsLanded()||pilot.Aircraft.rb.linearVelocity.sqrMagnitude>.8f||!CameraStateManager.i||
           CameraStateManager.i.currentState!=CameraStateManager.i.cockpitState){parkedAt=0;return;}
        if(parkedAt==0)parkedAt=Time.time;
        if(Time.time-parkedAt<3.25f)return;
        // The native garrison starts after the mission has settled. Use
        // the four rifle squads on the measured lane regardless of extras.
        var list=Squad.Live.Where(s=>s&&s.Server&&s.Initialized&&s.Mode==SquadMode.Ground&&
            s.Spec.Key=="RIFLE_SQUAD"&&s.AliveCount==6&&SquadOwnership.CanCommand(s,pilot))
            .OrderBy(s=>{
                var at=s.transform.position.ToGlobalPosition();
                return Mathf.Abs(at.z+19320f)+Mathf.Max(0,Mathf.Abs(at.x-27879.5f)-19.5f);
            }).Take(4).OrderByDescending(s=>s.transform.position.x).ToList();
        waiting=list.Count;
        if(list.Count!=4||VcsRules.Leader(list[0])<0)return;
        foreach(var s in list)
        {
            var at=s.transform.position.ToGlobalPosition();
            Require(Math.Abs(at.x-27879.5f)<32&&Math.Abs(at.z+19320f)<12,"Rifle squad not on the measurement lane");
            NavigationPolicy.Hold(s);
        }
        team=list[0];
        WatchBudget(typeof(Vcs),"Update");
        WatchBudget(typeof(Vcs),"ReadInput");
        WatchBudget(typeof(Vcs),"OnGUI");
        WatchBudget(typeof(VcsHands),"Tick");
        WatchBudget(typeof(VcsHands),"Shoulder");
        WatchBudget(typeof(VcsHands),"Manipulate");
        WatchBudget(typeof(VcsOrders),"Scan");
        WatchBudget(typeof(VcsView),"Tick");
        WatchBudget(AccessTools.Inner(typeof(VcsView),"Eye"),"Mask");
        WatchBudget(AccessTools.Inner(typeof(VcsView),"Eye"),"RestoreBody");
        WatchBudget(typeof(VcsHud),"Draw");
        WatchBudget(typeof(VcsHud),"Field");
        WatchBudget(typeof(VcsHud),"PlotMap");
        WatchBudget(typeof(VcsHud),"MapGeometry");
        WatchBudget(typeof(VcsHud),"SoldierStrip");
        WatchBudget(typeof(VcsHud),"KitPanel");
        WatchBudget(typeof(VcsBearing),"Compass");
        WatchBudget(typeof(VcsDatalink),"DrawCore");
        WatchBudget(typeof(VcsGrenades),"Think");
        WatchBudget(typeof(VcsTactical),"Tick");
        WatchBudget(typeof(VcsMotor),"Read");
        WatchBudget(typeof(VcsLink),"Tick");
        WatchBudget(typeof(VcsKit),"Tick");
        WatchBudget(typeof(VcsShotFX),"Tick");
        WatchBudget(typeof(VcsFollow),"Tick");
        WatchBudget(typeof(VcsIndirect),"Tick");
        Logger.LogInfo("ACTION parked for "+(Time.time-parkedAt)+" s, ready to enter.");
        VcsLink.Take(team,VcsRules.Leader(team));
        started=Time.time;
    }
    void Arrange()
    {
        var opfor=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=pilot.HQ);
        var d=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="Truck2-M");
        var at=team.Vehicle.transform.position;
        Vector3 ahead=Vector3.ProjectOnPlane(VcsView.Camera.transform.forward,Vector3.up).normalized;
        var side=Vector3.Cross(ahead,Vector3.up);
        for(int i=0;i<96&&trucks.Count<56;i++)
        {
            float r=1800f+(i/14)*530f;
            float a=((i%14)-6.5f)*.075f+(i/14%2)*.034f;
            var point=(at+r*(Mathf.Cos(a)*ahead+Mathf.Sin(a)*side)).ToGlobalPosition();
            if(!SquadCommandUI.TryMapGround(point,out var ground))continue;
            ground.y+=1.3f;
            var unit=Spawner.i.SpawnVehicle(d.unitPrefab,ground,Quaternion.identity,Vector3.zero,opfor,"Contact_"+i,1f,true,null);
            Require(unit,"Contact spawn failed");
            unit.rb.constraints=RigidbodyConstraints.FreezeAll;
            trucks.Add(unit);reports.Add(new TrackingInfo(unit));
        }
    }
    void UpdateReports()
    {
        if(Time.time<refreshAt)return;
        refreshAt=Time.time+.2f;
        for(int i=0;i<trucks.Count;i++)
        {
            var a=trucks[i];var r=reports[i];
            if(!a||a.disabled)continue;
            r.UpdateInfo(a.transform.position.ToGlobalPosition());
            r.lastSpottedTime=Time.timeSinceLevelLoad;
            pilot.HQ.trackingDatabase[a.persistentID]=r;
        }
    }
    void LateUpdate()
    {
        if(errors!=0||stage==null||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception e){Logger.LogError(e);errors++;sampling=false;}
    }
    void Frame()
    {
        if(!team){SetUp();return;}
        if(!ready)
        {
            if(Time.time-started>4&&(!VcsView.Active||VcsLink.Local!=team))
                throw new InvalidOperationException("Infantry control unavailable. "+Vcs.Notice);
            if(!VcsView.Active||VcsLink.Local!=team||Time.time-started<2)return;
            ready=true;possessed=true;
        }
        if(done==5)
        {
            if(!VcsView.Active&&!VcsLink.Local&&CameraStateManager.i.followingUnit==pilot.Aircraft)restored=true;
            return;
        }
        Require(possessed&&VcsLink.Local==team&&VcsView.Active,"Lost possession");
        shots=Math.Max(shots,VcsLink.Shots);
        if(stage.Value==done)return;
        if(stage.Value!=seen)
        {
            seen=stage.Value;
            if(seen==5)Arrange();
            warm=Time.unscaledTime+(seen==5?2.5f:seen==4?.05f:.45f);
        }
        if(seen==5)UpdateReports();
        aim|=Vcs.Current.Aim;
        run|=Vcs.Current.Sprint;
        if(Time.unscaledTime<warm)return;
        if(!sampling)
        {
            foreach(var m in timings.Values){m.Calls=0;m.Bytes=m.Sum=m.Peak=0;}
            samplesSinceStart=Time.realtimeSinceStartupAsDouble;frames.Clear();sampling=true;return;
        }
        var now=Time.realtimeSinceStartupAsDouble;
        frames.Add((float)((now-samplesSinceStart)*1000));
        samplesSinceStart=now;
        if(frames.Count<180)return;
        sampling=false;
        frames.Sort();
        int n=frames.Count;
        linked=VcsDatalink.Reports.Count;
        Logger.LogInfo($"ACTION {seen} samples={n} time={frames.Average():F2} p95={frames[(int)(n*.95f)]:F2} peak={frames[n-1]:F2} contacts={linked} aim={aim} sprint={run} shots={shots}");
        foreach(var item in timings)
        {
            var c=item.Value;var m=item.Key;if(c.Calls==0)continue;
            Logger.LogInfo($"WORK {seen} {m.DeclaringType.Name}.{m.Name} {c.Calls} time={c.Sum*1e6/Clock.Frequency/n:F1} peak={c.Peak*1e6/Clock.Frequency:F1}");
        }
        var tile=typeof(VcsHud).GetField("lineTile",BindingFlags.NonPublic|BindingFlags.Static)?.GetValue(null) as RenderTexture;
        var fallback=typeof(VcsHud).GetField("fallbackInk",BindingFlags.NonPublic|BindingFlags.Static)?.GetValue(null);
        Logger.LogInfo($"ACTION INK {seen} active={tile&&tile.IsCreated()} width={(tile?tile.width:0)} fallback={fallback}");
        done=seen;
    }
    double samplesSinceStart;
}
