using UnityEngine;
using UI=NOInfantry.Squads.VcsInterface;

namespace NOInfantry.Squads
{
    internal static partial class VcsCommand
    {
        static readonly byte[] insertionModes={VcsJourney.Ground,VcsJourney.Fast,VcsJourney.Guided,VcsJourney.Halo,VcsJourney.Straight};
        static readonly string[] insertionNames={"Ground","Fast rope","HAHO","HALO","Airdrop"};
        static readonly string[] insertionDetails={"Land and disembark","Descend from a low hover","High opening  /  steerable",
            "Low opening  /  steerable","Straight parachutes"};
        static readonly string[] insertionBlocks=new string[insertionModes.Length];
        static int insertionRow=-1;
        static float insertionRefresh;
        static readonly string[] profileNames={"Auto","Straight","J-hook","Tight hook","Flare","Low level","Confined","Rolling"};
        static readonly string[] profileDescriptions={"Adapt to the landing site","Brake along the inbound course",
            "Wide turn into the LZ","Late, tighter turn","Pitch up on final","Follow terrain on approach",
            "Stop above the LZ, then descend","Ground only  /  clear strip"};
        static readonly RotorStyle[] profiles=new RotorStyle[8];
        static int profileCount;
        static bool pickingStyle;
        static RotorStyle arrivalStyle;
        static int PinRows=>pickingStyle?profileCount:insertionModes.Length+(profileCount>0?2:1);
        static void BuildProfiles()
        {
            profileCount=0;pickingStyle=false;arrivalStyle=RotorStyle.Auto;
            var a=VcsJourney.ApproachAircraft;
            if(!a||insertionBlocks[0]!=null&&insertionBlocks[1]!=null)return;
            bool light=AIAircraftPolicy.LightRotor(a);
            for(int i=0;i<profileNames.Length;i++)
            {
                var choice=(RotorStyle)i;
                if((choice==RotorStyle.Hook||choice==RotorStyle.Tight)&&!light)continue;
                if(choice==RotorStyle.Rolling&&(insertionBlocks[0]!=null||!AIAircraftPolicy.RollCapable(a)))continue;
                profiles[profileCount++]=choice;
            }
        }
        internal static bool SetApproach(RotorStyle style)
        {
            if(!ChoosingInsertion||!Current())return false;
            for(int i=0;i<profileCount;i++)
            {
                if(profiles[i]!=style)continue;
                arrivalStyle=style;pickingStyle=false;insertionRow=-1;
                return true;
            }
            return false;
        }
        static bool BlockedRow(int i)
        {
            if(pickingStyle)return false;
            i-=profileCount>0?1:0;
            return i>=0&&i<insertionModes.Length&&insertionBlocks[i]!=null;
        }
        internal static bool ChoosingInsertion=>mark==Mark.Insertion;
        internal static GlobalPosition InsertionPoint {get;private set;}
        static Vector2 PinMouse=>new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y)/Scale;
        static bool pinOnRight;
        static uint zoneRequest;
        static float zoneDeadline;
        static string zoneRefusal;
        static void RetryZone(string why)
        {
            zoneRequest=0;
            mark=Mark.Drop;
            mapTap=default;insertionRow=-1;
            readyFrame=Time.frameCount+1;
            Guard();
            zoneRefusal=why;
            Vcs.Notify(why);
        }
        internal static void AwaitZone(uint id)
        {
            // Arm before Send. A listen server can answer on this call stack.
            zoneRequest=id;zoneDeadline=Time.unscaledTime+5f;
            mark=Mark.Drop;mapTap=default;Guard();
        }
        internal static void ZoneReceipt(MapOrderReceipt.Result result)
        {
            if(zoneRequest==0||zoneRequest!=result.Id||mark!=Mark.Drop)return;
            zoneRequest=0;
            if(!Current()||!VcsJourney.Aboard||!DynamicMap.mapMaximized)return;
            if(result.Accepted>0)EndMark(true);
            else RetryZone(string.IsNullOrEmpty(result.Text)?"LZ unavailable. Pick another point.":result.Text);
        }
        static bool UsablePoint(GlobalPosition point)
        {
            if(!VcsJourney.AircraftSeat||AircraftLandingZones.Surface(point,out _))return true;
            RetryZone("Choose a point on land.");VcsAudio.Cue(3);return false;
        }
        static Rect InsertionPanel
        {
            get
            {
                float height=76+PinRows*36;
                float width=Screen.width/Scale;
                float left=Mathf.Clamp(width*.5f+(pinOnRight?-429:54),6,Mathf.Max(6,width-381));
                return new Rect(Mathf.Round(left),Mathf.Round((Screen.height/Scale-height)*.5f),375,height);
            }
        }
        static Rect ChoiceRect(Rect panel,int i)=>new Rect(panel.x+5,panel.y+39+i*36,panel.width-10,35);
        static void UseSavedZone()
        {
            var zone=CommandLandingZones.Active;
            if(zone==null){Vcs.Notify("Saved landing zone unavailable.");return;}
            VcsJourney.OpenDropMap(0);
            ChooseInsertion(zone.Point);
        }
        static void RefreshInsertion()
        {
            // Orders may be planned while on the ground. Only the actual
            // release is height-gated, including for a human pilot.
            insertionDetails[2]="High opening  /  "+Mathf.CeilToInt(Transport.MinimumJumpHeight(2))+" m AGL min";
            insertionDetails[3]="Low opening  /  "+Mathf.CeilToInt(Transport.MinimumJumpHeight(1))+" m AGL min";
            insertionDetails[4]="Straight chute  /  "+Transport.JumpFloor+" m AGL min";
            for(int i=0;i<insertionModes.Length;i++)insertionBlocks[i]=VcsJourney.InsertionBlock(insertionModes[i]);
            insertionRefresh=Time.unscaledTime+.4f;
        }
        internal static void ChooseInsertion(GlobalPosition point)
        {
            if(mark!=Mark.Drop||!Current()||!VcsJourney.Aboard)return;
            if(!UsablePoint(point))return;
            // Do not keep a refusal for the previous pin above a new one.
            if(zoneRefusal!=null&&ReferenceEquals(Vcs.Notice,zoneRefusal))Vcs.Until=0;
            zoneRefusal=null;
            InsertionPoint=point;
            pinOnRight=Input.mousePosition.x>Screen.width*.5f;
            mark=Mark.Insertion;
            insertionRow=-1;keyboard=false;previousPointer=PinMouse;
            readyFrame=Time.frameCount+1;
            Guard();BlockWorld(true);
            RefreshInsertion();BuildProfiles();VcsAudio.Cue(2);
        }
        static void InsertionInput()
        {
            if(!VcsJourney.Aboard||VcsJourney.Direct){EndMark(false);return;}
            if(Time.unscaledTime>=insertionRefresh)RefreshInsertion();
            if(awaitUp||Time.frameCount<readyFrame)return;
            bool hit=Input.GetMouseButtonDown(0);
            var cursor=PinMouse;
            if(hit||(cursor-previousPointer).sqrMagnitude>1)
            {
                previousPointer=cursor;keyboard=false;insertionRow=-1;
                var panel=InsertionPanel;
                for(int i=0;i<PinRows;i++)
                    if(ChoiceRect(panel,i).Contains(cursor)){insertionRow=i;break;}
            }
            int d=Press(KeyCode.UpArrow)||VcsPad.Up||Input.mouseScrollDelta.y>0?-1:
                Press(KeyCode.DownArrow)||VcsPad.Down||Input.mouseScrollDelta.y<0?1:0;
            if(d!=0)
            {
                keyboard=true;
                int count=PinRows;
                if(insertionRow<0&&d<0)insertionRow=0;
                do insertionRow=(insertionRow+d+count)%count;
                while(BlockedRow(insertionRow));
            }
            if(insertionRow<0||!(hit||VcsPad.Confirm||Press(KeyCode.Return)||Press(KeyCode.KeypadEnter)))return;
            if(pickingStyle)
            {
                if(SetApproach(profiles[insertionRow]))VcsAudio.Cue(2);
                return;
            }
            if(profileCount>0&&insertionRow==0)
            {
                pickingStyle=true;insertionRow=-1;VcsAudio.Cue(2);
                return;
            }
            int row=insertionRow-(profileCount>0?1:0);
            if(row==insertionModes.Length)
            {
                mark=Mark.Drop;
                readyFrame=Time.frameCount+1;Guard();VcsAudio.Cue(2);
                return;
            }
            if(ConfirmInsertion(row))VcsAudio.Cue(2);
        }
        internal static bool ConfirmInsertion(int row)
        {
            if(!ChoosingInsertion||!Current()||!DynamicMap.mapMaximized||row<0||row>=insertionModes.Length)return false;
            var preference=row>=2||row==1&&arrivalStyle==RotorStyle.Rolling?RotorStyle.Auto:arrivalStyle;
            return VcsJourney.SendInsertion(InsertionPoint,insertionModes[row],true,preference);
        }
        static void DrawInsertion()
        {
            var panel=InsertionPanel;
            ref readonly var p=ref UI.P;
            UI.Surface(panel,.98f);
            float x=panel.x+15;
            Label(x,panel.y+19,190,pickingStyle?"AI APPROACH":"SELECT INSERTION",p.Key,15,true);
            Label(x+190,panel.y+19,155,pickingStyle?"LANDING / ROPE":VcsJourney.OtherPilot?"PILOT REQUEST":"DESTINATION   2 / 2",p.Dim,12,false,TextAnchor.MiddleRight);
            Line(x,panel.y+36,345,1,p.Line);
            for(int row=0;row<PinRows;row++)
            {
                var rect=ChoiceRect(panel,row);
                bool focus=row==insertionRow;
                if(pickingStyle||profileCount>0&&row==0)
                {
                    int id=(int)(pickingStyle?profiles[row]:arrivalStyle);
                    bool on=pickingStyle&&profiles[row]==arrivalStyle;
                    if(focus||on)UI.Fill(rect,p.Select);
                    if(focus||on)Line(rect.x,rect.y+4,2,27,p.Key);
                    Label(x,rect.center.y,103,pickingStyle?profileNames[id]:"Approach",p.Key,15,true);
                    Label(x+108,rect.center.y,236,pickingStyle?profileDescriptions[id]:profileNames[id]+"    >",
                        p.Text,13,false,TextAnchor.MiddleRight);
                    continue;
                }
                int i=row-(profileCount>0?1:0);
                bool back=i==insertionModes.Length;
                string block=back?null:insertionBlocks[i];
                if(focus&&block==null){UI.Fill(rect,p.Select);Line(rect.x,rect.y+4,2,27,p.Key);}
                Label(x,rect.center.y,103,back?"Change pin":insertionNames[i],block!=null?p.Dim:focus?p.Key:p.Text,15,focus||!back);
                string info=back?"Return to map":block??(i==0&&VcsJourney.OtherPilot?"Request a stop from the pilot":
                    i==1&&arrivalStyle==RotorStyle.Rolling?"Hover  /  Auto approach":
                    i==0&&!VcsJourney.AircraftSeat?"Stop and disembark":insertionDetails[i]);
                Label(x+108,rect.center.y,236,info,block!=null&&focus?p.Signal:block!=null||back?p.Dim:p.Text,13,false,TextAnchor.MiddleRight);
            }
            Line(x,panel.yMax-35,345,1,p.Line);
            Label(x,panel.yMax-18,345,pickingStyle?"Pilot adapts to terrain and clearance":keyboard?"Enter   Send        Esc   Cancel":"Select to send       Right click to cancel",p.Dim,13);
        }
    }
}
