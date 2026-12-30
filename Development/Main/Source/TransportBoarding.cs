using System;
using System.Reflection;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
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
