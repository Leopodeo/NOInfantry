using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class AIAircraftPolicy
    {
        // Flexible ground/rope orders keep the original infantry objective.
        // Look for a safer arrival while the helicopter still has stopping
        // distance. Only contacts already available to this faction count.
        internal static float BrakingRoom(float speed) => Mathf.Max(280f, speed*1.35f+speed*speed/9f);

        // Fallback for airframes without a compatible hover controller.
        // Native Hover closes each horizontal axis at 1.5 * sqrt(remaining).
        // Time to go therefore scales with sqrt(range). A diagonal is slightly
        // faster than an axial arrival. Blend into and out of a 3 m/s glide.
        private const float ArrivalEase=5.5f;
        private static float DescentSeconds(float cruise,float end)=>
            Mathf.Max(27f,(cruise-end)/3f+ArrivalEase);

        internal static float ArrivalRange(float cruise,float end,float aboveSite)
        {
            float seconds=DescentSeconds(Mathf.Max(cruise,aboveSite),end);
            // Give fast diagonal arrivals time to settle. Very high arrivals
            // still use native forward terrain following before the final leg.
            return Mathf.Min(1800f,.80f*seconds*seconds);
        }

        internal static float ArrivalClearance(float distance,float speed,float cruise,float end)
        {
            float span=DescentSeconds(cruise,end);
            float t=Mathf.Min(span,1.21f*Mathf.Sqrt(distance));
            float remaining=span-t;
            float area=t<ArrivalEase?t*t/(2f*ArrivalEase):
                remaining<ArrivalEase?span-ArrivalEase-remaining*remaining/(2f*ArrivalEase):t-ArrivalEase*.5f;
            float path=Mathf.Lerp(end,cruise,area/(span-ArrivalEase));
            // Crossing the mark at speed is an overflight. Preserve the 22 m
            // buffer until both the range and the actual stopping error fall.
            float guard=Mathf.Max(Mathf.InverseLerp(6f,85f,distance),Mathf.InverseLerp(3.2f,15f,speed));
            guard=Mathf.Max(guard,Mathf.InverseLerp(9f,81f,speed*speed-6f*distance));
            return Mathf.Max(path,Mathf.Lerp(end,Mathf.Max(22f,end),guard));
        }

        // If a ridge, diversion or high entry delays descent, shorten the
        // horizontal stride. A floor on closing speed carries us off a shelf
        // above a lower LZ. Keep the assigned site unchanged throughout.
        internal static float ArrivalSpeed(float distance,float heightToLose,float excess,float ground)
        {
            float seconds=Mathf.Max(0f,heightToLose)/3.2f+2f*Mathf.InverseLerp(0f,14f,heightToLose);
            // Nominal square-root deceleration starts at twice the average
            // closing speed. Late, high arrivals need a steadier, slower leg.
            float late=Mathf.InverseLerp(6f,30f,excess)*(1f-Mathf.InverseLerp(180f,750f,distance));
            float pace=Mathf.Lerp(2f,1.08f,late)*distance/Mathf.Max(1f,seconds);
            float shelf=Mathf.Min(4f,distance*.4f)*Mathf.InverseLerp(5f,35f,ground);
            return Mathf.Max(shelf,pace);
        }

        // Hover adds (aim - previousAim)/dt to its square-root velocity.
        // Solve that equation for the next aim instead of dragging a waypoint
        // behind the aircraft, which would introduce an unintended velocity.
        internal static float ArrivalOffset(float delta,float offset,float desired,float dt)
        {
            float q=delta+offset+desired*dt;
            float half=.75f*dt;
            float root=Mathf.Sqrt(Mathf.Abs(q)+half*half)-half;
            return Mathf.Sign(q)*root*root-delta;
        }

        internal static bool LightRotor(Aircraft a) => a.autopilot is AutopilotHelo &&
            Transport.IsIbis(a.definition)&&!HelicopterTransport.RampOnly(a.definition)&&
            !PayloadStructure.Tarantula(a);

        // Survey the curved corridor once at the entry gate. The polar
        // curve sweeps up to 73 degrees (113 for a tight hook) on a clear Ibis arrival.
        // Sample the same curve as the pilot. Test both sides before falling back to straight in.
        internal static float HookSide(Aircraft a,GlobalPosition mark,Vector3 course,float range,bool tight=false)
        {
            var site=mark.ToLocalPosition();
            if(!SiteSafe(a,site,350f))return 0f;
            var cross=Vector3.Cross(Vector3.up,course);
            float preferred=Vector3.Dot(a.rb.linearVelocity,cross)<0f?-1f:1f;
            if(ClearHook(a,site,course,cross*preferred,range,tight))return preferred;
            return ClearHook(a,site,course,cross*(-preferred),range,tight)?-preferred:0f;
        }

        private static bool ClearHook(Aircraft a,Vector3 site,Vector3 course,Vector3 side,float range,bool tight)
        {
            var from=site-course*range+Vector3.up*32f;
            for(float radius=range;radius>20f;)
            {
                radius=Mathf.Max(20f,.79f*radius);
                float angle=RotorArrival.HookAngle(radius/range,tight);
                float outer=Mathf.InverseLerp(20f,120f,radius);
                var to=site+(side*Mathf.Sin(angle)-course*Mathf.Cos(angle))*radius+
                    Vector3.up*Mathf.Lerp(13f,32f,outer);
                if(SiteReserved(a,to)||Physics.CheckCapsule(from,to,Mathf.Lerp(7f,15f,outer),
                    PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore))return false;
                from=to;
            }
            return true;
        }

        // Only down-weight exposure when solid terrain or scenery really
        // crosses the line to a reported gun. Keep a margin at both ends.
        private static float VisibleRisk(Vector3 point,System.Collections.Generic.List<AIInsertionRelease.Defense> threats)
        {
            float risk=0f;
            foreach(var threat in threats)
            {
                var to=threat.At+Vector3.up*4f-point;
                float distance=to.magnitude;
                if(distance>=threat.Range*1.14f)continue;
                float weight=threat.Weight*Mathf.SmoothStep(1f,0f,Mathf.InverseLerp(.30f,1.14f,distance/threat.Range));
                if(distance>80f&&Physics.Raycast(point,to/distance,distance-38f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                    weight*=.20f;
                risk+=weight;
            }
            return risk;
        }

        internal static bool ProtectedArrival(Aircraft a,InfantrySortiePlan plan,float speed,
            out GlobalPosition site,out Insertion method)
        {
            site=default;
            method=plan.Method;
            if(!plan.CanRelocate||method==Insertion.Parachute||FixedWing(a)||Time.time<plan.NextSurvey)return false;
            plan.NextSurvey=Time.time+1.5f;
            Vector3 goal=plan.Goal.ToLocalPosition();
            var inbound=ParaFlight.Horizontal(goal-a.transform.position);
            float distance=inbound.magnitude;
            if(distance<480f || distance>Mathf.Max(9500f,BrakingRoom(speed)+5600f))return false;
            // Capturable airfield ownership is already on the tactical map.
            // Treat the installation's perimeter as defended until it changes
            // hands, even if the faction has no current track on a gun.
            float perimeter=0f;
            var fields=MissionManager.CurrentMission?.airbases;
            if(fields!=null)foreach(var field in fields)
            {
                if(field==null||field.Disabled||!field.Capturable||field.Airbase==null||
                    field.Airbase.disabled||field.Airbase.CurrentHQ==null||field.Airbase.CurrentHQ==a.NetworkHQ)continue;
                float r=Mathf.Clamp(field.CaptureRange,100f,2000f);
                var center=ParaFlight.Horizontal(field.Center-plan.Goal);
                if(center.sqrMagnitude>(r+700f)*(r+700f))continue;
                float along=Vector3.Dot(center,inbound.normalized);
                perimeter=Mathf.Max(perimeter,Mathf.Clamp(r+1450f-along,850f,3000f));
            }

            var reports=NativeContacts.For(a.NetworkHQ);
            int armed=0, structures=0, aircraft=0;
            float airPressure=0f;
            // Do not fly down the same line as an approaching low aircraft.
            // Predict only a short leg of a fresh native track. A stale report
            // can still affect the buffer but never supplies live motion.
            Vector3 crossing=default, crossLeg=default;
            float approachThreat=0f;
            foreach(var unit in reports)
            {
                if(unit==null||unit.disabled)continue;
                var track=ReportedPosition(a.NetworkHQ,unit);
                var delta=ParaFlight.Horizontal(track-goal);
                if(unit is Aircraft enemy)
                {
                    // A low aircraft on the approach can threaten a hover even
                    // before the ground defenders have been reported. A distant
                    // overflight by itself must not displace a safe landing.
                    float along=Mathf.Clamp(Vector3.Dot(delta,-inbound/distance),0f,Mathf.Min(distance,3200f));
                    float separation=(delta+inbound*(along/distance)).magnitude;
                    float proximity=1f-Mathf.InverseLerp(1800f,4800f,separation);
                    float low=1f-Mathf.InverseLerp(600f,1950f,track.y-goal.y);
                    if(proximity*low>.1f){aircraft++;airPressure+=proximity*low;}
                    if(low>.1f&&enemy.rb!=null&&a.NetworkHQ.trackingDatabase.TryGetValue(unit.persistentID,out var known)&&
                        known!=null&&Time.timeSinceLevelLoad-known.lastSpottedTime<4f)
                    {
                        Vector3 velocity=ParaFlight.Horizontal(enemy.rb.velocity);
                        var toUs=ParaFlight.Horizontal(a.transform.position-track);
                        // Predict closest approach to a moving transport.
                        // Comparing with a stationary point reacts much too
                        // late on crossing legs and head-on approaches.
                        var closing=velocity-ParaFlight.Horizontal(a.rb.velocity);
                        float speedSq=closing.sqrMagnitude;
                        if(velocity.sqrMagnitude>25f*25f&&speedSq>20f*20f&&toUs.sqrMagnitude<6200f*6200f)
                        {
                            float t=Vector3.Dot(toUs,closing)/speedSq;
                            if(t>0f&&t<42f)
                            {
                                float miss=(toUs-closing*t).magnitude;
                                float danger=low*(1f-Mathf.InverseLerp(550f,2300f,miss))*
                                    (1f-Mathf.InverseLerp(27f,42f,t));
                                if(danger>approachThreat)
                                {
                                    approachThreat=danger;
                                    crossing=track;
                                    crossLeg=velocity*Mathf.Clamp(t+8f,9f,36f);
                                }
                            }
                        }
                    }
                    continue;
                }
                if(delta.sqrMagnitude>1550f*1550f)continue;
                if(AffectsLanding(unit))armed++;
                else if(unit is Building && delta.sqrMagnitude<950f*950f)structures++;
            }

            var aa=AIInsertionRelease.ReportedDefenses(a,goal);
            float exposure=AIInsertionRelease.RiskAt(goal+Vector3.up*80f,aa);
            // A defended installation is a poor hover point even if its guns
            // are only intermittently spotted. Ordinary empty ground stays exact.
            float buffer=Mathf.Max(perimeter,structures>=2?1550f:0f);
            if(armed>0)buffer=Mathf.Max(buffer,740f+Mathf.Min(armed,6)*200f);
            if(airPressure>.20f)buffer=Mathf.Max(buffer,850f+Mathf.Min(1.6f,airPressure)*1100f);
            if(aircraft>0&&(armed>0||structures>0||exposure>.35f))buffer=Mathf.Max(buffer,2200f+Mathf.Min(1f,airPressure)*550f);
            if(exposure>.08f)buffer=Mathf.Max(buffer,1250f+Mathf.Min(1.5f,exposure)*1100f);
            if(plan.Interruptions>0)buffer=Mathf.Max(buffer,2050f+Mathf.Min(3,plan.Interruptions)*300f);
            if(approachThreat>.25f)buffer=Mathf.Max(buffer,1850f+approachThreat*1300f);
            if(buffer==0f)return false;
            plan.ShelteredApproach=true;
            // Do not chase individual reports or reverse onto an approach
            // already flown. The late site/footprint checks still apply.
            float prior=ParaFlight.Horizontal(plan.Site-plan.Goal).magnitude;
            // The same contact may generate dozens of slightly different
            // reports. Commit to one site unless the risk has really changed.
            float gain=buffer-Mathf.Max(plan.ProtectedDepth,prior);
            if(gain<=(plan.Diverted?570f:250f)||
                plan.Diverted&&Time.time<plan.ReviewSiteAt&&gain<1350f)return false;
            var course=inbound/distance;
            var side=Vector3.Cross(Vector3.up,course);
            float room=distance-BrakingRoom(speed)-130f;
            // Prefer a small overshoot of the braking point to a long
            // approach moving deeper into reported fire. Native hover can
            // brake while turning back, provided there is still room.
            float depth=Mathf.Min(buffer,Mathf.Max(room,distance*(exposure>.5f||airPressure>.6f?.84f:.70f)));
            if(depth<=prior+180f)return false;
            var cargo=Transport.Fresh(a);
            bool land=AircraftLandingZones.Compatible(a,Insertion.Ground,cargo);
            bool rope=AircraftLandingZones.Compatible(a,Insertion.Rope,cargo);
            if(!land&&!rope)return false;

            float best=float.PositiveInfinity;
            float width=Mathf.Min(Mathf.Lerp(175f,515f,approachThreat),depth*.22f);
            // Three staggered rows. Prefer a screened lead-in and a short,
            // walkable final leg. A roof, water or a reserved pad cannot win.
            for(int i=0;i<21;i++)
            {
                int col=i%7;
                float back=depth*(1f-i/7*.15f);
                float lateral=((col+1)/2)*(col%2==1?-1f:1f)*Mathf.Min(width,back*.22f);
                if(back<=prior+80f)continue;
                var sample=goal-course*back+side*lateral;
                if(!TryLandSurface(sample,a,out var foot)||SiteReserved(a,foot)||!SiteSafe(a,foot,510f))continue;
                float climb=Mathf.Abs(foot.y-goal.y);
                if(climb>back*.45f)continue;
                var final=foot+Vector3.up*32f;
                var lead=final-course*Mathf.Clamp(room,0f,600f)*.8f;
                float risk=VisibleRisk(final,aa)+.5f*VisibleRisk(lead,aa);
                // Terrain that actually breaks the sightline to the defended
                // area is more useful than just adding metres to the walk.
                bool screen=Physics.Linecast(final,goal+Vector3.up*12f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
                float score=1450f*risk+Mathf.Abs(lateral)*.55f+climb*.4f-(screen?420f:0f);
                if(approachThreat>.1f)
                {
                    var path=ParaFlight.Horizontal(final-crossing);
                    float u=Mathf.Clamp01(Vector3.Dot(path,crossLeg)/crossLeg.sqrMagnitude);
                    var overhead=crossing+crossLeg*u;
                    float miss=(path-crossLeg*u).magnitude;
                    // Favour a hillside or a lateral approach over a hover in
                    // the projected flight corridor. Never use hidden contacts.
                    float exposureCost=2400f*(1f-Mathf.InverseLerp(240f,1500f,miss));
                    if(Physics.Linecast(final,overhead,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                        exposureCost*=.3f;
                    score+=approachThreat*exposureCost;
                }
                // Only shorten the walk when a closer site is also shielded
                // from the relevant threats on both approach and touchdown.
                score+=(depth-back)*(screen&&risk<.1f&&perimeter==0f?-.35f:.70f);
                if(score>=best)continue;
                bool canLand=land&&GroundFootprint(a,foot);
                if(!canLand&&(!rope||!GroundFootprint(a,foot,true)))continue;
                if(!canLand)score+=160f;
                if(score>=best)continue;
                site=foot.ToGlobalPosition();
                method=canLand?Insertion.Ground:Insertion.Rope;
                best=score;
            }
            if(float.IsPositiveInfinity(best))return false;
            plan.ReviewSiteAt=Time.time+13f;
            plan.ProtectedDepth=ParaFlight.Horizontal(site-plan.Goal).magnitude;
            Plugin.Log.LogInfo($"AI infantry {a.persistentID.Id}: protected approach at {distance:F0} m, stopping room {BrakingRoom(speed):F0} m, perimeter {perimeter:F0} m, reports {structures} structures/{armed} armed/{aircraft} air, AA {exposure:F2}, crossing {approachThreat:F2}, lateral {Vector3.Dot(site-plan.Goal,side):F0} m, offset {ParaFlight.Horizontal(site-plan.Goal).magnitude:F0} m.");
            return true;
        }
    }
}
