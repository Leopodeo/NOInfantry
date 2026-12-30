using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal static partial class StationDetail
    {
        static readonly Dictionary<Mesh,Mesh> proxies=new();
        // Keep moving components independent. Clustering positions, not UVs,
        // preserves paint boundaries and stops metal bleeding across seams.
        // Representatives use surface area, so a group of screw threads can't
        // pull an armour panel out of plane. Cache one copy per authored part.
        static Mesh Reduce(Mesh shape)
        {
            if(proxies.TryGetValue(shape,out var cached)&&(ReferenceEquals(cached,null)||cached))return cached;
            var size=shape.bounds.size;
            float span=Mathf.Max(size.x,size.y,size.z);
            if(span<.048f)return proxies[shape]=null;
            float inverse=1f/Mathf.Lerp(.0135f,.031f,Mathf.Clamp01((span-.09f)/.72f));
            var cell=new Dictionary<Vector3Int,int>();
            var source=shape.vertices;
            var tex=shape.uv;
            var labels=new int[source.Length];
            var points=new List<Vector3>();
            var weights=new List<float>();
            for(int j=0;j<source.Length;j+=3)
            {
                float area=Vector3.Cross(source[j+1]-source[j],source[j+2]-source[j]).magnitude+.0000001f;
                for(int k=j;k<j+3;k++)
                {
                    var key=Vector3Int.RoundToInt(source[k]*inverse);
                    if(!cell.TryGetValue(key,out int index))
                    {
                        index=cell.Count;cell.Add(key,index);points.Add(Vector3.zero);weights.Add(0);
                    }
                    labels[k]=index;
                    points[index]+=source[k]*area;weights[index]+=area;
                }
            }
            for(int i=0;i<points.Count;i++)points[i]/=weights[i];
            var v=new List<Vector3>(points.Count*4);
            var uv=new List<Vector2>(points.Count*4);
            var faces=new HashSet<(int,int,int)>();
            var indices=new List<int>[shape.subMeshCount];
            for(int sub=0;sub<indices.Length;sub++)
            {
                var old=shape.GetTriangles(sub);
                var list=indices[sub]=new List<int>(points.Count*2);
                for(int i=0;i<old.Length;i+=3)
                {
                    int a=labels[old[i]],b=labels[old[i+1]],c=labels[old[i+2]];
                    if(a==b||b==c||c==a)continue;
                    var cross=Vector3.Cross(points[b]-points[a],points[c]-points[a]);
                    if(cross.sqrMagnitude<.000000004f)continue;
                    // Keep the reverse winding for thin two-sided panels.
                    var face=a<b&&a<c?(a,b,c):b<c?(b,c,a):(c,a,b);
                    if(!faces.Add(face))continue;
                    for(int j=i;j<i+3;j++)
                    {
                        int k=old[j];
                        list.Add(v.Count);v.Add(points[labels[k]]);uv.Add(tex[k]);
                    }
                }
            }
            if(v.Count==0)return proxies[shape]=null;
            var mesh=new Mesh{name=Prefix+shape.name,hideFlags=HideFlags.DontSave,
                indexFormat=v.Count>65534?IndexFormat.UInt32:IndexFormat.UInt16};
            mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.subMeshCount=indices.Length;
            for(int s=0;s<indices.Length;s++)mesh.SetTriangles(indices[s],s,false);
            mesh.RecalculateBounds();mesh.RecalculateNormals();mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            return proxies[shape]=mesh;
        }
    }
}
