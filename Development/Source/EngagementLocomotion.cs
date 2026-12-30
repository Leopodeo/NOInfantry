using UnityEngine;

namespace NOInfantry.Squads
{
    // A movement episode, not another engagement or navigation controller.
    // Retains the order in its original owner throughout a temporary standstill.
    internal sealed class EngagementMovementPause
    {
        internal const float QuietSeconds=2f;
        internal bool Active{get;private set;}
        private bool manualOverride;
        private float lastActivity=float.NegativeInfinity;

        internal bool Evaluate(bool eligible,bool activity,float now)
        {
            if(!eligible){Clear();return false;}
            if(activity)lastActivity=now;
            if(now-lastActivity>=QuietSeconds)
            {
                Active=false;manualOverride=false;
            }
            if(manualOverride)return false;
            if(activity)Active=true;
            return Active;
        }

        // A newly issued manual movement order can take over the current episode.
        // It is not a permanent opt-out: once quiet, later activity can pause again.
        internal void Override(bool activity,float now)
        {
            if(activity)lastActivity=now;
            manualOverride=Active||now-lastActivity<QuietSeconds;
            Active=false;
        }

        internal void Clear()
        {
            Active=false;manualOverride=false;lastActivity=float.NegativeInfinity;
        }
    }

    internal static class EngagementLocomotion
    {
        internal static bool Activity(Squad s)
        {
            if(s==null||s.HoldFire)return false;
            // Existing game reaction and presentation-activity signals. No new
            // acquisition, prioritization, shot decision or weapon mechanics.
            if(s.Combat.PausedAdvance||s.Combat.UnderFire)return true;
            if(s.Members==null)return false;
            foreach(var member in s.Members)
            {
                if(member==null||member.Part==null||member.Model==null||member.Model.Dead||
                   member.Part.hitPoints<=0||FieldOperators.Detached(member))continue;
                // The soldier's existing animation uses these two readiness cues.
                // Native turrets can retain a disabled target until their next
                // acquisition pass. It must not extend a movement pause.
                var contact=member.Turret!=null?member.Turret.GetTarget():null;
                if((contact!=null&&!contact.disabled)||LauncherLoadout.SecondaryActive(member))return true;
            }
            return false;
        }

        internal static bool Tick(Squad s)
        {
            // Existing cover, recovery, transport and special route owners retain
            // control of their movement. Ordinary root/waypoint movement alone pauses.
            bool eligible=s.Server&&s.Mode==SquadMode.Ground&&!s.Vehicle.disabled&&
                (s.HasDestination||s.BlockedRetryAt>0)&&!s.HoldFire&&!s.EditorHold&&!s.HasPendingManualOrder&&
                s.GroundPickupCarrier==null&&s.F7PickupAircraft==null&&s.AfterShelterPickup==null&&
                s.ShelterSlots==null&&!UrbanShelter.IsApproaching(s)&&!s.Combat.WalkingToCover&&
                s.Combat.CoverFeet==null&&s.Combat.CoverOffset.sqrMagnitude<=.01f&&
                s.Engagement==null&&s.ChargeOrder==null&&!SFRescue.Owns(s)&&!Motorbikes.Riding(s)&&
                !IndirectFire.Owns(s)&&!MortarOrders.HasMission(s)&&!EngineeringWork.Backing(s)&&Time.time>=s.SafeDropUntil;
            if(!s.EngagementPause.Evaluate(eligible,eligible&&Activity(s),Time.time))return false;
            // Keep the existing route, waypoint index and command ownership intact.
            // Deliberate stationary time cannot count as failed route progress.
            s.WalkingSpeed=s.Vehicle.speed=0f;
            s.NoProgressSeconds=s.StalledSeconds=0f;
            if(!s.DugIn)s.SetDugIn(true);
            return true;
        }
    }
}
