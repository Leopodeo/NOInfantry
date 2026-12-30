using UnityEngine;
using D=NOInfantry.Squads.VcsDeployment;
using UI=NOInfantry.Squads.VcsInterface;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        internal static Vector3 DiagramOffset(int slot,int layout,int separation)=>
            Pattern(slot,Vector3.forward,(Shape)layout,(byte)separation);
    }

    internal static partial class VcsCommand
    {
        // Use the driver's own formation geometry. The drawing shows assigned
        // places, even when a vehicle must temporarily leave one to avoid terrain.
        static void FormationPlan()
        {
            bool shape=section==rosterCount+1,space=section==rosterCount+2;
            if(items.Count>6||section!=0&&!shape&&!space||!shape&&!space&&!D.Linked)return;
            int index=keyboard&&!leftFocus?highlight:-1;
            if(!keyboard&&(shape||space))
                for(int i=0;i<items.Count;i++)if(Row(i).Contains(Mouse)){index=i;break;}
            int form=shape&&(uint)index<D.ShapeCount?index:D.ShapeIndex;
            int gap=space&&(uint)index<D.GapCount?index:D.GapIndex;
            int size=D.Linked?1+D.WingCount:Mathf.Clamp(rosterCount,2,4);
            var paper=Row(items.Count);
            paper.y+=1;paper.height=64;
            ref readonly var p=ref UI.P;
            float cx=paper.x+62,cy=paper.center.y;
            UI.Fill(paper,new Color(0,0,0,.24f));
            Line(paper.x+124,paper.y+9,1,46,p.Rule);
            float extent=0;Vector2 min=Vector2.zero,max=Vector2.zero;
            for(int i=1;i<size;i++)
            {
                var off=D.DiagramOffset(i,form,gap);
                var pt=new Vector2(off.x,-off.z);min=Vector2.Min(pt,min);max=Vector2.Max(pt,max);
                extent=Mathf.Max(extent,(max.y-min.y)/41,(max.x-min.x)/96);
            }
            float factor=Mathf.Min(space?.52f:.85f,1/Mathf.Max(.001f,extent));
            var origin=new Vector2(cx,cy)-(min+max)*(.5f*factor);
            for(int i=0;i<size;i++)
            {
                Vector3 off=D.DiagramOffset(i,form,gap);
                float x=Mathf.Round(origin.x+off.x*factor),y=Mathf.Round(origin.y-off.z*factor);
                var ink=i==0?p.Key:p.Text;
                if(i==0){Line(x-1,y-9,2,3,ink);Line(x-3,y-7,6,2,ink);Line(x-5,y-4,10,9,ink);}
                else UI.Edge(new Rect(x-4,y-4,8,9),ink,1.4f);
                Line(x-2,y+2,4,1,p.Ink);
            }
            bool preview=form!=D.ShapeIndex||gap!=D.GapIndex||!D.Linked;
            Label(paper.x+136,cy-11,149,preview?"Preview":"In formation",p.Dim,12);
            Label(paper.x+136,cy+10,89,D.ShapeLabel(form),p.Text,14,true);
            Label(paper.xMax-64,cy+10,53,D.GapLabel(gap),p.Key,13,true,TextAnchor.MiddleRight);
        }
    }
}
