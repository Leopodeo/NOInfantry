using UnityEngine;

namespace NOInfantry.Squads
{
    // Ordinary moving formation slots can be on the other side of a facade.
    // Steer on the walker's side before a literal body check stops the stride.
    // No collision exemption. The corrected step is tested like any other.
    internal struct StreetShoulder
    {
        private static readonly RaycastHit[] hits=new RaycastHit[16];
        private Vector3 normal;
        private GlobalPosition wall;
        private float refresh;

        private void Probe(Vector3 at,Vector3 direction,float reach,ref float nearest)
        {
            // Smaller than the hard body radius so a cast starting alongside
            // a wall still sees the face. Ignore the road and overhead geometry.
            int count=Physics.SphereCastNonAlloc(at,.21f,direction,hits,reach,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
            if(count>=hits.Length)return;
            for(int i=0;i<count;i++)
            {
                var h=hits[i];
                if(h.distance<=.001f||Mathf.Abs(h.normal.y)>.25f||
                    h.collider is TerrainCollider||!h.collider||
                    !h.collider.GetComponentInParent<MapBuilding>())continue;
                var n=ParaFlight.Horizontal(h.normal).normalized;
                float clearance=Vector3.Dot(at-h.point,n);
                if(clearance<.17f||clearance>=nearest||Vector3.Dot(n,direction)>-.04f)continue;
                nearest=clearance;
                normal=n;
                wall=h.point.ToGlobalPosition();
            }
        }

        internal Vector3 Steer(Vector3 foot,Vector3 velocity,Vector3 advance,Vector3 center,int index)
        {
            float speed=velocity.magnitude;
            if(speed<.08f)return velocity;
            if(Time.time>=refresh)
            {
                var chest=foot+Vector3.up*.99f;
                normal=default;
                float nearest=1.6f;
                Probe(chest,velocity/speed,Mathf.Clamp(.38f*speed,.9f,2.1f),ref nearest);
                // Sample both shoulders on a parallel walk, including the case
                // where the member has already turned away from the contact.
                if(nearest>.56f&&Physics.CheckSphere(chest,.79f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                {
                    var side=Vector3.Cross(Vector3.up,advance);
                    Probe(chest,side,.62f,ref nearest);
                    Probe(chest,-side,.62f,ref nearest);
                }
                refresh=Time.time+(normal.sqrMagnitude>.5f?.079f:.125f)+.005f*(index%4);
            }
            if(normal.sqrMagnitude<.5f)return velocity;
            float distance=Vector3.Dot(foot-wall.ToLocalPosition(),normal);
            if(distance<.16f||distance>1.65f)return velocity;
            float inward=Vector3.Dot(velocity,normal);
            float needed=Mathf.Min((.62f-distance)*3.1f,speed*.48f);
            if(inward>=needed)return velocity;
            Vector3 tangent=advance-normal*Vector3.Dot(advance,normal);
            // On a bend the squad can already be travelling down the next
            // street. A trailing member may still face the previous wall
            // head-on. Retain the side the squad actually passed on when
            // there is a substantial lateral gap, never guess at a dead end.
            if(tangent.sqrMagnitude<.19f)
            {
                var towardSquad=ParaFlight.Horizontal(center-foot);
                tangent=towardSquad-normal*Vector3.Dot(towardSquad,normal);
                if(tangent.sqrMagnitude<1.2f*1.2f||towardSquad.sqrMagnitude>10f*10f)
                    return velocity;
            }
            tangent.Normalize();
            float along=Mathf.Max(Vector3.Dot(velocity,tangent),.71f*speed);
            return Vector3.ClampMagnitude(tangent*along+normal*needed,speed);
        }
    }
}
