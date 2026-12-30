using UnityEngine;

namespace NOInfantry.Squads
{
    // A wreck can replace a live hull around a walker. A new search cannot
    // expand if the first capsule test touches that same hull on every side.
    // Only existing overlaps count. A shallow box overlap also permits a short
    // outward correction when a ground walker starts inside a placed prop.
    internal struct WalkerClearance
    {
        private static readonly Collider[] touching=new Collider[24];
        private static readonly Collider[] nextHits=new Collider[24];
        private static readonly Vector3[] normals=new Vector3[24];
        // Unowned game wrecks can consist of differently named pieces.
        // Cache hierarchy classification for one frame only.
        private struct PartKind {internal int Frame;internal Collider Shape;internal bool Debris;}
        private static readonly PartKind[] kinds=new PartKind[128];
        private static readonly float[] distances={.16f,.34f,.65f,1.05f,1.6f,2.2f,2.85f,3.65f,4.6f,5.6f};
        private static readonly Vector3[] directions=BuildDirections();
        private static Vector3[] BuildDirections()
        {
            var values=new Vector3[16];
            for(int i=0;i<values.Length;i++)
                values[i]=Quaternion.Euler(0,360f*i/values.Length,0)*Vector3.forward;
            return values;
        }

        private Vector3 direction;
        private float retry, remaining;
        internal bool Active=>remaining>.001f;
        private static int Contacts(Vector3 position,Collider[] destination)
        {
            // Union of the ordinary standing capsule and the raised step probe.
            return Physics.OverlapCapsuleNonAlloc(position+Vector3.up*.5f,position+Vector3.up*1.75f,
                .29f,destination,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
        }
        internal static bool VehicleBody(Collider shape)
        {
            if(shape==null||shape is TerrainCollider)return false;
            var unit=WalkSurface.Owner(shape);
            if(unit is GroundVehicle)return true;
            return Wreck(shape);
        }
        internal static bool OnlyExistingHulls(Vector3 from,Vector3 to,Unit owner,Unit carrier)
        {
            int before=Contacts(from,touching),after=Contacts(to,nextHits);
            if(before>=touching.Length||after>=nextHits.Length)return false;
            for(int i=0;i<after;i++)
            {
                var c=nextHits[i];
                if(c==null||WalkSurface.Ignore(c,owner,carrier))continue;
                if(!VehicleBody(c))return false;
                int j=0;
                while(j<before&&touching[j]!=c)j++;
                if(j==before)return false;
            }
            return true;
        }
        internal static bool Wreck(Collider shape)
        {
            if(shape==null||shape is TerrainCollider)return false;
            ref var k=ref kinds[shape.GetInstanceID()&127];
            int frame=Time.frameCount;
            if(k.Frame==frame&&ReferenceEquals(k.Shape,shape))return k.Debris;
            k.Frame=frame;k.Shape=shape;k.Debris=false;
            var bounds=shape.bounds;
            if(bounds.size.y>7f || bounds.size.x>20f || bounds.size.z>20f)return false;
            // A debris component is authoritative. Some older ground vehicle
            // prefabs only have a named shell. Leave ordinary scenery solid.
            if(shape.GetComponentInParent<Wreckage>())return k.Debris=true;
            for(var node=shape.transform;node!=null&&node!=Datum.origin;node=node.parent)
                if(node.name.IndexOf("_destroyed",System.StringComparison.OrdinalIgnoreCase)>=0)return k.Debris=true;
            return false;
        }
        private static bool Outward(Vector3 heading,int count)
        {
            for(int i=0;i<count;i++)
                if(Vector3.Dot(heading,normals[i])<-.0001f)return false;
            return true;
        }

        // Re-evaluate the exact contacts for each short step. A moving vehicle
        // does not grant permission to continue passing through a cleared shape.
        // An engineer prop can appear around a character that is already here.
        // Resolve only the shallow overlap of an upright box, toward its closest
        // horizontal face. Never turn general scenery into a traversable surface.
        private static bool BoxNormal(Collider c,Vector3 at,out Vector3 normal)
        {
            normal=default;
            if(!(c is BoxCollider box)||Mathf.Abs(c.transform.up.y)<.98f||WalkSurface.Owner(c)!=null)return false;
            var t=box.transform;
            var local=t.InverseTransformPoint(at)-box.center;
            var dims=box.size*.5f;
            var scale=t.lossyScale;
            if(Mathf.Abs(local.y)>dims.y)return false;
            float dx=(dims.x-Mathf.Abs(local.x))*Mathf.Abs(scale.x);
            float dz=(dims.z-Mathf.Abs(local.z))*Mathf.Abs(scale.z);
            if(Mathf.Min(dx,dz)>1.12f)return false;
            var closest=ParaFlight.Horizontal(at-box.ClosestPoint(at));
            if(closest.sqrMagnitude>.00001f)normal=closest.normalized;
            else normal=ParaFlight.Horizontal(t.TransformVector(dx<dz?Vector3.right*Mathf.Sign(local.x):
                    Vector3.forward*Mathf.Sign(local.z))).normalized;
            return normal.sqrMagnitude>.99f;
        }
        internal bool TryStep(Vector3 from,Unit owner,Unit carrier,float offset,float stride,out Vector3 to,bool scenery=false)
        {
            to=from;
            if(stride<=0f || Time.time<retry)return false;
            bool walking=Active;
            retry=Time.time+.36f;
            int n=Contacts(from,touching);
            if(n==touching.Length){remaining=0;return false;}
            int count=0;
            for(int i=0;i<n;i++)
            {
                var c=touching[i];
                if(c==null || WalkSurface.Ignore(c,owner,carrier))continue;
                var middle=from+Vector3.up;
                if(!VehicleBody(c))
                {
                    if(!scenery||!BoxNormal(c,middle,out var away)){remaining=0;return false;}
                    normals[count]=away;touching[count++]=c;
                    continue;
                }
                var closest=c is MeshCollider m && !m.convex ? c.bounds.ClosestPoint(middle) : c.ClosestPoint(middle);
                Vector3 outward=Vector3.ProjectOnPlane(middle-closest,Vector3.up);
                if(outward.sqrMagnitude<.00001f)
                    outward=Vector3.ProjectOnPlane(middle-c.bounds.center,Vector3.up);
                normals[count]=outward.normalized;
                touching[count++]=c;
            }
            if(count==0){remaining=0;return false;}
            if(!walking || !Outward(direction,count))
            {
                remaining=0;
                // The shortest validated way out wins, independent of the order
                // destination. Never choose to walk through to the far side.
                foreach(float d in distances)
                {
                    float best=-1f;
                    // A pair of opposing hull contacts may leave only a
                    // tangent along their seam. A fixed set of 16 angles can
                    // miss both valid directions on a rotated street.
                    for(int j=0;j<directions.Length+3*count;j++)
                    {
                        Vector3 heading;
                        if(j<directions.Length)heading=directions[j];
                        else
                        {
                            int extra=j-directions.Length;
                            heading=normals[extra/3];
                            if(heading.sqrMagnitude<.8f)continue;
                            if(extra%3!=0)heading=Vector3.Cross(Vector3.up,heading)*(extra%3==1?1:-1);
                        }
                        if(!Outward(heading,count))continue;
                        float quality=Vector3.Dot(heading,normals[0]);
                        if(quality<=best)continue;
                        var sample=from+heading*d;
                        if(!WalkSurface.GroundNear(sample,owner,carrier,offset,.65f,.6f,out var floor) ||
                            !WalkSurface.Free(floor,owner,carrier) ||
                            !WalkSurface.Free(floor+Vector3.up*.35f,owner,carrier))continue;
                        direction=heading;
                        remaining=d;
                        best=quality;
                    }
                    if(remaining>0f)break;
                }
            }
            if(!Active)return false;
            float walk=Mathf.Min(.16f,Mathf.Min(stride,remaining));
            if(!WalkSurface.GroundNear(from+direction*walk,owner,carrier,offset,.22f,.22f,out var next))
            {remaining=0;return false;}
            int hits=Contacts(next,nextHits);
            if(hits==nextHits.Length){remaining=0;return false;}
            for(int i=0;i<hits;i++)
            {
                var c=nextHits[i];
                if(c==null || WalkSurface.Ignore(c,owner,carrier))continue;
                int j=0;
                while(j<count && c!=touching[j])j++;
                if(j==count){remaining=0;return false;}
            }
            remaining-=walk;
            retry=0f;
            to=next;
            return true;
        }
    }
}
