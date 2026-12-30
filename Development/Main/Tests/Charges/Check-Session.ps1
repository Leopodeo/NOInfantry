#Requires -Version 7.0
# Run with pwsh -NoProfile -File Tests/Charges/Check-Session.ps1
# PowerShell's Roslyn compiler loads the production session, smoke and sight
# logic with test doubles in memory. No game files or build outputs needed.
param([string]$Source="$PSScriptRoot/../../Source/ChargesSession.cs")
$ErrorActionPreference='Stop'
$sessionPath=(Resolve-Path -LiteralPath $Source).Path
$folder=Split-Path -LiteralPath $sessionPath
$session=[IO.File]::ReadAllText($sessionPath)
$clouds=[IO.File]::ReadAllText((Join-Path $folder 'GrenadeSmoke.cs'))
$rules=[IO.File]::ReadAllText((Join-Path $folder 'GrenadeRules.cs'))
$harness=@'
namespace Mirage
{
    internal interface INetworkPlayer {}
    internal class Peer : INetworkPlayer {}
    internal enum Channel { Reliable, Unreliable }
}
namespace UnityEngine
{
    internal static class Time { internal static float unscaledTime,time; }
    internal class Object
    {
        bool destroyed;
        public static implicit operator bool(Object obj)=>obj!=null&&!obj.destroyed;
        public static void Destroy(Object obj)=>obj.destroyed=true;
    }
    internal class GameObject:Object { internal float Age,Radius,Opacity; }
    internal struct Vector3
    {
        internal float x,y,z;
        internal Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        internal static Vector3 up=>new Vector3(0,1,0);
        internal float sqrMagnitude=>Dot(this,this);
        internal float magnitude=>(float)Math.Sqrt(sqrMagnitude);
        internal static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 operator +(Vector3 a,Vector3 b)=>new Vector3(a.x+b.x,a.y+b.y,a.z+b.z);
        public static Vector3 operator -(Vector3 a,Vector3 b)=>new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator *(Vector3 a,float b)=>new Vector3(a.x*b,a.y*b,a.z*b);
        public static Vector3 operator /(Vector3 a,float b)=>a*(1f/b);
    }
}
namespace NuclearOption.Networking
{
    using NOInfantry.Squads;
    internal static class NetworkManagerNuclearOption
    {
        internal static bool IsLoaded=true;
        internal static Network i=new();
    }
    internal class Network { internal Endpoint Server=new(),Client=new(); }
    internal class Endpoint
    {
        internal bool Active;
        internal readonly object MessageHandler=new();
        internal readonly System.Collections.Generic.List<InfantryPacket> Sent=new();
        internal void Send(InfantryPacket packet,Channel channel)
        {
            if(channel!=Channel.Reliable)throw new Exception("Unreliable equipment request");
            Sent.Add(packet);
        }
    }
}
namespace NOInfantry.Squads
{
    using Sync=VcsEquipmentSync;
    using System.Collections.Generic;

    internal class MissionManager
    {
        internal static readonly MissionManager i=new();
        public static implicit operator bool(MissionManager m)=>m!=null;
        internal float MissionTime;
        internal static object CurrentMission;
        internal static bool IsRunning;
    }
    internal class Player
    {
        internal uint NetId=17;
        internal bool IsServer,HQ=true;
        public static implicit operator bool(Player player)=>player!=null;
    }
    internal static class GameManager
    {
        internal static Player pilot;
        internal static bool GetLocalPlayer<T>(out T player) where T:class
        {
            player=pilot as T;
            return player!=null;
        }
    }
    internal struct InfantryPacket { internal byte Kind; internal byte[] Data; }
    internal static class SquadNet
    {
        internal static object clientHandler,serverHandler;
        internal static bool helloAcknowledged;
        internal static readonly HashSet<INetworkPlayer> peers=new();
        internal static Player ResolvePlayer(INetworkPlayer peer)=>GameManager.pilot;
        internal static readonly List<string> events=new();
        internal static string History=>string.Join(" ",events);
        internal static readonly List<byte[]> screens=new();
        internal static byte[] reply;
        internal static void SendAuthenticated(INetworkPlayer peer,byte kind,byte[] data)
        {
            if(!peers.Contains(peer))throw new Exception("Unexpected equipment recipient");
            if(kind==88){screens.Add(data);events.Add("smoke");return;}
            if(kind!=158)throw new Exception("Unexpected confirmation kind");
            reply=data;
            events.Add("ack");
        }
    }
    internal static class VcsCharges
    {
        internal static void Tick(){}
        internal static void Clear()=>SquadNet.events.Add("clear-charges");
        internal static void Forget(INetworkPlayer peer)=>SquadNet.events.Add("forget-charges");
        internal static void Refresh(INetworkPlayer peer,Player player)=>SquadNet.events.Add("charges");
    }
    internal static class VcsSupply
    {
        internal static void Tick(){}
        internal static void Clear()=>SquadNet.events.Add("clear-supply");
        internal static void Forget(INetworkPlayer peer)=>SquadNet.events.Add("forget-supply");
        internal static void Refresh(INetworkPlayer peer)=>SquadNet.events.Add("supply");
    }

