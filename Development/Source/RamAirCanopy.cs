using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class RamAirCanopy
    {
        internal static GameObject Create(Transform soldier)
        {
            var root=new GameObject("Paratrooper ram-air canopy");
            root.transform.SetParent(soldier,false);
            root.transform.localPosition=new Vector3(0,5.8f,-.2f);
            ModelAssets.MeshObject("Parafoil fabric",root.transform,Vector3.zero,ChuteTextiles.Wing).sharedMaterial=ChuteTextiles.Fabric;
            root.AddComponent<RamAirSuspension>();
            return root;
        }

        internal static Vector3 Attachment(float span,int row)
        {
            // Lines end at taped ribs, never halfway across a pressurized cell.
            float rib=Mathf.Round((span+1f)*4.5f)/4.5f-1f;
            return ChuteTextiles.WingSkin(rib,row==0?.14f:row==1?.59f:.985f,false);
        }
    }

    internal sealed class RamAirSuspension : MonoBehaviour
    {
        private bool round;
        private Vector3[] vertices,normals;
        private Vector3 lastLeft,lastRight,lastAnchor;
        private bool valid;
        private Vector3 inflation=Vector3.one;
        internal void Inflate(Vector3 dimensions)
        {
            if(inflation==dimensions)return;
            inflation=dimensions;
            valid=false;
        }
        private Vector3 Rim(int i)=>Vector3.Scale(ChuteTextiles.Skirt(i),inflation);
        private Vector3 Rib(float span,int row)=>Vector3.Scale(RamAirCanopy.Attachment(span,row),inflation);
        private Mesh mesh;
        private Transform soldier,leftAnchor,rightAnchor;
        private Vector3 lastShoulderL,lastShoulderR;
        private MeshRenderer lines;
        private int cable,strip,baseVertex;
        private const int Straps=2*9+2;
        internal Vector3 LeftHand { get; private set; }
        internal Vector3 RightHand { get; private set; }

        private void Awake()
        {
            soldier=transform.parent;
            round=GetComponent<RoundCanopySuspension>()!=null;
            var root=new GameObject("Canopy suspension");
            root.transform.SetParent(transform,false);
            mesh=new Mesh{name="NO Infantry dynamic suspension"};
            mesh.MarkDynamic();
            int segments=round?26:24;
            baseVertex=segments*6;
            // Shoulder webbing, retainers and adjusters share the suspension
            // renderer and atlas. Nothing is instantiated on the soldier rig.
            vertices=new Vector3[baseVertex+Straps*8];normals=new Vector3[vertices.Length];
            var indices=new int[segments*18+Straps*12];
            var uv=new Vector2[vertices.Length];
            for(int i=0;i<segments;i++)
            {
                int vertex=i*6;
                for(int edge=0;edge<3;edge++)
                {
                    int a=vertex+edge,b=vertex+(edge+1)%3,n=i*18+edge*6;
                    indices[n]=a;indices[n+1]=b;indices[n+2]=b+3;
                    indices[n+3]=a;indices[n+4]=b+3;indices[n+5]=a+3;
                }
                bool toggle=!round&&i%12>=9;
                for(int j=0;j<6;j++)uv[vertex+j]=new Vector2((toggle?8.5f:10.5f)/16f,.5f);
            }
            for(int i=0;i<Straps;i++)
            {
                int local=i%9;
                int swatch=i==18?1:i==19?2:local<4?0:local==4||local==6?2:6;
                for(int face=0;face<2;face++)
                {
                    int v=baseVertex+i*8+face*4,tri=segments*18+i*12+face*6;
                    indices[tri]=v;indices[tri+1]=v+1;indices[tri+2]=v+2;
                    indices[tri+3]=v;indices[tri+4]=v+2;indices[tri+5]=v+3;
                    float a=(swatch+.08f)/16f,b=(swatch+.92f)/16f;
                    uv[v]=new Vector2(a,.07f);uv[v+1]=new Vector2(b,.07f);
                    uv[v+2]=new Vector2(b,.93f);uv[v+3]=new Vector2(a,.93f);
                }
            }
            mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=indices;
            root.AddComponent<MeshFilter>().sharedMesh=mesh;
            lines=root.AddComponent<MeshRenderer>();
            lines.sharedMaterial=ModelAssets.Material;
            lines.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            UpdateLines(soldier.TransformPoint(new Vector3(-.33f,1.62f,.14f)),
                soldier.TransformPoint(new Vector3(.33f,1.62f,.14f)));
        }

        internal void Harness(Transform left,Transform right)
        {
            leftAnchor=left;rightAnchor=right;
        }

        // Join the moving shoulder straps inside the vest even when a canopy banks.
        private Vector3 Shoulder(Transform joint,float side)
        {
            Vector3 point=joint==null
                ?soldier.TransformPoint(new Vector3(side*.147f,1.412f,.04f))
                :joint.position-soldier.right*(side*.064f)+soldier.up*.083f;
            return transform.InverseTransformPoint(point);
        }

        // Each riser ends at the yoke over the padded vest. Use the same
        // four front/back attach points for the webbing and its suspension.
        private void Strap(Vector3 a,Vector3 b,Vector3 across)
        {
            int k=baseVertex+8*strip++;
            Vector3 n=Vector3.Cross(across,b-a).normalized;
            vertices[k]=vertices[k+5]=a-across;
            vertices[k+1]=vertices[k+4]=a+across;
            vertices[k+2]=vertices[k+7]=b+across;
            vertices[k+3]=vertices[k+6]=b-across;
            for(int j=0;j<4;j++){normals[k+j]=n;normals[k+4+j]=-n;}
        }

        private void MakeYoke()
        {
            strip=0;
            var up=transform.InverseTransformVector(soldier.up);
            var fore=transform.InverseTransformVector(soldier.forward);
            var wide=transform.InverseTransformVector(soldier.right);
            Vector3 left=Vector3.zero,right=Vector3.zero;
            for(int i=0;i<2;i++)
            {
                var joint=i==0?lastShoulderL:lastShoulderR;
                var side=i==0?-wide:wide;
                var aft=joint-fore*.053f;
                var front=joint+fore*.053f;
                var corner=front+fore*.088f-up*.039f;
                var down=corner+fore*.035f-up*.270f-side*.045f;
                var band=wide*.024f;
                Strap(aft-fore*.136f-up*.155f,aft,band);
                Strap(aft,front,band);
                Strap(front,corner,band);
                Strap(corner,down,band);
                var join=Vector3.Lerp(corner,down,.34f)+fore*.008f;
                if(i==0)left=join;else right=join;
                var y=up*.023f;
                var x=wide*.03f;
                Strap(join-y,join+y,x);
                var buckle=join+fore*.004f;
                Strap(buckle-y,buckle+y,x*.18f+x);
                // Inner fabric shows through the slider.
                buckle+=fore*.004f;
                Strap(buckle-up*.016f,buckle+up*.016f,wide*.025f);
                buckle+=fore*.004f;
                Strap(buckle-x,buckle+x,up*.004f);
                Strap(buckle+x-y,buckle+x+y,wide*.0045f);
            }
            Strap(left,right,up*.014f);
            var clip=(left+right)*.5f+fore*.005f;
            Strap(clip-wide*.030f,clip+wide*.030f,up*.019f);
        }

        private void UpdateRound(Vector3 left,Vector3 right)
        {
            if(soldier==null||lines==null||!lines.enabled)return;
            cable=0;
            // Four risers join the harness, each taking five skirt tapes.
            for(int quadrant=0;quadrant<4;quadrant++)
            {
                float side=quadrant==0||quadrant==3?1:-1;
                float fore=quadrant<2?1:-1;
                Vector3 shoulder=(side<0?lastShoulderL:lastShoulderR)+transform.InverseTransformVector(soldier.forward)*(fore*.053f);
                var junction=Vector3.Lerp(shoulder,Rim(quadrant*5+2),.19f);
                if(fore>0)
                {
                    Vector3 grip=side<0?left:right;
                    Tube(shoulder,grip,.016f);Tube(grip,junction,.016f);
                }
                else Tube(shoulder,junction,.016f);
                for(int line=0;line<5;line++)Tube(junction,Rim(quadrant*5+line),.0075f);
            }
            mesh.vertices=vertices;mesh.normals=normals;mesh.RecalculateBounds();
        }

        internal void UpdateLines(Vector3 left,Vector3 right)
        {
            if(soldier==null||lines==null||!lines.enabled)return;
            LeftHand=left;RightHand=right;cable=0;
            var l=transform.InverseTransformPoint(left);var r=transform.InverseTransformPoint(right);
            var anchor=transform.InverseTransformPoint(soldier.position);
            var sl=Shoulder(leftAnchor,-1f);var sr=Shoulder(rightAnchor,1f);
            // Translation alone leaves all the local line vertices untouched.
            if(valid&&(lastLeft-l).sqrMagnitude<.000009f&&(lastRight-r).sqrMagnitude<.000009f&&
               (lastAnchor-anchor).sqrMagnitude<.000009f&&(sl-lastShoulderL).sqrMagnitude<.000009f&&
               (sr-lastShoulderR).sqrMagnitude<.000009f)return;
            lastShoulderL=sl;lastShoulderR=sr;
            valid=true;lastLeft=l;lastRight=r;lastAnchor=anchor;
            MakeYoke();
            if(round){UpdateRound(l,r);return;}
            for(int i=0;i<2;i++)
            {
                float side=i==0?-1f:1f;
                Vector3 hand=i==0?l:r;
                Vector3 shoulder=i==0?lastShoulderL:lastShoulderR;
                for(int row=0;row<2;row++)
                {
                    Vector3 inner=Rib(side*.27f,row);
                    Vector3 outer=Rib(side*.94f,row);
                    Vector3 riser=Vector3.Lerp(shoulder,(inner+outer)*.5f,.25f);
                    var harness=shoulder+transform.InverseTransformVector(soldier.forward)*(row==0?.053f:-.053f);
                    Tube(harness,riser,.014f);
                    Tube(riser,inner,.007f);
                    Tube(riser,Rib(side*.62f,row),.007f);
                    Tube(riser,outer,.007f);
                }
                var brake=Rib(side*.78f,2);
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
                Vector3 normal=i==0?first:first*(-.50f)+second*(i==1?.8660254f:-.8660254f);
                vertices[index+i]=from+normal*radius;vertices[index+i+3]=to+normal*radius;
                normals[index+i]=normal;normals[index+i+3]=normal;
            }
        }

        private void OnDestroy(){if(mesh!=null)Destroy(mesh);}
    }
}
