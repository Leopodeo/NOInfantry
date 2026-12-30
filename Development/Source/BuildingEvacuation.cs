using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class UrbanShelter
    {
        // On a blocked frontage, give passing traffic a moment. Then look for
        // another pavement, keeping everyone in their current relative order.
        // Every interior sample and the exit face must belong to one shell.
        private static bool AlternateExit(Squad s,UrbanWindowLine line,ushort mask,GlobalPosition[] from,GlobalPosition[] to)
        {
            var b=s.ShelterBuilding;
            if(!b||line.Outward.sqrMagnitude<.8f)return false;
            var across=Vector3.Cross(line.Outward,Vector3.up);
            var bias=s.HasDestination?ParaFlight.Horizontal(s.Destination.ToLocalPosition()-s.transform.position):Vector3.zero;
            if(Vector3.Dot(bias,across)<0)across=-across;
            for(int i=0;i<3;i++)
            {
                var outwards=i==0?across:i==1?-across:-line.Outward;
                if(!OtherFacade(s,b,outwards,mask,from,to))continue;
                InfantryDiagnostics.Event("city_exit_alternate",s,b.name+" different frontage");
                return true;
            }
            return false;
        }

        private static readonly List<Collider> roomShells=new List<Collider>(8);
        // Inspect only the occupied structure. An overhanging prop, bridge or
        // rooftop detail must not choose the collider used for evacuation.
        private static Collider RoomShell(MapBuilding building,Vector3 room)
        {
            building.GetComponentsInChildren(false,roomShells);
            try
            {
                foreach(var c in roomShells)
                {
                    if(!c||!c.enabled||c.isTrigger||c.gameObject.layer!=PhysicsLayers.Statics||
                        c.GetComponentInParent<MapBuilding>()!=building)continue;
                    var bounds=c.bounds;
                    if(!bounds.Contains(room+Vector3.up*1.1f))continue;
                    float rise=bounds.max.y+.45f-room.y;
                    if(rise>1.6f&&c.Raycast(new Ray(room+Vector3.up*rise,Vector3.down),out _,rise-1.6f))
                        return c;
                }
                return null;
            }
            finally{roomShells.Clear();}
        }

        private static bool OtherFacade(Squad s,MapBuilding building,Vector3 direction,ushort mask,
            GlobalPosition[] from,GlobalPosition[] to)
        {
            const float reach=22f;
            float walk=0;
            bool lineFound=false;
            Vector3 face=default;
            Collider shell=null;
            // Each room is inside the collider. Find an outward surface from
            // the pavement side. Use the same physical shell for every body.
            for(int i=0;i<from.Length;i++)
            {
                if((mask&(1<<i))==0){to[i]=from[i];continue;}
                var at=from[i].ToLocalPosition();
                if(!lineFound)
                {
                    shell=RoomShell(building,at);
                    if(!shell)return false;
                }
                var probe=at+direction*reach+Vector3.up*1.12f;
                if(!shell.Raycast(new Ray(probe,-direction),out var hit,reach)||
                    Vector3.Dot(hit.normal,direction)<.965f)return false;
                if(lineFound&&Mathf.Abs(Vector3.Dot(hit.point-face,direction))>.16f)return false;
                face=hit.point;lineFound=true;
                walk=Mathf.Max(walk,reach-hit.distance+1.06f);
            }
            if(!lineFound||walk>reach)return false;
            for(int i=0;i<from.Length;i++)
            {
                if((mask&(1<<i))==0)continue;
                var at=from[i].ToLocalPosition();
                float inside=Vector3.Dot(face-at,direction);
                if(inside<.18f)return false;
                float high=shell.bounds.max.y+.45f;
                for(float step=.55f;step<inside-.04f;step+=.55f)
                {
                    var p=at+direction*step;
                    p.y=high;
                    if(!shell.Raycast(new Ray(p,Vector3.down),out _,high-at.y-1.6f))return false;
                }
                var edge=at+direction*(inside+.46f);
                if(!WalkSurface.GroundNear(edge,s.Vehicle,null,.04f,.78f,.75f,out var floor)||
                    !WalkSurface.Free(floor,s.Vehicle,null)||
                    !WalkSurface.Step(floor,at+direction*walk,s.Vehicle,null,.04f,out var goal)||
                    !WalkSurface.Free(goal,s.Vehicle,null)||Mathf.Abs(goal.y-at.y)>.76f||
                    (goal-s.transform.position).sqrMagnitude>23.75f*23.75f||
                    !LaneClear(s,mask,floor-direction*.46f,goal)||
                    !ClearThreshold(s,building,goal,at))return false;
                to[i]=goal.ToGlobalPosition();
            }
            return true;
        }

        private static readonly RaycastHit[] thresholdHits=new RaycastHit[32];

        // A building on a hillside can sit over a sloping terrain sheet. Its
        // pavement is not the floor height several metres behind the facade.
        // Raise a room only to actual walkable terrain. Never climb over debris,
        // other buildings or vehicles. Check the full lane again afterwards.
        private static bool ClearEntryLane(Squad s,MapBuilding building,Vector3 street,ref Vector3 room)
        {
            if(ClearThreshold(s,building,street,room,out var obstruction))return true;
            if(!obstruction.collider||!WalkSurface.Landscape(obstruction,.7f))return false;
            var ground=obstruction.collider;
            if(!ground.Raycast(new Ray(room+Vector3.up*1.04f,Vector3.down),out var floor,1.08f)||
                floor.normal.y<.7f||floor.point.y<=room.y||floor.point.y-room.y>.92f)return false;
            var raised=room;
            raised.y=floor.point.y+.04f;
            if(Mathf.Abs(raised.y-street.y)>1.2f||RoomShell(building,raised)==null||
                !ClearThreshold(s,building,street,raised))return false;
            room=raised;
            return true;
        }

        // Ground probes start some distance off the wall. A post or vehicle
        // corner flush against the facade can still cut into that last half
        // metre. Sweep the actual body from the free end through the wall.
        // Only the occupied building itself is traversable during this leg.
        private static bool ClearThreshold(Squad s,MapBuilding building,Vector3 street,Vector3 room)
            =>ClearThreshold(s,building,street,room,out _);
        private static bool ClearThreshold(Squad s,MapBuilding building,Vector3 street,Vector3 room,out RaycastHit obstruction)
        {
            obstruction=default;
            if(!building||!WalkSurface.Free(street,s.Vehicle,null))return false;
            var movement=room-street;
            float length=movement.magnitude;
            if(length<.01f)return true;
            int n=Physics.CapsuleCastNonAlloc(street+Vector3.up*.5f,street+Vector3.up*1.4f,
                .29f,movement/length,thresholdHits,length,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            if(n>=thresholdHits.Length)return false;
            for(int i=0;i<n;i++)
            {
                var c=thresholdHits[i].collider;
                if(!c||WalkSurface.Ignore(c,s.Vehicle,null)||c.GetComponentInParent<MapBuilding>()==building)continue;
                obstruction=thresholdHits[i];
                return false;
            }
            return true;
        }

        private static bool LaneClear(Squad s,ushort movers,Vector3 from,Vector3 to)
        {
            if(!StreetSpacing.ClearOfGroups(s,from,to,.58f))return false;
            var span=ParaFlight.Horizontal(to-from);
            for(int i=0;i<s.Members.Length;i++)
            {
                if((movers&(1<<i))!=0||!Alive(s,i))continue;
                var delta=s.Members[i].Part.transform.position-from;
                if(Mathf.Abs(delta.y)>.92f)continue;
                delta.y=0f;
                float t=Mathf.Clamp01(Vector3.Dot(span,delta)/Mathf.Max(.001f,span.sqrMagnitude));
                if((delta-span*t).sqrMagnitude<.53f*.53f)return false;
            }
            return true;
        }
    }
}
