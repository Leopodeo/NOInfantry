using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class VcsTailor
    {
        void Digit(int i)
        {
            Vector3[] curve;
            float radius=i==0?10.3f:i==1?10.6f:i==2?10.05f:9.25f;
            float end=i==0?3:i==1?0:i==2?6:15;
            float splay=i==0?1.8f:i==1?.3f:i==2?-1f:-2.2f;
            if(Right)
            {
                float y=-53-i*20.8f;
                float z=(y+81)*.215f;
                Vector3 A(float x,float at,float dy=0)=>M(x,y+dy,at+z);
                if(grip==Grip.Canister||grip==Grip.Release)
                {
                    bool letGo=grip==Grip.Release;
                    float h=31-i*20;
                    float size=1-.058f*Mathf.Abs(i-1);
                    Vector3 On(float x,float depth,float up=0)=>M(2+x*size,-78+h+up,190+depth*size);
                    curve=letGo?
                        new[]{On(49,-14),On(48,4),On(46,27),On(42,44),On(34,58),On(25,70-end*.32f),On(14,79-end*.67f),On(5,86-end,splay)}:
                        new[]{On(46,-15),On(47,4),On(44,23),On(34,36),On(19,46),
                            On(3+end*.15f,49),On(-8+end*.32f,48),On(-18+end*.46f,44,splay*.45f),On(-26+end*.61f,38+end*.28f,splay)};
                }
                else if(i==0)
                {
                    float press=grip==Grip.Press?6:0;
                    curve=new[]{M(35,-59,179),M(36,-55,196),M(34,-53,215),M(29,-52,227-press*.4f),
                        M(20,-53,234-press),M(10,-53.5f,234-press),M(1,-54,232-press),M(-5,-54,230-press)};
                }
                else
                {
                    curve=new[]{A(33,175),A(34,192),A(31,204),A(26,214),A(13,220),
                        A(0,221),A(-13,218),A(-23,211+end*.25f),A(-26,202+end*.63f,1)};
                }
            }
            else
            {
                float z=436-i*20.8f;
                Vector3 A(float x,float y,float dz=0)=>M(x,y,z+dz);
                if(Loading)
                {
                    float reach=94-end;
                    Vector3 At(float t)
                    {
                        // Open the distal joints as the projectile leaves the
                        // hand. Keep each finger's arc length constant.
                        float bend=(Round+radius)*(Unloading?2.45f:1);
                        float a=.31f+t*reach/bend;
                        float r=Round+radius-.65f+1.9f*Rise(t,.42f,.17f);
                        float shift=bend-(Round+radius);
                        return M(shift*Mathf.Cos(.31f)-(r+shift)*Mathf.Cos(a),
                            shift*Mathf.Sin(.31f)-(r+shift)*Mathf.Sin(a),z-405+t*splay);
                    }
                    curve=new[]{At(-.055f),At(.06f),At(.20f),At(.39f),At(.53f),At(.70f),At(.85f),At(1)};
                }
                else if(Feeding)
                {
                    float d=grip==Grip.Heavy?5.7f:0;
                    curve=new[]{A(-35-d,-45),A(-29-d,-58),A(-19-d,-65),A(-8,-69),A(5,-69),
                        A(14+d,-65),A(22.8f+d,-58),A(26.5f+d,-48-end*.23f),A(27+d,-34-end*.53f,splay*.7f),
                        A(26+d,-23-end,splay)};
                }
                else if(grip==Grip.Relax)
                {
                    curve=new[]{A(-46,-28),A(-38,-40),A(-27,-51),A(-12,-63,splay),
                        A(2,-70,splay*1.3f),A(18-end*.26f,-75,splay*1.6f),
                        A(32-end*.54f,-76,splay*2),A(46-end,-75+end*.33f,splay*2.7f)};
                }
                else if(grip==Grip.Box)
                {
                    curve=new[]{A(-46,-29),A(-39,-42),A(-34,-52),A(-25,-58),A(-13,-61),
                        A(6,-61),A(21-end*.25f,-59,splay*.22f),A(34-end*.59f,-57,splay*.61f),A(45-end,-54,splay)};
                }
                else
                {
                    // Index and middle fingers wrap furthest. The shorter
                    // ring and little fingers end progressively underneath.
                    float d=i==3?3.5f:0;
                    curve=new[]{A(-44,-27),A(-35,-34),A(-25,-40),A(-10,-42.7f),A(4,-42.4f),
                        A(17,-39.4f),A(27,-34.5f),A(34-d*.85f,-27-end*.1f,splay*.35f),
                        A(36-d,-16-end*.54f,splay*.74f),A(35-d,-3-end,splay)};
                }
            }
            FingerCover(curve,radius,false);
        }

        void Thumb()
        {
            Vector3[] curve;
            if(Loading)
            {
                float r=Round+11;
                float spread=Unloading?1:0;
                float high=r>56?1.18f:r<49?.91f:1;
                curve=new[]{M(-r-11,-29,-38),M(-r-4,-10,-33),M(-r-2*spread,8,-20),
                    M(-r*.931f-6*spread,23*high,-7),M(-r*.81f-10*spread,33*high,13),
                    M(-r*.69f-17*spread,41*high,28),M(-r*.589f-22*spread,47*high,36)};
            }
            else if(Right)
            {
                if(grip==Grip.Canister||grip==Grip.Release)
                {
                    float spread=grip==Grip.Release?19:0;
                    curve=new[]{M(44,-89,139),M(24,-73,142),M(4,-61,142),M(-17,-53,144-spread*.07f),
                        M(-34-spread*.36f,-47,156-spread*.135f),M(-42-spread*.7f,-42,175),M(-43-spread,-42,194)};
                }
                else curve=new[]{M(40,-89,131),M(29,-73,141),M(9,-64,149),M(-9,-59,151),
                    M(-23,-53,159),M(-28,-48,173),M(-29,-47,188),M(-28,-48,198)};
            }
            else if(Feeding)
            {
                float d=grip==Grip.Heavy?5:0;
                curve=new[]{M(-53,-38,359),M(-44,-25,371),M(-37-d,-8,380),M(-31-d,12,390),
                    M(-29-d,26,408),M(-24-d,37,421),M(-15-d,44,432),M(-4-d,45,437)};
            }
            else if(grip==Grip.Box)
                curve=new[]{M(-65,-42,357),M(-54,-26,366),M(-48,-14,382),M(-43,-3,395),
                    M(-41,9,410),M(-40,16,427),M(-39,21,441)};
            else if(grip==Grip.Relax)
                curve=new[]{M(-66,-41,362),M(-60,-23,372),M(-58,-8,384),M(-55,9,397),
                    M(-54,23,409),M(-55,34,425),M(-55,38,436)};
            else curve=new[]{M(-65,-42,357),M(-56,-22,366),M(-48,-8,376),M(-42,6,390),
                M(-39,14,407),M(-36,19,424),M(-34,22,436),M(-31.5f,23,445)};
            FingerCover(curve,12.7f,true);
        }

        // Parallel sections along curved proximal, middle and terminal
        // phalanges. A soft knuckle bulge is followed by a compression crease.
        // The pad and underside meet at a rolled seam around the fingertip.
        void FingerCover(Vector3[] curve,float radius,bool thumb)
        {
            int steps=thumb?38:29;
            float last=-1,side=0,crown=0;
            Vector3 axis=default,radial=default,across=default,center=default;
            var surface=Grid(thumb?24:18,steps,Leather,(u,t)=>{
                if(t!=last)
                {
                    last=t;
                    float s=t;
                    center=Curve(curve,s);
                    axis=(Curve(curve,s+.016f)-Curve(curve,s-.016f)).normalized;
                    if(thumb)
                    {
                        var outer=Right?M(-.32f,.92f,-.2f):M(-.77f,.61f,.07f);
                        radial=Vector3.ProjectOnPlane(outer,axis).normalized;
                    }
                    else radial=Vector3.Cross(axis,Right?Vector3.down:Vector3.forward).normalized;
                    across=Vector3.Cross(axis,radial).normalized;
                    float knuckle=thumb?.57f:.434f;
                    float swell=1+.088f*Rise(t,knuckle,.135f)+.05f*Rise(t,.745f,.092f)-
                        .034f*Rise(t,knuckle+.112f,.035f)-.025f*Rise(t,.827f,.035f);
                    if(thumb)swell+=.47f*(1-Ease(.13f,.46f,t));
                    float tip=Unit((t-.882f)/.119f);
                    float cap=Mathf.Sqrt(Mathf.Max(.0005f,1-tip*tip));
                    float r=radius*(1.053f-t*.17f)*cap*swell*(.49f+.51f*Ease(0,.1f,t));
                    side=r*(thumb?.96f:1.027f);
                    crown=r*(1.02f-.14f*Ease(.68f,.96f,t));
                }
                float a=(u-.5f)*Tau;
                float cu=Rounded(Mathf.Cos(a),.89f),su=Rounded(Mathf.Sin(a),.93f);
                return center+radial*(crown*cu*(cu<0?.846f:1))+across*(side*su);
            },true,.51f,.83f,true);
            var saddle=Panel(surface,Backing,.277f,.114f,.725f,.775f,1.03f,10,14,.002f,.22f);
            // The reinforced toe closes over the whole fingertip. A partial
            // panel left a light spot at the tip as the fingers curled.
            int cover=thumb?9:7;
            Grid(thumb?24:18,cover,11,(u,t)=>surface.Sample(u,1-(1-t)*cover/steps,
                .23f+.18f*Ease(0,.37f,t)),true,.53f,.202f,true);
            Welt(surface,2,.142f,.759f,.858f,.759f,.39f,18,.53f);
            // Suede along the bearing surface rolls up around the nerve side.
            Panel(surface,11,.044f,.26f,.228f,.722f,.56f,5,11,.003f,.18f);
            Panel(surface,11,.772f,.26f,.956f,.722f,.56f,5,11,-.003f,.18f);
            Welt(surface,2,.268f,.13f,.255f,.937f,.51f,18,.05f);
            Welt(surface,2,.733f,.13f,.745f,.937f,.51f,18,.05f);
            var shell=Panel(saddle,2,.166f,thumb?.28f:.19f,.835f,thumb?.85f:.724f,1.47f,9,9,0,.31f);
            for(int j=0;j<3;j++)
            {
                float t=.19f+.23f*j;
                Panel(shell,6,.16f,t,.84f,t+.117f,.71f,6,4,.023f);
            }
            if(thumb)
            {
                var gusset=Panel(surface,11,.20f,.102f,.823f,.313f,1.96f,17,9,.018f,.12f);
                for(int j=0;j<2;j++)
                {
                    float d=.29f+j*.269f;
                    Panel(gusset,6,.235f,d,.747f,d+.13f,.72f,10,4,0,.052f);
                }
                Stitches(surface,Thread,.305f,.174f,.302f,.751f,13,.258f,.76f);
                Stitches(surface,Thread,.695f,.174f,.698f,.751f,13,.258f,.76f);
                Welt(surface,11,.326f,.813f,.674f,.813f,.50f,10,.79f);
            }
        }
    }
}
