using System;
using System.Collections.Generic;
using UnityEngine;
using static NOInfantry.Squads.FieldSculpt;

namespace NOInfantry.Squads
{
    internal static partial class FieldUniform
    {
        const int Cloth=0,Pad=13,Cordura=16,Strap=17,Dark=15,Hardware=18,Inset=19;
        static float Ramp(float a,float b,float x)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,x));
        static float Fold(float distance,float width)
        {
            float r=distance/width;return Mathf.Exp(-r*r);
        }

        // Model the whole sleeve and trouser leg on the actual bind joints.
        // Overlapping cylinders leave a seam when a seated elbow rotates.
        // A shared set of rings can instead transport the weave through the joint.
        sealed class Pattern
        {
            internal int proximal,distal,root,side;
            internal bool arm;
            internal Vector3 top,middle,end;
            internal BoneWeight Bind(float t,float a)
            {
                if(t<.2f)
                {
                    float blend=(1-Ramp(-.13f,.19f,t))*(arm?.24f:.42f);
                    float inward=Mathf.Clamp01(.5f-.5f*side*Mathf.Sin(a));
                    return Weight(proximal,root,blend*(.5f+.5f*inward));
                }
                return Weight(proximal,distal,Ramp(.81f,1.19f,t));
            }
            internal Vector3 Point(float t,float a,float extra=0)
            {
                var high=middle-top;var low=end-middle;
                float u=Ramp(.73f,1.27f,t);
                var axis=Vector3.Lerp(high.normalized,low.normalized,u).normalized;
                var right=Vector3.ProjectOnPlane(Vector3.right,axis).normalized;
                var front=Vector3.Cross(right,axis);
                var center=t<=1?top+high*t:middle+low*(t-1);
                // Round the corner with a quadratic segment while keeping the
                // actual elbow and knee centres inside the joint envelope.
                const float d=.195f;
                if(t>1-d&&t<1+d)
                {
                    float v=(t-1+d)/(2*d);
                    center=middle-high*(d*(1-v)*(1-v))+low*d*v*v;
                }
                float c=Mathf.Cos(a),s=Mathf.Sin(a);
                float rx,rz;
                float tension=t+.035f*Mathf.Sin(a*2+side)+.035f*Mathf.Cos(a-2.7f*t);
                float wrinkle=.0015f*Mathf.Sin(3*a+5*t+side)+.00125f*Mathf.Cos(5*a-4*t)+
                    .0017f*Mathf.Sin(tension*25+side);
                if(arm)
                {
                    float cap=Mathf.Sqrt(Mathf.Clamp01(1-Mathf.Pow(Mathf.Max(0,-t)/.276f,2)));
                    float bicep=Fold(t-.23f,.31f),fore=Fold(t-1.27f,.205f);
                    // Taper the sleeve on its own joints. Do not scale the
                    // armature: wrist contacts and the gear keep their dimensions.
                    rx=(.057f+.018f*bicep+.004f*fore-.009f*Ramp(1.36f,1.76f,t))*cap;
                    rz=(.060f+.016f*bicep+.004f*fore-.010f*Ramp(1.32f,1.76f,t))*cap;
                    // The upper sleeve pulls toward the collar. Accumulated
                    // fabric collects above the cuff and at the inner bend.
                    center+=right*(side*(.0015f*Fold(t-.34f,.23f)-.018f*(1-Ramp(-.27f,.12f,t))));
                    wrinkle+=.0045f*Fold(tension-.57f,.033f)-.0037f*Fold(tension-.63f,.038f)
                        +.006f*Fold(tension-.73f,.045f)-.004f*Fold(tension-.80f,.04f)
                        +.0045f*Fold(tension-1.26f,.049f)-.004f*Fold(tension-1.33f,.046f)
                        +.005f*Fold(tension-1.46f,.042f)-.005f*Fold(tension-1.53f,.039f);
                    wrinkle*=cap;
                }
                else
                {
                    float thigh=Fold(t-.28f,.46f),calf=Fold(t-1.46f,.245f);
                    float seat=Fold(t-.055f,.23f);
                    rx=.071f+.024f*thigh+.007f*calf+.009f*seat-.010f*Ramp(1.65f,1.86f,t)-.025f*Ramp(1.716f,1.88f,t);
                    rz=.077f+.031f*thigh+.007f*calf+.014f*seat-.011f*Ramp(1.6f,1.86f,t)-.031f*Ramp(1.706f,1.88f,t);
                    center+=front*(.016f*Fold(t,.24f)+.011f*calf);
                    wrinkle+=.005f*Fold(tension-.58f,.039f)-.0045f*Fold(tension-.64f,.035f)+
                        .006f*Fold(tension-.76f,.041f)-.004f*Fold(tension-.825f,.045f)+
                        .0057f*Fold(tension-1.22f,.041f)-.004f*Fold(tension-1.28f,.049f)+
                        .0052f*Fold(tension-1.65f,.036f)-.004f*Fold(tension-1.72f,.046f);
                }
                float gather=Fold(t-1,.38f);
                wrinkle+=.0023f*gather*Mathf.Sin(43*tension+a*3);
                float shape=arm?.93f:.91f;
                return center+right*(Power(s,shape)*(rx+wrinkle+extra))+front*(Power(c,shape)*(rz+wrinkle+extra));
            }

            internal void Shell(FieldSculpt g,float a,float b,int rows,int tile,float lift=0)
            {
                g.Grid(18,rows,tile,(u,v)=>Point(Mathf.Lerp(a,b,v),(u-.5f)*Tau,lift),
                    true,false,(u,v)=>Bind(Mathf.Lerp(a,b,v),(u-.5f)*Tau));
            }
            internal void Tape(FieldSculpt g,float low,float high,float angle,float radius,int tile,float lift,int steps)
            {
                g.Grid(radius>.1f?7:2,steps,tile,(u,v)=>Point(Mathf.Lerp(low,high,v),angle+(u-.5f)*radius*2,lift),
                    false,false,(u,v)=>Bind(Mathf.Lerp(low,high,v),angle+(u-.5f)*radius*2));
            }
        }

        static partial void Dress(Layers layers,Func<string,int> bone,Func<int,Vector3> joint,HashSet<int> discard,HashSet<int> renew)
        {
            var g=layers.shape;
            foreach(int side in new[]{-1,1})
            {
                string key=side<0?"_L":"_R";
                var arm=bone("Arm"+key);var elbow=bone("Forearm"+key);var hand=bone("Palm"+key);
                var thigh=bone("Thigh"+key);var knee=bone("Shin"+key);var ankle=bone("Foot"+key);
                if(Mathf.Min(arm,elbow,hand,thigh,knee,ankle)<0)throw new InvalidOperationException("Incomplete garment joints");
                var sleeve=new Pattern{proximal=arm,distal=elbow,root=bone("Spine"),arm=true,side=side,
                    top=joint(arm),middle=joint(elbow),end=joint(hand)};
                var leg=new Pattern{proximal=thigh,distal=knee,root=bone("Pelvis"),arm=false,side=side,
                    top=joint(thigh),middle=joint(knee),end=joint(ankle)};
                float upper=(sleeve.middle-sleeve.top).magnitude,lower=(sleeve.end-sleeve.middle).magnitude;
                if(upper<.20f||upper>.49f||lower<.20f||lower>.49f)throw new InvalidOperationException("Unknown sleeve proportions");
                discard.Add(bone("RigTrim_Arm"+key));discard.Add(bone("RigTrim_Forearm"+key));
                renew.Add(bone("RigTrim_Thigh"+key));renew.Add(bone("RigTrim_Shin"+key));
                int shoe=bone("RigTrim_Foot"+key);
                if(shoe>=0){discard.Add(shoe);Boot(layers,shoe,knee,side,joint(ankle));}
                // Folded cuff overlaps the glove's knitted extension by 3 cm.
                float wrist=2-.096f/lower;
                sleeve.Shell(g,-.275f,.67f,18,Cloth);layers.Shell(18);
                sleeve.Shell(g,.67f,wrist,25,Cloth);layers.Shell(25);
                sleeve.Shell(g,wrist-.137f,wrist-.015f,4,Strap,.003f);
                layers.Detail(()=>
                {
                    sleeve.Shell(g,wrist-.13f,wrist-.117f,1,Cordura,.004f);
                    sleeve.Shell(g,wrist-.044f,wrist-.031f,1,Cordura,.004f);
                    sleeve.Tape(g,.16f,wrist-.138f,-side*1.76f,.046f,Pad,.0016f,29);
                    sleeve.Tape(g,.65f,.8f,0,.92f,Cloth,.003f,5);
                });
                sleeve.Tape(g,.80f,1.21f,0,.89f,Pad,.004f,10);
                layers.Detail(()=>
                {
                    sleeve.Tape(g,.88f,1.125f,0,.69f,Strap,.006f,7);
                    sleeve.Tape(g,.87f,1.14f,.78f,.029f,Cordura,.0055f,6);
                    sleeve.Tape(g,.87f,1.14f,-.78f,.029f,Cordura,.0055f,6);
                    sleeve.Tape(g,wrist-.119f,wrist-.041f,side*1.75f,.48f,Pad,.005f,3);
                });
                g.Joint=Weight(arm);
                Shoulder(layers,side,sleeve.top);

                // Trouser shell, gusset and cargo pocket. Preserve the stock
                // kneepad and shin retention straps. Fit boots to the ankle.
                leg.Shell(g,-.177f,.89f,23,Cloth);layers.Shell(23);
                leg.Shell(g,.89f,1.925f,24,Cloth);layers.Shell(24);
                layers.Detail(()=>
                {
                    leg.Tape(g,.08f,1.735f,side*1.72f,.042f,Strap,.0016f,35);
                    leg.Tape(g,.72f,1.27f,0,.055f,Pad,.002f,14);
                });
                leg.Shell(g,1.724f,1.767f,2,Cloth,.002f);
                g.Joint=Weight(thigh);
                Cargo(layers,side,leg.top);
            }
            Waist(layers,bone("Pelvis"),bone("Thigh_L"),bone("Thigh_R"));
            g.Joint=Weight(bone("Spine"));
            Harness(layers);
        }

        static void Waist(Layers layers,int pelvis,int left,int right)
        {
            var g=layers.shape;
            // A gusset spreads each stride across the seat of the trousers.
            // Keep the belt free of leg motion and let each lower corner
            // follow its own thigh when the knee rises.
            Vector3 Trouser(float u,float v)
            {
                float a=(u-.5f)*Tau,s=Mathf.Sin(a),c=Mathf.Cos(a);
                float y=Mathf.Lerp(.776f+.045f*s*s,.95f,v);
                float bulge=Mathf.Sin(Mathf.PI*v);
                float fold=.0022f*Mathf.Cos(15*v-3*s)+.0023f*Mathf.Sin(21*v+4*c);
                float x=(.158f+.022f*bulge+fold)*Power(s,.85f);
                float z=(.087f+.034f*bulge+fold)*Power(c,.79f)-.009f;
                return P(x,y,z);
            }
            BoneWeight Hip(float u,float v)
            {
                float s=Mathf.Sin((u-.5f)*Tau);
                return Weight(pelvis,s<0?left:right,(1-Ramp(0,.81f,v))*.49f*Mathf.Abs(s));
            }
            g.Grid(26,9,Cloth,Trouser,true,false,Hip);
            layers.Detail(()=>
            {
                g.Grid(3,8,Strap,(u,v)=>Trouser(.493f+.014f*u,.18f+.71f*v)+Vector3.forward*.0017f,
                    false,false,(u,v)=>Hip(.493f+.014f*u,.18f+.71f*v));
            });
        }

        // The embroidered badge and pouch move as a unit with the sleeve.
        internal const float ShoulderInset=.026f;
        static void Shoulder(Layers layers,int s,Vector3 top)
        {
            var g=layers.shape;
            // Patch mounting surface follows the arm rather than a rigid cube.
            var up=P(0,.9737f,-.228f);var across=P(0,.228f,.9737f);
            var center=top+P(s*(.104f-ShoulderInset),-.081f,.029f);
            Vector3 Pouch(float u,float v,float lift)
            {
                float x=(u-.5f)*2,y=(v-.5f)*2;
                float half=.064f-.007f*Mathf.Pow(Mathf.Abs(y),6);
                float thickness=.007f-.008f*x*x-.003f*y*y+.0014f*Mathf.Sin(6*y+1.9f*x);
                return center+P(s*(thickness+lift),0,0)+up*(y*.073f)+across*(x*half);
            }
            g.Grid(9,9,Cloth,(u,v)=>Pouch(u,v,0),false,s>0);
            for(int j=0;j<4;j++)
            {
                int k=j;
                Vector3 Edge(float f)=>k==0?Pouch(f,0,0):k==1?Pouch(1,f,0):k==2?Pouch(1-f,1,0):Pouch(0,1-f,0);
                // Tuck only the hidden rear seam into the curved sleeve.
                // Keep the outside flap, zipper and insignia at full size.
                g.Grid(9,3,Pad,(u,v)=>
                {
                    Vector3 rim=Edge(u);
                    Vector3 seat=Vector3.Lerp(rim,center,.32f)-P(s*.044f,0,0)-up*.006f;
                    return Vector3.Lerp(rim,seat,v);
                },false,s<0);
                layers.Detail(()=>
                {
                    var thread=new Vector3[10];
                    for(int l=0;l<thread.Length;l++)thread[l]=Edge(l/9f);
                    g.Cord(Cordura,.0015f,5,thread);
                });
            }
            g.Grid(8,5,Strap,(u,v)=>Pouch(.105f+.79f*u,.272f+.52f*v,.0025f),false,s>0);
            g.Grid(8,3,Pad,(u,v)=>Pouch(.04f+.92f*u,.81f+v*.152f,.003f),false,s>0);
            layers.Detail(()=>
            {
                var zipper=new Vector3[12];
                for(int i=0;i<zipper.Length;i++)zipper[i]=Pouch(.05f+.90f*i/(zipper.Length-1f),.815f,.004f);
                g.Cord(Dark,.0019f,5,zipper);
                var tab=zipper[s<0?2:9];g.Cord(Hardware,.0014f,5,tab,tab-up*.008f,tab-up*.011f-across*.006f,tab-across*.006f);
                g.Cord(Strap,.0018f,5,tab-up*.010f,tab-up*.024f-across*.011f,tab-up*.022f-across*.014f,tab-up*.010f-across*.006f);
                for(int i=0;i<12;i++)
                {
                    float u=.10f+i*.065f;
                    g.Grid(1,1,Cordura,(a,b)=>Pouch(u+.04f*a,.091f+.009f*b,.0015f),false,s>0);
                }
            });
        }
        static void Cargo(Layers layers,int s,Vector3 hip)
        {
            var g=layers.shape;
            var c=hip+P(.093f*s,-.189f,-.011f);
            var q=Quaternion.Euler(0,90*s,0);
            g.Case(c,P(.135f,.16f,.046f),.014f,Cloth,q);
            g.Case(c+P(s*.021f,.046f,-.001f),P(.136f,.044f,.017f),.006f,Pad,q);
            layers.Detail(()=>
            {
                g.Case(c+P(s*.029f,.038f,.032f),P(.023f,.033f,.006f),.004f,Strap,q);
                g.Case(c+P(s*.024f,-.024f,-.033f),P(.009f,.087f,.006f),.002f,Pad,q);
                g.Case(c+P(s*.024f,-.024f,.030f),P(.009f,.087f,.006f),.002f,Pad,q);
            });
        }
        static partial void Harness(Layers layers);
    }
}
