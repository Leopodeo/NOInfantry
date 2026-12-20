using System;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class NativeInfantryPage
    {
        // Called only by UIUpgradeChecks080 on a real, local test Ibis with a
        // recovered paratrooper squad. The caller follows with actual LZ and
        // release requests using this same aircraft and native-map page.
        internal void CheckNativeFlightPages(Aircraft carrier)
        {
            void Check(bool success,string detail)
            {
                if(!success)throw new InvalidOperationException("Native INF aircraft: "+detail);
            }
            Check(manifestCarrier==carrier&&flight.Area.gameObject.activeInHierarchy,"Aircraft tab did not bind the carrier");
            Check(showCargo.IsActive()&&flightActions[15].IsActive()&&jumpMode.IsActive(),"missing cabin, airdrop or mode");
            Check(!flightActions[FieldCabin.UnloadAction].IsActive()&&!flightActions[21].IsActive()&&
                !flightActions[18].IsActive(),"empty equipment, rescue or rope controls still visible");
            showCargo.onClick.Invoke();
            Check(manifest.Area.gameObject.activeInHierarchy&&allCargo.IsActive()&&cargoRows.Count>0,"manifest did not open");
            var entries=CargoEntries(carrier);
            int originalCount=entries.Length;
            Check(originalCount>0,"expected at least one test passenger");
            try
            {
                selectedCargo.Clear();
                Refresh();
                Check(!releaseSelected.Any(b=>b.IsActive()),"release offered before selecting a team");
                cargoRows[0].onClick.Invoke();
                Check(selectedCargo.Count==1&&selectedCargo.Contains(entries[0].Key)&&releaseSelected[2].IsActive()&&
                    assignZone.IsActive()&&assignActive.IsActive(),"row selection lost cargo identity or airborne choices");
                assignActive.onClick.Invoke();
                Check(entries[0].Assigned&&clearTeamZone.IsActive(),"assign current LZ did not use the team batch");
                clearTeamZone.onClick.Invoke();
                Check(!entries[0].Assigned,"team LZ not cleared");

                // Stress only presentation with repeated display rows. The
                // actual host manifest and transported identities stay intact.
                var longPreview=Enumerable.Repeat(entries[0],CabinPageSize*2+1).ToArray();
                cabinPage=2;
                RefreshManifest(longPreview,true,true,true,"Demo",true);
                manifest.SyncRows();
                Canvas.ForceUpdateCanvases();
                Check(previousCargo.IsActive()&&previousCargo.interactable&&!nextCargo.interactable&&
                    cargoRows.Count(b=>b.IsActive())==1,"last partial roster page");
                cabinPage=0;
                RefreshManifest(longPreview,false,true,false,"Demo",true);
                manifest.SyncRows();
                Check(cargoRows.Count(b=>b.IsActive())==CabinPageSize&&releaseSelected[2].IsActive()&&
                    !releaseSelected[1].IsActive()&&!releaseSelected[3].IsActive(),"airborne-only roster presentation");
            }
            finally
            {
                cabinPage=0;
                selectedCargo.Clear();
                ShowManifest(false);
            }
            Check(CargoEntries(carrier).Length==originalCount,"view-only operations changed the passenger count");
        }
    }
}
