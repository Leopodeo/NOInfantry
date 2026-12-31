using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

// Local -agentic only. The physical button, command, aiming, native trigger,
// damage and handback paths run normally. A controlled test aircraft and a
// native report are inserted only during the explicit AA tracking exercise.
[BepInPlugin("leo.vcs.operators","Private vehicle operator probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static object Call(string method,params object[] args)=>AccessTools.Method(V,method).Invoke(null,args);
    static T Field<T>(string field)=> (T)AccessTools.Field(V,field).GetValue(null);
    static object Lease=>Field<object>("mine");
    static object Get(object obj,string key)=>obj==null?null:AccessTools.Field(obj.GetType(),key).GetValue(obj);
    static object Card=>Get(Lease,"Order");
    static string Desk=>Get(Lease,"Desk")?.ToString()??"";
    static bool Idle=>Lease!=null&&!((VehicleIntent)Get(Lease,"Input")).Fire&&!(bool)Get(Lease,"Pulling");
    static Vector3 pixel;
    static bool click;
    static bool Down(int key)=>key==0&&click;
    static Vector3 Pointer()=>pixel;
    ConfigEntry<int> step;
    Harmony probes;
    GroundVehicle arty,air,mlrs,hull,groundContact;
    Player hullOwner;
    bool surfaceIdle,surfaceFilterOk,surfaceSelected,surfaceReleased;
    int surfaceSpent,surfaceShots;
    Player[] owners;
    FactionHQ own,hostile;
    Aircraft testAircraft;
    bool ready,parked,screen,unchanged=true,keys,release,noFalsePick,reported,hitTrack,lost;
    bool held,selector,gunner,sight,artIdle,airIdle;
    static VcsPeerTest active;
    Missile shell;
    InertialSeekerShell seeker;
    GlobalPosition expected,launchPoint;
    bool watching,heldPoint=true,afterRelease,detonated,completed;
    int emitted,updates,unityFaults,seekerFaults;
    float travel,nearest=1e6f,impact=-1,flightStart,flightTime,endedAt;
    int prev,errors,before,airShots,artyShots,airSpent,artySpent;
    string reason="",lastLog="";
    float began,settled,nextReport;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"slot",Lease!=null&&ReferenceEquals(Get(Lease,"Selected"),AccessTools.Property(V,"CurrentMount").GetValue(null))?1+(int)((VehicleIntent)Get(Lease,"Input")).Weapon:0},
        {"optic",VcsVehicle.OpticActive},{"outside",VcsVehicle.ExteriorActive},{"tracking",VcsVehicle.TargetActive&&VcsVehicle.ViewTarget==groundContact},
        {"thermal",VcsVehicle.OpticThermal},{"polarity",VcsVehicle.OpticWhite},{"overlay",Field<bool>("overlayPointer")},{"span",Field<float>("span")},
        {"zoom",VcsVehicle.OpticZoom},{"hotFrames",VcsThermal.Frames>=5},{"closedPanel",!VcsVehicle.ConsoleOpen&&Wide&&Field<float>("transition")<=.002f},
        {"sameTrack",Card!=null&&Get(Card,"Track") as Unit==groundContact&&Field<int>("surfaceFilter")==1},
        {"glass",Field<RectTransform>("workGlass")&&Field<RectTransform>("workGlass").gameObject.activeInHierarchy},
        {"surfaceSpawned",hull&&hull.IsServer&&VcsVehicle.Eligible(hull)},
        {"surfaceIdle",surfaceIdle},{"surfaceFilter",surfaceFilterOk},{"surfaceSelected",surfaceSelected},
        {"surfaceSpent",surfaceSpent},{"surfaceShots",surfaceShots},{"surfaceReleased",surfaceReleased},
        {"wide",Wide},{"reach",Wide&&Field<bool>("reaching")&&VcsVehicle.ConsoleOpen},{"ready",ready},{"step",prev},{"parked",parked},{"seat",VcsVehicle.Seat.ToString()},
        {"status",VcsVehicle.ReticleState.ToString()},{"desk",Desk},{"screen",screen},{"keys",keys},
        {"operator",Field<bool>("operatorPage")},{"drive",Field<bool>("drivePage")},
        {"mark",Card!=null},{"idle",Idle},{"airShots",airShots},{"artyShots",artyShots},
        {"airSpent",airSpent},{"artySpent",artySpent},{"release",release},{"unchanged",unchanged},
        {"rejected",noFalsePick},{"reported",reported},{"tracked",hitTrack},{"lost",lost},
        {"held",held},{"selector",selector},{"gunner",gunner},{"sight",sight},{"artIdle",artIdle},{"airIdle",airIdle},
        {"emitted",emitted},{"updates",updates},{"heldPoint",heldPoint},{"afterRelease",afterRelease},
        {"travel",travel},{"nearest",nearest},{"impact",impact},{"flightTime",flightTime},
        {"detonated",detonated},{"completed",completed},{"unityFaults",unityFaults},{"seekerFaults",seekerFaults},
        {"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Local operator test input sequence.");
        active=this;
        Application.logMessageReceived+=UnityMessage;
        probes=new Harmony("leo.vcs.operators");
        foreach(var method in new[]{"Commands","ReadControls","ConsoleInput","CursorPoint"})
            probes.Patch(AccessTools.Method(V,method),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        probes.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        probes.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),
            typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Emission)));
        probes.Patch(AccessTools.Method(typeof(InertialSeekerShell),"UpdateTargetPosition"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Flight)));
        probes.Patch(AccessTools.Method(typeof(Missile),"Detonate"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Impact)));
    }
    GameObject overlay;
    void OnDestroy(){if(overlay)overlay.SetActive(true);Application.logMessageReceived-=UnityMessage;active=null;probes?.UnpatchSelf();}
    void UnityMessage(string text,string trace,LogType kind)
    {
        if(!watching||kind!=LogType.Exception&&kind!=LogType.Error&&kind!=LogType.Assert)return;
        unityFaults++;
        if((trace??"").Contains("InertialSeekerShell")||(trace??"").Contains("IsTargetBeingTracked"))seekerFaults++;
        if(unityFaults==1)reason=text.Length>130?text.Substring(0,130):text;
    }
    // Observe the stock spawn, completed seeker ticks, and detonation. These
    // hooks do not set a target, move the shell or suppress any exceptions.
    static void Emission(Missile __result,Unit __4,Unit __5)
    {
        var q=active;
        if(!q||!q.watching||q.prev!=19||__4||__5!=q.arty||!__result||!__result.IsServer||
            !__result.TryGetComponent<InertialSeekerShell>(out var sensor))return;
        q.emitted++;
        if(q.emitted!=1)return;
        q.shell=__result;q.seeker=sensor;q.flightStart=Time.time;
        q.launchPoint=__result.transform.position.ToGlobalPosition();
        q.Logger.LogInfo("Vehicle point shell launched toward "+q.expected+" from "+q.launchPoint);
    }
    static void Flight(InertialSeekerShell __instance)
    {
        var q=active;
        if(!q||!q.watching||q.seeker!=__instance||!q.shell)return;
        q.updates++;
        q.heldPoint&=!(bool)Get(__instance,"useDatalink")&&!(Get(__instance,"targetUnit") as Unit)&&
            !(Get(__instance,"targetTransform") as Transform)&&
            ((Vector3)Get(__instance,"knownVel")).sqrMagnitude<.001f&&
            ((GlobalPosition)Get(__instance,"knownPos")-q.expected).sqrMagnitude<.01f;
        q.afterRelease|=q.prev==21&&!VcsVehicle.Active;
        var p=q.shell.transform.position.ToGlobalPosition();
        q.travel=Mathf.Max(q.travel,(p-q.launchPoint).magnitude);
        q.nearest=Mathf.Min(q.nearest,(p-q.expected).magnitude);
    }
    static void Impact(Missile __instance)
    {
        var q=active;
        if(!q||!q.watching||q.shell!=__instance||q.detonated)return;
        q.detonated=true;q.flightTime=Time.time-q.flightStart;
        q.impact=(__instance.transform.position.ToGlobalPosition()-q.expected).magnitude;
        q.nearest=Mathf.Min(q.nearest,q.impact);
        q.Logger.LogInfo("Vehicle point shell detonated after "+q.flightTime+"s, "+q.updates+" seeker updates, distance to mark "+q.impact+" m.");
    }
    // Keep the framework's optional hardpoint description small. Does not
    // modify any game loadout, weapon, turret or command acknowledgement.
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
    static void Require(bool good,string message){if(!good)throw new Exception(message);}
    static Vector3 KeyPixel(int hardware)
    {
        var local=(Vector3)Call("CabPivot",hardware);
        if(hardware>11)local.z-=.020f;
        return VcsView.Camera.WorldToScreenPoint(Field<Transform>("face").TransformPoint(local));
    }
    static void Click(Vector3 p)
    {
        Require(VcsVehicle.ConsoleOpen&&(Field<bool>("reaching")||Field<float>("transition")>.97f),"Click attempted outside physical controls");
        pixel=p;click=true;
        try{Call("ConsoleInput");}
        finally{click=false;pixel=new Vector3(-50,-50);}
    }
    static void Key(int index)=>Click(KeyPixel(index));
    static void Map(Vector2 p)
    {
        if(Field<bool>("reaching"))
        {
            var size=Field<Vector2>("faceSize");
            var point=new Vector3((p.x/820f-.5f)*size.x,(.5f-p.y/428f)*size.y,Field<float>("GlassZ"));
            Click(VcsView.Camera.WorldToScreenPoint(Field<Transform>("face").TransformPoint(point)));return;
        }
        var f=(Rect)Call("Face");
        Click(new Vector3(f.x+p.x/820f*f.width,Screen.height-(f.y+p.y/428f*f.height),0));
    }
    static bool TestKeys()
    {
        var rows=Field<int[]>("keyRows");
        for(int i=0;i<14;i++)
        {
            var p=KeyPixel(i);
            if(p.x<0||p.y<0||p.x>Screen.width||p.y>Screen.height)return false;
            if((int)Call("HardwareIndex",p)!=(i==12?-2:i==13?-3:Array.IndexOf(rows,i)))return false;
        }
        var rect=(Rect)Call("Face");
        return (int)Call("HardwareIndex",new Vector3(rect.x+rect.width*.075f,Screen.height-rect.y-rect.height*.12f,0))==-1;
    }
    void Enter(GroundVehicle v,VehicleSeat seat)
    {
        VcsVehicle.Take(v,seat);
        Require(VcsVehicle.Local==v&&VcsVehicle.Seat==seat,"Failed seat request for "+v.definition.jsonKey);
        Call("ToggleConsole",true);
        before=-1;
    }
    void InjectAircraft()
    {
        var model=Encyclopedia.i.aircraft.First(d=>d.jsonKey=="UtilityHelo1");
        var load=new Loadout();
        foreach(var set in model.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)load.WeaponSlots().Add(null);
        var position=air.transform.position+Vector3.right*920+Vector3.up*325;
        testAircraft=Spawner.i.SpawnAircraft(null,model.unitPrefab,load,1,default(LiveryKey),position.ToGlobalPosition(),
            Quaternion.identity,Vector3.zero,null,hostile,"Operator test aircraft",1,1);
        testAircraft.HQ.Value=hostile;
        testAircraft.rb.constraints=RigidbodyConstraints.FreezeAll;
        foreach(var t in testAircraft.GetComponentsInChildren<Turret>(true))t.enabled=false;
        Physics.SyncTransforms();
    }
    void UpdateTrack()
    {
        if(!testAircraft||testAircraft.disabled||Time.time<nextReport)return;
        nextReport=Time.time+.22f;
        var info=new TrackingInfo(testAircraft);
        info.UpdateInfo(testAircraft.transform.position.ToGlobalPosition());info.lastSpottedTime=Time.timeSinceLevelLoad;
        own.trackingDatabase[testAircraft.persistentID]=info;NativeContacts.Reset();
        reported=NativeContacts.KnownEnemy(own,testAircraft)&&own.TryGetKnownPosition(testAircraft,out _);
    }
    void SurfaceTarget()
    {
        var mount=Get(Lease,"Selected");
        var from=((Transform)Get(mount,"Muzzle")).position;
        var prefab=Encyclopedia.i.vehicles.First(x=>x&&x.jsonKey=="MBT").unitPrefab;
        for(int i=0;i<32;i++)
        {
            var axis=Quaternion.AngleAxis((i%2==0?1:-1)*i*5,Vector3.up)*hull.transform.forward;
            var at=hull.transform.position+axis*(i<16?595:330);
            if(!Physics.Raycast(at+Vector3.up*2000,Vector3.down,out var hit,4400,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                hit.point.y<1||hit.normal.y<.96f||Mathf.Abs(hit.point.y-hull.transform.position.y)>20||
                !ShotPath.Segment(from,hit.point+Vector3.up*1.1f,hull,null))continue;
            groundContact=Spawner.i.SpawnVehicle(prefab,(hit.point+Vector3.up*.15f).ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,hostile,"Surface range target",1,true,null);
            Require(groundContact,"Failed to spawn armor");
            groundContact.HQ.Value=hostile;
            foreach(var t in groundContact.GetComponentsInChildren<Turret>(true))t.enabled=false;
            Physics.SyncTransforms();return;
        }
        throw new Exception("No safe tank range on this terrain");
    }
    void SurfaceRecord()
    {
        if(prev>=42&&prev<=45&&groundContact&&!groundContact.disabled&&Time.time>=nextReport)
        {
            // Isolated fixture contact, just as in the older aircraft exercise.
            // No modifications to weapon, ammo, aim solver, host or firing gates.
            nextReport=Time.time+.18f;
            var report=new TrackingInfo(groundContact);
            report.UpdateInfo(groundContact.transform.position.ToGlobalPosition());
            report.lastSpottedTime=Time.timeSinceLevelLoad;
            own.trackingDatabase[groundContact.persistentID]=report;NativeContacts.Reset();
            reported=NativeContacts.KnownEnemy(own,groundContact)&&own.TryGetKnownPosition(groundContact,out _);
        }
        if(prev>=41&&prev<=45&&VcsVehicle.Local==hull)
        {
            surfaceShots=Math.Max(surfaceShots,VcsVehicle.ShotCount);
            if(before>0)surfaceSpent=Math.Max(surfaceSpent,before-VcsVehicle.CurrentAmmo);
        }
        if(prev==46&&Time.unscaledTime-began>.5f)
            surfaceReleased=!VcsVehicle.Active&&!VcsVehicle.Pending&&parked&&hull&&hull.Networkowner==hullOwner&&
                !VcsVehicle.ConsoleOpen&&!VcsVehicle.Driving(hull)&&
                ((System.Collections.IDictionary)Field<object>("armed")).Count==0&&
                ((System.Collections.IDictionary)Field<object>("reserved")).Count==0;
    }
    void SelectGround()
    {
        var m=Get(Lease,"Selected");
        var w=(Weapon)Get(m,"Weapon");
        var limits=w.info.targetRequirements;
        var range=Mathf.Clamp(5200,limits.minRange+350,limits.maxRange*.72f);
        var map=Field<Rect>("chart");
        for(int i=0;i<24;i++)
        {
            var axis=Quaternion.AngleAxis((i%2==0?1:-1)*i*7,Vector3.up)*Vector3.right;
            var at=arty.transform.position+axis*range;
            if(!Physics.Raycast(at+Vector3.up*5000,Vector3.down,out var hit,10000f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                hit.point.y<2||Mathf.Abs(hit.point.y-arty.transform.position.y)>160)continue;
            var p=(Vector2)Call("ToChart",hit.point);
            if(!map.Contains(p))continue;
            Map(p);return;
        }
        throw new Exception("No static terrain found for the cannon pick");
    }
    bool Wide=>VcsVehicle.Active&&VcsView.Camera&&Field<float>("transition")<.005f&&Time.unscaledTime-began>.7f;
    void WideSeat(GroundVehicle v,VehicleSeat seat)
    {
        // F3 diagnostic graph obscures the right keys on presentation frames.
        if(!overlay)
        {
            var ui=UnityEngine.Object.FindObjectOfType<DebugUI>();
            var g=ui?AccessTools.Field(typeof(DebugUI),"graphy")?.GetValue(ui) as GameObject:null;
            if(g&&g.activeSelf){overlay=g;g.SetActive(false);}
        }
        VcsVehicle.Take(v,seat);
        Require(VcsVehicle.Local==v&&VcsVehicle.Seat==seat,"Wide cabin assignment "+v.definition.jsonKey);
        before=-1;
    }
    void DoStep(int n)
    {
        switch(n)
        {
            case 1:Enter(arty,VehicleSeat.Commander);break;
            case 2:Key(12);held=(bool)Get(Lease,"ParkBrake");break;
            case 3:Key(13);selector=((VehicleIntent)Get(Lease,"Input")).AutoGun;break;
            case 4:Key(13);gunner=!((VehicleIntent)Get(Lease,"Input")).AutoGun;Key(6);break;
            case 5:Enter(mlrs,VehicleSeat.Gunner);break;
            case 99:
            {
                var obj=new GameObject("Test sight");
                var eye=obj.AddComponent<Camera>();eye.enabled=false;
                eye.fieldOfView=12;eye.aspect=1.77f;
                eye.transform.position=mlrs.transform.position+Vector3.up*3;
                try
                {
                    var choices=FindObjectsOfType<Building>().Where(u=>u&&!u.disabled&&u.NetworkHQ==hostile&&u.persistentID.IsValid)
                        .OrderByDescending(u=>u.radar?1:0).ThenByDescending(u=>(u.transform.position-eye.transform.position).sqrMagnitude);
                    foreach(var u in choices)
                    {
                        if(!NativeContacts.KnownEnemy(own,u))
                        {
                            var r=new TrackingInfo(u);
                            r.UpdateInfo(u.transform.position.ToGlobalPosition());
                            own.trackingDatabase[u.persistentID]=r;NativeContacts.Reset();
                        }
                        eye.transform.LookAt(u.transform.position);
                        if((Unit)Call("SightChoice",eye)!=u)continue;
                        Call("SelectMark",u,Vector2.zero);
                        reported=NativeContacts.KnownEnemy(own,u);
                        hitTrack=Card!=null&&Get(Card,"Track") as Unit==u;
                        Logger.LogInfo("MLRS sight "+u.name+" radar="+(bool)u.radar+" clear="+ShotPath.Segment(eye.transform.position,u.transform.position,mlrs,u)+" distance="+Vector3.Distance(u.transform.position,eye.transform.position)+" selected="+hitTrack);
                        break;
                    }
                }
                finally{UnityEngine.Object.Destroy(obj);}
                break;
            }
            case 6:Key(6);Map(Field<Rect>("chart").center+Vector2.right*65);noFalsePick=Card==null&&VcsVehicle.ShotCount==0;break;
            case 7:Enter(air,VehicleSeat.Commander);break;
            case 8:Key(6);break;
            case 9:
                Key(0);Key(1);
                Require(VcsVehicle.Seat==VehicleSeat.Driver,"Physical driver key failed");
                // A seat transfer closes the display. Lean in again in the
                // newly acquired cab before asserting the DRIVE page.
                Call("ToggleConsole",true);break;
            case 10:Enter(air,VehicleSeat.Gunner);break;
            case 11:Key(6);InjectAircraft();break;
            case 12:
                Map((Vector2)Call("ToChart",testAircraft.transform.position));hitTrack=Get(Card,"Track") as Unit==testAircraft;
                break;
            case 13:airIdle=VcsVehicle.ShotCount==0&&Idle&&Get(Card,"Track") as Unit==testAircraft;break;
            case 14:Key(9);break;
            case 15:
                if(testAircraft)
                {
                    own.trackingDatabase.Remove(testAircraft.persistentID);NativeContacts.Reset();
                    if(!testAircraft.disabled)testAircraft.DisableUnit();
                }
                break;
            case 16:Enter(arty,VehicleSeat.Commander);break;
            case 17:Key(12);Key(6);Key(1);SelectGround();break;
            case 18:artIdle=VcsVehicle.ShotCount==0&&Idle&&Card!=null&&(uint)Get(Card,"Contact")==0;break;
            case 19:
                Require(Card!=null&&(uint)Get(Card,"Contact")==0,"Expected a terrain designation");
                expected=(GlobalPosition)Get(Card,"Mark");
                watching=true;Key(9);break;
            case 20:Key(10);break;
            case 21:VcsVehicle.Release();break;
            case 30:WideSeat(arty,VehicleSeat.Commander);break;
            case 31:Key(12);Key(6);Key(1);SelectGround();break;
            case 32:WideSeat(air,VehicleSeat.Gunner);break;
            case 33:Key(6);InjectAircraft();break;
            case 34:Map((Vector2)Call("ToChart",testAircraft.transform.position));hitTrack=Get(Card,"Track") as Unit==testAircraft;break;
            case 35:WideSeat(mlrs,VehicleSeat.Commander);break;
            case 36:Key(6);break;
            case 40:
                var model=Encyclopedia.i.vehicles.First(x=>x&&x.jsonKey=="MBT1");
                hull=Spawner.i.SpawnVehicle(model.unitPrefab,new GlobalPosition(28009,139,-19320),
                    Quaternion.Euler(0,90,0),Vector3.zero,own,"Surface range",1,true,null);
                Require(hull,"Failed to spawn a Spearhead");hullOwner=hull.Networkowner;break;
            case 41:Enter(hull,VehicleSeat.Gunner);break;
            case 42:
                Key(6);Require(Desk=="Surface"&&Field<bool>("operatorPage"),"Surface FCS missing");
                Key(1);Key(1);
                Require(Field<int>("surfaceFilter")==2,"Squad filter");
                Key(1);Key(1);surfaceFilterOk=Field<int>("surfaceFilter")==1;
                Map(Field<Rect>("chart").center+Vector2.right*63);noFalsePick=Card==null;
                SurfaceTarget();break;
            case 43:
                Map((Vector2)Call("ToChart",groundContact.transform.position));
                surfaceSelected=Get(Card,"Track") as Unit==groundContact;break;
            case 44:
                surfaceIdle=VcsVehicle.ShotCount==0&&Idle&&Get(Card,"Track") as Unit==groundContact;break;
            case 45:Key(9);break;
            case 46:VcsVehicle.Release();break;
        }
    }
    void LateUpdate()
    {
        if(step==null||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||errors!=0)return;
        try{Observe();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Observe()
    {
        parked=GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&
            player.Aircraft&&!player.Aircraft.disabled&&!player.Aircraft.HasEjected()&&
            player.Aircraft.IsLanded()&&player.Aircraft.rb&&player.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
        if(!ready)
        {
            if(!parked){reason="waiting for parked slot";return;}
            own=player.HQ;
            hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
            if(!hostile)return;
            var units=FindObjectsOfType<GroundVehicle>().Where(v=>v&&v.definition&&v.HQ.Value==own).ToArray();
            GroundVehicle Find(string key)=>units.FirstOrDefault(v=>string.Equals(v.definition.jsonKey,key,StringComparison.OrdinalIgnoreCase));
            arty=Find("HLT-MART");air=Find("SPAAG1");mlrs=Find("Truck2-MLRS");
            if(!arty||!air||!mlrs){reason="missing native unit: "+string.Join(",",units.Select(v=>v.definition.jsonKey));return;}
            if(!arty.IsServer||!VcsVehicle.Eligible(arty)||!VcsVehicle.Eligible(air)||!VcsVehicle.Eligible(mlrs)){reason="waiting for available vehicles";return;}
            if(settled==0)settled=Time.unscaledTime;
            if(Time.unscaledTime-settled<2)return;
            owners=new[]{arty.Networkowner,air.Networkowner,mlrs.Networkowner};
            ready=true;reason="";
        }
        if(prev!=step.Value)
        {
            prev=step.Value;began=Time.unscaledTime;DoStep(prev);
        }
        unchanged&=arty.Networkowner==owners[0]&&air.Networkowner==owners[1]&&mlrs.Networkowner==owners[2];
        if(prev>=11&&prev<15||prev==33||prev==34)UpdateTrack();
        if(prev>=40&&prev<99)SurfaceRecord();
        if(watching&&emitted>0&&(!shell||shell.disabled))
        {
            if(endedAt==0){endedAt=Time.unscaledTime;seeker=null;shell=null;}
            completed=Time.unscaledTime-endedAt>.45f;
        }
        screen=false;
        if(VcsVehicle.ConsoleOpen&&VcsView.Camera&&Field<float>("transition")>.985f&&Time.unscaledTime-began>.28f)
        {
            var r=(Rect)Call("Face");
            screen=r.width>Screen.width*.39f&&r.height>Screen.height*.30f&&
                r.xMin>=-5&&r.xMax<=Screen.width+5&&r.yMin>=-5&&r.yMax<=Screen.height+5;
            if(screen)keys=TestKeys();
        }
        if(VcsVehicle.Active)
        {
            if(before<0&&VcsVehicle.CurrentAmmo>0)before=VcsVehicle.CurrentAmmo;
            int spent=before>0?Math.Max(0,before-VcsVehicle.CurrentAmmo):0;
            if(prev>=11&&prev<16)
            {
                airShots=Math.Max(airShots,VcsVehicle.ShotCount);airSpent=Math.Max(airSpent,spent);
                // Tick clears the card before re-evaluating the free bore.
                // Verify the settled state regardless of any transient signal.
                if(prev==15&&hitTrack&&(!testAircraft||testAircraft.disabled)&&Idle&&Card==null&&
                    Get(Lease,"Target")==null&&(bool)Get(Lease,"HoldBearing"))lost=true;
            }
            if(prev>=16&&prev<=20)
            {
                artyShots=Math.Max(artyShots,VcsVehicle.ShotCount);artySpent=Math.Max(artySpent,spent);
                if(prev==20&&Time.unscaledTime-began>.45f)sight=!VcsVehicle.ConsoleOpen&&Card!=null&&Idle;
            }
        }
        release=prev==21&&Time.unscaledTime-began>.5f&&parked&&!VcsVehicle.Active&&!VcsVehicle.Pending&&
            !VcsVehicle.ConsoleOpen&&!VcsVehicle.Driving(arty)&&!VcsVehicle.Driving(air)&&
            ((System.Collections.IDictionary)Field<object>("reserved")).Count==0&&
            ((System.Collections.IDictionary)Field<object>("armed")).Count==0;
        var state=prev+" "+Desk+" "+VcsVehicle.Seat+" "+VcsVehicle.ReticleState+" screen="+screen+
            " keys="+keys+" idle="+Idle+" shots="+VcsVehicle.ShotCount+" ammo="+VcsVehicle.CurrentAmmo;
        if(lastLog!=state)
        {
            lastLog=state;
            if(Lease!=null&&Get(Lease,"Selected")!=null)
            {
                var m=Get(Lease,"Selected");var w=(Weapon)Get(m,"Weapon");var limits=w.info.targetRequirements;
                state+=" at="+Time.timeSinceLevelLoad+" interval="+Get(w,"fireInterval")+" last="+Get(w,"lastFired")+" "+w.info.weaponName+" range="+limits.minRange+".."+limits.maxRange+" los="+limits.lineOfSight;
                if(Card!=null)state+=" aim="+Get(Card,"Axis")+" bore="+((Transform)Get(m,"Muzzle")).forward;
            }
            Logger.LogInfo(state);
        }
    }
}
