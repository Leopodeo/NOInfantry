using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
namespace NOInfantry.Squads
{
    // Shared presentation-only tailoring. Never modify skeleton transforms, colliders, native UnitParts, or animations.
    internal static class GarmentRefinement
    {
        private static readonly Dictionary<Mesh,Mesh> fitted=new Dictionary<Mesh,Mesh>();
        private static readonly Dictionary<Mesh,Mesh> kit=new Dictionary<Mesh,Mesh>();
        private sealed class Sleeve {internal Vector3 start,axis,right,front;internal float length;internal bool fore;}
        internal static void PreloadAuthored(Mesh source)
        {
            if(!source||fitted.ContainsKey(source))return;
            var baked=VisualBakeCache0910.ReadMesh(source);
            if(baked)fitted[source]=baked;
        }
        internal static void Apply(GameObject visual)
        {
            if(!visual)return;
            foreach(var skin in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true)) {
                var source=skin.sharedMesh;
                if(!source || !source.isReadable || skin.name=="Ibis animated native body" || skin.name=="Articulated field gloves")continue;
                if(skin.name.StartsWith("SoldierMesh_",StringComparison.Ordinal)&&visual.transform.Find("Ibis animated native body"))continue;
                if(!fitted.TryGetValue(source,out var mesh)) {mesh=VisualBakeCache0910.ReadMesh(source)??Tailor(source,skin.bones);VisualBakeCache0910.ExportMesh(source,mesh);fitted[source]=mesh;}
                skin.sharedMesh=skin.name=="Ibis fitted equipment"?FieldUniform.Fit(visual,skin,mesh):mesh;
            }
            foreach(var filter in visual.GetComponentsInChildren<MeshFilter>(true))if(filter.name=="Ibis role equipment"&&filter.sharedMesh&&filter.sharedMesh.isReadable)filter.sharedMesh=Kit(filter.sharedMesh);
        }
        private static void SmoothFabricEdges(Vector3[] vertices,Vector3[] normals,Vector4[] tangents,Vector2[] uv,BoneWeight[] weights=null)
        {
            if(vertices.Length!=normals.Length||vertices.Length!=uv.Length)return;
            var groups=new Dictionary<(Vector3Int,int,int),List<int>>();
            // Weld normals only at the same authored position, fabric swatch and bone. Keep hard edges and metal untouched.
            float eps=Mathf.Max(.00000005f,vertices.Select(v=>v.magnitude).DefaultIfEmpty(1).Max()*.00001f);
            for(int i=0;i<vertices.Length;i++){
                int tile=Mathf.Clamp((int)(uv[i].y*6),0,5)*4+Mathf.Clamp((int)(uv[i].x*4),0,3);
                if(tile==0||!UniformFinish.Fabric(tile))continue;
                var key=(Vector3Int.RoundToInt(vertices[i]/eps),tile,weights==null?-1:weights[i].boneIndex0);
                if(!groups.TryGetValue(key,out var list))groups[key]=list=new List<int>();list.Add(i);
            }
            var initial=(Vector3[])normals.Clone();
            foreach(var list in groups.Values)if(list.Count>1)foreach(int i in list){Vector3 sum=initial[i];int count=1;foreach(int j in list)if(j!=i&&Vector3.Dot(initial[i],initial[j])>.38f){sum+=initial[j];count++;}if(count<2)continue;
                var n=Vector3.Lerp(initial[i],sum.normalized,.65f).normalized;normals[i]=n;
                if(tangents.Length==vertices.Length){var t=tangents[i];var v=Vector3.ProjectOnPlane(new Vector3(t.x,t.y,t.z),n).normalized;tangents[i]=new Vector4(v.x,v.y,v.z,t.w);}
            }
        }
        private static Mesh Kit(Mesh original)
        {
            if(kit.TryGetValue(original,out var cached))return cached;
            var v=original.vertices;var n=original.normals;var t=original.tangents;var uv=original.uv;
            SmoothFabricEdges(v,n,t,uv);
            var mesh=UnityEngine.Object.Instantiate(original);mesh.name=original.name+" / refined fabric gear";mesh.normals=n;if(t.Length==v.Length)mesh.tangents=t;kit[original]=mesh;return mesh;
        }
        private static Mesh Tailor(Mesh source,Transform[] bones)
        {
            var vertices=source.vertices;var normal=source.normals;var tangent=source.tangents;var weights=source.boneWeights;var uv=source.uv;var bind=source.bindposes;
            if(vertices.Length!=weights.Length||vertices.Length!=normal.Length||vertices.Length!=uv.Length||tangent.Length!=vertices.Length)return source;
            // Every .nobp role layer uses the same position, normal, tangent, UV0 and skin-weight streams.
            if(source.HasVertexAttribute(VertexAttribute.Color)||source.HasVertexAttribute(VertexAttribute.TexCoord1))return source;
            var patterns=new Dictionary<int,Sleeve>();
            for(int index=0;index<bones.Length&&index<bind.Length;index++) {
                if(!bones[index])continue;string bone=bones[index].name;
                bool fore=bone=="Forearm_L"||bone=="Forearm_R"||bone=="RigTrim_Forearm_L"||bone=="RigTrim_Forearm_R";
                bool upper=bone=="Arm_L"||bone=="Arm_R"||bone=="RigTrim_Arm_L"||bone=="RigTrim_Arm_R";if(!fore&&!upper)continue;
                string side=bone.EndsWith("_L",StringComparison.Ordinal)?"L":"R";
                int startIndex=Array.FindIndex(bones,b=>b!=null&&b.name==(fore?"Forearm_":"Arm_")+side),endIndex=Array.FindIndex(bones,b=>b!=null&&b.name==(fore?"Palm_":"Forearm_")+side);
                if(startIndex<0||endIndex<0||startIndex>=bind.Length||endIndex>=bind.Length)continue;
                var start=bind[startIndex].inverse.MultiplyPoint3x4(Vector3.zero);var end=bind[endIndex].inverse.MultiplyPoint3x4(Vector3.zero);
                var span=end-start;float length=span.magnitude;if(length<.00001f)continue;var axis=span/length;
                // The authored FBX stores centi-unit vertices. Work in ratios, never assume metres here.
                var right=Vector3.ProjectOnPlane(bind[startIndex].inverse.MultiplyVector(Vector3.right),axis).normalized;
                if(right.sqrMagnitude<.5f)right=Vector3.ProjectOnPlane(Vector3.right,axis).normalized;
                if(right.sqrMagnitude<.5f)right=Vector3.ProjectOnPlane(Vector3.forward,axis).normalized;
                patterns[index]=new Sleeve{start=start,axis=axis,right=right,front=Vector3.Cross(axis,right).normalized,length=length,fore=fore};
            }
            var angles=Enumerable.Repeat(float.NaN,vertices.Length).ToArray();var group=Enumerable.Repeat(-1,vertices.Length).ToArray();int altered=0;
            for(int i=0;i<vertices.Length;i++) {
                int index=weights[i].boneIndex0;if(weights[i].weight0<.8f||!patterns.TryGetValue(index,out var s))continue;
                float t=Vector3.Dot(vertices[i]-s.start,s.axis)/s.length;var center=s.start+s.axis*s.length*t;var radial=vertices[i]-center;
                if(radial.magnitude<s.length*.075f||radial.magnitude>s.length*.56f||t<-.25f||t>1.17f)continue;
                int swatch=Mathf.Clamp((int)(uv[i].y*6),0,5)*4+Mathf.Clamp((int)(uv[i].x*4),0,3);bool cloth=swatch==0;
                // Shoulder patch and the pouch which supports it remain as authored.
                if(!s.fore&&!cloth&&t<.39f)continue;
                float taper=s.fore?Mathf.Lerp(.95f,.84f,Mathf.Sin(Mathf.Clamp01(t)*Mathf.PI)):Mathf.Lerp(.97f,.88f,Mathf.Sin(Mathf.Clamp01(t)*Mathf.PI));
                if(!cloth&&s.fore&&t>.68f)taper=Mathf.Lerp(taper,1,Mathf.InverseLerp(.68f,.9f,t));
                vertices[i]=center+radial*taper;
                if(cloth&&Vector3.Dot(normal[i],radial.normalized)>.25f) {
                    var n=(Vector3.Lerp(normal[i],radial.normalized,.60f)).normalized;normal[i]=n;
                    var around=Vector3.Cross(s.axis,radial.normalized).normalized;around=Vector3.ProjectOnPlane(around,n).normalized;tangent[i]=new Vector4(around.x,around.y,around.z,1);
                    // Full cylindrical unwrapping, inset inside the cloth atlas tile. There is no cross-panel texture stretch.
                    float angle=Mathf.Repeat(Mathf.Atan2(Vector3.Dot(radial,s.front),Vector3.Dot(radial,s.right))/(2*Mathf.PI)+.5f,1f);
                    angles[i]=angle;group[i]=index;uv[i]=new Vector2(.006f+angle*.20f,.006f+Mathf.InverseLerp(-.25f,1.17f,t)*.15f);
                }
                altered++;
            }
            if(altered==0)return source;
            SmoothFabricEdges(vertices,normal,tangent,uv,weights);
            var vs=new List<Vector3>(vertices);var ns=new List<Vector3>(normal);var ts=new List<Vector4>(tangent);var us=new List<Vector2>(uv);var ws=new List<BoneWeight>(weights);
            var remapped=new Dictionary<int,int>();var midpoint=new Dictionary<(int,int),int>();
            int Seam(int v){if(remapped.TryGetValue(v,out var result))return result;result=vs.Count;vs.Add(vs[v]);ns.Add(ns[v]);ts.Add(ts[v]);us.Add(us[v]+new Vector2(.20f,0));ws.Add(ws[v]);remapped[v]=result;return result;}
            int Mid(int a,int b,Sleeve s) {
                var key=a<b?(a,b):(b,a);if(midpoint.TryGetValue(key,out var existing))return existing;
                var point=(vs[a]+vs[b])*.5f;float ta=Vector3.Dot(vs[a]-s.start,s.axis),tb=Vector3.Dot(vs[b]-s.start,s.axis);
                var ra=vs[a]-s.start-s.axis*ta;var rb=vs[b]-s.start-s.axis*tb;var radial=(ra+rb)*.5f;
                if(radial.sqrMagnitude>1e-14f&&Vector3.Dot(ra.normalized,rb.normalized)>.65f)point=s.start+s.axis*((ta+tb)*.5f)+radial.normalized*((ra.magnitude+rb.magnitude)*.5f);
                var n=(ns[a]+ns[b]).normalized;var at=ts[a];var bt=ts[b];var tv=Vector3.ProjectOnPlane(new Vector3(at.x+bt.x,at.y+bt.y,at.z+bt.z),n).normalized;
                int i=vs.Count;vs.Add(point);ns.Add(n);ts.Add(new Vector4(tv.x,tv.y,tv.z,at.w));us.Add((us[a]+us[b])*.5f);ws.Add(ws[a]);midpoint[key]=i;return i;
            }
            var sub=new List<int[]>();int rounded=0;
            for(int si=0;si<source.subMeshCount;si++) {
                var tris=source.GetTriangles(si);var indices=new List<int>(tris.Length);
                for(int i=0;i<tris.Length;i+=3) {
                    int a=tris[i],b=tris[i+1],c=tris[i+2];int g=group[a];
                    if(g<0||group[b]!=g||group[c]!=g||!patterns.TryGetValue(g,out var s)) {indices.Add(a);indices.Add(b);indices.Add(c);continue;}
                    float min=Mathf.Min(angles[a],Mathf.Min(angles[b],angles[c])),max=Mathf.Max(angles[a],Mathf.Max(angles[b],angles[c]));
                    if(max-min>.5f){if(angles[a]<.22f)a=Seam(a);if(angles[b]<.22f)b=Seam(b);if(angles[c]<.22f)c=Seam(c);}
                    // One local subdivision rounds only the sleeve fabric. The armor, arms' rig and all other geometry retain their original mesh.
                    int ab=Mid(a,b,s),bc=Mid(b,c,s),ca=Mid(c,a,s);indices.AddRange(new[]{a,ab,ca,ab,b,bc,ca,bc,c,ab,bc,ca});rounded++;
                }
                sub.Add(indices.ToArray());
            }
            var mesh=new Mesh{name=source.name+" / refined sleeve fit",indexFormat=vs.Count>65535?IndexFormat.UInt32:source.indexFormat};
            mesh.SetVertices(vs);mesh.SetNormals(ns);mesh.SetTangents(ts);mesh.SetUVs(0,us);mesh.bindposes=bind;mesh.boneWeights=ws.ToArray();mesh.subMeshCount=sub.Count;for(int si=0;si<sub.Count;si++)mesh.SetTriangles(sub[si],si,false);mesh.RecalculateBounds();
            Plugin.Log.LogInfo("Visual sleeve tailoring: "+source.name+" adjusted "+altered+" vertices; rounded "+rounded+" sleeve faces; "+source.vertexCount+" -> "+mesh.vertexCount+" vertices; original bone bindings.");return mesh;
        }
    }
}
