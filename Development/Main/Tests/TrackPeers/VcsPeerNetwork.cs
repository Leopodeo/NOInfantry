using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

// Local agentic group only. Remote client uses the real seat handshake,
// track selection, safety and trigger code. No test-generated packets.
[BepInPlugin("leo.vcs.tracknet","Private track handoff","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static T Field<T>(string name)=>(T)AccessTools.Field(V,name).GetValue(null);
    static object Get(object o,string name)=>o==null?null:AccessTools.Field(o.GetType(),name).GetValue(o);
    static object Call(string name,params object[] args)=>AccessTools.Method(V,name).Invoke(null,args);
    static VcsPeerTest self;
    Harmony hooks;
    ConfigEntry<int> step;
    GroundVehicle bus;
    Player original;
    Aircraft plane;
    FactionHQ own;
    bool ready,host,parked,unchanged=true,targets,accepted,distinct,complete;
    bool sawAuto,keptAuto,autoReturned,takingOver,releasedStick,drive,switched,travelled;
    bool sawPark,parkHeld,parkFree,cycleStopped,markHeld,markDropped,retookSight;
    int manualShots;
    float firstFraction=2,maxFraction;
    bool reloadConfirmed;
    float parkSince,freeSince,cycleGap;
    Vector3 stoppedAt,cycledAt;
    GlobalPosition origin;
    float holdAt,slip,angle,cycleAt,cycleSlip;
    GroundVehicle truck;
    Vector3 sightAim;
    static bool left;
    static int steerAt;
    static bool Mouse(int i)=>i==0&&left;
    static float Move(string axis)=>Time.frameCount==steerAt&&axis=="Mouse X"?105f/Vcs.LookScale:0;
    object StationRef=>host?Field<IList>("active").Count>0?Field<IList>("active")[0]:null:Field<object>("mine");
    static Vector3 Axis(VehicleIntent x)=>Quaternion.Euler(x.Pitch,x.Azimuth,0)*Vector3.forward;
    static Vector3 Bore(object l,byte slot)
    {
        var m=((Array)Get(l,"Mounts")).GetValue(slot);
        var dir=(Get(m,"Elevation") as Transform??(Transform)Get(m,"Muzzle")).forward;
        return Mathf.Abs(dir.y)>.996f?((Turret)Get(m,"Turret")).transform.forward:dir;
    }
    void InspectBrake(object l,VehicleIntent x)
    {
        bool parkedNow=(bool)Get(l,"ParkBrake");
        if(parkedNow)
        {
            Require(x.Brake&&!x.AutoDrive&&!parkFree,"PARK disagrees with pedals or re-latched");
            if(!sawPark){sawPark=true;parkSince=Time.unscaledTime;}
            Require(freeSince==0,"A delayed pose re-applied PARK");
            if(Time.unscaledTime-parkSince>.85f)
            {
                Require(VcsVehicle.Driving(bus),"PARK did not reserve the brakes");
                parkHeld=true;
            }
        }
        else if(sawPark)
        {
            Require(parkHeld&&(host||prev==16||freeSince!=0),"A delayed pose cleared PARK");
            Require(!x.Brake&&x.AutoDrive,"Released PARK retained the pedals");
            if(freeSince==0)freeSince=Time.unscaledTime;
            parkFree|=Time.unscaledTime-freeSince>.85f&&!VcsVehicle.Driving(bus);
        }
    }
    // Observe the actual unmodified owner packet after the game accepts it.
    // Keep the first released bore, every acknowledgement and the final error
    // separate from the existing worst-drift sample on each peer.
    sealed class BearingTrace
    {
        internal float Started,Next,AckDelay=-1,Correction,HostDrift,Residual;
        internal uint FirstAck,LastAck;
        internal Vector3 Released,FirstHost,LastHost;
        internal bool Done;
    }
    readonly BearingTrace mainStop=new(),nextStop=new();
    float nextSlew;
    static float Yaw(Vector3 d)=>Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
    static float Pitch(Vector3 d)=>-Mathf.Asin(Mathf.Clamp(d.y,-1,1))*Mathf.Rad2Deg;
    void TraceRing(string label,object l,VehicleIntent x,Vector3 bore,BearingTrace trace=null)
    {
        string suffix=trace==null?"":$" age={Time.unscaledTime-trace.Started:F3} moved={Vector3.Angle(trace.Released,bore):F3} ack={trace.LastAck} ackDelay={trace.AckDelay:F3} authoritative={Yaw(trace.LastHost):F2}/{Pitch(trace.LastHost):F2} residual={trace.Residual:F3}";
        Logger.LogInfo($"RING {label} host={host} time={Time.unscaledTime:F3} frame={Time.frameCount} fixed={Time.fixedTime:F3} seq={Get(l,"Sequence")} pose={Get(l,"Frame")} stop={Get(l,"LastStop")} slot={x.Weapon} hull={Yaw(bus.transform.forward):F2} command={x.Azimuth:F2}/{x.Pitch:F2} bore={Yaw(bore):F2}/{Pitch(bore):F2} error={Vector3.Angle(bore,Axis(x)):F3}{suffix}");
    }
    static void StopPose(byte[] __0)
    {
        if(!self||!self.ready||self.host||!self.bus||self.bus.definition.jsonKey!="MBT1"||
            __0==null||__0.Length!=57||(__0[25]&32)==0||__0[27]>1)return;
        var trace=__0[27]==0?self.mainStop:self.nextStop;
        if(trace.Started==0||trace.Done)return;
        var l=self.StationRef;
        if(l==null||(uint)Get(l,"Token")!=BitConverter.ToUInt32(__0,0)||
            (uint)Get(l,"Frame")!=BitConverter.ToUInt32(__0,4)||!(bool)Get(l,"HoldBearing"))return;
        var x=(VehicleIntent)Get(l,"Input");
        uint ack=BitConverter.ToUInt32(__0,53),since=(uint)Get(l,"LastStop");
        if(x.Weapon!=__0[27]||since==0||unchecked((int)(ack-since))<0)return;
        var axis=Quaternion.Euler(BitConverter.ToSingle(__0,32),BitConverter.ToSingle(__0,28),0)*Vector3.forward;
        if((__0[25]&64)==0)axis=self.bus.transform.rotation*axis;
        trace.LastHost=axis;trace.LastAck=ack;
        if(trace.AckDelay<0)
        {
            trace.FirstHost=axis;trace.FirstAck=ack;
            trace.AckDelay=Time.unscaledTime-trace.Started;
            trace.Correction=Vector3.Angle(axis,trace.Released);
            var bore=Bore(l,x.Weapon);
            trace.Residual=Vector3.Angle(axis,bore);
            self.TraceRing("ack",l,x,bore,trace);
        }
        trace.HostDrift=Mathf.Max(trace.HostDrift,Vector3.Angle(trace.FirstHost,axis));
    }
    // Preserve the original windows: host immediately, client from 400 ms.
    // Prove agreement with the host separately, even if a stale client is still.
    bool CheckStop(object l,VehicleIntent x,ref float at,ref Vector3 captured,ref float creep)
    {
        var trace=x.Weapon==0?mainStop:nextStop;
        var bore=Bore(l,x.Weapon);
        if(at==0)
        {
            at=trace.Started=Time.unscaledTime;
            trace.Released=bore;
            if(host)trace.FirstHost=trace.LastHost=Axis(x);
        }
        float age=Time.unscaledTime-at;
        if(host)
        {
            trace.LastHost=Axis(x);
            trace.HostDrift=Mathf.Max(trace.HostDrift,Vector3.Angle(trace.FirstHost,trace.LastHost));
        }
        trace.Residual=host||trace.AckDelay>=0?Vector3.Angle(trace.LastHost,bore):-1;
        if(Time.unscaledTime>=trace.Next)
        {
            TraceRing(trace.Next==0?"release":"holding",l,x,bore,trace);
            trace.Next=Time.unscaledTime+.075f;
        }
        if(captured==default)
        {
            if(!host&&age<.40f)return false;
            captured=bore;
            if(x.Weapon==0)angle=Vector3.Angle(bus.transform.forward,bore);
        }
        creep=Mathf.Max(creep,Vector3.Angle(captured,bore));
        if(age<1f)return false;
        trace.Done=true;
        Logger.LogInfo($"REMOTE stop host={host} store={x.Weapon} drift={creep:0.00} firstTurn={angle:0.00} switchGap={cycleGap:0.00} firstAck={trace.FirstAck} lastAck={trace.LastAck} ackDelay={trace.AckDelay:F3} correction={trace.Correction:F3} hostDrift={trace.HostDrift:F3} residual={trace.Residual:F3}");
        Require(creep<2f&&angle>8,"Insufficient traverse or continued slew on store "+x.Weapon);
        Require(host||trace.AckDelay>=0,"No matching host stop acknowledgement on store "+x.Weapon);
        Require(trace.HostDrift<2f&&trace.Residual<2f,"Authoritative and physical bores disagree on store "+x.Weapon);
        return true;
    }
    void SpawnTruck()
    {
        var enemy=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=own);
        var model=Encyclopedia.i.vehicles.First(d=>d.jsonKey=="Truck2-M");
        var point=bus.transform.position+bus.transform.forward*650;
        Require(SquadCommandUI.TryMapGround(point.ToGlobalPosition(),out var at),"No ground for range contact");
        at.y+=1.35f;
        truck=Spawner.i.SpawnVehicle(model.unitPrefab,at,Quaternion.identity,Vector3.zero,enemy,"Gunner range truck",1f,true,null);
        Require(truck&&truck.rb,"Missing range contact");
        truck.rb.constraints=RigidbodyConstraints.FreezeAll;
    }
    void ReportTruck()
    {
        if(Time.time<nextScan||!cycleStopped)return;
        nextScan=Time.time+.2f;
        if(!host&&!truck)
            truck=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>v&&v.definition&&
                v.definition.jsonKey=="Truck2-M"&&v.HQ.Value&&v.HQ.Value!=own);
        if(!truck||truck.disabled)return;
        var report=new TrackingInfo(truck);
        report.UpdateInfo(truck.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;
        own.trackingDatabase[truck.persistentID]=report;
        NativeContacts.Reset();
        targets=NativeContacts.KnownEnemy(own,truck);
    }
    void Inspect()
    {
        object l=StationRef;if(l==null)return;
        var x=(VehicleIntent)Get(l,"Input");
        manualShots=Math.Max(manualShots,(int)Get(l,"Shots"));
        if(manualShots==1&&!reloadConfirmed&&x.Weapon==0)
        {
            // Validate host time and the actual unicast client display path
            // independently. An observer gets neither private supply byte.
            if(host)
                reloadConfirmed=(float)Get(l,"CycleLength")>.2f&&(float)Get(l,"CycleLeft")>0;
            else
            {
                object[] sample={l,0f,0f};
                if((bool)Call("ReloadProgress",sample))
                {
                    float f=(float)sample[1],left=(float)sample[2];
                    Require(f>=0&&f<=1&&left>0,"Invalid remote reload indication");
                    firstFraction=Mathf.Min(firstFraction,f);
                    maxFraction=Mathf.Max(maxFraction,f);
                    reloadConfirmed=maxFraction-firstFraction>.035f;
                }
            }
        }
        if(!markDropped)Require(!x.Fire&&manualShots==0,"Unexpected gun input or shot before direct trigger");
        else
        {
            Require(manualShots<=1,"More than one shot for one direct press");
            if(x.Fire)Require(x.Aim&&!x.AutoGun&&(Get(l,"Order")==null),"Fire escaped the direct scope");
            if(!host&&manualShots==1)left=false;
        }
        InspectBrake(l,x);
        if(x.AutoGun)
        {
            Require(!takingOver,"Manual takeover reverted to AUTO");
            sawAuto=true;
            keptAuto|=x.Weapon==1;
            autoReturned|=keptAuto&&x.Weapon==0;
            return;
        }
        if(!sawAuto)return;
        Require(autoReturned,"Changing a store took the turret out of AUTO");
        bool holding=(bool)Get(l,"HoldBearing");
        if(!holding)takingOver=true;
        if(!takingOver)return;
        if(!holding&&!switched&&Time.unscaledTime>=nextSlew)
        {
            TraceRing("slew",l,x,Bore(l,x.Weapon));
            nextSlew=Time.unscaledTime+.12f;
        }
        if(!releasedStick&&holding&&x.Weapon==0)
            releasedStick=CheckStop(l,x,ref holdAt,ref stoppedAt,ref slip);
        if(releasedStick&&!switched&&x.Weapon==0&&!holding)
            cycleGap=Mathf.Max(cycleGap,Vector3.Angle(Axis(x),Bore(l,0)));
        if(releasedStick&&x.Weapon==1&&!cycleStopped)
        {
            switched=true;
            if(holding)
            {
                Require(cycleGap>15,"Second drag was already on target before cycling");
                cycleStopped=CheckStop(l,x,ref cycleAt,ref cycledAt,ref cycleSlip);
            }
        }
        ReportTruck();
        if(truck&&x.Weapon==0&&x.Aim)
        {
            var op=Get(l,"Order");
            if(op!=null)
            {
                Require(Get(op,"Track") as Unit==truck&&!(bool)Get(op,"Lost"),"Gunner lost range report");
                var aim=truck.transform.position-bus.transform.position;
                markHeld|=Vector3.Angle(aim,Axis(x))<6&&Vector3.Angle(aim,Bore(l,0))<6;
            }
            else if(markHeld&&holding)markDropped=true;
            else if(markDropped&&!holding&&!retookSight)
            {
                // Both peers know the test sight is 65 degrees right of hull heading.
                var expected=host?Quaternion.AngleAxis(65,Vector3.up)*Vector3.ProjectOnPlane(bus.transform.forward,Vector3.up):sightAim;
                retookSight=Vector3.Angle(Axis(x),expected)<2&&Vector3.Angle(Bore(l,0),expected)<3;
            }
        }
        if(host)
        {
            var cmd=bus.UnitCommand.GetCommandCached();
            drive|=cmd.player&&cmd.player==(Player)Get(l,"Player");
            travelled|=drive&&Vector3.Distance(origin.ToLocalPosition(),bus.transform.position)>2;
        }
        else drive|=Field<float>("flagUntil")>Time.unscaledTime;
    }
    int prev,errors,faults;
    float settled,nextScan;
    string reason="";
    bool Own=>bus&&VcsVehicle.Active&&VcsVehicle.Local==bus;
    bool Station=>Own&&VcsVehicle.Seat==VehicleSeat.Gunner;
    bool Tracking=>Station&&VcsVehicle.ReticleState==VehicleSignal.Ready&&Field<IList>("targets").Count==2&&!((VehicleIntent)Get(StationRef,"Input")).Fire;
    bool Released=>!VcsVehicle.Pending&&!Own&&(!host||StationRef==null)&&Field<IDictionary>("armed").Count==0&&Field<IDictionary>("reserved").Count==0;
    readonly List<uint> launches=new();
    Aircraft[] team;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ackDelay",mainStop.AckDelay},{"ackSeq",mainStop.LastAck},{"releasedYaw",Yaw(mainStop.Released)},
        {"hostYaw",Yaw(mainStop.LastHost)},{"correction",mainStop.Correction},{"hostDrift",mainStop.HostDrift},{"residual",mainStop.Residual},
        {"cycleAckDelay",nextStop.AckDelay},{"cycleCorrection",nextStop.Correction},{"cycleHostDrift",nextStop.HostDrift},{"cycleResidual",nextStop.Residual},
        {"autoStore",keptAuto},{"autoReturn",autoReturned},{"parkHeld",parkHeld},{"parkFree",parkFree},
        {"cycleStopped",cycleStopped},{"cycleSlip",cycleSlip},{"cycleGap",cycleGap},
        {"cleared",host&&prev==22&&!truck},{"markHeld",markHeld},{"markDropped",markDropped},{"retookSight",retookSight},
        {"auto",sawAuto},{"manual",takingOver},{"stopped",releasedStick},{"drive",drive},{"switched",switched},
        {"moved",travelled},{"creep",slip},{"angle",angle},{"notice",Vcs.Notice??""},
        {"ready",ready},{"step",prev},{"parked",parked},{"seat",VcsVehicle.Seat.ToString()},
        {"status",VcsVehicle.ReticleState.ToString()},{"station",Station},{"tracking",Tracking},{"targets",targets},
        {"accepted",accepted},{"fired",bus&&bus.definition.jsonKey=="MBT1"?manualShots:host?launches.Count:VcsVehicle.ShotCount},{"distinct",distinct},{"complete",complete},
        {"reloadConfirmed",reloadConfirmed},
        {"released",Released},{"unchanged",unchanged},{"errors",errors},{"faults",faults},{"reason",reason}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"Private peer sequence");
        hooks=new Harmony("leo.vcs.tracknet");
        foreach(var name in new[]{"ReadControls","Commands","CrewTriggers","get_SeatDrag","CycleControl"})
            hooks.Patch(AccessTools.Method(V,name),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        hooks.Patch(AccessTools.Method(V,"Pose",new[]{typeof(byte[])}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(StopPose)));
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),
            typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Launch)));
        Application.logMessageReceived+=WatchLogs;
    }
    void OnDestroy(){Application.logMessageReceived-=WatchLogs;self=null;hooks?.UnpatchSelf();}
    static void Launch(Missile __result,Unit __4,Unit __5)
    {
        if(self&&self.host&&self.bus==__5&&__result&&__result.IsServer)
        {
            self.launches.Add(__4?__4.persistentID.Id:0);
            self.Logger.LogInfo("TRACKNET native launch "+self.launches.Count+" target "+__4);
        }
    }
    void WatchLogs(string text,string stack,LogType kind)
    {
        if(ready&&(kind==LogType.Exception||kind==LogType.Error||kind==LogType.Assert))faults++;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static int pressFrame;
    static bool Held(KeyCode k)=>k==KeyCode.Space&&pressFrame==Time.frameCount;
    static IEnumerable<CodeInstruction> IsolatedInput(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var click=AccessTools.Method(typeof(Input),"GetMouseButton");
        var motion=AccessTools.Method(typeof(Input),"GetAxisRaw");
        var key=AccessTools.Method(V,"Held");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(click))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Mouse));
            else if(op.Calls(motion))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Move));
            else if(op.Calls(key))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Held));
            yield return op;
        }
    }
    void Contacts()
    {
        var enemy=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=own);
        var model=Encyclopedia.i.aircraft.First(d=>d.jsonKey=="UtilityHelo1");
        foreach(int s in new[]{-1,1})
        {
            var load=new Loadout();
            foreach(var set in model.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)load.WeaponSlots().Add(null);
            var position=bus.transform.position+bus.transform.forward*2120+bus.transform.right*310*s+Vector3.up*480;
            var target=Spawner.i.SpawnAircraft(null,model.unitPrefab,load,1,default(LiveryKey),position.ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,null,enemy,"Range contact "+s,1,1);
            target.HQ.Value=enemy;target.rb.constraints=RigidbodyConstraints.FreezeAll;
            foreach(var t in target.GetComponentsInChildren<Turret>(true))t.enabled=false;
        }
        Physics.SyncTransforms();
    }
    static void Require(bool good,string message){if(!good)throw new InvalidOperationException(message);}
    void Begin(int n)
    {
        prev=n;
        if(n==1)VcsVehicle.Take(bus,VehicleSeat.Gunner);
        if(n==6)
        {
            Require(Station,"Remote gunner lost");
            // Headless clients intentionally skip cab geometry and lens creation.
            // Provide only lens settings so real optic/trigger paths can run.
            if(Field<object>("lens")==null)Call("SetLens",StationRef);
            VcsVehicle.ChooseView(0);Call("ToggleWeapons");
        }
        if(n==13)
        {
            VcsVehicle.ChooseView(1);
            Require(VcsVehicle.OpticActive,"Cannot open headless sight");
            Call("CycleControl");
        }
        if(n==14)
        {
            Require(keptAuto,"AUTO dropped while browsing");
            Call("SwitchMount",0);VcsVehicle.ChooseView(0);
        }
        if(n==15)Call("BrakeSelector");
        if(n==7||n==9){steerAt=Time.frameCount+1;left=true;}
        if(n==8)left=false;
        if(n==10)
        {
            Require(Station&&left&&(bool)Get(StationRef,"OngoingSlew"),"Expected a live second drag");
            Call("CycleControl");left=false;
        }
        if(n==17)SpawnTruck();
        if(n==18)
        {
            Require(Station&&truck&&targets&&cycleStopped,"No ground contact or second stop");
            Call("SwitchMount",0);VcsVehicle.ChooseView(4);
            Require(!((VehicleIntent)Get(StationRef,"Input")).Fire,"Live trigger on manual seat change");
            VcsVehicle.ChooseView(1);
            // Exercise the real map designation rather than fabricating a card.
            Call("ToggleTrack",truck);
            Require(Get(StationRef,"Order")!=null,"Truck designation refused");
            Require(Get(Get(StationRef,"Order"),"Track") as Unit==truck&&!((VehicleIntent)Get(StationRef,"Input")).Fire,"Truck mark lost or fired before a trigger");
        }
        if(n==19)
        {
            var l=StationRef;
            Require(markHeld&&Get(l,"Order")!=null,"Expected settled lock");
            var view=((Quaternion)Call("SensorRotation",l)).eulerAngles;
            float bearing=bus.transform.eulerAngles.y+65;
            Call("PanSight",l,Mathf.DeltaAngle(view.y,bearing),Mathf.DeltaAngle(view.x,0));
            sightAim=(Quaternion)Call("SensorRotation",l)*Vector3.forward;
            Require(Vector3.Angle(sightAim,Bore(l,0))>50,"Sight did not move away from lock");
            Call("DropLock",l,false);
            Require(Vector3.Angle(sightAim,(Quaternion)Call("SensorRotation",l)*Vector3.forward)<.1f,"Camera snapped on clear");
        }
        if(n==20)
        {
            Require(markDropped&&VcsVehicle.OpticActive&&!Field<bool>("safe"),"Optic not ready for fresh press");
            left=true;
        }
        if(n==16)
        {
            Require(retookSight&&Station,"Optic did not retake manual aim");
            Require(manualShots==1&&reloadConfirmed,"No single shot and confirmed station reload");
            left=false;VcsVehicle.ChooseView(0);Call("BrakeSelector");
        }
        if(n==22&&host)
        {
            Require(truck&&StationRef==null,"Missing range contact or occupied gunner station at cleanup");
            own.trackingDatabase.Remove(truck.persistentID);
            Spawner.i.ServerObjectManager.Destroy(truck.gameObject);
            truck=null;
        }
        if(n==11)
        {
            Require(Station&&markDropped&&retookSight,"Station or sight handback lost before driving");
            Require(manualShots==1&&VcsVehicle.ShotCount==1&&
                !((VehicleIntent)Get(StationRef,"Input")).Fire,"Expected only the earlier scoped shot before driving");
            Call("Order",bus.transform.position+bus.transform.forward*74);
        }
        if(n==12)VcsVehicle.Release();
        if(n==2)Contacts();
        if(n==3)
        {
            Require(Station&&targets,"No assigned seat or reports");
            Call("ToggleConsole",true);Call("SetOperatorPage",true);
            Call("ToggleTrack",team[0]);Call("ToggleTrack",team[1]);
            Logger.LogInfo("TRACKNET selected tracks "+Field<IList>("targets").Count);
        }
        if(n==4)
        {
            Require(Tracking,"Not ready");
            pressFrame=Time.frameCount+1;
        }
        if(n==5){Require(complete&&VcsVehicle.ShotCount==2,"Control not complete");VcsVehicle.Release();}
    }
    void LateUpdate()
    {
        if(!self||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||errors!=0)return;
        try{Observe();}
        catch(Exception e)
        {
            errors++;reason=e.GetBaseException().Message;
            Logger.LogError($"TRACKNET step={prev} {e}");
            if(Own)VcsVehicle.Release();
        }
    }
    void Observe()
    {
        parked=GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&player.Aircraft&&
            !player.Aircraft.disabled&&!player.Aircraft.HasEjected()&&player.Aircraft.IsLanded()&&
            player.Aircraft.rb&&player.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
        if(!ready)
        {
            if(!parked)return;
            if(!bus)bus=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>
                v&&v.definition&&(v.definition.jsonKey=="Linebreaker_SAM"||v.definition.jsonKey=="MBT1")&&v.HQ.Value==player.HQ);
            if(!bus||bus.NetId==0||!VcsVehicle.Eligible(bus))return;
            if(settled==0)settled=Time.unscaledTime;
            if(Time.unscaledTime-settled<2)return;
            plane=player.Aircraft;origin=bus.transform.position.ToGlobalPosition();original=bus.Networkowner;host=bus.IsServer;ready=true;own=player.HQ;
        }
        if(prev!=step.Value)Begin(step.Value);
        unchanged&=bus&&bus.Networkowner==original&&parked&&player.Aircraft==plane;
        Require(unchanged,"Pilot or native owner changed");
        if(bus.definition.jsonKey=="MBT1"){Inspect();return;}
        if(Time.time>=nextScan)
        {
            nextScan=Time.time+.2f;
            if(team==null)
            {
                var enemies=FindObjectsOfType<Aircraft>().Where(a=>a&&a.HQ.Value&&a.HQ.Value!=own).OrderBy(a=>a.persistentID.Id).ToArray();
                if(enemies.Length==2)team=enemies;
            }
            if(team!=null)
            {
                foreach(var u in team)if(u&&!u.disabled)
                {
                    var r=new TrackingInfo(u);r.UpdateInfo(u.transform.position.ToGlobalPosition());r.lastSpottedTime=Time.timeSinceLevelLoad;
                    own.trackingDatabase[u.persistentID]=r;
                }
                NativeContacts.Reset();
                targets|=team.All(a=>a&&NativeContacts.KnownEnemy(own,a));
            }
        }
        if(host&&team!=null)
        {
            foreach(var station in Field<IList>("active"))
            {
                var card=Get(station,"Order");
                if(card!=null&&!(bool)Get(card,"Lost")&&Get(card,"Track") as Unit==team[0])accepted=true;
            }
            if(launches.Count==2)
                distinct|=launches[0]!=launches[1]&&launches[0]==team[0].persistentID.Id&&launches[1]==team[1].persistentID.Id;
        }
        if(!host&&prev==4&&VcsVehicle.ShotCount==2&&!Field<bool>("volleyActive")&&!((VehicleIntent)Get(StationRef,"Input")).Fire)complete=true;
    }
}
