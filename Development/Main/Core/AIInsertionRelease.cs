
using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class AIInsertionRelease
    {
        private const float StandardFreefall = .75f;
        private const float StandardDamping = .65f;
        private const float HaloOpening = 180f;
        private const float GlideMargin = 48f;
        private static readonly float[] steerableDepths = { 450f, 740f, 1150f, 1650f, 2300f, 3100f, 3800f, 4200f, 5600f, 7200f, 8400f };
        private static readonly float[] approachBearings = { 0f, -23f, 23f, -48f, 48f };
        private const float HahoRangePerMetre = ParaFlight.CruiseSpeed / ParaFlight.CruiseSink * .78f;
        private const float HaloCanopyRangePerMetre = 2.45f;
        private const float HaloFreefallRangePerMetre = .75f;

        internal readonly struct Solution
        {
            internal readonly GlobalPosition Commit, Drop, Landing;
            internal readonly Vector3 Course;
            internal readonly float Height, Cruise, Risk, LeadTime, ExitAft;
            internal readonly bool Defended;
            internal bool Valid => Course.sqrMagnitude > .5f;

            internal Solution(GlobalPosition commit, GlobalPosition drop, GlobalPosition landing,
                Vector3 course, float height, float cruise, float risk, float leadTime,float exitAft=0f,bool defended=false)
            {
                Commit=commit; Drop=drop; Landing=landing; Course=course;
                Height=height; Cruise=cruise; Risk=risk; LeadTime=leadTime; ExitAft=exitAft; Defended=defended;
            }
        }

        internal readonly struct Defense
        {
            internal readonly Vector3 At;
            internal readonly float Range, Weight;
            internal Defense(Vector3 at,float range,float weight) { At=at; Range=range; Weight=weight; }
        }

        internal static float MinimumHeight(byte mode, float distance)
        {
            if(mode==0)return 115f;
            if(mode==2)return Mathf.Max(155f, GlideMargin + distance / HahoRangePerMetre);
            float canopyRange=HaloCanopyRangePerMetre*(HaloOpening-GlideMargin);
            return Mathf.Max(390f,HaloOpening + Mathf.Max(0f,distance-canopyRange)/HaloFreefallRangePerMetre);
        }

        private static float Reach(byte mode,float height)
        {
            if(mode==2)return Mathf.Max(0f,height-GlideMargin)*HahoRangePerMetre;
            return Mathf.Max(0f,Mathf.Min(height,HaloOpening)-GlideMargin)*HaloCanopyRangePerMetre +
                Mathf.Max(0f,height-HaloOpening)*HaloFreefallRangePerMetre;
        }

        // Preview the same fresh/retained seat cursor used by InfantryManifest.
        // Called at plan creation and once more after the rear ramp swings open.
        // A measured mean centres the entire stream instead of just its first row.
        internal static bool RampForecast(Aircraft carrier,MountedUnit[] cargo,out float mean,out float aft)
        {
            return RampForecast(carrier,cargo,false,out mean,out aft,out _);
        }

        internal static bool RampForecast(Aircraft carrier,MountedUnit[] cargo,bool steerableOnly,
            out float mean,out float aft,out float halfSpan)
        {
            mean=aft=halfSpan=0f;
            if(!Plugin.IndividualAirdrop.Value||carrier==null||PrimroseCompatibility.Is(carrier.definition)||
                !Cabin.TryLayout(carrier,out var deck))return false;
            if(!DoorRouting.RearRampOnly(carrier.definition))
                return PortalForecast(carrier,cargo,deck,steerableOnly,out mean,out aft,out halfSpan);
            if(!DoorRouting.Geometry(carrier,0,false,out var entry,out var lip,out _))return false;
            var t=carrier.transform;
            float limit=Dismount.SafeRampLane(carrier);
            int width=AirDrop.RampWidth(carrier,deck,limit);
            bool wide=deck.DoubleBenches;
            bool standing=TransportReadiness.Ready(carrier);
            var passengers=new List<FlightMember>();
            void AddSeats(int first,int count)
            {
                for(int seat=first;seat<first+count;seat++)
                {
                    var start=Cabin.Seat(carrier,seat);
                    var member=new FlightMember{CabinStart=start,ExitLane=width>1?(start.x<0f?-1:1):0};
                    var inside=entry;
                    var outside=lip;
                    // ExitVariation is seeded only on release and has zero mean.
                    AirDrop.RampPath(member,width,limit,wide,t.right,ref inside,ref outside);
                    member.MinimumExitAt=AirDrop.EarliestExit(t.TransformPoint(start),inside,outside,t.right,
                        standing||Cabin.Standing(carrier,seat),width);
                    passengers.Add(member);
                }
            }
            int cursor=CargoBayOccupancy.FirstSeat(carrier,CargoBayOccupancy.ForLoadout(carrier));
            foreach(var item in cargo)
            {
                var squad=item.definition.unitPrefab.GetComponent<Squad>();
                if(ParachuteKit.Available(item)&&(!steerableOnly||ParachutePlan.Capable(squad.Spec)))AddSeats(cursor,squad.Members.Length);
                cursor+=Motorbikes.Spaces(squad.Spec);
            }
            foreach(var team in Transport.Carried(carrier))
                if(ParachuteKit.Available(team)&&(!steerableOnly||ParachutePlan.Capable(team.Spec)))AddSeats(team.SeatOffset,team.AliveCount);
            if(passengers.Count==0)return false;
            mean=AirDrop.ScheduleRamp(passengers,AirDrop.RampInterval(carrier,width),AirDrop.PartnerInterval(carrier),width);
            foreach(var m in passengers)halfSpan=Mathf.Max(halfSpan,Mathf.Abs(m.CabinExitAt-mean));
            aft=Mathf.Max(0f,.35f-Vector3.Dot(lip-t.position,t.forward));
            return true;
        }

        // A helicopter can have two independent side doors and a paired rear
        // ramp. The transit estimate must follow the actual manifest and the
        // physical entrance assigned to each team. A single seat-count delay
        // systematically releases long side-door loads too early.
        private static bool PortalForecast(Aircraft a,MountedUnit[] cargo,Cabin.Layout deck,bool steerableOnly,
            out float mean,out float aft,out float halfSpan)
        {
            mean=aft=halfSpan=0f;
            var rows=new List<KeyValuePair<int,int>>();
            int cursor=CargoBayOccupancy.FirstSeat(a,CargoBayOccupancy.ForLoadout(a));
            foreach(var item in cargo)
            {
                var squad=item.definition.unitPrefab.GetComponent<Squad>();
                if(ParachuteKit.Available(item)&&(!steerableOnly||ParachutePlan.Capable(squad.Spec)))
                    rows.Add(new KeyValuePair<int,int>(cursor,squad.Members.Length));
                cursor+=Motorbikes.Spaces(squad.Spec);
            }
            foreach(var team in Transport.Carried(a))
                if(ParachuteKit.Available(team)&&(!steerableOnly||ParachutePlan.Capable(team.Spec)))
                    rows.Add(new KeyValuePair<int,int>(team.SeatOffset,team.AliveCount));
            if(rows.Count==0)return false;
            var portals=DoorAssignments.Preview(a,DoorOperation.Air,rows);
            if(portals==null)return false;
            var t=a.transform;
            bool standing=TransportReadiness.Ready(a);
            float limit=Dismount.SafeRampLane(a);
            bool brisk=AirDrop.BriskDeck(a,deck);
            float interval=AirDrop.RampInterval(a,2,brisk);
            float cadence=Mathf.Ceil(interval/Time.fixedDeltaTime-.0001f)*Time.fixedDeltaTime;
            var lanes=new Dictionary<int,List<float>>();
            int count=0;
            foreach(var row in rows)
            {
                if(!portals.TryGetValue(row.Key,out var door)||
                    !DoorRouting.Geometry(a,door,false,out var inside,out var lip,out _))return false;
                int width=door==0&&Transport.DoubleFile(a)?2:1;
                float back=(door==0?.35f:0f)-Vector3.Dot(lip-t.position,t.forward);
                for(int seat=row.Key;seat<row.Key+row.Value;seat++)
                {
                    var start=Cabin.Seat(a,seat);
                    int lane=width==1?0:start.x<0f?-1:1;
                    int key=door*10+lane;
                    if(!lanes.TryGetValue(key,out var rowTimes))lanes.Add(key,rowTimes=new List<float>());
                    var entry=inside;
                    var exit=lip;
                    var m=new FlightMember{CabinStart=start,ExitLane=lane};
                    AirDrop.RampPath(m,width,limit,false,t.right,ref entry,ref exit);
                    rowTimes.Add(AirDrop.EarliestExit(t.TransformPoint(start),entry,exit,t.right,
                        standing||Cabin.Standing(a,seat),width,brisk));
                    aft+=back;
                    count++;
                }
            }
            if(count==0)return false;
            float first=float.PositiveInfinity,last=0;
            foreach(var lane in lanes)
            {
                lane.Value.Sort();
                float next=DeploymentTempo.Duration(.85f)+(lane.Key==1?AirDrop.PartnerInterval(a):0f);
                foreach(var ready in lane.Value)
                {
                    float exit=Mathf.Max(next,ready);
                    mean+=exit;
                    first=Mathf.Min(first,exit);
                    last=Mathf.Max(last,exit);
                    next=exit+cadence;
                }
            }
            mean/=count;
            aft=Mathf.Max(0,aft/count);
            halfSpan=Mathf.Max(last-mean,mean-first);
            return true;
        }

        internal static Solution WithRamp(Solution solution,float mean,float aft)
        {
            var commit=solution.Drop-solution.Course*(solution.Cruise*mean-aft);
            return new Solution(commit,solution.Drop,solution.Landing,solution.Course,solution.Height,
                solution.Cruise,solution.Risk,mean,aft,solution.Defended);
        }

        internal static float StandardDriftTime(float height,float verticalSpeed,float canopySpeed)
        {
            float afterOpening=Mathf.Max(0f,height+verticalSpeed*StandardFreefall-
                .5f*9.81f*StandardFreefall*StandardFreefall);
            float canopyTime=afterOpening/Mathf.Max(1f,canopySpeed);
            return StandardFreefall+(1f-Mathf.Exp(-StandardDamping*canopyTime))/StandardDamping;
        }

        internal static GlobalPosition StandardImpact(GlobalPosition current, GlobalPosition site, Vector3 velocity,
            Vector3 direction, float cabinTime, float canopySpeed,float exitAft=0f)
        {
            var departure=current+velocity*cabinTime-direction*exitAft;
            float drift=StandardDriftTime((departure-site).y,velocity.y-1.5f,canopySpeed);
            return departure+(ParaFlight.Horizontal(velocity)-direction*2f)*drift;
        }

        internal static bool Plan(Aircraft aircraft,GlobalPosition origin,GlobalPosition lz,byte mode,
            Vector3 suggestedHeading,float exitLag,out Solution solution,bool inboundOnly=false,float halfSpan=0f)
        {
            var defenses=ReportedDefenses(aircraft,lz.ToLocalPosition());
            return Solve(aircraft,origin,lz,mode,suggestedHeading,exitLag,out solution,inboundOnly,halfSpan,defenses);
        }

        // Re-evaluate the held pass and alternatives against a single faction snapshot.
        // A newly reported threat can make a climb or a turn back worthwhile even
        // after the aircraft has lined up. Never chase a retreating ring toward the LZ.
        internal static bool Review(Aircraft a,GlobalPosition here,byte mode,Solution held,
            float halfSpan,bool established,ref float lastDanger,float attainable,out Solution better,out float risk)
        {
            better=default;
            var reports=ReportedDefenses(a,held.Landing.ToLocalPosition());
            risk=PassRisk(held.Drop.ToLocalPosition()+Vector3.up*held.Height,held.Course,reports);
            bool unsafeLeg=risk>.28f;
            // Lost tracks can be brief. Require repeated clear assessments before
            // replacing a defensive climb with a shorter, reachable run.
            bool defended=risk>.12f||RiskAt(held.Landing.ToLocalPosition()+Vector3.up*160f,reports)>.5f;
            if(defended)lastDanger=Time.time;
            bool cleared=held.Defended&&!defended&&Time.time-lastDanger>=12f;
            bool limited=held.Height>attainable+20f;
            if(established&&!unsafeLeg&&!cleared&&!limited)return false;
            if(!Solve(a,here,held.Landing,mode,held.Course,held.LeadTime,out var candidate,!unsafeLeg&&!cleared&&!limited,halfSpan,reports,attainable))
                return false;

            var oldRange=ParaFlight.Horizontal(held.Drop-held.Landing).magnitude;
            var newRange=ParaFlight.Horizontal(candidate.Drop-held.Landing).magnitude;
            bool safer=unsafeLeg && candidate.Risk+Mathf.Max(.12f,risk*.18f)<risk;
            bool resume=cleared && !candidate.Defended && candidate.Risk<=.12f &&
                ((held.Height>candidate.Height+100f && (here-held.Landing).y<held.Height-40f) ||
                 Vector3.Dot(candidate.Course,held.Course)<.65f);
            if(!safer && !resume && !limited && (established||newRange<=oldRange+35f||candidate.Risk>risk+.05f))return false;
            if(ParaFlight.Horizontal(candidate.Commit-held.Commit).sqrMagnitude<35f*35f &&
                Mathf.Abs(candidate.Height-held.Height)<40f)return false;
            better=held.ExitAft>0f?WithRamp(candidate,held.LeadTime,held.ExitAft):candidate;
            return true;
        }

        private static bool Solve(Aircraft aircraft,GlobalPosition origin,GlobalPosition lz,byte mode,
            Vector3 suggestedHeading,float exitLag,out Solution solution,bool inboundOnly,float halfSpan,List<Defense> defenses,float attainable=float.PositiveInfinity)
        {
            solution=default;
            var here=origin.ToLocalPosition();
            var point=lz.ToLocalPosition();
            var direction=ParaFlight.Horizontal(point-here).normalized;
            if(direction.sqrMagnitude<.5f)direction=ParaFlight.Horizontal(suggestedHeading).normalized;
            if(direction.sqrMagnitude<.5f)direction=Vector3.forward;

            float localRisk=RiskAt(point+Vector3.up*160f,defenses);
            bool fixedWing=AIAircraftPolicy.FixedWing(aircraft);
            var parameters=aircraft.GetAircraftParameters();
            float cruise=Mathf.Clamp(parameters.maxSpeed*(fixedWing?.60f:.73f),fixedWing?76f:34f,fixedWing?155f:66f);
            if(fixedWing)cruise=Mathf.Max(cruise,parameters.landingSpeed*1.5f);
            // Reduce the run length on a busy deck without ever going below
            // the native fixed-wing approach margin. Retain the risk allowance.
            if(fixedWing&&halfSpan>1f)
            {
                float minimum=Mathf.Max(86f,Mathf.Max(parameters.approachSpeed,parameters.landingSpeed*1.28f));
                cruise=Mathf.Min(cruise,Mathf.Max(minimum,260f/halfSpan));
            }
            cruise*=1f+Mathf.Clamp01(localRisk)*.12f;
            float ceiling=Mathf.Min(attainable,mode==2?Plugin.AIHelicopterHahoHeight.Value:fixedWing?6500f:5200f);
            float best=float.PositiveInfinity;

            foreach(float bearing in approachBearings)
            {
                var toward=Quaternion.AngleAxis(bearing,Vector3.up)*direction;
                if(mode==0)
                {
                    float height=(fixedWing?185f:122f)+Mathf.Clamp(localRisk*20f,0f,210f);
                    float drift=StandardDriftTime(height,-1.5f,Plugin.ChuteSpeed.Value);
                    var predictedDrop=point-toward*(Mathf.Max(0f,cruise-2f)*drift);
                    var raised=point;
                    // Reuse the game's terrain envelope for the short standard pass.
                    if(!FootprintClear(predictedDrop,raised,height,38f))height+=90f;
                    if(!FootprintClear(predictedDrop,raised,height,38f))continue;
                    predictedDrop=point-toward*(Mathf.Max(0f,cruise-2f)*
                        StandardDriftTime(height,-1.5f,Plugin.ChuteSpeed.Value));
                    Evaluate(here,lz,predictedDrop,toward,height,cruise,exitLag,bearing,mode,fixedWing,defenses,ref best,ref solution);
                    continue;
                }

                foreach(float depth in steerableDepths)
                {
                    var drop=point-toward*depth;
                    // For a strongly defended LZ an in-game side pass lets the
                    // aircraft keep its distance while the canopy turns toward the marker.
                    var track=localRisk>1.3f?
                        Quaternion.AngleAxis(bearing<0f?72f:-72f,Vector3.up)*toward:toward;
                    // The leading and trailing passengers leave on opposite
                    // ends of a moving stream. Budget for both, including the
                    // longer diagonal path on a defended lateral pass.
                    float reachDepth=depth;
                    if(halfSpan>0f)
                    {
                        var extent=track*(halfSpan*cruise*1.12f);
                        reachDepth=Mathf.Max((point-drop+extent).magnitude,(point-drop-extent).magnitude);
                    }
                    float height=Mathf.Max(Transport.MinimumJumpHeight(mode)+35f,
                        MinimumHeight(mode,reachDepth+(localRisk>1.3f?105f:30f)));
                    if(height>ceiling)continue;
                    if(!FootprintClear(drop,point,height,33f))
                    {
                        height+=Mathf.Clamp(depth*.13f,65f,460f);
                        if(height>ceiling||!FootprintClear(drop,point,height,33f))continue;
                    }
                    if(inboundOnly)
                    {
                        // Do not propose a new turnback during a live approach. Keep
                        // this separate from initial planning for an overhead start.
                        var delta=ParaFlight.Horizontal(drop-here);
                        var velocity=ParaFlight.Horizontal(aircraft.rb.velocity);
                        float speed=Mathf.Max(cruise,velocity.magnitude);
                        float timeToGo=Vector3.Dot(delta,track)/speed-exitLag;
                        if(timeToGo<2f || Vector3.Dot(delta,velocity)<0f ||
                            Vector3.Dot(track,velocity.normalized)<.65f ||
                            drop.y+height-here.y>timeToGo*(fixedWing?10f:12f))continue;
                    }
                    Evaluate(here,lz,drop,track,height,cruise,exitLag,bearing,mode,fixedWing,defenses,ref best,ref solution);
                    // A low-opening jump has less horizontal reach. Allow a higher
                    // pass over the same exit when the minimum crosses reported AA.
                    if(!inboundOnly&&height<ceiling-80f&&PassRisk(drop+Vector3.up*height,track,defenses)>.22f)
                    {
                        float higher=height;
                        foreach(var threat in defenses)
                        {
                            if(threat.Weight<.5f)continue;
                            float climb=threat.Range*threat.Range-ParaFlight.Horizontal(drop-threat.At).sqrMagnitude;
                            if(climb>0f)higher=Mathf.Max(higher,Mathf.Sqrt(climb)+threat.At.y-drop.y);
                        }
                        higher=Mathf.Min(ceiling,higher);
                        if(higher>height+80f)
                            Evaluate(here,lz,drop,track,higher,cruise,exitLag,bearing,mode,fixedWing,defenses,ref best,ref solution);
                    }
                }
            }
            return solution.Valid;
        }

        private static float PassRisk(Vector3 airborne,Vector3 course,List<Defense> threats) =>
            RiskAt(airborne,threats)+.62f*RiskAt(airborne-course*480f,threats)+.65f*RiskAt(airborne+course*420f,threats);

        private static void Evaluate(Vector3 here, GlobalPosition lz, Vector3 drop, Vector3 course, float height,
            float speed, float time, float bearing, byte mode, bool fixedWing, List<Defense> threats, ref float best, ref Solution result)
        {
            var airborne=drop+Vector3.up*height;
            var commit=drop-course*(speed*time);
            float risk=PassRisk(airborne,course,threats);
            var approach=ParaFlight.Horizontal(commit-here);
            float score=height*.85f + approach.magnitude*.075f + Mathf.Abs(bearing)*2.3f + risk*950f;
            if(mode!=0)
            {
                // Score the overlap between climb and transit using the native hover
                // controller's sustained climb. The actual release still needs measured
                // altitude, velocity, terrain clearance and sufficient glide range.
                float climbRate=fixedWing?10f:12f;
                float climb=Mathf.Max(0f,airborne.y-here.y)/climbRate;
                if(!fixedWing)
                {
                    // Climb rate falls with altitude. Do not trade a very long
                    // climb at the top of the envelope for a tiny risk reduction.
                    float high=Mathf.Max(0f,airborne.y-Mathf.Max(here.y,drop.y+2000f));
                    float extreme=Mathf.Max(0f,airborne.y-Mathf.Max(here.y,drop.y+3000f));
                    climb+=high/12f+extreme/4f;
                }
                float inbound=fixedWing?1750f:850f;
                float alignmentRoom=180f;
                float along=Vector3.Dot(approach,course);
                // Climb and forward travel can overlap. A release behind the
                // aircraft needs a real turn and room to straighten on the pass.
                float turnback=along<alignmentRoom?2f*(inbound+alignmentRoom-along)/speed:0f;
                // Helicopters cover less ground per second while climbing. Use
                // observed climb-cruise overlap, then cruise the remaining leg.
                float transit=approach.magnitude/(fixedWing?speed:speed*.68f);
                float flight=transit+turnback;
                score=Mathf.Max(climb,flight)+.07f*flight+height*.002f+Mathf.Abs(bearing)*.15f+risk*310f;
                if(mode==2)
                {
                    float standoff=Mathf.Min(2600f,ParaFlight.Horizontal(lz.ToLocalPosition()-here).magnitude*.38f);
                    float releaseDistance=ParaFlight.Horizontal(lz.ToLocalPosition()-drop).magnitude;
                    score+=Mathf.Max(0f,standoff-releaseDistance)*.04f;
                }
            }
            if(score>=best)return;
            best=score;
            result=new Solution(commit.ToGlobalPosition(),drop.ToGlobalPosition(),lz,course,height,speed,risk,time,0f,
                risk>.12f||RiskAt(lz.ToLocalPosition()+Vector3.up*160f,threats)>.5f);
        }

        // An interrupted flight may already have a valid glide from its new
        // position. Validate the moving cabin exit, not the aircraft centre.
        internal static bool GlideIntercept(Solution plan,byte mode,GlobalPosition current,
            Vector3 velocity,float radarHeight)
        {
            if(mode==0||!plan.Valid||radarHeight<85f)return false;
            var flat=ParaFlight.Horizontal(velocity);
            var toward=ParaFlight.Horizontal(plan.Landing-current);
            if(flat.magnitude<14f||Vector3.Dot(toward.normalized,flat.normalized)<.8f)return false;
            var exit=current+velocity*plan.LeadTime-plan.Course*plan.ExitAft;
            var remaining=ParaFlight.Horizontal(plan.Landing-exit);
            float height=(exit-plan.Landing).y;
            if(Vector3.Dot(remaining,flat)<=0f||height<MinimumHeight(mode,remaining.magnitude+30f))return false;
            var target=plan.Landing.ToLocalPosition();
            var start=exit.ToLocalPosition();
            start.y=target.y;
            return FootprintClear(start,target,height,33f);
        }

        // An early return leg may already be high enough. A side-on jump can
        // change course in flight. Require the complete exit window to fit
        // inside the glide envelope and check the actual corridor again.
        internal static bool SafeGlide(Solution plan,byte mode,GlobalPosition current,Vector3 velocity,
            float radarHeight,float halfSpan,bool lateral)
        {
            if(mode==0||!plan.Valid||radarHeight<85f)return false;
            var speed=ParaFlight.Horizontal(velocity);
            if(speed.sqrMagnitude<14f*14f)return false;
            var direction=speed.normalized;
            float radius=ParaFlight.Horizontal(plan.Drop-plan.Landing).magnitude;
            var center=current+velocity*plan.LeadTime-direction*plan.ExitAft;
            var leg=ParaFlight.Horizontal(plan.Landing-center);
            float alignment=Vector3.Dot(leg.normalized,direction);
            if(alignment<(lateral?.1f:.8f))return false;
            if(lateral&&leg.magnitude<radius-Mathf.Min(350f,radius*.08f))return false;
            float turn=alignment<.8f?Mathf.Lerp(100f,0f,alignment):0f;
            return WindowFits(plan,mode,center,velocity,halfSpan,turn);
        }

        // Test the actual moving ramp at the leading edge, middle and tail.
        // Retaining the pass after a change of speed or a steep descent must
        // never allow an unreachable first or last group.
        private static bool WindowFits(Solution plan,byte mode,GlobalPosition center,Vector3 velocity,
            float halfSpan,float turn=0f)
        {
            var target=plan.Landing.ToLocalPosition();
            for(int i=halfSpan>.05f?-1:0;i<=1;i++)
            {
                var exit=center+velocity*(i*halfSpan);
                float range=ParaFlight.Horizontal(plan.Landing-exit).magnitude;
                float height=(exit-plan.Landing).y;
                if(height<MinimumHeight(mode,range+30f+turn))return false;
                var start=exit.ToLocalPosition();
                start.y=target.y;
                if(!FootprintClear(start,target,height,33f))return false;
                if(halfSpan<=.05f)break;
            }
            return true;
        }

        // A helicopter turning back from a close start need not cross a
        // single point to the metre. Accept a different bearing on the same
        // stand-off ring only for an unopposed, inbound, reachable glide.
        internal static bool TurningIntercept(Solution plan,byte mode,GlobalPosition current,
            Vector3 velocity,float radarHeight,float halfSpan=0f)
        {
            if(mode==0||!plan.Valid||plan.Risk>.05f||radarHeight<85f)return false;
            var expected=current+velocity*plan.LeadTime;
            var run=ParaFlight.Horizontal(plan.Landing-expected);
            var radius=ParaFlight.Horizontal(plan.Landing-plan.Drop).magnitude;
            float tolerance=Mathf.Min(95f,radius*.20f);
            if(Mathf.Abs(run.magnitude-radius)>tolerance||(expected-plan.Landing).y<plan.Height-20f||
                Vector3.Dot(run.normalized,plan.Course)<.80f)return false;
            return halfSpan>.05f ? SafeGlide(plan,mode,current,velocity,radarHeight,halfSpan,false)
                                  : GlideIntercept(plan,mode,current,velocity,radarHeight);
        }

        private static bool FootprintClear(Vector3 drop, Vector3 landing, float height, float margin)
        {
            for(int i=1;i<=5;i++)
            {
                float fraction=i/6f;
                var point=Vector3.Lerp(drop,landing,fraction);
                var probe=new Vector3(point.x,Datum.LocalSeaY+30000f,point.z);
                if(Physics.Raycast(probe,Vector3.down,out var hit,60000f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore) &&
                    hit.point.y>point.y+Mathf.Max(margin,height*(1f-fraction)-margin))
                    return false;
            }
            return true;
        }

        internal static bool Ready(Solution solution, byte mode, GlobalPosition position, Vector3 velocity, float radarHeight,float halfSpan=0f)
        {
            var flat=ParaFlight.Horizontal(velocity);
            float speed=flat.magnitude;
            if(speed<14f || radarHeight<85f || Vector3.Dot(flat/speed,solution.Course)<.73f)return false;
            if(mode==0)
            {
                var impact=StandardImpact(position,solution.Landing,velocity,flat/speed,solution.LeadTime,
                    Plugin.ChuteSpeed.Value,solution.ExitAft);
                var miss=ParaFlight.Horizontal(impact-solution.Landing);
                // Keep the lateral tolerance. Do not spend the whole tolerance
                // by committing the instant a fast transport touches its edge.
                if(solution.ExitAft>0f&&Vector3.Dot(miss,flat/speed)<-speed*.12f)return false;
                return miss.sqrMagnitude<=Mathf.Pow(Mathf.Max(54f,speed*.62f),2);
            }
            var predictedExit=position+velocity*solution.LeadTime-(flat/speed)*solution.ExitAft;
            var error=ParaFlight.Horizontal(predictedExit-solution.Drop);
            float distance=ParaFlight.Horizontal(predictedExit-solution.Landing).magnitude;
            float remaining=(predictedExit-solution.Landing).y;
            if(remaining<solution.Height-24f||distance+12f>Reach(mode,remaining))return false;
            float window=Mathf.Max(82f,speed*1.05f);
            if(halfSpan>.05f)
            {
                if(Mathf.Abs(Vector3.Dot(error,solution.Course))>window||
                    error.sqrMagnitude>Mathf.Max(165f*165f,window*window))return false;
                return WindowFits(solution,mode,predictedExit,velocity,halfSpan);
            }
            if(error.sqrMagnitude<=window*window)return true;
            // A steerable canopy can correct modest sideways drift after the pilot
            // turns onto the run. Keep the original along-track timing, verify the
            // actual glide path and never extend the calculated glide budget.
            if(Mathf.Abs(Vector3.Dot(error,solution.Course))>window||error.sqrMagnitude>165f*165f)return false;
            var target=solution.Landing.ToLocalPosition();
            var departure=predictedExit.ToLocalPosition();
            departure.y=target.y;
            return FootprintClear(departure,target,remaining,33f);
        }

        internal static List<Defense> ReportedDefenses(Aircraft aircraft,Vector3 landing)
        {
            var result=new List<Defense>();
            var hq=aircraft.NetworkHQ;
            foreach(var unit in NativeContacts.For(hq))
            {
                if(unit==null||unit.disabled||!(unit is GroundVehicle||unit is Building))continue;
                var at=AIAircraftPolicy.ReportedPosition(hq,unit);
                if(ParaFlight.Horizontal(at-landing).sqrMagnitude>15000f*15000f)continue;
                float weight=0f;
                float range=0f;
                if(unit.definition is VehicleDefinition hull)
                {
                    if(hull.vehicleType==VehicleType.AAA){weight=.68f;range=2300f;}
                    else if(hull.vehicleType==VehicleType.IR_SAM){weight=1.05f;range=4300f;}
                    else if(hull.vehicleType==VehicleType.R_SAM){weight=2.1f;range=7200f;}
                }
                var squad=unit.GetComponent<Squad>();
                if(squad!=null)
                {
                    if(squad.Mode!=SquadMode.Ground)continue;
                    foreach(var member in squad.Members)
                    {
                        if(member.Part==null||member.Part.hitPoints<=0)continue;
                        if(member.Role==Role.Manpads&&member.Secondary!=null&&member.Secondary.ammo>0)
                        {weight=Mathf.Max(weight,.10f);range=Mathf.Max(range,member.Secondary.info.targetRequirements.maxRange);}
                        if(AirDefense.HasCannon(squad.Spec,member.Role)&&member.Weapon!=null&&member.Weapon.ammo>0)
                        {weight=Mathf.Max(weight,.68f);range=Mathf.Max(range,member.Weapon.info.targetRequirements.maxRange);}
                    }
                }
                if(unit.weaponStations!=null)foreach(var station in unit.weaponStations)
                {
                    var info=station?.WeaponInfo;
                    if(info==null||station.Ammo<=0||info.effectiveness.antiAir<.55f)continue;
                    range=Mathf.Max(range,info.targetRequirements.maxRange);
                    if(squad==null && weight<.6f)
                        weight=station.Weapons.Exists(w=>w is MissileLauncher)?1.05f:.68f;
                }
                if(weight>0f && range>100f)result.Add(new Defense(at,range,weight));
            }
            return result;
        }

        internal static string Describe(Aircraft a,Solution plan)
        {
            var point=plan.Landing.ToLocalPosition();
            var defs=ReportedDefenses(a,point);
            var airborne=plan.Drop.ToLocalPosition()+Vector3.up*plan.Height;
            float risk=PassRisk(airborne,plan.Course,defs);
            var distance=ParaFlight.Horizontal(plan.Drop-plan.Landing).magnitude;
            return $"Plan #{a.persistentID.Id} range={distance:F0} minHeight={plan.Height:F0} risk={plan.Risk:F2} current={risk:F2} reported={defs.Count} here={RiskAt(a.transform.position,defs):F2} LZ={RiskAt(point+Vector3.up*160f,defs):F2}";
        }

        internal static float RiskAt(Vector3 point,List<Defense> threats)
        {
            float risk=0f;
            foreach(var threat in threats)
            {
                var delta=point-threat.At;
                float ratio=delta.magnitude/threat.Range;
                if(ratio>=1.14f)continue;
                risk+=threat.Weight*Mathf.SmoothStep(1f,0f,Mathf.InverseLerp(.30f,1.14f,ratio));
            }
            return risk;
        }
    }
}

