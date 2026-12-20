using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class InfantryViewCache
    {
        private static Camera camera;
        private static Vector3 lastPosition;
        private static float nextRefresh;
        private static readonly Plane[] planes=new Plane[6];private static int planeFrame=-1;
        internal static bool Visible(Vector3 at,float distance){Near(at,distance);if(camera==null)return true;if((camera.transform.position-at).sqrMagnitude>distance*distance)return false;if(planeFrame!=Time.frameCount){planeFrame=Time.frameCount;GeometryUtility.CalculateFrustumPlanes(camera,planes);}return GeometryUtility.TestPlanesAABB(planes,new Bounds(at+Vector3.up,Vector3.one*4));}
        internal static bool Near(Vector3 at,float meters)
        {
            if(Time.unscaledTime>=nextRefresh)
            {
                nextRefresh=Time.unscaledTime+.4f;
                camera=Camera.main;
                if(camera!=null)lastPosition=camera.transform.position;
            }
            // Unknown camera: stay conservative and update normal movement.
            return camera==null||(lastPosition-at).sqrMagnitude<=meters*meters;
        }
        internal static Vector3 Position {get{Near(Vector3.zero,1000000f);return lastPosition;}}
    }
}
