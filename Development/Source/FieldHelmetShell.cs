using UnityEngine;
using static NOInfantry.Squads.FieldSculpt;
using static NOInfantry.Squads.FieldHeadFinish;
using Cloth=NOInfantry.Squads.FieldHeadFinish;

namespace NOInfantry.Squads
{
    internal static partial class FieldHelmet
    {
        static Vector3 Dome(float u,float v)
        {
            float a=(u-.5f)*Tau,c=Mathf.Cos(a),s=Mathf.Sin(a);
            float front=Mathf.Max(0,c),rear=Mathf.Max(0,-c);
            float ear=Bell(Mathf.Abs(a)-1.48f,.5f);
            float rim=173+27*front-27*rear+20*ear;
            // Taller sides over the ear protection flow into a tapered brow.
            // Tilt the crown back slightly, keeping the protected nape low.
            float phi=v*1.567f,r=Mathf.Cos(phi),rise=Mathf.Sin(phi);
            float y=Mathf.Lerp(rim,291,Mathf.Pow(rise,.96f));
            float width=106-5*front+1.6f*Bell(v-.12f,.12f);
            float z=-11-7*rise+Mathf.Pow(r,.95f)*c*(119+17*front*Bell(v,.23f)-4*rear);
            return P(s*width*Mathf.Pow(r,.94f),y,z);
        }

        static void ShellCover(FieldSculpt g)
        {
            g.Grid(40,13,Crown,Dome,true);
            // Rolled binding, lower Kevlar edge and underside of the short peak.
            g.Grid(40,1,Rubber,(u,v)=>{
                var p=Dome(u,0);p.x*=.86f+.14f*v;p.z*=.86f+.14f*v;p.y-=7-6*v;return p;
            },true);
            g.Grid(40,1,Cloth.Canvas,(u,v)=>{
                var p=Dome(u,v*.043f);p.x*=1.008f;p.z*=1.008f;p.y-=4;return p;
            },true);
            var rim=new Vector3[41];
            for(int i=0;i<rim.Length;i++)rim[i]=Dome(i/40f,0)-Vector3.up*3;
            g.Cord(Shell,2.4f,5,rim);

            for(int sign=-1;sign<=1;sign+=2)
            {
                int s=sign;
                // Side rail follows the curvature of the high cut, including
                // a recessed channel, screw heads and the rear step.
                var rail=new[]{P(78*s,198,75),P(102*s,198,35),P(108*s,195,-7),P(101*s,184,-48),P(82*s,168,-87)};
                for(int k=0;k<rail.Length-1;k++)
                {
                    var a=rail[k];var b=rail[k+1];
                    var q=Quaternion.LookRotation((b-a).normalized,Vector3.up);
                    var center=(a+b)*.5f;
                    g.Case(center,P(9,17,(a-b).magnitude+3),2,Buckle,q);
                    g.Case(center+P(s*3,0,0),P(7,7,(a-b).magnitude+1),1.7f,Shell,q);
                    if(k!=0&&k!=3)continue;
                    g.Stud(center+P(s*6,0,0),Vector3.right*s,5,2.5f,Metal,8);
                    g.Stud(center+P(s*8,0,0),Vector3.right*s,2.4f,1,Seal,6);
                }
                // Rear strap anchor low on the shell.
                g.Case(P(48*s,182,-115),P(19,29,9),3,Web,Quaternion.Euler(0,-s*28,0));
            }

            // Shallow front shroud with an open, recessed dovetail.
            var mount=Quaternion.Euler(-22,0,0);
            void Plate(float x,float y,float z,float w,float h,float d,float bevel,int tile)
                =>g.Case(P(0,222,115)+mount*P(x,y,z),P(w,h,d),bevel,tile,mount);
            Plate(0,0,0,57,51,10,9,Buckle);
            Plate(0,0,5,47,44,5,6,Shell);
            Plate(0,1,8,30,31,3,3,Seal);
            Plate(0,0,9,23,19,3,2,Metal);
            Plate(0,1,11,17,14,2,2,Seal);
            Plate(0,-12,13,35,6,7,2,Metal);
            Plate(0,13,11,33,5,6,1.5f,Edge);
            for(int s=-1;s<=1;s+=2)
            {
                Plate(s*17,0,12,4,25,7,1.5f,Metal);
                var pin=P(0,222,115)+mount*P(s*22,-14,8);
                g.Stud(pin,mount*Vector3.forward,3,2,Metal,8);
                g.Stud(pin+mount*P(0,0,1.8f),mount*Vector3.forward,1.75f,.8f,Seal,6);
            }
            // Counterweight sleeve covers the junction at the rear.
            g.Case(P(0,187,-129),P(79,45,17),7,Cloth.Canvas,Quaternion.Euler(12,0,0));
            for(int s=-1;s<=1;s+=2)g.Case(P(23*s,187,-135),P(12,48,9),2.5f,Web,Quaternion.Euler(12,0,0));
        }

