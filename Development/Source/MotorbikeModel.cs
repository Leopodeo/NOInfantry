using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class MotorbikeModel
    {
        private const int Green=0,Olive=1,Dark=2,Metal=6,Glass=7,Marker=8,Gray=10,Red=11,White=14;

        internal static void Build(MeshBuild mesh)
        {
            var rear=new Vector3(0,.34f,-.70f);
            var front=new Vector3(0,.34f,.70f);
            // The tyres turn on separate pivots. The rest of the bike is still one mesh.
            RunningGear(mesh);
            Mudguard(mesh,front,.368f,.111f,-67f,56f);
            Mudguard(mesh,rear,.365f,.141f,-82f,40f);

            mesh.Ellipsoid(new Vector3(0,.744f,-.21f),new Vector3(.151f,.057f,.322f),Dark,18,6);
            mesh.Ellipsoid(new Vector3(0,.683f,.20f),new Vector3(.164f,.13f,.319f),Green,20,9);
            mesh.Cylinder(new Vector3(0,.802f,.26f),new Vector3(0,.821f,.26f),.045f,Dark,14);
            mesh.Box(new Vector3(0,.461f,.025f),new Vector3(.278f,.255f,.383f),Gray,Quaternion.Euler(-8f,0,0));
            mesh.Box(new Vector3(0,.332f,.047f),new Vector3(.268f,.046f,.36f),Olive,Quaternion.Euler(-6f,0,0));
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*.118f;
                mesh.Beam(new Vector3(x,.34f,-.70f),new Vector3(x,.525f,-.11f),.044f,Metal);
                mesh.Beam(new Vector3(x,.526f,-.11f),new Vector3(x,.725f,.46f),.044f,Dark);
                mesh.Beam(new Vector3(x,.57f,-.60f),new Vector3(x,.707f,.02f),.042f,Olive);
                mesh.Beam(new Vector3(x,.383f,.03f),new Vector3(x,.653f,-.44f),.045f,Dark);
                var rail=new Vector3(side*.139f,.34f,.70f);
                mesh.Cylinder(rail,rail+new Vector3(0,.32f,-.10f),.029f,Dark,12);
                mesh.Cylinder(rail+new Vector3(0,.28f,-.084f),rail+new Vector3(0,.602f,-.19f),.020f,Metal,12);
                var cover=new Vector3(side*.157f,.536f,-.223f);
                var rotate=Quaternion.Euler(-8f,side*-12f,0);
                mesh.Box(cover,new Vector3(.030f,.166f,.34f),Olive,rotate);
                mesh.Box(cover+Vector3.right*side*.018f,new Vector3(.010f,.046f,.14f),Marker,rotate);
                mesh.Cylinder(new Vector3(side*.135f,.449f,-.028f),new Vector3(side*.167f,.449f,-.028f),.096f,Dark,16);
                EquipmentGeometry.Fasteners(mesh,new Vector3(side*.169f,.449f,-.028f),Vector3.right*side,.069f,.013f,5,Metal);
                mesh.Beam(new Vector3(side*.09f,.735f,-.46f),new Vector3(side*.12f,.716f,-.73f),.027f,Metal);
                mesh.Beam(new Vector3(side*.12f,.96f,.493f),new Vector3(side*.333f,1.073f,.49f),.028f,Metal);
                mesh.Cylinder(new Vector3(side*.274f,1.062f,.494f),new Vector3(side*.385f,1.067f,.487f),.028f,Dark,14);
                mesh.Box(new Vector3(side*.343f,1.061f,.533f),new Vector3(.113f,.043f,.064f),Olive);
            }
            for(int i=0;i<3;i++)
                mesh.Beam(new Vector3(-.12f,.724f,-.52f-i*.092f),new Vector3(.12f,.724f,-.52f-i*.092f),.023f,Dark);
            mesh.Beam(new Vector3(-.281f,.337f,-.115f),new Vector3(.281f,.337f,-.115f),.033f,Metal);
            mesh.Beam(new Vector3(-.12f,.942f,.504f),new Vector3(.12f,.942f,.504f),.036f,Dark);
            mesh.Box(new Vector3(0,.956f,.532f),new Vector3(.181f,.082f,.103f),Dark,Quaternion.Euler(17f,0,0));
            mesh.Box(new Vector3(0,1.002f,.53f),new Vector3(.11f,.013f,.065f),Glass,Quaternion.Euler(17f,0,0));
            mesh.Box(new Vector3(0,.855f,.597f),new Vector3(.193f,.133f,.128f),Olive,Quaternion.Euler(9f,0,0));
            mesh.Box(new Vector3(0,.844f,.665f),new Vector3(.149f,.058f,.013f),White,Quaternion.Euler(9f,0,0));
            mesh.Box(new Vector3(0,.665f,-.826f),new Vector3(.138f,.047f,.05f),Red);
            mesh.Cylinder(new Vector3(.19f,.49f,-.26f),new Vector3(.19f,.531f,-.714f),.052f,Dark,18);
            EquipmentGeometry.Ring(mesh,new Vector3(.19f,.528f,-.697f),new Vector3(.19f,.536f,-.749f),.054f,.032f,Gray,Dark,16);
        }

        internal static Transform Wheel(Transform parent,bool front)
        {
            float half=front?.062f:.077f;
            return ModelAssets.MeshObject(front?"Front spokes":"Rear spokes",parent,new Vector3(0,.34f,front?.70f:-.70f),
                ModelAssets.Get(front?"Scout front wheel":"Scout rear wheel",b=>
                {
                    EquipmentGeometry.Wheel(b,Vector3.zero,.32f,half,true);
                    EquipmentGeometry.Ring(b,Vector3.right*(half+.014f),Vector3.right*(half+.023f),.134f,.090f,Gray,Dark);
                    EquipmentGeometry.Fasteners(b,Vector3.right*(half+.023f),Vector3.right,.108f,.008f,8,Dark);
                    b.Box(new Vector3(0,.284f,.018f),new Vector3(half*2.03f,.02f,.017f),Gray);
                })).transform;
        }

        private static void RunningGear(MeshBuild b)
        {
            // Fork boots, cooling fins, a drilled drive case, spring and tool roll.
            for(int s=-1;s<2;s+=2)
            {
                float side=s*.139f;
                var bottom=new Vector3(side,.64f,.604f);
                var axis=new Vector3(0,.024f,-.008f);
                for(int j=0;j<6;j++)
                    b.Cylinder(bottom+j*axis,bottom+(j+.53f)*axis,.032f,Dark,12);
                for(int j=0;j<6;j++)
                    b.Box(new Vector3(s*.138f,.405f+j*.030f,.116f),new Vector3(.033f,.009f,.133f),Dark);
                EquipmentGeometry.Fasteners(b,new Vector3(s*.167f,.449f,-.028f),Vector3.right*s,.076f,.007f,7,Gray);
                b.Box(new Vector3(s*.211f,.337f,-.115f),new Vector3(.10f,.034f,.062f),Dark);
                b.Cylinder(new Vector3(.155f*s,.413f,-.461f),new Vector3(.155f*s,.659f,-.36f),.022f,Metal,8);
                for(int j=0;j<7;j++)
                {
                    var p=new Vector3(s*.155f,.45f+.025f*j,-.446f+.0103f*j);
                    b.Cylinder(p,p+new Vector3(0,.014f,.0057f),.035f,Olive,10);
                }
                b.Beam(new Vector3(s*.286f,1.066f,.549f),new Vector3(s*.39f,1.074f,.525f),.016f,Metal);
            }
            b.Cylinder(new Vector3(-.202f,.816f,-.644f),new Vector3(.202f,.816f,-.644f),.095f,Green,13);
            foreach(float x in new[]{-.136f,.136f})
            {
                b.Cylinder(new Vector3(x-.016f,.816f,-.644f),new Vector3(x+.016f,.816f,-.644f),.099f,Olive,13);
                b.Box(new Vector3(x,.916f,-.644f),new Vector3(.043f,.017f,.062f),Dark);
                b.Box(new Vector3(x,.925f,-.644f),new Vector3(.021f,.005f,.036f),Gray);
            }
        }

        private static void Mudguard(MeshBuild mesh,Vector3 wheel,float radius,float halfWidth,float from,float to)
        {
            const int pieces=10;
            for(int i=0;i<pieces;i++)
            {
                var a=Arc(wheel,radius,Mathf.Lerp(from,to,i/(float)pieces));
                var b=Arc(wheel,radius,Mathf.Lerp(from,to,(i+1)/(float)pieces));
                var left=Vector3.left*halfWidth;
                var right=-left;
                mesh.Quad(a+left,b+left,b+right,a+right,Green);
                var lip=Vector3.down*.026f;
                mesh.Quad(a+left+lip,b+left+lip,b+left,a+left,Olive);
                mesh.Quad(a+right,b+right,b+right+lip,a+right+lip,Olive);
                mesh.Quad(a+right+lip,b+right+lip,b+left+lip,a+left+lip,Dark);
            }
        }

        private static Vector3 Arc(Vector3 center,float radius,float degrees)
        {
            float radians=degrees*Mathf.Deg2Rad;
            return center+new Vector3(0,Mathf.Cos(radians),Mathf.Sin(radians))*radius;
        }
    }
}
