using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin("leo.vcs.concurrent","BattleSpace concurrent passenger checks","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Mission="VCS QA / Independent crew requests on two player Ibis aircraft.";
    static VcsPeerTest self;
    ConfigEntry<int> step;
    int action,errors;
    bool ready,host,asPilot,cycle,isolated,paired,overlap,stable=true,claimed,flown,finished;
    string note="";
    uint identity;
    Player me,pilot,guest;
    Aircraft a,other;
    Squad team,spare;
    MountedUnit mount;
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Public;
    static readonly Type TransportType=typeof(VcsTransport);
    static T Field<T>(string name)=>(T)AccessTools.Field(TransportType,name).GetValue(null);
    static T Read<T>(object instance,string name)=>(T)AccessTools.Field(instance.GetType(),name).GetValue(instance);
    static void Write(object instance,string name,object value)
    {
        var f=AccessTools.Field(instance.GetType(),name);
        f.SetValue(instance,f.FieldType.IsEnum?Enum.Parse(f.FieldType,(string)value):value);
    }
    static object Call(string method,params object[] args)=>AccessTools.Method(TransportType,method).Invoke(null,args);
    static object Card=>Field<object>("card");
    static bool Empty=>Card==null&&Field<uint>("pending")==0&&!VcsManifest.Pending;
    static IDictionary Desk=>Field<IDictionary>("crewRequests");
    static IDictionary Bookings=>Field<IDictionary>("bookings");
    static bool MenuReady=>VcsTransport.Menu&&Field<uint>("pending")==0&&Time.unscaledTime>=Field<float>("actionAt");
    static string Page=>VcsTransport.Menu?Field<object>("page").ToString():"";
    static void Check(bool good,string issue)
    {
        if(!good)throw new InvalidOperationException(issue);
    }
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Private multiplayer check");
        self=this;
        var h=new Harmony("leo.vcs.concurrent");
        HarmonyMethod Patch(string name)=>new HarmonyMethod(typeof(VcsPeerTest),name);
        h.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),postfix:Patch(nameof(TrimHardpoints)));
        h.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:Patch(nameof(TestFocus)));
        h.Patch(AccessTools.Method(TransportType,"Commands"),transpiler:Patch(nameof(TestFocus)));
        foreach(var type in new[]{typeof(VcsTransport),typeof(VcsJourney)})
            h.Patch(AccessTools.Method(type,"Apply"),prefix:Patch(nameof(Enter)),finalizer:Patch(nameof(Leave)));
        h.Patch(AccessTools.Method(TransportType,"StoreCard"),postfix:Patch(nameof(CheckCycle)));
    }
    // Background private peers have no desktop keyboard focus.
    static IEnumerable<CodeInstruction> TestFocus(IEnumerable<CodeInstruction> instructions)
    {
        var property=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var instruction in instructions)
        {
            if(instruction.Calls(property)){instruction.opcode=OpCodes.Ldc_I4_1;instruction.operand=null;}
            yield return instruction;
        }
    }
    // Same payload bound as the transport probe, no change to the actual loadout.
    static void TrimHardpoints(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var sets)&&sets is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void CheckCycle()
    {
        if(!self||!self.ready||!self.asPilot||self.cycle||Card==null||Field<IList>("inbox").Count<2)return;
        uint before=Read<uint>(Card,"Id");
        bool forward=(bool)Call("CycleCrew",1)&&Read<uint>(Card,"Id")!=before;
        self.cycle=forward&&(bool)Call("CycleCrew",-1)&&Read<uint>(Card,"Id")==before;
    }

    // One applicant and one pilot are real peers. Extra customers are scoped
    // host desk entries for the duration of one synchronous authority check.
    // They never get network identities, soldier leases or pilot privileges.
    // Observe the actual crew UI, host seat calculation and independent cleanup.
    sealed class Overlap:IDisposable
    {
        readonly List<object> tickets=new();
        object parallel;
        readonly VcsPeerTest p;
        readonly string verb;
        int original;
        public Overlap(VcsPeerTest probe,string command){p=probe;verb=command;}
        object Make(Aircraft flight,Player captain,string kind,string state,Squad passenger=null)
        {
            var j=Activator.CreateInstance(TransportType.GetNestedType("Job",Hidden),true);
            Write(j,"Vehicle",flight);Write(j,"Crew",captain);Write(j,"Team",passenger);
            Write(j,"Kind",kind);Write(j,"State",state);Write(j,"Point",flight.GlobalPosition());
            Write(j,"Sender","Logical crew test");Write(j,"Name",kind);Write(j,"Count",6);
            Write(j,"Deadline",Time.time+25f);Write(j,"Status","OTHER "+kind.ToUpperInvariant());
            return j;
        }
        void Add(string kind,string state,Squad squad=null)
        {
            var j=Make(p.a,p.pilot,kind,state,squad);
            tickets.Add(j);Call("Register",j);
            Check(Desk.Contains(Read<uint>(j,"Id")),"pilot ticket took exclusive vehicle job");
        }
        public void Start()
        {
            original=AircraftBoardingOrder.PendingSeats(p.a,p.team);
            Add("Destination","Inbound");
            Add("Landing","Offered");
            Add("Handoff","Offered");
            Add("Pickup","Offered",p.spare);
            Check(AircraftBoardingOrder.PendingSeats(p.a,p.team)==original,"unanswered pickup consumed seats");
            var reserved=tickets[3];
            Write(reserved,"State","Inbound");
            int held=AircraftBoardingOrder.PendingSeats(p.a,p.team);
            Check(held==original+p.spare.AliveCount&&AircraftBoardingOrder.PendingSeats(p.a,p.spare)==
                  ((bool)Call("BoardingPermit",p.team,p.a,p.guest)?p.team.AliveCount:0),
                  "wrong reserved seats for a second team");
            Check(!VcsTransport.BoardingPermit(p.spare,p.a,p.me),"pickup approval leaked to a different customer");
            Check((bool)Call("CrewBusy",p.a)&&!(bool)Call("CrewExclusive",p.a),"aircraft incorrectly locked to one team");

            // Check another aircraft using only the indexed host lookup.
            // No fake request is sent to the second player's screen.
            parallel=Make(p.other,p.guest,"Destination","Inbound");
            Write(parallel,"Id",uint.MaxValue);Write(parallel,"UserPilot",true);
            Desk.Add(uint.MaxValue,parallel);
            uint first=Read<uint>(tickets[0],"Id");
            p.isolated=(bool)Call("CrewBusy",p.other)&&ReferenceEquals(Call("Find",p.pilot,first),tickets[0])&&
                Call("Find",p.pilot,uint.MaxValue)==null&&Call("Find",p.guest,first)==null&&
                ReferenceEquals(Call("Find",p.guest,uint.MaxValue),parallel);
            Check(p.isolated,"two crews could access the same ticket");
        }
        public void Inspect()
        {
            if(verb=="Accept"&&Bookings.Contains(p.team))
            {
                var j=Bookings[p.team];
                if(Read<object>(j,"Kind").ToString()=="Pickup")
                {
                    p.paired=Read<object>(j,"State").ToString()=="Inbound"&&
                        AircraftBoardingOrder.PendingSeats(p.a,null)==p.spare.AliveCount+p.team.AliveCount&&
                        AircraftBoardingOrder.PendingSeats(p.a,p.team)==p.spare.AliveCount&&
                        AircraftBoardingOrder.PendingSeats(p.a,p.spare)==p.team.AliveCount&&
                        VcsTransport.BoardingPermit(p.team,p.a,p.guest);
                    Check(p.paired,"accepted passenger was not isolated from second pickup");
                }
            }
            if(verb=="BoardHere"||verb=="Request"||verb=="Claim"||verb=="Destination")
            {
                Check(Desk.Count>=tickets.Count+2,"real request did not coexist with other tickets: "+verb);
                p.overlap=true;
            }
        }
        public void Dispose()
        {
            if(parallel!=null&&ReferenceEquals(Desk[uint.MaxValue],parallel))Desk.Remove(uint.MaxValue);
            foreach(var j in tickets)
                if(Desk.Contains(Read<uint>(j,"Id")))Call("End",j,"Logical ticket finished",false);
            Check(!Bookings.Contains(p.spare),"fixture left orphan squad reservation");
        }
    }

    static void Enter(byte[] __2,ref Overlap __state)
    {
        if(!self||!self.ready||!self.host||self.errors!=0||__2==null||__2.Length<6)return;
        string verb=__2[4]==VcsJourney.Destination?"Destination":__2[4]==VcsTransport.Action?
            Enum.GetName(TransportType.GetNestedType("Op",Hidden),__2[5]):null;
        if(verb!="Claim"&&verb!="Query"&&verb!="Request"&&verb!="BoardHere"&&verb!="Accept"&&
           verb!="Cancel"&&verb!="Decline"&&verb!="Destination")return;
        __state=new Overlap(self,verb);
        try{__state.Start();}catch(Exception e){self.Fail(e);}
    }
    static void Leave(Overlap __state)
    {
        if(__state==null)return;
        try
        {
            using(__state)if(self.errors==0)__state.Inspect();
        }
        catch(Exception e){self.Fail(e);}
    }
    void Fail(Exception e)
    {
        errors++;note=e.GetBaseException().Message;Logger.LogError(e);
    }

    float nextPrepare;
    uint spareId,pilotId,passengerId;
    bool Waiting(string text)
    {
        if(note!=text)Logger.LogInfo("Concurrent setup / "+text);
        note=text;
        return false;
    }
    bool Prepare()
    {
        if(Time.unscaledTime<nextPrepare)return false;
        nextPrepare=Time.unscaledTime+.25f;
        if(step.Value!=1&&step.Value!=2)return Waiting("Waiting for role");
        if(MissionManager.CurrentMission?.missionSettings.description!=Mission)return Waiting("Wrong fixture mission");
        if(!GameManager.GetLocalPlayer<Player>(out me)||!me||!me.Aircraft||!me.HQ)return Waiting("Local flight unavailable");
        host=NetworkManagerNuclearOption.i.Server.Active;
        asPilot=step.Value==1;
        var peer=FindObjectsOfType<Aircraft>().FirstOrDefault(f=>f&&f.Player&&f.Player!=me&&
            f.Player.Aircraft==f&&f.NetworkHQ==me.HQ&&Transport.IsIbis(f.definition));
        if(!peer)return Waiting("Friendly peer Ibis missing");
        if(!peer.IsLanded()||!me.Aircraft.IsLanded())return Waiting("Aircraft not parked");
        a=asPilot?me.Aircraft:peer;other=asPilot?peer:me.Aircraft;pilot=a.Player;guest=other.Player;
        if(!pilot||!guest||pilot==guest||pilot.Aircraft!=a||guest.Aircraft!=other)
            return Waiting("Missing or mismatched pilots");
        pilotId=a.persistentID.Id;passengerId=other.persistentID.Id;
        if(pilotId==0||passengerId==0||pilotId==passengerId||a.NetId==0||other.NetId==0)
            return Waiting("Aircraft network identities missing");
        var fresh=Transport.Fresh(a);
        if(fresh.Length!=1||Transport.SeatsUsed(a)!=6)
            return Waiting($"Pilot rail count {fresh.Length}, occupied seats {Transport.SeatsUsed(a)}");
        mount=fresh[0];
        if(!mount)return Waiting("Passenger rail unloaded");
        // Airfield guards also deploy six-man rifle squads. Only these two
        // named, placed units are the fixture, independent of AI guard count.
        var ground=Squad.Live.Where(s=>s&&s.Vehicle&&
            (s.Vehicle.UniqueName=="Atlas"||s.Vehicle.UniqueName=="Atlas Two"))
            .OrderBy(s=>(s.transform.position-a.transform.position).sqrMagnitude).ToArray();
        if(ground.Length!=2||ground[0].Vehicle.UniqueName==ground[1].Vehicle.UniqueName)
            return Waiting($"Expected one Atlas and one Atlas Two, found {ground.Length} named teams");
        team=ground[0];spare=ground[1];
        foreach(var s in ground)
            if(!s.Initialized||s.Mode!=SquadMode.Ground||s.AliveCount!=6||s.Vehicle.NetworkHQ!=me.HQ||
               s.Spec==null||s.Spec.Key!="RIFLE_SQUAD"||s.Vehicle.NetId==0)
                return Waiting($"{s.Vehicle.UniqueName} not initialized as friendly rifle squad, {s.Mode}, {s.AliveCount} alive");
        float distance=Vector3.Distance(team.transform.position,a.transform.position);
        if(distance>30f||Vector3.Distance(spare.transform.position,other.transform.position)>30f)
            return Waiting($"Named squads not near aircraft, nearest {distance:0.0} m");
        if(!VcsCabin.Inspect(me,a,mount,out _,out var reason))return Waiting("Rail unavailable / "+reason);
        if(!VcsLink.CanEnter(guest))return Waiting("Passenger aircraft not ready to leave");
        if(host){NavigationPolicy.Hold(team);NavigationPolicy.Hold(spare);}
        identity=team.Vehicle.persistentID.Id;spareId=spare.Vehicle.persistentID.Id;
        Check(identity!=0&&spareId!=0&&identity!=spareId,"invalid named squad identities");
        note="";
        Logger.LogInfo($"Concurrent ready / {(asPilot?"pilot":"guest")} / aircraft {pilotId}, parked {passengerId}, squad {identity}, spare {spareId}, {distance:0.0} m");
        return true;
    }
    void Execute(int n)
    {
        action=n;
        Logger.LogInfo($"Concurrent step {n}, {(asPilot?"pilot":"passenger")}, {team.Mode}, {Transport.SeatsUsed(a)} occupied, {VcsTransport.PilotStatus}");
        switch(n)
        {
            case 1:case 2:break;
            case 5:VcsManifest.Request(a,mount);break;
            case 6:case 22:VcsTransport.PilotReply(false);break;
            case 10:VcsLink.Take(team,VcsRules.Leader(team));break;
            case 11:VcsTransport.Open();break;
            case 12:
                AccessTools.Field(TransportType,"line").SetValue(null,1);
                Call("Choose");break;
            case 13:case 19:VcsTransport.Open();Call("Choose");break;
            case 14:case 20:Call("Choose");break;
            case 15:VcsTransport.AskAtDoor(team,a);break;
            case 16:case 18:VcsTransport.PilotReply(true);break;
            case 17:VcsJourney.Order(new GlobalPosition(28104f,139f,-19320f));break;
            case 21:
                Check(VcsJourney.SendInsertion(new GlobalPosition(28104f,139f,-19320f),VcsJourney.Fast),"rope selection refused");
                break;
            case 23:VcsLink.Release();break;
            default:throw new InvalidOperationException("unknown step "+n);
        }
    }
    bool aboard,free,named,approved;
    int actual;
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!ready){if(!Prepare())return;ready=true;}
            if(step.Value!=action)Execute(step.Value);
            stable&=a&&a.persistentID.Id==pilotId&&a.Player==pilot&&pilot.Aircraft==a&&
                team&&team.Vehicle&&team.Vehicle.persistentID.Id==identity&&
                team.AliveCount==6&&mount&&mount.ammo==1&&Transport.Fresh(a).Length==1&&
                spare&&spare.Vehicle&&spare.Vehicle.persistentID.Id==spareId&&spare.Mode==SquadMode.Ground&&spare.AliveCount==6;
            if(!stable)throw new InvalidOperationException("pilot, cargo or spare squad changed");
            actual=0;
            for(int i=0;i<team.Members.Length;i++)if(VcsLink.Active(team,i))actual++;
            Check(actual<=1,"soldier controlled twice");
            claimed=actual==1&&(asPilot?VcsLink.Local!=team:VcsLink.Local==team);
            bool registered=a.GetComponentsInChildren<RecoveredCargo>(true).Count(m=>m&&m.Squad==team&&m.Available&&a.weaponStations.Contains(m.Station))==1;
            aboard=claimed&&team.Mode==SquadMode.Carried&&team.CarrierId==a.persistentID.Id&&registered&&
                Transport.SeatsUsed(a)==12&&Transport.Carried(a).Length==1&&Empty;
            if(aboard)flown=true;
            if(Card!=null&&!string.IsNullOrEmpty(Read<string>(Card,"Sender"))&&Read<string>(Card,"Sender")!="Logical crew test")named=true;
            if((asPilot?VcsTransport.PilotStatus:VcsJourney.Phase)=="CREW EN ROUTE"&&team.Mode==SquadMode.Carried)approved=true;
            free=Empty&&(!host||!VcsTransport.Assigned(a)&&!VcsTransport.Assigned(spare)&&
                !VcsTransport.Assigned(team)&&!VcsTransport.Assigned(other));
            finished=flown&&free&&actual==0&&team.Mode==SquadMode.Carried&&registered&&Transport.SeatsUsed(a)==12;
        }
        catch(Exception e){Fail(e);}
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"pilot",asPilot},{"step",action},{"errors",errors},{"note",note??""},
        {"stable",stable},{"empty",free},{"claimed",claimed},{"aboard",aboard},{"lease",actual},
        {"status",VcsTransport.PilotStatus??""},{"approval",approved},{"paired",paired},{"names",named},
        {"overlap",overlap},{"isolated",isolated},{"cycle",cycle},{"released",finished},
        {"menu",MenuReady&&Page=="Home"&&Field<uint>("quote")!=0&&((int)Call("FindNearest",true))>=0},
        {"confirm",MenuReady&&Page=="Cancel"},{"order",Card==null?"":Read<string>(Card,"Status")??""},
        {"receipt",Field<string>("info")??""},{"toast",Vcs.Notice??""},
        {"role",step==null?0:step.Value},{"pilotUnit",pilotId},{"guestUnit",passengerId},{"squad",identity},{"spare",spareId},
        {"page",Page},{"pending",Field<uint>("pending")},{"cards",Field<IList>("inbox").Count},{"crewReady",a&&pilot&&pilot.Aircraft==a&&a.Player==pilot},
        {"mode",team?team.Mode.ToString():""},{"seats",a?Transport.SeatsUsed(a):0}
    };
}
