using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class SquadCommandUI
    {
        private Button clearFireMissions,fieldUnload;

        private static IEnumerable<FieldWeapon> FriendlyFields(FactionHQ hq)
        {
            return FieldEmplacements.Live.Where(f=>f!=null&&f.Vehicle!=null&&!f.Vehicle.disabled&&
                hq!=null&&f.Vehicle.HQ.Value==hq);
        }

        private static string FieldLabel(FieldWeapon field)
        {
            string label=field.Vehicle.unitName+" #"+field.Vehicle.persistentID.Id+" | "+field.Status;
            if(field.Kind==3)label+=" | "+field.Gun.GetAmmoTotal()+" shells";
            return label;
        }

        private Unit[] SelectedIndirectUnits(FactionHQ hq,bool allowAllMortars)
        {
            return MortarTeams(hq,selected,freshSelected.Count>0)
                .Where(s=>IndirectFire.Eligible(s)&&(allowAllMortars||selected.Contains(s.Vehicle.persistentID.Id)))
                .Select(s=>(Unit)s.Vehicle)
                .Concat(FriendlyFields(hq).Where(f=>f.Kind==3&&FieldCabin.CarrierId(f)==0&&selected.Contains(f.Vehicle.persistentID.Id)).Select(f=>f.Vehicle))
                .Concat(Squad.Live.Where(s=>s!=null&&s.Vehicle.HQ.Value==hq&&selected.Contains(s.Vehicle.persistentID.Id))
                    .SelectMany(IndirectFire.GunsForCrew)).Distinct()
                .ToArray();
        }

        private FieldWeapon[] SelectedGroundFields(FactionHQ hq)
        {
            return FriendlyFields(hq).Where(f=>FieldCabin.CarrierId(f)==0&&!f.Vehicle.IsSlung()&&
                selected.Contains(f.Vehicle.persistentID.Id)).ToArray();
        }

        private void BuildFieldControls(RectTransform panel)
        {
            fieldUnload=factory.Button(panel,"UNLOAD EMPLACEMENTS",()=>{
                if(GameManager.GetLocalAircraft(out var aircraft)&&aircraft!=null)
                    SquadNet.Request(aircraft,FieldCabin.UnloadAction);
            });
            clearFireMissions=factory.Button(panel,"CLEAR FIRE ORDERS",()=>{
                if(GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null)
                    SubmitUnitOrder(MapOrderReceipt.ClearFire,SelectedIndirectUnits(player.HQ,false));
            });
            HideFieldControls();
        }

        private void LayoutFieldControls(Aircraft local,FactionHQ faction)
        {
            PlaceAction(fieldUnload,FieldCabin.HasLoad(local),!FieldCabin.RampBusy(local));
            bool hasOrders=IndirectFire.Visible(faction).Any(m=>m.Crews.Any(selected.Contains))||
                MortarTeams(faction,selected,freshSelected.Count>0).Any(s=>selected.Contains(s.Vehicle.persistentID.Id)&&MortarOrders.HasMission(s));
            PlaceAction(clearFireMissions,hasOrders,true);
        }

        private void HideFieldControls()
        {
            fieldUnload.gameObject.SetActive(false);
            clearFireMissions.gameObject.SetActive(false);
        }

        private static void PlaceAction(Button button,bool show,bool enabled)
        {
            button.gameObject.SetActive(show);
            if(!show)return;
            button.interactable=enabled;
        }
    }
}
