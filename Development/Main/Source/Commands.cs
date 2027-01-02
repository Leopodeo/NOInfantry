using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    // One consumer owns the cursor. The simulation and command receipts keep running.
    [HarmonyPatch]
    internal static partial class VcsCommand
    {
        internal const CursorFlags Flag=(CursorFlags)(1<<30);
        internal enum Sheet { Actions, Platoon, Display, Returns }
        internal enum Mark { None, Drop, Move, Route, Formation, Append, Insertion, Cargo }
        static MapTap mapTap;
        internal static bool Open {get;private set;}
        internal static bool Marking=>mark!=Mark.None;
        internal static bool Busy=>Open||Marking||swallow>=Time.frameCount;
        static int swallow=-1,readyFrame;
        static bool awaitUp;
        static GameObject shield;
        static Squad team;
        static uint lease,carrier,goal,pointId;
        static int member;
        static Unit vehicle;
        static VehicleSeat station;
        static Mark mark;
        static bool resume,wasMap,keyboard;
        static Sheet sheet;
        static Player user;
        static float nextRefresh,opened;
        static int section,highlight,scroll;
        static bool leftFocus,returnFocus;
        static Vector2 previousPointer;
        static string place,title,subtitle,advice;
        static int rosterCount;
        static readonly int[] roster=new int[VcsDeployment.Limit];
        static readonly List<Item> groups=new(12),items=new(18);
        internal readonly struct Item
        {
            internal readonly string Label,Key,Help,Detail;
            internal readonly Action Run;
            internal readonly bool On,Stay;
            internal Item(string label,string key,string help,Action action,bool on=false,bool keep=false,string detail=null)
            {Label=label;Key=key;Help=help;Run=action;On=on;Stay=keep;Detail=detail;}
        }
        internal static void Add(string label,string key,string help,Action action,bool on=false,bool keep=false)
            =>items.Add(new Item(label,key,help,action,on,keep));
        static void Group(string label,string key,string help,Action action=null)
            =>groups.Add(new Item(label,key,help,action));
        static void Key(string key,string use,string detail="")=>Add(use,key,detail,null);
        static void Sound(bool opening)
        {
            if(!VcsSoundPack.Play(opening?"ScreenOpen":"ScreenClose"))VcsAudio.Cue(2);
        }
        static void BlockWorld(bool active)
        {
            if(active&&!shield)
            {
                shield=new GameObject("BattleSpace / command input",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
                var cvs=shield.GetComponent<Canvas>();cvs.renderMode=RenderMode.ScreenSpaceOverlay;cvs.sortingOrder=32750;
                var area=new GameObject("Capture",typeof(RectTransform),typeof(Image));
                var rect=area.GetComponent<RectTransform>();rect.SetParent(shield.transform,false);
                rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.sizeDelta=Vector2.zero;rect.anchoredPosition=Vector2.zero;
                area.GetComponent<Image>().color=Color.clear;
            }
            if(shield&&shield.activeSelf!=active)shield.SetActive(active);
        }
        static bool Ready(out Player p)
        {
            p=null;
            return !GameManager.IsHeadless&&Application.isFocused&&Time.timeScale>0&&!VcsView.InMenu&&!VcsDeath.Blocked&&
                MissionManager.IsRunning&&!VcsDeployment.Open&&!VcsTransport.Menu&&!VcsTactical.Open&&!VcsPad.Wheel&&
                !VcsFirePanel.Open&&!VcsCannonLoad.Active&&!VcsDirectLoad.Active&&!VcsHowitzer.Active&&!VcsScout.Open&&
                GameManager.GetLocalPlayer<Player>(out p)&&p&&p.HQ;
        }
        internal static bool CanOpen=>VcsLink.Local||VcsVehicle.Active||DynamicMap.mapMaximized||
            (VcsDeployment.TeamCount>0&&!GameManager.GetLocalAircraft(out _));
        static void Capture(Player p)
        {
            user=p;team=VcsLink.Local;member=VcsLink.Index;
            lease=team?VcsLink.Assignment(team):0;carrier=team?team.CarrierId:0;
            vehicle=VcsVehicle.Local;station=VcsVehicle.Seat;
        }
        static bool Current()=>user&&user.HQ&&team==VcsLink.Local&&vehicle==VcsVehicle.Local&&station==VcsVehicle.Seat&&
            (!team||member==VcsLink.Index&&VcsLink.Assignment(team)==lease&&team.CarrierId==carrier);
        internal static void Show(Sheet start=Sheet.Actions)
        {
            if(!Ready(out var p)||!CanOpen||Marking||NativeInfantryPage.HasActiveTool)return;
            Capture(p);
            Vcs.Roster=false;
            VcsVehicle.PauseForTablet();
            wasMap=DynamicMap.mapMaximized;Open=true;
            previousPointer=Mouse;keyboard=false;
            goal=0;opened=Time.unscaledTime;readyFrame=Time.frameCount+1;
            BlockWorld(true);CursorManager.SetFlag(Flag,true);
            Change(start);Sound(true);
        }
        static void Change(Sheet next)
        {
            supplyPage=0;sheet=next;section=highlight=scroll=0;goal=0;leftFocus=true;
            hovering=inspecting=-1;expanded=ignoreHover=returnFocus=false;
            Refresh();
        }
        static void Refresh()
        {
            items.Clear();groups.Clear();title=subtitle=advice="";
            if(!Current())return;
            nextRefresh=Time.unscaledTime+.33f;
            if(sheet==Sheet.Platoon)GroupPage();
            else if(sheet==Sheet.Display)Settings();
            else if(sheet==Sheet.Returns)PurchasesPage();
            else {if(section!=2)supplyPage=0;MainPage();MissionPage();}
            if(section>=groups.Count&&groups.Count>0)
            {section=scroll=highlight=0;Refresh();return;}
            highlight=Mathf.Clamp(highlight,0,Math.Max(0,items.Count-1));
            scroll=Mathf.Clamp(scroll,0,Math.Max(0,items.Count-Visible));
        }
        // The roster shares the command pointer while on foot or aboard.
        // On the tactical map its read-only panel never owns map gestures.
        static bool rosterPointer,ignoreHover;
        static Vector3 lastRosterPoint;
        internal static void SyncRoster()
        {
            bool want=Vcs.Roster&&!DynamicMap.mapMaximized&&VcsLink.Local&&!VcsVehicle.Active&&
                !Open&&!Marking&&Ready(out _);
            if(want==rosterPointer)return;
            rosterPointer=want;
            if(want)lastRosterPoint=Input.mousePosition;
            CursorManager.SetFlag(Flag,Open||want);
            BlockWorld(Open||want||awaitUp);
        }
        internal static bool RosterClick(Squad squad,out int slot)
        {
            slot=-1;
            if(!rosterPointer||awaitUp)return false;
            if(Press(KeyCode.Backspace)||Input.GetMouseButtonDown(1))
            { Vcs.Roster=false;Guard();return true; }
            var p=Input.mousePosition;
            bool hit=Input.GetMouseButtonDown(0);
            if(!hit&&(p-lastRosterPoint).sqrMagnitude<1)return false;
            lastRosterPoint=p;
            slot=VcsHud.RosterSlot(squad.Members.Length,p);
            if(slot>=0)Vcs.CursorIndex=slot;
            if(!hit)return false;
            if(slot<0)Vcs.Roster=false;
            Guard();return true;
        }
        static void Guard()
        {
            swallow=Time.frameCount;
            awaitUp=Input.GetMouseButton(0)||Input.GetMouseButton(1)||VcsPad.ConfirmHeld;
            if(!awaitUp&&!rosterPointer)BlockWorld(false);
        }
        static void Hide()
        {
            if(Open){Open=false;CursorManager.SetFlag(Flag,false);}
            groups.Clear();items.Clear();Guard();
        }
        internal static void Clear()
        {
            if(Open||rosterPointer)CursorManager.SetFlag(Flag,false);
            if(shield){shield.SetActive(false);UnityEngine.Object.Destroy(shield);}
            if(mark==Mark.Drop||ChoosingInsertion){zoneRequest=0;VcsJourney.StopPlanning();}
            Open=rosterPointer=awaitUp=false;mark=Mark.None;swallow=-1;
            user=null;team=null;vehicle=null;groups.Clear();items.Clear();goal=pointId=0;
        }
        internal static void Begin(Mark kind,uint id=0,bool? returnAfter=null)
        {
            if(Marking||kind==Mark.None||kind==Mark.Insertion||!DynamicMap.i||!Ready(out var p)||NativeInfantryPage.HasActiveTool)
            {Vcs.Notify("Close the current map tool before placing a mark.");return;}
            Capture(p);
            zoneRefusal=null;
            Vcs.Roster=false;
            mapTap=default;
            resume=returnAfter??!DynamicMap.mapMaximized;mark=kind;pointId=id;
            place=kind switch
            {
                Mark.Drop=>VcsJourney.PlannedDrop==VcsJourney.Halo?"HALO DROP":VcsJourney.PlannedDrop==VcsJourney.Guided?"HAHO DROP":VcsJourney.PlannedDrop==VcsJourney.Straight?
                    "STRAIGHT DROP":VcsJourney.OtherPilot?"REQUEST   1 / 2":"DESTINATION   1 / 2",
                Mark.Cargo=>"CARGO DROP ZONE",Mark.Move=>GlideOrders.Active?"REDIRECT SQUAD LZ":"MOVE SQUAD",Mark.Route=>"DRIVER DESTINATION",
                Mark.Formation=>id==0?"MOVE PLATOON":"MOVE ELEMENT",_=>id==0?"EXTEND PLATOON ROUTE":"EXTEND ROUTE"
            };
            if(!DynamicMap.mapMaximized)DynamicMap.i.Maximize();
            readyFrame=Time.frameCount+1;
            if(!awaitUp&&!rosterPointer)BlockWorld(false);
        }
        static void EndMark(bool done)
        {
            if(!Marking)return;
            if(mark==Mark.Drop||ChoosingInsertion){zoneRequest=0;VcsJourney.StopPlanning();}
            mapTap=default;mark=Mark.None;Guard();
            if(DynamicMap.mapMaximized&&resume&&DynamicMap.i)DynamicMap.i.Minimize();
            if(!done)Vcs.Notify("Point selection cancelled");
        }
        static void CommitPoint()
        {
            if(!Current()||!Marking||!DynamicMap.i||!DynamicMap.mapMaximized)return;
            if(NativeInfantryPage.BlocksScreenPoint(Input.mousePosition)||!DynamicMap.i.TryGetCursorCoordinates(out var at))
            {Vcs.Notify("Choose a point inside the map");return;}
            if(mark==Mark.Drop)
            {
                if(!VcsJourney.Aboard){EndMark(false);return;}
                if(VcsJourney.PlannedDrop==0){ChooseInsertion(at);return;}
                if(UsablePoint(at))VcsJourney.SendInsertion(at,VcsJourney.PlannedDrop,true);
                return;
            }
            else
            {
                if(!SquadCommandUI.TryMapGround(at,out var ground))
                {Vcs.Notify("Choose accessible ground");return;}
                if(mark==Mark.Route)VcsVehicle.SendRoute(ground);
                else if(mark==Mark.Cargo)SetCargoPoint(ground);
                else if(mark==Mark.Move)
                {
                    if(GlideOrders.Active){GlideOrders.Send(ground);EndMark(true);return;}
                    if(!team||team.Mode!=SquadMode.Ground){EndMark(false);return;}
                    VcsOrders.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},ground,false),"Move squad");
                }
                else if(!VcsDeployment.PlatoonCommand(user,pointId,VcsDeployment.PlatoonMove,ground,mark==Mark.Append))return;
            }
            EndMark(true);
        }
        // Native panning latches its pointer on mouse-down. Keep that event
        // intact and suppress native selection separately for the whole gesture.
        static bool UsingMap=>Open||ChoosingInsertion||awaitUp||swallow==Time.frameCount||Marking&&
            (Input.GetMouseButtonDown(1)||Input.GetMouseButtonDown(2));
        [HarmonyPrefix,HarmonyPriority(Priority.First+200),HarmonyPatch(typeof(DynamicMap),"MapControls")]
        static bool MapInput()=>!UsingMap;
        [HarmonyPrefix,HarmonyPriority(Priority.First+200),HarmonyPatch(typeof(DynamicMap),"SelectFromMap")]
        static bool Select()=>!Marking&&!UsingMap;
        internal static void BeforeInput()
        {
            if(VcsDeath.Blocked)
            {
                if(Open||Marking||awaitUp||rosterPointer)Clear();
                return;
            }
            if(!awaitUp)return;
            swallow=Time.frameCount;
            if(Input.GetMouseButton(0)||Input.GetMouseButton(1)||VcsPad.ConfirmHeld)return;
            awaitUp=false;if(!Open&&!ChoosingInsertion&&!rosterPointer)BlockWorld(false);
        }
        static bool Press(KeyCode k)=>Input.GetKeyDown(k);
        internal static bool Handle()
        {
            bool toggle=Press(VcsInterface.Key);
            if(toggle&&!Open&&!Marking&&TacticalInput.AdsOwnsMenu)return false;
            if(!Open&&!Marking&&!toggle)return Busy;
            if(!Ready(out var p)||((Open||Marking)&&(p!=user||!Current())))
            {if(Open||Marking){Clear();Guard();return true;}return false;}
            bool cancel=Press(KeyCode.Backspace)||Press(KeyCode.Escape)||Input.GetMouseButtonDown(1)||VcsPad.Back;
            if(Marking)
            {
                if(!DynamicMap.mapMaximized||NativeInfantryPage.HasActiveTool||cancel||toggle){EndMark(false);return true;}
                if(zoneRequest!=0)
                {
                    if(Time.unscaledTime>=zoneDeadline)RetryZone("No reply. Check the LZ or pick another point.");
                    return true;
                }
                if(ChoosingInsertion){InsertionInput();return true;}
                if(!awaitUp&&Time.frameCount>=readyFrame&&(mapTap.Released()||VcsPad.Confirm||VcsPad.PointDown))CommitPoint();
                return true;
            }
            if(!Open)
            {
                if(!CanOpen||Busy)return false;
                Show();return Open;
            }
            if(toggle||cancel||wasMap!=DynamicMap.mapMaximized){Hide();Sound(false);return true;}
            if(Time.frameCount<readyFrame)return true;
            if(Time.unscaledTime>=nextRefresh)Refresh();
            if(TacticalInput.PlainTab(Press(KeyCode.Tab))||VcsPad.NextDown)
            {
                Change((Sheet)(((int)sheet+1)%3));keyboard=expanded=true;leftFocus=false;
                VcsAudio.Cue(2);return true;
            }
            int d=Press(KeyCode.UpArrow)||VcsPad.Up?-1:Press(KeyCode.DownArrow)||VcsPad.Down?1:0;
            bool lt=Press(KeyCode.LeftArrow)||VcsPad.Left,rt=Press(KeyCode.RightArrow)||VcsPad.Right;
            var at=Mouse;bool move=(at-previousPointer).sqrMagnitude>1;previousPointer=at;
            int wheel=Input.mouseScrollDelta.y>0?-1:Input.mouseScrollDelta.y<0?1:0;
            bool hit=Input.GetMouseButtonDown(0);
            if(move||wheel!=0||hit)keyboard=returnFocus=false;
            if(lt||rt||d!=0)keyboard=true;
            if(lt){leftFocus=true;expanded=false;}
            if(rt&&!returnFocus){leftFocus=false;expanded=true;}
            if(d!=0)
            {
                if(leftFocus||!expanded)
                {
                    bool show=expanded;
                    int count=groups.Count+(CanReturn?1:0);
                    int next=((returnFocus?groups.Count:section)+d+count)%Math.Max(1,count);
                    returnFocus=CanReturn&&next==groups.Count;
                    if(!returnFocus)SelectGroup(next);
                    leftFocus=true;expanded=show&&!returnFocus;
                }
                else
                {
                    highlight=(highlight+d+items.Count)%Math.Max(1,items.Count);
                    scroll=Mathf.Clamp(scroll,Math.Max(0,highlight-Visible+1),highlight);
                }
            }
            if(move||hit)ignoreHover=false;
            if(!keyboard&&!hit&&!ignoreHover&&wheel==0)AimMenu(at);
            if(wheel!=0)
            {
                if(Primary.Contains(at)||!expanded)
                {
                    SelectGroup(Mathf.Clamp(section+wheel,0,groups.Count-1));
                    hovering=-1;ignoreHover=true;entered=Time.unscaledTime;
                }
                else scroll=Mathf.Clamp(scroll+wheel,0,Math.Max(0,items.Count-Visible));
            }
            if(hit)
            {
                if(CanReturn&&ReleaseRect.Contains(at)){Hide();Sound(false);Return();return true;}
                for(int i=0;i<3;i++)if(Tab(i).Contains(at))
                {Change((Sheet)i);VcsAudio.Cue(2);return true;}
                for(int i=0;i<groups.Count;i++)if(Category(i).Contains(at))
                {SelectGroup(i);leftFocus=true;return true;}
                if(expanded&&Secondary.Contains(at))
                {
                    for(int i=scroll;i<Math.Min(items.Count,scroll+Visible);i++)
                        if(Row(i).Contains(at)){highlight=i;Execute(i);return true;}
                    if(UpMore.Contains(at))scroll=Math.Max(0,scroll-1);
                    else if(DownMore.Contains(at))scroll=Math.Min(Math.Max(0,items.Count-Visible),scroll+1);
                }
                else if(!Primary.Contains(at)){Hide();Sound(false);}
                return true;
            }
            if(VcsPad.Confirm||Press(KeyCode.Return)||Press(KeyCode.KeypadEnter))
            {
                keyboard=true;
                if(returnFocus&&CanReturn){Hide();Sound(false);Return();return true;}
                if(leftFocus||!expanded){leftFocus=false;expanded=true;}
                else Execute(highlight);
            }
            return true;
        }
        static void SelectGroup(int i,bool hover=false)
        {
            if(i<0||i>=groups.Count)return;
            expanded=true;
            if(i==section)return;
            groups[i].Run?.Invoke();section=i;scroll=highlight=0;
            Refresh();if(!hover)VcsAudio.Cue(2);
        }
        static void Execute(int index)
        {
            if(index<0||index>=items.Count)return;
            var item=items[index];if(item.Run==null)return;
            if(!item.Stay)Hide();
            item.Run();
            if(item.Stay&&Open){Refresh();VcsAudio.Cue(2);}
        }
    }
}
