using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Uses read-only game ground-route metadata and generic static cache placement
    // checks. This is only the supply job's fixed destination choice.
    internal static class GameSupplyRendezvous
    {
        private static readonly FieldInfo commanded = AccessTools.Field(typeof(GroundVehicle),"commandedDestination");
        private static readonly FieldInfo pathfinder = AccessTools.Field(typeof(GroundVehicle),"pathfinder");
        private static readonly FieldInfo waypoints = AccessTools.Field(typeof(PathfindingAgent),"waypoints");

        internal static void Assign(FixedSupplyRendezvous<GlobalPosition> choice,Unit recipient)
        {
            choice.Clear();
            Refresh(choice,recipient);
        }
        internal static void Refresh(FixedSupplyRendezvous<GlobalPosition> choice,Unit recipient)
        {
            if(!(recipient is GroundVehicle vehicle)){choice.Clear();return;}
            bool route = ActiveRoute(vehicle,out var destination,out var upcoming);
            var current=recipient.GlobalPosition();
            choice.Choose(route,upcoming,destination,
                (GlobalPosition waypoint,out GlobalPosition site)=>StaticSite(current,waypoint,out site));
        }

        private static bool ActiveRoute(GroundVehicle vehicle,out GlobalPosition destination,out IEnumerable<GlobalPosition> upcoming)
        {
            destination=default;upcoming=null;
            // Custom infantry has its own existing active ground destination.
            // Stock vehicles expose the current command and the remaining native
            // pathfinder waypoint list, ordered from the upcoming node onward.
            var squad=vehicle.GetComponent<Squad>();
            if(squad!=null)
            {
                if(squad.Mode!=SquadMode.Ground || !squad.HasDestination || squad.DugIn) return false;
                destination=squad.Destination;return true;
            }
            if(vehicle.GetHoldPosition())return false;
            destination=vehicle.GetDestination();
            var agent=pathfinder?.GetValue(vehicle);
            var remaining=agent==null?null:waypoints?.GetValue(agent) as List<GlobalPosition>;
            upcoming=remaining;
            // Native mission Unit Spawn orders initialize the planned path without
            // setting commandedDestination; a remaining native path is also an
            // active route. A hold always overrides either kind of metadata.
            return remaining!=null&&remaining.Count>0 ||
                commanded!=null&&commanded.GetValue(vehicle) is bool active&&active;
        }

        private static bool StaticSite(GlobalPosition current,GlobalPosition waypoint,out GlobalPosition site)
        {
            site=default;
            var delta=waypoint-current;delta.y=0f;
            if(!SupplyRendezvousRule.Nearby(delta.sqrMagnitude))return false;
            var requested=waypoint.ToLocalPosition();
            if(float.IsNaN(requested.y)||float.IsInfinity(requested.y))return false;
            // Reuse ordinary game ground/support checks, not a delivery or flight model.
            if(!WalkSurface.Ground(requested,null,null,0f,out var floor) || !WalkSurface.Free(floor,null,null))return false;
            if(!Physics.Raycast(floor+Vector3.up*.5f,Vector3.down,out var hit,1f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore) ||
               hit.collider==null || hit.collider.attachedRigidbody!=null || WalkSurface.Owner(hit.collider)!=null ||
               Mathf.Abs(hit.point.y-floor.y)>.2f)return false;
            site=floor.ToGlobalPosition();return true;
        }
    }
}
