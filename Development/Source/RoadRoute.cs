using System;
using System.Collections.Generic;
using RoadPathfinding;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Native vehicle road graph and waypoint traversal; infantry keeps its own
    // kinematic feet rather than re-enabling a wheeled UGV physics controller.
    internal sealed class RoadRoute
    {
        internal readonly PathfindingAgent Agent;
        internal readonly RoadNetwork Network;
        internal bool FollowingRoads;
        private bool compareStreet;
        private float streetLimit;
        // A vehicle connector can lead hundreds of metres away from a
        // destination across a single block. Only take a pedestrian shortcut
        // after checking the actual corners and every step between them.
        internal LocalPaths.Query CompareStreet(Squad s)
        {
            if(!FollowingRoads||!compareStreet)return null;
            compareStreet=false;
            var here=s.transform.position;
            var path=LocalPaths.Request(s.Vehicle,here,s.Destination.ToLocalPosition(),12f,
                Plugin.GroundHeight.Value,streetGoal:s.Destination);
            path.CornersOnly=true;
            return path;
        }
        internal bool UseStreet(Squad s,LocalPaths.Query path)
        {
            if(!FollowingRoads||!path.ReachedGoal||path.Points.Count<2)return false;
            float cost=0;
            for(int i=1;i<path.Points.Count;i++)cost+=HorizontalDistance(path.Points[i],path.Points[i-1]);
            if(cost>streetLimit)return false;
            FollowingRoads=false;connecting=false;hasProgressPoint=false;
            Outcome="Shorter verified pedestrian approach";
            Agent.ClearDestination();
            InfantryDiagnostics.Event("street_shortcut",s,"walk_m="+cost.ToString("F1")+" road_limit_m="+streetLimit.ToString("F1"));
            return true;
        }
        internal string Outcome;
        private GlobalPosition progressPoint,cachedRoadPoint;
        private bool hasProgressPoint,hasRoadPoint,connecting;
        private GlobalPosition connector;
        private Vector3 lastRoadQuery;
        private float nextRoadQuery;
        private RoadRoute(Squad squad,RoadNetwork network)
        {Agent=new PathfindingAgent(squad.Vehicle);Network=network;}
        internal static RoadRoute Create(Squad squad,RoadNetwork network=null)
        {
            if(!Plugin.RoadNavigation.Value)return null;
            if(network==null&&LevelInfo.i!=null)network=LevelInfo.i.roadNetwork;
            if(network==null||!network.Exists())return null;
            var route=new RoadRoute(squad,network);route.Rebuild(squad);return route;
        }
        private static float HorizontalDistance(GlobalPosition a,GlobalPosition b)
        {float x=a.x-b.x,z=a.z-b.z;return Mathf.Sqrt(x*x+z*z);}
        internal static bool NearestPolylinePoint(RoadNetwork network,GlobalPosition point,out GlobalPosition nearest)
        {
            return RoadGeometry.Nearest(network,point,out nearest);
        }
        internal static RoadRoute ProbeReachable(Squad squad,GlobalPosition goal)
        {
            if(!Plugin.RoadNavigation.Value||LevelInfo.i==null)return null;
            var network=LevelInfo.i.roadNetwork;
            if(network==null||!network.Exists())return null;
            var road=new RoadRoute(squad,network);
            road.Rebuild(squad,goal,true);
            return road.FollowingRoads?road:null;
        }
        internal void Rebuild(Squad squad)=>Rebuild(squad,squad.Destination,false);
        private void Rebuild(Squad squad,GlobalPosition goal,bool probe)
        {
            FollowingRoads=false;hasProgressPoint=false;hasRoadPoint=false;connecting=false;compareStreet=false;
            var here=squad.transform.position.ToGlobalPosition();GlobalPosition nearStart,nearGoal;
            if(HorizontalDistance(here,goal)<=Plugin.RoadFinalApproach.Value){Outcome="Final approach";return;}
            if(!NearestPolylinePoint(Network,here,out nearStart)||!NearestPolylinePoint(Network,goal,out nearGoal))
            {Outcome="No reachable native road points";return;}
            if(HorizontalDistance(here,nearStart)>Mathf.Max(500f,Plugin.RoadCorridor.Value))
            {Outcome="Native road more than 500m from start";InfantryDiagnostics.Event("road_rejected",squad,Outcome);return;}
            if(probe&&(!DirectClear(squad,here,nearStart)||!DirectClear(squad,nearGoal,goal)))
            {Outcome="Blocked road connector";return;}
            connector=nearStart;connecting=HorizontalDistance(here,nearStart)>Mathf.Max(1f,Plugin.RoadCorridor.Value*.2f);
            // ClearDestination also invalidates the native cached target using the
            // current unit position, avoiding its <10 m unchanged-target shortcut.
            Agent.ClearDestination();Agent.Pathfind(Network,nearGoal,null);
            var waypoints=F.Get<List<GlobalPosition>>(Agent,"waypoints");
            var nodes=F.Get<List<Node>>(Agent,"nodes");
            float nativeLength=0f;var before=here;
            foreach(var point in waypoints){nativeLength+=HorizontalDistance(before,point);before=point;}
            foreach(var node in nodes){nativeLength+=HorizontalDistance(before,node.position);before=node.position;}
            nativeLength+=HorizontalDistance(before,goal);
            float direct=HorizontalDistance(here,goal);
            if(!probe&&nativeLength>direct*1.5f&&nativeLength-direct>100f&&DirectClear(squad,here,goal))
            {
                Outcome="Clear cross-country route avoids a significantly longer native road detour";
                Agent.ClearDestination();InfantryDiagnostics.Event("road_shortcut",squad,Outcome+" direct="+direct+" road="+nativeLength);return;
            }
            FollowingRoads=waypoints.Count>0||nodes.Count>0;
            if(FollowingRoads&&!probe&&direct<=160f&&!squad.BikeRiding)
            {
                float connectorLength=HorizontalDistance(here,nearStart)+HorizontalDistance(nearStart,nearGoal)+HorizontalDistance(nearGoal,goal);
                streetLimit=Mathf.Max(connectorLength,nativeLength)*.97f;
                compareStreet=streetLimit>direct*1.12f||connecting&&HorizontalDistance(here,nearStart)>direct*.35f;
            }
            Outcome=FollowingRoads?"Native road route to road-nearest destination; physical final connector":"Native graph returned no route";
            InfantryDiagnostics.Event("road_route",squad,Outcome+" points="+waypoints.Count+" nodes="+nodes.Count);
        }
        internal static bool DirectClear(Squad squad,GlobalPosition start,GlobalPosition goal)
        {
            float distance=HorizontalDistance(start,goal);
            if(distance>5000f)return false;
            int count=Mathf.Clamp(Mathf.CeilToInt(distance/25f),2,200);
            Vector3 first=start.ToLocalPosition(),last=first,end=goal.ToLocalPosition();
            float grade=Mathf.Tan(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad);
            for(int i=1;i<=count;i++)
            {
                Vector3 at=Vector3.Lerp(first,end,i/(float)count);at.y=last.y;
                float run=new Vector2(at.x-last.x,at.z-last.z).magnitude;
                if(!WalkSurface.GroundNear(at,squad.Vehicle,null,Plugin.GroundHeight.Value,run*grade+.7f,run*grade+.7f,out var support)||
                   Mathf.Abs(support.y-last.y)>run*grade+.1f||!WalkSurface.Free(support,squad.Vehicle,null)||
                   !WalkSurface.Segment(last,support,squad.Vehicle,null))return false;
                last=support;
            }
            return true;
        }
        internal Vector3 Steer(Squad squad,float speed,out float progressDistance,out bool changedPoint)
        {
            var here=squad.transform.position;var toGoal=squad.Destination.ToLocalPosition()-here;toGoal.y=0;
            changedPoint=false;progressDistance=toGoal.magnitude;
            if(!FollowingRoads)return toGoal;
            if(connecting)
            {
                var entry=connector.ToLocalPosition()-here;entry.y=0;
                if(entry.magnitude>Mathf.Max(1f,Plugin.RoadCorridor.Value*.2f))
                {progressDistance=entry.magnitude;return entry;}
                connecting=false;changedPoint=true;
            }
            if(toGoal.magnitude<=Plugin.RoadFinalApproach.Value)
            {FollowingRoads=false;Outcome="Final approach";changedPoint=true;return toGoal;}
            var steer=Agent.GetSteerpoint(here.ToGlobalPosition(),squad.transform.forward,speed,false);
            if(!steer.HasValue){FollowingRoads=false;Outcome="Native route exhausted; final connector";changedPoint=true;return toGoal;}
            var waypoints=F.Get<List<GlobalPosition>>(Agent,"waypoints");
            if(waypoints.Count>0)
            {
                var next=waypoints[0];changedPoint=!hasProgressPoint||next!=progressPoint;progressPoint=next;hasProgressPoint=true;
                progressDistance=HorizontalDistance(here.ToGlobalPosition(),next);
            }
            var direction=steer.Value.steerVector;direction.y=0;return direction.sqrMagnitude>.0001f?direction:toGoal;
        }
        internal bool InsideCorridor(Vector3 next)
        {
            if(!FollowingRoads||connecting)return true;
            if(!hasRoadPoint||Time.time>=nextRoadQuery||(next-lastRoadQuery).sqrMagnitude>25)
            {
                hasRoadPoint=NearestPolylinePoint(Network,next.ToGlobalPosition(),out cachedRoadPoint);
                lastRoadQuery=next;nextRoadQuery=Time.time+.35f;
            }
            return hasRoadPoint&&HorizontalDistance(next.ToGlobalPosition(),cachedRoadPoint)<=Plugin.RoadCorridor.Value;
        }
        internal GlobalPosition Waypoint(Squad squad){return connecting&&FollowingRoads?connector:hasProgressPoint&&FollowingRoads?progressPoint:squad.Destination;}
    }
}
