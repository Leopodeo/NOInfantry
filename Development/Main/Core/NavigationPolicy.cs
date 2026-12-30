using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class NavigationPolicy
    {
        private static readonly Dictionary<FactionHQ,bool> policies=new Dictionary<FactionHQ,bool>();
        internal static void Reset(){policies.Clear();MissionObjectiveResolver.Reset();MapRoutes.Reset();}
        internal static bool For(FactionHQ hq)
        {bool value;return hq!=null&&policies.TryGetValue(hq,out value)?value:Plugin.AutonomousObjectives.Value;}
        internal static bool InitiallyAutonomous(Squad squad,bool hasWaypoints)
        {
            if(squad.EditorHold)return false;
            if(hasWaypoints)return true;
            var faction=squad.Vehicle.HQ.Value as FactionHQ;
            if(faction!=null&&policies.TryGetValue(faction,out var explicitPolicy))return explicitPolicy;
            return Plugin.AutonomousObjectives.Value&&(squad.Spec.Key switch
            {
                "RIFLE_SQUAD" or "STANDARD_SQUAD" or "ASSAULT_SQUAD" or "PARATROOPER" or "MOTORBIKE" or "MOTORBIKE_4" or "MOTORBIKE_2" or GroundTransportEditor.MechanizedSquad or GroundTransportEditor.MechanizedTeam=>true,
                _=>false
            });
        }

        internal static bool Allow(Squad s,Player player)
        {
            if(s==null)return true;
            if(!s.Initialized||s.Vehicle.disabled||s.Mode!=SquadMode.Ground)return false;
            return player!=null||(s.GroundPickupCarrier==null&&s.AutonomousObjectives&&Time.time>=s.Combat.MoraleRestUntil&&!s.Combat.WalkingToCover&&s.Combat.FlankMask==0&&!s.ThreatDetour.Active&&!s.CombatShelter&&!UrbanShelter.IsApproaching(s)&&!s.EditorHold&&!EditorWaypoints.Owns(s)&&s.Engagement==null&&s.ChargeOrder==null&&!MortarOrders.HasMission(s)&&!s.ManualDestination&&!SFRescue.Owns(s));
        }
        internal static void SetSquad(Squad s,bool autonomous)
        {
            if(!autonomous)AIDeliveredInfantry.Cancel(s);
            if(autonomous)MapRoutes.Clear(s);
            if(!autonomous)
            {
                s.Combat.PreserveCoverObjective(s);
                VehicleEngagement.Cancel(s);
            }
            bool newlyDelegated=autonomous&&!s.AutonomousObjectives;s.EditorRoutePaused=!autonomous;if(autonomous)s.EditorHold=false;
            s.AutonomousObjectives=autonomous;
            // Preserve the established explicit OFF -> ON delegation action.
            // A blocked route/AI reissue alone can never release a manual order.
            if(newlyDelegated&&!s.HasDestination&&s.ManualDestination){s.ManualDestination=false;s.BlockedRetryAt=0;}
            if(!autonomous&&!s.ManualDestination&&s.Mode==SquadMode.Ground)
            {if(s.HasDestination)RememberObjective(s,s.Destination);s.HasDestination=false;s.WalkingSpeed=0;s.SetDugIn(true);}
            if(autonomous)ResumePending(s);
            SquadNet.Dirty=true;
        }
        // An explicit player HOLD is stronger than disabling autonomous AI.
        // Both existing menus enter here, including a squad on a manual map order.
        internal static void Hold(Squad s,bool explicitOrder=true)
        {
            if(s==null||!s.Server)return;
            if(explicitOrder)
            {
                AIDeliveredInfantry.Cancel(s);
                s.GroundOrderRevision++;
                s.AfterShelterPickup=null;
                if(UrbanShelter.IsApproaching(s))UrbanShelter.Exit(s);
            }
            s.Combat.Interrupt(s);
            MapRoutes.Clear(s);
            VehicleEngagement.Cancel(s);
            MortarOrders.Clear(s);CombatSafety.ReleaseTriggers(s);
            s.ChargeOrder=null;
            if(s.AutoRescue)SFRescue.Set(s,false);
            s.EditorRoutePaused=true;NearbyGroundThreats.Cancel(s);s.AutonomousObjectives=false;s.HasPendingObjective=false;s.HasPendingManualOrder=false;
            s.HasDestination=false;s.ManualDestination=false;s.BlockedRetryAt=0;s.BlockedGeometry=0;
            s.RouteRecoveries=0;s.Route=null;
            if(s.LocalPath!=null)s.LocalPath.Cancelled=true;
            s.LocalPath=null;s.LocalPathIndex=0;s.LocalPathAttempts=0;
            s.AvoidanceSide=0;s.AvoidanceLockUntil=0;s.LastProgressDistance=float.MaxValue;
            s.NoProgressSeconds=0;s.StalledSeconds=0;s.WalkingSpeed=0;
            if(s.Vehicle!=null)
            {
                s.Vehicle.speed=0;var at=s.transform.position.ToGlobalPosition();s.Destination=at;
                F.Set(s.Vehicle,"destination",at);F.Set(s.Vehicle,"commandedDestination",false);
            }
            MemberNavigation.Wake(s);
            if(s.MemberMotion!=null)foreach(var state in s.MemberMotion)if(state!=null)
            {
                state.Speed=0;state.Motion=MemberNavigation.Motion.Hold;state.RouteFailures=0;
                state.PreviousGlobalWorld=state.GlobalWorld;state.PreviousPhase=state.Phase;
            }
            s.RememberHold();IdleMaintenance.Wake(s);SquadNet.Dirty=true;
            InfantryDiagnostics.Event("explicit_hold",s,"cancelled manual/objective movement, pending destinations and blocked-route retry");
        }
        internal static void RememberObjective(Squad s,GlobalPosition target)
        {s.PendingObjective=target;s.HasPendingObjective=true;}
        internal static void RememberManual(Squad s,GlobalPosition target)
        {s.PendingManualDestination=target;s.HasPendingManualOrder=true;}
        // A raw GroundVehicle.destination is NOT proof of a mission objective.
        // It can be a spawn point, a transport handoff, or a retired rally point.
        // Only explicit native ServerSetDestination events and player orders may
        // populate PendingObjective / PendingManualDestination. This avoids
        // phantom post-airdrop walking on missions with zero actual objectives.
        internal static void Reached(Squad s,GlobalPosition target,bool manual)
        {
            EditorWaypoints.Reached(s,target,manual);
            if(!manual&&s.HasPendingObjective&&s.PendingObjective==target)s.HasPendingObjective=false;
            // Manual map orders are temporary; a cached native objective resumes
            // on the next ground update if autonomous navigation remains enabled.
        }
        internal static void ResumePending(Squad s)
        {
            if(!s.Server||!s.Initialized||s.Vehicle.disabled||s.GroundPickupCarrier!=null&&!s.HasPendingManualOrder||s.Combat.WalkingToCover&&!s.HasPendingManualOrder||s.Engagement!=null||s.ChargeOrder!=null||SFRescue.Owns(s)||s.Mode!=SquadMode.Ground||s.ManualDestination||s.HasDestination||MissionManager.i==null||
                s.BlockedRetryAt>0||s.EditorHold||MortarOrders.Target(s)!=null)return;
            var commands=s.GetComponent<UnitCommand>();if(commands==null)return;
            if(s.HasPendingManualOrder)
            {
                var manual=UrbanShelter.StreetOrder(s,s.PendingManualDestination);
                if(GroundMovement.SetDestination(s,manual,true))s.HasPendingManualOrder=false;
                return;
            }
            if(Time.time<s.Combat.MoraleRestUntil)return;
            if(EditorWaypoints.Resume(s))return;
            if(s.AutonomousObjectives&&s.HasPendingObjective&&!MissionObjectiveResolver.PendingStillValid(s))s.HasPendingObjective=false;
            if(s.AutonomousObjectives&&!s.HasPendingObjective&&Plugin.AutoMissionObjectives!=null&&Plugin.AutoMissionObjectives.Value&&
                MissionObjectiveResolver.TryAcquire(s,out var selected))
                RememberObjective(s,selected);
            if(!s.AutonomousObjectives||!s.HasPendingObjective)
            {
                if(Plugin.AutoEngageNearby!=null&&Plugin.AutoEngageNearby.Value&&NearbyGroundThreats.TryStart(s))return;
                if(s.AutonomousObjectives&&Plugin.NavigationDiagnostics.Value&&Time.time>=s.NextObjectiveDiagnostic)
                {
                    s.NextObjectiveDiagnostic=Time.time+20f;
                    Plugin.Log.LogInfo("Infantry "+s.Vehicle.persistentID.Id+" has no ready navigation order.");
                }
                return;
            }
            var target=s.PendingObjective;
            // Native waypoint events are one-shot. Keep the *last objective* until
            // reached, so a manual detour, landing or blocked-route recovery does
            // not silently erase the mission's intended destination.
            if(!NativeDestinationApi.TrySend(commands,target,null)) return;
            if(!s.HasDestination||s.Destination!=target)
                Plugin.Log.LogWarning("Infantry could not resume a cached native objective; it remains pending.");
        }
        internal static string Apply(Player player,bool autonomous)
        {
            if(player==null||player.HQ==null)return "Choose a faction to change its infantry navigation policy.";
            if(GameManager.gameState==GameState.SinglePlayer||GameManager.gameState==GameState.Encyclopedia)policies[player.HQ]=autonomous;
            int count=0;
            foreach(var s in Squad.Live.Where(s=>s!=null&&s.Initialized&&!s.Vehicle.disabled&&SquadOwnership.CanCommand(s,player)))
            {if(autonomous)SetSquad(s,true);else Hold(s);count++;}
            return (autonomous?"Objective navigation enabled":"Hold position ordered")+" for squads you can command ("+count+" squads). "+
                (autonomous?"Active map orders retain priority.":"Current moves cancelled; new map orders remain available.");
        }
        internal static void RememberLocal(bool autonomous)
        {Player player;if(GameManager.GetLocalPlayer<Player>(out player)&&player!=null&&player.HQ!=null)policies[player.HQ]=autonomous;}
    }
    // CheckObstacles also issues a destination for the last known enemy when
    // there is no native mission position. It can be a dead contact. Identify
    // only that caller, without changing obstacle sensing or vehicle flags.
    [HarmonyPatch(typeof(GroundVehicle),"CheckObstacles")]
    internal static class GroundObstacleOrder
    {
        [System.ThreadStatic] private static GroundVehicle checking;
        private static void Prefix(GroundVehicle __instance,out GroundVehicle __state)
        {__state=checking;checking=__instance;}
        private static void Finalizer(GroundVehicle __state){checking=__state;}

        internal static bool WouldDivert(Squad s)
        {
            if(!ReferenceEquals(checking,s.Vehicle)||checking==null||s.Mode!=SquadMode.Ground||
               !(s.HasDestination||s.BlockedRetryAt>0||s.HasPendingObjective||s.HasPendingManualOrder))return false;
            // Keep normal objective changes, explicit orders and the idle
            // squad's usual ability to respond to contacts.
            return !MissionPosition.TryGetClosestPosition(checking,out _);
        }
    }

    // AI and player orders share the native server dispatcher. Reject AI before it
    // overwrites the cached player command, after native RPC faction checks have run.
    [HarmonyPatch]
    internal static class InfantryCommandOwnership
    {
        private static bool Prepare() => NativeDestinationApi.Method != null;
        private static System.Reflection.MethodBase TargetMethod() => NativeDestinationApi.Method;
        private static bool Prefix(UnitCommand __instance,GlobalPosition __0,Player __1)
        {
            var s=__instance.GetComponent<Squad>();
            if(s==null||!s.Server)return true;
            if(__1!=null&&!SquadOwnership.CanCommand(s,__1))return false;
            // Reject AI updates before writing PendingObjective. An order the carrier
            // refused must not wake up as soon as the pickup reaches the hatch.
            if(__1==null&&(s.GroundPickupCarrier!=null||GroundObstacleOrder.WouldDivert(s)))return false;
            if(__1!=null)AIDeliveredInfantry.Cancel(s);
            else if(!SFRescue.IsGoal(s,__0)&&AIDeliveredInfantry.KeepDestination(s,__0))return false;
            bool allowed=NavigationPolicy.Allow(s,__1)||SFRescue.IsGoal(s,__0);
            if(!s.Vehicle.disabled)
            {
                if(__1==null&&!SFRescue.IsGoal(s,__0))NavigationPolicy.RememberObjective(s,__0);
                else if(s.Mode!=SquadMode.Ground)NavigationPolicy.RememberManual(s,__0);
            }
            return allowed;
        }
    }
}
