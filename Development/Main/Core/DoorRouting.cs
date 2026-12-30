using System;using System.Linq;using System.Collections.Generic;using UnityEngine;
namespace NOInfantry.Squads {
internal enum DoorOperation:byte {Ground,Air,Rope,Pickup}
internal static class DoorRouting {
internal static readonly int[] Ramp={0},Left={-1},Right={1},Sides={-1,1},All={0,-1,1};
internal static int Bit(int portal){return portal==0?1:portal<0?2:4;}
private static readonly Dictionary<uint,int[]> choices=new Dictionary<uint,int[]>();
internal static void Reset(){choices.Clear();}
internal static string Name(int mode){return new[]{"RAMP","LEFT","RIGHT","BOTH SIDES","SIDES + RAMP"}[Mathf.Clamp(mode,0,4)];}
internal static byte Stored(Aircraft a,DoorOperation op)=>choices.TryGetValue(a.persistentID.Id,out var c)?(byte)c[(int)op]:byte.MaxValue;
internal static int Default(DoorOperation op)=>TransportSession.DoorMode>=0?TransportSession.DoorMode:op==DoorOperation.Rope?3:0;
internal static int Choice(Aircraft a,DoorOperation op){int[] c;if(HelicopterTransport.RampOnly(a.definition))return 0;int mode=choices.TryGetValue(a.persistentID.Id,out c)?c[(int)op]:Default(op);return CompactAirTransport.Is(a.definition)?CompactAirTransport.EffectiveChoice(a,mode):mode;}
internal static bool RearRampOnly(AircraftDefinition definition)=>HelicopterTransport.RampOnly(definition)||ChimeraCompatibility.Is(definition)||MercatorCompatibility.Is(definition);
internal static int Mask(Aircraft a,DoorOperation op){if(PrimroseCompatibility.Is(a.definition))return op==DoorOperation.Air?1:0;int allowed=CargoBayOccupancy.Doors(a);
if(CompactAirTransport.Is(a.definition)){int choice=Choice(a,op);return allowed&(choice==1?2:choice==2?4:6);}
if(KarTransport.Is(a.definition))return op==DoorOperation.Ground||op==DoorOperation.Pickup?allowed&1:0;if(RearRampOnly(a.definition))return op==DoorOperation.Rope&&(MercatorCompatibility.Is(a.definition)||HelicopterTransport.RampOnly(a.definition))?0:allowed&1;int c=Choice(a,op);int chosen=c==0?1:c==1?2:c==2?4:c==3?6:7;return allowed==7?chosen:allowed;}
internal static int[] Options(Aircraft a,DoorOperation op){int m=Mask(a,op);return All.Where(p=>(m&Bit(p))!=0).ToArray();}
internal static void Set(Aircraft a,DoorOperation op,int value){int[] c;if(!choices.TryGetValue(a.persistentID.Id,out c))choices[a.persistentID.Id]=c=new[]{Default(DoorOperation.Ground),Default(DoorOperation.Air),Default(DoorOperation.Rope),Default(DoorOperation.Pickup)};c[(int)op]=Mathf.Clamp(value,0,4);SquadNet.Dirty=true;}
internal static string Cycle(Aircraft a,DoorOperation op){if(PrimroseCompatibility.Is(a.definition))return "P220 airborne payloads use native belly doors; passenger-door/rope/ground routes are unavailable.";if(CompactAirTransport.Vepr(a.definition))return "Wild Vepr uses the left cabin hatch.";
if(CompactAirTransport.Vandal(a.definition))return "Vandal passengers use the door of their own cargo bay.";
int doors=CargoBayOccupancy.Doors(a);
if(doors==1&&HelicopterTransport.Super(a.definition))return "Clear the missile bay for side doors. The rear ramp remains available.";
if(doors==1&&HelicopterTransport.RampOnly(a.definition))return "This aircraft supports its rear ramp only.";
if(doors!=7)return "Native bay cargo restricts infantry exits: "+CargoBayOccupancy.Description(CargoBayOccupancy.ForLoadout(a))+".";if(RearRampOnly(a.definition))return "This aircraft supports its rear ramp only.";if(Squad.Live.Any(s=>s!=null&&s.CarrierId==a.persistentID.Id&&(s.Mode==SquadMode.Boarding||s.Mode==SquadMode.Deploying||s.Mode==SquadMode.Paradropping&&s.Flight!=null&&(s.Flight.Waiting>0||s.Flight.Roping>0))))return "Wait for the current handling operation to clear before changing doors.";Set(a,op,(Choice(a,op)+1)%5);return op+" doors: "+Name(Choice(a,op))+". Used for the next operation.";}
internal static int Sequence(Aircraft a,DoorOperation op,int ordinal){var p=Options(a,op);if(p.Length==0)throw new InvalidOperationException("No valid infantry exit remains with this native cargo-bay loadout.");return p[ordinal%p.Length];}
internal static bool Frame(Aircraft a,int portal,out Vector3 point){if(portal!=0)return IbisDoors.Portal(a,portal,out point);Vector3 exit;return Dismount.TryAnchors(a,out point,out exit);}
internal static bool Geometry(Aircraft a,int portal,bool grounded,out Vector3 inside,out Vector3 outside,out Vector3 step,Unit walker=null){inside=outside=step=Vector3.zero;if(PrimroseCompatibility.Is(a.definition)){return !grounded&&portal==0&&PrimroseCompatibility.Anchors(a,out inside,out outside);}if(portal==0){if(!Dismount.TryAnchors(a,out inside,out outside))return false;}else{Vector3 point;if(RearRampOnly(a.definition)||!IbisDoors.Portal(a,portal,out point))return false;inside=point-a.transform.right*(portal*.45f);outside=point+a.transform.right*(portal*.30f);}if(!grounded)return true;var direction=portal==0?-a.transform.forward:outside-inside;direction.y=0;if(direction.sqrMagnitude<.01f)return false;return WalkSurface.GroundNear(outside+direction.normalized*1.2f,walker,a,.04f,1.0f,portal==0?8f:2.2f,out step)&&WalkSurface.Free(step,walker,a);}
internal static bool Ready(Aircraft a,int portal){if(portal!=0)return CompactAirTransport.Vandal(a.definition)?IbisDoors.Hold(a):IbisDoors.Hold(a,portal);if(KarTransport.Is(a.definition))return Transport.GroundSafe(a);var doors=Dismount.RampDoors(a);return doors.Length>0&&doors.All(d=>d is CargoRamp?((CargoRamp)d).IsOpen():F.Get<float>(d,"openAmount")>=.9f);}
internal static void Open(Aircraft a,int portal){if(portal==0)Transport.OpenDoors(a);else if(CompactAirTransport.Vandal(a.definition))IbisDoors.Hold(a);else IbisDoors.Hold(a,portal);}
internal static int Nearest(Aircraft a,DoorOperation op,Vector3 position,Unit walker=null){int best=99;float score=float.MaxValue;foreach(int p in Options(a,op)){Vector3 i,o,s;if(!Geometry(a,p,true,out i,out o,out s,walker))continue;float d=(s-position).sqrMagnitude;if(d<score){score=d;best=p;}}return best;}
internal static byte[] Snapshot(){using(var m=new System.IO.MemoryStream())using(var w=new System.IO.BinaryWriter(m)){w.Write((ushort)choices.Count);foreach(var p in choices){w.Write(p.Key);foreach(int v in p.Value)w.Write((byte)v);}return m.ToArray();}}
internal static void Receive(byte[] bytes){using(var m=new System.IO.MemoryStream(bytes))using(var r=new System.IO.BinaryReader(m)){int n=r.ReadUInt16();if(n>500||bytes.Length!=2+n*8)return;for(int i=0;i<n;i++){uint id=r.ReadUInt32();int[] v=new int[4];for(int j=0;j<4;j++)v[j]=r.ReadByte();if(v.Any(x=>x>4))return;choices[id]=v;}}}
}
}
