using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class InfantryViewCache
    {
        private static Camera camera;
        private static Vector3 lastPosition;
        private static float nextRefresh;
        private static readonly Plane[] planes=new Plane[6];private static int planeFrame=-1;
        internal static bool Visible(Vector3 at,float distance,float boundsSize=4f){Near(at,distance);if(camera==null)return true;if((camera.transform.position-at).sqrMagnitude>distance*distance)return false;if(planeFrame!=Time.frameCount){planeFrame=Time.frameCount;GeometryUtility.CalculateFrustumPlanes(camera,planes);}return GeometryUtility.TestPlanesAABB(planes,new Bounds(at+Vector3.up,Vector3.one*boundsSize));}
        private static int projectionFrame=-1;
        private static float projectionScale;
        private static bool orthographic;
        internal static bool DetailedPose(Vector3 at,float distance,float modelSize)
        {
            if(!Near(at,distance))return false;
            if(Near(at,Mathf.Min(distance,500f)))return true;
            if(camera==null)return false;
            // Match approximate Unity screen-relative LOD selection when zoomed
            // instead of making every visible 5 km soldier sample a full rig.
            if(projectionFrame!=Time.frameCount)
            {
                projectionFrame=Time.frameCount;
                orthographic=camera.orthographic;
                float scale=orthographic?2f*camera.orthographicSize:
                    2f*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
                projectionScale=Mathf.Max(.001f,scale);
            }
            float denominator=orthographic?projectionScale:
                projectionScale*Mathf.Max(.01f,Vector3.Distance(camera.transform.position,at));
            return Mathf.Max(.1f,modelSize)*QualitySettings.lodBias/denominator>=SoldierModel.DetailedLODHeight*.85f;
        }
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
