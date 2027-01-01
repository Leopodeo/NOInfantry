using System;
using System.Collections.Generic;
using System.IO;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One temporary navigation order for the controlled soldier's assignment. The
    // infantry mover still owns all walking, cover, formation and replication.
    internal static partial class VcsFollow
    {
        internal const byte Action=39, Report=87;
        sealed class Order
        {
            internal Squad Squad;
            internal Player Player;
            internal INetworkPlayer Peer;
            internal FactionHQ Faction;
            internal ulong Owner;
            internal uint Token,Revision;
            internal int Leader;
            internal GlobalPosition[] Queue;
            internal GlobalPosition Destination,Objective,ManualPoint;
            internal bool Walking,Manual,Autonomous,HasObjective,HasManual,Paused,Hold,Rescue,Exiting;
            internal float Next;
        }
        static readonly List<Order> orders=new List<Order>();
        static uint mirror;
        static int Find(Squad squad)
        {
            for(int i=orders.Count-1;i>=0;i--)if(orders[i].Squad==squad)return i;
            return -1;
        }
        internal static bool Active(Squad s)
        {
            if(!s||s.Mode!=SquadMode.Ground&&!VcsTransit.OnFoot(s,VcsLink.ControlledMember(s)))return false;
            if(!s.Server)return s==VcsLink.Local&&mirror!=0&&mirror==VcsLink.Assignment(s);
            int i=Find(s);
            return i>=0&&orders[i].Token==VcsLink.Assignment(s)&&orders[i].Revision==s.GroundOrderRevision&&
                (orders[i].Exiting?Current(orders[i]):!s.AutonomousObjectives&&MapRoutes.Count(s)==0);
        }

        internal static void Toggle(Squad s)
        {
            if(!s||s!=VcsLink.Local||!VcsTransit.OnFoot(s,VcsLink.Index)||VcsLink.Pending||
               !VcsRules.Eligible(s,VcsLink.Index))
            {Vcs.Notify("Follow unavailable during this assignment.");VcsAudio.Cue(3);return;}
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(MapOrderReceipt.NextId());w.Write(Action);w.Write(VcsLink.Assignment(s));
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            // An explicit desired state makes repeated delivery idempotent.
            bool follow=!Active(s);
            w.Write(follow);
            VcsOrders.Send(stream.ToArray(),follow?"Follow me":"End follow");
        }

        static void Send(Order o,bool on)
        {
            if(o.Peer==null||!o.Squad||!o.Squad.Vehicle)return;
            using var ms=new MemoryStream();
            using var w=new BinaryWriter(ms);
            w.Write(o.Token);w.Write(o.Squad.Vehicle.persistentID.Id);w.Write(o.Squad.Vehicle.NetId);w.Write(on);
            SquadNet.SendAuthenticated(o.Peer,Report,ms.ToArray());
        }
        internal static void Receive(byte[] data)
        {
            var s=VcsLink.Local;
            if(!s||!s.Vehicle||data==null||data.Length!=13||data[12]>1||
               BitConverter.ToUInt32(data,0)!=VcsLink.Assignment(s)||
               BitConverter.ToUInt32(data,4)!=s.Vehicle.persistentID.Id||
               BitConverter.ToUInt32(data,8)!=s.Vehicle.NetId)return;
            mirror=data[12]==1?VcsLink.Assignment(s):0;
        }

        static bool Ground(Squad s)=>s&&s.Vehicle&&!s.Vehicle.disabled&&s.Server&&
            s.Mode==SquadMode.Ground&&s.GroundPickupCarrier==null&&!s.F7PickupAircraft&&s.AliveCount>0;
        internal static MapOrderReceipt.Result Apply(Player p,INetworkPlayer peer,byte[] b,MapOrderReceipt.Result r)
        {
            r.Requested=1;
            r.Text="Follow unavailable during this assignment.";
            if(b==null||b.Length!=18||b[4]!=Action||b[17]>1||p?.HQ==null||
               r.Id==0||r.Id!=BitConverter.ToUInt32(b,0)||
               peer!=null&&(!SquadNet.peers.Contains(peer)||SquadNet.ResolvePlayer(peer)!=p)||
               !new PersistentID{Id=BitConverter.ToUInt32(b,9)}.TryGetUnit(out var unit)||!unit||
               unit.NetId!=BitConverter.ToUInt32(b,13)||!unit.TryGetComponent<Squad>(out var s)||
               !VcsLink.Controls(p,s)||VcsLink.Assignment(s)!=BitConverter.ToUInt32(b,5)||
               peer!=null&&!SquadNet.VisibleTo(peer,unit))return r;
            int lead=VcsLink.ControlledMember(s);
            if(lead<0||!VcsRules.Eligible(s,lead)||!Ground(s)&&!Exiting(s,lead))return r;
            int i=Find(s);
            if(i>=0)
            {
                var old=orders[i];
                if(old.Token!=VcsLink.Assignment(s)||!Current(old))
                {End(i,Current(old));i=-1;}
            }
            if(b[17]==0)
            {
                if(i<0){r.Text="Follow has already ended.";return r;}
                bool exiting=orders[i].Exiting;
                r.Accepted=1;r.Text=End(i,true)?"Route resumed":exiting?"Follow ended":"Follow ended   /   Holding";
                return r;
            }
            if(i>=0){Send(orders[i],true);r.Accepted=1;r.Text="Squad following you";return r;}
            if(Exiting(s,lead))
            {
                if(!StartExit(p,peer,s,lead))return r;
                r.Accepted=1;r.Text="Following as they exit";
                return r;
            }
            if(!CanFollow(s))
            {r.Text=VcsMedicalEvac.Waiting(s)?"Recall MEDEVAC before calling follow.":"Finish the current task before calling follow.";return r;}
            Begin(p,peer,s,lead);
            r.Accepted=1;r.Text="Squad following you   /   Follow again to resume";
            return r;
        }

        static bool Exiting(Squad s,int lead)=>s&&s.Server&&s.Mode!=SquadMode.Ground&&s.Vehicle&&
            !s.Vehicle.disabled&&s.AliveCount>0&&!VcsMedicalEvac.Waiting(s)&&VcsTransit.OnFoot(s,lead);

        internal static bool StartExit(Player p,INetworkPlayer peer,Squad s,int lead)
        {
            if(!Exiting(s,lead)||Find(s)>=0||!VcsLink.Controls(p,s)||!VcsLink.Active(s,lead)||
               !VcsRules.Eligible(s,lead))return false;
            VcsLink.CancelFollowOnMove(s);
            // Keep the native dismount and its saved orders intact until the
            // last passenger exits. Only feet already on the ground follow.
            orders.Add(new Order
            {
                Squad=s,Player=p,Peer=peer,Token=VcsLink.Assignment(s),Revision=s.GroundOrderRevision,
                Leader=lead,Faction=s.Vehicle.NetworkHQ,Owner=s.CommandOwner,Exiting=true,
                HasManual=s.HasPendingManualOrder,ManualPoint=s.PendingManualDestination
            });
            Send(orders[orders.Count-1],true);
            return true;
        }

        // A final route change can arrive after the last Follow tick.
        internal static void BeforeHandoff(Squad s)
        {
            if(!s||!s.Server)return;
            int i=Find(s);
            if(i>=0&&orders[i].Exiting&&!Current(orders[i]))End(i,false);
        }

        // Both exit types restore any saved native orders before this hook.
        // Capture those restored orders so ending Follow still resumes them.
        internal static void Landed(Squad s)
        {
            if(!s||!s.Server||s.Mode!=SquadMode.Ground)return;
            int i=Find(s);
            if(i<0||!orders[i].Exiting)return;
            var o=orders[i];
            if(o.Token!=VcsLink.Assignment(s)||!VcsLink.Controls(o.Player,s)||!VcsLink.Active(s,o.Leader)||
                !VcsRules.Eligible(s,o.Leader)||o.Faction!=s.Vehicle.NetworkHQ||o.Owner!=s.CommandOwner||!CanFollow(s))
            {End(i,false);return;}
            orders.RemoveAt(i);
            Begin(o.Player,o.Peer,s,o.Leader);
        }

        // A temporary hold clears native task state. Check it before making
        // changes, including when G comes from another member of the team.
        // The flight has a fixed pickup. A temporary approach does not
        // change the native order revision, so require a recall before G.
        static bool CanFollow(Squad s)=>TaskAvailable(s)&&!VcsMedicalEvac.Waiting(s)&&!s.Vehicle.IsSlung()&&
            s.ChargeOrder==null&&!s.AfterShelterPickup&&!MortarOrders.HasMission(s)&&
            !(s.TryGetComponent<EngineeringWork>(out var work)&&(work.ordered||EngineeringWork.Backing(s)));

        // Called only for a host-granted lease, its dismount, or deliberate
        // movement after a temporary assignment or spawn lock has cleared.
        internal static bool Acquired(Player p,INetworkPlayer peer,Squad s,int lead,bool walking=false)
        {
            if(!Ground(s)||!VcsLink.Controls(p,s)||!VcsLink.Active(s,lead)||
               !VcsRules.Eligible(s,lead)||Find(s)>=0||peer!=null&&!SquadNet.VisibleTo(peer,s.Vehicle)||
               s.Engagement!=null||UrbanShelter.IsApproaching(s)||s.ShelterApproachFeet!=null)return false;
            if(Time.time<s.SafeDropUntil||VcsTransport.Assigned(s)||s.Passage!=null)return true;
            if(!CanFollow(s))return false;
            var t=VcsSquadTactics.Find(s);
            // Target designations and spacing changes do not own navigation.
            if(t!=null&&t.Revision==s.GroundOrderRevision&&(t.Suppressing||
                t.Posture!=VcsSquadTactics.Form.Auto))return false;
            bool emplaced=false;
            foreach(var m in s.Members)
            {
                if(m==null||m.Model==null||m.Model.Dead)continue;
                if(FieldOperators.Detached(m))return false;
                if(VcsMedical.Treating(m)||VcsMedical.Dragging(m))return true;
                emplaced|=Emplacements.Deployed(s,m,s.WalkingSpeed);
            }
            // Leave a stationary gun ready for the first trigger press. Only
            // the player deliberately walking away can activate this later.
            if(!walking&&emplaced&&!s.HasDestination&&MapRoutes.Count(s)==0)return true;
            Begin(p,peer,s,lead);
            return false;
        }

        internal static void Released(Squad s,uint token)
        {
            if(!s||!s.Server)return;
            int i=Find(s);
            if(i<0||orders[i].Token!=token)return;
            // A lease may transfer twice before Tick. Restore first, so the
            // replacement never snapshots the temporary approach as a route.
            var o=orders[i];
            o.Peer=null; // no report to a disconnected or superseded owner
            End(i,MissionManager.IsRunning&&NetworkManagerNuclearOption.IsLoaded&&Current(o));
        }

        static void Begin(Player p,INetworkPlayer peer,Squad s,int lead)
        {
            VcsLink.CancelFollowOnMove(s);
            var o=new Order
            {
                Squad=s,Player=p,Peer=peer,Token=VcsLink.Assignment(s),Revision=s.GroundOrderRevision,Leader=lead,
                Faction=s.Vehicle.NetworkHQ,Owner=s.CommandOwner,
                Queue=MapRoutes.Pending(s),Destination=s.Destination,Walking=s.HasDestination||s.BlockedRetryAt>0,
                Manual=s.ManualDestination,Autonomous=s.AutonomousObjectives,Paused=s.EditorRoutePaused,Hold=s.EditorHold,
                HasObjective=s.HasPendingObjective,Objective=s.PendingObjective,Rescue=s.AutoRescue,
                HasManual=s.HasPendingManualOrder,ManualPoint=s.PendingManualDestination
            };
            NavigationPolicy.Hold(s,false);
            VcsSquadTactics.ClearPostsForFollow(s);
            orders.Add(o);
            Send(o,true);
        }

        // A queued formation leg belongs after the saved route, never after
        // the transient approach to a moving soldier. Check capacity before
        // ending follow so a full queue cannot discard the current order.
        internal static GlobalPosition QueueOrigin(Squad s)
        {
            int i=Find(s);
            var held=i>=0&&!orders[i].Exiting&&Current(orders[i])?orders[i]:null;
            var path=held?.Queue??MapRoutes.Pending(s);
            if(path.Length>0)return path[path.Length-1];
            if(held!=null&&held.Walking)return held.Destination;
            return held==null&&s.HasDestination?s.Destination:s.transform.position.ToGlobalPosition();
        }
        internal static bool ResumeForQueue(Squad s)
        {
            int i=Find(s);
            if(i<0||orders[i].Exiting||!Current(orders[i]))return true;
            if(orders[i].Queue.Length>=16)return false;
            End(i,true);
            return true;
        }

        // A later order from the tactical map, a pickup or a change of command
        // takes precedence. Never overwrite it with the previously saved route.
        internal static void EndForTask(Squad s)
        {
            if(!s||!s.Server)return;
            VcsLink.CancelFollowOnMove(s);
            int i=Find(s);
            if(i>=0)End(i,false);
        }

        // A specific task supersedes movement. Never restore the old route on
        // top of a new crew assignment, build site or evacuation flight.
        internal static bool TaskAvailable(Squad s)=>Ground(s)&&!SFRescue.Owns(s)&&
            s.Passage==null&&s.ShelterSlots==null&&(!Motorbikes.Riding(s)||VcsMotorcycle.Assigned(s));

        internal static bool HoldForTask(Squad s)
        {
            if(!TaskAvailable(s))return false;
            bool moving=Find(s)>=0||s.HasDestination||s.BlockedRetryAt>0||
                s.HasPendingManualOrder||s.HasPendingObjective||MapRoutes.Count(s)>0||
                s.AutonomousObjectives||!s.EditorRoutePaused;
            EndForTask(s);
            // A second setup request must not clear an already active mission.
            if(moving)NavigationPolicy.Hold(s);
            return true;
        }

        static bool Current(Order o)
        {
            var s=o.Squad;
            if(o.Exiting)return Exiting(s,o.Leader)&&s.GroundOrderRevision==o.Revision&&
                s.Vehicle.NetworkHQ==o.Faction&&s.CommandOwner==o.Owner&&s.HasPendingManualOrder==o.HasManual&&
                (!o.HasManual||s.PendingManualDestination==o.ManualPoint);
            return TaskAvailable(s)&&s.GroundOrderRevision==o.Revision&&MapRoutes.Count(s)==0&&
                s.Engagement==null&&s.ChargeOrder==null&&!s.Vehicle.IsSlung()&&
                !s.HasPendingManualOrder&&!s.AutonomousObjectives&&s.EditorRoutePaused&&
                !MortarOrders.HasMission(s)&&s.Vehicle.NetworkHQ==o.Faction&&s.CommandOwner==o.Owner;
        }
        static bool End(int i,bool restore)
        {
            var o=orders[i];
            orders.RemoveAt(i);
            StopPace(o.Squad);
            Send(o,false);
            if(!restore||o.Exiting)return false;
            var s=o.Squad;
            NavigationPolicy.Hold(s,false);
            if(o.Queue.Length>0)MapRoutes.Restore(s,o.Queue);
            else if(o.Walking)
                GroundMovement.SetDestination(s,o.Destination,o.Manual,boardingApproach:true);
            s.AutonomousObjectives=o.Autonomous;
            s.EditorHold=o.Hold;s.EditorRoutePaused=o.Paused;
            if(o.HasManual)NavigationPolicy.RememberManual(s,o.ManualPoint);
            if(o.HasObjective)NavigationPolicy.RememberObjective(s,o.Objective);
            if(o.Rescue)SFRescue.Set(s,true);
            SquadNet.Dirty=true;
            return s.HasDestination||s.HasPendingManualOrder||s.AutonomousObjectives;
        }

        internal static void Tick()
        {
            if(mirror!=0&&(!VcsLink.Local||VcsLink.Assignment(VcsLink.Local)!=mirror))mirror=0;
            for(int i=orders.Count-1;i>=0;--i)
            {
                var o=orders[i];var s=o.Squad;
                if(!Current(o)){End(i,false);continue;}
                if(o.Token!=VcsLink.Assignment(s)||!VcsLink.Controls(o.Player,s)||
                    !VcsLink.Active(s,o.Leader)||!VcsRules.Eligible(s,o.Leader))
                {End(i,true);continue;}
                if(o.Exiting||Time.time<o.Next)continue;
                o.Next=Time.time+.22f;
                Vector3 target=VcsLink.MemberFeet(s,o.Leader);
                var gap=ParaFlight.Horizontal(target-s.transform.position);
                SetPace(s,s,o.Leader,gap.magnitude);
                // Keep a small gap. Use hysteresis and only retarget after real
                // movement so local obstacle detours get time to complete.
                if(gap.sqrMagnitude<2.1f*2.1f)
                {
                    if(s.HasDestination||s.BlockedRetryAt>0)NavigationPolicy.Hold(s,false);
                    continue;
                }
                if(!s.HasDestination&&gap.sqrMagnitude<4.2f*4.2f)continue;
                if((s.HasDestination||s.BlockedRetryAt>0)&&
                   ParaFlight.Horizontal(target-s.Destination.ToLocalPosition()).sqrMagnitude<2.4f*2.4f)continue;
                // The native temporary approach flag preserves the editor route
                // and order revision, unlike a new permanent player waypoint.
                Approach(s,target.ToGlobalPosition());
            }
        }
        internal static void Clear()
        {
            if(MissionManager.IsRunning&&NetworkManagerNuclearOption.IsLoaded)
                for(int i=orders.Count-1;i>=0;--i)End(i,Current(orders[i]));
            orders.Clear();mirror=0;tempo.Clear();
        }
    }

    internal static partial class VcsSquadTactics
    {
        internal static void ClearPostsForFollow(Squad s)
        {
            var t=Find(s);
            if(t==null||t.Posture==Form.Auto&&t.Posts==null)return;
            // Do not send returning members back to their last cover slots
            // whenever the caller stops. Keep an explicit spacing preference.
            t.Posture=Form.Auto;t.Formation=t.Disperse?Form.Spread:Form.Auto;
            t.Posts=null;t.Poses=null;t.WaitingForWalkers=false;t.Returning=0;
            t.NextProbe=t.NextPosture=t.NextSync=0;
            if(t.Low!=0){t.Low=0;CombatProne.Apply(s,s.Combat.ProneMask);}
        }
    }
}
