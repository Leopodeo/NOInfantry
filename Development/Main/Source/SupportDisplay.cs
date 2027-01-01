using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsRecon
    {
        static GUIStyle face;
        const float Width=490f;
        static float Scale=>Mathf.Min(Mathf.Max(.72f,Mathf.Min(Screen.width/1050f,Screen.height/900f)),
            Mathf.Min(Screen.width/(Width+40f),Screen.height/488f));
        static float DeskLeft=>Mathf.Round(Screen.width*.034f/Scale);
        static float DeskTop=>Mathf.Round(Screen.height*.105f/Scale);
        static int Rows=>Mathf.Max(1,Mathf.Min(Visible,flights.Count));
        static float Footer=>98+Rows*43;
        static Rect Cell(float x,float y,float width,float height)=>new Rect(DeskLeft+x,DeskTop+y,width,height);
        static Rect RowCell(int i)=>Cell(3,95+(i-first)*43,Width-6,42);
        static Rect WeaponCell(int i)=>Cell(266,95+(i-first)*43,Width-269,42);
        static Rect AutoCell=>Cell(4,51,Width-8,34);
        static Rect SubmitCell=>Cell(Width-188,Footer+29,181,31);
        static Rect CancelCell=>Cell(7,Footer+29,96,31);
        static Rect CloseCell=>Cell(Width-38,0,38,38);
        static Vector2 PointerPos=>new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y)/Scale;
        static string Distance(float m)=>m<1000f?$"{m:0} m":$"{m/1000f:0.0} km";
        static void Box(Rect r,Color color)=>VcsInterface.Fill(r,color);
        static void Label(Rect r,string value,Color color,int size=14,bool bold=false,TextAnchor align=TextAnchor.MiddleLeft)
        {
            if(string.IsNullOrEmpty(value))return;
            face??=new GUIStyle{padding=new RectOffset(),wordWrap=false,clipping=TextClipping.Clip,richText=false};
            face.font=VcsInterface.ListFace;face.alignment=align;face.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            face.fontSize=size;face.normal.textColor=color;GUI.color=Color.white;
            GUI.Label(r,value,face);
        }
        static void PointerDesk()
        {
            var mouse=PointerPos;
            if(CloseCell.Contains(mouse)||CancelCell.Contains(mouse)){CloseDesk();return;}
            if(SubmitCell.Contains(mouse)){if(SelectedCount>0)Submit();return;}
            if(AutoCell.Contains(mouse)){Auto();return;}
            for(int i=first;i<first+Rows&&i<flights.Count;i++)
            {
                if(!RowCell(i).Contains(mouse))continue;
                focus=i;
                var cell=WeaponCell(i);
                if(cell.Contains(mouse))SelectStore(i,mouse.x<cell.x+33?-1:1);
                else Toggle(i);
                return;
            }
        }
        static void DrawFlights()
        {
            var p=VcsInterface.P;
            var mouse=PointerPos;
            int n=SelectedCount;
            Box(Cell(0,0,Width,Footer+68),p.Ink);
            Box(Cell(0,0,3,44),p.Key);
            Label(Cell(15,0,180,44),"AIR SUPPORT",p.Text,17,true);
            Label(Cell(152,0,Width-193,44),subject,p.Key,13,false,TextAnchor.MiddleRight);
            Label(CloseCell,"×",CloseCell.Contains(mouse)?p.Key:p.Dim,20,false,TextAnchor.MiddleCenter);
            Box(AutoCell,AutoCell.Contains(mouse)||focus==-1?p.Select:p.Row);
            Label(Cell(15,51,223,34),"Automatic   /   nearest AI",p.Text,14,true);
            Label(Cell(242,51,Width-257,34),n==0&&!lostFlight?"N    Request":"Use AI instead",p.Key,13,false,TextAnchor.MiddleRight);
            if(flights.Count==0)
            {
                Label(RowCell(0),ready?"No aircraft available for ground support":"Checking friendly aircraft…",p.Dim,14,false,TextAnchor.MiddleCenter);
            }
            for(int i=first;i<first+Rows&&i<flights.Count;i++)
            {
                var r=flights[i];var rect=RowCell(i);
                float y=rect.y;
                if(rect.Contains(mouse)||focus==i)Box(rect,p.Select);
                else if(r.Checked)Box(rect,p.Row);
                if(r.Checked)Box(new Rect(rect.x,y,2,42),p.Key);
                Label(new Rect(rect.x+9,y,23,42),r.Checked?"■":"□",r.Checked?p.Key:p.Dim,15,true);
                Label(new Rect(rect.x+34,y+1,223,22),r.Name,p.Text,14,true);
                Label(new Rect(rect.x+34,y+21,223,19),r.Who,r.Crew!=0?p.Signal:p.Dim,12);
                var w=WeaponCell(i);
                bool hit=w.Contains(mouse);
                if(hit)Box(w,p.Row);
                Label(new Rect(w.x,y,30,42),"‹",p.Key,19,false,TextAnchor.MiddleCenter);
                Label(new Rect(w.x+27,y,167,42),Short(r.Stores[r.Store].Label,22),r.Store==0?p.Dim:p.Key,13,false,TextAnchor.MiddleCenter);
                Label(new Rect(w.xMax-30,y,30,42),"›",p.Key,19,false,TextAnchor.MiddleCenter);
                Box(new Rect(rect.x+7,y+42,rect.width-14,1),p.Rule);
            }
            if(flights.Count>Visible)
                Box(Cell(Width-2,95+Visible*43f*first/flights.Count,2,Visible*43f*Visible/flights.Count),p.Key);
            bool warning=!string.IsNullOrEmpty(issue)&&Time.unscaledTime<warningUntil;
            Label(Cell(13,Footer,Width-26,26),warning?issue:focus>=0&&focus<flights.Count?
                "Space   Select aircraft     /     ←  Weapon  →     /     N   Send":
                "Select up to six aircraft    /    ‹  Weapon  ›    /    Pilots can decline",
                warning?p.Signal:p.Dim,12);
            Label(CancelCell,"Back",CancelCell.Contains(mouse)?p.Key:p.Text,14,false,TextAnchor.MiddleCenter);
            if(flights.Count>Visible)
                Label(Cell(100,Footer+29,184,31),(first+1)+"–"+(first+Rows)+" of "+flights.Count+"   /   Scroll",p.Dim,12,false,TextAnchor.MiddleCenter);
            var button=SubmitCell;
            Box(button,n>0&&(button.Contains(mouse)||focus==flights.Count)?p.Select:p.Row);
            Label(button,n==0?"Select aircraft":"Send to "+n+"    [N]",n>0?p.Key:p.Dim,14,n>0,TextAnchor.MiddleCenter);
        }
        internal static void DrawDesk()
        {
            if(!DeskOpen&&(!SupportBrief.Embedded||!SupportBrief.Visible))return;
            if(VcsDeath.Blocked||VcsView.InMenu||VcsCommand.Open||VcsTransport.Menu||VcsDeployment.Open)return;
            if(!DeskOpen)
            {
                var p=VcsInterface.P;
                SupportBrief.Present(Scale,VcsInterface.ListFace,p.Ink,p.Text,p.Dim,p.Key,p.Signal,p.Rule);
                return;
            }
            var original=GUI.matrix;var tint=GUI.color;
            try
            {
                GUI.matrix=Matrix4x4.Scale(new Vector3(Scale,Scale,1f));
                DrawFlights();
            }
            finally{GUI.matrix=original;GUI.color=tint;}
        }
    }
}
