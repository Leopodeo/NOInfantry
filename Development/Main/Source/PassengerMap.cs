using UnityEngine;
using HarmonyLib;

namespace NOInfantry.Squads
{
    internal static partial class VcsManifest
    {
        internal const float Head=43,Step=27,Foot=25,ActionWidth=119;
        internal const int VisibleRows=5;
        internal static int FirstRow=>Mathf.Clamp(selected-VisibleRows/2,0,Mathf.Max(0,Count-VisibleRows));
        internal static int Visible=>Mathf.Min(VisibleRows,Count);
        internal static Row At(int i)=>i>=0&&i<rows.Count?rows[i]:null;
        internal static bool ShowList=>DynamicMap.mapMaximized&&Current!=null&&
            !(Count==1&&Current.Live&&Current.Live==VcsLink.Local)&&
            !Vcs.Roster&&!VcsView.InMenu&&!VcsCommand.Busy&&!VcsDeployment.Open&&!VcsTransport.Menu&&!VcsScout.Open&&
            !NativeInfantryPage.HasActiveTool&&!NativeInfantryPage.TextEntryFocused&&!SquadCommandUI.IsOpen;
        internal static Rect Window
        {
            get
            {
                float sw=Screen.width/VcsDismount.Scale,sh=Screen.height/VcsDismount.Scale;
                float tall=Head+Step*Visible+Foot,wide=Mathf.Min(480,sw-32);
                // Ground carriers already have a separate crew-station prompt
                // 161 px above the bottom. Leave that action visible too.
                float gap=Carrier is GroundVehicle?183:69;
                return new Rect(Mathf.Round((sw-wide)*.5f),Mathf.Max(8,Mathf.Round(sh-tall-gap)),wide,tall);
            }
        }
        internal static void Select(int slot,bool join)
        {
            var before=At(slot);var carrier=Carrier;
            if(before==null||!carrier)return;
            Scan();
            if(!Carrier||Carrier!=carrier)return;
            int match=rows.FindIndex(row=>row.Matches(before));
            if(match<0){Vcs.Notify("That squad is no longer aboard.");return;}
            selected=match;
            if(!join){VcsAudio.Cue(2);return;}
            if(Pending||VcsLink.Pending||VcsVehicle.Pending){Vcs.Notify("Waiting for your previous request.");return;}
            Take();
        }

        static int captureFrame=-1;
        static bool captured;
        // Selection may also run on mouse-up, separately from MapControls.
        // Keep a passenger click away from icons underneath the manifest.
        [HarmonyPrefix,HarmonyPriority(Priority.First+120),HarmonyPatch(typeof(DynamicMap),"SelectFromMap")]
        static bool MapSelectionAllowed()=>captureFrame!=Time.frameCount&&
            !(captured&&(Input.GetMouseButton(0)||Input.GetMouseButtonUp(0)))&&
            !(Input.GetMouseButtonDown(0)&&ShowList&&Window.Contains(VcsDismount.Cursor));
        [HarmonyPrefix,HarmonyPriority(Priority.First+120),HarmonyPatch(typeof(DynamicMap),"MapControls")]
        static bool PickPassenger()
        {
            if(!Input.GetMouseButton(0)&&!Input.GetMouseButtonUp(0))captured=false;
            if(Input.GetMouseButtonDown(0))captured=false;
            if(captured||captureFrame==Time.frameCount)return false;
            if(!ShowList)return true;
            var cursor=VcsDismount.Cursor;
            var rect=Window;
            if(!rect.Contains(cursor)||NativeInfantryPage.BlocksScreenPoint(Input.mousePosition))return true;
            float wheel=Input.mouseScrollDelta.y;
            if(wheel!=0&&!Input.GetMouseButton(0)&&!Input.GetMouseButtonUp(0))
            {captureFrame=Time.frameCount;Cycle(wheel>0?-1:1);return false;}
            // A pan begun on the terrain must still receive its mouse up.
            if(!Input.GetMouseButtonDown(0))return true;
            captured=true;captureFrame=Time.frameCount;
            float y=cursor.y-rect.y-Head;
            if(y>=0&&y<Step*Visible)
                Select(FirstRow+Mathf.FloorToInt(y/Step),cursor.x>=rect.xMax-ActionWidth);
            else if(y>=0&&Count>1&&cursor.x>=rect.xMax-78)
                Cycle(cursor.x>=rect.xMax-39?1:-1);
            return false;
        }
    }

