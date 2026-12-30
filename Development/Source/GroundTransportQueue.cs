using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class GroundTransport
    {
        // Only the first live walker can enter the hatch. A blocked walker must
        // be able to take a step away from it without rerouting the whole squad.
        private sealed class BoardingRoute
        {
            internal int Member;
            internal float BestDistance, ProgressAt, NextFootCheck, NextApproachCheck;
            internal WalkerClearance Escape;
            internal LocalPaths.Query Path;
            internal int Cursor,FailCount;
            internal GlobalPosition Goal;

            internal void Reset(int member, float distance)
            {
                if (Path != null) Path.Cancelled = true;
                Path = null;
                Member = member;
                BestDistance = distance;
                ProgressAt = Time.time;
                Escape=default;
                Cursor = 1; // LocalPaths includes the walker's start at index zero.
            }
        }

        // The nearest walker when pickup began may be on the wrong side of
        // a hull. Keep a moving leader, but let a closer walker pass a stalled
        // leader. Never replace someone already crossing the hatch.
        private static void CheckBoardingLead(Transfer order, Vector3 step)
        {
            var squad=order.Squad;
            var queue=order.BoardingOrder;
            var boarding=squad.Boarding;
            for(int k=0;k<queue.Length;k++)
            {
                int first=queue[k];
                if(squad.Members[first].Part.hitPoints<=0f || boarding.Independent(first) || boarding.Phases[first]==4)continue;
                if(boarding.Phases[first]!=0)return;
                float gap=Vector3.Distance(step,squad.transform.TransformPoint(boarding.Positions[first]));
                if(order.QueueLeader!=first || gap+.2f<order.QueueBestGap)
                {
                    order.QueueLeader=first;
                    order.QueueBestGap=gap;
                    order.QueueProgressAt=Time.time;
                    return;
                }
                if(Time.time-order.QueueProgressAt<2f)return;
                order.QueueProgressAt=Time.time;
                if(measurements!=null)ReportBlockedWalker(order,first,step,gap);
                int best=k;
                float nearest=gap-.45f;
                for(int j=k+1;j<queue.Length;j++)
                {
                    int i=queue[j];
                    if(squad.Members[i].Part.hitPoints<=0f || boarding.Independent(i) || boarding.Phases[i]!=0)continue;
                    float distance=Vector3.Distance(step,squad.transform.TransformPoint(boarding.Positions[i]));
                    if(distance>=nearest)continue;
                    nearest=distance;
                    best=j;
                }
                if(best==k)return;
                int promoted=queue[best];
                queue[best]=first;
                queue[k]=promoted;
                order.QueueLeader=-1;
                // Invalidate only the two changed queue destinations. Keep
                // everyone else's ongoing path search and the original deadline.
                order.BoardingRoutes?[first]?.Reset(first,float.PositiveInfinity);
                order.BoardingRoutes?[promoted]?.Reset(promoted,float.PositiveInfinity);
                return;
            }
        }

        private static string SurfaceReport(Vector3 at,Unit owner,Unit carrier,float offset)
        {
            // Diagnostics run only in the mission harness after a blocked walk.
            string report=WalkSurface.RecoverTerrainHeight(at,owner,carrier,offset,out var corrected)
                ?$" recover {corrected.y-at.y:F2}":" no recovery";
            foreach(var hit in Physics.RaycastAll(at+Vector3.up*4.5f,Vector3.down,6.6f,WalkSurface.Mask,QueryTriggerInteraction.Ignore))
            {
                var c=hit.collider;
                report+=$" {c.name}/{c.GetType().Name}/{c.gameObject.layer} {c.bounds.size:F1} dy={hit.point.y-at.y:F2} n={hit.normal.y:F2} body={c.attachedRigidbody!=null} owner={WalkSurface.Owner(c)?.definition?.jsonKey} convex={(c is MeshCollider m && m.convex)}";
            }
            return report;
        }

        internal static void ReportRecovery(Squad s,int i,Vector3 at,float gap)
        {
            if(measurements==null)return;
            int good=0;
            for(int j=0;j<12;j++)
                if(WalkSurface.Step(at,at+Quaternion.Euler(0,30*j,0)*Vector3.forward*.14f,s.Vehicle,null,0f,out _))good++;
            bool free=WalkSurface.Free(at,s.Vehicle,null);
            bool ground=WalkSurface.GroundNear(at,s.Vehicle,null,0f,4f,4f,out var floor);
            string block="";
            foreach(var c in Physics.OverlapCapsule(at+Vector3.up*.5f,at+Vector3.up*1.6f,.46f,WalkSurface.Mask,QueryTriggerInteraction.Ignore))
                if(!WalkSurface.Ignore(c,s.Vehicle,null))block+=c.name+"/"+WalkSurface.Owner(c)?.definition?.jsonKey+" ";
            block+=SurfaceReport(at,s.Vehicle,null,0f);
            var state=s.MemberMotion[i];
            BattleRecord($"REGROUP {s.Vehicle.persistentID.Id}/{i} gap {gap:F2} at {at:F2} center {s.transform.position:F2} free {free} floor {ground} delta {floor.y-at.y:F2} paths {good} goal {s.HasDestination} speed {state.Speed:F2} motion {state.Motion} catch {state.CatchingUp} path {state.RouteIndex}/{state.Route?.Points.Count} expanded={state.Route?.Expanded} tries={state.RouteFailures} t={state.TrailCursor} blocker {block}");
        }

        private static void ReportBlockedWalker(Transfer o,int i,Vector3 goal,float gap)
        {
            var s=o.Squad;
            Vector3 at=s.transform.TransformPoint(s.Boarding.Positions[i]);
            var step=Vector3.MoveTowards(at,goal,.15f);
            var route=o.BoardingRoutes?[i];
            int good=0;
            for(int j=0;j<12;j++)
                if(BoardStep(o,i,at,at+Quaternion.Euler(0,30*j,0)*Vector3.forward*.14f,out _))good++;
            bool free=WalkSurface.Free(at,s.Vehicle,BoardingHullException(o,at));
            bool ground=WalkSurface.GroundNear(at,s.Vehicle,o.Vehicle,.04f,4f,4f,out var floor);
            bool forward=BoardStep(o,i,at,step,out var next);
            string block="";
            foreach(var c in Physics.OverlapCapsule(at+Vector3.up*.5f,at+Vector3.up*1.6f,.46f,WalkSurface.Mask,QueryTriggerInteraction.Ignore))
                if(!WalkSurface.Ignore(c,s.Vehicle,o.Vehicle))block+=c.name+"/"+WalkSurface.Owner(c)?.definition?.jsonKey+" ";
            block+=SurfaceReport(at,s.Vehicle,o.Vehicle,.04f);
            BattleRecord($"STUCK {s.CarrierId}/{i} gap {gap:F2} at {at:F2} door {goal:F2} free {free} floor {ground} delta {floor.y-at.y:F2} paths {good} forward {forward} angle {s.Members[i].Part.transform.localEulerAngles.y:F0}/{s.Boarding.Yaws[i]:F0} path {route?.Cursor}/{route?.Path?.Points.Count} expanded={route?.Path?.Expanded} tries={route?.FailCount} blocker {block}");
        }

        private static void ClearBoardingRoute(Transfer order)
        {
            if(order.BoardingRoutes==null)return;
            foreach(var route in order.BoardingRoutes)
                if(route?.Path!=null)route.Path.Cancelled=true;
            order.BoardingRoutes=null;
        }

        // The hull is a real obstacle until the last approach from the rear.
        // Old steering ignored the entire pickup vehicle even on the way round
        // from the front. Closely queued soldiers may follow but cannot overlap.
        private static Unit BoardingHullException(Transfer order,Vector3 position)
        {
            // The hatch exception is confined to the outside of the rear plane.
            // A walker squeezed against a flank still needs to see that hull
            // when resolving contact, including during queue recovery.
            var back=Flat(order.Step.ToLocalPosition()-order.Gate.ToLocalPosition()).normalized;
            return Vector3.Dot(Flat(position-order.Gate.ToLocalPosition()),back)>.25f?order.Vehicle:null;
        }
        private static bool BoardStep(Transfer order,int index,Vector3 start,Vector3 probe,out Vector3 next)
        {
            var s=order.Squad;
            var state=s.Boarding;
            var move=Flat(probe-start);
            for(int j=0;j<state.Phases.Length;j++)
            {
                if(j==index||s.Members[j].Part.hitPoints<=0||state.Phases[j]==4)continue;
                var d=s.transform.TransformPoint(state.Positions[j])-start;
                if(Mathf.Abs(d.y)>1f)continue;
                d.y=0f;
                float at=Vector3.Dot(d,move);
                if(at<=0f)continue;
                var closest=d-move*Mathf.Min(1f,at/Mathf.Max(.000001f,move.sqrMagnitude));
                if(closest.sqrMagnitude<.43f*.43f){next=start;return false;}
            }
            return WalkSurface.Step(start,probe,s.Vehicle,BoardingHullException(order,probe),.04f,out next);
        }

        private static Vector3 BoardingWaypoint(Transfer order, int member, Vector3 world, Vector3 target)
        {
            if(order.BoardingRoutes==null)order.BoardingRoutes=new BoardingRoute[order.Squad.Members.Length];
            var route=order.BoardingRoutes[member];
            if (route == null || route.Member != member)
            {
                if (route == null) order.BoardingRoutes[member] = route = new BoardingRoute();
                route.Reset(member, Vector3.Distance(world, target));
                return target;
            }

            // Followers may wait at their assigned spot. Do not spend the
            // path budget or steer towards an old queue slot after it advances.
            if ((world-target).sqrMagnitude<.035f)
            {
                route.Reset(member,0f);
                return target;
            }
            if(route.Path!=null && (target-route.Goal.ToLocalPosition()).sqrMagnitude>4f)
                route.Reset(member,float.PositiveInfinity);
            var waypoint = target;
            var path = route.Path;
            if (path != null)
            {
                // Keep the search origin stable while the shared path budget
                // services other squads. A cancelled search cannot hold the line.
                if (!path.Cancelled && !path.Done)
                {
                    // When a body has cleared the door, resume walking directly.
                    // Otherwise retain work already paid for by the path budget.
                    if(Time.time<route.NextApproachCheck)return world;
                    route.NextApproachCheck=Time.time+.35f;
                    var check=Vector3.MoveTowards(world,target,.85f);
                    if(!BoardStep(order,member,world,check,out _))return world;
                    route.Reset(member,Vector3.Distance(world,target));
                    return target;
                }
                if (path.Cancelled || !path.Done)
                {
                    route.Reset(member, Vector3.Distance(world, target));
                    return target;
                }

                // Points are global, so a floating-origin shift during boarding
                // cannot send the lead soldier to a stale local position.
                while (route.Cursor < path.Points.Count)
                {
                    waypoint = path.Points[route.Cursor].ToLocalPosition();
                    if (Flat(waypoint - world).sqrMagnitude > .0025f) break;
                    route.Cursor++;
                    route.BestDistance = float.PositiveInfinity;
                }
                if (route.Cursor >= path.Points.Count)
                {
                    if(path.Points.Count==0)route.FailCount++;
                    else route.FailCount=0;
                    // A partial path can still get around the original obstruction.
                    // Only the actual step at the hatch may start the crossing.
                    route.Reset(member, Vector3.Distance(world, target));
                    return target;
                }
            }

            float distance = Vector3.Distance(world, waypoint);
            if (distance + .10f < route.BestDistance)
            {
                route.BestDistance = distance;
                route.ProgressAt = Time.time;
            }
            if (Time.time - route.ProgressAt < .95f) return waypoint;

            // Count useful progress, not animation or repeated sideways shuffling.
            // Keep a single bounded request, respecting the original boarding
            // deadline and the regular WalkSurface checks on every actual step.
            route.Reset(member, float.PositiveInfinity);
            var vehicle = order.Vehicle;
            var forward = Vector3.ProjectOnPlane(vehicle.transform.forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, forward);
            float halfWidth = vehicle.definition.width * .5f + .35f;
            float length = vehicle.definition.length + .35f;
            var gate = order.Gate;
            route.Goal=target.ToGlobalPosition();
            route.Path = LocalPaths.Request(order.Squad.Vehicle, world, Vector3.MoveTowards(world, target, 24f),
                8f, .04f, vehicle, point =>
                {
                    // The carrier is ignored for hatch contact. Exclude its body
                    // from detour waypoints so the path runs around the vehicle.
                    var offset = point - gate.ToLocalPosition();
                    float along = Vector3.Dot(offset, forward);
                    return along < -.25f || along > length || Mathf.Abs(Vector3.Dot(offset, right)) > halfWidth;
                },shortWalk:true,refine:route.FailCount>0);
            return world;
        }
    }
}
