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
    // AI sorties, single-squad ground pickups and medical jobs own a vehicle.
    // A human flight can serve independent teams. Each ticket reserves only
    // its own squad, cargo rail or accepted seats, never the pilot's controls.
    internal static partial class VcsTransport
    {
        internal const byte Action=130,Report=131;
        enum Op:byte { Query, Request, Purchase, Cancel, Accept, Decline, Claim, Join, Refund, BoardHere, SupplyList, SupplyLoad, SupplyBuy, SendHome }
        enum Wire:byte { Options, Mission, Closed, Joined, Notice, Supplies, Ping, Driver, PurchaseStatus }
        enum Task:byte { Pickup, Medical, Handoff, Landing, Rope, Destination, Halo, Haho, Straight }
        enum Phase:byte { Offered, Accepted, Starting, Inbound, Waiting, Boarding, Returning, Opening, Ready, Blocked, Reserved }

        sealed class Job
        {
            internal uint Id,Original,Revision,Net,TeamNet;
            internal Task Kind;
            internal Phase State;
            internal Player Customer,Crew;
            internal FactionHQ Side;
            internal Unit Vehicle;
            internal Squad Team;
            internal MountedUnit Mount;
            internal GlobalPosition Point,LastPosition;
            internal int Count;
            internal string Name,Status,Sender,Captain;
            internal float Deadline,ReportAt,CheckAt,BoardAt,StillSince,LastMotion;
            internal bool UserPilot,GroundRoute,Departed,UseRamp;
            internal bool FlightDesk=>UserPilot&&Kind!=Task.Medical&&(Kind!=Task.Pickup||Vehicle is Aircraft);
            internal bool Jump=>Kind==Task.Halo||Kind==Task.Haho||Kind==Task.Straight;
            internal float TurnAt,FitAt;
            internal int Turns;
            internal InfantrySortiePlan Plan;
            internal Purchase Sale;
            internal Action ResumeFollow;
            // A parked, shared AI needs only the existing door phase. The
            // authenticated journey report addresses that phase to one team.
            internal bool DoorOnly=>Kind==Task.Landing&&!UserPilot;
            internal bool Running=>State==Phase.Reserved?
                Customer&&preparing.TryGetValue(Customer,out var hold)&&hold==this:
                FlightDesk?crewRequests.TryGetValue(Id,out var ticket)&&ticket==this:
                Vehicle&&jobs.TryGetValue(Vehicle,out var job)&&job==this;
        }

        static readonly Dictionary<Unit,Job> jobs=new();
        static readonly Dictionary<uint,Job> crewRequests=new();
        static bool CrewExclusive(Unit u)=>Returning(u)||jobs.ContainsKey(u)||u is Aircraft flight&&
            (StartingLift(flight)||supplyJobs.ContainsKey(flight)||VcsMedicalEvac.Assigned(flight));
        static bool CrewBusy(Unit u)
        {
            foreach(var j in crewRequests.Values)if(j.Vehicle==u)return true;
            return false;
        }
        // Keep real unit identities out of purchase confirmations until the
        // four-second reservation is over. No hull can be taken or duplicated
        // during the undo window. The same ticket then follows the actual unit.
        static readonly Dictionary<Player,Job> preparing=new();
        static readonly Dictionary<Squad,Job> bookings=new();
        static readonly List<Job> work=new();
        static readonly Dictionary<Player,Quote> quotes=new();
        static readonly List<Player> expired=new();
        static uint serial;
        static float nextServer,nextSweep;
        static uint Serial(){if(++serial==0)++serial;return serial;}
        static bool Server=>MissionManager.IsRunning&&NetworkManagerNuclearOption.IsLoaded&&NetworkManagerNuclearOption.i.Server.Active;
        internal static bool Assigned(Unit u)=>u&&(Returning(u)||jobs.ContainsKey(u)||CrewBusy(u)||u is Aircraft a&&(StartingLift(a)||supplyJobs.ContainsKey(a)));
        internal static bool Assigned(Squad s)=>s&&(bookings.ContainsKey(s)||WaitingForRamp(s));

        static bool Local(Player p)=>p&&GameManager.GetLocalPlayer<Player>(out var me)&&p==me;
        static bool Reachable(Player p)=>p&&p.HQ&&(Local(p)||p.Owner!=null&&SquadNet.peers.Contains(p.Owner)&&SquadNet.ResolvePlayer(p.Owner)==p);
        static bool Visible(Player p,Unit u)=>u&&(Local(p)||p&&SquadNet.VisibleTo(p.Owner,u));

        static Player Operator(Unit u)
        {
            if(u is Aircraft a)
            {
                var pilot=a.Player;
                if(!pilot||!SquadNet.Controls(pilot,a))return null;
                // Parked aircraft still point to their player during a VCS
                // infantry or armour session. Those players are not flying.
                var peer=Local(pilot)?null:pilot.Owner;
                return VcsLink.Controlled(peer)||VcsVehicle.Operating(peer)?null:pilot;
            }
            if(u is GroundVehicle v)return VcsVehicle.TransportCrew(v);
            return null;
        }
        static bool Occupied(Player p)
        {
            if(!p)return false;
            if(preparing.ContainsKey(p))return true;
            foreach(var j in jobs.Values)if(j.Crew==p||j.Customer==p)return true;
            foreach(var j in crewRequests.Values)if(j.Customer==p)return true;
            return false;
        }
        static Job Find(Player p,uint id)
        {
            if(p&&id!=0&&preparing.TryGetValue(p,out var draft)&&draft.Id==id)return draft;
            if(p&&id!=0&&crewRequests.TryGetValue(id,out var ticket)&&(ticket.Crew==p||ticket.Customer==p))return ticket;
            if(p&&id!=0)foreach(var j in jobs.Values)
                if(j.Id==id&&(j.Crew==p||j.Customer==p))return j;
            return null;
        }

        static void SendTo(Player p,byte[] bytes)
        {
            if(!p)return;
            if(Local(p))Receive(bytes);
            else if(p.Owner!=null&&SquadNet.ResolvePlayer(p.Owner)==p)
                SquadNet.SendAuthenticated(p.Owner,Report,bytes);
        }
        static void Message(Player p,string text)
        {
            if(!p||string.IsNullOrEmpty(text))return;
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Notice);w.Write(text);
            SendTo(p,stream.ToArray());
        }
        static void Publish(Job j,bool force=false)
        {
            if(j.DoorOnly||!j.Running||!force&&Time.unscaledTime<j.ReportAt)return;
            j.ReportAt=Time.unscaledTime+1f;
            using var stream=new MemoryStream(140);
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Mission);w.Write(j.Id);w.Write(j.Original);
            w.Write((byte)j.Kind);w.Write((byte)j.State);
            w.Write(j.Vehicle?j.Vehicle.persistentID.Id:0u);w.Write(j.Net);
            w.Write(j.Team&&j.Team.Vehicle?j.Team.Vehicle.persistentID.Id:0u);
            w.Write(j.Point.x);w.Write(j.Point.y);w.Write(j.Point.z);
            w.Write((ushort)Mathf.Clamp(j.Count,0,65535));
            w.Write(Mathf.Max(0,j.Deadline-(j.State==Phase.Reserved?Time.unscaledTime:Time.time)));
            w.Write(j.Name??"TRANSPORT");w.Write(j.Status??"");
            long common=stream.Position;
            if(j.Customer)
            {
                w.Write(j.Captain??"");w.Write(false);
                if(j.State==Phase.Reserved){w.Write(j.Sale.Price);w.Write(j.Sale.Package);}
                SendTo(j.Customer,stream.ToArray());
            }
            if(j.Crew)
            {
                stream.SetLength(common);stream.Position=common;
                w.Write(j.Sender??"");w.Write(true);
                SendTo(j.Crew,stream.ToArray());
            }
        }
        static void Status(Job j,Phase phase,string status)
        {
            bool changed=j.State!=phase||j.Status!=status;
            j.State=phase;j.Status=status;
            if(changed)Publish(j,true);
        }
        static string Callsign(Player p)
        {
            string who=(p.GetDisplayName(PlayerNameContext.Other)??"").Replace('\r',' ').Replace('\n',' ').Trim();
            if(string.IsNullOrWhiteSpace(who))return "Player";
            return who.Length<=32?who:who.Substring(0,char.IsHighSurrogate(who[31])?31:32);
        }

        static void Register(Job j)
        {
            j.Id=Serial();
            j.TeamNet=j.Team&&j.Team.Vehicle?j.Team.Vehicle.NetId:0;
            if(j.State==Phase.Reserved)preparing.Add(j.Customer,j);
            else
            {
                j.Net=j.Vehicle.NetId;
                j.Side=j.Vehicle.NetworkHQ;
                j.UserPilot=j.Crew;
                j.Name??=j.Vehicle.definition.unitName;
                if(j.FlightDesk)crewRequests.Add(j.Id,j);
                else jobs.Add(j.Vehicle,j);
            }
            if(j.Customer&&j.Crew)
            {
                j.Sender=Callsign(j.Customer);
                j.Captain=Callsign(j.Crew);
            }
            if(j.Team)bookings.Add(j.Team,j);
            if(j.Customer)quotes.Remove(j.Customer);
            Publish(j,true);
        }
        static void End(Job j,string reason,bool cancel=false)
        {
            // Use reference equality for Unity objects that have already been destroyed.
            if(j==null)return;
            if(j.State==Phase.Reserved)
            {
                if(ReferenceEquals(j.Customer,null)||!preparing.TryGetValue(j.Customer,out var draft)||draft!=j)return;
                preparing.Remove(j.Customer);
            }
            else if(j.FlightDesk)
            {
                if(!crewRequests.TryGetValue(j.Id,out var ticket)||ticket!=j)return;
                crewRequests.Remove(j.Id);
            }
            else
            {
                if(ReferenceEquals(j.Vehicle,null)||!jobs.TryGetValue(j.Vehicle,out var active)||active!=j)return;
                jobs.Remove(j.Vehicle);
            }
            if(!ReferenceEquals(j.Team,null)&&bookings.TryGetValue(j.Team,out var owner)&&owner==j)
                bookings.Remove(j.Team);
            if(j.DoorOnly)
            {
                if(cancel)Message(j.Customer,reason);
                return;
            }
            if(j.Kind==Task.Pickup)
            {
                if(cancel)Recall(j);
                if(j.Sale!=null)reason+=Rollback(j);
                // Failed, withdrawn or diverted pickups must not strand the
                // covering team in the temporary hold. A completed boarding
                // gets a fresh follow order from the normal dismount path.
                var resume=j.ResumeFollow;j.ResumeFollow=null;
                if(j.Team&&j.Team.Mode==SquadMode.Ground&&j.State!=Phase.Boarding)resume?.Invoke();
            }
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Closed);w.Write(j.Id);w.Write(j.Original);w.Write(reason??"");
            var close=stream.ToArray();
            SendTo(j.Customer,close);SendTo(j.Crew,close);
        }

        // Keep only the crew already aboard a cooperating vehicle. This
        // belongs to the exact native transfer, expires on unload and never
        // grants command of another player's infantry or a new vehicle.
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GroundTransport.Transfer,List<Player>>
            crewRights=new();
        internal static bool Transporting(GroundVehicle v,Squad s,Player p)
        {
            return v&&s&&p&&v.IsServer&&s.Vehicle&&s.Vehicle.NetworkHQ==p.HQ&&
                GroundTransport.active.TryGetValue(v.persistentID.Id,out var ride)&&ride.Vehicle==v&&ride.Squad==s&&
                crewRights.TryGetValue(ride,out var crew)&&crew.Contains(p);
        }

        // The medical service remains the only owner of the actual evacuation
        // and rescue payments. This ticket carries just its human pilot dialogue.
        internal static bool OfferMedical(Aircraft a,Squad s,int patients,GlobalPosition mark)
        {
            if(!Server||!a||!s||!s.Vehicle||patients<=0||Assigned(a)||Assigned(s))return false;
            var pilot=Operator(a);
            if(!Reachable(pilot)||Occupied(pilot)||!Visible(pilot,a)||pilot.HQ!=s.Vehicle.HQ.Value)return false;
            Register(new Job{Vehicle=a,Crew=pilot,Team=s,Point=mark,Count=patients,Kind=Task.Medical,
                State=Phase.Offered,Status="MEDEVAC REQUEST",Deadline=Time.time+30f,Name=s.Spec.Name});
            return true;
        }
        internal static void MedicalStatus(Aircraft a,int patients,GlobalPosition mark,bool returning,Squad manifest=null)
        {
            if(!a||!jobs.TryGetValue(a,out var j)||j.Kind!=Task.Medical)return;
            if(manifest&&manifest!=j.Team&&manifest.Vehicle&&manifest.Server&&manifest.Vehicle.HQ.Value==j.Side&&
               !bookings.ContainsKey(manifest))
            {
                if(!ReferenceEquals(j.Team,null)&&bookings.TryGetValue(j.Team,out var old)&&old==j)bookings.Remove(j.Team);
                j.Team=manifest;j.TeamNet=manifest.Vehicle.NetId;
                bookings.Add(manifest,j);
            }
            j.Count=patients;j.Point=mark;j.Deadline=0;
            Status(j,returning?Phase.Returning:manifest?Phase.Boarding:Phase.Inbound,
                returning?"DELIVER TO BASE":manifest?"BOARDING CASUALTIES":"PICK UP CASUALTIES");
            Publish(j);
        }
        internal static void EndMedical(Aircraft a,string message)
        {
            if(!ReferenceEquals(a,null)&&jobs.TryGetValue(a,out var j)&&j.Kind==Task.Medical)End(j,message);
        }

        static Result Reject(Result r,string reason){r.Text=reason;return r;}
        static Result OK(Result r,string text){r.Accepted=1;r.Text=text;return r;}
        static bool Resolve(uint id,uint net,out Unit u)
        {
            u=null;
            return id!=0&&net!=0&&new PersistentID{Id=id}.TryGetUnit(out u)&&u&&u.IsServer&&!u.disabled&&u.NetId==net;
        }
        static uint Id(byte[] bytes,int index)=>BitConverter.ToUInt32(bytes,index);
        internal static Result Apply(Player p,INetworkPlayer peer,byte[] b,Result r)
        {
            r.Requested=1;r.Text="Transport request unavailable";
            if(!Server||b==null||b.Length<6||b[4]!=Action||r.Id==0||r.Id!=Id(b,0)||!p||!p.HQ||
               (peer==null?!Local(p):SquadNet.ResolvePlayer(peer)!=p||!SquadNet.peers.Contains(peer)))return r;
            var op=(Op)b[5];
            if(op==Op.SupplyBuy&&b.Length==10)return CancelCargo(p,Id(b,6),r);
            if(op==Op.Claim)return OfferClaim(p,b,r);
            if(op==Op.SendHome)return b.Length==10?ReturnPurchase(p,Id(b,6),r):r;
            if(op==Op.Cancel||op==Op.Refund||op==Op.Accept||op==Op.Decline||op==Op.Join)
            {
                if(b.Length!=10)return r;
                var j=Find(p,Id(b,6));
                if(j==null)return Reject(r,"This request has expired");
                if(op==Op.Join)return AcceptClaim(p,peer,j,r);
                if(op==Op.Cancel||op==Op.Refund)
                {
                    // A late undo is not permission to change a dispatched
                    // vehicle's destination. Only SendHome requests a return.
                    if(op==Op.Refund&&(j.Kind!=Task.Pickup||j.Sale==null||
                        j.State!=Phase.Reserved&&j.State!=Phase.Starting))
                        return Reject(r,"Dispatched   /   Confirm return to base for a refund");
                    if(j.Customer!=p||j.State==Phase.Boarding||j.Kind==Task.Medical||Committed(j)||
                        j.Team&&(j.Team.Mode==SquadMode.Boarding||j.Team.GroundPickupCarrier))
                        return Reject(r,"Boarding under way   /   keep the exit clear");
                    End(j,"Request cancelled",true);
                    return OK(r,"Request cancelled");
                }
                if(!j.UserPilot||j.Crew!=p||!j.Vehicle||j.Vehicle.disabled||j.Vehicle.NetId!=j.Net||
                    j.Vehicle.HQ.Value!=p.HQ||Operator(j.Vehicle)!=p||!Visible(p,j.Vehicle))
                    return Reject(r,"This crew no longer operates the transport");
                bool accept=op==Op.Accept;
                if(j.State!=Phase.Offered&&(accept||j.State==Phase.Boarding||j.Kind==Task.Medical||Committed(j)||
                   j.Team&&(j.Team.Mode==SquadMode.Boarding||j.Team.GroundPickupCarrier)))
                    return Reject(r,"Crew response no longer needed");
                if(j.Kind==Task.Medical)
                {
                    VcsMedicalEvac.Answer(p,(Aircraft)j.Vehicle,accept);
                    return !accept?OK(r,"Medical request declined"):
                        j.Running&&j.State!=Phase.Offered?OK(r,"MEDEVAC assigned"):Reject(r,"Evacuation no longer available");
                }
                if(!accept)
                {
                    End(j,"Crew declined the request",true);
                    return OK(r,"Request dismissed");
                }
                if(j.Deadline<=Time.time||!Valid(j))
                {
                    End(j,"Request no longer available",true);
                    return Reject(r,"Request no longer available");
                }
                if(j.Kind==Task.Handoff)
                {
                    j.Deadline=Time.time+8f;
                    Status(j,Phase.Accepted,"SQUAD HANDOFF");
                }
                else
                {
                    if(j.Kind==Task.Pickup)
                    {
                        string conflict=PickupConflict(j);
                        if(conflict!=null){End(j,conflict);return Reject(r,conflict);}
                        j.FitAt=Time.time+1.25f;
                        HoldForTransport(j);
                    }
                    j.Deadline=Time.time+Mathf.Max(240f,VcsFerry.Range(j.Vehicle,j.Point)/(j.Vehicle is Aircraft?22f:5f)+150f);
                    if(j.Vehicle is Aircraft flight)j.Departed|=!flight.IsLanded();
                    Status(j,Phase.Inbound,j.Kind==Task.Pickup?"CREW EN ROUTE":j.Jump?JumpName(j.Kind)+" ACCEPTED":"ROUTE ACCEPTED");
                }
                return OK(r,"Request accepted");
            }
            if((op==Op.SupplyLoad?b.Length<24||b.Length>1024:b.Length!=(op==Op.Query||op==Op.SupplyList?18:op==Op.BoardHere?26:23))||!Resolve(Id(b,10),Id(b,14),out var unit)||
                !unit.TryGetComponent<Squad>(out var s)||!VcsLink.Controls(p,s)||
                VcsLink.Assignment(s)!=Id(b,6)||!Visible(p,unit))return r;
            if(op==Op.SupplyList||op==Op.SupplyLoad||op==Op.SupplyBuy)return SupplyOrder(p,s,b,op,r);
            if(!ReadyTeam(s,p,out string reason))return Reject(r,reason);
            if(op==Op.BoardHere)return BoardHere(p,s,b,r);
            if(op==Op.Query)return Catalogue(p,s,r);
            if(op!=Op.Request&&op!=Op.Purchase)return r;
            if(!quotes.TryGetValue(p,out var q)||q.Team!=s||q.Token!=Id(b,6)||q.Id!=Id(b,18)||
               q.Until<Time.unscaledTime||b[22]>=q.Options.Count)
                return Reject(r,"Offer expired   /   refresh the list");
            var item=q.Options[b[22]];
            if((op==Op.Purchase)!=item.New)return r;
            // Spend a quote only once, even if a stale confirm crosses a cancel.
            quotes.Remove(p);
            return item.New?Buy(p,s,item,r):Request(p,s,item,r);
        }

        static bool Valid(Job j)
        {
            if(!j.Side||!j.Vehicle||j.Vehicle.disabled||j.Vehicle.HQ.Value!=j.Side||j.Vehicle.NetworkHQ!=j.Side||
               !j.Vehicle.IsServer||j.Vehicle.NetId!=j.Net||j.Vehicle is Aircraft a&&a.HasEjected()||
               !Reachable(j.Customer)||j.Customer.HQ!=j.Side)return false;
            if(j.UserPilot&&(!Reachable(j.Crew)||j.Crew.HQ!=j.Side||Operator(j.Vehicle)!=j.Crew))return false;
            if(!j.UserPilot&&Operator(j.Vehicle))return false;
            if(j.Kind==Task.Handoff)return ClaimValid(j);
            return j.Team&&j.Team.Vehicle&&!j.Team.Vehicle.disabled&&j.Team.Vehicle.NetId==j.TeamNet&&
                j.Team.Vehicle.HQ.Value==j.Side&&j.Team.AliveCount>0&&VcsLink.Controls(j.Customer,j.Team);
        }

        static void Advance(Job j)
        {
            if(j.State==Phase.Reserved){PreparePurchase(j);return;}
            if(j.Kind==Task.Medical)
            {
                // A medical pickup can move the wounded to a new team. Never use
                // the old team's membership to infer a cancellation or delivery.
                if(!j.Vehicle||j.Vehicle.disabled||!Reachable(j.Crew)||Operator(j.Vehicle)!=j.Crew||
                   !VcsMedicalEvac.Assigned(j.Vehicle as Aircraft))End(j,"Medical flight ended");
                else Publish(j);
                return;
            }
            // Once the first soldier enters a door, the core owns the
            // operation. Losing the player's control lease at that point
            // must not send an aircraft away with a half-boarded squad.
            if(Committed(j))
            {
                if(j.Team.Mode==SquadMode.Carried){OnBoard(j);return;}
                Status(j,Phase.Boarding,"BOARDING   /   HOLD STEADY");
                Publish(j);return;
            }
            if(j.DoorOnly&&!DoorValid(j))
            {
                End(j,"Exit cancelled   /   Flight or cabin changed",true);
                return;
            }
            if(!Valid(j))
            {
                bool changed=j.Vehicle&&!j.UserPilot&&Operator(j.Vehicle);
                End(j,!j.Vehicle||j.Vehicle.disabled?"Transport lost":changed?
                    "Player crew took over   /   Request a new pickup":"Crew or squad unavailable",true);
                return;
            }
            if(j.Kind!=Task.Pickup&&j.Kind!=Task.Handoff&&
               (j.Team.Mode!=SquadMode.Carried||j.Team.CarrierId!=j.Vehicle.persistentID.Id))
            {End(j,"Squad deploying");return;}
            if(j.State==Phase.Offered||j.Kind==Task.Handoff)
            {
                // A pilot can touch down while deciding on an airborne request.
                // Keep the departure witness when the accept packet arrives.
                if(j.FlightDesk&&!j.Departed&&j.Kind!=Task.Handoff&&j.Vehicle is Aircraft flight)
                    j.Departed=!flight.IsLanded();
                if(Time.time>=j.Deadline){End(j,"Request expired",true);return;}
            }
            else if(j.Kind==Task.Pickup)AdvancePickup(j);
            else AdvanceRoute(j);
            Publish(j);
        }

        static void ServerStep()
        {
            if(Time.unscaledTime<nextServer)return;
            nextServer=Time.unscaledTime+.2f;
            AdvanceLifts();
            AdvanceSupplies();
            AdvanceReturns();
            UpdateDrivers();
            if(flightPings.Count!=0)SweepPings();
            if(jobs.Count>0||preparing.Count>0||crewRequests.Count>0)
            {
                work.Clear();work.AddRange(jobs.Values);work.AddRange(preparing.Values);work.AddRange(crewRequests.Values);
                foreach(var j in work)
                {
                    if(j.FlightDesk&&!j.Running)continue;
                    try{Advance(j);}
                    catch(Exception error)
                    {
                        Plugin.Log.LogWarning("Transport request ended: "+error);
                        End(j,"Transport service interrupted",true);
                    }
                }
                work.Clear();
            }
            if(Time.unscaledTime<nextSweep)return;
            nextSweep=Time.unscaledTime+3f;
            if(quotes.Count!=0)
            {
                expired.Clear();
                foreach(var item in quotes)
                    if(!item.Key||item.Value.Until<Time.unscaledTime)expired.Add(item.Key);
                foreach(var p in expired)quotes.Remove(p);
            }
            SweepHandoffs();ReturnFlights();
        }

        internal static void Tick()
        {
            if(Server)ServerStep();
            if(!GameManager.IsHeadless)UpdateTeamMarks();
            if(!GameManager.IsHeadless)VcsCommand.ResumeCargoPicker();
            if(Menu||card!=null||pending!=0)InterfaceStep();
            ExpireReturns();
        }
        internal static void Clear()
        {
            ClearSupplies();
            ClearReturns();
            ResetInterface();startingLifts.Clear();
            jobs.Clear();crewRequests.Clear();ClearPings();ClearDrivers();preparing.Clear();bookings.Clear();work.Clear();quotes.Clear();expired.Clear();ClearHandoffs();waitingFlights.Clear();
            nextServer=nextSweep=0;
        }
    }

    internal static partial class VcsVehicle
    {
        // The actual driver gets first refusal. A commander may answer if
        // the native driver is active. Never hand a gunner the steering role.
        internal static bool Operating(INetworkPlayer peer)=>Owned(peer)!=null;
        internal static Player TransportCrew(GroundVehicle v)
        {
            if(!v||!v.IsServer)return null;
            if(drivers.TryGetValue(v,out var driver))return driver.Player;
            foreach(var l in active)
                if(l.Ground==v&&(l.Helm||FreeDriver(l)))return l.Player;
            return null;
        }
        internal static bool CrewedTransport(GroundVehicle v)
        {
            if(!v)return false;
            if(v.IsServer)return TransportCrew(v);
            if(VcsTransport.HasDriverName(v))return true;
            foreach(var l in observers.Values)
                if(l.Ground==v&&Time.unscaledTime-l.Last<=.6f)return true;
            return false;
        }
        internal static void RecordCrew(GroundVehicle v,List<Player> crew)
        {
            foreach(var l in active)
                if(l.Ground==v&&!l.Borrowed&&l.Player)crew.Add(l.Player);
        }
        internal static bool CrewAllowsBoarding(GroundVehicle v,Squad s)
        {
            foreach(var l in active)
                if(l.Ground==v&&!l.Borrowed&&!SquadOwnership.CanCommand(s,l.Player))return false;
            return true;
        }
        internal static bool TransportFree(GroundVehicle v,Player p)
        {
            if(!v||!v.IsServer||!p||!GroundEligible(v,p)||VcsDeployment.Escorting(v))return false;
            foreach(var l in active)
                if(l.Ground==v&&!l.Borrowed)return false;
            return true;
        }
    }
}
