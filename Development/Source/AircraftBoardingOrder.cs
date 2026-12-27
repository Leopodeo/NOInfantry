using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Selected pickup only. Reuse normal physical boarding and all its checks.
    internal static class AircraftBoardingOrder
    {
        private const float WalkInDistance=60f;
        private static bool Near(Squad s,Aircraft a)=>Vector3.SqrMagnitude(s.transform.position-a.transform.position)<=WalkInDistance*WalkInDistance;
        private static int PendingSeats(Aircraft a,Squad excluded)=>Squad.Live.Where(s=>s!=null&&s!=excluded&&s.Mode==SquadMode.Ground&&s.F7PickupAircraft==a&&s.F7PickupRevision==s.GroundOrderRevision&&!s.Vehicle.disabled).Sum(s=>s.AliveCount*Motorbikes.Stride(s.Spec));
        private static bool HasSeats(Squad s,Aircraft a)=>Transport.SeatsUsed(a)+PendingSeats(a,s)+s.AliveCount*Motorbikes.Stride(s.Spec)<=CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a));
        private static bool Approach(Squad s,Aircraft a)
        {
            if(!Dismount.TryAnchors(a,out var entry,out var exit))return false;
            var direction=exit-entry;direction.y=0f;
            if(direction.sqrMagnitude<.01f)return false;
            var rally=exit+direction.normalized*25f;
            if(!WalkSurface.Ground(rally,s.Vehicle,a,Plugin.GroundHeight.Value,out var point))return false;
            if(!GroundMovement.SetDestination(s,point.ToGlobalPosition(),true))return false;
            s.F7PickupAircraft=a;s.F7PickupRevision=s.GroundOrderRevision;s.F7PickupAnchor=a.transform.position.ToGlobalPosition();
            s.F7PickupRetry=0f;return true;
        }
        internal static void Tick(Squad s)
        {
            var a=s.F7PickupAircraft;
            if(a==null){s.F7PickupAircraft=null;return;}
            if(s.F7PickupRevision!=s.GroundOrderRevision||s.Mode!=SquadMode.Ground||s.Vehicle.disabled){s.F7PickupAircraft=null;return;}
            if(a.disabled||a.HQ.Value!=s.Vehicle.HQ.Value||!Transport.GroundSafe(a)||FieldCabin.BlocksTroopRamp(a))
            {s.F7PickupAircraft=null;NavigationPolicy.Hold(s);return;}
            if(Time.time<s.F7PickupRetry)return;
            s.F7PickupRetry=Time.time+1f;
            if(Near(s,a))
            {
                if(!HasSeats(s,a)){s.F7PickupAircraft=null;NavigationPolicy.Hold(s);return;}
                if(Embark.Begin(s,a)){s.F7PickupAircraft=null;return;}
            }
            if(Vector3.SqrMagnitude(a.transform.position-s.F7PickupAnchor.ToLocalPosition())>100f)
            {
                if(!Approach(s,a)){s.F7PickupAircraft=null;NavigationPolicy.Hold(s);}
            }
        }
        internal static string Apply(Player player,uint carrierId,HashSet<uint> ids,out int accepted)
        {
            accepted=0;
            var aircraft=player?.Aircraft;
            if(!SquadNet.Controls(player,aircraft)||aircraft.persistentID.Id!=carrierId)
                return "Select your own aircraft to board.";
            if(!Transport.Supported(aircraft.definition)||PrimroseCompatibility.Is(aircraft.definition)||KarTransport.Is(aircraft.definition))
                return "This aircraft does not support walk-in infantry pickup.";
            if(!Transport.GroundSafe(aircraft))return "Land and stop your aircraft before boarding.";
            if(FieldCabin.BlocksTroopRamp(aircraft))return FieldCabin.BlockedTroopRampMessage;

            var teams=Squad.Live.Where(s=>s!=null&&s.Vehicle!=null&&ids.Contains(s.Vehicle.persistentID.Id))
                .OrderBy(s=>(s.transform.position-aircraft.transform.position).sqrMagnitude).ThenBy(s=>s.Vehicle.persistentID.Id).ToArray();
            string reason="No selected deployed squad can board.";
            foreach(var s in teams)
            {
                if(!s.Initialized||!s.Server||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||s.AliveCount==0||!SquadOwnership.CanCommand(s,player))
                {reason="Selected squad unavailable or belongs to another player.";continue;}
                if(s.AfterShelterPickup!=null||s.F7PickupAircraft!=null&&s.F7PickupRevision==s.GroundOrderRevision){reason="Squad already has a pending pickup order.";continue;}
                if(!HasSeats(s,aircraft))
                {reason="Not enough free seats for the selected squad.";continue;}
                if(Near(s,aircraft))
                {
                    if(!Embark.Begin(s,aircraft)){reason="Cannot board: wait for a clear entrance or reposition your aircraft.";continue;}
                }
                else if(!Approach(s,aircraft)){reason="Cannot find a ground approach to the aircraft.";continue;}
                accepted++;
            }
            if(accepted==0)return reason;
            string message=accepted==1?"Selected squad ordered to board.":accepted+" selected squads ordered to board.";
            if(accepted<ids.Count)message+=" Other selections not accepted: "+reason;
            return message+" Stay on the ground.";
        }
    }

    internal sealed partial class SquadCommandUI
    {
        private Squad[] SelectedBoardingSquads(FactionHQ faction)=>Squad.Live.Where(s=>s!=null&&s.Vehicle!=null&&
            s.Mode==SquadMode.Ground&&!s.Vehicle.disabled&&s.Vehicle.HQ.Value==faction&&selected.Contains(s.Vehicle.persistentID.Id)).ToArray();

        private bool PreferAircraftBoardingTarget(Unit unit)
        {
            if(mapTool!=MapTool.None||planningDrop||buildChoices!=null&&buildChoices.activeSelf)return false;
            return unit is Aircraft&&GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&
                player.Aircraft==unit&&SelectedBoardingSquads(player.HQ).Length>0;
        }

        private bool TryAircraftBoardingOrder(Player player,uint near)
        {
            if(player?.Aircraft==null||near==0||near!=player.Aircraft.persistentID.Id)return false;
            var teams=SelectedBoardingSquads(player.HQ);
            if(teams.Length==0)return false;
            if(teams.Length>128){SetMapFeedback("Select at most 128 deployed squads.",true);return true;}
            MapOrderReceipt.Send(MapOrderReceipt.BoardAircraft(AwaitMapOrder(),near,teams.Select(s=>s.Vehicle.persistentID.Id).ToArray()));
            return true;
        }
    }
}