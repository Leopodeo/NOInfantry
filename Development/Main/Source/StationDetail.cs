using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // One art set for the local seat. Native meshes, collider trees and
    // LODGroups stay intact. Only suppress their drawing while substituting art.
    internal static partial class StationDetail
    {
        const string Prefix="VCS / LOD1 / ";
        sealed class Part
        {
            internal MeshFilter source,proxy;
            internal MeshRenderer high,mid;
            internal Mesh original;
            internal bool hidden;
        }
        static readonly List<Part> parts=new();
        static readonly List<(Renderer renderer,bool prior)> stock=new(),nearOnly=new();
        static Transform mount,pivot;
        static float height;
        static int main=-1;
        internal static int Level{get;private set;}=-1;
        internal static int HighTriangles{get;private set;}
        internal static int MidTriangles{get;private set;}
        internal static bool StockVisible
        {
            get
            {
                foreach(var p in stock)
                    if(p.renderer&&p.renderer.enabled&&p.renderer.gameObject.activeInHierarchy&&!p.renderer.forceRenderingOff)return true;
                return false;
            }
        }
        internal static bool Visible(Renderer r)
        {
            if(Level!=2)return false;
            foreach(var p in stock)if(p.renderer==r)return true;
            return false;
        }
        static int Tris(Mesh shape)
        {
            int n=0;
            if(shape)for(int j=0;j<shape.subMeshCount;j++)n+=(int)shape.GetIndexCount(j)/3;
            return n;
        }
        internal static void Attach(Transform assembly,Transform focus,float y,List<(Renderer renderer,bool prior)> hidden)
        {
            if(mount)Drop(mount);
            mount=assembly;pivot=focus;height=y;
            stock.AddRange(hidden);
            main=Level=0;
            foreach(var r in assembly.GetComponentsInChildren<MeshRenderer>(true))
            {
                if(!r.TryGetComponent(out MeshFilter filter)||!filter.sharedMesh)continue;
                parts.Add(new Part{high=r,source=filter,hidden=r.forceRenderingOff});
                HighTriangles+=Tris(filter.sharedMesh);
            }
        }
        // Arms, glove skin and dynamic cord live outside the gun hierarchy.
        internal static void Hands(Transform t)
        {
            if(!mount||!t)return;
            for(int i=nearOnly.Count-1;i>=0;i--)if(!nearOnly[i].renderer)nearOnly.RemoveAt(i);
            foreach(var r in t.GetComponentsInChildren<Renderer>(true))
            {
                nearOnly.Add((r,r.forceRenderingOff));
                if(Level>0)r.forceRenderingOff=true;
            }
        }
        internal static void Drop(Transform assembly)
        {
            if(!ReferenceEquals(assembly,mount))return;
            foreach(var p in stock)if(p.renderer)p.renderer.forceRenderingOff=p.prior;
            foreach(var p in nearOnly)if(p.renderer)p.renderer.forceRenderingOff=p.prior;
            foreach(var p in parts)if(p.mid)p.mid.forceRenderingOff=true;
            stock.Clear();parts.Clear();nearOnly.Clear();
            pivot=mount=null;main=Level=-1;MidTriangles=HighTriangles=0;
        }
        static void Build(Part p)
        {
            if(!p.high||!p.source||!p.source.sharedMesh)return;
            var shape=p.source.sharedMesh;
            if(p.original==shape)return;
            if(p.original)
            {
                HighTriangles+=Tris(shape)-Tris(p.original);
                if(p.proxy)MidTriangles-=Tris(p.proxy.sharedMesh);
            }
            p.original=shape;
            var reduced=Reduce(shape);
            MidTriangles+=Tris(reduced);
            if(!p.proxy&&reduced)
            {
                var go=new GameObject(Prefix+p.high.name){hideFlags=HideFlags.DontSave,layer=p.high.gameObject.layer};
                go.transform.SetParent(p.high.transform,false);
                p.proxy=go.AddComponent<MeshFilter>();p.mid=go.AddComponent<MeshRenderer>();
                p.mid.sharedMaterials=p.high.sharedMaterials;
                p.mid.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                p.mid.shadowCastingMode=p.high.shadowCastingMode;
                p.mid.receiveShadows=p.high.receiveShadows;
                p.mid.forceRenderingOff=true;
            }
            if(p.proxy)p.proxy.sharedMesh=reduced;
        }
        static void Show(int level)
        {
            bool change=Level!=level;
            if(!change&&level!=1)return;
            Level=level;
            if(change)
            {
                foreach(var p in stock)if(p.renderer)p.renderer.forceRenderingOff=level!=2||p.prior;
                foreach(var p in nearOnly)if(p.renderer)p.renderer.forceRenderingOff=level!=0||p.prior;
            }
            foreach(var p in parts)
            {
                if(!p.high)continue;
                if(level==1)Build(p);
                if(change)p.high.forceRenderingOff=level!=0||p.hidden;
                if(p.mid)p.mid.forceRenderingOff=level!=1||p.hidden||!p.high.enabled||!p.proxy.sharedMesh;
            }
        }
        internal static void Begin(Camera cam,bool primary)
        {
            if(!mount||!pivot||!cam)return;
            var point=pivot.position+pivot.up*height;
            float size=cam.orthographic?cam.orthographicSize:
                Vector3.Distance(cam.transform.position,point)*Mathf.Tan(cam.fieldOfView*Mathf.Deg2Rad*.5f);
            float d=size*1.6003345f; // Equivalent distance through a 64 degree lens
            int level=d<9?0:d<36?1:2;
            if(primary)
            {
                if(main==0&&d<9.9f)level=0;
                if(main==1&&d>8.1f&&d<39.6f)level=1;
                if(main==2&&d>32.4f)level=2;
                main=level;
            }
            // The optical channel looks out of the objective housing.
            // Suppress only our own weapon in this lens, including at 2x.
            Show(primary&&VcsThermal.Active?3:level);
        }
        internal static void End(bool primary)
        {
            if((!primary||Level==3)&&mount&&main>=0&&main!=Level)Show(main);
        }
    }
}
