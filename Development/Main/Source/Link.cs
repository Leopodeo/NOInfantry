using System;
using System.Collections.Generic;
using System.IO;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Control is a short-lived assignment to a connected player. It never writes
    // CommandOwner, transfers Mirage ownership or gives the client a damage RPC.
    internal static class VcsLink
    {
        const byte Request = 80, Leave = 81, Input = 82, Receipt = 83, Pose = 84;
        const float Timeout = 3.5f, InputGrace = .24f, Interval = .05f;
        internal const float BoardingWindow = 6f;
        enum Result : byte { Granted, Busy, Unavailable, Ended, Slow }

        // A newly materialized cabin team must replicate before its player can
        // request a soldier. Keep the squad under AI control during that gap.
        sealed class Reservation
        {
            internal Player Player;
            internal INetworkPlayer Peer;
            internal Squad Squad;
            internal uint Request;
            internal float Until;
            // Pilot-approved guests have a right to request this exact squad,
            // not command of it while its network replica is still arriving.
            internal Aircraft Carrier;
            internal Player Pilot;
            internal uint AirNet, TeamNet;
            internal bool Guest => !ReferenceEquals(Carrier, null);
            internal bool Allowed => Guest
                ? Carrier && Carrier.NetId == AirNet && Squad.Vehicle.NetId == TeamNet &&
                  VcsTransport.Invited(Squad, Player, Carrier, Pilot)
                : SquadOwnership.CanCommand(Squad, Player);
        }

        sealed class Lease
        {
            internal Squad Squad;
            internal int Index;
            internal bool FollowOnMove,FollowAfterExit;
            internal SquadMode FollowMode;
            internal float FollowCheck;
            internal uint FollowRevision;
            internal uint Token, Sequence, Frame;
            internal INetworkPlayer Peer;
            internal Player Player;
            internal VcsInput Intent;
            internal float Last, Next, ContextLostAt;
            internal Aircraft Parked;
            internal byte Trigger, Reload;
            internal bool Tap, ChangeMag;
            internal int Ammo, Reserve, Shots, PreviousShots;
            internal bool Reloading, Ground;
            internal GlobalPosition From, To;
            internal GlobalPosition Interpolated => From + (To - From) *
                Mathf.Clamp01((Time.unscaledTime - Last) / Interval);
        }

        static readonly Dictionary<Squad, Lease> leases = new Dictionary<Squad, Lease>();
        static readonly List<Reservation> reservations = new List<Reservation>();
        static readonly List<Lease> ticking = new List<Lease>();
        static readonly Dictionary<INetworkPlayer, float> requests = new Dictionary<INetworkPlayer, float>();
        static Lease mine;
        static uint nextId, waiting;
        static float requestedAt;
        static uint Next() { if (++nextId == 0) ++nextId; return nextId; }
        static bool Newer(uint a, uint b) => a != 0 && (b == 0 || unchecked((int)(a - b)) > 0);

        internal static Squad Local => mine?.Squad;
        internal static uint Assignment(Squad s) =>
            s != null && leases.TryGetValue(s, out var l) ? l.Token : 0;
        internal static void ForControllers(Action<INetworkPlayer,Player,Squad> visit)
        {
            foreach(var l in leases.Values)
                if(Controls(l.Player,l.Squad)) visit(l.Peer,l.Player,l.Squad);
        }
        internal static bool AnyLease=>leases.Count!=0;
        internal static Player Controller(Squad s)=>
            s&&leases.TryGetValue(s,out var l)&&Controls(l.Player,s)?l.Player:null;
        internal static bool Pending => waiting != 0;
        internal static int Index => mine?.Index ?? -1;
        internal static int Ammo => mine?.Ammo ?? 0;
        internal static int Reserve => mine?.Reserve ?? 0;
        internal static bool Reloading => mine != null && mine.Reloading;
        internal static int Shots => mine?.Shots ?? 0;
        internal static int ShotsFor(Member m) => m!=null&&m.Owner&&leases.TryGetValue(m.Owner,out var l)&&
            l.Index==m.RuntimeIndex?l.Shots:0;
        internal static Vector3 Feet => MemberFeet(Local, Index);
        // The authority to call the squad belongs to its current assignment.
        // Never accept the proposed caller index from a follow packet.
        internal static int ControlledMember(Squad s) =>
            s && leases.TryGetValue(s, out var l) ? l.Index : -1;
        internal static bool Active(Squad s, int index) =>
            s != null && leases.TryGetValue(s, out var l) && l.Index == index;
        internal static bool Controls(Player player, Squad s) =>
            player != null && Valid(s) && s.Server && leases.TryGetValue(s, out var l) &&
            l.Player == player && Resolve(l.Peer) == player && SquadOwnership.CanCommand(s, player) &&
            (l.Peer == null || Time.unscaledTime - l.Last <= Timeout);
        internal static bool CanopyInput(Squad s,int index,out VcsInput input)
        {
            input=default;
            if(!s||!s.Server||s.Mode!=SquadMode.Paradropping||
                !leases.TryGetValue(s,out var l)||l.Index!=index||!Controls(l.Player,s)||
                l.Peer!=null&&Time.unscaledTime-l.Last>InputGrace)return false;
            input=l.Intent;
            return input.X*input.X+input.Y*input.Y>.025f;
        }
        internal static bool TryInput(Squad s, int index, out VcsInput input)
        {
            if (s != null && leases.TryGetValue(s, out var l) && l.Index == index)
            { input = l.Intent; return true; }
            input = default;
            return false;
        }

        internal static Vector3 MemberFeet(Squad s, int index)
        {
            if (s == null || s.Members == null || (uint)index >= s.Members.Length ||
                s.Members[index]?.Part == null) return Vector3.zero;
            // Carried and transitional poses must follow the actual animated seat,
            // ramp or rope, even if the last received frame was on the ground.
            if (VcsTransit.Aisle(s,index,out var live,out _)) return live;
            if (!s.Server && VcsTransit.OnFoot(s,index) && leases.TryGetValue(s, out var l)
                && l.Index == index && l.Ground && Time.unscaledTime - l.Last < InputGrace)
                return l.Interpolated.ToLocalPosition();
            return s.Members[index].Part.transform.position;
        }

        static bool Ready => NetworkManagerNuclearOption.IsLoaded && MissionManager.IsRunning;
        static bool Valid(Squad s) => s != null && s.Initialized && s.Vehicle != null &&
            !s.Vehicle.disabled && s.Members != null && s.Members.Length > 0;
        static Squad Find(uint id, uint net)
        {
            if (id == 0 || net == 0 || !new PersistentID { Id = id }.TryGetUnit(out var unit) ||
                unit == null || unit.NetId != net || !unit.TryGetComponent<Squad>(out var s) || !Valid(s))
                return null;
            return s;
        }
        static Player Resolve(INetworkPlayer peer)
        {
            if (peer != null) return SquadNet.ResolvePlayer(peer);
            return GameManager.GetLocalPlayer<Player>(out var player) ? player : null;
        }

        internal static bool CanEnter(Player player)
        {
            if (player == null) return false;
            var a = player.Aircraft;
            return a == null || a.disabled || a.HasEjected() ||
                a.IsLanded() && a.rb != null && a.rb.linearVelocity.sqrMagnitude <= 4f;
        }

        internal static void ReservePassenger(Player player, INetworkPlayer peer, Squad s, uint request,
            Aircraft carrier = null, Player pilot = null)
        {
            reservations.RemoveAll(r => r.Peer == peer);
            reservations.Add(new Reservation { Player = player, Peer = peer, Squad = s,
                Request = request, Until = Time.unscaledTime + BoardingWindow, Carrier = carrier,
                Pilot = pilot, AirNet = carrier ? carrier.NetId : 0u, TeamNet = s.Vehicle.NetId });
            VcsDeployment.NativeOffer(s);
        }
        internal static void CancelPassenger(uint request)
        {
            if (request == 0 || !Ready) return;
            if (NetworkManagerNuclearOption.i.Server.Active)
                reservations.RemoveAll(r => r.Peer == null && r.Request == request);
            else Send(Leave, BitConverter.GetBytes(request), Channel.Reliable);
        }
        static Reservation ReservationFor(Squad s)
        {
            for (int i = reservations.Count - 1; i >= 0; --i)
            {
                var r = reservations[i];
                if (r.Squad == s && r.Until > Time.unscaledTime) return r;
            }
            return null;
        }
        internal static bool PassengerReserved(Squad s) => ReservationFor(s) != null;

        internal static void Take(Squad s, int index)
        {
            // The server can commit a vehicle grant before we receive it.
            // A roster hotkey must not race that transfer with a new lease.
            if (VcsVehicle.Pending) { Vcs.Notify("Waiting for crew station"); return; }
            if (VcsManifest.Pending) { Vcs.Notify("Waiting for passenger assignment"); return; }
            if (!Ready || !Valid(s) || (uint)index >= s.Members.Length) return;
            if (SquadHandoff.CanAsk(s)) { SquadHandoff.Request(s); return; }
            if (s.Server) { Acquire(null, 0, s, index); return; }
            // A second tap must not discard the ID of an unanswered grant.
            if (Pending) return;
            waiting = Next();
            requestedAt = Time.unscaledTime;
            using var stream = new MemoryStream(13);
            using var w = new BinaryWriter(stream);
            w.Write(waiting); w.Write(s.Vehicle.persistentID.Id); w.Write(s.Vehicle.NetId); w.Write((byte)index);
            Send(Request, stream.ToArray(), Channel.Reliable);
        }

        // The server has already handed back the old soldier as part of
        // this grant. Sending an unscoped Leave here could revoke a later
        // assignment. Only retire our local copy, never an observer.
        internal static void ReceivedVehicleGrant()
        {
            if (mine != null) Remove(mine);
        }

        internal static void Release()
        {
            if (mine == null && waiting == 0) return;
            // Reliable requests and leave events always arrive in order, even
            // when the user cancels a switch before its receipt has returned.
            if (Ready && !NetworkManagerNuclearOption.i.Server.Active)
                Send(Leave, Array.Empty<byte>(), Channel.Reliable);
            waiting = 0;
            if (mine != null) Remove(mine);
        }

        static void Send(byte kind, byte[] bytes, Channel channel)
        {
            var client = NetworkManagerNuclearOption.i.Client;
            if (!client.Active) return;
            try { client.Send(new InfantryPacket { Kind = kind, Data = bytes }, channel); }
            catch (InvalidOperationException) { } // disconnect in progress
        }

        internal static Squad Controlled(INetworkPlayer peer)=>Owned(peer)?.Squad;
        internal static void Handback(INetworkPlayer peer){var l=Owned(peer);if(l!=null)Remove(l);}
        static Lease Owned(INetworkPlayer peer)
        {
            foreach (var l in leases.Values) if (l.Peer == peer) return l;
            return null;
        }
        internal static void CancelFollowOnMove(Squad s)
        {
            if (leases.TryGetValue(s, out var l)) l.FollowAfterExit = l.FollowOnMove = false;
        }
        static void Remove(Lease l)
        {
            if(l==mine)VcsDeath.Lost(l.Squad,l.Index);
            VcsTransit.Release(l.Squad,l.Index);
            leases.Remove(l.Squad);
            if (l == mine) mine = null;
            if (l.Squad != null && l.Squad.Members != null &&
                (uint)l.Index < l.Squad.Members.Length)
                VcsMotor.Stop(l.Squad, l.Index);
            VcsFollow.Released(l.Squad, l.Token);
            VcsMotorcycle.Release(l.Squad,l.Token);
            // A player can be holding a trigger when a new soldier receives
            // the lease. Flush queued pulls before the AI can take over, and
            // include the unchanged stance in the next normal squad snapshot.
            if(l.Squad&&l.Squad.Server&&l.Squad.Initialized&&l.Squad.HoldFire&&l.Squad.Members!=null)
            {
                CombatSafety.ReleaseTriggers(l.Squad);
                SquadNet.Dirty=true;
            }
        }
        internal static void Forget(INetworkPlayer peer)
        {
            if (peer == null) return;
            reservations.RemoveAll(r => r.Peer == peer);
            requests.Remove(peer);
            var l = Owned(peer);
            if (l != null) Remove(l);
        }
        internal static void Clear()
        {
            waiting = 0;
            mine = null;
            requests.Clear();
            VcsShellTracks.Clear();
            reservations.Clear();
            if (leases.Count == 0) return;
            ticking.Clear();
            ticking.AddRange(leases.Values);
            foreach (var l in ticking) Remove(l);
            ticking.Clear();
        }

        static void Acquire(INetworkPlayer peer, uint request, Squad s, int index)
        {
            var player = Resolve(peer);
            if (!Valid(s) || !s.Server || (uint)index >= s.Members.Length ||
                s.Mode == SquadMode.Ejected && (request != 0 || !Controls(player, s)) ||
                !VcsRules.Eligible(s, index) || peer != null && !SquadNet.VisibleTo(peer, s.Vehicle))
            { Reply(peer, request, Result.Unavailable); return; }

            var seat = ReservationFor(s);
            if (seat != null && (seat.Peer != peer || seat.Player != player) ||
                leases.TryGetValue(s, out var occupant) && occupant.Peer != peer)
            { Reply(peer, request, Result.Busy); return; }
            bool invited = seat != null && seat.Guest;
            if (invited ? !seat.Allowed :
                !SquadOwnership.CanCommand(s, player) || !VcsTransport.PassengerAllowed(player, s))
            { Reply(peer, request, Result.Unavailable); return; }

            // Reject before freeing the old soldier. Switching cannot displace
            // another player or strand the requester when the target has died.
            var old = Owned(peer);
            // Starting a new assignment is a host decision, even if a stale
            // request came from a client that was parked when it opened the map.
            // A passenger may still change seats on their own active ferry.
            if (!CanEnter(player) && !(old != null && old.Squad == s && Controls(player, s) &&
                SquadNet.Controls(player, player.Aircraft) &&
                (s.Mode == SquadMode.Carried && player.Aircraft.persistentID.Id == s.CarrierId &&
                 VcsFerry.Assigned(player.Aircraft) || VcsFerry.Covering(player, s, player.Aircraft))))
            { Reply(peer, request, Result.Unavailable); return; }
            bool inheritFollow = old == null || old.Squad != s || old.FollowOnMove || old.FollowAfterExit || VcsFollow.Active(s);
            if (old != null) Remove(old);
            VcsVehicle.Handback(peer);
            var l = new Lease { Squad = s, Index = index, Token = Next(), Peer = peer, Player = player, Parked = player.Aircraft,
                Last = Time.unscaledTime, Intent = new VcsInput { Yaw = s.Members[index].Part.transform.eulerAngles.y } };
            leases.Add(s, l);
            if (seat != null) reservations.Remove(seat);
            if (invited) VcsTransport.CommitPassenger(s, player, seat.Carrier);
            if (peer == null) mine = l;
            VcsMotor.Read(s, index, out l.Ammo, out l.Reserve, out l.Reloading, out l.PreviousShots);
            // The assignment receipt must precede its token-bound follow report.
            Reply(peer, request, Result.Granted, l);
            VcsDeployment.NativePassenger(player,peer,s);
            VcsMotorcycle.SendPark(peer,s,index,l.Token);
            l.FollowMode = s.Mode;
            l.FollowAfterExit = inheritFollow && s.Mode != SquadMode.Ground;
            l.FollowOnMove = inheritFollow && !l.FollowAfterExit && VcsFollow.Acquired(player, peer, s, index);
            l.FollowRevision = s.GroundOrderRevision;
        }

        static void Notice(Result result)
        {
            if (result == Result.Busy) Vcs.Notify("Another player is leading this squad.");
            else if (result == Result.Unavailable) Vcs.Notify("Soldier unavailable. Check squad ownership and status.");
            else if (result == Result.Ended) Vcs.Notify("Control ended. Squad returned to AI.");
            else if (result == Result.Slow) Vcs.Notify("Wait a moment before switching again.");
        }

        static void Reply(INetworkPlayer peer, uint request, Result result, Lease l = null)
        {
            if (peer == null) { Notice(result); return; }
            using var stream = new MemoryStream(18);
            using var w = new BinaryWriter(stream);
            var s = result == Result.Granted ? l.Squad : null;
            w.Write(request); w.Write((byte)result); w.Write(l?.Token ?? 0);
            w.Write(s == null ? 0u : s.Vehicle.persistentID.Id);
            w.Write(s == null ? 0u : s.Vehicle.NetId);
            w.Write((byte)(l?.Index ?? 0));
            SquadNet.SendAuthenticated(peer, Receipt, stream.ToArray());
        }

        internal static bool IsRequest(byte kind) => kind == Request || kind == Leave || kind == Input;
        internal static void ServerMessage(INetworkPlayer peer, InfantryPacket packet)
        {
            if (!Ready || peer == null || packet.Data == null) return;
            var b = packet.Data;
            if (packet.Kind == Request && b.Length == 13)
            {
                uint request = BitConverter.ToUInt32(b, 0);
                if (request == 0) return;
                if (requests.TryGetValue(peer, out float until) && Time.unscaledTime < until)
                { Reply(peer, request, Result.Slow); return; }
                requests[peer] = Time.unscaledTime + .075f;
                Acquire(peer, request, Find(BitConverter.ToUInt32(b, 4), BitConverter.ToUInt32(b, 8)), b[12]);
                return;
            }
            // A cancelled cabin request must not release an existing soldier.
            if (packet.Kind == Leave && b.Length == 4)
            {
                uint request = BitConverter.ToUInt32(b, 0);
                reservations.RemoveAll(r => r.Peer == peer && r.Request == request);
                return;
            }
            var l = Owned(peer);
            if (l == null) return;
            if (packet.Kind == Leave && b.Length == 0) { Remove(l); return; }
            if (packet.Kind != Input || (b.Length != 27 && b.Length != 28 && b.Length != 32) || BitConverter.ToUInt32(b, 0) != l.Token) return;
            uint sequence = BitConverter.ToUInt32(b, 4);
            if (!Newer(sequence, l.Sequence) || !ReadInput(b, 8, out var input)) return;
            if(b.Length>=28)input.Lean=unchecked((sbyte)b[27])/128f;
            if(b.Length==32)
            {
                var member=l.Squad.Members[l.Index];
                if((!VcsCannon.Station(member,input.Slot)&&!VcsHowitzer.StationFor(member,input.Slot)&&!VcsDirect.CanInput(member,input.Slot))||b[30]<1||b[30]>6)return;
                input.Breech=BitConverter.ToUInt16(b,28);input.Handle=b[30];input.Stroke=b[31];
            }
            // Only a complete, usable input may extend a held command. An
            // invalid crew handle cannot postpone the neutral-input timeout.
            l.Last = Time.unscaledTime;
            l.Sequence = sequence;
            if(l.Intent.Slot!=input.Slot){l.Tap=false;l.ChangeMag=false;}
            l.Intent = input;
            // Include press counts in subsequent datagrams so short taps survive
            // packet loss and multiple network reads within one simulation tick.
            l.Tap |= l.Trigger != b[25];
            l.ChangeMag |= l.Reload != b[26];
            l.Trigger = b[25]; l.Reload = b[26];
        }

        static void WriteInput(BinaryWriter w, VcsInput i)
        {
            w.Write(i.X); w.Write(i.Y); w.Write(i.Yaw); w.Write(i.Pitch);
            w.Write((byte)((i.Sprint ? 1 : 0) | (i.Crouch ? 2 : 0) | (i.Fire ? 4 : 0) | (i.Aim ? 8 : 0) | i.Slot<<4 | (i.Prone ? 128 : 0)));
        }
        static bool ReadInput(byte[] b, int p, out VcsInput i)
        {
            byte flags = b[p + 16];
            i = new VcsInput { Slot=(byte)((flags>>4)&7), Prone=(flags&128)!=0, X = BitConverter.ToSingle(b, p), Y = BitConverter.ToSingle(b, p + 4),
                Yaw = BitConverter.ToSingle(b, p + 8), Pitch = BitConverter.ToSingle(b, p + 12),
                Sprint = (flags & 1) != 0, Crouch = (flags & 2) != 0, Fire = (flags & 4) != 0, Aim = (flags & 8) != 0 };
            return (!i.Prone||i.Crouch&&!i.Sprint)&&i.Slot < VcsKit.Count && Mathf.Abs(i.X) <= 1f && Mathf.Abs(i.Y) <= 1f &&
                Mathf.Abs(i.Yaw) <= 360000f && Mathf.Abs(i.Pitch) <= 90f;
        }
        static void Transmit(VcsInput input)
        {
            var l = mine;
            bool fire = input.Fire != l.Intent.Fire;
            bool switchKit = input.Slot != l.Intent.Slot;
            bool reload = input.Reload && !l.Intent.Reload;
            l.Intent = input;
            if (fire && input.Fire) ++l.Trigger;
            if (reload) ++l.Reload;
            if (!fire && !reload && !switchKit && Time.unscaledTime < l.Next) return;
            l.Next = Time.unscaledTime + 1f / 30;
            using var stream = new MemoryStream(27);
            using var w = new BinaryWriter(stream);
            w.Write(l.Token); w.Write(++l.Sequence);
            WriteInput(w, input);
            w.Write(l.Trigger); w.Write(l.Reload);
            if(input.Handle!=0||Mathf.Abs(input.Lean)>.001f)w.Write((sbyte)Mathf.RoundToInt(Mathf.Clamp(input.Lean,-1,1)*127));
            if(input.Handle!=0){w.Write(input.Breech);w.Write(input.Handle);w.Write(input.Stroke);}
            Send(Input, stream.ToArray(), Channel.Unreliable);
        }

        static void Publish(Lease l)
        {
            if (!SquadNet.HasRemotePeers || Time.unscaledTime < l.Next) return;
            l.Next = Time.unscaledTime + Interval;
            var s = l.Squad;
            var feet = s.Members[l.Index].Part.transform.position.ToGlobalPosition();
            using var stream = new MemoryStream(VcsTransit.Walking(s,l.Index)?86:s.BikeRiding?76:l.Intent.Slot==2?84:69);
            using var w = new BinaryWriter(stream);
            w.Write(l.Token); w.Write(++l.Frame); w.Write(s.Vehicle.persistentID.Id); w.Write(s.Vehicle.NetId);
            w.Write((byte)l.Index);
            WriteInput(w, l.Intent);
            w.Write(feet.x); w.Write(feet.y); w.Write(feet.z);
            w.Write(l.Ammo); w.Write(l.Reserve); w.Write(l.Shots);
            w.Write((byte)((l.Reloading ? 1 : 0) | (VcsTransit.OnFoot(s,l.Index) ? 2 : 0)));
            VcsLauncher.Status(s.Members[l.Index],out var lockState,out var contact,out var fraction);
            w.Write(lockState);w.Write(contact);w.Write(fraction);
            VcsIndirect.Status(s.Members[l.Index],out var remaining,out var phase);
            w.Write(remaining);w.Write(phase);
            w.Write((byte)VcsGrenades.Count(s.Members[l.Index],6));w.Write((byte)VcsGrenades.Count(s.Members[l.Index],7));
            var gunner=s.Members[l.Index];
            if(l.Peer!=null&&l.Intent.Slot==2)
                VcsShellTracks.Send(l.Peer,l.Token,l.Frame,VcsShellTracks.Gun(gunner));
            var direct=VcsDirect.For(gunner);
            var howitzer=VcsIndirect.FieldCycle(gunner);
            bool artillery=howitzer==null&&VcsCannon.Is(gunner)&&VcsCannon.For(gunner)!=null;
            if(!VcsTransit.Write(s,l.Index,w)&&!VcsMotorcycle.Write(s,l.Index,l.Token,w)&&!VcsFortification.Write(w,gunner))
            {
                if(direct!=null||howitzer!=null||artillery||Mathf.Abs(l.Intent.Lean)>.001f)w.Write((sbyte)Mathf.RoundToInt(Mathf.Clamp(l.Intent.Lean,-1,1)*127));
                if(howitzer!=null)howitzer.Write(w);
                else if(artillery)VcsCannon.Write(w,gunner);
                else if(direct!=null)direct.Write(w);
            }
            var packet = new InfantryPacket { Kind = Pose, Data = stream.ToArray() };
            // Only the gunner needs seeker state and the tracked unit's identity.
            var visible=packet;
            if(lockState!=0||contact!=0||fraction!=0||packet.Data[67]!=0||packet.Data[68]!=0)
            {
                visible.Data=(byte[])packet.Data.Clone();
                Array.Clear(visible.Data,59,10);
            }
            SquadNet.ForConnected((peer, player) =>
            {
                if (!SquadNet.VisibleTo(peer, s.Vehicle)) return;
                try { peer.Send(peer==l.Peer?packet:visible, Channel.Unreliable); }
                catch (InvalidOperationException) { }
            });
        }

        internal static bool ClientMessage(InfantryPacket packet)
        {
            if(VcsDeath.Message(packet))return true;
            if (packet.Kind != Receipt && packet.Kind != Pose) return false;
            if (!Ready || packet.Data == null) return true;
            var b = packet.Data;
            if (packet.Kind == Receipt && b.Length == 18)
            {
                uint request = BitConverter.ToUInt32(b, 0);
                var result = (Result)b[4];
                uint token = BitConverter.ToUInt32(b, 5);
                if (request == 0 ? mine == null : waiting != request) return true;
                if (request != 0) waiting = 0;
                if (result != Result.Granted)
                {
                    if (result == Result.Ended && mine?.Token == token) Remove(mine);
                    Notice(result);
                    return true;
                }
                var s = Find(BitConverter.ToUInt32(b, 9), BitConverter.ToUInt32(b, 13));
                if (s == null || b[17] >= s.Members.Length || token == 0)
                {
                    Send(Leave, Array.Empty<byte>(), Channel.Reliable);
                    if (mine != null) Remove(mine);
                    Notice(Result.Unavailable);
                    return true;
                }
                if (mine != null) Remove(mine);
                mine = leases[s] = new Lease { Squad = s, Index = b[17], Token = token, Last = Time.unscaledTime };
                VcsMotor.Read(s, mine.Index, out mine.Ammo, out mine.Reserve, out mine.Reloading, out _);
            }
            if (packet.Kind == Pose && (b.Length == 69 || b.Length == 70 || b.Length == 75 || b.Length == 76 || b.Length == 77 || b.Length == 79 || b.Length == 84 || b.Length == 86)) ReceivePose(b);
            return true;
        }

        static void ReceivePose(byte[] b)
        {
            uint token = BitConverter.ToUInt32(b, 0), frame = BitConverter.ToUInt32(b, 4);
            var s = Find(BitConverter.ToUInt32(b, 8), BitConverter.ToUInt32(b, 12));
            if (s == null || token == 0 || frame == 0 || b[16] >= s.Members.Length ||
                !ReadInput(b, 17, out var intent) || b[58] > 3) return;
            var p = new GlobalPosition(BitConverter.ToSingle(b, 34), BitConverter.ToSingle(b, 38), BitConverter.ToSingle(b, 42));
            if (!(Mathf.Abs(p.x) < 1e7f && Mathf.Abs(p.y) < 1e7f && Mathf.Abs(p.z) < 1e7f)) return;
            if(b.Length==76&&!VcsMotorcycle.Valid(s,b))return;
            if(b.Length==79&&!VcsDirect.Valid(b))return;
            if(b.Length==75&&(BitConverter.ToUInt16(b,70)==0||b[72]>6||b[74]>1))return;
            if(b.Length==77&&(!VcsCannon.Is(s.Members[b[16]])||b[71]>7||((b[70]>>3)&3)>2||
                ((b[70]>>5)&3)>2||BitConverter.ToUInt16(b,73)==0))return;
            if (!leases.TryGetValue(s, out var l) || l.Token != token)
            {
                if (l != null && (l == mine || !Newer(token, l.Token))) return;
                if(l!=null)VcsTransit.Release(s,l.Index);
                l = leases[s] = new Lease { Squad = s, Index = b[16], Token = token };
            }
            if (!Newer(frame, l.Frame) || l.Index != b[16]) return;
            if(b.Length>=70&&b.Length!=76&&b.Length!=86)intent.Lean=unchecked((sbyte)b[69])/128f;
            VcsTransit.Receive(s,l.Index,b,intent.Yaw);
            VcsMotorcycle.Read(s,l.Index,l.Token,b);
            if (l != mine) l.Intent = intent;
            l.Frame = frame;
            l.From = l.Ground && (p - l.To).sqrMagnitude < 9f ? l.Interpolated : p;
            l.To = p; l.Last = Time.unscaledTime;
            l.Ammo = BitConverter.ToInt32(b, 46); l.Reserve = BitConverter.ToInt32(b, 50);
            l.Shots = BitConverter.ToInt32(b, 54);
            l.Reloading = (b[58] & 1) != 0; l.Ground = (b[58] & 2) != 0;
            if(l==mine)VcsLauncher.Sync(s.Members[l.Index],b[59],BitConverter.ToUInt32(b,60),b[64]);
            VcsIndirect.Sync(s.Members[l.Index],b[65],b[66]);
            if(b.Length==75)VcsIndirect.SyncHowitzer(s.Members[l.Index],b);
            if(b.Length==77)VcsCannon.Sync(s.Members[l.Index],b);
            if(b.Length==79)VcsDirect.Sync(s.Members[l.Index],b);
            VcsFortification.Sync(s.Members[l.Index],token,b);
            if(l==mine)VcsGrenades.Sync(s.Members[l.Index],b[67],b[68]);
        }

        internal static void Tick(VcsInput input)
        {
            if (!Ready) { Clear(); return; }
            bool server = NetworkManagerNuclearOption.i.Server.Active;
            if (server && reservations.Count != 0)
                reservations.RemoveAll(r => Time.unscaledTime >= r.Until || !Valid(r.Squad) ||
                    Resolve(r.Peer) != r.Player || !r.Allowed);
            if (!server && waiting != 0 && Time.unscaledTime - requestedAt > Timeout)
            { Release(); Vcs.Notify("No control confirmation from host."); }
            if (leases.Count == 0) return;
            ticking.Clear();
            ticking.AddRange(leases.Values);
            foreach (var l in ticking)
            {
                if (server) Simulate(l, input);
                else if (!Valid(l.Squad) || Time.unscaledTime - l.Last > (l == mine ? Timeout : .6f))
                {
                    if (l == mine) { Release(); Notice(Result.Ended); }
                    else Remove(l);
                }
                else if (l == mine) Transmit(input);
            }
            ticking.Clear();
        }

        // The local view releases a soldier if the player's flight departs.
        // Enforce the same rule on the authority, even with late client input.
        // Keep the existing handoff to an AI ferry, including rope overwatch.
        static bool RetainSeat(Lease l)
        {
            var a=l.Player.Aircraft;
            if(!a||a.disabled||a.HasEjected()){l.ContextLostAt=0;return true;}
            if(a!=l.Parked)return false;
            var s=l.Squad;
            if(a.IsLanded()||SquadNet.Controls(l.Player,a)&&
              (s.Mode==SquadMode.Carried&&s.CarrierId==a.persistentID.Id&&VcsFerry.Assigned(a)||
               VcsFerry.Covering(l.Player,s,a)))
            {l.ContextLostAt=0;return true;}
            // The gear can briefly unload while parked on a carrier deck.
            if(l.ContextLostAt==0)l.ContextLostAt=Time.unscaledTime;
            return Time.unscaledTime-l.ContextLostAt<.5f;
        }
        static void Simulate(Lease l, VcsInput input)
        {
            var s = l.Squad;
            VcsDeath.Check(l.Peer,s,l.Index,l.Token);
            float age = Time.unscaledTime - l.Last;
            if (!Valid(s) || !s.Server || l.Player == null || Resolve(l.Peer) != l.Player ||
                !SquadOwnership.CanCommand(s, l.Player) || l.Peer != null && age > Timeout || !RetainSeat(l))
            {
                Remove(l);
                Reply(l.Peer, 0, Result.Ended, l);
                return;
            }
            if (!VcsRules.Eligible(s, l.Index))
            {
                int next = VcsRules.Leader(s);
                if (next >= 0 && next != l.Index && VcsRules.Eligible(s, next))
                {
                    Acquire(l.Peer, 0, s, next);
                    if (Owned(l.Peer) != l) return;
                }
                Remove(l);
                Reply(l.Peer, 0, Result.Ended, l);
                return;
            }
            if (l.Peer == null) l.Intent = input;
            else if (age > InputGrace)
            {
                // Fail safe to brakes if the rider's last input was throttle
                // and the unreliable movement stream has stalled.
                l.Intent = new VcsInput { Yaw = l.Intent.Yaw, Pitch = l.Intent.Pitch, Slot=l.Intent.Slot, Sprint=s.BikeRiding };
                l.Tap = l.ChangeMag = false;
            }
            if (Time.deltaTime > 0f)
            {
                var controls = l.Intent;
                controls.Fire |= l.Tap;
                controls.Reload |= l.ChangeMag;
                l.Tap = l.ChangeMag = false;
                VcsTransit.Step(s,l.Index,ref controls,Time.deltaTime);
                VcsMotor.Step(s, l.Index, controls, Time.deltaTime);
                // A passenger lease can start in a cabin and never be reissued
                // at touchdown. Arm one handoff per embarkation. Explicit new
                // orders and an intentional follow toggle always supersede it.
                if (l.FollowMode != s.Mode)
                {
                    if (s.Mode == SquadMode.Carried || s.Mode == SquadMode.Airborne ||
                        s.Mode == SquadMode.Paradropping && l.FollowMode == SquadMode.Ground ||
                        s.Mode == SquadMode.Deploying && l.FollowMode == SquadMode.Ground)
                    {
                        l.FollowAfterExit = true;
                        l.FollowOnMove = false;
                        l.FollowRevision = s.GroundOrderRevision;
                    }
                    l.FollowMode = s.Mode;
                    l.FollowCheck = 0;
                }
                if (l.FollowAfterExit && Time.time >= l.FollowCheck)
                {
                    l.FollowCheck = Time.time + .2f;
                    if (s.GroundOrderRevision != l.FollowRevision || s.HasPendingManualOrder ||
                        VcsFollow.Active(s)) l.FollowAfterExit = false;
                    else if (s.Mode == SquadMode.Ground)
                    {
                        l.FollowAfterExit = false;
                        l.FollowOnMove = VcsFollow.Acquired(l.Player, l.Peer, s, l.Index);
                    }
                    else if (VcsFollow.StartExit(l.Player, l.Peer, s, l.Index)) l.FollowAfterExit = false;
                }
                if (l.FollowOnMove)
                {
                    if (s.GroundOrderRevision != l.FollowRevision || s.Mode != SquadMode.Ground ||
                        s.GroundPickupCarrier || s.F7PickupAircraft || s.HasDestination || s.HasPendingManualOrder ||
                        MortarOrders.HasMission(s)) l.FollowOnMove = false;
                    else if (Time.time >= l.FollowCheck && Time.time >= s.SafeDropUntil &&
                        controls.X * controls.X + controls.Y * controls.Y > .04f &&
                        VcsMotor.Driver(s.Members[l.Index]) is VcsMotor.Drive drive && drive.Velocity.sqrMagnitude > .015f)
                    {
                        l.FollowCheck = Time.time + .25f;
                        l.FollowOnMove = VcsFollow.Acquired(l.Player, l.Peer, s, l.Index, walking: true);
                    }
                }
            }
            // Embarking ends the ground motor while retaining this assignment.
            VcsMotor.Read(s, l.Index, out l.Ammo, out l.Reserve, out l.Reloading, out int shots);
            l.Shots += shots >= l.PreviousShots ? shots - l.PreviousShots : shots;
            l.PreviousShots = shots;
            Publish(l);
        }
    }
}
