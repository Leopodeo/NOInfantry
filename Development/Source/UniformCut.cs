using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class UniformCut
    {
        internal static int[] SourceIndex { get; private set; }

        // The native donor is a single seated piece from armpit to fingertips.
        // Keep its torso, armor, belt, and field pouches. The articulated outer
        // clothing now covers shoulder, wrist, groin and hip joints. Cross-seam
        // triangles would pull strips of the jacket up to an outstretched hand.
        internal static void Tailor(Mesh target,Vector3[] fitted,Vector3[] normals,
            Vector4[] tangents,BoneWeight[] weights,int[] faces)
        {
            var points=new List<Vector3>();var n=new List<Vector3>();var t=new List<Vector4>();
            var uv=new List<Vector2>();var colors=new List<Color32>();var skin=new List<BoneWeight>();
            var indices=new List<int>();var audit=new List<int>();
            var sourceUV=target.uv;var tint=target.colors32;
            var map=new int[weights.Length];
            bool Keep(int j)
            {
                if(j>=IbisHeadAssets.SeatedBodySurfaceVertices)return true;
                var point=fitted[j];
                return weights[j].boneIndex0<2 && point.y>.909f && point.y<1.46f &&
                    Mathf.Abs(point.x)<.225f && point.z>-.245f && point.z<.224f;
            }
            int Add(int i)
            {
                if(map[i]>0)return map[i]-1;
                map[i]=points.Count+1;
                var point=fitted[i];var w=weights[i];
                float chest=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.985f,1.083f,point.y));
                if(i>=IbisHeadAssets.SeatedBodySurfaceVertices)chest=w.boneIndex0;
                else
                {
                    // Only the underlying body surface. Keep the plate, belt,
                    // pockets, rear pack and fitted hardware at their real sizes.
                    // Taper continuously between the belt and collar; preserve
                    // the collar contact and the original spine pivot.
                    float shell=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.925f,1.09f,point.y))*
                        (1-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.38f,1.46f,point.y)));
                    float taper=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.08f,1.33f,point.y));
                    float side=1f-shell*(.072f+.03f*taper),depth=1f-shell*.106f;
                    point.x*=side;point.z=.01f+(point.z-.01f)*depth;
                    var normal=normals[i];normal.x/=side;normal.z/=depth;
                    normals[i]=normal.normalized;
                    var tangent=tangents[i];
                    var line=new Vector3(tangent.x*side,tangent.y,tangent.z*depth).normalized;
                    tangents[i]=new Vector4(line.x,line.y,line.z,tangent.w);
                }
                points.Add(point);n.Add(normals[i]);t.Add(tangents[i]);uv.Add(sourceUV[i]);colors.Add(tint[i]);
                skin.Add(new BoneWeight{boneIndex0=chest>.5f?1:0,boneIndex1=chest>.5f?0:1,
                    weight0=Mathf.Max(chest,1f-chest),weight1=Mathf.Min(chest,1f-chest)});
                audit.Add(i);
                return points.Count-1;
            }
            for(int i=0;i<faces.Length;i+=3)
            {
                int a=faces[i],b=faces[i+1],c=faces[i+2];
                if(!Keep(a)||!Keep(b)||!Keep(c))continue;
                indices.Add(Add(a));indices.Add(Add(b));indices.Add(Add(c));
            }
            if(indices.Count<1200)throw new System.InvalidOperationException("No fitted upper uniform");
            SourceIndex=audit.ToArray();
            target.Clear(false);
            target.SetVertices(points); target.SetNormals(n); target.SetTangents(t);
            target.SetColors(colors); target.SetUVs(0,uv); target.SetTriangles(indices,0);
            target.boneWeights=skin.ToArray();
        }
    }
}