using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using Item=NOInfantry.Squads.VcsDeployment.Item;

// Private, opt-in host exercise. Only native selector clicks, the formation
// switch handler and normal crew handback issue actions. No grants, spawning,
// changes of rank, AI overrides or ownership writes in the probe.
public sealed partial class VcsPeerTest
{
    static readonly string[] rowNames={"Main battle tank","Mobile artillery","Air defense","Missile defense",
        "Radar","Logistics","Infantry fighting vehicle","Troop carrier","Patrol and anti-tank"};
    static readonly string[] callsigns={"ALPHA","BRAVO","CHARLIE","DELTA"};
    static readonly string[] hullKeys={"HLT-MART","SPAAG1","HLT-R","HLT-M"};
    static readonly string[] shortTitles={"HLT Mobile Artillery","AeroSentry SPAAG","HLT Radar Truck","HLT Munitions Truck"};
    static readonly string[] codes={"ART","AA","RDR","SVC"};
    static readonly int[] rowNumbers={1,2,4,5};
    static readonly string[] alternates={"Truck2-MLRS","SPAAG2","Truck2-R","Truck2-M"};
    static readonly string[] desks={"Artillery","Air","None","None"};
    static readonly string[] pages={"STORES","TRACKS","TRACKS","SERVICE"};
    readonly GroundVehicle[] vehicles=new GroundVehicle[4];
    readonly Player[] networkOwners=new Player[4];
    Aircraft parked;
    HashSet<uint> existing;
    int completed,phase,rank,initialPoints,price,remaining=-1,crewChecks,rowsChecked,cycles;
    float resumeAt,stationSince;
    string hulls="",deskName="",draftNames="";
    bool fresh,labelsOK,pricesOK,exactHulls,assignedHulls,pointsOK,crewClear,noFire=true;
    static T VehicleField<T>(string name)=>(T)AccessTools.Field(typeof(VcsVehicle),name).GetValue(null);
    static T Value<T>(object instance,string name)=>(T)AccessTools.Field(instance.GetType(),name).GetValue(instance);
    static Dictionary<GroundVehicle,Player> Owners=>VehicleField<Dictionary<GroundVehicle,Player>>("owners");
    static List<Item> Cart=>Read<List<Item>>("cart");
    static List<uint> Group=>Read<List<uint>>("group");
    static Item Choice=>(Item)AccessTools.PropertyGetter(typeof(VcsDeployment),"Choice").Invoke(null,null);
    static VehicleSeat SeatAt(int i)=>i<2?VehicleSeat.Commander:VehicleSeat.Driver;
    Dictionary<string,object> SpecialistState()
    {
        var state=new Dictionary<string,object>{
        {"view",seen},{"phase",phase},{"completed",completed},{"errors",errors},{"reason",reason},
        {"ready",opened},{"fresh",fresh},{"tabs",buttons},{"sameBase",matched},{"rows",rowsChecked},
        {"hits",hits},{"cycles",cycles},{"draftNames",draftNames},{"labels",labelsOK},{"rank",rank},
        {"initial",initialPoints},{"price",price},{"prices",pricesOK},{"remaining",remaining},{"pointsOK",pointsOK},
        {"hulls",hulls},{"exactHulls",exactHulls},{"assigned",assignedHulls},{"seat",VcsVehicle.Seat.ToString()},
        {"desk",deskName},{"crewChecks",crewChecks},{"safe",noFire},{"crewClear",crewClear},{"returned",returned},
        {"notice",Vcs.Notice??""}
        };
        if(seen>=32||request?.Value>=32)ConvoyState(state);
        return state;
    }
    void Require(bool ok,string detail)
    {
        if(!ok)throw new InvalidOperationException($"Specialists {seen}.{phase}: {detail} / {Vcs.Notice}");
    }
    // Let the production hangar repopulate its recycled rows between presses.
    void Click(string name)
    {
        Press(name);phase++;resumeAt=Time.unscaledTime+.18f;
    }
    void Complete()
    {
        completed=seen;
        Logger.LogInfo($"Specialists {seen} done: {draftNames} / {hulls} / {VcsVehicle.Seat} {deskName} / {remaining} DP");
    }
    void RunSpecialists(Player player)
    {
        if(request.Value!=seen)
        {
            Require(seen==0?request.Value==20:completed==seen&&request.Value==seen+1,"Unexpected exercise step");
            seen=request.Value;since=Time.unscaledTime;phase=0;stationSince=0;
        }
        ObserveSafety();
        if(seen>=32){RunConvoy(player);return;}
        if(completed!=seen&&Time.unscaledTime-since>14f)
            Require(false,$"Timed out: vehicle={VcsVehicle.Local}, crew={VcsVehicle.Active}, view={VcsView.Active}, "+
                $"returned={crewClear}, camera={CameraStateManager.i?.followingUnit}, status={Read<string>("status")}");
        if(completed==seen||Time.unscaledTime<resumeAt)return;
        if(seen==20)
        {
            if(phase==0)
            {
                Require(NetworkManagerNuclearOption.i.Server.Active&&player.Aircraft&&player.Aircraft.IsLanded(),
                    "Start with a parked aircraft on the local host");
                parked=player.Aircraft;
                Click("Infantry");return;
            }
            matched=VcsDeployment.Open&&Read<SavedAirbase>("site")==friendly&&friendly.Airbase.CurrentHQ==player.HQ;
            initialPoints=Read<int>("points");
            fresh=matched&&initialPoints==12&&Cart.Count==0&&Group.Count==0&&Owners.Count==0&&
                Read<IDictionary>("deployed").Count==0&&!VcsVehicle.Active&&!VcsLink.Local&&Read<bool>("join");
            Require(fresh,"Expected a fresh host, full balance and empty formation");
            Complete();return;
        }
        if(seen==21)
        {
            if(phase==0){Click("Category ARMOUR");return;}
            Require(Read<List<Item>>("types").Count==rowNames.Length,"Expected the nine direct vehicle groups");
            for(int i=0;i<rowNames.Length;i++)
            {
                var button=Tab("Unit "+i);
                var text=button?button.GetComponentInChildren<TMP_Text>():null;
                Require(text&&text.text==rowNames[i]&&!text.isTextTruncated,"Missing or clipped row "+rowNames[i]+", observed "+(text?text.text+" truncated="+text.isTextTruncated:"<missing>"));
                rowsChecked++;
            }
            Complete();return;
        }
        if(seen<=26){Draft(player,seen-23);return;}
        if(seen==27&&phase==0)
        {
            CheckCart(player);
            existing=new HashSet<uint>(FindObjectsOfType<GroundVehicle>().Where(v=>v).Select(v=>v.persistentID.Id));
            Click("Deploy");
            // Host receipts normally arrive synchronously, before the .26 s
            // crew-join delay. Record each native owner before entering Alpha.
            if(Group.Count==4)ReadReceipt(player);
            return;
        }
        if(!exactHulls&&!ReadReceipt(player))return;
        CheckOwners(player);
        if(seen<=30)
        {
            // Alpha must be granted by the actual deploy receipt. The other
            // stations use the same path as PgDn, without an explicit seat.
            if(seen>27&&phase==0)
            {
                AccessTools.Method(typeof(VcsDeployment),"Switch").Invoke(null,new object[]{player,1,false});
                phase++;return;
            }
            ConfirmSeat(player,seen-27);return;
        }
        Require(seen==31,"Unknown exercise step");
        if(phase==0){VcsVehicle.Release();phase++;return;}
        if(Time.unscaledTime-since<.75f)return;
        crewClear=!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen&&!VcsLink.Local&&!VcsView.Active&&
            VehicleField<IList>("active").Count==0&&VehicleField<IDictionary>("drivers").Count==0&&
            VehicleField<IDictionary>("reserved").Count==0&&VehicleField<IDictionary>("armed").Count==0&&
            vehicles.All(v=>v.UnitCommand&&!VcsVehicle.HasCrew(v)&&!VcsVehicle.Driving(v)&&VcsVehicle.Eligible(v));
        var camera=CameraStateManager.i;
        returned=crewClear&&player.Aircraft==parked&&parked&&parked.IsLanded()&&camera&&camera.followingUnit==parked&&
            (camera.currentState==camera.cockpitState||camera.currentState==camera.chaseState);
        if(returned)Complete();
    }
    TMP_Text[] Labels()=>menu.GetComponentsInChildren<TMP_Text>().Where(t=>t.isActiveAndEnabled&&
        t.transform.parent&&t.transform.parent.name=="Readout").ToArray();
    bool Shown(TMP_Text[] all,string text,int minimum=1)=>
        all.Count(t=>t.text==text&&!t.isTextTruncated)>=minimum;
    void Draft(Player player,int index)
    {
        // Inspect the missile page without spending a fifth slot.
        bool previewOnly=index<0;
        int row=previewOnly?3:rowNumbers[index];
        string key=previewOnly?"RadarSAM1":hullKeys[index];
        string nextKey=previewOnly?"Linebreaker_SAM":alternates[index];
        string title=previewOnly?"T9K41 Boltstrike":shortTitles[index];
        if(phase==0){Click("Unit "+row);return;}
        var item=Choice;
        var def=VcsDeployment.Chassis(item.Hull);
        string expected=phase==2?nextKey:key;
        Require(item.Armor&&item.Valid()&&def&&def.jsonKey==expected&&Read<int>("selected")==row,
            $"Expected {expected} on row {row}, got {(def?def.jsonKey:"unavailable")}");
        if(phase==1){Click("Next chassis");return;}
        if(phase==2){cycles++;Click("Previous chassis");return;}
        // The small chassis readout and heading must both be intact, and
        // after adding, a third copy belongs to the actual formation card.
        Require(item.Name==title&&Shown(Labels(),title,phase==3?2:3),"Missing or truncated title "+title);
        if(previewOnly){Require(Cart.Count==0,"Preview added an element");Complete();return;}
        if(phase==3){Click("Add element");return;}
        Require(Cart.Count==index+1&&Cart[index].Seat==item.Seat&&Cart[index].Name==title,"Wrong element "+callsigns[index]);
        draftNames=string.Join(" | ",Cart.Select(e=>e.Name));
        if(index==3)CheckCart(player);
        Complete();
    }
    void CheckCart(Player player)
    {
        rank=player.PlayerRank;
        Require(Cart.Count==4&&Read<bool>("join")&&Read<int>("points")==initialPoints,"Draft or balance changed");
        var text=Labels();
        for(int i=0;i<4;i++)
        {
            var item=Cart[i];
            var def=VcsDeployment.Chassis(item.Hull);
            int amount=i<2?3:2;
            Require(item.Valid()&&item.Armor&&def&&def.jsonKey==hullKeys[i]&&item.Name==shortTitles[i],
                "Draft lost "+hullKeys[i]);
            Require(item.Cost(0)==amount&&item.Cost(6)==(amount==3?3:0)&&item.Cost(9)==0,
                "Unexpected rank pricing for "+item.Name);
            Require(Shown(text,shortTitles[i])&&Shown(text,callsigns[i]+"    /    "+(i==0?"PLAYER":"AI"))&&
                Shown(text,codes[i]+"   /   "+SeatAt(i)+"   /   "+item.Cost(rank)+" DP"),
                "Formation label or station mismatch for "+item.Name);
        }
        labelsOK=true;
        price=Cart.Sum(item=>item.Cost(rank));
        pricesOK=Shown(text,price+" DP")&&price<=initialPoints&&Tab("Deploy")&&Tab("Deploy").IsInteractable();
        Require(pricesOK,"Formation total or Deploy availability mismatch");
    }
    bool ReadReceipt(Player p)
    {
        if(Group.Count!=4)
        {
            Require(Read<uint>("pending")!=0,"Host rejected formation: "+Read<string>("status"));return false;
        }
        Require(Group.Distinct().Count()==4&&!Group.Contains(0u)&&!Group.Any(id=>existing.Contains(id)),
            "The host receipt contains duplicate, stale or empty IDs");
        for(int i=0;i<4;i++)
        {
            if(!new PersistentID{Id=Group[i]}.TryGetUnit(out var unit)||!unit||unit.NetId==0)return false;
            var v=unit as GroundVehicle;
            Require(v&&v.IsServer&&!v.disabled&&v.definition&&v.definition.jsonKey==hullKeys[i]&&
                !v.GetComponent<Squad>()&&!GroundTransport.Passenger(v)&&v.HQ.Value==p.HQ,"Incorrect live hull for "+callsigns[i]);
            vehicles[i]=v;networkOwners[i]=v.Networkowner;
        }
        hulls=string.Join(",",vehicles.Select(v=>v.definition.jsonKey));
        exactHulls=true;
        var accounts=Read<IDictionary>("accounts");
        Require(accounts.Count==1,"Expected one fresh host wallet");
        remaining=Read<int>("points");
        pointsOK=remaining==initialPoints-price&&remaining==Value<int>(accounts.Values.Cast<object>().Single(),"Balance");
        Require(pointsOK,$"Receipt/wallet mismatch: {initialPoints} - {price} should leave {remaining} DP");
        return true;
    }
    void CheckOwners(Player p)
    {
        assignedHulls=Group.Count==4&&Owners.Count==4&&parked&&parked==p.Aircraft&&!parked.disabled&&parked.IsLanded();
        for(int i=0;i<4&&assignedHulls;i++)
        {
            var v=vehicles[i];
            assignedHulls=v&&!v.disabled&&v.persistentID.Id==Group[i]&&v.Networkowner==networkOwners[i]&&
                v.HQ.Value==p.HQ&&Owners.TryGetValue(v,out var owner)&&owner==p;
        }
        Require(assignedHulls,"Hull assignment, native owner or parked aircraft changed");
    }
    void ObserveSafety()
    {
        if(!VcsVehicle.Active)return;
        var lease=VehicleField<object>("mine");
        var order=Value<object>(lease,"Order");
        noFire&=VcsVehicle.ShotCount==0&&!Value<VehicleIntent>(lease,"Input").Fire&&!Value<bool>(lease,"Pulling")&&
            order==null;
        Require(noFire,"Unexpected trigger, order or shot during station transfer");
    }
    void ConfirmSeat(Player p,int i)
    {
        if(!VcsVehicle.Active||VcsVehicle.Pending||!VcsView.Active||!VehicleField<bool>("seatVisible"))return;
        var lease=VehicleField<object>("mine");
        var cab=VehicleField<object>("systems");
        if(cab==null)return;
        deskName=Value<object>(lease,"Desk").ToString();
        Require(VcsVehicle.Local==vehicles[i]&&VcsVehicle.Direct&&VcsVehicle.Seat==SeatAt(i)&&
            Value<Player>(lease,"Player")==p&&!VcsLink.Local&&deskName==desks[i]&&
            Value<string[]>(cab,"Pages").Contains(pages[i]),"Unexpected station, desk or systems page for "+hullKeys[i]);
        if(stationSince==0)stationSince=Time.unscaledTime;
        if(Time.unscaledTime-stationSince<.9f)return;
        Require(VehicleField<IList>("active").Count==1&&VcsVehicle.HasCrew(vehicles[i])&&
            VcsVehicle.Driving(vehicles[i])==(SeatAt(i)==VehicleSeat.Driver)&&
            vehicles.Where((v,n)=>n!=i).All(v=>!VcsVehicle.HasCrew(v)&&!VcsVehicle.Driving(v)),
            "Stale crew or driver reservation after switching to "+hullKeys[i]);
        crewChecks++;Complete();
    }
}
