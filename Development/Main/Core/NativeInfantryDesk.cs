using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class NativeInfantryPage
    {
        private static readonly Color Soft=FlightStyle.Muted,Accent=FlightStyle.Accent,
            Tile=FlightStyle.Key,Active=FlightStyle.Active;
        private TMP_Text readiness,deskTitle,selectionHint,workStatus,fieldDetail,fireDetail,recipeSummary;
        private Button frameUnit,deselect,cancel,chooseUnits,accessAircraft,openPlan,dropQuick,exportLog,trace,allMortars;
        private Image workFill,projectFill;
        private ListPage projects;
        private Button[] choices;
        private bool choosingProject,contextKnown;
        private float feedbackUntil;
        private int lastContext;

        private static void Skin(Button b,bool primary=false)
        {
            b.image.color=Color.white;
            NativeCargoView.Tint(b,primary?Active:Tile);
            var t=b.GetComponentInChildren<TMP_Text>(true);
            t.enableAutoSizing=true;t.fontSizeMax=15;t.fontSizeMin=11;t.color=primary?Accent:FlightStyle.Ink;
            t.alignment=TextAlignmentOptions.Center;t.margin=new Vector4(4,1,4,1);
        }

        // Wrap each group only once. The existing controls retain their original
        // callbacks and run through the same map tools and host checks.
        private void AttachGroup(GameObject group,float sourceTop,float height)
        {
            group.transform.SetParent(support.Content,false);
            var rect=(RectTransform)group.transform;
            rect.pivot=new Vector2(0,1);
            group.AddComponent<LayoutElement>().preferredHeight=height;
            foreach(RectTransform child in rect)
            {
                var min=child.offsetMin;var max=child.offsetMax;
                child.offsetMin=new Vector2(min.x<0||child.anchorMin.x!=0?min.x:min.x-14,min.y+sourceTop);
                child.offsetMax=new Vector2(max.x>0||child.anchorMax.x!=1?max.x:max.x+14,max.y+sourceTop);
            }
        }
        private void BuildOrderDesk(NativeCargoView factory)
        {
            support=new ListPage(panel,factory,"INF actions");
            var rule=NativeCargoView.Rect("Order result divider",panel);
            rule.anchorMin=Vector2.zero;rule.anchorMax=Vector2.right;
            rule.offsetMin=new Vector2(14,97);rule.offsetMax=new Vector2(-14,98);
            var line=rule.gameObject.AddComponent<Image>();line.color=FlightStyle.Rule;line.raycastTarget=false;
            Button Bar(string label,Action action,float x,float width)
            {
                var button=factory.Button(panel,label,action);Skin(button);
                NativeCargoView.Bottom((RectTransform)button.transform,x,10,width,34);
                return button;
            }
            frameUnit=Bar("LOCATE",FrameSelection,14,115);
            deselect=Bar("DESELECT",()=>{DynamicMap.i?.UnselectAll();SwitchPage(Page.Orders);},137,126);
            chooseUnits=Bar("UNITS",()=>SwitchPage(page==Page.Roster?Page.Orders:Page.Roster),271,119);
            cancel=Bar("CANCEL MAP ORDER",()=>{
                tool=MapTool.None;shortcutCrews=null;choosingProject=false;SetFeedback(MapOrderReceipt.State.Cancelled,"Map order cancelled.");
            },14,249);
            selectionHint=support.Text("",54);
            openPlan=support.Button("Cargo and landing zones",()=>{SwitchPage(Page.Aircraft);ShowManifest(true);});
            dropQuick=support.Button("Auto deploy",()=>{if(GetTransport(out var aircraft))SquadNet.Request(aircraft,37);});
            support.Row(openPlan,dropQuick);Skin(openPlan,true);
            accessAircraft=support.Button("Open transport controls",()=>SwitchPage(Page.Aircraft));
            AttachGroup(aircraftActions,109,126);
            AttachGroup(supplyActions,249,36);
            AttachGroup(groundTransportActions,110,78);
            AttachGroup(droneActions,119,204);
            AttachGroup(squadActions,110,120);
            Skin(move,true);Skin(markPatrol,true);Skin(plan,true);
            fieldDetail=support.Text("",67);
            moveFields=support.Button("Move emplacement",()=>Begin(MapTool.MoveField));
            fieldHold=support.Button("Stop moving",()=>OrderUnits(0,SelectedFields().Where(f=>f.Mobility!=null).Select(f=>(Unit)f.Vehicle)));
            support.Row(moveFields,fieldHold);
            fieldFire=support.Button("Hold fire",()=>OrderUnits(SelectedFields().All(f=>f.HoldFire)?(byte)16:(byte)15,
                SelectedFields().Select(f=>(Unit)f.Vehicle)));
            fireDetail=support.Text("",28);
            point.transform.SetParent(support.Content,false);point.gameObject.AddComponent<LayoutElement>().preferredHeight=36;Skin(point,true);
            fireContacts=support.Button("Reported targets",()=>ShowContacts(false));
            support.Row(point,fireContacts);
            fireMode=support.Button("Fire mode",ToggleFireMode);
            clearFire=support.Button("Clear fire orders",()=>OrderUnits(MapOrderReceipt.ClearFire,IndirectMapInput.Selection(DynamicMap.i)));
            support.Row(fireMode,clearFire);
            workStatus=support.Text("",40);
            workStatus.margin=new Vector4(0,0,0,8);
            workStatus.enableAutoSizing=true;workStatus.fontSizeMin=11;workStatus.fontSizeMax=15;
            workFill=EngineerProgressBar.Create(workStatus.transform,Tile,Accent);
            buildProject=support.Button("BUILD",()=>{choosingProject=true;tool=MapTool.None;localFeedback=null;Refresh();ResetScroll();});
            Skin(buildProject,true);
            repairProject=support.Button("Repair",()=>{
                var teams=Selection(DynamicMap.i);
                if(teams.Length!=1)return;
                if(EngineeringWork.Repairing(teams[0]))
                {
                    tool=MapTool.None;EngineeringWork.CancelRepair(teams[0]);Refresh();
                }
                else Begin(MapTool.Repair);
            });
            support.Row(buildProject,repairProject);
            rescue=support.Button("Pilot rescue",()=>RescueOrder(false));
            handover=support.Button("Rescue handover",()=>RescueOrder(true));
            support.Row(rescue,handover);
            assignCrew=support.Button("Assign operators",()=>Begin(MapTool.AssignCrew));
            recallCrew=support.Button("Recall operators",RecallOperators);
            support.Row(assignCrew,recallCrew);
            demolish=support.Button("Plant charge",()=>Begin(MapTool.Demolition));
            demolitionContacts=support.Button("Building list",()=>ShowContacts(true));
            support.Row(demolish,demolitionContacts);
            swarm=support.Button("Mark swarm area",()=>Begin(MapTool.Swarm));
            smallerSwarm=support.Button("Reduce radius",()=>AdjustSwarm(-1));
            largerSwarm=support.Button("Increase radius",()=>AdjustSwarm(1));
            support.Row(smallerSwarm,largerSwarm);
            readiness=support.Text("",79);
            readiness.enableAutoSizing=true;readiness.fontSizeMax=15;readiness.fontSizeMin=12;
            allMortars=support.Button("All mortar teams",()=>{
                var teams=AllMortarsIfUnselected();
                if(teams.Length!=0)OrderUnits(SquadCommandUI.MortarAction(teams),teams.Select(s=>(Unit)s.Vehicle));
            });
            policy=support.Button("Faction navigation",()=>TransportUI.ToggleNavigationPolicy());
            exportLog=support.Button("Export LOG",()=>{
                var path=InfantryDiagnostics.Export();
                TransportUI.Notice(path.StartsWith("EXPORT FAILED")?path:"Saved to Diagnostics/"+System.IO.Path.GetFileName(path));
            });
            trace=support.Button("Trace 30 s",()=>{FrameHitchCapture.Start();Refresh();});
            support.Row(exportLog,trace);

            projects=new ListPage(panel,factory,"INF engineering");
            projects.Button("Back to orders",()=>{choosingProject=false;Refresh();ResetScroll();});
            recipeSummary=projects.Text("",38);
            recipeSummary.margin=new Vector4(0,0,0,8);
            projectFill=EngineerProgressBar.Create(recipeSummary.transform,Tile,Accent);
            choices=new Button[EngineerRecipes.Names.Length];
            for(int i=0;i<choices.Length;i++)
            {
                int id=i;
                choices[i]=projects.Button(EngineerRecipes.Names[i]+"   /   "+EngineerRecipes.Costs[i]+"   /   "+EngineerRecipes.Seconds[i]+"s",()=>{
                    if(!choices[id].interactable)return;
                    recipe=id;choosingProject=false;Begin(MapTool.BuildSite);ResetScroll();
                },37);
            }
        }
        private static Squad[] AllMortarsIfUnselected()
        {
            var icons=DynamicMap.i==null?null:F.Get<List<MapIcon>>(DynamicMap.i,"selectedIcons");
            if(icons==null||icons.Count>0||!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return Array.Empty<Squad>();
            return SquadCommandUI.MortarTeams(player.HQ,new HashSet<uint>(),false);
        }
        private ListPage ActivePage()=>choosingProject?projects:page==Page.Roster?roster:
            page==Page.Aircraft?(showManifest?manifest:flight):support;
        private void ResetScroll()
        {
            var list=ActivePage();
            if(list==null)return;
            list.Scroll.StopMovement();list.Content.anchoredPosition=new Vector2(list.Content.anchoredPosition.x,0);
        }

        private void Tabs(bool withAircraft)
        {
            int index=0;
            float width=(panel.rect.width-24f)/(withAircraft?4:3);
            for(int i=0;i<tabs.Length;i++)
            {
                var b=tabs[i];bool active=(Page)i==page,show=i!=2||withAircraft;
                b.gameObject.SetActive(show);if(!show)continue;
                var r=(RectTransform)b.transform;
                if(r.anchorMin!=Vector2.up||Mathf.Abs(r.rect.width-width+5)>.1f)
                {
                    r.anchorMin=r.anchorMax=r.pivot=Vector2.up;
                    r.anchoredPosition=new Vector2(14+index*width,-40);
                    r.sizeDelta=new Vector2(width-5,34);
                }
                index++;
                var target=active?Active:Tile;
                if(b.colors.normalColor!=target)NativeCargoView.Tint(b,target);
                b.GetComponentInChildren<TMP_Text>(true).color=active?Accent:Soft;
            }
        }
        private void RefreshDesk(Squad[] squads,FieldWeapon[] fields,Unit[] crews,int droneCount,Aircraft aircraft,int vehicles,ref string help)
        {
            if(tabs==null)return;
            if(aircraft==null&&page==Page.Aircraft){page=Page.Orders;tool=MapTool.None;}
            var icons=DynamicMap.i==null?null:F.Get<List<MapIcon>>(DynamicMap.i,"selectedIcons");
            int key=0;
            if(icons!=null)foreach(var icon in icons)if(icon!=null)key=unchecked(key*31+icon.GetInstanceID());
            bool changed=contextKnown&&lastContext!=key;
            lastContext=key;contextKnown=true;
            var team=squads.Length==1?squads[0]:null;
            bool engineer=team!=null&&SupportTeams.Engineer(team.Spec)&&team.Mode==SquadMode.Ground;
            if(changed)
            {
                if(page==Page.Orders||page==Page.Support)ResetScroll();
                if(choosingProject){choosingProject=false;nextRefresh=0;}
                if(tool==MapTool.BuildSite||tool==MapTool.Repair||tool==MapTool.AssignCrew||tool==MapTool.Demolition||tool==MapTool.BoardCarrier)tool=MapTool.None;
            }
            if(!engineer)choosingProject=false;
            if((changed||Time.unscaledTime>=feedbackUntil)&&(noticeFeedback||feedbackState!=MapOrderReceipt.State.Pending)&&pending==0&&expectedZone==null)
            {localFeedback=null;noticeFeedback=false;}
            bool actions=!choosingProject&&(page==Page.Orders||page==Page.Support);
            Tabs(aircraft!=null);
            support.Area.gameObject.SetActive(actions);
            projects.Area.gameObject.SetActive(choosingProject);
            roster.Area.gameObject.SetActive(page==Page.Roster);
            flight.Area.gameObject.SetActive(page==Page.Aircraft&&!showManifest);
            manifest.Area.gameObject.SetActive(page==Page.Aircraft&&showManifest);
            bool toolOpen=tool!=MapTool.None||choosingProject;
            Show(frameUnit,!toolOpen);Show(deselect,!toolOpen);Show(cancel,toolOpen);
            bool some=icons!=null&&icons.Count>0;
            frameUnit.interactable=deselect.interactable=some;
            if(page==Page.Roster){frameUnit.gameObject.SetActive(false);deselect.gameObject.SetActive(false);}
            else if(!some&&!toolOpen){frameUnit.gameObject.SetActive(false);deselect.gameObject.SetActive(false);}
            Text(chooseUnits,page==Page.Roster?"ORDERS":"ROSTER");
            Show(chooseUnits,!toolOpen&&(page==Page.Roster||!some));
            NativeCargoView.Bottom((RectTransform)chooseUnits.transform,14,10,376,34);
            NativeCargoView.Bottom((RectTransform)frameUnit.transform,14,10,184,34);
            NativeCargoView.Bottom((RectTransform)deselect.transform,206,10,184,34);
            NativeCargoView.Bottom((RectTransform)cancel.transform,14,10,376,34);
            deskTitle.text=choosingProject?"ENGINEERING":page==Page.Aircraft?(showManifest?"CARGO & LANDING ZONES":"TRANSPORT"):
                page==Page.Roster?"FRIENDLY UNITS":page==Page.Support?"SUPPORT":"INFANTRY ORDERS";
            if(choosingProject)
            {
                int materials=SupportTeams.Materials(team);
                var work=team.GetComponent<EngineeringWork>();
                string status=work?.Status;
                EngineerProgressBar.Show(projectFill,work);
                recipeSummary.text="Project   /   Supplies   /   Time";
                summary.text=team.Spec.Name+"   /   "+materials+" supplies\n"+(status??"Waiting for engineers");
                for(int i=0;i<choices.Length;i++)
                    choices[i].interactable=materials>=EngineerRecipes.Costs[i]&&status=="Ready";
                help="Choose a project, then click a site on the map.";
            }
            else if(actions)RefreshActions(squads,fields,crews,droneCount,vehicles,aircraft,team,engineer,ref help);
            else if(page==Page.Aircraft)
            {
                summary.text=aircraft.definition.unitName+"\n"+(showManifest?"Select the teams for your next order.":"Choose a deployment or edit cargo orders.");
                RefreshAircraft(aircraft);
                if(tool==MapTool.None)help=showManifest?"Select teams and give them a destination or deploy directly.":"Use Cargo for individual teams and landing zones.";
            }
            else
            {
                RefreshRoster();
                if(browsingContacts)deskTitle.text="REPORTED CONTACTS";
                if(tool==MapTool.None)help="Select friendly units here. Open Orders for their controls.";
            }
            ActivePage().SyncRows();
        }
        private void RefreshActions(Squad[] squads,FieldWeapon[] fields,Unit[] crews,int droneCount,int vehicles,
            Aircraft aircraft,Squad team,bool engineer,ref string help)
        {
            bool utility=page==Page.Support;
            bool handlers=droneCount==0;
            bool guns=crews.Length>0&&handlers;
            bool devices=fields.Length>0&&handlers;
            bool solo=team!=null&&handlers&&fields.Length==0;
            bool idle=squads.Length==0&&fields.Length==0&&vehicles==0&&droneCount==0&&!guns;
            bool pilot=idle&&aircraft!=null&&!utility;
            if(idle&&!utility)
            {
                if(aircraft!=null)summary.text=aircraft.definition.unitName+"\nChoose a team or use the aircraft controls.";
                else if(!supplyActions.activeSelf)summary.text="Select friendly units on the map\nor find a squad in the roster.";
            }
            Show(openPlan,pilot);Show(accessAircraft,pilot);
            Show(dropQuick,pilot&&(Transport.Fresh(aircraft).Length>0||Transport.Carried(aircraft).Any()));
            if(pilot&&tool==MapTool.None)help="Use Aircraft for deployment, pickup and door options.";
            bool hint=idle&&(utility||!pilot&&!supplyActions.activeSelf);
            selectionHint.gameObject.SetActive(hint);
            selectionHint.text=utility?"Select a unit for specialist actions. Faction settings affect all friendly squads.":
                "Right-click to move. Shift + right-click adds a waypoint. Select a squad to see its other orders.";
            if(!utility&&idle&&!pilot&&tool==MapTool.None&&!supplyActions.activeSelf)help="Open Roster to find and select units by name.";
            if(!utility&&squads.Length>0&&!guns&&handlers&&tool==MapTool.None)
                help="Right-click to move or board a friendly carrier. Shift + right-click adds a waypoint.";
            if(!utility&&vehicles>0&&tool==MapTool.None)help="Select the infantry to order them back aboard.";
            if(devices&&squads.Length==0)
            {
                var field=fields[0];
                summary.text=fields.Length==1?field.Vehicle.unitName+"\n"+
                    field.AssignedCrew+"/"+field.RequiredCrew+" operators   /   "+(field.HoldFire?"Hold fire":"Weapons free"):
                    fields.Length+" emplacements\n"+fields.Sum(f=>f.AssignedCrew)+" operators assigned";
                if(tool==MapTool.None&&!guns)help="Select an infantry squad and choose Assign operators to crew a nearby gun.";
            }
            fieldDetail.gameObject.SetActive(devices);
            if(devices)
            {
                var f=fields[0];
                fieldDetail.text=fields.Length==1?f.Status+"\n"+f.EngagementStatus+
                    (f.Kind==3&&f.Gun!=null?"   /   "+f.Gun.GetAmmoTotal()+" shells":""):
                    fields.Count(field=>field.AssignedCrew>=field.RequiredCrew)+" fully staffed";
            }
            readiness.gameObject.SetActive(solo&&!utility);
            if(solo&&!utility)
            {
                string task=team.Spec.HasMortar?MortarFireControl.Status(team):SFRescue.Capable(team)?
                    (team.AutoRescue?"Pilot rescue":"Regular orders"):(MapRoutes.Count(team)>0?"Waypoints   "+MapRoutes.Count(team):"Equipment");
                readiness.text=task+"\n"+CombatBalance.Equipment(team);
            }
            bool mobile=devices&&fields.Any(f=>f.Mobility!=null);
            Show(moveFields,mobile);Show(fieldHold,mobile&&(squads.Length==0||utility));
            Show(fieldFire,devices&&(squads.Length==0||utility));
            Text(fieldFire,fields.All(f=>f.HoldFire)?"Emplacements / weapons free":"Emplacements / hold fire");
            fireDetail.gameObject.SetActive(guns);Show(fireMode,guns);Show(clearFire,guns);Show(fireContacts,guns);
            if(guns)
            {
                int auto=crews.Count(u=>u.GetComponent<FieldWeapon>() is FieldWeapon f?f.AutomaticFire:u.GetComponent<Squad>() is Squad s&&s.MortarAutomatic);
                fireDetail.text="Indirect fire   /   "+(auto==0?"Manual":auto==crews.Length?"Automatic":"Mixed modes");
                Text(fireMode,auto==crews.Length?"Switch to manual":"Switch to auto");
                clearFire.interactable=crews[0].HQ.Value is FactionHQ faction&&IndirectFire.Visible(faction).Any(m=>crews.Any(u=>m.Crews.Contains(u.persistentID.Id)));
            }
            bool able=solo&&team.Mode==SquadMode.Ground;
            bool canCrew=able&&FieldEmplacements.Live.Any(f=>f!=null&&f.Vehicle!=null&&!f.Vehicle.disabled&&
                f.Vehicle.HQ.Value==team.Vehicle.HQ.Value&&f.AssignedCrew<f.RequiredCrew&&!f.Vehicle.IsSlung()&&
                FieldCabin.CarrierId(f)==0&&(f.transform.position-team.transform.position).sqrMagnitude<=500f*500f);
            Show(assignCrew,canCrew);
            Show(recallCrew,handlers&&(fields.Any(f=>f.AssignedCrew>0)||squads.Any(s=>FieldOperators.Count(s)>0)));
            var teams=handlers?squads.Where(SFRescue.Capable).ToArray():Array.Empty<Squad>();
            Show(rescue,teams.Length>0);Show(handover,teams.Length>0);
            Text(rescue,teams.Any(s=>!s.AutoRescue)?"Enable pilot rescue":"Disable pilot rescue");
            Text(handover,teams.Any(s=>!s.FieldRescueCredit)?"Field rescue":"Escort to base");
            bool construction=engineer&&solo;
            Show(buildProject,construction);Show(repairProject,construction);workStatus.gameObject.SetActive(construction);
            if(construction)
            {
                var work=team.GetComponent<EngineeringWork>();
                workStatus.text=work&&work.TryProgress(out var project)?project.Label:SupportTeams.Materials(team)+" supplies   /   Ready";
                EngineerProgressBar.Show(workFill,work);
                bool repairing=EngineeringWork.Repairing(team);
                repairProject.interactable=repairing||work&&!work.TryProgress(out _)&&SupportTeams.Materials(team)>0;
                Text(repairProject,repairing?"Cancel repair":tool==MapTool.Repair?"Cancel selection":"Repair");
                Text(buildProject,tool==MapTool.BuildSite?"Change project":"Build");
            }
            bool demolition=able&&Demolition.Capable(team);
            Show(demolish,demolition);Show(demolitionContacts,demolition);
            Show(swarm,droneCount>=2);Show(smallerSwarm,droneCount>=2);Show(largerSwarm,droneCount>=2);
            if(droneCount>=2)Text(swarm,"Mark swarm area   /   "+swarmRadius.ToString("F0")+" m");
            var mortars=utility?AllMortarsIfUnselected():Array.Empty<Squad>();
            Show(allMortars,mortars.Length>0);
            if(mortars.Length>0)Text(allMortars,"All "+mortars.Length+" mortar teams   /   "+
                (SquadCommandUI.MortarAction(mortars)==7?"Set auto":"Set manual"));
            bool policyOn=TransportUI.Policy(out var player,out bool currentPolicy);
            Show(policy,utility&&policyOn);
            if(utility&&policyOn)Text(policy,TransportUI.OffersHold(player,currentPolicy)?"All squads / Hold position":"All squads / Follow objectives");
            Text(trace,FrameHitchCapture.Active?"Stop trace":"Trace 30 s");
        }
    }
}
