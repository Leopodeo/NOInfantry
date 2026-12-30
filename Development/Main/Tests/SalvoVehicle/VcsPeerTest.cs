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

// Host-only Agentic fixture. Project the actual buttons and chart into
// the camera. Do not patch operator orders, weapon gates, cadence or ammo.
[BepInPlugin("leo.vcs.salvovehicle","VCS | mobile fire control","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static VcsPeerTest active;
    static T Field<T>(string name)=>(T)AccessTools.Field(V,name).GetValue(null);
    static object Call(string name,params object[] args)=>AccessTools.Method(V,name).Invoke(null,args);
    static object Get(object obj,string name)=>obj==null?null:AccessTools.Field(obj.GetType(),name).GetValue(obj);
    static object Lease=>Field<object>("mine");
    static object Mark=>Get(Lease,"Order");
    static object Program=>Get(Mark,"Salvo");
    static bool ValidMark=>Mark!=null&&!(bool)Get(Mark,"Lost");
    static int Size=>(int?)Get(Program,"Size")??1;
    static int Remaining=>(int?)Get(Program,"Remaining")??0;
    static string Result=>Get(Program,"Result") as string??"";
    static bool click;
    static Vector3 pixel=new Vector3(-50,-50);
    static Vector3 Pointer()=>pixel;
    static bool Down(int key)=>key==0&&click;
    ConfigEntry<int> step;
    Harmony adapter;
    GroundVehicle arty,mlrs,hull,track;
    Aircraft parked;
    Player owner;
    FactionHQ own,hostile;
    Weapon weapon;
    int current,errors,faults,emitted,shots,stock,spent,clicks;
    string reason="",prior="";
    float began,settled,first,gap,stopAt,nextReport;
    bool ready,launcher,screen,cycle,selection,dry,watch,complete,cease,quiet,released,trackLost,terrainDenied;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"parkDone",parkDone},{"parks",parks},{"releasedParks",releasedParks},{"ready",ready},{"step",current},{"screen",screen},{"seat",VcsVehicle.Seat.ToString()},
        {"status",VcsVehicle.ReticleState.ToString()},{"mark",Mark!=null},{"validMark",ValidMark},
        {"size",Size},{"remaining",Remaining},{"outcome",Result},{"clicks",clicks},{"cycle",cycle},
        {"selection",selection},{"dry",dry},{"emitted",emitted},{"shots",shots},{"spent",spent},
        {"complete",complete},{"gap",gap},{"cease",cease},{"quiet",quiet},{"released",released},
        {"trackLost",trackLost},{"terrainDenied",terrainDenied},{"errors",errors},{"faults",faults},
        {"reason",reason},{"notice",Vcs.Notice??""}
    };
    void Awake()
    {
        VcsCaptureFrame.Attach(gameObject);
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"1–7 cannon, 11–15 launcher");
        active=this;
        Application.logMessageReceived+=Log;
        adapter=new Harmony("leo.vcs.salvovehicle");
        adapter.Patch(AccessTools.Method(V,"Held"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Steering)));
        foreach(var name in new[]{"Commands","ReadControls","ConsoleInput","CursorPoint"})
            adapter.Patch(AccessTools.Method(V,name),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        adapter.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        adapter.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),
            typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Emission)));
    }
    void OnDestroy(){Application.logMessageReceived-=Log;active=null;adapter?.UnpatchSelf();}
    void Log(string text,string stack,LogType kind)
    {
        if(!watch||kind!=LogType.Error&&kind!=LogType.Exception&&kind!=LogType.Assert)return;
        if(faults++==0)reason=text.Length>140?text.Substring(0,140):text;
    }
    static void Emission(Missile __result,Unit __4,Unit __5)
    {
        var q=active;
        if(!q||!q.watch||__5!=q.hull||!__result||!__result.IsServer)return;
        q.emitted++;
        if(q.emitted==1)q.first=Time.time;
        if(q.emitted==2)q.gap=Time.time-q.first;
        if(q.launcher?__4!=q.track:__4||!__result.GetComponent<InertialSeekerShell>())
        {q.errors++;q.reason="Native emission used the wrong target or shell";}
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static IEnumerable<CodeInstruction> IsolatedInput(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var pos=AccessTools.PropertyGetter(typeof(Input),"mousePosition");
        var press=AccessTools.Method(typeof(Input),"GetMouseButtonDown");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(pos))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Pointer));
            else if(op.Calls(press))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Down));
            yield return op;
        }
    }
    static void Check(bool success,string detail){if(!success)throw new Exception(detail+" / "+Vcs.Notice);}
    void Click(Vector3 p)
    {
        Check(screen,"Screen is not settled");
        pixel=p;click=true;
        try{Call("ConsoleInput");clicks++;}
        finally{click=false;pixel=new Vector3(-50,-50);}
    }
    void Key(int physical)
    {
        var local=(Vector3)Call("CabPivot",physical);
        if(physical>11)local.z-=.020f;
        var p=VcsView.Camera.WorldToScreenPoint(Field<Transform>("face").TransformPoint(local));
        Check((int)Call("HardwareIndex",p)==(physical==12?-2:Array.IndexOf(Field<int[]>("keyRows"),physical)),
            "Physical key "+physical+" failed hit test");
        Click(p);
    }
    void Chart(Vector3 location)
    {
        var p=(Vector2)Call("ToChart",location);
        Check(Field<Rect>("chart").Contains(p),"Mark is not on chart");
        var face=(Rect)Call("Face");
        Click(new Vector3(face.x+p.x/820f*face.width,Screen.height-(face.y+p.y/428f*face.height),0));
    }
    Vector3 TestPoint()
    {
        var limits=weapon.info.targetRequirements;
        float distance=step.Value==21?Field<float>("span")*.22f:Mathf.Clamp(launcher?7500:5200,limits.minRange+350,limits.maxRange*.72f);
        for(int i=0;i<32;i++)
        {
            var axis=Quaternion.AngleAxis((i%2==0?1:-1)*i*7,Vector3.up)*Vector3.right;
            var at=hull.transform.position+axis*distance;
            if(!Physics.Raycast(at+Vector3.up*5000,Vector3.down,out var hit,10000f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
               hit.point.y<2||Mathf.Abs(hit.point.y-hull.transform.position.y)>160||hit.normal.y<.92f)continue;
            if(Field<Rect>("chart").Contains((Vector2)Call("ToChart",hit.point)))return hit.point;
        }
        throw new Exception("No usable map surface found");
    }
    void Report()
    {
        if(!track||track.disabled||Time.time<nextReport)return;
        nextReport=Time.time+.2f;
        var observation=new TrackingInfo(track);
        observation.UpdateInfo(track.transform.position.ToGlobalPosition());
        observation.lastSpottedTime=Time.timeSinceLevelLoad;
        own.trackingDatabase[track.persistentID]=observation;NativeContacts.Reset();
    }
    void SetupMark()
    {
        Key(12);
        Check((bool)Get(Lease,"ParkBrake"),"PARK lever released");
        anchor=hull.transform.position.ToGlobalPosition();route=hull.GetDestination();
        Key(6); // R1 ARTY
        if(!launcher)Key(1); // L2 point
        if(launcher&&Field<float>("span")<=15000)Call("StepScale",1);
        weapon=(Weapon)Get(AccessTools.PropertyGetter(V,"CurrentMount").Invoke(null,null),"Weapon");
        Check(weapon&&(launcher?weapon is MissileLauncher:weapon is Gun),"Wrong native store");
        var point=TestPoint();
        stock=weapon.GetAmmoTotal();
        Check(stock>=(launcher?2:5),"Insufficient native stock");
        watch=true;
        Chart(point);
        if(!launcher)
        {
            Check(Mark!=null&&(uint)Get(Mark,"Contact")==0,"No ground designation");
            return;
        }
        terrainDenied=Mark==null&&VcsVehicle.ShotCount==0;
        Check(terrainDenied,"MLRS accepted a terrain point");
        // A live reported target for the optional loss case. Never inject
        // an aim solution or a trigger. The game validates the report.
        var prefab=Encyclopedia.i.vehicles.First(d=>d&&d.jsonKey=="MBT1").unitPrefab;
        track=Spawner.i.SpawnVehicle(prefab,(point+Vector3.up*.3f).ToGlobalPosition(),Quaternion.identity,
            Vector3.zero,hostile,"Salvo probe contact",1,true,null);
        Check(track&&track.HQ.Value==hostile,"No opposing test unit");
        foreach(var turret in track.GetComponentsInChildren<Turret>(true))turret.enabled=false;
        Report();
    }
    void ProgramTwo()
    {
        if(launcher)
        {
            Check(track&&!track.disabled&&NativeContacts.KnownEnemy(own,track),"Unavailable reported contact");
            Chart(track.transform.position);
            Check(Get(Mark,"Track") as Unit==track,"Wrong MLRS mark");
        }
        Check(ValidMark&&Size==1,"Mark did not default to single");
        foreach(int n in new[]{2,3,6,1,2}){Key(4);Check(Size==n,"L5 program did not cycle to "+n);}
        selection=true;
        dry=Remaining==0&&ValidMark&&VcsVehicle.ShotCount==0&&emitted==0&&
            !((VehicleIntent)Get(Lease,"Input")).Fire&&!(bool)Get(Lease,"Pulling");
        Check(dry,"Selecting quantity started a firing program");
    }
    void Change(int next)
    {
        current=next;began=Time.unscaledTime;
        switch(current)
        {
            case 1:case 11:
                launcher=current==11;hull=launcher?mlrs:arty;owner=hull.Networkowner;
                VcsVehicle.Take(hull,VehicleSeat.Commander);
                Check(VcsVehicle.Local==hull,"Seat not granted");
                Call("ToggleConsole",true);break;
            case 2:case 12:SetupMark();break;
            case 3:case 13:ProgramTwo();break;
            case 4:case 14:Key(9);Check(Remaining==2,"Two-shot program did not start");
                Key(4);Check(Remaining==2&&Size==2,"L5 reprogrammed an active salvo");break;
            case 5:Check(complete&&ValidMark,"First salvo lost its designation");
                Key(4);
                Check(Size==3&&ValidMark&&Remaining==0,"Unable to set a new program on the existing mark");break;
            case 6:Key(9);Check(Remaining==3,"Three-shot program did not start");break;
            case 7:case 15:
                Check(quiet,"No quiet period before release");
                var finalMark=Mark;
                Key(11);
                Check(!VcsVehicle.ConsoleOpen&&ReferenceEquals(finalMark,Mark)&&ValidMark==!launcher&&Remaining==0,
                    "Closing the display changed the completed fire order");
                Check(Protected,"Closing the display released PARK");
                VcsVehicle.Release();Check(Mark==null,"Vehicle release retained order");break;
            default:throw new Exception("Unknown step "+next);
        }
    }
    // Separate two-hull parking regression. The real map/lever, ownership and
    // vehicle simulation are used. Synthetic steering is confined to this probe.
    static bool pressDrive;
    static bool Steering(KeyCode __0,ref bool __result)
    {
        if(!pressDrive||__0!=KeyCode.W&&__0!=KeyCode.D)return true;
        __result=true;return false;
    }
    bool parkDone;
    int parks,releasedParks,phase,vehicleIndex;
    float until;
    GlobalPosition anchor,route;
    bool Protected=>Lease!=null&&(bool)Get(Lease,"ParkBrake")&&VcsVehicle.Driving(hull);
    void Parking()
    {
        if(parkDone||Time.unscaledTime<until)return;
        void Next(float gap){phase++;until=Time.unscaledTime+gap;}
        void Sample(string action)
        {
            var input=(VehicleIntent)Get(Lease,"Input");
            var d=anchor.ToLocalPosition()-hull.transform.position;d.y=0;
            bool same=hull.GetDestination()==route;
            bool safe=Protected&&same&&!input.AutoDrive&&input.Brake&&input.Throttle==0&&input.Turn==0;
            if(safe)parks++;
            Logger.LogInfo($"PARK_CHECK {hull.definition.jsonKey} {action} seat={VcsVehicle.Seat} latch={Get(Lease,"ParkBrake")} driving={VcsVehicle.Driving(hull)} auto={input.AutoDrive} brake={input.Brake} routeSame={same} speedInput={input.Throttle} steering={input.Turn} delta={d.magnitude:F3} notice={Vcs.Notice}");
        }
        screen=VcsVehicle.ConsoleOpen&&VcsView.Camera&&Field<float>("transition")>.985f;
        switch(phase)
        {
            case 0:
                hull=vehicleIndex==0?arty:mlrs;
                VcsVehicle.Take(hull,VehicleSeat.Commander);
                Check(VcsVehicle.Local==hull,"No commander");
                Call("ToggleConsole",true);Next(.75f);break;
            case 1:
                if(!screen)return;
                Check(!Field<bool>("operatorPage")&&!Field<bool>("drivePage"),"NAV unavailable");
                Key(12);Next(.5f);break;
            case 2:
                Check(Protected,"Brake not applied");
                anchor=hull.transform.position.ToGlobalPosition();route=hull.GetDestination();
                weapon=(Weapon)Get(AccessTools.PropertyGetter(V,"CurrentMount").Invoke(null,null),"Weapon");
                Chart(TestPoint());Next(2.4f);break;
            case 3:
                Sample("NAV");
                if(!Protected)Key(12);
                Call("ToggleConsole",false);
                Next(.65f);break;
            case 4:
                route=hull.GetDestination();anchor=hull.transform.position.ToGlobalPosition();
                pressDrive=true;Next(.55f);break;
            case 5:
                pressDrive=false;Sample("W+D");if(!Protected)Call("BrakeSelector");
                Next(.6f);break;
            case 6:
                route=hull.GetDestination();anchor=hull.transform.position.ToGlobalPosition();
                VcsVehicle.Take(hull,VehicleSeat.Gunner);Next(.8f);break;
            case 7:
                Check(VcsVehicle.Seat==VehicleSeat.Gunner,"No gunner");
                Sample("gunner");VcsVehicle.Take(hull,VehicleSeat.Driver);Next(.8f);break;
            case 8:
                Check(VcsVehicle.Seat==VehicleSeat.Driver,"No driver");
                Sample("driver");VcsVehicle.Take(hull,VehicleSeat.Commander);Next(.8f);break;
            case 9:
                Check(VcsVehicle.Seat==VehicleSeat.Commander,"No commander");
                Sample("commander");
                if(!Protected)Call("BrakeSelector");
                Call("BrakeSelector");pressDrive=true;Next(.55f);break;
            case 10:
                pressDrive=false;
                var intent=(VehicleIntent)Get(Lease,"Input");
                if(!(bool)Get(Lease,"ParkBrake")&&!intent.Brake&&intent.Throttle>.9f)releasedParks++;
                VcsVehicle.Release();Next(.6f);break;
            case 11:
                Check(!VcsVehicle.Active&&!VcsVehicle.Driving(hull),"Did not return wheel");
                if(++vehicleIndex==2)parkDone=true;
                phase=0;break;
        }
    }

    void LateUpdate()
    {
        if(step==null||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Observe()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ||!p.Aircraft||p.Aircraft.disabled||
                !p.Aircraft.IsLanded()||!p.Aircraft.rb||p.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return;
            parked=p.Aircraft;own=p.HQ;
            hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
            var units=FindObjectsOfType<GroundVehicle>().Where(v=>v&&v.IsServer&&v.definition&&v.HQ.Value==own).ToArray();
            arty=units.FirstOrDefault(v=>v.definition.jsonKey=="HLT-MART");
            mlrs=units.FirstOrDefault(v=>v.definition.jsonKey=="Truck2-MLRS");
            if(!hostile||!VcsVehicle.Eligible(arty)||!VcsVehicle.Eligible(mlrs))return;
            if(settled==0)settled=Time.unscaledTime;
            if(Time.unscaledTime-settled<2)return;
            ready=true;
        }
        if(step.Value==21){Parking();return;}
        if(current!=step.Value)Change(step.Value);
        if(current==0)return;
        screen=VcsVehicle.ConsoleOpen&&VcsView.Camera&&Field<float>("transition")>.985f;
        Check(hull&&hull.Networkowner==owner,"Native owner changed");
        Report();
        if(!watch)return;
        if(current!=7&&current!=15)
        {
            var controls=(VehicleIntent)Get(Lease,"Input");
            var distance=anchor.ToLocalPosition()-hull.transform.position;distance.y=0;
            Check((bool)Get(Lease,"ParkBrake")&&!controls.AutoDrive&&controls.Brake&&controls.Throttle==0&&controls.Turn==0,
                "FCS input released parking brake");
            if(emitted!=shots)
                Logger.LogInfo($"PARK_SHOT {hull.definition.jsonKey} emitted={emitted} delta={distance.magnitude:F3} routeSame={route==hull.GetDestination()}");
            Check(distance.magnitude<1.5f,"Parked hull travelled over 1.5 m");
        }
        shots=Math.Max(shots,VcsVehicle.ShotCount);
        spent=stock-weapon.GetAmmoTotal();
        if(current==4)
        {
            cycle|=Remaining==1&&emitted==1&&shots==1&&ValidMark;
            complete=cycle&&Remaining==0&&ValidMark&&Result=="COMPLETE"&&shots==2&&emitted==2&&spent==2&&
                gap>0&&gap+.17f>=F.Get<float>(weapon,"fireInterval");
        }
        if(current==6&&shots==3&&emitted==3&&Remaining==2&&!cease)
        {
            Key(9);cease=Remaining==0&&ValidMark&&Result=="CEASED";stopAt=Time.time;
            Check(cease,"R4 did not cease during reload");
        }
        if(current==14&&emitted==1&&shots==1&&track&&!track.disabled)
        {
            track.DisableUnit();stopAt=Time.time;
        }
        if(current==14&&stopAt>0)
            trackLost|=Mark==null&&Remaining==0&&(bool)Get(Lease,"HoldBearing")&&
                Get(Lease,"Target")==null&&!((VehicleIntent)Get(Lease,"Input")).Fire&&!(bool)Get(Lease,"Pulling");
        if((current==6&&cease||current==14&&trackLost)&&stopAt>0)
        {
            int limit=launcher?1:3;
            Check(ValidMark==!launcher&&Remaining==0&&shots<=limit&&emitted<=limit,"A stopped program fired again");
            quiet=shots==limit&&emitted==limit&&spent==limit&&
                Time.time-stopAt>Mathf.Max(launcher?2:gap,F.Get<float>(weapon,"fireInterval"))+1.25f;
        }
        if(current==7||current==15)
        {
            var camera=CameraStateManager.i;
            released=Time.unscaledTime-began>.65f&&camera&&camera.followingUnit==parked&&
                !VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.Driving(hull)&&
                Field<IDictionary>("reserved").Count==0&&Field<IDictionary>("armed").Count==0;
        }
        var state=$"{current} {VcsVehicle.ReticleState} {Size} / {Remaining} {Result} count={shots} emitted={emitted} spent={spent}";
        if(prior!=state){prior=state;Logger.LogInfo(state);}
    }
}
