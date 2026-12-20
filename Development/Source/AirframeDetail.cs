using UnityEngine;

namespace NOInfantry.Squads
{
    // Baked into the shared meshes once. No simulation objects or extra colliders.
    internal static class AirframeDetail
    {
        internal static void SupplyCradle(MeshBuild b)
        {
            foreach(float sign in new[]{-1f,1f})
            {
                // Recessed plywood hatch, its two rails and the protected load label.
                Vector3 Side(float x,float y,float z)=>new Vector3(sign*x,y,z);
                b.Box(Side(.257f,-.020f,.010f),new Vector3(.009f,.231f,.96f),11);
                b.Box(Side(.262f,-.020f,.010f),new Vector3(.008f,.213f,.947f),13);
                for(int i=0;i<2;i++)
                {
                    float y=i==0?-.115f:.078f;
                    b.Box(Side(.267f,y,.010f),new Vector3(.008f,.013f,.950f),12);
                    for(int j=0;j<7;j++)
                        b.Cylinder(Side(.270f,y,-.436f+j*.148f),Side(.274f,y,-.436f+j*.148f),.005f,6,6);
                }
                b.Box(Side(.266f,-.013f,.175f),new Vector3(.009f,.119f,.218f),1);
                b.Box(Side(.272f,-.013f,.175f),new Vector3(.004f,.103f,.199f),12);
                b.Box(Side(.275f,-.013f,.222f),new Vector3(.005f,.081f,.077f),11);
                b.Box(Side(.279f,-.013f,.222f),new Vector3(.005f,.057f,.014f),13);
                b.Box(Side(.279f,-.013f,.222f),new Vector3(.005f,.014f,.057f),13);
                for(int i=0;i<4;i++)
                    b.Box(Side(.275f,.016f-.019f*i,.126f),new Vector3(.005f,.007f,i<3?.075f:.04f),11);
                foreach(float z in new[]{-.365f,.36f})
                {
                    b.Box(Side(.268f,-.005f,z),new Vector3(.012f,.28f,.04f),1);
                    for(int edge=-1;edge<=1;edge+=2)
                    {
                        b.Box(Side(.274f,-.005f,z+edge*.016f),new Vector3(.003f,.28f,.002f),5);
                        b.Box(Side(.231f,edge*.172f,z),new Vector3(.111f,.013f,.04f),1,
                            Quaternion.Euler(0,0,-sign*edge*41));
                    }
                    b.Box(Side(.28f,-.046f,z),new Vector3(.019f,.072f,.055f),2);
                    b.Box(Side(.291f,-.046f,z),new Vector3(.007f,.044f,.042f),6);
                    b.Cylinder(Side(.29f,-.068f,z-.033f),Side(.29f,-.068f,z+.033f),.007f,10,8);
                    b.Box(Side(.296f,-.036f,z),new Vector3(.007f,.015f,.026f),8);
                }
                for(int w=0;w<2;w++)
                {
                    float z=w==0?-.223f:-.09f;
                    b.Box(Side(.267f,0,z),new Vector3(.005f,.082f,.025f),1);
                    b.Box(Side(.272f,.008f,z),new Vector3(.013f,.022f,.032f),10);
                }
                b.Cylinder(Side(.276f,.008f,-.223f),Side(.276f,.008f,-.09f),.008f,2,10);
                // Fold hinges are mounted to the shell so the pin stays on the pivot.
                b.Cylinder(Side(.222f,.132f,.19f),Side(.222f,.154f,.19f),.050f,1,16);
                b.Cylinder(Side(.222f,.154f,.19f),Side(.222f,.162f,.19f),.029f,6,12);
                b.Cylinder(Side(.222f,.161f,.19f),Side(.222f,.166f,.19f),.017f,2,6);
                b.Box(Side(.127f,.26f,.479f),new Vector3(.02f,.031f,.149f),2);
                for(int j=0;j<3;j++)
                    b.Box(Side(.128f,.278f,.435f+j*.04f),new Vector3(.016f,.007f,.02f),10);
            }
            // Two service collars and a rolled lip around the diffuser.
            foreach(float z in new[]{.06f,-.48f})
            {
                float radius=z>0?.115f:.102f;
                b.Cylinder(new Vector3(0,.27f,z-.01f),new Vector3(0,.27f,z+.01f),radius,10,24);
                for(int s=-1;s<2;s+=2)
                    b.Box(new Vector3(s*.078f,.215f,z),new Vector3(.053f,.045f,.058f),1);
            }
            EquipmentGeometry.Ring(b,new Vector3(0,.27f,-.892f),new Vector3(0,.27f,-.926f),.082f,.064f,2,15);
            EquipmentGeometry.Ring(b,new Vector3(0,.27f,.207f),new Vector3(0,.27f,.225f),.104f,.079f,10,15,28);
            for(int i=0;i<9;i++)
                b.Box(new Vector3(.087f-i*.021f,.260f,.475f),new Vector3(.011f,.013f,.068f),i==0||i==8?8:1);
        }

