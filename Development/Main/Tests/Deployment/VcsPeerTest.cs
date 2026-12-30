using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Mirage;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Item=NOInfantry.Squads.VcsDeployment.Item;

// Private NO Agentic probe. No direct calls to the unit spawner, mounting
// logic, assignment acceptance, rank, balance, owner or camera code.
[BepInPlugin("leo.vcs.deploy","VCS deployment test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest running;
    Harmony hooks;
    ConfigEntry<int> step;
    Player local,buyer;
    SavedAirbase friendly,hostile;
    Squad alpha,bravo;
    GroundVehicle bus;
    readonly HashSet<uint> before=new HashSet<uint>();
    uint alphaId,bravoId;
    bool ready,host,selected,teamOwner,busOwner,live,seated,valid,rejected,denied,left,manual,restored;
    bool active,controlled,carrierLoaded,ownerChanged,wasJoined,ownsAll,protectedAfterRelease;
    // Optional FormationPeers and FormationNet scenes. The original deployment
    // scenes don't opt into these hooks or change their shopping cart.
    bool formation,formWatch,formSafe=true,formHold,formResume,formMove,formTravel,formStop;
    bool deniedOrder,localRejection,hostMark,initialBus;
    uint orderId,initialRevision,heldRevision,moveRevision;
    int sent,orders;
    float hullGain,footGain,standOff,footTravel,firstLegGain,endpointError;
    bool firstLegCaptured;
    GlobalPosition firstLeg;
    string firstLegInfo="";
    byte[] holdPacket;
    GlobalPosition mark,hullStart,footStart;
    Player nativeOwner;
    string orderText="";
    int seen,errors,count,carrier,choice,points,price,crew;
    float parkedAt,mapAt,separation;
    ulong owner;
    string reason="",status="",baseName="",identity="";
    static T Read<T>(string field)=>(T)AccessTools.Field(typeof(VcsDeployment),field).GetValue(null);
    static List<Item> Cart=>Read<List<Item>>("cart");
    static bool Stationary(Player player)=>player&&player.HQ&&player.Aircraft&&!player.Aircraft.disabled&&
        player.Aircraft.rb&&player.Aircraft.IsLanded()&&player.Aircraft.rb.linearVelocity.sqrMagnitude<=4f;

    // A headless peer can verify its original aircraft and lease state, never camera placement.
    UnityEngine.Object parkedAircraft;
    bool passengerConfirmed;
    bool Retained=>formation&&left&&Stationary(local)&&local.Aircraft==parkedAircraft&&
        !VcsView.Active&&!VcsLink.Local&&!VcsLink.Pending&&!VcsVehicle.Active&&!VcsVehicle.Pending;
    bool GroupReleased=>Retained&&(GameManager.IsHeadless?passengerConfirmed:seated&&restored);
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        running=this;
        step=Config.Bind("Probe","Step",0,"Private fixture action.");
        hooks=new Harmony("leo.vcs.deploy");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(VcsDeployment),"Commands"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(VcsCommand),"Ready"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(VcsDeployment),"Apply"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(BeforePurchase)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(HostReceipt)));
        hooks.Patch(AccessTools.Method(typeof(SquadNet),"SendAuthenticated"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(RemoteReport)));
        hooks.Patch(AccessTools.Method(typeof(MapOrderReceipt),"Deliver"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(LocalReceipt)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();running=null;}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    // A minimized runner has no foreground window. Leave all menu, map,
    // permission, lease, point, site, mission and placement checks intact.
    static IEnumerable<CodeInstruction> AllowFrameworkKeys(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    // Mission AI may deploy unrelated units between host readiness and the
    // client joining. Compare the sets across this synchronous purchase only.
    static void BeforePurchase(out HashSet<uint> __state)
    {
        __state=new HashSet<uint>(Squad.Live.Where(s=>s&&s.Vehicle).Select(s=>s.Vehicle.persistentID.Id));
    }
    static void HostReceipt(Player __0,INetworkPlayer __1,MapOrderReceipt.Result __result,HashSet<uint> __state)
    {
        var q=running;
        if(!q||!q.ready)return;
        q.status=__result.Text??"";
        if(__result.Accepted==0)
        {
            if(q.status=="Airbase lost or unavailable"&&__1!=null&&!q.valid)
                q.rejected=__state.SetEquals(Squad.Live.Where(s=>s&&s.Vehicle).Select(s=>s.Vehicle.persistentID.Id));
            return;
        }
        q.buyer=__0;
        q.valid=__result.Accepted==2&&__result.Requested==2&&
            (__1==null?__0==q.local:__0!=q.local&&SquadNet.ResolvePlayer(__1)==__0);
        if(q.seen==23&&q.host)
        {
            try{q.CaptureTanks();}
            catch(Exception e){q.errors++;q.reason=e.Message;q.Logger.LogError(e);}
        }
        if(__1!=null)q.identity=__0.SteamID==0?"unassigned":__0.SteamID==q.local.SteamID?"shared":"distinct";
    }
    static void LocalReceipt(MapOrderReceipt.Result __0)
    {
        var q=running;
        if(!q||!q.ready||q.host)return;
        if(q.formation&&q.orderId!=0&&__0.Id==q.orderId)
        {
            q.orderText=__0.Text??"";
            q.orderId=0;
            if(__0.Accepted==2&&__0.Requested==2)q.orders++;
            else q.formSafe=false;
            return;
        }
        if(__0.Text=="Airbase lost or unavailable"&&__0.Accepted==0&&__0.Requested==1)q.rejected=true;
        if(__0.Text=="Formation deployed"&&__0.Accepted==2)q.valid=true;
    }
    // Observe the two IDs and balance reported to the requesting peer.
    // The host does not receive another player's deployment packet.
    static void RemoteReport(byte __1,byte[] __2)
    {
        var q=running;
        if(!q||!q.ready||!q.host||__1!=VcsDeployment.Report||__2==null||__2.Length!=16||__2[5]!=2)return;
        q.alphaId=BitConverter.ToUInt32(__2,8);q.bravoId=BitConverter.ToUInt32(__2,12);q.points=__2[4];
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"step",seen},{"map",DynamicMap.mapMaximized&&mapAt>0&&Time.unscaledTime-mapAt>.55f},
        {"open",VcsDeployment.Open},{"base",baseName},{"carrier",carrier},{"choice",choice},{"cart",count},
        {"dp",points},{"price",price},{"valid",valid},{"rejected",rejected},{"live",live},
        {"owner",teamOwner},{"vehicleOwner",busOwner},{"identity",identity},{"authorized",ownsAll},
        {"loaded",carrierLoaded},{"seated",seated},{"crew",crew},{"active",active},{"controlled",controlled},
        {"denied",denied},{"reserved",protectedAfterRelease},{"charged",price>0&&points==12-price},{"left",left},{"selected",selected},{"manual",manual},{"restored",restored},
        {"separation",separation},{"ownerChanged",ownerChanged},{"errors",errors},{"reason",reason},
        {"forming",formation},{"formWatch",formWatch},{"formSafe",formSafe},{"orders",orders},{"orderText",orderText},
        {"formHold",formHold},{"formResume",formResume},{"formMove",formMove},{"formTravel",formTravel},{"formStop",formStop},
        {"deniedOrder",deniedOrder},{"hullGain",hullGain},{"footGain",footGain},{"standOff",standOff},
        {"footTravel",footTravel},{"endpointError",endpointError},{"firstLeg",firstLegInfo},{"firstLegGain",firstLegGain},
        {"cameraBack",!GameManager.IsHeadless&&restored&&Retained},
        {"passengerConfirmed",passengerConfirmed},{"aircraftRetained",Retained},
        {"tankInitial",tankInitial},{"tankSettled",tankSettled},{"tankGap",tankGap},
        {"tankSamples",tankSamples},{"tankClearance",tankClearance},
        {"status",status},{"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(!running||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    void Observe()
    {
        if(!ready)
        {
            if(!Catalog.Ready||!GameManager.GetLocalPlayer<Player>(out local)||!Stationary(local)||
               local.AircraftSpawnPending||!GameManager.IsHeadless&&!DynamicMap.i)return;
            host=NetworkManagerNuclearOption.i.Server.Active;
            if(parkedAt==0){parkedAt=Time.unscaledTime;return;}
            if(Time.unscaledTime-parkedAt<2f)return;
            var bases=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&!b.Disabled&&b.Airbase&&!b.Airbase.disabled&&
                !b.Airbase.AttachedAirbase&&b.CaptureRange>=60f);
            friendly=bases.Where(b=>b.Airbase.CurrentHQ==local.HQ)
                .OrderBy(b=>(b.Center.ToLocalPosition()-local.Aircraft.transform.position).sqrMagnitude).FirstOrDefault();
            hostile=bases.FirstOrDefault(b=>b.Airbase.CurrentHQ&&b.Airbase.CurrentHQ!=local.HQ);
            if(friendly==null||hostile==null)return;
            foreach(var s in Squad.Live)if(s&&s.Vehicle)before.Add(s.Vehicle.persistentID.Id);
            ready=true;
        }
        if(seen!=step.Value)
        {
            seen=step.Value;
            switch(seen)
            {
                case 1:case 2:
                    DynamicMap.i.Maximize();mapAt=Time.unscaledTime;
                    break;
                case 10:Request(hostile);break;
                case 11:Request(friendly);break;
                case 12:VcsLink.Take(alpha,0);break;
                case 13:
                    bool occupied=host&&VcsLink.Active(alpha,0)&&!VcsLink.Local;
                    VcsLink.Take(alpha,1);
                    denied=occupied&&VcsLink.Active(alpha,0)&&!VcsLink.Local&&!VcsLink.Active(alpha,1);
                    break;
                case 14:VcsLink.Release();break;
                case 15:
                    bool available=host&&buyer!=local&&!VcsLink.Local&&!VcsLink.Active(alpha,0)&&!VcsLink.Active(alpha,1);
                    VcsLink.Take(alpha,0);
                    protectedAfterRelease=available&&!VcsLink.Local&&!VcsLink.Active(alpha,0)&&
                        !SquadOwnership.CanCommand(alpha,local)&&!SquadOwnership.CanCommand(bravo,local)&&
                        !SquadOwnership.CanCollect(alpha,local)&&!VcsVehicle.Eligible(bus)&&
                        SquadOwnership.CanCommand(alpha,buyer)&&SquadOwnership.CanCommand(bravo,buyer);
                    break;
                case 16:EnableFormation();break;
                case 17:BeginGroupWatch();break;
                case 18:case 19:case 20:case 22:SendGroup();break;
                case 21:RejectHostOrder();break;
                case 23:BuyTanks();break;
            }
        }
        if(seen==23){ObserveTanks();return;}
        if(VcsDeployment.Open)
        {
            var site=Read<SavedAirbase>("site");
            baseName=site?.DisplayName??site?.UniqueName??"";
            choice=Read<int>("selected");carrier=Read<int>("carrier");
            status=Read<string>("status")??"";count=Cart.Count;
            price=Cart.Sum(item=>item.Cost(local.PlayerRank));
        }
        if(alphaId==0)
        {
            var ids=Read<List<uint>>("group");
            if(ids.Count!=2)return;
            alphaId=ids[0];bravoId=ids[1];points=Read<int>("points");
        }
        if(!buyer&&!host)buyer=local;
        if(!buyer)return;
        if(!alpha)alpha=Find(alphaId);
        if(!bravo)bravo=Find(bravoId);
        if(!alpha||!bravo||!alpha.Initialized||!bravo.Initialized)return;
        if(!bus&&new PersistentID{Id=alpha.CarrierId}.TryGetUnit(out var unit))bus=unit as GroundVehicle;
        if(!bus)return;
        if(!live)
        {
            if(before.Contains(alphaId)||before.Contains(bravoId)||alphaId==bravoId||alpha.Spec.Key!="RIFLE_SQUAD"||
               bravo.Spec.Key!="AT_SQUAD"||alpha.AliveCount!=6||bravo.AliveCount!=4||bravo.Mode!=SquadMode.Ground||
               alpha.Vehicle.HQ.Value!=buyer.HQ||bravo.Vehicle.HQ.Value!=buyer.HQ||bus.HQ.Value!=buyer.HQ)return;
            live=true;
        }
        separation=(bus.transform.position-bravo.transform.position).magnitude;
        teamOwner=alpha.CommandOwner==buyer.SteamID&&bravo.CommandOwner==buyer.SteamID;
        if(teamOwner&&!ownsAll){owner=alpha.CommandOwner;ownsAll=SquadOwnership.CanCommand(alpha,buyer)&&SquadOwnership.CanCommand(bravo,buyer);}
        if(ownsAll)ownerChanged|=alpha.CommandOwner!=owner||bravo.CommandOwner!=owner;
        if(identity.Length==0)identity=buyer.SteamID==0?"unassigned":"local";
        if(host)
        {
            var owners=(Dictionary<GroundVehicle,Player>)AccessTools.Field(typeof(VcsVehicle),"owners").GetValue(null);
            busOwner=owners.TryGetValue(bus,out var ownerPlayer)&&ownerPlayer==buyer;
        }
        carrierLoaded=alpha.Mode==SquadMode.Carried&&bus.definition.jsonKey==(formation?"AFV8_APC":"Truck2-MRAP")&&
            alpha.CarrierId==bus.persistentID.Id&&GroundTransport.Passenger(bus)==alpha&&GroundTransport.Capacity(bus.definition)>=alpha.AliveCount;
        active=VcsLink.Active(alpha,0);
        controlled=VcsLink.Local==alpha&&VcsLink.Index==0;
        wasJoined|=active;
        passengerConfirmed|=formation&&controlled&&active&&carrierLoaded&&alpha.AliveCount==6&&
            bus&&teamOwner;
        if(controlled&&VcsView.Active&&VcsView.Seated&&VcsView.Camera)
        {
            var bay=bus.transform.Find("VCS passenger view");
            if(bay&&bay.gameObject.activeInHierarchy)
            {
                crew=0;
                foreach(Transform child in bay)
                    if(child.gameObject.activeInHierarchy&&child.name!="Passenger deck"&&child.name!="Aft closure"&&child.name!="Bay lamp")crew++;
                seated=crew==5&&bay.Find("Passenger deck")&&Vector3.Distance(bus.transform.position,VcsView.Camera.transform.position)<10;
            }
        }
        if(wasJoined&&carrierLoaded&&!active&&!VcsLink.Local&&!VcsView.Active&&
           !alpha.Members.Any(m=>VcsMotor.Driver(m)!=null)&&!VcsVehicle.Active)
        {
            left=true;
            if(!GameManager.IsHeadless)
            {
                var camera=CameraStateManager.i;
                restored=camera&&camera.followingUnit==local.Aircraft&&
                    (camera.currentState==camera.cockpitState||camera.currentState==camera.chaseState)&&
                    !bus.transform.Find("VCS passenger view");
            }
        }
        if(seen==2&&!selected&&DynamicMap.mapMaximized&&Time.unscaledTime-mapAt>.55f)
        {
            selected=NativeInfantryPage.Selection(DynamicMap.i).Contains(bravo);
        }
        if(selected&&VcsLink.Local==bravo&&VcsView.Active&&!VcsView.Seated&&VcsLink.Index==VcsRules.Leader(bravo)&&
           VcsMotor.Driver(bravo.Members[VcsLink.Index])!=null&&!DynamicMap.mapMaximized)
        {manual=true;restored=false;}
        if(formation)
        {
            if(!initialBus){nativeOwner=bus.Networkowner;initialBus=true;}
            formSafe&=bus.Networkowner==nativeOwner&&(!host||busOwner)&&!ownerChanged;
            if(formWatch)ObserveGroup();
        }
    }
    static void Require(bool ok,string reason)
    {if(!ok)throw new InvalidOperationException(reason);}
    static float Distance(Vector3 a,Vector3 b)
    {var d=a-b;d.y=0;return d.magnitude;}
    static float Distance(GlobalPosition a,GlobalPosition b)=>Distance(a.ToLocalPosition(),b.ToLocalPosition());
    // Step 23 buys both MBT variants through the normal host-side order path.
    // Sample on receipt, before a physics tick could hide a buried initial pose.
    readonly GroundVehicle[] tanks=new GroundVehicle[2];
    bool tankInitial,tankSettled;
    float tankStart,tankGap=100,tankClearance=100;
    int tankSamples;
    void BuyTanks()
    {
        Require(host&&Read<uint>("pending")==0&&Stationary(local),"Host pilot not ready");
        var cart=Cart;cart.Clear();
        cart.Add(new Item{Team=255,Seat=0});
        cart.Add(new Item{Team=255,Seat=1});
        price=cart.Sum(item=>item.Cost(local.PlayerRank));
        AccessTools.Field(typeof(VcsDeployment),"join").SetValue(null,false);
        AccessTools.Field(typeof(VcsDeployment),"site").SetValue(null,friendly);
        AccessTools.Method(typeof(VcsDeployment),"Send").Invoke(null,null);
    }
    static float Height(Vector3 p,Vector3 up)
    {
        Require(Physics.Raycast(p+up*4,-up,out var hit,16f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore),
            "No ground under tank");
        return Vector3.Dot(p-hit.point,up);
    }
    void CaptureTanks()
    {
        var ids=Read<List<uint>>("group");
        points=Read<int>("points");
        Require(valid&&buyer==local&&ids.Count==2&&ids[0]!=ids[1]&&points==12-price,"Tank purchase receipt mismatch");
        var owners=(Dictionary<GroundVehicle,Player>)AccessTools.Field(typeof(VcsVehicle),"owners").GetValue(null);
        for(int i=0;i<2;i++)
        {
            Require(new PersistentID{Id=ids[i]}.TryGetUnit(out var unit),"Tank ID not registered");
            var tank=tanks[i]=unit as GroundVehicle;
            Require(tank&&!tank.disabled&&tank.definition.jsonKey==(i==0?"MBT1":"MBT"),"Wrong deployed tank");
            Require(owners.TryGetValue(tank,out var player)&&player==buyer&&tank.HQ.Value==buyer.HQ,"Tank owner mismatch");
            var def=(VehicleDefinition)tank.definition;
            var t=tank.transform;
            float clearance=Height(t.position,t.up);
            float gap=clearance-def.spawnOffset.y;
            // Independent support rays through the running gear and pivot.
            for(int j=-1;j<=1;j+=2)for(int k=-1;k<=1;k+=2)
            {
                var point=t.position+t.right*(j*.42f*def.width)+t.forward*(k*.38f*def.length);
                gap=Mathf.Min(gap,Height(point,t.up)-def.spawnOffset.y);
            }
            Logger.LogInfo($"TANK_SPAWN {def.jsonKey} native={def.spawnOffset.y:F3} height={clearance:F3} minimumGap={gap:F3}");
            Require(clearance>def.spawnOffset.y+.025f&&clearance<=def.spawnOffset.y+.47f&&gap>=-.03f,
                "Buried or floating tank at spawn: "+def.jsonKey);
            tankGap=Mathf.Min(tankGap,gap);
        }
        separation=Distance(tanks[0].transform.position,tanks[1].transform.position);
        Require(separation>=24f,"Tank formation overlaps");
        tankStart=Time.time;tankInitial=true;busOwner=true;
    }
    void ObserveTanks()
    {
        if(!tankInitial||tankSettled)return;
        foreach(var tank in tanks)
        {
            Require(tank&&!tank.disabled&&tank.rb,"Tank lost during settling");
            var t=tank.transform;
            float clearance=Height(t.position,t.up);
            tankClearance=Mathf.Min(tankClearance,clearance);
            Require(t.up.y>.8f&&clearance>0&&clearance>=tank.definition.spawnOffset.y*.5f,
                "Tank pivot sank below safe clearance after deployment");
        }
        tankSamples++;
        if(Time.time-tankStart<7f)return;
        foreach(var tank in tanks)
        {
            float clearance=Height(tank.transform.position,tank.transform.up);
            Logger.LogInfo($"TANK_SETTLED {tank.definition.jsonKey} height={clearance:F3} minimum={tankClearance:F3} checks={tankSamples}");
            Require(clearance<tank.definition.spawnOffset.y+.6f,"Tank did not settle");
        }
        tankSettled=true;
    }

    void EnableFormation()
    {
        Require(!formation&&!live&&Stationary(local),"Prepare the formation before purchase");
        parkedAircraft=local.Aircraft;
        var apply=AccessTools.Method(typeof(VcsDeployment),"ApplyGroup");
        Require(apply!=null&&AccessTools.Method(typeof(VcsDeployment),"SendFormation")!=null,"Missing mixed formation support");
        if(host)hooks.Patch(apply,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(GroupResult)));
        formation=true;
    }
    void BeginGroupWatch()
    {
        Require(formation&&live&&left&&carrierLoaded&&Stationary(local)&&!VcsLink.Local&&!VcsVehicle.Active&&
            (host?protectedAfterRelease:GroupReleased),"Release Alpha and restore the aircraft before group orders");
        Require(!host||bus.IsServer&&alpha.Server&&bravo.Server&&busOwner&&local!=buyer,"Unexpected formation authority");
        initialRevision=bravo.GroundOrderRevision;
        formWatch=true;
    }
    static byte Operation(int index)=>index==1?(byte)1:index==2?(byte)2:(byte)0;
    void StartTravel(GlobalPosition point)
    {
        mark=point;hullStart=bus.transform.position.ToGlobalPosition();footStart=bravo.transform.position.ToGlobalPosition();
        Logger.LogInfo($"Mixed order APC {bus.persistentID.Id} with {alphaId} + foot {bravoId}, target {mark}");
    }
    // The host follows NOInfantry's road connector or first steer point.
    // Closing on that point can increase the distance to the final mark.
    // Read the same waypoint as GroundMovement without advancing the agent.
    void ObserveTravel(bool routed)
    {
        var here=bravo.transform.position.ToGlobalPosition();
        hullGain=Distance(hullStart,mark)-Distance(bus.transform.position,mark.ToLocalPosition());
        footGain=Distance(footStart,mark)-Distance(here,mark);
        footTravel=Distance(footStart,here);
        if(formTravel||!routed||!bravo.ManualDestination||bravo.AutonomousObjectives||MapRoutes.Count(bravo)!=1)return;
        endpointError=Distance(MapRoutes.Pending(bravo)[0],mark);
        if(host)
        {
            if(bravo.GroundOrderRevision!=moveRevision)return;
            endpointError=Mathf.Max(endpointError,Distance(bravo.Destination,mark));
            // Wait for the first steering tick rather than capturing the
            // pre-steering fallback of the final destination.
            if(!firstLegCaptured&&footTravel>.1f)
            {
                firstLeg=bravo.Route?.Waypoint(bravo)??bravo.Destination;
                firstLegCaptured=true;
                firstLegInfo=$"{firstLeg} / {bravo.Route?.Outcome??"direct"}";
                Logger.LogInfo($"Formation foot start {footStart}, first leg {firstLegInfo}, endpoint {bravo.Destination}");
            }
            if(!firstLegCaptured)return;
            firstLegGain=Mathf.Max(firstLegGain,Distance(footStart,firstLeg)-Distance(here,firstLeg));
        }
        // The network mirror carries the manual destination and positions.
        // Only the authoritative host has a live pathfinding agent.
        formTravel=endpointError<2f&&hullGain>4f&&footTravel>3f&&(!host||firstLegGain>3f);
    }
    // Observe the actual host dispatcher after both the native squad order
    // and the independent AI vehicle command have been processed.
    static void GroupResult(Player __0,INetworkPlayer __1,byte[] __2,MapOrderReceipt.Result __result)
    {
        var q=running;
        if(!q||!q.host||!q.formWatch)return;
        q.orderText=__result.Text??"";
        if(__1==null)
        {
            q.localRejection=__0==q.local&&__0!=q.buyer&&__result.Requested==2&&__result.Accepted==0;
            return;
        }
        bool routed=__0==q.buyer&&SquadNet.ResolvePlayer(__1)==q.buyer&&__2!=null&&__2.Length==35&&
            __2[5]==Operation(q.orders)&&__2[6]==2&&BitConverter.ToUInt32(__2,19)==q.alphaId&&
            BitConverter.ToUInt32(__2,23)==q.bus.persistentID.Id&&BitConverter.ToUInt32(__2,27)==q.bravoId&&
            BitConverter.ToUInt32(__2,31)==0&&__result.Id==BitConverter.ToUInt32(__2,0);
        q.Logger.LogInfo($"Formation receipt {__result.Id} routed={routed} result={q.orderText}");
        if(!routed||__result.Requested!=2||__result.Accepted!=2){q.formSafe=false;return;}
        if(q.orders==0)q.holdPacket=(byte[])__2.Clone();
        if(q.orders==2)
        {
            q.StartTravel(new GlobalPosition(BitConverter.ToSingle(__2,7),BitConverter.ToSingle(__2,11),BitConverter.ToSingle(__2,15)));
            q.hostMark=true;
        }
        q.orders++;
    }

    // Choose a clear, reachable patch of level ground ahead of the live APC.
    // Only the mark goes to the mod. Its own placement and separation rules
    // decide where the carrier and the dismounted squad should finish.
    GlobalPosition OpenMark()
    {
        var origin=bus.transform.position;
        var nose=Vector3.ProjectOnPlane(bus.transform.forward,Vector3.up).normalized;
        Require(nose.sqrMagnitude>.9f,"Invalid APC heading");
        foreach(float reach in new[]{116f,94f,142f})
        for(int k=0;k<16;k++)
        {
            var axis=Quaternion.Euler(0,((k+1)/2)*(k%2==0?-22.5f:22.5f),0)*nose;
            var side=Vector3.Cross(Vector3.up,axis);
            if(Distance(origin+axis*reach,bravo.transform.position)<60)continue;
            bool clear=true;var target=default(GlobalPosition);
            for(int i=1;i<=12&&clear;i++)
            {
                var sample=origin+axis*(reach*i/12);
                if(!SquadCommandUI.TryMapGround(sample.ToGlobalPosition(),out target)||
                    Mathf.Abs(target.ToLocalPosition().y-origin.y)>6||
                    !WalkSurface.GroundNear(target.ToLocalPosition(),bus,bus,.04f,1f,1f,out var foot)||
                    !WalkSurface.Free(foot,bus,bus)||!WalkSurface.Free(foot+side*2,bus,bus)||
                    !WalkSurface.Free(foot-side*2,bus,bus))clear=false;
            }
            if(clear)return target;
        }
        throw new InvalidOperationException("No suitable native map mark near this APC");
    }
    void SendGroup()
    {
        Require(!host&&formWatch&&formSafe&&sent==orders&&orderId==0&&
            seen==(sent==3?22:18+sent)&&Read<List<uint>>("group").SequenceEqual(new[]{alphaId,bravoId}),
            "The original mixed selection or its previous acknowledgement is missing");
        byte operation=Operation(sent);
        if(operation==2)StartTravel(OpenMark());
        var send=AccessTools.Method(typeof(VcsDeployment),"SendFormation");
        Require((bool)send.Invoke(null,new object[]{local,operation,operation==2?mark:default(GlobalPosition),false}),
            "The formation writer refused this order");
        orderId=(uint)AccessTools.Field(typeof(VcsOrders),"pending").GetValue(null);
        Require(orderId!=0,"Expected a remote formation receipt");
        sent++;
    }
    void ObserveGroup()
    {
        formSafe&=carrierLoaded&&alpha.AliveCount==6&&bravo.AliveCount==4&&bravo.Mode==SquadMode.Ground&&
            teamOwner&&SquadOwnership.CanCommand(alpha,buyer)&&SquadOwnership.CanCommand(bravo,buyer)&&
            !VcsVehicle.Active&&!ModCompatibility.PlayerDriving(bus)&&!VcsLink.Local&&!VcsView.Active&&
            VcsLink.Assignment(alpha)==0&&VcsLink.Assignment(bravo)==0&&Stationary(local)&&
            alpha.Members.All(m=>VcsMotor.Driver(m)==null)&&bravo.Members.All(m=>VcsMotor.Driver(m)==null)&&
            (host?protectedAfterRelease&&!SquadOwnership.CanCommand(alpha,local)&&!SquadOwnership.CanCommand(bravo,local):
                GroupReleased&&Read<List<uint>>("group").SequenceEqual(new[]{alphaId,bravoId}));
        Require(formSafe,"Formation lost AI, membership, command authority, camera or order acknowledgement");
        bool routed=host?bravo.HasDestination:bravo.RemoteHasDestination;
        bool footHalted=!bravo.AutonomousObjectives&&!bravo.ManualDestination&&!routed&&MapRoutes.Count(bravo)==0;
        // The server owns the vehicle's hold flag. Use the client-side squad
        // snapshot, route mirror and independent physical motion as evidence.
        if(orders==1&&footHalted&&(!host||bus.GetHoldOrderedByPlayer()&&bravo.GroundOrderRevision!=initialRevision))
        {
            formHold=true;heldRevision=bravo.GroundOrderRevision;
        }
        if(orders==2&&formHold&&bravo.AutonomousObjectives&&(!host||!bus.GetHoldOrderedByPlayer()))formResume=true;
        if(orders==3&&formResume)
        {
            if(!formMove&&routed&&bravo.ManualDestination&&!bravo.AutonomousObjectives&&MapRoutes.Count(bravo)==1)
            {
                var footGoal=MapRoutes.Pending(bravo)[0];
                bool sentToMark=Distance(footGoal,mark)<2f;
                if(host)
                {
                    var drive=bus.UnitCommand.GetCommandCached();
                    standOff=Distance(drive.position,footGoal);
                    sentToMark&=hostMark&&drive.player==buyer&&drive.FromPlayer&&!drive.isUnitGroupCommand&&
                        Distance(drive.position,bus.GetDestination())<2f&&standOff>=34f&&standOff<=50f&&
                        !bus.GetHoldOrderedByPlayer()&&bravo.GroundOrderRevision!=heldRevision&&
                        Distance(bravo.Destination,mark)<2f;
                    if(sentToMark)moveRevision=bravo.GroundOrderRevision;
                }
                formMove=sentToMark;
            }
            if(formMove)ObserveTravel(routed);
        }
        if(orders==4&&formTravel&&footHalted&&(!host||deniedOrder&&bus.GetHoldOrderedByPlayer()&&
            bus.rb&&Vector3.ProjectOnPlane(bus.rb.linearVelocity,Vector3.up).sqrMagnitude<.49f))formStop=true;
    }
    void RejectHostOrder()
    {
        Require(host&&formWatch&&formMove&&orders==3&&holdPacket!=null&&MapRoutes.Count(bravo)==1&&
            !bus.GetHoldOrderedByPlayer()&&bravo.ManualDestination,"Expected both active movement orders");
        // The host has no rights to the buyer's selection. Reuse its exact
        // valid HOLD payload with a fresh local ID to exercise the receiver
        // rather than merely testing the client selection filter.
        var localHold=(byte[])holdPacket.Clone();
        uint id=MapOrderReceipt.NextId();
        while(id==BitConverter.ToUInt32(holdPacket,0))id=MapOrderReceipt.NextId();
        Buffer.BlockCopy(BitConverter.GetBytes(id),0,localHold,0,4);
        var destination=bus.GetDestination();
        var route=MapRoutes.Pending(bravo);
        uint revision=bravo.GroundOrderRevision;
        var r=MapOrderReceipt.Apply(local,localHold);
        deniedOrder=localRejection&&r.Id==id&&r.Accepted==0&&r.Requested==2&&!bus.GetHoldOrderedByPlayer()&&
            bus.GetDestination()==destination&&bus.UnitCommand.GetCommandCached().player==buyer&&
            bravo.GroundOrderRevision==revision&&bravo.ManualDestination&&route.SequenceEqual(MapRoutes.Pending(bravo));
        Require(deniedOrder,"Unauthorized host request affected a route or failed to reach the group validator");
    }
    static Squad Find(uint id)=>new PersistentID{Id=id}.TryGetUnit(out var u)&&u?u.GetComponent<Squad>():null;

    // The paired scenarios skip the shop UI. Supply the two menu choices
    // and call the normal writer. Never assign a balance, report, ID or owner.
    void Request(SavedAirbase site)
    {
        if(host||Read<uint>("pending")!=0)throw new InvalidOperationException("Client order already pending");
        var cart=Cart;cart.Clear();
        cart.Add(new Item{Team=0,Carrier=(byte)(formation?2:1)});
        cart.Add(new Item{Team=1});
        if(formation)AccessTools.Field(typeof(VcsDeployment),"join").SetValue(null,false);
        price=cart.Sum(item=>item.Cost(local.PlayerRank));
        AccessTools.Field(typeof(VcsDeployment),"site").SetValue(null,site);
        AccessTools.Method(typeof(VcsDeployment),"Send").Invoke(null,null);
    }
}
