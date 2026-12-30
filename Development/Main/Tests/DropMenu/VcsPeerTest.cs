using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// The fixture selects a loaded carrier and centres the map. All possession,
// menu, placement and cancellation inputs come from the scenario.
[BepInPlugin("leo.vcs.dropmenu","BattleSpace passenger menu QA","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    static VcsPeerTest self;
    Harmony hooks;
    Player player;
    Aircraft home, flight;
    GroundVehicle bus;
    Unit carrier;
    Squad team;
    Member passenger;
    InfantrySortiePlan plan;
    int index, stage, requests, accepted, exits, errors;
    uint token, revision;
    ulong owner;
    float since, commandTime, nextSearch, positioned;
    bool ground, centered, sentFromCursor, tFree, textEntry, joined;
    GlobalPosition cursor, ordered, destination;
    string reason="", receipt="", action="";
    static readonly GlobalPosition site=new GlobalPosition(27877,139.35f,-18860);
    static readonly GlobalPosition other=new GlobalPosition(27877,139.35f,-19287);
    GlobalPosition Target=>stage==10?other:site;
    float Elapsed=>Time.unscaledTime-since;
    static float Distance(GlobalPosition a,GlobalPosition b)=>ParaFlight.Horizontal(a-b).magnitude;
    static T Menu<T>(string name)=>(T)AccessTools.Field(typeof(VcsCommand),name).GetValue(null);

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        ground=Config.Bind("Probe","Ground",false,"Use the Convoy APC instead of the inbound Ibis.").Value;
        VcsCaptureFrame.Attach(gameObject);
        hooks=new Harmony("leo.vcs.dropmenu");
        var focus=new HarmonyMethod(typeof(VcsPeerTest),nameof(Focus));
        hooks.Patch(AccessTools.Method(typeof(VcsCommand),"Ready"),transpiler:focus);
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:focus);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsJourney),"Apply"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Receipt)));
        hooks.Patch(AccessTools.Method(typeof(VcsCommand),"Handle"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(ChatKey)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}

    // Match RouteTap and Inbound for an unfocused graphics runner. Keep all
    // input, chat, pause and map checks. No replacement menu or order calls.
    static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var sets)&&sets is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void ChatKey(bool __result)
    {
        if(self&&self.stage==11&&Input.GetKeyDown(KeyCode.T))
            self.tFree=!__result&&VcsInterface.Key==KeyCode.Q;
    }
    static void Receipt(Player __0,byte[] __2,MapOrderReceipt.Result __result)
    {
        if(!self||!self.joined)return;
        try{self.Observe(__0,__2,__result);}
        catch(Exception e){self.Fail(e.Message);}
    }
    void Observe(Player sender,byte[] bytes,MapOrderReceipt.Result r)
    {
        receipt=r.Text??"";
        if(VcsJourney.IsExit(bytes[4])){exits++;Fail("Unexpected passenger exit request");return;}
        requests++;
        // In single player Apply returns synchronously inside CommitPoint.
        // Compare with the real cursor before EndMark closes the map.
        Require(stage==6&&centered&&requests==1&&bytes.Length==37&&bytes[4]==VcsJourney.Destination&&
            VcsCommand.Marking&&DynamicMap.mapMaximized&&Input.GetMouseButtonDown(0),"Unexpected order or click-through");
        Require(sender==player&&r.Id!=0&&r.Id==BitConverter.ToUInt32(bytes,0)&&
            BitConverter.ToUInt32(bytes,5)==token&&BitConverter.ToUInt32(bytes,9)==team.Vehicle.persistentID.Id&&
            BitConverter.ToUInt32(bytes,13)==team.Vehicle.NetId&&BitConverter.ToUInt32(bytes,17)==carrier.persistentID.Id&&
            BitConverter.ToUInt32(bytes,21)==carrier.NetId,"Wrong passenger, carrier or assignment in request");
        ordered=new GlobalPosition(BitConverter.ToSingle(bytes,25),BitConverter.ToSingle(bytes,29),BitConverter.ToSingle(bytes,33));
        sentFromCursor=DynamicMap.i.TryGetCursorCoordinates(out var at)&&(ordered-at).sqrMagnitude<.1f&&Distance(site,ordered)<10;
        Require(sentFromCursor&&r.Requested==1&&r.Accepted==1,"Passenger destination rejected or misplaced. "+receipt);
        accepted++;
    }
    void Advance(){stage++;since=Time.unscaledTime;}
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    void Fail(string message)
    {
        if(errors++!=0)return;
        reason=message;
        Logger.LogError("DropMenu at stage "+stage+" failed. "+message);
    }

    void SelectCarrier()
    {
        if(Time.unscaledTime<nextSearch)return;
        nextSearch=Time.unscaledTime+.25f;
        if(!GameManager.GetLocalPlayer<Player>(out player)||!player||!player.HQ||!DynamicMap.i)return;
        home=player.Aircraft;
        if(!home||!home.IsLanded()||!home.rb||home.rb.linearVelocity.sqrMagnitude>4f)return;
        if(ground)
        {
            bus=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>v&&v.IsServer&&!v.disabled&&
                v.HQ.Value==player.HQ&&v.definition?.jsonKey=="6x6_1_APC");
            if(!bus||!bus.rb||bus.rb.linearVelocity.sqrMagnitude>.3f||GroundTransport.Passenger(bus))return;
            team=Squad.Live.FirstOrDefault(s=>s&&s.Server&&s.Initialized&&s.Mode==SquadMode.Ground&&
                s.Spec.Key=="RIFLE_SQUAD"&&s.AliveCount==6&&SquadOwnership.CanCommand(s,player)&&
                Vector3.Distance(s.transform.position,bus.transform.position)<25f);
            if(!team)return;
            // Use the normal mission-start load path for this parked pair.
            // No synthetic driver command, path or passenger assignment.
            Require(GroundTransport.Load(bus,team,true),"Convoy starting load failed");
            carrier=bus;
        }
        else
        {
            flight=FindObjectsOfType<Aircraft>().FirstOrDefault(a=>a&&a!=home&&a.HQ.Value==player.HQ&&
                a.IsServer&&!a.disabled&&a.Player==null&&Transport.IsIbis(a.definition));
            if(!flight||flight.IsLanded()||Transport.SeatsUsed(flight)!=6||Transport.Fresh(flight).Length!=1||
                VcsAirPolicy.Pending(flight)==null)return;
            carrier=flight;
        }
        Require(Screen.width==1600&&Screen.height==900,"Run graphics at 1600 x 900");
        DynamicMap.i.Maximize();
        Advance();
    }
    void Setup()
    {
        if(stage==0){SelectCarrier();return;}
        if(stage==1&&DynamicMap.mapMaximized&&Elapsed>.6f)
        {
            if(VcsManifest.Carrier!=carrier||VcsManifest.Count!=1)
            {
                DynamicMap.i.UnselectAll();
                DynamicMap.i.SelectIcon(carrier);
                VcsManifest.Scan();
                since=Time.unscaledTime;
            }
            if(VcsManifest.Carrier==carrier&&VcsManifest.Count==1&&
                (ground?VcsManifest.Current.Live==team:VcsManifest.Current.Cargo!=null))Advance();
            return;
        }
        if(stage!=2||!VcsLink.Local||!VcsView.Seated||DynamicMap.mapMaximized)return;
        if(ground)
        {
            Require(team==VcsLink.Local,"Selected the wrong APC passenger");
            revision=Revision();
        }
        else
        {
            team=VcsLink.Local;
            if(!VcsJourney.Tracking||!VcsAirPolicy.Trip(flight,out plan,out var paused,out var unloading)||
                paused||unloading||!PilotHas(plan))return;
            Require(Distance(plan.Site,new GlobalPosition(27877,139.35f,-19100))<5&&
                Distance(plan.Site,VcsJourney.Point)<2,"Original inbound landing zone lost");
        }
        index=VcsLink.Index;
        Require(index>=0&&index==VcsRules.Leader(team),"Expected the squad leader");
        passenger=team.Members[index];owner=team.CommandOwner;token=VcsLink.Assignment(team);
        Require(token!=0&&VcsInterface.Key==KeyCode.Q,"Missing control assignment or default Q binding");
        joined=true;
        Advance();
    }

    bool PilotHas(InfantrySortiePlan route)=>route!=null&&flight.Player==null&&
        F.Get<PilotBaseState>(flight.pilots[0],"currentState") is InfantryTransportPilotState live&&
        live.plan==route&&!live.ReleaseStarted;
    uint Revision()=>GroundTransport.destinations.TryGetValue(bus,out var current)?current.MapRevision:0;
    bool Tracking()=>VcsJourney.Tracking&&VcsJourney.Passenger==team&&VcsJourney.Carrier==carrier&&
        Distance(VcsJourney.Point,destination)<2&&!VcsJourney.Transit&&!VcsJourney.Alert;

    void CheckPassenger()
    {
        Require(home&&player.Aircraft==home&&carrier&&!carrier.disabled&&team&&VcsLink.Local==team&&
            VcsLink.Index==index&&team.Members[index]==passenger&&team.CommandOwner==owner&&
            VcsLink.Controls(player,team)&&VcsLink.Assignment(team)==token&&VcsView.Seated&&
            team.Mode==SquadMode.Carried&&team.CarrierId==carrier.persistentID.Id&&team.AliveCount==6&&
            VcsJourney.Aboard&&!VcsJourney.Direct&&!VcsVehicle.Active&&!Vcs.Current.Fire,
            "Possession, passenger count, seat or carrier changed, or a command click fired");
        Require(ground?GroundTransport.Passenger(bus)==team:
            Transport.SeatsUsed(flight)==6&&Transport.Carried(flight).SingleOrDefault()==team,
            "Passenger manifest changed");
        if(accepted==0)
        {
            Require(ground?Revision()==revision:PilotHas(plan),"Original route changed before the click");
            return;
        }
        if(ground)
        {
            var command=bus.UnitCommand.GetCommandCached();
            Require(VcsGroundTransport.PassengerPlan(team,out var point,out var status)&&status!="EXISTING ROUTE"&&
                command.player==player&&point==bus.GetDestination()&&Distance(ordered,point)<5,
                "Native driver did not retain the passenger destination");
            if(stage==6)
            {
                Require(Revision()!=revision,"Missing native player move");
                revision=Revision();commandTime=command.time;destination=point;
            }
            Require(revision==Revision()&&command.time==commandTime&&destination==point,
                "APC order replaced or reissued");
        }
        else
        {
            Require(VcsAirPolicy.Trip(flight,out var active,out var paused,out var unloading)&&
                !paused&&!unloading&&PilotHas(active)&&active.Method==Insertion.Ground&&active.Authored&&
                Distance(ordered,active.Site)<5,"AI pilot lost the landing order");
            if(stage==6)
            {
                Require(active!=plan&&Distance(plan.Site,active.Site)>100,"Original flight was not retasked");
                plan=active;destination=active.Site;
            }
            Require(plan==active&&destination==active.Site,"Landing plan reset or replaced");
        }
        if(stage>=8)Require(Tracking(),"Passenger HUD lost the accepted route");
    }

    void CheckMenu()
    {
        bool click=Input.GetMouseButtonDown(0);
        if(stage==3||stage==7)
        {
            if(!Input.GetKeyDown(KeyCode.Q))return;
            Require(stage==3||Tracking(),"No accepted route to preserve");
            var groups=Menu<List<VcsCommand.Item>>("groups");
            var items=Menu<List<VcsCommand.Item>>("items");
            Require(VcsCommand.Open&&!DynamicMap.mapMaximized&&groups.Count>0&&groups[0].Label=="Destination"&&
                items.Count>0&&items[0].Run!=null,"Q did not expose passenger destinations");
            action=items[0].Label;
            Require(action==(ground?"Drop-off point":"Landing zone"),"Wrong passenger menu action. "+action);
            Advance();
        }
        else if(stage==4||stage==8)
        {
            Require(VcsCommand.Open&&!DynamicMap.mapMaximized,"Destination menu closed unexpectedly");
            if(!click)return;
            Require(Menu<int>("section")==0&&Menu<bool>("expanded"),"Destination flyout did not open");
            Advance();
        }
        else if(stage==5||stage==9)
        {
            if(!click)return;
            Require(!VcsCommand.Open&&VcsCommand.Marking&&Menu<VcsCommand.Mark>("mark")==VcsCommand.Mark.Drop&&
                VcsJourney.PlannedDrop==0&&DynamicMap.mapMaximized,"Destination click did not enter ground placement");
            Advance();
            centered=false;positioned=0;
        }
        else if(stage==6||stage==10)
        {
            if(stage==6&&accepted==1)
            {
                Require(click&&!VcsCommand.Marking&&!DynamicMap.mapMaximized&&Vcs.Notice==receipt,
                    "Successful placement did not close the map and report dispatch");
                Advance();return;
            }
            if(stage==10&&Input.GetKeyDown(KeyCode.Q))
            {
                Require(centered&&!click&&!VcsCommand.Open&&!VcsCommand.Marking&&!DynamicMap.mapMaximized&&
                    VcsJourney.PlannedDrop==0&&Vcs.Notice=="Point selection cancelled",
                    "Q did not cancel the second placement");
                Advance();return;
            }
            Require(VcsCommand.Marking&&DynamicMap.mapMaximized&&!click,"Unexpected placement reset or rejected click");
            // Let the native map finish opening and the flyout click release.
            if(centered||Elapsed<.4f||Input.GetMouseButton(0))return;
            if(positioned==0)
            {
                DynamicMap.i.SetZoomLevel(32f);
                DynamicMap.i.SetMapTarget(Target);
                positioned=Time.unscaledTime;
                return;
            }
            if(Time.unscaledTime-positioned<1.5f||!DynamicMap.i.TryGetCursorCoordinates(out cursor)||
                Distance(cursor,Target)>10||NativeInfantryPage.BlocksScreenPoint(Input.mousePosition))return;
            if(stage==10)centered=Distance(cursor,destination)>100;
            else if(ground)centered=SquadCommandUI.TryMapGround(cursor,out var mark)&&
                WalkSurface.GroundNear(mark.ToLocalPosition(),team.Vehicle,bus,.04f,1f,1f,out var floor)&&
                WalkSurface.Free(floor,team.Vehicle,bus);
            else centered=AircraftLandingZones.Surface(cursor,out var surface)&&
                AIAircraftPolicy.TryLandSurface(surface.ToLocalPosition(),flight,out var spot)&&
                AIAircraftPolicy.GroundFootprint(flight,spot)&&AIAircraftPolicy.SiteSafe(flight,spot);
        }
        else if(stage>=11)
        {
            Require(!VcsCommand.Busy&&!DynamicMap.mapMaximized,"Orders reopened or retained the cursor");
            if(!tFree)return;
            textEntry|=NativeInfantryPage.TextEntryFocused||NuclearOption.MissionEditorScripts.InputFieldChecker.InsideInputField;
            if(stage==11)Advance();
        }
    }

    void LateUpdate()
    {
        if(!self||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!joined){Setup();return;}
            CheckPassenger();
            CheckMenu();
        }
        catch(Exception e){Fail(e.Message);}
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"stage",stage},{"errors",errors},{"reason",reason},{"ground",ground},{"action",action},
        {"ready",stage==2&&Elapsed>.35f},{"seated",joined&&stage==3&&Elapsed>.5f&&errors==0},
        {"centered",centered&&VcsCommand.Marking},{"cursorX",cursor.x},{"cursorZ",cursor.z},
        {"orders",requests},{"accepted",accepted},{"exits",exits},{"receipt",receipt},
        {"from_cursor",sentFromCursor},{"destinationX",destination.x},{"destinationZ",destination.z},
        {"phase",VcsJourney.Phase??""},{"tracked",stage==7&&Tracking()&&!VcsCommand.Busy&&errors==0},
        {"cancelled",stage==11&&Elapsed>.35f&&!VcsCommand.Busy&&Tracking()&&errors==0},
        {"chat_free",tFree},{"text_entry",textEntry},{"same_trip",stage==12&&Elapsed>.6f&&errors==0&&
            accepted==1&&requests==1&&exits==0&&sentFromCursor&&Tracking()}
    };
}
