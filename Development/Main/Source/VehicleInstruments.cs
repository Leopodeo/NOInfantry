using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // One glass plane for the entire seat lease. A change in the eye
        // position or in pointer reach must never change the displayed page.
        static RectTransform instruments;
        static void CreateInstruments()
        {
            BuildWorkingPage();
            instruments=workGlass;
        }
        static string TurretOwner()
        {
            if(mine.Mounts.Length==0)return "N/A";
            if(Crewed(mine.Unit,VehicleSeat.Gunner))return "GUNNER";
            return Crewed(mine.Unit,VehicleSeat.Commander)?"COMMANDER":"AI GUNNER";
        }

        static void UpdateInstruments(Station l)
        {
            if(!instruments||systems==null)return;
            systems.Sample(l);
            RefreshWorkingPage(true);
        }
        static void CloseInstruments()
        {
            DropWorkingPage();
            instruments=null;
        }
    }
}
