using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.inbound","VCS passenger test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    // Keep the actual saved loadout and stock spawner. Only trim optional
    // weapon lists from the framework's oversized hardpoint-count reply.
    static int sets;
    void Awake()
    {
        VcsCaptureFrame.Attach(gameObject);
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Passenger test action");var h=new Harmony("leo.vcs.inbound");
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
    Aircraft ride,home;
    Squad team,near;
    Member original;
    ulong owner;
    float start,progress,peak,closest=1e6f,track,spooled,eye,vel;
    int leader,stage,errors,alive,initialSeats,fresh;
    bool opened,joined,landed,delivered,manual,broke,freed,passive,ai,issued,auto,selected;
    string pilot="",problem="";
    GlobalPosition site,ground,goal;
    GlobalPosition cursor;
    bool centered,pin,swapped;
    float atMap, touchdown=1e6f;
    float rangeAtRelease,uncrewedProgress,showing;
    bool returnedEarly,continued,mayRejoin,rejoined;
    bool direct,readySignal,onRope,hasRoped,crewPaused,cabinWalk,gripped;
    float lineDistance;
    float stopRange,readyFor;
    BepInEx.Configuration.ConfigEntry<int> step;
    static float Round(float n)=>Mathf.Round(n*10)*.1f;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"arrived",stage==7&&ai&&freed&&MapRoutes.Count(team)==0&&!team.HasDestination&&
            ParaFlight.Horizontal(goal-team.transform.position.ToGlobalPosition()).magnitude<1.5f&&
            ParaFlight.Horizontal(goal-team.MemberMotion[leader].GlobalWorld).magnitude<10f},
        {"goalRange",stage==7?Round(ParaFlight.Horizontal(goal-team.transform.position.ToGlobalPosition()).magnitude):0f},
        {"leaderRange",stage==7?Round(ParaFlight.Horizontal(goal-team.MemberMotion[leader].GlobalWorld).magnitude):0f},
        {"roadActive",team&&team.Route?.FollowingRoads==true},
        {"gripped",gripped},{"lineDistance",lineDistance},{"gripVisible",VcsView.RopeGripVisible},
        {"rootX",team?Round(team.transform.position.ToGlobalPosition().x):0f},
        {"rootZ",team?Round(team.transform.position.ToGlobalPosition().z):0f},
        {"leaderX",stage>=7?Round(team.MemberMotion[leader].GlobalWorld.x):0f},
        {"leaderZ",stage>=7?Round(team.MemberMotion[leader].GlobalWorld.z):0f},
        {"goalX",Round(goal.x)},{"goalZ",Round(goal.z)},
        {"destX",stage>=7?Round(team.Destination.x):0f},{"destZ",stage>=7?Round(team.Destination.z):0f},
        {"orders",team?MapRoutes.Count(team):0},{"manualOrder",team&&team.HasDestination&&team.ManualDestination},
        {"hasPath",team&&team.Route!=null},{"localPath",team&&team.LocalPath!=null},
        {"held",team&&team.DugIn},{"leaderSpeed",stage>=7?Round(team.MemberMotion[leader].Speed):0f},
        {"leaderOnFoot",team&&VcsLink.Local==team&&VcsLink.Index==leader&&team.Mode==SquadMode.Ground&&
            VcsMotor.Driver(team.Members[leader])!=null&&VcsFerry.HoldingOverhead},
        {"tilt",ride?Round(Vector3.Angle(ride.transform.up,Vector3.up)):0f},
        {"cabinWalk",cabinWalk},{"preview",stage==3&&opened&&Vcs.Roster&&VcsManifest.Current?.Cargo&&
            Transport.SeatsUsed(ride)==initialSeats&&fresh==1&&!VcsLink.Local&&!Transport.Carried(ride).Any()},
        {"direct",direct},{"current",VcsJourney.Direct},{"readySignal",readySignal},{"waiting",crewPaused},
        {"onRope",onRope},{"roped",hasRoped},{"onStation",VcsFerry.HoldingOverhead},
        {"ropeOption",VcsJourney.RopeOption},{"stopRange",Round(stopRange)},{"buttons",VcsDismount.InSeat},
        {"pointer",VcsDismount.Pointer},{"doorState",VcsJourney.Phase??""},{"actual",VcsJourney.Ready},
        {"stage",stage},{"sets",sets},{"mode",team?team.Mode.ToString():"none"},{"view",VcsView.Active},
        {"markX",Round(cursor.x)},{"markZ",Round(cursor.z)},{"centered",centered},{"touchdown",Round(touchdown)},
        {"pin",pin},{"swapped",swapped},{"redirected",Mathf.Abs(site.x-27877)<10&&Mathf.Abs(site.z+18860)<10},
        {"early",returnedEarly},{"continued",continued},{"rejoin",mayRejoin},{"rejoined",rejoined},{"flown",Round(uncrewedProgress)},
        {"pilot",pilot},{"note",Vcs.Notice??""},{"errors",errors},{"problem",problem},{"fresh",fresh},
        {"seats",ride?Transport.SeatsUsed(ride):0},{"manifest",VcsManifest.Count},{"selected",selected},
        {"map",DynamicMap.mapMaximized},{"joined",joined},{"same",!broke},{"opened",opened},
        {"tracked",VcsJourney.Tracking},{"plan",VcsJourney.Phase??""},{"lz",Round(site.z)},
        {"ride",ride&&!ride.disabled},{"alt",ride?Round(ride.radarAlt):0},{"peak",Round(peak)},
        {"speed",Round(vel)},{"range",Round(track)},{"closest",Round(closest)},{"rpm",Round(spooled)},
        {"ignition",ride&&ride.Ignition},{"shaft",ride&&VcsFerry.Rotor(ride)!=null},
        {"throttle",ride?Round(ride.GetInputs().throttle):0},{"own",manual},{"auto",auto},
        {"passive",passive},{"landed",landed},{"delivered",delivered},{"eye",Round(eye)},
        {"foot",stage>=4&&team&&VcsLink.Local==team&&team.Mode==SquadMode.Ground&&VcsMotor.Driver(team.Members[VcsLink.Index])!=null},
        {"return",freed},{"ai",ai},{"progress",Round(progress)},{"roster",Vcs.Roster}
    };
    void LateUpdate()
    {
        if(errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var p)||p?.HQ==null||!p.Aircraft||!DynamicMap.i)return;
            if(stage==0)
            {
                if(!p.Aircraft.IsLanded()||p.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return;
                home=p.Aircraft;
                near=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="RIFLE_SQUAD"&&SquadOwnership.CanCommand(x,p));
                manual=near!=null;
                ride=manual?home:FindObjectsOfType<Aircraft>().FirstOrDefault(a=>a&&a!=home&&a.HQ.Value==p.HQ&&Transport.IsIbis(a.definition));
                if(!ride)return;
                if(manual)NavigationPolicy.Hold(near);
                initialSeats=Transport.SeatsUsed(ride);
                if(!manual&&initialSeats==0)return;
                start=Time.time;stage=1;
            }
            if(!ride||ride.disabled){problem="carrier lost";return;}
            var pos=ride.transform.position.ToGlobalPosition();
            var state=F.Get<PilotBaseState>(ride.pilots[0],"currentState");
            pilot=state?.GetType().Name??"none";
            fresh=Transport.Fresh(ride).Length;
            peak=Mathf.Max(ride.radarAlt,peak);
            vel=ride.rb.linearVelocity.magnitude;
            var shaft=VcsFerry.Rotor(ride);
            if(shaft)spooled=100f*shaft.GetRPM()/shaft.GetMaxRPM();
            if(stage==1&&Time.time-start>2)
            {DynamicMap.i.Maximize();stage=2;start=Time.time;}
            if(stage==2&&Time.time-start>.55f)
            {
                DynamicMap.i.UnselectAll();
                if(manual)DynamicMap.i.SelectIcon(near.Vehicle);else DynamicMap.i.SelectIcon(ride);
                selected=manual?NativeInfantryPage.Selection(DynamicMap.i).Contains(near):true;
                if(selected){stage=3;start=Time.time;}
            }
            if(stage==3&&!manual&&VcsManifest.Current?.Cargo&&VcsManifest.Carrier==ride&&Time.time-start>1f)
                opened|=fresh>0&&Transport.SeatsUsed(ride)==initialSeats&&Transport.Carried(ride).Count()==0&&
                    !ride.IsLanded()&&VcsAirPolicy.Pending(ride)!=null;
            if(stage==3&&VcsLink.Local&&VcsView.Active)
            {
                team=VcsLink.Local;leader=VcsRules.Leader(team);
                if(leader<0||leader!=VcsLink.Index)throw new Exception("expected leader");
                alive=team.AliveCount;owner=team.CommandOwner;original=team.Members[leader];
                if(manual&&team!=near)throw new Exception("unexpected ground squad");
                stage=4;start=Time.time;
            }
            if(stage<4)return;
            if(!team){problem="team lost";return;}
            direct|=VcsJourney.Direct;
            if(VcsJourney.Ready&&team.Mode==SquadMode.Carried&&VcsView.Seated&&Transport.SeatsUsed(ride)==6)
            {
                if(readyFor==0)readyFor=Time.time;
                readySignal=true;
                stopRange=VcsFerry.Range(ride,VcsJourney.Point);
                crewPaused=Time.time-readyFor>2.5f&&VcsLink.Local==team&&team.Members.All(m=>VcsMotor.Driver(m)==null);
            }
            else readyFor=0;
            if(team.Mode==SquadMode.Paradropping&&VcsLink.Local==team&&team.Flight?.RopeMode==true)
            {
                var part=team.Flight.Members[VcsLink.Index];
                cabinWalk|=part!=null&&part.Phase==FlightPhase.Waiting&&VcsView.Seated&&
                    !VcsDismount.InSeat&&Vector3.Distance(CameraStateManager.i.mainCamera.transform.position,
                        team.Members[VcsLink.Index].Part.transform.position)<2f;
                onRope=part!=null&&part.Phase==FlightPhase.Roping&&VcsMotor.Driver(team.Members[VcsLink.Index])==null;
                if(onRope&&VcsView.RopeGripVisible&&PhysicalRopes.MemberGrip(team,VcsLink.Index,out var grip,out var tangent))
                {
                    var fromLine=CameraStateManager.i.mainCamera.transform.position-grip;
                    lineDistance=Vector3.ProjectOnPlane(fromLine,tangent).magnitude;
                    gripped|=lineDistance>.3f&&lineDistance<.65f;
                    // A second view after capturing the untouched player angle.
                    // Change look input only. Never move the camera or the grip.
                    if(step.Value==6) {
                        Vcs.Yaw=team.Members[VcsLink.Index].Part.transform.eulerAngles.y;
                        Vcs.Pitch=24f;
                    }
                }
                hasRoped|=onRope;
                if((readySignal||step.Value==17&&VcsFerry.HoldingOverhead)&&hasRoped){delivered=true;stage=5;}
            }
            else onRope=false;
            if(stage==4&&joined&&VcsLink.Local==null&&!VcsView.Active&&!MenuFlightSafety.Blocked&&
                !ride.IsLanded()&&team.Mode==SquadMode.Carried&&team.Members.All(m=>VcsMotor.Driver(m)==null))
            {
                var camera=CameraStateManager.i;
                bool clear=!VcsJourney.Tracking&&!VcsFerry.Steering(ride)&&camera.followingUnit==home&&
                    (camera.currentState==camera.cockpitState||camera.currentState==camera.chaseState);
                if(clear&&!returnedEarly){rangeAtRelease=VcsFerry.Range(ride,site);returnedEarly=true;}
                if(returnedEarly&&!manual)
                {
                    uncrewedProgress=rangeAtRelease-VcsFerry.Range(ride,site);
                    continued|=state is InfantryTransportPilotState&&uncrewedProgress>180&&
                        VcsAirMission.Plan(ride,out var active,out _)&&(site-active).sqrMagnitude<2f;
                    if(continued&&step.Value==4)
                    {
                        if(showing==0){showing=Time.time;DynamicMap.i.Maximize();}
                        if(DynamicMap.mapMaximized&&Time.time-showing>.7f&&!mayRejoin)
                        {
                            if(VcsManifest.Current?.Live==team&&VcsManifest.Carrier==ride)mayRejoin=true;
                            else{DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(ride);}
                        }
                    }
                }
            }
            rejoined|=mayRejoin&&VcsLink.Local==team&&VcsView.Seated&&VcsJourney.Tracking&&
                VcsLink.Index==leader&&team.Members[leader]==original&&state is InfantryTransportPilotState&&
                (site-VcsJourney.Point).sqrMagnitude<2f;
            swapped|=VcsLink.Local==team&&VcsLink.Index!=leader&&team.Mode==SquadMode.Carried&&VcsView.Seated;
            if(step.Value==2&&DynamicMap.mapMaximized)
            {
                if(atMap==0)
                {
                    // Pan and zoom the real map without issuing any order. NO
                    // Agentic moves the cursor and taps the passenger shortcut.
                    DynamicMap.i.SetZoomLevel(32f);
                    DynamicMap.i.SetMapTarget(new GlobalPosition(27877,139.35f,-18860));
                    atMap=Time.time;
                }
                if(DynamicMap.i.TryGetCursorCoordinates(out cursor)&&Time.time-atMap>1.5f&&
                    Mathf.Abs(cursor.x-27877)<10&&Mathf.Abs(cursor.z+18860)<10)centered=true;
                if(VcsJourney.Tracking&&Mathf.Abs(site.z+18860)<10)
                    pin|=F.Get<GameObject>(DynamicMap.i,"mapImage").GetComponentsInChildren<TMPro.TMP_Text>()
                        .Any(t=>t&&t.gameObject.activeInHierarchy&&t.text.Contains("YOUR LZ")&&!t.raycastTarget);
            }
            if(step.Value==3&&DynamicMap.mapMaximized)DynamicMap.i.Minimize();
            broke|=team.CommandOwner!=owner||home!=p.Aircraft||team.AliveCount!=alive||team.Members[leader]!=original;
            if(team.Mode==SquadMode.Carried&&VcsView.Seated&&VcsLink.Local==team&&team.CarrierId==ride.persistentID.Id)
            {
                eye=Vector3.Distance(CameraStateManager.i.mainCamera.transform.position,team.Members[VcsLink.Index].Part.transform.position);
                joined|=fresh==0&&Transport.Carried(ride).SingleOrDefault()==team&&
                    Transport.SeatsUsed(ride)==(manual?alive:initialSeats)&&eye<2f;
                if(VcsJourney.Tracking)
                {
                    if((site-VcsJourney.Point).sqrMagnitude>4)closest=1e6f;
                    site=VcsJourney.Point;
                    passive|=!manual&&Mathf.Abs(site.z+19100)<5&&Mathf.Abs(site.x-27877)<5&&
                        state is InfantryTransportPilotState&&!ride.IsLanded();
                    auto|=manual&&VcsFerry.Steering(ride)&&state is PilotPlayerState;
                }
                if(step.Value==17&&!issued)
                {
                    issued=true;
                    VcsJourney.SendInsertion(new GlobalPosition(27877,139.35f,-18860),VcsJourney.Fast,false,RotorStyle.Flare);
                }
                if((step.Value==1||step.Value==5)&&!issued)
                {
                    issued=true;
                    VcsJourney.Order(new GlobalPosition(27877,139.35f,step.Value==5?-19287:-18860));
                }
            }
            if(site.z!=0&&stage<=4)
            {
                track=VcsFerry.Range(ride,site);closest=Mathf.Min(closest,track);
                if(ride.IsLanded()&&track<30&&vel<3&&!landed){landed=true;touchdown=track;}
            }
            if(stage==4&&team.Mode==SquadMode.Deploying&&team.Deployment!=null&&landed&&VcsLink.Local==team&&
                team.Members.All(m=>VcsMotor.Driver(m)==null)){delivered=true;stage=5;}
            if(stage==5&&team.Mode==SquadMode.Ground&&Transport.SeatsUsed(ride)==0&&team.CarrierId==0)
                stage=6;
            if(stage>=6&&VcsLink.Local==null&&!VcsView.Active&&!MenuFlightSafety.Blocked)
            {
                var camera=CameraStateManager.i;
                freed=team.Members.All(m=>VcsMotor.Driver(m)==null)&&!VcsFerry.Steering(ride)&&!VcsJourney.Tracking&&camera.followingUnit==home&&
                    (camera.currentState==camera.cockpitState||camera.currentState==camera.chaseState);
                if(stage==6&&freed)
                {
                    ground=team.MemberMotion[leader].GlobalWorld;
                    goal=(team.transform.position+Vector3.right*50).ToGlobalPosition();
                    MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},goal,false));
                    if(MapRoutes.Count(team)==0)throw new Exception("post-flight waypoint rejected");
                    stage=7;
                }
                if(stage==7)
                {
                    progress=Vector3.Distance(ground.ToLocalPosition(),goal.ToLocalPosition())-
                        Vector3.Distance(team.MemberMotion[leader].GlobalWorld.ToLocalPosition(),goal.ToLocalPosition());
                    ai|=progress>3&&team.MemberMotion[leader].Speed>.1f&&team.HasDestination&&freed&&!broke;
                }
            }
        }
        catch(Exception ex){errors++;problem=ex.Message;Logger.LogError(ex);}
    }
}

