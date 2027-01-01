using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using Loadout=NuclearOption.SavedMission.Loadout;
using NuclearOption.Networking;
using NuclearOption.Jobs;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.transport","VCS transport and shared crew QA","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed partial class VcsPeerTest:BaseUnityPlugin
{
    // Keep the actual saved loadout and stock spawner. Only trim optional
    // weapon lists from the framework's oversized hardpoint-count reply.
    static int sets;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Transport action");var h=new Harmony("leo.vcs.transport");
        probe=this;
#if PERSISTENT_PING
        HookPingPins(h);
#endif
        h.Patch(AccessTools.Method(typeof(GroundVehicle),"ApplyJobFields"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(SampleWheels)));
        h.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        h.Patch(AccessTools.Method(typeof(VcsOrders),nameof(VcsOrders.Receipt)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(BoardingReceipt)));
        h.Patch(AccessTools.Method(typeof(VcsManifest),nameof(VcsManifest.Tick)),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(WaitForReplica)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        h.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        h.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(WalkInputs)));
        h.Patch(AccessTools.Method(typeof(VcsTransport),"Commands"),transpiler:input);
    }
    static VcsPeerTest probe;
    // Window and LandingRace delay only the final client-side selection.
    // The host, both network streams and native cargo remain live throughout.
    bool delayGuest,pilotHeld,guestWaiting,pilotFree,guestKept,unloadingBeforeClaim;
    Player committedGuest;
    static bool WaitForReplica()=>!probe||!probe.delayGuest;
    void CheckInvitation()
    {
        if(!shared||!team||!controlled)return;
        if(!captain)
        {
            guestWaiting=delayGuest&&VcsManifest.Pending&&NoCard&&active==0&&
                (uint)AccessTools.Field(typeof(VcsManifest),"waiting").GetValue(null)==id&&
                (uint)AccessTools.Field(typeof(VcsManifest),"net").GetValue(null)==team.Vehicle.NetId;
            return;
        }
        if(!host||action<45)return;
        if(active==1&&VcsLink.Controller(team)!=pilot)committedGuest=VcsLink.Controller(team);
        bool cabin=unchanged&&registered&&active==0&&team.Mode==SquadMode.Carried&&
            passengers==1&&remaining==0&&Transport.SeatsUsed(helo)==6;
        bool reserved=VcsLink.PassengerReserved(team);
        bool pilotOwns=cabin&&SquadOwnership.CanCommand(team,pilot)&&VcsDeployment.PassengerOwner(team,pilot);
        pilotHeld=pilotOwns&&reserved;
        pilotFree=pilotOwns&&!reserved;
        guestKept=cabin&&!reserved&&committedGuest&&SquadOwnership.CanCommand(team,committedGuest)&&
            VcsDeployment.PassengerOwner(team,committedGuest)&&!SquadOwnership.CanCommand(team,pilot);
    }
    bool tracking;
    int consistent;
    float previousAt,zeroBodySpeed;
    GlobalPosition previous;
    string telemetry="";
    void CheckTelemetry()
    {
        if(tracking||host||!owns||action!=12||!(carrier is GroundVehicle vehicle)||
           vehicle.IsServer||Phase!="Inbound"||Time.time-previousAt<.23f)return;
        // The minimized peer has no OnGUI. Resolve the real ticket exactly
        // as the display does, then validate the live track against motion.
        var c=Card;
        var unit=(Unit)AccessTools.Method(typeof(VcsTransport),"Carrier").Invoke(null,new object[]{c});
        if(unit!=vehicle||Data<uint>(c,"UnitId")!=unit.persistentID.Id||Data<uint>(c,"Net")!=unit.NetId)
            throw new InvalidOperationException("carrier identity did not match the ticket");
        var t=AccessTools.Method(typeof(VcsTransport),"Sample").Invoke(null,new object[]{c,unit,VcsLink.Feet});
        var now=Time.time;
        var here=unit.transform.position.ToGlobalPosition();
        var dest=Data<GlobalPosition>(c,"Point").ToLocalPosition();
        var dt=now-previousAt;
        if(previousAt>0&&dt<1.5f)
        {
            // Exercise the no-body-velocity fallback on this same pair of
            // replicated transforms, without touching any live rigidbody.
            var velocity=VcsTransport.TrackVelocity(true,Vector3.zero,here,previous,dt);
            var expected=ParaFlight.Horizontal(here.ToLocalPosition()-previous.ToLocalPosition())/dt;
            var speed=ParaFlight.Horizontal(velocity).magnitude;
            float closing=((dest-previous.ToLocalPosition()).magnitude-(dest-here.ToLocalPosition()).magnitude)/dt;
            string bearing=Data<string>(t,"Vehicle"),motion=Data<string>(t,"Motion"),rate=Data<string>(t,"Rate");
            string toPickup=Data<string>(t,"Journey"),eta=Data<string>(t,"Arrival");
            bool good=Data<bool>(t,"Valid")&&Data<bool>(t,"HasEta")&&
                (Data<GlobalPosition>(t,"Position")-here).sqrMagnitude<25f&&speed>1f&&closing>.8f&&
                (ParaFlight.Horizontal(velocity)-expected).sqrMagnitude<.01f&&
                Mathf.Abs(Data<float>(t,"Speed")-speed)<Mathf.Max(3.5f,.45f*speed)&&
                motion=="APPROACHING"&&rate!="0 km/h"&&bearing!="--"&&toPickup!="--"&&eta.StartsWith("~");
            telemetry=$"{bearing} / {motion} / {rate} / pickup {toPickup} / ETA {eta} / kinematic={unit.rb&&unit.rb.isKinematic}";
            zeroBodySpeed=speed;
            consistent=good?consistent+1:0;
            tracking=consistent>=2;
        }
        previous=here;previousAt=now;
    }
    string runningGear="",normalGear="",highGear="";
    GroundVehicle normal,high;
    float sampleAt,normalAt,highAt;
    GroundVehicle Comparison(float y,float z)
    {
        if(!host||!(carrier is GroundVehicle source)||!(source.definition is VehicleDefinition hull))throw new InvalidOperationException("ground dispatch required");
        var spawned=Spawner.i.SpawnVehicle(hull.unitPrefab,new GlobalPosition(28030f,y,z),
            Quaternion.Euler(0,90,0),Vector3.zero,player.HQ,"Test "+y,1f,true,null);
        if(!spawned)throw new InvalidOperationException("no comparison vehicle");
        if(GroundTransportEditor.spawnTypes.ContainsKey(spawned))GroundTransportEditor.spawnTypes[spawned]=GroundTransportEditor.Empty;
        return spawned;
    }
    static void SampleWheels(GroundVehicle __instance,ref PtrAllocation<GroundVehicleFields> ___JobFields)
    {
        if(!probe||!__instance.rb||!___JobFields.IsCreated)return;
        bool first=probe.carrier==__instance,second=probe.normal==__instance;
        if(!first&&!second&&probe.high!=__instance)return;
        ref float due=ref (first?ref probe.sampleAt:ref (second?ref probe.normalAt:ref probe.highAt));
        if(Time.unscaledTime<due)return;
        due=Time.unscaledTime+.55f;
        ref var f=ref ___JobFields.Ref();
        var e=__instance.transform.eulerAngles;
        var pos=__instance.transform.position.ToGlobalPosition();
        string sample=$" x={pos.x:F2} y={pos.y:F2} z={pos.z:F2} vel={f.speed:F2} throttle={f.inputs.throttle:F2} steer={f.inputs.steering:F2} brake={f.inputs.brake:F1}"+
            $" target={f.steeringInfoNullable.HasValue} output={f.engineOutput:F2} acceleration={f.acceleration:F2}"+
            $" limit={f.speedLimit:F1} overturn={e.x:F1}/{e.z:F1} agl={f.radarAlt:F2} travel={f.suspensionTravel:F2}"+
            $" ground={f.sampleGroundResult.didHit} rb={f.sampleGroundResult.hasHitRB} constraints={__instance.rb.constraints}";
        if(first)probe.runningGear=sample;else if(second)probe.normalGear=sample;else probe.highGear=sample;
    }
    bool Moving()
    {
        if(!carrier||!team||!carrier.rb||Phase!="Inbound"||team.Mode!=SquadMode.Ground)return false;
        Vector3 delta=team.transform.position-carrier.transform.position;
        return Vector3.Dot(delta.normalized,carrier.rb.linearVelocity)>1.5f&&travel>4f;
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
    BepInEx.Configuration.ConfigEntry<int> step;
    Player player,pilot;
    Aircraft helo;
    Unit carrier;
    MountedUnit mount;
    Squad team;
    bool ready,host,shared,captain,unchanged=true,registered,onboard,journeySeen,deployed,ground,released;
    bool groundCrew,claimedCrew,keptCrew=true,differentOwner,earlierHold,attemptedOrder;
    bool refusedBoard,doorOpen,doorClosed,ordersDenied;
    bool publicTeam,armedEntry,walkIn,authorized,riderReleased,releaseDenied;
    // Two actual infantry operators on one parked AI. No passenger modes,
    // cargo station states, pilots, trip records or network IDs are fabricated.
    const string MixedMission="VCS QA / Two infantry controllers and one parked AI pickup.";
    bool mixed,parkedPair,foreignEntryDenied,foreignExitDenied,foreignRouteDenied,secondGround,heldOther,bothAtBase;
    uint otherId;
    Squad coTeam;
    static Squad FindTeam(GlobalPosition mark)=>Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&
        (x.transform.position.ToGlobalPosition()-mark).sqrMagnitude<100f&&x.Spec.Key=="RIFLE_SQUAD"&&
        x.Mode==SquadMode.Ground&&VcsRules.Leader(x)>=0);
    // Joining a second player can take much longer than an Ibis stays
    // unassigned. Use the same native air start once both leases are live.
    // The pilot is never frozen, reassigned or made eligible by the probe.
    Aircraft relief;
    float reliefAt;
    bool reliefReady;
    string reliefState="";
    void SpawnRelief()
    {
        if(relief)throw new InvalidOperationException("pickup flight already created");
        var type=Encyclopedia.i.aircraft.First(d=>d&&Transport.IsIbis(d));
        var sets=type.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
        var load=new Loadout(Enumerable.Repeat(Loadout.Mount.Empty,sets.Length).ToList());
        relief=Spawner.i.SpawnAircraft(null,type.unitPrefab,load,.75f,default(LiveryKey),
            new GlobalPosition(27899,275,-20950),Quaternion.identity,Vector3.forward*38f,null,
            player.HQ,"Ibis Two",1f,.5f);
        if(!relief||!relief.rb)throw new InvalidOperationException("AI pickup spawn failed");
        relief.HQ.Value=player.HQ;
        reliefAt=Time.time+.55f;
    }
    void InspectRelief()
    {
        if(!host||action!=110&&action!=116||Time.time<reliefAt)return;
        reliefAt=Time.time+.4f;
        if(action==116&&!relief)
        {
            // Air has a single authored AI. Observe the actual aircraft and
            // real catalogue predicate without changing its pilot or loadout.
            relief=FindObjectsOfType<Aircraft>().SingleOrDefault(x=>x&&x.definition&&Transport.IsIbis(x.definition)&&
                x!=player.Aircraft&&x.HQ.Value==player.HQ&&!x.Player);
            reliefState="Waiting for the mission's AI Ibis";
            reliefReady=false;
        }
        if(!relief)return;
        var a=relief;
        bool listed=player.HQ.factionUnits.Contains(a.persistentID);
        bool registeredUnit=a.persistentID.TryGetUnit(out var unit)&&unit==a;
        var aviator=a.pilots?.FirstOrDefault(v=>v);
        bool trip=VcsAirPolicy.Trip(a,out _,out _,out _);
        object[] args={a,team,player,null,0};
        bool available=(bool)AccessTools.Method(typeof(VcsTransport),"Available").Invoke(null,args);
        reliefReady=available&&listed&&registeredUnit&&args[3]==null&&(int)args[4]>=12;
        reliefState=$"AI #{a.persistentID.Id} listed={listed} registry={registeredUnit} net={a.NetId} sim={a.LocalSim}"+
            $" pilot={aviator?.currentState?.GetType().Name} owner={a.Player!=null} fuel={a.GetFuelLevel():0.00}"+
            $" cargo={a.weaponStations?.Any(w=>w!=null&&w.Cargo&&w.Ammo>0)} loaded={Transport.SeatsUsed(a)}"+
            $" trip={trip} pending={VcsAirPolicy.Pending(a)!=null} assigned={VcsTransport.Assigned(a)}"+
            $" offered={available} seats={args[4]}";
    }
    void MixedCheck()
    {
        if(!mixed)return;
        InspectRelief();
        if(host&&carrier&&carrier!=relief)throw new InvalidOperationException("wrong pickup aircraft");
        if(!coTeam||!coTeam.Vehicle||coTeam.Vehicle.persistentID.Id!=otherId||coTeam.AliveCount!=6)
        {unchanged=false;return;}
        if(!carrier&&!host&&coTeam.Mode==SquadMode.Carried&&
            new PersistentID{Id=coTeam.CarrierId}.TryGetUnit(out var associated))carrier=associated;
        if(!(carrier is Aircraft a)||!a||a.disabled)return;
        bool two=team.Mode==SquadMode.Carried&&coTeam.Mode==SquadMode.Carried&&
            team.CarrierId==a.persistentID.Id&&coTeam.CarrierId==team.CarrierId&&
            Transport.SeatsUsed(a)==12&&Transport.Carried(a).Length==2;
        bool idle=!a.Player&&Transport.GroundSafe(a)&&(!host||VcsTransport.IdleCabin(a));
        parkedPair=two&&idle&&unchanged;
        if(!host)return;
        heldOther=parkedPair&&VcsLink.Assignment(team)==0&&VcsLink.Assignment(coTeam)!=0&&
            !VcsAirPolicy.Trip(a,out _,out _,out _)&&VcsAirPolicy.Pending(a)==null;
        secondGround=idle&&unchanged&&coTeam.Mode==SquadMode.Ground&&coTeam.CarrierId==0&&
            team.Mode==SquadMode.Carried&&team.CarrierId==a.persistentID.Id&&VcsLink.Controls(player,team)&&
            VcsLink.Assignment(coTeam)!=0&&Transport.SeatsUsed(a)==6&&Transport.Carried(a).Length==1&&
            !VcsTransport.ParkedDoor(a)&&!VcsJourney.Direct;
        if(peak!=2||active!=0||VcsLink.Assignment(coTeam)!=0)return;
        if(two&&VcsAirPolicy.Trip(a,out var plan,out _,out _)&&AtField(plan.Site.ToLocalPosition()))homeOrder=true;
        bothAtBase=homeOrder&&unchanged&&team.Mode==SquadMode.Ground&&coTeam.Mode==SquadMode.Ground&&
            team.CarrierId==0&&coTeam.CarrierId==0&&Transport.SeatsUsed(a)==0&&
            AtField(team.transform.position)&&AtField(coTeam.transform.position);
    }
    void CabinTest(int n)
    {
        if(!mixed)throw new InvalidOperationException("mixed cabin mission required");
        switch(n)
        {
            case 110:
                var guest=VcsLink.Controller(coTeam);
                if(!host||!guest||guest==player||!VcsLink.Controls(player,team))
                    throw new InvalidOperationException("both players must be infantry");
                // Leave the first team public. F9 will allow a compatible
                // boarding. Taking it again creates independent live users.
                VcsDeployment.AssignPassenger(coTeam,guest);
                differentOwner=SquadOwnership.CanCommand(coTeam,guest)&&!SquadOwnership.CanCommand(coTeam,player)&&
                    SquadOwnership.CanCommand(team,guest)&&SquadOwnership.CanCommand(team,player);
                if(differentOwner)SpawnRelief();
                break;
            case 111: case 112: case 114:
                if(host||!owns||!(carrier is Aircraft flight)||flight.Player||!Transport.GroundSafe(flight))
                    throw new InvalidOperationException("expected client squad beside a parked AI");
                if(n==114)VcsJourney.Order(Goal);
                else VcsOrders.Use(team);
                entryRequest=(uint)AccessTools.Field(typeof(VcsOrders),"pending").GetValue(null);
                if(entryRequest==0||n!=114&&VcsOrders.Nearby!=carrier)
                    throw new InvalidOperationException("no corresponding AI boarding or route packet");
                break;
            case 113:
                if(!host||owns||!parkedPair)throw new InvalidOperationException("two seated squads required");
                VcsDeployment.AssignPassenger(team,player);
                VcsLink.Take(team,VcsRules.Leader(team));
                break;
            case 115:
                if(!host||!parkedPair||!(carrier is Aircraft a)||!VcsTransport.ParkedDoor(a))
                    throw new InvalidOperationException("parked exit required");
                VcsAirMission.ConfirmExit(player,team,a,out bool confirm);
                VcsAirMission.CancelExit(player,team,a,out bool cancel);
                VcsAirMission.Assign(player,team,a,Goal,out bool assign);
                foreignExitDenied=!confirm&&!cancel&&!assign&&!VcsJourney.Direct&&VcsTransport.ParkedDoor(a)&&
                    VcsTransport.IdleCabin(a)&&VcsLink.Controls(player,team)&&VcsLink.Assignment(coTeam)!=0;
                break;
        }
    }
    uint entryRequest;
    static void BoardingReceipt(MapOrderReceipt.Result __0)
    {
#if PERSISTENT_PING
        if(probe)probe.PingReceipt(__0);
#endif
        if(probe&&!probe.host&&probe.entryRequest!=0&&__0.Id==probe.entryRequest)
        {
            if(probe.mixed&&probe.action==111)
                probe.foreignEntryDenied=__0.Accepted==0&&__0.Text?.Contains("Another squad has")==true;
            else if(probe.mixed&&probe.action==114)
                probe.foreignRouteDenied=__0.Accepted==0&&__0.Text?.Contains("Another squad shares")==true;
            else probe.walkIn=__0.Accepted==1;
        }
    }
    float ramp;
    const string LateMission="VCS QA / Late boarding. Establish recovered cargo before a remote player arrives.";
    const string LossMission="VCS QA / Isolated parked Ibis loss with an accepted passenger destination.";
    bool late,soloStart,earlyReleased,loss,aborted,ejected,resumed,homeOrder,homeArrival;
    Vector3 FieldPoint(Airbase b)=>b.center?b.center.position:b.transform.position;
    bool AtField(Vector3 point)=>MissionManager.CurrentMission.airbases.Any(x=>x!=null&&x.Airbase&&!x.Airbase.disabled&&
        x.Airbase.CurrentHQ==team.Vehicle.NetworkHQ&&(point-FieldPoint(x.Airbase)).sqrMagnitude<290f*290f);
    bool priming,took,noticeable,accepted,declined,nativeRelease,controlled,owns,debited,replay,held;
    int action,errors,active,drivers,live,peak,remaining,passengers,capacity;
    uint id,token,quote,invoice;
    float undoSeconds;
    bool chargedReservation,refunded,refundRetry;
    bool rejectedOther,returnReceipt,returnBegan,waitedForHome,returnHeld,sawDeparture,returnReplayed;
    bool NoPurchase => VcsTransport.ReturnCount==0;
    string fleetDetail="";
    System.Collections.IDictionary Ledger=>Field<System.Collections.IDictionary>("bills");
    void OtherPlayerReturn()
    {
        if(!host||Ledger.Count!=1)throw new InvalidOperationException("expected one host receipt");
        foreach(System.Collections.DictionaryEntry row in Ledger)
        {
            var owner=Data<Player>(row.Value,"Buyer");
            if(!owner||owner==player||VcsTransport.ReturnCount!=0)throw new InvalidOperationException("receipt privacy");
            uint number=MapOrderReceipt.NextId();
            using var buf=new System.IO.MemoryStream();
            using var w=new System.IO.BinaryWriter(buf);
            w.Write(number);w.Write(VcsTransport.Action);
            w.Write(Convert.ToByte(Enum.Parse(typeof(VcsTransport).GetNestedType("Op",System.Reflection.BindingFlags.NonPublic),"SendHome")));
            w.Write((uint)row.Key);
            var outcome=VcsTransport.Apply(player,null,buf.ToArray(),new MapOrderReceipt.Result{Id=number});
            rejectedOther=outcome.Accepted==0&&outcome.Text=="No active purchase for this vehicle"&&
                Ledger.Count==1&&!Data<bool>(row.Value,"Requested");
        }
    }
    void ReturnAgain()
    {
        if(invoice==0)throw new InvalidOperationException("missing purchase receipt");
        Invoke("Order",Enum.Parse(typeof(VcsTransport).GetNestedType("Op",System.Reflection.BindingFlags.NonPublic),"SendHome"),invoice,-1);
        returnReplayed=true;
    }
    void RefundAgain()
    {
        if(invoice==0)throw new InvalidOperationException("missing purchase reservation");
        var code=typeof(VcsTransport).GetNestedType("Op",System.Reflection.BindingFlags.NonPublic);
        Invoke("Order",Enum.Parse(code,"Refund"),invoice,-1);
        refundRetry=true;
    }
    int product;
    float start,balance,price,observed,first,travel,closest=1e6f;
    string reason="",selection="",result="";
    GlobalPosition Goal=>new GlobalPosition(28104f,139f,-19320f);
    // Exercise the pilot's normal single-team acknowledgement, then set a
    // different aircraft destination and jump mode before sharing the rail.
    GlobalPosition AircraftGoal=>new GlobalPosition(27899f,139f,-19320f);
    GlobalPosition? markedTeam,markedAircraft;
    bool railZone,flightZone,teamZone,inheritsZone;
    void CheckZones()
    {
        if(!helo)return;
        railZone=false;
        if(!team&&mount&&mount.ammo==1&&TeamLandingZones.TryGet(mount,out var target)&&
           (target-Goal).sqrMagnitude<100f)
        {
            markedTeam??=target;
            railZone=target==markedTeam.Value;
        }
        if(!markedTeam.HasValue)return;
        var plan=ParachutePlan.For(helo);
        if(!markedAircraft.HasValue&&plan.Mode==2&&plan.HasLZ&&(plan.LZ-AircraftGoal).sqrMagnitude<100f)
            markedAircraft=plan.LZ;
        flightZone=markedAircraft.HasValue&&plan.Mode==2&&plan.HasLZ&&plan.LZ==markedAircraft.Value;
        teamZone=inheritsZone=false;
        if(!flightZone||!team||team.Mode!=SquadMode.Carried||team.CarrierId!=helo.persistentID.Id)return;
        var jump=TeamLandingZones.For(team,helo);
        if(jump.Mode!=2||!jump.HasLZ)return;
        if(TeamLandingZones.TryGet(team,out var mark))
            teamZone=mark==markedTeam.Value&&jump.LZ==mark&&jump.LZ!=plan.LZ;
        else inheritsZone=jump.LZ==plan.LZ;
    }
    static T Field<T>(string field)=> (T)AccessTools.Field(typeof(VcsTransport),field).GetValue(null);
    static T Data<T>(object value,string key)=> (T)AccessTools.Field(value.GetType(),key).GetValue(value);
    static void Invoke(string name,params object[] args)=>AccessTools.Method(typeof(VcsTransport),name).Invoke(null,args);
    static void Select(int line)
    {
        AccessTools.Field(typeof(VcsTransport),"line").SetValue(null,line);
        Invoke("Choose");
    }
    static object Card=>Field<object>("card");
    static string Phase=>Card==null?"":Data<object>(Card,"State").ToString();
    static string Page=>VcsTransport.Menu?Field<object>("page").ToString():"";
    static int Available(bool air,bool buy)=>(int)AccessTools.Method(typeof(VcsTransport),buy?"FirstPackage":"FindNearest").Invoke(null,new object[]{air});
    static System.Collections.IList Choices=>Field<System.Collections.IList>("choices");
    static bool MenuReady=>VcsTransport.Menu&&Field<uint>("quote")!=0&&Field<uint>("pending")==0&&Time.unscaledTime>=Field<float>("actionAt");
    static bool NoCard=>Card==null&&Field<uint>("pending")==0;
    float diagnoseAt;
    string details="";
    string Diagnostic()
    {
        if(Time.unscaledTime<diagnoseAt)return details;
        diagnoseAt=Time.unscaledTime+.85f;
        try
        {
            var owner=team?(SquadOwnership.CanCommand(team,player)?"mine":"other"):"none";
            string text="owner="+owner+" manifest="+VcsManifest.Pending+" link="+VcsLink.Pending+" crew="+VcsVehicle.Active;
            if(!carrier)return details=text;
            bool reserved=host&&VcsTransport.Assigned(carrier);
            string kind=Card==null?"none":Data<object>(Card,"Kind").ToString();
            text+=" unit="+carrier.persistentID.Id+" ticket="+kind+" reserved="+reserved;
            if(Card!=null)text+=" mark="+Mathf.RoundToInt((carrier.transform.position-Data<GlobalPosition>(Card,"Point").ToLocalPosition()).magnitude);
            if(carrier is Aircraft a)
            {
                var operatorSeat=a.pilots?.FirstOrDefault(p=>p);
                string ai=operatorSeat?operatorSeat.currentState?.GetType().Name:"none";
                text+=" pilot="+ai+" safe="+Transport.GroundSafe(a)+" seats="+Transport.SeatsUsed(a);
                if(a.rb)text+=" speed="+a.rb.linearVelocity.magnitude.ToString("0.0");
            }
            else if(carrier is GroundVehicle v)
            {
                if(v.rb)text+=" speed="+v.rb.linearVelocity.magnitude.ToString("0.0");
                text+=" hold="+v.GetHoldPosition()+" userHold="+v.GetHoldOrderedByPlayer()+
                    " crewed="+VcsVehicle.CrewedTransport(v)+" driver="+VcsVehicle.Driving(v);
                if(host&&v.UnitCommand)text+=" goal="+Mathf.RoundToInt((v.transform.position-v.GetDestination().ToLocalPosition()).magnitude);
                if(team)text+=" boarding="+(team.GroundPickupCarrier==v);
                if(host)
                {
                    var path=F.Get<PathfindingAgent>(v,"pathfinder");
                    var points=path==null?null:F.Get<List<GlobalPosition>>(path,"waypoints");
                    text+=runningGear+" stationary="+F.Get<bool>(v,"networkStationary")+" anchored="+F.Get<bool>(v,"anchored")+
                        " mobile="+F.Get<bool>(v,"mobile")+" locked="+F.Get<bool>(v,"wheelsLocked")+
                        " nodes="+(points?.Count??-1)+" fwd="+v.transform.eulerAngles.y.ToString("0.0");
                    if(points!=null&&points.Count>0)
                    {
                        var aim=points[0].ToLocalPosition()-v.transform.position;
                        text+=" next="+Mathf.RoundToInt(aim.magnitude)+" offset="+
                            Vector3.SignedAngle(v.transform.forward,aim,Vector3.up).ToString("0");
                    }
                }
            }
            return details=text;
        }
        catch(Exception ex){return details="diagnostic unavailable "+ex.GetBaseException().Message;}
    }
    // Sample the pilot's accepted pad, independent of how far the first
    // infantry member has walked. One compact record per instrumented flight.
    GlobalPosition arrivalSite;
    bool walkStart,walkDone,seatPulse,walkAft,earlyFree;
    float walked;
    Vector3 firstFoot;
    static void WalkInputs(ref VcsInput __result)
    {
        var q=probe;
        if(!q||!q.walkStart||!q.team||!q.relief||VcsLink.Local!=q.team||VcsLink.Index<0)return;
        var s=q.team;
        int i=VcsLink.Index;
        if(q.action==117&&s.Mode==SquadMode.Carried)
        {
            var p=q.relief.transform.InverseTransformPoint(VcsLink.MemberFeet(s,i));
            if(!q.walkDone)
            {
                if(VcsTransit.Cabin(s,i))
                {
                    q.walked=Mathf.Max(q.walked,Mathf.Abs(p.z-q.firstFoot.z));
                    q.walkDone=q.walked>.61f;
                }
                if(!q.walkDone)
                {
                    var layout=Cabin.For(q.relief);
                    q.Look(ref __result,q.firstFoot.z-layout.Rear>1.3f?-q.relief.transform.forward:q.relief.transform.forward);
                }
            }
        }
        else if(q.action==118&&s.Mode==SquadMode.Carried&&!q.seatPulse)
        {
            q.seatPulse=true;__result.Reload=true;
        }
        else if(q.action==21&&s.Mode==SquadMode.Deploying&&s.Deployment!=null)
        {
            if(!VcsTransit.OnFoot(s,i))
            {
                q.walkAft|=VcsTransit.Walking(s,i);
                var d=s.Deployment;
                Vector3 dir=s.transform.TransformDirection(d.Exit-d.Entry);
                if(d.Portal==0||dir.sqrMagnitude<.025f)dir=-q.relief.transform.forward;
                q.Look(ref __result,dir);
            }
            else
            {
                q.earlyFree=true;
                var dir=s.transform.TransformDirection(s.Deployment.StepOff-s.Deployment.Entry).normalized;
                if((VcsLink.MemberFeet(s,i)-s.transform.TransformPoint(s.Deployment.StepOff)).sqrMagnitude<5f)
                    q.Look(ref __result,dir);
            }
        }
    }
    void Look(ref VcsInput x,Vector3 dir)
    {
        x.Y=1;x.Yaw=Quaternion.LookRotation(dir).eulerAngles.y;x.Pitch=11;
        if(VcsView.Seated&&VcsView.Camera)Vcs.Yaw=Mathf.Repeat(Vcs.Yaw+Mathf.DeltaAngle(VcsView.Camera.transform.eulerAngles.y,x.Yaw),360);
        else Vcs.Yaw=x.Yaw;
        Vcs.Pitch=x.Pitch;
    }
    bool trackingArrival;
    float at600=-1,at280=-1,at100=-1,at30=-1,at10=-1,speed10=-1,entered10=-1,touchdown=-1,lag=-1;
    void SampleArrival(Aircraft a)
    {
        if(!host||action!=13||!a||!a.rb||a.Player||touchdown>=0)return;
        if(!mixed&&relief&&a!=relief)throw new InvalidOperationException("The selected flight differs from the authored Ibis");
        if(!VcsAirPolicy.Trip(a,out var plan,out var paused,out _)||paused||plan.Method!=Insertion.Ground)return;
        if(!trackingArrival||(arrivalSite-plan.Site).sqrMagnitude>.25f)
        {
            arrivalSite=plan.Site;
            trackingArrival=true;
            at600=at280=at100=at30=at10=speed10=entered10=-1;
        }
        float d=ParaFlight.Horizontal(a.GlobalPosition()-arrivalSite).magnitude;
        float h=Mathf.Max(0,a.radarAlt);
        if(d<=600f&&at600<0)at600=h;
        if(d<=280f&&at280<0)at280=h;
        if(d<=100f&&at100<0)at100=h;
        if(d<=30f&&at30<0)at30=h;
        if(d<=10f&&at10<0)
        {
            at10=h;
            speed10=ParaFlight.Horizontal(a.rb.linearVelocity).magnitude;
            entered10=Time.time;
        }
        if(d<30f&&a.IsLanded())
        {
            touchdown=d;
            if(entered10>=0)lag=Time.time-entered10;
        }
    }
    string ArrivalRecord() => FormattableString.Invariant(
        $"AGL 600/280/100/30/10 m = {at600:F1}/{at280:F1}/{at100:F1}/{at30:F1}/{at10:F1} m, 10 m speed {speed10:F1} m/s, touchdown {touchdown:F1} m after {lag:F1} s");
    bool CoordinatedArrival()=>trackingArrival&&at280>=0&&at280<78f&&at100>=0&&at100<54f&&
        at10>=0&&at10<17f&&speed10<10f&&touchdown>=0&&touchdown<=10f&&lag>=0&&lag<=11f;

    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"arrival",trackingArrival?ArrivalRecord():""},{"coordinated",CoordinatedArrival()},
        {"walked",walked},{"aisle",walkDone&&VcsTransit.Cabin(team,VcsLink.Index)},
        {"sat",seatPulse&&VcsLink.Local==team&&team&&team.Mode==SquadMode.Carried&&!VcsTransit.Walking(team,VcsLink.Index)},
        {"manualExit",walkAft},{"independentFoot",earlyFree},
        {"reliefReady",reliefReady},{"relief",reliefState},
        {"parkedPair",parkedPair},{"entryDenied",foreignEntryDenied},{"remoteExitDenied",foreignExitDenied},
        {"routeDenied",foreignRouteDenied},{"remainingAboard",secondGround},{"heldOther",heldOther},{"bothAtBase",bothAtBase},
        {"mixedNear",mixed&&carrier&&team&&team.Mode==SquadMode.Ground&&
            (carrier.transform.position-VcsLink.Feet).sqrMagnitude<26f*26f},
        {"unloadingPending",unloadingBeforeClaim},
        {"railZone",railZone},{"teamZone",teamZone},{"flightZone",flightZone},{"inheritsZone",inheritsZone},
        {"pilotHeld",pilotHeld},{"pilotFree",pilotFree},{"guestWaiting",guestWaiting},{"guestKept",guestKept},
        {"clientTracking",tracking},{"telemetry",telemetry},{"zeroBodyEstimate",zeroBodySpeed},
        {"lost",aborted},{"ejection",ejected},{"resumed",resumed},{"homeOrder",homeOrder},{"delivered",homeArrival},
        {"early",soloStart},{"prepared",earlyReleased},{"late",late},
        {"detail",Diagnostic()},{"ready",ready},{"host",host},{"captain",captain},{"step",action},{"errors",errors},{"reason",reason},
        {"publicTeam",publicTeam},{"armedEntry",armedEntry},{"walkIn",walkIn},{"driverRights",authorized},
        {"riderReleased",riderReleased},{"releaseDenied",releaseDenied},
        {"refusedBoard",refusedBoard},{"opened",doorOpen},{"closed",doorClosed},{"denied",ordersDenied},
        {"ramp",(int)(ramp*100f)},{"notLeader",team&&active==1&&VcsLink.ControlledMember(team)!=VcsRules.Leader(team)},
        {"crew",claimedCrew},{"retained",keptCrew},{"privateTeam",differentOwner},
        {"pilot",VcsTransport.PilotStatus??""},{"offered",VcsTransport.PilotOffer},
        {"pilotMark",(VcsTransport.PilotMarker-Goal).sqrMagnitude<100f},
        {"overlapping",overlapping},{"peerNamed",Card!=null&&!string.IsNullOrWhiteSpace(Data<string>(Card,"Sender"))},
        {"crewPing",Field<System.Collections.IList>("pings").Count>0},
