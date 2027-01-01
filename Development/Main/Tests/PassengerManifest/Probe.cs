using System;
using System.Collections.Generic;
using Mathf=MathUI;
using VcsAudio=PassengerProbe;
using Vcs=PassengerProbe;
using VcsLink=PassengerProbe;
using VcsVehicle=PassengerProbe;
using Input=PassengerProbe;
using Time=PassengerProbe;
using Screen=PassengerProbe;
using VcsDismount=PassengerProbe;
using NativeInfantryPage=PassengerProbe;

struct Rect(float left,float top,float width,float height)
{
    public float x=left,y=top,xMax=left+width,yMax=top+height;
    internal bool Contains((float x,float y) p)=>p.x>=x&&p.y>=y&&p.x<xMax&&p.y<yMax;
}
static class MathUI
{
    public static float Round(float x)=>MathF.Round(x);
    public static int FloorToInt(float x)=>(int)Math.Floor(x);
    public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b);
    public static int Max(int a,int b)=>Math.Max(a,b);
    public static float Max(float a,float b)=>Math.Max(a,b);
    public static int Min(int a,int b)=>Math.Min(a,b);
    public static float Min(float a,float b)=>Math.Min(a,b);
}
public static class PassengerProbe
{
    internal class Row {internal bool Matches(Row x)=>this==x;}
    static readonly List<Row> rows=new();
    class Unit { public static implicit operator bool(Unit u)=>u!=null; }
    class GroundVehicle:Unit{}
    static Unit Carrier=new Unit();
    static Row joined;
    static int Count=>rows.Count;
    static int selected,frameCount,checks;
    static bool Pending,down,held,up,blocked,ShowList=true;
    static int width=1920,height=1080;
    static float Scale=>Math.Min(width/1280f,height/800f);
    static (float x,float y) Cursor,mouseScrollDelta,mousePosition;
    static bool BlocksScreenPoint((float,float) p)=>blocked;
    static bool GetMouseButton(int n)=>held;
    static bool GetMouseButtonDown(int n)=>down;
    static bool GetMouseButtonUp(int n)=>up;
    static void Cue(int id){}
    static void Notify(string message){}
    static void Take()=>joined=rows[selected];
    static Action onScan;
    static void Scan(){onScan?.Invoke();onScan=null;}
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);checks++;}
    static void Click(float x,float y)
    {
        Cursor=(x,y);
        frameCount++;down=held=true;up=false;
        Check(!MapSelectionAllowed()&&!PickPassenger(),"map got mouse-down");
        frameCount++;down=false;Cursor=(0,0);
        Check(!PickPassenger()&&!MapSelectionAllowed(),"map got drag");
        frameCount++;held=false;up=true;
        Check(!PickPassenger()&&!MapSelectionAllowed(),"map got mouse-up");
        frameCount++;up=false;
        Check(PickPassenger()&&MapSelectionAllowed(),"map input remained blocked");
    }
    public static string Run()
    {
        foreach(var resolution in new[]{(1280,720),(1920,1080),(3440,1440)})
        {
            (width,height)=resolution;
            foreach(var u in new Unit[]{new GroundVehicle(),new Unit()})
            {
                Carrier=u;rows.Clear();
                for(int n=1;n<=64;n++)
                {
                    rows.Add(new Row());
                    for(selected=0;selected<n;selected++)
                    {
                        var r=Window;
                        Check(FirstRow>=0&&FirstRow+Visible<=n&&selected>=FirstRow&&selected<FirstRow+Visible,"viewport");
                        Check(r.y>0&&r.yMax<=height/Scale-(u is GroundVehicle?182:68),"overlap");
                        var expected=rows[selected];joined=null;
                        float y=r.y+Head+(selected-FirstRow)*Step+1;
                        Click(r.x+1,y);
                        Check(joined==null&&rows[selected]==expected,"selection also submitted");
                        Click(r.xMax-1,y);
                        Check(joined==expected,"incorrect action");
                    }
                }
            }
        }
        selected=0;var rect=Window;
        Click(rect.xMax-44,rect.yMax-1);Check(selected==Count-1,"left arrow");
        Click(rect.xMax-3,rect.yMax-1);Check(selected==0,"right arrow");
        var target=rows[1];onScan=()=>rows.RemoveAt(0);
        Click(rect.xMax-1,rect.y+Head+Step);Check(joined==target,"row moved");
        joined=null;onScan=()=>rows.RemoveAt(0);
        Click(rect.xMax-1,rect.y+Head);Check(joined==null,"row withdrawn");
        Pending=true;Click(rect.xMax-1,rect.y+Head);Check(joined==null,"duplicate submission");
        Check(ShortLabel(" A\n<b> ",10)=="A ‹b›"&&ShortLabel("AA🚁c",4)=="AA…","name escaping");
        return "PASS   "+checks+" passenger map assertions with simulated carrier, clock and input";
    }
    // Run.ps1 inserts the actual layout, cycling, labels and pointer handlers here.
}
