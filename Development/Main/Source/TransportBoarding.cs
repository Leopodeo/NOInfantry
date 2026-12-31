using System;
using System.IO;
using System.Reflection;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        // Use the ordinary consent ticket, but address the vehicle the soldier
        // is actually standing beside. No catalogue lookup or dispatch order.
        internal static bool Booking(Squad s)=>CurrentRide(s)&&card.Kind==Task.Pickup;
        internal static void AskAtDoor(Squad s,Unit carrier)
        {
            if(!s||s!=VcsLink.Local||!s.Vehicle||!carrier||Menu)return;
            if(CurrentRide(s)){RequestMenu(s);return;}
            if(pending!=0){Feedback("Waiting for transport response");return;}
            uint id=MapOrderReceipt.NextId();
            using var stream=new MemoryStream(26);
            using var w=new BinaryWriter(stream);
            w.Write(id);w.Write(Action);w.Write((byte)Op.BoardHere);
            w.Write(VcsLink.Assignment(s));w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            w.Write(carrier.persistentID.Id);w.Write(carrier.NetId);
            StartRequest(id,Op.BoardHere,stream.ToArray());
        }

        static Result BoardHere(Player caller,Squad s,byte[] packet,Result r)
        {
            int member=VcsLink.ControlledMember(s);
            // A few metres of slack for movement between scan and delivery.
            if(!Resolve(Id(packet,18),Id(packet,22),out var carrier)||!VcsRules.Eligible(s,member)||
               (VcsLink.MemberFeet(s,member)-carrier.transform.position).sqrMagnitude>30f*30f)
                return Reject(r,"Move closer to the transport");
            if(!Available(carrier,s,caller,out var crew,out _,true)||!crew)
                return Reject(r,"Crew unavailable or no room for this squad");
            Register(new Job{Vehicle=carrier,Team=s,Customer=caller,Crew=crew,Kind=Task.Pickup,
                Count=s.AliveCount,Point=carrier.transform.position.ToGlobalPosition(),
                Deadline=Time.time+30f,State=Phase.Offered,Status="BOARDING REQUEST"});
            return OK(r,"Boarding requested   /   Waiting for crew");
        }

        // Optional entry points keep the expansion usable on older cores and
        // leave the native pilot-only rules intact when BattleSpace is off.
        internal static void BindPassengerOrders()
        {
            const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
            typeof(AircraftBoardingOrder).GetField("PassengerOrder",flags)?.SetValue(null,
                (Func<Player,Aircraft,Squad,uint>)PassengerOrder);
            typeof(AircraftBoardingOrder).GetField("PassengerBoarded",flags)?.SetValue(null,
                (Action<Player,Aircraft,Squad>)PassengerBoarded);
            typeof(CabinDefense).GetField("PlayerSquad",flags)?.SetValue(null,
                (Func<Squad,bool>)(s=>VcsLink.Assignment(s)!=0));
        }

        static bool WaitingForRider(Aircraft a,Squad rider)
        {
            foreach(var flight in waitingFlights)
                if(flight.Aircraft==a&&flight.Team==rider&&flight.Side==a.NetworkHQ&&flight.Net==a.NetId&&
                   flight.Pilot&&flight.Pilot.aircraft==a&&flight.Pilot.currentState is PilotParkedState)
                    return true;
            return false;
        }

        static uint PassengerOrder(Player caller,Aircraft a,Squad guest)
        {
            if(!caller||!caller.HQ)return 0;
            // Local hit testing can use the replicated assignment. Only the
            // server can accept a squad, using the authenticated player object.
            var rider=!a||!a.IsServer?VcsLink.Local:VcsLink.Controlled(Local(caller)?null:caller.Owner);
            if(!rider||!rider.Vehicle||rider.Vehicle.disabled||rider.Mode!=SquadMode.Carried||
               rider.CarrierId==0||rider.Vehicle.NetworkHQ!=caller.HQ)return 0;
            uint lease=VcsLink.Assignment(rider);
            if(!a)return guest?0:lease;
            if(lease==0||a.disabled||a.Player||a.persistentID.Id!=rider.CarrierId||a.NetworkHQ!=caller.HQ)return 0;
            if(!a.IsServer)return guest?0:lease;
            if(!VcsLink.Controls(caller,rider))return 0;
            if(!guest)return lease;
            if(!WaitingForRider(a,rider)||!Reachable(caller)||!Visible(caller,a)||Assigned(a)||
               !IdleCabin(a)||VcsAirMission.ExitState(a)!=null||Stabo.Attached(a)!=null||
               VcsMedicalEvac.Assigned(rider)||!SharesCabin(a,rider,caller))return 0;
            if(guest==rider||!guest.Server||!guest.Initialized||guest.Mode!=SquadMode.Ground||
               !guest.Vehicle||guest.Vehicle.disabled||guest.Vehicle.NetworkHQ!=caller.HQ||guest.AliveCount<1||
               !Visible(caller,guest.Vehicle)||!CanOrderPassengers(guest,caller)||!Parties(guest,caller,a)||
               VcsLink.Assignment(guest)!=0||VcsLink.PassengerReserved(guest)||Assigned(guest)||
               guest.GroundPickupCarrier||guest.AfterShelterPickup||guest.Passage!=null||guest.ShelterSlots!=null||
               guest.ExitBlocked||guest.ChargeOrder!=null||guest.Vehicle.IsSlung()||SFRescue.Owns(guest)||
               FieldOperators.Count(guest)>0||Motorbikes.Riding(guest)||!CompactAirTransport.Usable(a,guest.Spec)||
               DoorRouting.Mask(a,DoorOperation.Pickup)==0||DoorRouting.Mask(a,DoorOperation.Ground)==0||
               Motorbikes.Is(guest.Spec)&&(!Motorbikes.RampAvailable(a)||(DoorRouting.Mask(a,DoorOperation.Pickup)&1)==0))return 0;
            return lease;
        }

        static void PassengerBoarded(Player caller,Aircraft a,Squad guest)
        {
            if(!guest||guest.Mode!=SquadMode.Boarding||guest.CarrierId!=a.persistentID.Id)return;
            // Preserve a private deployment's owner. A public squad gets a
            // cabin-only grant so an unrelated claimant cannot take over the
            // flight. SweepHandoffs expires it on exit, abort or disconnect.
            WatchBoarding(guest,a,caller);
            if(guest.CommandOwner==0&&!InHandoff(guest))
                grants[guest]=new Transfer{Holder=caller,Vehicle=a,Owner=0,Temporary=true};
        }
    }
}
