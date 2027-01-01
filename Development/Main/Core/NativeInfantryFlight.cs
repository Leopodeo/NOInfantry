using System;
using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class NativeInfantryPage
    {
        private const int CabinPageSize=4;
        private int cabinPage;
        private Button showCargo,slowerTempo,newAircraftLZ,clearFlightLZ;
        private Button allCargo,clearCargo,previousCargo,nextCargo,selectAirborne,nextUnassigned;
        private Button saveZone,selectZone,frameZones,removeZone,clearAirLZ,assignActive;
        private static readonly string[] ExitLabels={"Ground","Air","Rope","Pickup"};

        private void BuildFlightPages(NativeCargoView factory)
        {
            flight=new ListPage(panel,factory,"INF aircraft controls");
            flightStatus=flight.Text("",40);
            showCargo=flight.Button("Cargo and airdrop plan",()=>ShowManifest(true));
            Skin(showCargo,true);
            flight.Row(AddFlightAction(37,"Auto deploy"),AddFlightAction(0,"Pickup"),
                AddFlightAction(Stabo.Action,"STABO"));
            flight.Row(AddFlightAction(14,"Ground"),AddFlightAction(15,"Airdrop"),AddFlightAction(16,"Rope"));
            flight.Row(AddFlightAction(FieldCabin.UnloadAction,"Unload guns"),AddFlightAction(21,"Return pilots"),
                AddFlightAction(18,"Release ropes"));
            readyTroops=AddFlightAction(20,"Ready troops");
            hotDrop=AddFlightAction(17,"Hot drop");
            flight.Row(readyTroops,hotDrop);
            jumpMode=flight.Button("Jump mode",()=>{
                if(GetTransport(out var aircraft))ParachutePlan.Cycle(aircraft);
                Refresh();
            });
            formation=AddFlightAction(10,"Airdrop formation");
            flight.Row(jumpMode,formation);
            newAircraftLZ=flight.Button("Mark aircraft LZ",()=>Begin(MapTool.LandingZone));
            clearFlightLZ=flight.Button("Clear aircraft LZ",ClearAircraftZone);
            flight.Row(newAircraftLZ,clearFlightLZ);
            for(int i=0;i<doorModes.Length;i++)
            {
                doorModes[i]=AddFlightAction((byte)(30+i),"Exit selection");
                if(i%2==1)flight.Row(doorModes[i-1],doorModes[i]);
            }
            var open=AddFlightAction(7,"Open ramp");
            var close=AddFlightAction(11,"Close ramp");
            flightDoors=AddFlightAction(19,"Side doors");
            flight.Row(open,close,flightDoors);
            slowerTempo=flight.Button("Slower",()=>{ChangeTempo(-1);Refresh();});
            tempo=flight.Button("Faster",()=>{ChangeTempo(1);Refresh();});
            flight.Row(slowerTempo,tempo);

            manifest=new ListPage(panel,factory,"INF cargo and landing zones");
            manifestStatus=manifest.Text("",40);
            var back=manifest.Button("Back to aircraft controls",()=>ShowManifest(false));
            Text(back,"Aircraft");
            allCargo=manifest.Button("Select all aboard",()=>SelectCargo(false));
            clearCargo=manifest.Button("Clear cargo selection",()=>{selectedCargo.Clear();Refresh();});
            Text(allCargo,"All");Text(clearCargo,"None");
            selectAirborne=manifest.Button("Chutes",()=>SelectCargo(true));
            manifest.Row(back,allCargo,selectAirborne,clearCargo);
            previousCargo=manifest.Button("Previous squads",()=>{cabinPage--;Refresh();});
            nextCargo=manifest.Button("Next squads",()=>{cabinPage++;Refresh();});
            manifest.Row(previousCargo,nextCargo);
            cargoRoster=NativeCargoView.Rect("Cargo roster",manifest.Content);
            var stack=cargoRoster.gameObject.AddComponent<VerticalLayoutGroup>();
            stack.spacing=3;stack.childControlHeight=true;stack.childForceExpandHeight=false;
            // The parent list sizes this stack by its preferred height. A second
            // scroll rect here would consume the map wheel over the manifest.
            foreach(var mode in new[]{Insertion.Auto,Insertion.Ground,Insertion.Parachute,Insertion.Rope})
                releaseSelected.Add(manifest.Button("Deploy selected · "+mode,()=>ReleaseCargo(mode,false)));
            manifest.Row(releaseSelected[0],releaseSelected[1]);
            manifest.Row(releaseSelected[2],releaseSelected[3]);
            assignZone=manifest.Button("Assign selected squads a landing zone",()=>Begin(MapTool.AssignZone));
            assignActive=manifest.Button("Assign active LZ",()=>AssignTeamZone(CommandLandingZones.Active?.Point,true));
            clearTeamZone=manifest.Button("Use aircraft LZ for selected squads",()=>AssignTeamZone(null));
            manifest.Row(assignZone,assignActive,clearTeamZone);
            cargoFire=manifest.Button("Hold fire",ToggleCargoFire);
            deployPlan=manifest.Button("Airdrop all assigned squads",()=>ReleaseCargo(Insertion.Parachute,true));
            manifest.Row(cargoFire,deployPlan);
            saveZone=manifest.Button("Save a landing zone",()=>Begin(MapTool.SaveZone));
            selectZone=manifest.Button("Select a saved landing zone",()=>Begin(MapTool.SelectZone));
            nextUnassigned=manifest.Button("Next team",SelectNextUnassigned);
            manifest.Row(saveZone,selectZone,nextUnassigned);
            frameZones=manifest.Button("Frame saved landing zones",FrameZones);
            removeZone=manifest.Button("Remove active landing zone",()=>{CommandLandingZones.RemoveActive();Refresh();});
            clearAirLZ=manifest.Button("Clear aircraft landing zone",ClearAircraftZone);
            manifest.Row(frameZones,removeZone,clearAirLZ);
            Text(frameZones,"Show LZs");Text(removeZone,"Delete active LZ");Text(clearAirLZ,"Clear aircraft LZ");
            Text(clearTeamZone,"Use aircraft");
            // Keep the four selection rows, jump controls and LZ tools in the
            // same map viewport. The built-in scroller remains for short HUDs.
            foreach(var button in manifest.Content.GetComponentsInChildren<Button>(true))
                button.GetComponent<LayoutElement>().preferredHeight=30;
        }

        private static bool HasParachute(CargoEntry e)=>e.Squad!=null?ParachuteKit.Available(e.Squad):ParachuteKit.Available(e.Cargo);
        private void SelectCargo(bool chutesOnly)
        {
            if(!GetTransport(out var aircraft))return;
            selectedCargo.Clear();
            foreach(var entry in CargoEntries(aircraft))
                if(!chutesOnly||HasParachute(entry))selectedCargo.Add(entry.Key);
            Refresh();
        }

        private void SelectNextUnassigned()
        {
            if(!GetTransport(out var aircraft))return;
            var entries=CargoEntries(aircraft);
            int i=Array.FindIndex(entries,e=>!e.Assigned&&ParachutePlan.Capable(e.Spec));
            if(i<0)return;
            selectedCargo.Clear();
            selectedCargo.Add(entries[i].Key);
            cabinPage=i/CabinPageSize;
            Refresh();
        }

        private void RefreshAircraft(Aircraft aircraft)
        {
            if(manifestCarrier!=aircraft)
            {
                manifestCarrier=aircraft;
                selectedCargo.Clear();
                cabinPage=0;
            }
            var entries=CargoEntries(aircraft);
            var jump=ParachutePlan.For(aircraft);
            var zone=CommandLandingZones.Active;
            string destination=zone?.Name??(jump.HasLZ?"Custom LZ":"No LZ");
            bool pods=PrimroseCompatibility.Is(aircraft.definition),kar=KarTransport.Is(aircraft.definition);
            int doors=CargoBayOccupancy.Doors(aircraft);
            bool ground=!pods&&doors!=0,air=!kar&&(pods||doors!=0);
            bool sides=ground&&!kar&&!DoorRouting.RearRampOnly(aircraft.definition)&&(doors&6)!=0;
            bool rope=ground&&!kar&&!DoorRouting.RearRampOnly(aircraft.definition)&&TransportPolicy.FastRopeEnabled;
            if(showManifest)
            {
                RefreshManifest(entries,ground,air,rope,destination,jump.HasLZ);
                return;
            }

            var cabin=new NativeTransportView.CabinOptions();
            foreach(var entry in entries)cabin.Add(entry.Spec,HasParachute(entry));
            int used=Transport.SeatsUsed(aircraft);
            int capacity=CargoBayOccupancy.MaxInfantry(aircraft,CargoBayOccupancy.ForLoadout(aircraft));
            bool pickup=ground&&used<capacity;
            bool staboCarrier=Stabo.Supported(aircraft);
            var external=staboCarrier?Stabo.Attached(aircraft):null;
            bool extraction=staboCarrier&&(external!=null||!aircraft.IsLanded());
            bool equipment=FieldCabin.HasLoad(aircraft);
            int pilots=CSAR.Count(aircraft,true)+(external!=null?CSAR.ExternalCount(aircraft):0);
            bool unload=ground&&cabin.Squads>0,drop=air&&cabin.Chutes>0;
            bool plan=drop&&cabin.Steerable>0;
            bool fast=rope&&cabin.Foot>0;
            string exit=pods?"Pods":kar?"Rear":doors==0?"No access":doors==1||DoorRouting.RearRampOnly(aircraft.definition)?"Ramp":doors==6?"Sides":"";
            flightStatus.text=used+"/"+capacity+" seats   /   "+Math.Max(0,capacity-used)+" free\n"+
                cabin.Squads+(cabin.Squads==1?" squad":" squads")+(exit!=""?"   /   "+exit:"")+
                (plan?"   /   "+destination:"")+(pilots>0?"   /   Pilots "+pilots:"");
            Show(showCargo,entries.Length>0||CommandLandingZones.HasZones||jump.HasLZ);
            Show(flightActions[37],unload||drop);
            Text(flightActions[37],"Auto deploy all");
            Show(flightActions[0],pickup&&!extraction);
            Text(flightActions[0],"Pick up troops");
            var stabo=flightActions[Stabo.Action];
            Show(stabo,extraction);
            stabo.interactable=external==null||external.External?.Phase==StaboFlight.Stage.Suspended;
            Text(stabo,external==null?"STABO pickup":"STABO set down");
            Show(flightActions[14],unload);Show(flightActions[15],drop);Show(flightActions[16],fast);
            Text(flightActions[14],"Ground "+cabin.Squads);
            var minimum=Transport.MinimumJumpHeight(plan?jump.Mode:(byte)0);
            Text(flightActions[15],drop&&aircraft.radarAlt<minimum?"Min "+Mathf.CeilToInt(minimum)+" m AGL":"Airdrop "+cabin.Chutes);
            Text(flightActions[16],"Rope "+cabin.Foot);
            Show(flightActions[FieldCabin.UnloadAction],equipment);
            Show(flightActions[21],pilots>0);
            Show(flightActions[18],PhysicalRopes.Deployed(aircraft));
            Show(readyTroops,unload&&cabin.Foot>0);Show(hotDrop,unload);
            Text(readyTroops,TransportReadiness.Ordered(aircraft)?"Seat troops":"Ready troops");
            Text(hotDrop,Transport.HotDrop(aircraft)?"Hot drop ON":"Hot drop OFF");
            Show(formation,drop);Show(jumpMode,plan);Show(newAircraftLZ,plan);
            Show(clearFlightLZ,zone!=null||jump.HasLZ);
            Text(clearFlightLZ,zone!=null?"Delete "+zone.Name:"Clear aircraft LZ");
            Text(formation,Transport.PatternName(aircraft));
            Text(jumpMode,"Jump / "+ParachutePlan.Name(jump.Mode));
            SetToolLabel(newAircraftLZ,MapTool.LandingZone,"Mark aircraft LZ");
            bool ramp=ground&&!kar&&(doors&1)!=0||equipment;
            Show(flightActions[7],ramp);Show(flightActions[11],ramp);Show(flightDoors,sides);
            Text(flightDoors,IbisDoors.Manual(aircraft)?"Free sides":"Open sides");
            for(int i=0;i<doorModes.Length;i++)
            {
                bool offered=sides&&doors==7&&(i==0?unload:i==1?drop:i==2?fast:pickup);
                Show(doorModes[i],offered);
                if(offered)Text(doorModes[i],ExitLabels[i]+" / "+DoorRouting.Name(DoorRouting.Choice(aircraft,(DoorOperation)i)));
            }
            bool host=NetworkManagerNuclearOption.IsLoaded&&NetworkManagerNuclearOption.i.Server.Active;
            Show(tempo,host&&(pickup||unload||drop));Show(slowerTempo,tempo.gameObject.activeSelf);
            Text(slowerTempo,"Tempo -");Text(tempo,"Tempo +   "+DeploymentTempo.Value.ToString("F2")+"x");
            tempo.interactable=DeploymentTempo.Value<2f;
            slowerTempo.interactable=DeploymentTempo.Value>.5f;
        }

        private static bool CanRelease(CargoEntry e,Insertion mode)
        {
            if(mode==Insertion.Parachute)return HasParachute(e);
            if(mode==Insertion.Rope)return !Motorbikes.Is(e.Spec);
            return true;
        }

        private void RefreshManifest(CargoEntry[] entries,bool ground,bool air,bool rope,string destination,bool hasLZ)
        {
            // Selections follow cargo identity across pages. A removed row never
            // transfers its selection to the next passenger in the manifest.
            selectedCargo.IntersectWith(entries.Select(entry=>entry.Key));
            var selected=entries.Where(entry=>selectedCargo.Contains(entry.Key)).ToArray();
            int pages=Math.Max(1,(entries.Length+CabinPageSize-1)/CabinPageSize);
            cabinPage=Mathf.Clamp(cabinPage,0,pages-1);
            int start=cabinPage*CabinPageSize;
            int visible=Math.Min(CabinPageSize,entries.Length-start);
            int chutes=entries.Count(HasParachute);
            int airSelected=selected.Count(HasParachute);
            int foot=selected.Count(e=>!Motorbikes.Is(e.Spec));
            int steerable=selected.Count(e=>ParachutePlan.Capable(e.Spec));
            int assigned=entries.Count(e=>e.Assigned);
            var active=CommandLandingZones.Active;

            manifestStatus.text=selected.Length+" of "+entries.Length+" selected  /  "+destination+"\n"+
                (entries.Length==0?"No squads aboard.":selected.Length==0?"Select teams to deploy or mark their LZ.":
                    (air?airSelected+" with chutes   /   ":"")+assigned+" assigned in cabin");
            cargoRoster.gameObject.SetActive(visible>0);
            Show(previousCargo,pages>1);Show(nextCargo,pages>1);
            previousCargo.interactable=cabinPage>0;
            nextCargo.interactable=cabinPage+1<pages;
            Text(previousCargo,"Previous");Text(nextCargo,"Next   "+(cabinPage+1)+"/"+pages);
            Show(allCargo,entries.Length>0);Show(clearCargo,entries.Length>0);
            bool nextTeam=air&&assigned>0&&entries.Any(e=>!e.Assigned&&ParachutePlan.Capable(e.Spec));
            Show(selectAirborne,air&&chutes>0&&chutes<entries.Length);
            Show(nextUnassigned,nextTeam);
            allCargo.interactable=selected.Length<entries.Length;
            clearCargo.interactable=selected.Length>0;

            for(int i=0;i<visible;i++)
            {
                var entry=entries[start+i];
                bool chosen=selectedCargo.Contains(entry.Key);
                GlobalPosition point;
                bool custom=entry.Squad!=null?TeamLandingZones.TryGet(entry.Squad,out point):TeamLandingZones.TryGet(entry.Cargo,out point);
                string kit=custom?CommandLandingZones.NameFor(point):
                    air&&HasParachute(entry)?(ParachutePlan.Capable(entry.Spec)?"Para":"Chute"):"";
                var size=entry.Squad!=null?entry.Squad.AliveCount:entry.Cargo.definition.unitPrefab.GetComponent<Squad>().Members.Length;
                string row=(chosen?"[X] ":"[ ] ")+(start+i+1)+" "+entry.Spec.Name+" ("+size+")"+(kit!=""?" / "+kit:"");
                SetRow(cargoRows,i,cargoRoster,row,()=>{
                    if(!selectedCargo.Add(entry.Key))selectedCargo.Remove(entry.Key);
                    Refresh();
                });
                cargoRows[i].GetComponent<LayoutElement>().preferredHeight=32;
                var caption=cargoRows[i].GetComponentInChildren<TMP_Text>(true);
                caption.alignment=TextAlignmentOptions.MidlineLeft;
                caption.margin=new Vector4(6,1,3,1);caption.enableWordWrapping=false;caption.fontSizeMin=11;
                caption.color=chosen?Accent:Soft;
                var tint=chosen?Active:Tile;
                if(cargoRows[i].colors.normalColor!=tint)NativeCargoView.Tint(cargoRows[i],tint);
            }
            HideRows(cargoRows,visible);
            void ReleaseOption(int i,bool visibleMode,string title,int count)
            {
                var control=releaseSelected[i];
                Show(control,visibleMode&&count>0);
                Text(control,title+" ("+count+")");
            }
            ReleaseOption(0,ground,"Auto",selected.Length);
            ReleaseOption(1,ground,"Ground",selected.Length);
            ReleaseOption(2,air,"Airdrop",airSelected);
            ReleaseOption(3,rope,"Fast rope",foot);
            var carried=selected.Where(e=>e.Squad!=null).Select(e=>e.Squad).ToArray();
            Show(cargoFire,carried.Length>0);
            Text(cargoFire,carried.All(s=>s.HoldFire)?"Weapons free":"Hold fire");
            Show(deployPlan,air&&assigned>0);
            Text(deployPlan,"Drop assigned "+assigned);
            bool canAssign=air&&steerable>0;
            Show(assignZone,canAssign);
            SetToolLabel(assignZone,MapTool.AssignZone,"Pick team LZ");
            Show(assignActive,canAssign&&active!=null);
            if(active!=null)Text(assignActive,"Use "+active.Name);
            Show(clearTeamZone,canAssign&&selected.Any(e=>e.Assigned));
            Show(saveZone,air);
            SetToolLabel(saveZone,MapTool.SaveZone,canAssign?"Save + assign LZ":"Save LZ");
            Show(selectZone,CommandLandingZones.HasZones);
            SetToolLabel(selectZone,MapTool.SelectZone,"Activate LZ");
            Show(frameZones,CommandLandingZones.HasZones);
            Show(removeZone,active!=null);
            Show(clearAirLZ,active==null&&hasLZ);
        }

        private void ToggleCargoFire()
        {
            if(!GetTransport(out var aircraft))return;
            var squads=Transport.Carried(aircraft).Where(selectedCargo.Contains).ToArray();
            byte order=squads.All(s=>s.HoldFire)?(byte)16:(byte)15;
            foreach(var squad in squads)SquadNet.RequestSquad(squad.Vehicle.persistentID.Id,order,0);
            Refresh();
        }

        private void ReleaseCargo(Insertion mode,bool planOnly)
        {
            if(!GetTransport(out var aircraft)||manifestCarrier!=aircraft)return;
            var entries=CargoEntries(aircraft).Where(entry=>(planOnly?entry.Assigned:selectedCargo.Contains(entry.Key))&&
                CanRelease(entry,mode)).ToArray();
            if(entries.Length==0)
            {
                SetFeedback(MapOrderReceipt.State.Rejected,"Select eligible cargo aboard this aircraft.");
                return;
            }
            // Never replace a per-team order with the aircraft-wide deploy
            // action, even when only one team remains aboard.
            if(mode==Insertion.Parachute||mode==Insertion.Auto)CommandLandingZones.ForRelease(aircraft);
            foreach(var entry in entries)
                if(entry.Squad!=null)SquadNet.RequestSquad(entry.Squad.Vehicle.persistentID.Id,
                    mode==Insertion.Auto?(byte)20:(byte)(3+(int)mode),0);
                else SquadNet.RequestFresh(aircraft,entry.Cargo,mode);
            Refresh();
        }

        private void AssignTeamZone(GlobalPosition? position,bool requireZone=false)
        {
            if(!GetTransport(out var aircraft)||manifestCarrier!=aircraft)return;
            var chosen=CargoEntries(aircraft).Where(e=>selectedCargo.Contains(e.Key)&&ParachutePlan.Capable(e.Spec)).ToArray();
            if(chosen.Length==0||requireZone&&!position.HasValue)
            {
                SetFeedback(MapOrderReceipt.State.Rejected,"Select airborne teams and a valid landing zone.");
                return;
            }
            TeamLandingBatch.Request(aircraft,chosen.Where(e=>e.Squad!=null).Select(e=>e.Squad),
                chosen.Where(e=>e.Cargo!=null).Select(e=>e.Cargo),position);
            Refresh();
        }

        private void ClearAircraftZone()
        {
            if(!GetTransport(out var aircraft))return;
            if(CommandLandingZones.Active!=null)CommandLandingZones.RemoveActive();
            else ParachutePlan.Request(aircraft,ParachutePlan.For(aircraft).Mode,false,default);
            Refresh();
        }

        private bool CommitFlightZone(MapTool chosen,GlobalPosition point,Vector2 screen)
        {
            if(chosen==MapTool.SaveZone)
            {
                var before=CommandLandingZones.Active;
                string result=CommandLandingZones.Add(point);
                var after=CommandLandingZones.Active;
                if(after==before||after==null)SetFeedback(MapOrderReceipt.State.Rejected,result);
                else if(showManifest&&GetTransport(out var carrier)&&manifestCarrier==carrier&&
                    CargoEntries(carrier).Any(e=>selectedCargo.Contains(e.Key)&&ParachutePlan.Capable(e.Spec)))
                    AssignTeamZone(after.Point,true);
                else SetFeedback(MapOrderReceipt.State.Applied,result);
                return true;
            }
            if(chosen!=MapTool.SelectZone&&chosen!=MapTool.AssignZone)return false;
            var zone=NativeLandingZoneMarkers.Hovered(DynamicMap.i,screen,out int id)?
                CommandLandingZones.All.FirstOrDefault(z=>z.Id==id):null;
            if(chosen==MapTool.AssignZone)AssignTeamZone(zone?.Point??point,true);
            else if(zone!=null)CommandLandingZones.Select(zone.Id);
            else SetFeedback(MapOrderReceipt.State.Rejected,"Choose a saved landing-zone marker.");
            Refresh();
            return true;
        }
    }
}