        internal static void Pack(MeshBuild b)
        {
            b.Box(Vector3.zero,new Vector3(.217f,.142f,.061f),1);
            b.Ellipsoid(Vector3.back*.026f,new Vector3(.139f,.083f,.042f),5,16,6);
            for(int i=-1;i<=1;i+=2)
            {
                b.Box(new Vector3(i*.077f,0,-.041f),new Vector3(.017f,.146f,.03f),1);
                b.Box(new Vector3(i*.077f,0,-.060f),new Vector3(.028f,.039f,.012f),6);
                b.Box(new Vector3(i*.077f,0,-.068f),new Vector3(.017f,.025f,.008f),2);
                b.Cylinder(new Vector3(i*.11f,.052f,-.007f),new Vector3(i*.018f,.018f,-.071f),.006f,12,6);
            }
            b.Box(Vector3.back*.071f,new Vector3(.061f,.037f,.012f),8);
        }

        internal static void DroneHull(MeshBuild b)
        {
            // Form the panel lines on the surface, even on the changing nose taper.
            const int panel=3, black=4, alloy=5, orange=6, light=9, dark=10;
            for(int j=0;j<2;j++)
            {
                float length=j==0?-.115f:.282f, w=j==0?.164f:.153f, h=j==0?.112f:.108f;
                Vector3 Section(float angle,float z)
                {
                    float sin=Mathf.Sin(angle);
                    return new Vector3(Mathf.Cos(angle)*(w+.003f),
                        (j==0?.005f:.001f)+(h+.003f)*sin*(sin>0?1f:.83f),z);
                }
                for(int i=0;i<24;i++)
                {
                    float a=i*Mathf.PI/12f,beta=(i+1)*Mathf.PI/12f;
                    b.Quad(Section(a,length-.003f),Section(beta,length-.003f),
                           Section(beta,length+.003f),Section(a,length+.003f),panel);
                }
            }
            foreach(int s in new[]{-1,1})
            {
                var slant=Quaternion.Euler(0,-s*12f,0f);
                var center=new Vector3(.134f*s,.008f,.437f);
                b.Box(center,new Vector3(.008f,.057f,.113f),dark,slant);
                for(int j=0;j<4;j++)
                    b.Box(center+slant*new Vector3(.006f*s,.001f,-.035f+.023f*j),
                        new Vector3(.006f,.049f,.009f),panel,slant*Quaternion.Euler(12,0,0));
                var service=new Vector3(.155f*s,-.024f,.024f);
                var tilt=Quaternion.Euler(0,0,-s*16f);
                b.Box(service,new Vector3(.013f,.059f,.153f),dark,tilt);
                b.Box(service+tilt*new Vector3(.006f*s,0,0),new Vector3(.007f,.05f,.143f),panel,tilt);
                b.Box(service+tilt*new Vector3(.010f*s,0,.017f),new Vector3(.004f,.028f,.057f),light,tilt);
                for(int i=-1;i<=1;i+=2)
                    b.Cylinder(service+tilt*new Vector3(.011f*s,.002f,.06f*i),
                        service+tilt*new Vector3(.015f*s,.002f,.06f*i),.0065f,alloy,7);
                b.Box(service+tilt*new Vector3(.011f*s,.002f,-.027f),new Vector3(.006f,.034f,.009f),orange,tilt);
                b.Box(new Vector3(s*.063f,.099f,.194f),new Vector3(.015f,.009f,.069f),dark,Quaternion.Euler(0,0,-s*21f));
                b.Box(new Vector3(s*.062f,.102f,.22f),new Vector3(.016f,.01f,.018f),alloy,Quaternion.Euler(0,0,-s*21f));
                b.Beam(new Vector3(s*.079f,-.073f,-.146f),new Vector3(s*.08f,-.075f,.233f),.017f,dark);
                b.Beam(new Vector3(s*.079f,-.076f,-.126f),new Vector3(s*.08f,-.078f,.214f),.012f,alloy);
            }
            b.Box(new Vector3(0,.128f,-.011f),new Vector3(.089f,.008f,.141f),dark);
            b.Box(new Vector3(0,.133f,-.011f),new Vector3(.076f,.006f,.13f),light);
            for(int j=0;j<3;j++)
                b.Box(new Vector3(0,.136f,.02f-j*.019f),new Vector3(.052f-j*.009f,.003f,.006f),panel);
            b.Cylinder(new Vector3(0,.093f,.293f),new Vector3(0,.113f,.293f),.032f,black,16);
            b.Cylinder(new Vector3(0,.113f,.293f),new Vector3(0,.122f,.293f),.024f,alloy,16);
            b.Cylinder(new Vector3(0,.122f,.293f),new Vector3(0,.126f,.293f),.014f,dark,12);
        }
    }
}