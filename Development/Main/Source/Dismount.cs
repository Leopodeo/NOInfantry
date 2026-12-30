using UnityEngine;

namespace NOInfantry.Squads
{
    // Only the cabin view owns this input. Leave the tactical map, flight
    // controls, spectator, crew stations and roster free of door commands.
    internal static class VcsDismount
    {
        internal const CursorFlags Flag=(CursorFlags)(1<<22);
        internal static bool Pointer {get; private set;}
        internal static bool InSeat=>VcsView.Active&&VcsView.Seated&&!VcsVehicle.Active&&!Vcs.Roster&&
            !DynamicMap.mapMaximized&&VcsJourney.Aboard&&!VcsView.InMenu&&!VcsTransport.Menu;
        // A single set of labels for the quick-action strip and the physical
        // controls. Raising the handset must never change the order itself.
        internal readonly struct Legend
        {
            internal readonly string MainKey,MainAction,OtherKey,OtherAction,RouteKey;
            internal readonly bool MainLive,OtherLive,Ready,Pad;
            internal Legend(bool pad)
            {
                Pad=pad;
                bool direct=VcsJourney.Direct,human=VcsJourney.OtherPilot,rest=VcsJourney.AtRest;
                bool rope=!direct&&Split;
                Ready=VcsJourney.Ready;
                MainLive=Ready||!direct&&(!human||rest||VcsJourney.AircraftSeat);
                OtherLive=direct||rope||DynamicMap.i;
                MainKey=pad?"Hold X":"E";
                MainAction=Ready?(VcsJourney.Phase=="READY TO ROPE"?"Fast rope":"Dismount"):
                    direct?(VcsJourney.Alert?"Exit blocked":"Stand by"):
                    human?(VcsJourney.AircraftSeat?rest?"Open doors":"Ask to land":rest?"Dismount":"Wait for stop"):
                    rest?"Open doors":VcsJourney.AircraftSeat?"Land nearby":"Stop and open";
                string zone=pad?"D-pad up":VcsInterface.KeyText;
                OtherKey=direct?(pad?"B":"Backspace"):rope?(pad?"LT + Hold X":"Shift + E"):zone;
                OtherAction=direct?"Cancel stop":rope?"Fast rope":!OtherLive?"No map":
                    pad||VcsDismount.Pointer?human?"Ask for drop-off":"Set drop-off":"Destination";
                RouteKey=rope&&DynamicMap.i?zone:"";
            }
        }
        internal static float Scale=>Mathf.Max(.5f,Mathf.Min(Screen.width/1280f,Screen.height/800f));
        internal static Vector2 Cursor=>new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y)/Scale;
        internal static bool Split=>VcsJourney.Direct||VcsJourney.RopeOption;
        internal static Rect Area(bool second)=>VcsPassengerTerminal.ProjectedKey(second?1:0);
        internal static void UpdatePointer()
        {
            bool seated=InSeat&&!VcsCommand.Busy;
            bool want=seated&&!VcsView.Blocked&&(Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt));
            if(want!=Pointer)
            {
                CursorManager.SetFlag(Flag,want);
                Pointer=want;
            }
            if(Pointer)VcsPassengerTerminal.Tick(VcsView.Camera);
            else VcsPassengerTerminal.Hide();
        }
        internal static void Close()
        {
            if(Pointer)CursorManager.SetFlag(Flag,false);
            Pointer=false;
            VcsPassengerTerminal.Clear();
        }
        internal static void Inputs()
        {
            if(!InSeat)return;
            int key=Pointer&&Input.GetMouseButtonDown(0)?VcsPassengerTerminal.Pointed():-1;
            if(VcsJourney.Direct&&(Input.GetKeyDown(KeyCode.Backspace)||VcsPad.Back||key==1))
            {
                VcsPassengerTerminal.Press(1);
                VcsJourney.Door(cancel:true);return;
            }
            if(key==1)
            {
                VcsPassengerTerminal.Press(1);
                if(Split)VcsJourney.Door(true);
                else if(DynamicMap.i)
                {
                    VcsJourney.OpenDropMap(0);
                }
                return;
            }
            if(key==0)
            {
                VcsPassengerTerminal.Press(0);
                if(VcsJourney.OtherPilot)VcsOrders.Use(VcsLink.Local);
                else VcsJourney.Door();
                return;
            }
            if(!Input.GetKeyDown(KeyCode.E)&&!VcsPad.InteractDown)return;
            bool rope=!VcsJourney.Direct&&Split&&(Input.GetKey(KeyCode.LeftShift)||
                Input.GetKey(KeyCode.RightShift)||VcsPad.InteractDown&&VcsPad.Aim);
            VcsPassengerTerminal.Press(rope?1:0);
            if(rope)VcsJourney.Door(true);
            else VcsOrders.Use(VcsLink.Local);
        }
    }
}
