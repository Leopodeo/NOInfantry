using UnityEngine;
using static NOInfantry.Squads.FieldSculpt;

namespace NOInfantry.Squads
{
    internal static partial class FieldUniform
    {
        static partial void Harness(Layers layers)
        {
            var g=layers.shape;
            // The original plate, rear pack, magazine loads and role-specific
            // equipment remain intact. Wrap the shoulder junction and the plate
            // edges in cloth, with adjustable keepers and webbing channels.
            for(int sign=-1;sign<=1;sign+=2)
            {
                int s=sign;
                var loop=new[]{
                    P(.126f*s,1.30f,.169f),P(.128f*s,1.35f,.174f),P(.131f*s,1.389f,.168f),
                    P(.133f*s,1.43f,.156f),P(.136f*s,1.457f,.132f),P(.136f*s,1.465f,.089f),
                    P(.136f*s,1.47f,.048f),P(.138f*s,1.468f,.002f),P(.139f*s,1.455f,-.044f),
                    P(.139f*s,1.42f,-.095f),P(.131f*s,1.38f,-.137f),P(.129f*s,1.34f,-.16f)};
                // Seat the padded bridge against the narrower shoulders. Leave
                // the adjuster, magazine elastics and rear anchor in place.
                for(int i=2;i<10;i++)
                {
                    float curve=Mathf.Sin(Mathf.PI*(i-2)/8f);
                    loop[i].y-=.015f*curve;
                    loop[i].z-=.009f*curve;
                }
                var normals=new Vector3[loop.Length];
                for(int i=0;i<loop.Length;i++)
                {
                    var path=loop[Mathf.Min(loop.Length-1,i+1)]-loop[Mathf.Max(0,i-1)];
                    normals[i]=Vector3.Cross(Vector3.right,path).normalized;
                }
                Vector3 Belt(float u,int i,float w,float lift)
                {
                    float d=u*2-1;
                    return loop[i]+Vector3.right*(d*w)+normals[i]*(lift-.006f*d*d);
                }
                g.Grid(8,loop.Length-1,Pad,(u,v)=>Belt(u,Mathf.RoundToInt(v*(loop.Length-1)),.039f,.001f));
                g.Grid(3,loop.Length-1,Pad,(u,v)=>Belt(u,Mathf.RoundToInt(v*(loop.Length-1)),.039f,-.027f),false,true);
                layers.Detail(()=>
                {
                    g.Grid(5,loop.Length-1,Strap,(u,v)=>Belt(u,Mathf.RoundToInt(v*(loop.Length-1)),.023f,.003f));
                });
                for(int j=0;j<2;j++)
                {
                    int edge=j;
                    g.Grid(2,loop.Length-1,Pad,(u,v)=>Belt(edge,Mathf.RoundToInt(v*(loop.Length-1)),.039f,-u*.027f),
                        false,edge==0);
                    layers.Detail(()=>
                    {
                        var piping=new Vector3[loop.Length];
                        for(int i=0;i<loop.Length;i++)piping[i]=Belt(edge,i,.020f,.0035f);
                        g.Cord(Cordura,.0013f,4,piping);
                    });
                }
                // Webbing retainer at the crown of the shoulder pad.
                layers.Detail(()=>
                {
                    g.Grid(7,2,Cordura,(u,v)=>Vector3.Lerp(Belt(u,5,.04f,.005f),Belt(u,6,.04f,.005f),.14f+v*.63f));
                    g.Grid(7,2,Dark,(u,v)=>Vector3.Lerp(Belt(u,5,.04f,.0054f),Belt(u,6,.04f,.0054f),.19f+v*.062f));
                });
                // Shoulder adjuster with a recessed centre and two short pull tabs.
                var adjust=P(.126f*s,1.382f,.185f);
                g.Case(adjust,P(.058f,.042f,.013f),.005f,Dark);
                layers.Detail(()=>
                {
                    g.Case(adjust+P(0,0,.006f),P(.044f,.028f,.007f),.003f,Inset);
                    g.Case(adjust+P(0,.001f,.009f),P(.042f,.012f,.006f),.0015f,Strap);
                    g.Case(adjust+P(0,-.02f,.008f),P(.030f,.017f,.006f),.002f,Pad);
                    // Elastic over the outer magazines. Each cord seats in its
                    // retention loop and falls down the front of the pouch.
                    var basePoint=P(.086f*s,1.264f,.211f);
                    for(int j=-1;j<=1;j+=2)
                    {
                        var x=Vector3.right*(.023f*j);
                        g.Cord(Inset,.0021f,5,basePoint+x+P(0,-.024f,-.028f),
                            basePoint+x+P(0,.007f,-.023f),basePoint+x+P(0,.013f,-.009f),
                            basePoint+x+P(0,.011f,.006f),basePoint+x+P(0,-.006f,.015f),
                            basePoint+x*.62f+P(0,-.039f,.016f));
                    }
                    g.Case(basePoint+P(0,-.039f,.015f),P(.039f,.019f,.007f),.002f,Strap);
                    g.Case(basePoint+P(0,-.033f,.019f),P(.033f,.003f,.003f),.001f,Cordura);
                });
            }

            // Handset at the operator's left shoulder. Cable follows the
            // outside of the pad so it does not cross the rotating neck.
            var p=P(-.134f,1.332f,.19f);
            var tilt=Quaternion.Euler(0,-9,4);
            void Plate(Vector3 offset,Vector3 size,int tile,float radius)
                =>g.Case(p+tilt*offset,size,radius,tile,tilt);
            Plate(Vector3.zero,P(.051f,.071f,.024f),Dark,.006f);
            Plate(P(0,0,.011f),P(.047f,.066f,.01f),Inset,.006f);
            layers.Detail(()=>
            {
                Plate(P(0,.006f,.017f),P(.039f,.041f,.005f),Dark,.005f);
                for(int i=0;i<5;i++)
                    Plate(P(0,.017f-i*.006f,.02f),P(.029f-Mathf.Abs(2-i)*.002f,.0026f,.002f),Inset,.001f);
                Plate(P(-.025f,.002f,0),P(.009f,.038f,.015f),Hardware,.003f);
                g.Stud(p+tilt*P(.010f,-.022f,.016f),tilt*Vector3.forward,.0038f,.002f,Hardware,8);
            });
            g.Cord(Inset,.0033f,7,p+P(-.012f,.029f,0),P(-.156f,1.381f,.193f),
                P(-.162f,1.405f,.178f),P(-.166f,1.446f,.14f),P(-.164f,1.456f,.092f),
                P(-.161f,1.455f,.041f),P(-.161f,1.453f,-.027f),P(-.167f,1.417f,-.105f),P(-.176f,1.336f,-.134f));
        }
    }
}
