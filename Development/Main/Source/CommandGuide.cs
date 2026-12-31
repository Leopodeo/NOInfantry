using UnityEngine;
using UI=NOInfantry.Squads.VcsInterface;

namespace NOInfantry.Squads
{
    internal static partial class VcsCommand
    {
        static void Settings()
        {
            title="Display & keys";
            subtitle=UI.P.Name;
            Group("Interface","","Changes apply immediately and are saved on this computer.");
            Group("Map","","Adjust your navigation display.");
            Group("Infantry","","On foot and during boarding.");
            Group("Weapons","","Personal weapons, optics and specialist equipment.");
            Group("Crew","","Vehicle and sight controls.");
            Group("Transport","","Boarding, drop-offs and aircraft exits.");
            Group("Command","","Squad and platoon orders.");
            Group("Fire missions","","Mortars and field artillery.");
            Group("Recon drone","","Flight, observation and return.");
            Group("Ground forces","","Buying squads and vehicles.");
            Group("Controller","","Gamepad quick reference.");
            advice="Choose a section. Scroll or use the arrow keys to browse.";
            switch(section)
            {
                case 0:
                    advice="Change the layout independently of the colors.";
                    Add("Field","", "Compact map and ammunition. More detail appears as you need it.",()=>UI.Select(0),UI.Index==0,true);
                    Add("Minimal","", "Only essentials and brief changes. You can enable the map separately.",()=>UI.Select(1),UI.Index==1,true);
                    Add("Section","", "Keep squad condition, formation and equipment in view.",()=>UI.Select(2),UI.Index==2,true);
                    Add("Color",UI.P.Name,"Cycle Flight, Slate and Amber without changing the layout.",UI.CycleTone,false,true);
                    Add("Available controls",UI.LiveControls?"On":"Off","Keep current equipment, squad and crew controls along the bottom edge.",UI.ToggleControls,false,true);
                    Add("Brief hints",UI.Tips?"On":"Off","Show a brief control reminder on entering a new role.",UI.ToggleTips,false,true);
                    if(UI.Quiet)Add("Map in Minimal",UI.KeepPlot?"On":"Off","Show the map if enabled in Map settings.",UI.TogglePlot,false,true);
                    Add("Rifle sights",VcsSettings.SightLabel,"Cycle 4–8× with top dot, holographic, and iron. Precision rifles retain their scopes.",VcsSettings.CycleSight,false,true);
                    Add("Refresh custom audio","","Reload local sound replacements from BepInEx/config/BattleSpace/Audio.",
                        ()=>{VcsSoundPack.Reload();Vcs.Notify("Refreshing local audio");});
                    break;
                case 1:
                    if(vehicle&&!VcsVehicle.Door)VcsVehicle.ChartSettings();
                    else VcsSettings.ChartSettings();
                    break;
                case 2:
                    Key("W A S D","Move");Key("Shift","Hold to sprint, tap to toggle");
                    Key("C  /  Y or Z","Lower or raise stance");
                    Key("←  /  →","Lean left or right","Hold Q while aiming to lean left. Lower your sights to open commands.");
                    Key("E","Use, board or get out");Key("F","Operate a station or sit / stand");
                    Key("Tab","Squad roster");Key("Wheel","Select a soldier in the roster");Key("Click / Enter","Take the highlighted soldier","Middle click also works. Number keys select slots directly.");
                    Key("Hold J","Treat a nearby casualty");Key("K","Drag or release a casualty");
                    Key("R","Start or stop a motorcycle");Key("Space","Motorcycle brake");break;
                case 3:
                    Key("LMB  /  RMB","Fire or use  /  Aim");Key("1 to 8","Select loadout slot");
                    Key(UI.SightLabel,"4–8× prism or 1× top dot","Aim and scroll for 4×, 6× or 8×. The 1× dot keeps your last zoom setting.");
                    Key("R","Reload or start a crew reload");Key("B  /  V","Binoculars  /  Spotting scope");Key("Wheel","Change magnification or engineer recipe");
                    Key("3","Operate emplacement or open artillery panel");Key("LMB drag","Follow the reload arrows");Key("RMB","Go back one reload step");
                    Key("Hold LMB","Prepare grenade, release to throw");Key("LMB  /  R","Place charges  /  Detonate your charges");
                    Key("9","Recon drone receiver");Key("N  /  P","Vehicle thermal  /  Polarity");
                    Key("−  /  +","Adjust electronic sight gain");break;
                case 4:
                    Key(VcsSettings.SeatLabel,"Cycle seats or weapons","Weapons while aiming or slewing. Seats otherwise. Hold Shift to step back.");
                    Key("1 to 0","Select weapon directly");Key("Hold LMB","Slew the turret in the cabin or outside");
                    Key("RMB","Enter or exit the optic");Key("E","Lock, transfer or clear a target");
                    Key("R","Mark terrain for a gun");Key("X","Stop salvo or clear selected tracks");
                    Key("Space","Fire through the sight or crew display");Key("V","Set zero in the sight or during cabin slew");
                    Key("V  /  C  /  L","Roof or cabin  /  Chase  /  Target","V sets the gun zero while using the sight.");
                    Key("F  /  Alt","Focus console  /  Reach from the seat");
                    Key("N  /  P","Thermal  /  Polarity");Key("Wheel","Zoom the current camera or sight");
                    Key("G  /  H","AI gunner  /  AI driver");
                    Key("W A S D","Drive manually");Key("Home","Center view");
                    Key("Alt + drag","Pan the vehicle map");Key("Alt + click","Pick a track or destination on the active page");break;
                case 5:
                    Key("U","Request or check a transport");Key(UI.KeyText,"Destination / Pin on map / Select insertion");
                    Key("MMB","Redirect squad during HAHO / HALO","Aim at land or right-click the tactical map during descent.");
                    Key("Right click","Cancel point placement");Key("P","Open an available parachute plan");
                    Key("E","Ask for a stop, then dismount when ready");Key("F","Sit down or stand up");Key("W A S D","Walk through the cabin");
                    Key(VcsSettings.SeatLabel,"Switch to the next free crew station");Key("Hold Alt","Reach for the passenger handset");
                    Key("Alt + Y / Z","Accept a transport request as crew");Key("Alt + N","Decline a transport request as crew");break;
                case 6:
                    Key(UI.KeyText,"Open or close commands");Key("Tab","Change command tab while open");
                    Key("Right click","Close or cancel");Key("G  /  H","Follow or resume  /  Hold");
                    Key("MMB","Mark a contact, hold for quick orders");
                    Key("L  /  N","Laser or request air support through optics");
                    Key("LMB","Call 3 rounds through binoculars");Key("I","Deploy ground forces on the map");
                    Key("E  /  J","Join selected squad  /  Operate vehicle on map");
                    Key("T","Nuclear Option chat");Key(Vcs.ReturnKey,"Return control to AI");break;
                case 7:
                    Key("3","Open or stow fire control");Key("LMB","Pick a contact or the ground");
                    Key("Shift + click","Pick ground under a contact");
                    Key("Drag","Pan the plot");Key("Wheel","Zoom the plot");
                    Key("−  /  +","Set salvo size","Click the minus or plus button on the screen.");
                    Key("Enter","Confirm the fire mission");Key("X","Cease fire");
                    Key("R","Reload","Follow the prompt at the breech or tube. Drag the highlighted part in the arrow direction.");
                    break;
                case 8:
                    Key("9","Open or leave the receiver");Key("Enter  /  X","Prepare or abort launch");
                    Key("A D  /  W S","Turn or change speed");Key("↑  /  ↓","Raise or lower altitude");
                    Key("Mouse","Move gimbal");Key("Wheel","Zoom");Key("N","Thermal");
                    Key("E","Track target");Key("LMB","Orbit point");Key("C","Circle here");
                    Key("R","Return home");Key("Home","Look forward");break;
                case 9:
                    Key("I","Open deployment from the map");Key("Tab","Next category");
                    Key("Wheel","Browse units");Key("←  /  →","Change seat or vehicle variant");
                    Key("R","Cycle transport or variant");
                    Key("Space","Add element","You can also click Add element. Join Alpha puts you with the first unit.");
                    Key("×","Remove element","Click the cross on the chosen row. Delete removes the last element.");
                    Key("Enter","Deploy at the shown cost");
                    Key(UI.KeyText,"Platoon tab for orders","After joining, squads follow your soldier and vehicles follow your lead vehicle.");
                    break;
                default:
                    Key("LB","Squad orders  /  Lock from a vehicle");
                    Key("RB","Equipment on foot");Key("D-pad","Navigate commands");Key("A  /  B","Confirm  /  Cancel");
                    Key("View","Squad roster  /  Chase camera");Key("Y","Next crew seat");
                    Key("Right stick","Drone receiver or vehicle viewpoint");
                    Key("RB + View","Return control to AI");break;
            }
        }
    }
}
