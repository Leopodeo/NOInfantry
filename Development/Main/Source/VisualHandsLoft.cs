using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // All tailoring dimensions below are in millimetres. Build the closed
    // surface once, then store corresponding open and contact poses on the GPU.
    // These meshes never modify the world-space unit, weapon or projectile.
    internal sealed partial class VcsTailor
    {
        internal enum Grip { Guard,Relax,Magazine,Heavy,Box,Trigger,Press,Canister,Release,Loader,Breech,Cable,LoaderOpen,BreechOpen,Lever,LeverOpen }
        internal const float Tau=6.28318530718f;
        readonly List<Vector3> position=new List<Vector3>(15800);
        readonly List<Vector3> normal=new List<Vector3>(15800);
        readonly List<int> faces;
        readonly List<Vector2> uv;
        readonly bool tan;
        readonly Grip grip;
        internal VcsTailor(bool sand,Grip pose=Grip.Guard,bool shape=false)
        {
            tan=sand;grip=pose;
            if(!shape){faces=new List<int>(77000);uv=new List<Vector2>(15800);}
        }
        static Vector3 M(float x,float y,float z)=>new Vector3(x,y,z);
        static float Unit(float x)=>Mathf.Clamp01(x);
        static float Ease(float a,float b,float value)
        {float t=Unit((value-a)/(b-a));return t*t*(3-2*t);}
        static float Rise(float p,float center,float half)
        {float x=Unit(1-Mathf.Abs(p-center)/half);return x*x*(3-2*x);}
        static float Rounded(float x,float exponent)=>
            Mathf.Sign(x)*Mathf.Pow(Mathf.Abs(x),exponent);
        static Vector3 Curve(Vector3[] p,float t)
        {
            float x=Unit(t)*(p.Length-1);
            int i=Mathf.Min((int)x,p.Length-2);
            x-=i;
            var a=p[Mathf.Max(0,i-1)];var b=p[i];var c=p[i+1];var d=p[Mathf.Min(p.Length-1,i+2)];
            return b+.5f*x*((c-a)+x*((2*a-5*b+4*c-d)+x*(3*(b-c)+d-a)));
        }
        static float Curve(float[] p,float t)
        {
            float x=Unit(t)*(p.Length-1);
            int i=Mathf.Min((int)x,p.Length-2);
            x-=i;
            float a=p[Mathf.Max(0,i-1)],b=p[i],c=p[i+1],d=p[Mathf.Min(p.Length-1,i+2)];
            return b+.5f*x*((c-a)+x*((2*a-5*b+4*c-d)+x*(3*(b-c)+d-a)));
        }

        // Surface coordinates follow the cut of each panel, not a projected
        // triangle. Tangents therefore remain continuous across each finger
        // and diagonal stitch. The split ring seam shares the same normals.
        readonly struct Cut
        {
            readonly VcsTailor model;
            readonly int offset,w,h;
            internal Cut(VcsTailor target,int first,int width,int height)
            {model=target;offset=first;w=width;h=height;}
            internal Vector3 Sample(float u,float v,float raised=0)
            {
                float x=Unit(u)*(w-1),y=Unit(v)*(h-1);
                int i=Mathf.Min((int)x,w-2),j=Mathf.Min((int)y,h-2);
                int k=offset+i+w*j;x-=i;y-=j;
                var p=model.position;var n=model.normal;
                var at=Vector3.LerpUnclamped(Vector3.LerpUnclamped(p[k],p[k+1],x),
                    Vector3.LerpUnclamped(p[k+w],p[k+w+1],x),y);
                if(raised==0)return at;
                var up=Vector3.LerpUnclamped(Vector3.LerpUnclamped(n[k],n[k+1],x),
                    Vector3.LerpUnclamped(n[k+w],n[k+w+1],x),y);
                return at+up.normalized*raised;
            }
        }
        Cut Grid(int columns,int rows,int mat,Func<float,float,Vector3> at,bool closed=false,
            float span=1,float length=1,bool seal=false)
        {
            int w=columns+1,first=position.Count;
            for(int j=0;j<=rows;j++)
            {
                float v=j/(float)rows;
                for(int i=0;i<=columns;i++)
                {
                    float u=i/(float)columns;
                    var pt=i==columns&&closed?position[first+j*w]:at(u,v);
                    position.Add(pt);
                    if(uv==null)continue;
                    float a=.5f+(u-.5f)*span;
                    uv.Add(new Vector2((mat+.064f+.872f*a)/16f,.50f+.872f*(v-.5f)*length));
                    if(i==columns||j==rows)continue;
                    int k=first+j*w+i;
                    faces.Add(k);faces.Add(k+1);faces.Add(k+w);
                    faces.Add(k+1);faces.Add(k+w+1);faces.Add(k+w);
                }
            }
            for(int j=0;j<=rows;j++)for(int i=0;i<=columns;i++)
            {
                int k=first+j*w+i;
                var du=position[i==columns?(closed?k-columns+1:k):k+1]-
                       position[i==0?(closed?k+columns-1:k):k-1];
                var dv=position[j==rows?k:k+w]-position[j==0?k:k-w];
                var n=Vector3.Cross(du,dv);
                float sq=n.sqrMagnitude;
                normal.Add(sq>.00000000001f?n/Mathf.Sqrt(sq):Vector3.up);
            }
            if(seal&&closed)
            {
                for(int cap=0;cap<2;cap++)
                {
                    int start=first+w*rows*cap,mid=position.Count;
                    var center=Vector3.zero;
                    for(int i=0;i<columns;i++)center+=position[start+i];
                    center/=columns;
                    var outward=Vector3.zero;
                    for(int i=0;i<columns;i++)
                        outward+=Vector3.Cross(position[start+i]-center,position[start+i+1]-center);
                    position.Add(center);normal.Add((cap==0?-outward:outward).normalized);
                    if(faces==null)continue;
                    uv.Add(new Vector2((mat+.5f)/16f,.50f+.872f*(cap-.5f)*length));
                    for(int i=0;i<columns;i++)
                    {
                        faces.Add(mid);faces.Add(start+i+(1-cap));faces.Add(start+i+cap);
                    }
                }
            }
            return new Cut(this,first,w,rows+1);
        }

        // Thin leather, rubber and woven overlays lie on the actual curved
        // support surface. Rounded, beveled edges return into the fabric.
        Cut Panel(Cut cut,int mat,float u0,float v0,float u1,float v1,float lift,
            int cols=8,int rows=6,float skew=0,float corner=.17f,float bevel=.24f)
        {
            return Grid(cols,rows,mat,(u,v)=>{
                float a=2*u-1,b=2*v-1;
                float end=Mathf.Abs(b);
                float arc=corner*.98f*Ease(.55f,1,end);
                float x=.5f+.5f*a*(1-arc);
                float y=.5f+.5f*b*(1-corner*.54f*Ease(.5f,1,Mathf.Abs(a)));
                float edge=1-Mathf.Max(Mathf.Abs(a),end);
                float height=.09f+lift*(.087f+.913f*Ease(0,bevel,edge))*(1-.055f*(a*a+b*b));
                return cut.Sample(Mathf.LerpUnclamped(u0,u1,x)+skew*b,Mathf.LerpUnclamped(v0,v1,y),height);
            },false,Mathf.Clamp((u1-u0)*1.6f,.027f,.91f),Mathf.Clamp((v1-v0)*1.1f,.03f,.92f));
        }

        // Rolled piping, welt, or thread following a curved panel edge.
        void Welt(Cut sheet,int material,float x0,float y0,float x1,float y1,float r,int segments=12,float raised=0)
        {
            var line=new Vector3[segments+1];
            for(int i=0;i<=segments;i++)
            {
                float v=i/(float)segments;
                line[i]=sheet.Sample(Mathf.LerpUnclamped(x0,x1,v),Mathf.LerpUnclamped(y0,y1,v),raised);
            }
            int row=-1;
            Vector3 a=default,b=default;
            Grid(r>.49f?7:5,segments,material,(u,v)=>{
                int j=Mathf.RoundToInt(v*segments);
                if(j!=row)
                {
                    var path=(line[Mathf.Min(j+1,segments)]-line[Mathf.Max(0,j-1)]).normalized;
                    var up=sheet.Sample(Mathf.LerpUnclamped(x0,x1,v),Mathf.LerpUnclamped(y0,y1,v),raised+1)-line[j];
                    b=Vector3.Cross(path,up).normalized;
                    a=Vector3.Cross(b,path).normalized;
                    row=j;
                }
                float edge=j==0||j==segments?.65f:1;
                return line[j]+(Mathf.Cos(u*Tau)*a+Mathf.Sin(u*Tau)*b)*(r*edge);
            },true,.035f,.43f);
        }
        void Stitches(Cut sheet,int material,float x0,float y0,float x1,float y1,int count,float size=.26f,float raised=.12f)
        {
            for(int i=0;i<count;i++)
            {
                float a=(i+.10f)/count,b=(i+.77f)/count;
                Welt(sheet,material,Mathf.LerpUnclamped(x0,x1,a),Mathf.LerpUnclamped(y0,y1,a),
                    Mathf.LerpUnclamped(x0,x1,b),Mathf.LerpUnclamped(y0,y1,b),size,2,raised);
            }
        }
        // Rope hands share a draw call with their two sleeves. Mirror both
        // the normals and triangle winding when changing handedness.
        internal void Place(VcsTailor source,Vector3 offset,Quaternion rotation,float axialScale,bool mirror)
        {
            int first=position.Count;
            for(int i=0;i<source.position.Count;i++)
            {
                var point=source.position[i];point.z*=axialScale;
                var n=source.normal[i];n.z/=axialScale;
                point=rotation*point;n=rotation*n.normalized;
                if(mirror){point.x=-point.x;n.x=-n.x;}
                position.Add(point+offset*1000f);normal.Add(n);uv.Add(source.uv[i]);
            }
            for(int i=0;i<source.faces.Count;i+=3)
            {
                faces.Add(first+source.faces[i]);
                faces.Add(first+source.faces[i+(mirror?2:1)]);
                faces.Add(first+source.faces[i+(mirror?1:2)]);
            }
        }
        internal int VertexCount=>position.Count;
        internal Mesh Finish(string name,params Grip[] controls)
        {
            var mesh=new Mesh{name="VCS / "+name,hideFlags=HideFlags.DontSave,
                indexFormat=position.Count>65534?IndexFormat.UInt32:IndexFormat.UInt16};
            var xyz=position.ToArray();
            for(int i=0;i<xyz.Length;i++)xyz[i]*=.001f;
            mesh.vertices=xyz;mesh.SetNormals(normal);mesh.SetUVs(0,uv);mesh.SetTriangles(faces,0);
            mesh.RecalculateBounds();mesh.RecalculateTangents();
            if(controls.Length==0)return mesh;
            var weights=new BoneWeight[xyz.Length];
            for(int i=0;i<weights.Length;i++)weights[i].weight0=1;
            mesh.bindposes=new[]{Matrix4x4.identity};mesh.boneWeights=weights;
            var delta=new Vector3[xyz.Length];var normals=new Vector3[xyz.Length];
            foreach(var pose in controls)
            {
                var other=new VcsTailor(tan,pose,true);
                other.Hand();
                if(other.position.Count!=xyz.Length)throw new InvalidOperationException("VCS glove shape topology changed");
                for(int i=0;i<xyz.Length;i++)
                {
                    delta[i]=(other.position[i]-position[i])*.001f;
                    normals[i]=other.normal[i]-normal[i];
                }
                mesh.AddBlendShapeFrame(pose.ToString(),100,delta,normals,null);
            }
            return mesh;
        }
    }
}
