using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class NativeInfantryRosterChecks
    {
        private static void Check(bool success,string text)
        {
            if(!success)throw new InvalidOperationException("Native roster: "+text);
        }

        // Runs only in the explicit UI080 fixture after single-row selection.
        internal static void Run(NativeInfantryPage panel,DynamicMap map,Squad rifle,Squad artillery)
        {
            var input=F.Get<TMP_InputField>(panel,"unitSearch");
            var rows=F.Get<List<Button>>(panel,"rosterRows");
            var tabs=F.Get<Button[]>(panel,"rosterCategories");
            var reset=F.Get<Button>(panel,"clearUnitSearch");
            var bulk=F.Get<Button>(panel,"selectMatches");
            reset.onClick.Invoke();
            Check(input.text==""&&NativeInfantryPage.Selection(map).SequenceEqual(new[]{artillery}),
                "Resetting search should keep the selected unit.");
            tabs[4].onClick.Invoke();
            Check(!rows.Any(row=>row.gameObject.activeInHierarchy&&
                row.GetComponentInChildren<TMP_Text>(true).text.Contains("#"+rifle.Vehicle.persistentID.Id)),
                "Drone category leaked an infantry squad.");
            tabs[1].onClick.Invoke();
            Check(bulk.gameObject.activeInHierarchy,"No bulk action for friendly infantry.");
            bulk.onClick.Invoke();
            var chosen=NativeInfantryPage.Selection(map);
            Check(chosen.Contains(rifle)&&chosen.Contains(artillery),
                "Selecting all infantry omitted a friendly team.");
            F.Get<Button>(panel,"rosterDeselect").onClick.Invoke();
            Check(NativeInfantryPage.Selection(map).Length==0,"Deselect left map units selected.");
            tabs[0].onClick.Invoke();
            input.text="#"+artillery.Vehicle.persistentID.Id;
            input.onSubmit.Invoke(input.text);
            Check(NativeInfantryPage.Selection(map).SequenceEqual(new[]{artillery})&&
                DynamicMap.mapMaximized&&!SquadCommandUI.IsOpen&&!TransportUI.IsOpen,
                "Enter failed to locate one friendly unit on the native map.");
            string query=input.text;
            HarmonyLib.AccessTools.Method(typeof(NativeInfantryPage),"ShowContacts").Invoke(panel,new object[]{false});
            Check(input.text==""&&!bulk.gameObject.activeInHierarchy,
                "The target picker reused a friendly search or friendly bulk action.");
            uint before=NativeInfantryPage.LastFireTarget;
            input.text="#"+rifle.Vehicle.persistentID.Id;
            input.onSubmit.Invoke(input.text);
            Check(NativeInfantryPage.LastFireTarget==before&&NativeInfantryPage.Selection(map).SequenceEqual(new[]{artillery}),
                "Submitting a contact query issued a command or changed friendly selection.");
            F.Get<Button>(panel,"closeContacts").onClick.Invoke();
            F.Get<Button[]>(panel,"tabs")[3].onClick.Invoke();
            Check(input.text==query&&NativeInfantryPage.Selection(map).SequenceEqual(new[]{artillery}),
                "Returning from the contact picker lost the friendly search or selection.");
            Plugin.Log.LogInfo("PASS INF roster: direct categories, selection, clear, exact #ID, Enter locate and independent target search.");
        }
    }
}
