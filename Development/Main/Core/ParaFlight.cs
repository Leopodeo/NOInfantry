using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class ParaFlight
    {
        internal const float CruiseSpeed = 24f;
        internal const float CruiseSink = 6.5f;
        private const float TurnRate = 43f;
        internal const float HahoBodyTime = 1.35f;
        private const float HahoFlareHeight = 10f;
        private const float HaloFlareHeight = 14f;
        private const float TouchdownSink=2.35f;
        private const float CanopyBraking=10f;
        // A 20 m/s approach needs more height than the visual flare alone.
        // Leave braking authority in reserve for rising ground between surveys.
        internal static float SafeSink(float clearance)
        {
            float room=Mathf.Max(0f,clearance-1.6f);
            return Mathf.Sqrt(TouchdownSink*TouchdownSink+2f*CanopyBraking*.72f*room);
        }
        private const float HahoGlideRatio = CruiseSpeed/CruiseSink;
        private static readonly float[] avoidanceTurns={0f,28f,-28f,55f,-55f,85f,-85f};
        private static readonly RaycastHit[] groundHits = new RaycastHit[32];

        internal static bool Opens(byte mode,float age,float height) =>
            age>=.75f&&(mode==1?height<=180f:mode==0||age>=HahoBodyTime||height<65f);

        // Steering toward the LZ immediately after release could accelerate
        // a slow-aircraft jumper back underneath the moving ramp.
        internal const float ExitClearTime=.45f;
        internal static Vector3 ExitStride(Vector3 outward,bool ramp)=>
            ramp?outward*3.1f:outward*2f+Vector3.down*1.5f;

        internal static Vector3 StandardVelocity(Vector3 velocity,float dt,bool open,float descentLimit)
        {
            if(!open)return velocity+Vector3.down*(9.81f*dt);
            float damping=Mathf.Exp(-dt*.65f);
            return new Vector3(velocity.x*damping,Mathf.Max(velocity.y-9.81f*dt,-descentLimit),velocity.z*damping);
        }

        internal static Vector3 UnmarkedAim(Vector3 world,Vector3 heading,float height,Vector3 separation) =>
            world+heading*(height*2.8f+separation.z)+Vector3.Cross(Vector3.up,heading)*separation.x+Vector3.down*height;

        internal static Vector3 UnmarkedBodyVelocity(Vector3 velocity,Vector3 fallback,byte mode,float dt)
        {
            var flat=Horizontal(velocity);
            var heading=flat.sqrMagnitude>1?flat.normalized:fallback;
            float speed=Mathf.MoveTowards(flat.magnitude,32f,11f*dt);
            float sink=Mathf.MoveTowards(velocity.y,mode==1?-55f:-32f,(mode==1?9.81f:7.7f)*dt);
            return heading*speed+Vector3.up*sink;
        }

        internal static Vector3 Horizontal(Vector3 value)
        {
            value.y=0;
            return value;
        }

        private static bool Surface(Vector3 point,Unit owner,Aircraft carrier,out RaycastHit nearest)
        {
            nearest=default(RaycastHit);
            float distance=float.MaxValue;
            int count=Physics.RaycastNonAlloc(point+Vector3.up*.12f,Vector3.down,groundHits,30000,
                WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            for (int i=0;i<count;i++)
            {
                var hit=groundHits[i];
                if (hit.collider==null || hit.distance>=distance || WalkSurface.Ignore(hit.collider,owner,carrier)) continue;
                nearest=hit;
                distance=hit.distance;
            }
            return distance<float.MaxValue;
        }

        internal static float Height(Vector3 feet,Unit owner,Aircraft carrier)
        {
            var floor=Surface(feet,owner,carrier,out var hit) ? Mathf.Max(Datum.LocalSeaY,hit.point.y) : Datum.LocalSeaY;
            return Mathf.Max(0,feet.y-floor);
        }

        internal static float OpeningHeight(Squad squad,FlightMember member,Aircraft carrier)
        {
            var world=squad.transform.TransformPoint(member.Position);
            var global=world.ToGlobalPosition();
            if (Time.time>=member.NextGlideProbe)
            {
                member.GlideGroundY=global.y-Height(world,squad.Vehicle,carrier);
                member.NextGlideProbe=Time.time+.10f;
            }
            return Mathf.Max(0,global.y-member.GlideGroundY);
        }

        internal static Vector3 BodyGlide(AirDrop flight,Squad squad,FlightMember member,int index,float dt)
        {
            var world=squad.transform.TransformPoint(member.Position);
            var velocity=squad.transform.TransformDirection(member.Velocity);
            var flat=Horizontal(velocity);
            var heading=flat.sqrMagnitude>1f?flat.normalized:Horizontal(squad.transform.forward).normalized;
            if(!flight.HasLZ)return squad.transform.InverseTransformDirection(UnmarkedBodyVelocity(velocity,heading,flight.JumpMode,dt));
            bool halo=flight.JumpMode==1;
            float targetSpeed=32f,targetSink=halo?55f:32f;
            if(flight.HasLZ)
            {
                var toward=Horizontal((halo?AssignedLanding(flight,squad,index):flight.LZ.ToLocalPosition())-world);
                if(toward.sqrMagnitude>(halo?900f:25f))
                    heading=Vector3.RotateTowards(heading,toward.normalized,(halo?27f:32f)*Mathf.Deg2Rad*dt,0f);
                if(halo){float height=OpeningHeight(squad,member,null);float ratio=toward.magnitude/Mathf.Max(30f,height);targetSpeed=Mathf.Lerp(8f,39f,Mathf.InverseLerp(.35f,2.2f,ratio));targetSink=Mathf.Lerp(62f,36f,Mathf.InverseLerp(.6f,2.2f,ratio));}
            }
            float speed=Mathf.MoveTowards(flat.magnitude,targetSpeed,11f*dt);
            float sink=Mathf.MoveTowards(velocity.y,-targetSink,(halo?9.81f:7.7f)*dt);
            return squad.transform.InverseTransformDirection(heading*speed+Vector3.up*sink);
        }

        internal static Vector3 Glide(AirDrop flight,Squad squad,FlightMember member,int index,float dt,Aircraft carrier=null)
        {
            bool halo=flight.JumpMode==1;
            var world=squad.transform.TransformPoint(member.Position);
            var velocity=squad.transform.TransformDirection(member.Velocity);
            var flat=Horizontal(velocity);
            if(member.GlideHeading.sqrMagnitude<.01f)
                member.GlideHeading=flat.sqrMagnitude>.01f?flat.normalized:Horizontal(squad.transform.forward).normalized;
            bool survey=member.Age<=dt*1.1f||Time.time>=member.NextGlideProbe;
            if(survey)SurveyLanding(flight,squad,member,index,world,carrier);

            var global=world.ToGlobalPosition();
            float height=Mathf.Max(0,global.y-member.GlideGroundY);
            var landing=member.HasGlideAim?member.GlideAim.ToLocalPosition():world+member.GlideHeading*height*HahoGlideRatio;
            var delta=Horizontal(landing-world);
            float distance=delta.magnitude;
            float remaining=Mathf.Max(0,world.y-landing.y);
            var inbound=distance>.4f?delta/distance:member.GlideHeading;
            // Fly the remaining range and altitude together. A ram-air canopy
            // still needs forward airspeed, including directly above a mark.
            if(remaining<=16f)member.GlideFinal=true;
            var desired=inbound;
            float routeDistance=distance;
            // A nearly overhead exit can leave too much height for even the
            // steepest safe approach. Use one outbound leg and turn back once,
            // with the same continuous speed and sink control on both legs.
            if(member.HasGlideAim&&flight.HasLZ&&!member.ApproachGateChosen)
            {
                member.ApproachGateChosen=true;
                if(remaining>(halo?45f:65f)&&distance<remaining*.62f)
                {
                    var gate=world+member.GlideHeading*Mathf.Clamp(remaining*.32f+14f,24f,140f);
                    member.ApproachGate=gate.ToGlobalPosition();
                    member.HasApproachGate=true;
                }
            }
            if(member.HasApproachGate)
            {
                var gate=member.ApproachGate.ToLocalPosition();
                var toGate=Horizontal(gate-world);
                if(remaining<28f||toGate.sqrMagnitude<36f||Vector3.Dot(toGate,member.GlideHeading)<0)
                    member.HasApproachGate=false;
                else
                {
                    desired=toGate.normalized;
                    routeDistance=toGate.magnitude+Horizontal(landing-gate).magnitude+18f;
                }
            }
            if(member.GlideFinal&&remaining<5f&&Vector3.Dot(inbound,member.GlideHeading)<.25f)
                desired=member.GlideHeading; // Finish the flare without a last-moment turn back.
            if(survey)
            {
                member.AvoidHeading=ClearHeading(squad,member,world,desired,flat.magnitude,height,carrier);
            }
            if(member.AvoidHeading.sqrMagnitude>.1f)desired=member.AvoidHeading;

            member.GlideHeading=Vector3.RotateTowards(member.GlideHeading,desired,TurnRate*Mathf.Deg2Rad*dt,0f).normalized;
            float flare=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(height/(halo?HaloFlareHeight:HahoFlareHeight)));
            // Match remaining range to remaining descent TIME, including the
            // slower flare. A fixed minimum forward speed reached the target
            // too early and forced endless turns while altitude drained away.
            float ratio=routeDistance/Mathf.Max(1f,remaining);
            float cruiseSink=Mathf.Clamp(CruiseSpeed/Mathf.Max(.7f,ratio),3f,halo?20f:18f);
            float sinkGoal=Mathf.Lerp(TouchdownSink,cruiseSink,flare);
            // Use ground directly underneath as well as an uphill landing spot.
            float clearance=height;
            if(member.HasGlideAim&&remaining<height&&distance<Mathf.Max(12f,flat.magnitude*1.6f))
                clearance=Mathf.Min(clearance,Mathf.Max(remaining,height*.5f));
            sinkGoal=Mathf.Min(sinkGoal,SafeSink(clearance));
            float timeLeft=Mathf.Max(0,remaining-18f)/cruiseSink+Mathf.Min(remaining,18f)/3.1f;
            float speedGoal=Mathf.Clamp(routeDistance/Mathf.Max(.35f,timeLeft),0f,CruiseSpeed);
            float alignment=Vector3.Dot(member.GlideHeading,desired);
            speedGoal*=Mathf.Lerp(.22f,1f,Mathf.InverseLerp(-.4f,.85f,alignment));
            if(distance<3f&&!member.HasApproachGate)
            {desired=member.GlideHeading;speedGoal=0f;} // Brake at the slot, rather than orbit it.
            if(member.AvoidHeading.sqrMagnitude>.1f)sinkGoal=Mathf.Min(sinkGoal,Mathf.Lerp(2.55f,4.2f,flare));
            float speed=Mathf.MoveTowards(flat.magnitude,speedGoal,(speedGoal>flat.magnitude?8f:member.Age<1.8f?45f:18f)*dt);
            // Low opening sheds freefall velocity while preserving forward
            // motion. Keep enough braking authority for a short flare.
            float vertical=Mathf.MoveTowards(velocity.y,-sinkGoal,(member.Age<1.8f?(halo?39f:31f):CanopyBraking)*dt);
            return squad.transform.InverseTransformDirection(member.GlideHeading*speed+Vector3.up*vertical);
        }

        private static Vector3 ClearHeading(Squad squad,FlightMember member,Vector3 from,Vector3 desired,float speed,float height,Aircraft carrier)
        {
            // Once flaring, the touchdown surface is expected in the projected path.
            // Validate that endpoint separately instead of steering away from the ground.
            if(height<11f)return Vector3.zero;
            float look=Mathf.Clamp(speed*3.1f,32f,85f);
            var velocity=squad.transform.TransformDirection(member.Velocity);
            float projectedDrop=Mathf.Clamp(-velocity.y/Mathf.Max(7f,speed),.16f,1.1f)*look;
            Vector3 best=Vector3.zero;
            float bestScore=float.MinValue;
            foreach(float angle in avoidanceTurns)
            {
                var heading=Quaternion.Euler(0,angle,0)*desired;
                // Sample a reachable turn rather than jumping straight to the candidate bearing.
                var first=Vector3.RotateTowards(member.GlideHeading,heading,48f*Mathf.Deg2Rad,0f);
                var middle=from+first*(look*.46f)+Vector3.down*(projectedDrop*.46f);
                var end=middle+heading*(look*.54f)+Vector3.down*(projectedDrop*.54f);
                if(!WalkSurface.Segment(from,middle,squad.Vehicle,carrier)||!WalkSurface.Segment(middle,end,squad.Vehicle,carrier))continue;
                if(Surface(end+Vector3.up*12f,squad.Vehicle,carrier,out var floor)&&floor.point.y>end.y-2f)continue;
                float score=Vector3.Dot(heading,desired)*2f+Vector3.Dot(heading,member.GlideHeading)*.3f;
                if(score<=bestScore)continue;
                best=heading;bestScore=score;
                if(angle==0f)return Vector3.zero;
            }
            return best;
        }

        private static void SurveyLanding(AirDrop flight,Squad squad,FlightMember member,int index,Vector3 world,Aircraft carrier)
        {
            var global=world.ToGlobalPosition();
            float height=Height(world,squad.Vehicle,carrier);
            member.GlideGroundY=global.y-height;
            member.NextGlideProbe=Time.time+.23f+index*.008f;
            if(!flight.HasLZ&&!member.HasGlideAim)
            {
                // Retain a stable forward destination for an unmarked insertion.
                var separation=Catalog.Formation(index,squad.Members.Length);
                
                member.GlideAim=UnmarkedAim(world,member.GlideHeading,height,separation).ToGlobalPosition();
                member.HasGlideAim=true;
            }
            var ideal=flight.HasLZ?AssignedLanding(flight,squad,index):member.GlideAim.ToLocalPosition();
            if(height>65f&&Horizontal(ideal-world).magnitude>130f&&member.HasGlideAim)return;
            if(member.HasGlideAim&&TouchdownSurface(world,member.GlideAim.ToLocalPosition(),squad.Vehicle,carrier,out var stable)&&SlotClear(flight,squad,index,stable,4.5f)&&(world.y-stable.y>30f||LandingApproach(world,stable,squad.Vehicle,carrier,out _)))return;
            if(TouchdownSurface(world,ideal,squad.Vehicle,carrier,out var foot)&&
                SlotClear(flight,squad,index,foot,5f)&&
                (world.y-foot.y>30f||LandingApproach(world,foot,squad.Vehicle,carrier,out _)))
            {
                member.GlideAim=foot.ToGlobalPosition();
                member.HasGlideAim=true;
                return;
            }
            if(member.HasGlideAim&&TouchdownSurface(world,member.GlideAim.ToLocalPosition(),squad.Vehicle,carrier,out foot)&&
                SlotClear(flight,squad,index,foot,5f)&&
                (world.y-foot.y>30f||LandingApproach(world,foot,squad.Vehicle,carrier,out _)))return;

            for(int i=0;i<10;i++)
            {
                float angle=(i*137.5f+index*29f)*Mathf.Deg2Rad;
                float distance=8f+(i/4)*8f;
                var alternate=ideal+new Vector3(Mathf.Cos(angle)*distance,0,Mathf.Sin(angle)*distance);
                if(!LandingApproach(world,alternate,squad.Vehicle,carrier,out foot)||
                    !SlotClear(flight,squad,index,foot,5f))continue;
                member.GlideAim=foot.ToGlobalPosition();member.HasGlideAim=true;return;
            }
            // If the assigned strip cannot be reached, choose a supported area ahead.
            for(int i=0;i<7;i++)
            {
                float angle=i==0?0f:((i&1)==0?-1f:1f)*((i+1)/2)*28f;
                var forward=Quaternion.Euler(0,angle,0)*member.GlideHeading;
                var alternate=world+forward*Mathf.Max(4f,height*2.6f);
                if(!LandingApproach(world,alternate,squad.Vehicle,carrier,out foot)||
                    !SlotClear(flight,squad,index,foot,4f))continue;
                member.GlideAim=foot.ToGlobalPosition();member.HasGlideAim=true;return;
            }
            if(!member.HasGlideAim){member.GlideAim=ideal.ToGlobalPosition();member.HasGlideAim=true;}
        }

        internal static bool SlotClear(AirDrop flight,Squad squad,int index,Vector3 point,float spacing,bool reservations=true)
        {
            float limit=spacing*spacing;
            for(int i=0;i<flight.Members.Length;i++)
            {
                if(i==index||squad.Members[i].Part.hitPoints<=0)continue;
                var other=flight.Members[i];
                if(other.Phase==FlightPhase.Dead)continue;
                if(reservations&&flight.HasLZ&&!other.Landed&&!other.HasGlideAim&&Horizontal(AssignedLanding(flight,squad,i)-point).sqrMagnitude<limit)return false;
                if(other.Phase==FlightPhase.Waiting)continue;
                if(other.Landed&&Horizontal(other.LandingPoint.ToLocalPosition()-point).sqrMagnitude<limit)return false;
                if(reservations&&!other.Landed&&other.HasGlideAim&&
                    Horizontal(other.GlideAim.ToLocalPosition()-point).sqrMagnitude<limit)return false;
            }
            return true;
        }

        internal static Vector3 AssignedLanding(AirDrop flight,Squad squad,int index)
        {
            uint id=squad.Vehicle.persistentID.Id%31;
            float angle=id*2.399963f;
            float radius=3f+Mathf.Sqrt(id)*3.3f;
            var center=flight.LZ.ToLocalPosition()+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);
            if(flight.JumpMode==2)
            {
                // Five side-by-side approach lanes, staggered across two depth rows.
                int columns=Mathf.Min(5,squad.Members.Length);
                int row=index/columns;
                float depth=squad.Members.Length>columns?(row-.5f)*11f:0f;
                float side=(index%columns-(columns-1)*.5f)*8f+(row==0?0f:2f);
                return center+Quaternion.Euler(0,flight.Yaw,0)*new Vector3(side,0,depth);
            }
            return center+Quaternion.Euler(0,flight.Yaw,0)*Catalog.Formation(index,squad.Members.Length);
        }

        private static bool TouchdownSurface(Vector3 from,Vector3 candidate,Unit owner,Aircraft carrier,out Vector3 foot)
        {
            foot=Vector3.zero;
            candidate.y=from.y+1f;
            if (!Surface(candidate,owner,carrier,out var hit) || hit.point.y<Datum.LocalSeaY-.05f ||
                hit.normal.y<Mathf.Cos(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad)) return false;
            var obstacle=WalkSurface.Owner(hit.collider);
            if (obstacle is Aircraft || obstacle is GroundVehicle || obstacle is Building) return false;
            foot=hit.point+Vector3.up*.04f;
            return WalkSurface.Free(foot,owner,carrier);
        }

        private static bool LandingApproach(Vector3 from,Vector3 candidate,Unit owner,Aircraft carrier,out Vector3 foot)
        {
            if(!TouchdownSurface(from,candidate,owner,carrier,out foot))return false;
            float drop=from.y-foot.y;
            float distance=Horizontal(foot-from).magnitude;
            if(drop<-.2f||distance>Mathf.Max(3f,drop*7.6f)+4f)return false;
            return distance<2f || WalkSurface.Segment(from,foot,owner,carrier);
        }
    }
}
