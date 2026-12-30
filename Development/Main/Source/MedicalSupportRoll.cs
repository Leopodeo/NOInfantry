using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using static NOInfantry.Squads.FieldSculpt;

namespace NOInfantry.Squads
{
    // One instance of the original clothing atlas and one shared mesh in
    // the soldier's close LOD. The distant gait keeps its own silhouette.
    [HarmonyPatch]
    internal static class VcsSupportRoll
    {
        // FieldUniform's 4 x 6 atlas. These cells pick up the same weave,
        // fabric normals and faction colouring as the existing chest rig.
        const int Cloth=0,Pad=13,Cordura=16,Strap=17,Hardware=18;
        static Mesh mesh;
        sealed class Binding
        {
            internal MeshRenderer Kit,Load;
        }
        static readonly ConditionalWeakTable<GameObject,Binding> loads=new();

        internal static Transform Fit(GameObject visual,MeshRenderer kit,string name)
        {
            if(!mesh)mesh=Build();
            var load=ModelAssets.MeshObject(name,visual.transform,Vector3.zero,mesh);
            load.gameObject.layer=kit.gameObject.layer;
            load.sharedMaterial=kit.sharedMaterial;
            loads.Remove(visual);
            loads.Add(visual,new Binding{Kit=kit,Load=load});
            return load.transform;
        }

        // The first uniform pass can precede SquadVisual returning. Mirror
        // later uniform changes, including clients learning the faction late.
        [HarmonyPostfix,HarmonyPatch(typeof(FactionUniform),"Apply")]
        static void Dress(GameObject __0)
        {
            if(__0&&loads.TryGetValue(__0,out var b)&&b.Kit&&b.Load&&b.Load.sharedMaterial!=b.Kit.sharedMaterial)
                b.Load.sharedMaterial=b.Kit.sharedMaterial;
        }

        static Mesh Build()
        {
            var g=new FieldSculpt();
            // The ledge above the existing pack is recessed by about 5 cm.
            // Land the roll on that ledge. Pinch its fabric under the two
            // retaining bands and turn both ends in around the folded edges.
            Vector3 Roll(float u,float x,float lift=0)
            {
                float a=Tau*u;
                float end=Mathf.InverseLerp(.101f,.11f,Mathf.Abs(x));
                float cinch=1f-Mathf.SmoothStep(0,1,Mathf.Abs(Mathf.Abs(x)-.06f)/.016f);
                float ripple=.00125f*Mathf.Sin(3*a+19*x)+.00085f*Mathf.Sin(5*a-34*x);
                float r=.0365f-.004f*cinch-.0068f*end+ripple+lift;
                return P(x,.122f+.21f*x*x+r*Mathf.Sin(a),.024f-r*1.04f*Mathf.Cos(a));
            }
            float[] ribs={-.110f,-.106f,-.098f,-.078f,-.068f,-.060f,-.052f,-.043f,
                -.017f,.015f,.043f,.052f,.060f,.068f,.078f,.098f,.106f,.110f};
            int n=ribs.Length-1;
            g.Grid(12,n,Cloth,(u,v)=>Roll(u,ribs[Mathf.RoundToInt(v*n)]),true);
            foreach(int s in new[]{-1,1})
            {
                float x=s*.110f;
                var end=P(x,.122f+.21f*x*x,.024f);
                g.Grid(12,2,Cordura,(u,v)=>Vector3.Lerp(end,Roll(u,x),v*.995f+.005f)+
                    Vector3.right*(s*.002f*Mathf.Sin(Mathf.PI*v)),true,s>0);
                // Stitch a spiral into each dished end of the roll.
                g.Grid(16,1,Strap,(u,v)=>{
                    float a=Tau*(1.72f*u+.12f),r=.004f+.022f*u+.0018f*v;
                    return end+P(s*(.001f+.002f*Mathf.Sin(Mathf.PI*r/.03f)),r*Mathf.Sin(a),-r*Mathf.Cos(a));
                },false,s>0);
                g.Grid(12,2,Strap,(u,v)=>Roll(u,.06f*s+(v-.5f)*.018f,.0016f),true);
                // Follow the rolled edge and the angled shoulder of the old
                // pouch. The last row tucks under the new utility flap.
                var path=new[]{P(.060f,.119f,-.012f),P(.060f,.097f,-.009f),
                    P(.059f,.081f,-.007f),P(.057f,.069f,-.023f),
                    P(.054f,.054f,-.033f),P(.052f,.021f,-.035f)};
                g.Grid(2,path.Length-1,Strap,(u,v)=>{
                    var q=path[Mathf.RoundToInt(v*(path.Length-1))];
                    return P(s*q.x+.017f*(u-.5f),q.y,q.z-.001f*Mathf.Sin(u*Mathf.PI));
                });
                // A dark edge and woven keeper stand proud of each cinch.
                var band=P(s*.060f,.122f,-.012f);
                g.Case(band,P(.025f,.016f,.007f),.003f,Hardware);
                g.Grid(1,1,Cordura,(u,v)=>band+P((u-.5f)*.016f,(v-.5f)*.009f,-.004f),false,true);
                Pocket(g,s);
            }
            return g.Finish("VCS / lashed field roll and utility pouches");
        }

        static void Pocket(FieldSculpt g,int side)
        {
            // Compress the corners and vary the filled shape either side of
            // the centreline. The pockets end above the belt when seated.
            var centre=P(.043f*side,-.027f+(side>0?.004f:0),-.006f);
            float width=side<0?.041f:.040f,thick=side<0?.032f:.030f;
            float[] heights={-.066f,-.061f,-.051f,-.026f,.003f,.029f,.045f,.050f};
            float[] fullness={.04f,.81f,.96f,1f,.963f,.997f,.89f,.06f};
            g.Grid(12,7,side<0?Cordura:Pad,(u,v)=>{
                int row=Mathf.RoundToInt(v*7);
                float a=Tau*u,x=Power(Mathf.Sin(a),.49f),z=Power(Mathf.Cos(a),.48f);
                float r=fullness[row];
                float crease=.0023f*Mathf.Sin(4*a+5*v)*Mathf.Sin(Mathf.PI*v);
                return centre+P(x*width*r,heights[row]-.002f*(1-x*x),z*(thick*r+crease));
            },true);
            // Turn the flap over the top, then draw it tight at the press
            // stud. A separate narrow return makes the sewn hem catch light.
            float[] y={.051f,.059f,.056f,.044f,.017f,.003f};
            float[] depth={.016f,-.002f,-.025f,-.036f,-.037f,-.035f};
            Vector3 Flap(float u,int i)
            {
                float x=2*u-1,edge=x*x*x*x;
                return centre+P(x*(width+.001f),y[i]+(i==5?.005f*edge:-.003f*x*x),
                    depth[i]+.006f*edge+.0016f*Mathf.Cos(x*5f+i*.71f));
            }
            g.Grid(6,5,side<0?Pad:Cordura,(u,v)=>Flap(u,Mathf.RoundToInt(v*5)));
            g.Grid(6,1,Strap,(u,v)=>Flap(u,5)+P(0,.0036f*v,-.001f),false,true);
            g.Grid(2,2,Strap,(u,v)=>centre+P((u-.5f)*.017f,-.015f+.042f*v,-.032f-.0065f*v),false,true);
            g.Stud(centre+P(0,.013f,-.038f),Vector3.back,.0055f,.0035f,Hardware,6);
        }
    }
}
