using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // MergeWithParent hands the part to the aircraft's body and calls Destroy on
    // the previous local body. Unity keeps that component until the frame ends.
    // Breaking a wing during this interval also breaks its children. The native
    // CreateRB then tries to add a second body, writes null to rb and leaves the
    // part in the live aerodynamics jobs. Keep damage and the original break
    // cascade intact, moving only this conflicting split past the destroy fence.
    internal static class VcsAeroHandoff
    {
        static readonly HashSet<int> retiring = new HashSet<int>();
        static readonly HashSet<AeroPart> pending = new HashSet<AeroPart>();
        static int mergeFrame = -1;

        [HarmonyPatch(typeof(AeroPart), nameof(AeroPart.MergeWithParent))]
        static class Merge
        {
            static void Prefix(AeroPart __instance, out Rigidbody __state) => __state = __instance.rb;

            static void Postfix(AeroPart __instance, Rigidbody __state)
            {
                if (ReferenceEquals(__state, __instance.rb) || !__state ||
                    !(__instance.parentUnit is Aircraft aircraft) || !aircraft ||
                    __instance.rb != aircraft.rb || __state.gameObject != __instance.gameObject) return;
                int frame = Time.frameCount;
                if (frame != mergeFrame)
                {
                    mergeFrame = frame;
                    retiring.Clear(); // only IDs, no aircraft retained between missions
                }
                retiring.Add(__state.GetInstanceID());
            }
        }

        [HarmonyPatch(typeof(AeroPart), nameof(AeroPart.Break))]
        static class Split
        {
            static bool Prefix(AeroPart __instance, Vector3 __0, Vector3 __1)
            {
                // A direct break and a parent's detach event can reach the same
                // child. Only the first may recreate its body and subtract mass.
                if (pending.Count != 0 && pending.Contains(__instance)) return false;
                if (mergeFrame != Time.frameCount || !__instance.HasSimplePhysics() ||
                    !(__instance.mass > 0) || !(__instance.parentUnit is Aircraft aircraft) ||
                    !aircraft || !aircraft.rb || __instance.rb != aircraft.rb ||
                    !__instance.TryGetComponent<Rigidbody>(out var old) || old == aircraft.rb ||
                    !retiring.Contains(old.GetInstanceID())) return true;
                pending.Add(__instance);
                Resume(__instance, aircraft, __0, __1).Forget();
                return false;
            }
        }

        static async UniTask Resume(AeroPart part, Aircraft owner, Vector3 velocity, Vector3 relativePosition)
        {
            try
            {
                // Before the next physics step. Use a frame boundary rather than a
                // fixed step: Unity may run several fixed steps before destruction.
                await UniTask.NextFrame(PlayerLoopTiming.Initialization);
            }
            finally { pending.Remove(part); }

            if (!part || !owner || !owner.rb || part.parentUnit != owner) return;
            // Replay locally. Reissuing Unit.BreakPart would send a second RPC.
            part.Break(velocity, relativePosition);
        }
    }
}
