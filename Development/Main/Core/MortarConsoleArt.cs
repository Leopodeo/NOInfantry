using UnityEngine;

namespace NOInfantry.Squads
{
    // One static mesh on the operator's stand, independent from the elevating barrel.
    // The marker is available to optional cockpit cameras without making the core depend on them.
    internal static class MortarConsoleArt
    {
        static readonly Quaternion Tilt=Quaternion.Euler(22,0,0);
        static readonly Vector3 Centre=new Vector3(0,1.224f,.486f);
        internal static void Marker(Transform stand)
        {
            var face=new GameObject("Mortar display plane").transform;
            face.SetParent(stand,false);
            face.localPosition=Centre+Tilt*Vector3.back*.061f;
            face.localRotation=Tilt*Quaternion.Euler(0,180,0);
        }
        internal static void Build(MeshBuild b)
        {
            const int housing=1,guard=2,finish=10,glass=15,tint=4,edge=6;
            Vector3 P(float x,float y,float z)=>Centre+Tilt*new Vector3(x,y,z);
            void Plate(float x,float y,float z,float w,float h,float depth,int color)
                =>b.Box(P(x,y,z),new Vector3(w,h,depth),color,Tilt);
            void Button(float x,float y,float face,float r,int colour,int n=16)
                =>b.Cylinder(P(x,y,face+.004f),P(x,y,face),r,colour,n);
            // The camera is only 21 cm away. Keep the edges of the tactile
            // key caps soft, with a seal and a raised lip around each face.
            void Key(float x,float y,float w,float h,float z,int color)
            {
                const float cut=.0018f;
                Vector3 Point(int i,float shrink,float at)
                {
                    float u=w*.5f-shrink,v=h*.5f-shrink;
                    return (i&7) switch
                    {
                        0=>P(x-u+cut,y-v,at),1=>P(x+u-cut,y-v,at),2=>P(x+u,y-v+cut,at),3=>P(x+u,y+v-cut,at),
                        4=>P(x+u-cut,y+v,at),5=>P(x-u+cut,y+v,at),6=>P(x-u,y+v-cut,at),_=>P(x-u,y-v+cut,at)
                    };
                }
                var centre=P(x,y,z);
                for(int i=0;i<8;i++)
                {
                    var a=Point(i,0,z+.0014f);var c=Point(i+1,0,z+.0014f);
                    var d=Point(i,.0009f,z);var e=Point(i+1,.0009f,z);
                    b.Quad(a,c,Point(i+1,0,z+.009f),Point(i,0,z+.009f),guard);
                    b.Quad(d,e,c,a,color);
                    b.Tri(centre,e,d,color);
                }
            }
            b.Cylinder(new Vector3(0,1.024f,.481f),P(0,-.04f,.045f),.031f,guard,14);
            b.Cylinder(P(-.115f,-.062f,.015f),P(.115f,-.062f,.015f),.026f,finish,16);
            Plate(0,0,-.008f,.292f,.19f,.067f,housing);
            Plate(0,0,-.044f,.277f,.174f,.016f,guard);
            Plate(0,0,-.053f,.249f,.146f,.006f,finish);
            Plate(0,0,-.057f,.245f,.140f,.005f,glass);
            Plate(0,0,-.060f,.240f,.135f,.001f,tint);
            Plate(0,0,-.06065f,.237f,.132f,.00022f,glass);
            // Low-brightness status band and recessed edge gasket are still
            // visible when the operator looks up from the navigation display.
            for(int s=-1;s<=1;s+=2)
            {
                Plate(.1189f*s,0,-.0609f,.0013f,.132f,.00042f,guard);
                Plate(0,.0662f*s,-.0609f,.237f,.00105f,.00042f,guard);
                for(int i=0;i<5;i++)
                {
                    float y=.041f-i*.0205f;
                    Plate(s*.1157f,y,-.0609f,.0024f,.0047f,.00015f,i==0?7:finish);
                    Plate(s*.1116f,y,-.0609f,.004f,.00065f,.00015f,finish);
                }
            }
            // Rubber corners, captive bolts and a folding sun visor.
            for(int side=-1;side<=1;side+=2)
            {
                Plate(side*.145f,0,-.012f,.014f,.175f,.071f,guard);
                Plate(side*.141f,.049f,-.075f,.007f,.088f,.061f,housing);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    Plate(.135f*side,.083f*sign,-.009f,.041f,.029f,.083f,guard);
                    Button(side*.131f,sign*.074f,-.0548f,.0057f,glass);
                    Button(side*.131f,sign*.074f,-.0551f,.00495f,finish);
                    Button(side*.131f,sign*.074f,-.0563f,.0044f,edge);
                    Button(side*.131f,sign*.074f,-.0565f,.00225f,glass,6);
                    Plate(side*.1368f,sign*.074f,-.0564f,.0057f,.00074f,.0005f,12);
                    for(int i=0;i<3;i++)Plate(.143f*side,(.064f+i*.0065f)*sign,-.053f,.010f,.002f,.003f,finish);
                }
                for(int i=0;i<5;i++)
                {
                    float y=.041f-i*.0205f;
                    var x=side*.132f;
                    Plate(x,y,-.0525f,.0142f,.0156f,.0026f,glass);
                    Key(x,y,.012f,.0138f,-.058f,finish);
                    if(i==2)
                    {
                        Button(x,y,-.0583f,.0027f,12);
                        Button(x,y,-.05842f,.00186f,guard);
                    }
                    else
                    {
                        var dir=i<2?1:-1;
                        Plate(x,y,-.0582f,.0056f,.00082f,.00072f,12);
                        if(i==0||i==4)
                            Plate(x,y+.0024f*dir,-.0582f,.0034f,.00082f,.00072f,12);
                    }
                }
            }
            Plate(0,.098f,-.04f,.302f,.012f,.134f,housing);
            Plate(0,.091f,-.08f,.276f,.004f,.055f,guard);
            for(int j=-3;j<=3;j++)
            {
                float x=j*.021f;
                Plate(x,-.079f,-.0524f,.0187f,.0128f,.002f,glass);
                Key(x,-.079f,.0165f,.0107f,-.058f,j==3?8:finish);
                Plate(x,-.079f,-.0583f,.006f,.001f,.0007f,14);
                if(j==-3)Plate(x,-.079f,-.0583f,.001f,.005f,.0007f,14);
                if(j==-1||j==1)
                    Plate(x+.0024f*j,-.079f,-.0583f,.00086f,.0044f,.0007f,14);
                if(j==3)Plate(x-.0027f,-.078f,-.0583f,.0013f,.0029f,.0007f,14);
            }
            Plate(-.099f,-.079f,-.053f,.026f,.006f,.002f,glass);
            for(int i=0;i<4;i++)Plate(-.108f+i*.006f,-.079f,-.0541f,.0047f,.0034f,.0008f,i==3?finish:7);
            for(int i=0;i<6;i++)Plate(.08f+i*.006f,-.079f,-.053f,.002f,.006f,.002f,glass);
        }
    }
}
