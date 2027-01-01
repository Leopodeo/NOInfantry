using System;
using UnityEngine;
using Menu=NOInfantry.Squads.VcsCommand;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        internal static void PauseForTablet()
        {
            if(!Active)return;
            CancelPan();ResetOverlay();
            if(console)ToggleConsole(false);
            ResetTrigger();safe=true;
        }
        internal static void Stations()
        {
            var hull=Active?mine.Unit:PassengerUnit();
            if(!hull){Menu.Add("Crew unavailable","","Wait for the carrier to load.",null);return;}
            int choices=0;
            void SeatOption(VehicleSeat seat,string caption,string detail)
            {
                bool current=Seat==seat,occupied=!current&&Crewed(hull,seat);
                Menu.Add(caption,current?"You":occupied?"Occupied":"Free",occupied?"Another crew member has this station.":detail,
                    current||occupied||Pending?null:()=>Take(hull,seat),current);
                choices++;
            }
            if(Riding(VcsLink.Local,hull))SeatOption(VehicleSeat.Passenger,"Passenger","Return to the passenger compartment.");
            if(hull is GroundVehicle v&&Eligible(v))
            {
                bool armed=(Active?mine.Mounts:WeaponsOn(v)).Length!=0;
                if(armed)SeatOption(VehicleSeat.Commander,"Commander","Control the vehicle and unoccupied systems.");
                SeatOption(VehicleSeat.Driver,"Driver","Control the chassis. The gunner keeps the turret.");
                if(armed)SeatOption(VehicleSeat.Gunner,"Gunner","Take the weapon station. Gunner has priority over commander.");
            }
            else if(hull is Aircraft a)
            {
                if(HasDoor(a,-1))SeatOption(VehicleSeat.Port,"Left door","Operate your rifle from the left door.");
                if(HasDoor(a,1))SeatOption(VehicleSeat.Starboard,"Right door","Operate your rifle from the right door.");
            }
            if(choices<=1)Menu.Add("No other stations available","","This transport has no other compatible seats.",null);
        }
        internal static void SendRoute(GlobalPosition mark)
        {
            if(Active&&mine.Ground&&!Door)Order(mark.ToLocalPosition());
        }
        internal static void MapOption()
        {
            if(!Active||!mine.Ground||Door)return;
            bool can=CanMarkRoute&&!mine.ParkBrake;
            Menu.Add("Driver destination",can?"Map":mine.ParkBrake?"Parked":"Crew",
                can?"Select a point. The AI driver takes over automatically.":mine.ParkBrake?"Release the parking brake first.":"A crew member has the wheel.",
                can?()=>Menu.Begin(Menu.Mark.Route):null);
        }
        static void SetPanel(int tab,int page=0)
        {
            if(!Active||!mine.Ground||Door)return;
            if(!inside||peeking)ChooseView(SeatViewMode);
            systems??=new CabSystems(mine);
            ToggleConsole(true);reaching=false;
            if(tab==-1){SetOperatorPage(true);return;}
            if(operatorPage)SetOperatorPage(false);
            drivePage=triggerKey=false;systemsPage=true;
            missionIndex=Mathf.Clamp(page,0,Math.Max(0,systems.Pages.Length-1));
            ChooseSystemsTab(tab);CabCue();
        }
        static string DeviceName(string name)=>name switch
        {
            "TRACKS"=>"Air picture", "STORES"=>"Ammunition", "PICKUP"=>"Squad pickup", "MANIFEST"=>"Transport & ramp",
            "PLATOON"=>"Platoon display","SERVICE"=>"Field service","CONTACTS"=>"Contacts",_=>name
        };
        static void GroundMark()
        {
            if(!CanMarkPoint){Vcs.Notify("Choose a gun that supports terrain marks.");return;}
            if(!(peeking||inside&&monitor?.Source==0||ChaseLook))
            {Vcs.Notify("Select the sight feed or the gunner optic.");return;}
            var eye=inside&&!peeking?monitor?.LensEye:VcsView.Camera;
            if(!eye){Vcs.Notify("No sight picture available.");return;}
            DesignateTerrain(new Ray(eye.transform.position,eye.transform.forward));
        }
        static void MenuSensor(int index)
        {
            if(!inside&&!peeking)ChooseView(Sensor);
            SensorKey(index);
            if(inside&&!peeking)monitor?.SelectBore();
        }
        internal static void ChartSettings()
        {
            if(!Active||Door)return;
            Menu.Add("Vehicle map",headUp.Value?"Heading up":"North up","Change the orientation of the exterior map.",
                ()=>headUp.Value=!headUp.Value,false,true);
            foreach(var value in hudSpans)
            {
                var width=value;
                Menu.Add((value/1000)+" km",span==value?"Active":"","Set the full width of the vehicle map.",()=>
                {
                    mapMetres.Value=observedSpan=width;span=crewSpan=width;nextPaint=0;
                },span==value,true);
            }
        }
        internal static void BuildPage(int page,Action<string,string,string,Action> group,out string label,out string status,out string tip)
        {
            label=mine.Unit.definition?mine.Unit.definition.unitName:"Crew";
            status=Seat.ToString();tip="Select a seat to request control. Other crew members keep their stations.";
            if(Door)
            {
                group("Crew stations",VcsSettings.SeatLabel,tip,null);
                group("Destination","Map","The pilot can approve or decline.",null);
                if(page==0)Stations();else Menu.Landing();return;
            }
            group("Mobility",mine.ParkBrake?"Park":mine.Input.AutoDrive?"Auto":"", "Give a destination or control the driver.",null);
            group("Crew stations",VcsSettings.SeatLabel,"Request a seat or hand your station back.",null);
            group("Displays","F","Jump directly to a console page on this vehicle.",null);
            group("Cameras","","Choose a view without cycling.",null);
            if(mine.Weapons)group("Weapons",mine.Input.AutoGun?"Auto":"Manual","Switch stores and change control mode.",null);
            if(lens!=null&&mine.Stabilized)group("Sights",OpticThermal?"IR":"Day","Select the daylight or thermal channel and set gain.",null);
            int supportPage=4+(mine.Weapons?1:0)+(lens!=null&&mine.Stabilized?1:0);
            group("Support","","Dispatch additional units without leaving the vehicle.",null);
            if(page==supportPage)
            {
                tip="Choose a destination and retain your current station.";
                if(VcsTransport.ReturnCount>0)Menu.Add("Purchased transports",VcsTransport.ReturnCount.ToString(),
                    "Return an empty vehicle to base for a refund.",VcsTransport.OpenReturns,keep:true);
                Menu.Add("Reinforcements","","Request troops, vehicles or a support flight.",VcsDeployment.Reinforce);
                return;
            }
            if(page==1){Stations();return;}
            if(page==0)
            {
                tip="Choose a destination to engage the AI driver. Manual input takes the wheel back.";
                MapOption();
                if(BrakeAuthority)
                    Menu.Add(mine.ParkBrake?"Release parking brake":"Apply parking brake",mine.ParkBrake?"Held":"","Parking prevents AI and manual drive.",BrakeSelector);
                if(mine.Helm)
                {
                    Menu.Add(mine.Input.AutoDrive?"Take the wheel":"Use AI driver","H","Switch between manual drive and AI orders.",ToggleDrive);
                    if(mine.Ground.UnitCommand&&!Handling(mine.Ground))
                    {
                        bool hold=mine.Ground.GetHoldOrderedByPlayer();
                        Menu.Add(hold?"Resume route":"Hold route","","Keep the current orders and pause or resume the driver.",()=>CrewAction(hold?RouteFree:RouteHold));
                    }
                    Menu.Add("Speed limit",LimitText,"Cycle speed limits. The driver display shows the active setting.",
                        ()=>CrewAction((byte)(SetLimit+(mine.Limiter+1)%limits.Length)),false,true);
                }
                if(CanMarkRoute&&!mine.ParkBrake&&mine.Stabilized)Menu.Add("Drive where I’m looking","","Send the driver to ground visible beyond the vehicle.",Point);
                Menu.Add("Tactical map","","Open the tactical map to select other units.",()=>{if(DynamicMap.i)DynamicMap.i.Maximize();});
                return;
            }
            if(page==2)
            {
                tip="Open a display. Use the physical keys or hold Alt to reach from your seat.";
                if(mine.Weapons&&FireDesk(mine))Menu.Add("Fire control",DeskLabel,"Open the fire-control plot.",()=>SetPanel(-1));
                Menu.Add("Hull & crew","Status","View condition, controls and passengers.",()=>SetPanel(0));
                Menu.Add("Mobility","Driver","See the driving controls and rear camera.",()=>SetPanel(1));
                if(systems!=null)for(int i=0;i<systems.Pages.Length;i++)
                {
                    int n=i;string name=systems.Pages[n];
                    Menu.Add(DeviceName(name),"Mission","Open this vehicle’s "+name.ToLowerInvariant()+" page.",()=>SetPanel(2,n));
                }
                return;
            }
            if(page==3)
            {
                tip="Hold LMB outside to slew. Looking around by itself leaves the gun alone.";
                Menu.Add("Crew station","V","Return to the cabin.",()=>ChooseView(SeatViewMode),inside&&!peeking);
                Menu.Add("Roof view","V","Look around the vehicle.",()=>ChooseView(Roof),TurretActive);
                Menu.Add("Chase view","C","Look from behind the chassis.",()=>ChooseView(Chase),ExteriorActive);
                if(mine.Stabilized&&lens!=null)Menu.Add("Gunner optic","RMB","Enter the sight.",()=>ChooseView(Sensor),OpticActive);
                if(mine.Stabilized)Menu.Add("Target camera","L","Follow the selected track without changing the gun.",()=>ChooseView(TrackView),TargetActive);
                Menu.Add("Center view","Home","Return the camera to its reference direction.",ResetView);
                return;
            }
            if(page==4&&mine.Weapons)
            {
                tip="Press E over a contact to lock. Press E on the same contact or empty sky to clear.";
                if(ManualStation)Menu.Add(mine.Input.AutoGun?"Take manual control":"Enable AI gunner","G","Manual slewing or a lock returns control to you.",ToggleWeapons);
                if(CanMarkPoint)Menu.Add("Mark terrain","R","Designate the ground at the sight instead of a unit.",GroundMark);
                if(mine.Order!=null||volleyActive)
                    Menu.Add(volleyActive?"Stop salvo":"Clear targets","X","Stop a salvo or release the active designation.",()=>{if(volleyActive)HaltVolley("CANCELLED");else DropLock(mine,false);});
                if(!LaserStation(mine))
                    for(int i=0;i<mine.Mounts.Length;i++)
                    {
                        if(mine.Mounts[i]?.Weapon==null)continue;
                        int k=i;bool selected=mine.Input.Weapon==i;
                        Menu.Add(mine.Mounts[i].Label,i<10?((i+1)%10).ToString():"","Select this weapon.",()=>SwitchMount(k),selected);
                    }
                if(mine.Mounts.Length==0||LaserStation(mine))Menu.Add(Armament(mine),"Fixed","This is a fixed channel.",null,true);
                return;
            }
            if(lens==null)return;
            tip="Settings are shared by the gunner’s sight and the cabin video.";
            Menu.Add(lens.Thermal?"Switch to daylight":"Switch to thermal","N","Change the imaging channel.",()=>MenuSensor(6),false,true);
            Menu.Add("Thermal polarity",lens.White?"White hot":"Black hot","Switch between white-hot and black-hot.",()=>MenuSensor(2),false,true);
            Menu.Add("Increase gain",lens.Gain.ToString("0.0"),"Brighten the sight picture.",()=>MenuSensor(3),false,true);
            Menu.Add("Reduce gain",lens.Gain.ToString("0.0"),"Darken the sight picture.",()=>MenuSensor(4),false,true);
            Menu.Add("Image filter",lens.Filtered?"On":"Off","Switch sensor processing.",()=>MenuSensor(5),false,true);
            Menu.Add("Magnify",lens.Power+"x","Increase sight magnification.",()=>MenuSensor(0),false,true);
            Menu.Add("Widen",lens.Power+"x","Decrease sight magnification.",()=>MenuSensor(1),false,true);
        }
        static void ResetView()
        {
            if(inside&&!peeking){CenterHead(mine);desiredFov=68;CenterBore(mine);}
            else if(peeking)CenterBore(mine);
            else if(ChaseLook)Station.SetDirection(ref orbit,mine.Unit.transform.forward);
            else{CancelOrder(mine);mine.CenterAim(Door?7f:2f);}
        }
    }
}
