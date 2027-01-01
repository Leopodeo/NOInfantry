using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // A compact tandem-X silhouette. Meshes and the weathered composite
    // finish are shared by the encyclopedia, local aircraft and observers.
    internal sealed partial class FpvWingArt
    {
        const int Upper=5,Face=9,Belly=1,Dark=2,Black=4,Metal=6,Glass=7,Glint=8,
            Joint=0,Seal=10,Edge=12;
        const float PropZ=-.759f,HingeZ=-.545f;
        static readonly Quaternion[] cant={
            Quaternion.Euler(0,0,45),Quaternion.Euler(0,0,135),
            Quaternion.Euler(0,0,225),Quaternion.Euler(0,0,315)
        };
        static Sprite icon;
        internal static Sprite Icon
        {
            get
            {
                if(icon)return icon;
                const int size=64;
                var map=new Texture2D(size,size,TextureFormat.RGBA32,false)
                    {name="Kestrel / contact",wrapMode=TextureWrapMode.Clamp};
                var pixels=new Color32[size*size];
                for(int y=0;y<size;y++)for(int x=0;x<size;x++)
                {
                    float side=Mathf.Abs(x-31.5f);
                    float spine=Mathf.Max(side-4.1f,Mathf.Abs(y-31.5f)-26);
                    float wing=Mathf.Max(side-23,Mathf.Abs(y-44+side*.36f)-6.5f+side*.126f);
                    float tail=Mathf.Max(side-16,Mathf.Abs(y-17+side*.31f)-4.5f+side*.086f);
                    float edge=Mathf.Min(spine,Mathf.Min(wing,tail));
                    pixels[y*size+x]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01(.5f-edge)));
                }
                map.SetPixels32(pixels);map.Apply(false,true);
                icon=Sprite.Create(map,new Rect(0,0,size,size),Vector2.one*.5f,200);
                icon.name="Kestrel";
                return icon;
            }
        }

        // Two thin convex panels in each bank. Both faces remain on the
        // cockpit UnitPart for native hit attribution. Don't fill the open
        // space between crossed panels with a single large box.
        internal static void FitPanels(BoxCollider hull,Vector3 scale)
        {
            for(int bank=0;bank<2;bank++)for(int axis=0;axis<2;axis++)
            {
                bool rear=bank!=0;
                float span=rear?.436f:.674f;
                float lead=rear?-.322f:.428f,tip=rear?-.431f:.244f,trail=rear?-.609f:.109f;
                var vertices=new Vector3[10];
                var indices=new int[48];
                var edge=new[]{new Vector3(-span,0,trail),new Vector3(-span,0,tip),new Vector3(0,0,lead),
                    new Vector3(span,0,tip),new Vector3(span,0,trail)};
                for(int i=0;i<5;i++)
                {
                    vertices[i]=Vector3.Scale(scale,cant[axis]*(edge[i]+Vector3.up*.016f));
                    vertices[i+5]=Vector3.Scale(scale,cant[axis]*(edge[i]-Vector3.up*.016f));
                    int next=(i+1)%5,k=i*6;
                    indices[k]=i;indices[k+1]=i+5;indices[k+2]=next;
                    indices[k+3]=i+5;indices[k+4]=next+5;indices[k+5]=next;
                }
                for(int i=0;i<3;i++)
                {
                    int k=30+i*6;
                    indices[k]=0;indices[k+1]=i+1;indices[k+2]=i+2;
                    indices[k+3]=5;indices[k+4]=i+7;indices[k+5]=i+6;
                }
                var shape=new Mesh{name="Kestrel / panel hit surface",vertices=vertices,triangles=indices};
                var box=hull.gameObject.AddComponent<MeshCollider>();
                box.convex=true;box.sharedMesh=shape;box.sharedMaterial=hull.sharedMaterial;
                box.excludeLayers=hull.excludeLayers;box.layerOverridePriority=hull.layerOverridePriority;
            }
        }

        internal readonly Transform Frame;
        readonly Transform drive;
        readonly Transform[] rudders=new Transform[4];
        readonly Renderer near;
        Quaternion last;
        bool tracking;
        Vector3 rates;
        internal FpvWingArt(Transform parent,bool preview)
        {
            Frame=new GameObject(preview?ReconDroneAirframe.PreviewName:"Kestrel / tandem wing").transform;
            Frame.SetParent(parent,false);
            var shell=Part("Composite shell",Frame,Vector3.zero,"Kestrel 0",m=>Shell(m,0));
            near=shell.GetComponent<MeshRenderer>();
            drive=Part("Swept pusher",Frame,Vector3.forward*PropZ,"Kestrel blades",Propeller);
            var close=new Renderer[6];
            close[0]=near;close[1]=drive.GetComponent<MeshRenderer>();
            for(int i=0;i<4;i++)
            {
                var flap=Part("Trim surface",Frame,Vector3.forward*HingeZ,"Kestrel trim",Trim);
                flap.localRotation=cant[i];
                rudders[i]=flap;
                close[2+i]=flap.GetComponent<MeshRenderer>();
            }
            if(preview)return;
            var middle=Part("Airframe",Frame,Vector3.zero,"Kestrel 1",m=>Shell(m,1)).GetComponent<MeshRenderer>();
            var distant=Part("Silhouette",Frame,Vector3.zero,"Kestrel 2",m=>Shell(m,2)).GetComponent<MeshRenderer>();
            distant.shadowCastingMode=ShadowCastingMode.Off;
            var lod=Frame.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[]{new LOD(.052f,close),new LOD(.009f,new Renderer[]{middle}),
                new LOD(.00005f,new Renderer[]{distant})});
            lod.RecalculateBounds();
        }
        internal void Animate(Quaternion attitude,float spin,float dt)
        {
            if(!near.isVisible||dt<=0){tracking=false;return;}
            if(!tracking){last=attitude;rates=Vector3.zero;tracking=true;}
            var delta=Quaternion.Inverse(last)*attitude;
            last=attitude;
            float gain=(delta.w<0?-1:1)*2*Mathf.Rad2Deg/Mathf.Max(.006f,dt);
            var wanted=new Vector3(delta.x,delta.y,delta.z)*gain;
            rates=Vector3.Lerp(rates,Vector3.ClampMagnitude(wanted,180),1-Mathf.Exp(-11f*dt));
            drive.localRotation=Quaternion.AngleAxis(spin,Vector3.forward);
            for(int i=0;i<4;i++)
            {
                var axis=cant[i]*Vector3.right;
                float movement=Mathf.Clamp((axis.x*rates.x+axis.y*rates.y)*.137f+rates.z*.071f,-16,16);
                rudders[i].localRotation=cant[i]*Quaternion.Euler(movement,0,0);
            }
        }

        // Axial profile, with a shallow chin and a recessed camera saddle.
        static readonly Vector3[] rings={
            new Vector3(.040f,.040f,-.743f),new Vector3(.061f,.063f,-.677f),
            new Vector3(.073f,.073f,-.568f),new Vector3(.093f,.092f,-.297f),
            new Vector3(.096f,.102f,.068f),new Vector3(.100f,.100f,.362f),
            new Vector3(.096f,.096f,.477f),new Vector3(.092f,.090f,.574f),
            new Vector3(.088f,.084f,.649f),new Vector3(.081f,.077f,.705f),
            new Vector3(.065f,.061f,.730f)
        };
        static Vector3 Point(Vector3 section,float angle)=>
            new Vector3(section.x*Mathf.Cos(angle),section.y*Mathf.Sin(angle),section.z);
        static void Shell(MeshBuild m,int level)
        {
            bool near=level==0;
            int sides=near?24:level==1?10:6;
            int step=near?1:level==1?2:5;
            for(int ring=0;ring<10;ring+=step)
            for(int j=0;j<sides;j++)
            {
                float a=j*(Mathf.PI*2/sides),b=(j+1)*(Mathf.PI*2/sides);
                // Keep one material around each curved section so shared vertex
                // normals survive the transition from sunlight into shadow.
                int shade=level!=2&&(ring==0||ring>=8)?Dark:ring>=6?Face:Upper;
                var low=rings[ring];var high=rings[ring+step];
                void Strip(Vector3 from,Vector3 to,int tone)=>
                    m.Quad(Point(from,a),Point(from,b),Point(to,b),Point(to,a),tone);
                if(near&&(ring==2||ring==5||ring==7))
                {
                    // The seam is recessed into the shell itself, with a lightly
                    // soiled lip on one side and a worn edge on the other.
                    var lip=Vector3.Lerp(low,high,1-.009f/(high.z-low.z));
                    var edge=Vector3.Lerp(low,high,1-.0045f/(high.z-low.z));
                    var groove=Vector3.Lerp(low,high,1-.0018f/(high.z-low.z))
                        -new Vector3(.001f,.001f,0);
                    Strip(low,lip,shade);Strip(lip,edge,Face);
                    Strip(edge,groove,Seal);Strip(groove,high,Edge);
                }
                else Strip(low,high,shade);
                if(ring==0)m.Tri(Vector3.forward*rings[0].z,Point(rings[0],b),Point(rings[0],a),Dark);
                if(!near&&ring+step==10)m.Tri(Vector3.forward*.786f,Point(rings[10],a),Point(rings[10],b),Dark);
            }
            for(int i=0;i<4;i++)
            {
                Surfaces(m,cant[i],false,level);
                Surfaces(m,cant[i],true,level);
            }
            if(!near)return;
            void Collar(float z,float width,float r,int color)=>m.Cylinder(Vector3.forward*z,
                Vector3.forward*(z+width),r,color,22);
            Collar(-.766f,.032f,.037f,Dark);
            Collar(-.688f,.011f,.064f,Seal);
            Collar(-.681f,.002f,.0645f,Metal);
            // Side inspection hatches and cooling louvers are seated
            // on the loft rather than drawn onto the camera overlay.
            m.BevelBox(new Vector3(0,.098f,.117f),new Vector3(.086f,.012f,.208f),Seal,.003f);
            m.BevelBox(new Vector3(0,.103f,.117f),new Vector3(.080f,.005f,.202f),Face,.002f);
            for(int side=-1;side<=1;side+=2)
            {
                m.BevelBox(new Vector3(.092f*side,0,-.076f),new Vector3(.012f,.062f,.205f),Seal,.003f);
                m.BevelBox(new Vector3(.097f*side,0,-.076f),new Vector3(.003f,.056f,.199f),Face,.001f);
                for(int j=0;j<5;j++)m.Box(new Vector3(.098f*side,0,-.145f+.018f*j),
                    new Vector3(.003f,.037f,.007f),Dark,Quaternion.Euler(25,0,0));
                for(int j=0;j<2;j++)
                {
                    var fastener=new Vector3(side*.032f,.1052f,.043f+j*.148f);
                    m.Cylinder(fastener,fastener+Vector3.up*.001f,.0036f,Metal,8);
                    m.Cylinder(fastener+Vector3.up*.001f,fastener+Vector3.up*.0012f,.0015f,Dark,6);
                    // Flush quarter-turn catches bookend each vent panel.
                    var catchAt=new Vector3(side*.0983f,0,-.165f+j*.178f);
                    m.Cylinder(catchAt,catchAt+Vector3.right*(side*.0008f),.0042f,Metal,8);
                    m.Box(catchAt+Vector3.right*(side*.0009f),new Vector3(.0004f,.0014f,.0058f),Dark);
                }
            }
            // Continue the fuselage loft into a single optical housing. The
            // former sphere intersected the shell and produced zero-area
            // triangles at the poles. The face and its retaining ring share
            // exactly the same circumference as the last fuselage station.
            var shoulder=new Vector3(.063f,.060f,.740f);
            var lensLip=new Vector3(.060f,.057f,.754f);
            var rim=new Vector3(.056f,.053f,.758f);
            for(int j=0;j<sides;j++)
            {
                float a=j*(Mathf.PI*2/sides),b=(j+1)*(Mathf.PI*2/sides);
                m.Quad(Point(rings[10],a),Point(rings[10],b),Point(shoulder,b),Point(shoulder,a),Seal);
                m.Quad(Point(shoulder,a),Point(shoulder,b),Point(lensLip,b),Point(lensLip,a),Dark);
                m.Quad(Point(lensLip,a),Point(lensLip,b),Point(rim,b),Point(rim,a),Seal);
                m.Tri(Vector3.forward*rim.z,Point(rim,a),Point(rim,b),Dark);
            }
            Lens(m,new Vector3(0,.008f,.757f),.041f);
            m.BevelBox(new Vector3(0,-.041f,.759f),new Vector3(.037f,.010f,.006f),Seal,.0018f);
            m.Box(new Vector3(0,-.041f,.762f),new Vector3(.030f,.006f,.0008f),Black);
        }
        static void Lens(MeshBuild m,Vector3 at,float r)
        {
            // The dark shroud extends beyond the lens. Glass is shallowly
            // curved and recessed, with a thin coating reflection at its edge.
            const int count=24;
            for(int i=0;i<count;i++)
            {
                float a=i*(Mathf.PI*2/count),b=(i+1)*(Mathf.PI*2/count);
                var axisA=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*r;
                var axisB=new Vector3(Mathf.Cos(b),Mathf.Sin(b),0)*r;
                var p=at+axisA;var q=at+axisB;
                void Profile(float scale,float z,int material)
                {
                    var nextA=at+axisA*scale+Vector3.forward*z;
                    var nextB=at+axisB*scale+Vector3.forward*z;
                    m.Quad(p,q,nextB,nextA,material);
                    p=nextA;q=nextB;
                }
                Profile(.99f,.006f,Seal);
                Profile(.92f,.009f,Metal);
                Profile(.89f,.030f,Dark);
                Profile(.84f,.032f,Seal);
                Profile(.77f,.032f,Metal);
                Profile(.71f,.021f,Black);
                Profile(.65f,.020f,Seal);
                Profile(.60f,.0208f,i>=6&&i<=9?Glint:Glass);
                Profile(.44f,.022f,Glass);
                m.Tri(at+Vector3.forward*.0227f,p,q,Black);
            }
        }
        static readonly Vector2[] edge={
            new Vector2(0,0),new Vector2(.093f,.72f),new Vector2(.31f,1),
            new Vector2(.74f,.60f),new Vector2(1,0),new Vector2(.42f,-.74f),new Vector2(.11f,-.51f)
        };
        static readonly Vector2[] coarse={new Vector2(0,0),new Vector2(.29f,1),new Vector2(1,0),new Vector2(.34f,-.69f)};
        // A single root joint; the outboard skin is continuous. Roll off
        // the very last edge geometrically rather than painting a tip band.
        static readonly float[] wingStations={0,.104f,.109f,.114f,.986f,1};
        static readonly float[] simple={0,1};
        static void Surfaces(MeshBuild m,Quaternion q,bool rear,int level)
        {
            float tip=rear?.436f:.674f;
            Vector3 At(float t,Vector2 sample)
            {
                float r=Mathf.Lerp(.057f,tip,t);
                float leading=rear?Mathf.Lerp(-.322f,-.431f,t):Mathf.Lerp(.428f,.244f,t);
                float trailing=rear?(level==0?HingeZ:-.609f):Mathf.Lerp(.138f,.109f,t);
                float thickness=rear?.014f:.019f;
                if(level==0&&t==1)
                {
                    leading-=rear?.003f:.006f;
                    if(!rear)trailing+=.005f;
                    thickness*=.69f;
                }
                return q*new Vector3(r,sample.y*thickness*(1-.64f*t),Mathf.Lerp(leading,trailing,sample.x));
            }
            if(level==2)
            {
                var a=At(0,Vector2.zero);var b=At(1,Vector2.zero);
                var c=At(1,Vector2.right);var d=At(0,Vector2.right);
                m.Quad(a,b,c,d,Upper);m.Quad(d,c,b,a,Belly);
                return;
            }
            var section=level==0?edge:coarse;
            var stations=level==0?wingStations:simple;
            for(int k=1;k<stations.Length;k++)
            for(int i=0;i<section.Length;i++)
            {
                var a=section[i];var b=section[(i+1)%section.Length];
                float u=stations[k-1],v=stations[k];
                bool upper=(q*Vector3.up).y*(a.y+b.y)>0;
                int paint=upper?Upper:Belly;
                if(level==0)paint=k==1?Face:k==2?Joint:paint;
                m.Quad(At(u,a),At(v,a),At(v,b),At(u,b),paint);
                if(v==1)m.Tri(At(1,new Vector2(.33f,0)),At(1,b),At(1,a),Belly);
            }
            if(level!=0)return;
            if(rear)
            {
                m.Cylinder(q*new Vector3(.105f,0,HingeZ),q*new Vector3(.416f,0,HingeZ),.005f,Dark,7);
                for(int i=0;i<2;i++)
                {
                    float start=.132f+.23f*i;
                    m.Cylinder(q*new Vector3(start,0,HingeZ),q*new Vector3(start+.026f,0,HingeZ),.006f,Metal,7);
                }
                return;
            }
            // A flush service cover and two faint stamped lines on each
            // upper surface. Map onto the same triangulation as the skin.
            int face=(q*Vector3.up).y>0?2:5;
            var fa=At(wingStations[3],edge[face]);var fb=At(wingStations[4],edge[face]);
            var fc=At(wingStations[4],edge[face+1]);var fd=At(wingStations[3],edge[face+1]);
            var bias=Vector3.Cross(fb-fa,fc-fa).normalized*.00045f;
            Vector3 Mark(float x,float y)
            {
                float v=face==2?y:1-y;
                return bias+(v<=x?fa*(1-x)+fb*(x-v)+fc*v:fa*(1-v)+fc*x+fd*(v-x));
            }
            void Stroke(float x,float y,float width,float height)
            {
                var a=Mark(x,y);var b=Mark(x+width,y);
                var c=Mark(x+width,y+height);var d=Mark(x,y+height);
                if(face==2)m.Quad(a,b,c,d,Joint);else m.Quad(d,c,b,a,Joint);
            }
            Stroke(.045f,.32f,.11f,.014f);Stroke(.045f,.71f,.11f,.014f);
            Stroke(.045f,.334f,.003f,.376f);Stroke(.152f,.334f,.003f,.376f);
            Stroke(.065f,.45f,.058f,.025f);Stroke(.065f,.51f,.042f,.025f);
        }
        static void Trim(MeshBuild m)
        {
            var root=new Vector3(.111f,0,-.001f);
            var tip=new Vector3(.414f,0,-.001f);
            var a=root+Vector3.up*.005f;var b=tip+Vector3.up*.004f;
            var c=tip+new Vector3(0,0,-.05f);var d=root+new Vector3(.016f,0,-.072f);
            m.Quad(a,b,c,d,Face);
            a.y=-a.y;b.y=-b.y;
            m.Quad(d,c,b,a,Belly);
            m.Tri(root+Vector3.up*.005f,d,a,Dark);
            m.Tri(b,c,tip+Vector3.up*.004f,Dark);
        }
        static void Propeller(MeshBuild m)
        {
            m.Cylinder(Vector3.back*.035f,Vector3.forward*.015f,.026f,Dark,15);
            m.Cylinder(Vector3.back*.038f,Vector3.back*.034f,.015f,Metal,12);
            for(int i=0;i<2;i++)
            {
                var q=Quaternion.Euler(0,0,i*180);
                Vector3 A(float r,float s)
                {
                    float chord=.011f+.009f*Mathf.Sin(Mathf.PI*r);
                    return q*new Vector3(.016f+.218f*r,.031f*r*r+chord*s,(.009f-.006f*r)*s);
                }
                for(int j=0;j<8;j++)
                {
                    float low=j*.125f,high=low+.125f;
                    var a=A(low,-1);var b=A(high,-1);var c=A(high,1);var d=A(low,1);
                    m.Quad(a,b,c,d,Dark);
                    m.Quad(d,c,b,a,Dark);
                }
            }
        }
    }
}
