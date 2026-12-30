using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class VcsTailor
    {
        // Both bones end in overlapping rounded cloth, keeping the inside
        // crease closed throughout the full elbow sweep. Each pleat has an
        // asymmetric valley, an overhanging ridge and a fading end.
        static float Wrinkles(float a,float z,bool upper)
        {
            float sum=0;
            int n=upper?7:10;
            for(int j=0;j<n;j++)
            {
                float phase=2.39f*j+.68f;
                float place=upper?297-j*32:312-j*(19+j*1.35f);
                float bend=Mathf.Sin(a+phase)*17+5*Mathf.Sin(2*a+.41f*j);
                float across=z-(place+bend);
                if(across<-27||across>24)continue;
                float end=.61f+.39f*Mathf.Cos(a-phase*1.44f);
                float depth=(upper?4.7f:5.8f)*end;
                sum+=depth*(Rise(across,-5.7f,11.8f)-.86f*Rise(across,4.9f,8.6f));
            }
            return sum;
        }
        internal void Sleeve(bool upper)
        {
            float[] length=upper?new float[]{-51,-39,-18,0,45,91,129,160,197,237,267,287,308,321,344,363,374}:
                new float[]{-52,-44,-31,-10,11,45,86,127,162,200,234,258,278,297,314,328,337};
            float[] width=upper?new float[]{.73f,34,61,75,79,79,77,73,71,68,66,65,66,64,56,39,.73f}:
                new float[]{.73f,29,44,57,63,67,66,62,60,55,53,52,49,47,45,41,33};
            int cloth=tan?13:3;
            var textile=Grid(44,92,cloth,(u,t)=>{
                float a=(u-.5f)*Tau,ca=Mathf.Cos(a),sa=Mathf.Sin(a);
                float z=Curve(length,t),bulk=Curve(width,t);
                float folds=Ease(.14f,.25f,t)*(1-Ease(.865f,1,t));
                float wrinkle=Wrinkles(a,z,upper)*folds;
                float r=bulk*(1+.029f*Mathf.Cos(3*a+z*.017f)+.024f*Mathf.Sin(5*a+z*.028f)+
                    .014f*Mathf.Cos(7*a-z*.035f))+wrinkle;
                float bow=Mathf.Sin(t*Mathf.PI);
                float wrap=folds*(1.9f*Mathf.Cos(3*a+t*14f)+1.4f*Mathf.Sin(4*a-23*t));
                return M(-3.3f*bow+ca*r,(upper?1:4)*bow+sa*r*(upper?.946f:.918f),z+wrap);
            },true,.996f,.996f,true);
            // Reinforced outside elbow and a double seam along the underside.
            var shield=Panel(textile,tan?5:7,.075f,upper?.665f:.116f,.37f,upper?.89f:.457f,1.9f,18,18,.024f,.33f);
            Welt(shield,11,.185f,.13f,.106f,.795f,.96f,20);
            Stitches(shield,Thread,.228f,.136f,.15f,.795f,17,.32f,.22f);
            Welt(textile,11,.50f,.167f,.523f,.894f,.89f,32,.02f);
            Welt(textile,Backing,.511f,.167f,.534f,.896f,.76f,32);
            Stitches(textile,Thread,.519f,.18f,.542f,.875f,39,.32f,.19f);
            if(upper)return;
            Cuff();
        }
        void Cuff()
        {
            // Elastic wrist gaiter underneath a shaped hook-and-loop strap.
            float[] zs={302,308,315,323,330,344,355,362,369,375,381,391,396};
            float[] rs={37,46,47,46,45,43,42,41.5f,39,36.8f,34,29,19};
            var gaiter=Grid(52,37,11,(u,t)=>{
                float a=(u-.5f)*Tau;
                float z=Curve(zs,t);
                float r=Curve(rs,t)*(1+.018f*Mathf.Cos(3*a+.7f)+.009f*Mathf.Sin(9*a+z*.14f));
                if(t<.34f)r+=.42f*Mathf.Sin(42*a);
                return M(Mathf.Cos(a)*r,Mathf.Sin(a)*r*.88f,z+Mathf.Sin(a+.35f)*3.2f);
            },true,.93f,.73f,true);
            var keeper=Panel(gaiter,2,0,.26f,1,.627f,2.24f,48,14,0,.003f,.13f);
            var band=Panel(keeper,tan?8:1,.015f,.075f,.985f,.918f,.87f,46,12,0,.006f,.13f);
            for(int i=0;i<2;i++)
            {
                float y=i==0?.114f:.868f;
                Welt(band,11,.04f,y,.97f,y,.45f,64,.28f);
                Stitches(band,Thread,.043f,y,.964f,y,49,.31f,.65f);
            }
            var tab=Panel(band,2,.659f,.082f,.867f,.888f,2.38f,16,9,.004f,.21f);
            Panel(tab,11,.158f,.143f,.806f,.858f,.95f,10,7);
            for(int i=0;i<4;i++)
            {
                float x=.225f+i*.137f;
                Panel(tab,6,x,.27f,x+.065f,.737f,1.61f,4,5,.026f,.1f);
            }
            // Fine knitted gathering visible between leather and strap.
            for(int i=0;i<4;i++)
            {
                float y=.672f+i*.044f;
                Welt(gaiter,i%2==0?1:2,.02f,y,.98f,y,.52f,63,.24f);
            }
        }
    }
}
