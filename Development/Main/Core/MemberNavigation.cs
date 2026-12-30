using System;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One writer for each grounded member's WORLD position. The native GroundVehicle
    // remains a squad command/identity proxy; it no longer instantly rotates every
    // soldier through an obstacle when its root changes heading.
    //
    // Deployment, boarding, parachuting and rope descent retain sole ownership of
    // their member transforms until SetMode(Ground) transfers them here.
    internal static class MemberNavigation
    {
        private static readonly float[] AvoidanceAngles={0f,35f,-35f,70f,-70f,102f,-102f};
        internal enum Motion : byte { Hold, Follow, CompactRecovery, AwaitRoute }
        // A short, origin-stable record of where this squad actually walked.
        // Old footprints are hints only. Revalidate each stretch in case a
        // vehicle or a wreck has moved into it since the first walker passed.
        internal sealed class Trail
        {
            private readonly GlobalPosition[] points=new GlobalPosition[256];
            private int written,valid;
            internal DoorTraffic Passage;
            private int checkPassage;
            internal void Record(GlobalPosition point,Unit owner=null)
            {
                if(valid>0)
                {
                    float d=ParaFlight.Horizontal(point-points[(written-1)%points.Length]).sqrMagnitude;
                    if(d<.60f*.60f)return;
                    if(d>10f*10f){valid=0;Passage=null;checkPassage=0;}
                    else if(owner!=null)
                    {
                        var heading=ParaFlight.Horizontal(point-points[(written-1)%points.Length]).normalized;
                        var foot=point.ToLocalPosition();
                        if(written%3==1)StreetCorners.Preview(owner,foot,heading,written%2==1?.72f:-.72f);
                        if(written>=checkPassage&&(Passage==null||!Passage.Covers(foot,heading)))
                        {
                            var found=DoorTraffic.Passage(owner,foot,heading);
                            if(found!=null)Passage=found;
                            checkPassage=written+2;
                        }
                    }
                }
                points[written++%points.Length]=point;
                valid=Math.Min(valid+1,points.Length);
            }

            // The squad trail is a centreline. Several walkers can converge
            // on its first visible point at the end of the same wall. Check
            // both legs of a wider turn before sending another person there.
            // Reuse the pre-step snapshots and honour already chosen goals.
            internal static bool Crowded(Squad squad,State walker,Vector3 start,Vector3 end,float gap)
            {
                var span=ParaFlight.Horizontal(end-start);
                float sq=Mathf.Max(.001f,span.sqrMagnitude);
                for(int i=0;i<squad.MemberMotion.Length;i++)
                {
                    var other=squad.MemberMotion[i];
                    if(other==null||other==walker||!other.Stride.Active)continue;
                    var d=other.Stride.Foot-start;
                    if(Mathf.Abs(d.y)>.9f)continue;
                    d.y=0f;
                    float t=Vector3.Dot(span,d)/sq;
                    if(t>0f&&(d-Mathf.Min(1f,t)*span).sqrMagnitude<gap*gap)return true;
                    if(other.TrailUntil>Time.time&&
                        (other.TrailGoal.ToLocalPosition()-end).sqrMagnitude<gap*gap)return true;
                }
                return false;
            }

            private Vector3 OutsideBend(Squad squad,State walker,Vector3 start,Vector3 corner,int j)
            {
                if(!squad.HasDestination||j+2>=written||
                   !Crowded(squad,walker,start,corner,.83f))return corner;
                var after=points[Math.Min(written-1,j+4)%points.Length].ToLocalPosition();
                var onward=ParaFlight.Horizontal(after-corner);
                if(onward.sqrMagnitude<1f)return corner;
                onward.Normalize();
                // Only open out when the solid corner really blocks the direct
                // chord. Doors and gates continue to use their normal queue.
                if(WalkSurface.Segment(start,after,squad.Vehicle,null))return corner;
                var outward=Vector3.Cross(Vector3.up,onward);
                if(Vector3.Dot(corner-start,outward)<0f)outward=-outward;
                for(int pass=0;pass<2;pass++)
                {
                    var wide=corner+outward*(pass==0?1.06f:1.88f);
                    if(Crowded(squad,walker,start,wide,.59f)||
                        !StreetSpacing.ClearOfGroups(squad,start,wide,.58f)||
                        !WalkSurface.Segment(start,wide,squad.Vehicle,null)||
                        !WalkSurface.Segment(wide,after,squad.Vehicle,null)||
                        !WalkSurface.Step(start,wide,squad.Vehicle,null,0f,out var floor)||
                        !WalkSurface.Step(floor,after,squad.Vehicle,null,0f,out var back)||
                        Mathf.Abs(back.y-after.y)>.4f)continue;
                    return floor;
                }
                return corner;
            }

            // Stay in a proven passage once queued into it. Otherwise every
            // successful step immediately pulls a walker back toward a slot on
            // the wrong side of the door. Test the stored path against live geometry.
            internal bool Next(Squad squad,State walker,Vector3 start,Vector3 desired)
            {
                if(valid<2 || Time.time<walker.NextTrailCheck)return false;
                walker.NextTrailCheck=Time.time+.34f;
                int probes=0;
                int lower=Math.Max(written-valid,walker.TrailCursor);
                var toward=ParaFlight.Horizontal(desired-start).normalized;
                // The newest footprint may be behind a flanking member. Do
                // not turn back for it if the street ahead is still walkable.
                var forward=ParaFlight.Horizontal(points[(written-1)%points.Length]-
                    points[(written-2)%points.Length]).normalized;
                bool canPass=false,checkedAhead=false;
                for(int j=written-1;j>=lower;j--)
                {
                    var p=points[j%points.Length].ToLocalPosition();
                    var delta=ParaFlight.Horizontal(p-start);
                    if(delta.sqrMagnitude>7f*7f || delta.sqrMagnitude<.35f*.35f ||
                        Mathf.Abs(p.y-start.y)>3f || Vector3.Dot(delta,toward)<-1.6f)continue;
                    if(Vector3.Dot(delta,forward)<-.15f&&squad.HasDestination&&
                        walker.BlockedSince<=0f&&walker.ObstructedUntil<=Time.time)
                    {
                        if(!checkedAhead)
                        {
                            checkedAhead=true;
                            canPass=WalkSurface.Step(start,start+forward*1.35f,squad.Vehicle,null,0f,out _);
                        }
                        if(canPass)continue;
                    }
                    if(++probes>9)break;
                    if(!WalkSurface.Step(start,p,squad.Vehicle,null,0f,out var floor) ||
                        Mathf.Abs(floor.y-p.y)>1f)continue;
                    walker.TrailCursor=j+1;
                    walker.TrailUntil=Time.time+3f;
                    walker.ColumnUntil=Time.time+3.5f;
                    walker.TrailGoal=OutsideBend(squad,walker,start,floor,j).ToGlobalPosition();
                    walker.BlockedSince=0;
                    walker.CheckProgressAt=0;
                    return true;
                }
                return false;
            }
        }

        internal sealed class State
        {
            internal Vector3 World; // Frame-local value; refreshed from the origin-stable global coordinate.
            // Render position is interpolated between successive authoritative fixed-step footprints.
            internal GlobalPosition GlobalWorld, PreviousGlobalWorld, LastGoal;
            internal LocalPaths.Query Route;
            internal int RouteIndex,RouteFailures;
            internal float NextStep, LastStep, BlockedSince, LastMoved, LastWarning, Speed, RouteRetryAt, FarSince;
            // The acceleration integrator is independent of the quantized
            // distance used by animation, cover and interaction checks.
            internal float DriveSpeed;
            internal float Phase, PreviousPhase, NextSupport;
            internal GlobalPosition ProgressOrigin;
            internal float CheckProgressAt, ObstructedUntil, BestProgressAt;
            internal GlobalPosition ProgressTarget;
            internal float BestError;
            internal bool YieldSlot, CatchingUp, TightArrival, CompactArrival;
            internal WalkerClearance Escape;
            internal float NextShortcut, NextTrailCheck, TrailUntil, ColumnUntil, ProbeJoin;
            internal int TrailCursor;
            internal GlobalPosition TrailGoal;
            internal float RecoveryDue, ClosestGap;
            internal int WaitStamp;
            internal float RestUntil, NextObstacleCheck;
            internal void WaitForOpening(Squad squad, float interval)
            {
                if(Route!=null)Route.Cancelled=true;
                Route=null;
                Speed=0f;
                Motion=Motion.AwaitRoute;
                WaitStamp=RouteObstacleStamp.Read(GlobalWorld.ToLocalPosition(),squad.Vehicle);
                RestUntil=Time.time+interval;
                NextObstacleCheck=Time.time+.45f;
                RouteRetryAt=0f;
                TrailUntil=0f;
            }
            internal bool Waiting(Squad squad)
            {
                if(RestUntil<=Time.time)return false;
                if(Time.time>=NextObstacleCheck)
                {
                    NextObstacleCheck=Time.time+.55f;
                    if(WaitStamp!=RouteObstacleStamp.Read(World,squad.Vehicle))
                    {
                        RestUntil=0f;RouteFailures=0;BlockedSince=0f;
                        return false;
                    }
                }
                return true;
            }
            internal void ClearRecovery()
            {
                Shoulder=default;
                QueueSampleAt=0f;ObstructedUntil=BestProgressAt=0f;TightArrival=false;CompactArrival=false;CatchingUp=false;RecoveryDue=0f;ClosestGap=0f;RestUntil=0f;RouteFailures=0;
            }
            internal float LastCornerAt;
            internal GlobalPosition YieldGoal;
            internal float YieldUntil, NextYield;
            internal int LastCorner;
            internal Motion Motion;
            internal bool Ready,HasSlotOffset,HasCoverGoal,JoiningAfterExit;
            internal GlobalPosition CoverGoal,CoverHome;
            internal Vector3 SlotOffset;
            internal Vector3[] OtherFeet;
            internal int OtherCount;
            internal float QueueLimit, NextNarrowCheck, NextClearMouth;
            internal GlobalPosition QueueOrigin;
            internal float QueueSampleAt;
            // Per-life diagnostic count; never used to choose a route.
            internal int ClearedQueues;
            internal DoorTraffic.Ticket Door;
            internal StrideSteering Stride;
            internal StreetShoulder Shoulder;
        }
        internal static void Reset(Squad squad)
        {
            if(squad==null||squad.Members==null)return;
            squad.WalkTrail=null;
            squad.MemberMotion=new State[squad.Members.Length];
            for(int i=0;i<squad.Members.Length;i++)
            {
                var m=squad.Members[i];if(FieldOperators.Detached(m))continue;
                Vector3 position=m==null||m.Part==null?squad.transform.position:m.Part.transform.position;
                Vector3 supported;
                if(squad.Mode==SquadMode.Ground&&m!=null&&m.Part!=null&&m.Model!=null&&!m.Model.Dead&&m.Part.hitPoints>0&&
                    WalkSurface.GroundNear(position,squad.Vehicle,null,0,.65f,.65f,out supported)&&WalkSurface.Free(supported,squad.Vehicle,null))
                {position=supported;m.Part.transform.position=position;}
                squad.MemberMotion[i]=new State
                {
                    World=position,GlobalWorld=position.ToGlobalPosition(),PreviousGlobalWorld=position.ToGlobalPosition(),
                    LastMoved=Time.time,LastStep=Time.time,Phase=i*.65f,PreviousPhase=i*.65f,Ready=true
                };
            }
        }
        internal static void Clear(Squad s)
        {
            if(s==null||s.MemberMotion==null)return;
            foreach(var state in s.MemberMotion)if(state!=null&&state.Route!=null)state.Route.Cancelled=true;
            s.MemberMotion=null;
            s.WalkTrail=null;
        }
        internal static void Wake(Squad s)
        {
            if(s==null||s.MemberMotion==null)return;
            s.WalkTrail=null;
            foreach(var state in s.MemberMotion)if(state!=null)
            {
                state.TrailCursor=0;
                state.TrailUntil=state.NextTrailCheck=state.ColumnUntil=state.ProbeJoin=0;
                if(state.Route!=null)state.Route.Cancelled=true;
                state.Route=null;state.RouteIndex=0;state.RouteRetryAt=0;
                state.BlockedSince=0;state.NextStep=0;state.FarSince=0;state.CheckProgressAt=0;state.YieldSlot=false;
                state.ClearRecovery();
                state.NextYield=state.YieldUntil=0f;
                state.Escape=default;
                state.NextClearMouth=state.QueueLimit=state.NextNarrowCheck=0;
                state.Door=default;
            }
        }
        // A single invalidated position must not reset seven other routes.
        internal static void RefreshMember(Squad s,int index)
        {
            if(s.MemberMotion==null||index<0||index>=s.MemberMotion.Length)return;
            var state=s.MemberMotion[index];
            if(state==null)return;
            if(state.Route!=null)state.Route.Cancelled=true;
            state.Route=null;state.RouteIndex=0;
            state.RouteRetryAt=state.BlockedSince=state.TrailUntil=state.NextStep=state.CheckProgressAt=0f;
            state.YieldUntil=state.QueueLimit=0f;
            state.YieldSlot=state.HasCoverGoal=false;state.Door=default;
            state.ClearRecovery();
        }
        internal static void RefreshCover(Squad squad)
        {
            if(squad.MemberMotion!=null)foreach(var state in squad.MemberMotion)
                if(state!=null)state.HasCoverGoal=false;
            Wake(squad);
        }
        internal static void Reseed(Squad s,int index,Vector3 world)
        {
            if(s==null||s.MemberMotion==null||index<0||index>=s.MemberMotion.Length)return;
            var state=s.MemberMotion[index];if(state==null)return;
            if(state.Route!=null)state.Route.Cancelled=true;
            state.Route=null;state.RouteIndex=0;
            state.World=world;state.GlobalWorld=world.ToGlobalPosition();state.PreviousGlobalWorld=state.GlobalWorld;
            state.BlockedSince=0;state.NextStep=0;state.FarSince=0;
            state.ClearRecovery();
            state.Escape=default;
            state.TrailUntil=state.NextNarrowCheck=state.NextClearMouth=state.QueueLimit=0;
            state.Stride=default;state.Door=default;
            state.LastMoved=Time.time;state.Speed=0;state.Motion=Motion.Hold;
        }
        // Run before emergency root correction: a rebased Unity transform may
        // temporarily disagree with a soldier's stable global footprint.
        // Repair the presentation position rather than dragging the whole
        // native squad controller across the map to follow stale visuals.
        internal static bool ReconcileOrigin(Squad squad)
        {
            if(squad==null||squad.MemberMotion==null||squad.Members==null)return false;
            int repaired=0;
            for(int i=0;i<squad.Members.Length&&i<squad.MemberMotion.Length;i++)
            {
                var m=squad.Members[i];if(FieldOperators.Detached(m))continue;var state=squad.MemberMotion[i];
                if(m==null||m.Part==null||m.Model==null||m.Model.Dead||m.Part.hitPoints<=0||state==null)continue;
                Vector3 expected=state.GlobalWorld.ToLocalPosition();
                if((m.Part.transform.position-expected).sqrMagnitude<64f*64f)continue;
                state.World=expected;state.PreviousGlobalWorld=state.GlobalWorld;
                m.Part.transform.position=expected;
                repaired++;
            }
            if(repaired>0)
                InfantryDiagnostics.Event("member_origin_reconciled",squad,"members="+repaired);
            return repaired>0;
        }
        // Reaching a movement destination ends the proxy order only.
        // Leave HOLD, fresh dismounts and cover footprints in peace.
        // After a local detour the leader can arrive several strides ahead.
        // Keep the 3.5 m regroup footprint plus one stride of room, instead
        // of parking followers in the opening as soon as the leader stops.
        private const float CompactJoin=4.25f;
        // A follower used to renew the single-file timer at every breadcrumb,
        // even on open pavement. Rejoin a moving slot only once its path is
        // supported and there is room for a second person beside the trail.
        // Narrow doors and dedicated traffic reservations retain priority.
        private static bool CanLeaveColumn(Squad squad,Vector3 start,Vector3 slot,Vector3 advance)
        {
            var owner=squad.Vehicle;
            var span=ParaFlight.Horizontal(slot-start);
            if(span.sqrMagnitude>16f*16f||!WalkSurface.Segment(start,slot,owner,null))return false;
            var heading=advance.sqrMagnitude>.000001f?advance.normalized:span.normalized;
            if(heading.sqrMagnitude<.5f)return false;
            var side=Vector3.Cross(Vector3.up,heading);
            if(Vector3.Dot(span,side)<0)side=-side;
            var ahead=start+heading*1.35f;
            if(!WalkSurface.Step(start,ahead+side*1.05f,owner,null,0f,out _)&&
               !WalkSurface.Step(start,ahead-side*1.05f,owner,null,0f,out _))return false;
            return WalkSurface.Step(start,slot,owner,null,0f,out var floor)&&Mathf.Abs(floor.y-slot.y)<.8f;
        }
        private static bool ThroughGap(Vector3 p,Vector3 center,Unit owner)
        {
            var side=Vector3.Cross(Vector3.up,center-p).normalized*.6f;
            return !WalkSurface.Segment(p-side,center-side,owner,null)||
                !WalkSurface.Segment(p+side,center+side,owner,null);
        }
        // The proxy can stop just beyond the end of a wall. Even within
        // normal regroup distance a settled walker can plug the only exit.
        // Continue to the wider end if there is another walker behind us.
        // When the order itself ends inside a passage, allow a single file
        // to settle instead of forcing everyone onto the same spot.
        private static bool InExit(Squad squad,State walker,Vector3 p,Vector3 center,float distanceSq)
        {
            if(walker.Door.InPassage)return true;
            if(distanceSq>1.8f*1.8f)return ThroughGap(p,center,squad.Vehicle);
            if(distanceSq<.56f*.56f)return false;
            var forward=ParaFlight.Horizontal(center-p).normalized;
            var side=Vector3.Cross(Vector3.up,forward)*.72f;
            foreach(var peer in squad.MemberMotion)
            {
                if(peer==null||peer==walker||!peer.CatchingUp)continue;
                var d=peer.GlobalWorld.ToLocalPosition()-p;
                if(Mathf.Abs(d.y)>.9f||Vector3.Dot(d,forward)>-.12f||
                   Mathf.Abs(Vector3.Dot(d,side))>.52f)continue;
                bool Room(Vector3 at)=>WalkSurface.Step(at,at+side,squad.Vehicle,null,0f,out _)||
                    WalkSurface.Step(at,at-side,squad.Vehicle,null,0f,out _);
                return !Room(p)&&Room(center);
            }
            return false;
        }
        internal static void FinishWalk(Squad s)
        {
            if(s.MemberMotion==null || s.BikeRiding || s.Combat.WalkingToCover)return;
            var center=s.transform.position;
            for(int i=0;i<s.MemberMotion.Length;i++)
            {
                var m=s.MemberMotion[i];
                if(m==null||s.Members[i].Part.hitPoints<=0||FieldOperators.Detached(s.Members[i]))continue;
                var p=m.GlobalWorld.ToLocalPosition();
                float gap=ParaFlight.Horizontal(center-p).sqrMagnitude;
                m.CompactArrival=s.LocalPath!=null||m.TrailUntil>Time.time||m.ColumnUntil>Time.time;
                m.TightArrival=gap<=10f*10f&&InExit(s,m,p,center,gap);
                m.CatchingUp=m.TightArrival || gap>(m.CompactArrival?CompactJoin*CompactJoin:6f*6f) ||
                    !WalkSurface.Step(p,center,s.Vehicle,null,0f,out _);
                m.ProbeJoin=0f;
            }
        }
        internal static void AfterExit(Squad squad,bool airborne=false)
        {
            if(!squad.Server||squad.MemberMotion==null)return;
            float radius=airborne?Plugin.RegroupCohesionRadius.Value:0f;
            for(int i=0;i<squad.MemberMotion.Length;i++)
            {
                var state=squad.MemberMotion[i];
                if(state==null||squad.Members[i].Part.hitPoints<=0||Dismount.OwnsFeet(squad,i))continue;
                var gap=ParaFlight.Horizontal(state.GlobalWorld.ToLocalPosition()-squad.transform.position);
                if(gap.sqrMagnitude<=36f)continue;
                // Ground exits hold their actual positions. An unusually
                // distant parachutist walks in without pausing the squad.
                state.CatchingUp=squad.HasDestination||airborne&&gap.sqrMagnitude>radius*radius;
                state.JoiningAfterExit=true;
            }
        }
        internal static bool NeedsGroupWait(Squad squad)
        {
            if(squad.MemberMotion==null)return false;
            var center=squad.transform.position;
            bool waiting=false;
            for(int i=0;i<squad.Members.Length;i++)
            {
                var member=squad.Members[i];if(FieldOperators.Detached(member))continue;var state=squad.MemberMotion[i];
                if(member.Part.hitPoints<=0||member.Model.Dead||state==null)continue;
                var delta=state.GlobalWorld.ToLocalPosition()-center;delta.y=0;
                if(state.JoiningAfterExit)
                {
                    // A long parachute line is expected. Let the deployed
                    // section act on orders while the rear file catches up.
                    if(delta.sqrMagnitude>12f*12f)continue;
                    state.JoiningAfterExit=false;
                }
                if(delta.sqrMagnitude>28f*28f || delta.sqrMagnitude>14f*14f &&
                   (state.Route!=null || state.BlockedSince>0f && Time.time-state.BlockedSince>.55f))
                {
                    // BlockedSince resets during world-origin rebases; retain
                    // this independent separation timer across those frames.
                    if(state.FarSince<=0)state.FarSince=Time.time;
                    if(Time.time-state.FarSince>=15f)
                    {
                        if(Time.time-state.LastWarning>12f)
                        {state.LastWarning=Time.time;InfantryDiagnostics.Event("group_wait_expired",squad,"member="+i+" separation_m="+Mathf.Sqrt(delta.sqrMagnitude).ToString("F1"));}
                        continue;
                    }
                    waiting=true;
                }
                else if(delta.sqrMagnitude<12f*12f)state.FarSince=0f;
            }
            return waiting;
        }
        internal static bool Stalled(Squad squad,int index)
        {
            if(squad==null||squad.MemberMotion==null||index<0||index>=squad.MemberMotion.Length)return false;
            var state=squad.MemberMotion[index];
            return state!=null&&state.BlockedSince>0&&Time.time-state.BlockedSince>=4f;
        }
        internal static int StalledCount(Squad squad)
        {
            int count=0;
            if(squad==null||squad.MemberMotion==null)return 0;
            for(int i=0;i<squad.MemberMotion.Length;i++)if(Stalled(squad,i))count++;
            return count;
        }
        internal static float Speed(Squad squad,int index)
        {
            return squad!=null&&squad.MemberMotion!=null&&index>=0&&index<squad.MemberMotion.Length&&
                   squad.MemberMotion[index]!=null?squad.MemberMotion[index].Speed:0f;
        }
        // Each squad receives different stable slots; gentle sine-wave drift makes
        // these slots evolve on a 15-30 second scale instead of jumping around.
        // Deterministic hashes avoid System.Random allocations and retain the
        // same individual pattern for a given squad ID on both peers.
        private static float Hash01(uint key)
        {
            unchecked
            {
                key^=key>>16;key*=0x7feb352du;
                key^=key>>15;key*=0x846ca68bu;key^=key>>16;
                return (key&0xffffffu)/16777215f;
            }
        }
        private static uint Seed(Squad squad,int index,uint salt)
        {
            unchecked {return ((uint)squad.Vehicle.persistentID.Id*2654435761u)^((uint)(index+1)*2246822519u)^salt;}
        }
        internal static Vector3 FormationOffset(Squad squad,int index)
        {
            if(Plugin.OrganicFormations==null||!Plugin.OrganicFormations.Value||
               Plugin.FormationVariation==null||Plugin.FormationVariation.Value<=0||
               !squad.HasDestination)return Vector3.zero;
            float a=Hash01(Seed(squad,index,0x17ab23u))*6.2831853f;
            float b=Hash01(Seed(squad,index,0xabc013u))*6.2831853f;
            float lateral=(Hash01(Seed(squad,index,0x71fa91u))*2f-1f)*.75f+
                Mathf.Sin(Time.time*.27f+a)*.25f;
            float fore=(Hash01(Seed(squad,index,0x3392a0u))*2f-1f)*.65f+
                Mathf.Sin(Time.time*.19f+b)*.23f;
            return new Vector3(lateral,0,fore)*Plugin.FormationVariation.Value;
        }
        internal static Vector3 FormationTarget(Squad squad,int index,float scale)
        {
            if(squad.DroneTeam!=null)
                return squad.DroneTeam.SettingUp?squad.DroneTeam.WorkStation(index):squad.transform.TransformPoint(DroneRailArt.CarrySlot(index));
            // Organic drift is applied only to ground motion; air-drop
            // assembly, cabin exits, and native model positions are unchanged.
            return squad.transform.TransformPoint(
                (Catalog.Formation(index,squad.Members.Length)+FormationOffset(squad,index))*scale);
        }
        private static float PaceMultiplier(Squad squad,int index)
        {
            if(Plugin.OrganicFormations==null||!Plugin.OrganicFormations.Value||
               Plugin.IndividualPaceVariation==null)return 1f;
            float amount=Plugin.IndividualPaceVariation.Value;
            return 1f+(Hash01(Seed(squad,index,0x490bfd12u))*2f-1f)*amount;
        }
        internal static float AnimationPhase(Squad squad,int index)
        {
            if(squad==null||squad.MemberMotion==null||index<0||index>=squad.MemberMotion.Length||
               squad.MemberMotion[index]==null)return 0f;
            var state=squad.MemberMotion[index];
            float alpha=squad.Server?Mathf.Clamp01((Time.time-Time.fixedTime)/
                Mathf.Max(.001f,Time.fixedDeltaTime)):1f;
            return Mathf.Lerp(state.PreviousPhase,state.Phase,alpha);
        }
        // Present positions between physics steps without mutating GlobalWorld.
        // Otherwise a 50 Hz transform jump rendered at 100+ fps looks jittery.
        internal static void Present(Squad squad)
        {
            if (GameManager.gameState == GameState.Editor) return;
            if(squad==null||squad.Mode!=SquadMode.Ground||(!squad.HasDestination&&!UrbanShelter.IsApproaching(squad)&&
               squad.Combat.CoverFeet==null&&squad.Combat.CoverOffset.sqrMagnitude<.01f)||
               squad.MemberMotion==null||squad.Members==null)return;
            float alpha=Mathf.Clamp01((Time.time-Time.fixedTime)/Mathf.Max(.001f,Time.fixedDeltaTime));
            for(int i=0;i<squad.Members.Length&&i<squad.MemberMotion.Length;i++)
            {
                var member=squad.Members[i];if(FieldOperators.Detached(member))continue;var state=squad.MemberMotion[i];
                if(member==null||member.Part==null||member.Model==null||member.Model.Dead||
                   member.Part.hitPoints<=0||state==null)continue;
                var previous=state.PreviousGlobalWorld.ToLocalPosition();var current=state.GlobalWorld.ToLocalPosition();
                var rendered=Vector3.Lerp(previous,current,alpha);
                // Both endpoints already have physical support. On a rising
                // curb keep boots above the new surface without per-frame rays.
                if(current.y>previous.y)rendered.y=current.y;
                member.Part.transform.position=rendered;
            }
        }
        private static bool BlocksNeighbor(Squad squad,int index,Vector3 start,Vector3 candidate)
        {
            if(StreetSpacing.Blocks(squad.MemberMotion[index],start,candidate))return true;
            for(int i=0;i<squad.Members.Length;i++)
            {
                var peer=squad.Members[i];
                var other=squad.MemberMotion[i];
                if(i==index||other==null||peer.Part.hitPoints<=0||FieldOperators.Detached(peer))continue;
                var at=other.GlobalWorld.ToLocalPosition();
                if(Mathf.Abs(at.y-start.y)>.9f)continue;
                float before=ParaFlight.Horizontal(at-start).sqrMagnitude;
                float after=ParaFlight.Horizontal(at-candidate).sqrMagnitude;
                // A short queued step may squeeze shoulder-to-shoulder.
                // The walk still cannot shorten an already tight separation.
                float spacing=squad.MemberMotion[index].BlockedSince>0f?.435f:.53f;
                if(after<spacing*spacing&&after<before)return true;
            }
            return false;
        }

        // A moving queue in a doorway should pace the walker ahead. Check the
        // snapshot so being earlier in the roster does not confer priority.
        private static float QueuePace(Squad squad,int index,Vector3 start,Vector3 forward,float dt,bool marching)
        {
            float limit=float.PositiveInfinity;
            for(int j=0;j<squad.MemberMotion.Length;j++)
            {
                var other=squad.MemberMotion[j];
                if(j==index||other==null||squad.Members[j].Part.hitPoints<=0||FieldOperators.Detached(squad.Members[j]))continue;
                var d=(marching?other.Stride.Foot:other.GlobalWorld.ToLocalPosition())-start;
                if(Mathf.Abs(d.y)>.80f||d.sqrMagnitude>1.65f*1.65f)continue;
                d.y=0f;
                float depth=Vector3.Dot(forward,d);
                if(depth<.12f||d.sqrMagnitude-depth*depth>.23f)continue;
                var velocity=marching?other.Stride.Velocity:(other.GlobalWorld-other.PreviousGlobalWorld)/dt;
                float lead=Vector3.Dot(velocity,forward);
                if(lead>.06f)limit=Mathf.Min(limit,Mathf.Max(.12f,lead+(depth-.83f)*3.2f));
            }
            return limit;
        }

        // A finished formation slot can still be in the mouth of a narrow passage.
        // Let the walker at the back ask the *front* walker to continue a few steps.
        // Retain ordinary capsule and neighbour checks, including during the yield.
        private static bool ClearMouth(Squad squad,int index,State waiting,Vector3 start,Vector3 center)
        {
            if(Time.time<waiting.NextClearMouth)return false;
            waiting.NextClearMouth=Time.time+.32f;
            Vector3 axis=ParaFlight.Horizontal(center-start);
            if(axis.sqrMagnitude<(waiting.TightArrival?.56f*.56f:2.8f)||axis.sqrMagnitude>100f)return false;
            float range=axis.magnitude;
            axis/=range;
            bool crowded=false;
            // If the immediate neighbour is boxed in too, let a settled
            // walker in the same file take the next free step toward the
            // destination. Space then opens up from the front of the file.
            for(int row=0;row<(crowded?2:1);row++)
            for(int j=0;j<squad.Members.Length;j++)
            {
                if(j==index)continue;
                var member=squad.Members[j];var other=squad.MemberMotion[j];
                if(other==null||member.Part.hitPoints<=0||FieldOperators.Detached(member)||
                    other.YieldUntil>Time.time||other.Speed>.22f)continue;
                var p=other.GlobalWorld.ToLocalPosition();
                var delta=p-start;
                if(Mathf.Abs(delta.y)>.75f)continue;
                delta.y=0f;
                float ahead=Vector3.Dot(axis,delta);
                if(ahead<.12f||delta.sqrMagnitude-ahead*ahead>.46f)continue;
                if(row==0)
                {
                    if(ahead>1.8f)continue;
                    crowded=true;
                }
                else if(ahead<=1.8f||ahead>range-.42f||other.CatchingUp||
                        !WalkSurface.Segment(start,p,squad.Vehicle,null))continue;
                // At a long exit the next soldier can be boxed in by a
                // second settled soldier. Allow a short shuffle, or a wider
                // sidestep once outside, without relaxing body clearance.
                for(int k=-2;k<(waiting.TightArrival?18:7);k++)
                {
                    int arc=k%9;
                    float angle=((arc+1)/2)*21f*((arc+j)%2==0?1f:-1f);
                    // Inside a sub-metre gap the two walkers can be touching
                    // opposite walls. The follower's bearing can point into
                    // the front walker's wall, so try its own bearing first.
                    var step=k<0?Vector3.ClampMagnitude(ParaFlight.Horizontal(center-p),k==-2?1.35f:.66f):
                        Quaternion.AngleAxis(angle,Vector3.up)*axis*(k<9?1.35f:.66f);
                    if(step.sqrMagnitude<.21f*.21f)continue;
                    if(row==1&&ParaFlight.Horizontal(center-(p+step)).sqrMagnitude>=
                       ParaFlight.Horizontal(center-p).sqrMagnitude-.06f)continue;
                    if(BlocksNeighbor(squad,j,p,p+step*.23f)||BlocksNeighbor(squad,j,p,p+step*.62f)||
                        BlocksNeighbor(squad,j,p,p+step)||!WalkSurface.Step(p,p+step,squad.Vehicle,null,0f,out var floor))continue;
                    if(other.Route!=null)other.Route.Cancelled=true;
                    other.Route=null;other.TrailUntil=0;other.RestUntil=0;
                    other.YieldGoal=floor.ToGlobalPosition();other.YieldUntil=Time.time+1.15f;
                    other.CatchingUp=true;other.ProbeJoin=other.YieldUntil;
                    other.NextYield=Time.time+1.5f;
                    return true;
                }
            }
            return false;
        }

        // Several walkers can converge on a turn and keep trading centimetres.
        // Each tiny accepted step resets BlockedSince, and a fresh trail point
        // resets the ordinary path clock. Sample actual travel separately while
        // following a moving formation. A tight door keeps its own queue.
        private static bool ClearMovingQueue(Squad squad,int index,State m,Vector3 start,Vector3 center)
        {
            if(Time.time<m.QueueSampleAt)return false;
            bool waiting=m.QueueSampleAt>0f&&Time.time-m.QueueSampleAt<.15f&&
                ParaFlight.Horizontal(m.GlobalWorld-m.QueueOrigin).sqrMagnitude<.24f*.24f;
            m.QueueOrigin=m.GlobalWorld;
            m.QueueSampleAt=Time.time+.52f+index%4*.035f;
            if(!waiting||Time.time<m.NextYield)return false;

            bool tight=false;
            for(int j=0;j<squad.MemberMotion.Length;j++)
            {
                var other=squad.MemberMotion[j];
                if(j==index||other==null||!other.Stride.Active)continue;
                var d=other.Stride.Foot-start;
                if(Mathf.Abs(d.y)>.9f)continue;
                d.y=0f;
                if(d.sqrMagnitude<1.6f*1.6f&&other.YieldUntil>Time.time)return false;
                if(d.sqrMagnitude<.82f*.82f)tight=true;
            }
            if(!tight)return false;
            var forward=ParaFlight.Horizontal(center-start).normalized;
            var side=Vector3.Cross(Vector3.up,forward);
            // Give the person at the front a clear onward walk. A sideways
            // shift is admissible only if there is supported ground beyond it.
            // Test the whole new lane against people, then still sweep the
            // actual stride each tick. No transform or order is changed here.
            for(int k=0;k<7;k++)
            {
                float offset=k==0?0f:k<3?.76f:1.28f;
                var first=start+forward*(k<3?1.24f:k<5?.45f:-.15f)+side*((k%2==1)?offset:-offset);
                var onward=first+forward*1.35f;
                if(Trail.Crowded(squad,m,start,first,.50f)||
                   !StreetSpacing.ClearOfGroups(squad,start,first,.55f)||
                   !WalkSurface.Step(start,first,squad.Vehicle,null,0f,out var floor)||
                   !WalkSurface.Step(floor,onward,squad.Vehicle,null,0f,out _)||
                   Trail.Crowded(squad,m,floor,onward,.50f)||
                   !StreetSpacing.ClearOfGroups(squad,floor,onward,.55f))continue;
                if(m.Route!=null)m.Route.Cancelled=true;
                m.Route=null;m.RouteIndex=0;
                m.YieldGoal=floor.ToGlobalPosition();
                m.YieldUntil=Time.time+.70f;
                m.NextYield=Time.time+1.6f;
                m.ColumnUntil=Time.time+2f;
                m.QueueSampleAt=m.BlockedSince=m.CheckProgressAt=m.TrailUntil=m.ObstructedUntil=0;
                m.ClearedQueues++;
                return true;
            }
            return false;
        }

        private static bool MakeSpace(Squad squad,int index,State m,Vector3 start,Vector3 direction)
        {
            if(Time.time<m.NextYield||m.YieldUntil>Time.time)return false;
            m.NextYield=Time.time+.45f+.04f*(index%4);
            var away=Vector3.zero;
            int adjacent=0;
            for(int j=0;j<squad.MemberMotion.Length;j++)
            {
                var other=squad.MemberMotion[j];
                if(j==index||other==null||squad.Members[j].Part.hitPoints<=0||
                   FieldOperators.Detached(squad.Members[j]))continue;
                var d=start-other.GlobalWorld.ToLocalPosition();
                if(Mathf.Abs(d.y)>.9f)continue;
                d.y=0f;
                if(d.sqrMagnitude>1.3f*1.3f)continue;
                if(other.YieldUntil>Time.time)return false;
                if(d.sqrMagnitude>.82f*.82f)continue;
                away+=d.normalized;
                adjacent++;
            }
            if(adjacent==0)return false;
            if(away.sqrMagnitude<.01f)away=-direction;
            away.Normalize();
            for(int a=0;a<9;a++)
            {
                float angle=((a+1)/2)*29f*((a&1)==0?1f:-1f);
                var delta=Quaternion.AngleAxis(angle,Vector3.up)*away*.84f;
                // Do not yield backwards through a doorway the squad already cleared.
                if(m.TightArrival&&Vector3.Dot(delta,direction)<-.15f)continue;
                if(BlocksNeighbor(squad,index,start,start+delta*.22f)||
                   BlocksNeighbor(squad,index,start,start+delta*.6f)||
                   BlocksNeighbor(squad,index,start,start+delta))continue;
                if(!WalkSurface.Step(start,start+delta,squad.Vehicle,null,0f,out var floor))continue;
                if(m.Route!=null)m.Route.Cancelled=true;
                m.Route=null;m.RouteIndex=0;
                m.YieldGoal=floor.ToGlobalPosition();
                m.YieldUntil=Time.time+.78f;
                m.NextYield=Time.time+1.6f;
                m.CheckProgressAt=m.TrailUntil=m.BlockedSince=0f;
                return true;
            }
            return false;
        }
        internal static void Tick(Squad squad,Vector3 advance=default)
        {
            if(squad==null||squad.Mode!=SquadMode.Ground||squad.Members==null||
               GameManager.gameState==GameState.Editor||Time.time<squad.SafeDropUntil)return;
            if(squad.MemberMotion==null||squad.MemberMotion.Length!=squad.Members.Length)Reset(squad);
            // An existing order stays active even if the proxy is temporarily stopped by a prop.
            bool combatHold=squad.Server?squad.Combat.PausedAdvance||squad.EngagementPause.Active:
                squad.Combat.UnderFire&&!squad.ManualDestination&&squad.WalkingSpeed<.2f;
            bool marching=squad.HasDestination&&!combatHold;
            var coverOffset=squad.Combat.CoverOffset;
            var urban=squad.ShelterApproachFeet??squad.Combat.CoverFeet;
            bool takingCover=urban!=null||coverOffset.sqrMagnitude>.01f;
            bool walking=marching&&!takingCover&&!squad.BikeRiding;
            int walkers=0;
            advance.y=0f;
            if(walking)
            {
                float tick=Mathf.Max(.001f,squad.Server?Time.fixedDeltaTime:Time.deltaTime);
                walkers=StrideSteering.Snapshot(squad,tick);
                if(squad.Server)
                {
                    if(squad.WalkTrail==null)squad.WalkTrail=new Trail();
                    squad.WalkTrail.Record(squad.transform.position.ToGlobalPosition(),squad.Vehicle);
                    // A reset of the controller position is not walking velocity.
                    if(advance.sqrMagnitude>tick*tick*7f*7f)advance=Vector3.zero;
                }
                else advance=squad.transform.forward*(squad.WalkingSpeed*tick);
            }
            float scale=squad.AdaptiveGroundFormation?squad.AdaptiveFormationScale:1f;
            for(int i=0;i<squad.Members.Length;i++)
            {
                var member=squad.Members[i];if(FieldOperators.Detached(member))continue;
                if(member==null||member.Part==null||member.Model==null||member.Model.Dead||member.Part.hitPoints<=0)continue;
                State state=squad.MemberMotion[i];
                if(state==null)continue;
                // Nuclear Option uses a shifting local world origin. Raw Vector3
                // positions become stale when the game rebases its scene. Keep
                // each soldier's authoritative footprint in GlobalPosition,
                // resolving its current local representation BEFORE any write.
                // This is essential even for idle Hold: otherwise we would
                // write a pre-rebase location back to the soldier on every tick.
                Vector3 localBefore=state.World;
                state.World=state.GlobalWorld.ToLocalPosition();
                state.PreviousGlobalWorld=state.GlobalWorld;
                state.PreviousPhase=state.Phase;
                Vector3 rebase=state.World-localBefore;
                if(rebase.sqrMagnitude>32f*32f)
                {
                    // Routes, goals and feet are GLOBAL; an origin translation
                    // must not cancel valid paths or reset blocked retry timers.
                    if(i==0)InfantryDiagnostics.Event("world_origin_rebased",squad,
                        "member_local_shift_m="+rebase.magnitude.ToString("F1"));
                }
                // A regrouped, no-order squad HOLDS its actual landed footprints.
                // Never manufacture post-airdrop walking to an ideal slot.
                // Let a trailing walker finish the last stretch after the
                // controller reaches its destination. HOLD calls Wake and clears
                // this flag. Idle squads never inherit a new movement order.
                float separation=ParaFlight.Horizontal(state.World-squad.transform.position).sqrMagnitude;
                if(marching && separation>12f*12f)state.CatchingUp=true;
                // A near miss can occur on the very frame the proxy arrives.
                // Pause an unfinished walk through the corner, then resume it
                // after the reaction. HOLD and actual cover orders still clear it.
                bool paused= combatHold || !marching && squad.Combat.UnderFire;
                if(takingCover || marching && separation<7f*7f)
                    state.CatchingUp=false;
                else if(!paused && !marching && state.CatchingUp && separation<7f*7f &&
                    Time.time>=state.ProbeJoin)
                {
                    state.ProbeJoin=Time.time+.35f;
                    // A nominal slot can sit across a wall from the squad.
                    // Don't keep aiming at a slot the walker already occupies.
                    var root=squad.transform.position;
                    bool connected=WalkSurface.Step(state.World,root,squad.Vehicle,null,0f,out var floor)&&
                        Mathf.Abs(floor.y-root.y)<.8f;
                    state.TightArrival=!connected||InExit(squad,state,state.World,root,separation);
                    if(!state.TightArrival&&separation<(state.CompactArrival?CompactJoin*CompactJoin:5f*5f))state.CatchingUp=false;
                    else if(state.Door.Gate==null&&state.Speed<.5f&&state.YieldUntil<=Time.time)
                        ClearMouth(squad,i,state,state.World,root);
                }
                bool commanded=marching||state.CatchingUp&&!paused||squad.DroneTeam!=null&&squad.DroneTeam.SettingUp;
                if(commanded||takingCover)StreetSpacing.Neighbors(squad,state,state.World);
                else state.OtherCount=0;
                if(commanded&&!takingCover&&state.Waiting(squad)&&state.YieldUntil<=Time.time)
                {
                    member.Part.transform.position=state.World;
                    continue;
                }
                bool demolition=Demolition.PlanterGoal(squad,member,out var planterGoal);
                bool flank=squad.Combat.FlankMask!=0;
                bool movingMember=takingCover&&(!flank||(squad.Combat.FlankMask&(1<<i))!=0);
                if(movingMember&&urban==null&&!state.HasCoverGoal)
                {
                    state.HasCoverGoal=true;
                    state.CoverHome=state.GlobalWorld;
                    state.CoverGoal=state.CoverHome+coverOffset;
                }
                else if(!movingMember)state.HasCoverGoal=false;
                if(takingCover&&!movingMember)
                {
                    state.Speed=0;state.Motion=Motion.Hold;
                    member.Part.transform.position=state.World;
                    continue;
                }
                if(!commanded&&!demolition&&!takingCover)
                {
                    if(state.Route!=null){state.Route.Cancelled=true;state.Route=null;}
                    if(Time.time>=state.NextSupport)
                    {
                        state.NextSupport=Time.time+4f+(i%5)*.17f;
                        state.World=WalkSurface.SupportedFeet(state.World,squad.Vehicle);
                        state.GlobalWorld=state.World.ToGlobalPosition();state.PreviousGlobalWorld=state.GlobalWorld;
                    }
                    state.Speed=0;state.Motion=Motion.Hold;state.BlockedSince=0;state.HasSlotOffset=false;
                    state.CheckProgressAt=0;state.YieldSlot=false;
                    member.Part.transform.position=state.World;
                    continue;
                }
                // The state.World value is intentionally independent of the
                // parent's transform. Thus a fast root yaw does not sweep a
                // 300-meter airdrop line through nearby walls.
                float dt=squad.Server ? Time.fixedDeltaTime : Mathf.Clamp(Time.time-state.LastStep,.01f,.04f);
                Vector3 center=squad.transform.position;
                // A sole survivor should track the route itself, not circle a
                // vacant squad's outside slot several metres behind the leader.
                Vector3 targetOffset=walking&&walkers==1?Vector3.zero:FormationTarget(squad,i,scale)-center;
                if(!marching && state.CatchingUp)targetOffset=state.TightArrival?
                    Quaternion.AngleAxis(i*360f/squad.Members.Length,Vector3.up)*Vector3.forward*1.15f:
                    Vector3.ClampMagnitude(targetOffset,3.5f);
                if (!state.HasSlotOffset)
                {
                    // Enter a marching formation from the actual footprint.
                    // Soldiers starting in a tight group must first accelerate
                    // together, without lunging across one another's path.
                    state.SlotOffset=walking&&walkers>1&&!demolition?
                        Vector3.MoveTowards(targetOffset,ParaFlight.Horizontal(state.World-center),6f):targetOffset;
                    state.HasSlotOffset=true;
                }
                else state.SlotOffset=Vector3.MoveTowards(state.SlotOffset,targetOffset,2.8f*dt);
                Vector3 desired=demolition?planterGoal:urban!=null?urban[i].ToLocalPosition():takingCover?(squad.Combat.Returning?state.CoverHome:state.CoverGoal).ToLocalPosition():center+state.SlotOffset;
                if(!marching&&state.CatchingUp&&!demolition&&!takingCover&&state.TightArrival)
                    desired=center;
                bool yielding=commanded&&!takingCover&&!demolition&&state.YieldUntil>Time.time;
                if(yielding)desired=state.YieldGoal.ToLocalPosition();
                Vector3 start=state.World, diff=desired-start;diff.y=0;
                float slotError=diff.magnitude;
                // Tight turns around a hull can produce lots of tiny successful steps
                // without getting anywhere. Measure actual progress in world space.
                bool stalled=false;
                if(Time.time>=state.CheckProgressAt)
                {
                    stalled=state.CheckProgressAt>0f && slotError>.55f &&
                        ParaFlight.Horizontal(state.GlobalWorld-state.ProgressOrigin).sqrMagnitude<.09f;
                    // A lateral shuffle can log movement every tick despite
                    // never gaining ground. Compare against a fixed target for
                    // several samples, then latch the request until its turn
                    // in the shared queue instead of dropping a one-frame flag.
                    if(state.Route==null&&!yielding&&slotError>.55f&&state.TrailUntil<=Time.time)
                    {
                        // A walker can pass the previous slot while keeping a
                        // constant stride behind a moving formation. Compare
                        // both samples against the same *current* goal before
                        // treating distance from the old spot as a stall.
                        var past=state.ProgressOrigin.ToLocalPosition();
                        float gain=ParaFlight.Horizontal(desired-past).magnitude-slotError;
                        bool following=walking&&!demolition&&
                            (gain>.32f||slotError<2.5f&&advance.sqrMagnitude>.000001f&&
                             Vector3.Dot(ParaFlight.Horizontal(start-past),advance.normalized)>.32f);
                        float remaining=ParaFlight.Horizontal(start-state.ProgressTarget.ToLocalPosition()).magnitude;
                        if(state.BestProgressAt<=0||following||remaining<state.BestError-.32f||
                            ParaFlight.Horizontal(desired-state.ProgressTarget.ToLocalPosition()).sqrMagnitude>36f)
                        {state.BestProgressAt=Time.time;state.ProgressTarget=desired.ToGlobalPosition();state.BestError=slotError;}
                        else if(Time.time-state.BestProgressAt>1.3f)stalled=true;
                        if(stalled)state.ObstructedUntil=Time.time+.95f;
                    }
                    else state.BestProgressAt=0;
                    state.ProgressOrigin=state.GlobalWorld;
                    state.CheckProgressAt=Time.time+.72f;
                    state.YieldSlot=!demolition && !takingCover && (state.YieldSlot || stalled || state.BlockedSince>0f) &&
                        !WalkSurface.Free(desired,squad.Vehicle,null);
                }
                if(state.ObstructedUntil>Time.time&&state.Route==null&&state.TrailUntil<=Time.time&&slotError>.55f)stalled=true;
                if(state.YieldSlot && !demolition && !takingCover && !yielding&&(marching||!state.TightArrival))
                {
                    // A formation slot can be inside an occupied vehicle or wreck.
                    // Fall in behind the squad center until the slot clears.
                    desired=center+Vector3.ClampMagnitude(state.SlotOffset,.72f);
                    if(!WalkSurface.Free(desired,squad.Vehicle,null))desired=center;
                    diff=ParaFlight.Horizontal(desired-start);slotError=diff.magnitude;
                    if(slotError<.85f)diff=Vector3.zero;
                }
                bool useTrail=!yielding && commanded && squad.Server && !takingCover && !demolition &&
                    state.Door.Gate==null && state.Door.Passed==null &&
                    !squad.BikeRiding && squad.WalkTrail!=null && (slotError>2f||state.ColumnUntil>Time.time);
                if(useTrail&&Time.time>=state.NextNarrowCheck&&state.Route==null)
                {
                    state.NextNarrowCheck=Time.time+.27f+.023f*(i%4);
                    if(walking&&!state.YieldSlot&&state.ColumnUntil>Time.time&&
                       CanLeaveColumn(squad,start,desired,advance))
                    {
                        // Return control to normal steering. Keep both the
                        // position and the existing heading through the turn.
                        state.TrailUntil=state.ColumnUntil=state.QueueSampleAt=0f;
                        state.NextTrailCheck=Time.time+.35f;
                        state.CheckProgressAt=Time.time+.72f;
                        state.ProgressOrigin=state.GlobalWorld;
                        state.ObstructedUntil=state.BestProgressAt=0f;
                    }
                    else if(state.TrailUntil<=Time.time)
                    {
                        var ahead=start+Vector3.ClampMagnitude(diff,2.1f);
                        if(!WalkSurface.Segment(start,ahead,squad.Vehicle,null))
                            state.ColumnUntil=Mathf.Max(state.ColumnUntil,Time.time+1.6f);
                    }
                }
                if(!useTrail)state.TrailUntil=0;
                if(state.TrailUntil>Time.time)
                {
                    var join=ParaFlight.Horizontal(state.TrailGoal.ToLocalPosition()-start);
                    if(join.sqrMagnitude<.06f*.06f || state.BlockedSince>0f && Time.time-state.BlockedSince>.28f)
                    {
                        state.TrailUntil=0f;
                        if(join.sqrMagnitude<.06f*.06f)state.NextTrailCheck=0f;
                    }
                    else diff=join;
                }
                if(useTrail&&state.TrailUntil<=Time.time&&state.Route==null&&
                   (state.ColumnUntil>Time.time||state.BlockedSince>0f&&Time.time-state.BlockedSince>.12f) &&
                   squad.WalkTrail.Next(squad,state,start,desired))
                    diff=ParaFlight.Horizontal(state.TrailGoal.ToLocalPosition()-start);
                // Clear a hull that moved or spawned around this soldier before
                // waiting for an impossible path from inside the collider.
                Vector3 separated=start;
                bool escaping=(state.Escape.Active||stalled||state.BlockedSince>0f) &&
                    state.Escape.TryStep(start,squad.Vehicle,null,0f,dt*2.2f,out separated,scenery:!squad.BikeRiding);
                if(escaping&&BlocksNeighbor(squad,i,start,separated.ToGlobalPosition().ToLocalPosition()))
                {
                    state.Escape=default;
                    escaping=false;
                }
                if(escaping)
                {
                    if(state.Route!=null)state.Route.Cancelled=true;
                    state.Route=null;
                    state.RouteRetryAt=Time.time+.35f;
                    state.TrailUntil=0f;
                    diff=ParaFlight.Horizontal(separated-start);
                }
                // Let the same opening arbitrate both squads. Combat,
                // extraction and cover movement retain their normal priorities.
                Vector3 lineStep=default;
                bool queued=squad.Server&&commanded&&!takingCover&&!escaping&&!demolition&&
                    !squad.BikeRiding&&squad.GroundPickupCarrier==null&&squad.F7PickupAircraft==null&&
                    squad.DroneTeam==null&&DoorTraffic.Guide(squad,state,start,out lineStep,desired);
                if(queued)
                {
                    yielding=false;stalled=false;diff=lineStep;
                    state.TrailUntil=state.YieldUntil=0;
                    state.CheckProgressAt=Time.time+.45f;
                    state.ObstructedUntil=0;
                }
                if(useTrail&&walking&&walkers>1&&!queued&&!escaping&&state.Door.Gate==null&&
                   state.Door.Passed==null&&separation>3f*3f&&slotError>2f&&
                   squad.GroundPickupCarrier==null&&squad.F7PickupAircraft==null&&squad.DroneTeam==null)
                {
                    if(ClearMovingQueue(squad,i,state,start,center))
                    {
                        yielding=true;stalled=false;
                        diff=ParaFlight.Horizontal(state.YieldGoal.ToLocalPosition()-start);
                    }
                }
                else state.QueueSampleAt=0f;
                // A moving obstruction may have gone by the time the path
                // budget returns. Test a short supported stretch before waiting.
                if(state.Route!=null && !state.Route.Done && Time.time>=state.NextShortcut && slotError>.65f)
                {
                    state.NextShortcut=Time.time+.45f;
                    var check=start+Vector3.ClampMagnitude(diff,4.2f);
                    if(WalkSurface.Step(start,check,squad.Vehicle,null,0f,out _) &&
                       !BlocksNeighbor(squad,i,start,start+Vector3.ClampMagnitude(diff,.14f)))
                    {
                        state.Route.Cancelled=true;
                        state.Route=null;
                        state.BlockedSince=0;
                    }
                }
                if(state.Route!=null && (state.Route.Cancelled ||
                   state.Route.Done && state.BlockedSince>0f && Time.time-state.BlockedSince>.7f ||
                   // Time in the shared path queue is not time spent failing
                   // to walk a corner. Always try a fresh path before rejecting it.
                   state.Route.Done && state.LastCorner>=0 && stalled && Time.time-state.LastCornerAt>1.8f))
                {
                    state.Route.Cancelled=true;state.Route=null;state.RouteRetryAt=Time.time+.12f;
                    state.BlockedSince=0;
                }
                if(state.Route!=null)
                {
                    if(!state.Route.Done)
                    {
                        state.Motion=Motion.AwaitRoute;
                        member.Part.transform.position=state.World;
                        continue;
                    }
                    // A moving formation used to cancel a usable detour every
                    // seven metres. Keep following the verified corners unless
                    // the order reverses or the current route actually fails.
                    // A valid way out of a recess can initially point straight
                    // away from the destination. A true new order calls Wake.
                    bool reversed=ParaFlight.Horizontal(state.LastGoal.ToLocalPosition()-desired).sqrMagnitude>100f&&
                        Vector3.Dot(ParaFlight.Horizontal(state.LastGoal.ToLocalPosition()-start),diff)<-1f;
                    if(state.Route.Points.Count==0||reversed)
                    {
                        state.Route.Cancelled=true;state.Route=null;
                        if(!reversed)state.RouteFailures=Mathf.Min(5,state.RouteFailures+1);
                        if(!reversed&&state.RouteFailures>=3&&commanded&&!takingCover&&!demolition)
                        {
                            state.WaitForOpening(squad,Mathf.Min(6f,.95f*state.RouteFailures));
                            member.Part.transform.position=state.World;
                            continue;
                        }
                        state.RouteRetryAt=Time.time+(reversed?.1f:Mathf.Min(3f,.45f*state.RouteFailures));
                    }
                    else
                    {
                        while(state.RouteIndex<state.Route.Points.Count&&
                            ParaFlight.Horizontal(start-state.Route.Points[state.RouteIndex].ToLocalPosition()).sqrMagnitude<.0025f)
                            state.RouteIndex++;
                        // A corner is a path hint, not an exact position that
                        // everyone must touch. Pass a crowded intermediate node
                        // only when the full walk to the next one is supported.
                        if(walking&&!queued&&!demolition&&Time.time>=state.NextShortcut&&
                           state.RouteIndex+1<state.Route.Points.Count)
                        {
                            var bend=state.Route.Points[state.RouteIndex].ToLocalPosition();
                            if((bend-start).sqrMagnitude<2.1f*2.1f&&Trail.Crowded(squad,state,start,bend,.72f))
                            {
                                state.NextShortcut=Time.time+.22f;
                                var after=state.Route.Points[state.RouteIndex+1].ToLocalPosition();
                                if((after-start).sqrMagnitude<7f*7f&&
                                   !Trail.Crowded(squad,state,start,after,.53f)&&
                                   WalkSurface.Segment(start,after,squad.Vehicle,null)&&
                                   WalkSurface.Step(start,after,squad.Vehicle,null,0f,out var rejoin)&&
                                   Mathf.Abs(rejoin.y-after.y)<.4f)
                                    state.RouteIndex++;
                            }
                        }
                        if(state.LastCorner!=state.RouteIndex)
                        {
                            state.LastCorner=state.RouteIndex;
                            state.LastCornerAt=Time.time;
                        }
                        if(state.RouteIndex>=state.Route.Points.Count)
                        {state.Route.Cancelled=true;state.Route=null;}
                        else
                        {diff=state.Route.Points[state.RouteIndex].ToLocalPosition()-start;diff.y=0;}
                    }
                }
                float pace=walking&&walkers==1?1f:PaceMultiplier(squad,i);
                float catchUp=Mathf.Clamp((Motorbikes.Speed(squad)*pace)+
                    Mathf.Clamp((slotError-2f)*.55f,0f,2.5f),1f,squad.BikeRiding?Motorbikes.MaxSpeed*1.4f:9f);
                if(flank)catchUp=Mathf.Min(catchUp,4.1f);
                if(queued)catchUp=Mathf.Min(catchUp,state.Door.InPassage?4.5f:3.55f);
                // Only ordinary marching owns a moving slot. Keep exact corners,
                // column queues, static goals and scripted actions on their paths.
                bool tracking=walking&&!queued&&!escaping&&!yielding&&!demolition&&!state.YieldSlot&&
                    state.Route==null&&state.TrailUntil<=Time.time&&advance.sqrMagnitude>.000001f;
                Vector3 direct=diff;
                if(tracking)
                {
                    var wish=StrideSteering.Follow(diff,advance,dt,pace,catchUp);
                    if(walkers>1)wish=state.Stride.Pass(squad,i,wish,advance.normalized);
                    catchUp=wish.magnitude;
                    diff=wish;
                }
                if(!queued&&!escaping&&!yielding&&!demolition&&(commanded||squad.ShelterApproachFeet!=null))
                    diff=StreetSpacing.Pass(squad,state,start,diff);
                // Do this after passing decisions, before the turn limiter. Do
                // not steer scripted entry, cover, trails or exact path nodes.
                bool shoulder=tracking&&state.Door.Gate==null&&state.Door.Passed==null&&
                    squad.GroundPickupCarrier==null&&squad.F7PickupAircraft==null;
                if(shoulder)
                {
                    diff=state.Shoulder.Steer(start,diff,advance.normalized,center,i);
                    catchUp=Mathf.Min(catchUp,diff.magnitude);
                }
                else state.Shoulder=default;
                float distance=diff.magnitude;
                // Hold still when the squad is idle and the soldier is settled.
                if(!commanded&&!demolition&&!takingCover&&Time.time<state.NextStep)
                {
                    member.Part.transform.position=state.World;
                    continue;
                }
                // Moving bodies advance on EVERY FixedUpdate, rather than the
                // old ~45-60 ms jump cadence. Keep sparse idle probes only.
                state.LastStep=Time.time;
                state.NextStep=Time.time+(commanded||takingCover?0f:(i%3)*.11f+.6f);
                if(!escaping&&distance<(tracking?.001f:queued?.005f:state.Route!=null||state.TrailUntil>Time.time?.04f:.18f))
                {
                    state.Speed=0;state.Motion=Motion.Hold;state.BlockedSince=0;
                    // Preserve independently measured feet while the root turns.
                    member.Part.transform.position=state.World;
                    continue;
                }
                // The squad proxy moves up to 6 m/s. Members must have a
                // higher catch-up ceiling or the root outruns all eight people,
                // triggering endless 5-second emergency teleports.
                // Give a walker already crossing a tight opening a fraction of a
                // second to move. Only wait behind a moving peer in the same lane.
                float queue=!escaping&&!yielding&&commanded&&!takingCover&&state.TrailUntil>Time.time?
                    QueuePace(squad,i,start,diff/distance,dt,walking):float.PositiveInfinity;
                if(queue<catchUp)
                {
                    if(state.QueueLimit<=0f)state.QueueLimit=Time.time+1.1f;
                    if(Time.time<state.QueueLimit)
                    {
                        catchUp=queue;
                        state.CheckProgressAt=Time.time+.50f;
                    }
                }
                else state.QueueLimit=0f;
                // At 80 km from the camera the 3.3 mm launch step at 60 Hz
                // rounds to zero. Feeding that back to acceleration can leave
                // a walker stationary forever despite a clear path. Integrate
                // the admitted stride only. Holds and collisions reset it.
                float travelSpeed=Mathf.MoveTowards(state.Motion==Motion.Follow?state.DriveSpeed:0f,
                    Mathf.Min(catchUp,distance/Mathf.Max(dt,.001f)),12f*dt);
                float step=tracking?dt*travelSpeed:Mathf.Min(distance,dt*travelSpeed);
                bool moved=escaping;
                Vector3 final=escaping?separated:start;
                var heading=tracking?state.Stride.Turn(diff/distance,dt):Vector3.zero;
                // Keep the original direction as a checked fallback in narrow
                // openings if the preferred shoulder room is unavailable.
                bool guided=shoulder&&(heading-diff/distance).sqrMagnitude>.0001f;
                if(tracking&&walkers>1)
                {
                    var velocity=state.Stride.Separate(squad,i,heading*travelSpeed);
                    step=velocity.magnitude*dt;
                    if(step>.0001f)heading=velocity.normalized;
                }
                // A turn arc can be wider than a traversable corner. Retry the
                // original direction immediately if the smooth step was blocked.
                for(int j=guided?-2:tracking?-1:0;!moved&&j<AvoidanceAngles.Length;j++)
                {
                    float angle=j<0?0f:AvoidanceAngles[j];
                    if(i%2!=0)angle=-angle;
                    if(j<0&&step<.0001f){step=dt*travelSpeed;continue;}
                    Vector3 direction=j<0?(guided&&j==-1?diff/distance:heading):Quaternion.Euler(0,angle,0)*
                        (tracking&&direct.sqrMagnitude>.0001f?direct.normalized:diff/distance);
                    Vector3 candidate=start+direction*step;
                    if(j>0&&(state.BlockedSince<=0||queued&&Time.time-state.BlockedSince<.24f))break;
                    // Allow bounded lateral motion while detouring around a
                    // prop, even if it temporarily increases distance to slot.
                    if(j>0 && j<5 && (candidate-(start+diff)).sqrMagnitude>distance*distance+1.3f)continue;
                    if(BlocksNeighbor(squad,i,start,candidate.ToGlobalPosition().ToLocalPosition()))continue;
                    if(WalkSurface.Step(start,candidate,squad.Vehicle,null,0,out final)&&
                       Mathf.Abs(final.y-start.y)<=.7f)
                    {moved=true;break;}
                }
                if(moved)
                {
                    state.World=final;state.GlobalWorld=final.ToGlobalPosition();
                    Vector3 actual=final-start;actual.y=0;
                    float distanceMoved=actual.magnitude;
                    state.Speed=distanceMoved/Mathf.Max(dt,.001f);
                    state.DriveSpeed=escaping?state.Speed:step/Mathf.Max(dt,.001f);
                    state.Phase+=distanceMoved*3.8f*(EngineeringWork.Backing(squad)?-1:1);
                    state.LastMoved=Time.time;state.BlockedSince=0;
                    if(distanceMoved>.03f&&(escaping||state.Route!=null||state.TrailUntil>Time.time||slotError<.8f))
                        state.RouteFailures=0;
                    state.Motion=Motion.Follow;
                }
                else
                {
                    state.Speed=0;
                    if(state.BlockedSince<=0)state.BlockedSince=Time.time;
                    state.Motion=Motion.AwaitRoute;
                    if(Time.time>=state.NextSupport)
                    {
                        state.NextSupport=Time.time+1f;
                        if(WalkSurface.RecoverTerrainHeight(start,squad.Vehicle,null,0f,out var surface))
                        {
                            bool catchingUp=state.CatchingUp;
                            Reseed(squad,i,surface);
                            state.CatchingUp=catchingUp;
                            member.Part.transform.position=surface;
                            continue;
                        }
                    }
                    if(Time.time-state.BlockedSince>5f&&Time.time>state.LastWarning+12f)
                    {
                        state.LastWarning=Time.time;
                        InfantryDiagnostics.Event("member_blocked",squad,"member="+i+
                            " slot_error_m="+distance.ToString("F1"));
                    }
                }
                member.Part.transform.position=state.World;
                if(yielding)continue;
                if(!queued&&commanded&&!demolition&&!takingCover&&!squad.BikeRiding&&
                   (stalled||state.BlockedSince>0f&&Time.time-state.BlockedSince>.25f))
                {
                    // A valid spot immediately beside a settled peer can be a
                    // better final slot, but never stop in a pinch point.
                    if(!marching&&state.CatchingUp&&separation<(state.CompactArrival?CompactJoin*CompactJoin:6.25f*6.25f)&&
                       WalkSurface.Step(state.World,center,squad.Vehicle,null,0f,out _)&&
                       !ThroughGap(state.World,center,squad.Vehicle))
                    {
                        state.CatchingUp=false;
                        continue;
                    }
                    if(!marching&&state.CatchingUp&&ClearMouth(squad,i,state,state.World,center))continue;
                    if(MakeSpace(squad,i,state,state.World,diff.normalized))continue;
                }
                if(!queued&&squad.Server && (commanded||demolition||takingCover) && state.Route==null &&
                    (stalled || state.BlockedSince>0f && Time.time-state.BlockedSince>.42f) &&
                    Time.time>=state.RouteRetryAt && Time.time>=squad.NextMemberPathRequest && slotError>.42f)
                {
                    if(state.TrailUntil>Time.time)continue;
                    if(useTrail && squad.WalkTrail.Next(squad,state,start,desired))
                    {
                        state.RouteRetryAt=Time.time+.35f;
                        continue;
                    }
                    if(!takingCover)GroundFormation.RequestRecovery(squad);
                    state.Motion=Motion.CompactRecovery;
                    // Prefer a proven, accessible footprint over a nominal slot.
                    // Never discard the query just because the 19 m grid horizon
                    // ends inside a long building or on top of a vehicle.
                    Vector3 anchor=desired;
                    if(!takingCover&&!demolition&&(!WalkSurface.Free(anchor,squad.Vehicle,null)||
                        state.RouteFailures>0||ParaFlight.Horizontal(center-state.World).sqrMagnitude>12f*12f))anchor=center;
                    var goal=Vector3.MoveTowards(state.World,anchor,19f);
                    var streetGoal=Vector3.MoveTowards(state.World,anchor,96f);
                    state.Route=LocalPaths.Request(squad.Vehicle,state.World,goal,12f,0,shortWalk:true,
                        refine:state.RouteFailures>0,streetGoal:streetGoal.ToGlobalPosition());
                    state.ObstructedUntil=state.BestProgressAt=0;
                    state.Speed=0;state.NextShortcut=Time.time+.4f;
                    state.RouteIndex=0;state.LastCorner=-1;state.LastCornerAt=Time.time;state.LastGoal=streetGoal.ToGlobalPosition();
                    state.RouteRetryAt=Time.time+.65f;
                    state.BlockedSince=0;state.CheckProgressAt=0;
                    squad.NextMemberPathRequest=Time.time+.16f;
                    InfantryDiagnostics.Event("member_detour",squad,"member="+i);
                }
                // Soldier body yaw may adapt independently of the squad's turn.
                if(state.Speed>.15f)
                {
                    Vector3 travel=EngineeringWork.Backing(squad)?EngineeringWork.Facing(squad)-state.World:state.World-start;travel.y=0;
                    // Base the dead zone on speed rather than requiring 3 cm
                    // of travel in one tick. Slow walkers must keep turning too.
                    if(travel.sqrMagnitude>.000001f)
                        member.Part.transform.rotation=Quaternion.RotateTowards(
                            member.Part.transform.rotation,Quaternion.LookRotation(travel,Vector3.up),dt*200f);
                }
            }
        }
    }
}
