using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        internal static bool HandoffBusy(Aircraft a)=>CrewExclusive(a)||!VcsAirPolicy.CanChangeCabin(a);
        internal static bool PendingHandoff(Squad live,MountedUnit fresh)
        {
            foreach(var order in crewRequests.Values)
                if(order.Kind==Task.Handoff&&(live&&order.Team==live||fresh&&order.Mount==fresh))return true;
            return false;
        }
    }

    [HarmonyPatch]
    internal static partial class VcsManifest
    {
        internal enum Access:byte { Unavailable,Join,Ask,Own,Occupied,Requested,Reserved,Medical,Private,NoLeader,Park }
        static Access Inspect(Unit unit,Player actor,Row row)
        {
            var a=unit as Aircraft;
            var live=row.Live;
            if(live)
            {
                if(live.Server?VcsLink.Controls(actor,live):live==VcsLink.Local)return Access.Own;
                if(VcsLink.Assignment(live)!=0)
                {
                    var holder=VcsLink.Controller(live);
                    if(holder)row.Holder=ShortLabel(holder.GetDisplayName(PlayerNameContext.Other),15);
                    return Access.Occupied;
                }
                if(VcsMedicalEvac.Assigned(live))return Access.Medical;
                if(VcsRules.Leader(live)<0)return Access.NoLeader;
            }
            if(unit.IsServer&&VcsTransport.PendingHandoff(live,row.Cargo))return Access.Requested;
            if(live&&live.Server&&VcsLink.PassengerReserved(live))return Access.Reserved;
            if(!VcsLink.CanEnter(actor))return Access.Park;
            if(live)
            {
                if(SquadOwnership.CanCommand(live,actor)&&VcsTransport.PassengerAllowed(actor,live))return Access.Join;
                if(!a||!VcsTransport.PilotOwns(a,live,actor))return Access.Private;
            }
            else if(!a||!VcsCabin.Inspect(actor,a,row.Cargo,out _,out _))return Access.Unavailable;
            if(!a||!a.Player||a.Player==actor)return Access.Join;
            if(a.IsServer&&VcsTransport.HandoffBusy(a))return Access.Reserved;
            return Access.Ask;
        }

        static void Collect(List<Row> result,Unit unit,Player actor,INetworkPlayer observer)
        {
            result.Clear();
            void Add(Squad s)
            {
                if(!s||!s.Initialized||!s.Vehicle||s.Vehicle.disabled||s.Spec==null||s.AliveCount<1||
                   s.Mode!=SquadMode.Carried||s.CarrierId!=unit.persistentID.Id||s.Vehicle.HQ.Value!=actor.HQ||
                   observer!=null&&!SquadNet.VisibleTo(observer,s.Vehicle))return;
                result.Add(new Row{Live=s,Seat=s.SeatOffset,Name=s.Spec.Name,Count=s.AliveCount});
            }
            if(unit is Aircraft a&&Transport.Supported(a.definition))
            {
                foreach(var team in Transport.Carried(a))Add(team);
                foreach(var cargo in Transport.Fresh(a))
                {
                    if(!cargo.definition||!cargo.definition.unitPrefab||
                        !cargo.definition.unitPrefab.TryGetComponent<Squad>(out var team)||
                        team.Spec==null||team.Members==null)continue;
                    int slot=Transport.RailSeat(a,cargo);
                    if(slot<0)continue;
                    result.Add(new Row{Cargo=cargo,Seat=slot,Name=team.Spec.Name,Count=team.Members.Length});
                }
                result.Sort((left,right)=>left.Seat.CompareTo(right.Seat));
            }
            else if(unit is GroundVehicle v&&GroundTransport.Capacity(v.definition)>0)Add(GroundTransport.Passenger(v));
            foreach(var row in result)row.State=Inspect(unit,actor,row);
        }

        internal static string ShortLabel(string text,int limit)
        {
            if(string.IsNullOrWhiteSpace(text))return "";
            text=text.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').Replace('<','‹').Replace('>','›').Trim();
            if(text.Length<=limit)return text;
            return text.Substring(0,char.IsHighSurrogate(text[limit-2])?limit-2:limit-1)+"…";
        }
        internal static string VehicleName(Unit unit)
        {
            if(!unit||!unit.definition)return "Transport";
            string type=ShortLabel(unit.definition.unitName,26);
            string sign=ShortLabel(unit.MapUniqueName,18);
            if(type.Length==0)type="Transport";
            if(sign.Length==0||sign==type||sign==VcsTransport.PilotName(unit))return type;
            return type+"   "+sign;
        }
        internal static string CrewName(Unit unit)
        {
            var name=ShortLabel(VcsTransport.PilotName(unit),20);
            bool air=unit is Aircraft;
            if(name.Length>0)return (air?"Pilot   ":"Crew   ")+name;
            if(unit is GroundVehicle v&&(VcsVehicle.CrewedTransport(v)||ModCompatibility.PlayerDriving(v)))return "Player crew";
            return air?"AI pilot":"AI driver";
        }
        internal static string Seats {get;private set;}
        static string Occupancy(Unit unit)
        {
            if(unit is Aircraft a)
            {
                int cap=CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a));
                return Transport.SeatsUsed(a)+" / "+cap+" seats";
            }
            var team=unit is GroundVehicle v?GroundTransport.Passenger(v):null;
            return (team?team.AliveCount:0)+" / "+GroundTransport.Capacity(unit.definition)+" seats";
        }

        // A pose doesn't contain the controller name or a request still waiting
        // on the pilot. Query the host only while the map is inspecting a carrier.
        // This is a hint, never a grant. All claims still go through their own
        // authenticated checks with the exact squad or mounted weapon identity.
        const byte InspectPacket=182;
        sealed class Throttle { internal float At; }
        static readonly ConditionalWeakTable<INetworkPlayer,Throttle> requests=new();
        static readonly List<Row> inspection=new();
        static readonly Dictionary<(uint,int),(Access,string)> observed=new();
        static float nextQuery,validUntil;
        static uint sequence,expected;
        static void ClearInspection()
        {
            Seats=null;expected=0;validUntil=nextQuery=0;observed.Clear();
        }
        static void RefreshInspection()
        {
            if(Seats==null||Time.unscaledTime>=nextQuery&&Time.unscaledTime>=validUntil)Seats=Occupancy(Carrier);
            if(Carrier.IsServer){if(Time.unscaledTime>=nextQuery)nextQuery=Time.unscaledTime+.55f;return;}
            if(!NetworkManagerNuclearOption.IsLoaded||!NetworkManagerNuclearOption.i.Client.Active)return;
            if(Time.unscaledTime>=nextQuery)
            {
                nextQuery=Time.unscaledTime+.95f;
                expected=++sequence;
                using var buf=new MemoryStream(12);
                using var w=new BinaryWriter(buf);
                w.Write(expected);w.Write(Carrier.persistentID.Id);w.Write(Carrier.NetId);
                try{NetworkManagerNuclearOption.i.Client.Send(new InfantryPacket{Kind=InspectPacket,Data=buf.ToArray()},Channel.Unreliable);}
                catch(InvalidOperationException){return;}
            }
            if(Time.unscaledTime>=validUntil)return;
            foreach(var row in rows)
                if(row.State!=Access.Own&&row.State!=Access.Park&&row.State!=Access.Medical&&
                   row.State!=Access.NoLeader&&row.State!=Access.Unavailable&&
                   observed.TryGetValue((row.Live?row.Live.Vehicle.NetId:0u,row.Seat),out var state)&&
                   !(row.State==Access.Occupied&&state.Item1!=Access.Occupied))
                {row.State=state.Item1;row.Holder=state.Item2;}
        }
        [HarmonyPrefix,HarmonyPriority(Priority.Last),HarmonyPatch(typeof(SquadNet),"ServerMessage")]
        static bool InspectRequest(INetworkPlayer __0,InfantryPacket __1)
        {
            if(__1.Kind!=InspectPacket)return true;
            var b=__1.Data;
            if(__0==null||b==null||b.Length!=12||!SquadNet.peers.Contains(__0)||!MissionManager.IsRunning)return false;
            var timer=requests.GetValue(__0,_=>new Throttle());
            if(Time.unscaledTime<timer.At)return false;
            timer.At=Time.unscaledTime+.45f;
            var actor=SquadNet.ResolvePlayer(__0);
            if(!actor||!actor.HQ||!new PersistentID{Id=BitConverter.ToUInt32(b,4)}.TryGetUnit(out var unit)||
               !unit||!unit.definition||unit.disabled||unit.NetId!=BitConverter.ToUInt32(b,8)||
               unit.NetworkHQ!=actor.HQ||!SquadNet.VisibleTo(__0,unit))return false;
            Collect(inspection,unit,actor,__0);
            using var buf=new MemoryStream();
            using var w=new BinaryWriter(buf);
            w.Write(b);w.Write((byte)Math.Min(64,inspection.Count));w.Write(Occupancy(unit));
            for(int i=0;i<inspection.Count&&i<64;i++)
            {
                var row=inspection[i];
                w.Write(row.Live?row.Live.Vehicle.NetId:0u);w.Write(row.Seat);
                w.Write((byte)row.State);w.Write(row.Holder??"");
            }
            inspection.Clear();
            SquadNet.SendAuthenticated(__0,InspectPacket,buf.ToArray());
            return false;
        }
        [HarmonyPrefix,HarmonyPriority(Priority.Last),HarmonyPatch(typeof(SquadNet),"ClientMessage")]
        static bool InspectReply(InfantryPacket __1)
        {
            if(__1.Kind!=InspectPacket)return true;
            var b=__1.Data;
            if(!Carrier||Carrier.IsServer||b==null||b.Length<14||b.Length>4096||expected==0||
               BitConverter.ToUInt32(b,0)!=expected||BitConverter.ToUInt32(b,4)!=Carrier.persistentID.Id||
               BitConverter.ToUInt32(b,8)!=Carrier.NetId||b[12]>64)return false;
            observed.Clear();validUntil=0;
            try
            {
                using var buf=new MemoryStream(b);
                using var reader=new BinaryReader(buf);
                buf.Position=13;
                var occupancy=ShortLabel(reader.ReadString(),24);
                for(int i=0;i<b[12];i++)
                {
                    var key=(reader.ReadUInt32(),reader.ReadInt32());
                    var access=reader.ReadByte();
                    if(access>(byte)Access.Park)return false;
                    observed[key]=((Access)access,ShortLabel(reader.ReadString(),15));
                }
                if(buf.Position==buf.Length){Seats=occupancy;validUntil=Time.unscaledTime+2.25f;}
            }
            catch(Exception e)when(e is IOException||e is ArgumentException||e is FormatException){}
            return false;
        }
    }
}
