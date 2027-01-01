using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using HarmonyLib;

[BepInPlugin("leo.vcs.cargovehicle","BattleSpace vehicle delivery loopback","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    BepInEx.Configuration.ConfigEntry<int> step;
    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
            step=Config.Bind("Probe","Step",0,"Cargo test action");
    }
    static T Field<T>(string field)=>(T)AccessTools.Field(typeof(VcsTransport),field).GetValue(null);
    static T Data<T>(object instance,string field)=>(T)AccessTools.Field(instance.GetType(),field).GetValue(instance);
    static bool Waiting=>VcsTransport.CargoWaiting||Field<uint>("pending")!=0;
    static List<VcsTransport.SupplyLine> Rows=>VcsTransport.SupplyRows;
    object observed;
    // A real nominal 20 t combined Tarantula bay, a real Sandrift depot
    // and two stock vehicle types with different native deployment systems.
    // These hooks only observe the physical cargo events.
    static VcsPeerTest observing;
    bool probeReady,landCase,stock,hasDepot,observedVehicle,landPlan,airRelease,groundRelease,physicalTouch,nearTeam;
    int crates,chutes,departures;
    float releaseAgl=-1,impactRange=-1;
    float releaseSpeed,releaseRange,rampAt,rollSeconds,spawnSpeed,spawnRange,drift,along,across;
    Vector3 runAxis;
    GlobalPosition separation;
    static Vector3 Flat(Vector3 v){v.y=0;return v;}
    string releaseDetail="",settling="";
    UnitDefinition requested;
    Unit crate;
    GlobalPosition zone;
    string mode="",selection="";
    static string Key(bool land)=>land?"HLT-L":"6x6_1_APC";
    static int ChooseLoad(bool land)
    {
        if(!Encyclopedia.Lookup.TryGetValue(Key(land),out var unit))return -1;
        return Rows.FindIndex(row=>row.Flag&&row.Name==unit.unitName);
    }
    static void Ramp(CarriedUnit __instance)
    {
        var test=observing;
        if(!test||__instance.GetDefinition()!=test.requested||
           !(__instance.GetUnit() is Aircraft a)||!Field<IDictionary>("supplyJobs").Contains(a))return;
        test.departures++;
        test.releaseAgl=a.radarAlt;
        var job=Field<IDictionary>("supplyJobs")[a];
        test.zone=Data<GlobalPosition>(job,"Point");
        test.runAxis=Flat(a.transform.forward).normalized;
        test.releaseSpeed=Flat(a.rb.linearVelocity).magnitude;
        test.releaseRange=Flat(a.GlobalPosition()-test.zone).magnitude;
        test.rampAt=Time.time;
        test.airRelease|=a.radarAlt>5f;
        test.groundRelease|=a.radarAlt<=2.5f&&a.speed<=6f;
    }
    static void Spawned(Vector3 __3,Unit __4,Unit __result)
    {
        var test=observing;
        if(!test||!__result||__result.definition!=test.requested||!(__4 is Aircraft a)||
           !Field<IDictionary>("supplyJobs").Contains(a))return;
        test.crates++;test.crate=__result;
        test.rollSeconds=Time.time-test.rampAt;
        test.separation=__result.GlobalPosition();
        test.spawnSpeed=Flat(__3).magnitude;
        test.spawnRange=Flat(test.separation-test.zone).magnitude;
    }
    static void ChuteDeployed(Unit __0)
    {
        var test=observing;
        if(test&&__0&&__0==test.crate)test.chutes++;
    }
    void ArmProbe()
    {
        landCase=step.Value==102;
        if(!Encyclopedia.Lookup.TryGetValue(Key(landCase),out requested)||!(requested is VehicleDefinition hull))
            throw new Exception("Missing stock vehicle "+Key(landCase));
        if(!requested.unitPrefab.TryGetComponent<GroundVehicle>(out _)||requested.IsAirdroppable==landCase)
            throw new Exception("Vehicle eligibility changed: "+requested.unitName);
        if(!player.HQ.VehicleSupply.TryGetValue(hull,out var available)||available.Count<=0)
            throw new Exception("Missing vehicle depot inventory for "+requested.unitName);
        stock=true;
        bool found=false;
        foreach(var entry in Field<IDictionary>("supplyOffers").Values)
            foreach(var row in Data<IEnumerable>(entry,"Rows"))
            {
                if(Data<UnitDefinition>(row,"Cargo")!=requested)continue;
                found=true;
                var origin=Data<SavedAirbase>(row,"Origin");
                if(origin!=null&&origin.Airbase&&origin.Airbase.HasVehicleDepot()&&origin.Airbase.CurrentHQ==player.HQ)
                    hasDepot=true;
            }
        if(!found||!hasDepot)throw new Exception("No stocked friendly depot with a compatible Tarantula");
        observing=this;
        var h=new Harmony("leo.vcs.cargovehicle.observe");
        HarmonyMethod Patch(string id)=>new HarmonyMethod(typeof(VcsPeerTest),id);
        h.Patch(AccessTools.Method(typeof(CarriedUnit),"Deploy"),prefix:Patch(nameof(Ramp)));
        h.Patch(AccessTools.Method(typeof(Spawner),"SpawnUnit",new[]{typeof(UnitDefinition),typeof(Vector3),
            typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Player)}),postfix:Patch(nameof(Spawned)));
        h.Patch(AccessTools.Method(typeof(CargoDeploymentSystem),"Initialize"),postfix:Patch(nameof(ChuteDeployed)));
        selection=requested.unitName+(landCase?" (no parachute)":" (parachutes)");
        probeReady=true;
        Logger.LogInfo("Observing "+selection);
    }
    void SampleTouchdown()
    {
        if(!crate||crate.disabled||physicalTouch||crate.rb&&Mathf.Abs(crate.rb.linearVelocity.y)>2f)return;
        if(!Physics.Raycast(crate.transform.position+Vector3.up,Vector3.down,5f,
            PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))return;
        physicalTouch=true;
        var vector=Flat(crate.GlobalPosition()-zone);impactRange=vector.magnitude;
        drift=Flat(crate.GlobalPosition()-separation).magnitude;
        along=Vector3.Dot(vector,runAxis);
        across=Vector3.Dot(vector,Vector3.Cross(Vector3.up,runAxis));
        releaseDetail=$"Ramp {releaseRange:F1} m from mark at {releaseSpeed:F2} m/s · roll {rollSeconds:F2}s · "+
            $"exit {spawnRange:F1} m from mark at {spawnSpeed:F2} m/s · drift {drift:F1} m · miss {impactRange:F2} m "+
            $"(along {along:+0.0;-0.0;0} m, across {across:+0.0;-0.0;0} m)";
        Logger.LogInfo(releaseDetail);
    }
    Player player;
    Squad team;
    bool host,ready,armor,truck,approved,paid,started,finished,tracked;
    int action,errors,loads,release,delivered,total,peak;
    float start,before,price,next;
    // A player balance is a single-precision value. At 9,993 M a whole ULP
    // is 0.0009765625 M. Compare the exact rounded balance on the wire,
    // rather than subtracting two rounded balances to recover the debit.
    static int CurrencyBits(double amount)=>BitConverter.SingleToInt32Bits((float)amount);
    int ExpectedBalance=>CurrencyBits((double)before-price);
    string problem="",inventory="",diag="",status="";
    bool Claim=>team&&VcsLink.Local==team&&VcsLink.Index==VcsRules.Leader(team);

    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"openingBalance",before},{"quote",price},{"balance",player?player.Allocation:0f},
        {"expectedBits",ExpectedBalance},{"balanceBits",player?CurrencyBits(player.Allocation):0},
        {"observing",probeReady},{"selection",selection},{"stock",stock},{"depot",hasDepot},
        {"peerVehicle",observedVehicle},{"mode",mode},{"landPlan",landPlan},{"nearTeam",nearTeam},
        {"releaseDetail",releaseDetail},{"approach",settling},{"rampRange",releaseRange},{"rampSpeed",releaseSpeed},
        {"rollSeconds",rollSeconds},{"exitSpeed",spawnSpeed},{"exitRange",spawnRange},{"drift",drift},
        {"along",along},{"across",across},
        {"departures",departures},{"crates",crates},{"chutes",chutes},{"airRelease",airRelease},
        {"groundRelease",groundRelease},{"touchdown",physicalTouch},{"agl",releaseAgl},{"miss",impactRange},
        {"ready",ready},{"owner",Claim},{"host",host},{"aircraft",action>=2&&!Waiting&&Rows.Count>0},
        {"loads",loads},{"truck",truck},{"armor",armor},{"approved",approved},{"paid",paid},
        {"started",started},{"peak",peak},{"total",total},{"released",release},{"delivered",delivered},
        {"finished",finished},{"tracked",tracked},{"step",action},{"errors",errors},{"inventory",inventory},
        {"state",status},{"detail",diag},{"issue",problem},{"reply",Field<string>("info")??""},
        {"notice",Vcs.Notice??""},{"cargo",VcsTransport.SupplyStatus??""}
    };
    void LateUpdate()
    {
        if(step==null||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Run();}catch(Exception ex){errors++;problem=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    void Run()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out player)||!player||!player.HQ||!player.Aircraft||
               !player.Aircraft.IsLanded())return;
            host=NetworkManagerNuclearOption.i.Server.Active;
            if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&SquadOwnership.CanCommand(x,player)&&
                x.Spec.Key=="RIFLE_SQUAD"&&x.Mode==SquadMode.Ground&&VcsRules.Leader(x)>=0);
            if(!team)return;
            if(start==0){start=Time.time;if(host)NavigationPolicy.Hold(team);}
            ready=Time.time-start>1.6f;
            return;
        }
        if(host)
        {
            if(Time.unscaledTime<next)return;
            next=Time.unscaledTime+.12f;
            if(!probeReady&&(step.Value==101||step.Value==102))ArmProbe();
            if(probeReady)SampleTouchdown();
            var jobs=Field<IDictionary>("supplyJobs");
            peak=Math.Max(peak,jobs.Count);
            foreach(DictionaryEntry pair in jobs)
            {
                var j=observed=pair.Value;var a=(Aircraft)pair.Key;
                if(probeReady)
                {
                    if(departures==0)zone=Data<GlobalPosition>(j,"Point");
                    landPlan=Data<bool>(Data<object>(j,"Fit"),"Land");
                    if(a&&a.rb&&departures==0&&Data<bool>(j,"HoverDrop"))
                    {
                        var goal=Data<Vector3>(j,"HoldOffset");
                        var axis=Data<Vector3>(j,"DropAxis");
                        var delta=Flat(zone-a.GlobalPosition());
                        settling=$"horizontal {delta.magnitude:F1} m · hold {(delta+goal).magnitude:F1} m · "+
                            $"offset {goal.magnitude:F1} m · GS {Flat(a.rb.linearVelocity).magnitude:F2} m/s · "+
                            $"yaw error {Vector3.Angle(axis,Flat(a.transform.forward)):F1}°";
                    }
                }
                total=Data<int>(j,"Loaded");
                release=Math.Max(release,total-Data<int>(j,"Remaining"));
                delivered=Math.Max(delivered,Data<int>(j,"Delivered"));
                started=started||Data<bool>(j,"Airborne");
                status=Data<string>(j,"LastState")??"";
                if(a)diag=$"{a.definition.unitName}  {a.radarAlt:F0} AGL  {a.speed:F1} m/s  {(a.GlobalPosition()-Data<GlobalPosition>(j,"Point")).magnitude:F0} m  {a.pilots?.FirstOrDefault()?.currentState?.GetType().Name}  lost {Data<int>(j,"Lost")}  {AccessTools.Field(j.GetType(),"ReleaseReport")?.GetValue(j)}";
            }
            if(peak>0&&jobs.Count==0&&observed!=null)
            {
                delivered=Math.Max(delivered,Data<int>(observed,"Delivered"));
                release=Math.Max(release,total-Data<int>(observed,"Remaining"));
                finished=true;
            }
            return;
        }
        if(step.Value>action&&!Waiting)
        {
            int n=step.Value;
            bool sent=true;
            switch(n)
            {
                case 1:VcsLink.Take(team,VcsRules.Leader(team));break;
                case 2:sent=VcsTransport.SupplyRequest(team);break;
                case 3:
                    inventory=string.Join(", ",Rows.Select(row=>row.Name));
                    int index=Rows.FindIndex(row=>row.Name.IndexOf("Tarantula",StringComparison.OrdinalIgnoreCase)>=0);
                    if(index<0)throw new Exception("No Tarantula. "+inventory);
                    sent=VcsTransport.SupplyRequest(team,index);break;
                case 10:
                case 11:
                    int native=ChooseLoad(n==11);
                    if(native<0)throw new Exception("Stock vehicle absent: "+inventory);
                    requested=Encyclopedia.Lookup[Key(n==11)];
                    loads=1;selection=Rows[native].Name;
                    sent=VcsTransport.SupplyRequest(team,-2,new List<int>{native});break;
                case 12:
                    before=player.Allocation;price=VcsTransport.CargoCost;
                    sent=VcsTransport.SupplyRequest(team,-3);break;
            }
            if(sent)action=n;
        }
        if(Waiting)return;
        if(action==3&&!armor&&!truck&&Rows.Count>0)
        {
            inventory=string.Join(", ",Rows.Select(row=>row.Name+" #"+row.Station+" ×"+row.Count));
            armor=ChooseLoad(false)>=0;truck=ChooseLoad(true)>=0;
            Logger.LogInfo("Tarantula load choices: "+inventory);
        }
        if((action==10||action==11)&&VcsTransport.CargoQuoted&&VcsTransport.CargoCost>0)
        {
            approved=true;mode=VcsTransport.CargoMode;
            var mark=team.Vehicle.GlobalPosition()-VcsTransport.CargoTarget;mark.y=0;
            nearTeam=mark.sqrMagnitude<=250*250;
        }
        if(action==12)
        {
            paid=price>0&&player.Allocation<before&&CurrencyBits(player.Allocation)==ExpectedBalance;
            // No other units of this type exist in this isolated mission.
            // Observe an independently replicated, live vehicle near the zone.
            if(tracked&&!observedVehicle&&Time.unscaledTime>=next)
            {
                next=Time.unscaledTime+.25f;
                foreach(var id in player.HQ.factionUnits)
                    if(id.TryGetUnit(out var unit)&&unit is GroundVehicle v&&v&&!v.disabled&&v.definition==requested&&
                       v.NetId!=0&&(v.GlobalPosition()-VcsTransport.CargoTarget).sqrMagnitude<260*260)
                    {observedVehicle=true;break;}
            }
            if(VcsTransport.CargoActive)
            {
                tracked=true;status=VcsTransport.CargoState;diag=VcsTransport.CargoDetail;
                if(VcsTransport.CargoProgress==loads+" / "+loads)release=loads;
            }
            else if(tracked)finished=true;
        }
    }
}
