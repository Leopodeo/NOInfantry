using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class EngineeringWork
    {
        internal const string RepairPrompt="Click a damaged friendly vehicle, landed aircraft or structure within 500 m.";
        internal static bool Repairing(Squad s)=>s&&s.TryGetComponent<EngineeringWork>(out var work)&&
            work.TryProgress(out var p)&&p.Recipe==RepairIndex;
        internal static bool RepairIcon(Unit unit,FactionHQ faction)=>unit&&!unit.disabled&&faction&&
            unit.NetworkHQ==faction&&(unit is GroundVehicle||unit is Building||unit is Aircraft)&&
            !unit.TryGetComponent<Squad>(out _);

        internal static bool PickRepair(Squad s,GlobalPosition point,uint preferred,out string reason)
        {
            reason="Select a friendly vehicle, landed aircraft or structure.";
            if(!s||!s.Vehicle)return false;
            var faction=s.Vehicle.NetworkHQ;
            Unit target=null;
            if(preferred!=0&&new PersistentID{Id=preferred}.TryGetUnit(out var unit)&&RepairIcon(unit,faction))
                target=unit;
            // Some friendly units have no selectable icon. Check only cells
            // bordering this click, once, and never override an exact pick.
            if(!target&&BattlefieldGrid.gridLookup!=null)
            {
                var at=point.ToLocalPosition();
                var span=new Vector3(20,0,20);
                float nearest=20f*20f;
                if(BattlefieldGrid.TryGetGridXY((at-span).ToGlobalPosition(),out int x0,out int y0)&&
                   BattlefieldGrid.TryGetGridXY((at+span).ToGlobalPosition(),out int x1,out int y1))
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                foreach(var candidate in BattlefieldGrid.GetSquare(x,y).units)
                {
                    if(!RepairIcon(candidate,faction))continue;
                    var d=RepairPoint(candidate).ToLocalPosition()-at;d.y=0;
                    if(d.sqrMagnitude>=nearest)continue;
                    nearest=d.sqrMagnitude;target=candidate;
                }
            }
            if(!target||!RepairEligible(s,target,out reason))return false;
            RequestRepair(s,target);return true;
        }
    }

    internal sealed partial class SquadCommandUI
    {
        private Button buildFob,repairUnit,crewWeapon,leaveWeapons;
        private GameObject buildChoices;
        private Image constructionFill;
        private int chosenRecipe;
        private Button[] constructionButtons;

        private Squad SelectedCrew()=>selected.Count!=1||freshSelected.Count>0?null:
            Squad.Live.FirstOrDefault(s=>s!=null&&!s.Vehicle.disabled&&selected.Contains(s.Vehicle.persistentID.Id));

        private Squad SelectedEngineer()
        {
            var crew=SelectedCrew();
            return crew!=null&&SupportTeams.Engineer(crew.Spec)?crew:null;
        }

        private void BuildEngineeringControls(RectTransform panel)
        {
            var choices=NativeCargoView.Rect("Engineer construction list",panel);
            buildChoices=choices.gameObject;
            NativeCargoView.Place(choices,84,-206,-458,-540);
            Surface(choices,PanelTone);
            var title=Ink(choices,"Choose a construction project",20,AccentTone);
            NativeCargoView.Place(title.rectTransform,16,-12,-16,-44);
            constructionButtons=new Button[EngineerRecipes.Names.Length];
            for(int i=0;i<constructionButtons.Length;i++)
            {
                int recipe=i;
                var option=factory.Button(choices,EngineerRecipes.Names[i].ToUpperInvariant()+"\n"+
                    EngineerRecipes.Costs[i]+" supplies  ·  "+EngineerRecipes.Seconds[i]+" s",()=>{
                    chosenRecipe=recipe;
                    ArmMapTool(MapTool.BuildSite);
                });
                ButtonTheme(option);
                option.GetComponentInChildren<TMP_Text>(true).fontSize=15;
                int top=50+i/2*53;
                bool left=i%2==0;
                var rect=(RectTransform)option.transform;
                rect.anchorMin=new Vector2(left?0:.5f,1);
                rect.anchorMax=new Vector2(left?.5f:1,1);
                rect.offsetMin=new Vector2(left?16:5,-top-46);
                rect.offsetMax=new Vector2(left?-5:-16,-top);
                constructionButtons[i]=option;
            }
            buildFob=factory.Button(panel,"BUILD",()=>{
                bool open=!buildChoices.activeSelf;
                ClearMapTools();
                if(open){mapMode=true;buildChoices.SetActive(true);}
                Refresh();
            });
            constructionFill=EngineerProgressBar.Create(buildFob.transform,PanelTone,AccentTone);
            repairUnit=factory.Button(panel,"REPAIR",()=>{
                var team=SelectedEngineer();
                if(!team)return;
                if(EngineeringWork.Repairing(team))
                {
                    ClearMapTools();EngineeringWork.CancelRepair(team);Refresh();
                }
                else ArmMapTool(MapTool.Repair);
            });
            crewWeapon=factory.Button(panel,"ASSIGN CREW",()=>ArmMapTool(MapTool.AssignCrew));
            leaveWeapons=factory.Button(panel,"RECALL OPERATORS",RecallSelectedOperators);
            HideEngineeringControls();
        }

        private void LayoutEngineeringControls(FactionHQ faction)
        {
            var engineer=SelectedEngineer();
            var crew=SelectedCrew();
            bool showBuild=engineer!=null&&engineer.Mode==SquadMode.Ground;
            bool canCrew=crew!=null&&crew.Mode==SquadMode.Ground&&FriendlyFields(faction).Any(f=>
                !f.Vehicle.IsSlung()&&FieldCabin.CarrierId(f)==0&&f.AssignedCrew<f.RequiredCrew&&
                (f.transform.position-crew.transform.position).sqrMagnitude<=500f*500f);
            var work=showBuild?engineer.GetComponent<EngineeringWork>():null;
            bool busy=work&&work.TryProgress(out _);
            bool repairing=showBuild&&EngineeringWork.Repairing(engineer);
            PlaceAction(repairUnit,showBuild,repairing||!busy&&showBuild&&SupportTeams.Materials(engineer)>0);
            PlaceAction(buildFob,showBuild,showBuild&&!busy);
            if(showBuild)
            {
                repairUnit.GetComponentInChildren<TMP_Text>(true).text=repairing?"CANCEL REPAIR":"REPAIR";
                buildFob.GetComponentInChildren<TMP_Text>(true).text=work&&work.TryProgress(out var p)?
                    p.Building?(repairing?"REPAIR   ":"BUILD   ")+p.Percent+"%":repairing?"TO REPAIR":"TO SITE":"BUILD";
                EngineerProgressBar.Show(constructionFill,work);
            }
            PlaceAction(crewWeapon,canCrew,canCrew);
            bool recall=SelectedGroundFields(faction).Any(f=>f.AssignedCrew>0)||Squad.Live.Any(s=>
                s!=null&&s.Vehicle.HQ.Value==faction&&selected.Contains(s.Vehicle.persistentID.Id)&&FieldOperators.Count(s)>0);
            PlaceAction(leaveWeapons,recall,recall);
            if(!showBuild&&(mapTool==MapTool.BuildSite||mapTool==MapTool.Repair||buildChoices.activeSelf)||!canCrew&&mapTool==MapTool.AssignCrew)
                ClearMapTools();
            if(buildChoices.activeSelf)
            {
                buildChoices.transform.SetAsLastSibling();
                for(int i=0;i<constructionButtons.Length;i++)
                    constructionButtons[i].interactable=showBuild&&SupportTeams.Materials(engineer)>=EngineerRecipes.Costs[i]&&
                        engineer.GetComponent<EngineeringWork>()?.Status=="Ready";
            }
        }

        private void RecallSelectedOperators()
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return;
            foreach(var field in SelectedGroundFields(player.HQ).Where(f=>f.AssignedCrew>0))
                FieldEmplacements.RequestField(6,field);
            foreach(var squad in Squad.Live.Where(s=>s!=null&&s.Vehicle.HQ.Value==player.HQ&&
                selected.Contains(s.Vehicle.persistentID.Id)&&FieldOperators.Count(s)>0))
                FieldEmplacements.Request(2,squad);
            Refresh();
        }

        private void HideEngineeringControls()
        {
            buildFob.gameObject.SetActive(false);
            repairUnit.gameObject.SetActive(false);
            crewWeapon.gameObject.SetActive(false);
            leaveWeapons.gameObject.SetActive(false);
            buildChoices.SetActive(false);
        }

        private bool SubmitEngineeringPick(GlobalPosition point,uint near)
        {
            var crew=SelectedCrew();
            if(crew==null)return true;
            if(mapTool==MapTool.Repair)
            {
                if(EngineeringWork.PickRepair(crew,point,near,out string error))return true;
                SetMapFeedback(error,true);return false;
            }
            if(mapTool==MapTool.AssignCrew)
            {
                var field=FriendlyFields(crew.Vehicle.HQ.Value as FactionHQ).FirstOrDefault(f=>f.Vehicle.persistentID.Id==near);
                if(field==null||field.Vehicle.IsSlung()||FieldCabin.CarrierId(field)!=0||field.AssignedCrew>=field.RequiredCrew)
                {SetMapFeedback("Choose a friendly emplacement with an open crew position.",true);return false;}
                if((field.transform.position-crew.transform.position).sqrMagnitude>500f*500f)
                {SetMapFeedback("Choose an emplacement within 500 m of the crew.",true);return false;}
                FieldEmplacements.Request(1,crew,field.Vehicle.persistentID.Id);
                return true;
            }
            if(!TryMapGround(point,out var ground))
            {SetMapFeedback("Choose dry ground for construction.",true);return false;}
            if((ground.ToLocalPosition()-crew.transform.position).sqrMagnitude>500f*500f)
            {SetMapFeedback("Choose a site within 500 m of the engineers.",true);return false;}
            FieldEmplacements.Request(3,crew,0,ground,(byte)chosenRecipe);
            return true;
        }
    }
}

