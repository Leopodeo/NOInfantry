using HarmonyLib;
using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        internal const float RotaryLength=.562f;
        internal static Vector3 DrumAxis=>P(0,-.024f,.294f);
        internal static Vector3 RotaryGrip=>P(0,-.091f,.456f);

        // A single shared low-detail mesh for slung and shouldered world weapons.
        // FPS uses the same profile with a separately animated cylinder.
        [HarmonyPatch(typeof(ParatrooperKits),"GrenadeVisual")]
        static class WorldRotary
        {
            static bool Prefix(Transform __0,ref GameObject __result)
            {
                var root=new GameObject("M32A1");
                root.transform.SetParent(__0,false);
                var offset=P(0,-.028f,-RotaryLength);
                ModelAssets.MeshObject("Grenade launcher",root.transform,offset,
                    ModelAssets.Get("VCS / rotary launcher",b=>{RotaryFrame(b,false);Drum(b,false);}));
                void Anchor(string name,Vector3 position)
                {
                    var t=new GameObject(name).transform;
                    t.SetParent(root.transform,false);t.localPosition=position+offset;
                }
                Anchor("Grip_R",P(0,-.081f,.186f));
                Anchor("Grip_L",RotaryGrip);
                Anchor("ShoulderRest",P(0,-.021f,-.044f));
                __result=root;return false;
            }
        }
        internal static Mesh RotaryCylinder()
        {
            var b=new MeshBuild();Drum(b,true);
            return CloseMesh(b,"M32A1 cylinder");
        }
        static void Drum(MeshBuild b,bool close)
        {
            var z=Vector3.forward;var o=DrumAxis;
            int n=close?36:12;
            b.Cylinder(o-z*.071f,o+z*.071f,.066f,11,n);
            for(int j=0;j<6;j++)
            {
                var r=Quaternion.AngleAxis(j*60,z);
                var c=o+r*Vector3.up*.052f;
                b.Cylinder(c-z*.069f,c+z*.069f,.026f,12,close?20:8);
                if(!close)continue;
                b.Cylinder(c-z*.073f,c-z*.069f,.022f,2,20);
                b.Cylinder(c-z*.074f,c-z*.073f,.017f,10,16);
                b.Box(c+r*Vector3.up*.0257f,P(.013f,.003f,.102f),11,r);
                b.Box(c+r*Vector3.up*.0275f-z*.045f,P(.011f,.001f,.005f),j==0?8:13,r);
            }
            foreach(int s in new[]{-1,1})
            {
                var e=o+s*z*.067f;
                b.Cylinder(e-z*.006f,e+z*.006f,.079f,close?12:11,n);
                if(close)b.Cylinder(e-z*.0015f,e+z*.0015f,.0797f,2,n);
            }
        }
        static void RotaryFrame(MeshBuild b,bool close)
        {
            int n=close?24:10;
            var z=Vector3.forward;var y=Vector3.up;
            Vector3 Bore(float f)=>P(0,.028f,f);
            // Telescoping stock, relieved butt, pistol grip and trigger guard.
            b.Cylinder(P(0,.009f,-.029f),P(0,.009f,.148f),.018f,2,n);
            b.BevelBox(P(0,.005f,.016f),P(.044f,.046f,.095f),12,.007f);
            b.BevelBox(P(0,-.019f,-.032f),P(.049f,.117f,.025f),12,.006f);
            b.BevelBox(P(0,-.019f,-.046f),P(.05f,.119f,.009f),2,.003f);
            b.Beam(P(0,-.063f,-.035f),P(0,-.009f,.055f),.018f,11);
            b.BevelBox(P(0,.013f,.163f),P(.069f,.079f,.111f),12,.012f);
            b.BevelBox(P(0,-.065f,.186f),P(.036f,.124f,.043f),2,.007f);
            b.BevelBox(P(0,-.006f,.209f),P(.107f,.112f,.021f),12,.009f);
            b.Box(P(0,-.066f,.224f),P(.012f,.006f,.054f),2);
            b.Box(P(0,-.055f,.249f),P(.012f,.024f,.006f),2);
            // Bridge clears the cylinder. Raised rail seats the optic precisely
            // on the same centre as the glass and the ADS camera.
            b.BevelBox(P(0,.063f,.314f),P(.043f,.015f,.335f),12,.003f);
            b.BevelBox(P(0,.053f,.186f),P(.048f,.014f,.066f),11,.002f);
            b.BevelBox(P(0,-.008f,.381f),P(.107f,.13f,.024f),12,.008f);
            b.Cylinder(Bore(.381f),Bore(RotaryLength-.005f),.028f,2,n);
            b.BevelBox(Bore(.451f),P(.067f,.066f,.127f),12,.008f);
            b.Cylinder(Bore(.514f),Bore(.529f),.033f,11,n);
            b.Cylinder(Bore(.552f),Bore(.561f),.031f,10,n);
            b.Cylinder(Bore(.561f),Bore(RotaryLength),.022f,15,n);
            b.BevelBox(P(0,-.022f,.456f),P(.046f,.042f,.057f),2,.006f);
            b.Cylinder(RotaryGrip-y*.058f,RotaryGrip+y*.065f,.0205f,2,n);
            b.Cylinder(RotaryGrip-y*.061f,RotaryGrip-y*.054f,.0235f,11,n);
            if(!close)
            {
                b.Box(P(0,.084f,.259f),P(.046f,.03f,.084f),2);
                b.Cylinder(P(0,.12f,.227f),P(0,.12f,.292f),.028f,2,10);
                return;
            }
            Sight(b,.027f);
            for(int j=0;j<22;j++)
                b.Box(P(0,.072f,.165f+.0145f*j),P(.032f,.005f,.008f),2);
            for(int j=0;j<10;j++)
            {
                var a=RotaryGrip+y*(j*.009f-.046f);
                b.Cylinder(a,a+y*.003f,.0216f,1,18);
            }
            foreach(int side in new[]{-1,1})
            {
                b.BevelBox(P(side*.035f,.023f,.458f),P(.008f,.032f,.105f),11,.002f);
                for(int j=0;j<8;j++)
                    b.Box(P(.04f*side,.023f,.412f+.013f*j),P(.005f,.028f,.007f),2);
                b.BevelBox(P(side*.036f,.016f,.157f),P(.006f,.037f,.065f),11,.002f);
                for(int j=0;j<2;j++)
                {
                    var c=P(.039f*side,.025f,.137f+j*.042f);
                    b.Cylinder(c,c+Vector3.right*.003f*side,.005f,10,12);
                    b.Cylinder(c+Vector3.right*.003f*side,c+Vector3.right*.0036f*side,.0027f,15,6);
                }
                b.BevelBox(P(.046f*side,.021f,.207f),P(.022f,.019f,.037f),2,.003f);
                b.Box(P(.046f*side,.023f,.1875f),P(.014f,.003f,.002f),8);
            }
        }
    }
}
