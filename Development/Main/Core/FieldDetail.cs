using UnityEngine;
namespace NOInfantry.Squads
{
    // One cached binding per rig. This reuses the original renderers, skin
    // weights, pose and material batches. The outer LODGroup still owns the
    // single-renderer distant walker. Never replace a foreign mesh at a transition.
    internal struct FieldDetail
    {
        MeshFilter head;
        SkinnedMeshRenderer weapon,uniform;
        Mesh rifle,rifleLite,dress,dressLite;
        bool initialized,small,bound;
        static int frame=-1;
        static float projected;
        static bool ortho;
        internal void Bind(Renderer[] renderers)
        {
            this=default;
            foreach(var r in renderers)
            {
                if(!r)continue;
                if(r is SkinnedMeshRenderer skin)
                {
                    var mesh=skin.sharedMesh;
                    if(!mesh)continue;
                    if(!weapon&&FieldWeapons.Pair(mesh,out rifle,out rifleLite))weapon=skin;
                    if(!uniform&&FieldUniform.Pair(mesh,out dress,out dressLite))uniform=skin;
                }
                else if(r.name=="Ibis soldier head")head=r.GetComponent<MeshFilter>();
            }
            bound=head||weapon||uniform;
        }
        internal void Project(Vector3 feet,Camera camera)
        {
            if(!bound||!camera)return;
            if(frame!=Time.frameCount)
            {
                frame=Time.frameCount;
                ortho=camera.orthographic;
                float scale=ortho?2*camera.orthographicSize:2*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
                projected=scale*scale;
            }
            float span=projected;
            if(!ortho)span*=(feet+Vector3.up*1.35f-InfantryViewCache.Position).sqrMagnitude;
            // 28 cm helmet projects to 23-27 px at 1080p. A 2 m hysteresis
            // band keeps small changes in pose from flipping the mesh each step.
            bool next=span>(small?11*11:13*13);
            if(initialized&&next==small)return;
            initialized=true;small=next;
            if(head)FieldHelmet.SelectDetail(head,small);
            if(weapon)Switch(weapon,rifle,rifleLite,small);
            if(uniform)Switch(uniform,dress,dressLite,small);
        }
        static void Switch(SkinnedMeshRenderer skin,Mesh full,Mesh lite,bool reduced)
        {
            if(!full||!lite||skin.sharedMesh!=(reduced?full:lite))return;
            var bounds=skin.localBounds;
            skin.sharedMesh=reduced?lite:full;
            skin.localBounds=bounds;
        }
    }
}
