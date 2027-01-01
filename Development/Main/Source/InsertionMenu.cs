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
        internal static bool ChoosingInsertion=>mark==Mark.Insertion;
        internal static GlobalPosition InsertionPoint {get;private set;}
        static Vector2 PinMouse=>new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y)/Scale;
        static bool pinOnRight;
        static Rect InsertionPanel=>new Rect(Mathf.Round(Screen.width/Scale*.5f+(pinOnRight?-429:54)),Mathf.Round(Screen.height/Scale*.5f-146),375,292);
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
            InsertionPoint=point;
            pinOnRight=Input.mousePosition.x>Screen.width*.5f;
            mark=Mark.Insertion;
            insertionRow=-1;keyboard=false;previousPointer=PinMouse;
            readyFrame=Time.frameCount+1;
            Guard();BlockWorld(true);
            RefreshInsertion();VcsAudio.Cue(2);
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
                for(int i=0;i<=insertionModes.Length;i++)
                    if(ChoiceRect(panel,i).Contains(cursor)){insertionRow=i;break;}
            }
            int d=Press(KeyCode.UpArrow)||VcsPad.Up||Input.mouseScrollDelta.y>0?-1:
                Press(KeyCode.DownArrow)||VcsPad.Down||Input.mouseScrollDelta.y<0?1:0;
            if(d!=0)
            {
                keyboard=true;
                int count=insertionModes.Length+1;
                if(insertionRow<0&&d<0)insertionRow=0;
                do insertionRow=(insertionRow+d+count)%count;
                while(insertionRow<insertionModes.Length&&insertionBlocks[insertionRow]!=null);
            }
            if(insertionRow<0||!(hit||VcsPad.Confirm||Press(KeyCode.Return)||Press(KeyCode.KeypadEnter)))return;
            if(insertionRow==insertionModes.Length)
            {
                mark=Mark.Drop;
                readyFrame=Time.frameCount+1;Guard();VcsAudio.Cue(2);
                return;
            }
            if(ConfirmInsertion(insertionRow))VcsAudio.Cue(2);
        }
        internal static bool ConfirmInsertion(int row)
        {
            if(!ChoosingInsertion||!Current()||!DynamicMap.mapMaximized||row<0||row>=insertionModes.Length)return false;
            if(!VcsJourney.SendInsertion(InsertionPoint,insertionModes[row]))return false;
            EndMark(true);
            return true;
        }
        static void DrawInsertion()
        {
            var panel=InsertionPanel;
            ref readonly var p=ref UI.P;
            UI.Surface(panel,.98f);
            float x=panel.x+15;
            Label(x,panel.y+19,190,"SELECT INSERTION",p.Key,15,true);
            Label(x+190,panel.y+19,155,VcsJourney.OtherPilot?"PILOT REQUEST":"DESTINATION   2 / 2",p.Dim,12,false,TextAnchor.MiddleRight);
            Line(x,panel.y+36,345,1,p.Line);
            for(int i=0;i<=insertionModes.Length;i++)
            {
                var rect=ChoiceRect(panel,i);
                bool back=i==insertionModes.Length,focus=i==insertionRow;
                string block=back?null:insertionBlocks[i];
                if(focus&&block==null){UI.Fill(rect,p.Select);Line(rect.x,rect.y+4,2,27,p.Key);}
                Label(x,rect.center.y,103,back?"Change pin":insertionNames[i],block!=null?p.Dim:focus?p.Key:p.Text,15,focus||!back);
                string info=back?"Return to map":block??(i==0&&VcsJourney.OtherPilot?"Request a stop from the pilot":
                    i==0&&!VcsJourney.AircraftSeat?"Stop and disembark":insertionDetails[i]);
                Label(x+108,rect.center.y,236,info,block!=null&&focus?p.Signal:block!=null||back?p.Dim:p.Text,13,false,TextAnchor.MiddleRight);
            }
            Line(x,panel.y+257,345,1,p.Line);
            Label(x,panel.y+274,345,keyboard?"Enter   Send        Esc   Cancel":"Select to send       Right click to cancel",p.Dim,13);
        }
    }
}
