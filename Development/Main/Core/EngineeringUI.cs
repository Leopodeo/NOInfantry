using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class SquadCommandUI
    {
        private Button buildFob,crewWeapon,leaveWeapons;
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
            PlaceAction(buildFob,showBuild,showBuild&&!busy);
            if(showBuild)
            {
                buildFob.GetComponentInChildren<TMP_Text>(true).text=work&&work.TryProgress(out var p)?
                    p.Building?"BUILD   "+p.Percent+"%":"TO SITE":"BUILD";
                EngineerProgressBar.Show(constructionFill,work);
            }
            PlaceAction(crewWeapon,canCrew,canCrew);
            bool recall=SelectedGroundFields(faction).Any(f=>f.AssignedCrew>0)||Squad.Live.Any(s=>
                s!=null&&s.Vehicle.HQ.Value==faction&&selected.Contains(s.Vehicle.persistentID.Id)&&FieldOperators.Count(s)>0);
            PlaceAction(leaveWeapons,recall,recall);
            if(!showBuild&&(mapTool==MapTool.BuildSite||buildChoices.activeSelf)||!canCrew&&mapTool==MapTool.AssignCrew)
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
            crewWeapon.gameObject.SetActive(false);
            leaveWeapons.gameObject.SetActive(false);
            buildChoices.SetActive(false);
        }

        private bool SubmitEngineeringPick(GlobalPosition point,uint near)
        {
            var crew=SelectedCrew();
            if(crew==null)return true;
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

