using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Ground deployment only: soldiers exit close together and spread after the
    // squad physically moves clear of the aircraft. Parachute regroup is separate.
    // Failed ground routes temporarily compress the team for a safer retry.
    internal static class GroundFormation
    {
        // The closest authored slot pair is 1.5297 units apart. Keep at least 85 cm
        // between neighbors during assembly even at minimum configured spread.
        private const float MinBaseGap=1.529f, MinDeploymentGap=.85f;
        private static float DeploymentScale
        {get{return Mathf.Max(Compact,MinDeploymentGap/(MinBaseGap*Catalog.FormationScale));}}
        internal static Vector3 CompactSlot(int index,int count)
        {return Catalog.Formation(index,count)*DeploymentScale;}
        // Stable per-squad per-soldier displacement for the final ground assembly.
        // No frame-time wobble or new networking state. The original compact
        // formation and safety tests remain the baseline at the ramp itself.
        internal static Vector3 DeploymentSlot(Squad squad,int index)
        {
            var feet=squad.Deployment?.LocalFeet;
            if(feet!=null&&index<feet.Length&&feet[index].HasValue)return feet[index].Value;
            Vector3 baseSlot=CompactSlot(index,squad.Members.Length);
            if(squad.Deployment!=null&&squad.Deployment.Portal!=0)
            {
                var outward=squad.Deployment.Exit-squad.Deployment.Entry;outward.y=0;outward.Normalize();var tangent=Vector3.Cross(Vector3.up,outward);
                return tangent*baseSlot.x+outward*baseSlot.z;
            }
            // Each unloading squad gets its own assembly lane. Two squads
            // share the ramp, but should not be assigned to the exact same
            // eight footprint coordinates after exiting it.
            if(squad.Deployment!=null)
            {
                int sector=squad.Deployment.CoverSector;
                float side=sector%2==0?-1f:1f;
                float radius=1;for(int i=0;i<squad.Members.Length;i++)radius=Mathf.Max(radius,CompactSlot(i,squad.Members.Length).magnitude);
                float bank=Mathf.Max(squad.Deployment.HotDrop?5f:2.5f,radius+1.25f);
                baseSlot+=squad.Deployment.PathRight*side*(bank+(sector/2)*bank*2f);
            }
            if(Plugin.OrganicFormations==null||!Plugin.OrganicFormations.Value)return baseSlot;
            unchecked
            {
                uint id=squad.Vehicle.persistentID.Id;
                uint k=(id+1u)*747796405u+((uint)index+1u)*2891336453u;
                k^=k>>16;k*=2246822519u;k^=k>>13;
                float x=((k&65535u)/65535f-.5f)*1.1f;
                k=k*3266489917u+668265263u;
                float z=((k&65535u)/65535f-.5f)*1.1f;
                // Two neighbors may both move inward, so each gets half the spare gap.
                float available=MinBaseGap*Catalog.FormationScale*DeploymentScale-MinDeploymentGap;
                return baseSlot+Vector3.ClampMagnitude(new Vector3(x,0,z),Mathf.Max(0f,available*.5f));
            }
        }
        private static float Compact
        {get{return Plugin.GroundCompactScale==null ? .5f :Plugin.GroundCompactScale.Value;}}
        internal static void Begin(Squad s,bool compressed=true)
        {
            s.AdaptiveGroundFormation=true;
            s.AdaptiveFormationScale=compressed ? Compact : 1f;
            s.AdaptiveTravel=compressed ? 0f : Plugin.GroundSpreadDistance.Value;
            s.AdaptiveStableTime=0;
            s.AdaptiveBlockedSamples=0;
            s.AdaptiveAccumulator=0;
            s.AdaptiveRecoveryUntil=0;
            s.AdaptivePreviousCenter=s.transform.position.ToGlobalPosition();
            s.AdaptiveFormationOrigin=s.transform.position.ToGlobalPosition();
            s.FormationRetryAfter=new float[s.Members.Length];
        }
        internal static void RequestRecovery(Squad s)
        {
            if(s==null||!s.AdaptiveGroundFormation||!s.Server)return;
            // Do not restart the timer every blocked physics frame. A single
            // recovery window allows the route planner to do meaningful work.
            if(Time.time<s.AdaptiveRecoveryUntil)return;
            s.AdaptiveRecoveryUntil=Time.time+Plugin.GroundRecoveryPause.Value;
            s.AdaptiveFormationOrigin=s.transform.position.ToGlobalPosition();
            s.AdaptiveTravel=0;
            s.AdaptiveStableTime=0;
        }
        internal static void Tick(Squad s,float dt)
        {
            if(s==null||!s.AdaptiveGroundFormation||s.Members==null||dt<=0)return;
            s.AdaptiveAccumulator+=dt;
            if(s.AdaptiveAccumulator<.35f)return;
            dt=Mathf.Min(.50f,s.AdaptiveAccumulator);s.AdaptiveAccumulator=0;
            Vector3 center=s.transform.position;
            // Convert the saved global point into today's local frame; raw
            // previous-frame Vector3 coordinates would treat an origin shift
            // as hundreds of metres of physical walking.
            var shift=center-s.AdaptivePreviousCenter.ToLocalPosition();shift.y=0;
            s.AdaptivePreviousCenter=center.ToGlobalPosition();
            float moved=Mathf.Min(1f,shift.magnitude);
            // Use actual displacement, not the controller's Rigidbody velocity
            // (which is always zero because it is kinematic).
            if(s.Server && s.HasDestination && (s.LocalPath!=null || s.StalledSeconds>.6f))
                RequestRecovery(s);
            bool moving=moved>.005f;
            if(s.Server&&Time.time>=s.AdaptiveRecoveryUntil&&moving)
            {
                s.AdaptiveStableTime+=dt;
                if(s.AdaptiveStableTime>1f)
                {
                    var away=center-s.AdaptiveFormationOrigin.ToLocalPosition();away.y=0;
                    s.AdaptiveTravel=Mathf.Max(s.AdaptiveTravel,away.magnitude);
                }
            }
            else if(s.Server&&!moving)s.AdaptiveStableTime=0;
            float distance=Plugin.GroundSpreadDistance==null?20f:Plugin.GroundSpreadDistance.Value;
            if(s.Server)
            {
                float target=Time.time<s.AdaptiveRecoveryUntil?Compact:
                    Mathf.Lerp(Compact,1f,Mathf.Clamp01(s.AdaptiveTravel/Mathf.Max(1f,distance)));
                s.AdaptiveFormationScale=Mathf.MoveTowards(s.AdaptiveFormationScale,target,dt*.38f);
            }
            // Individual movement is owned exclusively by MemberNavigation.
            // This stage manages formation scale and route recovery only.
            if(s.Server&&s.HasDestination&&MemberNavigation.StalledCount(s)>0)
                RequestRecovery(s);
            // This is a locally derived presentation state, not an additional
            // networked squad identity or an independent AI unit.
        }
    }
}
