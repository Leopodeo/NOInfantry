using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NOInfantry.Squads;
using UnityEngine;
using Clock=System.Diagnostics.Stopwatch;

// Instrument only the active test profile. Timings are inclusive per game
// frame (including nested methods), not independent values to be summed.
public sealed partial class VcsPeerTest
{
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
    static long activeSample;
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
        if(__originalMethod.DeclaringType==typeof(Vcs))activeSample+=cost;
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

    IEnumerator RecordCost(string label)
    {
        yield return Pause(1.35f,40);
        var frames=new float[180];
        foreach(var m in timings.Values){m.Calls=0;m.Bytes=m.Sum=m.Peak=0;}
        pageCalls=builds=0;pageTicks=0;
        // Preserve the spike and its neighbors. Avoid logging or allocating
        // inside a frame measurement, even when another unit explodes.
        var counts=new int[frames.Length];
        var gc=new int[frames.Length];
        var number=new int[frames.Length];
        int peak=0;
        var rec=new FrameTiming[1];
        var cpu=new double[frames.Length]; var gpu=new double[frames.Length];
        var draw=new long[frames.Length];
        int startGC=GC.CollectionCount(0);
        sampling=true;
        for(int i=0;i<frames.Length;i++)
        {
            activeSample=0;
            FrameTimingManager.CaptureFrameTimings();
            yield return null;
            draw[i]=activeSample;
            frames[i]=Time.unscaledDeltaTime*1000f;
            number[i]=Time.frameCount;
            if(frames[i]>frames[peak])peak=i;
            if(FrameTimingManager.GetLatestTimings(1,rec)>0)
            {cpu[i]=rec[0].cpuFrameTime;gpu[i]=rec[0].gpuFrameTime;}
            gc[i]=GC.CollectionCount(0)-startGC;
            foreach(var u in contactsOnRange)
                if(u&&!u.disabled)counts[i]++;
        }
        sampling=false;
        for(int i=0;i<frames.Length;i++)
        {
            bool destroyed=i>0&&counts[i]<counts[i-1];
            if(!(destroyed||Math.Abs(i-peak)<2||frames[i]>35||i>0&&gc[i]!=gc[i-1]))continue;
            Logger.LogInfo($"DIST {label} frame={number[i]} ms={frames[i]:F2} live={counts[i]} gc={gc[i]} mainHUD={draw[i]*1e3/Clock.Frequency:F3} cpu={cpu[i]:F2} gpu={gpu[i]:F2} lost={destroyed}");
        }
        Array.Sort(frames);
        int n=frames.Length;
        int contacts=VcsDatalink.MonitorContacts(hull,VcsView.Camera.transform.position).Count;
        int live=contactsOnRange.Count(u=>u&&!u.disabled);
        Logger.LogInfo($"BUDGET {label} n={n} framesMs={frames.Average():F2} p95={frames[(int)(n*.95f)]:F2} peaks={frames[n-1]:F2} rows={builds} page={pageTicks*1e6/Clock.Frequency/n:F2} report={contacts} vehicles={live}");
        foreach(var record in timings)
        {
            var r=record.Value;if(r.Calls==0)continue;
            double us=1e6/Clock.Frequency;
            Logger.LogInfo($"SAMPLE {label} {record.Key.Name} count={r.Calls} time={r.Sum*us/n:F2} peak={r.Peak*us:F2} bytes={r.Bytes/(double)n:F1}");
        }
        Require(contactsOnRange.Count==goalDensity&&live>=Math.Ceiling(goalDensity*.88)&&contacts>=Math.Ceiling(goalDensity*.86),"Incomplete stress case");
        verified++;
    }
    readonly List<GroundVehicle> contactsOnRange=new(72);
    readonly List<TrackingInfo> reportList=new(72);
    int goalDensity;
    float refreshBudgetAt;
    void RefreshBudget()
    {
        if(Time.time<refreshBudgetAt||contactsOnRange.Count==0)return;
        refreshBudgetAt=Time.time+.11f;
        for(int i=0;i<contactsOnRange.Count;i++)
        {
            var a=contactsOnRange[i];var r=reportList[i];
            if(!a||a.disabled||r==null)continue;
            r.UpdateInfo(a.transform.position.ToGlobalPosition());
            r.lastSpottedTime=Time.timeSinceLevelLoad;
            pilot.HQ.trackingDatabase[a.persistentID]=r;
        }
    }
    IEnumerator SurfaceRange(Sample sample)
    {
        stage="Two ground contacts";synthetic=true;pixel=new Vector3(-50,-50);
        VcsVehicle.Take(hull,VehicleSeat.Gunner);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Gunner&&VcsView.Camera,"crew occupied");
        yield return Pause(.65f,6);
        var opfor=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=pilot.HQ);
        var d=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="Truck2-M");
        for(int i=0;i<2;i++)
        {
            // Find two real lines of sight. A ridge across the field can
            // correctly inhibit a shot even at a valid range.
            GlobalPosition ground=default;
            bool clear=false;
            var here=hull.transform.position+Vector3.up*1.65f;
            for(int n=0;n<128;n++)
            {
                float a=(i==0?-.14f:-.64f)-.0225f*(n%16);
                float r=(i==0?1540f:2040f)-145f*(n/16);
                var site=new GlobalPosition(27914f+r*Mathf.Cos(a),139f,-19320f+r*Mathf.Sin(a));
                if(!SquadCommandUI.TryMapGround(site,out ground))continue;
                ground.y+=1.35f;
                if(!ShotPath.Segment(here,ground.ToLocalPosition()-Vector3.up*.44f,hull,null))continue;
                Logger.LogInfo($"SURFACE checked lane from {here} to {ground.ToLocalPosition()} at {r} m");
                clear=true;break;
            }
            Require(clear,"No open lane");
            var unit=Spawner.i.SpawnVehicle(d.unitPrefab,ground,Quaternion.identity,Vector3.zero,opfor,"Range truck "+i,1f,true,null);
            Require(unit,"Range truck missing");
            unit.rb.constraints=RigidbodyConstraints.FreezeAll;
            contactsOnRange.Add(unit);reportList.Add(new TrackingInfo(unit));
        }
        yield return Pause(.85f);
        if(modeId==16){yield return AuthorityRange(sample);yield break;}
        if(modeId==18){yield return DisplayCheck(sample);yield break;}
        stage="Mark two trucks";
        rangeVehicle=hull;launches.Clear();
        yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"panel");
        if(!Operator){Key(6);yield return Pause(.2f);}
        Require(Operator&&Intent.Weapon==0,"MBT FCS");
        for(int pass=0;pass<2;pass++)
        {
            stage=pass==0?"Panel clear while traversing":"Deselect the last chart marker";
            var target=contactsOnRange[1-pass];
            var point=MapPixel((Vector2)Call("ToChart",target.transform.position));
            yield return Gesture(point,point);
            Require(Primary==target&&Selection.Count==1&&TriggerIdle,"Missing single chart mark");
            yield return Pause(.04f,2);
            float unfinished=Vector3.Angle(PhysicalGun,Axis);
            if(pass==0)Key(3);
            else yield return Gesture(point,point);
            yield return Pause(.12f,4);
            var held=PhysicalGun;
            Require(Card==null&&Selection.Count==0&&(bool)Get(Lease,"HoldBearing")&&TriggerIdle,
                "Chart selection survived clear");
            yield return Pause(.31f,5);
            float drift=Vector3.Angle(held,PhysicalGun);
            Logger.LogInfo($"CHART clear={pass} incomplete={unfinished:0.00} drift={drift:0.00} free={Card==null}");
            Require(drift<1.6f&&Card==null&&Selection.Count==0,"Manual gun drifted or re-acquired a cleared contact");
        }
        foreach(var u in contactsOnRange)
        {
            var p=MapPixel((Vector2)Call("ToChart",u.transform.position));
            yield return Gesture(p,p);
        }
        Require(Selection.Count==2&&Primary==contactsOnRange[0]&&TriggerIdle,"Missing selection");
        stage="Store exchange";
        foreach(var digit in new[]{3,1,2})
        {
            yield return Pulse(KeyCode.Alpha0+digit);yield return Pause(.28f);
            Logger.LogInfo($"SURFACE weapon={Intent.Weapon} selected={Selection.Count} fire={Intent.Fire} signal={Signal}");
            Require(Selection.Count==2&&Intent.Weapon==digit-1&&Primary==contactsOnRange[0]&&TriggerIdle&&
                Card!=null&&VcsVehicle.ShotCount==0,"Lost track set or fired on store  "+digit);
        }
        yield return WaitReady();
        stage="Idle panel and direct sight";
        yield return Pause(.52f);
        Require(TriggerIdle&&Card!=null&&VcsVehicle.ShotCount==0,"Store swap fired before trigger");
        yield return TapOpticFromPanel();
        Require(TriggerIdle&&Primary==contactsOnRange[0],"Scope entry lost mark or fired");
        yield return WaitReady();
        Require(TriggerIdle&&VcsVehicle.ShotCount==0,"Sight acquisition fired before trigger");
        yield return Look(49,4);
        foreach(var u in contactsOnRange)
            Logger.LogInfo($"SURFACE check {u} lost={!u||u.disabled} live={u&&NativeContacts.KnownEnemy(pilot.HQ,u)} selected={Selection.Count}");
        Require(Field<bool>("sightBrowsing")&&Primary==contactsOnRange[0],"Did not look away or initial target lost");
        yield return Capture(sample,'C',"Hold");
        yield return Pulse(KeyCode.Home);
        yield return Until(()=>Vector3.Angle(Axis,VcsView.Camera.transform.forward)<.85f,"recenter");
        yield return Capture(sample,'C',"Surface");
        stage="Two shots, held optic LMB";liveWindow=true;
        holdClick=true;
        yield return Until(()=>Field<bool>("volleyActive")||VcsVehicle.ShotCount>0,"optic LMB",2.5f);
        yield return Until(()=>!Field<bool>("volleyActive"),"held volley",35);
        yield return Pause(1.7f);
        holdClick=false;yield return Pause(.52f);
        Logger.LogInfo($"SURFACE launches={launches.Count} shots={VcsVehicle.ShotCount} fire={Intent.Fire} {Vcs.Notice}");
        Require(launches.Count==2&&VcsVehicle.ShotCount==2&&TriggerIdle&&launches[0]==contactsOnRange[0]&&launches[1]==contactsOnRange[1],"Expected one missile per contact from the optic");
        yield return TapOptic();
        Require(!VcsVehicle.OpticActive&&TriggerIdle,"Leaving the optic kept firing");
        yield return Pause(.45f);
        Require(VcsVehicle.ShotCount==2&&TriggerIdle,"Shot after leaving sight");
        stage="Brake across transition and scoped Space takeover";
        yield return Pulse(KeyCode.X);
        yield return Pulse(KeyCode.Alpha1);yield return Pause(.28f);
        Require(TriggerIdle&&Intent.Weapon==0&&!Intent.AutoGun,"Need manual main gun before checking Space");
        yield return Pulse(KeyCode.V);yield return Until(()=>VcsVehicle.TurretActive,"roof for brake crossover");
        pressSpace=true;yield return Pause(.26f);
        yield return TapOptic();yield return Pause(.3f);
        Require(VcsVehicle.OpticActive&&VcsVehicle.ShotCount==2&&!Intent.Fire,"Braking became a shot on scope entry");
        pressSpace=false;yield return Pause(.2f);
        yield return Pulse(KeyCode.G);yield return Pause(.09f);
        Require(Intent.AutoGun,"Auto was refused in the optic");
        pressSpace=true;
        yield return Until(()=>!Intent.AutoGun&&Intent.Fire,"Space takes over from Auto",1.3f);
        float observe=Time.time;string prior="";
        yield return Until(()=>{
            if(Signal!=prior||Time.time>=observe||VcsVehicle.ShotCount==3)
            {
                prior=Signal;observe=Time.time+.72f;
                var m=((Array)Get(Lease,"Mounts")).GetValue(Intent.Weapon);
                var w=(Weapon)Get(m,"Weapon");var muzzle=(Transform)Get(m,"Muzzle");
                Logger.LogInfo($"DIRECT {Signal} fire={Intent.Fire} auto={Intent.AutoGun} hold={Get(Lease,"HoldBearing")} latch={Field<bool>("spaceLatched")} pressed={Get(Lease,"Pressed")} pulling={Get(Lease,"Pulling")} shots={VcsVehicle.ShotCount} magazine={w.GetAmmoLoaded()}/{w.GetAmmoTotal()} reload={w.GetReloadProgress():0.00} safety={w.Safety} live={w.gameObject.activeInHierarchy} bore={PhysicalGun} aim={Axis} error={Vector3.Angle(muzzle.forward,Axis):0.00} order={Card!=null}");
                var t=(Turret)Get(m,"Turret");Logger.LogInfo($"MOUNT {t.name} enabled={t.enabled} active={t.isActiveAndEnabled} disabled={Get(t,"disabled")} stowed={Get(t,"stowed")} target={t.GetTarget()} own={Get(Lease,"Operated")==m} before={Get(Lease,"BeforeTurret")} yaw={Get(t,"traverseRate")} el={Get(t,"elevationRate")}");
            }
            return VcsVehicle.ShotCount==3;
        },"one direct cannon shot",6f);
        pressSpace=false;yield return Pause(.25f);
        Require(launches.Count==2&&VcsVehicle.ShotCount==3&&TriggerIdle&&!Intent.AutoGun,
            "Direct sight Space did not release exactly one cannon shot");
        Logger.LogInfo("SURFACE PASS idle panel, two direct missiles, brake crossover inhibited, Auto to one scoped Space shot");
        rangeVehicle=null;ReleaseSeat();liveWindow=false;synthetic=false;
        foreach(var u in contactsOnRange)if(u)Spawner.i.ServerObjectManager.Destroy(u.gameObject);
        contactsOnRange.Clear();reportList.Clear();verified++;
        yield return Pause(.24f);
    }
    IEnumerator TapOpticFromPanel()
    {
        yield return Pulse(KeyCode.F);yield return Until(()=>Relaxed,"cab");
        yield return TapOptic();Require(VcsVehicle.OpticActive,"optic");
    }

    IEnumerator Budget(Sample sample)
    {
        stage="Measure";synthetic=true;pixel=new Vector3(-50,-50);
        foreach(var m in new[]{"DrawFieldHud","FieldChart","Tick","UpdateCamera","MaskCab","UnmaskCab","ScreenPlate","TrackGate"})
            WatchBudget(V,m);
        WatchBudget(AccessTools.Inner(V,"CabMonitor"),"Update");
        WatchBudget(typeof(Vcs),"Update");
        WatchBudget(typeof(Vcs),"OnGUI");
        WatchBudget(typeof(VcsDatalink),"DrawCore");
        WatchBudget(typeof(VcsDatalink),"MonitorContacts");
        VcsVehicle.Take(hull,VehicleSeat.Gunner);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Gunner&&VcsView.Camera,"crew occupied");
        yield return Pause(.54f,5);
        var opfor=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=pilot.HQ);
        var d=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="Truck2-M");
        goalDensity=Mathf.Clamp(density.Value,72,256);
        int columns=goalDensity>72?24:12;
        for(int i=0;i<goalDensity+60&&contactsOnRange.Count<goalDensity;i++)
        {
            // Different ranges, teams and bearings. Keep the vehicle pool
            // passive and use the same positions throughout the measurements.
            float r=1250f+(i/columns)*565f;
            float a=((i%columns)-(columns-1)*.5f)*(1.248f/columns)+(i/columns%2)*.037f;
            var point=new GlobalPosition(27914f+r*Mathf.Cos(a),139f,-19320f+r*Mathf.Sin(a));
            if(!SquadCommandUI.TryMapGround(point,out var ground))continue;
            ground.y+=1.3f;
            bool enemy=contactsOnRange.Count%3!=0;
            var unit=Spawner.i.SpawnVehicle(d.unitPrefab,ground,Quaternion.identity,Vector3.zero,enemy?opfor:pilot.HQ,"Plot_"+i,1f,true,null);
            Require(unit,"Stress vehicle unavailable");
            unit.rb.constraints=RigidbodyConstraints.FreezeAll;
            contactsOnRange.Add(unit);
            reportList.Add(enemy?new TrackingInfo(unit):null);
            if(contactsOnRange.Count%4==0)yield return null;
        }
        yield return Pause(1.3f);
        yield return RecordCost("Cab");
        yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"panel");
        if(!Operator){Key(6);yield return Pause(.2f);}
        Require(Operator,"MBT FCS");
        yield return RecordCost("Map");
        yield return Pulse(KeyCode.F);yield return Until(()=>Relaxed,"cab");
        yield return Pulse(KeyCode.V);yield return Until(()=>VcsVehicle.TurretActive,"V");
        yield return RecordCost("Turret");
        yield return Capture(sample,'C',"Picture");
        yield return TapOptic();Require(VcsVehicle.OpticActive,"optic");
        yield return RecordCost("Sight");
        yield return Capture(sample,'C',"Sight");
        ReleaseSeat();synthetic=false;
        foreach(var unit in contactsOnRange)if(unit)Spawner.i.ServerObjectManager.Destroy(unit.gameObject);
        contactsOnRange.Clear();reportList.Clear();
        yield return Pause(.3f);
    }
}
