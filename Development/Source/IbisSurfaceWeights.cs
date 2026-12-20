using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class IbisSurfaceWeights
    {
        private const float BlendDistance=.145f;

        // Surface landmarks in the seated cargo mesh coordinate system.
        // Mirrored armor is symmetric. The posed hands rest at different heights.
        private static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        private static readonly Vector3[][] Landmarks=
        {
            new[]{P(0,.61f,-.27f),P(0,.71f,-.06f),P(0,.61f,.07f)},
            new[]{P(0,1.04f,-.023f),P(0,1.07f,-.338f),P(0,1.228f,-.117f),P(0,.89f,-.072f)},
            new[]{P(-.262f,1.023f,-.118f),P(-.227f,1.103f,-.137f),P(-.265f,.929f,-.132f)},
            new[]{P(-.212f,.831f,.004f),P(-.153f,.729f,.142f)},
            new[]{P(.262f,1.023f,-.118f),P(.227f,1.103f,-.137f),P(.265f,.929f,-.132f)},
            new[]{P(.212f,.831f,.004f),P(.149f,.765f,.153f)},
            new[]{P(-.194f,.570f,-.025f),P(-.199f,.587f,.119f),P(-.158f,.654f,.053f)},
            new[]{P(-.169f,.443f,.235f),P(-.177f,.338f,.185f),P(-.210f,.286f,.100f)},
            new[]{P(-.169f,.130f,.304f),P(-.176f,.145f,.061f)},
            new[]{P(.194f,.570f,-.025f),P(.199f,.587f,.119f),P(.158f,.654f,.053f)},
            new[]{P(.169f,.443f,.235f),P(.177f,.338f,.185f),P(.210f,.286f,.100f)},
            new[]{P(.169f,.130f,.304f),P(.176f,.145f,.061f)}
        };

        internal static BoneWeight[] Build(Vector3[] vertices,int[] triangles,int surfaceCount)
        {
            var points=new List<Vector3>(surfaceCount);
            var weld=new Dictionary<Vector3Int,int>();
            var nodeOf=new int[surfaceCount];
            for(int i=0;i<surfaceCount;i++)
            {
                Vector3 point=vertices[i];
                var position=Vector3Int.RoundToInt(point*10000f);
                if(!weld.TryGetValue(position,out int node))
                {
                    weld[position]=node=points.Count;
                    points.Add(point);
                }
                nodeOf[i]=node;
            }

            var edges=new HashSet<int>[points.Count];
            for(int i=0;i<edges.Length;i++)edges[i]=new HashSet<int>();
            for(int i=0;i<triangles.Length;i+=3)
            {
                int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                if(a>=surfaceCount||b>=surfaceCount||c>=surfaceCount)continue;
                a=nodeOf[a];b=nodeOf[b];c=nodeOf[c];
                edges[a].Add(b);edges[a].Add(c);
                edges[b].Add(a);edges[b].Add(c);
                edges[c].Add(a);edges[c].Add(b);
            }

            var distances=new float[Landmarks.Length][];
            for(int bone=0;bone<Landmarks.Length;bone++)
                distances[bone]=SurfaceDistances(points,edges,Landmarks[bone]);
            var nodeWeights=new BoneWeight[points.Count];
            for(int node=0;node<nodeWeights.Length;node++)
                nodeWeights[node]=WeightsAt(distances,node);

            var result=new BoneWeight[vertices.Length];
            for(int i=0;i<surfaceCount;i++)result[i]=nodeWeights[nodeOf[i]];
            for(int i=surfaceCount;i<result.Length;i++)
                result[i]=new BoneWeight{boneIndex0=vertices[i].y>.8f?1:0,weight0=1f};
            return result;
        }

        private static float[] SurfaceDistances(List<Vector3> points,HashSet<int>[] edges,Vector3[] landmarks)
        {
            var distances=new float[points.Count];
            for(int i=0;i<distances.Length;i++)distances[i]=float.PositiveInfinity;
            var queue=new SortedSet<(float distance,int node)>();
            foreach(var landmark in landmarks)
            {
                float bestDistance=float.PositiveInfinity;
                int best=0;
                for(int node=0;node<points.Count;node++)
                {
                    float distance=(points[node]-landmark).sqrMagnitude;
                    if(distance<bestDistance){bestDistance=distance;best=node;}
                }
                if(distances[best]==0f)continue;
                distances[best]=0f;
                queue.Add((0f,best));
            }
            while(queue.Count>0)
            {
                var next=queue.Min;
                queue.Remove(next);
                if(next.distance>distances[next.node])continue;
                foreach(int neighbor in edges[next.node])
                {
                    float distance=next.distance+Vector3.Distance(points[next.node],points[neighbor]);
                    if(distance>=distances[neighbor])continue;
                    distances[neighbor]=distance;
                    queue.Add((distance,neighbor));
                }
            }
            return distances;
        }

        private static BoneWeight WeightsAt(float[][] distances,int node)
        {
            int best=0,second=0,third=0,fourth=0;
            float a=float.PositiveInfinity,b=a,c=a,d=a;
            for(int bone=0;bone<distances.Length;bone++)
            {
                float distance=distances[bone][node];
                if(distance<a){d=c;fourth=third;c=b;third=second;b=a;second=best;a=distance;best=bone;}
                else if(distance<b){d=c;fourth=third;c=b;third=second;b=distance;second=bone;}
                else if(distance<c){d=c;fourth=third;c=distance;third=bone;}
                else if(distance<d){d=distance;fourth=bone;}
            }
            if(float.IsPositiveInfinity(a))return new BoneWeight{boneIndex0=1,weight0=1f};
            float Influence(float distance)=>1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01((distance-a)/BlendDistance));
            float wb=Influence(b),wc=Influence(c),wd=Influence(d);
            float total=1f+wb+wc+wd;
            return new BoneWeight
            {
                boneIndex0=best,boneIndex1=second,boneIndex2=third,boneIndex3=fourth,
                weight0=1f/total,weight1=wb/total,weight2=wc/total,weight3=wd/total
            };
        }
    }
}