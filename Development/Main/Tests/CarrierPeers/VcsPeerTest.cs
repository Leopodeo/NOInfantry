using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Mirage;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Item=NOInfantry.Squads.VcsDeployment.Item;

// Private NO Agentic MP fixture. The client places a real deployment order,
// takes the purchased APC, drives it and operates its actual systems keys.
// The server observes native passengers and probes *denied* requests on the
// existing authenticated station. No synthesized actors, leases or movement.
[BepInPlugin("leo.vcs.carrierpeers","Private APC hardware peers","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static;
    static readonly Type V=typeof(VcsVehicle),D=typeof(VcsDeployment);
    static FieldInfo sample;
    static MethodInfo command;
    Harmony hooks;
    ConfigEntry<int> step;
    Player local,buyer,original;
    SavedAirbase friendly;
    Squad team;
    GroundVehicle bus;
    GroundTransportHatch hatch;
    Member[] originalMembers;
    object transfer;
    uint teamId,vehicleId,token;
    bool finished;
    bool ready,host,valid,live,owner,parked,carried,ground,walking,same=true,unoccupied=true,authorized=true;
    bool deniedBefore,deniedAfter,gunnerDenied,closedDenied,movingDenied,otherDenied,braked,consumed;
    bool earlyDenied,busyDenied,transferSeen,gunnerKeys;
    bool held,started,disembarked,policy,wasEditorHold,wasAutonomous,observedDriver,clean,emptyDenied;
    // The longer scenario re-enters the same APC only after the first
    // scenario's clean handback, with a different station token.
    bool returning,returnDriver,wrongPickupDenied,previewing,preview,confirmed,boardAck,boardBusy;
    bool boarding,rampSeen,resealed,manifestRead,returnReleased,returnDenied;
    bool freshDriver,approach,reverse;
    const float StandOff=GroundTransport.BoardingRange*.36f;
    float furthest,callRange=-1;
    uint oldToken;
    object pickupTransfer;
    int pickupOrders,inside;
    int seen,errors,price,opens,closes,unloads,presses,peakOutside,unloaded,invalid,manual,auto,acks;
    float parkedAt,stageAt,heldTime,maximumSpeed,attemptSpeed,maximumDrift,speed,stoppedAt;
    GlobalPosition rampPosition;
    string reason="",status="",reply="";
    bool Own=>bus&&VcsVehicle.Active&&VcsVehicle.Local==bus;
    float Fraction=>hatch?hatch.Fraction:0;
    bool Open=>hatch&&Fraction>=.96f&&hatch.Passage(out var sill,out var lintel)&&lintel.y>sill.y+.5f;
    bool Closed=>hatch&&Fraction<=.005f&&!hatch.Passage(out _,out _)&&(!host||!Field<IDictionary>(V,"gates").Contains(bus));
    bool Stopped=>speed<.35f&&stoppedAt>0&&Time.time-stoppedAt>.38f;
    bool Driver=>host?VcsVehicle.Driving(bus):Own&&VcsVehicle.Seat==VehicleSeat.Driver&&VcsVehicle.Direct;
    float Range=>team&&bus?Vector3.Distance(team.transform.position,bus.transform.position):-1;
    bool InRange=>Range>=0&&Range<=GroundTransport.BoardingRange;
    static T Field<T>(Type t,string name)=>(T)t.GetField(name,Flags).GetValue(null);
    static T Get<T>(object instance,string name)=>(T)AccessTools.Field(instance.GetType(),name).GetValue(instance);
    static object Call(string method,params object[] args)=>AccessTools.Method(V,method).Invoke(null,args);
    static IDictionary Transfers=>Field<IDictionary>(typeof(GroundTransport),"active");
    static bool Stationary(Player p)=>p&&p.HQ&&p.Aircraft&&!p.Aircraft.disabled&&!p.Aircraft.HasEjected()&&
        p.Aircraft.rb&&p.Aircraft.IsLanded()&&p.Aircraft.rb.linearVelocity.sqrMagnitude<=4f;
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"Private driver sequence.");
        hooks=new Harmony("leo.vcs.carrierpeers");
        var read=AccessTools.Method(V,"ReadControls");
        sample=AccessTools.Field(read.GetParameters()[0].ParameterType,"Input");
        command=AccessTools.Method(V,"CrewCommand");
        hooks.Patch(read,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Sample)));
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(D,"Apply"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Receipt)));
        hooks.Patch(AccessTools.Method(typeof(SquadNet),"SendAuthenticated"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Report)));
        hooks.Patch(AccessTools.Method(typeof(GroundTransport),"Dismounted"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Released)));
        if(command!=null)
        {
            hooks.Patch(command,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Ack)));
            hooks.Patch(AccessTools.Method(V,"CrewFeedback"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Feedback)));
        }
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    // Keep headless flight telemetry bounded. No loadout changes.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Receipt(Player __0,INetworkPlayer __1,MapOrderReceipt.Result __result)
    {
        var q=self;
        if(!q||!q.ready||!q.host||__1==null)return;
        q.buyer=__0;
        q.status=__result.Text??"";
        q.valid=__result.Accepted==1&&__result.Requested==1&&q.local!=__0&&SquadNet.ResolvePlayer(__1)==__0;
    }
    static void Report(byte __1,byte[] __2)
    {
        var q=self;
        if(!q||!q.ready||!q.host||__1!=VcsDeployment.Report||__2==null||__2.Length!=12||__2[5]!=1||__2[6]!=0)return;
        q.teamId=BitConverter.ToUInt32(__2,8);
    }
    static void Ack(object __0,byte __1,uint __2,bool __3)
    {
        var q=self;
        if(!q||!q.host||!q.live||__0==null)return;
        if(!__3){q.invalid++;return;}
        if(q.teamId!=__2||Get<Unit>(__0,"Unit")!=q.bus||Get<Player>(__0,"Player")!=q.buyer||
            Get<VehicleSeat>(__0,"Role")!=VehicleSeat.Driver||Get<uint>(__0,"Token")!=q.token)
            q.authorized=false;
        if(__1==1)q.opens++;
        if(__1==2)q.closes++;
        if(__1==3)q.unloads++;
        if(__1==4)q.auto++;
        if(__1==5)q.manual++;
        if(__1==12)q.pickupOrders++;
    }
    static void Feedback(bool __0,string __1)
    {
        var q=self;
        if(!q||q.host||!q.live)return;
        q.reply=__1??"";
        // The first BOARD key gives positive *local* feedback. It is not
        // the host's reply, which only arrives after the second key.
        if(q.previewing)
        {
            q.preview=__0&&q.reply.Contains("CONFIRM")&&q.reply.Contains("squad")&&!q.reply.Contains("#");
            return;
        }
        if(__0)q.acks++;else q.invalid++;
        if(q.returning&&q.confirmed&&__0&&q.acks==7)q.boardAck=true;
        q.Logger.LogInfo($"Crew reply accepted={__0} text={q.reply}");
    }
    static void Released(Squad __0,uint __1)
    {
        var q=self;
        if(q&&q.host&&q.live&&__0==q.team&&__1==q.vehicleId)q.unloaded++;
    }
    // Substitute the client's driving axes alone. Real network traffic,
    // station permissions, brakes and wheel contacts are never bypassed.
    static void Sample(object __0)
    {
        var q=self;
        if(!q||q.host||!q.Own||VcsVehicle.Seat!=VehicleSeat.Driver)return;
        var input=(VehicleIntent)sample.GetValue(__0);
        bool rolling=q.seen==4&&Time.time-q.stageAt<3.8f;
        bool challenge=q.seen==7&&Time.time-q.stageAt<2.8f;
        input.AutoDrive=false;input.Turn=0;
        input.Throttle=rolling||challenge?1f:0f;
        input.Brake=input.Throttle==0;
        if(q.seen==15&&q.returning&&q.freshDriver&&!q.returnDriver&&q.ground&&q.Closed&&
            q.Driver&&q.token!=0&&q.token!=q.oldToken&&Get<uint>(__0,"Token")==q.token)
            q.ApproachTeam(ref input);
        sample.SetValue(__0,input);
    }
    // Between the two leases the APC is genuinely under native control. A
    // few seconds spent on cross-peer checks can take it well past the pickup
    // radius. Drive the same vehicle back from its actual location. No hold
    // order, reset, forced list entry or teleport is used on either peer.
    void ApproachTeam(ref VehicleIntent input)
    {
        var target=team.transform.position-bus.transform.position;
        target.y=0;
        float range=target.magnitude;
        if(range<=StandOff)return; // Sample defaults to full brake.
        var nose=bus.transform.forward;nose.y=0;nose.Normalize();
        if(!approach)
        {
            approach=true;
            reverse=Vector3.Dot(nose,target)<0;
            Logger.LogInfo($"Return driver approaching squad {teamId} at {range:F1} m, reverse={reverse}");
        }
        float direction=reverse?-1:1;
        var course=nose*direction;
        float speedAlong=Vector3.Dot(bus.rb.linearVelocity,course);
        float cap=Mathf.Clamp((range-StandOff)*.42f,2.4f,7.3f);
        // Let the real brakes stop any motion inherited from the AI first.
        if(speedAlong<-.6f||speedAlong>cap+1)return;
        input.Brake=false;
        input.Throttle=direction*Mathf.Clamp((cap-speedAlong)*.48f,.16f,1);
        // The usual return is almost straight back along the strip. Avoid
        // chasing very small lateral errors through delayed position updates.
        float bearing=Vector3.SignedAngle(course,target,Vector3.up);
        float lateral=Mathf.Abs(Vector3.Cross(course,target).y);
        input.Turn=lateral<StandOff*.48f&&Mathf.Abs(bearing)<65f?0:Mathf.Clamp(bearing/33f,-.85f,.85f);
    }
    void Order()
    {
        Require(!host&&Field<uint>(D,"pending")==0,"Expected a free client deployment writer");
        var cart=Field<List<Item>>(D,"cart");
        cart.Clear();
        var item=new Item{Team=0,Carrier=2};
        Require(item.Valid()&&VcsDeployment.Chassis(item.Hull).jsonKey=="AFV8_APC","Expected AFV8 APC with rifle squad");
        cart.Add(item);price=item.Cost(local.PlayerRank);
        D.GetField("site",Flags).SetValue(null,friendly);
        D.GetField("join",Flags).SetValue(null,false);
        AccessTools.Method(D,"Send").Invoke(null,null);
    }
    static void SamplePanel(object instruments)
    {
        AccessTools.Method(instruments.GetType(),"Sample").Invoke(instruments,new[]{Field<object>(V,"mine")});
    }
    object panelStation;
    object ReadSystems(bool vacant=false)
    {
        // Focus is a camera change. A second press on SYSTEMS while it is
        // already open returns to the crew page, just like the real button.
        object current=Field<object>(V,"mine");
        bool visible=Field<bool>(V,"systemsPage");
        if(ReferenceEquals(panelStation,current)&&current!=null)
            Require(visible,"Reopening the same APC station lost its SYSTEMS page");
        if(!visible)Call("PressSwitch",5);
        Require(Field<bool>(V,"systemsPage")&&VcsVehicle.ConsoleOpen,"SYSTEMS page refused");
        panelStation=current;
        // On a headless client there is no GUI repaint. Run its read-only
        // live instrument sampling pass, using the existing lease and panel.
        var instruments=Field<object>(V,"systems");
        SamplePanel(instruments);
        Require(Get<Squad>(instruments,"Section")==(vacant?null:team)&&Get<int>(instruments,"Riders")==(vacant?0:6)&&
            Get<int>(instruments,"Seats")==GroundTransport.Capacity(bus.definition)&&
            Mathf.Abs(Get<float>(instruments,"Ramp")-Fraction)<.01f,"Console manifest or hatch state did not match the live vehicle");
        return instruments;
    }
    void Press(int key)
    {
        Require(!host&&Driver&&!VcsVehicle.Pending,"Expected remote driver");
        // The paired client is headless. Use the real console actions
        // in one frame, before the next OS-focus check closes the console.
        Call("ToggleConsole",true);
        try
        {
            ReadSystems();
            Require((bool)Call("Available",key),"Crew key unavailable, action "+key);
            Call("PressSwitch",key);
            presses++;
        }
        finally{Call("ToggleConsole",false);}
    }
    bool Refused(object station,byte action,uint id,string expected)
    {
        object[] args={station,action,id,false};
        reply=command.Invoke(null,args)?.ToString()??"";
        Logger.LogInfo($"Denied probe action={action} recipient={id} role={Get<VehicleSeat>(station,"Role")} speed={speed:F2} fraction={Fraction:F2} accepted={args[3]} reply={reply}");
        Require(!(bool)args[3]&&reply==expected,"Expected "+expected+", received "+reply);
        return true;
    }
    bool DeniedWhenEmpty()
    {
        Require(live&&owner&&!VcsVehicle.Pending&&!VcsVehicle.Active&&!Driver&&Station()==null,"Wrong-owner test needs an empty station");
        bool protectedHull=!VcsVehicle.Eligible(bus)&&!SquadOwnership.CanCommand(team,local)&&SquadOwnership.CanCommand(team,buyer);
        VcsVehicle.Take(bus,VehicleSeat.Driver);
        return protectedHull&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!Driver&&Station()==null;
    }
    void StartReturn()
    {
        Require(!returning&&Complete&&token!=0&&ground&&Closed,"Pickup requires the completed, released first leg");
        oldToken=token;token=0;returning=true;clean=false;
        if(!host)VcsVehicle.Take(bus,VehicleSeat.Driver);
    }
    static void PressAvailable(int key)
    {
        Require((bool)Call("Available",key),"Expected live systems key "+key);
        Call("PressSwitch",key);
    }
    void RequestPickup()
    {
        Require(returning&&returnDriver&&Driver&&ground&&Closed&&Stopped&&InRange&&!VcsVehicle.Pending&&!confirmed,
            $"Pickup needs a settled fresh driver and original team in range, distance={Range:F1} m speed={speed:F2}");
        callRange=Range;
        Call("ToggleConsole",true);
        try
        {
            var instruments=ReadSystems(vacant:true);
            PressAvailable(11); // HULL > PICKUP on the vacant carrier
            SamplePanel(instruments);
            var pages=Get<string[]>(instruments,"Pages");
            Require(Field<int>(V,"systemsTab")==2&&pages[Field<int>(V,"missionIndex")]=="PICKUP",
                "The empty-bay key did not select PICKUP");
            var list=Get<List<Squad>>(instruments,"PickupList");
            Require(list.Contains(team),$"Original squad {teamId} missing from pickup list, range={Range:F1}/{GroundTransport.BoardingRange:F0} m, options={list.Count}");
            for(int i=0;i<list.Count&&Get<uint>(instruments,"PickupId")!=teamId;i++)PressAvailable(6);
            Require(Get<uint>(instruments,"PickupId")==teamId&&list[Field<int>(V,"rosterPage")]==team,
                "Pickup selection could not reach the dismounted squad");
            var station=Field<object>(V,"mine");
            Require(Get<uint>(station,"Waiting")==0&&Get<float>(instruments,"ConfirmUntil")<=Time.unscaledTime,
                "Stale pickup confirmation or command");
            previewing=true;
            try{PressAvailable(8);}finally{previewing=false;}
            Require(preview&&Get<float>(instruments,"ConfirmUntil")>Time.unscaledTime&&
                Get<uint>(station,"Waiting")==0&&acks==6&&Get<uint>(instruments,"PickupId")==teamId,
                "First BOARD key should arm the selected team without sending a command");
            PressAvailable(8);
            confirmed=Get<float>(instruments,"ConfirmUntil")<=Time.unscaledTime&&Get<uint>(station,"Waiting")!=0&&
                Get<uint>(instruments,"PickupId")==teamId;
            Require(confirmed,"Second key failed to submit the confirmed pickup");
        }
        finally{Call("ToggleConsole",false);}
    }
    void ReleaseReturn()
    {
        Require(returnDriver&&Driver&&resealed&&Closed&&carried&&boardAck&&FixtureSafe,"Cannot leave before a complete return");
        Call("ToggleConsole",true);
        try
        {
            ReadSystems();
            Require(!(bool)Call("Available",8),"Deploy must be disabled after resealing");
            manifestRead=true;
        }
        finally{Call("ToggleConsole",false);}
        VcsVehicle.Release();
    }

    void LateUpdate()
    {
        if(!self||errors>0||finished||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    void Observe()
    {
        if(!ready)
        {
            if(!Catalog.Ready||!GameManager.GetLocalPlayer<Player>(out local)||!Stationary(local)||local.AircraftSpawnPending)return;
            host=NetworkManagerNuclearOption.i.Server.Active;
            if(parkedAt==0){parkedAt=Time.unscaledTime;return;}
            if(Time.unscaledTime-parkedAt<2f)return;
            friendly=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&!b.Disabled&&b.Airbase&&!b.Airbase.disabled&&
                !b.Airbase.AttachedAirbase&&b.CaptureRange>=60f&&b.Airbase.CurrentHQ==local.HQ)
                .OrderBy(b=>(b.Center.ToLocalPosition()-local.Aircraft.transform.position).sqrMagnitude).FirstOrDefault();
            if(friendly==null)return;
            Require(command!=null,"Missing CrewCommand on this candidate");
            ready=true;
        }
        parked=Stationary(local);
        if(step.Value!=seen)
        {
            seen=step.Value;stageAt=Time.time;
            Logger.LogInfo($"Fixture step={seen} hull={vehicleId} squad={teamId} mode={team?.Mode} hatch={Fraction:F2} speed={speed:F2}");
            // End the ownership assertions explicitly, after both peers pass.
            // A real disconnect must relinquish the departing buyer's ownership.
            if(seen==90)
            {
                Require(PickupComplete,"Pickup changed before final checks");
                finished=true;return;
            }
            if(host)switch(seen)
            {
                case 1:deniedBefore=DeniedWhenEmpty();break;
                case 2:deniedAfter=DeniedWhenEmpty();break;
                case 3:StartReturn();break;
                case 4:
                    Require(returnReleased&&carried&&Closed,"Crew still aboard or returned team missing");
                    returnDenied=DeniedWhenEmpty();break;
                default:throw new InvalidOperationException("Unknown host action");
            }
            else switch(seen)
            {
                case 1:Order();break;
                case 2:VcsVehicle.Take(bus,VehicleSeat.Gunner);break;
                case 3:VcsVehicle.Take(bus,VehicleSeat.Driver);break;
                case 4:case 5:case 7:case 8:break; // Driver axes via Sample
                case 6:case 9:case 10:Press(6);break;
                case 11:Press(8);break;
                case 12:VcsVehicle.Release();break;
                case 13:case 14:Press(11);break;
                case 15:StartReturn();break;
                case 16:RequestPickup();break;
                case 17:ReleaseReturn();break;
                default:throw new InvalidOperationException("Unknown client action");
            }
        }
        if(!live&&!Resolve())return;
        Require(bus&&team&&hatch&&bus.rb&&!bus.disabled&&!team.Vehicle.disabled,"Assigned unit or ramp lost");
        same&=original==bus.Networkowner&&teamId==team.Vehicle.persistentID.Id&&vehicleId==bus.persistentID.Id&&
            team.Members.SequenceEqual(originalMembers)&&team.AliveCount==6&&team.CommandOwner==buyer.SteamID&&
            SquadOwnership.CanCommand(team,buyer)&&team.Vehicle.HQ.Value==buyer.HQ&&bus.HQ.Value==buyer.HQ;
        owner=!host||Field<Dictionary<GroundVehicle,Player>>(V,"owners").TryGetValue(bus,out var who)&&who==buyer;
        same&=owner;
        unoccupied&=!VcsLink.Local&&!VcsLink.Pending&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
            Enumerable.Range(0,6).All(i=>!VcsLink.Active(team,i));
        speed=bus.rb.linearVelocity.magnitude;
        if(speed>=.35f)stoppedAt=0;else if(stoppedAt==0)stoppedAt=Time.time;
        carried=team.Mode==SquadMode.Carried&&team.CarrierId==vehicleId&&GroundTransport.Passenger(bus)==team;
        ground=team.Mode==SquadMode.Ground&&team.CarrierId==0&&GroundTransport.Passenger(bus)==null&&
            team.Members.All(m=>m.Part&&m.Part.hitPoints>0&&!m.Model.Dead&&m.Hitbox.enabled);
        if(team.Mode==SquadMode.Deploying&&team.CarrierId==vehicleId)
        {
            walking=true;
            if(host&&team.Deployment!=null&&team.Deployment.GroundCarrier)
                peakOutside=Math.Max(peakOutside,Enumerable.Range(0,6).Count(i=>team.Deployment.Outside(i)));
        }
        if(returning){WatchReturn();return;}
        if(Driver)
        {
            observedDriver=true;
            if(!host)
            {
                var station=Field<object>(V,"mine");
                if(token==0)token=Get<uint>(station,"Token");
                Require(token!=0&&token==Get<uint>(station,"Token"),"Original driver token changed");
                if(Get<bool>(station,"Transferring"))transferSeen=true;
            }
        }
        if(!host&&Own&&VcsVehicle.Seat==VehicleSeat.Gunner&&!gunnerKeys)
        {
            Call("ToggleConsole",true);
            try
            {
                ReadSystems();
                gunnerKeys=!(bool)Call("Available",6)&&!(bool)Call("Available",8)&&!(bool)Call("Available",11);
                Require(gunnerKeys,"Gunner received driver-only systems keys");
            }
            finally{Call("ToggleConsole",false);}
        }
        if(host)WatchHost();
        else clean=seen==12&&observedDriver&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen;
    }
    bool Resolve()
    {
        if(!host&&teamId==0)
        {
            var ids=Field<List<uint>>(D,"group");
            status=Field<string>(D,"status")??"";
            if(ids.Count!=1||seen<1)return false;
            teamId=ids[0];buyer=local;
            valid=price>0&&Field<int>(D,"points")==12-price&&Field<uint>(D,"enterId")==0;
        }
        if(!valid||!buyer||teamId==0||!new PersistentID{Id=teamId}.TryGetUnit(out var unit)||!unit)return false;
        team=unit.GetComponent<Squad>();
        if(!team||!team.Initialized||team.Mode!=SquadMode.Carried||team.CarrierId==0||team.AliveCount!=6||
            team.Spec.Key!="RIFLE_SQUAD"||team.CommandOwner!=buyer.SteamID||!SquadOwnership.CanCommand(team,buyer))return false;
        vehicleId=team.CarrierId;bus=GroundTransport.Carrier(vehicleId);
        if(!bus||!bus.rb||bus.definition.jsonKey!="AFV8_APC"||GroundTransport.Passenger(bus)!=team||
            GroundTransport.Capacity(bus.definition)<6||!bus.TryGetComponent(out hatch))return false;
        original=bus.Networkowner;originalMembers=team.Members.ToArray();
        if(host)
        {
            transfer=Transfers[vehicleId];
            if(transfer==null||Get<Squad>(transfer,"Squad")!=team)return false;
            wasAutonomous=Get<bool>(transfer,"PreviousAutonomy");wasEditorHold=Get<bool>(transfer,"PreviousEditorHold");
        }
        Logger.LogInfo($"AFV8_APC id={vehicleId} team={teamId} seats={GroundTransport.Capacity(bus.definition)} owner={(buyer.SteamID==0?"unassigned":host&&buyer.SteamID==local.SteamID?"shared":"assigned")}");
        live=true;
        return true;
    }
    object Station()=>Field<IList>(V,"active").Cast<object>().SingleOrDefault(l=>Get<Unit>(l,"Unit")==bus);
    void WatchReturn()
    {
        Require(FixtureSafe,$"Return changed: same={same} ai={unoccupied} authorized={authorized} parked={parked} owner={owner} driver={Driver} range={Range:F1} m");
        if(ground&&pickupOrders==0&&!confirmed)furthest=Mathf.Max(furthest,Range);
        object station=host?Station():Field<object>(V,"mine");
        if(station!=null)
        {
            Require(Get<Unit>(station,"Unit")==bus&&Get<VehicleSeat>(station,"Role")==VehicleSeat.Driver&&
                Get<Player>(station,"Player")==buyer&&Get<uint>(station,"Assignment")==0,
                "Pickup was not a direct seat on the purchased APC");
            if(host)
            {
                var peer=Get<INetworkPlayer>(station,"Peer");
                Require(peer!=null&&SquadNet.ResolvePlayer(peer)==buyer&&team.Server&&bus.IsServer&&
                    !SquadOwnership.CanCommand(team,local),"Pickup did not retain the remote owner's authority");
            }
            if(token==0)token=Get<uint>(station,"Token");
            Require(token!=0&&token!=oldToken&&token==Get<uint>(station,"Token"),"Stale or changed pickup lease");
            var input=(VehicleIntent)sample.GetValue(station);
            bool driving=Driver&&Get<bool>(station,"Helm")&&!Get<bool>(station,"Weapons")&&
                Time.unscaledTime-Get<float>(station,"Last")<VehicleRules.Grace;
            if(driving)freshDriver=true;
            if(driving&&Stopped&&input.Brake&&input.Throttle==0&&Closed&&ground&&Range<=StandOff+2&&InRange)
            {
                if(!returnDriver)Logger.LogInfo($"Return stopped at {Range:F1} m, furthest={furthest:F1} m, limit={GroundTransport.BoardingRange:F0} m");
                returnDriver=true;
                if(host&&!wrongPickupDenied&&Closed&&ground&&pickupOrders==0)
                {
                    callRange=Range;
                    wrongPickupDenied=Refused(station,12,vehicleId,"Squad unavailable or outside pickup range");
                }
            }
        }
        else if(freshDriver)
        {
            Require(returnDriver&&resealed&&carried&&Closed&&(host||seen==17&&manifestRead),"Driver vanished during pickup");
            returnReleased=!Driver&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen;
        }
        if(!returnDriver)return;
        if(host)
        {
            Require(pickupOrders<=1,"Pickup submitted more than once");
            if(pickupOrders==0)return;
            object current=Transfers[vehicleId];
            Require(current!=null&&!ReferenceEquals(current,transfer)&&Get<GroundVehicle>(current,"Vehicle")==bus&&
                Get<Squad>(current,"Squad")==team,"Host did not retain the new native boarding assignment");
            if(pickupTransfer==null)pickupTransfer=current;
            Require(ReferenceEquals(pickupTransfer,current),"Native boarding assignment unexpectedly replaced");
            boardBusy|=Get<bool>(current,"Boarding")&&Field<IDictionary>(V,"gates").Contains(bus);
        }
        else if(station!=null)boardBusy|=Get<bool>(station,"Transferring");
        if(team.Mode==SquadMode.Boarding&&team.CarrierId==vehicleId&&GroundTransport.Passenger(bus)==team&&
            team.Boarding!=null&&team.Boarding.GroundCarrier)
        {
            boarding=true;
            rampSeen|=Open;
            // The core advances each live soldier to phase 4 before completing
            // the embark. Replicas may skip the last intermediate snapshot.
            if(host)inside=Math.Max(inside,team.Boarding.Phases.Count(x=>x==4));
        }
        if(boarding&&carried&&boardBusy&&rampSeen&&Closed&&team.AliveCount==6&&
            (host?inside==6&&!Get<bool>(pickupTransfer,"Boarding")&&!Get<bool>(pickupTransfer,"Holding")&&
                !team.GroundPickupCarrier:boardAck&&station!=null&&!Get<bool>(station,"Transferring")))
            resealed=true;
    }
    void WatchHost()
    {
        var station=Station();
        if(ground&&walking&&unloaded==1&&!Transfers.Contains(vehicleId))
        {
            consumed=true;
            policy=team.AutonomousObjectives==wasAutonomous&&team.EditorHold==wasEditorHold;
            disembarked=ground&&Closed&&policy&&peakOutside==6;
        }
        if(station==null)
        {
            clean=disembarked&&observedDriver&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!Driver;
            return;
        }
        var peer=Get<INetworkPlayer>(station,"Peer");
        Require(peer!=null&&SquadNet.ResolvePlayer(peer)==buyer&&Get<Player>(station,"Player")==buyer&&
            Get<uint>(station,"Assignment")==0,"Unexpected crew authority or soldier lease");
        var role=Get<VehicleSeat>(station,"Role");
        var input=(VehicleIntent)sample.GetValue(station);
        if(role==VehicleSeat.Gunner)
        {
            if(!gunnerDenied&&Get<bool>(station,"Weapons")&&!Get<bool>(station,"Helm")&&!Driver&&carried&&Closed&&Stopped)
                gunnerDenied=Refused(station,1,teamId,"Driver authority required");
            return;
        }
        if(role!=VehicleSeat.Driver||!Driver||!Get<bool>(station,"Helm")||Get<bool>(station,"Weapons"))return;
        if(token==0)token=Get<uint>(station,"Token");
        Require(token!=0&&token==Get<uint>(station,"Token"),"Unexpected replacement of remote driver");
        if(Time.unscaledTime-Get<float>(station,"Last")>=VehicleRules.Grace)return;
        if(!closedDenied&&gunnerDenied&&Closed&&carried&&Stopped&&input.Brake)
            closedDenied=Refused(station,3,teamId,"Fully open the ramp first");
        if(closedDenied&&!movingDenied&&Closed&&carried&&speed>1.3f&&input.Throttle>.8f&&!input.Brake)
        {
            attemptSpeed=speed;
            movingDenied=Refused(station,1,teamId,"Stop the vehicle first");
        }
        if(movingDenied&&!otherDenied&&Closed&&carried&&Stopped&&input.Brake)
        {
            Require(teamId!=vehicleId,"Missing distinct IDs");
            otherDenied=Refused(station,1,vehicleId,"Check squad and command authority");
        }
        braked=otherDenied&&carried&&Stopped&&input.Brake&&input.Throttle==0;
        if(opens==1&&closes==0&&carried&&!earlyDenied&&Fraction>.08f&&Fraction<.90f&&Stopped)
            earlyDenied=Refused(station,3,teamId,"Fully open the ramp first");
        if(team.Mode==SquadMode.Deploying&&walking&&!busyDenied&&Get<bool>(transfer,"Unloading"))
            busyDenied=Refused(station,2,teamId,"Transfer in progress");
        if(opens==1&&closes==0&&Open&&carried)
        {
            if(!started){rampPosition=bus.transform.position.ToGlobalPosition();started=true;}
            maximumSpeed=Mathf.Max(maximumSpeed,speed);
            maximumDrift=Mathf.Max(maximumDrift,VcsFerry.Range(bus,rampPosition));
            if(input.Throttle>.8f&&!input.Brake&&Time.unscaledTime-Get<float>(station,"Last")<VehicleRules.Grace)
                heldTime+=Mathf.Min(.08f,Time.deltaTime);
            held=heldTime>=1.15f&&maximumSpeed<=.6f&&maximumDrift<.65f;
        }
        if(disembarked&&!emptyDenied&&Stopped&&input.Brake)
            emptyDenied=Refused(station,3,teamId,"Check squad and command authority");
    }

    bool FixtureSafe=>same&&unoccupied&&authorized&&errors==0&&parked&&owner;
    bool Complete=>FixtureSafe&&ground&&walking&&Closed&&clean&&
        (host?deniedBefore&&deniedAfter&&gunnerDenied&&closedDenied&&movingDenied&&otherDenied&&emptyDenied&&
            held&&policy&&consumed&&earlyDenied&&busyDenied&&opens==2&&closes==1&&unloads==1&&unloaded==1&&manual==1&&auto==1&&invalid==7&&
            !Field<IDictionary>(V,"gates").Contains(bus):presses==6&&acks==6&&invalid==0&&transferSeen&&gunnerKeys);
    bool PickupComplete=>returning&&freshDriver&&returnDriver&&callRange>=0&&callRange<=GroundTransport.BoardingRange&&
        returnReleased&&FixtureSafe&&Closed&&carried&&
        boardBusy&&boarding&&rampSeen&&resealed&&!Driver&&token!=oldToken&&
        (host?wrongPickupDenied&&returnDenied&&pickupOrders==1&&inside==6&&invalid==8&&
            ReferenceEquals(Transfers[vehicleId],pickupTransfer):preview&&confirmed&&boardAck&&acks==7&&invalid==0&&manifestRead);
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"finished",finished},{"ready",ready},{"host",host},{"step",seen},{"valid",valid},{"live",live},{"teamId",teamId},{"vehicleId",vehicleId},
        {"carried",carried},{"mode",team?team.Mode.ToString():""},{"manual",carried&&!team.GroundAutoDismount},
        {"auto",carried&&team.GroundAutoDismount},{"walking",walking},{"outside",peakOutside},{"ground",ground},
        {"driver",Driver},{"seat",VcsVehicle.Seat.ToString()},{"hatch",Fraction},{"closed",Closed},{"open",Open},
        {"deniedBefore",deniedBefore},{"deniedAfter",deniedAfter},{"gunnerDenied",gunnerDenied},{"closedDenied",closedDenied},
        {"movingDenied",movingDenied},{"otherDenied",otherDenied},{"emptyDenied",emptyDenied},{"speed",speed},
        {"attemptSpeed",attemptSpeed},{"braked",braked},{"held",held},{"pedalTime",heldTime},{"maxSpeed",maximumSpeed},
        {"drift",maximumDrift},{"owner",owner},{"unchanged",same},{"ai",unoccupied},{"parked",parked},
        {"opens",opens},{"closes",closes},{"unloads",unloads},{"unloaded",unloaded},{"policy",policy},{"consumed",consumed},
        {"gunnerKeys",gunnerKeys},{"earlyDenied",earlyDenied},{"busyDenied",busyDenied},{"transferSeen",transferSeen},
        {"disembarked",disembarked},{"presses",presses},{"acks",acks},{"invalid",invalid},{"authorized",authorized},
        {"safe",FixtureSafe},{"clean",clean},{"pass",Complete},{"reply",reply},{"notice",Vcs.Notice??""},
        {"returning",returning},{"returnDriver",returnDriver},{"wrongPickupDenied",wrongPickupDenied},
        {"freshDriver",freshDriver},{"approach",approach},{"reverse",reverse},{"distance",Range},
        {"furthest",furthest},{"callRange",callRange},{"inRange",InRange},
        {"preview",preview},{"confirmed",confirmed},{"boardAck",boardAck},{"pickupOrders",pickupOrders},
        {"boardBusy",boardBusy},{"boarding",boarding},{"rampSeen",rampSeen},{"inside",inside},{"resealed",resealed},
        {"manifestRead",manifestRead},{"returnReleased",returnReleased},{"returnDenied",returnDenied},{"pickupPass",PickupComplete},
        {"status",status},{"errors",errors},{"reason",reason}
    };
}

