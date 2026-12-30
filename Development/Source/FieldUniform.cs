using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static NOInfantry.Squads.FieldSculpt;

namespace NOInfantry.Squads
{
    internal static partial class FieldUniform
    {
        static readonly Dictionary<(Mesh,bool),Mesh> cache=new();
        static readonly Dictionary<Mesh,(Mesh close,Mesh medium)> pairs=new();
        static bool failed;

        // The same mesh may already be at the intermediate level when an
        // existing AI rig is adopted. Neither lookup creates a new mesh.
        internal static bool Pair(Mesh current,out Mesh close,out Mesh medium)
        {
            if(current&&pairs.TryGetValue(current,out var pair)&&pair.close&&pair.medium)
            {
                close=pair.close;medium=pair.medium;
                return true;
            }
            close=medium=null;
            return false;
        }

        // Mark only whole, independent detail primitives. The base surfaces
        // use the very same vertices, normals, UVs and weights at both levels.
        // Detail cuts are issued in construction order and never nested.
        sealed class Layers
        {
            internal readonly FieldSculpt shape=new();
            readonly List<(int first,int end,int rows)> cuts=new();
            // The sleeve and trouser shells are wrapped 18-cell grids. Reuse
            // their sampled vertices at a coarser pitch for the smaller LOD.
            // Retain both seam ends and the centreline at the front of the knee.
            internal void Shell(int rows)
            {
                int end=shape.Faces.Count;
                cuts.Add((end-18*rows*6,end,rows));
            }
            internal void Detail(Action emit)
            {
                int first=shape.Faces.Count;
                emit();
                cuts.Add((first,shape.Faces.Count,0));
            }
            internal void Retain(int offset,List<int> faces)
            {
                int read=offset,write=offset;
                foreach(var (first,end,rows) in cuts)
                {
                    while(read<offset+first)faces[write++]=faces[read++];
                    if(rows>0)
                    {
                        int start=faces[read];
                        for(int y=0;y<rows;y+=2)
                        {
                            int stride=Math.Min(2,rows-y)*19;
                            for(int x=0;x<18;)
                            {
                                int step=x==8||x==9?1:2;
                                int a=start+19*y+x,b=a+step;
                                faces[write++]=a;faces[write++]=b;faces[write++]=a+stride;
                                faces[write++]=a+stride;faces[write++]=b;faces[write++]=b+stride;
                                x+=step;
                            }
                        }
                    }
                    read=offset+end;
                }
                while(read<faces.Count)faces[write++]=faces[read++];
                faces.RemoveRange(write,faces.Count-write);
            }
        }

