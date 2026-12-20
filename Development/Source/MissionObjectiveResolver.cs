using System.Collections.Generic;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Objectives;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class MissionObjectiveResolver
    {
        private static readonly Dictionary<uint,float> nextProbe=new Dictionary<uint,float>();
        private static readonly Dictionary<uint,GlobalPosition> selectedGoals=new Dictionary<uint,GlobalPosition>();
        private static readonly Dictionary<uint,Objective> selected=new Dictionary<uint,Objective>();
        internal static void Reset(){nextProbe.Clear();selected.Clear();selectedGoals.Clear();}
        internal static bool PendingStillValid(Squad s){Objective obj;if(!selected.TryGetValue(s.Vehicle.persistentID.Id,out obj))return true;GlobalPosition goal;if(selectedGoals.TryGetValue(s.Vehicle.persistentID.Id,out goal)&&s.PendingObjective!=goal){selected.Remove(s.Vehicle.persistentID.Id);selectedGoals.Remove(s.Vehicle.persistentID.Id);return true;}if(obj.Status==ObjectiveStatus.Running&&obj.FactionHQ==s.Vehicle.HQ.Value&&MissionManager.Runner!=null&&MissionManager.Runner.ActiveObjectives.Contains(obj))return true;selected.Remove(s.Vehicle.persistentID.Id);nextProbe.Remove(s.Vehicle.persistentID.Id);return false;}
        internal static bool TryAcquire(Squad squad,out GlobalPosition goal)
        {
            goal=default(GlobalPosition);
            if(squad==null||squad.Vehicle==null||MissionManager.i==null||
                squad.Mode!=SquadMode.Ground||!squad.AutonomousObjectives||squad.ManualDestination)return false;
            var own=squad.Vehicle.HQ.Value;
            var runner=MissionManager.Runner;
            if(own==null||runner==null)return false;
            uint id=squad.Vehicle.persistentID.Id;float until;
            if(nextProbe.TryGetValue(id,out until)&&Time.time<until)return false;
            if(nextProbe.Count>2048)nextProbe.Clear();nextProbe[id]=Time.time+5f;
            float limitSq = GroundTransport.FootGoalLimitSq(squad);
            GlobalPosition nativeGoal;
            Objective nativeSelected;
            if(MissionPosition.TryGetClosestPosition(squad.Vehicle,out nativeGoal)&&MissionPosition.TryGetClosestObjective(squad.Vehicle,out nativeSelected)&&nativeSelected.Status==ObjectiveStatus.Running&&nativeSelected.FactionHQ==own)
            {
                Vector3 pos=nativeGoal.ToLocalPosition(),support;
                var offset=pos-squad.transform.position;offset.y=0;
                if(offset.sqrMagnitude<=limitSq&&Vector3.Distance(pos,squad.transform.position)>2f&&WalkSurface.Ground(pos,squad.Vehicle,null,0,out support))
                {goal=support.ToGlobalPosition();Objective nativeObjective;if(MissionPosition.TryGetClosestObjective(squad.Vehicle,out nativeObjective)){selected[id]=nativeObjective;selectedGoals[id]=goal;}InfantryDiagnostics.Event("objective_acquired",squad,"native vehicle MissionPosition="+goal);return true;}
            }
            float best=float.MaxValue;bool found=false;
            foreach(var objective in runner.ActiveObjectives)
            {
                if(objective==null||objective.Status!=ObjectiveStatus.Running||objective.FactionHQ!=own)continue;
                // Only movement/capture/combat objectives with native positions.
                if(!(objective is CaptureAirbaseObjective)&&!(objective is DestroyUnitObjective)&&
                   !(objective is ReachWaypointsObjective)&&!(objective is ReachUnitsObjective))continue;
                var positioned=objective as IObjectiveWithPosition;if(positioned==null)continue;
                foreach(var target in positioned.Positions)
                {
                    Vector3 pos=target.Position.ToLocalPosition();
                    if(objective is DestroyUnitObjective)
                    {
                        var back=squad.transform.position-pos;back.y=0;
                        if(back.sqrMagnitude>.1f)pos+=back.normalized*90f;
                    }
                    var delta=pos-squad.transform.position;delta.y=0;float score=delta.sqrMagnitude;
                    if(float.IsNaN(score)||float.IsInfinity(score)||score<4f||score>limitSq||score>10000f*10000f||score>=best)continue;
                    Vector3 support;if(!WalkSurface.GroundNear(pos,squad.Vehicle,null,0,2f,3f,out support))continue;
                    best=score;goal=support.ToGlobalPosition();selected[id]=objective;selectedGoals[id]=goal;found=true;
                }
            }
            if(found)InfantryDiagnostics.Event("objective_acquired",squad,"native active mission goal="+goal);
            return found;
        }
    }
}
