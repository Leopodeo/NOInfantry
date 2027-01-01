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
using TMPro;
using UnityEngine;

// Local NO Agentic fixture only. No replacement driver, service, network or
// navigation behavior. A parked tank starts with a partially expended gun.
[BepInPlugin("leo.vcs.service","VCS private logistics probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static object Call(string method,params object[] args)=>AccessTools.Method(V,method).Invoke(null,args);
    static T Field<T>(string field)=>(T)AccessTools.Field(V,field).GetValue(null);
    static T Get<T>(object source,string field)=>(T)AccessTools.Field(source.GetType(),field).GetValue(source);
    static T Prop<T>(object source,string property)=>(T)AccessTools.Property(source.GetType(),property).GetValue(source);
    static object Seat=>Field<object>("mine");
    static object Profile=>Field<object>("systems");
    static VehicleIntent Intent=>Get<VehicleIntent>(Seat,"Input");
    static bool Available(int action)=>(bool)Call("Available",action);
    static bool Service=>(bool)AccessTools.Property(V,"ServicePage").GetValue(null);
    static bool Armed=>Prop<bool>(Profile,"ArmedService");
    static uint Selection=>Get<uint>(Profile,"SelectedId");
    static bool Contains(GroundVehicle v)=>Get<IList>(Profile,"Nearby").Cast<object>().Any(hit=>Get<Unit>(hit,"Unit")==v);
    static void Check(bool good,string message){if(!good)throw new InvalidOperationException(message);}

    ConfigEntry<int> mode,ack;
    readonly Stack<IEnumerator> tasks=new Stack<IEnumerator>();
    GroundVehicle truck,primary,second;
    GlobalPosition start;
    Player pilot,owner;
    Aircraft plane;
    Rearmer rig;
    WeaponStation gun;
    Harmony hooks;
    GameObject profiler;
    bool ready,running,done,parked,server,identified,observed,manual,listed,cycled,disarmed,confirmed,ordered;
    bool moved,inRange,rearmed,cleared,released,unchanged=true;
    int errors,faults,pressed,photos,full,initial,events,reports;
    string stage="Parking",error="",photo="";
    float settled,stock,travel;
    bool Operator=>mode.Value!=2;
    bool Complete=>done&&errors==0&&faults==0&&unchanged&&parked&&manual&&moved&&inRange&&
        rearmed&&cleared&&released&&(!server||ordered&&events>0)&&(!Operator||listed&&cycled&&disarmed&&confirmed)&&
        (server||reports>0);
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"stage",stage},{"done",done},{"complete",Complete},{"errors",errors},{"faults",faults},
        {"error",error},{"photo",photo},{"photos",photos},{"manual",manual},{"listed",listed},{"cycled",cycled},
        {"disarmed",disarmed},{"confirmed",confirmed},{"ordered",ordered},{"pressed",pressed},{"reports",reports},
        {"moved",moved},{"metres",travel},{"inRange",inRange},{"rearmed",rearmed},{"cleared",cleared},
        {"released",released},{"unchanged",unchanged},{"parked",parked},{"events",events},
        {"stock",stock},{"remaining",rig?rig.Capacity:0},{"initial",initial},{"full",full},{"current",gun?.Ammo??0},
        {"depleted",observed},{"primaryQueued",Queued(primary)},{"alternateQueued",Queued(second)},
        {"truck",truck?truck.persistentID.Id:0},{"tank",primary?primary.persistentID.Id:0}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        mode=Config.Bind("Probe","Mode",0,"1 single player, 2 paired host, 3 paired remote driver.");
        ack=Config.Bind("Probe","Ack",0,"Last completed screenshot.");
        hooks=new Harmony("leo.vcs.service");
        foreach(var method in new[]{"Commands","ReadControls","ConsoleInput","CursorPoint"})
            hooks.Patch(AccessTools.Method(V,method),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        Application.logMessageReceived+=Log;
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=Log;
        if(rig&&server)rig.OnRearmProcessed-=Processed;
        if(profiler)profiler.SetActive(true);
        hooks?.UnpatchSelf();
    }
    void Log(string text,string trace,LogType kind)
    {
        if(!running||kind==LogType.Warning||kind==LogType.Log)return;
        if(faults++==0&&error.Length==0)error=stage+" "+text.Substring(0,Math.Min(120,text.Length));
    }
    void Processed(RearmerEventArgs result)
    {
        if(result.RearmedUnit!=primary)return;
        events++;
        Logger.LogInfo($"SERVICE native rearm event {primary.persistentID.Id} missing={result.Shortfall} stock={result.CapacityProportion}");
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static Vector3 pixel=new Vector3(-50,-50);
    static bool click;
    static Vector3 Pointer()=>pixel;
    static bool Down(int key)=>key==0&&click;
    // Allow a background or headless test driver to leave the console open
    // while waiting for the host. No change to device state or other readers.
    static IEnumerable<CodeInstruction> IsolatedInput(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var headless=AccessTools.Field(typeof(GameManager),"IsHeadless");
        var pos=AccessTools.PropertyGetter(typeof(Input),"mousePosition");
        var press=AccessTools.Method(typeof(Input),"GetMouseButtonDown");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.opcode==OpCodes.Ldsfld&&Equals(op.operand,headless)){op.opcode=OpCodes.Ldc_I4_0;op.operand=null;}
            else if(op.Calls(pos))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Pointer));
            else if(op.Calls(press))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Down));
            yield return op;
        }
    }
    void Press(int action)
    {
        Check(VcsVehicle.ConsoleOpen&&Available(action),"Key unavailable "+action+" "+Vcs.Notice);
        if(GameManager.IsHeadless)Call("PressSwitch",action);
        else
        {
            int index=Field<int[]>("keyRows")[action];
            var cap=Field<Transform[]>("cabParts")[index];
            var camera=VcsView.Camera;
            Check(camera&&cap&&Field<float>("transition")>.98f,"Console not focused");
            var p=camera.WorldToScreenPoint(cap.position);
            Check(p.z>0&&p.x>=0&&p.x<Screen.width&&p.y>=0&&p.y<Screen.height&&
                (int)Call("HardwareIndex",p)==action,"Wrong hardware projection "+index);
            pixel=p;click=true;
            try{Call("ConsoleInput");}
            finally{click=false;pixel=new Vector3(-50,-50);}
            Check(Field<int>("cabPressed")==index,"Key did not actuate "+index);
        }
        pressed++;
    }
    bool Visible(params string[] labels)
    {
        if(GameManager.IsHeadless)return true;
        var glass=Field<RectTransform>("workGlass");
        if(!glass||!glass.gameObject.activeInHierarchy)return false;
        var lines=glass.GetComponentsInChildren<TextMeshProUGUI>(false).Where(t=>t.isActiveAndEnabled&&!t.isTextTruncated).Select(t=>t.text).ToList();
        return labels.All(x=>lines.Contains(x))&&!lines.Any(x=>x.Contains("#"));
    }
    IEnumerator Until(Func<bool> condition,string note,float limit=8)
    {
        float end=Time.unscaledTime+limit;
        while(!condition())
        {
            Check(Time.unscaledTime<end,"Timeout "+note+" notice="+Vcs.Notice);
            yield return null;
        }
    }
    IEnumerator Capture(string label)
    {
        if(mode.Value!=1)yield break;
        yield return null;yield return null;
        photo=label;yield return Until(()=>ack.Value==photos+1,"screenshot "+label,25);
        photos++;photo="";
    }

    GroundVehicle Spawn(string key,string name,GlobalPosition origin)
    {
        var d=Encyclopedia.i.vehicles.Single(x=>x&&x.jsonKey==key);
        var vehicle=Spawner.i.SpawnVehicle(d.unitPrefab,origin,Quaternion.Euler(0,90,0),Vector3.zero,pilot.HQ,name,1f,true,null);
        Check(vehicle&&vehicle.IsServer,key+" spawn");
        return vehicle;
    }
    void SpawnFleet()
    {
        truck=Spawn("Truck2-M","Service_Truck",new GlobalPosition(27914,139,-19320));
        rig=truck.GetComponentInChildren<Rearmer>(true);
        Check(rig&&rig.Range>0&&rig.Range<2750,"Truck stock service radius unavailable");
        // Start just outside the fitted radius. Use real paved or dry terrain.
        float span=Mathf.Max(82,rig.Range+56);
        var origin=new GlobalPosition(27914,139,-19320);
        for(int i=0;i<12;i++)
        {
            var axis=Quaternion.Euler(0,(i+1)/2*(i%2==0?-30f:30f),0)*Vector3.right;
            var other=origin+axis*(span+33)+Vector3.Cross(axis,Vector3.up)*32;
            if(!SquadCommandUI.TryMapGround(origin+axis*span,out var a)||!SquadCommandUI.TryMapGround(other,out var b)||
                Mathf.Abs((a-origin).y)>span*.1f||Mathf.Abs((b-origin).y)>span*.1f)continue;
            primary=Spawn("MBT1","Service_Primary",a);
            second=Spawn("MBT","Service_Alternate",b);
            break;
        }
        Check(primary&&second,"No dry staging lane");
        rig.OnRearmProcessed+=Processed;
    }
    bool FindFleet()
    {
        if(!server)
        {
            foreach(var u in UnityEngine.Object.FindObjectsOfType<GroundVehicle>())
            {
                if(!u||!u.definition||u.disabled||u.NetworkHQ!=pilot.HQ)continue;
                switch(u.definition.jsonKey)
                {
                    case "Truck2-M": truck=u;break;
                    case "MBT1": primary=u;break;
                    case "MBT": second=u;break;
                }
            }
            if(truck)rig=truck.GetComponentInChildren<Rearmer>(true);
        }
        return rig&&truck&&primary&&second&&truck.NetId!=0&&primary.NetId!=0&&second.NetId!=0&&
            truck.NetworkHQ==pilot.HQ&&primary.NetworkHQ==pilot.HQ&&second.NetworkHQ==pilot.HQ&&
            truck.rb&&truck.rb.linearVelocity.sqrMagnitude<=1&&VcsVehicle.Eligible(truck)&&
            primary.weaponStations!=null&&second.weaponStations!=null&&
            primary.weaponStations.Count>0&&second.weaponStations.Count>0;
    }
    static bool Stationary(GroundVehicle v)=>!v.disabled&&v.speed<=1&&v.radarAlt<=1;
    static WeaponStation Station(GroundVehicle v)
    {
        var gun=v.weaponStations.FirstOrDefault(x=>x!=null&&!x.Cargo&&x.WeaponInfo&&x.WeaponInfo.costPerRound>0&&
            !x.WeaponInfo.nuclear&&x.FullAmmo>=4&&x.Weapons.Any(w=>w is Gun));
        Check(gun!=null,"Missing priced gun on "+v.definition.jsonKey);
        return gun;
    }
    void Deplete(GroundVehicle v)
    {
        Check(!pilot.HQ.RearmMissionController.TryGetRearmer(v,out _),"Fixture inside another supply radius");
        var station=Station(v);
        Check(station.GetAmmoTotal()==station.FullAmmo,"Expected a full new weapon");
        // Match the native ModifyUnitOutcome.ApplyModifications sequence.
        // This particular RPC sends to remote clients only. The authoritative
        // station must change first, even in a single-player listen server.
        const float fraction=.65f;
        station.SetAmmoLevel(fraction);
        v.RpcSetStationAmmoLevel(checked((byte)v.weaponStations.IndexOf(station)),fraction);
        int remaining=station.GetAmmoTotal();
        Check(remaining>0&&remaining<station.FullAmmo&&station.Ammo==remaining&&v.GetAmmoValue().Missing>0,
            $"No real expenditure on #{v.persistentID.Id}: inventory={station.Ammo} gun={remaining}/{station.FullAmmo}");
        v.RequestRearm();
        Check(v.HasRequestedRearm&&Queued(v),"Native rearm request rejected for #"+v.persistentID.Id);
        Logger.LogInfo($"SERVICE request #{v.persistentID.Id} gun={remaining}/{station.FullAmmo} missing={v.GetAmmoValue().Missing} "+
            $"distance={(v.GlobalPosition()-rig.GetPosition()).magnitude} range={rig.Range}");
    }
    bool Queued(GroundVehicle v)=>v&&pilot&&pilot.HQ&&pilot.HQ.RearmMissionController&&
        pilot.HQ.RearmMissionController.UnitsNeedingRearm.Contains(v);
    bool RequestsReady()=>primary.GetAmmoValue().Missing>0&&second.GetAmmoValue().Missing>0&&
        Queued(primary)&&Queued(second)&&gun.GetAmmoTotal()<full;
    void OpenService()
    {
        for(int j=0;j<Get<string[]>(Profile,"Pages").Length;j++)
        {
            Press(2);
            if(Service)return;
        }
        throw new InvalidOperationException("No service page installed");
    }
    void SelectPrimary()
    {
        int count=Get<IList>(Profile,"Nearby").Count;
        for(int i=0;i<count&&Selection!=primary.persistentID.Id;i++)Press(6);
        Check(Selection==primary.persistentID.Id,"Main request not selectable");
    }
    IEnumerator Dispatch()
    {
        stage="Console";
        Call("ToggleConsole",true);
        yield return Until(()=>VcsVehicle.ConsoleOpen&&(GameManager.IsHeadless||Field<float>("transition")>.995f),"console focus");
        Press(5);
        // Exercise the player hold interlock with the real mobility controls.
        if(mode.Value==1||truck.GetHoldOrderedByPlayer())
        {
            Press(1);
            if(!truck.GetHoldOrderedByPlayer())Press(6);
            yield return Until(()=>truck.GetHoldOrderedByPlayer(),"hold");
            OpenService();
            yield return Until(()=>Prop<bool>(Profile,"HasReport"),"hold report",12);
            Check(!Available(8),"Dispatch enabled through a player HOLD");
            Press(1);Press(6);
            yield return Until(()=>!truck.GetHoldOrderedByPlayer(),"resume");
        }
        OpenService();
        stage="Requests";
        Press(11); // Enter 3 km, even if the fitted radius is greater than 1 km.
        yield return Until(()=>Field<int>("rangeStep")==1&&Contains(primary)&&Contains(second)&&
            Available(6)&&Available(8)&&Visible("NEXT","DISPATCH","SERVICE RADIUS","REQUEST"),"two eligible requests",15);
        listed=true;
        SelectPrimary();
        yield return Until(()=>Selection==primary.persistentID.Id&&Visible("SELECTED",primary.definition.unitName.ToUpperInvariant()),
            "selected vehicle name");
        yield return Capture("Requests");
        stage="Confirm interlock";
        Press(8);
        Check(Armed&&!Intent.AutoDrive,"First R4 press changed drive mode");
        yield return Until(()=>Visible("CONFIRM"),"confirmation legend",2);
        Press(6);
        disarmed=!Armed&&Selection!=primary.persistentID.Id&&!Intent.AutoDrive;
        Check(disarmed,"Alternate request inherited an armed confirmation");
        SelectPrimary();
        cycled=!Armed&&Contains(second)&&!Intent.AutoDrive;
        Check(cycled,"R2 failed to cycle to original request");
        Press(8);
        Check(Armed&&!Intent.AutoDrive,"Preview failed to arm");
        Press(8);
        stage="Acknowledge";
        yield return Until(()=>Get<uint>(Seat,"Waiting")==0&&Intent.AutoDrive&&!VcsVehicle.Driving(truck),"AI handoff",10);
        confirmed=!Armed&&VcsVehicle.Local==truck&&VcsVehicle.Seat==VehicleSeat.Driver;
        Check(confirmed,"Lost driver seat or kept live confirmation");
        yield return Until(()=>Visible("AI DRIVE"),"AI mode on glass");
        yield return Capture("Dispatched");
    }

    IEnumerator Run()
    {
        stage="Spawn";
        if(server)SpawnFleet();
        yield return Until(FindFleet,"fleet spawn",20);
        if(server)yield return Until(()=>Stationary(primary)&&Stationary(second)&&
            pilot.HQ.RearmMissionController.Rearmers.Contains(rig),"settled native service vehicles",12);
        gun=Station(primary);full=gun.FullAmmo;
        owner=truck.Networkowner;start=truck.GlobalPosition();stock=rig.Capacity;
        identified=true;
        Logger.LogInfo($"SERVICE setup mode={mode.Value} truck={truck.persistentID.Id} primary={primary.persistentID.Id} alt={second.persistentID.Id} "+
            $"range={rig.Range} start={(primary.GlobalPosition()-rig.GetPosition()).magnitude} stock={stock} ammo={full}");
        stage="Manual lease";
        if(Operator)VcsVehicle.Take(truck,VehicleSeat.Driver);
        yield return Until(()=>VcsVehicle.Driving(truck)&&(Operator?VcsVehicle.Local==truck&&VcsVehicle.Seat==VehicleSeat.Driver&&
            !Intent.AutoDrive:VcsVehicle.HasCrew(truck)),"manual driver",25);
        manual=true;
        if(server){Deplete(primary);Deplete(second);}
        stage="Native requests";
        yield return Until(RequestsReady,"weapon depletion and HQ list",14);
        initial=gun.GetAmmoTotal();
        Logger.LogInfo($"SERVICE confirmed mode={mode.Value} primary={initial}/{full} alternate={Station(second).GetAmmoTotal()} both queued");
        observed=true;
        if(Operator)yield return Dispatch();
        if(server)
        {
            stage="Route";
            yield return Until(()=>
            {
                var author=truck.UnitCommand.GetCommandCached().player;
                return author&&author.HQ==pilot.HQ&&(Operator?author==pilot:author!=pilot)&&
                    !VcsVehicle.Driving(truck)&&VcsVehicle.HasCrew(truck)&&!truck.GetHoldOrderedByPlayer()&&
                    (truck.GetDestination()-primary.GlobalPosition()).magnitude<rig.Range;
            },"authenticated destination near selected tank",60);
            ordered=true;
        }
        stage="Automatic approach";
        yield return Until(()=>moved,"physical AI movement",30);
        yield return Until(()=>inRange,"enter native service radius",85);
        stage="Native service";
        yield return Until(()=>gun.GetAmmoTotal()==full&&rig.Capacity<stock&&(!server||events>0),"native gun refill and stock decrement",22);
        rearmed=true;
        yield return Until(()=>!pilot.HQ.RearmMissionController.UnitsNeedingRearm.Contains(primary)&&
            (!Operator||Service&&Prop<bool>(Profile,"HasReport")&&!Contains(primary)&&Selection!=primary.persistentID.Id),
            "expired order removed from HQ and equipment page",15);
        cleared=true;
        stage="Return";
        if(Operator)
        {
            Check(VcsVehicle.Local==truck&&Intent.AutoDrive&&VcsVehicle.ShotCount==0,"Lost AI drive or weapon state");
            yield return Capture("Rearmed");
            Press(10);
            VcsVehicle.Release();
        }
        yield return Until(()=>!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen&&!VcsVehicle.Driving(truck)&&
            (!server||!VcsVehicle.HasCrew(truck))&&!VcsView.Active&&pilot&&pilot.Aircraft==plane&&plane&&plane.IsLanded()&&
            (!Operator||GameManager.IsHeadless||CameraStateManager.i&&CameraStateManager.i.mainCamera&&
            CameraStateManager.i.followingUnit==plane&&(CameraStateManager.i.currentState==CameraStateManager.i.cockpitState||
            CameraStateManager.i.currentState==CameraStateManager.i.chaseState)&&
            Vector3.Distance(CameraStateManager.i.mainCamera.transform.position,truck.transform.position)>12),
            "crew and camera handback",30);
        released=true;
    }
    void Finish()
    {
        running=false;done=true;
        if(profiler)profiler.SetActive(true);
        Logger.LogInfo($"SERVICE done={Complete} mode={mode.Value} stage={stage} manual={manual} listed={listed} pressed={pressed} "+
            $"reports={reports} ordered={ordered} confirmed={confirmed} range={inRange} moved={travel:0.0} "+
            $"ammo={initial}->{gun?.GetAmmoTotal()}/{full} stock={stock}->{(rig?rig.Capacity:0)} events={events} "+
            $"released={released} errors={errors} faults={faults} {error}");
    }
    float seenUntil;
    void LateUpdate()
    {
        if(mode==null||done||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            parked=GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&player.Aircraft&&
                !player.Aircraft.disabled&&!player.Aircraft.HasEjected()&&player.Aircraft.IsLanded()&&
                player.Aircraft.rb&&player.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
            if(!ready)
            {
                if(!parked||!Encyclopedia.i||!Spawner.i||!player.HQ.RearmMissionController){settled=0;return;}
                if(settled==0)settled=Time.unscaledTime;
                if(Time.unscaledTime-settled<2)return;
                pilot=player;plane=player.Aircraft;server=NetworkManagerNuclearOption.i.Server.Active;ready=true;
            }
            if(!running)
            {
                if(mode.Value==0)return;
                Check(mode.Value>=1&&mode.Value<=3&&server==(mode.Value!=3),"Wrong fixture role");
                if(mode.Value==1)
                {
                    var ui=UnityEngine.Object.FindObjectOfType<DebugUI>();
                    var graph=ui?AccessTools.Field(typeof(DebugUI),"graphy")?.GetValue(ui) as GameObject:null;
                    if(graph&&graph.activeSelf){profiler=graph;profiler.SetActive(false);}
                }
                running=true;tasks.Push(Run());
            }
            Check(parked&&pilot==player&&player.Aircraft==plane,"Original aircraft changed");
            if(identified)
            {
                Check(truck&&primary&&second&&rig&&!truck.disabled&&!primary.disabled&&truck.NetworkHQ==pilot.HQ,"Vehicle lost");
                unchanged&=owner==truck.Networkowner;
                Check(unchanged,"Network owner changed");
                travel=Mathf.Max(travel,(truck.GlobalPosition()-start).magnitude);
                if(observed)
                {
                    moved|=travel>4;
                    inRange|=(primary.GlobalPosition()-rig.GetPosition()).magnitude<=rig.Range;
                }
            }
            if(Operator&&Service&&Seat!=null)
            {
                // In the headless client invoke only the same instrument sample
                // normally run during a repaint. Keep scanning and dispatch native.
                if(GameManager.IsHeadless)AccessTools.Method(Profile.GetType(),"Sample").Invoke(Profile,new[]{Seat});
                float until=Get<float>(Profile,"ServiceUntil");
                if(until>seenUntil){reports++;seenUntil=until;}
            }
            while(tasks.Count!=0)
            {
                var step=tasks.Peek();
                if(!step.MoveNext()){tasks.Pop();continue;}
                if(step.Current is IEnumerator inner){tasks.Push(inner);continue;}
                return;
            }
            Finish();
        }
        catch(Exception ex)
        {
            errors++;running=false;
            error=stage+" "+ex.GetBaseException().Message;
            Logger.LogError(error+"\n"+ex);
            if(truck&&VcsVehicle.Local==truck)VcsVehicle.Release();
            Finish();
        }
    }
}