    internal struct GlobalPosition
    {
        internal float x,y,z;
        internal GlobalPosition(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        internal Vector3 ToLocalPosition()=>new Vector3(x,y,z);
    }
    internal static class VcsGrenadeEffects
    {
        internal static int views;
        internal static GameObject Cloud(Vector3 point){views++;return new GameObject();}
        internal static void UpdateCloud(GameObject view,Vector3 point,float radius,float opacity,float age)
        {view.Age=age;view.Radius=radius;view.Opacity=opacity;}
    }
    internal static partial class VcsGrenades
    {
        internal const byte Report=88;
        internal static bool Render;
        internal static uint dropped;
        static void DropRemote(uint id)=>dropped=id;
        internal static void ClearReports(){ClearSmoke();SquadNet.events.Add("clear-smoke");}
        internal static void Seed(uint id,float age)=>Screen(id,new GlobalPosition(12,5,50),age);
        internal static void Receive(byte[] data)=>ReceiveSupplement(data);
        internal static void WithdrawFrom(INetworkPlayer peer,uint id)=>Withdraw(peer,id);
        internal static void Update()=>TickSmoke();
        internal static int Count=>smoke.Count;
        internal static GameObject View=>smoke.Count==1?smoke[0].View:null;
        internal static bool Occluded=>Blocked(new Vector3(-12,7,50),new Vector3(36,7,50));
    }

