using UnityEngine;
using static NOInfantry.Squads.FieldSculpt;
namespace NOInfantry.Squads
{
    internal static partial class FieldUniform
    {
        // The tread stays on the original boot joint, so stride and ramp IK
        // read its real contact envelope from BootContactShape. Nothing is
        // attached to the camera or added as a separate rendered object.
        static void Boot(Layers layers,int foot,int shin,int side,Vector3 ankle)
        {
            var g=layers.shape;
            int firstVertex=g.Vertices.Count;
            g.Joint=Weight(foot);
            const int sole=19,rubber=15,hide=8,quarter=6,eyelet=18;
            // Each horizontal row gives height, heel, toe, width and roundness.
            // A narrower waist leads into the padded collar. The asymmetric last
            // puts the large toe on the instep and keeps the rear heel upright.
            (float y,float heel,float toe,float r,float p)[] rows={
                (.0025f,-.084f,.185f,.056f,.69f),
                (.012f,-.085f,.186f,.058f,.68f),
                (.018f,-.085f,.186f,.0585f,.69f),
                (.025f,-.084f,.185f,.057f,.71f),
                (.028f,-.083f,.183f,.056f,.71f),
                (.037f,-.081f,.181f,.0555f,.73f),
                (.052f,-.078f,.177f,.055f,.76f),
                (.068f,-.077f,.158f,.054f,.78f),
                (.078f,-.075f,.125f,.052f,.82f),
                (.097f,-.072f,.096f,.051f,.85f),
                (.119f,-.071f,.073f,.053f,.88f),
                (.143f,-.069f,.066f,.0555f,.92f),
                (.160f,-.071f,.066f,.058f,.89f),
                (.168f,-.073f,.070f,.062f,.91f),
                (.187f,-.071f,.069f,.062f,.90f),
                (.195f,-.067f,.065f,.059f,.94f),
                (.195f,-.046f,.043f,.043f,.95f)
            };
            Vector3 Ring(int k,float a,float lift=0)
            {
                var r=rows[k];
                float s=Mathf.Sin(a),c=Mathf.Cos(a);
                float z=Mathf.Lerp(r.heel,r.toe,.5f+Power(c,r.p)*.5f);
                float arch=Fold(z-.019f,.044f),heel=1-Ramp(-.07f,-.004f,z),toe=Ramp(.110f,.194f,z);
                float low=1-Ramp(.041f,.12f,r.y);
                float inside=Ramp(-.18f,.25f,-s*side);
                float width=r.r*(1-low*(.068f*heel+(.074f+.098f*inside)*arch));
                float x=Power(s,r.p)*width-side*.008f*toe*low;
                float y=r.y+low*(.016f*toe+.004f*heel*heel+.008f*arch*(1-Ramp(.011f,.027f,r.y)));
                return P(ankle.x+x+s*lift,y,z+c*lift);
            }
            Vector3 Surface(float row,float a,float lift=0)
            {
                int i=Mathf.Clamp((int)row,0,rows.Length-2);
                return Vector3.Lerp(Ring(i,a,lift),Ring(i+1,a,lift),row-i);
            }
            void Wrap(int first,int last,int tile)
                =>g.Grid(22,last-first,tile,(u,v)=>Ring(first+Mathf.RoundToInt((last-first)*v),Tau*u),true);
            Wrap(0,2,sole);Wrap(2,3,rubber);Wrap(3,4,quarter);Wrap(4,5,rubber);
            Wrap(5,9,hide);Wrap(9,12,quarter);Wrap(12,13,Strap);Wrap(13,15,hide);Wrap(15,16,Dark);
            // Close the sole with a shallow inset arch without touching the
            // trousers or creating a stack of coincident cap vertices.
            g.Grid(22,1,sole,(u,v)=>{
                var p=Ring(0,u*Tau);return Vector3.Lerp(p,P(ankle.x,.015f,.046f),v*.988f);
            },true,true);
            // Rubber toe and a higher reinforced heel counter.
            // Match the underlying radial spokes exactly. An offset on a
            // different tessellation cuts through the double-curved toe.
            g.Grid(8,5,Strap,(u,v)=>Surface(4.98f+v*(2.4f-.6f*Mathf.Abs(2*u-1)),(u-.5f)*8*Tau/22,.0031f)+P(0,.0013f*v,0));
            g.Grid(8,5,Strap,(u,v)=>Surface(4.75f+v*(4.1f-1.58f*Mathf.Abs(2*u-1)),Mathf.PI+(u-.5f)*8*Tau/22,.0024f));
            // Padded tongue, two curved facings and the lower instep lace.
            g.Grid(8,8,Pad,(u,v)=>Surface(7.6f+v*5.7f,(u-.5f)*.96f,.003f));
            for(int j=-1;j<=1;j+=2)
            {
                int e=j;
                g.Grid(4,8,hide,(u,v)=>Surface(7.31f+v*5.98f,e*(.31f+.41f*u+.04f*v),.004f),false,e<0);
                // A stitched, sloping saddle joins the eyestay and heel.
                g.Grid(4,8,Strap,(u,v)=>Surface(5.3f+v*5.7f,e*(1.71f+u*.40f-.88f*v),.0035f),false,e<0);
                g.Grid(3,8,quarter,(u,v)=>Surface(5.28f+v*5.68f,e*(1.77f+u*.27f-.88f*v),.0042f),false,e<0);
                g.Grid(4,6,quarter,(u,v)=>Surface(5.35f+v*4.8f,e*(1.24f+u*.24f-.50f*v),.003f),false,e<0);
            }
            // Small fittings and lugs are omitted on the intermediate skin.
            layers.Detail(()=>
            {
                var laceL=new Vector3[6];var laceR=new Vector3[6];
                for(int j=0;j<6;j++)
                {
                    float row=7.37f+j*.904f;
                    laceL[j]=Surface(row,-.408f,.006f);
                    laceR[j]=Surface(row,.408f,.006f);
                    for(int e=-1;e<=1;e+=2)
                    {
                        var pin=e<0?laceL[j]:laceR[j];
                        g.Stud(pin,P(e*.48f,.48f,1).normalized,.0042f,.002f,eyelet,6);
                    }
                    if(j==0)continue;
                    float a=row-.49f;
                    var crown=Surface(a,0,.008f)+P(0,.002f,0);
                    g.Cord(Cordura,.0021f,5,laceL[j-1],crown,laceR[j]);
                    g.Cord(Cordura,.0021f,5,laceR[j-1],crown+P(0,.002f,.002f),laceL[j]);
                }
                g.Cord(Cordura,.002f,5,laceL[5],Surface(11.98f,0,.009f),laceR[5]);
                // A webbing loop set into the counter, well clear of the sole.
                g.Grid(3,8,Cordura,(u,v)=>Surface(8.35f+v*5.95f,Mathf.PI+(u-.5f)*.28f,
                    -.0008f+.0028f*Mathf.Sin(v*Mathf.PI)));
                // Return the pull tab into the padded heel instead of leaving
                // the ends as a floating, paper-thin strip in side view.
                for(int e=-1;e<=1;e+=2)
                {
                    int sign=e;
                    g.Grid(1,8,Strap,(u,v)=>Surface(8.35f+v*5.95f,Mathf.PI+sign*.14f,
                        -.0008f+u*.0028f*Mathf.Sin(v*Mathf.PI)),false,e<0);
                }
                // Molded chevron blocks at the perimeter and underneath.
                for(int j=0;j<8;j++)
                {
                    float z=-.060f+.030f*j;
                    float arc=.009f*Fold(z-.019f,.044f)+.014f*Ramp(.11f,.195f,z);
                    for(int e=-1;e<=1;e+=2)
                    {
                        float spread=.029f-.004f*Fold(z-.019f,.039f)-.005f*Ramp(.135f,.16f,z);
                        var p=P(ankle.x+e*spread-side*.006f*Ramp(.107f,.176f,z),.0085f+arc,z);
                        g.Case(p,P(.038f,.012f,.020f),.0025f,sole,Quaternion.Euler(0,e*14,0));
                    }
                }
            });
            // The tread must be rigid. Blend only the ankle shaft towards
            // the shin so a bent knee cannot push the trousers out the front.
            for(int i=firstVertex;i<g.Vertices.Count;i++)
            {
                float y=g.Vertices[i].y;
                if(y>.105f)g.Skin[i]=Weight(foot,shin,.63f*Ramp(.105f,.201f,y));
            }
        }
    }
}
