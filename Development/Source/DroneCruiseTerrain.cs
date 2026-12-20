using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class DroneCruiseTerrain
    {
        private const float CrossingClearance=14f;
        private const float ProbeRadius=2f;

        internal static float Altitude(DroneFlight drone, Vector3 at, out float speedLimit)
        {
            float horizon=Mathf.Clamp(Mathf.Max(drone.Speed,drone.CruiseSpeed)*7f,210f,620f);
            var track=Vector3.ProjectOnPlane(drone.Velocity,Vector3.up).normalized;
            if(track.sqrMagnitude<.01f)track=drone.Direction;
            var heading=drone.Direction;
            float high=drone.TerrainHeight;
            speedLimit=float.PositiveInfinity;

            // Flight motion can lag the new heading during a turn. Track the
            // actual path, then look along the nose if the two have diverged.
            Probe(at,track,horizon,7,ref high,ref speedLimit);
            if(Vector3.Dot(track,heading)<.98f)
                Probe(at,heading,horizon*.65f,4,ref high,ref speedLimit);
            bool crest=high>drone.TerrainHeight+20f;
            if(crest)
            {
                drone.CruiseCrest=new Vector3(at.x,high,at.z).ToGlobalPosition();
                drone.CruiseCrestUntil=Time.time+1.6f;
            }
            // Once above a narrow ridge, the horizontal sweep stops seeing
            // it. Keep a short clearance margin while crossing its top.
            if(Time.time<drone.CruiseCrestUntil)
            {
                high=Mathf.Max(high,drone.CruiseCrest.ToLocalPosition().y);
                return high+Mathf.Max(drone.CruiseHeight,50f);
            }
            return high+drone.CruiseHeight;
        }

        private static void Probe(Vector3 at,Vector3 direction,float horizon,int samples,ref float high,ref float limit)
        {
            for(int i=1;i<=samples;i++)
            {
                float distance=horizon*i/samples;
                Note(at,ReconDrones.Terrain(at+direction*distance),distance,ref high,ref limit);
            }

            // A ridge, wall or the edge of a deck may sit between height samples.
            int surfaces=PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask;
            if(!Physics.SphereCast(at,ProbeRadius,direction,out var hit,horizon,surfaces,QueryTriggerInteraction.Ignore))return;
            float obstacle=ReconDrones.Terrain(hit.point+direction*.75f);
            if(hit.collider is BoxCollider box)
                obstacle=Mathf.Max(obstacle,box.bounds.max.y);
            Note(at,obstacle,hit.distance,ref high,ref limit);
        }

        private static void Note(Vector3 at,float surface,float distance,ref float high,ref float limit)
        {
            high=Mathf.Max(high,surface);
            float climb=surface+CrossingClearance-at.y;
            if(climb<=5f)return;
            // Leave time to pitch and descend less aggressively near the crest.
            float available=Mathf.Max(0f,distance-18f);
            limit=Mathf.Min(limit,Mathf.Max(17f,available*19f/climb));
        }
    }
}
