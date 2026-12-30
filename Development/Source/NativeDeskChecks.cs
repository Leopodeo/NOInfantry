using System;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class NativeInfantryPage
    {
        private static void DeskCheck(bool pass,string message)
        {
            if(!pass)throw new InvalidOperationException("Native INF: "+message);
        }
        internal void CheckStationStart()
        {
            SwitchPage(Page.Support);
            DeskCheck(exportLog.IsActive()&&trace.IsActive(),"Missing Support diagnostics");
            SwitchPage(Page.Orders);
            DeskCheck(exportLog.IsActive()&&trace.IsActive(),"Missing Orders diagnostics");
            DeskCheck(!TransportUI.IsOpen&&!SquadCommandUI.IsOpen&&Visible,"F6 or F7 remained in front of INF");
        }
        internal void CheckStation(DynamicMap map,FieldWeapon field,bool indirect)
        {
            map.UnselectAll();map.SelectIcon(field.Vehicle);Refresh();
            DeskCheck(SelectedFields().Contains(field)&&fieldFire.IsActive()&&fieldDetail.IsActive(),"Missing gun commands: "+summary.text);
            DeskCheck(!aircraftActions.activeInHierarchy&&summary.text.Contains("operators"),"Aircraft orders replaced a gun");
            DeskCheck(point.IsActive()==indirect&&fireMode.IsActive()==indirect,"Incorrect fire controls for "+field.Vehicle.unitName);
            bool before=field.HoldFire;
            fieldFire.onClick.Invoke();
            DeskCheck(before!=field.HoldFire,"Emplacement fire toggle was not acknowledged: "+feedback.text);
            fieldFire.onClick.Invoke();
            DeskCheck(before==field.HoldFire,"Failed to restore emplacement state");
        }
        internal void CheckProjects(DynamicMap map,Squad engineer)
        {
            map.UnselectAll();map.SelectIcon(engineer.Vehicle);Refresh();
            DeskCheck(buildProject.IsActive()&&assignCrew.IsActive()&&!fireMode.IsActive(),"Missing engineer or nearby crew control: "+summary.text);
            buildProject.onClick.Invoke();
            DeskCheck(choosingProject&&projects.Area.gameObject.activeInHierarchy&&choices.Length==EngineerRecipes.Names.Length&&
                choices.All(b=>b.IsActive()&&b.interactable),"Construction list "+summary.text);
        }
        internal void CheckPlacementTool()
        {
            int id=choices.Length-1;
            choices[id].onClick.Invoke();
            DeskCheck(recipe==id&&tool==MapTool.BuildSite&&cancel.IsActive()&&!choosingProject,"Project selection did not immediately start placement");
            cancel.onClick.Invoke();
            DeskCheck(tool==MapTool.None&&buildProject.IsActive()&&!TransportUI.IsOpen&&!SquadCommandUI.IsOpen,"Could not cancel placement on INF");
        }
    }
}
