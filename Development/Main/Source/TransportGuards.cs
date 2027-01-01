using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        // A public AI squad is normally selectable by any friendly player.
        // A map order must not use that permission to park another person's
        // vehicle or queue a player-controlled squad against their wishes.
        // Keep eligible members of mixed map selections on the native path.
        static void Exclude(ref HashSet<uint> filtered,HashSet<uint> input,uint id)
        {
            filtered??=new HashSet<uint>(input);
            filtered.Remove(id);
        }

        static bool Parties(Squad s,Player caller,Unit carrier)
        {
            if(!s||!s.Server)return true;
            if(VcsMedicalEvac.Assigned(s)||Reserved(carrier,s))return false;
            if(bookings.TryGetValue(s,out var task)&&task.Kind==Task.Pickup)return false;
            var holder=VcsLink.Controller(s);
            return !holder||holder==caller;
        }

        // A public squad still has one player at the controls. Transport
        // consent grants the existing vehicle crew access to the ramp only.
        // On F9, keep the same passenger's temporary cabin right until unload.
        internal static bool CanOrderPassengers(Squad s,Player caller)
        {
            if(!s||!s.Server||!caller)return false;
            if(VcsLink.Assignment(s)!=0)return VcsLink.Controls(caller,s);
            return SquadOwnership.CanCommand(s,caller)&&
                (!grants.TryGetValue(s,out var t)||t.Holder==caller||!InHandoff(s));
        }

        static bool CrewPickup(GroundVehicle v,Squad s,Player rider,Player crew)=>
            rider&&crew&&s&&s.Mode==SquadMode.Ground&&!s.GroundPickupCarrier&&!s.F7PickupAircraft&&
            jobs.TryGetValue(v,out var j)&&j.Kind==Task.Pickup&&j.Team==s&&
            (j.State==Phase.Inbound||j.State==Phase.Waiting)&&j.Customer==rider&&j.Crew==crew&&Valid(j);
        static bool CrewStopped(GroundVehicle v)=>v&&v.rb&&
            v.rb.linearVelocity.sqrMagnitude<=.42f&&v.rb.angularVelocity.sqrMagnitude<.25f;

        // The pilot's "Deploy selected" command uses the native squad-order
        // handler, unlike the cargo weapon. Replace only this one authorization
        // check. Keep core carrier, sortie, safety and insertion checks intact.
        [HarmonyPatch(typeof(SquadCommands),nameof(SquadCommands.Execute))]
        static class SelectedCargo
        {
            static bool Prefix(Player __0,byte __2,ref string __result)
            {
                // Ground is an explicit panel choice. Auto instead uses the
                // core's own landing, rope and parachute selection.
                if(__2!=3||!__0||!SquadNet.Controls(__0,__0.Aircraft)||Transport.GroundSafe(__0.Aircraft))return true;
                __result="Land and stop before deploying infantry on the ground.";
                return false;
            }
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var authorize=AccessTools.Method(typeof(SquadOwnership),nameof(SquadOwnership.CanCommand),
                    new[]{typeof(Squad),typeof(Player)});
                var check=AccessTools.Method(typeof(SelectedCargo),nameof(PilotCommand));
                bool patched=false;
                foreach(var op in instructions)
                {
                    if(!patched&&op.Calls(authorize))
                    {
                        yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_2).MoveLabelsFrom(op);
                        op.operand=check;
                        patched=true;
                    }
                    yield return op;
                }
            }

            static bool PilotCommand(Squad s,Player p,byte action)
            {
                bool release=action>=3&&action<=5||action==20;
                if(SquadOwnership.CanCommand(s,p))
                {
                    // Public AI teams may change operators without changing
                    // ownership. Only the current holder can change their
                    // stance, even on foot after leaving the carrier.
                    if(action==15||action==16)return CanOrderPassengers(s,p);
                    return release||s.Mode!=SquadMode.Carried&&s.Mode!=SquadMode.Boarding&&!s.GroundPickupCarrier||
                        CanOrderPassengers(s,p);
                }
                if(!release||!p||!s||!s.Server||!s.Vehicle||s.Vehicle.disabled||
                    s.Mode!=SquadMode.Carried||s.Vehicle.NetworkHQ!=p.HQ||VcsMedicalEvac.Assigned(s))return false;
                var a=p.Aircraft;
                return SquadNet.Controls(p,a)&&!a.HasEjected()&&s.CarrierId==a.persistentID.Id&&
                    grants.TryGetValue(s,out var t)&&t.Vehicle==a&&InHandoff(s);
            }
        }

        [HarmonyPatch(typeof(AircraftBoardingOrder),nameof(AircraftBoardingOrder.Apply))]
        static class BoardingOrders
        {
            static bool Prefix(Player __0,uint __1,ref HashSet<uint> __2,ref int __3,ref string __result)
            {
                var a=__0?__0.Aircraft:null;
                if(!a||!a.IsServer||a.persistentID.Id!=__1||!SquadNet.Controls(__0,a)||__2==null)return true;
                if(VcsMedicalEvac.Assigned(a))
                {__3=0;__result="Aircraft reserved for medical evacuation";return false;}
                HashSet<uint> filtered=null;
                foreach(var id in __2)
                    if(new PersistentID{Id=id}.TryGetUnit(out var unit)&&unit&&unit.NetworkHQ==__0.HQ&&
                       unit.TryGetComponent<Squad>(out var s)&&!Parties(s,__0,a))
                        Exclude(ref filtered,__2,id);
                if(filtered==null)return true;
                if(filtered.Count>0){__2=filtered;return true;}
                __3=0;__result="Squad occupied   /   Ask the infantry player to request a pickup";
                return false;
            }
        }

        [HarmonyPatch(typeof(GroundTransport),nameof(GroundTransport.ApplyOrder))]
        static class TransportOrders
        {
            static bool Prefix(Player __0,byte __1,ref HashSet<uint> __2,uint __3,ref int __4,ref string __result)
            {
                if(!__0||!__0.HQ||__2==null)return true;
                HashSet<uint> filtered=null;
                if(__1==MapOrderReceipt.EmbarkTransport)
                {
                    if(!new PersistentID{Id=__3}.TryGetUnit(out var carrier)||!(carrier is GroundVehicle v)||
                       !v||!v.IsServer||v.NetworkHQ!=__0.HQ)return true;
                    var crew=VcsVehicle.TransportCrew(v);
                    if(crew&&!VcsVehicle.OnTransportCrew(v,__0))
                    {
                        // Both E and a contextual map click use this path.
                        // A pending ticket never authorizes forced boarding.
                        // Accepted consent is for one exact team, even when
                        // the map selection includes other friendly squads.
                        if(!jobs.TryGetValue(v,out var pickup)||!CrewPickup(v,pickup.Team,__0,crew)||
                            !__2.Contains(pickup.Team.Vehicle.persistentID.Id))
                        {__4=0;__result="Player crew   /   Request a pickup through Transport";return false;}
                        if(!CrewStopped(v))
                        {__4=0;__result="Wait for the driver to stop";return false;}
                        if(__2.Count!=1)__2=new HashSet<uint>{pickup.Team.Vehicle.persistentID.Id};
                        return true;
                    }
                    foreach(var id in __2)
                        if(new PersistentID{Id=id}.TryGetUnit(out var unit)&&unit&&unit.NetworkHQ==__0.HQ&&
                           unit.TryGetComponent<Squad>(out var s)&&!Parties(s,__0,v))
                            Exclude(ref filtered,__2,id);
                }
                else
                {
                    foreach(var id in __2)
                    {
                        if(!new PersistentID{Id=id}.TryGetUnit(out var unit)||!(unit is GroundVehicle v)||
                           !v||!v.IsServer||v.NetworkHQ!=__0.HQ)continue;
                        var s=GroundTransport.Passenger(v);
                        if(s&&!CanOrderPassengers(s,__0)||
                           !VcsVehicle.OnTransportCrew(v,__0)&&VcsVehicle.TransportCrew(v)&&VcsLink.Controller(s)!=__0)
                            Exclude(ref filtered,__2,id);
                    }
                }
                if(filtered==null)return true;
                if(filtered.Count>0){__2=filtered;return true;}
                __4=0;__result="Transport or passenger squad already assigned";
                return false;
            }
        }
    }

    internal static partial class VcsVehicle
    {
        internal static bool OnTransportCrew(GroundVehicle v,Player p)
        {
            foreach(var l in active)if(l.Ground==v&&l.Player==p&&!l.Borrowed)return true;
            return false;
        }
    }
}
