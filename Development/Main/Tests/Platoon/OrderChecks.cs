
// In-memory inputs for Check-Orders.ps1. These deliberately simple doubles
// model external state only. The actual platoon, formation, follow and wheel
// handlers are read from Source on every run. No pathfinding or movement here.
class Live { public static implicit operator bool(Live item)=>item!=null; }
class FactionHQ:Live {}
class Player:Live { public FactionHQ HQ; public Aircraft Aircraft; public bool AircraftSpawnPending; }
class MountedUnit:Live {internal Aircraft attachedUnit;internal int ammo;}
class Aircraft:Unit
{
    internal bool Landed;
    internal Player Player;
    internal bool IsLanded()=>Landed;
    internal bool HasEjected()=>false;
    internal Aircraft rb=>this;
    internal Vector3 linearVelocity;
}
class DynamicMap:Live
{
    internal static DynamicMap i;
    internal static bool mapMaximized;
    internal Unit selected;
    internal void Maximize()=>mapMaximized=true;
    internal void SelectIcon(Unit v)=>selected=v;
    internal void UnselectAll()=>selected=null;
    internal void Minimize()=>mapMaximized=false;
}
class INetworkPlayer { public Player Player; }
static partial class GameManager
{
    internal static Player Local;
    internal static bool IsHeadless;
    internal static bool GetLocalPlayer<T>(out Player p){p=Local;return p;}
}
class NetworkManagerNuclearOption
{
    public static NetworkManagerNuclearOption i=new();
    public static bool IsLoaded=true;
    public NetworkManagerNuclearOption Server=>this;
    public bool Active=true;
}
static class MissionManager { internal static bool IsRunning=true; }
static class LevelInfo { internal static bool i=true; }
static class Time { internal static float time=1; internal static float unscaledTime=>time; }
record struct GlobalPosition(float x,float y,float z)
{
    internal Vector3 ToLocalPosition()=>new(x,y,z);
    public static GlobalPosition operator +(GlobalPosition at,Vector3 d)=>(at.ToLocalPosition()+d).ToGlobalPosition();
}
static class Coordinates
{
    internal static GlobalPosition ToGlobalPosition(this Vector3 p)=>new(p.x,p.y,p.z);
}
static class ParaFlight { internal static Vector3 Horizontal(Vector3 p)=>new(p.x,0,p.z); }
struct PersistentID
{
    public uint Id;
    public static Dictionary<uint,Unit> Units=new();
    public bool TryGetUnit(out Unit unit)=>Units.TryGetValue(Id,out unit);
}
class Transform:Live { public Vector3 position,forward=Vector3.forward; }
class Unit:Live
{
    internal class Definition { public string unitName="Tank"; }
    internal Definition definition=new();
    public Transform transform=new();
    public PersistentID persistentID;
    public uint NetId;
    public bool disabled,IsServer=true,isActiveAndEnabled=true,Visible=true;
    internal bool IsSlung()=>this is GroundVehicle v&&v.Slung;
    public FactionHQ NetworkHQ;
    public Holder HQ=>new Holder(NetworkHQ);
    public record Holder(FactionHQ Value);
    public Squad Team;
    public T GetComponent<T>() where T:class=>Team as T;
    public bool TryGetComponent<T>(out T component) where T:class { component=Team as T;return component!=null; }
}
class VehicleWaypoint {}
class PathfindingAgent
{
    public Transform Target;
    public bool Bridge;
    public bool IsOnBridge()=>Bridge;
}
static class F
{
    internal static void Set(GroundVehicle v,string key,GlobalPosition mark)
    {if(key!="destination")throw new Exception("Fixture missing "+key);v.Destination=mark;}
    internal static T Get<T>(object instance,string key)=>key switch
    {
        "pathfinder"=>(T)(object)((GroundVehicle)instance).Path,
        "movingTarget"=>(T)(object)((PathfindingAgent)instance).Target,
        "savedWaypoints"=>(T)(object)((GroundVehicle)instance).Saved,
        _=>throw new Exception("Fixture missing "+key)
    };
}
class UnitCommand:Live
{
    public GroundVehicle Vehicle;
    public Player player;
    public GlobalPosition position;
    public bool isUnitGroupCommand;
    public int Issued;
    public float time;
    public UnitCommand GetCommandCached()=>this;
}
partial class GroundVehicle:Unit
{
    public UnitCommand UnitCommand;
    public GroundVehicle(){UnitCommand=new UnitCommand{Vehicle=this};}
    public bool Held,Driven,Booked,Blocked,Handling,Slung;
    public PathfindingAgent Path=new();
    public List<VehicleWaypoint> Saved=new();
    public GroundVehicle rb=>this;
    public Vector3 linearVelocity;
    public Vector3 Projection;
    public bool DiagonalOnly;
    public GlobalPosition Destination;
    public GlobalPosition GetDestination()=>Destination;
    public bool GetHoldOrderedByPlayer()=>Held;
    public void SetHoldPosition(bool hold,bool manual)=>Held=hold;
}
static class NativeDestinationApi
{
    public static bool TrySend(UnitCommand cmd,GlobalPosition mark,Player p)
    {
        // Native ServerSetDestination updates the cache first. The vehicle then
        // rewrites the command by reference on dry ground, or ignores it on a bridge.
        var v=cmd.Vehicle;
        cmd.player=p;cmd.position=mark;cmd.time=Time.time;v.Held=false;cmd.Issued++;
        if(!v.Path.IsOnBridge())v.Destination=cmd.position=mark+v.Projection;
        return true;
    }
}
static class WalkSurface
{
    public static bool GroundNear(Vector3 p,GroundVehicle v,GroundVehicle other,float a,float b,float c,out Vector3 foot)
    {
        foot=p;
        return !v.Blocked&&(!v.DiagonalOnly||Mathf.Abs(p.x)>1&&Mathf.Abs(p.z)>1);
    }
    public static bool Free(Vector3 p,GroundVehicle v,GroundVehicle other)=>!v.Blocked;
}
static class SquadCommandUI
{
    public static bool TryMapGround(GlobalPosition p,out GlobalPosition ground){ground=p;return p.x>-5000;}
}
static class Vcs { public static string Notice;public static void Notify(string message)=>Notice=message; }
static class VcsManifest {internal static void ClearSelection(){clears++;} internal static int clears;internal static bool Pending;internal static bool Receipt(Result result)=>false;}
static class VcsDeath {internal static bool Blocked;}
enum Recording { Buckle }
static class VcsSoundPack {internal static bool Play(string name,Recording recording=default,float volume=1)=>true;}
static class VcsJourney
{
    internal const byte Destination=33,Cancel=38;
    internal static bool IsExit(byte action)=>action>=35&&action<=Cancel;
    internal static void Cancelled(){}
}
static class VcsAudio { public static void Cue(int key){} }
static class SquadNet
{
    public static bool Dirty;
    public static HashSet<INetworkPlayer> peers=new();
    public static Player ResolvePlayer(INetworkPlayer peer)=>peer.Player;
    public static bool VisibleTo(INetworkPlayer peer,Unit v)=>v.Visible;
    public static INetworkPlayer Receiver;
    public static void SendAuthenticated(INetworkPlayer peer,byte kind,byte[] b)
    {
        if(kind==VcsDeployment.PlatoonReport&&Receiver==peer)VcsDeployment.SectionUpdate(b);
    }
}
static class VcsTransport
{
    public static Squad Requested;
    internal static void RequestMenu(Squad team)=>Requested=team;
    internal static int Recovery;
    public static bool Assigned(GroundVehicle v)=>v.Booked;
    public static bool Assigned(Squad s)=>s.Booked;
    internal static bool PendingHandoff(Squad s,INetworkPlayer peer)=>s.Booked;
    internal static Squad HandedOff;
    internal static void HandOffWing(Squad s,Player p,Aircraft a)=>HandedOff=s;
    public static bool CanOrderPassengers(Squad s,Player p)=>s.Player==p;
    public static void RecoverRoute(GroundVehicle v,GlobalPosition pt,ref float next,ref int turns,float last)=>Recovery++;
}
enum VehicleSeat {Commander,Driver,Gunner}
partial class Lease
{
    internal Player Player;
    internal INetworkPlayer Peer;
    internal GroundVehicle Ground;
    internal uint Token;
    internal VehicleSeat Role;
    internal bool Helm=true,Manual,ParkBrake,Door,Brake;
    internal uint Waiting;
    internal float ReplyBy,NextMove;
    internal Lease Input=>this;
}
internal static partial class VcsVehicle
{
    internal static Lease mine;
    internal static bool Pending,ConsoleRouteBrake;
    static bool CanMarkRoute=>mine.Helm;
    static bool Riding(Squad team,GroundVehicle v)=>team!=null&&team.CarrierId==v.persistentID.Id;
    static bool Crewed(Unit v,VehicleSeat role)=>v is GroundVehicle hull&&Occupied(hull,role,mine);
    static bool Eligible(Unit v)=>v is GroundVehicle hull&&GroundEligible(hull,GameManager.Local);
    internal static void Take(Unit v){Selection=v;Pending=true;}
    internal static void Release(){active.Remove(mine);mine=null;}
    const int RouteHold=1;
    static void CrewAction(int action){mine.Ground.Held=action==RouteHold;}
    static void Order(Vector3 p)=>NativeDestinationApi.TrySend(mine.Ground.UnitCommand,p.ToGlobalPosition(),mine.Player);
    internal static Unit Local=>mine?.Ground;
    internal static Unit Selection;
    internal static Unit Selected()=>Selection;
    internal static bool Active=>mine!=null;
    internal static bool Door=>false;
    internal static List<Lease> active=new();
    internal static Dictionary<GroundVehicle,Player> owners=new();
    static Lease Owned(INetworkPlayer peer)=>active.Find(s=>s.Peer==peer);
    static bool Usable(Lease l)=>GroundEligible(l.Ground,l.Player);
    static bool Occupied(GroundVehicle v,VehicleSeat role,Lease l)=>active.Any(s=>s!=l&&s.Ground==v&&s.Role==role);
    static bool GroundEligible(GroundVehicle v,Player p)=>v&&!v.disabled&&v.NetworkHQ==p.HQ&&!v.Slung&&v.Team==null;
    static bool Driving(GroundVehicle v)=>v.Driven;
    static bool Handling(GroundVehicle v)=>v.Handling;
}
class GroundTransport
{
    internal static Dictionary<uint,object> active=new();
    internal static Dictionary<GroundVehicle,object> escorts=new();
    internal static Squad Passenger(GroundVehicle v)=>null;
}
internal static partial class VcsGroundTransport
{
    class Transfer
    {
        public GroundVehicle Vehicle;
        public bool Unloading,PostureOwned,LocalMoveActive,Holding,Assault,Recovery;
        public object Trip,ExitRequest;
    }
    static bool CurrentPassenger(Squad s,out Transfer t){t=null;return false;}
    static Transfer State(Transfer t)=>t;
}

