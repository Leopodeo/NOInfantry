using System.Collections.Generic;
using UnityEngine;
using System.Linq;

namespace NOInfantry.Squads
{
    // The Vepr's upper port door has a hinge. The lower leaf is part of
    // a combined *render* mesh which also contains the cabin and right wall.
    // Split just the two measured skins, leaving every collider, part, and
    // author-provided paint material under the aircraft mod's control.
    internal sealed class VeprLowerPanel
    {
        private sealed class Pair {internal Mesh Inside,Leaf;}
        private static readonly Dictionary<Mesh,Pair> parts=new Dictionary<Mesh,Pair>();
        private Transform root,low;
        private MeshFilter visible;
        private MeshRenderer originalRenderer,paint;
        private LODGroup group;
        // Visibility is camera-specific. The previous frame's isVisible flag
        // misses the first view through spectator, targeting and remote cameras.
        private void Join(LODGroup candidate,bool add)
        {
            if(!candidate||!paint)return;
            var levels=candidate.GetLODs();bool changed=false;
            for(int i=0;i<levels.Length;i++)
            {
                var old=levels[i].renderers;
                if(old==null)continue;
                bool attached=old.Contains(paint);
                if(add?!old.Contains(originalRenderer)||attached:!attached)continue;
                levels[i].renderers=add?old.Concat(new Renderer[]{paint}).ToArray():
                    old.Where(r=>r!=paint).ToArray();
                changed=true;
            }
            if(changed){candidate.SetLODs(levels);group=add?candidate:null;}
        }
        private Vector3 lowOrigin,lowPivot,lowAxis;
        private Quaternion lowClosed;
        private Mesh original;
        private Pair pair;
        private float angle=-1f;
        private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();

        private static Pair Separate(Aircraft a,MeshFilter f)
        {
            var mesh=f.sharedMesh;
            if(parts.TryGetValue(mesh,out var found)&&found.Inside&&found.Leaf)return found;
            if(!mesh.isReadable||mesh.vertexCount!=8517||mesh.subMeshCount!=4)return null;
            var verts=mesh.vertices;
            var mark=new bool[verts.Length];int inside=0;
            var toBody=a.transform.worldToLocalMatrix*f.transform.localToWorldMatrix;
            for(int j=0;j<verts.Length;j++)
            {
                var p=toBody.MultiplyPoint3x4(verts[j]);
                if(p.x<-.784f&&p.y>-.894f&&p.y<-.306f&&p.z>=.033f&&p.z<=1.967f)
                {mark[j]=true;inside++;}
            }
            if(inside<650||inside>1000)return null;
            var leaf=Object.Instantiate(mesh);var cabin=Object.Instantiate(mesh);
            leaf.name="Vepr lower door";cabin.name="Vepr door surround";
            leaf.hideFlags=cabin.hideFlags=HideFlags.DontSave;
            for(int sub=0;sub<mesh.subMeshCount;sub++)
            {
                var tri=mesh.GetTriangles(sub);
                var stay=new List<int>(tri.Length);var open=new List<int>();
                for(int k=0;k<tri.Length;k+=3)
                {
                    var indices=mark[tri[k]]&&mark[tri[k+1]]&&mark[tri[k+2]]?open:stay;
                    indices.Add(tri[k]);indices.Add(tri[k+1]);indices.Add(tri[k+2]);
                }
                cabin.SetTriangles(stay,sub,false);leaf.SetTriangles(open,sub,false);
            }
            cabin.UploadMeshData(true);leaf.UploadMeshData(true);
            return parts[mesh]=new Pair{Inside=cabin,Leaf=leaf};
        }

        internal static VeprLowerPanel TryCreate(Aircraft a)
        {
            MeshFilter combined=null,distant=null;
            foreach(var f in a.GetComponentsInChildren<MeshFilter>(true))
            {
                if(f.name=="Hind_door_L_low")combined=f;
                if(f.name=="Hind_door_L_low_lod2")distant=f;
            }
            if(!combined||!combined.sharedMesh||!combined.TryGetComponent<MeshRenderer>(out var source))return null;
            Pair pair;
            try{pair=Separate(a,combined);}
            catch(System.Exception e){Plugin.Log.LogWarning("Kept Vepr cabin geometry: "+e.Message);return null;}
            if(pair==null)return null;
            var view=new VeprLowerPanel{original=combined.sharedMesh,visible=combined,pair=pair,originalRenderer=source};
            var pivot=a.transform.TransformPoint(new Vector3(-.801f,-.88f,1f));
            var hinge=view.root=new GameObject("Vepr port step").transform;
            hinge.SetParent(combined.transform,false);
            hinge.position=pivot;
            var door=new GameObject("Vepr original lower skin");
            door.layer=combined.gameObject.layer;
            door.transform.SetParent(hinge,false);
            door.transform.localPosition=-hinge.localPosition;
            door.AddComponent<MeshFilter>().sharedMesh=pair.Leaf;
            view.paint=door.AddComponent<MeshRenderer>();
            view.paint.sharedMaterials=source.sharedMaterials;
            view.paint.shadowCastingMode=source.shadowCastingMode;
            view.paint.receiveShadows=source.receiveShadows;
            view.paint.renderingLayerMask=source.renderingLayerMask;
            hinge.gameObject.SetActive(false);
            foreach(var g in a.GetComponentsInChildren<LODGroup>(true))
            {
                view.Join(g,true);
                if(view.group)break;
            }
            if(distant&&distant.sharedMesh&&distant.sharedMesh.vertexCount==332)
            {
                view.low=distant.transform;view.lowClosed=view.low.localRotation;
                view.lowOrigin=view.low.localPosition;
                view.lowPivot=view.low.parent.InverseTransformPoint(pivot);
                view.lowAxis=view.low.parent.InverseTransformDirection(a.transform.forward);
            }
            return view;
        }

        internal void Animate(float fraction,Vector3 forward)
        {
            if(!root||!visible||!paint||!originalRenderer)return;
            if(fraction==angle)
            {
                if(fraction>0&&paint.enabled!=originalRenderer.enabled)paint.enabled=originalRenderer.enabled;
                return;
            }
            if(fraction>0&&angle<=0&&visible.sharedMesh==original)
            {
                originalRenderer.GetPropertyBlock(block);paint.SetPropertyBlock(block);
                visible.sharedMesh=pair.Inside;root.gameObject.SetActive(true);paint.enabled=true;
            }
            if(fraction<=0&&visible.sharedMesh==pair.Inside)
            {
                visible.sharedMesh=original;root.gameObject.SetActive(false);
            }
            angle=fraction;
            root.localRotation=Quaternion.AngleAxis(fraction*116f,root.parent.InverseTransformDirection(forward));
            if(low)
            {
                var swing=Quaternion.AngleAxis(fraction*116f,lowAxis);
                low.localPosition=lowPivot+swing*(lowOrigin-lowPivot);low.localRotation=swing*lowClosed;
            }
        }
        internal void Dispose()
        {
            if(visible&&visible.sharedMesh==pair.Inside)visible.sharedMesh=original;
            if(group)Join(group,false);
            if(root)Object.Destroy(root.gameObject);
            if(low){low.localPosition=lowOrigin;low.localRotation=lowClosed;}
        }
    }
}
