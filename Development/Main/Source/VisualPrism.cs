using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        static void PrismBody(MeshBuild b)
        {
            // The dark, bevelled seat is just in front of the picture plane.
            // A narrow exposed chamfer catches daylight at the retaining lip.
            Turned(b,93,96,(17.2f,164.80f,15),(17.65f,164.29f,2),
                (18.35f,164.29f,10),(18.66f,164.04f,15),(18.98f,164.04f,2),
                (19.16f,164.31f,2),(21.64f,164.31f,1),(22.35f,165.09f,2),
                (22.35f,172.3f,15),(21.64f,173,2),(17.2f,173,15));
            Turned(b,93,48,(17.15f,172.95f,2),(21.44f,172.95f,2),(21.44f,174.8f,10),
                (22.5f,175.3f,2),(22.5f,180.8f,15),(21.75f,181.6f,2),
                (21.75f,182.95f,2),(24,185.2f,2),(24,220,1),(23,222,2),
                (22.2f,246,2),(20.5f,266,2),(18.65f,285,1),
                (18.65f,288,2),(15.2f,288,15),(15.2f,218,15),(17.15f,192,15));
            for(int i=0;i<32;i++)
            {
                var q=Quaternion.AngleAxis(i*11.25f,Vector3.forward);
                b.Box(MM(0,93,177.9f)+q*MM(0,22.58f,0),MM(1.64f,.82f,4.35f),2,q);
            }
            // Short, oblique objective hood with a recessed black light trap.
            // The underside is cut back while the crown shades the glass.
            PrismHood(b);
            ScopeShoe(b,174,296);
            Milled(b,179,273,2,2,(14,53.35f),(17,56),(17,66),(12,74),(-12,74),(-17,66),(-17,56),(-14,53.35f));
            Milled(b,178.5f,180,2,1,(12,55),(14,57),(14,63),(10,68),(-10,68),(-14,63),(-14,57),(-12,55));
            // Short recessed specification strip below the eyepiece.
            b.BevelBox(MM(0,61.35f,178.48f),MM(24.2f,7.37f,1.48f),15,.00048f);
            for(int j=-1;j<=1;j+=2)Stud(b,MM(j*10,61.35f,177.85f),.00104f);
            Specification(b,MM(0,61.35f,177.695f));
            // Forged gussets are tied into both the foot and the prism cell.
            for(int sign=-1;sign<=1;sign+=2)
            {
                var u=Vector3.right*sign;
                b.BevelBox(MM(sign*16.1f,64,222),MM(6.7f,25,84),2,.002f);
                b.BevelBox(MM(sign*19,67.1f,221),MM(3.2f,12,76),1,.001f);
                b.BevelBox(MM(sign*19.9f,66.8f,221),MM(1.86f,7.9f,48),2,.00052f);
                for(int j=0;j<2;j++)SocketCap(b,MM(sign*20.55f,66.5f,189+j*63),u,.003f);
                for(int j=0;j<2;j++)
                {
                    var q=Quaternion.AngleAxis(sign*(j==0?15:-16),Vector3.right);
                    b.Box(MM(17.2f*sign,72,198+j*48),MM(4.5f,19,7),2,q);
                }
                b.BevelBox(MM(sign*22.05f,92,211),MM(6.4f,23,42),2,.0021f);
                b.BevelBox(MM(sign*25,92,211),MM(1.2f,15.2f,35),1,.00038f);
                for(int i=-1;i<=1;i+=2)
                    SocketCap(b,MM(sign*25.55f,92,211+12.6f*i),u,.002f);
            }
            // Sealed elevation and windage caps with a common stepped seat.
            // Both clear the upper window, even at the bottom of its travel.
            b.Cylinder(MM(0,111,250),MM(0,117.7f,250),.0118f,2,24);
            Drum(b,MM(0,117.6f,250),Vector3.up,10.8f,9.25f,20,2,false);
            b.Cylinder(MM(18.5f,93,250),MM(24.4f,93,250),.0123f,2,24);
            Drum(b,MM(24.25f,93,250),Vector3.right,11.1f,10.8f,20,2,false);
            // Protected light pipe along the flaring front of the casting.
            var last=MM(0,113.1f,266);
            for(int i=1;i<=7;i++)
            {
                float t=i/7f;
                var point=MM(0,113.1f-3.1f*t+9.75f*t*t,266+54*t);
                b.Beam(last-MM(0,1.52f,0),point-MM(0,1.52f,0),.0053f,2);
                b.Cylinder(last,point,.00156f,9,10);
                last=point;
            }
            for(int s=-1;s<=1;s+=2)
            {
                float z=s==1?317.5f:268.5f;
                b.BevelBox(MM(0,s==1?118.4f:112.95f,z),MM(7,5.6f,5.8f),2,.00115f);
            }
            UpperReflex(b);
            RangeModule(b,true);
        }

        // A small engraved 4–8× on the retaining plate, with conventional
        // condensed type. This stays part of the receiver's material atlas.
        static void Specification(MeshBuild b,Vector3 centre)
        {
            void Stroke(float x,params (float u,float v)[] path)
            {
                Vector3 At(int n)=>centre+MM(path[n].u+x,path[n].v,0);
                for(int i=1;i<path.Length;i++)
                {
                    var p=At(i-1);var q=At(i);var axis=(q-p).normalized;
                    Etch(b,(p+q)*.5f,q-p+axis*.000135f,
                        Vector3.Cross(Vector3.forward,axis)*.00039f,12);
                }
            }
            Stroke(-5.4f,(.66f,-1.69f),(.66f,1.67f),(.36f,1.67f),(-1.07f,-.41f),(-1.07f,-.64f),(1.2f,-.64f));
            Stroke(-1.81f,(-.95f,0),(.95f,0));
            Stroke(1.70f,(0,0),(-.98f,.54f),(-.98f,1.24f),(-.56f,1.68f),(.56f,1.68f),(.98f,1.24f),
                (.98f,.54f),(0,0),(-1.03f,-.5f),(-1.03f,-1.23f),(-.58f,-1.68f),(.58f,-1.68f),
                (1.03f,-1.23f),(1.03f,-.5f),(0,0));
            Stroke(5.18f,(-.84f,.84f),(.84f,-.84f));
            Stroke(5.18f,(-.84f,-.84f),(.84f,.84f));
        }

        static void PrismHood(MeshBuild b)
        {
            // Widen toward the objective. Only the last few stations are
            // skewed so the whole hood and its recess share the same cut.
            var profile=new (float r,float z,int swatch)[]{
                (15.14f,287.6f,2),(18.52f,287.6f,1),(19.35f,289,2),(24.65f,308,2),
                (24.65f,313,15),(24.1f,313.55f,2),(24.1f,315.2f,1),(25.1f,315.93f,2),
                (25.1f,334,1),(24.3f,334.8f,2),(21.44f,334.8f,15),(21,334.21f,15),
                (21,314,15),(19,306.2f,15)};
            const int n=48;
            Vector3 At(int segment,int ring)
            {
                float theta=(segment%n)*2*Mathf.PI/n;
                var p=profile[ring];float y=p.r*Mathf.Sin(theta);
                return MM(p.r*Mathf.Cos(theta),93+y,p.z+(p.z>=334?.41f*y:0));
            }
            for(int j=0;j<profile.Length;j++)
            {
                int k=(j+1)%profile.Length;
                for(int i=0;i<n;i++)b.Quad(At(i,j),At(i+1,j),At(i+1,k),At(i,k),profile[j].swatch);
            }
        }

        static void UpperReflex(MeshBuild b)
        {
            // A raised, tapered bridge above the rear prism. The frame and
            // its window use the same superellipse as VcsOptic.Glass, so no
            // duplicate hood or daylight slit appears on changing sightline.
            Milled(b,192.5f,225.5f,2,2,(7,113),(14.6f,123),(14.6f,126),(-14.6f,126),(-14.6f,123),(-7,113));
            b.BevelBox(MM(0,124.4f,209),MM(33.8f,4.1f,35.6f),1,.0012f);
            b.BevelBox(MM(0,127.65f,208),MM(31.5f,6.42f,36.4f),2,.00117f);
            var profile=new (float expand,float z,int paint)[]{
                (0,-.12f,15),(0,-2.16f,15),(.47f,-2.95f,2),(.84f,-3.22f,2),(2.28f,-3.22f,1),
                (3.04f,-2.44f,2),(3.04f,5.19f,1),(2.43f,5.99f,2),(1.2f,5.99f,15),(.78f,5.45f,15)};
            const int count=48;
            var a=Vector3.right;
            for(int i=1;i<=count;i++)
            {
                float theta=i*2*Mathf.PI/count;
                var c=i==count?Vector3.right:P(Mathf.Cos(theta),Mathf.Sin(theta),0);
                c*=Mathf.Pow(Mathf.Pow(Mathf.Abs(c.x),7)+Mathf.Pow(Mathf.Abs(c.y),7),-1f/7f);
                Vector3 At(int station,Vector3 point)
                {
                    var p=profile[station];
                    float top=Mathf.Max(0,point.y)*p.expand*.16f;
                    return DotEye+MM(point.x*(12+p.expand),point.y*(9+p.expand)-top,p.z);
                }
                for(int n=0;n<profile.Length;n++)
                {
                    int m=(n+1)%profile.Length;
                    b.Quad(At(n,a),At(n,c),At(m,c),At(m,a),profile[n].paint);
                }
                a=c;
            }
            for(int sign=-1;sign<=1;sign+=2)
            {
                b.BevelBox(MM(sign*14.25f,131,210),MM(3.2f,9.3f,13.2f),2,.0008f);
                b.BevelBox(MM(sign*15.3f,130.3f,209),MM(2.4f,6.7f,8.5f),15,.00074f);
                b.Box(MM(sign*16.55f,130.35f,209),MM(.27f,.42f,3.38f),12);
                if(sign>0)b.Box(MM(sign*16.55f,130.35f,209),MM(.27f,3.38f,.42f),12);
                Stud(b,MM(sign*11.82f,128.25f,189.90f),.00158f);
                SocketCap(b,MM(sign*12.98f,130.73f,197.4f),Vector3.up,.00168f);
            }
            b.BevelBox(MM(0,130.94f,196.6f),MM(10.2f,3.95f,9.8f),15,.00065f);
            b.Box(MM(0,132.96f,197.25f),MM(4.4f,.22f,1.68f),4);
            var mark=MM(0,128.27f,189.71f);
            for(int j=-3;j<=3;j++)
                Etch(b,mark+MM(j*1.52f,0,0),MM(.34f,0,0),MM(0,j%3==0?1.87f:.96f,0),j==0?9:12);
        }
    }
}
