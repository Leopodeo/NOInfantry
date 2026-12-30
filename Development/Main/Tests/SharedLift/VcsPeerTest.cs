using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using Loadout=NuclearOption.SavedMission.Loadout;

[BepInPlugin("leo.vcs.sharedlift","BattleSpace shared AI pickup QA","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    static VcsPeerTest self;
    BepInEx.Configuration.ConfigEntry<int> step;
    Player me;
    Squad primary,guest,third;
    Aircraft ride;
    Pilot pilot;
    bool ready,host,eligible,ordered,first,denied,mapReady,clicked,held,boarding,paired,departed;
    bool conserved=true;
    uint token,request;
    int action,errors,seat;
    float inspect,opened;
    string detail="",feedback="";
    GlobalPosition goal;
    uint[] ids,nets;
    ulong[] owners;

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"Shared pickup action");
        var h=new Harmony("leo.vcs.sharedlift");
        h.Patch(AccessTools.Method(typeof(MapOrderReceipt),"Deliver"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Receipt)));
        // A minimized framework window has no OS focus. Leave the actual
        // transport UI, quoting, seats, controller and aircraft checks intact.
        var focus=new HarmonyMethod(typeof(VcsPeerTest),nameof(Focus));
        h.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:focus);
        h.Patch(AccessTools.Method(typeof(VcsTransport),"Commands"),transpiler:focus);
    }
    static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> code)
    {
        var getter=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in code)
        {
            if(op.Calls(getter)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    static void Receipt(MapOrderReceipt.Result __0)
    {
        if(!self||self.request==0||self.request!=__0.Id)return;
        self.feedback=__0.Text;
        self.denied=__0.Requested==1&&__0.Accepted==0&&__0.Text!=null&&
            __0.Text.Contains("Select your own aircraft");
    }
    static Squad Find(float x,float z)=>Squad.Live.FirstOrDefault(s=>s&&s.Initialized&&s.Vehicle&&
        s.Mode==SquadMode.Ground&&s.Spec.Key=="RIFLE_SQUAD"&&s.AliveCount==6&&
        (s.transform.position.ToGlobalPosition()-new GlobalPosition(x,139,z)).sqrMagnitude<100f);
    static T Field<T>(string name)=>(T)AccessTools.Field(typeof(VcsTransport),name).GetValue(null);
    static void Require(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
    bool Prepare()
    {
        if(!GameManager.GetLocalPlayer<Player>(out me)||!me||!me.HQ||!me.Aircraft||
           !me.Aircraft.IsLanded()||me.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return false;
        host=NetworkManagerNuclearOption.i.Server.Active;
        primary=Find(27899,-19320);guest=Find(27910,-19337);third=Find(27938,-19318);
        if(!primary||!guest||!third||!SquadOwnership.CanCommand(guest,me))return false;
        var teams=new[]{primary,guest,third};
        ids=teams.Select(s=>s.Vehicle.persistentID.Id).ToArray();
        nets=teams.Select(s=>s.Vehicle.NetId).ToArray();
        owners=teams.Select(s=>s.CommandOwner).ToArray();
        if(ids.Contains(0u)||nets.Contains(0u)||ids.Distinct().Count()!=3)return false;
        if(host)foreach(var s in teams)NavigationPolicy.Hold(s);
        return true;
    }
    bool Same(Squad s,int n)=>s&&s.Vehicle&&!s.Vehicle.disabled&&s.Vehicle.persistentID.Id==ids[n]&&
        s.Vehicle.NetId==nets[n]&&s.CommandOwner==owners[n]&&s.AliveCount==6;
    bool Claimed=>ready&&VcsLink.Local==(host?primary:third)&&VcsLink.Assignment(VcsLink.Local)!=0;
    bool Menu=>VcsTransport.Menu&&Field<uint>("quote")!=0&&Field<uint>("pending")==0&&
        Time.unscaledTime>=Field<float>("actionAt")&&
        (int)AccessTools.Method(typeof(VcsTransport),"FindNearest").Invoke(null,new object[]{true})>=0;
    bool Parked=>ride&&!ride.Player&&Transport.GroundSafe(ride)&&(!host||VcsTransport.IdleCabin(ride));
    bool Pair=>first&&ride&&primary.Mode==SquadMode.Carried&&guest.Mode==SquadMode.Carried&&
        primary.CarrierId==ride.persistentID.Id&&guest.CarrierId==primary.CarrierId&&
        Mathf.Abs(guest.SeatOffset-primary.SeatOffset)>=6&&Transport.SeatsUsed(ride)==12&&
        Transport.Carried(ride).Length==2&&third.Mode==SquadMode.Ground&&third.CarrierId==0;
    void Spawn()
    {
        Require(host&&Claimed&&VcsLink.Controller(third)&&!ride,"Expected both live infantry operators");
        var type=Encyclopedia.i.aircraft.First(d=>d&&Transport.IsIbis(d));
        var sets=type.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
        var load=new Loadout(Enumerable.Repeat(Loadout.Mount.Empty,sets.Length).ToList());
        // Start a real empty Ibis after both peers have joined. The stock
        // spawner creates its pilot and the live catalogue must offer it.
        ride=Spawner.i.SpawnAircraft(null,type.unitPrefab,load,.75f,default(LiveryKey),
            new GlobalPosition(27899,275,-20950),Quaternion.identity,Vector3.forward*38f,null,
            me.HQ,"Shared lift",1f,.5f);
        Require(ride&&ride.rb,"Native Ibis spawn failed");
        ride.HQ.Value=me.HQ;
        inspect=Time.time+.55f;
    }
    void Survey()
    {
        if(Time.time<inspect||eligible)return;
        inspect=Time.time+.4f;
        object[] args={ride,primary,me,null,0};
        eligible=(bool)AccessTools.Method(typeof(VcsTransport),"Available").Invoke(null,args)&&
            args[3]==null&&(int)args[4]>=12&&me.HQ.factionUnits.Contains(ride.persistentID)&&
            ride.persistentID.TryGetUnit(out var unit)&&unit==ride;
    }
    void ChooseGoal()
    {
        for(int i=0;i<24;i++)
        {
            float angle=i*2.39996323f;
            var guess=ride.transform.position+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*205f;
            if(!AIAircraftPolicy.TryLandSurface(guess,ride,out var floor)||
               !AIAircraftPolicy.GroundFootprint(ride,floor)||!AIAircraftPolicy.SiteSafe(ride,floor)||
               AIAircraftPolicy.SiteReserved(ride,floor))continue;
            goal=floor.ToGlobalPosition();return;
        }
        throw new InvalidOperationException("No valid onward landing site");
    }
    void ShowMap()
    {
        Require(host&&first&&Claimed&&Parked&&VcsLink.Controller(third),"Expected parked pickup");
        var refused=MapOrderReceipt.Apply(me,MapOrderReceipt.BoardAircraft(
            MapOrderReceipt.NextId(),ride.persistentID.Id,new[]{ids[2]}));
        Require(refused.Requested==1&&refused.Accepted==0&&third.Mode==SquadMode.Ground&&
            !third.F7PickupAircraft&&VcsLink.Controller(third),"Other player's squad was redirected");
        ChooseGoal();
        DynamicMap.i.Maximize();
        opened=Time.unscaledTime;
    }
    void Select()
    {
        if(!DynamicMap.mapMaximized||Time.unscaledTime<opened+.55f||mapReady)return;
        var map=DynamicMap.i;
        map.SetZoomLevel(32f);map.SetMapTarget(ride.GlobalPosition());
        map.UnselectAll();map.SelectIcon(guest.Vehicle);
        mapReady=NativeInfantryPage.Selection(map).SequenceEqual(new[]{guest})&&
            AircraftBoardingOrder.PassengerTarget(me,ride)&&Icon(out _);
    }
    bool Icon(out Vector2 point)
    {
        point=default;
        var lookup=F.Get<Dictionary<Unit,UnitMapIcon>>(DynamicMap.i,"iconLookup");
        if(lookup==null||!lookup.TryGetValue(ride,out var icon)||!icon||!icon.gameObject.activeInHierarchy)return false;
        var canvas=icon.GetComponentInParent<Canvas>();
        var camera=canvas&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
        point=RectTransformUtility.WorldToScreenPoint(camera,icon.transform.position);
        return point.x>=0&&point.y>=0&&point.x<Screen.width&&point.y<Screen.height&&
            !NativeInfantryPage.BlocksScreenPoint(point);
    }
    void Click()
    {
        Require(mapReady&&Icon(out _),"The parked Ibis has no visible native map icon");
        Icon(out var point);
        // Invoke precisely the right-click handler with the live aircraft icon.
        // No replacement of selection, order receipt, authority or movement.
        clicked=AircraftBoardingOrder.NativeBoardClick(DynamicMap.i,point);
        Require(clicked&&guest.Mode==SquadMode.Boarding&&guest.CarrierId==ride.persistentID.Id,
            "The selected squad did not start native walk-in boarding");
        var result=MapOrderReceipt.Apply(me,VcsJourney.Packet(primary,ride,goal));
        held=result.Accepted==0&&result.Text.ToLowerInvariant().Contains("boarding")&&Parked;
        feedback=result.Text;
        DynamicMap.i.Minimize();
    }
    void Execute(int n)
    {
        action=n;
        switch(n)
        {
            case 1:
                var s=host?primary:third;VcsLink.Take(s,VcsRules.Leader(s));break;
            case 2: Spawn();break;
            case 3: VcsTransport.Open();break;
            case 4:
                Require(host&&Menu,"The live transport menu did not offer an aircraft");
                AccessTools.Field(typeof(VcsTransport),"line").SetValue(null,1);
                AccessTools.Method(typeof(VcsTransport),"Choose").Invoke(null,null);break;
            case 5:
                Require(!host&&first&&Claimed&&!AircraftBoardingOrder.PassengerTarget(me,ride),
                    "Expected the other player's parked pickup");
                request=MapOrderReceipt.NextId();
                MapOrderReceipt.Send(MapOrderReceipt.BoardAircraft(request,ride.persistentID.Id,new[]{ids[1]}));break;
            case 6: ShowMap();break;
            case 7: Click();break;
            case 8:
                Require(host&&paired&&Parked&&Pair&&Claimed,"A stable shared cabin is required");
                VcsJourney.Order(goal);break;
        }
    }
    void Observe()
    {
        if(!ready){ready=Prepare();return;}
        if(step.Value!=action)Execute(step.Value);
        if(action==2)Survey();
        if(action==6)Select();
        conserved&=Same(primary,0)&&Same(guest,1)&&Same(third,2);
        if(!ride&&!host&&primary.Mode==SquadMode.Carried&&
           new PersistentID{Id=primary.CarrierId}.TryGetUnit(out var unit))ride=unit as Aircraft;
        if(!ride)return;
        if(host&&VcsTransport.Assigned(ride))ordered=true;
        if(!first&&primary.Mode==SquadMode.Carried&&primary.CarrierId==ride.persistentID.Id&&
           guest.Mode==SquadMode.Ground&&Transport.SeatsUsed(ride)==6&&Parked&&Claimed&&
           (!host||ordered&&!VcsTransport.Assigned(ride)))
        {
            token=VcsLink.Assignment(VcsLink.Local);seat=primary.SeatOffset;
            if(host)pilot=ride.pilots.First(p=>p);
            first=true;
        }
        if(!first)return;
        conserved&=Claimed&&VcsLink.Assignment(VcsLink.Local)==token&&primary.SeatOffset==seat&&
            primary.Mode==SquadMode.Carried&&primary.CarrierId==ride.persistentID.Id&&!ride.Player&&
            third.Mode==SquadMode.Ground&&!third.F7PickupAircraft;
        if(host&&action<8)conserved&=pilot&&pilot.aircraft==ride&&pilot.currentState is PilotParkedState&&
            !VcsAirPolicy.Trip(ride,out _,out _,out _)&&VcsAirPolicy.Pending(ride)==null;
        if(guest.Mode==SquadMode.Boarding&&guest.CarrierId==ride.persistentID.Id)boarding=true;
        if(!paired&&Pair&&Parked)
        {
            if(host)
            {
                var peer=VcsLink.Controller(third);
                Require(peer&&peer!=me&&!VcsTransport.PassengerAllowed(peer,guest)&&
                    VcsTransport.CanOrderPassengers(guest,me)&&VcsTransport.SharesCabin(ride,primary,me),
                    "Passenger command changed during pickup");
                Require(CabinDefense.Controlled(primary)&&!CabinDefense.Controlled(guest)&&
                    primary.Members.All(m=>CabinDefense.Station(m)==null),"Controlled squad is on automatic door duty");
            }
            paired=true;
        }
        if(host&&action==8&&Pair&&pilot&&pilot.aircraft==ride&&VcsAirPolicy.Trip(ride,out var plan,out _,out _)&&
           (plan.Site-goal).sqrMagnitude<4f&&!ride.IsLanded()&&ride.radarAlt>3f)departed=true;
    }
    void Update()
    {
        if(step==null||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception ex){errors++;detail=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"claimed",Claimed},{"eligible",eligible},{"menu",ready&&Menu},{"ordered",ordered},
        {"first",first},{"denied",denied},{"map",mapReady},{"clicked",clicked},{"held",held},{"boarding",boarding},
        {"pair",paired&&Pair},{"departed",departed},{"stable",conserved&&first&&Claimed},{"errors",errors},
        {"detail",detail},{"receipt",feedback},{"action",action},{"primary",primary?primary.Mode.ToString():""},
        {"guest",guest?guest.Mode.ToString():""},{"carrier",ride?ride.persistentID.Id:0u},
        {"pilot",pilot?pilot.currentState?.GetType().Name:""},{"seats",ride?Transport.SeatsUsed(ride):0}};
}
