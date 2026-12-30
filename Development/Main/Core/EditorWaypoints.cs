using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Native SavedVehicle/VehicleWaypoint storage and native objective names.
    // Multiple waypoints activated by one event form an ordered route rather
    // than the native reverse loop replacing every point with the last order.
    public sealed class EditorWaypoints : MonoBehaviour
    {
        private readonly List<VehicleWaypoint> points=new List<VehicleWaypoint>();
        private readonly HashSet<string> activated=new HashSet<string>();
        private Squad squad;private bool cancelled,issued,spawnChecked;private GlobalPosition active;private SavedVehicle source;
        internal static bool Owns(Squad s)
        {var route=s==null?null:s.GetComponent<EditorWaypoints>();return route!=null&&!route.cancelled&&route.points.Count>0;}
        internal static bool CanRetry(Squad s)
        {
            var route=s.GetComponent<EditorWaypoints>();
            return !s.EditorHold&&!s.EditorRoutePaused&&route!=null&&!route.cancelled&&
                route.issued&&route.points.Count>0&&route.active==s.Destination;
        }
        internal static void Cancel(Squad s)
        {var route=s.GetComponent<EditorWaypoints>();if(route!=null){route.cancelled=true;route.issued=false;}}
        internal void Load(SavedVehicle saved)
        {
            if(saved==null||ReferenceEquals(source,saved))return;source=saved;
            squad=GetComponent<Squad>();points.Clear();activated.Clear();activated.Add("Unit Spawn");cancelled=false;issued=false;
            if(saved.waypoints!=null)foreach(var point in saved.waypoints)
                if(point!=null&&Finite(point.position))points.Add(new VehicleWaypoint{position=point.position,objective=point.objective});
            MissionManager.onObjectiveStarted.RemoveListener(this);MissionManager.onObjectiveStarted.AddListener(this,OnObjective);
            StartAirborne();
        }
        internal static bool IsAirSpawn(Squad s)
        {
            // Use the existing terrain/sea probe, which skips the squad's own
            // bodies and other infantry instead of treating them as the ground.
            return s!=null&&GameManager.gameState!=GameState.Editor&&
                ParaFlight.Height(s.transform.position+Vector3.up,s.Vehicle,null)>8f;
        }
        internal static void SpawnAirborne(Squad s,SavedVehicle saved)
        {
            var route=s.GetComponent<EditorWaypoints>()??s.gameObject.AddComponent<EditorWaypoints>();
            route.squad=s;route.Load(saved);route.StartAirborne();
        }
        private void StartAirborne()
        {
            if(spawnChecked||squad==null||!squad.Initialized||!squad.Server||(squad.Mode!=SquadMode.Ground&&squad.Mode!=SquadMode.Airborne))return;
            spawnChecked=true;if(!IsAirSpawn(squad))return;
            var positions=new Vector3[squad.Members.Length];for(int i=0;i<positions.Length;i++)positions[i]=squad.Members[i].Part.transform.position;
            // Directly spawned soldiers are already outside the aircraft. Reuse
            // the individual parachute/landing/assembly pipeline regardless of
            // equipped chute inventory; no aircraft or cabin stage is needed.
            AirDrop.RecoverPositions(squad,positions,null);
            if(ParachutePlan.Capable(squad.Spec))
            {
                // Keep the existing waypoint HAHO assignment; with no active
                // valid LZ use the same steerable canopy but descend vertically.
                squad.Flight.JumpMode=2;
                if(points.Count>0&&(string.IsNullOrEmpty(points[0].objective)||activated.Contains(points[0].objective))&&
                   ParachutePlan.LandingZone(points[0].position,out var landing))
                {squad.Flight.HasLZ=true;squad.Flight.LZ=landing;points.RemoveAt(0);}
                else squad.Flight.VerticalSpawnDescent=true;
            }
            SquadNet.Dirty=true;
        }
        private static bool Finite(GlobalPosition p)=>!float.IsNaN(p.x)&&!float.IsNaN(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.x)&&!float.IsInfinity(p.y)&&!float.IsInfinity(p.z);
        private void OnObjective(Objective objective)
        {if(objective?.SavedObjective!=null)activated.Add(objective.SavedObjective.UniqueName);}
        private void OnDestroy(){MissionManager.onObjectiveStarted.RemoveListener(this);}
        internal static bool Resume(Squad s)
        {
            var route=s.GetComponent<EditorWaypoints>();
            if(route==null||route.cancelled||route.points.Count==0)return false;
            if(s.EditorRoutePaused||s.EditorHold||s.HasDestination||s.ManualDestination)return true;
            var next=route.points[0];
            if(!string.IsNullOrEmpty(next.objective)&&!route.activated.Contains(next.objective))return true;
            route.active=next.position;route.issued=GroundMovement.SetDestination(s,next.position,false);
            return true;
        }
        internal static void Reached(Squad s,GlobalPosition destination,bool manual)
        {
            var route=s.GetComponent<EditorWaypoints>();
            if(route==null||route.cancelled||manual||!route.issued||route.active!=destination)return;
            route.issued=false;if(route.points.Count>0)route.points.RemoveAt(0);
            s.HasPendingObjective=false;
        }
        internal int Remaining=>cancelled?0:points.Count;
        [HarmonyPatch(typeof(GroundVehicle),"GetMissionWaypoints")]
        private static class LoadNative
        {
            private static bool Prefix(GroundVehicle __instance,SavedVehicle __0)
            {
                if(__instance.GetComponent<Squad>()==null)return true;
                var route=__instance.GetComponent<EditorWaypoints>()??__instance.gameObject.AddComponent<EditorWaypoints>();
                route.Load(__0);return false;
            }
        }
    }
}
