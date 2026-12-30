using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    // A boot's ankle is not its lowest point. Cache the extremal tread and toe
    // vertices in ankle space once per shared equipment mesh. This avoids
    // baking skins or sampling physics again for every animated frame.
    internal static class BootContactShape
    {
        private sealed class Pair
        {
            internal Vector3[] Left,Right;
        }
        private static readonly ConditionalWeakTable<Mesh,Pair> cache=new ConditionalWeakTable<Mesh,Pair>();

        internal static void Get(Transform root,Transform left,Transform right,out Vector3[] a,out Vector3[] b)
        {
            a=b=null;
            if(!left||!right)return;
            var trim=root.Find("Ibis fitted equipment");
            if(!trim)
            {
                // In the full asset the equipment lives under the authored
                // renderer. Only the binding pass ever walks the children.
                foreach(var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if(renderer.name=="Ibis fitted equipment"){trim=renderer.transform;break;}
            }
            if(!trim||!trim.TryGetComponent<SkinnedMeshRenderer>(out var skin))return;
            var mesh=skin.sharedMesh;
            if(!mesh||!mesh.isReadable)return;
            if(!cache.TryGetValue(mesh,out var shape))
            {
                shape=new Pair();
                var verts=mesh.vertices;
                var weights=mesh.boneWeights;
                var bind=mesh.bindposes;
                var bones=skin.bones;
                if(weights.Length==verts.Length&&bind.Length==bones.Length)
                {
                    bool[] used=new bool[verts.Length];
                    foreach(int i in mesh.triangles)used[i]=true;
                    shape.Left=Sample(root,left,"RigTrim_Foot_L",bones,used,weights,bind,verts);
                    shape.Right=Sample(root,right,"RigTrim_Foot_R",bones,used,weights,bind,verts);
                }
                cache.Add(mesh,shape);
            }
            a=shape.Left;b=shape.Right;
        }

        private static Vector3[] Sample(Transform root,Transform ankle,string name,Transform[] bones,
            bool[] used,BoneWeight[] weights,Matrix4x4[] bind,Vector3[] points)
        {
            int id=Array.FindIndex(bones,t=>t!=null&&t.name==name);
            if(id<0)return null;
            var block=bones[id].localToWorldMatrix*bind[id];
            // Use metre offsets in the ankle's frame, not the FBX centimetres.
            var inv=Quaternion.Inverse(ankle.rotation);
            var position=ankle.position;
            var candidates=new List<Vector3>(144);
            for(int i=0;i<points.Length;i++)
                if(used[i]&&weights[i].boneIndex0==id&&weights[i].weight0>.88f)
                {
                    var offset=inv*(block.MultiplyPoint3x4(points[i])-position);
                    if(offset.sqrMagnitude<.13f)candidates.Add(offset);
                }
            if(candidates.Count<4)return null;
            var sample=new List<Vector3>(24);
            for(int x=-2;x<=2;x++)for(int z=-4;z<=4;z++)
            {
                var axis=inv*(root.up+root.forward*(z*.45f)+root.right*(x*.4f));
                float min=float.PositiveInfinity;int index=0;
                for(int i=0;i<candidates.Count;i++)
                {
                    float d=Vector3.Dot(axis,candidates[i]);
                    if(d<min){min=d;index=i;}
                }
                if(!sample.Contains(candidates[index]))sample.Add(candidates[index]);
            }
            return sample.ToArray();
        }

        internal static float Depth(Vector3[] shape,Quaternion rotation,Vector3 normal)
        {
            var down=Quaternion.Inverse(rotation)*-normal;
            float depth=0;
            for(int i=0;i<shape.Length;i++)depth=Mathf.Max(depth,Vector3.Dot(down,shape[i]));
            return depth;
        }
    }
}