    internal static partial class VcsHud
    {
        static void PassengerMap()
        {
            var unit=VcsManifest.Carrier;
            if(!unit||!unit.definition)return;
            var r=VcsManifest.Window;
            var cursor=VcsDismount.Cursor;
            VcsInterface.Surface(r,.97f);
            float x=r.x+12,right=r.xMax-12,width=r.width-24;
            RideCaption(x,r.y+13,width-129,VcsManifest.VehicleName(unit),Bright,14);
            RideCaption(right-128,r.y+13,128,VcsManifest.Seats,Soft,12,TextAnchor.MiddleRight);
            RideCaption(x,r.y+31,width-105,VcsManifest.CrewName(unit),Soft,12,TextAnchor.MiddleLeft,false);
            RideCaption(right-100,r.y+31,100,VcsManifest.Number+" / "+VcsManifest.Count+" squads",Mint,12,TextAnchor.MiddleRight);
            int first=VcsManifest.FirstRow;
            for(int i=0;i<VcsManifest.Visible;i++)
            {
                var row=VcsManifest.At(first+i);
                float top=r.y+VcsManifest.Head+i*VcsManifest.Step,mid=top+13;
                bool hover=r.Contains(cursor)&&cursor.y>=top&&cursor.y<top+VcsManifest.Step;
                bool active=row==VcsManifest.Current;
                float left=r.xMax-VcsManifest.ActionWidth;
                if(active||hover)Box(r.x,top,r.width,VcsManifest.Step,active?FocusRow:Wash);
                if(active)Box(r.x,top,2,VcsManifest.Step,Mint);
                Box(x,top,width,1,Line);
                RideCaption(x,mid,24,(first+i+1).ToString("00"),active?Mint:Soft,12);
                RideCaption(x+32,mid,left-x-110,row.Name,Bright,13,TextAnchor.MiddleLeft,active);
                RideCaption(left-77,mid,66,row.Count+" aboard",Soft,12,TextAnchor.MiddleRight,false);
                bool enabled=row.Takeable&&!VcsLink.Pending&&!VcsVehicle.Pending&&!VcsManifest.Pending;
                if(hover&&cursor.x>=left&&enabled)Box(left,top+1,VcsManifest.ActionWidth,VcsManifest.Step-2,Line);
                Box(left,top+4,1,VcsManifest.Step-8,PanelEdge);
                bool linked=row.State==VcsManifest.Access.Occupied||row.State==VcsManifest.Access.Own;
                RideCaption(left+6,mid,VcsManifest.ActionWidth-16,row.Status+(enabled?"   ›":""),
                    enabled?Mint:linked?Bright:Soft,12,TextAnchor.MiddleRight);
            }
            Box(x,r.yMax-VcsManifest.Foot,width,1,Line);
            float bottom=r.yMax-12;
            RideCaption(x,bottom,width-88,ManifestKey()+"      "+(VcsPad.Last?"View":VcsInterface.KeyText+"  ›")+"   Roster",Mint,12);
            if(VcsManifest.Count>1)
            {
                for(int i=0;i<2;i++)
                {
                    float start=r.xMax-78+i*39;
                    if(new Rect(start,r.yMax-24,39,24).Contains(cursor))Box(start,r.yMax-24,39,24,FocusRow);
                    RideCaption(start,bottom,39,i==0?"←":"→",Bright,15,TextAnchor.MiddleCenter);
                }
            }
        }
    }
}
