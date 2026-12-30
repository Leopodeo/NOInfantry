using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class LauncherVisualScale
    {
        internal static float Length(GameObject view)
        {
            var inverse=Quaternion.Inverse(view.transform.rotation);var origin=view.transform.position;
            Vector3 low=Vector3.positiveInfinity,high=Vector3.negativeInfinity;bool found=false;
            foreach(var filter in view.GetComponentsInChildren<MeshFilter>(true))
            {
                if(filter.sharedMesh==null)continue;var b=filter.sharedMesh.bounds;
                for(int i=0;i<8;i++)
                {
                    var v=inverse*(filter.transform.TransformPoint(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)))-origin);
                    low=Vector3.Min(low,v);high=Vector3.Max(high,v);found=true;
                }
            }
            foreach(var skin in view.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if(skin.sharedMesh==null)continue;var b=skin.localBounds;
                for(int i=0;i<8;i++)
                {
                    var v=inverse*(skin.transform.TransformPoint(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)))-origin);
                    low=Vector3.Min(low,v);high=Vector3.Max(high,v);found=true;
                }
            }
            return found?Mathf.Max((high-low).x,Mathf.Max((high-low).y,(high-low).z)):0;
        }
        internal static void Normalize(GameObject view,string name)
        {
            float length=Length(view);if(length<.001f)return;
            float desired=name=="MANPADS"?1.45f:name=="AT145"?1.1f:name=="LightRPG"?.82f:name=="Grenade"?.56f:1f;
            float correction=desired/length;
            if(float.IsNaN(correction)||float.IsInfinity(correction))return;
            view.transform.localScale*=correction;
            if(correction<.5f||correction>2f)Plugin.Log.LogInfo("Weapon visual scale corrected: "+name+" ("+view.name+") "+length.ToString("0.000")+"m -> "+desired.ToString("0.00")+"m");
        }
    }
    // Imported hierarchy scales can change after animation samples a pose.
    [DefaultExecutionOrder(950)]
    internal sealed class LauncherScaleGuard:MonoBehaviour
    {
        private string kind;private Vector3 parentScale,localScale;
        internal void Bind(string value){kind=value;Correct();}
        private void Correct(){LauncherVisualScale.Normalize(gameObject,kind);parentScale=transform.parent==null?Vector3.one:transform.parent.lossyScale;localScale=transform.localScale;}
        private void LateUpdate(){if(kind!=null&&((transform.parent==null?Vector3.one:transform.parent.lossyScale)!=parentScale||transform.localScale!=localScale))Correct();}
    }
}
