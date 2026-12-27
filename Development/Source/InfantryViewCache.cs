using System.Collections.Generic;
using UnityEngine;
namespace NOInfantry.Squads
{
    // CameraStateManager finishes its LateUpdate at order 2. Run only the
    // visual gait here, ahead of the skinned rigs at 500. The squad's native
    // motion, equipment and network callbacks keep their existing ordering.
    [DefaultExecutionOrder(450)]
    internal sealed class InfantryGaitPass : MonoBehaviour
    {
        private static InfantryGaitPass instance;
        private readonly List<Squad> pending=new List<Squad>();
        private int frame=-1;

        internal static void Schedule(Squad squad)
        {
            if(!instance)instance=Plugin.Instance.gameObject.AddComponent<InfantryGaitPass>();
            int current=Time.frameCount;
            if(instance.frame!=current)
            {
                instance.frame=current;
                instance.pending.Clear();
            }
            instance.pending.Add(squad);
        }

        private void LateUpdate()
        {
            InfantryViewCache.AfterCameraUpdate();
            if(frame==Time.frameCount)
                foreach(var squad in pending)
                    if(squad&&squad.isActiveAndEnabled)squad.RenderGait();
            pending.Clear();
        }
    }

    // One coherent projection snapshot per rendered frame, shared by every rig.
    // Avoid reading camera.transform, vertical FOV and LOD bias per soldier.
    internal static class InfantryViewCache
    {
        private static Camera camera;
        private static Vector3 lastPosition;
        private static float nextRefresh, projectionScale, minimumScale;
        private static int sampled=-1,planeFrame=-1;
        private static bool orthographic;
        private static readonly Plane[] planes=new Plane[6];
        internal static void AfterCameraUpdate()
        {
            // An earlier Update may have queried the view during a transfer.
            // Rebuild both the projection and its planes on the next query.
            sampled=planeFrame=-1;
        }
        private static void Snapshot()
        {
            int frame=Time.frameCount;
            if(sampled==frame)return;
            sampled=frame;
            if(camera==null||!camera.isActiveAndEnabled||Time.unscaledTime>=nextRefresh)
            {
                nextRefresh=Time.unscaledTime+.20f;
                camera=Camera.main;
            }
            if(camera==null)return;
            lastPosition=camera.transform.position;
            orthographic=camera.orthographic;
            projectionScale=Mathf.Max(.001f,orthographic?2f*camera.orthographicSize:
                2f*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f));
            minimumScale=Mathf.Max(.1f,QualitySettings.lodBias)/
                (projectionScale*SoldierModel.DetailedLODHeight*.78f);
        }
        internal static bool Visible(Vector3 at,float distance,float boundsSize=4f)
        {
            Snapshot();
            if(camera==null)return true;
            if((lastPosition-at).sqrMagnitude>distance*distance)return false;
            if(planeFrame!=sampled){planeFrame=sampled;GeometryUtility.CalculateFrustumPlanes(camera,planes);}
            return GeometryUtility.TestPlanesAABB(planes,new Bounds(at+Vector3.up,Vector3.one*boundsSize));
        }
        internal static bool DetailedPose(Vector3 at,float distance,float modelSize)
        {
            Snapshot();
            if(camera==null)return true;
            float sq=(lastPosition-at).sqrMagnitude;
            if(sq>distance*distance)return false;
            // Keep a transition margin in front of Unity's renderer switch. When
            // the visible LOD is the walking silhouette it still receives its
            // animation, even at 5 km. A narrow optic expands the high-detail zone.
            float reach=Mathf.Max(.1f,modelSize)*minimumScale;
            return sq<=100f*100f||(orthographic?reach>=1f:sq<=reach*reach);
        }
        internal static bool Near(Vector3 at,float meters)
        {
            Snapshot();
            return camera==null||(lastPosition-at).sqrMagnitude<=meters*meters;
        }
        internal static Vector3 Position {get{Snapshot();return lastPosition;}}
        internal static Camera CameraForRig {get{Snapshot();return camera;}}
    }
}
