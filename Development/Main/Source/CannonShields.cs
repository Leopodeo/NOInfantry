using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        // Polygonal sheet with a folded edge, not a chamfered cuboid. All
        // four sides are present when viewed from the muzzle or the seats.
        static void Plate(MeshBuild b,Vector3[] rim,Vector3 normal,float depth,int paint,int cut)
        {
            var c=Vector3.zero;
            foreach(var p in rim)c+=p;
            c/=rim.Length;
            var back=normal*depth;
            for(int i=0;i<rim.Length;i++)
            {
                var a=rim[i];var d=rim[(i+1)%rim.Length];
                if(Vector3.Dot(Vector3.Cross(a-c,d-c),normal)<0){var swap=a;a=d;d=swap;}
                b.Tri(c,a,d,paint);b.Tri(c-back,d-back,a-back,paint);
                b.Quad(a,a-back,d-back,d,cut);
            }
        }
        // Closed tubular grab irons with welded elbows.
        static void Rail(MeshBuild b,float r,int colour,params Vector3[] path)
        {
            for(int i=1;i<path.Length;i++)
            {
                b.Cylinder(path[i-1],path[i],r,colour,12);
                if(i<path.Length-1)b.Ellipsoid(path[i],Vector3.one*(1.025f*r),colour,12,6);
            }
        }

        static void Shields(MeshBuild b)
        {
            for(int s=-1;s<=1;s+=2)
            {
                // A lower sight cut for the left wheel. Upper return plates
                // have a second angle and a seam above the reinforced lip.
                float roof=s<0?1.102f:1.291f;
                Vector3 A(float x,float y,float inset=0)=>
                    P(s*x,y,.317f+.124f*(x-.315f)+.067f*(y-.946f)-inset);
                var n=P(.124f*s,.067f,-1).normalized;
                var panel=new[]{
                    A(.189f,.744f),A(.259f,.631f),A(.507f,.631f),A(.581f,.739f),
                    A(.609f,.968f),A(.571f,roof-.047f),A(.512f,roof),
                    A(.233f,roof),A(.185f,roof-.067f)};
                Plate(b,panel,n,.012f,Paint,Iron);
                for(int j=0;j<panel.Length;j++)
                {
                    var p=panel[j];var q=panel[(j+1)%panel.Length];
                    b.Beam(p+.0025f*n,q+.0025f*n,.0092f,Olive);
                    // Short scuffed edge segments, never a white outline.
                    if(j==3||j==6||j==1)
                        b.Beam(Vector3.Lerp(p,q,.29f)+n*.007f,Vector3.Lerp(p,q,.42f)+n*.007f,.0019f,Iron);
                }
                // Outside return wraps the tyre, with space for suspension.
                var fold=P(.155f*s,-.013f,-.062f);
                var outer=A(.602f,.935f);var lower=A(.589f,.773f);
                Plate(b,new[]{lower,outer,outer+fold+Y*.018f,lower+fold+Y*.048f},P(-.37f*s,0,-.93f),.012f,Olive,Iron);
                Rail(b,.007f,Paint,outer,outer+fold+Y*.018f,lower+fold+Y*.048f,lower);
                for(int k=0;k<2;k++)
                {
                    float x=k==0?.228f:.51f;
                    var a=A(x,.717f,.012f);var end=A(x,roof-.035f,.012f);
                    b.Beam(a,end,.021f,Olive);
                    b.Beam(a+X*.014f*s,end+X*.014f*s,.006f,Paint);
                    for(int j=0;j<3;j++)
                    {
                        var at=Vector3.Lerp(a,end,.05f+j*.45f);
                        Bolt(b,at+n*.009f,n,.0082f,Iron);
                        Bolt(b,at-n*.038f,-n,.008f,Paint);
                    }
                }
                var cross=A(.292f,.823f,.015f);
                b.Beam(cross,A(.514f,.823f,.015f),.024f,Olive);
                // Raised, asymmetric gussets where the shield stays meet.
                foreach(var q in new[]{P(.448f*s,.834f,.297f),P(.297f*s,1.123f,.319f)})
                {
                    var face=A(Mathf.Abs(q.x),Mathf.Min(q.y,roof-.028f),.008f);
                    var lug=face+P(0,-.004f,-.044f);
                    b.BevelBox(face,P(.066f,.07f,.012f),Olive,.003f);
                    b.Beam(lug,q,.026f,Paint);
                    b.Beam(lug,face,.026f,Paint);
                    b.Cylinder(lug-X*.024f,lug+X*.024f,.013f,Iron,12);
                    Bolt(b,lug-s*X*.024f,-s*X,.008f);
                    Bolt(b,face+P(-.021f,.021f,-.007f),-Z,.0055f);
                    Bolt(b,face+P(.021f,-.021f,-.007f),-Z,.0055f);
                }
                // Hinged top plate. The sight window is a true cutout, so a
                // player looking down the sight sees terrain, never paint.
                if(s>0)
                {
                    var top=A(.244f,roof);
                    var edge=A(.511f,roof);
                    var lean=P(0,.098f,.034f);
                    Plate(b,new[]{top,edge,edge+lean-X*.027f,top+lean+X*.014f},
                        P(0,.326f,-.945f),.012f,Olive,Iron);
                    b.Beam(top+lean+X*.014f,edge+lean-X*.027f,.009f,Paint);
                    for(int i=0;i<2;i++)
                    {
                        var p=Vector3.Lerp(top,edge,.19f+i*.62f)-Z*.009f;
                        b.Cylinder(p-X*.033f,p+X*.033f,.0098f,Iron,14);
                        b.Cylinder(p-X*.014f,p+X*.014f,.0112f,Paint,14);
                        b.BevelBox(p-Y*.024f,P(.035f,.039f,.009f),Olive,.003f);
                        Bolt(b,p-Y*.029f-Z*.006f,-Z,.0058f);
                    }
                    // Small field inspection plate riveted to the inside.
                    var id=P(.385f,1.046f,.307f);
                    var r=Quaternion.LookRotation(-n);
                    b.Box(id,P(.135f,.073f,.006f),Dark,r);
                    b.Box(id+n*.0034f,P(.119f,.058f,.0016f),Iron,r);
                    b.Box(id+n*.0045f,P(.113f,.052f,.0016f),Dark,r);
                    for(int j=0;j<5;j++)
                    {
                        var p=id+r*P(-.026f,.018f-.0093f*j,-.0056f);
                        b.Box(p,P(.041f-.003f*(j%3),.0025f,.0009f),j==0?Buff:Iron,r);
                        b.Box(p+r*P(.052f,0,0),P(.025f+.004f*(j%4),.0025f,.0009f),Iron,r);
                    }
                    for(int j=-1;j<=1;j+=2)Bolt(b,id+r*P(.061f*j,0,-.004f),n,.0038f);
                    var u=A(.25f,1.219f,.005f);
                    Rail(b,.008f,Iron,u,u-.031f*Z,u+X*.138f-.031f*Z,u+X*.138f);
                }
                else
                {
                    // Raked brow beyond the optic's actual ray.
                    var a=A(.498f,1.038f,.008f);
                    var d=A(.598f,.984f,.008f);
                    var edge=A(.608f,1.204f,.008f);
                    Plate(b,new[]{a,d,edge,A(.567f,1.252f,.008f),A(.498f,1.223f,.008f)},n,.013f,Paint,Iron);
                    b.Beam(a,A(.498f,1.223f,.008f),.013f,Olive);
                    var center=P(-.658f,.94f,-.265f);
                    Rail(b,.016f,Olive,P(-.56f,.835f,.317f),center-Y*.098f,center+Y*.098f,P(-.559f,1.038f,.32f));
                    b.Beam(P(-.348f,.787f,-.026f),center-Y*.098f,.027f,Paint);
                    b.Cylinder(center-Y*.083f,center+Y*.083f,.0183f,Dark,16);
                    foreach(float y in new[]{-.086f,.086f})b.Cylinder(center+Y*(y-.005f),center+Y*(y+.005f),.022f,Iron,16);
                }
            }
        }
    }
}
