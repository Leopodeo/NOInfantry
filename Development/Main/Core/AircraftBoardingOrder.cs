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
        // Optional BattleSpace integration. A null team identifies the current
        // passenger's aircraft. A concrete team must pass host authorization
        // for this exact lease, including on arrival from a distant approach.
        internal static Func<Player,Aircraft,Squad,uint> PassengerOrder=null;
        internal static Action<Player,Aircraft,Squad> PassengerBoarded=null;
        internal sealed class PassengerApproach
        {
            internal Player Caller;
            internal uint Lease;
            internal float Until;
        }
        private static uint Rider(Player player,Aircraft a,Squad s=null)=>
            player&&player.HQ&&a&&!a.disabled&&!a.Player&&a.HQ.Value==player.HQ?
                PassengerOrder?.Invoke(player,a,s)??0:0;
        internal static bool PassengerTarget(Player player,Unit unit)=>
            unit is Aircraft a&&Rider(player,a)!=0&&Transport.GroundSafe(a);

        internal static bool NativeBoardClick(DynamicMap map,Vector2 screen)
        {
            if(PassengerOrder==null||!DynamicMap.mapMaximized||NativeInfantryPage.HasActiveTool||
               NativeInfantryPage.BlocksScreenPoint(screen)||!GameManager.GetLocalPlayer<Player>(out var player)||
               player?.HQ==null||PassengerOrder(player,null,null)==0)return false;
            // On a crowded apron a closer APC icon keeps its normal click.
            uint carrier=IndirectMapInput.IconAt(map,screen,u=>PassengerTarget(player,u)||
                u is GroundVehicle v&&!v.disabled&&v.HQ.Value==player.HQ&&GroundTransport.Capacity(v.definition)>0);
            if(carrier==0||!new PersistentID{Id=carrier}.TryGetUnit(out var hit)||!(hit is Aircraft))return false;
            var squads=NativeInfantryPage.Selection(map);
            if(squads.Length==0)return false;
            NativeInfantryPage.SubmitGroundTransport(MapOrderReceipt.EmbarkAircraft,
                squads.Select(s=>s.Vehicle.persistentID.Id).ToArray(),carrier);
            return true;
        }

        private const float WalkInDistance=60f;
        private static bool Near(Squad s,Aircraft a)=>Vector3.SqrMagnitude(s.transform.position-a.transform.position)<=WalkInDistance*WalkInDistance;
        private static int PendingSeats(Aircraft a,Squad excluded)=>Squad.Live.Where(s=>s!=null&&s!=excluded&&s.Mode==SquadMode.Ground&&s.F7PickupAircraft==a&&s.F7PickupRevision==s.GroundOrderRevision&&s.Vehicle&&!s.Vehicle.disabled).Sum(s=>s.AliveCount*Motorbikes.Stride(s.Spec));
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
        private static void Clear(Squad s,bool hold=false)
        {
            s.F7PickupAircraft=null;s.F7Passenger=null;
            if(hold)NavigationPolicy.Hold(s);
        }
        internal static void Tick(Squad s)
        {
            var a=s.F7PickupAircraft;
            if(ReferenceEquals(a,null)&&s.F7Passenger==null)return;
            if(s.F7PickupRevision!=s.GroundOrderRevision||s.Mode!=SquadMode.Ground||s.Vehicle.disabled)
            {Clear(s);return;}
            if(!a){Clear(s,s.F7Passenger!=null);return;}
            if(a.disabled||a.HQ.Value!=s.Vehicle.HQ.Value||!Transport.GroundSafe(a)||FieldCabin.BlocksTroopRamp(a))
            {Clear(s,true);return;}
            if(Time.time<s.F7PickupRetry)return;
            s.F7PickupRetry=Time.time+1f;
            var request=s.F7Passenger;
            if(request!=null&&(Time.time>=request.Until||!SquadOwnership.CanCommand(s,request.Caller)||
               Rider(request.Caller,a,s)!=request.Lease))
            {Clear(s,true);return;}
            if(Near(s,a))
            {
                if(!HasSeats(s,a)){Clear(s,true);return;}
                if(Embark.Begin(s,a))
                {
                    Clear(s);
                    if(request!=null)PassengerBoarded?.Invoke(request.Caller,a,s);
                    return;
                }
            }
            if(Vector3.SqrMagnitude(a.transform.position-s.F7PickupAnchor.ToLocalPosition())>100f)
            {
                if(!Approach(s,a))Clear(s,true);
            }
        }
        internal static string Apply(Player player,uint carrierId,HashSet<uint> ids,out int accepted)
        {
            accepted=0;
            var aircraft=player?.Aircraft;
            uint lease=0;
            if(!SquadNet.Controls(player,aircraft)||aircraft.persistentID.Id!=carrierId)
            {
                if(PassengerOrder==null||carrierId==0||!new PersistentID{Id=carrierId}.TryGetUnit(out var unit)||
                   !(unit is Aircraft parked)||!parked||!parked.IsServer||(lease=Rider(player,parked))==0)
                    return "Select your own aircraft to board.";
                aircraft=parked;
            }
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
                if(lease!=0&&Rider(player,aircraft,s)!=lease)
                {reason="Squad unavailable or pickup helicopter no longer parked.";continue;}
                if(!HasSeats(s,aircraft)||lease!=0&&Transport.ReturnSeat(aircraft,s)<0)
                {reason="Not enough free seats for the selected squad.";continue;}
                if(Near(s,aircraft))
                {
                    if(!Embark.Begin(s,aircraft)){reason="Cannot board: wait for a clear entrance or reposition your aircraft.";continue;}
                    // This command can follow a replacement move in the same
                    // frame, before Tick has retired an older approach.
                    Clear(s);
                    if(lease!=0)PassengerBoarded?.Invoke(player,aircraft,s);
                }
                else if(!Approach(s,aircraft)){reason="Cannot find a ground approach to the aircraft.";continue;}
                else s.F7Passenger=lease==0?null:new PassengerApproach{Caller=player,Lease=lease,
                    Until=Time.time+60f+Vector3.Distance(s.transform.position,aircraft.transform.position)/1.5f};
                accepted++;
            }
            if(accepted==0)return reason;
            string message=accepted==1?"Selected squad ordered to board.":accepted+" selected squads ordered to board.";
            if(accepted<ids.Count)message+=" Other selections not accepted: "+reason;
            return message+(lease==0?" Stay on the ground.":" Wait for boarding before assigning a destination.");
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
                (player.Aircraft==unit||AircraftBoardingOrder.PassengerTarget(player,unit))&&SelectedBoardingSquads(player.HQ).Length>0;
        }

        private bool TryAircraftBoardingOrder(Player player,uint near)
        {
            if(!player||near==0||(!player.Aircraft||near!=player.Aircraft.persistentID.Id)&&
               (!new PersistentID{Id=near}.TryGetUnit(out var unit)||!AircraftBoardingOrder.PassengerTarget(player,unit)))return false;
            var teams=SelectedBoardingSquads(player.HQ);
            if(teams.Length==0)return false;
            if(teams.Length>128){SetMapFeedback("Select at most 128 deployed squads.",true);return true;}
            MapOrderReceipt.Send(MapOrderReceipt.BoardAircraft(AwaitMapOrder(),near,teams.Select(s=>s.Vehicle.persistentID.Id).ToArray()));
            return true;
        }
    }
}
