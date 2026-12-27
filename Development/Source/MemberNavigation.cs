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
            internal void Record(GlobalPosition point)
            {
                if(valid>0)
                {
                    float d=ParaFlight.Horizontal(point-points[(written-1)%points.Length]).sqrMagnitude;
                    if(d<.60f*.60f)return;
                    if(d>10f*10f)valid=0;
                }
                points[written++%points.Length]=point;
                valid=Math.Min(valid+1,points.Length);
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
                for(int j=written-1;j>=lower;j--)
                {
                    var p=points[j%points.Length].ToLocalPosition();
                    var delta=ParaFlight.Horizontal(p-start);
                    if(delta.sqrMagnitude>5f*5f || delta.sqrMagnitude<.35f*.35f ||
                        Mathf.Abs(p.y-start.y)>3f || Vector3.Dot(delta,toward)<-1.6f)continue;
                    if(++probes>9)break;
                    if(!WalkSurface.Step(start,p,squad.Vehicle,null,0f,out var floor) ||
                        Mathf.Abs(floor.y-p.y)>1f)continue;
                    walker.TrailCursor=j+1;
                    walker.TrailUntil=Time.time+3f;
                    walker.ColumnUntil=Time.time+3.5f;
                    walker.TrailGoal=floor.ToGlobalPosition();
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
            internal float Phase, PreviousPhase, NextSupport;
            internal GlobalPosition ProgressOrigin;
            internal float CheckProgressAt;
            internal bool YieldSlot, CatchingUp, TightArrival;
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
                TightArrival=false;CatchingUp=false;RecoveryDue=0f;ClosestGap=0f;RestUntil=0f;RouteFailures=0;
            }
            internal float LastCornerAt;
            internal GlobalPosition YieldGoal;
            internal float YieldUntil, NextYield;
            internal int LastCorner;
            internal Motion Motion;
            internal bool Ready,HasSlotOffset,HasCoverGoal;
            internal GlobalPosition CoverGoal,CoverHome;
            internal Vector3 SlotOffset;
            internal Vector3[] OtherFeet;
            internal int OtherCount;
            internal float QueueLimit, NextNarrowCheck, NextClearMouth;
            internal bool InColumn;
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
                state.InColumn=false;
            }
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
        private static bool ThroughGap(Vector3 p,Vector3 center,Unit owner)
        {
            var side=Vector3.Cross(Vector3.up,center-p).normalized*.6f;
            return !WalkSurface.Segment(p-side,center-side,owner,null)||
                !WalkSurface.Segment(p+side,center+side,owner,null);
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
                m.TightArrival=gap>1.8f*1.8f && gap<=10f*10f && ThroughGap(p,center,s.Vehicle);
                m.CatchingUp=m.TightArrival || gap>6f*6f ||
                    !WalkSurface.Step(p,center,s.Vehicle,null,0f,out _);
                m.ProbeJoin=0f;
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

        // When walkers wedge shoulder to shoulder, moving only toward the
        // portal is a deadlock. Give one of the stopped walkers a short,
        // physically checked side/back step. Neither bodies nor walls are disabled.
        private static bool FollowsPeer(Squad squad,int index,Vector3 start,Vector3 forward)
        {
            for(int j=0;j<squad.MemberMotion.Length;j++)
            {
                var other=squad.MemberMotion[j];
                if(j==index||other==null||squad.Members[j].Part.hitPoints<=0||FieldOperators.Detached(squad.Members[j]))continue;
                var d=other.GlobalWorld.ToLocalPosition()-start;
                if(Mathf.Abs(d.y)>.80f||d.sqrMagnitude>1.04f)continue;
                float depth=Vector3.Dot(forward,d);
                if(depth<.12f||d.sqrMagnitude-depth*depth>.23f)continue;
                var velocity=other.GlobalWorld-other.PreviousGlobalWorld;
                if(Vector3.Dot(velocity,forward)>.001f)return true;
            }
            return false;
        }

        // A finished formation slot can still be in the mouth of a narrow passage.
        // Let the walker at the back ask the *front* walker to continue a few steps.
        // Retain ordinary capsule and neighbour checks, including during the yield.
        private static bool ClearMouth(Squad squad,int index,State waiting,Vector3 start,Vector3 center)
        {
            if(Time.time<waiting.NextClearMouth)return false;
            waiting.NextClearMouth=Time.time+.32f;
            Vector3 axis=ParaFlight.Horizontal(center-start);
            if(axis.sqrMagnitude<2.8f||axis.sqrMagnitude>100f)return false;
            axis.Normalize();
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
                if(ahead<.12f||ahead>1.8f||delta.sqrMagnitude-ahead*ahead>.46f)continue;
                for(int k=0;k<7;k++)
                {
                    float angle=((k+1)/2)*21f*((k+j)%2==0?1f:-1f);
                    var step=Quaternion.AngleAxis(angle,Vector3.up)*axis*1.35f;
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
        internal static void Tick(Squad squad)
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
            if(marching && squad.Server && !takingCover && !squad.BikeRiding)
            {
                if(squad.WalkTrail==null)squad.WalkTrail=new Trail();
                squad.WalkTrail.Record(squad.transform.position.ToGlobalPosition());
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
                if(takingCover || combatHold || squad.Combat.UnderFire || marching && separation<7f*7f)
                    state.CatchingUp=false;
                else if(!marching && state.CatchingUp && separation<5f*5f && Time.time>=state.ProbeJoin)
                {
                    state.ProbeJoin=Time.time+.35f;
                    if(!state.TightArrival&&separation>1.8f*1.8f)
                        state.TightArrival=ThroughGap(state.World,squad.transform.position,squad.Vehicle);
                    if(state.TightArrival&&separation>1.8f*1.8f&&
                        !ThroughGap(state.World,squad.transform.position,squad.Vehicle))
                        state.TightArrival=false;
                    if((!state.TightArrival||separation<1.8f*1.8f)&&
                        WalkSurface.Step(state.World,squad.transform.position,squad.Vehicle,null,0f,out var floor)&&
                        Mathf.Abs(floor.y-squad.transform.position.y)<.8f)state.CatchingUp=false;
                }
                bool commanded=marching||state.CatchingUp;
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
                Vector3 targetOffset=FormationTarget(squad,i,scale)-center;
                if(!marching && state.CatchingUp)targetOffset=state.TightArrival?
                    Quaternion.AngleAxis(i*360f/squad.Members.Length,Vector3.up)*Vector3.forward*1.15f:
                    Vector3.ClampMagnitude(targetOffset,3.5f);
                if (!state.HasSlotOffset)
                {
                    state.SlotOffset=targetOffset;
                    state.HasSlotOffset=true;
                }
                else state.SlotOffset=Vector3.MoveTowards(state.SlotOffset,targetOffset,2.8f*dt);
                Vector3 desired=demolition?planterGoal:urban!=null?urban[i].ToLocalPosition():takingCover?(squad.Combat.Returning?state.CoverHome:state.CoverGoal).ToLocalPosition():center+state.SlotOffset;
                if(!marching&&state.CatchingUp&&!demolition&&!takingCover&&
                    state.TightArrival&&separation>2f*2f)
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
                    state.ProgressOrigin=state.GlobalWorld;
                    state.CheckProgressAt=Time.time+.72f;
                    state.YieldSlot=!demolition && !takingCover && (state.YieldSlot || stalled || state.BlockedSince>0f) &&
                        !WalkSurface.Free(desired,squad.Vehicle,null);
                }
                if(state.YieldSlot && !demolition && !takingCover && !yielding)
                {
                    // A formation slot can be inside an occupied vehicle or wreck.
                    // Fall in behind the squad center until the slot clears.
                    desired=center+Vector3.ClampMagnitude(state.SlotOffset,.72f);
                    if(!WalkSurface.Free(desired,squad.Vehicle,null))desired=center;
                    diff=ParaFlight.Horizontal(desired-start);slotError=diff.magnitude;
                    if(slotError<.85f)diff=Vector3.zero;
                }
                bool useTrail=!yielding && commanded && squad.Server && !takingCover && !demolition &&
                    !squad.BikeRiding && squad.WalkTrail!=null && (slotError>2f||state.ColumnUntil>Time.time);
                if(useTrail&&Time.time>=state.NextNarrowCheck&&state.Route==null&&state.TrailUntil<=Time.time)
                {
                    state.NextNarrowCheck=Time.time+.31f;
                    var ahead=start+Vector3.ClampMagnitude(diff,2.1f);
                    if(!WalkSurface.Segment(start,ahead,squad.Vehicle,null))
                        state.ColumnUntil=Mathf.Max(state.ColumnUntil,Time.time+1.6f);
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
                // A moving obstruction may have gone by the time the path
                // budget returns. Test a short supported stretch before waiting.
                if(state.Route!=null && !state.Route.Done && Time.time>=state.NextShortcut && slotError>.65f)
                {
                    state.NextShortcut=Time.time+.45f;
                    var check=start+Vector3.ClampMagnitude(diff,1.65f);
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
                    bool reversed=Vector3.Dot(ParaFlight.Horizontal(state.LastGoal.ToLocalPosition()-start),diff)<-1f;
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
                if(!escaping&&!yielding&&!demolition&&(commanded||squad.ShelterApproachFeet!=null))
                    diff=StreetSpacing.Pass(squad,state,start,diff);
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
                if(!escaping&&distance<(state.Route!=null||state.TrailUntil>Time.time?.04f:.18f))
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
                if(!escaping&&!yielding&&commanded&&!takingCover&&state.TrailUntil>Time.time&&
                    FollowsPeer(squad,i,start,diff/distance))
                {
                    if(state.QueueLimit<=0f)state.QueueLimit=Time.time+1.1f;
                    if(Time.time<state.QueueLimit)
                    {
                        state.Speed=0;state.Motion=Motion.Hold;
                        state.CheckProgressAt=Time.time+.50f;
                        member.Part.transform.position=state.World;
                        continue;
                    }
                }
                else state.QueueLimit=0f;
                float pace=PaceMultiplier(squad,i);
                // Individuals walk at subtly different speeds but recover
                // when their assigned slot starts to pull ahead.
                float catchUp=Mathf.Clamp((Motorbikes.Speed(squad)*pace)+
                    Mathf.Clamp((slotError-2f)*.55f,0f,2.5f),1f,squad.BikeRiding?Motorbikes.MaxSpeed*1.4f:9f);
                if(flank)catchUp=Mathf.Min(catchUp,4.1f);
                float travelSpeed=Mathf.MoveTowards(state.Speed,
                    Mathf.Min(catchUp,distance/Mathf.Max(dt,.001f)),12f*dt);
                float step=Mathf.Min(distance,dt*travelSpeed);
                bool moved=escaping;
                Vector3 final=escaping?separated:start;
                for(int j=0;!moved&&j<AvoidanceAngles.Length;j++)
                {
                    float angle=AvoidanceAngles[j];
                    if(i%2!=0)angle=-angle;
                    Vector3 direction=Quaternion.Euler(0,angle,0)*(diff/distance);
                    Vector3 candidate=start+direction*step;
                    if(j>0&&state.BlockedSince<=0)break;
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
                    state.Phase+=distanceMoved*3.8f*(EngineeringWork.Backing(squad)?-1:1);
                    state.LastMoved=Time.time;state.BlockedSince=0;if(distanceMoved>.03f)state.RouteFailures=0;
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
                if(commanded&&!demolition&&!takingCover&&!squad.BikeRiding&&
                   (stalled||state.BlockedSince>0f&&Time.time-state.BlockedSince>.25f))
                {
                    // A valid spot immediately beside a settled peer can be a
                    // better final slot, but never stop in a pinch point.
                    if(!marching&&state.CatchingUp&&separation<6.25f*6.25f&&
                       WalkSurface.Step(state.World,center,squad.Vehicle,null,0f,out _)&&
                       !ThroughGap(state.World,center,squad.Vehicle))
                    {
                        state.CatchingUp=false;
                        continue;
                    }
                    if(!marching&&state.CatchingUp&&ClearMouth(squad,i,state,state.World,center))continue;
                    if(MakeSpace(squad,i,state,state.World,diff.normalized))continue;
                }
                if(squad.Server && (commanded||demolition||takingCover) && state.Route==null &&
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
                    Vector3 goal=Vector3.MoveTowards(state.World,desired,19f);
                    if(!WalkSurface.Free(goal,squad.Vehicle,null))
                    {
                        // Find an open point around the obstruction instead of
                        // running an exhaustive search to an occupied cell.
                        if(!takingCover && !demolition)goal=Vector3.MoveTowards(start,center,19f);
                        if(!WalkSurface.Free(goal,squad.Vehicle,null))
                        {
                            // Stay local even when the squad has moved 100 m
                            // away. Do not turn a short detour into a map search.
                            bool open=false;
                            for(int k=1;k<=4;k++)
                            {
                                var near=Vector3.MoveTowards(goal,start,1.25f*k);
                                if((near-start).sqrMagnitude<1f)break;
                                if(!WalkSurface.GroundNear(near,squad.Vehicle,null,0f,2f,2f,out var point) ||
                                    !WalkSurface.Free(point,squad.Vehicle,null))continue;
                                goal=point;open=true;break;
                            }
                            if(!open)continue;
                        }
                    }
                    state.Route=LocalPaths.Request(squad.Vehicle,state.World,goal,12f,0,shortWalk:true,refine:state.RouteFailures>0);
                    state.RouteIndex=0;state.LastCorner=-1;state.LastCornerAt=Time.time;state.LastGoal=goal.ToGlobalPosition();
                    state.RouteRetryAt=Time.time+.65f;
                    state.BlockedSince=0;state.CheckProgressAt=0;
                    squad.NextMemberPathRequest=Time.time+.16f;
                    InfantryDiagnostics.Event("member_detour",squad,"member="+i);
                }
                // Soldier body yaw may adapt independently of the squad's turn.
                if(state.Speed>.15f)
                {
                    Vector3 travel=EngineeringWork.Backing(squad)?EngineeringWork.Facing(squad)-state.World:state.World-start;travel.y=0;
                    if(travel.sqrMagnitude>.001f)
                        member.Part.transform.rotation=Quaternion.RotateTowards(
                            member.Part.transform.rotation,Quaternion.LookRotation(travel,Vector3.up),dt*200f);
                }
            }
        }
    }
}
