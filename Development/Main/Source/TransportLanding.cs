using UnityEngine;
using static NOInfantry.Squads.AIAircraftPolicy;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        // Keep the original close spiral first. Wider rings are surveyed only
        // when an AI is actually dispatched, never while listing carriers.
        const float AirPickupRadius=750f;
        static readonly float[] pickupRings={52,70,95,125,160,205,260,325,400,480,570,660,AirPickupRadius};
        const int SamplesPerRing=16;
        static bool AirPickupSite(Aircraft a,Squad team,out GlobalPosition site,Job alternate=null)
        {
            site=default;
            var start=team.transform.position;
            var center=alternate==null?start:alternate.Point.ToLocalPosition();
            var delta=a.transform.position-center;
            float bearing=Mathf.Atan2(delta.x,delta.z);
            for(int i=0;i<24+pickupRings.Length*SamplesPerRing;i++)
            {
                float radius=i<24?21f+i*.8f:pickupRings[(i-24)/SamplesPerRing];
                // A late diversion may move the touchdown point only within
                // the pilot's existing 80 m correction envelope.
                if(alternate!=null&&radius>80f)break;
                float angle=bearing+i*2.39996323f;
                var sample=center+new Vector3(Mathf.Sin(angle),0f,Mathf.Cos(angle))*radius;
                if(alternate!=null&&ParaFlight.Horizontal(sample-start).sqrMagnitude>AirPickupRadius*AirPickupRadius)continue;
                if(!TryLandSurface(sample,a,out var point)||VcsMedicalEvac.OccupiedPad(a,point)||
                   !SiteSafe(a,point)||!PickupFootprint(a,point)||!WalkToPickup(team,a,start,point))continue;
                site=point.ToGlobalPosition();
                return true;
            }
            return false;
        }

        // The player chooses the route. Screen out distant sites across open
        // water and cliffs without trying to pathfind through individual props.
        static bool WalkToPickup(Squad s,Aircraft a,Vector3 start,Vector3 end)
        {
            float distance=ParaFlight.Horizontal(end-start).magnitude;
            if(distance<=60f)return true;
            int steps=Mathf.CeilToInt(distance/15f);
            float rise=distance/steps*.65f;
            float y=start.y;
            for(int i=1;i<steps;i++)
            {
                var probe=Vector3.Lerp(start,end,(float)i/steps);
                probe.y=y;
                if(!WalkSurface.GroundNear(probe,s.Vehicle,a,.04f,rise,rise,out var floor)||
                   floor.y<=Datum.LocalSeaY+.12f)return false;
                y=floor.y;
            }
            return Mathf.Abs(end.y-y)<=rise;
        }

        // A 1.15 m level tolerance over a 17 m rotor footprint rules out
        // even a continuous 4 degree hillside. Retain the native test first.
        // A second pass permits a gentle grade only if the gear and perimeter
        // agree on one plane. A ridge, ledge or missing support still fails.
        static bool PickupFootprint(Aircraft a,Vector3 site)
        {
            const float gear=4f,grade=.14f,roughness=.32f;
            float radius=Transport.IsIbis(a.definition)?11f:17f;
            // A radial cast can start inside a vehicle that has driven onto
            // the marker since dispatch. Check the center explicitly too.
            if(!WalkSurface.GroundNear(site,a,null,.04f,.3f,.3f,out var center)||
               center.y<=Datum.LocalSeaY+.12f||ObstacleAbove(center)!=null||!WalkSurface.Free(center,a,null))return false;
            bool Sample(Vector3 offset,float limit,out float height)
            {
                height=0;
                if(!WalkSurface.GroundNear(site+offset,a,null,.04f,limit,limit,out var floor)||
                   floor.y<=Datum.LocalSeaY+.12f||ObstacleAbove(floor)!=null||
                   !WalkSurface.Free(floor,a,null)||!WalkSurface.Segment(site,floor,a,null))return false;
                height=floor.y-site.y;
                return true;
            }
            // Close to sea level use the dry support check on every sample.
            bool level=site.y>Datum.LocalSeaY+1.3f&&GroundFootprint(a,site);
            float bound=radius*grade+roughness;
            var slope=Vector3.zero;
            if(!level)
            {
                if(!Sample(Vector3.right*radius,bound,out var east)||!Sample(Vector3.left*radius,bound,out var west)||
                   !Sample(Vector3.forward*radius,bound,out var north)||!Sample(Vector3.back*radius,bound,out var south)||
                   Mathf.Abs(east+west)>2f*roughness||Mathf.Abs(north+south)>2f*roughness)return false;
                slope=new Vector3(east-west,0,north-south)/(2f*radius);
                if(slope.sqrMagnitude>grade*grade)return false;
            }
            foreach(var axis in Perimeter)
            {
                var direction=new Vector3(axis.x,0,axis.y);
                if(!Sample(direction*gear,.65f,out var inner))return false;
                if(level)continue;
                float rise=Vector3.Dot(slope,direction);
                if(Mathf.Abs(inner-rise*gear)>roughness)return false;
                if(axis.x!=0&&axis.y!=0&&(!Sample(direction*radius,bound,out var outer)||
                   Mathf.Abs(outer-rise*radius)>roughness))return false;
            }
            return true;
        }

        // The takeoff handoff rechecks the same point. Only this empty
        // inbound job gets the alternate profile, never a delivery or rescue.
        internal static bool RestoreFootprint(Aircraft a,InfantrySortiePlan plan,Vector3 point)=>
            jobs.TryGetValue(a,out var j)&&j.Kind==Task.Pickup&&!j.UserPilot&&j.Plan==plan?
                PickupFootprint(a,point):GroundFootprint(a,point);

        static float PickupWalk(Job j)=>j.Vehicle is Aircraft&&!j.UserPilot?VcsFerry.Range(j.Team.Vehicle,j.Point):0;
        static string WalkNotice(Job j)
        {
            float distance=PickupWalk(j);
            return distance>60f?"Move your squad to the pickup marker   /   "+Mathf.RoundToInt(distance)+" m":null;
        }
    }
}
