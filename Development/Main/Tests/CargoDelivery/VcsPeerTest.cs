using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;

[BepInPlugin("leo.vcs.cargodelivery","BattleSpace cargo delivery loopback","1.0.0")]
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
    // Observe real passenger allocations. No pricing, capability or launch
    // methods are replaced by the service, mixed-load or drone cases.
    readonly Dictionary<Player,List<float>> debits=new();
    static VcsPeerTest ledger;
    Player requester;
    int preflightCount;
    float preflightAmount;
    bool balancesMatch=true;
    // The test client joins in a player-controlled Ibis. Its native
    // WeaponManager.SpawnWeapons spends funds before any delivery request.
    // Save that history for diagnosis, but measure the service from the
    // first authenticated catalogue query through recall and all retries.
    // Never reset the window on refresh, selection or a second checkout.
    static void BeginOrders(Player __0)
    {
        if(!ledger||!__0||ledger.requester!=null)return;
        ledger.requester=__0;
        if(ledger.debits.TryGetValue(__0,out var earlier))
        {
            ledger.preflightCount=earlier.Count;
            ledger.preflightAmount=earlier.Sum();
        }
        ledger.Logger.LogInfo($"Before cargo catalogue: {ledger.preflightCount} prior debits, {ledger.preflightAmount:F6} spent. Balance {__0.Allocation:F6}");
    }
    static void BeforeDebit(Player __instance,out float __state)=>__state=__instance.Allocation;
    static void Debit(Player __instance,float __0,float __state)
    {
        if(!ledger||__0>=0||!__instance)return;
        if(!ledger.debits.TryGetValue(__instance,out var list))
            ledger.debits.Add(__instance,list=new List<float>());
        list.Add(-__0);
        if(__instance!=ledger.requester)return;
        ledger.balancesMatch&=CurrencyBits((double)__state+__0)==CurrencyBits(__instance.Allocation);
        ledger.Logger.LogInfo($"Service window debit {-__0:F6}, balance {__state:F6} to {__instance.Allocation:F6}");
    }
    void ObserveLedger()
    {
        ledger=this;
        var h=new Harmony("leo.vcs.cargodelivery.ledger");
        h.Patch(AccessTools.Method(typeof(VcsTransport),"SupplyOrder"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(BeginOrders)));
        h.Patch(AccessTools.Method(typeof(Player),nameof(Player.AddAllocation)),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(BeforeDebit)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Debit)));
    }
    float listed,fee,payload;
    int droneCount;
    bool listedOk,quoteOk,chargeOk,retryRejected,spentRejected,missionOk;
    string manifestLabel="";
    Player account;
    readonly HashSet<uint> airframes=new();
    readonly HashSet<uint> invoices=new();
    int Charges=>requester&&debits.TryGetValue(requester,out var list)?list.Count-preflightCount:0;
    float Charged=>requester&&debits.TryGetValue(requester,out var list)?list.Skip(preflightCount).Sum():0;
    void InspectInvoice(object j)
    {
        if(!invoices.Add(Data<uint>(j,"ID")))return;
        account=Data<Player>(j,"Customer");
        var fit=Data<object>(j,"Fit");
        var type=Data<AircraftDefinition>(fit,"Type");
        var sets=type.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
        var stations=new HashSet<int>();
        // Compute independently from physical mounts and selected rounds.
        // Count an empty rack once, including when a bay carries several loads.
        double fullPrice=0;
        foreach(var line in Data<IEnumerable>(fit,"Lines"))
        {
            var mount=Data<WeaponMount>(line,"Mount");
            int station=Data<int>(line,"Slot");
            if(stations.Add(station))
                fullPrice+=(mount.emptyCost+(mount.Cargo?0f:mount.info.costPerRound*mount.ammo))*sets[station].hardpoints.Count;
            if(Data<UnitDefinition>(line,"Cargo"))fullPrice+=mount.info.costPerRound*sets[station].hardpoints.Count;
        }
        var quote=Data<object>(fit,"Quote");
        fee=Data<float>(quote,"Flight");payload=Data<float>(quote,"Payload");
        price=fee+payload;
        quoteOk=Math.Abs(type.value*.20f-fee)<.00001f&&Math.Abs(payload-fullPrice)<.00001f;
        Logger.LogInfo($"Host quote: 20% × {type.value:F6} + {fullPrice:F6} = {price:F6}. Debits {Charges}, paid {Charged:F6}");
    }
    void CheckClientQuote()
    {
        fee=VcsTransport.CargoFee;payload=VcsTransport.CargoFreight;
        quoteOk=listedOk&&fee==listed&&payload>=0&&
            Math.Abs((double)VcsTransport.CargoCost-fee-payload)<=1e-7*VcsTransport.CargoCost;
    }
    void SampleDrones()
    {
        foreach(var drone in ReconDrones.For(player.HQ))
            if(drone.ReleaseStyle==DroneReleaseStyle.Pallet&&drone.Id!=0)airframes.Add(drone.Id);
        droneCount=airframes.Count;
    }
    // Dedicated Auto/Land scenarios only. The existing glider and recall
    // cases keep their original protocol and never install these observers.
    static VcsPeerTest observing;
    bool probeReady,landCase,simulated,overrideUsed,landPlan,airRelease,groundRelease,physicalTouch,nearTeam;
    int crates,chutes,departures;
    float releaseAgl=-1,impactRange=-1;
    float releaseSpeed,releaseRange,rampAt,rollSeconds,spawnSpeed,spawnRange,drift,along,across;
    Vector3 runAxis;
    GlobalPosition separation;
    static Vector3 Flat(Vector3 v){v.y=0;return v;}
    bool markedProbe;
    GlobalPosition directMark;
    float markError=-1;
    string releaseDetail="",settling="";
    UnitDefinition requested;
    Unit crate;
    GlobalPosition zone;
    string mode="",selection="";
    static readonly System.Reflection.MethodInfo chuteCheck=AccessTools.Method(typeof(VcsTransport),"HasCargoChute");
    static bool Chute(UnitDefinition unit)=>unit&&(chuteCheck==null?unit.IsAirdroppable:
        (bool)chuteCheck.Invoke(null,new object[]{unit}));
    static int ChooseLoad(bool land)
    {
        if(land)
            for(int i=0;i<Rows.Count;i++)
            {
                var row=Rows[i];
                if(row.Flag&&Encyclopedia.Lookup.Values.Any(u=>u&&u.unitName==row.Name&&!Chute(u)))return i;
            }
        return Rows.FindIndex(row=>row.Flag&&row.Name=="Munitions Pallet");
    }
    static bool NoChute(UnitDefinition __0,ref bool __result)
    {
        var test=observing;
        if(!test||!test.simulated||__0!=test.requested)return true;
        test.overrideUsed=true;
        __result=false;
        return false;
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
        foreach(var entry in Field<IDictionary>("supplyOffers").Values)
        {
            UnitDefinition palletDef=null;
            foreach(var row in Data<IEnumerable>(entry,"Rows"))
            {
                var item=Data<UnitDefinition>(row,"Cargo");
                if(!item)continue;
                if(landCase&&!Chute(item)){requested=item;break;}
                if(item.unitName=="Munitions Pallet")palletDef=item;
            }
            if(!requested)
            {
                requested=palletDef;
                if(!requested)continue;
                simulated=landCase;
            }
            break;
        }
        if(!requested)return;
        observing=this;
        // Only the active host test's chosen item gets an eligibility override,
        // and only if its real Ibis catalog contains no ground-only definition.
        // Leave the native parachute component intact so a mistaken airdrop
        // still spawns it and is visible to the assertions.
        var h=new Harmony("leo.vcs.cargodelivery.observe");
        HarmonyMethod Patch(string id)=>new HarmonyMethod(typeof(VcsPeerTest),id);
        if(simulated)
        {
            if(chuteCheck==null)throw new Exception("HasCargoChute missing from build");
            h.Patch(chuteCheck,prefix:Patch(nameof(NoChute)));
        }
        h.Patch(AccessTools.Method(typeof(CarriedUnit),"Deploy"),prefix:Patch(nameof(Ramp)));
        h.Patch(AccessTools.Method(typeof(Spawner),"SpawnUnit",new[]{typeof(UnitDefinition),typeof(Vector3),
            typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Player)}),postfix:Patch(nameof(Spawned)));
        h.Patch(AccessTools.Method(typeof(CargoDeploymentSystem),"Initialize"),postfix:Patch(nameof(ChuteDeployed)));
        selection=requested.unitName+(simulated?" (test-only missing chute)":" (stock)");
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
    bool host,ready,pallet,approved,palletQuote,paid,started,finished,tracked;
    int action,errors,loads,release,delivered,total,peak;
    float start,before,price,next;
    // A player balance is a single-precision value. At 9,993 M a whole ULP
    // is 0.0009765625 M. Compare the exact rounded balance on the wire,
    // rather than subtracting two rounded balances to recover the debit.
    static int CurrencyBits(double amount)=>BitConverter.SingleToInt32Bits((float)amount);
    int ExpectedBalance=>CurrencyBits((double)before-price);
    string problem="",inventory="",diag="",status="";
    List<int> gliders=new List<int>();
    bool Claim=>team&&VcsLink.Local==team&&VcsLink.Index==VcsRules.Leader(team);

    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"openingBalance",before},{"quote",price},{"balance",player?player.Allocation:0f},
        {"expectedBits",ExpectedBalance},{"balanceBits",player?CurrencyBits(player.Allocation):0},
        {"preflight",preflightAmount},{"balances",balancesMatch},{"charges",Charges},{"charged",Charged},
        {"invoices",invoices.Count},{"fee",fee},{"freight",payload},
        {"quoted",quoteOk},{"debit",chargeOk},{"retryRejected",retryRejected},{"expiredRejected",spentRejected},
        {"drones",droneCount},{"manifest",manifestLabel},{"summary",missionOk},
        {"observing",probeReady},{"selection",selection},{"simulated",simulated},{"overrideUsed",overrideUsed},
        {"validSource",!simulated||overrideUsed},{"mode",mode},{"landPlan",landPlan},{"nearTeam",nearTeam},
        {"markError",markError},{"releaseDetail",releaseDetail},{"approach",settling},{"rampRange",releaseRange},{"rampSpeed",releaseSpeed},
        {"rollSeconds",rollSeconds},{"exitSpeed",spawnSpeed},{"exitRange",spawnRange},{"drift",drift},
        {"along",along},{"across",across},
        {"departures",departures},{"crates",crates},{"chutes",chutes},{"airRelease",airRelease},
        {"groundRelease",groundRelease},{"touchdown",physicalTouch},{"agl",releaseAgl},{"miss",impactRange},
        {"ready",ready},{"owner",Claim},{"host",host},{"aircraft",action>=2&&!Waiting&&Rows.Count>0},
        {"loads",loads},{"pallet",pallet},{"palletQuote",palletQuote},{"approved",approved},{"paid",paid},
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
            if(start==0)
            {
                start=Time.time;
                if(host){NavigationPolicy.Hold(team);ObserveLedger();}
            }
            ready=Time.time-start>1.6f;
            return;
        }
        if(host)
        {
            if(Time.unscaledTime<next)return;
            SampleDrones();
            next=Time.unscaledTime+.12f;
            if(!probeReady&&(step.Value==101||step.Value==102))ArmProbe();
            if(probeReady)SampleTouchdown();
            var jobs=Field<IDictionary>("supplyJobs");
            peak=Math.Max(peak,jobs.Count);
            foreach(DictionaryEntry pair in jobs)
            {
                var j=observed=pair.Value;var a=(Aircraft)pair.Key;
                InspectInvoice(j);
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
            chargeOk=quoteOk&&requester&&account==requester&&balancesMatch&&
                invoices.Count==1&&Charges==1&&CurrencyBits(Charged)==CurrencyBits(price);
            return;
        }
        if(action>=13&&Time.unscaledTime>=next){next=Time.unscaledTime+.15f;SampleDrones();}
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
                    int index=Rows.FindIndex(row=>row.Name.IndexOf("Ibis",StringComparison.OrdinalIgnoreCase)>=0&&
                        row.Name.IndexOf("Super",StringComparison.OrdinalIgnoreCase)<0);
                    if(index<0)throw new Exception("No Ibis. "+inventory);
                    listed=Rows[index].Value;
                    var ibis=Encyclopedia.i.aircraft.FirstOrDefault(def=>def&&def.jsonKey=="UtilityHelo1");
                    listedOk=ibis&&Mathf.Abs(ibis.value*.20f-listed)<.00001f;
                    sent=VcsTransport.SupplyRequest(team,index);break;
                case 4:
                    int pk=Rows.FindIndex(Pallet);
                    if(pk<0)throw new Exception("No native supply pallet. "+inventory);
                    sent=VcsTransport.SupplyRequest(team,-2,new List<int>{pk});break;
                case 5:
                case 8:
                    if(gliders.Count==0)throw new Exception("No glider stores");
                    var manifest=new List<int>(gliders);
                    if(n==8)manifest.Add(Rows.FindIndex(Pallet));
                    var mark=team.Vehicle.GlobalPosition();
                    for(int i=0;i<16;i++)
                    {
                        var trial=mark+Quaternion.AngleAxis(22.5f*i,Vector3.up)*Vector3.left*2300f;
                        if(SquadCommandUI.TryMapGround(trial,out var ground)&&SupplyGlideDelivery.FindSite(ground,out var zone))
                        {mark=zone;break;}
                    }
                    sent=VcsTransport.SupplyRequest(team,-2,manifest,true,true,mark);
                    if(sent&&n==8)loads++;
                    break;
                case 10:
                case 11:
                    int native=ChooseLoad(n==11);
                    if(native<0)throw new Exception("Munitions Pallet absent: "+inventory);
                    loads=1;selection=Rows[native].Name;
                    markedProbe=MissionManager.CurrentMission?.missionSettings.description=="BattleSpace QA / Munitions at a map mark.";
                    if(markedProbe)
                    {
                        if(!SquadCommandUI.TryMapGround(team.Vehicle.GlobalPosition()+Vector3.left*380f,out directMark))
                            throw new InvalidOperationException("No valid map mark on airfield");
                        sent=VcsTransport.SupplyRequest(team,-2,new List<int>{native},true,true,directMark);
                    }
                    else sent=VcsTransport.SupplyRequest(team,-2,new List<int>{native});
                    break;
                case 13:
                    int rack=Rows.FindIndex(row=>row.Name.StartsWith("Drone Pallet",StringComparison.OrdinalIgnoreCase));
                    if(rack<0)throw new Exception("No drone pallet. "+inventory);
                    selection=Rows[rack].Name;loads=Rows[rack].Count;
                    sent=VcsTransport.SupplyRequest(team,-2,new List<int>{rack});break;
                case 6:
                case 9:
                case 12:
                case 14:
                    before=player.Allocation;price=VcsTransport.CargoCost;
                    sent=VcsTransport.SupplyRequest(team,-3);break;
                case 15:
                case 17:
                    // New action IDs but the same already consumed server quote.
                    sent=VcsTransport.SupplyRequest(team,-3);break;
                case 7:
                case 16:VcsTransport.RequestRecall();break;
            }
            if(sent)action=n;
        }
        if(Waiting)return;
        if(action==3&&loads==0&&Rows.Count>0)
        {
            inventory=string.Join(", ",Rows.Select(row=>row.Name+" #"+row.Station+" ×"+row.Count));
            pallet=Rows.Exists(Pallet);
            for(int i=0;i<Rows.Count;i++)
            {
                var row=Rows[i];
                if(row.Name!="Grasshopper")continue;
                gliders.Add(i);loads+=row.Count;
                if(loads>=2)break;
            }
            Logger.LogInfo("Ibis load choices: "+inventory);
        }
        if(action==4&&VcsTransport.CargoQuoted&&VcsTransport.CargoCost>0)palletQuote=true;
        if((action==5||action==8)&&VcsTransport.CargoQuoted&&VcsTransport.CargoCost>0)approved=true;
        if((action==10||action==11)&&VcsTransport.CargoQuoted&&VcsTransport.CargoCost>0)
        {
            approved=true;mode=VcsTransport.CargoMode;
            var mark=team.Vehicle.GlobalPosition()-VcsTransport.CargoTarget;mark.y=0;
            nearTeam=mark.sqrMagnitude<=250*250;
            if(markedProbe)markError=Flat(VcsTransport.CargoTarget-directMark).magnitude;
        }
        if(action==13&&VcsTransport.CargoQuoted&&VcsTransport.CargoCost>0)approved=true;
        if(approved&&VcsTransport.CargoQuoted)CheckClientQuote();
        if(action==15)retryRejected|=Field<string>("info")=="Cargo already inbound";
        if(action==17)spentRejected|=Field<string>("info")?.StartsWith("Flight options expired")==true;
        if(action==6||action==7||action==9||action==12||action>=14)
        {
            paid=price>0&&player.Allocation<before&&CurrencyBits(player.Allocation)==ExpectedBalance;
            if(VcsTransport.CargoActive)
            {
                tracked=true;status=VcsTransport.CargoState;diag=VcsTransport.CargoDetail;
                manifestLabel=VcsTransport.CargoManifest??"";
                var entry=MissionStrip.Find("cargo");
                missionOk=manifestLabel.Length>0&&VcsTransport.MissionCargo!=0&&entry?.ticket==VcsTransport.MissionCargo&&
                    entry.summary==manifestLabel;
                if(VcsTransport.CargoProgress==loads+" / "+loads)release=loads;
            }
            else if(tracked)finished=true;
        }
    }
    static bool Pallet(VcsTransport.SupplyLine row)=>
        row.Name.IndexOf("Drone",StringComparison.OrdinalIgnoreCase)<0&&
        (row.Name.IndexOf("Pallet",StringComparison.OrdinalIgnoreCase)>=0||
         row.Name.IndexOf("Suppl",StringComparison.OrdinalIgnoreCase)>=0);
}
