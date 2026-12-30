using UnityEngine;
using static NOInfantry.Squads.FieldSculpt;
using static NOInfantry.Squads.FieldHeadFinish;

namespace NOInfantry.Squads
{
    internal static partial class FieldHelmet
    {
        // The entire optical pack, including its objectives, is opaque. It
        // shares the crown's atlas and vertex buffer, so it adds no draw.
        static void NightVision(FieldSculpt g,bool small)
        {
            // Wrap a continuous close-fitting gasket all the way around the
            // temples. Both rolled lips terminate *inside* the knit and crown.
            g.Grid(small?20:36,small?4:7,Seal,(u,v)=>{
                float a=(u-.5f)*Tau,front=Mathf.Cos(a),side=Mathf.Sin(a);
                float low=119+9*Bell(a,.19f)+17*side*side;
                float high=205-13*side*side;
                float t=1-Mathf.Pow(Mathf.Abs(v*2-1),6);
                float edge=.63f+.37f*t;
                return P(91*Power(side,.94f)*edge,Mathf.Lerp(low,high,v),
                    10+edge*Power(front,.91f)*(front>0?116:102));
            },true);
            // The folding shoe is seated against the helmet's dovetail. Keep
            // the pivot, bridge and eyecups joined even in the distant mesh.
            g.Case(P(0,210,113),P(31,52,32),5,Seal,Quaternion.Euler(-22,0,0));
            g.Case(P(0,207,137),P(29,55,22),5,Housing,Quaternion.Euler(-22,0,0));
            g.Case(P(0,181,146),P(110,17,29),6,Housing);
            if(!small)
            {
                g.Case(P(0,225,129),P(39,26,17),4,Shell,Quaternion.Euler(-22,0,0));
                g.Case(P(0,204,148),P(16,39,7),2,Rubber,Quaternion.Euler(-22,0,0));
                g.Case(P(0,185,158),P(36,15,12),2.5f,Buckle);
                g.Case(P(0,184,164),P(18,6,3),1,Seal);
                g.Case(P(0,172,137),P(35,21,24),4,Shell);
            }

            // Turn each housing around its optical axis. The first pair
            // at every section is radius and distance from the head joint.
            // Positive travel creates outward normals, reducing radius turns
            // the front lip inward and the closed objective faces +Z.
            void Turn(float x,float y,int segments,int tile,params (float r,float z)[] profile)
            {
                g.Grid(segments,profile.Length-1,tile,(u,v)=>{
                    var point=profile[Mathf.RoundToInt(v*(profile.Length-1))];
                    float a=Tau*u,r=point.r*(x==0?1:.91f);
                    return P(x+Mathf.Cos(a)*r,y+Mathf.Sin(a)*r,point.z);
                },true);
            }
            // Retain the old third, smaller centre aperture as a recessed
            // range sensor between the two larger objectives.
            Turn(0,159,small?8:12,Housing,(14,117),(14,151),(11,157),(8,157));
            Turn(0,159,small?8:12,Sensor,(8,157),(.04f,158));
            for(int sign=-1;sign<=1;sign+=2)
            {
                int s=sign;
                float x=s*40;
                const float y=155;
                if(small)
                {
                    Turn(x,y,12,Housing,(30,94),(30,155),(24,184));
                    Turn(x,y,12,Rubber,(24,184),(24,194),(18,194));
                    Turn(x,y,12,Optic,(18,194),(.06f,196));
                    continue;
                }

                // Elliptical face seal, rigid bayonet body, rubber focus
                // ring, protective metal bezel and coated objective.
                Turn(x,y,16,Rubber,(31,91),(33,114),(31,128),(28,132));
                Turn(x,y,16,Housing,(28,131),(31,135),(31,148),(29,152),(29,162),(26,166.4f));
                Turn(x,y,16,Grip,(26,165.5f),(27,167),(27,178),(25,179.5f));
                Turn(x,y,16,Housing,(25,178.5f),(25,185),(24,187.5f));
                Turn(x,y,20,Metal,(24,186.5f),(24,190),(23,191.5f));
                Turn(x,y,20,Seal,(23,190.5f),(23,194),(21,195),(18,195),(17,191.5f));
                Turn(x,y,20,Optic,(17.5f,192),(13,194),(7,195.5f),(.04f,196));
                // Bright index lines on the same radial centre allow the
                // coating to remain dark without emissive dots on the lenses.
                g.Case(P(x,177.5f,185),P(2.4f,1.7f,6),.5f,Edge);
                g.Case(P(x,181.5f,159),P(4,2,6),.6f,Tape);
                g.Case(P(x+s*24,161,142),P(14,24,17),4,Housing);
                g.Stud(P(x+31*s,161,142),Vector3.right*s,7,3,Metal,8);
                g.Stud(P(x+34*s,161,142),Vector3.right*s,4,1,Rubber,6);
                // Fold hinge and spring catch on the mounting arm.
                g.Stud(P(s*13,222,132),Vector3.right*s,8,8,Metal,10);
                g.Stud(P(s*21,222,132),Vector3.right*s,5,2,Seal,8);
                g.Case(P(s*20,201,141),P(11,28,12),2,Buckle,Quaternion.Euler(-22,0,0));
                // A contoured side panel runs back to the headset. The thick
                // backing remains unbroken even when viewed along the arm.
                g.Solid(P(s*78,159,75),P(10,20,29),Housing,12,6,.64f,Quaternion.Euler(0,-s*31,0));
                g.Solid(P(s*85,160,79),P(6,12,18),Shell,10,5,.65f,Quaternion.Euler(0,-s*31,0));
                g.Case(P(s*92,162,43),P(10,22,36),3,Web,Quaternion.Euler(0,-s*13,0));
            }
        }
    }
}
