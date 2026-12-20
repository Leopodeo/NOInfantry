using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class FieldEquipmentModels
    {
        private const int Green=0,Olive=1,Dark=2,Steel=6,Label=8,Gray=10,Black=15;

        internal static void LightCarriage(MeshBuild mesh)
        {
            mesh.Cylinder(new Vector3(-.87f,.36f,0),new Vector3(.87f,.36f,0),.075f,Dark,16);
            mesh.Box(new Vector3(0,.405f,.035f),new Vector3(1.42f,.21f,.75f),Olive);
            mesh.Box(new Vector3(0,.535f,.025f),new Vector3(1.04f,.063f,.63f),Green);
            mesh.Cylinder(new Vector3(0,.48f,.045f),new Vector3(0,.57f,.045f),.34f,Dark,24);
            mesh.Cylinder(new Vector3(0,.55f,.045f),new Vector3(0,.595f,.045f),.29f,Gray,24);
            EquipmentGeometry.Fasteners(mesh,new Vector3(0,.596f,.045f),Vector3.up,.24f,.018f,10,Steel);
            for(int side=-1;side<=1;side+=2)
            {
                mesh.Box(new Vector3(side*.61f,.47f,.30f),new Vector3(.205f,.17f,.36f),Green);
                mesh.Box(new Vector3(side*.61f,.562f,.30f),new Vector3(.194f,.026f,.34f),Dark);
                var start=new Vector3(side*.28f,.36f,-.20f);
                var tip=new Vector3(side*.94f,.15f,-1.23f);
                mesh.Beam(start,tip,.13f,Olive);
                mesh.Beam(start+Vector3.up*.065f,tip+Vector3.up*.065f,.052f,Green);
                mesh.Box(tip,new Vector3(.29f,.14f,.27f),Dark,Quaternion.Euler(0,-side*26f,0));
                mesh.Beam(new Vector3(side*.49f,.33f,-.66f),new Vector3(side*.66f,.38f,-.88f),.025f,Steel);
                mesh.Box(new Vector3(side*.89f,.22f,-1.19f),new Vector3(.081f,.032f,.095f),Label);
            }
        }

        internal static void PivadsPedestal(MeshBuild mesh)
        {
            mesh.Cylinder(Vector3.zero,Vector3.up*.067f,.32f,Olive,24);
            mesh.Frustum(Vector3.up*.035f,Vector3.up*.25f,.263f,.164f,Green,20);
            mesh.Cylinder(Vector3.up*.23f,Vector3.up*.29f,.172f,Dark,20);
            EquipmentGeometry.Fasteners(mesh,Vector3.up*.071f,Vector3.up,.285f,.017f,10,Steel);
            mesh.Box(new Vector3(.21f,.12f,.05f),new Vector3(.16f,.16f,.20f),Gray);
            mesh.Box(new Vector3(-.21f,.16f,-.08f),new Vector3(.14f,.12f,.23f),Dark);
        }

        internal static void PivadsHead(MeshBuild mesh)
        {
            mesh.Box(new Vector3(0,0,-.19f),new Vector3(.425f,.34f,.56f),Olive);
            mesh.Box(new Vector3(0,.156f,-.18f),new Vector3(.358f,.068f,.51f),Green);
            mesh.Frustum(Vector3.forward*.042f,Vector3.forward*.31f,.173f,.125f,Gray,20);
            mesh.Cylinder(Vector3.forward*.27f,Vector3.forward*.43f,.125f,Dark,20);
            // The six barrels turn independently below. Keep the receiver and belt guides fixed.
            for(int i=0;i<10;i++)
            {
                float a=i*.147f;
                var pos=new Vector3(.055f+.23f*Mathf.Cos(a),-.014f-.232f*Mathf.Sin(a),-.17f);
                mesh.Box(pos,new Vector3(.042f,.048f,.15f),Dark,Quaternion.AngleAxis(-a*Mathf.Rad2Deg,Vector3.forward));
                mesh.Cylinder(pos+Vector3.back*.083f,pos+Vector3.forward*.07f,.015f,8,7);
            }
            mesh.Cylinder(new Vector3(-.326f,-.21f,-.17f),new Vector3(-.326f,.13f,-.17f),.175f,Green,20);
            mesh.Box(new Vector3(-.325f,.115f,-.095f),new Vector3(.28f,.075f,.18f),Olive);
            for(int i=0;i<5;i++)
                mesh.Box(new Vector3(-.506f,-.155f+i*.057f,-.17f),new Vector3(.014f,.018f,.20f),Dark);
            var sight=new Vector3(.267f,.235f,.062f);
            mesh.Box(sight,new Vector3(.19f,.147f,.308f),Dark);
            mesh.Box(sight+new Vector3(0,.077f,-.013f),new Vector3(.19f,.025f,.282f),Green);
            EquipmentGeometry.Ring(mesh,sight+Vector3.forward*.145f,sight+Vector3.forward*.182f,.060f,.040f,Olive,Dark,16);
            mesh.Cylinder(sight+Vector3.forward*.153f,sight+Vector3.forward*.165f,.039f,7,16);
            mesh.Box(new Vector3(.252f,.12f,-.33f),new Vector3(.13f,.18f,.24f),Gray);
            mesh.Box(new Vector3(.329f,.135f,-.33f),new Vector3(.016f,.06f,.095f),Label);
        }

        internal static void Rotor(MeshBuild mesh)
        {
            for(int i=0;i<6;i++)
            {
                float a=i*2f*Mathf.PI/6;
                var at=new Vector3(Mathf.Cos(a)*.079f,Mathf.Sin(a)*.079f,0);
                mesh.Cylinder(at+Vector3.forward*.29f,at+Vector3.forward*1.483f,.023f,Dark,12);
                EquipmentGeometry.Ring(mesh,at+Vector3.forward*1.472f,at+Vector3.forward*1.557f,.029f,.015f,Gray,Black,12);
            }
            foreach(float z in new[]{.665f,1.20f})
                EquipmentGeometry.Ring(mesh,Vector3.forward*z,Vector3.forward*(z+.049f),.127f,.071f,Gray,Dark,18);
            for(int i=0;i<6;i++)
            {
                float a=i*Mathf.PI/3;
                var tooth=new Vector3(Mathf.Cos(a)*.11f,Mathf.Sin(a)*.11f,1.22f);
                mesh.Box(tooth,new Vector3(.043f,.052f,.05f),Olive,Quaternion.AngleAxis(i*60f,Vector3.forward));
            }
        }

        internal static void HowitzerCarriage(MeshBuild mesh)
        {
            mesh.Cylinder(new Vector3(-.88f,.36f,0),new Vector3(.88f,.36f,0),.095f,Dark,18);
            mesh.Box(new Vector3(0,.48f,-.08f),new Vector3(1.56f,.26f,1.02f),Olive);
            mesh.Box(new Vector3(0,.61f,-.04f),new Vector3(1.03f,.10f,.75f),Green);
            mesh.Cylinder(new Vector3(0,.57f,.06f),new Vector3(0,.69f,.06f),.43f,Gray,24);
            EquipmentGeometry.Fasteners(mesh,new Vector3(0,.69f,.06f),Vector3.up,.38f,.027f,12,Steel);
            for(int side=-1;side<=1;side+=2)
            {
                var root=new Vector3(side*.39f,.41f,-.35f);
                var spade=new Vector3(side*.93f,.14f,-2.42f);
                mesh.Beam(root,spade,.18f,Olive);
                mesh.Beam(root+Vector3.up*.086f,spade+Vector3.up*.073f,.061f,Gray);
                mesh.Box(spade,new Vector3(.34f,.17f,.31f),Gray,Quaternion.Euler(0,-side*15f,0));
                mesh.Box(spade+Vector3.back*.14f,new Vector3(.31f,.27f,.062f),Dark,Quaternion.Euler(12f,-side*15f,0));
                var start=Vector3.Lerp(root,spade,.42f)+Vector3.up*.10f;
                mesh.Beam(start,start+Vector3.back*.29f,.035f,Steel);
                mesh.Box(Vector3.Lerp(root,spade,.78f)+Vector3.up*.102f,new Vector3(.103f,.021f,.168f),Label);
            }
        }

        internal static void HowitzerShield(MeshBuild mesh)
        {
            mesh.Frustum(new Vector3(0,.02f,.02f),new Vector3(0,.28f,.02f),.38f,.24f,Olive,16);
            // Two segmented faces leave room for the original elevating model.
            for(int side=-1;side<=1;side+=2)
            {
                var panel=new Vector3(side*.52f,.54f,.25f);
                var angle=Quaternion.Euler(9f,side*-14f,side*4f);
                mesh.Box(panel,new Vector3(.55f,.94f,.073f),Green,angle);
                mesh.Box(panel+new Vector3(side*.23f,.28f,.038f),new Vector3(.088f,.70f,.046f),Olive,angle);
                mesh.Box(panel+Vector3.up*.437f+Vector3.forward*.019f,new Vector3(.51f,.088f,.090f),Gray,angle);
                mesh.Box(panel+new Vector3(0,-.28f,-.056f),new Vector3(.47f,.095f,.07f),Dark,angle);
                EquipmentGeometry.Fasteners(mesh,panel+Vector3.forward*.041f,Vector3.forward,.187f,.014f,5,Gray);
                mesh.Box(panel+new Vector3(0,.27f,.046f),new Vector3(.16f,.042f,.01f),Label,angle);
            }
        }

        internal static void HowitzerTube(MeshBuild mesh)
        {
            mesh.Box(new Vector3(0,.01f,-.29f),new Vector3(.50f,.38f,.70f),Dark);
            mesh.Box(new Vector3(0,.174f,-.23f),new Vector3(.42f,.085f,.52f),Olive);
            mesh.Box(new Vector3(0,-.023f,-.66f),new Vector3(.38f,.27f,.18f),Gray);
            mesh.Box(new Vector3(0,.01f,-.754f),new Vector3(.285f,.23f,.016f),Black);
            EquipmentGeometry.Ring(mesh,Vector3.back*.76f,Vector3.back*.775f,.105f,.084f,Gray,Black);
            // Machined breech and side rails, jacket bands and inspection fittings.
            for(int side=-1;side<=1;side+=2)
            {
                var sideAxis=Vector3.right*side;
                var hub=new Vector3(.24f*side,.025f,-.43f);
                mesh.Cylinder(hub,hub+sideAxis*.064f,.103f,Olive,16);
                mesh.Cylinder(hub+sideAxis*.061f,hub+sideAxis*.079f,.061f,Gray,16);
                EquipmentGeometry.Fasteners(mesh,hub+sideAxis*.065f,sideAxis,.079f,.011f,7,Steel);
                mesh.Beam(hub+sideAxis*.074f,hub+sideAxis*.074f+new Vector3(0,.148f,-.138f),.032f,Dark);
                mesh.Box(new Vector3(.244f*side,.128f,-.3f),new Vector3(.026f,.034f,.57f),Olive);
                for(int i=0;i<3;i++)
                    mesh.Box(new Vector3(.246f*side,-.11f,-.53f+.17f*i),new Vector3(.025f,.066f,.094f),Gray);
            }
            mesh.Frustum(Vector3.back*.02f,Vector3.forward*.62f,.143f,.112f,Green,24);
            mesh.Frustum(Vector3.forward*.60f,Vector3.forward*3.47f,.108f,.072f,Dark,28);
            mesh.Cylinder(Vector3.forward*1.08f,Vector3.forward*1.15f,.118f,Gray,22);
            mesh.Cylinder(Vector3.forward*2.70f,Vector3.forward*2.755f,.087f,Gray,22);
            for(int side=-1;side<=1;side+=2)
            {
                var mount=new Vector3(side*.157f,.165f,0);
                mesh.Cylinder(mount+Vector3.back*.20f,mount+Vector3.forward*.93f,.052f,Olive,18);
                mesh.Cylinder(mount+Vector3.forward*.89f,mount+Vector3.forward*1.39f,.034f,Steel,16);
            }
            for(int i=0;i<6;i++)
                mesh.Cylinder(Vector3.forward*(.163f+i*.049f),Vector3.forward*(.181f+i*.049f),.14f-i*.002f,Olive,20);
            EquipmentGeometry.Ring(mesh,Vector3.forward*3.40f,Vector3.forward*3.67f,.112f,.061f,Gray,Black,24);
            foreach(float side in new[]{-1f,1f})
                mesh.Box(new Vector3(side*.109f,0,3.55f),new Vector3(.020f,.045f,.145f),Black);
        }

        internal static void SupportCarriage(MeshBuild mesh)
        {
            mesh.Cylinder(new Vector3(-.74f,.46f,0),new Vector3(.74f,.46f,0),.066f,Dark,18);
            mesh.Box(new Vector3(0,.52f,.025f),new Vector3(1.20f,.16f,.61f),Olive);
            mesh.Frustum(new Vector3(0,.55f,0),new Vector3(0,.79f,0),.29f,.18f,Green,18);
            for(int side=-1;side<=1;side+=2)
            {
                EquipmentGeometry.Wheel(mesh,new Vector3(side*.714f,.46f,0),.399f,.077f,false);
                var foot=new Vector3(side*.66f,.13f,-1.45f);
                mesh.Beam(new Vector3(side*.19f,.44f,-.05f),foot,.117f,Olive);
                mesh.Box(foot,new Vector3(.22f,.127f,.21f),Gray);
                var panel=new Vector3(side*.377f,1.008f,.32f);
                var angle=Quaternion.Euler(6f,-side*18f,side*3f);
                mesh.Box(panel,new Vector3(.466f,.72f,.047f),Green,angle);
                mesh.Box(panel+Vector3.up*.329f,new Vector3(.455f,.07f,.069f),Olive,angle);
                EquipmentGeometry.Fasteners(mesh,panel+Vector3.forward*.034f,Vector3.forward,.148f,.013f,5,Gray);
            }
        }

        internal static void SupportTube(MeshBuild mesh)
        {
            mesh.Box(new Vector3(0,.026f,-.216f),new Vector3(.307f,.281f,.372f),Olive);
            mesh.Box(new Vector3(0,-.02f,-.397f),new Vector3(.248f,.172f,.095f),Gray);
            mesh.Frustum(Vector3.back*.038f,Vector3.forward*.46f,.128f,.084f,Dark,22);
            mesh.Frustum(Vector3.forward*.42f,Vector3.forward*1.74f,.086f,.062f,Dark,24);
            EquipmentGeometry.Ring(mesh,Vector3.forward*1.69f,Vector3.forward*1.884f,.094f,.054f,Gray,Black,20);
            mesh.Cylinder(new Vector3(0,.132f,-.12f),new Vector3(0,.132f,.51f),.042f,Olive,16);
            mesh.Cylinder(new Vector3(0,.132f,.47f),new Vector3(0,.132f,.68f),.029f,Steel,16);
            mesh.Box(new Vector3(.17f,.065f,-.159f),new Vector3(.113f,.136f,.198f),Dark);
            mesh.Cylinder(new Vector3(.17f,.129f,-.16f),new Vector3(.17f,.154f,-.16f),.039f,Gray,12);
        }
    }
}
