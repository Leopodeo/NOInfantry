using UnityEngine;

namespace NOInfantry.Squads
{
    // Temporarily own an autonomous route while a nearby vehicle can be engaged.
    // The normal objective stays pending and all explicit orders can interrupt.
    internal sealed class VehicleEngagement
    {
        private static readonly float[] offsets={0f,-38f,38f,-72f,72f};
        internal readonly GroundVehicle Target;
        private readonly Member launcher;
        private readonly int ammunition;
        private readonly float deadline;
        private float nextCheck;

        private VehicleEngagement(GroundVehicle target,Member member)
        {
            Target=target;
            launcher=member;
            ammunition=ShortAT.Remaining(member.Secondary);
            deadline=Time.time+12f;
        }

        private static bool Available(Squad squad)
        {
            return squad.Mode==SquadMode.Ground&&squad.AutonomousObjectives&&!squad.EditorHold&&
                !squad.ManualDestination&&!squad.HasPendingManualOrder&&squad.ChargeOrder==null&&
                !SFRescue.Owns(squad)&&MortarOrders.Target(squad)==null;
        }

        private static bool CanUse(Member member,Unit target)
        {
            return member.Part.hitPoints>0&&!member.Model.Dead&&ShortAT.Remaining(member.Secondary)>0&&
                (InfantryProjectiles.IsRocket(member.Secondary.info)||member.Role==Role.GuidedAntiTank)&&
                LauncherLoadout.InRange(member,target);
        }

        internal static void Tick(Squad squad)
        {
            var active=squad.Engagement;
            if(active!=null)
            {
                active.Update(squad);
                return;
            }
            if(!Plugin.OpportunisticVehicleEngagement.Value||!Available(squad)||
                !squad.HasDestination||Time.time<squad.NextVehicleEngagement)return;
            squad.NextVehicleEngagement=Time.time+1.3f+(squad.Vehicle.persistentID.Id%9)*.04f;

            GroundVehicle nearest=null;
            Member operatorMember=null;
            float best=float.PositiveInfinity;
            foreach(var contact in NativeContacts.For(squad.Vehicle.HQ.Value))
            {
                if(!(contact is GroundVehicle vehicle)||vehicle.GetComponent<Squad>()!=null||
                    !NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value,vehicle))continue;
                float distance=(vehicle.transform.position-squad.transform.position).sqrMagnitude;
                if(distance>=best)continue;
                foreach(var member in squad.Members)
                {
                    if(!CanUse(member,vehicle))continue;
                    nearest=vehicle;operatorMember=member;best=distance;
                    break;
                }
            }
            if(nearest==null)return;

            bool clear=LauncherLoadout.Clear(squad,operatorMember,nearest);
            Vector3 position=default(Vector3);
            if(!clear&&!FindPosition(squad,operatorMember,nearest,out position))return;
            var original=squad.Destination;
            squad.Engagement=new VehicleEngagement(nearest,operatorMember);
            if(clear)Stop(squad);
            else if(!GroundMovement.SetDestination(squad,position.ToGlobalPosition(),engagement:true))
            {
                squad.Engagement=null;
                return;
            }
            if(!squad.HasPendingObjective)NavigationPolicy.RememberObjective(squad,original);
            CombatIdleBudget.WakeNow(squad);
            InfantryDiagnostics.Event("vehicle_engagement",squad,clear?"paused for a clear shot":"taking a short approach for a clear shot");
        }

        private void Update(Squad squad)
        {
            if(!Plugin.OpportunisticVehicleEngagement.Value||!Available(squad)||Time.time>=deadline||
                !NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value,Target)||
                ShortAT.Remaining(launcher.Secondary)<ammunition||!CanUse(launcher,Target))
            {
                Cancel(squad);
                if(Available(squad)&&squad.HasPendingObjective&&MissionObjectiveResolver.PendingStillValid(squad))
                    GroundMovement.SetDestination(squad,squad.PendingObjective);
                return;
            }
            if(Time.time<nextCheck)return;
            nextCheck=Time.time+.3f;
            if(squad.HasDestination&&LauncherLoadout.Clear(squad,launcher,Target))Stop(squad);
        }

        private static bool FindPosition(Squad squad,Member member,GroundVehicle target,out Vector3 point)
        {
            var here=squad.transform.position;
            var aim=RocketFireControl.TargetPoint(target);
            var toward=aim-here;toward.y=0;
            var formationOffset=member.Part.transform.position-here;
            formationOffset.y=0;
            var range=member.Secondary.info.targetRequirements;
            foreach(float angle in offsets)
            {
                var guess=here+Quaternion.Euler(0,angle,0)*toward.normalized*12f;
                if(!WalkSurface.GroundNear(guess,squad.Vehicle,null,Plugin.GroundHeight.Value,2f,3f,out point)||
                    !WalkSurface.ConnectedGround(here,point,squad.Vehicle,null,Plugin.GroundHeight.Value))continue;
                var predicted=point+formationOffset+Vector3.up*1.45f;
                float distance=(predicted-aim).sqrMagnitude;
                if(distance<range.minRange*range.minRange||distance>range.maxRange*range.maxRange)continue;
                if(ShotPath.Segment(predicted,aim,squad.Vehicle,target))return true;
            }
            point=Vector3.zero;
            return false;
        }

        internal static void Cancel(Squad squad)
        {
            if(squad.Engagement==null)return;
            squad.Engagement=null;
            squad.NextVehicleEngagement=Time.time+12f;
            Stop(squad);
        }

        private static void Stop(Squad squad)
        {
            if(squad.LocalPath!=null)squad.LocalPath.Cancelled=true;
            squad.LocalPath=null;
            squad.Route=null;
            squad.RememberHold();
            squad.Vehicle.speed=0;
        }
    }
}
