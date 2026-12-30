using UnityEngine;
using static NOInfantry.Squads.FieldSculpt;
using static NOInfantry.Squads.FieldHeadFinish;

namespace NOInfantry.Squads
{
    internal static partial class FieldHelmet
    {
        static Mesh reduced;
        internal static void SelectDetail(MeshFilter head,bool small)
        {
            if(!shared||!reduced)return;
            var current=head.sharedMesh;
            if(current==(small?shared:reduced))head.sharedMesh=small?reduced:shared;
        }
        static Mesh Silhouette()
        {
            var g=new FieldSculpt(4,6,true);
            Hood(g,true);
            g.Grid(20,7,Crown,Dome,true);
            g.Grid(20,2,Shell,(u,v)=>{
                var p=Dome(u,0);
                return P(p.x*(.72f+v*.28f),p.y-7+v*7,p.z*(.72f+v*.28f));
            },true);
            g.Solid(P(0,220,109),P(28,24,14),Shell,8,4,.5f,Quaternion.Euler(-22,0,0));
            NightVision(g,true);
            for(int s=-1;s<=1;s+=2)
            {
                g.Solid(P(94*s,139,-3),P(25,46,36),FieldHeadFinish.Canvas,10,6,.87f);
                g.Solid(P(106*s,189,-2),P(8,9,56),Shell,8,4,.67f);
            }
            g.Cord(Shell,3,4,P(-110,119,14),P(-96,107,74),P(-67,96,112),P(-32,94,125));
            g.Solid(P(-31,94,127),P(19,9,9),Foam,8,4,.72f);
            return FitProfile(g," / intermediate");
        }
    }
}
