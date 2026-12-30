using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        static void VariableBody(MeshBuild b,bool heavy)
        {
            // Fixed dioptre and the journal beneath the independently rotating
            // power ring. Keep its rear scale visible at the actual eye relief.
            Turned(b,87,96,(24,100.80f,15),(24.36f,100.22f,2),
                (25.19f,100.22f,10),(25.48f,100.98f,2),(25.79f,102.7f,1),
                (26.32f,104.5f,2),(26.32f,105.5f,15),(26.06f,105.9f,2),
                (26.06f,107,1),(27.5f,108.7f,2),(27.5f,112,2),(24,112,15));
            Turned(b,87,48,(23.96f,111.94f,2),(27.64f,111.94f,2),
                (27.64f,132.7f,1),(28.52f,133.7f,2),(28.52f,137.9f,15),
                (27.66f,138.6f,2),(27.66f,140.8f,1),(26,142,2),(25.1f,187,1),
                (18.9f,206,2),(18.9f,309,1),(19.8f,311,2),(19.8f,316,2),
                (16.15f,316,15),(16.15f,202,15),(23.96f,138,15));
            var index=Quaternion.AngleAxis(47,Vector3.forward);
            var zero=MM(0,87,100.18f);
            b.Tri(zero+index*MM(-1.28f,24.38f,0),zero+index*MM(0,25.19f,0),
                zero+index*MM(1.28f,24.38f,0),9);
            for(int i=0;i<32;i++)
            {
                var q=Quaternion.AngleAxis(i*11.25f,Vector3.forward);
                b.Box(MM(0,87,135.84f)+q*MM(0,28.44f,0),MM(1.95f,1.24f,3.55f),2,q);
            }

            // Broad crown with actual transverse grip cuts. The low windage
            // dial and parallax cap remain distinct when seen from the hip.
            b.Cylinder(MM(0,107.8f,174),MM(0,119.7f,174),.0219f,2,36);
            b.Frustum(MM(0,119.6f,174),MM(0,123,174),.0219f,.0198f,1,36);
            b.Cylinder(MM(0,122.7f,174),MM(0,131.4f,174),.01975f,2,36);
            b.Cylinder(MM(0,126.4f,174),MM(0,127.6f,174),.0201f,10,36);
            b.Box(MM(0,128.12f,154.16f),MM(1.1f,4.4f,.55f),12);
            Drum(b,MM(0,131,174),Vector3.up,26.15f,27.65f,40,5,true);

            b.Cylinder(MM(21.3f,87,174),MM(32,87,174),.0188f,2,28);
            Drum(b,MM(31.5f,87,174),Vector3.right,17.92f,19.65f,26,3,true);
            b.Cylinder(MM(-21.3f,87,174),MM(-31,87,174),.0175f,2,28);
            Drum(b,MM(-30.8f,87,174),Vector3.left,16.9f,11.1f,24,2,false);
            var cap=MM(-42.25f,87,174);
            b.Box(cap,MM(.43f,1.57f,7.88f),15);
            for(int i=-3;i<=3;i++)
            {
                var q=Quaternion.AngleAxis(15*i,Vector3.left);
                b.Box(cap+q*MM(.2f,0,-13.21f),MM(.48f,i==0?1.16f:.77f,i%3==0?3.2f:1.75f),i==0?9:12,q);
            }

            // Two split mounting saddles on one rigid base with open space
            // between them and captive transverse fasteners.
            ScopeShoe(b,161,319,true);
            ScopeRing(b,225);
            ScopeRing(b,289);
            RangeModule(b,false);
            float front=heavy?465:421;
            float radius=heavy?37.5f:33.5f;
            float end=heavy?396:365;
            Turned(b,87,48,(16.1f,315.7f,2),(19.73f,315.7f,2),(19.73f,320,1),
                (21,322,2),(radius-.55f,end,1),(radius,end+3.1f,2),
                (radius,end+8,15),(radius-.8f,end+9,2),(radius-.8f,end+10.55f,1),
                (radius,end+11,2),(radius,front-14,15),(radius-.5f,front-13.25f,2),
                (radius-.5f,front-12,10),(radius+.45f,front-11.3f,2),(radius+.45f,front-1,1),
                (radius-.58f,front,2),(radius-4.1f,front,15),
                (radius-4.9f,front-.9f,15),(radius-4.9f,end+2,15),(16.1f,323,15));
            for(int i=0;i<28;i++)
            {
                var q=Quaternion.AngleAxis(i*(360f/28),Vector3.forward);
                b.Box(MM(0,87,front-6.21f)+q*MM(0,radius+.36f,0),MM(3.2f,1.07f,7.6f),2,q);
            }
        }

        static void ScopeRing(MeshBuild b,float z)
        {
            Milled(b,z-12.65f,z+12.65f,2,2,(13,53.42f),(13,56),(10,59),
                (-10,59),(-13,56),(-13,53.42f));
            Milled(b,z-12.65f,z+12.65f,2,2,(10,59),(15.5f,66),(-15.5f,66),(-10,59));
            b.BevelBox(MM(0,64.9f,z),MM(29.5f,5.6f,25.9f),1,.0011f);
            Turned(b,87,36,(18.74f,z-11.4f,2),(23.8f,z-11.4f,1),(24.95f,z-10.25f,2),
                (24.95f,z+10.25f,1),(23.8f,z+11.4f,2),(18.74f,z+11.4f,2));
            for(int sign=-1;sign<=1;sign+=2)
            {
                b.BevelBox(MM(sign*25,84.6f,z),MM(12.6f,10.2f,22.2f),2,.00115f);
                b.BevelBox(MM(sign*25,94.82f,z),MM(12.6f,9.3f,22.2f),2,.00122f);
                b.Box(MM(sign*25,89.94f,z),MM(11.9f,.79f,20.6f),15);
                for(int j=-1;j<=1;j+=2)
                {
                    var p=MM(sign*26.44f,99.36f,z+j*5.36f);
                    SocketCap(b,p,Vector3.up,.00364f);
                }
            }
        }
    }
}
