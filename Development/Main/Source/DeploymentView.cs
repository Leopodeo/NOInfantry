using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        static readonly List<SavedAirbase> bases=new();
        static readonly List<Item> types=new();
        static int selected,first,seat,carrier,tab;
        static bool single;
        static GameObject shield;
        static float blockOpen;
        const int Visible=9;
        static string[] tabs={"ALL","LINE","FIRE","SUPPORT","RECON","ARMOUR"};
        static string[] labels={"ALPHA","BRAVO","CHARLIE","DELTA"};
        static bool AtHangar=>menu&&menu.gameObject.activeInHierarchy;
        static bool OnMap=>DynamicMap.mapMaximized&&DynamicMap.i;
        static bool Launcher=>!Open&&!VcsCommand.Busy&&(OnMap||AtHangar)&&!Vcs.Roster&&!VcsVehicle.Active&&
            !GameplayUI.GameIsPaused&&!NativeInfantryPage.TextEntryFocused&&MissionManager.IsRunning;
        static Rect OpenButton=>AtHangar?new Rect(Screen.width/VcsDismount.Scale*.5f-102,72,204,36):new Rect(25,94,189,34);
        [HarmonyPostfix,HarmonyPatch(typeof(AircraftSelectionMenu),"Initialize")]
        static void Remember(AircraftSelectionMenu __instance)=>Attach(__instance);

        static void SetTab(int next)
        {
            tab=(next+tabs.Length)%tabs.Length;
            first=selected=seat=carrier=0;single=false;
            types.Clear();
            for(int i=0;i<Catalog.Specs.Length&&i<255;i++)
            {
                string key=Catalog.Specs[i].Key;
                if(key.StartsWith("SOLO_",StringComparison.Ordinal))continue;
                int section=key switch{
                    "MORTAR" or "GROUND_MORTAR" or "AT_SQUAD" or "MG_TEAM" or "MANPADS" or "PARA_AA" or "PARA_AT" or "PARA_CANNON120" or "CANNON120" or Crockett.Key or VcsRecoilless.TeamKey=>2,
                    "PARA_SUPPLY" or "SUPPLY_TEAM" or "ENGINEER" or "CREWMEN" or "SAR_TEAM"=>3,
                    "RECON" or "CSAR_SF" or "FIELD_SPOTTER" or "SNIPER_TEAM" or "DRONE_TEAM" or "GREEN_LIGHT" or VcsFpv.Key or VcsFpv.WingKey=>4,_=>1};
                if(tab==0||section==tab)types.Add(new Item{Team=(byte)i});
            }
            if(tab==0||tab==2)
            {
                int trained=Array.FindIndex(Catalog.Specs,s=>FieldEmplacements.Crew(s));
                if(trained>=0&&trained<255)
                {
                    for(byte slot=PositionFirst;slot<=PositionLast;slot++)
                    {
                        var position=new Item{Team=(byte)trained,Seat=2,Carrier=slot};
                        if(!position.Valid())continue;
                        types.Add(position);
                    }
                }
            }
            if(tab==0||tab==5)ListVehicles();
            if(types.Count>0){seat=types[0].Seat;carrier=types[0].Carrier;}
            if(types.Count==0&&tab!=0)SetTab(0);
        }
        static void Select(int i)
        {
            selected=Mathf.Clamp(i,0,types.Count-1);
            first=Mathf.Clamp(first,Mathf.Max(0,selected-Visible+1),selected);
            seat=types[selected].Seat;carrier=types[selected].Carrier;single=false;status=null;
        }
        static string SeatName(TeamSpec spec,int i)=>SeatName(spec,i,carrier,single);
        static string SeatName(TeamSpec spec,int i,int carrier,bool single)
        {
            if(carrier>=PositionFirst&&carrier<=PositionLast&&FieldEmplacements.Crew(spec))
            {
                int slot=spec.Members.Length-i-1;
                return slot==0?"Gunner":slot>=FieldWeapon.CrewRequirement(FieldKindFor(carrier))?"Security":
                    slot==1?"Loader":"Assistant";
            }
            if(spec.Key==Crockett.Key&&!single)return i==0?"Launcher":i==1?"Observer":"Security";
            if(FpvSquad.Supports(spec.Key)&&!single)return i==0?"Pilot":i==1?"Security":"MANPADS";
            if(spec.Key==VcsRecoilless.TeamKey&&i==0&&!single)return "VR-96";
            var role=spec.Members[i];
            if(role==Role.Sniper)return spec.Key=="SNIPER_TEAM"||single?"20 mm AMR":"Marksman";
            if(role==Role.Mortar&&!single&&(spec.Key=="CANNON120"||spec.Key=="PARA_CANNON120"))return "120 mm gunner";
            return VcsHud.RoleName(role);
        }
        static void CycleBase(int step)
        {
            if(bases.Count==0)return;
            site=bases[(bases.IndexOf(site)+step+bases.Count)%bases.Count];status=null;
        }
        static Item Choice=>AssignLift(new Item{Team=types[selected].Team,Seat=(byte)seat,Carrier=(byte)carrier,Solo=single,
            Type=carrier==AirLift?airChoice:null,Seats=carrier==AirLift?availableSeats:0},cart,cart.Count);
        internal static void Show(Player p)
        {
            if(!CanBuy(p)){Vcs.Notify("Park the aircraft or enter spectator view");return;}
            if(!Catalog.Ready||!MissionManager.IsRunning||MissionManager.CurrentMission?.airbases==null)return;
            bool resume=AtHangar&&SameHangar(menu)&&types.Count>0;
            bases.Clear();
            foreach(var b in MissionManager.CurrentMission.airbases)if(Available(b,p))bases.Add(b);
            if(bases.Count==0){Vcs.Notify("No friendly land airbase available");return;}
            if(AtHangar)
            {
                var field=F.Get<Airbase>(menu,"airbase");
                site=bases.Find(b=>b.Airbase==field);
                if(site==null){Vcs.Notify("Select a friendly land airbase for infantry");return;}
            }
            else if(OnMap&&DynamicMap.i.TryGetCursorCoordinates(out var mouse))
                site=bases.OrderBy(b=>(b.Center-mouse).sqrMagnitude).First();
            if(!bases.Contains(site))site=bases[0];
            if(NetworkManagerNuclearOption.i.Server.Active)points=Wallet(p).Points();
            if(!resume){SetTab(0);cart.Clear();join=true;directive=default;draft=default;editRow=0;}
            SetEditor(Editor.None);
            compact=false;flightTab=false;
            status=null;
            Vcs.Roster=false;VcsFirePanel.Close();VcsPad.Reset();Open=true;
            CursorManager.SetFlag(Flag,true);
            if(AtHangar&&hangar!=null&&hangar.Valid)
            {
                hangar.Set(true);VcsAudio.Cue(2);return;
            }
            ShieldDeployment();
        }
        static void ShieldDeployment()
        {
            // Tactical map shortcut only. The native selector has its own page.
            shield=new GameObject("VCS / deployment input",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            var canvas=shield.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32000;
            var blocker=new GameObject("Block underlying menu",typeof(RectTransform),typeof(Image));
            var rect=blocker.GetComponent<RectTransform>();rect.SetParent(shield.transform,false);
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.sizeDelta=Vector2.zero;rect.anchoredPosition=Vector2.zero;
            blocker.GetComponent<Image>().color=Color.clear;
            VcsAudio.Cue(2);
        }
        static void Close()
        {
            if(placing)EndPlacement();
            if(Open)CursorManager.SetFlag(Flag,false);
            if(hangar!=null&&hangar.Active)hangar.Set(false);
            if(shield){shield.SetActive(false);UnityEngine.Object.Destroy(shield);}
            Open=false;compact=flightTab=placing=trackerOnly=false;blockOpen=Time.unscaledTime+.25f;
            editor=Editor.None;editControls.Clear();
        }
        static void ToggleSolo()
        {
            if(Choice.Armor||Choice.Position)return;
            single=!single;
            if(!Choice.Valid())carrier=0;
            if(single&&!Choice.Valid()){single=false;status="Install matching infantry profiles for individual deployment";}
            else status=null;
        }
        static void Add()
        {
            if(!Choice.Valid()){status="Transport too small or profile unavailable";return;}
            if(Choice.Fly&&cart.Any(item=>item.Fly)){status="One team per aircraft pickup";return;}
            if(cart.Count==Limit){status="Four elements maximum. Remove one to edit";return;}
            cart.Add(Choice);status=null;VcsAudio.Cue(2);
        }
        static void RemoveLast(){if(cart.Count>0)RemoveAt(cart.Count-1);}
        static void Transport(int delta)
        {
            if(Choice.Armor){CycleChassis(delta);return;}
            if(Choice.Position)
            {
                for(int n=0;n<=PositionLast-PositionFirst;n++)
                {
                    carrier+=delta;
                    if(carrier>PositionLast)carrier=PositionFirst;
                    if(carrier<PositionFirst)carrier=PositionLast;
                    if(Choice.Valid())
                    {
                        // Each mount has its own row. Preserve the selected crew
                        // member when cycling between mounts from the detail view.
                        int keep=seat;
                        int index=types.FindIndex(x=>x.Position&&x.Carrier==carrier);
                        if(index>=0){Select(index);seat=keep;}
                        status=null;return;
                    }
                }
                return;
            }
            CycleRide(delta);
        }
        internal static bool Commands()
        {
            bool key=Input.GetKeyDown(KeyCode.I);
            bool click=Input.GetMouseButtonDown(0);
            if(!Application.isFocused||GameplayUI.GameIsPaused)return Open;
            if(!Open)
            {
                if(!Launcher||Time.unscaledTime<blockOpen||VcsLink.Pending||enterId!=0||pending!=0)return false;
                if(!(key||VcsPad.NextDown&&(!OnMap||!VcsVehicle.Selected())||!AtHangar&&click&&OpenButton.Contains(VcsDismount.Cursor)))return false;
                if(GameManager.GetLocalPlayer<Player>(out var player))Show(player);
                return true;
            }
            if(placing){PlacementInput();return true;}
            if(editor!=Editor.None)
            {
                if(!GameManager.GetLocalPlayer<Player>(out var user)||!user||!user.HQ)Close();
                else EditorInput(user);
                return true;
            }
            if(key||Input.GetKeyDown(KeyCode.Backspace)||Input.GetKeyDown(KeyCode.Escape)||VcsPad.Back){Close();return true;}
            if(pending!=0)return true;
            if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ){Close();return true;}
            // Air support has its own catalogue and remains usable without any
            // ground chassis or infantry rows selected.
            if(compact){CompactInput(p);return true;}
            if(types.Count==0){Close();return true;}
            bool prevSeat=Input.GetKeyDown(KeyCode.LeftArrow)||VcsPad.Aim&&VcsPad.Left;
            bool nextSeat=Input.GetKeyDown(KeyCode.RightArrow)||VcsPad.Aim&&VcsPad.Right;
            if(!VcsPad.Aim&&VcsPad.Left)SetTab(tab-1);
            if(Input.GetKeyDown(KeyCode.Tab)||!VcsPad.Aim&&VcsPad.Right)SetTab(tab+1);
            if(Choice.Armor)
            {
                if(prevSeat||nextSeat)Transport(prevSeat?-1:1);
            }
            else
            {
                if(prevSeat||nextSeat)
                {
                    int count=Catalog.Specs[Choice.Team].Members.Length;
                    seat=(seat+(prevSeat?-1:1)+count)%count;
                    status=null;
                }
                if(Input.GetKeyDown(KeyCode.Home)||VcsPad.Aim&&VcsPad.NextDown)ToggleSolo();
            }
            if(Input.GetKeyDown(KeyCode.End)||VcsPad.Aim&&VcsPad.Confirm)join=!join;
            if(Input.GetKeyDown(KeyCode.UpArrow)||VcsPad.Up||Input.mouseScrollDelta.y>0)Select(selected-1);
            if(Input.GetKeyDown(KeyCode.DownArrow)||VcsPad.Down||Input.mouseScrollDelta.y<0)Select(selected+1);
            if(!Embedded&&Input.GetKeyDown(KeyCode.LeftBracket))CycleBase(-1);
            if(!Embedded&&(Input.GetKeyDown(KeyCode.RightBracket)||VcsPad.ReloadDown))CycleBase(1);
            if(Input.GetKeyDown(KeyCode.R)||!VcsPad.Aim&&VcsPad.NextDown)Transport(1);
            if(Input.GetKeyDown(KeyCode.Space)||!VcsPad.Aim&&VcsPad.Confirm)Add();
            if(Input.GetKeyDown(KeyCode.Delete)||VcsPad.InteractDown)RemoveLast();
            if(Input.GetKeyDown(KeyCode.Return)||VcsPad.FireDown)Send();
            if(click&&!Embedded)Layout(p,true);
            return true;
        }
        internal static void Draw()
        {
            if(OnMap)
            {
                if(placing&&scratch.Set)VcsTransport.DeliveryPin(scratch.Site,"Current LZ");
                else if(!Open&&!VcsCommand.Busy&&CurrentTicket is Ticket active&&
                    (!active.Joined||!VcsJourney.Tracking&&!VcsCommand.ChoosingInsertion))
                    VcsTransport.DeliveryPin(active.Plan.Site,active.Support?"Air support":active.Joined?(active.Airborne?"Your LZ":"Destination"):"Reinforce");
            }
            if(Embedded||AtHangar&&!Open||!Open&&!Launcher)return;
            if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ)return;
            var save=GUI.matrix;var tint=GUI.color;int depth=GUI.depth;
            float scale=VcsDismount.Scale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));GUI.depth=-80;
            try
            {
                if(Open)
                {
                    if(placing)PlacementOverlay();
                    else if(editor!=Editor.None)EditorLayout(p,false);
                    else if(compact)CompactLayout(p,false);
                    else if(types.Count>0)Layout(p,false);
                }
                else if(CanBuy(p))Button(OpenButton,VcsPad.Last&&(!OnMap||!VcsVehicle.Selected())?"Y    GROUND FORCES":"I    GROUND FORCES",AtHangar,false);
            }
            finally{GUI.color=tint;GUI.matrix=save;GUI.depth=depth;}
        }

        static Color Glass=>VcsInterface.P.Ink;
        static Color Band=>VcsInterface.P.Row;
        static Color Border=>VcsInterface.P.Rule;
        static Color Hover=>Color.Lerp(Band,Heading,.115f);
        static Color Wash(Color c,float alpha){c.a=alpha;return c;}
        static Color Heading=>VcsInterface.P.Text;
        static Color Faint=>VcsInterface.P.Dim;
        static Color Sea=>VcsInterface.P.Key;
        static Color Mark=>VcsInterface.P.Signal;
        static GUIStyle font;
        static readonly GUIContent captionText=new();
        static void Fill(Rect r,Color color){GUI.color=color;GUI.DrawTexture(r,Texture2D.whiteTexture);}
        static void Caption(Rect r,string value,Color color,int size=14,bool strong=false,TextAnchor anchor=TextAnchor.MiddleLeft)
        {
            if(string.IsNullOrEmpty(value))return;
            if(font==null)font=new GUIStyle(GUI.skin.label){padding=new RectOffset(),wordWrap=false,clipping=TextClipping.Clip,richText=false};
            font.font=VcsInterface.ListFace;
            font.fontSize=size;font.alignment=anchor;font.fontStyle=strong?FontStyle.Bold:FontStyle.Normal;font.normal.textColor=color;
            captionText.text=value;
            if(size>11&&value.Length*size*.75f>r.width)
            {
                float width=font.CalcSize(captionText).x;
                if(width>r.width)font.fontSize=Mathf.Max(11,Mathf.FloorToInt(size*r.width/width));
            }
            GUI.color=Color.white;GUI.Label(r,captionText,font);
        }
        static bool Button(Rect r,string label,bool active,bool input,bool enabled=true)
        {
            bool over=r.Contains(VcsDismount.Cursor);
            if(input)return over&&enabled;
            Fill(r,enabled&&active?VcsInterface.P.Select:enabled&&over?Hover:Band);
            Caption(r,label,!enabled?Faint:active?Sea:Heading,13,true,TextAnchor.MiddleCenter);
            return false;
        }
        static string DeployHint(Player player,int cost)
        {
            if(!string.IsNullOrEmpty(status))return status;
            if(!Available(site,player))return "Choose an available friendly airbase";
            if(cost>points)return "Formation exceeds the balance by "+(cost-points)+" DP";
            if(!directive.Set&&UnattendedFlight(cart,join))return "Choose an LZ for your AI transport before dispatch";
            return null;
        }
        static void Layout(Player player,bool input)
        {
            float w=Screen.width/VcsDismount.Scale,h=Screen.height/VcsDismount.Scale;
            float x=(w-1116)/2,y=(h-680)/2;
            Rect R(float a,float b,float c,float d)=>new Rect(x+a,y+b,c,d);
            bool B(float a,float b,float c,float d,string label,bool active=false,bool enable=true)=>Button(R(a,b,c,d),label,active,input,enable);
            void T(float a,float b,float c,string t,Color col,int size=14,bool bold=false)
            {if(!input)Caption(R(a,b,c,26),t,col,size,bold);}
            if(!input)
            {
                Fill(new Rect(0,0,w,h),Wash(Glass,170f/255));
                Fill(R(0,0,1116,680),Wash(Glass,247f/255));Fill(R(0,0,1116,3),Sea);
                Fill(R(0,70,1116,1),Border);Fill(R(406,146,1,451),Border);Fill(R(778,146,1,451),Border);Fill(R(0,607,1116,1),Border);
            }
            T(26,11,330,"GROUND FORCES",Heading,23,true);
            T(27,36,365,"DEPLOYMENT    /    "+(player.HQ.faction?player.HQ.faction.name.ToUpperInvariant():"FRIENDLY"),Sea,12,true);
            if(B(415,18,35,34,"<")){CycleBase(-1);return;}
            T(464,22,272,site.DisplayName??site.UniqueName,Heading,16,true);
            if(B(737,18,35,34,">")){CycleBase(1);return;}
            T(805,9,180,"RANK  "+player.PlayerRank+"    /    "+points+" DP",Sea,17,true);
            T(805,34,190,"+1 DP each 90 s",Faint,12);
            if(B(1001,18,89,34,"CLOSE")){Close();return;}
            for(int t=0;t<tabs.Length;t++)if(B(26+178*t,88,168,34,tabs[t],t==tab)){SetTab(t);return;}
            T(26,141,230,"AVAILABLE UNITS",Faint,12,true);
            T(308,141,74,$"{selected+1} / {types.Count}",Sea,12,true);
            var pick=Choice;
            var spec=pick.Armor?null:Catalog.Specs[pick.Team];
            for(int i=first;i<Math.Min(types.Count,first+Visible);i++)
            {
                float row=174+(i-first)*46;
                var area=R(25,row,361,42);bool over=area.Contains(VcsDismount.Cursor);
                if(input&&over){Select(i);return;}
                if(input)continue;
                var option=types[i];bool hot=i==selected;
                Fill(area,hot?VcsInterface.P.Select:over?Hover:Band);
                if(hot)Fill(R(25,row,3,42),Sea);
                var art=option.Symbol;
                if(art&&art.texture){GUI.color=hot?Sea:Faint;GUI.DrawTexture(R(36,row+6,30,30),art.texture,ScaleMode.ScaleToFit);}
                T(80,row+8,246,option.RowName,hot?Sea:Heading,14,hot);
                T(341,row+8,42,option.Badge,Faint,13);
            }
            T(429,141,336,"STARTING POSITION",Faint,12,true);
            T(429,176,335,pick.Name,Heading,17,true);
            if(spec!=null)
            {
                if(pick.Position)T(429,216,324,"GUN CREW    /    "+FieldWeapon.CrewRequirement(pick.GunType)+" ON MOUNT",Sea,14,true);
                else
                {
                    if(B(428,212,159,33,"FULL TEAM",!single)){if(single)ToggleSolo();return;}
                    if(B(595,212,158,33,"ONE SOLDIER",single)){if(!single)ToggleSolo();return;}
                }
                for(int i=0;i<spec.Members.Length;i++)
                {
                    int col=i/6,r=i%6;
                    float a=428+166*col,b=258+36*r;
                    string role=SeatName(spec,i);
                    
                    if(B(a,b,159,32,(i+1).ToString("00")+"    "+role,i==seat)){seat=i;return;}
                }
                // The sixth rider occupies the original hint position.
                if(!single&&spec.Members.Length==6&&Motorbikes.Is(spec))
                    T(597,441,156,"E    Mount     R    Ignition",Sea,12,true);
                else if(!single&&(FpvSquad.Supports(spec.Key)||spec.Key=="DRONE_TEAM"||Motorbikes.Is(spec)))
                    T(429,441,324,Motorbikes.Is(spec)?"E    Mount        R    Ignition":spec.Key=="DRONE_TEAM"?"UAS key    Receiver      Enter    Launch":"UAS key    Goggles      LMB    Launch",Sea,12,true);
                T(429,478,324,pick.Air?"AIR   /   "+pick.Seats+" SEATS   /   "+(pick.Fare==0?"SHARE "+labels[pick.Flight]:"+"+LiftPrice+" DP"):pick.Position?"EMPLACEMENT    /    R":"TRANSPORT    /    GROUND + AIR    /    R",Faint,12,true);
                if(B(428,509,44,33,"<")){Transport(-1);return;}
                T(487,512,203,CarrierName(player),Heading,14,true);
                if(B(709,509,44,33,">")){Transport(1);return;}
            }
            else
            {
                T(429,243,310,pick.Group.Station.ToUpperInvariant(),Sea,16,true);
                T(429,279,326,pick.Group.Task,Heading,13);
                T(429,312,326,pick.Group.Guide,Faint,12);
                T(429,380,324,"CHASSIS    /    LEFT OR RIGHT",Faint,12,true);
                if(B(428,414,39,36,"<")){Transport(-1);return;}
                T(473,416,230,pick.Name,Heading,14,true);
                if(B(714,414,39,36,">")){Transport(1);return;}
                T(429,483,325,VcsSettings.SeatLabel+"    Cycle stations      F    Console",Faint);
            }
            int cost=cart.Sum(z=>z.Cost(player.PlayerRank));
            if(B(429,554,324,37,"+    ADD ELEMENT     /     "+pick.Cost(player.PlayerRank)+" DP",true,cart.Count<Limit&&pick.Valid())){Add();return;}
            T(801,141,120,"FORMATION   "+cart.Count+"/4",Faint,12,true);
            if(B(920,138,170,28,"Planner & presets")){SetEditor(Editor.Formation);return;}
            for(int i=0;i<Limit;i++)
            {
                float r=174+i*77;bool filled=i<cart.Count;
                if(!input)Fill(R(800,r,290,70),Band);
                T(813,r+4,100,labels[i]+(filled?i==0&&join?"  /  YOU":"  /  AI":""),filled?Sea:Faint,12,true);
                if(!filled){T(813,r+30,245,"Available",Faint);continue;}
                var entry=cart[i];
                if(entry.Issued)T(919,r+3,132,"CHUTES ISSUED",Sea,11,true);
                else if(entry.CanPack&&B(919,r,132,22,entry.Chutes?"CHUTES ½ AMMO":"+ CHUTES",entry.Chutes)){ToggleChutes(i);return;}
                T(813,r+24,235,entry.Solo?Catalog.Specs[entry.Index].Name:entry.Name,Heading,14,true);
                T(813,r+44,242,RideLabel(entry)+"    /    "+entry.Cost(player.PlayerRank)+" DP",Faint,12);
                if(B(1054,r+12,26,40,"×")){RemoveAt(i);return;}
            }
            if(B(800,490,141,36,"JOIN ALPHA",join))join=true;
            if(B(949,490,141,36,"AI ONLY",!join))join=false;
            T(801,535,115,"TOTAL   "+cost+" DP",cost<=points?Sea:Mark,14,true);
            T(923,535,167,shapeNames[(int)draft.Layout]+"   "+gaps[draft.Gap]+" m",Faint,13,true);
            if(B(800,567,137,32,directive.Set?"EDIT LZ":"SET LZ",directive.Set)){PickOrders();return;}
            if(B(942,567,148,32,DirectiveLabel,directive.Set)){CycleDirective();return;}
            string feedback=DeployHint(player,cost);
            T(27,621,730,feedback??(VcsPad.Last?VcsPad.Aim?"Left / Right    Seat       Y    Solo       A    Join or delegate":"D-pad    Browse     A    Add     Y    Transport     RT    Deploy     LT    More":
                "Tab   Category        Wheel   Unit        Left / Right   "+(pick.Armor?"Chassis":"Seat")+"        I   Close"),feedback==null?Faint:Mark,14);
            if(B(26,647,142,27,"Mechanized")){QuickDraft(player,false);return;}
            if(B(174,647,122,27,"Airborne")){QuickDraft(player,true);return;}
            T(308,647,452,"Quick picks replace the draft. Deploy to spend points.",Faint,12);
            if(B(800,622,290,42,pending!=0?"REQUESTED":"DEPLOY    /    ENTER",true,
               pending==0&&cart.Count>0&&cost<=points&&Available(site,player)))Send();
        }
    }
}
