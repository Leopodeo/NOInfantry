using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        // Fresh cargo is never consumed by merely opening a menu or sending a
        // request. The pilot approves a specific living squad or exact rail.
        // The applicant must still be waiting when that approval gets back.
        internal static bool PilotAvailable(Aircraft a,Player actor)
        {
            if(!a||!actor||!actor.HQ||!a.Player||a.Player==actor||a.Player.HQ!=actor.HQ||
               a.Player.Aircraft!=a||a.HQ.Value!=actor.HQ||a.HasEjected()||a.disabled)return false;
            return !a.IsServer||Reachable(a.Player)&&Operator(a)==a.Player;
        }

        // Acquiring a carried soldier must pass the same checks from the
        // map, the formation hotkeys and a direct peer message. Local test
        // peers can share a platform ID, so a player object takes priority.
        internal static bool PassengerAllowed(Player p,Squad s)
        {
            if(!p||!s)return false;
            if(s.Mode!=SquadMode.Carried&&s.Mode!=SquadMode.Boarding&&s.Mode!=SquadMode.Deploying&&
               !s.GroundPickupCarrier)return true;
            // Keep a fully wounded team's existing operator through medical
            // transit, but never let a new applicant assume a detached patient.
            if(VcsLink.Controls(p,s))return true;
            if(VcsMedicalEvac.Assigned(s))return false;
            // The core exposes the ramp before it changes the squad to
            // Carried. Releasing a soldier during that interval must not
            // allow an unrelated player to bypass the pilot's consent.
            if(grants.TryGetValue(s,out var t)&&InHandoff(s))return t.Holder==p;
            if(s.Mode!=SquadMode.Carried&&s.Mode!=SquadMode.Boarding||s.CarrierId==0)return true;
            if(!new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit)||!unit)return false;
            if(!(unit is Aircraft a)||!a.Player)return true;
            if(a.Player==p)return true;
            return VcsDeployment.PassengerOwner(s,p)||s.CommandOwner!=0&&s.CommandOwner==p.SteamID&&
                s.CommandOwner!=a.Player.SteamID;
        }
        internal static bool RequestLiveApproval(Aircraft a,Squad s,Player p)
        {
            if(!s||!a||!p||!a.Player||a.Player==p||VcsLink.Local==s)return false;
            if(s.CommandOwner!=0&&s.CommandOwner==p.SteamID&&s.CommandOwner!=a.Player.SteamID)return false;
            if(s.Server&&PassengerAllowed(p,s))return false;
            return RequestClaim(a,null,s);
        }
        internal static bool PilotOwns(Aircraft a,Squad s,Player p)
        {
            if(!PilotAvailable(a,p)||!s||!s.Vehicle||s.Vehicle.disabled||s.Mode!=SquadMode.Carried||
               s.CarrierId!=a.persistentID.Id||VcsLink.Assignment(s)!=0||!SquadOwnership.CanCommand(s,a.Player)||
               VcsRules.Leader(s)<0)return false;
            return !s.Server||!VcsMedicalEvac.Assigned(s)&&!InHandoff(s)&&!VcsLink.PassengerReserved(s);
        }

        sealed class Transfer
        {
            internal Player Holder;
            internal Unit Vehicle;
            internal ulong Owner;
            internal bool Temporary,Returned;
        }
        static readonly Dictionary<Squad,Transfer> grants=new();
        static readonly List<Squad> returned=new();
        static bool InHandoff(Squad s)=>grants.TryGetValue(s,out var t)&&!t.Returned&&Reachable(t.Holder)&&
            s.Vehicle&&t.Holder.HQ==s.Vehicle.HQ.Value&&(!t.Temporary||t.Vehicle&&
                ((s.Mode==SquadMode.Carried||s.Mode==SquadMode.Boarding)&&s.CarrierId==t.Vehicle.persistentID.Id||
                 s.GroundPickupCarrier==t.Vehicle));
        // Watch a private lease through a complete native ride, including
        // immediate E boarding on an AI carrier. A pickup of a public team
        // only grants temporary cabin access on a consenting player vehicle.
        internal static void WatchBoarding(Squad s,Unit vehicle,Player rider=null)
        {
            if(!s||!s.Server||!vehicle||!vehicle.IsServer||VcsMedicalEvac.Assigned(s))return;
            if(!rider)rider=VcsLink.Controller(s);
            if(!rider||!Reachable(rider)||!SquadOwnership.CanCommand(s,rider))return;
            Player crew=vehicle is Aircraft a?a.Player:vehicle is GroundVehicle v?VcsVehicle.TransportCrew(v):null;
            if(grants.TryGetValue(s,out var grant)&&!grant.Temporary&&grant.Holder==rider)
            {grant.Vehicle=vehicle;grant.Returned=crew==rider;return;}
            bool owned=VcsDeployment.PassengerOwner(s,rider)||s.CommandOwner!=0&&s.CommandOwner==rider.SteamID;
            if(!owned&&(!crew||crew==rider||!bookings.TryGetValue(s,out var j)||
               j.Kind!=Task.Pickup||j.Vehicle!=vehicle||j.Customer!=rider||j.Crew!=crew))return;
            grants[s]=new Transfer{Holder=rider,Vehicle=vehicle,Owner=s.CommandOwner,
                Temporary=!owned,Returned=crew==rider};
        }
        // Only a matching host reservation can reach this exception. A pilot
        // may deploy a team in the interval before the guest sees its replica.
        // Another flight, a new pilot or a new team assignment invalidates it.
        internal static bool Invited(Squad s,Player p,Aircraft a,Player pilot)
        {
            if(!s||!s.Server||!s.Vehicle||s.Vehicle.disabled||s.AliveCount<1||
               !a||!pilot||!p||!Reachable(p)||a.Player!=pilot||!PilotAvailable(a,p)||
               s.Vehicle.NetworkHQ!=p.HQ||a.NetworkHQ!=p.HQ||
               VcsLink.Assignment(s)!=0||!SquadOwnership.CanCommand(s,pilot)||
               VcsMedicalEvac.Assigned(s)||InHandoff(s))return false;
            if(s.Mode==SquadMode.Carried)return s.CarrierId==a.persistentID.Id;
            return (s.CarrierId==0||s.CarrierId==a.persistentID.Id)&&
                (s.Mode==SquadMode.Deploying||s.Mode==SquadMode.Paradropping||s.Mode==SquadMode.Ground);
        }
        internal static void CommitPassenger(Squad s,Player p,Aircraft a)
        {
            RememberHandoff(s,p,a);
            Message(a.Player,"Passenger joined   /   Pilot keeps cargo release");
        }
        internal static string HandoffBlock(Squad s)
        {
            if(VcsLink.Assignment(s)!=0)return "A player is already leading this squad";
            if(VcsLink.PassengerReserved(s)||PendingHandoff(s,null)||Assigned(s)||
               VcsMedicalEvac.Waiting(s)||VcsMedicalEvac.Assigned(s))return "Complete the current transport first";
            return null;
        }
        internal static void GroundHandoff(Squad s,Player receiver)
        {
            // A previous passenger grant must no longer restore the pilot when
            // the former rider disconnects. The new operator is still on foot.
            grants.Remove(s);
            VcsDeployment.AssignPassenger(s,receiver);
            VcsDeployment.DetachTransferredWing(s);
        }
        static void RememberHandoff(Squad s,Player holder,Aircraft a)
        {
            grants[s]=new Transfer{Holder=holder,Vehicle=a,Owner=holder.SteamID};
            VcsDeployment.AssignPassenger(s,holder);
        }
        static void SweepHandoffs()
        {
            if(grants.Count==0)return;
            returned.Clear();
            foreach(var pair in grants)
            {
                var s=pair.Key;var t=pair.Value;
                if(t.Temporary)
                {
                    if(!s||!s.Vehicle||s.Vehicle.disabled||!InHandoff(s))returned.Add(s);
                    continue;
                }
                if(!s||!s.Vehicle||s.Vehicle.disabled||s.CommandOwner!=t.Owner||
                    t.Holder&&s.CommandPlayerId!=0&&s.CommandPlayerId!=t.Holder.NetId)
                {VcsDeployment.ReleasePassenger(s,t.Holder);returned.Add(s);continue;}
                if(Reachable(t.Holder)&&t.Holder.HQ==s.Vehicle.HQ.Value)continue;
                // Return a disconnected passenger's cabin to its current pilot.
                // If already deployed, let the faction pick up the surviving AI.
                // The pilot may have changed since boarding. Resolve the
                // current authenticated crew of this exact carrier.
                var captain=t.Vehicle is Aircraft a&&a&&!a.disabled&&s.CarrierId==a.persistentID.Id&&
                    s.Mode==SquadMode.Carried&&a.NetworkHQ==s.Vehicle.NetworkHQ&&Reachable(a.Player)&&
                    a.Player.HQ==s.Vehicle.NetworkHQ&&SquadNet.Controls(a.Player,a)?a.Player:null;
                VcsDeployment.AssignPassenger(s,captain);
                if(captain)
                {
                    // The pilot can offer the same team again. Keep watching
                    // in case this second owner also disconnects.
                    t.Holder=captain;t.Vehicle=null;t.Owner=captain.SteamID;t.Returned=true;
                }
                else returned.Add(s);
            }
            foreach(var s in returned)grants.Remove(s);
            returned.Clear();
        }
        static void ClearHandoffs(){grants.Clear();returned.Clear();}

        static bool ClaimValid(Job j)
        {
            if(!(j.Vehicle is Aircraft a)||!PilotAvailable(a,j.Customer)||!VcsLink.CanEnter(j.Customer)||
               !Visible(j.Customer,a)||!VcsAirPolicy.CanChangeCabin(a))return false;
            if(!ReferenceEquals(j.Mount,null))
                return j.Mount&&j.Mount.attachedUnit==a&&j.Mount.ammo==1&&!F.Get<bool>(j.Mount,"fired")&&
                    j.Mount.gameObject.activeInHierarchy&&
                    F.Get<WeaponStation>(j.Mount,"weaponStation")?.Weapons?.Contains(j.Mount)==true;
            return PilotOwns(a,j.Team,j.Customer)&&j.Team.Vehicle.NetId==j.TeamNet&&Visible(j.Customer,j.Team.Vehicle);
        }
        internal static bool RequestClaim(Aircraft a,MountedUnit c,Squad live)
        {
            if(!a||!GameManager.GetLocalPlayer<Player>(out var p)||!PilotAvailable(a,p))return false;
            if(VcsManifest.Pending||pending!=0)return true;
            if(!VcsLink.CanEnter(p)){Vcs.Notify("Park your aircraft before joining");return true;}
            var station=c?F.Get<WeaponStation>(c,"weaponStation"):null;
            int slot=c?station?.Weapons?.IndexOf(c)??-1:0;
            if(c&&(slot<0||slot>=ushort.MaxValue||!VcsCabin.Eligible(a,c))||
               !c&&!PilotOwns(a,live,p)&&(!live||!live.Vehicle||!SquadOwnership.CanCommand(live,p)||
               live.Mode!=SquadMode.Carried||live.CarrierId!=a.persistentID.Id||VcsLink.Assignment(live)!=0))
            {Vcs.Notify("This squad is no longer available");return true;}
            uint id=MapOrderReceipt.NextId();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(id);w.Write(Action);w.Write((byte)Op.Claim);
            w.Write(a.persistentID.Id);w.Write(a.NetId);
            w.Write((byte)(c?1:0));
            if(c)
            {
                w.Write(station.Number);w.Write((ushort)slot);
                w.Write(c.definition.jsonKey);
            }
            else{w.Write(live.Vehicle.persistentID.Id);w.Write(live.Vehicle.NetId);}
            VcsManifest.BeginPeer(a,id);
            StartRequest(id,Op.Claim,stream.ToArray());
            return true;
        }

        static Result OfferClaim(Player p,byte[] b,Result r)
        {
            if(b.Length<20||b.Length>150||!Resolve(Id(b,6),Id(b,10),out var u)||!(u is Aircraft a)||
               !Visible(p,a)||!PilotAvailable(a,p)||!VcsLink.CanEnter(p)||!VcsAirPolicy.CanChangeCabin(a))
                return Reject(r,"Pilot or aircraft unavailable");
            if(CrewExclusive(a)||VcsMedicalEvac.Assigned(a))
                return Reject(r,"Aircraft reserved for another operation");
            if(Occupied(p))return Reject(r,"Finish your previous request first");
            var j=new Job{Vehicle=a,Crew=a.Player,Customer=p,Original=r.Id,Kind=Task.Handoff,
                State=Phase.Offered,Status="SQUAD CONTROL REQUEST",Point=a.GlobalPosition(),Deadline=Time.time+25f};
            if(b[14]==0)
            {
                if(b.Length!=23||!Resolve(Id(b,15),Id(b,19),out var unit)||!Visible(p,unit)||
                    !unit.TryGetComponent<Squad>(out var s)||!s||s.Mode!=SquadMode.Carried||
                    s.CarrierId!=a.persistentID.Id||Assigned(s)||VcsLink.PassengerReserved(s)||
                    VcsLink.Assignment(s)!=0||VcsRules.Leader(s)<0)
                    return Reject(r,"Select a free squad aboard the aircraft");
                if(SquadOwnership.CanCommand(s,p)&&PassengerAllowed(p,s))
                {
                    Join(p,Local(p)?null:p.Owner,s,r.Id);
                    return OK(r,"Joining your squad");
                }
                if(!PilotOwns(a,s,p))
                    return Reject(r,"Only a free squad belonging to the pilot can be requested");
                j.Team=s;j.Count=s.AliveCount;j.Name=s.Spec.Name;
            }
            else
            {
                if(b[14]!=1||a.weaponStations==null)return r;
                int index=BitConverter.ToUInt16(b,16);
                foreach(var station in a.weaponStations)
                {
                    if(station==null||station.Number!=b[15]||station.Weapons==null||index>=station.Weapons.Count)continue;
                    if(!(station.Weapons[index] is MountedUnit c)||!c||!c.definition||
                        !VcsCabin.Inspect(p,a,c,out _,out _))return Reject(r,"This cargo is no longer available");
                    using var stream=new MemoryStream();
                    using var writer=new BinaryWriter(stream);
                    writer.Write(c.definition.jsonKey);
                    if(stream.Length!=b.Length-18)return r;
                    var expected=stream.GetBuffer();
                    for(int i=18;i<b.Length;i++)if(b[i]!=expected[i-18])return r;
                    var team=c.definition.unitPrefab.GetComponent<Squad>();
                    foreach(var offer in crewRequests.Values)
                        if(offer.Mount==c)return Reject(r,"Another player has requested that squad");
                    j.Mount=c;j.Count=team.Members.Length;j.Name=team.Spec.Name;
                    break;
                }
                if(!j.Mount)return Reject(r,"The squad is no longer mounted");
            }
            Register(j);
            return OK(r,"Waiting for "+Callsign(a.Player)+" to approve");
        }

        // A guest's activation receipt goes only to that guest. The remote
        // pilot still needs the team LZ that Activate moved off the spent rail.
        // The stock single-team mirror stores the ID even before replication.
        static void MirrorPilotZone(Job j,Aircraft a,Squad team)
        {
            var pilot=j.Crew;
            if(!Reachable(pilot)||Local(pilot)||!a||a.NetId!=j.Net||Operator(a)!=pilot||
               !Visible(pilot,a)||!team||!team.Vehicle||team.Vehicle.NetworkHQ!=pilot.HQ||
               team.Mode!=SquadMode.Carried||team.CarrierId!=a.persistentID.Id||
               !TeamLandingZones.TryGet(team,out var point))return;
            var peer=pilot.Owner;
            SquadNet.SendAuthenticated(peer,19,TeamLandingZones.Encode(false,team.Vehicle.persistentID.Id,0,0,point));
            // The stock LZ mirror selects HALO if the team has already spawned.
            // Preserve a later jump-mode choice, including the aircraft's own LZ.
            var plan=ParachutePlan.For(a);
            if(plan.Mode!=1)SquadNet.SendAuthenticated(peer,17,ParachutePlan.Bytes(a,plan.Mode,plan.HasLZ,plan.LZ));
        }

        static Result AcceptClaim(Player p,INetworkPlayer peer,Job j,Result r)
        {
            if(j.Customer!=p||j.Kind!=Task.Handoff||j.State!=Phase.Accepted)return r;
            if(!Valid(j)||Time.time>=j.Deadline)
            {End(j,"Squad no longer available");return Reject(r,"Squad no longer available");}
            var a=(Aircraft)j.Vehicle;
            var team=j.Team;
            if(j.Mount)
            {
                // The rail is spent once, as the pilot. Preserve the same
                // recovered team even if the guest cancels or fails to load.
                team=VcsCabin.Activate(j.Crew,a,j.Mount,out string reason);
                if(!team){End(j,reason);return Reject(r,reason);}
                VcsDeployment.AssignPassenger(team,j.Crew);
                WatchBoarding(team,a,j.Crew);
                MirrorPilotZone(j,a,team);
            }
            // No ownership changes for existing squads until a successful
            // soldier acquisition. F9 and expiry simply remove the reservation.
            Join(p,peer,team,j.Original,a,j.Crew);
            End(j,"Pilot approved   /   Waiting for passenger");
            return OK(r,"Joining the squad");
        }
        static void Join(Player p,INetworkPlayer peer,Squad team,uint request,Aircraft carrier=null,Player pilot=null)
        {
            VcsLink.ReservePassenger(p,peer,team,request,carrier,pilot);
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Joined);w.Write(request);
            w.Write(team.Vehicle.persistentID.Id);w.Write(team.Vehicle.NetId);
            SendTo(p,stream.ToArray());
        }

        internal static bool CrewPlan(Player p,Squad s,Unit carrier,out GlobalPosition site,out string state)
        {
            state=null;site=default;
            if(!carrier||!s||!bookings.TryGetValue(s,out var j)||j.Customer!=p||j.Vehicle!=carrier||
               j.Kind==Task.Medical||j.Kind==Task.Handoff||j.Kind==Task.Pickup)return false;
            site=j.Point;state=j.Status;
            return true;
        }

        static bool Steady(Aircraft a,bool rope)
        {
            if(!a||!a.rb||Mathf.Abs(a.rb.linearVelocity.y)>.6f||
               ParaFlight.Horizontal(a.rb.linearVelocity).sqrMagnitude>1f)return false;
            return rope?!a.IsLanded()&&FastRope.Validate(a,out _):Transport.GroundSafe(a);
        }

        internal static string CrewOrder(Player p,Squad s,Unit u,byte intent,GlobalPosition mark,out bool accepted,byte insertion=VcsJourney.Ground)
        {
            accepted=false;
            var crew=Operator(u);
            if(!crew||crew==p||!Reachable(crew)||crew.HQ!=p.HQ||!Visible(crew,u)||!VcsLink.Controls(p,s)||
               s.Mode!=SquadMode.Carried||s.CarrierId!=u.persistentID.Id)
                return "Crew unavailable";
            bookings.TryGetValue(s,out var current);
            if(current!=null&&(!current.FlightDesk||current.Vehicle!=u||current.Customer!=p||
               current.Crew!=crew||current.Kind==Task.Handoff))return "This squad is already assigned";
            if(intent==VcsJourney.Cancel)
            {
                if(current==null)return "No stop requested";
                End(current,"Passenger request cancelled");accepted=true;
                return "Passenger request cancelled";
            }
            if(intent==VcsJourney.Confirm)
            {
                if(current==null||current.State!=Phase.Ready||!(u is Aircraft aircraft)||!Valid(current)||
                   Time.time>=current.Deadline)return "Wait for clearance from the crew";
                if(current.Jump)return ConfirmJump(current,aircraft,out accepted);
                bool useRope=current.Kind==Task.Rope&&!current.UseRamp;
                if(!Steady(aircraft,useRope))return "Wait for a safe landing or stable hover";
                string result=VcsAirMission.ReleaseTeam(s,aircraft,useRope,out accepted);
                if(accepted)End(current,"Squad deploying   /   Keep steady");
                return result;
            }
            bool zone=intent==VcsJourney.Destination;
            bool rope=intent==VcsJourney.Rope||insertion==VcsJourney.Fast;
            if(!zone&&!(u is Aircraft))return "Wait for a safe stop before dismounting";
            bool direct=!zone&&Steady((Aircraft)u,rope);
            Task kind=rope?Task.Rope:!zone?Task.Landing:insertion==VcsJourney.Halo?Task.Halo:
                insertion==VcsJourney.Guided?Task.Haho:insertion==VcsJourney.Straight?Task.Straight:Task.Destination;
            bool jump=kind==Task.Halo||kind==Task.Haho||kind==Task.Straight;
            if(CrewExclusive(u))return "Aircraft reserved for another operation";
            if(current==null&&(Occupied(p)||Assigned(s)))return "Finish your previous request first";
            if(rope)
            {
                if(!(u is Aircraft heli)||!TransportPolicy.FastRopeEnabled||AIAircraftPolicy.FixedWing(heli)||
                   KarTransport.Is(heli.definition)||PrimroseCompatibility.Is(heli.definition)||
                   DoorRouting.RearRampOnly(heli.definition)||Motorbikes.Is(s.Spec)||!zone&&heli.IsLanded()||
                   DoorRouting.Mask(heli,DoorOperation.Rope)==0)return "Fast rope unavailable";
            }
            if(jump)
            {
                if(!(u is Aircraft flight))return "Aircraft only";
                var issue=JumpEligibility(flight,s,kind);
                if(issue!=null)return issue;
                if(!ParachutePlan.LandingZone(mark,out var lz))return "Choose clear land for the jump";
                mark=lz;
            }
            else if(zone)
            {
                if(!SquadCommandUI.TryMapGround(mark,out var surface)||
                   !WalkSurface.GroundNear(surface.ToLocalPosition(),s.Vehicle,u,.04f,1f,1f,out var floor))
                    return "Select dry open ground on the map";
                mark=floor.ToGlobalPosition();
            }
            else
            {
                var a=(Aircraft)u;
                // This point is advisory. A human crew can find a clear spot even
                // where automatic landing can't build an AI approach.
                if(direct||!VcsAirMission.NearbySite(a,rope,out mark))mark=a.GlobalPosition();
            }
            if(zone&&!(ParaFlight.Horizontal(mark-u.GlobalPosition()).sqrMagnitude<=60000f*60000f))
                return "Choose a destination within 60 km";
            if(current!=null)
            {
                if(!direct&&!zone)return "Request already sent   /   U to cancel";
                if(zone&&current.Kind==kind&&(current.Point-mark).sqrMagnitude<4f)return "Already requested";
                End(current,zone?"Updating passenger destination":"Passengers preparing to exit");
            }
            string operation=jump?JumpName(kind)+" REQUEST":rope?"FAST ROPE REQUEST":zone?"DROP-OFF REQUEST":"LANDING REQUEST";
            var j=new Job{Vehicle=u,Customer=p,Crew=crew,Team=s,Kind=kind,
                State=direct?Phase.Opening:Phase.Offered,Status=direct?"OPENING DOORS":operation,
                Count=s.AliveCount,Point=mark,Deadline=Time.time+(direct?90f:30f),
                Departed=u is Aircraft aircraftNow&&!aircraftNow.IsLanded()};
            Register(j);accepted=true;
            return direct?"Preparing to exit":operation+"   /   "+j.Captain;
        }

        static void AdvanceRoute(Job j)
        {
            if(Time.time>=j.Deadline){End(j,"Passenger request expired");return;}
            var a=j.Vehicle as Aircraft;
            if(!a)
            {
                if(j.Vehicle is GroundVehicle v&&VcsFerry.Range(v,j.Point)<30f&&v.rb&&v.rb.linearVelocity.sqrMagnitude<1f)
                    End(j,"Drop-off reached   /   E to dismount");
                return;
            }
            if(j.Jump){AdvanceJump(j,a);return;}
            if(!a.IsLanded())j.Departed=true;
            // Do not mistake the departure stand for the requested landing.
            // Once airborne, any safe touchdown is valid for a player pilot.
            bool waitingForTakeoff=j.UserPilot&&!j.Departed&&j.Kind==Task.Destination&&
                a.IsLanded()&&VcsFerry.Range(a,j.Point)>55f;
            j.UseRamp=j.Kind==Task.Rope&&j.UserPilot&&j.Departed&&a.IsLanded();
            bool rope=j.Kind==Task.Rope&&!j.UseRamp;
            if(!Steady(a,rope)||waitingForTakeoff)
            {
                Status(j,Phase.Inbound,rope?"MOVING TO HOVER":j.Kind==Task.Destination?"CREW EN ROUTE":"LANDING HERE");
                return;
            }
            // Give the pilot independent cargo release. A passenger may also
            // prepare doors once the pilot is safely stopped, never in flight
            // based on an unverified client pose.
            if(Time.time<j.CheckAt)return;
            j.CheckAt=Time.time+.25f;
            string issue=VcsAirMission.ExitCheck(j.Team,a,rope,out bool opening);
            if(!opening&&issue!=null&&j.State!=Phase.Blocked)
            {Message(j.Customer,issue);Message(j.Crew,issue);}
            Status(j,opening?Phase.Opening:issue==null?Phase.Ready:Phase.Blocked,
                opening?"OPENING DOORS":issue==null?rope?"READY TO ROPE":"READY TO EXIT":"EXIT BLOCKED");
        }

        // Both cargo-weapon release and the native manifest menu eventually
        // commit through one of these two methods. A rejected release leaves
        // the squad seated and sends no misleading passenger notification.
        [HarmonyPatch]
        static class NativeCargo
        {
            [HarmonyPostfix,HarmonyPatch(typeof(Squad),nameof(Squad.Deploy))]
            static void Deploy(Squad __instance,Aircraft __0)=>Deployed(__instance,__0);
            [HarmonyPostfix,HarmonyPatch(typeof(Squad),nameof(Squad.BeginFastRope))]
            static void Rope(Squad __instance,Aircraft __0)=>Deployed(__instance,__0);

            static void Deployed(Squad s,Aircraft a)
            {
                if(!a||!a.IsServer||!a.Player||!s||s.Mode==SquadMode.Carried)return;
                var p=VcsLink.Controller(s);
                if(!p||p==a.Player)return;
                if(bookings.TryGetValue(s,out var j)&&j.Vehicle==a&&j.Customer==p&&j.Crew==a.Player&&
                    j.FlightDesk&&j.Kind!=Task.Handoff)
                {
                    if(j.Jump&&j.State!=Phase.Offered&&s.Mode==SquadMode.Paradropping&&
                       s.Flight!=null&&!s.Flight.RopeMode)
                    {
                        // Only the consenting squad inherits this destination.
                        // Leave the pilot's global jump mode and other rails alone.
                        // A pilot can initiate a native drop independently.
                        // Never convert that drop into a jump below its minimum.
                        if(Transport.JumpHeightSafe(a,JumpMode(j),out _))
                        {
                            s.Flight.JumpMode=JumpMode(j);
                            s.Flight.HasLZ=true;s.Flight.LZ=j.Point;
                            SquadNet.Dirty=true;
                        }
                    }
                    End(j,"Squad deploying   /   Keep steady");
                }
                else Message(p,"Pilot deployed your squad");
            }
        }
    }

    internal static partial class VcsDeployment
    {
        // Mirror the same zero/shared-SteamID guard used by deployment. Only
        // approved co-op handoffs reach this path. Core ownership still applies.
        internal static bool PassengerOwner(Squad s,Player p)=>deployed.TryGetValue(s,out var owner)&&owner==p;
        internal static void ReleasePassenger(Squad s,Player p)
        {if(!ReferenceEquals(s,null)&&PassengerOwner(s,p))deployed.Remove(s);}
        internal static void AssignPassenger(Squad s,Player p)
        {
            if(!s||!s.Server)return;
            if(p)deployed[s]=p;else deployed.Remove(s);
            SquadOwnership.SetOwner(s,p);
            SquadNet.Dirty=true;
        }
    }
}
