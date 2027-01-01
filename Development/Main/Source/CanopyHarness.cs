using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static partial class VcsHands
    {
        // The stock yoke fits the external body. Its shoulder pivots sit
        // behind the eye, and its control cables run through a raised glove
        // when the jumper looks sideways. This local version spans the eye
        // rig and the *same* moving fabric, including during inflation.
        sealed class JumpHarness
        {
            const int MaxBands=72, Sides=8, PerBand=2*Sides;
            readonly Vector3[] points=new Vector3[MaxBands*PerBand];
            readonly Vector3[] normals=new Vector3[MaxBands*PerBand];
            readonly Vector4[] tangents=new Vector4[MaxBands*PerBand];
            readonly Vector2[] tex=new Vector2[MaxBands*PerBand];
            readonly int[] triangles=new int[MaxBands*Sides*6];
            readonly Mesh mesh;
            readonly Transform view;
            Transform fabric,stock;
            int bands,previousCount=-1;
            bool replacing;
            static readonly Vector3[] rim=SkirtPoints();
            static readonly Vector3[] ribs=WingPoints();
            static Vector3[] SkirtPoints()
            {
                var p=new Vector3[20];
                for(int i=0;i<p.Length;i++)p[i]=ChuteTextiles.Skirt(i);
                return p;
            }
            static Vector3[] WingPoints()
            {
                var p=new Vector3[14];
                for(int n=0;n<2;n++)
                {
                    float side=n==0?-1:1;
                    for(int i=0;i<6;i++)p[n*7+i]=RamAirCanopy.Attachment(side*(i%3==0?.27f:i%3==1?.62f:.94f),i/3);
                    p[n*7+6]=RamAirCanopy.Attachment(side*.78f,2);
                }
                return p;
            }
            internal JumpHarness(Transform parent)
            {
                view=parent;
                mesh=new Mesh{name="BattleSpace / suspension webbing",hideFlags=HideFlags.DontSave};
                mesh.MarkDynamic();
                for(int n=0;n<MaxBands;n++)for(int j=0;j<Sides;j++)
                {
                    int k=(n*Sides+j)*6,a=n*PerBand+j,b=n*PerBand+(j+1)%Sides;
                    triangles[k]=a;triangles[k+1]=b;triangles[k+2]=a+Sides;
                    triangles[k+3]=b;triangles[k+4]=b+Sides;triangles[k+5]=a+Sides;
                }
                ArmPart("Shoulder harness",mesh,view);
            }
            internal void Clear(){if(mesh)Object.Destroy(mesh);}
            internal Transform Covered=>replacing?stock:null;
            internal void Attach(CanopyPresentation canopy,bool guided)
            {
                fabric=canopy.transform.Find(guided?"Parafoil fabric":"Round fabric");
                stock=canopy.transform.Find("Canopy suspension");
            }
            // One dynamic draw for all worn straps, loops, hardware and lines.
            // Width and thickness are half dimensions. Eight bevel points
            // keep webbing flat without making the fine lines into billboards.
            void Band(Vector3 a,Vector3 b,Vector3 across,float width,float depth,int swatch)
            {
                var dir=b-a;
                if(dir.sqrMagnitude<1e-8f)return;
                dir.Normalize();
                var up=Vector3.Cross(dir,across);
                if(up.sqrMagnitude<1e-5f)up=Vector3.Cross(dir,Mathf.Abs(dir.y)>.9f?Vector3.right:Vector3.up);
                up.Normalize();
                var axis=Vector3.Cross(up,dir);
                int start=bands++*PerBand;
                for(int j=0;j<Sides;j++)
                {
                    int i=start+j;
                    float x=j==0||j==7?1:j==1||j==6?.80f:j==2||j==5?-.80f:-1;
                    float y=j==0||j==3?.56f:j<3?1:j==4||j==7?-.56f:-1;
                    var q=axis*(x*width)+up*(y*depth);
                    points[i]=a+q;points[i+Sides]=b+q;
                    var normal=Mathf.Abs(x)==1?axis*x:up*y;
                    normals[i]=normals[i+Sides]=normal;
                    var t=Vector3.Cross(dir,normal);
                    tangents[i]=tangents[i+Sides]=new Vector4(t.x,t.y,t.z,1);
                    float u=(swatch+.5f+.424f*x)/16f;
                    tex[i]=new Vector2(u,.06f);tex[i+Sides]=new Vector2(u,.94f);
                }
            }
            void Line(Vector3 a,Vector3 b,float radius,int swatch=11)=>
                Band(a,b,Vector3.right,radius,radius,swatch);
            void Slider(Vector3 center,Vector3 along,Vector3 axis)
            {
                // Blued steel return and contrasting folded keeper. Their
                // undersides remain in the tape as the yoke takes the load.
                var across=axis*.020f;
                var rise=along*.019f;
                var face=Vector3.Cross(along,axis)*.004f;
                center+=face;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var rail=center+across*sign;
                    Band(rail-rise,rail+rise,axis,.0031f,.004f,6);
                    rail=center+rise*sign;
                    Band(rail-across,rail+across,along,.0032f,.0041f,6);
                }
                Band(center-across,center+across,along,.004f,.0036f,2);
                center+=face;
                Band(center-rise*.46f,center+rise*.55f,axis,.014f,.002f,5);
                Band(center+face*.49f-across*.59f,center+face*.49f+across*.59f,along,.0007f,.0006f,14);
            }
            internal void Update(bool guided,bool open,bool landed,float age,float stretch,float bank,
                Transform left,Transform right)
            {
                bands=0;
                float lift=open?Ease(.04f,.37f,age):landed?1:0;
                float release=landed?Ease(.080f,.38f,age):0;
                float unwind=landed?Ease(.11f,.61f,age):0;
                bool air=fabric&&fabric.gameObject.activeInHierarchy&&(open&&age>=.10f||landed&&unwind<1);
                replacing=air&&open&&stock;
                var map=air?view.worldToLocalMatrix*fabric.localToWorldMatrix:Matrix4x4.identity;
                var leftChest=Vector3.zero;
                for(int n=0;n<2;n++)
                {
                    int sign=n==0?-1:1;
                    var hip=P(sign*.107f,-.476f,.068f);
                    var chest=P(sign*.148f,-.300f,.116f);
                    if(n==0)leftChest=chest;
                    else
                    {
                        Band(leftChest,chest,Vector3.up,.014f,.0029f,11);
                        Band(P(-.031f,-.30f,.117f),P(.031f,-.30f,.117f),Vector3.up,.019f,.007f,6);
                    }
                    var joint=P(sign*.222f,-.050f+.019f*stretch+sign*bank*.010f,.242f);
                    var along=(joint-chest).normalized;
                    var axis=Vector3.Cross(P(-sign*.54f,0,-1),along).normalized;
                    Band(hip,chest,Vector3.right,.021f,.005f,7);
                    Band(chest,joint,axis,.0168f,.0037f,7);
                    var slider=joint-along*.073f;
                    Slider(slider,along,axis);
                    Band(joint,joint+P(sign*.019f,-.026f,-.214f),Vector3.right,.021f,.005f,7);
                    // Soft loop across the webbing, steel link above it.
                    Band(joint-along*.029f,joint,axis,.0172f,.005f,11);
                    Band(joint-along*.006f,joint+along*.004f,axis,.0185f,.006f,6);
                    if(!air)continue;
                    var grip=n==0?left:right;
                    var hand=grip.localPosition;
                    var shoulder=joint+P(sign*.38f,.135f,-.44f)*release;
                    float weight=lift*(1-unwind);
                    // At touchdown the buckles stay with the soldier while
                    // released risers peel away with the native falling wing.
                    var top=P(sign*.305f+.025f*bank,.312f+.06f*stretch,.309f);
                    var guide=Vector3.Lerp(shoulder+P(sign*.043f,.079f,-.174f),top,weight);
                    var tail=guide+P(sign*.025f,.023f,-.147f);
                    var near=guided?guide:Vector3.Lerp(guide,hand,(landed?1:Ease(.15f,.44f,age))*(1-unwind));
                    Band(shoulder,near,axis,.0125f,.0024f,7);
                    if(!guided)Band(near,guide,axis,.0125f,.0024f,7);
                    Band(shoulder,tail,axis,.010f,.0024f,11);
                    for(int row=0;row<2;row++)
                    {
                        var fork=row==0?guide:tail;
                        int group=guided?n*7+row*3:(row==0?1-n:2+n)*5;
                        var outer=map.MultiplyPoint3x4(guided?ribs[group+1]:rim[group+2]);
                        var junction=Vector3.Lerp(fork,outer,.18f);
                        Band(fork,junction,Vector3.right,.009f,.0029f,7);
                        for(int j=0;j<(guided?3:5);j++)
                            Line(junction,map.MultiplyPoint3x4(guided?ribs[group+j]:rim[group+j]),.0032f);
                    }
                    if(!guided)continue;
                    // The brake line passes through a guide, keeping its
                    // upper run clear of the face even when the head turns.
                    var loop=hand+grip.localRotation*P(0,.049f,0);
                    var start=Vector3.Lerp(guide,loop,grip.gameObject.activeSelf?1:0);
                    Line(start,guide,.0032f,14);
                    Line(guide,map.MultiplyPoint3x4(ribs[n*7+6]),.0032f,5);
                }
                mesh.vertices=points;mesh.normals=normals;mesh.tangents=tangents;
                if(previousCount!=bands)
                {
                    mesh.uv=tex;
                    mesh.SetTriangles(triangles,0,bands*Sides*6,0,false);
                    mesh.bounds=new Bounds(Vector3.zero,Vector3.one*22);
                    previousCount=bands;
                }
            }
        }
    }
}
