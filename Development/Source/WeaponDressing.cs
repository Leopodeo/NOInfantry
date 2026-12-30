using UnityEngine;

namespace NOInfantry.Squads
{
    // Static details in the original weapon's local frame. The rig, silhouette
    // endpoints, magazine, mechanism and gameplay muzzle retain their bind poses.
    internal static class WeaponDressing
    {
        static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        internal static void Primary(MeshBuild b,float length,bool heavy,bool belt,bool marksman)
        {
            float side=heavy?.0335f:belt?.0365f:.0295f;
            for(int s=-1;s<=1;s+=2)
            {
                b.Box(P(s*(side+.0004f),.024f,.259f),P(.002f,.004f,.139f),1);
                b.Box(P(s*(side+.0006f),-.007f,.283f),P(.002f,.003f,.058f),10);
                b.Box(P(s*(side+.002f),.015f,.184f),P(.007f,.016f,.011f),1);
                for(int j=0;j<4;j++)b.Box(P(s*(side+.005f),.012f,.181f+j*.002f),P(.002f,.008f,.001f),10);
            }
            if(heavy||marksman)
            {
                for(int i=0;i<12;i++)
                {
                    var q=Quaternion.AngleAxis(i*30,Vector3.forward);
                    b.Box(P(0,.087f,.142f)+q*P(0,.027f,0),P(.004f,.003f,.035f),2,q);
                }
                b.Cylinder(P(0,.087f,.169f),P(0,.087f,.172f),.0275f,6,16);
                b.Cylinder(P(0,.116f,.254f),P(0,.128f,.254f),.018f,2,14);
                b.Box(P(-.002f,.122f,.235f),P(.003f,.006f,.002f),12);
            }
            if(heavy&&length>.66f)
            {
                var cap=length-.09f;
                b.BevelBox(P(0,-.015f,.307f),P(.076f,.078f,.130f),1,.009f);
                b.BevelBox(P(0,-.050f,.309f),P(.068f,.048f,.098f),2,.006f);
                for(int s=-1;s<=1;s+=2)
                    for(int i=0;i<4;i++)b.Box(P(s*.038f,.004f,.265f+i*.026f),P(.002f,.013f,.018f),15);
                if(cap>.670f)
                {
                    b.Cylinder(P(0,0,.645f),P(0,0,cap),.025f,1,16);
                    for(int s=-1;s<=1;s+=2)
                        for(int j=0;j<6;j++)
                            b.Box(P(.0246f*s,0,Mathf.Lerp(.656f,cap-.01f,j*.2f)),P(.003f,.012f,.009f),15);
                }
            }
            if(belt)
            {
                b.BevelBox(P(0,.028f,.284f),P(.082f,.018f,.129f),1,.004f);
                b.Cylinder(P(-.045f,.03f,.341f),P(.045f,.03f,.341f),.006f,10,9);
                for(int i=0;i<6;i++)b.Box(P(-.04f,.019f,.232f+i*.016f),P(.004f,.014f,.009f),2);
            }
        }
        internal static void RailLight(MeshBuild b,float length)
        {
            if(length<.575f)return;
            b.BevelBox(P(-.029f,.011f,.471f),P(.012f,.026f,.066f),10,.002f);
            void Tube(float z,float r,float w,int swatch)=>
                b.Cylinder(P(-.048f,.021f,z),P(-.048f,.021f,z+w),r,swatch,10);
            Tube(.440f,.0135f,.087f,2);
            Tube(.522f,.0176f,.027f,1);
            Tube(.537f,.0184f,.004f,10);
            Tube(.548f,.0145f,.003f,15);
            Tube(.5509f,.0123f,.0009f,4);
            Tube(.440f,.014f,.0095f,10);
            Tube(.456f,.016f,.007f,1);
            Tube(.493f,.016f,.007f,1);
            b.BevelBox(P(-.017f,.045f,.395f),P(.025f,.011f,.061f),2,.002f);
            b.Beam(P(-.048f,.021f,.442f),P(-.047f,.041f,.413f),.004f,2);
            b.Beam(P(-.047f,.041f,.413f),P(-.025f,.044f,.408f),.004f,2);
        }
        internal static void Launcher(GameObject model,string profile)
        {
            var muzzle=model.transform.Find("MuzzleVisual");
            var trigger=model.transform.Find("Grip_R");
            if(!muzzle||!trigger||muzzle.localPosition.sqrMagnitude>.00001f||
                trigger.localPosition.z>-.38f||trigger.localPosition.z<-.72f)return;
            bool man=profile=="MANPADS",guided=profile=="AT145",small=profile=="LightRPG";
            if(!man&&!guided&&!small&&profile!="RPG")return;
            float radius=man?.053f:guided?.064f:small?.036f:.037f;
            float grip=-trigger.localPosition.z;
            float length=man?1.31f:guided?1.19f:small?.79f:1.02f;
            var mesh=ModelAssets.Get("Field launcher trim "+profile,b=>{
                // Beaded end seams, wear strip, sling keepers and optic adjustment.
                void Band(float z,float width,float r,int swatch)
                    =>b.Cylinder(P(0,0,z),P(0,0,z+width),r,swatch,14);
                Band(-.072f,.009f,radius*1.225f,2);
                Band(-.028f,.005f,radius*1.212f,10);
                Band(-.088f,.011f,radius*1.034f,8);
                Band(-length+.071f,.007f,radius*1.26f,2);
                for(int i=0;i<2;i++)
                {
                    var z=-length*(i==0?.72f:.37f)+.012f;
                    var latch=P(-radius*1.12f,0,z);
                    b.BevelBox(latch,P(.014f,.026f,.034f),2,.002f);
                    b.Box(latch-Vector3.right*.008f,P(.003f,.008f,.021f),10);
                }
                for(int i=0;i<4;i++)
                    b.Box(P(0,radius+.0004f,-.265f+i*.014f),P((i==0?.028f:.021f),.0014f,.004f),i==0?8:6);
                if(man||guided)
                {
                    var top=P(-.044f,.079f,-grip-.04f);
                    b.Cylinder(top+Vector3.back*.111f,top+Vector3.forward*.074f,.024f,2,14);
                    b.Cylinder(top+Vector3.back*.116f,top+Vector3.back*.098f,.027f,1,12);
                    b.Cylinder(top+Vector3.forward*.072f,top+Vector3.forward*.076f,.019f,4,14);
                    b.Cylinder(top+Vector3.back*.117f,top+Vector3.back*.116f,.018f,4,14);
                    b.Cylinder(top+Vector3.left*.021f,top+Vector3.left*.039f,.013f,10,10);
                    b.Box(P(-radius,.015f,-grip-.066f),P(.027f,.091f,.055f),1);
                }
                else
                {
                    Band(-grip+.145f,.092f,radius*1.044f,11);
                    for(int j=0;j<6;j++)Band(-grip+.150f+.015f*j,.004f,radius*1.073f,1);
                }
            });
            var trim=ModelAssets.MeshObject("Launcher optic and trim",model.transform,Vector3.zero,mesh);
            trim.gameObject.layer=model.layer;
        }
    }
}
