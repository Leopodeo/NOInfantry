using UnityEngine;
using Stage=NOInfantry.Squads.VcsMedicalEvac.Stage;

namespace NOInfantry.Squads
{
    internal static partial class VcsRecon
    {
        internal static uint MissionOrder=>order;
    }

    internal static partial class VcsTransport
    {
        internal static bool SeparateNotice=>card!=null&&(card.Crew||card.Kind!=Task.Pickup||card.State==Phase.Reserved);

        // Read the same owner-specific ticket and filtered velocity as the
        // transport desk. A pilot offer must retain its accept/decline prompt.
        internal static void ReportMissions(Squad s)
        {
            if(CurrentRide(s)&&card.Kind!=Task.Handoff&&card.Until>Time.unscaledTime)
            {
                if(card.State==Phase.Reserved)
                    MissionStrip.Report("ride",card.Name,"RESERVED",card.Detail,1,card.Package,card.Id,true);
                else if(card.Kind==Task.Pickup)ReportPickup(card,false);
                else
                    MissionStrip.Report("ride",card.Name,card.Status,VectorLabel(card.Point,VcsLink.Feet),
                        1,card.Sender,card.Id,true);
            }
            else MissionStrip.Remove("ride");

            var state=VcsSquadTactics.Find(s);
            var phase=(Stage)(state?.Evac??0);
            var evacuation=MedicalFlight(s);
            if(evacuation!=null&&(phase==Stage.None||phase==Stage.Inbound))ReportPickup(evacuation,true);
            else if(s&&s.Vehicle&&(phase==Stage.Boarding||phase==Stage.Returning||phase==Stage.Inbound))
            {
                // During the return leg the pickup location is no longer a
                // destination. Never extrapolate an ETA back to that marker.
                string status=phase==Stage.Boarding?"BOARDING":phase==Stage.Returning?"TO AIRBASE":VcsMedicalEvac.Approach(s);
                string detail=phase==Stage.Boarding?"Loading casualties":phase==Stage.Returning?
                    "Awaiting hospital delivery":"Waiting for pickup";
                string name="MEDEVAC";
                uint unit=state.AircraftId;
                if(unit!=0&&new PersistentID{Id=unit}.TryGetUnit(out var u)&&u is Aircraft plane&&plane&&
                    !plane.disabled&&plane.NetworkHQ==s.Vehicle.NetworkHQ&&plane.definition)
                {
                    name+=" · "+Short(plane.definition.unitName,20);
                    detail=VectorLabel(plane.GlobalPosition(),VcsLink.Feet)+"    "+Mathf.RoundToInt(plane.speed*3.6f)+" km/h";
                }
                MissionStrip.Report("medical",name,status,detail,1,ticket:unit);
            }
            else MissionStrip.Remove("medical");
            ReportReturnTrip();
        }

        static void ReportReturnTrip()
        {
            ReturnEntry first=null;
            int returning=0;
            foreach(var e in purchases)
            {
                if(!e.Inbound||Time.unscaledTime>=e.Until||e.Id==MissionStrip.Find("ride")?.ticket)continue;
                first??=e;returning++;
            }
            if(first==null){MissionStrip.Remove("returns");return;}
            MissionStrip.Report("returns","Return · "+first.Name,returning==1?"RTB":returning+" RTB",
                first.Distance+"    "+first.Site,2f,first.Price+" refund on arrival",first.Id);
        }

        static void ReportPickup(Card flight,bool med)
        {
            var t=Sample(flight,Carrier(flight),VcsLink.Feet);
            string detail=t.Valid?t.Vehicle+"    "+t.Rate+(t.HasEta?"    "+t.EtaLine:""):t.Caption;
            bool human=!med&&!string.IsNullOrEmpty(flight.Sender);
            string heading=(med?"MEDEVAC":"Transport")+" · "+(human?t.Reading:Short(flight.Name,21));
            string status=flight.State==Phase.Offered||flight.State==Phase.Starting||!t.Valid?flight.Status:t.Motion;
            string note=t.Crew;
            if(human)note=flight.Name+"    "+flight.Count+(flight.Count==1?" passenger":" passengers");
            if(med)
            {
                int n=VcsMedical.CountForEvac(VcsLink.Local);
                note=(n>0?n+" wounded":"Casualties only")+"    Pickup   "+t.Pickup;
            }
            bool warning=!t.Valid||flight.State==Phase.Offered||flight.State==Phase.Waiting||flight.State==Phase.Blocked;
            MissionStrip.Report(med?"medical":"ride",heading,status,detail,1,note,med?flight.UnitId:flight.Id,urgent:warning);
        }

        internal static bool CanInspectMission(MissionStrip.Row entry)
        {
            var s=VcsLink.Local;
            if(!s||VcsVehicle.Active||VcsMotorcycle.Active||VcsLink.Pending||VcsManifest.Pending||pending!=0)return false;
            if(entry.id=="ride")return CurrentRide(s)&&card.Id==entry.ticket&&card.Kind!=Task.Handoff&&
                (s.Mode==SquadMode.Ground||s.Mode==SquadMode.Carried);
            return entry.id=="medical"&&MedicalFlight(s)?.UnitId==entry.ticket;
        }
        internal static void InspectMission(MissionStrip.Row entry)
        {
            if(!MissionStrip.Live(entry)||!CanInspectMission(entry))
            {Feedback("Flight status changed. Check Missions again.");return;}
            if(DynamicMap.mapMaximized&&DynamicMap.i)DynamicMap.i.Minimize();
            Open();
            if(!Menu)Feedback("Transport status unavailable in this view");
        }
        internal static bool CanRecallCargo(MissionStrip.Row entry)=>
            entry.ticket==cargoTicket&&CargoActive&&CargoRecallAvailable&&pending==0;
    }
}
