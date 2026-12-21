using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class RamAirCanopy
    {
        private const int Cells=9;
        private const float HalfSpan=2.55f;
        private static readonly float[] chord={0f,.12f,.32f,.58f,.82f,1f};
        private static readonly float[] top={.105f,.227f,.242f,.185f,.104f,.026f};
        private static readonly float[] bottom={-.08f,-.118f,-.103f,-.073f,-.029f,.026f};

        internal static GameObject Create(Transform soldier)
        {
            var root=new GameObject("Paratrooper ram-air canopy");
            root.transform.SetParent(soldier,false);
            root.transform.localPosition=new Vector3(0,5.8f,-.2f);
            ModelAssets.MeshObject("Parafoil fabric",root.transform,Vector3.zero,ModelAssets.Get("parafoil028",BuildFabric)).sharedMaterial=ModelAssets.FabricMaterial;
            root.AddComponent<RamAirSuspension>();
            return root;
        }

        private static Vector3 Skin(float span,int slice,bool upper)
        {
            float lateral=Mathf.Abs(span);
            float depth=1.14f-lateral*lateral*.21f;
            float edge=-.54f*lateral*lateral;
            float bulge=Mathf.Sin((span+1f)*.5f*Cells*Mathf.PI);
            bulge=Mathf.Abs(bulge)*(upper?.03f:-.013f);
            return new Vector3(span*HalfSpan,edge+(upper?top[slice]:bottom[slice])+bulge,
                (1f-2f*chord[slice])*depth-lateral*lateral*.13f);
        }

        internal static Vector3 Attachment(float span,int row)=>Skin(span,row==0?1:row==1?3:4,false);

        private static void BuildFabric(MeshBuild mesh)
        {
            for(int i=0;i<Cells*4;i++)
            {
                float x=-1f+i/(Cells*2f);
                float next=x+1f/(Cells*2f);
                int topColor=i/4==0||i/4==8?1:i/4==4?10:0;
                for(int slice=0;slice<chord.Length-1;slice++)
                {
                    mesh.Quad(Skin(x,slice,true),Skin(next,slice,true),
                        Skin(next,slice+1,true),Skin(x,slice+1,true),topColor);
                    mesh.Quad(Skin(next,slice,false),Skin(x,slice,false),
                        Skin(x,slice+1,false),Skin(next,slice+1,false),slice==0?5:0);
                }
                // Each intake has a recessed dark back, leaving a real opening at the lip.
                var left=Skin(x,0,true);var right=Skin(next,0,true);
                var low=Skin(x,0,false);var lowRight=Skin(next,0,false);
                var recess=Vector3.back*.13f;
                mesh.Quad(low+recess,lowRight+recess,right+recess,left+recess,2);
                mesh.Quad(left,right,right+recess,left+recess,5);
                mesh.Quad(lowRight,low,low+recess,lowRight+recess,5);
            }
            for(int side=-1;side<=1;side+=2)
            {
                for(int slice=0;slice<chord.Length-1;slice++)
                {
                    var a=Skin(side,slice,true);var b=Skin(side,slice+1,true);
                    var c=Skin(side,slice+1,false);var d=Skin(side,slice,false);
                    if(side<0)mesh.Quad(a,b,c,d,1);
                    else mesh.Quad(b,a,d,c,1);
                }
            }
            for(int cell=0;cell<=Cells;cell++)
            {
                float span=-1f+cell*2f/Cells;
                mesh.Beam(Skin(span,0,true),Skin(span,0,false),.017f,1);
            }
        }
    }

    internal sealed class RamAirSuspension : MonoBehaviour
    {
        private const int Cables=24;
        private readonly Vector3[] vertices=new Vector3[Cables*6];
        private readonly Vector3[] normals=new Vector3[Cables*6];
        private Mesh mesh;
        private Transform soldier;
        private MeshRenderer lines;
        private int cable;
        internal Vector3 LeftHand { get; private set; }
        internal Vector3 RightHand { get; private set; }

        private void Awake()
        {
            soldier=transform.parent;
            var root=new GameObject("Canopy suspension");
            root.transform.SetParent(transform,false);
            mesh=new Mesh{name="NO Infantry dynamic suspension"};
            mesh.MarkDynamic();
            var indices=new int[Cables*18];
            var uv=new Vector2[vertices.Length];
            for(int i=0;i<Cables;i++)
            {
                int vertex=i*6;
                for(int edge=0;edge<3;edge++)
                {
                    int a=vertex+edge,b=vertex+(edge+1)%3,n=i*18+edge*6;
                    indices[n]=a;indices[n+1]=b;indices[n+2]=b+3;
                    indices[n+3]=a;indices[n+4]=b+3;indices[n+5]=a+3;
                }
                bool toggle=i%12>=9;
                for(int j=0;j<6;j++)uv[vertex+j]=new Vector2((toggle?8.5f:2.5f)/16f,.5f);
            }
            mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=indices;
            root.AddComponent<MeshFilter>().sharedMesh=mesh;
            lines=root.AddComponent<MeshRenderer>();
            lines.sharedMaterial=ModelAssets.Material;
            lines.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            UpdateLines(soldier.TransformPoint(new Vector3(-.33f,1.62f,.14f)),
                soldier.TransformPoint(new Vector3(.33f,1.62f,.14f)));
        }

        internal void UpdateLines(Vector3 left,Vector3 right)
        {
            if(soldier==null||lines==null||!lines.enabled)return;
            LeftHand=left;RightHand=right;cable=0;
            for(int i=0;i<2;i++)
            {
                float side=i==0?-1f:1f;
                Vector3 hand=transform.InverseTransformPoint(i==0?left:right);
                Vector3 shoulder=transform.InverseTransformPoint(soldier.TransformPoint(new Vector3(side*.20f,1.43f,-.05f)));
                for(int row=0;row<2;row++)
                {
                    Vector3 inner=RamAirCanopy.Attachment(side*.27f,row);
                    Vector3 outer=RamAirCanopy.Attachment(side*.94f,row);
                    Vector3 riser=Vector3.Lerp(shoulder,(inner+outer)*.5f,.25f);
                    Tube(shoulder,riser,.014f);
                    Tube(riser,inner,.007f);
                    Tube(riser,RamAirCanopy.Attachment(side*.62f,row),.007f);
                    Tube(riser,outer,.007f);
                }
                var brake=RamAirCanopy.Attachment(side*.78f,2);
                var toggle=hand+(brake-hand).normalized*.065f;
                var across=transform.InverseTransformDirection(soldier.right)*(side*.027f);
                Tube(toggle,brake,.008f);
                Tube(toggle,hand+across,.010f);
                Tube(hand+across,hand-across,.010f);
                Tube(hand-across,toggle,.010f);
            }
            mesh.vertices=vertices;
            mesh.normals=normals;
            mesh.RecalculateBounds();
        }

        private void Tube(Vector3 from,Vector3 to,float radius)
        {
            var axis=(to-from).normalized;
            var first=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
            var second=Vector3.Cross(axis,first);
            int index=cable++*6;
            for(int i=0;i<3;i++)
            {
                float angle=i*120f*Mathf.Deg2Rad;
                Vector3 normal=first*Mathf.Cos(angle)+second*Mathf.Sin(angle);
                vertices[index+i]=from+normal*radius;vertices[index+i+3]=to+normal*radius;
                normals[index+i]=normal;normals[index+i+3]=normal;
            }
        }

        private void OnDestroy(){if(mesh!=null)Destroy(mesh);}
    }
}
