#Requires -Version 7.0
# Offline only. Run the production list, clock, label layout and Q action
# routing with fake receipt sources. No Unity rendering or network simulation.
$ErrorActionPreference='Stop'
$strip=Get-Content -Raw -LiteralPath "$PSScriptRoot/../Source/MissionStrip.cs"
$menu=Get-Content -Raw -LiteralPath "$PSScriptRoot/../Source/MissionOrders.cs"
$probe=@'
namespace UnityEngine
{
    struct Color {}
    enum TextAnchor {MiddleLeft, MiddleRight}
    static class Time {public static float unscaledTime=1;public static int frameCount=1;}
    static class Mathf
    {
        public static float Clamp(float x,float min,float max)=>System.Math.Clamp(x,min,max);
        public static int Clamp(int x,int min,int max)=>System.Math.Clamp(x,min,max);
        public static float Max(float x,float y)=>System.Math.Max(x,y);
        public static int Max(int x,int y)=>System.Math.Max(x,y);
        public static int Min(int x,int y)=>System.Math.Min(x,y);
        public static int FloorToInt(float x)=>(int)System.Math.Floor(x);
    }
}
namespace NOInfantry.Squads
{
    using UnityEngine;
    enum SquadMode { Ground }
    enum TacticalTask { CancelEvac }
    class Squad { public SquadMode Mode=SquadMode.Ground;public uint AircraftId=9;
        public static implicit operator bool(Squad s)=>s!=null; }
    static class VcsLink { public static Squad Local=new();public static bool Pending=false; }
    static class VcsTactical { public static bool Open=false;public static void FromMenu(Squad s,TacticalTask t){} }
    static class VcsPad { public static bool Wheel=false; }
    static class VcsSquadTactics { public static Squad Find(Squad s)=>s; }
    static class VcsMedicalEvac { public static bool CanCancel(Squad s)=>true; }
    static class VcsDismount { public static float Scale=1; }
    static class VcsInterface { public static string KeyText="Q"; }
    static class VcsManifest { public static string ShortLabel(string text,int limit)=>text!=null&&text.Length>limit?text.Substring(0,limit-1)+"…":text??""; }
    static class VcsDeployment { public static void OpenReinforcements(){} }
    static class Vcs { public static string notice="";public static void Notify(string msg)=>notice=msg; }
    static class DynamicMap { public static bool mapMaximized=false,i=true; }
    static class VcsRecon
    {
        public static uint MissionOrder=7;public static bool SupportActive=true;
        public static void CancelSupport()=>SupportActive=false;
    }
    static class VcsTransport
    {
        public static int ReturnCount=0,ReturningCount=0,Recalls=0;
        public static bool CargoActive=true,SeparateNotice=false;
        public static float ReservedNoticeBottom=194;
        public static string Destination="Zone",CargoProgress="1/2";
        public static uint MissionCargo=10;
        public static void ReportMissions(Squad s) {}
        public static bool CanRecallCargo(RowData m)=>m.ticket==MissionCargo&&CargoActive;
        public static bool CanInspectMission(RowData m)=>false;
        public static void InspectMission(RowData m){}
        public static void RequestRecall()=>Recalls++;
        public static bool Fleet;
        public static void OpenReturns()=>Fleet=true;
    }
    static partial class VcsHud
    {
        public static int films=0;
        public static float top,bottom;
        public static readonly List<string> labels=new();
        static Color Bright=>default;static Color Soft=>default;static Color Mint=>default;static Color Amber=>default;
        static float TypeWidth(string v,int p)=>v.Length*7;
        static void Box(float x,float y,float a,float b,Color c){}
        static void ShadeUnder(float x,float y,float w,float h,float a){films++;top=y;bottom=y+h;}
        static void RideCaption(float x,float y,float w,string value,Color color,int size,
            TextAnchor align=TextAnchor.MiddleLeft,bool bold=true)
        {
            if(y<top||y>bottom||w<=0)throw new System.Exception("Label outside mission strip");
            labels.Add(value);
        }
    }
    static partial class VcsCommand
    {
        static Squad team=VcsLink.Local;static string advice;
        static int section=1,highlight,scroll,hovering,inspecting;static bool ignoreHover,expanded=true,leftFocus=false;
        static readonly List<string> groups=new();
        static readonly Dictionary<string,System.Action> items=new();
        static void Key(string k,string value)=>items[value]=null;
        static void Add(string name,string key,string text,System.Action run,bool keep=false)=>items[name]=run;
        static void Group(string name,string key,string text)=>groups.Add(name);
        static void Map(){}static string CargoPoint(string v)=>v;
        public static void Refresh(){groups.Clear();groups.Add("Squad");items.Clear();MissionPage();}
        public static bool Has(string name)=>groups.Contains(name)||items.ContainsKey(name);
        public static bool Closed=>!expanded&&leftFocus;
        public static void Select(string key){items[key].Invoke();Refresh();}
        public static int Touch()=>section+highlight+scroll+hovering+inspecting+(ignoreHover?1:0)+(advice?.Length??0);
    }
    public static class MissionChecks
    {
        static int n;
        static void Check(bool ok,string name){if(!ok)throw new System.Exception(name);n++;}
        public static string Run()
        {
            MissionStrip.Clear();VcsCommand.Refresh();Check(!VcsCommand.Has("Missions")&&VcsCommand.Closed,"No click-through on expired Q");
            MissionStrip.Report("cargo","Cargo · Mercator","INBOUND","26 km",summary:"4× Grasshopper   ·   2× Supply pallet");
            var first=MissionStrip.Find("cargo");
            MissionStrip.Report("cargo","Cargo · Mercator","INBOUND","24 km",summary:first.summary);
            Check(MissionStrip.Current().Count==1&&MissionStrip.Live(first)&&first.detail=="24 km","Heartbeat");
            MissionStrip.Draw(1280,800);
            Check(VcsHud.films==1&&VcsHud.labels.Contains(first.summary),"Manifest");
            VcsCommand.Refresh();VcsCommand.Select("Cargo Delivery");
            Check(VcsCommand.Has("Back to missions")&&VcsCommand.Has("Recall cargo flight"),"Cargo actions");
            VcsCommand.Select("Recall cargo flight");VcsTransport.MissionCargo=11;
            MissionStrip.Report("cargo","Cargo · Ibis","PREPARING","30 km");
            VcsCommand.Select("Confirm recall");
            Check(!MissionStrip.Live(first)&&VcsTransport.Recalls==0&&Vcs.notice.Length>0,"Stale cancellation");
            VcsCommand.Select("Cargo Delivery");VcsCommand.Select("Recall cargo flight");VcsCommand.Select("Confirm recall");
            Check(VcsTransport.Recalls==1,"Matching cancellation");
            MissionStrip.Report("air","Ibis","SEARCHING","35 km");
            MissionStrip.Report("medical","MEDEVAC","BOARDING","Pickup",ticket:9);
            MissionStrip.Report("ride","Transport","RESERVED","Paid",ticket:31,deskOnly:true);
            MissionStrip.Report("reinforce","Reinforcements","MOVING","800 m");
            VcsInterface.KeyText="F4";VcsTransport.SeparateNotice=true;VcsHud.labels.Clear();
            MissionStrip.Draw(1280,800);
            Check(VcsHud.films==2&&VcsHud.labels[0]=="MEDEVAC"&&VcsHud.labels.Contains("F4   Missions"),"Priority and rebinding");
            Check(VcsHud.top>=VcsTransport.ReservedNoticeBottom-6&&!VcsHud.labels.Contains("RESERVED"),"Reservation clearance");
            Check(MissionStrip.HandlesPickup(true)&&!MissionStrip.HandlesPickup(false),"No duplicate pickup");
            Time.frameCount++;Check(!MissionStrip.HandlesPickup(true),"Specialist fallback");
            VcsLink.Local=new Squad();MissionStrip.Current();
            Check(MissionStrip.Find("ride")==null&&MissionStrip.Find("medical")==null,"Lease change");
            Time.unscaledTime+=8;Check(MissionStrip.Current().Count==0,"Expired tickets");
            VcsTransport.ReturnCount=2;VcsCommand.Refresh();
            Check(VcsCommand.Has("Missions")&&VcsCommand.Has("Purchased transports"),"Returns without active pickup");
            MissionStrip.Report("returns","Return · Ibis","RTB","1.9 km   Archer",summary:"$1.7 m refund on arrival",ticket:4);
            VcsTransport.ReturningCount=1;VcsCommand.Refresh();
            Check(!VcsCommand.Has("Transport returns")&&VcsCommand.Has("Purchased transports"),"One fleet link");
            VcsCommand.Select("Purchased transports");Check(VcsTransport.Fleet,"Open returns");
            var manifest="4× Grasshopper   ·   2× Supply pallet   ·   3× Recon drone";
            MissionStrip.Report("cargo","Cargo · Mercator","INBOUND","7.2 km",summary:manifest);
            Check(MissionStrip.Find("cargo").brief.EndsWith("…")&&MissionStrip.Find("cargo").summary==manifest,"HUD abbreviates only the copy");
            MissionStrip.Clear();Check(MissionStrip.Current().Count==0,"Mission clear");
            return "PASS   "+n+" offline mission list and Q routing checks";
        }
    }
}
'@
$sourceHeader='using RowData=NOInfantry.Squads.MissionStrip.Row;'
Add-Type -TypeDefinition ($sourceHeader+[Environment]::NewLine+$strip+[Environment]::NewLine+$menu.Replace($sourceHeader,'')+[Environment]::NewLine+$probe)
[NOInfantry.Squads.MissionChecks]::Run()
