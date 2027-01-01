using UnityEngine;
using UI=NOInfantry.Squads.VcsInterface;

namespace NOInfantry.Squads
{
    internal static partial class VcsCommand
    {
        static void Settings()
        {
            title="Display & keys";
            string receiver=VcsKit.DroneKey;
            if(string.IsNullOrEmpty(receiver))receiver="UAS key";
            subtitle=UI.P.Name;
            Group("Interface","","Changes apply immediately and are saved on this computer.");
            Group("Map","","Adjust your navigation display.");
            Group("Infantry","","On foot and during boarding.");
            Group("Weapons","","Personal weapons, optics and specialist equipment.");
            Group("Crew","","Vehicle and sight controls.");
            Group("Transport","","Boarding, drop-offs and aircraft exits.");
            Group("Command","","Squad and platoon orders.");
            Group("Fire missions","","Mortars and field artillery.");
            Group("Drones","","FPV, Kestrel and recon flight controls.");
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
                    Key("Q  /  E","Lean while aiming","With binoculars E selects a target. Lower your weapon to interact.");
                    Key("E","Use, board or get out");Key("F","Operate a station or sit / stand");
                    Key("F","Crew a bunker or pillbox","Use the rear hatch. Select ports with 1 to 3, or 1 to 2 on a pillbox. Press F to leave.");
                    Key("Tab","Open or close the squad roster on foot");Key("Ctrl + Tab","Next squad member","Hold Shift as well to step back.");
                    Key("Wheel","Select a soldier in the roster");Key("Click / Enter","Take the highlighted soldier","Middle click also works. Number keys select slots directly.");
                    Key("Hold J","Treat a nearby casualty");Key("K","Drag or release a casualty");
                    Key("R","Start or stop a motorcycle");Key("Space","Motorcycle brake");break;
                case 3:
                    Key("LMB  /  RMB","Fire or use  /  Aim");Key(VcsKit.KeyRange,"Select equipment","Use the number shown beside the item. Each soldier’s list starts at 1. The number pad works too.");
                    Key(UI.SightLabel,"4–8× prism or 1× top dot","Aim and scroll for 4×, 6× or 8×. The 1× dot keeps your last zoom setting.");
                    Key("R","Reload or start a crew reload");Key("B  /  V","Binoculars  /  Spotting scope");Key("Wheel","Change magnification or engineer recipe");
                    Key("LMB  /  X","Engineer kit · repair or cancel","Aim at a friendly unit to repair, or at terrain to build. Open Engineering in Orders for nearby jobs.");
                    Key("1","Operate emplacement or open artillery panel");Key("LMB drag","Follow the reload arrows");Key("RMB","Go back one reload step");
                    Key("G","Frag / smoke","Press again to swap, X to cancel. A throw restores your previous item.");Key("Hold LMB","Prepare grenade, release to throw");Key("LMB  /  R","Place charges  /  Detonate your charges");
                    Key(receiver,"Drone receiver","LMB or Enter launches. Kestrel glides when you cut power. Keep flying with the map open, hold Alt to point at it.");
                    Key("E  /  N","Select or request air support","E selects targets. N lists pilots, aircraft and weapons. N again with none selected calls AI. X cancels.");
                    Key("N","Drone thermal","Switch between daylight and thermal in the drone feed.");
                    Key("N  /  P","Vehicle thermal  /  Polarity");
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
                    Key("Hold MMB","Transport or Support","Release on Support for Cargo Delivery or select Reinforcements to deploy AI forces.");
                    Key("U","Request or check a transport");Key(UI.KeyText,"Destination / Pin on map / Select insertion");
                    Key("MMB","Redirect squad during HAHO / HALO","Look at the ground and click the middle mouse button to redirect the squad.");
                    Key("Right click","Cancel point placement");Key("P","Open an available parachute plan");
                    Key("E","Ask for a stop, then dismount when ready");Key("Shift + E","Request a fast rope when supported");Key("F","Sit down or stand up");Key("W A S D","Walk through the cabin");
                    Key(VcsSettings.SeatLabel,"Switch to the next free crew station");Key("Hold Alt","Reach for the passenger handset");
                    Key("U","Return a paid transport","Once empty, choose Purchased transports. Your refund arrives when the carrier reaches a friendly base.");
                    Key("L","Set passenger LZ");Key("MMB","Mark for crew. Click your map pin to clear");Key("←  /  →","Browse squads aboard");Key("Alt + arrows","Browse crew requests");Key("Alt + Y / Z","Accept a transport request as crew");Key("Alt + N","Decline a transport request as crew");break;
                case 6:
                    Key(UI.KeyText,"Open or close commands");Key("Tab","Change command tab while open");
                    Key("Right click","Close or cancel");Key("Movement","Follow or resume");Key("H","Hold position");
                    Key("MMB","Share a point or focus, hold for orders");
                    Key(UI.KeyText,"Missions","Track active requests or return a purchased passenger transport.");
                    Key("Support","Reinforcements","Choose Air support to buy a dedicated AI aircraft and select its stores.");
                    Key("Support","Cargo Delivery","Cargo costs full price. The flight costs 20% of the aircraft price.");
                    Key("Medical","Request MEDEVAC","If no crew accepts, choose a quoted helicopter or retry a free pickup.");
                    Key("L  /  N","Laser or request air support through optics");
                    Key("LMB","Call 3 rounds through binoculars");Key("I","Deploy ground forces on the map");
                    Key("E  /  J","Join selected squad  /  Operate vehicle on map");
                    Key("T","Nuclear Option chat");Key(Vcs.ReturnKey,"Return control to AI");break;
                case 7:
                    Key("1","Open or stow fire control","With a launcher or another item selected, return to the gun first.");Key("LMB","Pick a contact or the ground");
                    Key("Shift + click","Pick ground under a contact");
                    Key("Drag","Pan the plot");Key("Wheel","Zoom the plot");
                    Key("−  /  +","Set salvo size","Click the minus or plus button on the screen.");
                    Key("Enter","Confirm the fire mission");Key("X","Cease fire");
                    Key("R","Reload","Follow the prompt at the breech or tube. Drag the highlighted part in the arrow direction.");
                    break;
                case 8:
                    Key(receiver,"Open or leave the receiver","Use the last loadout number marked UAS. Return to your soldier while the drone stays airborne.");
                    Key("LMB / Enter","Launch FPV or Kestrel","Start with four quadcopters or two fixed-wing aircraft. Nearby supplies can replace spent drones.");
                    Key("Mouse","FPV roll and pitch","Move sideways to bank, up or down to pitch. A bank turns the Kestrel as it flies.");
                    Key("A  /  D","Yaw left or right");Key("W  /  S","Power or reverse","The quad can reverse thrust. The Kestrel cuts power and glides.");
                    Key("Hold Alt","Use the map pointer","While the map is open, release Alt to steer with the mouse. Power and yaw stay available.");
                    Key("N","Switch thermal view");Key("Hold X","Discard FPV or Kestrel","Hold for 0.8 seconds. Leaving the receiver with its loadout key keeps the aircraft.");
                    Key("Enter  /  X","Recon launch or abort");
                    Key("A D  /  W S","Recon turn or speed");Key("↑  /  ↓","Raise or lower altitude");
                    Key("Mouse","Move recon gimbal");Key("Wheel","Zoom");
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
                    Key("Tap RB","Select grenade","Tap again to switch between frag and smoke.");
                    Key("Hold RB","Equipment wheel","Move the right stick to select. Release without selecting to cancel.");
                    Key("D-pad","Navigate commands");Key("A  /  B","Confirm  /  Cancel");
                    Key("View","Squad roster  /  Chase camera");Key("Y","Next crew seat");
                    Key("LT + View","Next squad member","Switch to the next available soldier on foot or aboard a transport.");
                    Key("Right stick","Drone receiver or vehicle viewpoint");
                    Key("RB + View","Return control to AI");break;
            }
        }
    }
}
