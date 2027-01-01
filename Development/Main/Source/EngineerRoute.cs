using System.Runtime.CompilerServices;
using HarmonyLib;

namespace NOInfantry.Squads
{
    // A build has a travel phase followed by an on-site timer. The core
    // cancels a timer when the crew leaves, but a superseded trip can otherwise
    // leave the engineers busy until they happen to revisit the old site.
    [HarmonyPatch]
    internal static class VcsEngineerRoute
    {
        sealed class Trip { internal uint Revision; }
        static readonly ConditionalWeakTable<EngineeringWork,Trip> trips=new();

        [HarmonyPrefix,HarmonyPatch(typeof(EngineeringWork),"OrderBuild")]
        static void Before(Squad __0,out EngineeringWork __state)
        {
            __state=null;
            if(!__0||!__0.Server||!__0.TryGetComponent<EngineeringWork>(out var work))return;
            // A replacement order may arrive before the next component Update.
            Check(work);
            if(!work.ordered)__state=work;
        }

        [HarmonyPostfix,HarmonyPatch(typeof(EngineeringWork),"OrderBuild")]
        static void Accepted(EngineeringWork __state)
        {
            if(!__state||!__state.ordered)return;
            trips.Remove(__state);
            var s=__state.squad;
            if(s&&s.Server&&s.HasDestination)
                trips.Add(__state,new Trip{Revision=s.GroundOrderRevision});
        }

        // The core validates the request and owns the route. Release follow
        // only on host acceptance, never on a speculative client click.
        [HarmonyPostfix,HarmonyPatch(typeof(EngineeringWork),"StartRepair")]
        static void RepairAccepted(Squad __0,bool __result)
        {
            if(!__result||!__0||!__0.Server)return;
            if(__0.TryGetComponent<EngineeringWork>(out var work))trips.Remove(work);
            VcsFollow.EndForTask(__0);
        }

        // Local waypoints, avoidance and blocked-route retries keep the
        // revision. Check before Update so its own arrival Hold and timer
        // start together, without ever cancelling an active construction.
        [HarmonyPrefix,HarmonyPatch(typeof(EngineeringWork),"Update")]
        static void Check(EngineeringWork __instance)
        {
            if(!__instance.ordered||__instance.recipe==EngineeringWork.RepairIndex||
                __instance.completes!=0||!trips.TryGetValue(__instance,out var trip))return;
            var s=__instance.squad;
            if(!s||!s.Server||s.GroundOrderRevision==trip.Revision)return;
            var delta=s.Destination-__instance.site;
            delta.y=0;
            if((s.HasDestination||s.BlockedRetryAt>0)&&delta.sqrMagnitude<.25f)
            {
                // A reissued leg to this same site still serves the project.
                trip.Revision=s.GroundOrderRevision;
                return;
            }
            __instance.ordered=false;
            trips.Remove(__instance);
        }
    }
}
