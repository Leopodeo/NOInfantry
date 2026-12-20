using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class EmbarkedMapVisibility
    {
        internal static bool Hidden(Squad squad)
        {
            if (squad == null || !squad.Initialized) return false;
            if (squad.Mode == SquadMode.Carried) return true;
            if (squad.CarrierId == 0) return false;
            if (squad.Mode == SquadMode.Paradropping)
                return !AirborneTracking.Position(squad.Vehicle, out _, out _);
            if (squad.Mode != SquadMode.Deploying || squad.Deployment == null || squad.Deployment.AirframeClear)
                return false;
            for (int i = 0; i < squad.Members.Length; i++)
                if (!squad.Members[i].Model.Dead && squad.Deployment.Outside(i)) return false;
            return true;
        }

        internal static bool Hidden(Unit unit) =>
            unit != null && Catalog.Is(unit.definition) && Hidden(unit.GetComponent<Squad>());

        private sealed class MarkerVisibility
        {
            internal CanvasGroup Group;
            internal bool Hidden;
            internal float Alpha;
            internal bool Interactive, Raycasts;
        }
        private static readonly ConditionalWeakTable<UnitMapIcon, MarkerVisibility> markers =
            new ConditionalWeakTable<UnitMapIcon, MarkerVisibility>();

        [HarmonyPatch(typeof(UnitMapIcon), nameof(UnitMapIcon.UpdateIcon))]
        private static class NativeMarker
        {
            private static void Prefix(UnitMapIcon __instance)
            {
                if (!Hidden(__instance.unit))
                {
                    if (!markers.TryGetValue(__instance, out var saved) || !saved.Hidden) return;
                    saved.Hidden = false;
                    if (saved.Group == null) return;
                    saved.Group.alpha = saved.Alpha;
                    saved.Group.interactable = saved.Interactive;
                    saved.Group.blocksRaycasts = saved.Raycasts;
                    return;
                }

                var visibility = markers.GetOrCreateValue(__instance);
                if (visibility.Hidden && visibility.Group != null) return;
                visibility.Group = __instance.GetComponent<CanvasGroup>();
                if (visibility.Group == null) visibility.Group = __instance.gameObject.AddComponent<CanvasGroup>();
                visibility.Alpha = visibility.Group.alpha;
                visibility.Interactive = visibility.Group.interactable;
                visibility.Raycasts = visibility.Group.blocksRaycasts;
                visibility.Hidden = true;
                var map = DynamicMap.i;
                if (map != null && F.Get<bool>(__instance, "isSelected"))
                    map.DeselectIcon(__instance.unit);
                visibility.Group.alpha = 0f;
                visibility.Group.interactable = false;
                visibility.Group.blocksRaycasts = false;
            }
        }

        [HarmonyPatch(typeof(UnitMapIcon), nameof(UnitMapIcon.ClickIcon))]
        private static class NativeClick
        {
            private static bool Prefix(UnitMapIcon __instance) => !Hidden(__instance.unit);
        }

        [HarmonyPatch(typeof(DynamicMap), nameof(DynamicMap.SelectIcon), new[] { typeof(Unit) })]
        private static class NativeSelection
        {
            private static bool Prefix(Unit __0) => !Hidden(__0);
        }
    }
}
