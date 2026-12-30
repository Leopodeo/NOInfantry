using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsMotorcycle
    {
        // Built once in the cached binnacle mesh. All coordinates here are
        // in the native motorcycle's frame, including the two hand contacts.
        static class Handlebar
        {
            const int Olive=1,Graphite=2,Alloy=6,Amber=8,Steel=10,White=14,Rubber=15;
            internal static void Build(MeshBuild b,Vector3 panel,Quaternion tilt)
            {
                int start=b.VertexCount;
                // Keep the original frame, suspension, tank and luggage in the
                // rider's copy. Only the two upper outboard controls are replaced.
                // MeshBuild emits a consecutive vertex triplet for each triangle.
                MotorbikeModel.Build(b);
                int dst=start;
                for(int i=start;i<b.VertexCount;i+=3)
                {
                    var p=b.vertices[i];var q=b.vertices[i+1];var t=b.vertices[i+2];
                    if(p.y>.944f&&q.y>.944f&&t.y>.944f&&Mathf.Abs(p.x+q.x+t.x)>.30f)continue;
                    for(int j=0;j<3;j++,dst++)
                    {
                        b.vertices[dst]=b.vertices[i+j];
                        b.uvs[dst]=b.uvs[i+j];
                    }
                }
                int excess=b.VertexCount-dst;
                b.vertices.RemoveRange(dst,excess);b.uvs.RemoveRange(dst,excess);b.triangles.RemoveRange(dst,excess);
                Side(b,-1);Side(b,1);
                var cap=new Vector3(0,.821f,.260f);
                b.Frustum(cap,cap+Vector3.up*.005f,.043f,.038f,Steel,20);
                b.Cylinder(cap+Vector3.up*.005f,cap+Vector3.up*.008f,.032f,Graphite,18);
                b.BevelBox(cap+Vector3.up*.010f,new Vector3(.041f,.007f,.014f),Alloy,.002f);
                b.Box(cap+Vector3.up*.014f,new Vector3(.017f,.001f,.003f),Rubber);
                var turn=Quaternion.Inverse(tilt);
                for(int i=start;i<b.VertexCount;i++)b.vertices[i]=turn*(b.vertices[i]-panel);
            }

            // Continuous tapered tube. The section follows the curve without
            // cap seams, including along the tight bends in the hydraulic hoses.
            static void Bend(MeshBuild b,Vector3 a,Vector3 h,Vector3 k,Vector3 d,
                float r0,float r1,int paint,int sides=6,int steps=8)
            {
                var old=new Vector3[sides];
                var u=Vector3.up;
                for(int i=0;i<=steps;i++)
                {
                    float t=(float)i/steps,s=1-t;
                    var at=s*s*s*a+3*s*s*t*h+3*s*t*t*k+t*t*t*d;
                    var axis=(s*s*(h-a)+2*s*t*(k-h)+t*t*(d-k)).normalized;
                    u=Vector3.ProjectOnPlane(u,axis).normalized;
                    var v=Vector3.Cross(axis,u);
                    float radius=Mathf.Lerp(r0,r1,t);
                    var last=old[0];var first=last;
                    var point=at+u*radius;
                    for(int j=1;j<=sides;j++)
                    {
                        float angle=j*(2*Mathf.PI/sides);
                        var next=at+radius*(u*Mathf.Cos(angle)+v*Mathf.Sin(angle));
                        var prior=j==sides?first:old[j];
                        if(i>0)b.Quad(last,prior,next,point,paint);
                        old[j-1]=point;
                        last=prior;point=next;
                    }
                }
            }

            static void Side(MeshBuild b,int sign)
            {
                Vector3 P(float x,float y,float z)=>new Vector3(sign*x,y,z);
                Vector3 Bar(float x)=>P(x,1.065f,.491f);
                var top=Vector3.up;
                // Split fork clamps, pinch bolt and swept, tapered alloy riser.
                var baseAt=P(.113f,.960f,.496f);
                b.Cylinder(P(.088f,.960f,.496f),baseAt,.0165f,Steel,12);
                b.Cylinder(P(.098f,.960f,.496f),P(.123f,.960f,.496f),.022f,Graphite,12);
                b.BevelBox(baseAt+Vector3.back*.017f,new Vector3(.023f,.023f,.015f),Steel,.003f);
                b.Cylinder(baseAt+Vector3.back*.023f,baseAt+Vector3.back*.029f,.006f,Alloy,6);
                Bend(b,baseAt,P(.153f,.960f,.497f),P(.170f,1.065f,.494f),Bar(.233f),
                    .0165f,.0125f,Alloy,12,10);
                b.Cylinder(Bar(.228f),Bar(.281f),.0125f,Alloy,10);
                b.Cylinder(Bar(.221f),Bar(.232f),.020f,Graphite,10);
                b.Cylinder(Bar(.223f),Bar(.226f),.021f,Steel,10);

                // Rubber grip flares, knurled bands and a weighted bar end.
                b.Cylinder(Bar(.269f),Bar(.381f),.023f,Rubber,14);
                b.Frustum(Bar(.271f),Bar(.281f),.029f,.0235f,Graphite,14);
                for(int i=0;i<7;i++)
                {
                    float x=.285f+i*.0145f;
                    b.Cylinder(Bar(x),Bar(x+.0025f),.024f,Graphite,10);
                }
                b.Frustum(Bar(.378f),Bar(.385f),.0245f,.020f,Steel,12);
                b.Cylinder(Bar(.385f),Bar(.391f),.018f,Graphite,12);
                b.Cylinder(Bar(.391f),Bar(.395f),.007f,Alloy,6);

                // Thumb switch, stamped markings and cable exit. The throttle
                // side has a distinct amber rocker above the rider's thumb.
                b.BevelBox(Bar(.251f),new Vector3(.043f,.057f,.055f),Graphite,.009f);
                b.BevelBox(P(.251f,1.081f,.465f),new Vector3(.030f,.017f,.011f),Rubber,.003f);
                b.BevelBox(P(.251f,1.083f,.458f),new Vector3(.021f,.012f,.008f),sign>0?Amber:Steel,.002f);
                b.Box(P(.251f,1.083f,.4535f),new Vector3(.009f,.002f,.001f),sign>0?Graphite:White);
                b.Cylinder(P(.251f,1.060f,.466f),P(.251f,1.060f,.457f),.006f,sign>0?Steel:Amber,10);
                Bend(b,P(.239f,1.056f,.478f),P(.153f,1.042f,.412f),P(.171f,.907f,.432f),
                    P(.096f,.922f,.503f),.004f,.0035f,Rubber);
                Bend(b,sign>0?P(.223f,1.074f,.530f):P(.191f,1.076f,.564f),P(.133f,1.100f,.649f),P(.126f,.980f,.631f),
                    P(.091f,.926f,.532f),.0045f,.004f,Graphite);

                // Lever perch, pivot pin, ball-ended brake and clutch levers.
                b.Cylinder(P(.223f,1.065f,.494f),P(.227f,1.070f,.547f),.011f,Steel,10);
                var pin=P(.228f,1.072f,.541f);
                b.Cylinder(pin-top*.010f,pin+top*.010f,.013f,Graphite,10);
                b.Cylinder(pin+top*.010f,pin+top*.015f,.007f,Alloy,6);
                var end=P(.378f,1.078f,.570f);
                Bend(b,pin,P(.265f,1.067f,.608f),P(.299f,1.073f,.600f),end,.008f,.0045f,Alloy,8);
                b.Ellipsoid(end,Vector3.one*.008f,Alloy,8,4);
                if(sign>0)
                {
                    var cup=P(.199f,1.069f,.543f);
                    b.BevelBox(cup,new Vector3(.054f,.034f,.041f),Steel,.006f);
                    b.BevelBox(cup+top*.018f,new Vector3(.058f,.009f,.045f),Graphite,.003f);
                    for(int j=-1;j<=1;j+=2)
                    {
                        var screw=cup+Vector3.right*(.021f*j);
                        b.Cylinder(screw+top*.0225f,screw+top*.024f,.003f,Alloy,6);
                    }
                    b.Box(cup+Vector3.back*.021f,new Vector3(.027f,.008f,.002f),Graphite);
                    b.Box(cup+Vector3.back*.0225f,new Vector3(.017f,.003f,.001f),Amber);
                }
                else
                {
                    b.Cylinder(P(.221f,1.072f,.538f),P(.191f,1.076f,.564f),.008f,Steel,8);
                    b.Cylinder(P(.214f,1.073f,.545f),P(.205f,1.074f,.553f),.011f,Alloy,6);
                }

                // Wrap the small hand guard around the lever, leaving an air
                // gap between it and the hand instead of enclosing the grip.
                Bend(b,P(.392f,1.065f,.491f),P(.411f,1.059f,.616f),P(.336f,1.040f,.636f),
                    P(.228f,1.053f,.532f),.007f,.009f,Olive,8,10);
            }
        }
    }
}
