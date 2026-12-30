using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Local inspection only. Start with an ordinary mission-editor manifest.
// Drive and release through Agentic keys, and hit the actual three physical
// controls in the cab. The carrier, transfer, hatch and AI orders run normally.
[BepInPlugin("leo.vcs.carrier","VCS | APC ramp and infantry","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static T Field<T>(string name)=>(T)AccessTools.Field(V,name).GetValue(null);
    static object Call(string name,params object[] args)=>AccessTools.Method(V,name).Invoke(null,args);
    static T Read<T>(object obj,string name)=>(T)AccessTools.Field(obj.GetType(),name).GetValue(obj);
    static object Lease=>Field<object>("mine");
    static object Panel=>Field<object>("systems");
    static VcsPeerTest self;
    static Vector3 pixel=new Vector3(-50,-50);
    static bool click;
    static bool Down(int key)=>click&&key==0;
    static Vector3 Pointer()=>pixel;
    ConfigEntry<int> step;
    Harmony probes;
    GroundVehicle bus;
    Player original;
    Aircraft aircraft;
    Squad team;
    Member[] members;
    PersistentID identity;
    ulong owner;
    GlobalPosition initial,halt,footStart,footGoal,vehicleStart,vehicleGoal;
    float parkedSince,began,now,haltedAt,attemptAt,speed,travel,peakDrift,parkSpeed,footMetres,vehicleMetres,movingSpeed,nextLog;
    int prev,errors,buttons,exitCount,frameAt,views,outsideCount,loaded;
    bool ready,driver,moving,mobilePage,refused,halted,screen,systems,initialLoad,opened,closed,locked;
    bool reach,plain,exterior,backIn,loadedAgain,cycled,openAgain,deploying,walking,landed,shut,ordered,footAI;
    bool released,vehicleAI,unchanged=true,stable=true,crewSafe=true;
    // Steps 20 through 26 belong only to Pickup.scenario.jsonc. The original
    // Carrier exercise goes directly from the AI patrol to F9 and step 12.
    bool pickupRun,emptyBay,selected,armedOnly,confirmed,manifestPage,boarders,partialLoad,returnView;
    bool reboarded,restowed,returnedManifest,loadedDrive;
    int pickupCycles,insideCount,boardingFrames;
    uint beforeCall;
    float cycleAt,armTime,approachMetres,callRange;
    string reason="",status="";
    bool Own=>bus&&VcsVehicle.Active&&VcsVehicle.Local==bus&&VcsVehicle.Seat==VehicleSeat.Driver;
    bool Aboard=>team&&team.Mode==SquadMode.Carried&&team.CarrierId==bus.persistentID.Id&&GroundTransport.Passenger(bus)==team;
    GroundTransportHatch Hatch=>bus?bus.GetComponent<GroundTransportHatch>():null;
    float Ramp=>Hatch?Hatch.Fraction:0;
    static float Distance(Vector3 d)=>new Vector2(d.x,d.z).magnitude;
    static float Gap(GlobalPosition a,GlobalPosition b)=>Distance(a-b);
    static void Check(bool ok,string detail){if(!ok)throw new InvalidOperationException(detail+" / "+Vcs.Notice);}
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>
    {
        {"ready",ready},{"step",prev},{"driver",driver},{"team",team?team.Spec.Key:""},{"loaded",loaded},
        {"aboard",Aboard},{"mode",team?team.Mode.ToString():""},{"speed",speed},{"travel",travel},
        {"moving",moving},{"reach",reach},{"mobilePage",mobilePage},{"refused",refused},{"movingSpeed",movingSpeed},
        {"halted",halted},{"screen",screen},{"systems",systems},{"initialLoad",initialLoad},{"ramp",Ramp},{"opened",opened},
        {"plain",plain},{"locked",locked},{"drift",peakDrift},{"lockedSpeed",parkSpeed},{"exterior",exterior},{"backIn",backIn},
        {"loadedAgain",loadedAgain},{"closed",closed},{"cycled",cycled},{"openAgain",openAgain},{"deploying",deploying},
        {"walking",walking},{"maxOutside",exitCount},{"outside",outsideCount},{"landed",landed},{"shut",shut},
        {"ordered",ordered},{"footAI",footAI},{"footMetres",footMetres},{"released",released},{"vehicleAI",vehicleAI},
        {"vehicleMetres",vehicleMetres},{"sameOwner",unchanged},{"sameTeam",stable},{"safe",crewSafe},{"buttons",buttons},
        {"emptyBay",emptyBay},{"selected",selected},{"pickupId",pickupRun?identity.Id:0u},{"pickupCycles",pickupCycles},
        {"armedOnly",armedOnly},{"armTime",armTime},{"confirmed",confirmed},{"callRange",callRange},
        {"manifestPage",manifestPage},{"boarders",boarders},{"insideCount",insideCount},{"partialLoad",partialLoad},
        {"returnView",returnView},{"boardingFrames",boardingFrames},{"approachMetres",approachMetres},
        {"reboarded",reboarded},{"restowed",restowed},{"returnedManifest",returnedManifest},{"loadedDrive",loadedDrive},
        {"pickupButtons",pickupRun&&buttons==14+pickupCycles},
        {"errors",errors},{"reason",reason},{"status",status},{"notice",Vcs.Notice??""}
    };
    void Awake()
    {
        VcsCaptureFrame.Attach(gameObject);
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"APC test command");
        probes=new Harmony("leo.vcs.carrier");
        foreach(var method in new[]{"Commands","ReadControls","ConsoleInput","CursorPoint"})
            probes.Patch(AccessTools.Method(V,method),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        probes.Patch(AccessTools.Method(V,"UpdateCamera"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Photograph)));
        probes.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    void OnDestroy(){self=null;probes?.UnpatchSelf();}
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

    // Only the external inspection shots use this chase viewpoint.
    // Wait until the game has stowed the desk and stopped masking the hull.
    static void Photograph(CameraStateManager __0,bool __result)
    {
        var q=self;
        if(!q||!q.ready||!__result||!q.Own||q.prev<6||VcsVehicle.ConsoleOpen||
            Field<bool>("inside")||Field<bool>("seatVisible"))return;
        var hull=q.bus.transform;
        var fwd=Vector3.ProjectOnPlane(hull.forward,Vector3.up).normalized;
        var right=Vector3.Cross(Vector3.up,fwd);
        bool unloading=q.prev>=10;
        bool deployed=q.team.Mode==SquadMode.Ground;
        float width=unloading?deployed?9.5f:6.4f:4.7f;
        var at=hull.position+Vector3.up*(deployed?1.14f:1.04f)-fwd*(deployed?5.4f:unloading?3.9f:2.55f);
        var eye=at+right*width+Vector3.up*(deployed?4.7f:unloading?2.45f:1.68f)-fwd*(deployed?9f:6.7f);
        __0.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(at-eye));
        float angle=deployed?48f:unloading?42f:38f;
        __0.SetDesiredFoV(angle,angle);
        q.views++;
    }
    void Press(int action)
    {
        Check(Own&&VcsVehicle.ConsoleOpen&&(Field<bool>("reaching")||Field<float>("transition")>.97f),"Console not settled");
        int hardware=Field<int[]>("keyRows")[action];
        Check(hardware==(action switch {5=>8,6=>7,8=>9,11=>6,_=>-1}),"Unexpected hardware mapping for "+action);
        var local=(Vector3)Call("CabPivot",hardware);
        var p=VcsView.Camera.WorldToScreenPoint(Field<Transform>("face").TransformPoint(local));
        Check(p.z>0&&p.x>0&&p.y>0&&p.x<Screen.width&&p.y<Screen.height,"Hidden control "+hardware+" "+p);
        Check((int)Call("HardwareIndex",p)==action,"Ray missed hardware action "+action);
        pixel=p;click=true;
        try{Call("ConsoleInput");}
        finally{click=false;pixel=new Vector3(-50,-50);}
        Check(Field<int>("cabPressed")==hardware,"Switch did not move "+hardware);
        buttons++;
        Logger.LogInfo("APC / R"+(hardware-5)+" action "+action+" at "+speed.ToString("F2")+" m/s, ramp "+Ramp.ToString("F2")+"  "+Vcs.Notice);
    }
    bool Display()
    {
        if(!Own||!VcsVehicle.ConsoleOpen||!VcsView.Camera||Field<float>("transition")<.99f)return false;
        var glass=Field<RectTransform>("workGlass");
        if(!glass||!glass.gameObject.activeInHierarchy)return false;
        var canvas=glass.GetComponent<Canvas>();
        var r=(Rect)Call("Face");
        return canvas&&canvas.worldCamera==VcsView.Camera&&canvas.renderMode==RenderMode.WorldSpace&&
            r.width>Screen.width*.39f&&r.height>Screen.height*.3f&&r.xMin>=-5&&r.xMax<=Screen.width+5&&
            r.yMin>=-5&&r.yMax<=Screen.height+5;
    }
    bool Manifest(bool open)
    {
        if(!systems||Panel==null||!Aboard)return false;
        return Read<Squad>(Panel,"Section")==team&&Read<int>(Panel,"Riders")==loaded&&
            Read<int>(Panel,"Seats")==GroundTransport.Capacity(bus.definition)&&
            Read<bool>(Panel,"Interlock")==open&&
            (open?Read<float>(Panel,"Ramp")>=.96f:Read<float>(Panel,"Ramp")<.02f);
    }
    // Read the live panel and transfer. No test code assigns a pickup,
    // changes a passenger or touches the transport's boarding state.
    bool MissionPage(string title)
    {
        if(!systems||Panel==null||Field<int>("systemsTab")!=2)return false;
        var tabs=Read<string[]>(Panel,"Pages");
        int index=Field<int>("missionIndex");
        return index>=0&&index<tabs.Length&&tabs[index]==title;
    }
    bool Calling=>team.GroundPickupCarrier==bus&&GroundTransport.active.TryGetValue(bus.persistentID.Id,out var transfer)&&
        transfer.Vehicle==bus&&transfer.Squad==team&&transfer.Boarding;
    bool Candidate=>MissionPage("PICKUP")&&Read<uint>(Panel,"PickupId")==identity.Id&&
        Read<List<Squad>>(Panel,"PickupList").Contains(team);
    bool Armed=>Candidate&&Read<float>(Panel,"ConfirmUntil")>Time.unscaledTime;
    void CheckArmedOnly()
    {
        Check(Armed&&team.Mode==SquadMode.Ground&&team.CarrierId==0&&!team.GroundPickupCarrier&&
            !GroundTransport.Passenger(bus)&&!GroundTransport.active.ContainsKey(bus.persistentID.Id)&&
            team.GroundOrderRevision==beforeCall&&Ramp<.02f&&members.All(m=>m.Hitbox.enabled),
            "First R4 press changed the ground order, opened the ramp or recalled the team");
    }
    void PickupAction(int n)
    {
        switch(n)
        {
            case 20:
                Check(footAI&&Own&&screen&&!Aboard&&team.Mode==SquadMode.Ground,"No deployed patrol to recall");
                pickupRun=true;Press(5);break;
            case 21:
                Check(emptyBay,"No empty hull page");Press(11);break;
            case 22:
                Check(selected&&Candidate&&!Armed,"Wrong squad before first R4");
                beforeCall=team.GroundOrderRevision;Press(8);CheckArmedOnly();break;
            case 23:
                Check(armedOnly,"No distinct confirmation interval");CheckArmedOnly();
                callRange=Distance(team.transform.position-bus.transform.position);
                Press(8);
                Check(!Armed&&Calling,"Second R4 press did not create an assignment for this rifle squad");
                confirmed=true;break;
            case 24:
                Check(confirmed&&MissionPage("PICKUP"),"Pickup page closed before returning to manifest");
                Press(11);break;
            case 25:
                Check(manifestPage,"No loaded passenger page");
                if(VcsVehicle.ConsoleOpen)Call("ToggleConsole",false);
                Call("SetInterior",false);views=0;break;
            case 26:
                Check(restowed&&Aboard&&Own&&screen,"No secured squad on return to the MFD");
                Press(5);break;
        }
    }
    void ObservePickup(bool after)
    {
        if(prev==20)
            emptyBay=after&&systems&&Field<int>("systemsTab")==0&&Read<int>(Panel,"Riders")==0&&
                !Read<Squad>(Panel,"Section")&&!Read<bool>(Panel,"Interlock")&&
                !GroundTransport.active.ContainsKey(bus.persistentID.Id)&&!team.GroundPickupCarrier&&Ramp<.02f;
        if(prev==21&&after&&MissionPage("PICKUP"))
        {
            var candidates=Read<List<Squad>>(Panel,"PickupList");
            if(candidates.Contains(team)&&!Candidate&&candidates.Count>1&&now>=cycleAt)
            {
                Press(6);pickupCycles++;cycleAt=now+.25f;
            }
            selected=Candidate&&!Armed&&now>=cycleAt&&team.Mode==SquadMode.Ground;
        }
        if(prev==22)
        {
            CheckArmedOnly();
            armTime=now-began;
            armedOnly=after&&armTime>.48f;
        }
        if(prev>=23&&prev<=25)
        {
            Check(Own&&stable&&crewSafe&&unchanged,"Squad, ownership or seat changed during pickup");
            if(prev==24&&after&&MissionPage("MANIFEST"))manifestPage=true;
            if(team.Mode==SquadMode.Ground)
            {
                Check(Calling,"Assigned pickup was lost before reaching the ramp");
                approachMetres=Mathf.Max(approachMetres,callRange-Distance(team.transform.position-bus.transform.position));
            }
            if(team.Mode==SquadMode.Boarding&&team.Boarding?.GroundCarrier==true)
            {
                Check(team.CarrierId==bus.persistentID.Id&&GroundTransport.Passenger(bus)==team,"Team approached the wrong carrier");
                boarders=true;boardingFrames++;
                insideCount=team.Boarding.InsideCount(team);
                if(insideCount>0&&insideCount<loaded&&Ramp>.93f)partialLoad=true;
                if(prev==25&&views>=3&&Ramp>.93f&&!Field<bool>("seatVisible"))returnView=true;
            }
            if(Aboard)
            {
                insideCount=loaded;
                reboarded=confirmed&&boarders&&partialLoad&&boardingFrames>=3&&
                    members.All(m=>!m.Hitbox.enabled&&!m.Weapon.enabled);
                restowed=reboarded&&Ramp<.01f&&speed<.6f;
            }
        }
        if(prev==26&&after&&Manifest(false)&&stable&&crewSafe&&unchanged) returnedManifest=true;
    }
    bool Load(Player player)
    {
        if(!player.Aircraft||!player.Aircraft.IsLanded()||!player.Aircraft.rb||player.Aircraft.rb.linearVelocity.sqrMagnitude>.8f)
        {parkedSince=0;reason="waiting for parked Ibis";return false;}
        if(parkedSince==0)parkedSince=now;
        if(!bus)bus=FindObjectsOfType<GroundVehicle>().Where(v=>v&&v.IsServer&&v.definition?.jsonKey=="6x6_1_APC"&&v.HQ.Value==player.HQ)
            .OrderBy(v=>(v.transform.position-player.Aircraft.transform.position).sqrMagnitude).FirstOrDefault();
        if(!bus||!bus.rb||bus.NetId==0||bus.persistentID.Id==0||!VcsVehicle.Eligible(bus))
        {reason="waiting for eligible mission APC";return false;}
        team=GroundTransport.Passenger(bus);
        if(!team||!team.Initialized||!Aboard||!team.Server||team.AliveCount<1)
        {reason="waiting for embarked mission squad";return false;}
        if(now-parkedSince<2f||!CameraStateManager.i)return false;
        Check(team.Spec.Key=="RIFLE_SQUAD"&&team.AliveCount==6,"Unexpected authored manifest "+team.Spec.Key);
        Check(SquadOwnership.CanCommand(team,player)&&team.Members.All(m=>!m.Hitbox.enabled),"Passengers exposed or out of command");
        Check(!VcsLink.Local&&!VcsVehicle.Active,"Unexpected existing controller");
        aircraft=player.Aircraft;original=bus.Networkowner;initial=bus.transform.position.ToGlobalPosition();
        owner=team.CommandOwner;identity=team.Vehicle.persistentID;loaded=team.AliveCount;members=team.Members.ToArray();
        reason="";ready=true;
        Logger.LogInfo("APC / loaded "+loaded+" riflemen aboard "+bus.persistentID.Id+" squad "+identity.Id);
        return true;
    }
    GlobalPosition Ground(Vector3 p)
    {
        Check(WalkSurface.GroundNear(p,team.Vehicle,null,.04f,6f,6f,out var floor),"No ground on test lane");
        return floor.ToGlobalPosition();
    }
    void Action(int n)
    {
        if(n>=20&&n<=26){PickupAction(n);return;}
        switch(n)
        {
            case 1:VcsVehicle.Take(bus,VehicleSeat.Driver);break;
            case 2:Check(moving&&reach,"No moving reach");Press(5);break;
            case 3:
                movingSpeed=speed;
                Check(mobilePage&&movingSpeed>.85f,"Vehicle stopped before test");
                Press(6);break;
            case 4:Check(screen&&halted,"Not stationary at MFD");Press(5);break;
            case 5:Check(initialLoad,"No closed manifest");Press(6);break;
            case 6:Check(opened&&plain,"Driver view did not return");halt=bus.transform.position.ToGlobalPosition();break;
            case 7:Check(screen&&locked,"No return from open-ramp throttle check");Press(5);break;
            case 8:Check(loadedAgain,"Lost manifest before closing");Press(6);break;
            case 9:Check(cycled,"No closed ramp before second open");Press(6);break;
            case 10:
                Check(openAgain&&Manifest(true),"No open manifest for deployment");
                Press(8);
                // Only change the inspection view. Never call the unload path.
                if(VcsVehicle.ConsoleOpen)Call("ToggleConsole",false);
                Call("SetInterior",false);views=0;break;
            case 11:
                Check(landed&&shut,"No AI team outside the carrier");
                footStart=team.transform.position.ToGlobalPosition();
                footGoal=Ground(team.transform.position-bus.transform.forward*17f+bus.transform.right*6f);
                MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},footGoal,false));
                break;
            case 12:
                Check(released&&!VcsVehicle.Driving(bus)&&bus.UnitCommand,"Control was not returned to the native APC");
                vehicleStart=bus.transform.position.ToGlobalPosition();
                vehicleGoal=Ground(bus.transform.position+bus.transform.forward*55);
                bus.SetHoldPosition(false);
                bus.UnitCommand.SetDestination(vehicleGoal,true,false);
                break;
        }
    }
    void LateUpdate()
    {
        if(step==null||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||errors!=0)return;
        try{Observe();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Observe()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return;
        now=Time.unscaledTime;
        if(!ready&&!Load(player))return;
        Check(bus&&!bus.disabled&&team&&team.Vehicle&&!team.Vehicle.disabled,"Lost a live unit");
        speed=bus.rb.linearVelocity.magnitude;
        travel=Mathf.Max(travel,Gap(initial,bus.transform.position.ToGlobalPosition()));
        if(prev!=step.Value){prev=step.Value;began=now;frameAt=Time.frameCount;Action(prev);nextLog=0;}
        unchanged&=bus.Networkowner==original&&team.CommandOwner==owner&&player.Aircraft==aircraft;
        stable&=team.Vehicle.persistentID==identity&&team.AliveCount==loaded&&team.Members.SequenceEqual(members)&&Squad.Live.Contains(team);
        crewSafe&=!VcsLink.Local&&members.All(m=>VcsMotor.Driver(m)==null);
        bool after=now-began>.36f&&Time.frameCount-frameAt>=4;
        driver=Own&&VcsVehicle.Driving(bus)&&Field<bool>("seatVisible")&&after;
        reach=Own&&VcsVehicle.ConsoleOpen&&Field<bool>("reaching")&&Field<float>("transition")<.01f;
        screen=Display();
        systems=screen&&Field<bool>("systemsPage");
        plain=Own&&!VcsVehicle.ConsoleOpen&&Field<float>("transition")<.01f&&Field<bool>("seatVisible");
        if(prev==1&&reach&&Aboard&&travel>1.6f&&speed>1.3f&&Read<VehicleIntent>(Lease,"Input").Throttle>.5f)moving=true;
        if(prev==2&&reach&&Field<bool>("systemsPage")&&speed>.9f)mobilePage=true;
        if(prev==3)
        {
            Check(Aboard&&Ramp<.02f,"Moving APC opened or dropped passengers");
            if(after&&speed>.85f)refused=true;
            if(refused&&speed<.26f&&!VcsVehicle.ConsoleOpen&&now-haltedAt>.4f&&haltedAt>0)halted=true;
            if(speed>=.26f)haltedAt=0;else if(haltedAt==0)haltedAt=now;
        }
        if(prev==4&&after&&Manifest(false))initialLoad=true;
        if(prev==5&&after&&Manifest(true)&&Hatch.Passage(out var sill,out var lintel)&&
            Vector3.Distance(sill,lintel)>.55f)opened=true;
        if(prev==6)
        {
            Check(Aboard&&Ramp>=.96f,"Ramp fell shut during throttle test");
            if(!locked&&(Input.GetKey(KeyCode.W)||Read<VehicleIntent>(Lease,"Input").Throttle>.5f))
            {
                if(attemptAt==0)attemptAt=now;
                parkSpeed=Mathf.Max(parkSpeed,speed);
                peakDrift=Mathf.Max(peakDrift,Gap(halt,bus.transform.position.ToGlobalPosition()));
                Check(Mathf.Abs(Read<float>(Lease,"Motor"))<.02f&&speed<.6f&&peakDrift<.32f,"Open ramp admitted drive power");
                if(now-attemptAt>.86f&&VcsVehicle.Driving(bus))locked=true;
            }
            exterior=locked&&views>=4&&!Field<bool>("inside");
            if(exterior)backIn=false;
            if(locked&&views>=4&&plain)backIn=true;
        }
        if(prev==7&&after&&Manifest(true))loadedAgain=true;
        if(prev==8&&after&&Manifest(false)&&Ramp<.01f)
        {closed=true;cycled=Aboard&&team.Members.All(m=>!m.Hitbox.enabled);}
        if(prev==9&&after&&Manifest(true))openAgain=true;
        if(prev==10)
        {
            if(team.Mode==SquadMode.Deploying&&team.Deployment!=null&&team.Deployment.GroundCarrier)
            {
                deploying=true;
                outsideCount=Enumerable.Range(0,loaded).Count(i=>team.Deployment.Outside(i));
                exitCount=Math.Max(exitCount,outsideCount);
                if(views>=3&&Ramp>.93f&&outsideCount>0&&outsideCount<loaded)walking=true;
            }
            if(team.Mode==SquadMode.Ground)
            {
                outsideCount=members.Count(m=>m.Hitbox.enabled);
                landed=deploying&&walking&&outsideCount==loaded&&team.CarrierId==0&&!GroundTransport.Passenger(bus)&&
                    Vector3.Dot(team.transform.position-bus.transform.position,bus.transform.forward)< -3.2f&&
                    stable&&crewSafe&&SquadOwnership.CanCommand(team,player);
                shut=landed&&Ramp<.01f;
            }
        }
        if(pickupRun&&prev>=20&&prev<=26)ObservePickup(after);
        if(prev==11)
        {
            ordered|=team.HasDestination||MapRoutes.Count(team)>0;
            footMetres=Gap(footStart,footGoal)-Gap(team.transform.position.ToGlobalPosition(),footGoal);
            footAI|=ordered&&footMetres>2f&&crewSafe&&team.Mode==SquadMode.Ground&&team.Members.All(m=>m.Hitbox.enabled);
        }
        if(prev==11||prev==26)
        {
            var camera=CameraStateManager.i;
            released=footAI&&(!pickupRun||returnedManifest&&Aboard)&&
                !VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen&&!VcsVehicle.Driving(bus)&&
                player.Aircraft==aircraft&&aircraft.IsLanded()&&camera&&camera.followingUnit==aircraft&&
                (camera.currentState==camera.cockpitState||camera.currentState==camera.chaseState);
        }
        if(prev==12)
        {
            vehicleMetres=Gap(vehicleStart,vehicleGoal)-Gap(bus.transform.position.ToGlobalPosition(),vehicleGoal);
            vehicleAI=vehicleMetres>2&&!VcsVehicle.Active&&!VcsVehicle.Driving(bus)&&!VcsLink.Local&&crewSafe;
            if(pickupRun)loadedDrive=vehicleAI&&returnedManifest&&Aboard&&stable&&unchanged&&
                Distance(bus.transform.position-team.transform.position)<1.2f&&members.All(m=>!m.Hitbox.enabled);
        }
        if(now<nextLog)return;
        nextLog=now+1;
        status=FormattableString.Invariant($"step {prev} travel {travel:F1} speed {speed:F2} ramp {Ramp:F2} panel {screen}/{systems} aboard {Aboard} mode {team.Mode} outside {outsideCount} AI {footMetres:F1}/{vehicleMetres:F1}m");
        Logger.LogInfo(status);
    }
}
