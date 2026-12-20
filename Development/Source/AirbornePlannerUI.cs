using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class SquadCommandUI
    {
        private sealed class DropEntry
        {
            internal Squad Squad;
            internal MountedUnit Cargo;
            internal string Title;
            internal Sprite Icon;
            internal int Slot;
            internal GlobalPosition? Destination;
        }

        private bool planningDrop;
        private Aircraft planAircraft;
        private DropEntry[] dropEntries=Array.Empty<DropEntry>();
        private Button planToggle,planFit,planSelectAll,planDefault,planMode,planDrop,planDropSelected;
        private TMP_Text planSummary;

        private void BuildAirbornePlanner(RectTransform panel)
        {
            Button Create(string label,Action click,float left,float top,float right,float height)
            {
                var button=factory.Button(panel,label,click);
                ButtonTheme(button);
                var text=button.GetComponentInChildren<TMP_Text>(true);
                text.fontSize=15;
                text.enableWordWrapping=false;
                text.overflowMode=TextOverflowModes.Ellipsis;
                NativeCargoView.Place((RectTransform)button.transform,left,-top,right,-top-height);
                return button;
            }
            planToggle=Create("PLAN AIRDROP",ToggleDropPlanner,1238,108,-38,32);
            planFit=Create("FRAME LANDING ZONES",()=>commandMap.FitLandingZones(),1026,148,-216,34);
            planSelectAll=Create("SELECT ALL",SelectAllDropEntries,1192,148,-38,34);
            planSummary=Ink(panel,"",16,MutedTone);
            NativeCargoView.Place(planSummary.rectTransform,1026,-194,-38,-243);
            planDefault=Create("USE ACTIVE LZ",()=>{AirbornePlanningAction(13);Refresh();},1026,705,-209,36);
            planMode=Create("JUMP MODE",()=>Command(17),1199,705,-38,36);
            planDropSelected=Create("DROP SELECTED",()=>ReleasePlanned(true),1026,753,-38,38);
            planDrop=Create("DROP PLAN",()=>ReleasePlanned(false),1026,801,-38,40);
            commandMap.LandingZoneClick=ChooseLandingZone;
            commandMap.LandingZoneAssignments=LandingZoneSlots;
            commandMap.AssignLandingZoneMode=()=>planningDrop&&dropEntries.Any(Chosen)&&(mapTool==MapTool.None||mapTool==MapTool.LandingZone);
        }

        private void ToggleDropPlanner()
        {
            planningDrop=!planningDrop;
            ClearMapTools();
            if(planningDrop)
            {
                selected.RemoveWhere(id=>!dropEntries.Any(entry=>entry.Squad?.Vehicle.persistentID.Id==id));
                freshSelected.RemoveWhere(id=>!dropEntries.Any(entry=>entry.Cargo!=null&&entry.Cargo.GetInstanceID()==id));
                aboardRows.anchoredPosition=Vector2.zero;
            }
            Refresh();
        }

        private void ReadDropPlan(Aircraft carrier,MountedUnit[] manifest=null)
        {
            planAircraft=carrier;
            if(carrier==null||!Transport.Supported(carrier.definition))
            {
                dropEntries=Array.Empty<DropEntry>();
                planningDrop=false;
                return;
            }
            var entries=new List<DropEntry>();
            foreach(var squad in Transport.Carried(carrier))
                if(squad.AliveCount>0&&ParachutePlan.Capable(squad.Spec))
                    entries.Add(new DropEntry{Squad=squad,Title=squad.Spec.Name,
                        Icon=ModelAssets.IconFor(squad.SpecIndex),Destination=TeamLandingZones.TryGet(squad,out var point)?point:(GlobalPosition?)null});
            foreach(var cargo in manifest??Transport.Fresh(carrier))
                if(ParachutePlan.Capable(cargo.definition.unitPrefab.GetComponent<Squad>()?.Spec))
                    entries.Add(new DropEntry{Cargo=cargo,Title=cargo.info.weaponName,Icon=cargo.info.weaponIcon,
                        Destination=TeamLandingZones.TryGet(cargo,out var point)?point:(GlobalPosition?)null});
            for(int i=0;i<entries.Count;i++)entries[i].Slot=i+1;
            dropEntries=entries.ToArray();
            if(dropEntries.Length==0)planningDrop=false;
        }

        private bool Chosen(DropEntry entry)=>entry.Squad!=null?selected.Contains(entry.Squad.Vehicle.persistentID.Id):
            freshSelected.Contains(entry.Cargo.GetInstanceID());

        private void SelectAllDropEntries()
        {
            ClearMapTools();selected.Clear();freshSelected.Clear();
            foreach(var entry in dropEntries)
                if(entry.Squad!=null)selected.Add(entry.Squad.Vehicle.persistentID.Id);
                else freshSelected.Add(entry.Cargo.GetInstanceID());
            Refresh();
        }

        private void ToggleDropEntry(DropEntry entry)
        {
            if(entry.Squad!=null)SelectUnit(entry.Squad.Vehicle.persistentID.Id,CommandMapView.Additive);
            else SelectCargo(entry.Cargo.GetInstanceID(),CommandMapView.Additive);
        }

        private string DropDestination(DropEntry entry)
        {
            if(entry.Destination is GlobalPosition point)return CommandLandingZones.NameFor(point)+" · Assigned";
            var active=CommandLandingZones.Active;
            if(active!=null)return active.Name+" · Aircraft default";
            var plan=ParachutePlan.For(planAircraft);
            return plan.HasLZ?"Aircraft LZ · Default":"No marked LZ";
        }

        private string LandingZoneSlots(GlobalPosition point)
        {
            if(!planningDrop)return null;
            var active=CommandLandingZones.Active;
            var slots=dropEntries.Where(entry=>entry.Destination is GlobalPosition destination
                    ?CommandLandingZones.SamePoint(point,destination)
                    :active!=null&&CommandLandingZones.SamePoint(point,active.Point))
                .Select(entry=>entry.Slot).ToArray();
            if(slots.Length==0)return "No squads";
            if(slots.Length>4)return string.Join(", ",slots.Take(4))+" +"+(slots.Length-4);
            return string.Join(", ",slots);
        }

        private void ChooseLandingZone(CommandLandingZones.Zone zone)
        {
            if(zone==null)return;
            if(mapTool==MapTool.LandingZone)ClearMapTools();
            var entries=planningDrop?dropEntries.Where(Chosen).ToArray():Array.Empty<DropEntry>();
            if(entries.Length==0)CommandLandingZones.Select(zone.Id);
            else RequestLandingZone(planAircraft,entries,zone.Point);
            Refresh();
        }

        private static void RequestLandingZone(Aircraft aircraft,DropEntry[] entries,GlobalPosition point)
        {
            if(aircraft==null)return;
            TeamLandingBatch.Request(aircraft,entries.Where(entry=>entry.Squad!=null).Select(entry=>entry.Squad),
                entries.Where(entry=>entry.Cargo!=null).Select(entry=>entry.Cargo),point);
        }

        private void ReleasePlanned(bool onlySelected)
        {
            Aircraft aircraft;
            if(!GameManager.GetLocalAircraft(out aircraft)||aircraft==null||aircraft!=planAircraft)return;
            ReadDropPlan(aircraft);
            var drop=dropEntries.Where(entry=>onlySelected?Chosen(entry):entry.Destination.HasValue).ToArray();
            if(drop.Length==0)return;
            CommandLandingZones.ForRelease(aircraft);
            foreach(var entry in drop)
                if(entry.Squad!=null)SquadNet.RequestSquad(entry.Squad.Vehicle.persistentID.Id,4,0);
                else SquadNet.RequestFresh(aircraft,entry.Cargo,Insertion.Parachute);
            Refresh();
        }

        private void LayoutDropPlanner(bool show)
        {
            bool normal=show&&!planningDrop;
            planToggle.gameObject.SetActive(show&&dropEntries.Length>0);
            planToggle.GetComponentInChildren<TMP_Text>(true).text=planningDrop?"BACK":"PLAN AIRDROP";
            ButtonTheme(planToggle,planningDrop);
            if(normal)
                NativeCargoView.Place((RectTransform)planToggle.transform,794,-18,-438,-56);
            else
                NativeCargoView.Place((RectTransform)planToggle.transform,1238,-108,-38,-140);
            var open=show&&planningDrop;
            foreach(var button in new[]{planFit,planSelectAll,planDefault,planMode,planDropSelected,planDrop})
                button.gameObject.SetActive(open);
            planSummary.gameObject.SetActive(open);
            if(!open)
            {
                rosterTitle.text="Friendly units";
                return;
            }
            rosterTitle.text="Airborne plan";
            rosterTitle.gameObject.SetActive(true);
            rosterSearch.gameObject.SetActive(false);
            availableTitle.gameObject.SetActive(false);
            emptyRoster.gameObject.SetActive(false);
            listArea.gameObject.SetActive(false);
            sidebarTitle.gameObject.SetActive(false);
            NativeCargoView.Place(aboardArea,1026,-247,-38,-690);
            NativeCargoView.Place(commandMap.Viewport,24,-150,-402,-816);
            int total=dropEntries.Count(entry=>entry.Destination.HasValue);
            int chosen=dropEntries.Count(Chosen);
            planSummary.text=$"{dropEntries.Length} steerable squads aboard\n{total} assigned   ·   {chosen} selected";
            planFit.interactable=CommandLandingZones.HasZones;
            planDefault.interactable=dropEntries.Any(entry=>Chosen(entry)&&entry.Destination.HasValue);
            planDefault.GetComponentInChildren<TMP_Text>(true).text=CommandLandingZones.Active!=null?"USE ACTIVE LZ":"CLEAR ASSIGNMENT";
            planDrop.interactable=total>0;
            planDropSelected.interactable=chosen>0;
            planDrop.GetComponentInChildren<TMP_Text>(true).text=$"DROP PLAN ({total})";
            planDropSelected.GetComponentInChildren<TMP_Text>(true).text=$"DROP SELECTED ({chosen})";
            planMode.GetComponentInChildren<TMP_Text>(true).text="MODE: "+ParachutePlan.Name(ParachutePlan.For(planAircraft).Mode);
            ButtonTheme(planDrop,true);
        }
    }
}
