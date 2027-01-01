#Requires -Version 7.0
# Shared offline adapter for RateNetwork and RatePrediction. The generated
# test assembly stays in memory. Unity math uses the same shim as Flight.ps1.
param([Parameter(Mandatory)][ValidateSet("Network","Prediction")] [string]$Case,
      [Parameter(Mandatory)] [string]$Body)
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../..'
function Get-NetSnippet([string]$a,[string]$b) {
    $i=$net.IndexOf($a)
    if($i -lt 0){throw "Missing flight source marker $a"}
    $j=$net.IndexOf($b,$i)
    if($j -lt 0){throw "Missing flight source marker $b"}
    $net.Substring($i,$j-$i)
}
$shim=[regex]::Match((Get-Content -LiteralPath "$PSScriptRoot/Flight.ps1" -Raw),'(?s)\$shim=@''\r?\n(.*?)\r?\n''@').Groups[1].Value
$shim=$shim.Replace('public static float Min(', 'public static float Max(float a,float b)=>Math.Max(a,b);public static float Min(')
$net=Get-Content -LiteralPath "$root/Source/FpvNet.cs" -Raw
$shim=$shim.Replace('public static Vector3 up=>','public static Vector3 right=>new(1,0,0);public static Vector3 up=>')
$shim=$shim.Replace('public static Quaternion identity=>','public static Quaternion Slerp(Quaternion a,Quaternion b,float t)=>new(Q.Slerp(a.q,b.q,t));public static Quaternion identity=>')
$flight=(Get-Content -LiteralPath "$root/Core/FpvFlight.cs" -Raw).Replace('using UnityEngine;','')+(Get-Content -LiteralPath "$root/Source/FpvManual.cs" -Raw).Replace('using UnityEngine;','')
$source=Get-Content -LiteralPath "$root/Source/Fpv.cs" -Raw
$step=$source.Substring($source.IndexOf('static void StepBody'),$source.IndexOf('static void Advance')-$source.IndexOf('static void StepBody'))
$stubs=@'

#pragma warning disable 0169,0649,0414  // Partial probe state uses only the fields under test.
namespace NOInfantry.Squads {
    using System.IO;
    using System.Collections.Generic;
    internal class Squad {
        public bool Server;public static implicit operator bool(Squad s)=>s!=null;
        public Squad Vehicle=>this;
        public uint NetId=>12;
        public uint Id=>137;
        public Squad persistentID=>this;
        public VcsFpv.Flight F=new();
        public Squad(bool server){F.Owner=this;Server=server;}
    }
    static class VcsLink { public static uint Assignment(Squad s)=>s.F.Lease;public static bool Controller(Squad s)=>true;public static Squad Local; }
    static class MissionManager {public const bool IsRunning=true;} static class VcsScout {public static bool Open=>true;}
    static class FpvSquad {public const float Endurance=600; }
    static class Time {public static float deltaTime,unscaledTime;public static float unscaledDeltaTime=>deltaTime;}
    enum Channel{Reliable,Unreliable}
    struct InfantryPacket {public byte Kind;public byte[] Data;}
    class NetworkManagerNuclearOption {
        public static NetworkManagerNuclearOption i=new();
        public NetworkManagerNuclearOption Client=>this;
        public static byte[] Packet;
        public void Send(InfantryPacket packet,Channel channel)=>Packet=packet.Data;
    }
    internal static partial class VcsFpv {
        internal struct Controls{public uint Track,TrackNet;public Quaternion Aim;public Vector3 Rates;public float Throttle;}
        internal class Flight{
            public Controls Input;public uint Lease=197,FlightId=1,Sequence=1;public bool Active=true;public float LastInput,Pending;
            public Squad Owner;public readonly PilotLink Radio=new();
            public uint Frame,AirframeId;public float LastPacket,Age,Motor,Battery,CameraFov;
            public Vector3 Position,Velocity,AngularVelocity,Correction;
            public Quaternion Rotation=Quaternion.identity,Received;
            public uint Track,TrackNet;public Vector3 TrackFix;
            public bool Wing;
            public Vector3 result;
            public Event Status=Event.Flying;
            public void Change(Event e){Status=e; Pending=0;}
        }
        static void ClearTrack(Flight f){f.Track=f.TrackNet=0;f.TrackFix=default;}
        static Flight Get(Squad s)=>s.F;
        static Flight Find(Squad s)=>s.F;
        static bool Ready(Squad s)=>true;
        static bool PilotValid(Squad s)=>true;
        static void Accept(Squad s,uint token,uint seq,uint id,Command cmd,Controls input)=>s.F.Input=input;

        public enum Event:byte { Idle, Flying, Impact, Lost, Battery, Blocked, Out, Unavailable, Failed, Discarded, Intercepted }
        const float Step=1f/90;
        static Squad Resolve(byte[] b)=>VcsLink.Local;
        static int Maximum(Squad s)=>4;
        static byte[] ReportFrame(Flight f){
            using var ms=new MemoryStream();using var w=new BinaryWriter(ms);
            w.Write(137u);w.Write(12u);w.Write(++f.Frame);w.Write(f.FlightId);w.Write((byte)1);w.Write((byte)Event.Flying);
            Write(w,f.Position);Write(w,f.Velocity);Write(w,f.Rotation);
            w.Write(f.Battery);w.Write(f.Age);w.Write(f.Motor);w.Write(32u);Write(w,f.AngularVelocity);w.Write(f.Radio.Played);
            w.Write(f.Track);w.Write(f.TrackNet);Write(w,f.TrackFix);
            w.Write(f.Lease);
            return ms.ToArray();
        }
'@

$common=(Get-NetSnippet 'internal const byte Control' 'static Squad Resolve')+
    (Get-NetSnippet 'static RateSlice Slice' 'static void Accept')+
    (Get-NetSnippet 'static void Write(BinaryWriter' 'static void Publish')
if($Case -eq 'Prediction') {
    # Substitute a local origin for the game's GlobalPosition while retaining
    # actual telemetry decoding, body dynamics, replay and error correction.
    $receive=$net.Substring($net.IndexOf('internal static void Receive')).Replace('new GlobalPosition(', 'new Vector3(')
    $receive=$receive.Substring(0,$receive.LastIndexOf('    }'))
    $tracking=Get-Content -LiteralPath "$root/Source/KestrelTrack.cs" -Raw
    $first=$tracking.IndexOf('static void FollowTrack(')
    $stop=$tracking.LastIndexOf('    }')
    if($first -lt 0 -or $stop -le $first){throw 'Missing wing lock response'}
    $common+=$step+$tracking.Substring($first,$stop-$first)+$receive
} else {
    # Integrate the commanded angle only, without aerodynamic forces. A lost
    # or duplicated mouse flick is then directly measurable in degrees.
    $common+='static void Predict(Flight f,Controls c,float t)=>f.result+=c.Rates*t;'
}
$end=@'
    }
    public static class Ring { public static string Run()=>VcsFpv.Run(); }
}
'@
# Keep both tests runnable in the same pwsh process without sharing types.
$prefix="BattleSpace.Rate$Case"
$code=($shim+$flight+$stubs+$common+$Body+$end).Replace('NOInfantry.Squads',"$prefix.Flight").Replace('UnityEngine',"$prefix.Adapter")
Add-Type -TypeDefinition $code
$runner="$prefix.Flight.Ring" -as [type]
$runner::Run()
