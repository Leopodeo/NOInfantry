using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Locked game render meshes are read once per supported chassis at first use.
    // Split only the render skin. The prefab, collisions, damage model and stock
    // renderer (including its faction paint and native LOD participation) stay intact.
    internal sealed class HullAperture
    {
        private sealed class Parts
        {
            internal Mesh Hull, Port, Starboard;
            internal bool Split, SideHinge;
            internal Vector3 Center;
            internal float Width, Height, Slope;
        }

        private struct Corner
        {
            internal Vector3 Pos, Normal, Local;
            internal Vector4 Tangent;
            internal Vector2 Skin, Light, Extra;
            internal int Original;
            internal float Deck;
            internal static Corner Interpolate(Corner p,Corner q,float t)
            {
                return new Corner
                {
                    Original=-1, Deck=Mathf.LerpUnclamped(p.Deck,q.Deck,t), Pos=Vector3.LerpUnclamped(p.Pos,q.Pos,t),
                    Normal=Vector3.LerpUnclamped(p.Normal,q.Normal,t).normalized,
                    Tangent=Vector4.LerpUnclamped(p.Tangent,q.Tangent,t),
                    Local=Vector3.LerpUnclamped(p.Local,q.Local,t),
                    Skin=Vector2.LerpUnclamped(p.Skin,q.Skin,t),
                    Light=Vector2.LerpUnclamped(p.Light,q.Light,t),
                    Extra=Vector2.LerpUnclamped(p.Extra,q.Extra,t)
                };
            }
        }

        private sealed class Output
        {
            private readonly Dictionary<int,int> shared=new Dictionary<int,int>();
            private readonly List<Vector3> pos=new List<Vector3>(), normal=new List<Vector3>();
            private readonly List<Vector4> tangents=new List<Vector4>();
            private readonly List<Vector2> skin=new List<Vector2>(),light=new List<Vector2>(),uv2=new List<Vector2>();
            private readonly List<int> indices=new List<int>();
            private int Index(Corner c)
            {
                if(c.Original>=0&&shared.TryGetValue(c.Original,out int old))return old;
                int index=pos.Count;
                if(c.Original>=0)shared.Add(c.Original,index);
                pos.Add(c.Pos);normal.Add(c.Normal);tangents.Add(c.Tangent);
                skin.Add(c.Skin);light.Add(c.Light);uv2.Add(c.Extra);
                return index;
            }
            internal void Polygon(Corner[] poly,int n)
            {
                if(n<3)return;
                int a=Index(poly[0]),b=Index(poly[1]);
                for(int j=2;j<n;j++)
                {
                    int c=Index(poly[j]);
                    if(Vector3.Cross(pos[b]-pos[a],pos[c]-pos[a]).sqrMagnitude>1e-14f)
                    {
                        indices.Add(a);indices.Add(b);indices.Add(c);
                    }
                    b=c;
                }
            }
            internal Mesh Finish(string name,bool extra)
            {
                if(indices.Count<6)return null;
                var mesh=new Mesh{name=name,hideFlags=HideFlags.DontSave};
                mesh.SetVertices(pos);mesh.SetNormals(normal);mesh.SetTangents(tangents);
                mesh.SetUVs(0,skin);mesh.SetUVs(1,light);
                if(extra)mesh.SetUVs(2,uv2);
                mesh.SetTriangles(indices,0,true);
                mesh.UploadMeshData(true);
                return mesh;
            }
        }

        private static float Distance(Corner v,int plane)
        {
            var p=v.Local;
            switch(plane)
            {
                case 0:return .50f+p.x;
                case 1:return .50f-p.x;
                case 2:return v.Deck;
                case 3:return 1-v.Deck;
                case 4:return .34f+p.z;
                case 5:return 1.91f-p.z;
                case 6:return .029f-p.z;
                default:return -p.x;
            }
        }

        // Each offcut remains part of the static hull. Both sides of a seam
        // receive the same interpolated UVs, normal and position.
        private static int Cut(Corner[] poly,int n,int plane,Corner[] inside,Corner[] outside,Output offcut)
        {
            int m=0,k=0;
            var p=poly[n-1];float a=Distance(p,plane);
            for(int j=0;j<n;j++)
            {
                var q=poly[j];float b=Distance(q,plane);
                if((a<0)!=(b<0))
                {
                    var c=Corner.Interpolate(p,q,a/(a-b));
                    inside[m++]=c;outside[k++]=c;
                }
                if(b<0)outside[k++]=q;else inside[m++]=q;
                p=q;a=b;
            }
            offcut?.Polygon(outside,k);
            return m;
        }
        private static Vector2 UV(float[] data,int i)=>new Vector2(data[i],data[i+1]);
        private static Parts Slice(Mesh source,Parts result)
        {
            int stride=source.GetVertexBufferStride(0);
            if(source.vertexBufferCount!=1||source.subMeshCount!=1||source.indexFormat!=IndexFormat.UInt16||
               (stride!=56&&stride!=64)||source.GetVertexAttributeOffset(VertexAttribute.Position)!=0||
               source.GetVertexAttributeOffset(VertexAttribute.Normal)!=12||source.GetVertexAttributeOffset(VertexAttribute.Tangent)!=24||
               source.GetVertexAttributeOffset(VertexAttribute.TexCoord0)!=40||source.GetVertexAttributeOffset(VertexAttribute.TexCoord1)!=48||
               (stride==64&&source.GetVertexAttributeOffset(VertexAttribute.TexCoord2)!=56))return null;
            var opening=Matrix4x4.TRS(result.Center,Quaternion.Euler(result.Slope,0,0),new Vector3(result.Width,result.Height,1f)).inverse;
            float incline=Mathf.Tan(result.Slope*Mathf.Deg2Rad)/result.Height;
            int words=stride/4;
            var data=new float[source.vertexCount*words];
            using(var buffer=source.GetVertexBuffer(0))buffer.GetData(data);
            var vertices=new Corner[source.vertexCount];
            for(int i=0;i<vertices.Length;i++)
            {
                int p=i*words;
                var pos=new Vector3(data[p],data[p+1],data[p+2]);
                var local=opening.MultiplyPoint3x4(pos);
                vertices[i]=new Corner{
                    // A horizontal cabin on a sloped hull. The stock simplification
                    // includes a second internal plate behind the exterior skin.
                    Original=i,Pos=pos,Local=local,Deck=local.y-Mathf.Max(0,local.z)*incline,
                    Normal=new Vector3(data[p+3],data[p+4],data[p+5]),
                    Tangent=new Vector4(data[p+6],data[p+7],data[p+8],data[p+9]),
                    Skin=UV(data,p+10),Light=UV(data,p+12),Extra=words==16?UV(data,p+14):Vector2.zero};
            }
            ushort[] indices;
            using(var buffer=source.GetIndexBuffer())
            {
                indices=new ushort[buffer.count*buffer.stride/2];
                buffer.GetData(indices);
            }
            var body=new Output();var port=new Output();var starboard=new Output();
            var poly=new Corner[18];var kept=new Corner[18];var outside=new Corner[18];
            var section=source.GetSubMesh(0);
            for(int j=section.indexStart;j<section.indexStart+section.indexCount;j+=3)
            {
                for(int v=0;v<3;v++)poly[v]=vertices[indices[j+v]+section.baseVertex];
                if(poly[0].Local.z>1.91f&&poly[1].Local.z>1.91f&&poly[2].Local.z>1.91f)
                {body.Polygon(poly,3);continue;}
                int n=3;
                // Expose the trimmed, level cabin. Keep the original outer paint
                // on the leaf, without swinging internal hull plates through it.
                for(int plane=0;plane<(result.Split?8:7)&&n>=3;plane++)
                {
                    n=Cut(poly,n,plane,kept,outside,plane==6?null:plane==7?starboard:body);
                    var tmp=kept;kept=poly;poly=tmp;
                }
                port.Polygon(poly,n);
            }
            result.Port=port.Finish("Passenger door skin",words==16);
            result.Starboard=result.Split?starboard.Finish("Passenger door skin R",words==16):null;
            result.Hull=body.Finish("Hull with rear access",words==16);
            if(!result.Port||!result.Hull||result.Split&&!result.Starboard)
            {
                UnityEngine.Object.Destroy(result.Port);UnityEngine.Object.Destroy(result.Starboard);UnityEngine.Object.Destroy(result.Hull);
                return null;
            }
            return result;
        }

        private static readonly Dictionary<Mesh,Parts> cache=new Dictionary<Mesh,Parts>();
        // Local dimensions measured from the LOD0 door seams, not the simplified
        // collision shell. Unknown models keep their own renderer and the generic hatch.
        private static Parts Profile(Mesh m)
        {
            switch(m.name)
            {
                case "truck2_MRAP":
                    if(m.vertexCount!=3647)return null;
                    return new Parts{Center=new Vector3(0,-.695f,-3.277f),Width=1.062f,Height=1.485f,Slope=0,Split=true,SideHinge=true};
                case "6x6_1_chassis":
                    if(m.vertexCount!=2936)return null;
                    return new Parts{Center=new Vector3(0,-.609f,-3.241f),Width=.992f,Height=1.471f,Slope=-9.63f,SideHinge=true};
                case "AFV8_chassis":
                    if(m.vertexCount!=2356)return null;
                    return new Parts{Center=new Vector3(0,-.495f,-3.417f),Width=1.237f,Height=1.383f,Slope=-28.21f,Split=true,SideHinge=true};
                case "linebreaker_IFV_chassis_LOD0":
                    if(m.vertexCount!=3227)return null;
                    return new Parts{Center=new Vector3(0,-.589f,-3.408f),Width=1.162f,Height=1.263f,Slope=-17.69f};
                default:return null;
            }
        }

        internal static bool Measured(MeshCollider hull,out GroundTransportHatch.Mount mount)
        {
            var f=hull.GetComponent<MeshFilter>();
            var p=f&&f.sharedMesh?Profile(f.sharedMesh):null;
            mount=default;
            if(p==null)return false;
            mount=new GroundTransportHatch.Mount(p.Center,p.Width,p.Height,p.Slope,true);
            return true;
        }

        private readonly MeshFilter filter;
        private readonly Mesh original;
        private readonly MeshRenderer paint;
        private readonly Transform root,left,right;
        private readonly MeshRenderer leftSkin,rightSkin;
        private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        private readonly Parts parts;
        private readonly Quaternion rotation;
        private bool raised;
        internal bool SideHinge=>parts.SideHinge;
        internal GroundTransportHatch.Mount Mount=>new GroundTransportHatch.Mount(parts.Center,parts.Width,parts.Height,parts.Slope,true);
        internal static HullAperture Prepare(MeshCollider hull)
        {
            var f=hull.GetComponent<MeshFilter>();var r=hull.GetComponent<MeshRenderer>();
            if(!f||!r||!f.sharedMesh||!r.sharedMaterial||!SystemInfo.supportsComputeShaders)return null;
            var mesh=f.sharedMesh;
            if(!cache.TryGetValue(mesh,out var parts)||parts!=null&&!parts.Hull)
            {
                parts=Profile(mesh);
                if(parts!=null)
                {
                    try{parts=Slice(mesh,parts);}
                    catch(Exception ex)
                    {
                        Plugin.Log.LogWarning("Cannot articulate "+mesh.name+" in this renderer: "+ex.Message);
                        parts=null;
                    }
                }
                cache[mesh]=parts;
            }
            if(parts==null)return null;
            return new HullAperture(f,r,parts);
        }

        private HullAperture(MeshFilter f,MeshRenderer renderer,Parts profile)
        {
            filter=f;paint=renderer;original=filter.sharedMesh;parts=profile;
            rotation=Quaternion.Euler(parts.Slope,0,0);
            root=new GameObject("Passenger compartment").transform;
            root.SetParent(f.transform,false);root.gameObject.SetActive(false);
            var interior=ModelAssets.MeshObject("Fold-down benches and deck",root,parts.Center,TroopBayDetail.LevelCabin(original.name,parts.Height,parts.Slope));
            interior.transform.localScale=new Vector3(parts.Width,parts.Height,1);
            interior.transform.localRotation=rotation;
            left=Leaf(parts.Port,parts.Split?-1:parts.SideHinge?1:0,out leftSkin);
            if(parts.Split)right=Leaf(parts.Starboard,1,out rightSkin);
        }
        private Transform Leaf(Mesh mesh,int side,out MeshRenderer skin)
        {
            var joint=new GameObject("Stock painted hatch hinge").transform;
            joint.SetParent(root,false);
            joint.localPosition=parts.Center+new Vector3(side*parts.Width*.5f,0,0);
            joint.localRotation=rotation;
            var face=new GameObject("Original door and fittings").transform;
            face.SetParent(joint,false);
            face.localRotation=Quaternion.Inverse(rotation);
            face.localPosition=face.localRotation*(-joint.localPosition);
            face.gameObject.layer=paint.gameObject.layer;
            face.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            skin=face.gameObject.AddComponent<MeshRenderer>();
            skin.sharedMaterial=paint.sharedMaterial;skin.shadowCastingMode=paint.shadowCastingMode;
            skin.renderingLayerMask=paint.renderingLayerMask;
            if(parts.SideHinge)
            {
                float width=parts.Width*(parts.Split?.5f:1f);
                var inner=ModelAssets.MeshObject("Door liner and latch",joint,new Vector3(-side*width*.5f,0,.052f),TroopBayDetail.Liner);
                inner.transform.localScale=new Vector3(width,parts.Height,1f);
            }
            return joint;
        }

        internal void Animate(float fraction,float angle)
        {
            if(!filter||!root)return;
            bool open=fraction>.001f;
            if(open!=raised)
            {
                if(open)
                {
                    if(filter.sharedMesh!=original||!paint||!parts.Hull)return;
                    paint.GetPropertyBlock(block);
                    leftSkin.sharedMaterial=paint.sharedMaterial;
                    leftSkin.SetPropertyBlock(block);
                    if(rightSkin){rightSkin.sharedMaterial=paint.sharedMaterial;rightSkin.SetPropertyBlock(block);}
                    filter.sharedMesh=parts.Hull;
                }
                else if(filter.sharedMesh==parts.Hull)filter.sharedMesh=original;
                raised=open;root.gameObject.SetActive(open);
            }
            if(!open)return;
            if(parts.SideHinge)
            {
                float swing=Mathf.SmoothStep(0f,104f,Mathf.Clamp01(fraction*1.35f));
                left.localRotation=rotation*Quaternion.Euler(0,parts.Split?swing:-swing,0);
                if(right)right.localRotation=rotation*Quaternion.Euler(0,-swing,0);
            }
            else left.localRotation=Quaternion.Euler(angle,0,0);
        }
        internal void Dispose()
        {
            if(filter&&filter.sharedMesh==parts.Hull)filter.sharedMesh=original;
            if(root)UnityEngine.Object.Destroy(root.gameObject);
        }
    }
}