#if PERSISTENT_PING
        {"pingMap",pingMap},{"pingVisible",pingVisible},{"pingHeld",pingHeld},{"pingMoved",pingMoved},{"pingGone",pingGone},
        {"pingCount",pingCount},{"pingDetail",PingDetail},{"pingAccepted",pingAccepted},
        {"pingComplete",pingComplete&&errors==0},
        {"pilotClearDenied",deniedAt>=0&&lastPaint-deniedAt>1f&&position==1},
#endif
        {"info",Field<string>("info")??""},{"toast",Vcs.Notice??""},{"state",Phase},
        {"route",VcsJourney.Phase??""},{"empty",NoCard},{"page",Page},{"menu",MenuReady},
        {"groundChoice",Available(false,false)>=0},{"airChoice",Available(true,false)>=0},
        {"groundSale",Available(false,true)>=0},{"airSale",Available(true,true)>=0},
        {"type",selection},{"capacity",capacity},{"status",result},{"count",Choices.Count},
        {"normal",normalGear},{"high",highGear},{"moving",Moving()},{"origin",first},{"travel",travel},{"closest",closest},{"price",price},{"debit",observed},
        {"followAfterCancel",team&&VcsFollow.Active(team)},{"ownedRTB",returnReceipt},{"inRTB",returnBegan},{"paidInFlight",waitedForHome},{"noPurchase",NoPurchase},
        {"enemyReturnDenied",rejectedOther},{"ledger",host?Ledger.Count:-1},{"fleetDetail",fleetDetail},
        {"rtbBlocked",returnHeld},{"retryRTB",returnReplayed},{"away",sawDeparture},
        {"returned",refunded&&NoPurchase&&returnBegan},{"stableRefund",NoPurchase&&NoCard&&returnReplayed&&refunded&&Mathf.Abs(observed)<.002f},
        {"reservation",chargedReservation},{"undoSeconds",undoSeconds},{"refunded",refunded},{"refundRetry",refundRetry},
        {"paid",debited},{"replay",replay},{"mode",team?team.Mode.ToString():"none"},
        {"active",active},{"drivers",drivers},{"peak",peak},{"passengers",passengers},{"fresh",remaining},
        {"manifest",registered},{"pilotEstablished",shared&&team&&registered&&passengers==1&&remaining==0&&active==1&&owns==captain},
        {"valid",unchanged},{"pending",VcsManifest.Pending},
        {"ordersIntact",attemptedOrder&&team&&team.HoldFire==earlierHold&&team.Mode==SquadMode.Carried},
        {"pilotControl",controlled},{"cargoRelease",nativeRelease},{"refused",declined},
        {"passenger",owns},{"claimed",took},{"joined",onboard},{"id",id},{"transit",journeySeen},
        {"unloaded",deployed},{"ground",ground},{"released",released},{"noticeable",noticeable},
        {"accepted",accepted},{"onStop",held},{"canExit",VcsJourney.Ready},{"direct",VcsJourney.Direct}
    };
    void LateUpdate()
    {
        if(step==null||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    bool Prepare()
    {
        if(!GameManager.GetLocalPlayer<Player>(out player)||!player||!player.HQ||!player.Aircraft||
            !player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4f){reason="waiting for parked slot";return false;}
        host=NetworkManagerNuclearOption.i.Server.Active;
        mixed=MissionManager.CurrentMission?.missionSettings.description==MixedMission;
        loss=MissionManager.CurrentMission?.missionSettings.description==LossMission;
        late=MissionManager.CurrentMission?.missionSettings.description==LateMission;
        shared=late||step.Value==40||step.Value==41;
        if(shared)
        {
            captain=late?host:step.Value==40;
            if(!helo)helo=captain?player.Aircraft:FindObjectsOfType<Aircraft>().FirstOrDefault(v=>v&&v.Player&&v.Player!=player&&
                v.HQ.Value==player.HQ&&Transport.IsIbis(v.definition));
            if(!helo||!helo.Player||!helo.Player.Aircraft||helo.Player.Aircraft!=helo)
            {reason="waiting for crew links";return false;}
            pilot=helo.Player;
            carrier=helo;mount=Transport.Fresh(helo).SingleOrDefault();
            if(late&&!captain)
            {
                if(mount||Transport.Carried(helo).Length!=1||Transport.SeatsUsed(helo)!=6)
                {reason="waiting for recovered cargo replay";return false;}
            }
            else if(!mount||!VcsCabin.Inspect(player,helo,mount,out _,out reason)||Transport.SeatsUsed(helo)!=6)
            {reason=reason??"waiting for fresh cargo";return false;}
        }
        else if(mixed)
        {
            var firstTeam=FindTeam(new GlobalPosition(27899,139,-19320));
            var second=FindTeam(new GlobalPosition(27910,139,-19337));
            if(!firstTeam||!second||firstTeam==second){reason="waiting for both rifle squads";return false;}
            team=host?firstTeam:second;coTeam=host?second:firstTeam;otherId=coTeam.Vehicle.persistentID.Id;
            if(host&&start==0){NavigationPolicy.Hold(firstTeam);NavigationPolicy.Hold(second);}
        }
        else
        {
            if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&SquadOwnership.CanCommand(x,player)&&
                (x.transform.position.ToGlobalPosition()-new GlobalPosition(27899,139,-19320)).sqrMagnitude<100f&&
                x.Spec.Key=="RIFLE_SQUAD"&&x.Mode==SquadMode.Ground&&VcsRules.Leader(x)>=0);
            if(!team){reason="waiting for authored rifle team";return false;}
            if(host&&start==0)NavigationPolicy.Hold(team);
        }
        if(start==0)start=Time.time;
        if(Time.time-start<1.6f)return false;
        reason="";
        return true;
    }
    void Purchase(bool flight)
    {
        Select(2);Invoke("Mode",flight);
        if(Page!="Purchase")throw new InvalidOperationException("purchase page unavailable");
        product=Field<int>("item");
        var row=Choices[product];
        if(!Data<bool>(row,"Buy")||Data<bool>(row,"Air")!=flight)throw new InvalidOperationException("wrong purchase");
        quote=Field<uint>("quote");token=VcsLink.Assignment(team);
        price=Data<float>(row,"Cost");selection=Data<string>(row,"Name")+" / "+Data<string>(row,"Package");
        capacity=Data<int>(row,"Seats");
        invoice=0;chargedReservation=refunded=refundRetry=false;
        balance=player.Allocation;
    }
    void Repeat()
    {
        if(!team||quote==0||price<=0)throw new InvalidOperationException("missing original quote");
        using var buffer=new System.IO.MemoryStream();
        using var writer=new System.IO.BinaryWriter(buffer);
        writer.Write(MapOrderReceipt.NextId());writer.Write(VcsTransport.Action);writer.Write((byte)2);
        writer.Write(token);writer.Write(team.Vehicle.persistentID.Id);writer.Write(team.Vehicle.NetId);
        writer.Write(quote);writer.Write((byte)product);MapOrderReceipt.Send(buffer.ToArray());replay=true;
    }
    bool Ramp(string name)
    {
        if(!groundCrew||!team||!team.Vehicle||!host||carrier!=VcsVehicle.Local)
            throw new InvalidOperationException("expected cooperating driver");
        var type=typeof(VcsVehicle);
        var station=AccessTools.Field(type,"mine").GetValue(null);
        var code=(byte)AccessTools.Field(type,name).GetRawConstantValue();
        var args=new object[]{station,code,team.Vehicle.persistentID.Id,false};
        reason=(string)AccessTools.Method(type,"CrewCommand").Invoke(null,args);
        return (bool)args[3];
    }
    bool MapDenied(byte order)
    {
        var ids=new HashSet<uint>{carrier.persistentID.Id};
        GroundTransport.ApplyOrder(player,order,ids,0,out int count);
        return count==0;
    }
    bool DeniedPassengerOrders()
    {
        if(!team||!carrier||team.Mode!=SquadMode.Carried||!VcsTransport.Transporting((GroundVehicle)carrier,team,player))
            throw new InvalidOperationException("expected consenting crew and one carried squad");
        bool auto=team.GroundAutoDismount,hold=team.HoldFire;
        if(Ramp("ManualExit")||Ramp("AllowExit")||Ramp("DeployRear"))return false;
        if(!MapDenied(MapOrderReceipt.AutoDismountOff)||!MapDenied(MapOrderReceipt.AutoDismountOn)||
            !MapDenied(MapOrderReceipt.DismountTransport))return false;
        SquadCommands.Execute(player,team.Vehicle.persistentID.Id,hold?(byte)16:(byte)15,0);
        return team.Mode==SquadMode.Carried&&team.GroundAutoDismount==auto&&team.HoldFire==hold&&
            !VcsTransport.CanOrderPassengers(team,player)&&SquadOwnership.CanCommand(team,player)==publicTeam;
    }
    bool overlapping;
    // The test runner supports two real players. Hold an unrelated, host-only
    // advisory route for one synchronous claim to exercise contention without
    // faking network peers, changing the actual passenger or sending a card.
    void RequestDuringRoute()
    {
        if(!host||captain||!flightZone||!mount||team||!pilot||!helo)throw new InvalidOperationException("missing pilot LZ");
        var tickets=Field<System.Collections.IDictionary>("crewRequests");
        var type=tickets.GetType().GetGenericArguments()[1];
        var prior=Activator.CreateInstance(type,true);
        void Write(string name,object value)
        {
            var field=AccessTools.Field(type,name);
            field.SetValue(prior,field.FieldType.IsEnum?Enum.Parse(field.FieldType,(string)value):value);
        }
        Write("Vehicle",helo);Write("Crew",pilot);Write("Id",uint.MaxValue);
        Write("UserPilot",true);Write("Kind","Destination");Write("State","Inbound");Write("Point",AircraftGoal);
        int start=tickets.Count;
        tickets.Add(uint.MaxValue,prior);
        try
        {
            bool busy=VcsTransport.Assigned(helo);
            VcsManifest.Request(helo,mount);
            overlapping=busy&&tickets.Count==start+2&&ReferenceEquals(tickets[uint.MaxValue],prior);
        }
        finally{tickets.Remove(uint.MaxValue);}
        if(!overlapping)throw new InvalidOperationException("the active route blocked another cargo handoff");
    }
    void Execute(int n)
    {
        action=n;
        switch(n)
        {
            case 110: case 111: case 112: case 113: case 114: case 115: CabinTest(n);break;
            case 117:
                if(!relief||team.Mode!=SquadMode.Carried||VcsLink.Local!=team)throw new InvalidOperationException("No live passenger");
                walkStart=true;firstFoot=relief.transform.InverseTransformPoint(VcsLink.MemberFeet(team,VcsLink.Index));break;
            case 118:break;
            case 116:
                if(!host||mixed||!VcsLink.Controls(player,team))throw new InvalidOperationException("Air requires a claimed host team");
                break;
            case 10: VcsLink.Take(team,VcsRules.Leader(team));break;
            case 11: VcsTransport.Open();break;
            case 12: case 13:
                int available=Available(n==13,false);
                if(available<0||available>=Choices.Count)
                {reason="No eligible "+(n==13?"air":"ground")+" pickup. "+reliefState;break;}
                var offer=Choices[available];
                selection=Data<string>(offer,"Name");capacity=Data<int>(offer,"Seats");first=Data<float>(offer,"Distance");
                Select(n-12);break;
            case 14: case 15: Purchase(n==15);break;
            case 16: case 17: case 18: case 19: Invoke("Choose");break;
            case 20: case 21: VcsJourney.Door();break;
            case 22:
                if(!host||balance<=0)throw new InvalidOperationException("private host balance needed");
                player.AddAllocation(-player.Allocation);Invoke("Choose");break;
            case 23:
                if(!host||balance<=0)throw new InvalidOperationException("private host balance needed");
                player.AddAllocation(balance-player.Allocation);Invoke("Back");break;
            case 24: Repeat();break;
            case 95: RefundAgain();break;
            case 150: OtherPlayerReturn();break;
            case 151: case 152: VcsTransport.SendHome(invoice);break;
            case 153: case 154: ReturnAgain();break;
            case 25: VcsLink.Release();break;
            case 26: Invoke("Back");break;
            case 27: VcsJourney.Order(Goal);break;
            case 90:
                if(captain||host||!mount||team)throw new InvalidOperationException("unopened pilot rail required");
                delayGuest=true;VcsManifest.Request(helo,mount);break;
            case 91: case 93:
                if(captain||host||!guestWaiting)throw new InvalidOperationException("expected pending receipt");
                VcsManifest.Cancel();delayGuest=false;break;
            case 92:
                if(captain||host||!team||!registered||VcsManifest.Pending)throw new InvalidOperationException("live cargo required");
                delayGuest=true;
                if(!VcsTransport.RequestLiveApproval(helo,team,player))
                    throw new InvalidOperationException("second request bypassed pilot approval");
                break;
            case 94:
                if(captain||host||!guestWaiting)throw new InvalidOperationException("expected pending replica");
                delayGuest=false;break;
            case 101:
                if(!captain||host||!mount||team||!ParachutePlan.Capable(mount.definition.unitPrefab.GetComponent<Squad>().Spec))
                    throw new InvalidOperationException("remote pilot needs fresh parachute cargo");
                TeamLandingZones.Request(mount,helo,Goal);break;
            case 102:
                if(!captain||host||!railZone||!ParachutePlan.Request(helo,2,true,AircraftGoal))
                    throw new InvalidOperationException("expected the pilot's marked rail and HAHO plan");
                break;
            case 103:
                if(!captain||host||!teamZone||!held)throw new InvalidOperationException("expected the guest team and its own LZ");
                TeamLandingBatch.Request(helo,new[]{team},Array.Empty<MountedUnit>(),null);break;
            case 131: RequestDuringRoute();break;
            case 132: case 133: case 134: case 135: case 136:
                if(!host||captain||!teamZone||!held||!markedTeam.HasValue)throw new InvalidOperationException("expected a shared squad with two marked zones");
                byte insertion=n==132?VcsJourney.Halo:n==133?VcsJourney.Guided:n==134?VcsJourney.Straight:
                    n==135?VcsJourney.Fast:VcsJourney.Ground;
                if(!VcsJourney.SendInsertion(markedTeam.Value,insertion))throw new InvalidOperationException("insertion unavailable: "+VcsJourney.InsertionBlock(insertion));
                break;
#if PERSISTENT_PING
            case 201: case 202: case 203: case 204: PingAction(n);break;
            case 205: break; // WatchPings checks the final frame after the current crew/zone update.
#endif
            case 137:
                if(!host||captain||!teamZone||!VcsLink.Controls(player,team))throw new InvalidOperationException("no pilot to ping");
                byte[] ping=VcsJourney.Packet(team,helo,Goal);
                Array.Resize(ref ping,38);ping[37]=VcsJourney.PilotPing;
                VcsOrders.Send(ping,"Pilot ping");break;
            case 42: case 44: VcsManifest.Request(helo,mount);break;
            case 43: VcsTransport.PilotReply(false);break;
            case 45: case 46: case 47: VcsTransport.PilotReply(true);break;
            case 86:
                if(!captain||helo.Player!=player||!team||team.Mode!=SquadMode.Carried)
                    throw new InvalidOperationException("pilot and one carried squad required");
                earlierHold=team.HoldFire;attemptedOrder=true;
                // An insertion permit must not confer command of the soldiers.
                SquadNet.RequestSquad(team.Vehicle.persistentID.Id,earlierHold?(byte)16:(byte)15,0);
                break;
            case 87:
                if(!captain||helo.Player!=player||!team||team.Mode!=SquadMode.Carried||!attemptedOrder||
                    earlierHold!=team.HoldFire)throw new InvalidOperationException("unexpected aircraft or squad order");
                SquadNet.RequestSquad(team.Vehicle.persistentID.Id,late?(byte)20:(byte)(3+(int)Insertion.Ground),0);
                nativeRelease=true;break;
            case 48:
                var slot=helo.GetComponentsInChildren<RecoveredCargo>(true).Single(x=>x&&x.Squad==team&&x.Available);
                if(!captain||helo.Player!=player)throw new InvalidOperationException("wrong aircraft owner");
                slot.Fire(helo,null,Vector3.zero,slot.Station,default);nativeRelease=true;
                break;
            case 50:
                if(!captain||!mount||!helo)throw new InvalidOperationException("pilot cargo required");
                priming=true;VcsManifest.Request(helo,mount);break;
            case 51:
                VcsLink.Release();priming=false;break;
            case 72: VcsManifest.Cancel();VcsLink.Release();break;
            case 74: case 75:
                if(!owns||team.Mode!=SquadMode.Carried||captain)throw new InvalidOperationException("expected live passenger");
                int leader=VcsRules.Leader(team);
                VcsLink.Take(team,n==74?VcsRules.Cycle(team,leader,1):leader);
                break;
            case 52: case 53: case 55: case 73:
                if(!team||team.Mode!=SquadMode.Carried)throw new InvalidOperationException("live cargo required");
                if(!VcsTransport.RequestLiveApproval(helo,team,player))
                    VcsLink.Take(team,VcsRules.Leader(team));
                break;
            case 54: VcsLink.Release();break;
            case 60: case 67:
                // Convoy marks its team private as in a player deployment.
                // PublicConvoy keeps the authored team available to the faction.
                var holder=VcsLink.Controller(team);
                if(!host||!holder||holder==player)throw new InvalidOperationException("client soldier required");
                if(n==60)VcsDeployment.AssignPassenger(team,holder);
                publicTeam=n==67&&team.CommandOwner==0&&SquadOwnership.CanCommand(team,player)&&
                    SquadOwnership.CanCommand(team,holder);
                differentOwner=SquadOwnership.CanCommand(team,holder)&&!SquadOwnership.CanCommand(team,player);
                groundCrew=true;
                carrier=FindObjectsOfType<GroundVehicle>().Single(x=>x&&x.definition&&
                    x.definition.jsonKey=="6x6_1_APC"&&x.HQ.Value==player.HQ&&
                    (x.transform.position-team.transform.position).sqrMagnitude<1600f);
                VcsVehicle.Take(carrier,VehicleSeat.Driver);break;
            case 61: VcsOrders.Use(team);break;
            case 62: VcsVehicle.Release();break;
            case 63:
                var apc=FindObjectsOfType<GroundVehicle>().Single(x=>x&&x.definition&&
                    x.definition.jsonKey=="6x6_1_APC"&&x.HQ.Value==player.HQ&&
                    (x.transform.position-team.transform.position).sqrMagnitude<1600f);
                VcsOrders.Send(MapOrderReceipt.BoardTransport(MapOrderReceipt.NextId(),apc.persistentID.Id,
                    new[]{team.Vehicle.persistentID.Id}),"Map boarding");
                break;
            case 64: doorOpen=Ramp("OpenRear");break;
            case 65: ordersDenied=DeniedPassengerOrders();break;
            case 68:
                if(host||!owns||team.Mode!=SquadMode.Ground)
                    throw new InvalidOperationException("client soldier required for direct boarding");
                armedEntry=true;break;
            case 69:
                if(!riderReleased||!publicTeam)throw new InvalidOperationException("release the public passenger first");
                releaseDenied=DeniedPassengerOrders();break;
            case 66: doorClosed=Ramp("CloseRear");break;
            case 84:
                normal=Comparison(139f,-19245f);high=Comparison(141f,-19410f);break;
            case 85:
                if(!normal||!high)throw new InvalidOperationException("no comparison APCs");
                NativeDestinationApi.TrySend(normal.UnitCommand,new GlobalPosition(28142f,139f,-19245f),player);
                NativeDestinationApi.TrySend(high.UnitCommand,new GlobalPosition(28142f,139f,-19410f),player);break;
            case 80:
                if(!host||!captain||!loss||!helo||!helo.IsServer||helo.Player!=player||!Transport.GroundSafe(helo)||
                    !team||!registered||!VcsTransport.Assigned(helo)||!accepted||team.Mode!=SquadMode.Carried)
                    throw new InvalidOperationException("expected the parked fixture and an accepted passenger destination");
                helo.DisableUnit();break;
            case 82: VcsJourney.Door(cancel:true);break;
            case 81:
                if(!host||!held||!owns||!(carrier is Aircraft ai)||ai.Player)throw new InvalidOperationException("expected AI flight");
                VcsLink.Release();break;
            case 49:
                // The old owner must not be able to steal the passenger's lease.
                VcsLink.Take(team,VcsRules.Cycle(team,VcsRules.Leader(team),1));
                break;
        }
    }
    void Observe()
    {
        if(!ready){if(!Prepare())return;ready=true;}
        // This unique mission starts the host passenger before the runner
        // launches the client. Never declare a late join based on an elapsed
        // timer alone. Check both player objects and NOInfantry's live peers.
        if(late&&host&&step.Value==0)
        {
            if(action==0)Execute(50);
            else if(priming&&owns&&registered&&active==1&&remaining==0)
            {
                soloStart=!SquadNet.HasRemotePeers&&!FindObjectsOfType<Player>().Any(p=>p&&p!=player);
                Execute(51);
                earlyReleased=true;
            }
        }
        else if(step.Value!=action)Execute(step.Value);
        if(action==116)InspectRelief();
        if(loss&&team&&(!helo||helo.disabled||team.Mode==SquadMode.Ejected||aborted))
        {
            aborted=true;ejected|=team.Mode==SquadMode.Ejected;
            if(helo)
            {
                remaining=Transport.Fresh(helo).Length;
                passengers=Transport.Carried(helo).Length;
            }
            else remaining=passengers=0;
        }
        else if(shared)
        {
            controlled=helo&&pilot&&pilot.Aircraft==helo&&helo.Player==pilot&&helo.HQ.Value==player.HQ&&!helo.disabled;
            unchanged&=controlled;
            remaining=Transport.Fresh(helo).Length;
            var carried=Transport.Carried(helo);
            passengers=carried.Length;
            if(!team&&passengers==1&&carried[0].Initialized)team=carried[0];
            CheckZones();
            accepted|=VcsTransport.PilotStatus=="ROUTE ACCEPTED"||VcsTransport.PilotStatus=="CREW EN ROUTE"||
                VcsJourney.Phase=="ROUTE ACCEPTED"||VcsJourney.Phase=="CREW EN ROUTE";
            declined|=(action==43||(action==42||action==52)&&!VcsManifest.Pending&&noticeable)&&NoCard&&
                ((!team&&passengers==0&&remaining==1&&mount&&mount.ammo==1)||
                 (team&&team.Mode==SquadMode.Carried&&passengers==1&&remaining==0&&registered&&active==0))&&
                Transport.SeatsUsed(helo)==6;
            noticeable|=VcsTransport.PilotOffer||Card!=null&&VcsManifest.Pending;
        }
        if(action==63&&!host&&Vcs.Notice!=null&&Vcs.Notice.Contains("Request a pickup"))refusedBoard=true;
        // A successful host-side return retires the actual hull. A destroyed
        // Unity component still passes an ordinary CLR type check.
        ramp=carrier&&carrier is GroundVehicle transport&&transport.TryGetComponent<GroundTransportHatch>(out var hatch)
            ?hatch.Fraction:0f;
        if(armedEntry&&entryRequest==0&&team&&carrier&&Phase=="Inbound"&&
            VcsTransport.ApprovedRide(carrier,team)&&team.Mode==SquadMode.Ground)
        {
            // Issue exactly one normal E action as soon as the crew consents.
            // A successful boarding alone does not count without its receipt.
            VcsOrders.Use(team);
            entryRequest=(uint)AccessTools.Field(typeof(VcsOrders),"pending").GetValue(null);
            if(VcsOrders.Nearby!=carrier||entryRequest==0)
                throw new InvalidOperationException("the accepted crew was not the selected nearby vehicle");
        }
        if(groundCrew)
        {
            claimedCrew=VcsVehicle.Local==carrier&&VcsVehicle.Seat==VehicleSeat.Driver;
            authorized=claimedCrew&&VcsTransport.Transporting((GroundVehicle)carrier,team,player);
            riderReleased=authorized&&team&&team.Mode==SquadMode.Carried&&VcsLink.Assignment(team)==0;
            if(action!=62)keptCrew&=claimedCrew;
        }
        if(!team)return;
        if(id==0)id=team.Vehicle.persistentID.Id;
        // Mission airbases create independent rifle garrisons. Count only
        // this team's exact identity and extra teams on this specific carrier.
        live=Squad.Live.Count(x=>x&&x.Initialized&&x.Vehicle&&!x.Vehicle.disabled&&
            (x.Vehicle.persistentID.Id==id||carrier&&x.CarrierId==carrier.persistentID.Id&&
             (x.Mode==SquadMode.Carried||x.Mode==SquadMode.Boarding||x.Mode==SquadMode.Deploying)));
        peak=Math.Max(peak,live);
        active=drivers=0;
        for(int i=0;i<team.Members.Length;i++)
        {
            if(VcsLink.Active(team,i))active++;
            if(VcsMotor.Driver(team.Members[i])!=null)drivers++;
        }
        owns=VcsLink.Local==team;
        unchanged&=team.Vehicle.persistentID.Id==id&&team.AliveCount==6&&active<=1&&drivers<=1&&peak<=(mixed?2:1)&&
            (!shared||passengers<=1&&(!captain||!owns||priming));
        took=owns&&active==1&&team.Mode==SquadMode.Ground;
        if(Card!=null)
        {
            result=Data<string>(Card,"Status")??"";
            if(Phase=="Reserved"&&price>0)
            {
                if(Data<uint>(Card,"UnitId")!=0||Data<uint>(Card,"Net")!=0||
                    Mathf.Abs(Data<float>(Card,"Price")-price)>.00001f)
                    throw new InvalidOperationException("invalid staged reservation");
                if(invoice==0)
                {
                    invoice=Data<uint>(Card,"Id");
                    undoSeconds=Data<float>(Card,"Deadline")-Time.unscaledTime;
                }
            }
            else if(!carrier&&new PersistentID{Id=Data<uint>(Card,"UnitId")}.TryGetUnit(out var unit))carrier=unit;
        }
        if(price>0)
        {
            observed=balance-player.Allocation;debited=Mathf.Abs(observed-price)<.002f;
            var e=VcsTransport.PaidEntry(invoice);
            if(e!=null&&carrier&&e.Net==carrier.NetId)
            {
                returnReceipt=true;
                returnBegan|=e.Inbound;
                if(carrier is Aircraft ac&&!ac.IsLanded()&&ac.radarAlt>8f)sawDeparture=true;
                else if(carrier is GroundVehicle truck&&truck.rb&&truck.rb.linearVelocity.sqrMagnitude>4f)sawDeparture=true;
                if(e.Inbound&&debited&&sawDeparture)waitedForHome=true;
                if(action==151&&debited&&!e.Inbound&&Field<uint>("pending")==0&&team.Mode==SquadMode.Carried&&
                   (Field<string>("info")??"").Contains("unloading"))returnHeld=true;
                fleetDetail=e.Id+" "+e.Name+" "+e.Distance+" / "+e.Inbound+" / "+Field<string>("info")+" / "+carrier.transform.position.ToGlobalPosition();
            }
            chargedReservation|=debited&&invoice!=0&&Phase=="Reserved"&&undoSeconds>3.5f&&undoSeconds<=4.05f;
            refunded=chargedReservation&&NoCard&&!carrier&&Mathf.Abs(observed)<.002f&&
                (!host||!VcsTransport.Assigned(team));
        }
        if(aborted)
        {
            registered=helo&&helo.GetComponentsInChildren<RecoveredCargo>(true).Any(x=>x&&x.Squad==team&&x.Available);
            bool original=team.Vehicle&&team.Vehicle.persistentID.Id==id&&team.CarrierId==0&&team.Mode==SquadMode.Ground;
            bool cleared=!registered&&passengers==0&&remaining==0&&NoCard&&!VcsManifest.Pending&&!VcsDeath.Blocked&&
                (!host||!VcsTransport.Assigned(helo));
            resumed=cleared&&original&&active==1&&owns!=captain&&(!host||drivers==1)&&unchanged;
            released=cleared&&original&&active==0&&drivers==0&&!owns&&unchanged;
            return;
        }
        MixedCheck();
        if(!carrier)return;
        if(carrier is Aircraft pickupArrival)SampleArrival(pickupArrival);
        if(action==81&&carrier is Aircraft incoming)
        {
            if(VcsAirPolicy.Trip(incoming,out var flightPlan,out _,out _)&&!VcsTransport.Assigned(incoming)&&
                active==0&&!owns&&AtField(flightPlan.Site.ToLocalPosition()))homeOrder=true;
            homeArrival=homeOrder&&AtField(team.transform.position)&&team.Mode==SquadMode.Ground&&team.CarrierId==0&&
                active==0&&drivers==0&&!owns&&NoCard&&unchanged;
        }
        if(team.Mode==SquadMode.Ground)
        {
            float distance=(team.transform.position-carrier.transform.position).magnitude;
            if(first<=0)first=distance;
            closest=Mathf.Min(closest,distance);travel=first-closest;
        }
        CheckTelemetry();
        journeySeen|=Phase=="Inbound"||Phase=="Waiting"||Phase=="Boarding";
        bool role=groundCrew?!owns&&claimedCrew:shared?captain?!owns:owns:owns;
        if(carrier is Aircraft flight)
        {
            registered=flight.GetComponentsInChildren<RecoveredCargo>(true).Count(x=>x&&x.Squad==team&&x.Available&&
                flight.weaponStations.Contains(x.Station))==1;
        }
        else if(carrier is GroundVehicle bus)registered=GroundTransport.Passenger(bus)==team;
        onboard=team.Mode==SquadMode.Carried&&team.CarrierId==carrier.persistentID.Id&&active==1&&drivers==0&&
            role&&registered&&unchanged&&(!shared||remaining==0&&passengers==1&&Transport.SeatsUsed(helo)==6);
        held=onboard&&NoCard&&(!shared||controlled);
#if PERSISTENT_PING
        WatchPings();
#endif
        CheckInvitation();
        unloadingBeforeClaim|=team.Mode==SquadMode.Deploying&&active==0&&unchanged&&
            (host&&captain&&VcsLink.PassengerReserved(team)||!host&&guestWaiting);
        deployed|=team.Mode==SquadMode.Deploying&&active==1&&drivers==0&&role||
            unloadingBeforeClaim&&team.Mode==SquadMode.Ground&&active==1&&role;
        ground=deployed&&team.Mode==SquadMode.Ground&&team.CarrierId==0&&active==1&&role&&(!host||drivers==1)&&
            !registered&&unchanged&&(!shared||controlled&&remaining==0&&passengers==0&&Transport.SeatsUsed(helo)==0);
        released=deployed&&team.Mode==SquadMode.Ground&&active==0&&drivers==0&&!owns&&unchanged;
    }
}
