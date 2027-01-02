using System;
using UnityEngine;
using UI=NOInfantry.Squads.VcsInterface;

namespace NOInfantry.Squads
{
    internal static partial class VcsCommand
    {
        const int Visible=9;
        const float Rail=202,FlyWidth=295,Step=26,Top=29;
        static readonly string[] headings={"Orders","Platoon","Controls"};
        static readonly GUIStyle face=new GUIStyle{
            alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip,wordWrap=false,richText=false,padding=new RectOffset()};
        static readonly GUIContent copy=new GUIContent();
        static bool expanded;
        static int hovering=-1,inspecting=-1;
        static float entered,inspected;
        static float Scale=>Mathf.Max(.60f,Mathf.Min(Screen.width/1050f,Screen.height/900f));
        static float X=>Mathf.Round(Screen.width*.034f/Scale);
        static float Y=>Mathf.Round(Screen.height*.105f/Scale);
        static Vector2 Mouse=>new(Input.mousePosition.x/Scale-X,(Screen.height-Input.mousePosition.y)/Scale-Y);
        static bool CanReturn=>sheet==Sheet.Actions&&(team||vehicle);
        static bool WithPlan=>sheet==Sheet.Platoon&&rosterCount>0&&items.Count<=6&&
            (section==rosterCount+1||section==rosterCount+2||section==0&&VcsDeployment.Linked);
        static float RowHeight=>sheet==Sheet.Platoon?32:Step;
        static float ListHeight=>Top+groups.Count*RowHeight+(CanReturn?Step+3:0)+2;
        static float FlyTop=>Mathf.Min(Top+section*RowHeight,Screen.height/Scale-Y-Step*Visible-74);
        static float FlyHeight=>Mathf.Clamp(items.Count,1,Visible)*Step+4+(WithPlan?66:0);
        static Rect Primary=>new(0,0,Rail,ListHeight);
        static Rect Secondary=>new(Rail,FlyTop-2,FlyWidth,FlyHeight);
        static Rect ReleaseRect=>new(0,Top+groups.Count*RowHeight+3,Rail,Step);
        static Rect UpMore=>new(Rail+FlyWidth-21,FlyTop,21,Step);
        static Rect DownMore=>new(Rail+FlyWidth-21,FlyTop+(Visible-1)*Step,21,Step);
        static Rect Category(int i)=>new(0,Top+i*RowHeight,Rail,RowHeight);
        static Rect Row(int i)=>new(Rail+1,FlyTop+(i-scroll)*Step,FlyWidth-(items.Count>Visible?23:2),Step);
        static Rect Tab(int i)=>new(i==0?0:i==1?61:126,0,i==0?61:i==1?65:76,Top-2);
        static void Line(float x,float y,float a,float b,Color c)=>UI.Fill(new Rect(x,y,a,b),c);
        static void Label(float x,float y,float w,string value,Color color,int size=13,bool bold=false,
            TextAnchor align=TextAnchor.MiddleLeft,float height=22)
        {
            if(string.IsNullOrEmpty(value)||w<1)return;
            GUI.color=Color.white;
            face.font=UI.ListFace;
            face.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            face.fontSize=size;face.alignment=align;face.normal.textColor=color;
            copy.text=value;
            while(face.fontSize>11&&face.CalcSize(copy).x>w)face.fontSize--;
            GUI.Label(new Rect(x,y-height*.5f,w,height),copy,face);
        }
        // Open a side list only on deliberate hover/click, never on a drag
        // through a neighbouring category en route to an action.
        static void AimMenu(Vector2 at)
        {
            int hit=-1;
            for(int i=0;i<groups.Count;i++)if(Category(i).Contains(at)){hit=i;break;}
            if(hovering!=hit){hovering=hit;entered=Time.unscaledTime;}
            if(hit>=0&&Time.unscaledTime-entered>=(expanded?.19f:.12f)&&(!expanded||section!=hit))
            {SelectGroup(hit,true);leftFocus=true;}
        }
        static void Display()
        {
            var cursor=Mouse;ref readonly var p=ref UI.P;
            var panel=Primary;
            var focus=expanded?Secondary:Rect.zero;
            if(team&&VcsJourney.Aboard&&!vehicle)
            {
                // Compact handset edge while seated. The trip page carries the full controls.
                UI.Edge(new Rect(-3,-3,panel.width+6,panel.height+6),new Color32(32,34,32,220),3);
            }
            Line(1,2,panel.width,panel.height,new Color(0,0,0,.24f));
            UI.Surface(panel,.97f);
            Line(0,0,Rail,Top-2,new Color(1,1,1,.065f));
            for(int i=0;i<3;i++)
            {
                var r=Tab(i);
                bool selected=i==(int)sheet,over=!keyboard&&r.Contains(cursor);
                if(over)Line(r.x,0,r.width,r.height,new Color(1,1,1,.09f));
                if(selected)Line(r.x+5,r.yMax-2,r.width-10,2,p.Key);
                Label(r.x+1,r.center.y-1,r.width-2,headings[i],selected?p.Key:over?p.Text:p.Dim,13,selected,TextAnchor.MiddleCenter);
            }
            string hint=null;int target=-1;
            for(int i=0;i<groups.Count;i++)
            {
                var r=Category(i);var item=groups[i];
                bool selected=section==i&&expanded,over=keyboard?leftFocus&&!returnFocus&&section==i:r.Contains(cursor);
                if(over||selected)UI.Fill(r,over?new Color(1,1,1,.16f):p.Select);
                var ink=selected?p.Key:p.Text;
                bool sub=item.Detail!=null;
                float mid=r.center.y-(sub?7:0);
                bool shortcut=!string.IsNullOrEmpty(item.Key);
                Label(10,mid,shortcut?112:168,item.Label,ink,sub?12:14,sub||selected);
                if(shortcut)Label(123,mid,55,item.Key,selected?p.Key:p.Dim,12,false,TextAnchor.MiddleRight);
                if(sub)Label(10,mid+14,175,item.Detail,p.Dim,12);
                Label(Rail-21,r.center.y-1,15,"›",ink,18,false,TextAnchor.MiddleCenter);
            }
            if(CanReturn)
            {
                var r=ReleaseRect;
                bool over=keyboard?returnFocus:r.Contains(cursor);
                Line(8,r.y-2,Rail-16,1,p.Rule);
                if(over)UI.Fill(r,new Color(1,1,1,.13f));
                Label(10,r.center.y,150,"Return to AI",over?p.Signal:p.Dim,13);
            }
            if(!expanded||groups.Count==0){inspecting=-1;return;}
            Line(focus.x+2,focus.y+2,focus.width,focus.height,new Color(0,0,0,.24f));
            UI.Surface(focus,.99f,true);
            Line(focus.x,focus.y,1,focus.height,p.Rule);
            int top=Math.Min(items.Count,scroll+Visible);
            for(int i=scroll;i<top;i++)
            {
                var r=Row(i);var item=items[i];bool button=item.Run!=null;
                bool over=keyboard?!leftFocus&&i==highlight:r.Contains(cursor);
                bool locked=!button&&item.Help?.Length>0&&sheet!=Sheet.Display;
                if(over){target=section*100+i;hint=item.Help;}
                if(over&&(button||locked||keyboard))
                {
                    UI.Fill(r,new Color(1,1,1,.14f));
                    if(keyboard)Line(r.x,r.y+2,2,r.height-4,locked?p.Signal:p.Key);
                }
                if(item.On)Line(r.x+3,r.center.y-6,2,12,p.Key);
                var ink=locked?p.Dim:item.On||over&&button?p.Key:p.Text;
                float extra=string.IsNullOrEmpty(item.Key)?0:Mathf.Clamp(item.Key.Length*7+6,30,121);
                Label(r.x+11,r.center.y,r.width-extra-27,item.Label,ink,14,item.On);
                if(extra>0)Label(r.xMax-10-extra,r.center.y,extra,item.Key,locked?p.Signal:button?p.Dim:p.Key,12,false,TextAnchor.MiddleRight);
            }
            if(items.Count>Visible)
            {
                float track=Step*(Visible-2),bar=track*Visible/items.Count;
                Line(focus.xMax-11,FlyTop+Step,1,track,p.Rule);
                Line(focus.xMax-12,FlyTop+Step+scroll*(track-bar)/(items.Count-Visible),3,bar,p.Key);
                Label(UpMore.x,UpMore.center.y,21,"▲",scroll>0?p.Key:p.Line,11,false,TextAnchor.MiddleCenter);
                Label(DownMore.x,DownMore.center.y,21,"▼",top<items.Count?p.Key:p.Line,11,false,TextAnchor.MiddleCenter);
            }
            if(items.Count==0)Label(focus.x+10,FlyTop+13,FlyWidth-18,advice,p.Dim);
            if(WithPlan)FormationPlan();
            if(inspecting!=target){inspecting=target;inspected=Time.unscaledTime;}
            if(string.IsNullOrWhiteSpace(hint)||Time.unscaledTime-inspected<.65f)return;
            // Help is available on demand, including the actual reason a command is disabled.
            face.wordWrap=true;face.fontStyle=FontStyle.Normal;face.fontSize=13;
            copy.text=hint;
            float space=Mathf.Clamp(face.CalcHeight(copy,FlyWidth-20)+10,27,64);
            UI.Fill(new Rect(focus.x,focus.yMax+3,FlyWidth,space),p.Ink);
            Label(focus.x+10,focus.yMax+3+space/2,FlyWidth-20,hint,p.Text,13,false,TextAnchor.MiddleLeft,space);
            face.wordWrap=false;
        }
        static void PointBanner(float width,float height)
        {
            float x=width/2-249,y=height-80;
            UI.Fill(new Rect(x,y,498,28),UI.P.Ink);
            Label(x+9,y+14,169,zoneRequest!=0?"CHECKING LZ":place,UI.P.Key,13,true);
            Label(x+172,y+14,315,zoneRequest!=0?"Waiting for crew     RMB   Close":"Click   Place     Drag   Pan     RMB   Cancel",UI.P.Text,13,false,TextAnchor.MiddleRight);
        }
        internal static void Draw()
        {
            if(!Open&&!Marking)return;
            var old=GUI.matrix;var tint=GUI.color;int depth=GUI.depth;
            try
            {
                GUI.depth=-75;
                float s=Scale;
                var origin=Open?new Vector3(Mathf.Round(X*s),Mathf.Round(Y*s),0):Vector3.zero;
                GUI.matrix=Matrix4x4.TRS(origin,Quaternion.identity,new Vector3(s,s,1));
                if(Open)Display();else if(ChoosingInsertion)DrawInsertion();else PointBanner(Screen.width/s,Screen.height/s);
            }
            finally{GUI.matrix=old;GUI.color=tint;GUI.depth=depth;}
        }
    }
}
