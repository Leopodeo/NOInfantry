using System;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        // Unanswered requests reserve their squad, never an aircraft. Once a
        // human accepts a pickup, account for it alongside the core's pending
        // map orders until native boarding takes ownership of the same seats.
        static int HeldSeats(Aircraft a,Squad exclude)
        {
            if(!a||!a.IsServer||crewRequests.Count==0)return 0;
            int count=0;
            foreach(var ticket in crewRequests.Values)
            {
                if(ticket.Kind!=Task.Pickup||ticket.Vehicle!=a||ticket.Net!=a.NetId||
                   ticket.Crew!=a.Player||ticket.Side!=a.NetworkHQ||
                   ticket.State!=Phase.Inbound&&ticket.State!=Phase.Waiting)continue;
                var s=ticket.Team;
                if(!s||s==exclude||s.Mode!=SquadMode.Ground||!s.Vehicle||s.Vehicle.disabled||
                   s.Vehicle.NetId!=ticket.TeamNet||s.F7PickupAircraft==a&&s.F7PickupRevision==s.GroundOrderRevision)
                    continue;
                count+=s.AliveCount*Motorbikes.Stride(s.Spec);
            }
            return count;
        }

        // HasSeats and the native map-order path both consult PendingSeats.
        // Leave the native free-seat search, cargo bounds and bike fit intact.
        // This method never substitutes a fake occupant in the manifest.
        [HarmonyPatch(typeof(AircraftBoardingOrder),"PendingSeats")]
        static class PendingCrewSeats
        {
            static void Postfix(Aircraft __0,Squad __1,ref int __result)
            {
                if(crewRequests.Count>0)__result+=HeldSeats(__0,__1);
            }
        }

        static bool ExitInUse(Aircraft a,Squad entering)
        {
            foreach(var s in Squad.Live)
                if(s&&s!=entering&&s.CarrierId==a.persistentID.Id&&s.Vehicle&&!s.Vehicle.disabled&&
                   (s.Mode==SquadMode.Deploying&&s.Deployment!=null&&!s.Deployment.AirframeClear||
                    s.Mode==SquadMode.Paradropping&&s.Flight!=null&&(s.Flight.Waiting>0||s.Flight.Roping>0)))
                    return true;
            return false;
        }

        // Ground observers carry no player identity. A private, lease-bound
        // driver label follows seat changes even after the pickup card closes.
        // No names are broadcast to bystanders or other crews.
        static float nextDriver,driverUntil;
        static uint driverUnit,driverNet,driverToken;
        static string driverName;
        static void ClearDrivers()
        {
            driverName=captain=null;namedPilot=null;
            nextDriver=driverUntil=nameTime=0;
            driverUnit=driverNet=driverToken=0;
        }
        static void UpdateDrivers()
        {
            if(Time.unscaledTime<nextDriver||!VcsLink.AnyLease)return;
            nextDriver=Time.unscaledTime+1f;
            VcsLink.ForControllers(ObserveDriver);
        }
        static void ObserveDriver(INetworkPlayer peer,Player p,Squad s)
        {
            if(peer==null||!p||!s||s.Mode!=SquadMode.Carried||s.CarrierId==0||
               !new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit)||!(unit is GroundVehicle v)||
               !v||v.disabled||v.NetworkHQ!=p.HQ||!SquadNet.VisibleTo(peer,v))return;
            var driver=VcsVehicle.TransportCrew(v);
            if(!driver||driver==p||driver.HQ!=p.HQ)return;
            using var stream=new MemoryStream(60);
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Driver);w.Write(VcsLink.Assignment(s));
            w.Write(s.CarrierId);w.Write(v.NetId);w.Write(Callsign(driver));
            SquadNet.SendAuthenticated(peer,Report,stream.ToArray());
        }
        static void ReadDriver(BinaryReader reader)
        {
            var s=VcsLink.Local;
            if(!s||s.Mode!=SquadMode.Carried)return;
            uint token=reader.ReadUInt32(),id=reader.ReadUInt32(),net=reader.ReadUInt32();
            if(token==0||VcsLink.Assignment(s)!=token||id!=s.CarrierId||
               id==0||net==0||!new PersistentID{Id=id}.TryGetUnit(out var u)||!(u is GroundVehicle)||
               !u||u.disabled||u.NetId!=net||!s.Vehicle||s.Vehicle.NetworkHQ!=u.NetworkHQ)return;
            string name=reader.ReadString();
            if(reader.BaseStream.Position!=reader.BaseStream.Length||string.IsNullOrEmpty(name)||name.Length>32)return;
            driverName=name;driverToken=token;driverUnit=id;driverNet=net;driverUntil=Time.unscaledTime+2.6f;
        }
        internal static bool HasDriverName(GroundVehicle v)=>v&&!v.IsServer&&Time.unscaledTime<driverUntil&&
            v.NetId==driverNet&&v.persistentID.Id==driverUnit&&VcsLink.Local&&
            VcsLink.Local.CarrierId==driverUnit&&VcsLink.Assignment(VcsLink.Local)==driverToken;
    }
}
