using UnityEngine;
using UnityEngine.Rendering;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        static void Catch(MeshBuild b,Vector3 position)
        {
            b.BevelBox(position+Vector3.back*.00075f,P(.021f,.0057f,.0026f),2,.00072f);
            for(int j=-3;j<=3;j++)
            {
                var point=position+P(.0025f*j,0,-.0021f);
                b.Box(point,P(.00114f,.00385f,.00134f),j==0?1:10);
            }
            Etch(b,position+P(-.0107f,.0011f,-.0012f),P(.0016f,0,0),P(0,.00115f,0),8);
        }

        static void SideRail(MeshBuild b,float side,float at,float y,int basePaint)
        {
            // A solid mounting shoe intersects the shroud and carries the
            // side rail across its slots. Keep both pieces on the same rig.
            var origin=P(side*.029f,y,at);
            b.BevelBox(P(side*.022f,y-.002f,at),P(.014f,.023f,.066f),2,.0015f);
            b.BevelBox(origin,P(.011f,.025f,.067f),basePaint,.0025f);
            for(int j=-2;j<=2;j++)
            {
                var key=origin+P(.0056f*side,0,.011f*j);
                b.BevelBox(key,P(.008f,.029f,.0064f),2,.00115f);
            }
            foreach(int j in new[]{-1,1})
            {
                var key=origin+P(.0085f*side,-.004f,.024f*j);
                b.Cylinder(key,key+P(.003f*side,0,0),.0037f,10,12);
                b.Cylinder(key+P(.003f*side,0,0),key+P(.00345f*side,0,0),.0023f,15,6);
            }
        }

        // Rail hardware has its own mass and clearances. The remote paddle
        // sits just ahead of the support thumb, outside the sight window.
        static void PatrolLight(MeshBuild b,bool recon)
        {
            SideRail(b,-1,.471f,.011f,10);
            float x=-.048f;
            void At(float z,float r,float w,int color,int sides=20)
                =>b.Cylinder(P(x,.021f,z),P(x,.021f,z+w),r,color,sides);
            At(.442f,.0135f,.087f,2);
            At(.522f,.0176f,.027f,1);
            At(.537f,.0184f,.004f,10);
            At(.548f,.0145f,.003f,15);
            At(.5509f,.0123f,.0009f,4);
            At(.440f,.014f,.0095f,10);
            At(.437f,.011f,.004f,2);
            At(.4364f,.0073f,.002f,15);
            for(int i=0;i<5;i++)At(.508f+i*.0065f,.0148f,.002f,10);
            for(int i=0;i<2;i++)
            {
                float z=.456f+i*.037f;
                At(z,.016f,.007f,1);
                // Tapered bridge and transverse clamp physically connect each
                // band to the side rail, including when seen over the thumb.
                float mid=z+.0035f;
                b.BevelBox(P(-.038f,.015f,mid),P(.022f,.021f,.014f),2,.0017f);
                b.BevelBox(P(-.033f,.025f,mid),P(.016f,.007f,.014f),1,.001f);
                b.Cylinder(P(-.039f,.028f,mid),P(-.039f,.0298f,mid),.00285f,10,12);
                b.Cylinder(P(-.039f,.0298f,mid),P(-.039f,.0301f,mid),.00158f,15,6);
                var pin=P(x,.037f,z+.0035f);
                b.Cylinder(pin,pin+Vector3.up*.0018f,.00275f,10,12);
                b.Cylinder(pin+Vector3.up*.0018f,pin+Vector3.up*.002f,.0015f,15,6);
            }
            // Full-width rail adapter with two jaws. The remote pad sits
            // on its flat top instead of hanging off the left edge.
            b.BevelBox(P(0,.0453f,.395f),P(.039f,.0057f,.064f),2,.0013f);
            foreach(int side in new[]{-1,1})
            {
                b.BevelBox(P(side*.0185f,.041f,.395f),P(.0056f,.010f,.062f),1,.0011f);
                b.BevelBox(P(side*.015f,.0383f,.395f),P(.009f,.0038f,.059f),2,.0007f);
                foreach(float z in new[]{.375f,.416f})
                {
                    var p0=P(.0205f*side,.041f,z);
                    b.Cylinder(p0,p0+Vector3.right*(.0028f*side),.0032f,10,10);
                    b.Cylinder(p0+Vector3.right*(.0028f*side),p0+Vector3.right*(.0031f*side),.0015f,15,6);
                }
            }
            var control=P(-.002f,.0524f,.395f);
            b.BevelBox(control,P(.0254f,.011f,.061f),2,.002f);
            b.BevelBox(control+P(0,.006f,0),P(.0205f,.0037f,.045f),1,.001f);
            for(int j=-3;j<=3;j++)
                b.Box(control+P(0,.008f,.0054f*j),P(.016f,.0011f,.0024f),j==3&&recon?8:2);
            var p=P(x,.021f,.437f);
            Vector3 Cable(float t)
            {
                float n=1-t;
                return p*(n*n)+P(-.044f,.054f,.412f)*(2*t*n)+P(-.013f,.051f,.410f)*(t*t);
            }
            for(int j=0;j<7;j++)b.Cylinder(Cable(j/7f),Cable((j+1)/7f),.00228f,2,7);
            if(!recon)return;
            var lug=P(.037f,.011f,.457f);
            SideRail(b,1,.459f,.008f,2);
            b.BevelBox(lug,P(.029f,.032f,.066f),5,.005f);
            b.BevelBox(lug+P(0,.018f,.004f),P(.025f,.008f,.058f),2,.002f);
            Stud(b,lug+P(.005f,0,-.033f),.006f);
            Stud(b,lug+P(-.006f,0,-.033f),.003f);
        }

        static void FeedGuide(MeshBuild b,bool belt)
        {
            if(belt)
            {
                // Short hinged belt guide, a pair of folded links and latch.
                b.BevelBox(P(-.047f,-.004f,.292f),P(.047f,.012f,.094f),1,.003f);
                b.Cylinder(P(-.067f,-.004f,.244f),P(-.067f,-.004f,.34f),.0064f,2,16);
                Stud(b,P(-.067f,-.004f,.2435f),.0044f);
                b.BevelBox(P(-.045f,.020f,.256f),P(.011f,.022f,.061f),1,.003f);
                for(int j=0;j<5;j++)
                    b.Box(P(-.051f,.021f,.236f+j*.0085f),P(.002f,.016f,.002f),2,Quaternion.Euler(12,0,0));
                b.Cylinder(P(-.042f,.026f,.330f),P(.042f,.026f,.330f),.0105f,2,16);
                b.Cylinder(P(-.043f,.026f,.330f),P(-.042f,.026f,.330f),.006f,10,12);
                return;
            }
            // Shortened carbine and rifle retain a two-pin well catch.
            var release=P(-.030f,-.019f,.260f);
            b.BevelBox(release,P(.009f,.019f,.024f),1,.0024f);
            for(int j=-2;j<=2;j++)
                b.Box(release+P(-.0048f,.003f*j,0),P(.0019f,.0013f,.017f),2);
            b.Cylinder(P(-.025f,-.018f,.279f),P(-.031f,-.018f,.279f),.005f,10,12);
            b.Cylinder(P(-.031f,-.018f,.279f),P(-.0316f,-.018f,.279f),.003f,15,6);
        }

        static Mesh zoomCollar;
        internal static Transform Collar(Transform receiver)
        {
            if(!zoomCollar)
            {
                var b=new MeshBuild();
                EquipmentGeometry.Ring(b,P(0,0,-.002f),P(0,0,.0185f),.035f,.028f,2,15,56);
                EquipmentGeometry.Ring(b,P(0,0,-.0025f),P(0,0,.001f),.035f,.034f,10,2,56);
                EquipmentGeometry.Ring(b,P(0,0,-.0023f),P(0,0,.002f),.0289f,.0273f,1,2,56);
                for(int j=0;j<40;j++)
                {
                    var q=Quaternion.AngleAxis(j*9,Vector3.forward);
                    b.Box(q*P(0,.035f,.008f),P(.0021f,.0017f,.014f),j%4==0?10:1,q);
                }
                for(int j=0;j<9;j++)
                {
                    var q=Quaternion.AngleAxis(j*30,Vector3.forward);
                    int n=4+j*2;
                    var point=q*P(0,.0314f,-.00212f);
                    if(n>=10)Numeral(b,point+q*P(-.0014f,0,0),.0014f,n/10,14,q);
                    Numeral(b,point+q*P(n>=10?.0014f:0,0,0),.0014f,n%10,14,q);
                    Etch(b,point+q*P(0,.0025f,-.00042f),q*P(.00052f,0,0),q*P(0,.0016f,0),12);
                }
                var handle=Quaternion.AngleAxis(-34,Vector3.forward);
                b.Box(handle*P(0,.037f,.011f),P(.009f,.010f,.012f),1,handle);
                b.Box(handle*P(0,.042f,.011f),P(.012f,.003f,.014f),2,handle);
                zoomCollar=CloseMesh(b,"Zoom collar");
                zoomCollar.UploadMeshData(true);
            }
            var go=new GameObject("VCS / optical magnification ring"){layer=receiver.gameObject.layer};
            go.transform.SetParent(receiver,false);
            go.transform.localPosition=P(0,.087f,.114f);
            go.AddComponent<MeshFilter>().sharedMesh=zoomCollar;
            var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=HandMaterial;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            return go.transform;
        }
    }
}
