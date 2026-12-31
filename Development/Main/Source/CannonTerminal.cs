using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        internal Transform Display {get;private set;}
        static readonly Vector3 terminalBase=P(-.59f,1.10f,-.46f);
        static readonly Quaternion terminalAngle=Quaternion.Euler(22,-12,0);
        static void PlotTerminal(MeshBuild b)
        {
            // Fixed on the left trunnion pedestal, clear of the recoiling tube.
            var mount=Quaternion.Inverse(terminalAngle)*(P(-.30f,.79f,-.02f)-terminalBase);
            var elbow=Quaternion.Inverse(terminalAngle)*(P(-.56f,.86f,-.30f)-terminalBase);
            b.Beam(mount,elbow,.035f,Paint);
            b.Beam(elbow,Z*.058f,.034f,Iron);
            b.Cylinder(elbow-X*.035f,elbow+X*.035f,.032f,Dark,12);
            Bolt(b,elbow+X*.035f,X,.015f);
            b.BevelBox(Z*.034f,P(.296f,.183f,.066f),Olive,.011f);
            b.BevelBox(Z*.009f,P(.288f,.175f,.018f),Dark,.006f);
            b.Box(Vector3.zero,P(.234f,.138f,.003f),Black);
            for(int s=-1;s<=1;s+=2)
            {
                b.BevelBox(Y*(s*.074f),P(.236f,.008f,.009f),Iron,.002f);
                for(int i=-1;i<=1;i++)
                {
                    var p=P(s*.13f,i*.039f,-.004f);
                    b.BevelBox(p,P(.019f,.027f,.012f),Iron,.003f);
                    b.Box(p-Z*.006f,P(.009f,.002f,.002f),Ink);
                }
                for(int i=-1;i<=1;i+=2)Bolt(b,P(.13f*s,i*.071f,0),-Z,.005f);
            }
        }
    }
}
