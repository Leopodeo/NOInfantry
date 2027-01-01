using RowData=NOInfantry.Squads.MissionStrip.Row;

namespace NOInfantry.Squads
{
    internal static partial class VcsCommand
    {
        static RowData focusedMission;
        static bool confirmRecall;
        static void FocusMission(RowData row)
        {
            focusedMission=row;confirmRecall=false;
            highlight=scroll=0;hovering=inspecting=-1;ignoreHover=true;
        }

        // Append to Orders so a new receipt cannot shift any existing hotkey
        // or wheel entry. A new task never inherits a pending confirmation.
        static void MissionPage()
        {
            var live=MissionStrip.Current();
            int owned=VcsTransport.ReturnCount;
            bool available=live.Count>0||owned>0;
            if(!available||section!=groups.Count){focusedMission=null;confirmRecall=false;}
            if(!available)
            {
                // Refresh will reset a removed last group to the first group.
                // Never let a click meant for an expired mission hit Movement.
                if(section==groups.Count&&groups.Count>0){expanded=false;leftFocus=true;ignoreHover=true;}
                return;
            }
            Group("Missions",live.Count>0?live.Count.ToString():"","Review active dispatches and manage their orders.");
            if(section!=groups.Count-1)return;
            items.Clear();
            advice="Choose a dispatch to check progress and orders.";
            if(!MissionStrip.Live(focusedMission))
            {
                if(focusedMission!=null)FocusMission(null);
                for(int i=0;i<live.Count;i++)
                {
                    var row=live[i];
                    // Outbound and returning paid vehicles share one fleet desk.
                    if(row.id=="returns"&&owned>0)continue;
                    Add(row.kind,row.status,row.title+"   /   "+row.detail,()=>FocusMission(row),keep:true);
                }
                if(owned>0)
                {
                    int returning=VcsTransport.ReturningCount;
                    Add("Purchased transports",returning>0?returning+" returning":owned.ToString(),
                        "Review your transports or send an empty one home for a refund.",VcsTransport.OpenReturns,keep:true);
                }
                return;
            }
            var m=focusedMission;
            Add("Back to missions","","Keep the current order.",()=>FocusMission(null),keep:true);
            if(confirmRecall)
            {
                Add("Keep current order","","Continue this mission.",()=>FocusMission(m),keep:true);
                Add("Confirm recall",m.kind,"Only cancels this dispatch. Released cargo or ordnance stays in flight.",
                    ()=>RecallMission(m));
                Key("",m.title);
                return;
            }
            MissionLines(m.title);
            MissionLines(m.status);
            MissionLines(m.detail);
            if(m.id=="cargo"&&VcsTransport.CargoActive)
            {
                Key("Drop zone",CargoPoint(VcsTransport.Destination));
                Key("Released",VcsTransport.CargoProgress);
            }
            if(m.id=="reinforce")
                Add("Manage deployments","","Review individual assignments or redirect a landing zone.",
                    VcsDeployment.OpenReinforcements);
            else if(VcsTransport.CanInspectMission(m))
                Add(m.id=="ride"?"Transport status":"Medical flight","U","Check the aircraft or vehicle, its route and pickup.",
                    ()=>VcsTransport.InspectMission(m));
            if(!DynamicMap.mapMaximized&&DynamicMap.i)
                Add("Tactical map","","Open the tactical map without changing orders.",Map);
            if(CanRecallMission(m))
                Add(m.id=="cargo"?"Recall cargo flight":m.id=="medical"?"Cancel MEDEVAC":"Cancel air support",
                    "Review","Check this dispatch before cancelling.",()=>{confirmRecall=true;scroll=highlight=0;},keep:true);
            MissionLines(m.summary);
        }

        // The command list already scrolls. Wrap a full mixed cargo manifest
        // into its rows instead of truncating the last stations in a tooltip.
        static void MissionLines(string text)
        {
            if(string.IsNullOrWhiteSpace(text))return;
            const int width=31;
            int start=0;
            while(text.Length-start>width)
            {
                int split=text.LastIndexOf(' ',start+width,width);
                if(split<=start)split=start+width-(char.IsHighSurrogate(text[start+width-1])?1:0);
                Key("",text.Substring(start,split-start).Trim());
                start=split;
                while(start<text.Length&&text[start]==' ')start++;
            }
            if(start<text.Length)Key("",text.Substring(start));
        }
        static bool CanRecallMission(RowData m)
        {
            if(!MissionStrip.Live(m))return false;
            if(m.id=="cargo")return VcsTransport.CanRecallCargo(m);
            if(!team||team!=VcsLink.Local||VcsLink.Pending||team.Mode!=SquadMode.Ground)return false;
            if(m.id=="air")return VcsRecon.SupportActive&&m.ticket==VcsRecon.MissionOrder;
            return m.id=="medical"&&VcsMedicalEvac.CanCancel(team)&&
                VcsSquadTactics.Find(team)?.AircraftId==m.ticket;
        }
        static void RecallMission(RowData m)
        {
            if(!CanRecallMission(m)){Vcs.Notify("Dispatch changed. Review current missions.");return;}
            if(m.id=="cargo")VcsTransport.RequestRecall();
            else if(m.id=="air")VcsRecon.CancelSupport();
            else VcsTactical.FromMenu(team,TacticalTask.CancelEvac);
        }
    }
}
