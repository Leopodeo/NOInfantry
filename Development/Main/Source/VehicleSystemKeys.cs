using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static void CabCue(string name="VehicleKey",bool denied=false)
        {
            if(GameManager.IsHeadless)return;
            if(!VcsSoundPack.Play(denied?"VehicleDenied":name))VcsAudio.Cue(denied?3:2);
        }
        static int systemsTab;
        static bool rearView;
        static int missionIndex;
        static int rosterPage,rangeStep;
        static bool RearPage=>systemsTab==0&&systems.Seats>0||systemsTab==2&&DetailTitle=="MANIFEST";
        static bool GateOpen=>mine.Unit.IsServer?HeldRear(mine.Ground):mine.RearHeld;
        static bool GateBusy=>mine.Unit.IsServer?Transferring(mine.Ground):mine.Transferring;
        static bool Inventory=>mine.Mounts.Length!=0;
        static string DetailTitle=>systems.Pages[missionIndex];
        static string FollowingPage=>systems.Pages[(missionIndex+1)%systems.Pages.Length];
        static string LimitText=>mine.Limiter==0?"OFF":limits[mine.Limiter]+" KM/H";
        static bool HasTeam=>systems.Section&&systems.Section.Mode==SquadMode.Carried;
        static bool TrackPage=>systemsPage&&systemsTab==2&&DetailTitle=="TRACKS";
        static string TrackLayer=>systems.Layer switch{1=>"MISSILE",2=>"SENSOR",_=>"AIR"};
        static bool SystemKey(int i)=>i<=2||i==11||i==6||i==8||i==4&&(TrackPage||SectionPage);
        static bool SystemKeyEnabled(int i)
        {
            if(i<=2||i==4&&TrackPage)return true;
            if(SectionPage)return i!=8||VcsDeployment.Linked||JoinCandidates();
            if(PickupPage)return PickupKey(i);
            if(ServicePage)return ServiceKey(i);
            if(mine.Waiting!=0&&i!=8)return false;
            if(systemsTab==1)return i==8||mine.Helm&&(i==11||mine.Ground.UnitCommand&&!Handling(mine.Ground));
            if(RearPage)
            {
                if(!mine.Helm||mine.Waiting!=0||GateBusy||systems.Section&&!HasTeam)return false;
                if(i==11)return HasTeam||!systems.Section;
                if(i==6)return GateOpen||StoppedAt(mine.Ground)&&!Handling(mine.Ground);
                return HasTeam&&GateOpen&&StoppedAt(mine.Ground)&&
                    mine.Ground.TryGetComponent<GroundTransportHatch>(out var hatch)&&hatch.Fraction>=.96f;
            }
            if(i==8||systemsTab==0)return true;
            if(DetailTitle=="STORES")return i==11?mine.Weapons&&!LaserStation(mine)&&
                (mine.Input.AutoGun||mine.Input.Weapon!=rosterPage):mine.Mounts.Length>1;
            return i==11||systems.Nearby.Count>1;
        }
        static void SystemLegend(int i,out string label,out string note,out bool live,ref Color32 tint)
        {
            live=false;
            if(i<=2)
            {
                live=i==systemsTab;
                label=i==0?"HULL":i==1?"MOBILITY":"MISSION";
                note=i==0?"OVERVIEW":i==1?"DRIVE":DetailTitle;
                if(i==2&&live&&systems.Pages.Length>1){label="NEXT PAGE";note=FollowingPage;}
                return;
            }
            if(SectionPage)
            {
                if(i==4){label="MAP";note="EDIT";return;}
                if(i==11){label="LAYOUT";note="NEXT";return;}
                if(i==6){label="INTERVAL";note=VcsDeployment.Spacing+" M";return;}
                live=VcsDeployment.Linked;
                label=live?"HALT":"FORM UP";tint=live?deckOrange:phosphor;
                note=live?"PLATOON":JoinCandidates()?"FOLLOW":"NO WING";return;
            }
            if(i==4&&TrackPage)
            {
                label="FILTER";note=TrackLayer;live=systems.Layer!=0;return;
            }
            if(PickupPage)
            {
                if(i==11){label="MANIFEST";note="RETURN";return;}
                if(i==6){label="NEXT";note="SQUAD";return;}
                label=systems.ArmedPickup?"CONFIRM":"BOARD";live=systems.ArmedPickup;tint=deckOrange;
                note=GateBusy?"BUSY":!mine.Helm?"CREW":!StoppedAt(mine.Ground)?"STOP FIRST":systems.PickupId==0?"NO SQUAD":"#"+systems.PickupId;return;
            }
            if(ServicePage){ServiceLegend(i,out label,out note,out live,ref tint);return;}
            if(systemsTab==1)
            {
                if(i==11){label="LIMIT";note=mine.Helm?LimitText:"CREW";live=mine.Limiter!=0;return;}
                if(i==6)
                {
                    live=mine.Ground.GetHoldOrderedByPlayer();
                    label=live?"RESUME":"HOLD";
                    note=!mine.Helm?"CREW":"AI ORDERS";tint=deckOrange;return;
                }
                label="REAR CAM";live=rearView;note=live?"CLOSE":"VIEW";return;
            }
            if(RearPage)
            {
                bool open=GateOpen,busy=GateBusy||systems.Section&&!HasTeam,stopped=StoppedAt(mine.Ground);
                if(i==11)
                {
                    if(!systems.Section&&!busy){label="PICKUP";note="SQUADS";return;}
                    label="EXIT MODE";
                    live=HasTeam&&systems.Section.GroundAutoDismount;
                    note=!HasTeam?"EMPTY":live?"AUTO":"MANUAL";return;
                }
                if(i==6)
                {
                    label="RAMP";live=open;
                    note=!mine.Helm?"CREW":busy?"BUSY":open?"CLOSE":!stopped?"STOP FIRST":Handling(mine.Ground)?"CLOSING":"OPEN";
                    return;
                }
                label="DEPLOY";tint=deckOrange;
                note=!mine.Helm?"CREW":busy?"BUSY":!HasTeam?"EMPTY":!stopped?"STOP FIRST":
                    !open?"OPEN RAMP":SystemKeyEnabled(i)?"SQUAD":"OPENING";
                return;
            }
            if(i==8)
            {
                bool fcs=FireDesk(mine)&&mine.Weapons;
                if(fcs&&AirDesk&&systemsTab==2&&DetailTitle=="TRACKS"&&systems.Nearby.Count!=0)
                {label="HAND OFF";note="TO FCS";return;}
                label=fcs?DeskLabel:"MAP";note=fcs?"FCS":"TACTICAL";return;
            }
            if(systemsTab==0)
            {
                label=i==11?"REAR CAM":"STATUS";note=i==11?"VIEW":"CONDITION";return;
            }
            if(DetailTitle=="STORES")
            {
                if(i==11)
                {
                    live=mine.Weapons&&!mine.Input.AutoGun&&mine.Input.Weapon==rosterPage;
                    label="SELECT";note=!mine.Weapons?"GUNNER":live?"ACTIVE":"MANUAL";return;
                }
                label="STORE";note=mine.Mounts.Length>1?"BROWSE":"FIXED";return;
            }
            if(i==11){label="RANGE";note=ScopeRangeLabel;return;}
            label="NEXT";note=DetailTitle=="TRACKS"?"TRACK":"CONTACT";
        }
        static void ChooseSystemsTab(int tab)
        {
            systemsTab=tab;rearView=false;rosterPage=rangeStep=0;
            if(systems!=null)
            {
                systems.Next=systems.ScanAt=0;systems.Layer=0;systems.SelectedId=0;systems.Nearby.Clear();
                systems.ResetService();
                systems.PickupId=0;systems.ConfirmUntil=0;systems.PickupList.Clear();
                if(tab==2&&DetailTitle=="STORES")rosterPage=mine.Input.Weapon;
            }
            nextPaint=0;
        }
        static void SwitchSystems(int i)
        {
            if(i<=2)
            {
                if(i==2&&systemsTab==2)missionIndex=(missionIndex+1)%systems.Pages.Length;
                else if(i!=2)missionIndex=0;
                ChooseSystemsTab(i);CabCue();return;
            }
            if(SectionPage)
            {
                if(i==4){ToggleConsole(false);if(DynamicMap.i)DynamicMap.i.Maximize();}
                else if(i==8)VcsDeployment.EscortRequest(!VcsDeployment.Linked);
                else VcsDeployment.Respace(1,i==6);
                nextPaint=0;CabCue();return;
            }
            if(i==4&&TrackPage)
            {
                systems.Layer=(systems.Layer+1)%(systems.Sensor?3:2);
                systems.SelectedId=0;rosterPage=0;systems.Nearby.Clear();
                systems.ScanAt=systems.Next=nextPaint=0;CabCue();return;
            }
            if(PickupPage){PickupSwitch(i);return;}
            if(ServicePage){ServiceSwitch(i);return;}
            if(systemsTab==1)
            {
                if(i==11){CrewAction((byte)(SetLimit+(mine.Limiter+1)%limits.Length));return;}
                if(i==6){CrewAction(mine.Ground.GetHoldOrderedByPlayer()?RouteFree:RouteHold);return;}
                rearView=!rearView;nextPaint=0;CabCue("VehicleCamera");return;
            }
            if(RearPage)
            {
                if(i==11&&!systems.Section)
                {
                    missionIndex=System.Array.IndexOf(systems.Pages,"PICKUP");ChooseSystemsTab(2);CabCue();
                }
                else if(i==11)CrewAction(systems.Section.GroundAutoDismount?ManualExit:AllowExit);
                else if(i==6)CrewAction(GateOpen?CloseRear:OpenRear);
                else CrewAction(DeployRear);
                return;
            }
            if(i==8)
            {
                if(FireDesk(mine)&&mine.Weapons)
                {
                    bool handoff=AirDesk&&systemsTab==2&&DetailTitle=="TRACKS"&&systems.Nearby.Count!=0;
                    Unit track=handoff&&rosterPage<systems.Nearby.Count?systems.Nearby[rosterPage].Unit:null;
                    if(handoff)
                    {
                        if(!track){CrewFeedback(false,"Track unavailable");return;}
                        var index=CompatibleStore(track);
                        if(index<0){CrewFeedback(false,"No compatible weapon");return;}
                        if(!Report(mine,track,out _,mine.Mounts[index]))
                        {CrewFeedback(false,"Track unavailable");return;}
                        // A track handoff replaces the previous selection, but
                        // it must use the same zero and trigger rules as Tab.
                        if(index!=mine.Input.Weapon){CancelOrder(mine);SwitchMount(index);}
                    }
                    systemsPage=false;SetOperatorPage(true);
                    if(handoff&&operatorPage)
                    {
                        missilePicture=false;filterTracks=!AirDesk;SelectMark(track,default);
                        if(mine.Order?.Track==track)
                        {
                            Vcs.Notify("Track handed off   /   "+Indicator(mine));
                        }
                    }
                }
                else{ToggleConsole(false);if(DynamicMap.i)DynamicMap.i.Maximize();}
                return;
            }
            if(systemsTab==0)
            {
                if(i==11){ChooseSystemsTab(1);rearView=true;}
                else{missionIndex=systems.Pages.Length-1;ChooseSystemsTab(2);}
            }
            else if(DetailTitle=="STORES")
            {
                if(i==11){NextWeapon(rosterPage-mine.Input.Weapon);return;}
                rosterPage=(rosterPage+1)%mine.Mounts.Length;
            }
            else if(i==11)
            {
                rangeStep=(rangeStep+1)%3;rosterPage=0;systems.SelectedId=0;
                systems.Nearby.Clear();
            }
            else if(systems.Nearby.Count>0)
            {
                rosterPage=(rosterPage+1)%systems.Nearby.Count;
                var u=systems.Nearby[rosterPage].Unit;
                systems.SelectedId=u?u.persistentID.Id:0;
            }
            systems.ScanAt=systems.Next=nextPaint=0;CabCue();
        }
        static string SystemHint()
        {
            if(mine.Waiting!=0)return "WAITING FOR HOST";
            if(SectionPage)return VcsDeployment.Linked?"FOLLOW   /   HALT TO RELEASE DRIVERS":
                JoinCandidates()?"FORM UP   /   AI DRIVERS ONLY":VcsInterface.KeyText+"   PLATOON   /   ORGANIZE";
            if(PickupPage)return PickupHint();
            if(ServicePage)return ServiceHint();
            if(systemsTab==1)return rearView?"REAR VIEW    /    CHECK CLEARANCE":"LIMIT   /   MANUAL DRIVE     HOLD   /   AI";
            if(RearPage)
            {
                if(GateBusy)return "REAR ACCESS   /   TRANSFER IN PROGRESS";
                if(systems.Section&&!HasTeam)return "SQUAD CLEAR    /    ON FOOT";
                if(!mine.Helm)return "RAMP   /   DRIVER STATION";
                if(!StoppedAt(mine.Ground))return "STOP BEFORE OPENING RAMP";
                if(!GateOpen)return Handling(mine.Ground)?"WAIT FOR RAMP TO CLOSE":"RAMP   /   OPEN REAR ACCESS";
                if(systems.Ramp<.96f)return "OPENING RAMP   /   KEEP REAR CLEAR";
                return HasTeam?"DEPLOY   /   UNLOAD SQUAD":"RAMP OPEN   /   DRIVE LOCKED";
            }
            if(systemsTab==0)return Inventory?"BORE   /   RELATIVE TO HULL":"HULL   /   FRONT UP";
            return DetailTitle=="TRACKS"?"FILTER   /   "+TrackLayer+"    R2   /   NEXT TRACK":DetailTitle=="STORES"?"ARMAMENT   /   LIVE COUNTS":"SUPPORT   /   FRIENDLY UNITS";
        }
    }
}
