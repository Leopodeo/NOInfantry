using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Geometry is built once, then shared by the normally culled visual rigs.
    // The head is modelled in millimetres, the clothing in visual-root metres.
    internal sealed class FieldSculpt
    {
        internal readonly List<Vector3> Vertices=new();
        internal readonly List<Vector2> UV=new();
        internal readonly List<int> Faces=new();
        internal readonly List<BoneWeight> Skin=new();
        readonly List<(int,int)> seams=new();
        readonly int columns,rows;
        readonly bool closeHardware;
        internal BoneWeight Joint;
        internal FieldSculpt(int columns=4,int rows=6,bool closeHardware=false)
        {this.columns=columns;this.rows=rows;this.closeHardware=closeHardware;}
        internal const float Tau=Mathf.PI*2;
        internal static float Power(float f,float exponent)=>Mathf.Sign(f)*Mathf.Pow(Mathf.Abs(f),exponent);
        internal static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        internal static BoneWeight Weight(int a,int b=0,float blend=0)
        {
            blend=Mathf.Clamp01(blend);
            if(a==b||blend<=.001f)return new BoneWeight{boneIndex0=a,weight0=1};
            if(blend>=.999f)return new BoneWeight{boneIndex0=b,weight0=1};
            return blend<.5f?new BoneWeight{boneIndex0=a,boneIndex1=b,weight0=1-blend,weight1=blend}:
                new BoneWeight{boneIndex0=b,boneIndex1=a,weight0=blend,weight1=1-blend};
        }
        Vector2 Swatch(int tile,float u,float v)
        {
            if(closeHardware&&tile==20)return new Vector2(.01f+.98f*u,(5+.045f+.91f*v)/6);
            return new Vector2(((tile%columns)+.045f+.91f*u)/columns,((tile/columns)+.045f+.91f*v)/rows);
        }
        // Increasing U crossed with increasing V gives the outward normal.
        internal void Grid(int across,int high,int tile,Func<float,float,Vector3> at,
            bool wrap=false,bool invert=false,Func<float,float,BoneWeight> bind=null)
        {
            int start=Vertices.Count;
            for(int j=0;j<=high;j++)
            {
                float v=j/(float)high;
                int row=Vertices.Count;
                for(int i=0;i<=across;i++)
                {
                    float u=i/(float)across;
                    Vertices.Add(at(wrap&&i==across?0:u,v));
                    UV.Add(Swatch(tile,u,v));
                    Skin.Add(bind==null?Joint:bind(u,v));
                    if(i==0||j==0)continue;
                    int d=row+i,a=d-across-2,b=a+1,c=d-1;
                    if(invert){int t=c;c=b;b=t;}
                    Faces.Add(a);Faces.Add(b);Faces.Add(c);
                    Faces.Add(c);Faces.Add(b);Faces.Add(d);
                }
                if(wrap)seams.Add((row,row+across));
            }
        }
        internal void Solid(Vector3 center,Vector3 radius,int tile,int around=12,int high=7,float power=1,
            Quaternion? rotation=null)
        {
            var q=rotation??Quaternion.identity;
            Grid(around,high,tile,(u,v)=>{
                float phi=(u-.5f)*Tau,theta=(v-.5f)*(Mathf.PI-.005f);
                float r=Power(Mathf.Cos(theta),power);
                return center+q*P(radius.x*Power(Mathf.Sin(phi),power)*r,
                    radius.y*Power(Mathf.Sin(theta),power),radius.z*Power(Mathf.Cos(phi),power)*r);
            },true);
        }

        // Chamfered rectangular moulding. Cross sections follow +Z.
        internal void Case(Vector3 center,Vector3 size,float chamfer,int tile,Quaternion? rotation=null)
        {
            var q=rotation??Quaternion.identity;
            var h=size*.5f;
            float b=Mathf.Min(chamfer,Mathf.Min(h.x,h.y)*.65f);
            float dz=Mathf.Min(h.z*.55f,b*.55f);
            Vector3 Corner(int i,int j)
            {
                float bevel=j==0||j==3?b*.42f:0;
                float x=h.x-bevel,y=h.y-bevel,cut=b-bevel*.45f;
                float z=j==0?-h.z:j==1?-h.z+dz:j==2?h.z-dz:h.z;
                return i switch
                {
                    0=>P(-x+cut,-y,z),1=>P(x-cut,-y,z),2=>P(x,-y+cut,z),3=>P(x,y-cut,z),
                    4=>P(x-cut,y,z),5=>P(-x+cut,y,z),6=>P(-x,y-cut,z),_=>P(-x,-y+cut,z)
                };
            }
            Grid(8,closeHardware?2:3,tile,(u,v)=>center+q*Corner(Mathf.RoundToInt(u*8),Mathf.RoundToInt(v*3)),true);
            for(int s=0;s<2;s++)
            {
                int start=Vertices.Count;
                for(int k=0;k<8;k++)
                {
                    Vector3 p=Corner(k,s*3);
                    Vertices.Add(center+q*p);Skin.Add(Joint);
                    UV.Add(Swatch(tile,.5f+p.x/size.x,.5f+p.y/size.y));
                }
                for(int i=1;i<7;i++)
                {
                    Faces.Add(start);Faces.Add(start+i+(1-s));Faces.Add(start+i+s);
                }
            }
        }

        // A tube with a parallel-transported cross section. Raised piping and
        // flexible cable paths remain continuous around the bends.
        internal void Cord(int tile,float radius,int segments,params Vector3[] path)
        {
            if(path.Length<2)return;
            var right=new Vector3[path.Length];var up=new Vector3[path.Length];
            Vector3 prev=Vector3.zero;
            for(int i=0;i<path.Length;i++)
            {
                var tangent=(path[Mathf.Min(path.Length-1,i+1)]-path[Mathf.Max(0,i-1)]).normalized;
                var x=Vector3.ProjectOnPlane(prev,tangent);
                if(x.sqrMagnitude<.02f)x=Vector3.Cross(tangent,Mathf.Abs(tangent.y)>.9f?Vector3.right:Vector3.up);
                right[i]=prev=x.normalized;
                up[i]=Vector3.Cross(tangent,prev);
            }
            Grid(segments,path.Length-1,tile,(u,v)=>{
                int i=Mathf.RoundToInt(v*(path.Length-1));float a=u*Tau;
                return path[i]+(Mathf.Cos(a)*right[i]+Mathf.Sin(a)*up[i])*radius;
            },true);
        }
        internal void Stud(Vector3 at,Vector3 outward,float radius,float height,int tile,int count=10)
        {
            var q=Quaternion.FromToRotation(Vector3.forward,outward);
            Grid(count,3,tile,(u,v)=>{
                float r=v<.5f?radius:v<.9f?radius*.82f:radius*.005f;
                float z=v<.1f?0:v<.5f?height*.72f:height;
                return at+q*P(r*Mathf.Cos(u*Tau),r*Mathf.Sin(u*Tau),z);
            },true);
        }
        internal Mesh Finish(string name,float scale=1)
        {
            if(scale!=1f)for(int i=0;i<Vertices.Count;i++)Vertices[i]*=scale;
            var result=new Mesh{name=name};
            if(Vertices.Count>=65535)result.indexFormat=IndexFormat.UInt32;
            result.SetVertices(Vertices);result.SetUVs(0,UV);
            result.SetTriangles(Faces,0,false);
            result.RecalculateNormals();
            if(seams.Count!=0)
            {
                var n=result.normals;
                foreach(var (a,b) in seams)n[a]=n[b]=(n[a]+n[b]).normalized;
                result.normals=n;
            }
            result.RecalculateTangents();result.RecalculateBounds();
            return result;
        }
    }
}
