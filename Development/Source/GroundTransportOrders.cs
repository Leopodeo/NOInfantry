using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class GroundTransport
    {
        internal static string ApplyOrder(Player player, byte action, HashSet<uint> ids, uint target, out int accepted)
        {
            var faction=player?.HQ;
            accepted = 0;
            if(faction==null)return "Choose a faction first.";
            string message = "Select a friendly ground transport.";
            if (action == MapOrderReceipt.EmbarkTransport)
            {
                var carrier = Carrier(target);
                if (carrier == null || carrier.HQ.Value != faction) return message;
                foreach (uint id in ids.OrderBy(id => id))
                {
                    if (!new PersistentID { Id = id }.TryGetUnit(out var unit) || unit.HQ.Value != faction) continue;
                    var squad=unit.GetComponent<Squad>();
                    if(!SquadOwnership.CanCommand(squad,player)){message="That squad belongs to another player.";continue;}
                    message = Board(carrier, squad, out bool boarded);
                    if (!boarded) continue;
                    accepted = 1;
                    return message;
                }
                return message;
            }
            foreach (uint id in ids)
            {
                var carrier = Carrier(id);
                if (carrier == null || !carrier.IsServer || carrier.disabled || carrier.HQ.Value != faction) continue;
                var passenger=Passenger(carrier);
                if(passenger!=null&&!SquadOwnership.CanCommand(passenger,player))continue;
                if (action == MapOrderReceipt.DismountTransport)
                {
                    message = Unload(carrier, out bool unloading);
                    if (unloading) accepted++;
                }
                else if (SetAuto(carrier, action == MapOrderReceipt.AutoDismountOn))
                {
                    accepted++;
                    message = action == MapOrderReceipt.AutoDismountOn ? "Automatic dismount enabled." : "Automatic dismount disabled.";
                }
                else message = "Select a transport with a squad aboard.";
            }
            return accepted > 1 ? $"Ground transport order accepted by {accepted} vehicles." : message;
        }

        internal static GroundVehicle[] NativeSelection(DynamicMap map)
        {
            if (map == null || !GameManager.GetLocalPlayer<Player>(out var player) || player?.HQ == null)
                return Array.Empty<GroundVehicle>();
            var icons = F.Get<List<MapIcon>>(map, "selectedIcons");
            return icons == null ? Array.Empty<GroundVehicle>() : icons.OfType<UnitMapIcon>().Select(i => i.unit)
                .OfType<GroundVehicle>().Where(v => !v.disabled && v.HQ.Value == player.HQ && Capacity(v.definition) > 0).ToArray();
        }

        internal static bool NativeBoardClick(DynamicMap map, Vector2 screen)
        {
            if (!DynamicMap.mapMaximized || NativeInfantryPage.HasActiveTool || NativeInfantryPage.BlocksScreenPoint(screen) ||
                !GameManager.GetLocalPlayer<Player>(out var player) || player?.HQ == null) return false;
            var squads = NativeInfantryPage.Selection(map);
            if (squads.Length == 0) return false;
            uint carrier = IndirectMapInput.IconAt(map, screen, u => !u.disabled && u.HQ.Value == player.HQ && Capacity(u.definition) > 0);
            if (carrier == 0) return false;
            NativeInfantryPage.SubmitGroundTransport(MapOrderReceipt.EmbarkTransport,
                squads.Select(s => s.Vehicle.persistentID.Id).ToArray(), carrier);
            return true;
        }

        [HarmonyPatch(typeof(GroundVehicle), "UnitCommand_ProcessSetDestination")]
        private static class CarrierDestination
        {
            private static void Postfix(GroundVehicle __instance,ref UnitCommand.Command __0)
            {
                var target=__instance.GetDestination();
                if (target == __0.position) RecordDestination(__instance,target,__0.FromPlayer);
            }
        }

        [HarmonyPatch(typeof(Unit), "RecordDamage")]
        private static class IncomingDamage
        {
            private static void Postfix(Unit __instance, PersistentID __0, float __1)
            {
                if (__1 > 0f && __instance is GroundVehicle) RecordHostileHit(__instance, __0);
            }
        }

        private sealed class GunTarget { internal Unit Target; }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Gun,GunTarget> groundGunTargets =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Gun,GunTarget>();

        [HarmonyPatch(typeof(Gun), nameof(Gun.Fire))]
        private static class GroundGunTrigger
        {
            private static void Postfix(Gun __instance, Unit __0, Unit __1)
            {
                if (!LoadedCarrier(__0)) return;
                if (GroundContactKind(__1))
                {
                    groundGunTargets.GetOrCreateValue(__instance).Target = __1;
                    if(__instance.enabled&&F.Get<int>(__instance,"ticksSinceTriggerPull")==0)
                        RecordGroundExchange(__0,__1);
                }
                else groundGunTargets.Remove(__instance);
            }
        }

        [HarmonyPatch(typeof(Gun), "ShotSound")]
        private static class GroundGunShot
        {
            private static void Postfix(Gun __instance)
            {
                if (groundGunTargets.TryGetValue(__instance, out var entry))
                    RecordGroundExchange(__instance.attachedUnit, entry.Target);
            }
        }

        [HarmonyPatch(typeof(MissileLauncher), nameof(MissileLauncher.Fire))]
        private static class GroundMissileShot
        {
            private static void Prefix(MissileLauncher __instance, out int __state) => __state = __instance.ammo;
            private static void Postfix(MissileLauncher __instance, Unit __0, Unit __1, int __state)
            {
                if (__instance.ammo < __state) RecordGroundExchange(__0, __1);
            }
        }
    }

    internal sealed partial class SquadCommandUI
    {
        private static bool IsSelectedCarrier(uint id, FactionHQ faction)
        {
            var carrier = GroundTransport.Carrier(id);
            return carrier != null && !carrier.disabled && faction != null && carrier.HQ.Value == faction;
        }

        private GroundVehicle[] SelectedGroundCarriers(FactionHQ faction) =>
            selected.Where(id => IsSelectedCarrier(id, faction)).Select(GroundTransport.Carrier).ToArray();

        private void LayoutGroundTransportControls(FactionHQ faction)
        {
            var passengers = SelectedGroundCarriers(faction).Select(GroundTransport.Passenger)
                .Where(s => s?.Mode == SquadMode.Carried).ToArray();
            PlaceAction(groundUnload, passengers.Length > 0, true);
            PlaceAction(groundAuto, passengers.Length > 0, true);
            groundAuto.GetComponentInChildren<TMP_Text>(true).text =
                passengers.Any(s => !s.GroundAutoDismount) ? "ENABLE AUTO DISMOUNT" : "DISABLE AUTO DISMOUNT";
        }

        private void GroundCarrierOrder(byte action)
        {
            if (GameManager.GetLocalPlayer<Player>(out var player))
                SubmitUnitOrder(action, SelectedGroundCarriers(player?.HQ).Cast<Unit>().ToArray());
        }

        private void ToggleGroundCarrierAuto()
        {
            if (!GameManager.GetLocalPlayer<Player>(out var player)) return;
            var carriers = SelectedGroundCarriers(player?.HQ).Where(v => GroundTransport.Passenger(v)?.Mode == SquadMode.Carried).ToArray();
            if (carriers.Length == 0) return;
            bool enable = carriers.Any(v => !GroundTransport.Passenger(v).GroundAutoDismount);
            SubmitUnitOrder(enable ? MapOrderReceipt.AutoDismountOn : MapOrderReceipt.AutoDismountOff, carriers);
        }
    }
}
