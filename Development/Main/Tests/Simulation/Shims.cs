// Production source sections are assembled by Run.ps1. These adapters model
// external engine services and side effects, not admission or lease decisions.
namespace Mirage {
    enum Channel { Reliable, Unreliable }
    interface INetworkPlayer { void Send(InfantryPacket packet,Channel channel); }
}
namespace NuclearOption.Networking {
    class Player : UnityEngine.Object {
        public Faction HQ=World.Friendly;
        public ulong SteamID;
        public Aircraft Aircraft;
        public INetworkPlayer Owner;
    }
}
namespace UnityEngine {
    class Object {
        public bool Destroyed;
        public static implicit operator bool(Object o)=>o!=null&&!o.Destroyed;
    }
    static class Time { public static float time=>unscaledTime; public static float unscaledTime,deltaTime=.1f; }
    static class Mathf {
        public static float Abs(float f)=>Math.Abs(f);
        public static float Clamp01(float f)=>Math.Clamp(f,0,1);
        public static float Clamp(float f,float min,float max)=>Math.Clamp(f,min,max);
        public static int RoundToInt(float f)=>(int)Math.Round(f);
    }
    struct Vector3 {
        public float x,y,z;
        public float sqrMagnitude=>x*x+y*y+z*z;
        public static Vector3 zero=>default;
        public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 operator-(Vector3 a,Vector3 b)=>new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public GlobalPosition ToGlobalPosition()=>new GlobalPosition(x,y,z);
    }
}
struct GlobalPosition {
    public float x,y,z;
    public GlobalPosition(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
    public float sqrMagnitude=>x*x+y*y+z*z;
    public static GlobalPosition operator -(GlobalPosition a,GlobalPosition b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static GlobalPosition operator +(GlobalPosition a,GlobalPosition b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static GlobalPosition operator *(GlobalPosition a,float t)=>new(a.x*t,a.y*t,a.z*t);
    public Vector3 ToLocalPosition()=>new Vector3{x=x,y=y,z=z};
}
struct InfantryPacket {public byte Kind;public byte[] Data;}
class Endpoint:INetworkPlayer {
    public bool Active=true;
    public Queue<InfantryPacket> Inbox=new();
    public void Send(InfantryPacket packet,Channel channel){
        bool stream=packet.Kind==82||packet.Kind==84;
        if(stream!=(channel==Channel.Unreliable))throw new Exception("Wrong channel");
        int length=packet.Data.Length;
        bool valid=packet.Kind switch {
            80=>length==13,81=>length is 0 or 4,82=>length is 27 or 28 or 32,
            83=>length==18,84=>length is 69 or 70 or 75 or 76 or 77 or 79 or 86,_=>false
        };
        if(!valid)throw new Exception($"Unexpected message {packet.Kind} length {length}");
        Inbox.Enqueue(new InfantryPacket { Kind=packet.Kind, Data=(byte[])packet.Data.Clone() });
    }
}
class NetworkManagerNuclearOption {
    public Endpoint Client=>World.Uplinks[World.Side];
    public Endpoint Server=new();
    public static bool IsLoaded=true;
    public static NetworkManagerNuclearOption i=new();
}
static class MissionManager { public static bool IsRunning=true; }
class Faction : UnityEngine.Object {}
static class World {
    public static Faction Friendly=new();
    public static Endpoint Peer=new(),OtherPeer=new();
    // Client 1 uses Peer. Client 2 uses OtherPeer. Index zero is the host.
    public static Endpoint[] Uplinks={new(),new(),new()};
    public static Player Host,Remote,Other;
    public static Squad[] Teams,Extras;
    public static Aircraft[] Air;
    public static Squad Authority=>Teams[0];
    public static Squad Replica=>Teams[1];
    public static int Side;
    public static bool Server {
        get=>NetworkManagerNuclearOption.i.Server.Active;
        set=>Use(value?0:1);
    }
    public static void Use(int side){
        Side=side;
        NetworkManagerNuclearOption.i.Server.Active=side==0;
    }
    public static void Reset(bool two=false){
        Use(0);
        Host=new(){SteamID=1};
        Remote=new(){SteamID=2,Owner=Peer};
        Other=new(){SteamID=3,Owner=OtherPeer};
        Teams=new Squad[3];Extras=new Squad[3];Air=new Aircraft[3];
        for(int i=0;i<3;i++){
            Teams[i]=new Squad(i==0,42,17);
            Extras[i]=new Squad(i==0,43,18);
            Air[i]=new Aircraft{IsServer=i==0};
            Uplinks[i].Inbox.Clear();
        }
        Peer.Inbox.Clear();OtherPeer.Inbox.Clear();
        SquadNet.peers.Clear();SquadNet.peers.Add(Peer);
        if(two)SquadNet.peers.Add(OtherPeer);
        SquadNet.Visible=true;
        VcsMedicalEvac.Patient=null;
        VcsFerry.Flight=null;VcsFerry.Covered=null;
        VcsVehicle.Crew=null;
        VcsMotor.Intent=default;
        VcsDeployment.ResetOwners();VcsTransport.ResetGrants();
    }
}
static class GameManager {
    public static bool GetLocalPlayer<T>(out T p)where T:class{
        p=(World.Side==0?World.Host:World.Side==1?World.Remote:World.Other) as T;return p!=null;
    }
}
static class SquadNet {
    public static bool Dirty,Visible=true;
    public static HashSet<INetworkPlayer> peers=new();
    public static bool HasRemotePeers=>peers.Count!=0;
    public static Player ResolvePlayer(INetworkPlayer p)=>
        p==null||!peers.Contains(p)?null:p==World.Peer?World.Remote:p==World.OtherPeer?World.Other:null;
    public static bool VisibleTo(INetworkPlayer p,Unit v)=>Visible&&v&&v.NetId!=0&&peers.Contains(p);
    public static bool Controls(Player p,Aircraft a)=>p&&p.HQ&&a&&a.IsServer&&!a.disabled&&
        a.Player==p&&p.Aircraft==a&&a.HQ.Value==p.HQ;
    public static void ForConnected(Action<INetworkPlayer,Player> a){
        foreach(var peer in peers)a(peer,ResolvePlayer(peer));
    }
    public static void SendAuthenticated(INetworkPlayer p,byte kind,byte[] data){
        if(peers.Contains(p))p.Send(new InfantryPacket{Kind=kind,Data=data},Channel.Reliable);
    }
}
class Unit : UnityEngine.Object {
    public PersistentID persistentID;
    public uint NetId;
    public bool disabled,IsServer;
    public Side HQ=new();
    public Faction NetworkHQ=>HQ.Value;
    public Squad team;
    public bool TryGetComponent<T>(out T s)where T:class{s=team as T;return s!=null;}
}
class GroundVehicle:Unit {}
class Aircraft:Unit {
    public Aircraft(){persistentID.Id=90;NetId=91;IsServer=true;}
    public bool Landed=true,Ejected;
    public Player Player;
    public Body rb=new();
    public bool IsLanded()=>Landed;
    public bool HasEjected()=>Ejected;
}
class Body {public Vector3 linearVelocity;}
static class VcsFerry {
    public static Aircraft Flight;
    public static Squad Covered;
    public static bool Assigned(Aircraft a)=>a&&Flight==a;
    public static bool Covering(Player p,Squad s,Aircraft a)=>Assigned(a)&&s==Covered&&a.Player==p&&
        (s.Mode==SquadMode.Paradropping||s.Mode==SquadMode.Ground);
}
struct PersistentID {
    public uint Id;
    public bool TryGetUnit(out Unit v){
        int i=World.Side;
        v=World.Teams[i]?.Vehicle;
        if(v&&v.persistentID.Id==Id)return true;
        v=World.Extras[i]?.Vehicle;
        if(v&&v.persistentID.Id==Id)return true;
        v=World.Air[i];
        if(v&&v.persistentID.Id==Id)return true;
        v=null;return false;
    }
}
class Side {public Faction Value=World.Friendly;}
enum SquadMode { Ground,Carried,Boarding,Deploying,Paradropping,Ejected,Airborne }
class Transform {public Vector3 position,eulerAngles;}
class Part {public Transform transform=new();}
class Member {
    public Part Part=new();
    public bool Dead;
    public int Shots,Ammo=30,Stops,RuntimeIndex;
    public Squad Owner;
    public byte Lock,Progress,Frag,Smoke;
    public uint Target;
}
class SimDroneRail:UnityEngine.Object {
    public int Cancelled;
    public void CancelPreparation()=>Cancelled++;
}
static class CombatSafety {
    public static void ReleaseTriggers(Squad s){
        if(!s.Server)throw new Exception("Replica attempted to change gameplay triggers");
        s.TriggerClears++;
    }
}
static class CombatIdleBudget {public static void WakeNow(Squad s)=>s.Wakes++;}
class Squad:UnityEngine.Object {
    public static Squad[] Live=>new[]{World.Teams[World.Side],World.Extras[World.Side]};
    public class TeamType {public string Name="Test squad";}
    public TeamType Spec=new();
    public bool HoldFire;
    public SimDroneRail DroneTeam;
    public int TriggerClears,Wakes;
    public float SafeDropUntil;
    public bool Initialized=true,Server;public ulong CommandOwner;
    public uint CarrierId,GroundOrderRevision;
    public bool BikeRiding,HasDestination,HasPendingManualOrder;
    public GroundVehicle GroundPickupCarrier;
    public Aircraft F7PickupAircraft;
    public object Passage,ShelterSlots,Deployment,Boarding;
    public GroundVehicle Vehicle=new();public SquadMode Mode;
    public Member[] Members={new(),new(),new()};
    public int AliveCount=>Array.FindAll(Members,m=>!m.Dead).Length;
    public Squad(bool server,uint id,uint net){
        Server=Vehicle.IsServer=server;Vehicle.team=this;Vehicle.NetId=net;Vehicle.persistentID.Id=id;
        for(int i=0;i<Members.Length;i++){Members[i].Owner=this;Members[i].RuntimeIndex=i;}
    }
}

namespace NOInfantry.Squads {
    internal static partial class VcsDeployment {
        internal static void ResetOwners()=>deployed.Clear();
        internal static bool MayCommand(Squad s,Player p){
            bool result=Base.SquadOwnership.CanCommand(s,p);
            CheckOwner(s,p,ref result);
            return result;
        }
    }
    static class SquadOwnership {
        public static bool CanCommand(Squad s,Player p)=>VcsDeployment.MayCommand(s,p);
    }
    internal static partial class VcsTransport {
        static byte[] joined;
        static void SendTo(Player player,byte[] b){
            if(player!=World.Remote||joined!=null)throw new Exception("Unexpected invitation recipient");
            joined=(byte[])b.Clone();
        }
        // Begin at the same Join used after a pilot approves the request.
        internal static void Invite(Squad team,uint request){
            var a=World.Air[0];
            if(!PilotOwns(a,team,World.Remote))throw new Exception("Invalid invitation fixture");
            Join(World.Remote,World.Peer,team,request,a,a.Player);
        }
        internal static void DeliverInvitation(){
            if(World.Side!=1||joined==null||joined.Length!=13||joined[0]!=(byte)Wire.Joined)
                throw new Exception("Invalid passenger handoff message");
            Manifest.Handoff(BitConverter.ToUInt32(joined,1),BitConverter.ToUInt32(joined,5),BitConverter.ToUInt32(joined,9));
            joined=null;
        }
        internal static void Sweep()=>SweepHandoffs();
        internal static void ResetGrants(){joined=null;ClearHandoffs();}
        static void Message(Player p,string text){}
        // Tests enter after host approval. Earlier UI withdrawals are out of scope.
        internal static void WithdrawClaim(uint request){}
    }
}
static class VcsMedical { public static bool Assisting(Member m)=>m.Owner==VcsMedicalEvac.Patient; }
static class FieldOperators { public static bool Detached(Member m)=>false; }
static class VcsMedicalEvac {
    public static Squad Patient;
    public static bool Assigned(Squad s)=>s&&s==Patient;
}
static class VcsVehicle {
    public static bool Pending;
    public static Player Crew;
    public static bool Operating(INetworkPlayer peer)=>Crew&&Crew.Owner==peer;
    public static Player TransportCrew(GroundVehicle v)=>Crew;
    public static void Handback(INetworkPlayer peer){if(Operating(peer))Crew=null;}
}
// An AI reservation uses the map receipt path without a human pilot offer.
// The originating map UI and the optional receipt fields are supplied here.
static class MapOrderReceipt {
    public struct Result {public uint Id,Unit,Net;public int Accepted;public string Text;}
}
static class VcsReceipt {
    public static uint Passenger(MapOrderReceipt.Result r)=>r.Unit;
    public static uint PassengerNet(MapOrderReceipt.Result r)=>r.Net;
}
static class VcsCabin {
    public static void UpdateLandingZones(){}
    public static void LandingZoneReceipt(MapOrderReceipt.Result r){}
}
static class VcsAudio {public static void Cue(int id){}}
namespace Client {
    internal static partial class VcsManifest {
        internal static void BeginAi(Aircraft a,uint number){
            source=a;request=number;shared=false;expires=Time.unscaledTime+VcsLink.BoardingWindow;
        }
    }
}
static class VcsDeath {
    public static void Lost(Squad s,int i){}
    public static void Check(INetworkPlayer p,Squad s,int i,uint token){}
    public static bool Message(InfantryPacket packet)=>false;
}
static class UrbanShelter {public static bool IsApproaching(Squad s)=>false;}
static class Demolition {public static bool Planting(Squad s,Member m)=>false;}
static class Vcs {public static string Notice;public static void Notify(string msg)=>Notice=msg;}
static class VcsFollow {
    public static bool StartExit(Player p,INetworkPlayer peer,Squad s,int lead)=>false;
    public static bool Active(Squad s)=>false;
    public static void Released(Squad s,uint token){}
    public static bool Acquired(Player p,INetworkPlayer peer,Squad s,int i,bool walking=false)=>false;
}
static class MortarOrders {public static bool HasMission(Squad s)=>false;}
static class VcsMotor {
    public class Drive {public Vector3 Velocity;}
    public static Drive Driver(Member m)=>null;
    public static VcsInput Intent;
    public static bool Eligible(Squad s,int i)=>s&&s.Members!=null&&(uint)i<s.Members.Length&&!s.Members[i].Dead;
    public static void Stop(Squad s,int i)=>s.Members[i].Stops++;
    public static void Step(Squad s,int i,VcsInput input,float dt){
        if(!s.Server)throw new Exception("Replica ran authority motor");
        Intent=input;if(s.Mode!=SquadMode.Ground)return;
        var m=s.Members[i];
        m.Part.transform.position.z+=input.Y*dt*4;
        if(input.Fire){m.Shots++;m.Ammo--;}
    }
    public static void Read(Squad s,int i,out int ammo,out int reserve,out bool reloading,out int shots){
        var m=s.Members[i];ammo=m.Ammo;reserve=210;reloading=Intent.Reload;shots=m.Shots;
    }
}
static class VcsLauncher {
    public static void Status(Member m,out byte state,out uint id,out byte progress){
        state=m.Lock;id=m.Target;progress=m.Progress;
    }
    public static void Sync(Member m,byte state,uint id,byte progress){
        m.Lock=state;m.Target=id;m.Progress=progress;
    }
}
static class VcsGrenades {
    public static int Count(Member m,int slot)=>slot==6?m.Frag:m.Smoke;
    public static void Sync(Member m,byte frag,byte smoke){m.Frag=frag;m.Smoke=smoke;}
}
// This fixture has no motorcycle or crew-served weapon equipped. Those codecs
// are deliberately unavailable and must never be selected by a rifleman.
static class VcsShellTracks {
    public static void Clear(){}
    public static object Gun(Member m)=>null;
    public static void Send(INetworkPlayer peer,uint token,uint frame,object gun){
        if(gun!=null)throw new InvalidOperationException("No shell tracker");
    }
}
static class VcsFortification {
    public static bool Write(BinaryWriter w,Member m)=>false;
    public static void Sync(Member m,uint token,byte[] data){}
}
static class VcsMotorcycle {
    public static void SendPark(INetworkPlayer peer,Squad s,int i,uint token){}
    public static void Release(Squad s,uint token){}
    public static bool Write(Squad s,int i,uint token,BinaryWriter w)=>false;
    public static void Read(Squad s,int i,uint token,byte[] b){}
    public static bool Valid(Squad s,byte[] b)=>false;
}
class GunCycle {
    public void Write(BinaryWriter w)=>throw new InvalidOperationException("No crew weapon assigned");
}
static class VcsCannon {
    public static bool Station(Member m,byte slot)=>false;
    public static bool Is(Member m)=>false;
    public static GunCycle For(Member m)=>null;
    public static void Write(BinaryWriter w,Member m)=>throw new InvalidOperationException("No cannon");
    public static void Sync(Member m,byte[] data)=>throw new InvalidOperationException("No cannon");
}
static class VcsHowitzer {public static bool StationFor(Member m,byte slot)=>false;}
static class VcsDirect {
    public static bool CanInput(Member m,byte slot)=>false;
    public static GunCycle For(Member m)=>null;
    public static bool Valid(byte[] data)=>false;
    public static void Sync(Member m,byte[] data)=>throw new InvalidOperationException("No direct weapon");
}
static class VcsIndirect {
    public static GunCycle FieldCycle(Member m)=>null;
    public static void Status(Member m,out byte remaining,out byte phase){remaining=phase=0;}
    public static void Sync(Member m,byte remaining,byte phase){}
    public static void SyncHowitzer(Member m,byte[] data)=>throw new InvalidOperationException("No howitzer");
}
