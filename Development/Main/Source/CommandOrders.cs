using System;
using UnityEngine;
using D=NOInfantry.Squads.VcsDeployment;

namespace NOInfantry.Squads
{
    internal static partial class VcsCommand
    {
        internal static void FromWheel(Squad squad,int item)
        {
            if(!squad||squad!=VcsLink.Local||squad.Mode!=SquadMode.Ground)
            {Vcs.Notify("Orders available once the squad is on the ground");return;}
            if(item==3){VcsTransport.RequestMenu(squad);return;}
            if(item==6){D.Reinforce();return;}
            bool platoon=item==1||item==7;
            Show(platoon?Sheet.Platoon:Sheet.Actions);
            if(!Open)return;
            int group=item switch {1=>rosterCount+1,2=>1,4=>2,5=>5,_=>0};
            SelectGroup(group);ignoreHover=true;expanded=true;leftFocus=false;
        }
        static void Map()
        {
            if(DynamicMap.i&&!DynamicMap.mapMaximized)DynamicMap.i.Maximize();
        }
        static void Return()
        {
            if(VcsVehicle.Active||VcsVehicle.Pending)VcsVehicle.Release();
            VcsManifest.Cancel();
            if(VcsLink.Local||VcsLink.Pending)VcsLink.Release();
            Vcs.Roster=false;
        }
        static void ToggleGroup()
        {
            if(!DynamicMap.mapMaximized||!user)return;
            D.Toggle(Vcs.Selected(),user);
        }
        static void FormationButton(byte op,string name,string text,bool append=false)
        {
            var id=goal;var block=D.PlatoonBlock(user,id,op);
            if(block!=null)
            {
                Add(name,D.PlatoonPending?"Sending":"Unavailable",block,null);
                return;
            }
            Add(name,op==D.PlatoonMove?"Map":"",text,()=>
            {
                if(op==D.PlatoonMove)Begin(append?Mark.Append:Mark.Formation,id);
                else D.PlatoonCommand(user,id,op);
            });
        }
        static void GroupPage()
        {
            if(D.AboardRows>0){CabinPage();return;}
            rosterCount=D.PlatoonRows(user,roster);
            title=D.Linked?"Platoon   /   In formation":"Platoon";
            subtitle=D.PlatoonPending?"Transmitting…":D.ShapeName+"    "+D.Spacing+" m";
            Group("Entire platoon",D.WingCount>rosterCount?D.WingCount+" following":rosterCount+" units","Issue one order to the whole formation.",()=>goal=0);
            bool found=goal==0;
            for(int i=0;i<rosterCount;i++)
            {
                int row=roster[i];uint id=D.PlatoonId(row);
                Unit u=D.PlatoonUnit(row,user);
                bool here=u&&(u==VcsVehicle.Local||team&&team.Vehicle==u);
                string name=u&&u.definition?u.definition.unitName:"Unavailable";
                var squad=u?u.GetComponent<Squad>():null;
                if(squad)name=squad.Spec.Name.Replace("Infantry ","");
                string state=!u?"Lost":here?(u==D.PlatoonLead?"You · Lead":"You"):u==D.PlatoonLead?"Lead":D.WingNumber(u)>0?"Follow":squad?
                    squad.AliveCount+" inf":u is GroundVehicle gv&&gv.GetHoldOrderedByPlayer()?"Hold":u.speed>1?"Moving":"AI";
                groups.Add(new Item(D.TeamName(row),state,name+"    /    "+state,()=>goal=id,detail:name));
                if(goal!=0&&goal==id)
                {
                    if(section!=i+1)scroll=highlight=0;
                    section=i+1;found=true;
                    title=D.TeamName(row)+"   /   "+name;
                }
            }
            if(!found){section=0;goal=0;scroll=highlight=0;}
            Group("Formation",D.ShapeName,"Set a layout for the units following your lead.",()=>goal=0);
            Group("Spacing",D.Spacing+" m","Set distance between elements.",()=>goal=0);
            Group("Organize","","Add or remove friendly elements through the tactical map.",()=>goal=0);
            int local=section-rosterCount;
            if(local==1)
            {
                advice="Choose a layout. Following units adjust as they move.";
                for(int i=0;i<D.ShapeCount;i++)
                {
                    int n=i;
                    Add(D.ShapeLabel(n),n==D.ShapeIndex?"Active":"","Change the formation without changing the route.",
                        ()=>D.SetShape(n),n==D.ShapeIndex,true);
                }
                return;
            }
            if(local==2)
            {
                advice="Distance between elements. Select an interval to apply it immediately.";
                for(int i=0;i<D.GapCount;i++)
                {
                    int n=i;
                    Add(D.GapLabel(n),n==D.GapIndex?"Active":"","Set element separation in metres.",()=>D.SetGap(n),n==D.GapIndex,true);
                }
                return;
            }
            if(local==3||rosterCount==0)
            {
                advice="Select one friendly unit on the tactical map, then use Commands to add it.";
                if(DynamicMap.mapMaximized)
                {
                    var selected=Vcs.Selected();
                    Unit pick=selected?selected.Vehicle:VcsVehicle.Selected();
                    if(pick)
                    {
                        bool picked=D.ContainsUnit(pick);
                        Add((picked?"Remove   /   ":"Add   /   ")+(selected?selected.Spec.Name:pick.definition.unitName),
                            "",picked?"Remove the selected element from your roster.":"Attach the selected element to your formation.",ToggleGroup);
                    }
                    else Key("Map","Select one friendly squad or vehicle");
                    if(!VcsVehicle.Active)Add("Deploy a formation","I","Open the ground forces page at an available base.",()=>D.Show(user));
                }
                else Add("Select units on the map","","Select one friendly squad or vehicle, then reopen the Platoon tab.",Map);
                for(int i=0;i<rosterCount;i++)
                {
                    int row=roster[i];var unit=D.PlatoonUnit(row,user);
                    uint id=D.PlatoonId(row);
                    if(row<0)continue;
                    Add("Remove   /   "+D.TeamName(row),unit&&unit.definition?unit.definition.unitName:"Lost",
                        "Remove the roster entry and detach it if following.",()=>D.RemoveElement(user,id));
                }
                return;
            }
            advice=D.PlatoonPending?"Waiting for platoon confirmation.":goal==0?
                "Select a unit on the left to take control or give it a separate order.":
                "Only the selected element receives this order.";
            if(goal!=0)
            {
                FormationButton(D.PlatoonControl,"Take control","Request an available seat or take the squad leader.");
                uint targetId=goal;
                Add("Select on map","","Select this unit or its transport without taking control or changing orders.",
                    ()=>D.SelectElementOnMap(user,targetId));
            }
            FormationButton(D.PlatoonForm,goal!=0?"Join formation":D.Linked?"Re-form on me":"Follow my lead",
                "On foot, nearby squads follow you. In a vehicle, AI drivers follow your vehicle.");
            FormationButton(D.PlatoonMove,"Move to point","Click a destination on the tactical map. Each unit takes its formation slot.");
            FormationButton(D.PlatoonMove,"Add waypoint","Append a point to the existing route.",true);
            FormationButton(D.PlatoonHold,"Hold position","Stop at the current position.");
            FormationButton(D.PlatoonHoldFire,"Hold fire","Suspend automatic fire without stopping movement.");
            FormationButton(D.PlatoonWeaponsFree,"Weapons free",goal==0?"Restore individual fire rules.":"Release this unit’s fire restriction.");
            if(goal==0&&D.Linked)FormationButton(D.PlatoonStop,"Break formation","End the follow order for the formation.");
            if(goal!=0)FormationButton(D.PlatoonDetach,"Stop following","Release the follower but keep it on this roster.");
            FormationButton(D.PlatoonAI,"Return to AI","Return the selected element to its own AI control.");
        }
        static void MainPage()
        {
            if(DynamicMap.mapMaximized)
            {
                title="Tactical map";subtitle="Ground forces";
                Group("Selection","","Control a unit or add it to the platoon.");
                Group("Orders","","Issue an order for the unit you are currently operating.");
                if(section==0)
                {
                    var selected=Vcs.Selected();var v=VcsVehicle.Selected();
                    if(selected||VcsManifest.Current!=null)
                    {
                        var manifest=VcsManifest.Current;
                        if(manifest!=null||selected!=team)
                            Add("Join   /   "+(manifest?.Name??selected.Spec.Name),"E","Request a soldier in the selected squad.",Vcs.TakeSelected);
                        if(VcsManifest.Count>1)
                            Add("Next squad aboard",VcsManifest.Number+" / "+VcsManifest.Count,"Browse the passenger manifest.",()=>VcsManifest.Cycle(1),false,true);
                        if(selected&&selected.Mode==SquadMode.Ground)
                            Add("Regroup squad","","Regroup the selection at your position or its leader.",()=>VcsOrders.Regroup(selected));
                    }
                    if(v&&v!=vehicle)Add("Operate   /   "+v.definition.unitName,"J","Request an available crew station.",()=>VcsVehicle.TakeSelected());
                    Unit element=selected?selected.Vehicle:v;
                    if(element)Add(D.ContainsUnit(element)?"Remove from platoon":"Add to platoon","","Only compatible friendly elements can join.",ToggleGroup);
                    if(team||selected||VcsManifest.Current!=null)Add("Squad roster","","Inspect the selected squad.",()=>Vcs.Roster=true);
                    if(!vehicle)Add("Ground forces","I","Deploy squads or vehicles at a friendly base.",()=>D.Show(user));
                    advice="Select a friendly map icon to see its available actions.";
                    return;
                }
                if(GlideOrders.Active)Add("Redirect squad LZ","Map","Choose a new landing point for all airborne members.",()=>Begin(Mark.Move));
                else if(VcsJourney.Aboard)Landing();
                if(vehicle)VcsVehicle.MapOption();
                else if(team&&team.Mode==SquadMode.Ground)Movement();
                if(!vehicle&&!team)Add("Manage platoon","","Choose a unit or the entire group.",()=>Change(Sheet.Platoon),false,true);
                advice="Click on the map to place an order. Right click cancels.";
                return;
            }
            if(vehicle)
            {
                VcsVehicle.BuildPage(section,Group,out title,out subtitle,out advice);
                return;
            }
            if(!team)
            {
                title="Ground forces";Group("Operations","","Choose a friendly ground unit.");
                Add("Open tactical map","","Select a unit to enter it or assign it to your platoon.",Map);
                Add("Manage platoon","","Select an element and take control.",()=>Change(Sheet.Platoon),false,true);
                return;
            }
            title=team.Spec.Name.Replace("Infantry ","");subtitle=VcsHud.RoleName(team.Members[member]);
            if(GlideOrders.Active)
            {
                Group("Landing zone","","Redirect everyone still in the air.");
                Add("Land where I’m looking","MMB","Mark visible terrain for the squad.",GlideOrders.Look);
                Add("Choose on map","Map","Pick a new squad landing zone.",()=>Begin(Mark.Move));
                advice="Release steering to follow the new landing zone. Reach depends on height.";
                return;
            }
            if(VcsJourney.Aboard)
            {
                Group("Destination","","Choose a landing area or airdrop.");
                Group("Disembark","","Coordinate the stop and leave the carrier.");
                Group("Crew stations",VcsSettings.SeatLabel,"Select a free seat. Other crew members retain control.");
                Group("Squad","","Change soldier, review your unit or leave control.");
                if(section==0)Landing();
                else if(section==1)
                {
                    var keys=new VcsDismount.Legend(false);
                    var state=VcsJourney.Direct?VcsJourney.Phase:"";
                    if(keys.MainLive)Add(keys.MainAction,keys.MainKey,"The rest of the squad follows the normal exit sequence.",()=>VcsOrders.Use(team));
                    if(VcsJourney.Direct)Add("Cancel stop","Backspace",state,()=>VcsJourney.Door(cancel:true));
                    else if(VcsJourney.RopeOption)Add("Prepare fast rope","","Ask the crew for a low hover.",()=>VcsJourney.Door(true));
                    Add("Contact crew","U","Check the request or send a message to the pilot.",VcsTransport.Open);
                    advice="F stands or sits. Walk toward an open exit to step out.";
                }
                else if(section==2)VcsVehicle.Stations();
                else TeamActions();
                return;
            }
            if(team.Mode!=SquadMode.Ground)
            {
                Group("Squad","","View the team during deployment.");TeamActions();return;
            }
            bool riding=VcsMotorcycle.Active;
            Group("Movement","","Follow, hold, rally or set a destination.");
            if(!riding)
            {
                Group("Engagement","","Orders use your current line of sight.");
                Group("Support","","Request cargo, transport, casualty pickup or air support.");
                Group("Equipment","","Change equipment or open a specialist station.");
            }
            else Group("Motorcycle","","Manage the engine and dismount.");
            Group("Squad","","Change soldier or return to spectator view.");
            if(!riding)Group("Medical","","Care for a casualty or call for evacuation.");
            if(!riding&&SupportTeams.Engineer(team.Spec))
            {
                Group("Engineering","","Build a field position or repair a friendly unit.");
                if(section==6){EngineerPage();return;}
            }
            if(section==0)Movement();
            else if(riding&&section==1)
            {
                var state=VcsMotorcycle.Local?.Phase;
                bool run=state==VcsMotorcycle.Ignition.Running;
                if(state!=VcsMotorcycle.Ignition.Starting)
                    Add(run?"Stop engine":"Start engine","R","Turn the ignition.",()=>VcsMotorcycle.Request(run?VcsMotorcycle.Key.Stop:VcsMotorcycle.Key.Start));
                Add("Dismount","E","Stop first, then step off the motorcycle.",()=>VcsMotorcycle.Request(VcsMotorcycle.Key.Dismount));
            }
            else if(riding||section==4)TeamActions();
            else if(section==5)
            {
                MedicalFlight();
                Task(VcsMedical.Dragging(team.Members[member])?"Release casualty":"Drag casualty",TacticalTask.Drag,"Move a nearby casualty to cover.","K");
                Key("Hold J","Treat a nearby casualty","Stay beside the casualty until treatment is complete.");
            }
            else if(section==1)
            {
                advice="Aim before opening this menu. Hold middle mouse for quick orders.";
                Task("Designate contact",TacticalTask.Designate,"Mark the hostile unit under your aim.","MMB");
                Task(team.HoldFire?"Weapons free":"Hold fire",TacticalTask.HoldFire,"Change the squad’s rules of engagement.");
                Task("Suppress",TacticalTask.Suppress,"Direct fire at the selected contact or ground.");
                Task("Assault",TacticalTask.Assault,"Advance on the point you are facing.");
                Task("Defend",TacticalTask.Defend,"Defend the marked position or your current location.");
                Task("Spread out",TacticalTask.Spread,"Increase the squad’s separation.");
                Task("Take cover",TacticalTask.Cover,"Move to nearby cover.");
            }
            else if(section==2)
            {
                if(SupplyMenu())return;
                advice="Aim binoculars at terrain for area support. E selects individual targets. X clears them.";
                Add("Cargo Delivery","","Choose aircraft, cargo and delivery location.",OpenSupplies,keep:true);
                Add("Reinforcements","","Request troops or a dedicated support aircraft.",D.Reinforce);
                if(VcsRecon.SupportActive)Add("Cancel air support","X","Recall the aircraft from this task.",VcsRecon.CancelSupport);
                Add(VcsTransport.CommandLabel(team) switch {"MY RIDE"=>"Transport status","TRACK RIDE"=>"Track transport",_=>"Request transport"},"U","Request a ride or check an active dispatch.",VcsTransport.Open);
                if(VcsTransport.ReturnCount>0)Add("Purchased transports",VcsTransport.ReturnCount.ToString(),
                    "Return an empty vehicle to base for a refund.",VcsTransport.OpenReturns,keep:true);
                MedicalFlight();
                Task(VcsMedical.Dragging(team.Members[member])?"Release casualty":"Drag casualty",TacticalTask.Drag,"Move a nearby casualty to cover.","K");
                Key("Hold J","Treat a nearby casualty","Stay beside the casualty until treatment is complete.");
                if(VcsKit.Optical||VcsRecon.Lasing(team))
                {
                    Task(VcsRecon.Lasing(team)?"End designation":"Laser designation",TacticalTask.Laser,"Share a visible hostile target with friendly aircraft.","L");
                    if(VcsKit.Optical)Task("Request air support",TacticalTask.Strike,"Aim at terrain or select contacts with E. Choose flights and weapons, or press N again for automatic AI. X cancels.","N");
                }
                if(VcsKit.Available(team.Members[member],3))
                {
                    if(VcsKit.Slot==3)Add("Request indirect fire","LMB","Use your current line of sight to request three rounds.",()=>VcsTools.RequestSupport(team));
                    else Add("Equip binoculars","B","Aim at a target or ground, then click to request three rounds.",()=>VcsKit.Equip(3));
                }
            }
            else
            {
                advice="Select equipment here or press its number while on foot.";
                var m=team.Members[member];
                if(VcsKit.Dual)Add(VcsKit.TopDot?"Use "+VcsKit.PrismPower+"× prism":"Use 1× top dot",VcsInterface.SightLabel,
                    "Swap while aiming. Scroll to adjust the prism from 4× to 8×.",VcsKit.ChangeSight);
                var issued=VcsKit.Numbers(m);
                for(int i=1;i<=issued.Count;i++)
                {
                    byte n=issued.SlotAt(i);
                    if(n==VcsKit.Count)break;
                    if(n==2&&VcsKit.PanelCapable(m))
                    {
                        Add("Fire control   /   "+VcsKit.Name(m,n),issued.Label(n),"Use the emplacement screen to choose a target.",()=>
                        {
                            if(VcsKit.Slot!=2)VcsKit.Equip(2);
                            if(VcsKit.Slot==2)VcsTube.Open(team,m);
                        },VcsKit.Slot==2);
                    }
                    else Add(VcsKit.Name(m,n),issued.Label(n),"Switch to this item.",()=>VcsKit.Equip(n),n==VcsKit.Slot);
                }
                if(issued.Number(VcsKit.Count)>0)Add(VcsFpv.Team(team)?(VcsFpv.WingTeam(team)?"Kestrel":"FPV")+" goggles   /   "+VcsFpv.Stock(team)+" left":"Recon drone",issued.Label(VcsKit.Count),"Open the team’s drone receiver.",()=>VcsScout.OpenReceiver(team));
                if(VcsMotorcycle.Near(team))Add("Mount motorcycle","E","Take the motorcycle beside you.",()=>VcsMotorcycle.Request(VcsMotorcycle.Key.Mount));
                if(issued.Number(7)>0)Add("Smoke color",VcsGrenades.Tint.ToString(),"Cycle gray, red, green, purple and yellow. All colors use the same smoke pouch.",VcsGrenades.CycleSmoke,false,true);
            }
        }
        static void Task(string caption,TacticalTask task,string hint,string key="")=>Add(caption,key,hint,()=>VcsTactical.FromMenu(team,task));
        static void Movement()
        {
            advice="Set a waypoint on the map or give an order where you are looking.";
            bool following=VcsFollow.Active(team);
            Add(following?"Resume previous orders":"Follow me",TacticalInput.FollowLabel,"Toggle follow and preserve the previous route.",()=>VcsFollow.Toggle(team));
            Add("Hold position","H","Stop the squad.",()=>VcsOrders.Hold(team));
            Add("Regroup on me","","Gather the squad around this soldier.",()=>VcsOrders.Regroup(team));
            if(!DynamicMap.mapMaximized)Add("Move where I’m looking","","Use the ground in front of you, up to 850 m.",()=>VcsOrders.Point(team));
            Add("Move to point","Map","Choose a location on the tactical map.",()=>Begin(Mark.Move));
            if(!DynamicMap.mapMaximized)Add("Open tactical map","","Right click ground to move a selected squad.",Map);
        }
        internal static void Landing()
        {
            advice="Pin a destination, then select an insertion. The pilot retains control.";
            if(!VcsJourney.Direct)
            {
                Add("Set LZ","L",
                    "Pin the destination, then choose how to deploy.",()=>VcsJourney.OpenDropMap(0));
                if(CommandLandingZones.Active!=null)Add("Use saved landing zone","","Choose how to deploy at your saved marker.",UseSavedZone);
            }
            else Add("Cancel current stop","Backspace","Cancel before setting another destination.",()=>VcsJourney.Door(cancel:true));
            if(VcsJourney.OtherPilot)Add(VcsTransport.HasMyPing?"Move cabin ping":"Ping cabin","MMB","Mark a point for the pilot and passengers. Middle-click your pin to clear it.",()=>VcsJourney.Ping(DynamicMap.mapMaximized));
            if(VcsTransport.HasMyPing)Add("Clear my ping","","Remove the marker for everyone aboard. The flight plan stays intact.",VcsTransport.RemoveMyPing);
            if(!DynamicMap.mapMaximized&&!vehicle)Add("Transport status","U","Contact the crew or review the trip.",VcsTransport.Open);
        }
        static void TeamActions()
        {
            advice="Choose a soldier in the roster. Other players keep their assignments.";
            Add("Squad roster","","Inspect squad health and switch members.",()=>{Vcs.Roster=true;Vcs.CursorIndex=VcsLink.Index;});
            Add("Next soldier","Ctrl+Tab","Switch directly to the next surviving squad member.",Vcs.SwitchMember);
            Add("Tactical map","","Select units and give orders.",Map);
            if(VcsTransport.HasTeamPing)Add("Clear team mark","","Remove your shared marker from friendly displays.",VcsTransport.RemoveTeamPing);
            if(VcsTransport.HasMyPing)Add("Clear my ping","","Remove your marker from the flight.",VcsTransport.RemoveMyPing);
        }
    }
}
