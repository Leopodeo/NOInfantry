using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        static void WheelSet(MeshBuild b)
        {
            // Profiled pneumatic casing, recessed pressed rim and a separate
            // hub. The tread is staggered, with shoulders wrapping the tyre.
            void Band(Vector3 c,int side,float a,float r1,float d,float r2,int material)
            {
                const int N=44;
                var prev=Y;
                for(int j=1;j<=N;j++)
                {
                    var q=Quaternion.AngleAxis(j*360f/N,X*side)*Y;
                    b.Quad(c+X*(side*a)+prev*r1,c+X*(side*a)+q*r1,
                        c+X*(side*d)+q*r2,c+X*(side*d)+prev*r2,material);
                    prev=q;
                }
            }
            for(int s=-1;s<=1;s+=2)
            {
                var ax=X*s;
                var c=P(s*.721f,.405f,.01f);
                var basePoint=c-ax*.07f;
                b.Cylinder(basePoint,c+ax*.071f,.219f,Paint,32);
                Band(c,s,-.072f,.376f,.072f,.376f,Dark);
                for(int k=-1;k<=1;k+=2)
                {
                    int h=k*s;var n=X*h;
                    Band(c,h,.072f,.376f,.096f,.356f,Dark);
                    Band(c,h,.096f,.356f,.104f,.319f,Dark);
                    Band(c,h,.104f,.319f,.101f,.274f,Dark);
                    Band(c,h,.101f,.274f,.087f,.213f,Dark);
                    Band(c,h,.087f,.213f,.074f,.2f,Black);
                    Band(c,h,.074f,.2f,.073f,.155f,Paint);
                    Band(c,h,.073f,.155f,.081f,.136f,Olive);
                    Band(c,h,.081f,.136f,.09f,.074f,Paint);
                    foreach(float radius in new[]{.245f,.312f,.33f})
                    {
                        float at=radius<.26f?.096f:.104f;
                        Band(c,h,at,radius,at+.003f,radius-.003f,Dark);
                        Band(c,h,at+.003f,radius-.003f,at,radius-.006f,Black);
                    }
                    Rim(b,c+n*.063f,c+n*.096f,.224f,.205f,Olive,Dark,36);
                    Rim(b,c+n*.093f,c+n*.097f,.216f,.212f,Iron,Paint,36);
                    b.Cylinder(c+n*.075f,c+n*.107f,.089f,Olive,24);
                    b.Frustum(c+n*.106f,c+n*.145f,.071f,.052f,Paint,16);
                    b.Cylinder(c+n*.144f,c+n*.151f,.049f,Iron,12);
                    b.Cylinder(c+n*.151f,c+n*.159f,.036f,Paint,12);
                    for(int i=0;i<8;i++)
                    {
                        var v=Quaternion.AngleAxis(i*45f,ax)*Y;
                        Bolt(b,c+n*.091f+v*.108f,n,.0105f,Iron);
                        var vent=c+n*.074f+v*.172f;
                        b.Cylinder(vent,vent+n*.002f,.022f,Iron,14);
                        b.Cylinder(vent+n*.002f,vent+n*.003f,.019f,Dark,14);
                    }
                    // Raised lugs with the same radius around every wheel.
                    for(int i=0;i<31;i++)
                    {
                        var rot=Quaternion.AngleAxis(360f*(i+(k>0?.47f:0))/31,ax);
                        var pad=c+n*.045f+rot*Y*.386f;
                        b.Box(pad,P(.093f,.028f,.044f),Dark,rot*Quaternion.Euler(0,21*k,0));
                        b.Box(c+n*.09f+rot*Y*.367f,P(.031f,.033f,.042f),Dark,
                            rot*Quaternion.Euler(0,10*k,-37*h));
                    }
                }
            }
        }

        static void Carriage(MeshBuild b)
        {
            // Cast frame with a circular traverse bed and split trails.
            b.Cylinder(P(-.727f,.405f,.01f),P(.727f,.405f,.01f),.083f,Iron,24);
            b.BevelBox(P(0,.468f,.01f),P(.716f,.146f,.362f),Paint,.034f);
            b.Cylinder(Y*.505f,Y*.562f,.345f,Olive,36);
            Rim(b,Y*.558f,Y*.579f,.349f,.302f,Iron,Dark,40);
            b.Frustum(Y*.567f,Y*.644f,.337f,.268f,Paint,36);
            b.Cylinder(Y*.643f,Y*.665f,.28f,Olive,36);
            for(int k=0;k<16;k++)
            {
                var r=Quaternion.AngleAxis(k*22.5f,Y)*Z;
                Bolt(b,r*.308f+Y*.598f,Y,.011f,Iron);
            }
            for(int side=-1;side<=1;side+=2)
            {
                var n=X*side;
                var pivot=P(.131f*side,.361f,-.175f);
                var foot=P(.456f*side,.111f,-1.582f);
                var axis=foot-pivot;
                var q=Quaternion.LookRotation(axis,Y);
                var up=q*Y;
                var outboard=q*X*(-side);
                var fore=axis.normalized;
                Vector3 At(float t,float across=0,float height=0)=>pivot+t*axis+outboard*across+up*height;
                void Channel(float t,float d,float wide,float high,int coat)
                    =>b.Box(At(t),P(wide,high,d),coat,q);
                b.BevelBox(P(.404f*side,.427f,.01f),P(.248f,.151f,.236f),Paint,.025f);
                b.Cylinder(P(.433f*side,.405f,.01f),P(.568f*side,.405f,.01f),.117f,Olive,24);
                b.Cylinder(P(.563f*side,.405f,.01f),P(.619f*side,.405f,.01f),.14f,Iron,24);
                for(int j=-1;j<=1;j+=2)
                    b.Beam(P(.221f*side,.581f,j*.175f),P(.477f*side,.467f,j*.062f),.063f,Olive);
                // Brake line with screw fittings behind the wheel.
                Hose(b,P(.476f*side,.455f,-.094f),P(.386f*side,.36f,-.247f),P(.263f*side,.414f,-.126f),.011f);
                b.BevelBox(pivot,P(.174f,.22f,.196f),Olive,.024f);
                b.Cylinder(pivot-Y*.126f,pivot+Y*.122f,.074f,Paint,20);
                Bolt(b,pivot+Y*.12f,Y,.044f,Iron);
                Channel(.496f,axis.magnitude,.092f,.12f,Paint);
                for(int f=-1;f<=1;f+=2)
                    b.Box(At(.502f,0,f*.061f),P(.111f,.012f,axis.magnitude*.977f),Olive,q);
                for(int j=0;j<4;j++)
                {
                    float t=.096f+j*.269f;
                    Channel(t,.062f,.113f,.146f,Paint);
                    Bolt(b,At(t,0,.074f),up,.0095f,Iron);
                    Bolt(b,At(t,.058f,0),outboard,.01f,Iron);
                }
                Rail(b,.012f,Paint,At(.762f,0,.062f),At(.762f,0,.128f),
                    At(.873f,0,.128f),At(.873f,0,.062f));
                var p=At(1,0,-.013f);
                b.Box(p,P(.26f,.063f,.229f),Paint,q);
                b.Box(p+fore*.107f,P(.29f,.22f,.027f),Iron,q);
                b.Box(p+fore*.128f-up*.079f,P(.305f,.053f,.023f),Dark,q);
                for(int j=-1;j<=1;j+=2)
                {
                    b.Beam(At(.865f,0,.032f),At(.994f,j*.103f,.032f),.043f,Olive);
                    Bolt(b,At(.996f,j*.097f,.029f),up,.012f);
                }
            }
        }
    }
}