enum SquadMode { Ground,Carried,Deploying,Paradropping,Boarding,Ejected }
static class VcsTransit
{
    internal static bool OnFoot(Squad s,int i)=>s&&(s.Mode==SquadMode.Ground||
        (s.Mode==SquadMode.Deploying||s.Mode==SquadMode.Paradropping)&&i>=0&&i==s.EarlyFeet);
}
class Member { public Member Model=>this;public bool Dead;internal VcsMotor.Drive Drive=new(); }
partial class Squad:Live
{
    internal GroundVehicle Vehicle;
    internal Transform transform=>Vehicle.transform;
    internal int Index=0,AliveCount=8,EarlyFeet=-1;
    internal Member[] Members=Enumerable.Range(0,8).Select(i=>new Member()).ToArray();
    internal uint CarrierId,GroundOrderRevision,Token,CommandPlayerId;
    internal ulong CommandOwner;
    internal Player Player;
    internal SquadMode Mode;
    internal bool Server=true,Initialized=true,HoldFire,HasDestination,HasPendingManualOrder,HasPendingObjective,
        ManualDestination,AutonomousObjectives,EditorRoutePaused,EditorHold,AutoRescue,Booked;
    internal Live GroundPickupCarrier,F7PickupAircraft,Passage,ShelterSlots,Engagement,ChargeOrder,AfterShelterPickup,ShelterApproachFeet;
    internal float WalkingSpeed,BlockedRetryAt,SafeDropUntil;
    internal GlobalPosition Destination,PendingObjective,PendingManualDestination;
    internal List<GlobalPosition> Queue=new();
    internal Squad Combat=>this;
    internal ushort ProneMask;
    internal bool TryGetComponent<T>(out T component) where T:class { component=null;return false; }
}
class EngineeringWork {internal bool ordered;internal static bool Backing(Squad s)=>false;}
static class UrbanShelter {internal static bool IsApproaching(Squad s)=>false;internal static GlobalPosition StreetOrder(Squad team,GlobalPosition mark)=>mark;}
static class FieldOperators {internal static bool Detached(Member m)=>false;}
static class Emplacements {internal static bool Deployed(Squad s,Member m,float speed)=>false;}
static class VcsMedical {internal static bool Treating(Member m)=>false;internal static bool Dragging(Member m)=>false;}
static class VcsMedicalEvac {internal static Squad Inbound;internal static bool Waiting(Squad s)=>s==Inbound;internal static bool Assigned(Squad s)=>Waiting(s);}
static class VcsCabin {internal static bool Converted(Squad s)=>s.Mode==SquadMode.Carried;}
static class MortarOrders {internal static bool HasMission(Squad s)=>false;}
static class Motorbikes {internal static bool Riding(Squad s)=>false;internal static float Speed(Squad s)=>3.4f;}
static class VcsMotorcycle {internal static bool Assigned(Squad s)=>false;}
static class CombatProne {internal static void Apply(Squad s,ushort low){}}
static class SFRescue {internal static bool Owns(Squad s)=>false;internal static void Set(Squad s,bool rescue)=>s.AutoRescue=rescue;}
static class SquadOwnership {
    internal static bool CanCommand(Squad s,Player p)=>s.Player==p;
    internal static bool HasOwner(Squad s)=>s.Player!=null;
    internal static void SetOwner(Squad s,Player p)=>s.Player=p;
}
static class VcsRules {internal static int Leader(Squad s)=>s.Index; internal static bool Eligible(Squad s,int i)=>i>=0&&i<s.Members.Length&&!s.Members[i].Dead;}
internal static partial class VcsLink
{
    internal static void Take(Squad team,int i){Local=team;team.Index=i;team.Token=999;}
    internal static void Release(){Local.Token=0;Local=null;}
    internal static Squad Local;
    internal static int Index=>Local.Index;
    internal static bool Pending=false;
    internal static bool PassengerReserved(Squad s)=>s.Booked;
    internal static uint Assignment(Squad s)=>s?.Token??0;
    internal static int ControlledMember(Squad s)=>s.Index;
    internal static Squad Controlled(INetworkPlayer peer)=>Local?.Player==(peer?.Player??GameManager.Local)?Local:null;
    internal static bool Controls(Player p,Squad s)=>s.Player==p&&s.Token!=0;
    internal static bool Active(Squad s,int i)=>i==s.Index&&s.Token!=0;
    internal static void CancelFollowOnMove(Squad s){}
    internal static Vector3 MemberFeet(Squad s,int index)=>new(12+index,0,45);
}
internal static partial class VcsSquadTactics
{
    internal enum Form {Auto,Spread,Cover,File}
    internal class Team
    {
        public uint Revision;
        public bool Active,Suppressing,Disperse,WaitingForWalkers;
        public object Posts,Poses;
        public ushort Low,Returning;
        public Form Formation,Posture;
        public float NextProbe,NextPosture,NextSync;
    }
    internal static Team State=new();
    internal static Team Find(Squad s)=>State;
}
static class MapRoutes
{
    internal static int Count(Squad s)=>s.Queue.Count;
    internal static GlobalPosition[] Pending(Squad s)=>s.Queue.ToArray();
    internal static void Restore(Squad s,GlobalPosition[] q){s.Queue=new(q);s.HasDestination=s.ManualDestination=true;s.Destination=q[0];}
}
static class NavigationPolicy
{
    internal static void Hold(Squad s,bool explicitOrder=true)
    {
        if(explicitOrder)s.GroundOrderRevision++;
        s.Queue.Clear();s.HasDestination=s.HasPendingManualOrder=s.AutonomousObjectives=s.ManualDestination=false;
        s.EditorRoutePaused=true;
    }
    internal static void RememberManual(Squad s,GlobalPosition p){s.PendingManualDestination=p;s.HasPendingManualOrder=true;}
    internal static void RememberObjective(Squad s,GlobalPosition p){s.PendingObjective=p;s.HasPendingObjective=true;}
}
static class GroundMovement
{
    internal static bool SetDestination(Squad s,GlobalPosition p,bool manual,bool boardingApproach)
    {s.Destination=p;s.HasDestination=true;s.ManualDestination=manual;return true;}
}
static class MapOrderReceipt
{
    public struct Result {public uint Id; public int Accepted,Requested;public string Text;}
    static uint sequence;
    public static uint NextId()=>++sequence;
    internal static void Send(byte[] packet)=>VcsOrders.Transport(packet);
    static Squad target;
    static GlobalPosition goal;
    static bool queue;
    public static byte[] Ground(uint id,byte action,uint[] ids)=>throw new NotSupportedException();
    public static byte[] Route(uint id,Squad[] squads,GlobalPosition p,bool append)
    {target=squads.Single();goal=p;queue=append;return Array.Empty<byte>();}
    public static Result Apply(Player p,byte[] b)
    {
        if(!queue)target.Queue.Clear();
        target.Queue.Add(goal);
        target.GroundOrderRevision++;
        return new Result{Accepted=1,Requested=1};
    }
}
internal static partial class VcsOrders
{
    static uint pending;
    static float deadline;
    static string label;
    static bool pendingZone,pendingFollow,pendingGroup,pendingDoor,cancelling;
    internal static byte[] Packet;
    internal static Result Last;
    internal static Result Apply(Player p,INetworkPlayer peer,byte[] b)
    {
        var r=new Result{Id=BitConverter.ToUInt32(b,0)};
        return b[4] switch {
            VcsDeployment.PlatoonAction=>VcsDeployment.ApplyPlatoon(p,peer,b,r),
            VcsDeployment.GroupOrder=>VcsDeployment.ApplyGroup(p,peer,b,r),
            VcsFollow.Action=>VcsFollow.Apply(p,peer,b,r),
            _=>throw new NotSupportedException()
        };
    }
    internal static bool Delay;
    internal static void Transport(byte[] packet)
    {
        Packet=packet;
        if(!Delay)Receipt(Last=Apply(GameManager.Local,SquadNet.Receiver,packet));
    }
}
internal static partial class VcsDeployment
{
    static bool compact;
    // Seed only the native manifest and the passenger's existing seat lease.
    // Production ticks own the cabin report and any subsequent wing attachment.
    internal static void BoardTest(Player captain,INetworkPlayer peer,Squad[] rows)
    {
        var plane=new Aircraft{Player=captain,NetworkHQ=captain.HQ,NetId=5001};
        var stick=new AirStick{Aircraft=plane,Net=plane.NetId,Carrier=501,Captain=captain};
        foreach(var squad in rows)
        {
            squad.Mode=SquadMode.Carried;squad.CarrierId=stick.Carrier;
            bool lead=squad==rows[0];
            if(!lead)squad.Player=null;
            stick.Rows.Add(new Rail{Live=squad,Converted=true,Joined=lead,Player=lead?captain:null,
                Peer=lead?peer:null,Revision=squad.GroundOrderRevision});
        }
        sticks.Add(stick);
    }
    internal static readonly List<uint> group=new();
    static int focus=-1; static uint pending;
    const int Capacity=12; const float Period=90; const byte Report=120;
    static uint enterId,deployFrom;
    static int enterSeat,points;
    static float expiration,readyAt,nextPoints;
    static string status;
    class Hangar { internal void ResetDraft(){} }
    class Menu:Live
    {
        internal Menu gameObject=>this;
        internal bool activeInHierarchy;
        internal void ReturnToMap(){}
    }
    static Hangar hangar; static Menu menu;
    static void HangarTick(){}
    static void Close(){}
    internal static bool Joining=>enterId!=0;
    internal static void DeliveryTest(Unit lead,byte seat=0,bool join=true)
    {
        pending=701;deployFrom=VcsLink.Assignment(VcsLink.Local);
        byte[] report=new byte[12];
        BitConverter.GetBytes(pending).CopyTo(report,0);
        report[5]=1;report[6]=join?(byte)1:(byte)0;report[7]=seat;
        BitConverter.GetBytes(lead.persistentID.Id).CopyTo(report,8);
        Receive(Report,report);
    }
    static string[] labels={"ALPHA","BRAVO","CHARLIE","DELTA"};
    internal static void TickTest(float step){Time.time+=step;PlatoonTick();}
    internal static void ToggleTest(GroundVehicle v){VcsVehicle.Selection=v;Toggle(v.Team,GameManager.Local);}
    internal static int CountTest=>sections.Count;
    internal static void LayoutTest(byte type,byte gap){shape=(Shape)type;interval=gap;}
    internal static void StartTest(Player p,INetworkPlayer peer,uint request,params GroundVehicle[] vehicles)
    {
        BeginRoster(request);StartAirbasePlatoon(p,peer,request,new List<GroundVehicle>(vehicles));
    }
    internal static void ResetTest(){PlatoonClear();group.Clear();}
}

