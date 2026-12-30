using System;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Short-lived per-deployment cache. A ramp is a moving native mesh, not a
    // straight line between two nominal anchors; marching above that line can
    // leave soldiers floating above (or embedded in) the open ramp.
    internal sealed class RampSurface
    {
        private readonly Transform ramp;
        private readonly Collider[] surfaceColliders;
        private readonly Vector3[] vertices;
        private readonly int[] triangles;
        private const int MaxFallbackTriangles=4096;

        private RampSurface(Transform mesh,Mesh shared,Collider[] plates=null)
        {
            ramp=mesh;
            surfaceColliders=plates??mesh.GetComponents<Collider>()
                .Where(c=>c!=null&&c.enabled&&!c.isTrigger).ToArray();
            try
            {
                if(shared!=null&&shared.isReadable&&shared.triangles.Length/3<=MaxFallbackTriangles)
                {vertices=shared.vertices;triangles=shared.triangles;}
            }
            catch(Exception ex)
            {
                // Non-readable Unity import meshes are allowed; use the native
                // ramp collider if present and the original anchor as fallback.
                Plugin.Log.LogWarning("Ramp geometry surface fallback unavailable: "+ex.Message);
            }
            if(surfaceColliders.Length==0&&vertices==null)
                Plugin.Log.LogWarning("Infantry ramp lacks a usable walkable mesh/collider; using corrected ramp anchors only.");
        }

        internal static RampSurface For(Aircraft carrier)
        {
            if(carrier==null)return null;
            var e=DeploymentGeometry.For(carrier);
            if(e?.Ramp==null||e.Mesh==null)return null;
            var plates=HelicopterTransport.Behemoth(carrier.definition)&&e.Normal!=null
                ? e.Normal.GetComponentsInChildren<Collider>(true).Where(c=>c.name=="rampPlate"&&!c.isTrigger).ToArray()
                : null;
            return new RampSurface(e.Ramp,e.Mesh,plates);
        }

        // A world-vertical ray through the animated ramp, never through the
        // aircraft roof. Accept only support close to the authored cabin path.
        // It is intentionally only called while feet are travelling ON the ramp.
        internal bool TryFoot(Vector3 approximate,out Vector3 corrected)
        {
            corrected=approximate;
            if(ramp==null)return false;
            var origin=approximate+Vector3.up*1.0f;
            var ray=new Ray(origin,Vector3.down);
            float best=float.MaxValue;
            Vector3 foot=approximate;
            foreach(var collider in surfaceColliders)
            {
                if(collider==null||!collider.enabled)continue;
                RaycastHit hit;
                if(collider.Raycast(ray,out hit,2.1f)&&hit.normal.y>.4f)
                {
                    float delta=Mathf.Abs(hit.point.y-approximate.y);
                    if(delta<1.0f&&delta<best){best=delta;foot=hit.point;}
                }
            }
            // Native ramp colliders may be absent; sample its *rendered* mesh.
            // The ray is converted to ramp-local space so a moving hinged ramp
            // still produces correct world-foot heights.
            if(vertices!=null&&triangles!=null)
            {
                Vector3 localOrigin=ramp.InverseTransformPoint(origin);
                Vector3 localDirection=(ramp.InverseTransformPoint(origin+Vector3.down)-localOrigin).normalized;
                for(int k=0;k+2<triangles.Length;k+=3)
                {
                    var a=vertices[triangles[k]];
                    var b=vertices[triangles[k+1]];
                    var c=vertices[triangles[k+2]];
                    var ab=b-a;var ac=c-a;
                    var worldNormal=ramp.TransformDirection(Vector3.Cross(ab,ac).normalized);
                    if(Mathf.Abs(worldNormal.y)<.4f)continue;
                    var p=Vector3.Cross(localDirection,ac);
                    float det=Vector3.Dot(ab,p);
                    if(Mathf.Abs(det)<.000001f)continue;
                    float invDet=1f/det;
                    var t=localOrigin-a;
                    float u=Vector3.Dot(t,p)*invDet;
                    if(u<-.0001f||u>1.0001f)continue;
                    var q=Vector3.Cross(t,ab);
                    float v=Vector3.Dot(localDirection,q)*invDet;
                    if(v<-.0001f||u+v>1.0001f)continue;
                    float along=Vector3.Dot(ac,q)*invDet;
                    if(along<0||along>2.1f)continue;
                    var point=ramp.TransformPoint(localOrigin+localDirection*along);
                    // Prefer the visible top surface, not the internal face of
                    // a thick double-sided ramp mesh.
                    float delta=Mathf.Abs(point.y-approximate.y);
                    if(delta<1.0f&&(delta<best-.015f||Mathf.Abs(delta-best)<=.015f&&point.y>foot.y))
                    {best=delta;foot=point;}
                }
            }
            if(best==float.MaxValue)return false;
            corrected=new Vector3(approximate.x,foot.y+.025f,approximate.z);
            return true;
        }
        internal bool TryExit(Vector3 entry,Vector3 exit,out Vector3 corrected)
        {
            // The exact bounds edge can lie just beyond the last triangle.
            // Sample inside the actual moving surface and extend its slope.
            var inward=entry-exit;inward.y=0;inward.Normalize();Vector3 a,b;
            corrected=exit;
            if(!TryFoot(exit+inward*.08f,out a))return false;
            corrected.y=TryFoot(exit+inward*.16f,out b)?2*a.y-b.y:a.y;
            return true;
        }
    }
}
