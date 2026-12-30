using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsMedicalEvac
    {
        // A human rescue pilot can already have passengers. If that pilot
        // disconnects, the normal AI manifest release would eject *every*
        // carried squad and spend fresh rails. Bind this authority to the
        // exact return plan, never the aircraft's later sorties.
        sealed class ReturnPermit
        {
            internal Aircraft Carrier;
            internal Squad Patients;
            internal uint CarrierNet,TeamNet;
            internal bool Selective;
        }
        static ConditionalWeakTable<InfantrySortiePlan,ReturnPermit> returnPermits=new();
        static void RememberReturn(Flight t)
        {
            returnPermits.Add(t.Plan,new ReturnPermit{Carrier=t.Aircraft,Patients=t.Lift,
                CarrierNet=t.Aircraft.NetId,TeamNet=t.Lift.Vehicle.NetId});
        }

        [HarmonyPrefix,HarmonyPatch(typeof(InfantryTransportPilotState),"TryRelease")]
        static bool PatientRelease(InfantryTransportPilotState __instance)
        {
            var state=__instance;
            if(state.plan==null||!returnPermits.TryGetValue(state.plan,out var permit))return true;
            var a=permit.Carrier;var team=permit.Patients;
            // Keep a superseded or aborted leg sealed, including late pilot
            // retries after the reservation has already been removed.
            if(state.finished||!a||a.NetId!=permit.CarrierNet||!team||!team.Vehicle||
               team.Vehicle.NetId!=permit.TeamNet||team.Vehicle.disabled||team.AliveCount==0||
               team.Mode!=SquadMode.Carried||team.CarrierId!=a.persistentID.Id||
               !flights.TryGetValue(a,out var t)||t.Human||t.Diverting||t.Lift!=team||t.Plan!=state.plan||
               !Registered(t,Stage.Returning)||!Owns(t))return false;
            // Native Ready accepts a stop within 28 m of the planned pad.
            // Check the aircraft's actual field at the instant of release,
            // including ordinary single-team flights and last-frame captures.
            if(!Transport.GroundSafe(a))return false;
            var field=ReceivingAt(t,a.transform.position);
            if(!t.Departed||state.method!=Insertion.Ground||!field)
            {
                QueueDiversion(t);
                return false;
            }
            t.Landed=field;
            if(!permit.Selective)
            {
                if(Transport.Fresh(a).Length==0)
                {
                    var carried=Transport.Carried(a);
                    if(carried.Length==1&&carried[0]==team)return true; // ordinary patient-only delivery
                }
                permit.Selective=true;
            }

            // TryRelease is called only after the core's approach, door and
            // speed checks. Use the same one-team exit as a human pickup.
            var previous=AIAircraftPolicy.ActiveRelease;
            try
            {
                AIAircraftPolicy.ActiveRelease=a;
                if(VcsOrders.AirExitRequest(team,a).Accepted==0)return false;
            }
            finally{AIAircraftPolicy.ActiveRelease=previous;}
            state.remaining=0;state.releasedAt=Time.time;state.releaseStarted=true;
            return false;
        }

        // Let the pilot hold for the real doorway clearance, then finish the
        // medical task without attempting a second release of healthy riders.
        // Leave TotalLoad untouched for mass, retained cargo and safety.
        [HarmonyPrefix,HarmonyPatch(typeof(InfantryTransportPilotState),"PendingLoad")]
        static bool RemainingPatients(InfantryTransportPilotState __instance,ref int __result)
        {
            if(!__instance.releaseStarted||__instance.plan==null||
               !returnPermits.TryGetValue(__instance.plan,out var permit)||!permit.Selective)return true;
            var s=permit.Patients;var a=permit.Carrier;
            __result=a&&s&&s.Mode==SquadMode.Carried&&s.CarrierId==a.persistentID.Id?1:0;
            return false;
        }
    }
}