        // Turn each cup along its lateral axis. The wide radiused lip
        // catches the edge light without an octagonal, box-like outline.
        static void Cup(FieldSculpt g,int side,float x,float y,float z,float h,float w,float depth,int tile)
        {
            g.Grid(16,3,tile,(u,v)=>{
                float a=Tau*u;
                float r=v<.2f?.92f:v<.5f?1:v<.9f?.88f:.004f;
                float outwards=v<.2f?0:v<.5f?.57f:v<.9f?.88f:1;
                return P(side*(x+outwards*depth),y+h*r*Mathf.Cos(a),z+w*r*Mathf.Sin(a));
            },true,side<0);
        }

        static void Headset(FieldSculpt g)
        {
            for(int sign=-1;sign<=1;sign+=2)
            {
                int s=sign;
                // The webbing follows the cheeks and wraps under the chin.
                // Keep its buckle and rear tether on that same surface.
                Vector3 Webbing(float t,float edge)
                {
                    float a=s*((1-t)*(1.22f+.055f*edge));
                    float y=53+81*Mathf.Pow(1-t,1.45f)+5.7f*edge*(1-t*.37f);
                    var p=Face(a,y);
                    return p+P(Mathf.Sin(a),0,Mathf.Cos(a))*2.35f;
                }
                g.Grid(2,12,Web,(u,v)=>Webbing(v,u*2-1),false,s<0);
                var center=Webbing(.49f,0);
                g.Cord(Web,3.8f,6,P(86*s,170,-66),P(86*s,129,-42),
                    P(78*s,103,-13),P(74*s,95,21),P(66*s,89,44),center);
                var buckle=Quaternion.Euler(0,46*s,-s*28);
                g.Case(center,P(17,14,6),2.7f,Shell,buckle);
                g.Case(center+P(2*s,0,2),P(10,7,4),2,Web,buckle);
                // Acoustic seal, shell, battery cover and rail suspension.
                g.Solid(P(86*s,138,-3),P(16,46,37),Seal,12,6,.86f);
                g.Solid(P(96*s,139,-3),P(17,45,34),Cloth.Canvas,12,7,.9f);
                var outward=Vector3.right*s;
                Cup(g,s,102,140,-4,35,27,13,Shell);
                Cup(g,s,111,140,-4,29,22,8,Buckle);
                Cup(g,s,116,138,-5,21,17,5,Cloth.Canvas);
                g.Case(P(122*s,139,-4),P(24,7,2),1.5f,Loop,Quaternion.Euler(0,90*s,0));
                g.Cord(Metal,2.2f,6,P(116*s,139,-31),P(119*s,152,-31),P(120*s,167,-26),
                    P(117*s,181,-16),P(112*s,190,-7),P(109*s,193,0),P(112*s,190,8),
                    P(117*s,183,16),P(120*s,168,24),P(119*s,153,28),P(116*s,139,26));
                for(int j=-1;j<=1;j+=2)
                {
                    var a=P(109*s,138,-2+27*j);
                    g.Stud(a,outward,5.6f,9,Shell,6);
                    g.Stud(a+outward*9,outward,3,1.5f,Metal,6);
                }
                for(int i=0;i<3;i++)g.Case(P(118*s,156,-12+i*8),P(4,5,4),1.2f,Rubber);
                g.Cord(Seal,2.6f,6,P(100*s,169,-15),P(107*s,176,-45),P(99*s,185,-65),P(84*s,187,-88));
            }
            var way=new[]{P(-108,119,14),P(-105,113,47),P(-96,107,74),P(-83,100,96),
                P(-67,96,112),P(-48,94,122),P(-37,94,126)};
            g.Cord(Shell,3,5,way);
            g.Stud(P(-109,120,13),Vector3.left,8,5,Metal);
            g.Solid(P(-31,94,127),P(19,9,9),Foam,10,5,.72f,Quaternion.Euler(0,-15,0));
            g.Case(P(-46,94,123),P(5,15,15),2.8f,Rubber,Quaternion.Euler(0,-15,0));
        }
    }
}
