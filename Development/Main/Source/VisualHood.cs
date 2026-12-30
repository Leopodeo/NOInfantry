using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        static Vector3 HA(float x,float y,float z)=>P(x,HoloEye+y,HoloPlane+z);

        // Continuous, bevelled casting. The lens sits inside one aperture.
        // The entire opening is clear without a second hood or a slot of sky.
        static void SightHousing(MeshBuild b)
        {
            Vector3 V(int i,float lip,float depth)
            {
                int q=(i/8)&3;
                float angle=(q*90+i%8*(90f/7))*Mathf.Deg2Rad;
                float r=.0038f+lip;
                float x=(q==1||q==2?-.0112f:.0112f)+r*Mathf.Cos(angle);
                float y=(q>=2?-.0077f:.0077f)+r*Mathf.Sin(angle);
                return HA(x,y,depth+y*.075f);
            }
            // One rounded front edge and a matte recess around the glass.
            // Retain the same 30 x 23 clear window, coating, and optical axis.
            for(int i=0;i<32;i++)
            {
                void Band(float a,float z0,float c,float z1,int swatch)=>
                    b.Quad(V(i,a,z0),V(i+1,a,z0),V(i+1,c,z1),V(i,c,z1),swatch);
                Band(.0071f,-.0125f,.0071f,.0215f,2);
                Band(.0071f,.0215f,.0062f,.0224f,1);
                Band(.0062f,.0224f,.0015f,.0224f,2);
                Band(.0015f,.0224f,.0002f,.0176f,15);
                Band(.0002f,.0176f,0,-.009f,15);
                Band(0,-.009f,.0011f,-.0130f,2);
                Band(.0011f,-.0130f,.002f,-.0138f,1);
                Band(.002f,-.0138f,.0063f,-.0138f,2);
                Band(.0063f,-.0138f,.0071f,-.0125f,1);
            }
            for(int e=-1;e<=1;e+=2)
                b.BevelBox(HA(.0192f*e,-.0147f,.003f),P(.0062f,.0142f,.0374f),2,.0014f);
        }

        static void HoodBattery(MeshBuild b)
        {
            void Cell(float a,float z,float r,int swatch)=>
                b.Cylinder(HA(a,-.028f,.0555f),HA(z,-.028f,.0555f),r,swatch,24);
            Cell(-.021f,.0205f,.0128f,2);
            Cell(.0195f,.0235f,.01225f,1);
            Cell(.0235f,.024f,.01075f,2);
            Cell(-.0285f,-.0198f,.0136f,1);
            Cell(-.029f,-.0285f,.0123f,2);
            Cell(-.0294f,-.029f,.008f,10);
            Cell(-.0296f,-.0294f,.0065f,2);
            for(int i=0;i<20;i++)
            {
                var q=Quaternion.AngleAxis(i*18,Vector3.right);
                var p=HA(-.0245f,-.028f,.0555f)+q*P(0,.0134f,0);
                b.Box(p,P(.0058f,.0013f,.002f),2,q);
            }
            var eye=HA(-.0253f,-.027f,.032f);
            var post=HA(-.0285f,-.026f,.0555f);
            Vector3 Wire(float t)
            {
                float u=1-t;
                return eye*(u*u)+HA(-.038f,-.021f,.042f)*(2*t*u)+post*(t*t);
            }
            for(int i=0;i<8;i++)
                b.Cylinder(Wire(i/8f),Wire((i+1)/8f),.00076f,1,6);
        }

        static void HoodKeys(MeshBuild b)
        {
            // Recessed rubber pushers on the left. The opposing side carries
            // two captive adjustment screws with short radial tick marks.
            b.BevelBox(HA(-.0244f,-.025f,.004f),P(.0056f,.019f,.044f),2,.0014f);
            for(int i=-1;i<=1;i++)
            {
                var p=HA(-.0281f,-.025f,.004f+.013f*i);
                b.BevelBox(p,P(.0034f,.012f,.0118f),1,.0013f);
                var face=p+P(-.00175f,0,0);
                if(i==0)
                {
                    b.Cylinder(face,face+Vector3.left*.0003f,.0026f,2,10);
                    b.Cylinder(face+Vector3.left*.0003f,face+Vector3.left*.0004f,.0016f,6,10);
                }
                else
                {
                    b.Box(face,P(.0004f,.001f,.0055f),6);
                    if(i==1)b.Box(face,P(.0004f,.0055f,.001f),6);
                }
            }
            for(int i=0;i<2;i++)
            {
                var p=HA(.024f,-.023f,-.005f+i*.019f);
                b.Cylinder(p,p+P(.0026f,0,0),.0079f,15,20);
                b.Cylinder(p+P(.002f,0,0),p+P(.003f,0,0),.0058f,10,20);
                b.Box(p+P(.003f,0,0),P(.00055f,.0014f,.0095f),15,Quaternion.Euler(i==0?35:-25,0,0));
                for(int j=0;j<7;j++)
                {
                    var q=Quaternion.AngleAxis(j*26-78,Vector3.right);
                    b.Box(p+q*P(.00264f,.00695f,0),P(.0004f,.0011f,.00055f),j==3?12:1,q);
                }
            }
        }

        static void Holo(MeshBuild b)
        {
            // Raised rail saddle, recessed fasteners and offset quick release.
            b.BevelBox(HA(0,-.044f,.017f),P(.039f,.011f,.088f),2,.002f);
            b.BevelBox(HA(0,-.0378f,.019f),P(.045f,.006f,.095f),10,.00145f);
            b.BevelBox(HA(0,-.030f,.012f),P(.047f,.018f,.082f),2,.0038f);
            b.BevelBox(HA(0,-.0205f,.003f),P(.0448f,.015f,.054f),1,.0032f);
            b.BevelBox(HA(0,-.0147f,.001f),P(.038f,.0064f,.039f),2,.0012f);
            b.BevelBox(HA(0,-.027f,-.022f),P(.043f,.019f,.012f),2,.002f);
            b.BevelBox(HA(0,-.027f,-.028f),P(.036f,.013f,.003f),1,.0013f);
            b.BevelBox(HA(0,-.027f,-.02955f),P(.021f,.0082f,.0014f),2,.0004f);
            for(int i=-2;i<=2;i++)
                b.Box(HA(i*.0036f,-.027f,-.0304f),P(.0016f,.0058f,.0007f),15);
            for(int i=-1;i<=1;i+=2)
            {
                Stud(b,HA(i*.0142f,-.027f,-.0295f),.0025f);
                b.BevelBox(HA(i*.019f,-.045f,.015f),P(.005f,.011f,.088f),2,.0013f);
                b.Box(HA(i*.0175f,-.038f,-.0282f),P(.003f,.0013f,.0012f),10);
                b.BevelBox(HA(i*.0212f,-.0215f,.005f),P(.005f,.018f,.041f),2,.0012f);
            }
            var pivot=HA(-.0248f,-.042f,.043f);
            b.Cylinder(pivot-Vector3.up*.0056f,pivot+Vector3.up*.0056f,.0055f,1,14);
            b.BevelBox(HA(-.025f,-.042f,.009f),P(.007f,.009f,.064f),2,.0017f);
            b.BevelBox(HA(-.027f,-.042f,-.020f),P(.008f,.009f,.021f),1,.0017f);
            for(int j=0;j<4;j++)b.Box(HA(-.031f,-.042f,-.013f-.004f*j),P(.0012f,.006f,.0018f),2);
            Stud(b,HA(-.026f,-.042f,-.0308f),.0029f);
            b.Cylinder(HA(.021f,-.042f,.043f),HA(.027f,-.042f,.043f),.005f,10,10);
            b.Cylinder(HA(.027f,-.042f,.043f),HA(.0275f,-.042f,.043f),.0027f,15,6);
            SightHousing(b);
            HoodBattery(b);
            HoodKeys(b);
        }
    }
}