    public static class EquipmentSessionChecks
    {
        static int checks;
        static void Check(bool success,string name)
        {
            if(!success)throw new Exception("Equipment lifecycle check "+(checks+1)+" failed: "+name+
                " (time "+Time.unscaledTime+", events "+SquadNet.History+")");
            checks++;
        }
        static void Step(float seconds)
        {
            Time.unscaledTime+=seconds;
            Sync.Tick();
        }
        public static string Verify()
        {
            // Add-Type can reuse an assembly across calls in one PowerShell process.
            Sync.Clear();
            checks=0;
            Time.unscaledTime=Time.time=0;
            VcsGrenades.Render=false;
            VcsGrenades.dropped=0;
            VcsGrenadeEffects.views=0;
            SquadNet.screens.Clear();
            MissionManager.IsRunning=true;
            MissionManager.CurrentMission=new object();
            GameManager.pilot=new Player();
            SquadNet.peers.Clear();
            SquadNet.events.Clear();
            SquadNet.reply=null;
            SquadNet.helloAcknowledged=false;
            var net=NetworkManagerNuclearOption.i=new Network();
            net.Client.Active=true;
            SquadNet.clientHandler=net.Client.MessageHandler;
            var sent=net.Client.Sent;

            Step(0);
            Check(sent.Count==0,"wait for the core hello");
            SquadNet.helloAcknowledged=true;
            Step(.6f);
            Check(sent.Count==1,"request initial equipment after hello");
            var first=sent[0].Data;
            Check(sent[0].Kind==158&&first.Length==9&&BitConverter.ToUInt32(first,0)==17&&
                  first[4]==0&&BitConverter.ToUInt32(first,5)!=0,"initial request layout");

            var wrongToken=(byte[])first.Clone();
            wrongToken[5]^=0x40;
            Sync.Confirm(wrongToken);
            var delays=new float[]{1.5f,3,6,10};
            bool onTime=true;
            foreach(float delay in delays)
            {
                int before=sent.Count;
                Step(delay-.1f);
                onTime&=sent.Count==before;
                Step(.2f);
                onTime&=sent.Count==before+1;
            }
            Step(35);
            Step(35);
            Check(onTime&&sent.Count==5,"ignore foreign confirmation and stop after four retries");

            Sync.Confirm(first);
            bool spareOnly=true;
            foreach(float delay in delays)
            {
                int before=sent.Count;
                Sync.MissingGun();
                Sync.MissingGun();
                Step(delay+.1f);
                spareOnly&=sent.Count==before+1&&sent[before].Data[4]==1&&
                    BitConverter.ToUInt32(sent[before].Data,5)==BitConverter.ToUInt32(first,5);
            }
            Sync.MissingGun();
            Step(5);
            Check(spareOnly&&sent.Count==9,"coalesce missing guns and bound supply retries");

            MissionManager.CurrentMission=new object();
            Step(0);
            Sync.Confirm(first);
            Step(2);
            Check(sent.Count==11&&SquadNet.History=="clear-charges clear-supply clear-smoke"&&
                  BitConverter.ToUInt32(sent[10].Data,5)!=BitConverter.ToUInt32(first,5),
                  "clear state and reject an acknowledgement from the prior mission");
            Sync.Confirm(sent[10].Data);
            Sync.MissingGun();
            SquadNet.events.Clear();
            net.Client.Active=false;
            Step(5);
            Check(sent.Count==11&&SquadNet.History=="clear-charges clear-supply clear-smoke",
                  "cancel queued supply refresh on disconnect");

            // Replay recorded requests against a host with one simulated client.
            SquadNet.events.Clear();
            net.Server.Active=true;
            GameManager.pilot.IsServer=true;
            SquadNet.serverHandler=net.Server.MessageHandler;
            INetworkPlayer peer=new Peer();
            Sync.Refresh(peer,first);
            Check(!Sync.Compatible(peer)&&SquadNet.events.Count==0,"reject an unregistered peer");
            SquadNet.peers.Add(peer);
            var wrongPlayer=(byte[])first.Clone();
            wrongPlayer[0]++;
            Sync.Refresh(peer,wrongPlayer);
            Sync.Refresh(peer,new byte[8]);
            Sync.Refresh(peer,sent[8].Data);
            Check(!Sync.Compatible(peer)&&SquadNet.events.Count==0,
                  "reject mismatched identity, malformed data and premature supply requests");
            Time.time=60;
            MissionManager.i.MissionTime=225;
            VcsGrenades.Seed(41,14);
            VcsGrenades.Seed(42,26); // Expired since the last simulation tick.
            Sync.Refresh(peer,first);
            Check(Sync.Compatible(peer)&&SquadNet.History=="ack charges smoke supply"&&
                  System.Linq.Enumerable.SequenceEqual(first,SquadNet.reply),
                  "confirm the correct session before sending current charges, smoke and supply");
            Sync.Refresh(peer,first);
            Check(SquadNet.History=="ack charges smoke supply","throttle consecutive requests");
            Step(2);
            wrongToken[4]=1;
            Sync.Refresh(peer,wrongToken);
            bool staleIgnored=SquadNet.History=="ack charges smoke supply";
            Sync.Refresh(peer,sent[8].Data);
            Check(staleIgnored&&SquadNet.History=="ack charges smoke supply supply"&&SquadNet.screens.Count==1,
                  "refresh only supply for the matching session");
            VcsGrenades.WithdrawFrom(peer,68);
            var silent=SquadNet.screens[1];
            Check(silent.Length==8&&BitConverter.ToUInt32(silent,0)==BitConverter.ToUInt32(first,5)&&
                  BitConverter.ToUInt32(silent,4)==68,"withdraw a blocked automatic grenade without a blast report");
            SquadNet.events.Clear();
            Sync.Forget(peer);
            VcsGrenades.WithdrawFrom(peer,69);
            Check(SquadNet.screens.Count==2,"no withdrawal to a departed peer");
            Check(!Sync.Compatible(peer)&&SquadNet.History=="forget-charges forget-supply"&&VcsGrenades.HasSmoke,
                  "drop permissions and equipment observers on peer departure");
            Sync.Refresh(peer,first);
            bool rejoined=Sync.Compatible(peer);
            SquadNet.events.Clear();
            MissionManager.IsRunning=false;
            Step(0);
            Check(rejoined&&!Sync.Compatible(peer)&&SquadNet.History=="clear-charges clear-supply clear-smoke"&&
                  !VcsGrenades.HasSmoke,"clear rejoined peer and equipment on mission unload");
            int lifecycle=checks;

            // Reuse the actual wire bytes from the host, with a different
            // simulation clock on the late peer and 250 ms of packet transit.
            var packet=SquadNet.screens[0];
            Check(packet.Length==24&&BitConverter.ToUInt32(packet,0)==BitConverter.ToUInt32(first,5)&&
                  BitConverter.ToUInt32(packet,4)==41&&BitConverter.ToSingle(packet,20)==211,
                  "send one active screen with its shared start time, omit the expired one");
            net.Server.Active=false;
            net.Client.Active=true;
            GameManager.pilot.IsServer=false;
            MissionManager.IsRunning=true;
            Time.time=3;
            MissionManager.i.MissionTime=225.25f;
            VcsGrenades.Render=true;
            Step(0);
            var current=sent[sent.Count-1].Data;
            var fresh=(byte[])packet.Clone();
            Array.Copy(current,5,fresh,0,4);
            VcsGrenades.Receive(fresh);
            bool beforeAck=VcsGrenades.HasSmoke;
            Sync.Confirm(current);
            VcsGrenades.Receive(packet);
            Check(!beforeAck&&!VcsGrenades.HasSmoke,"reject pre-confirmation and stale-session screens");
            VcsGrenades.Receive(silent);
            Check(VcsGrenades.dropped==0,"ignore grenade withdrawal from a different session");
            Array.Copy(current,5,silent,0,4);
            VcsGrenades.Receive(silent);
            Check(VcsGrenades.dropped==68&&!VcsGrenades.HasSmoke,"remove only the referenced grenade without creating a cloud");
            VcsGrenades.Receive(new byte[23]);
            VcsGrenades.Receive(new byte[25]);
            foreach(var pair in new[]{(8,float.NaN),(20,float.PositiveInfinity),(20,199f),(20,228f)})
            {
                var invalid=(byte[])fresh.Clone();
                BitConverter.GetBytes(pair.Item2).CopyTo(invalid,pair.Item1);
                VcsGrenades.Receive(invalid);
            }
            Check(!VcsGrenades.HasSmoke&&VcsGrenadeEffects.views==0,"reject malformed, expired or future screens");
            VcsGrenades.Receive(fresh);
            var view=VcsGrenades.View;
            Check(view&&view.Age==14.25f&&view.Radius==8&&view.Opacity==1&&VcsGrenades.Occluded&&
                  VcsGrenades.dropped==41,"restore view, flight cleanup and occlusion immediately at the correct age");
            Time.time+=1;
            MissionManager.i.MissionTime+=1;
            VcsGrenades.Update();
            VcsGrenades.Seed(41,0); // Delayed normal end report for the same canister.
            VcsGrenades.Receive(fresh);
            Check(VcsGrenades.Count==1&&VcsGrenadeEffects.views==1&&view.Age==15.25f,
                  "duplicate events never recreate or rejuvenate a cloud");
            Time.time+=8.75f;
            MissionManager.i.MissionTime+=8.75f;
            VcsGrenades.Update();
            Check(view.Age==24&&view.Opacity==.5f&&VcsGrenades.Occluded,"preserve the original fade schedule");
            Time.time+=2;
            MissionManager.i.MissionTime+=2;
            VcsGrenades.Update();
            VcsGrenades.Receive(fresh);
            Check(!view&&!VcsGrenades.HasSmoke&&!VcsGrenades.Occluded,"destroy and never replay an expired screen");
            VcsGrenades.Render=false;
            BitConverter.GetBytes(MissionManager.i.MissionTime-6).CopyTo(fresh,20);
            VcsGrenades.Receive(fresh);
            Check(!VcsGrenades.View&&VcsGrenades.Occluded,"enforce concealment on a headless client");
            net.Client.Active=false;
            Step(0);
            Check(!VcsGrenades.HasSmoke&&!VcsGrenades.Occluded,"drop lingering cloud on disconnect");

            net.Server.Active=true;
            GameManager.pilot.IsServer=true;
            Step(0);
            SquadNet.screens.Clear();
            Sync.Refresh(peer,current);
            Check(SquadNet.screens.Count==0,"send no screen packet in an empty scene");
            for(uint id=1;id<=25;id++)VcsGrenades.Seed(id,5);
            Step(2);
            Sync.Refresh(peer,current);
            Check(SquadNet.screens.Count==2&&SquadNet.screens[0].Length==484&&SquadNet.screens[1].Length==24&&
                  BitConverter.ToUInt32(SquadNet.screens[1],0)==BitConverter.ToUInt32(current,5)&&
                  BitConverter.ToUInt32(SquadNet.screens[1],4)==25,"keep each batch within 24 clouds and repeat the token");
            Sync.Clear();
            return lifecycle+" equipment lifecycle checks and "+(checks-lifecycle)+" grenade and smoke checks passed";
        }
    }
}
'@
# Each file keeps its own using directives and is compiled unmodified.
$fixture="namespace Fixture {`n$session`n$harness`n}`nnamespace Fixture {`n$clouds`n}`nnamespace Fixture {`n$rules`n}"
Add-Type -TypeDefinition $fixture
[Fixture.NOInfantry.Squads.EquipmentSessionChecks]::Verify()