        // Preserve the registered rig and material. Replace only the named
        // clothing primitives, retaining all original attachment bones.
        internal static Mesh Fit(GameObject visual,SkinnedMeshRenderer skin,Mesh source)
        {
            if(failed||!source||source.subMeshCount!=1||!source.isReadable)return source;
            var joints=skin.bones;
            int Find(string name)=>Array.FindIndex(joints,t=>t&&t.name==name);
            if(Find("RigTrim_Head")<0||Find("Palm_L")<0||Find("Palm_R")<0||source.bindposeCount!=joints.Length)return source;
            bool helmet=FieldHelmet.Fit(visual);
            if(cache.TryGetValue((source,helmet),out var cached)&&cached)return cached;
            try
            {
                var bind=source.bindposes;
                var meshToVisual=visual.transform.worldToLocalMatrix*skin.transform.localToWorldMatrix;
                var toMesh=meshToVisual.inverse;
                Vector3 Joint(int i)=>(meshToVisual*bind[i].inverse).MultiplyPoint3x4(Vector3.zero);
                var layers=new Layers();
                var sculpt=layers.shape;
                var discard=new HashSet<int>();
                var renew=new HashSet<int>();
                // Both complete heads include their own ear protection. The old
                // bundled radio, straps and brackets cut through the Ibis shell.
                discard.Add(Find("RigTrim_Head"));
                if(!helmet&&Find("Head")>=0&&Find("Spine")>=0)
                    NeckSeal(sculpt,Find("Spine"),Find("Head"),Joint(Find("Head")));
                Dress(layers,Find,Joint,discard,renew);
                var vertices=new List<Vector3>();var normals=new List<Vector3>();
                var weights=new List<BoneWeight>();var uv=new List<Vector2>();
                var tangents=new List<Vector4>();var faces=new List<int>();
                var old=source.vertices;var normal=source.normals;var tex=source.uv;
                var w=source.boneWeights;var tangent=source.tangents;var triangles=source.triangles;
                var map=new int[old.Length];
                bool Skip(int i)
                {
                    if(discard.Contains(w[i].boneIndex0))return true;
                    if(!renew.Contains(w[i].boneIndex0))return false;
                    // Keep the shin and knee hardware above the top of the
                    // rebuilt boot. The old ankle gaiter follows the shin,
                    // and otherwise pierces the boot collar as the foot flexes.
                    if(meshToVisual.MultiplyPoint3x4(old[i]).y<.218f)return true;
                    int tile=Mathf.Clamp((int)(tex[i].y*6),0,5)*4+Mathf.Clamp((int)(tex[i].x*4),0,3);
                    return tile==0;
                }
                int Keep(int i)
                {
                    if(map[i]!=0)return map[i]-1;
                    vertices.Add(old[i]);normals.Add(normal[i]);tangents.Add(tangent[i]);
                    weights.Add(w[i]);uv.Add(tex[i]);map[i]=vertices.Count;
                    return vertices.Count-1;
                }
                for(int j=0;j<triangles.Length;j+=3)
                {
                    int a=triangles[j],b=triangles[j+1],c=triangles[j+2];
                    if(Skip(a)||Skip(b)||Skip(c))continue;
                    faces.Add(Keep(a));faces.Add(Keep(b));faces.Add(Keep(c));
                }
                int firstVertex=vertices.Count,firstIndex=faces.Count;
                if(sculpt.Vertices.Count>0)
                {
                    int offset=vertices.Count;
                    var extra=sculpt.Finish("NOInfantry / garment construction");
                    try
                    {
                        var n=extra.normals;var t=extra.tangents;
                        for(int i=0;i<sculpt.Vertices.Count;i++)
                        {
                            vertices.Add(toMesh.MultiplyPoint3x4(sculpt.Vertices[i]));
                            normals.Add(toMesh.MultiplyVector(n[i]).normalized);
                            var a=toMesh.MultiplyVector(P(t[i].x,t[i].y,t[i].z)).normalized;
                            tangents.Add(new Vector4(a.x,a.y,a.z,t[i].w));
                            uv.Add(sculpt.UV[i]);weights.Add(sculpt.Skin[i]);
                        }
                        foreach(int j in sculpt.Faces)faces.Add(j+offset);
                    }
                    finally{UnityEngine.Object.Destroy(extra);}
                }
                Mesh Assemble(string suffix)
                {
                    var mesh=new Mesh{name=source.name+" / articulated field dress"+suffix,
                        indexFormat=vertices.Count>65534?IndexFormat.UInt32:IndexFormat.UInt16};
                    mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetTangents(tangents);
                    mesh.SetUVs(0,uv);mesh.bindposes=bind;mesh.boneWeights=weights.ToArray();
                    mesh.SetTriangles(faces,0,false);mesh.RecalculateBounds();
                    return mesh;
                }
                var close=Assemble("");
                // Compact the intermediate mesh, including its skinning data.
                // Mesh.Set* copies the near buffers, so these lists are reusable.
                layers.Retain(firstIndex,faces);
                var remap=new int[vertices.Count-firstVertex];
                for(int i=firstIndex;i<faces.Count;i++)remap[faces[i]-firstVertex]=1;
                int dst=firstVertex;
                for(int src=firstVertex;src<vertices.Count;src++)
                {
                    if(remap[src-firstVertex]==0)continue;
                    remap[src-firstVertex]=dst;
                    vertices[dst]=vertices[src];normals[dst]=normals[src];tangents[dst]=tangents[src];
                    uv[dst]=uv[src];weights[dst]=weights[src];
                    dst++;
                }
                for(int i=firstIndex;i<faces.Count;i++)faces[i]=remap[faces[i]-firstVertex];
                int trim=vertices.Count-dst;
                vertices.RemoveRange(dst,trim);normals.RemoveRange(dst,trim);tangents.RemoveRange(dst,trim);
                uv.RemoveRange(dst,trim);weights.RemoveRange(dst,trim);
                var medium=Assemble(" / intermediate");
                medium.bounds=close.bounds;
                pairs[close]=pairs[medium]=(close,medium);
                cache[(source,helmet)]=close;return close;
            }
            catch(Exception e)
            {
                failed=true;
                Plugin.Log.LogWarning("Retaining bundled clothing: "+e.Message);
                return source;
            }
        }
        // A soft collar between the jacket and the underside of the Ibis mask.
        // Its base stays on the vest while the top follows the animated jaw.
        // Built into both garment LODs, with no extra renderer or pose update.
        static void NeckSeal(FieldSculpt g,int spine,int head,Vector3 pivot)
        {
            g.Grid(20,8,Dark,(u,v)=>{
                float a=(u-.5f)*Tau, s=Mathf.Sin(a), c=Mathf.Cos(a);
                float y=Mathf.Lerp(-.074f,.081f,v);
                float fold=.003f*Mathf.Sin(16*v+1.1f*s+.5f*c);
                float radius=Mathf.Lerp(.078f,.058f,v)+fold;
                return pivot+P(s*radius,y+.004f*s-.005f*c,c*(radius+.008f)-.008f);
            },true,false,(u,v)=>Weight(spine,head,Ramp(.16f,.86f,v)));
        }

        static partial void Dress(Layers layers,Func<string,int> bone,Func<int,Vector3> joint,HashSet<int> discard,HashSet<int> renew);
    }
}