public static partial class OrderChecks
{
    static int checks;
    static uint next;
    static Player local,second;
    static INetworkPlayer peer;
    static GroundVehicle Make(Player p)
    {
        uint id=++next;
        var v=new GroundVehicle{persistentID=new PersistentID{Id=id},NetId=500+id,NetworkHQ=p.HQ};
        PersistentID.Units[id]=v;
        return v;
    }
    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidDataException(reason);
        checks++;
    }
    static void Near(Vector3 a,Vector3 b,string reason)=>Check((a-b).sqrMagnitude<.01f,reason);
    static void Select(params GroundVehicle[] vehicles)
    {
        VcsDeployment.group.Clear();
        VcsDeployment.group.AddRange(vehicles.Select(v=>v.persistentID.Id));
    }
    static Squad Team(Player p)
    {
        var v=Make(p);
        return v.Team=new Squad{Player=p,Vehicle=v};
    }
    static void AssertPickupReservations()
    {
        var patient=Team(local);var other=Team(local);var hull=Make(local);
        var mark=new GlobalPosition(180,0,90);
        for(int i=0;i<5;i++)
        {
            patient.GroundPickupCarrier=i==0?new Live():null;
            patient.F7PickupAircraft=i==1?new Live():null;
            patient.AfterShelterPickup=i==2?new Live():null;
            patient.Booked=i==3;
            VcsMedicalEvac.Inbound=i==4?patient:null;
            Select(patient.Vehicle);
            for(byte op=0;op<=3;op++)
            {
                VcsDeployment.SendFormation(local,op==3?(byte)2:op,mark,op==3);
                Check(VcsOrders.Last.Requested==1&&VcsOrders.Last.Accepted==0&&patient.GroundOrderRevision==0,
                    "Pickup "+i+" interrupted by group operation "+op);
            }
            Select(patient.Vehicle,other.Vehicle,hull);
            VcsDeployment.SendFormation(local,2,mark,false);
            Check(VcsOrders.Last.Requested==3&&VcsOrders.Last.Accepted==2&&patient.GroundOrderRevision==0&&
                other.Queue.Single()==mark&&hull.UnitCommand.Issued==i+1,"Reserved slot displaced an available driver or team");
        }
        VcsMedicalEvac.Inbound=null;
        VcsDeployment.SendFormation(local,2,mark,false);
        Check(VcsOrders.Last.Accepted==3&&patient.GroundOrderRevision==1,"Released pickup still blocked group orders");
        GroundTransport.escorts.Add(hull,new object());
        int before=hull.UnitCommand.Issued;
        VcsDeployment.SendFormation(local,2,mark,false);
        Check(VcsOrders.Last.Accepted==2&&hull.UnitCommand.Issued==before&&!VcsVehicle.CanDirectGroup(hull,local,null),
            "Empty transport diverted from its dismounted infantry");
        GroundTransport.escorts.Remove(hull);
        Check(VcsVehicle.CanDirectGroup(hull,local,null),"Released escort stayed reserved");
    }
    static void AssertLayouts()
    {
        var teams=new[]{Team(local),Team(local),Team(local),Team(local)};
        var vehicle=Make(local);
        int layouts=0;
        for(byte k=0;k<5;k++)for(byte gap=0;gap<3;gap++)for(int heading=0;heading<360;heading+=15)
        {
            VcsDeployment.LayoutTest(k,gap);
            float a=heading*Mathf.Deg2Rad;
            var axis=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
            var right=Vector3.Cross(Vector3.up,axis);
            var center=axis*400;
            var mark=center.ToGlobalPosition();
            Select(teams.Select(s=>s.Vehicle).ToArray());
            VcsDeployment.SendFormation(local,2,mark,false);
            Check(VcsOrders.Last.Accepted==4,"Foot order count");
            float depth=0;
            for(int i=0;i<4;i++)
            {
                var delta=teams[i].Queue.Single().ToLocalPosition()-center;
                float spacing=new[]{24f,42f,70f}[gap];
                float row=(i+1)/2;
                float side=(i%2==1?-1:1)*row;
                float x=k switch {0=>side*(spacing-1),1=>0,2=>side*spacing,3=>-i*(spacing-1),_=>i*(spacing-1)};
                float z=k switch {0=>-row*spacing,2=>0,_=>-i*spacing};
                Near(delta,right*x+axis*z,"Foot layout "+k+" at "+heading);
                if(i==2)depth=-z;
            }
            Select(teams[0].Vehicle,teams[1].Vehicle,teams[2].Vehicle,vehicle);
            VcsDeployment.SendFormation(local,2,mark,false);
            Check(VcsOrders.Last.Accepted==4,"Mixed order count");
            Near(vehicle.GetDestination().ToLocalPosition(),center-axis*(depth+42),"Vehicle blocks a foot slot");
            int issued=vehicle.UnitCommand.Issued;
            VcsDeployment.SendFormation(local,2,(center+right*120).ToGlobalPosition(),true);
            Check(VcsOrders.Last.Accepted==3&&vehicle.UnitCommand.Issued==issued,"Appending modified driver route");
            Check(teams.Take(3).All(s=>s.Queue.Count==2),"Lost foot waypoint");
            layouts++;
        }
        Check(layouts==360,"Missing layouts");
    }
    static void AssertFollow()
    {
        var s=VcsLink.Local=Team(local);
        Select(s.Vehicle);
        s.Token=101;
        var saved=new[]{new GlobalPosition(2,0,20),new GlobalPosition(12,0,60)};
        for(int i=0;i<8;i++)
        {
            s.Index=i;s.Token++;
            MapRoutes.Restore(s,saved);
            VcsFollow.Toggle(s);
            Check(VcsFollow.Active(s)&&s.Queue.Count==0,"Follow from soldier "+i);
            var packet=VcsOrders.Packet;
            VcsFollow.Tick();
            Check(s.Destination==VcsLink.MemberFeet(s,i).ToGlobalPosition(),"Wrong caller");
            Check(VcsOrders.Apply(second,peer,packet).Accepted==0,"Other player gained follow");
            VcsFollow.Toggle(s);
            Check(!VcsFollow.Active(s)&&s.Queue.SequenceEqual(saved),"Saved route lost");
            s.Token++;
            Check(VcsOrders.Apply(local,null,packet).Accepted==0,"Old assignment replay");
        }
        VcsFollow.Toggle(s);VcsFollow.Tick();
        var leg=new GlobalPosition(50,0,60);
        VcsDeployment.SendFormation(local,2,leg,true);
        Check(!VcsFollow.Active(s)&&s.Queue.SequenceEqual(saved.Append(leg)),"Queued behind temporary follow goal");
        var full=Enumerable.Range(1,16).Select(i=>new GlobalPosition(i,0,i)).ToArray();
        MapRoutes.Restore(s,full);VcsFollow.Toggle(s);
        VcsDeployment.SendFormation(local,2,leg,true);
        Check(VcsOrders.Last.Accepted==0&&VcsFollow.Active(s),"Full queue interrupted follow");
        VcsFollow.Toggle(s);
        Check(s.Queue.SequenceEqual(full),"Full queue damaged");
        s.Booked=true;
        VcsFollow.Acquired(local,null,s,s.Index);
        Check(!VcsFollow.Active(s),"Automatic follow overrode transport hold");
        VcsFollow.Toggle(s);
        Check(VcsFollow.Active(s),"Manual follow prevented during approach");
        VcsFollow.Released(s,s.Token);
        Check(!VcsFollow.Active(s)&&s.Queue.SequenceEqual(full),"Handback lost route");
        s.Booked=false;
        VcsFollow.Toggle(s);
        VcsDeployment.SendFormation(local,2,leg,false);
        Check(!VcsFollow.Active(s),"Follow inherited after a newer move in the same frame");
        VcsFollow.Tick();
        Check(s.Queue.SequenceEqual(new[]{leg})&&!VcsFollow.Active(s),"Manual route overwritten by stale follow");
        s.ChargeOrder=new Live();
        VcsFollow.Toggle(s);
        Check(!VcsFollow.Active(s)&&s.Queue.Count==1,"Demolition task interrupted");
        s.ChargeOrder=null;
    }
    static void AssertProjectedRoutes()
    {
        var lead=Make(local);var a=Make(local);var b=Make(local);var c=Make(local);
        var lease=VcsVehicle.mine=new Lease{Player=local,Ground=lead,Token=53,Role=VehicleSeat.Commander};
        VcsVehicle.active.Add(lease);
        // SquadMapUI targets are above the terrain. Model dry-ground projection
        // plus a small XZ round trip through local coordinates.
        a.Projection=new Vector3(.001f,-.15f,-.001f);
        b.Projection=new Vector3(0,-.15f,0);c.Projection=new Vector3(0,-.05f,0);
        Select(lead,a,b,c);
        VcsDeployment.LayoutTest(0,0);
        VcsDeployment.EscortRequest(true);
        var wings=new[]{a,b,c};
        foreach(var v in wings)Check(VcsDeployment.WingLabel(v)=="MOVE","Native ground adjustment rejected");
        VcsDeployment.TickTest(2.4f);
        Check(wings.All(v=>VcsDeployment.Escorting(v)&&v.UnitCommand.Issued==1),"Dropped or reissued projected orders");
        VcsDeployment.Respace(1,false);
        Check(VcsOrders.Last.Accepted==3&&wings.All(v=>v.UnitCommand.Issued==2),"Lost layout request after terrain snap");
        VcsDeployment.Respace(1,true);
        Check(VcsOrders.Last.Accepted==3&&wings.All(v=>v.UnitCommand.Issued==3),"Lost spacing request after terrain snap");
        for(int i=0;i<3;i++)Near(wings[i].GetDestination().ToLocalPosition(),
            -Vector3.forward*(42f*(i+1))+wings[i].Projection,"Projected column slot");
        // Even a new human command to the same point should end that assignment.
        VcsDeployment.TickTest(.95f);
        a.Projection=Vector3.zero;
        var same=a.GetDestination();
        NativeDestinationApi.TrySend(a.UnitCommand,same,local);
        VcsDeployment.Respace(-1,true);
        Check(!VcsDeployment.Escorting(a)&&a.GetDestination()==same&&VcsOrders.Last.Accepted==2,"Fresh same-point order overridden");
        Select(b);
        var mark=new GlobalPosition(25,1,100);
        b.Path.Bridge=true;
        var before=b.GetDestination();
        int calls=b.UnitCommand.Issued;
        VcsDeployment.SendFormation(local,2,mark,false);
        Check(VcsOrders.Last.Accepted==0&&b.GetDestination()==before&&b.UnitCommand.Issued==calls,"Bridge request changed native state");
        VcsDeployment.TickTest(3);
        Check(VcsDeployment.Escorting(b),"Bridge refusal lost ownership");
        b.Path.Bridge=false;
        VcsDeployment.SendFormation(local,2,mark,false);
        Check(VcsOrders.Last.Accepted==1&&!VcsDeployment.Escorting(b)&&b.GetDestination()==mark+b.Projection,"Projected group move did not detach");
        VcsDeployment.EscortRequest(false);
        Check(!b.Held&&c.Held&&VcsDeployment.CountTest==0,"Halt clobbered projected group move");
        VcsVehicle.active.Remove(lease);
        VcsVehicle.mine=null;
    }
    // Delay the real Send/Receipt path while exercising both server decisions
    // and reliable snapshots. A second command can replace the HUD notice.
    static void AssertDelayedRoster()
    {
        var lead=Make(local);var a=Make(local);var b=Make(local);
        var lease=VcsVehicle.mine=new Lease{Player=local,Ground=lead,Token=60,Role=VehicleSeat.Commander};
        VcsVehicle.active.Add(lease);
        Select(lead,a);
        VcsDeployment.LayoutTest(0,0);
        VcsOrders.Delay=true;
        bool Listed(GroundVehicle v)=>VcsDeployment.group.Contains(v.persistentID.Id);
        byte[] Toggle(GroundVehicle v){VcsDeployment.ToggleTest(v);return VcsOrders.Packet;}
        Result Apply(byte[] packet)=>VcsOrders.Apply(local,null,packet);
        void Receipt(byte[] packet,int accepted)=>VcsOrders.Receipt(new Result{
            Id=BitConverter.ToUInt32(packet,0),Requested=1,Accepted=accepted,Text=accepted>0?"OK":"Cooldown"});

        VcsDeployment.EscortRequest(true);
        var start=VcsOrders.Packet;
        Check(VcsDeployment.PlatoonPending&&Toggle(a)==start&&Listed(a),"Initial request allowed local removal");
        var formed=Apply(start);
        Check(VcsDeployment.PlatoonPending&&VcsDeployment.WingCount==1&&Toggle(a)==start,"Initial report bypassed receipt");
        VcsOrders.Receipt(formed);
        Check(!VcsDeployment.PlatoonPending&&VcsDeployment.Linked,"Initial grant not settled");

        var attach=Toggle(b);
        Check(VcsDeployment.PlatoonPending&&!Listed(b)&&Toggle(b)==attach,"Repeated Insert edited pending attach");
        Receipt(start,1);
        Check(VcsDeployment.PlatoonPending&&!Listed(b),"Unrelated receipt committed attach");
        var order=new byte[5];BitConverter.GetBytes(MapOrderReceipt.NextId()).CopyTo(order,0);order[4]=VcsFollow.Action;
        VcsOrders.Send(order,"Follow");
        string notice=Vcs.Notice;
        var attached=Apply(attach);
        Check(VcsDeployment.WingCount==2&&!Listed(b)&&VcsDeployment.PlatoonPending,"Section alone committed attach");
        VcsOrders.Receipt(attached);
        Check(Listed(b)&&!VcsDeployment.PlatoonPending&&Vcs.Notice==notice,"Newer notification swallowed roster reply");
        Receipt(attach,1);
        Check(VcsDeployment.group.Count==3,"Duplicate grant added duplicate entry");

        var detach=Toggle(b);
        Check(Listed(b)&&Toggle(b)==detach&&VcsDeployment.PlatoonPending,"Duplicate Insert removed pending wing");
        Receipt(detach,0);
        Check(Listed(b)&&VcsDeployment.Escorting(b)&&!VcsDeployment.PlatoonPending,"Cooldown lost active follower");
        detach=Toggle(b);
        Receipt(detach,1);
        Check(VcsDeployment.PlatoonPending&&Listed(b),"Positive receipt alone removed active follower");
        Check(Apply(detach).Accepted==1&&!Listed(b)&&!VcsDeployment.PlatoonPending&&b.Held,"Late detach report not applied");

        var other=Make(local);var lost=Make(local);lost.disabled=true;
        Select(lead,a,other,lost);
        b.Booked=true;
        attach=Toggle(b);
        Check(Listed(lost)&&!Listed(b),"Unconfirmed request evicted old roster entry");
        var rejected=Apply(attach);
        VcsOrders.Receipt(rejected);
        Check(rejected.Accepted==0&&Listed(lost)&&!Listed(b)&&!VcsDeployment.PlatoonPending,"Reserved driver displaced roster entry");
        b.Booked=false;
        VcsOrders.Receipt(Apply(Toggle(b)));
        Check(!Listed(lost)&&Listed(b)&&VcsDeployment.group.Count==4,"Successful request did not replace lost entry");
        VcsOrders.Receipt(Apply(Toggle(b)));
        Toggle(other);
        Check(!Listed(other)&&VcsDeployment.group.Count==2,"Local removal incorrectly required a host reply");

        VcsDeployment.Respace(1,true);
        var spacing=VcsOrders.Packet;
        VcsDeployment.Respace(1,false);
        Check(VcsOrders.Packet==spacing&&VcsDeployment.Spacing==24,"Unconfirmed layout became active");
        Receipt(spacing,0);
        Check(!VcsDeployment.PlatoonPending&&VcsDeployment.Spacing==24&&VcsDeployment.ShapeName=="WEDGE","Rejected layout persisted");

        attach=Toggle(b);
        uint oldKey=lease.Token;lease.Token++;lease.Role=VehicleSeat.Driver;
        VcsDeployment.ChangeSeat(local,null,lead,oldKey,lease.Token);
        VcsDeployment.TickTest(.4f);
        Check(!VcsDeployment.PlatoonPending&&VcsDeployment.Linked&&VcsDeployment.WingCount==1,"Pending edit outlived station");
        Check(Apply(attach).Accepted==0,"Former station attached a wing");
        var fresh=Toggle(b);
        Receipt(attach,1);
        Check(!Listed(b)&&VcsDeployment.PlatoonPending,"Former station receipt committed a newer edit");
        VcsDeployment.TickTest(4.5f);
        Check(!VcsDeployment.PlatoonPending&&!Listed(b),"Timeout left the roster locked");
        Receipt(fresh,1);
        Check(!Listed(b)&&!VcsDeployment.PlatoonPending,"Expired receipt rewrote the roster");

        // A delayed but genuine server attachment may arrive after the player
        // has filled every local slot. It must still be visible and removable.
        var spare=Make(local);Select(lead,a,other,spare);
        var original=VcsDeployment.group.ToArray();
        VcsOrders.Receipt(Apply(fresh));
        var rows=new int[4];
        int RowCount()=>VcsDeployment.PlatoonRows(local,rows);
        bool Visible(GroundVehicle v)=>rows.Take(RowCount()).Any(row=>VcsDeployment.PlatoonUnit(row,local)==v);
        Check(VcsDeployment.WingCount==2&&Visible(a)&&Visible(b)&&RowCount()==4,"Full MFD hid a late host grant");
        Check(VcsDeployment.group.SequenceEqual(original),"MFD resolution replaced a local entry");
        detach=Toggle(b);
        Check(VcsDeployment.PlatoonPending&&detach[17]==3,"Full roster blocked detaching an unlisted wing");
        VcsOrders.Receipt(Apply(detach));
        Check(!Visible(b)&&VcsDeployment.WingCount==1&&VcsDeployment.group.SequenceEqual(original),"Direct release changed other rows");
        Select(lead,a);

        // One driver may have an icon for the hull and one for the passenger.
        var passenger=Team(local);
        passenger.Mode=SquadMode.Carried;passenger.CarrierId=b.persistentID.Id;
        attach=Toggle(passenger.Vehicle);
        passenger.Mode=SquadMode.Ground;
        VcsOrders.Receipt(Apply(attach));
        Check(Listed(b)&&!Listed(passenger.Vehicle),"Dismounted passenger hid newly attached driver");
        passenger.Mode=SquadMode.Carried;
        Toggle(passenger.Vehicle);Toggle(b);
        Check(!Listed(b)&&Listed(passenger.Vehicle)&&VcsDeployment.Escorting(b)&&!VcsDeployment.PlatoonPending,
            "Removing one carrier alias detached its driver");
        Check(Visible(b)&&!rows.Take(RowCount()).Any(r=>r<0),"Carrier alias duplicated an MFD entry");
        VcsOrders.Receipt(Apply(Toggle(passenger.Vehicle)));
        Check(!Listed(passenger.Vehicle)&&!VcsDeployment.Escorting(b),"Final carrier alias failed to detach");
        VcsOrders.Receipt(Apply(Toggle(a)));
        Check(!Listed(a)&&!VcsDeployment.Linked&&VcsDeployment.WingCount==0&&!VcsDeployment.PlatoonPending,"Last wing did not settle");
        VcsOrders.Delay=false;
        VcsVehicle.active.Remove(lease);VcsVehicle.mine=null;
    }
    static void AssertOrders()
    {
        var lead=Make(local);
        var a=Make(local);var b=Make(local);var c=Make(local);var outsider=Make(local);
        var other=Make(second);var d=Make(second);
        var lease=VcsVehicle.mine=new Lease{Player=local,Ground=lead,Token=77,Role=VehicleSeat.Commander};
        var remote=new Lease{Peer=peer,Player=second,Ground=other,Token=78,Role=VehicleSeat.Commander};
        VcsVehicle.active.Add(lease);VcsVehicle.active.Add(remote);
        Select(lead,a,b,c);
        VcsDeployment.LayoutTest(1,1);
        VcsDeployment.EscortRequest(true);
        var original=VcsOrders.Packet;
        Check(VcsOrders.Last.Accepted==3&&VcsDeployment.Linked,"Initial formation");
        Check(VcsOrders.Apply(second,peer,original).Accepted==0,"Wrong commander");
        for(int len=0;len<20;len++)
            Check(VcsDeployment.ApplyPlatoon(local,null,new byte[len],default).Accepted==0,"Truncated packet");
        foreach(var bad in new[]{(5,255),(9,255),(13,255),(17,255),(18,5),(19,3)})
        {
            var packet=(byte[])original.Clone();packet[bad.Item1]=(byte)bad.Item2;
            Check(VcsOrders.Apply(local,null,packet).Accepted==0,"Malformed order at "+bad.Item1);
        }
        byte[] remoteOrder=(byte[])original.Clone();
        void Put(int at,uint value)=>BitConverter.GetBytes(value).CopyTo(remoteOrder,at);
        Put(5,remote.Token);Put(9,other.persistentID.Id);Put(13,other.NetId);
        Put(20,d.persistentID.Id);Put(24,d.NetId);
        Check(VcsOrders.Apply(second,peer,remoteOrder).Accepted==1&&VcsDeployment.CountTest==2,"Sections cross-assigned");
        var first=d.GetDestination();
        int commands=a.UnitCommand.Issued;
        uint oldKey=lease.Token;
        lease.Role=VehicleSeat.Driver;lease.Token=82;
        VcsDeployment.ChangeSeat(local,null,lead,oldKey,lease.Token);
        VcsDeployment.TickTest(.45f);
        Check(VcsDeployment.Linked&&VcsDeployment.Escorting(a)&&VcsDeployment.CountTest==2,"Seat switch lost wings");
        Check(a.UnitCommand.Issued==commands,"Seat switch rewrote the route");
        Check(VcsOrders.Apply(local,null,original).Accepted==0,"Old station request accepted");
        VcsDeployment.ChangeSeat(local,null,lead,oldKey,999);
        Check(VcsDeployment.Linked,"Stale seat event broke new lease");
        var manual=new GlobalPosition(400,0,20);
        NativeDestinationApi.TrySend(b.UnitCommand,manual,local);
        VcsDeployment.Respace(1,false);
        Check(VcsOrders.Last.Accepted==2&&!VcsDeployment.Escorting(b)&&b.GetDestination()==manual,"Recall during reformation");
        VcsDeployment.Respace(1,true);
        Check(b.GetDestination()==manual&&!VcsDeployment.Escorting(b),"Recalled after removal");
        VcsDeployment.ToggleTest(b);VcsDeployment.ToggleTest(b);
        Check(VcsDeployment.Escorting(b),"Explicit reattachment failed");
        VcsDeployment.TickTest(2);
        Check(VcsTransport.Recovery>0,"Stopped wing received no recovery check");
        int recovery=VcsTransport.Recovery;
        for(int i=0;i<48;i++)VcsDeployment.TickTest(.012f);
        Check(VcsTransport.Recovery==recovery,"Recovery exceeded throttle");
        for(int i=0;i<1000;i++)
        {
            var old=i%2==0?b:outsider;
            var add=i%2==0?outsider:b;
            VcsDeployment.ToggleTest(old);
            Check(!VcsDeployment.Escorting(old)&&old.Held&&VcsDeployment.CountTest==2,"Detach "+i);
            VcsDeployment.ToggleTest(add);
            Check(VcsDeployment.Escorting(add)&&!add.Held&&VcsDeployment.WingNumber(add)>0,"Attach "+i);
            VcsDeployment.Respace(i%3==0?-1:1,i%2==1);
            Check(VcsOrders.Last.Accepted==3&&VcsDeployment.group.Count==4,"Membership drift "+i);
            Check(d.GetDestination()==first&&d.UnitCommand.player==second,"Other section changed "+i);
        }
        // A short human takeover can start and end before the next AI tick.
        var relief=new INetworkPlayer{Player=new Player{HQ=local.HQ}};
        var visitor=new Lease{Peer=relief,Player=relief.Player,Ground=b,Token=900,Role=VehicleSeat.Driver};
        VcsVehicle.active.Add(visitor);
        VcsDeployment.ChangeSeat(visitor.Player,relief,b,0,visitor.Token);
        VcsVehicle.active.Remove(visitor);
        Check(!VcsDeployment.Escorting(b)&&!b.Held,"Short takeover did not detach without a forced halt");
        VcsDeployment.Respace(1,true);
        Check(!VcsDeployment.Escorting(b)&&VcsOrders.Last.Accepted==2,"Re-spacing recalled a new driver's hull");
        VcsDeployment.ToggleTest(b);VcsDeployment.ToggleTest(b);
        Check(VcsDeployment.Escorting(b),"Fresh explicit assignment after takeover");
        a.Driven=true;b.Booked=true;c.Held=true;
        VcsDeployment.TickTest(4);
        Check(!VcsDeployment.Linked&&VcsDeployment.CountTest==1&&VcsDeployment.Escorting(d),"Takeover or task did not release wings");
        VcsVehicle.active.Remove(remote);
        VcsDeployment.TickTest(4);
        Check(VcsDeployment.CountTest==0,"Lost commander left assignments");
        a.Driven=b.Booked=c.Held=false;
        a.UnitCommand.player=null;a.Blocked=true;b.Saved.Add(new VehicleWaypoint());c.Path.Target=new Transform();
        VcsDeployment.EscortRequest(true);
        Check(VcsOrders.Last.Accepted==1&&VcsDeployment.WingLabel(a)=="PATH","Saved or moving route taken");
        // No driver command exists yet. The second player must not be able
        // to hold a vehicle awaiting the first clear approach.
        byte[] contested=new byte[27];
        contested[0]=1;contested[4]=VcsDeployment.GroupOrder;contested[6]=1;
        BitConverter.GetBytes(a.persistentID.Id).CopyTo(contested,19);
        BitConverter.GetBytes(a.persistentID.Id).CopyTo(contested,23);
        Check(VcsOrders.Apply(second,peer,contested).Accepted==0&&!a.Held,"Unissued wing lost to competing group");
        NativeDestinationApi.TrySend(a.UnitCommand,manual,local);
        a.Blocked=false;VcsDeployment.TickTest(4);
        Check(a.GetDestination()==manual&&!VcsDeployment.Linked,"Blocked wing reclaimed after manual intervention");
        b.Saved.Clear();c.Path.Target=null;
        VcsDeployment.EscortRequest(true);
        Select(c);
        c.Blocked=true;
        VcsDeployment.SendFormation(local,2,manual,false);
        Check(VcsOrders.Last.Accepted==0&&VcsDeployment.Escorting(c),"Failed route discarded live membership");
        c.Blocked=false;
        VcsDeployment.SendFormation(local,2,manual,false);
        Check(VcsOrders.Last.Accepted==1&&!VcsDeployment.Escorting(c)&&c.GetDestination()==manual,"Accepted order did not detach");
        VcsDeployment.EscortRequest(false);
        Check(a.Held&&b.Held&&!c.Held&&VcsDeployment.CountTest==0,"Halt changed manual assignment");
        Select(lead,a,b,c);
        VcsDeployment.EscortRequest(true);
        var commander=new Lease{Peer=peer,Player=second,Ground=lead,Token=300,Role=VehicleSeat.Commander};
        VcsVehicle.active.Add(commander);
        oldKey=lease.Token;lease.Token++;
        VcsDeployment.ChangeSeat(local,null,lead,oldKey,lease.Token);
        Check(!VcsDeployment.Linked&&VcsDeployment.CountTest==0,"Driver retained authority over commander");
        VcsVehicle.active.Remove(commander);
        VcsDeployment.EscortRequest(true);
        oldKey=lease.Token;lease.Token++;
        VcsDeployment.TickTest(2);
        Check(!VcsDeployment.Linked&&VcsDeployment.CountTest==0,"Release and retake silently restored link");
    }
    public static string Run()
    {
        var hq=new FactionHQ();
        local=GameManager.Local=new Player{HQ=hq};
        second=new Player{HQ=hq};
        peer=new INetworkPlayer{Player=second};SquadNet.peers.Add(peer);
        AssertDeploymentJoin();AssertMenus(local,null);AssertMenus(second,peer);AssertTerrainOrders();AssertLayouts(); AssertPickupReservations(); AssertFollow(); AssertProjectedRoutes(); AssertDelayedRoster(); AssertOrders();
        AssertWheelAndFire();AssertAircraftBounce();AssertNativeWings();
        foreach(var kind in new[]{TacticalTask.HoldFire,TacticalTask.Transport})
        {
            var packet=new byte[TacticalRules.OrderSize];
            packet[0]=1;packet[4]=100;packet[5]=77;packet[18]=(byte)kind;
            Check(!TacticalRules.ValidOrder(packet),"UI action accepted as tactical wire ID");
        }
        return "PASS  "+checks+" checks using simulated host and client deployments, menu commands, 360 layout cases, eight callers, 1000 detach/attach cycles, delayed and rejected edits, pickup reservations, station changes, terrain projection, bridge refusals and manual overrides";
    }
}
