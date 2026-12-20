using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class SupportEquipmentModels
    {
        private const int Olive=0, DarkOlive=1, Graphite=2, Canvas=3, Glass=4;
        private const int Steel=6, Marking=8, Webbing=10, Rubber=15;

        internal static void MortarBase(MeshBuild mesh)
        {
            mesh.Frustum(new Vector3(0,.014f,.12f),new Vector3(0,.047f,.12f),.43f,.46f,Graphite,8);
            mesh.Frustum(new Vector3(0,.047f,.12f),new Vector3(0,.089f,.12f),.46f,.39f,Olive,8);
            mesh.Cylinder(new Vector3(0,.088f,.10f),new Vector3(0,.117f,.10f),.145f,DarkOlive,16);
            EquipmentGeometry.Fasteners(mesh,new Vector3(0,.114f,.10f),Vector3.up,.115f,.012f,6,Steel);
            for(int i=0;i<4;i++)
            {
                var angle=Quaternion.AngleAxis(45f+90f*i,Vector3.up);
                var center=new Vector3(0,.093f,.12f);
                mesh.Box(center+angle*(Vector3.forward*.25f),new Vector3(.064f,.028f,.23f),DarkOlive,angle);
            }
            mesh.Box(new Vector3(-.44f,.105f,-.20f),new Vector3(.24f,.21f,.39f),DarkOlive);
            mesh.Box(new Vector3(-.44f,.213f,-.20f),new Vector3(.25f,.032f,.40f),Olive);
            for(int i=0;i<3;i++)
                mesh.Box(new Vector3(-.44f,.234f,-.32f+.12f*i),new Vector3(.18f,.012f,.024f),Graphite);
            mesh.Box(new Vector3(-.44f,.143f,-.403f),new Vector3(.086f,.037f,.018f),Marking);
        }

        internal static void MortarTube(MeshBuild mesh)
        {
            mesh.Frustum(Vector3.zero,Vector3.forward*.23f,.079f,.054f,DarkOlive,20);
            mesh.Cylinder(Vector3.forward*.22f,Vector3.forward*.83f,.054f,Olive,20);
            mesh.Frustum(Vector3.forward*.83f,Vector3.forward*.945f,.054f,.062f,Graphite,20);
            EquipmentGeometry.Ring(mesh,Vector3.forward*.943f,Vector3.forward*1.015f,.073f,.039f,Steel,Rubber);
            for(int i=0;i<4;i++)
            {
                float z=.32f+.107f*i;
                mesh.Cylinder(Vector3.forward*z,Vector3.forward*(z+.025f),.062f,DarkOlive,20);
            }
            mesh.Box(new Vector3(.092f,0,.48f),new Vector3(.12f,.068f,.16f),Graphite);
            mesh.Box(new Vector3(.143f,.045f,.45f),new Vector3(.095f,.11f,.115f),DarkOlive);
            mesh.Cylinder(new Vector3(.15f,.092f,.39f),new Vector3(.15f,.092f,.51f),.028f,Graphite,12);
            mesh.Cylinder(new Vector3(.15f,.092f,.51f),new Vector3(.15f,.092f,.516f),.020f,Glass,12);
            mesh.Cylinder(new Vector3(.184f,.031f,.40f),new Vector3(.213f,.031f,.40f),.026f,Steel,12);
            mesh.Box(new Vector3(.145f,.111f,.44f),new Vector3(.035f,.009f,.046f),Marking);
        }

        internal static void MortarSupport(MeshBuild mesh)
        {
            mesh.Cylinder(Vector3.zero,Vector3.forward*.50f,.023f,DarkOlive,12);
            mesh.Cylinder(Vector3.forward*.47f,Vector3.forward*.94f,.013f,Steel,12);
            mesh.Cylinder(Vector3.forward*.44f,Vector3.forward*.56f,.029f,Graphite,12);
            mesh.Cylinder(Vector3.forward*.88f,Vector3.forward,.027f,Graphite,12);
            mesh.Box(Vector3.forward*.028f,new Vector3(.08f,.05f,.06f),Graphite);
        }

        internal static void MortarBomb(MeshBuild mesh)
        {
            mesh.Cylinder(Vector3.back*.26f,Vector3.back*.07f,.013f,Graphite,16);
            mesh.Frustum(Vector3.back*.10f,Vector3.back*.015f,.015f,.0405f,DarkOlive,24);
            mesh.Cylinder(Vector3.back*.015f,Vector3.forward*.015f,.0405f,Olive,24);
            mesh.Cylinder(Vector3.forward*.015f,Vector3.forward*.031f,.0405f,Marking,24);
            mesh.Cylinder(Vector3.forward*.031f,Vector3.forward*.12f,.0405f,Olive,24);
            mesh.Frustum(Vector3.forward*.12f,Vector3.forward*.19f,.0405f,.032f,Olive,24);
            mesh.Frustum(Vector3.forward*.19f,Vector3.forward*.24f,.032f,.014f,Olive,24);
            mesh.Cylinder(Vector3.forward*.239f,Vector3.forward*.261f,.014f,Graphite,16);
            mesh.Frustum(Vector3.forward*.261f,Vector3.forward*.276f,.014f,.007f,Steel,16);
            for(int i=0;i<6;i++)
            {
                var angle=Quaternion.AngleAxis(i*60f,Vector3.forward);
                var a=angle*new Vector3(.011f,0,-.169f);
                var b=angle*new Vector3(.040f,0,-.198f);
                var c=angle*new Vector3(.040f,0,-.244f);
                var d=angle*new Vector3(.011f,0,-.254f);
                var edge=angle*(Vector3.up*.0016f);
                mesh.Quad(a+edge,b+edge,c+edge,d+edge,Graphite);
                mesh.Quad(d-edge,c-edge,b-edge,a-edge,Graphite);
                mesh.Quad(b+edge,b-edge,c-edge,c+edge,Steel);
                mesh.Quad(c+edge,c-edge,d-edge,d+edge,DarkOlive);
                mesh.Quad(a+edge,a-edge,b-edge,b+edge,DarkOlive);
            }
        }

        internal static void SupplyPack(MeshBuild mesh)
        {
            mesh.Ellipsoid(new Vector3(0,0,-.012f),new Vector3(.165f,.236f,.123f),DarkOlive,16,8);
            mesh.Box(new Vector3(0,-.059f,-.127f),new Vector3(.215f,.22f,.078f),Olive);
            mesh.Box(new Vector3(0,.037f,-.163f),new Vector3(.241f,.051f,.044f),Canvas);
            mesh.Cylinder(new Vector3(-.156f,.192f,-.089f),new Vector3(.156f,.192f,-.089f),.053f,Olive,14);
            foreach(float side in new[]{-1f,1f})
            {
                mesh.Box(new Vector3(side*.150f,-.067f,-.057f),new Vector3(.079f,.179f,.145f),Olive);
                mesh.Box(new Vector3(side*.152f,.029f,-.058f),new Vector3(.078f,.025f,.149f),Canvas);
                mesh.Box(new Vector3(side*.073f,-.04f,-.169f),new Vector3(.023f,.225f,.019f),Webbing);
                mesh.Box(new Vector3(side*.073f,-.009f,-.181f),new Vector3(.034f,.030f,.014f),Graphite);
                var band=Vector3.right*(side*.107f)+new Vector3(0,.192f,-.089f);
                mesh.Cylinder(band-Vector3.right*.012f,band+Vector3.right*.012f,.055f,Graphite,14);
            }
            mesh.Box(new Vector3(0,-.107f,-.169f),new Vector3(.052f,.036f,.009f),Marking);
        }

        internal static void ChargeCase(MeshBuild mesh)
        {
            mesh.Box(Vector3.zero,new Vector3(.215f,.133f,.098f),DarkOlive);
            mesh.Box(new Vector3(0,.060f,0),new Vector3(.219f,.029f,.102f),Olive);
            foreach(float side in new[]{-1f,1f})
            {
                mesh.Box(new Vector3(side*.106f,0,0),new Vector3(.027f,.143f,.11f),Graphite);
                mesh.Box(new Vector3(side*.059f,.043f,.053f),new Vector3(.021f,.032f,.008f),Steel);
            }
            mesh.Box(new Vector3(0,.026f,.051f),new Vector3(.066f,.030f,.008f),Graphite);
            mesh.Box(new Vector3(0,.027f,.057f),new Vector3(.045f,.012f,.005f),Marking);
            mesh.Box(new Vector3(0,.081f,0),new Vector3(.060f,.015f,.028f),Rubber);
        }
    }
}
