using System;
using System.Collections.Generic;
using System.IO;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        static string JumpName(Task kind)=>kind==Task.Halo?"HALO":kind==Task.Haho?"HAHO":"STRAIGHT DROP";

        static string JumpEligibility(Aircraft a,Squad s,Task kind)
        {
            if(!Transport.Supported(a.definition)||!AirDrop.Eligible(s)||!a.rb||!a.isActiveAndEnabled||
                KarTransport.Is(a.definition)||!AIAircraftPolicy.AllowsRelease(a))
                return "This flight cannot perform a parachute insertion";
            if(!ParachuteKit.Available(s))return ParachuteKit.Missing;
            if(kind!=Task.Straight&&!ParachutePlan.Capable(s.Spec))return "Straight chute only";
            if(Stabo.Attached(a)!=null||FieldCabin.BlocksTroopRamp(a)||DoorRouting.Mask(a,DoorOperation.Air)==0)
                return "No airborne exit available";
            return null;
        }
        // A passenger asks for this team only. Pilot consent never writes to
        // the carrier's release mode or spends someone else's cargo station.
        static string JumpCheck(Job j,Aircraft a,out bool opening)
        {
            opening=false;
            var s=j.Team;
            var problem=JumpEligibility(a,s,j.Kind);
            if(problem!=null)return problem;
            if(a.IsLanded())return "Await takeoff";
            if(!AirDrop.Validate(a,out var reason,s.Spec))return reason;
            var busy=InfantryManifest.Conflict(a,Insertion.Parachute);
            if(busy!=null)return busy;
            foreach(var other in Squad.Live)
                if(other&&other!=s&&other.CarrierId==s.CarrierId&&
                    (other.Mode==SquadMode.Boarding||other.Mode==SquadMode.Deploying))return "Exit in use";
            foreach(int portal in DoorRouting.Options(a,DoorOperation.Air))
            {
                DoorRouting.Open(a,portal);
                opening|=!DoorRouting.Ready(a,portal);
            }
            return opening?"OPENING RAMP":null;
        }
        static void AdvanceJump(Job j,Aircraft a)
        {
            if(Time.time<j.CheckAt)return;
            j.CheckAt=Time.time+.35f;
            var problem=JumpCheck(j,a,out bool opening);
            if(problem==null)Status(j,Phase.Ready,"READY TO JUMP");
            else if(opening)Status(j,Phase.Opening,"OPENING RAMP");
            else Status(j,Phase.Inbound,JumpName(j.Kind)+"   /   "+Short(problem,66));
        }
        static string ConfirmJump(Job j,Aircraft a,out bool accepted)
        {
            accepted=false;
            var blocked=JumpCheck(j,a,out _);
            if(blocked!=null)return blocked;
            try
            {
                j.Team.Deploy(a,true,Transport.NextDropSlot(a));
            }
            catch(InvalidOperationException failure){return failure.Message;}
            accepted=j.Team.Mode==SquadMode.Paradropping||j.Team.Mode==SquadMode.Airborne;
            if(!accepted)return "Jump could not start";
            // NativeCargo.Deployed completes the original job, whether the
            // pilot used the cargo controls or the guest pressed E first.
            CargoSelectionRefresh.Request(a);
            return JumpName(j.Kind)+"   /   Squad deploying";
        }

        // Brief, crew-only navigation pings are independent of every ticket.
        // Authenticated carrier identity prevents a stale mark from following
        // the pilot to a new aircraft or appearing to observers.
        static readonly Dictionary<Player,float> pingCooldown=new();
        static readonly List<Player> pingExpired=new();
        sealed class CabinPing
        {
            internal uint Unit,Net,Team;
            internal GlobalPosition Point;
            internal string Name;
            internal float Until;
        }
        static readonly List<CabinPing> pings=new();
        static void ClearPings(){pingCooldown.Clear();pingExpired.Clear();pings.Clear();}
        static void SweepPings()
        {
            if(pingCooldown.Count==0)return;
            foreach(var row in pingCooldown)if(!row.Key||Time.unscaledTime>=row.Value)pingExpired.Add(row.Key);
            foreach(var key in pingExpired)pingCooldown.Remove(key);
            pingExpired.Clear();
        }
        internal static Result PingPilot(Player p,Squad s,Unit carrier,byte[] b,Result r)
        {
            if(!Server||!p||!s||!carrier||!s.Vehicle||b.Length!=38||!Reachable(p)||
               s.Mode!=SquadMode.Carried||s.CarrierId!=carrier.persistentID.Id||!VcsLink.Controls(p,s))return r;
            var operatorAt=Operator(carrier);
            if(!operatorAt||operatorAt==p||operatorAt.HQ!=p.HQ||!Reachable(operatorAt)||!Visible(operatorAt,carrier))
                return Reject(r,"No player crew available");
            if(pingCooldown.TryGetValue(p,out float after)&&after>Time.unscaledTime)
                return Reject(r,"Wait a moment before pinging again");
            var point=new GlobalPosition(BitConverter.ToSingle(b,25),BitConverter.ToSingle(b,29),BitConverter.ToSingle(b,33));
            if(!Finite(point.x)||!Finite(point.y)||!Finite(point.z)||!((point-carrier.GlobalPosition()).sqrMagnitude<=60000f*60000f))
                return Reject(r,"Choose a point within 60 km");
            // Give map points a ground height. Open water can be marked too.
            if(SquadCommandUI.TryMapGround(point,out var ground))point=ground;
            else if(Physics.Raycast(new Vector3(point.ToLocalPosition().x,Datum.LocalSeaY+30000,point.ToLocalPosition().z),
                      Vector3.down,out var hit,60000,PhysicsLayers.WaterMask|PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                point=hit.point.ToGlobalPosition();
            else return Reject(r,"Choose terrain or water");
            pingCooldown[p]=Time.unscaledTime+1f;
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Ping);w.Write(carrier.persistentID.Id);w.Write(carrier.NetId);w.Write(s.Vehicle.persistentID.Id);
            w.Write(point.x);w.Write(point.y);w.Write(point.z);w.Write(Callsign(p));
            SendTo(operatorAt,stream.ToArray());
            return OK(r,"Ping sent to "+Callsign(operatorAt));
        }
        static Unit PilotUnit(uint id,uint net)
        {
            if(!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.disabled||unit.NetId!=net)return null;
            return unit==VcsVehicle.Local||unit is Aircraft a&&GameManager.IsLocalAircraft(a)?unit:null;
        }
        static void ReadPing(BinaryReader reader)
        {
            var ping=new CabinPing{Unit=reader.ReadUInt32(),Net=reader.ReadUInt32(),Team=reader.ReadUInt32(),
                Point=new GlobalPosition(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle()),
                Name=reader.ReadString(),Until=Time.unscaledTime+12f};
            if(reader.BaseStream.Position!=reader.BaseStream.Length||ping.Team==0||
               !Finite(ping.Point.x)||!Finite(ping.Point.y)||!Finite(ping.Point.z))return;
            var vehicle=PilotUnit(ping.Unit,ping.Net);
            if(!vehicle)return;
            for(int i=pings.Count-1;i>=0;i--)
                if(pings[i].Team==ping.Team||pings[i].Until<Time.unscaledTime)pings.RemoveAt(i);
            if(pings.Count>=6)pings.RemoveAt(0);
            pings.Add(ping);
            Feedback(ping.Name+"   /   Ping   "+VectorLabel(ping.Point,vehicle.transform.position));
            if(!GameManager.IsHeadless)VcsAudio.Cue(2);
        }
        static void DrawPings()
        {
            for(int i=pings.Count-1;i>=0;i--)
            {
                var ping=pings[i];
                if(ping.Until<Time.unscaledTime||!PilotUnit(ping.Unit,ping.Net)){pings.RemoveAt(i);continue;}
                Marker(ping.Point,Short(ping.Name,15),Gold);
            }
        }
        static Player namedPilot;
        static string captain;
        static float nameTime;
        internal static string PilotName(Unit carrier)
        {
            if(!carrier)return "";
            Player crew=carrier is Aircraft a?a.Player:carrier is GroundVehicle v?VcsVehicle.TransportCrew(v):null;
            if(crew)
            {
                if(namedPilot!=crew||Time.unscaledTime>=nameTime)
                {namedPilot=crew;nameTime=Time.unscaledTime+2f;captain=Callsign(namedPilot);}
                return captain;
            }
            if(carrier is GroundVehicle ground&&HasDriverName(ground))return driverName;
            if(card!=null&&!card.Crew&&card.UnitId==carrier.persistentID.Id&&card.Net==carrier.NetId)
                return card.Sender??"";
            return "";
        }
    }
}
