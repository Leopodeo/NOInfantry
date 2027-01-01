using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal enum FlightPhase : byte { Waiting, Falling, Chute, Landing, Assembling, Ready, Dead, Roping }
    internal sealed class FlightMember
    {
        internal FlightPhase Phase;
        internal Vector3 Position,Velocity;
        internal float Age,Blocked,ExitTime;
        internal bool HasGoal,IntermediateGoal;
        internal bool Directed;
        internal GlobalPosition LastOrder;
        internal Vector3 Goal;
        internal float LastDistance=float.MaxValue,NoProgress;
        internal LocalPaths.Query Path;
        internal int PathIndex,Attempts;
        internal Vector3 CabinStart;
        internal GlobalPosition RopeTop,RopeFoot;
        internal bool RopeDriftWarned;
        // Position relative to the *moving aircraft*, not the static squad root.
        // Networked so remote clients can attach waiting passengers to carrier motion.
        internal Vector3 CarrierLocal;
        internal float CabinExitAt;
        // Minimum personal staging time. A distant seated passenger must be
        // ready before release, but must not delay every nearby passenger.
        // Calculated by the server; clients receive actual pose snapshots.
        internal float MinimumExitAt;
        internal float CabinStand,CabinSpeed,CabinYaw;
        // Host display only. Never replicated or used to decide release.
        internal Vector3 CabinDisplayFrom;
        internal float CabinDisplayTick,CabinDisplayWeight,CabinHeading;
        internal bool StartedStanding;
        // Server-only: release a member only after completing their cabin walk.
        internal bool CabinReady,StagingWarningSent;
        internal int ExitLane;
        // Kept on the host. ExitLane remains -1/0/+1 in the existing packet.
        // On a four-file deck each side has its own inner and outer file.
        internal int RampFile;
        // Server-only choreography rank, nearest cabin seat to the exit first.
        internal int ExitOrdinal;
        // Distance travelled along the seated-to-exit route last tick.
        internal float LastCabinDistance;
        internal bool OnRampSurface,RampDeparture,AtRampHinge;
        internal float ExitVariation;
        internal bool Landed;
        internal float NextGlideProbe,GlideGroundY;
        internal bool HasGlideAim;
        internal GlobalPosition GlideAim;
        internal Vector3 GlideHeading,AvoidHeading;
        internal bool GlideFinal,ApproachGateChosen,HasApproachGate;
        internal GlobalPosition ApproachGate;
        internal GlobalPosition LandingPoint;
    }
    // Eight subordinate trajectories and hitboxes, never eight AI/network vehicles.
    internal sealed class AirDrop
    {
        internal GlobalPosition Origin;
        internal float Yaw,Started,Interval,ReceivedAt;

        internal bool Gathering, RopeMode;internal int Portal;
        internal byte JumpMode;internal bool HasLZ;internal GlobalPosition LZ;internal bool VerticalSpawnDescent;
        internal FlightMember[] Members;
        private BayDoor[] doors;
        private bool unsafeNotice;
        private readonly Dictionary<int,CanopyPresentation> canopies=new Dictionary<int,CanopyPresentation>();
        private JumpMotion[] jumpViews;
        internal JumpMotion JumpView(int i)=>jumpViews!=null&&i>=0&&i<jumpViews.Length?jumpViews[i]:null;
        private readonly Dictionary<int,LineRenderer> ropeViews=new Dictionary<int,LineRenderer>();
        private readonly Dictionary<int,GlobalPosition> ropeFeet=new Dictionary<int,GlobalPosition>();
        private readonly Dictionary<int,FastRope.Lane> ropeLanes=new Dictionary<int,FastRope.Lane>();
        private readonly Dictionary<int,Vector3> ropeLocalTops=new Dictionary<int,Vector3>();
        private readonly Dictionary<int,Vector3> ropeLocalInsides=new Dictionary<int,Vector3>();
        private float ropeDeploySeconds;
        private static Material cableMaterial;
        // Presentation only: authoritative physics/positions remain unchanged.
        private Vector3[] smoothPositions,smoothVelocities;
        private FlightPhase[] smoothPhases;
        private bool[] smoothInitialized;
        // Airframe-wide transaction: begin a wave, then release its second jumper
        // after a short delay, without letting another squad start a new wave first.
        private sealed class PendingPartner
        {
            internal AirDrop Flight;
            internal int Member;
            internal float NotBefore;
        }
        private static readonly Dictionary<ulong,float> lastWaveStarted=new Dictionary<ulong,float>();
        // Aircraft-wide sequence count: staggered mode alternates on ACTUAL release,
        // even if the scheduler interleaves squads or delays one passenger.
        private static readonly Dictionary<uint,int> alternatingJumpCount=new Dictionary<uint,int>();
        private static readonly Dictionary<ulong,PendingPartner> pendingPartners=new Dictionary<ulong,PendingPartner>();
        private static readonly Dictionary<uint,List<AirDrop>> releaseQueues=new Dictionary<uint,List<AirDrop>>();
        internal static void ResetSessions()
        {
            // The next mission may reuse a native aircraft persistent ID.
            ParachutePlan.Reset();releaseQueues.Clear();pendingPartners.Clear();lastWaveStarted.Clear();alternatingJumpCount.Clear();AssemblyAreas.Reset();
        }
        private Squad owner;
        private float cabinClock,cabinDelay;
        // Once the ramp has opened, use one carrier-local exit geometry for
        // the entire flight. World positions still follow the moving aircraft.
        private bool cabinPathPinned;
        private Vector3 cabinInsideLocal,cabinExitLocal;
        private uint dropPatternSeed;
        private RampSurface rampSupport;
        private float configuredPartnerDelay,configuredWaveJitter;
        internal int FileWidth=2;
        private bool alternating,wideAisles,timedRamp,briskDeck;
        // Shared only by flights using the same open deck. One delayed passenger
        // never owns a reservation in a different aisle.
        private float[] fileFreeAt;
        private float rampLaneLimit=.25f;
        private bool rallyDirty,separateAssembly;
        private float nextCenterRebuildAt;

        internal const float LandingDuration=.70f;
        private const float IntermediateStep=10f;
        private static readonly RaycastHit[] fallHits=new RaycastHit[48];
        internal static bool Eligible(Squad s){return TransportPolicy.IndividualAirdrop&&s!=null&&s.Members.Length<=Catalog.MaxMembers;}
        internal static bool Validate(Aircraft carrier,out string reason,TeamSpec spec=null)
            =>Validate(carrier,out reason,spec,Transport.DropMode(carrier,spec));
        internal static bool Validate(Aircraft carrier,out string reason,TeamSpec spec,byte mode)
        {
            reason="";Vector3 entry,exit;
            if(FieldCabin.BlocksTroopRamp(carrier)){reason=FieldCabin.BlockedTroopRampMessage;return false;}
            if(mode>2||mode!=0&&!ParachutePlan.Capable(spec)){reason="Straight chute only.";return false;}
            if(!Transport.JumpHeightSafe(carrier,mode,out reason))return false;
            if(!Dismount.TryAnchors(carrier,out entry,out exit)){reason="No usable exit for the jump.";return false;}
            return true;
        }
        internal static void Begin(Squad s,Aircraft carrier,bool rope=false)
        {
            byte mode=rope?(byte)0:s.PendingJumpMode??Transport.DropMode(carrier,s.Spec);
            string reason;if(!(rope?FastRope.Validate(carrier,out reason):Validate(carrier,out reason,s.Spec,mode)))throw new InvalidOperationException(reason);
            // Stage the manifest together and schedule by physical exit file.
            s.Flight=new AirDrop{Portal=rope?0:DoorAssignments.Pick(carrier,DoorOperation.Air,s),owner=s,Origin=s.transform.position.ToGlobalPosition(),Yaw=s.transform.eulerAngles.y,Started=Time.time,// Fast-roping is limited by cabin release spacing, NOT rope occupancy.
                // Several passengers can descend the same rope simultaneously.
                separateAssembly=true,Interval=rope?Mathf.Max(DeploymentTempo.Duration(TransportPolicy.RopeReleaseInterval),2.0f/Mathf.Max(1.2f,TransportPolicy.FastRopeDescentSpeed)):WaveInterval(carrier),RopeMode=rope,
                rampLaneLimit=Dismount.SafeRampLane(carrier),FileWidth=rope?2:Transport.DoubleFile(carrier)?2:1,alternating=!rope&&Transport.AirdropPattern(carrier)==2,
                dropPatternSeed=s.Vehicle.persistentID.Id^((uint)Time.frameCount*0x9e3779b9u)^carrier.persistentID.Id,
                configuredPartnerDelay=PartnerInterval(carrier),configuredWaveJitter=DeploymentTempo.Duration(TransportPolicy.AirdropWaveJitter),
                Members=Enumerable.Range(0,s.Members.Length).Select(i=>new FlightMember{Phase=s.Members[i].Model.Dead?FlightPhase.Dead:FlightPhase.Waiting}).ToArray()};
            var jump=TeamLandingZones.For(s,carrier);if(!rope&&ParachutePlan.Capable(s.Spec)){s.Flight.JumpMode=mode;s.Flight.HasLZ=jump.HasLZ;s.Flight.LZ=jump.LZ;}
            if(!rope&&s.Flight.Portal!=0)s.Flight.FileWidth=1;
            Vector3 entry=Vector3.zero,exit=Vector3.zero,step;
            if(!rope&&!DoorRouting.Geometry(carrier,s.Flight.Portal,false,out entry,out exit,out step))
                throw new InvalidOperationException("Rear-ramp anchors unavailable for airdrop.");
            if(!rope&&s.Flight.Portal==0&&!PrimroseCompatibility.Is(carrier.definition))s.Flight.rampSupport=RampSurface.For(carrier);
            float delay=DeploymentTempo.Duration(.85f);
            var availableRopes=new Dictionary<int,FastRope.Lane>();
            if(rope)foreach(int portal in DoorRouting.Options(carrier,DoorOperation.Rope)){FastRope.Lane lane;if(!FastRope.TryLane(carrier,portal,out lane,out reason))throw new InvalidOperationException(reason);availableRopes[portal]=lane;}
            // Reconstruct occupied seats from the authoritative cabin layout, not
            // from last frame's world-space rendered member transforms. With a
            // moving airframe those can be stale or outside the helicopter.
            Cabin.Layout cabin=null;
            try{cabin=Cabin.For(carrier);}catch(Exception e){Plugin.Log.LogWarning("Airdrop cabin layout unavailable; using actual passenger poses: "+e.Message);}
            s.Flight.briskDeck=!rope&&BriskDeck(carrier,cabin);
            if(s.Flight.briskDeck)
                s.Flight.Interval=RampInterval(carrier,s.Flight.FileWidth,true);
            s.Flight.wideAisles=!rope&&s.Flight.Portal==0&&cabin!=null&&cabin.DoubleBenches;
            if(s.Flight.wideAisles)
            {
                s.Flight.FileWidth=RampWidth(carrier,cabin,s.Flight.rampLaneLimit);
                s.Flight.Interval=RampInterval(carrier,s.Flight.FileWidth);
            }
            int livingRank=0,living=s.AliveCount;
            for(int i=0;i<s.Flight.Members.Length;i++)
            {
                var m=s.Flight.Members[i];if(m.Phase!=FlightPhase.Waiting)continue;
                int seat=s.SeatOffset+living-1-livingRank++;
                Vector3 world=s.Members[i].Part.transform.position;
                m.CabinStart=cabin!=null?Cabin.Seat(carrier,seat):carrier.transform.InverseTransformPoint(world);
                m.StartedStanding=TransportReadiness.Ready(carrier)||(cabin!=null?Cabin.Standing(carrier,seat):s.Members[i].CabinStanding);
                m.CabinStand=m.StartedStanding?1:0;
                m.CabinYaw=(Quaternion.Inverse(s.transform.rotation)*(cabin!=null?
                    carrier.transform.rotation*Quaternion.Euler(0,Cabin.SeatYaw(carrier,seat),0):s.Members[i].Part.transform.rotation)).eulerAngles.y;
                m.CabinHeading=cabin!=null?Cabin.SeatYaw(carrier,seat):
                    (Quaternion.Inverse(carrier.transform.rotation)*s.Members[i].Part.transform.rotation).eulerAngles.y;
                m.CarrierLocal=m.CabinStart;
                m.Position=s.transform.InverseTransformPoint(carrier.transform.TransformPoint(m.CabinStart));
                float correction=Vector3.Distance(world,carrier.transform.TransformPoint(m.CabinStart));
                if(correction>1.5f)Plugin.Log.LogWarning("Airdrop seat correction: squad="+s.Vehicle.persistentID.Id+", soldier="+i+", stale distance="+correction.ToString("F2")+"m; using measured seat anchor.");
                if(rope)
                {
                    // Side-wall seats naturally choose the door on their own
                    // side; central overflow chooses the shorter door route.
                    Vector3 seated=carrier.transform.TransformPoint(m.CabinStart);
                    m.ExitLane=CompactAirTransport.Vandal(carrier.definition)?(m.CabinStart.x<0?-1:1):
                        DoorAssignments.Rope(carrier,s.Flight,i,availableRopes,seated);
                    FastRope.Lane lane=availableRopes[m.ExitLane];
                    lane.Inside=CompactAirTransport.Passage(carrier,m.CabinStart,lane.Inside,true);
                    m.MinimumExitAt=(Cabin.WalkLength(seated,lane.Inside,carrier.transform.right)+Vector3.Distance(lane.Inside,lane.Top))/Mathf.Max(.1f,DeploymentTempo.Walking)+(m.StartedStanding?0:DeploymentTempo.Duration(.8f))+.45f;
                    delay=Mathf.Max(delay,m.MinimumExitAt);
                }
                else
                {
                    if(CompactAirTransport.Vandal(carrier.definition))
                    {
                        DoorRouting.Geometry(carrier,m.CabinStart.x<0?-1:1,false,out entry,out exit,out _);
                        CompactAirTransport.FlightAisle(carrier,m.CabinStart,ref entry,ref exit);
                    }
                    var aisle=CompactAirTransport.Passage(carrier,m.CabinStart,entry,false);
                    m.MinimumExitAt=EarliestExit(carrier.transform.TransformPoint(m.CabinStart),aisle,exit,
                        carrier.transform.right,m.StartedStanding,s.Flight.FileWidth,s.Flight.briskDeck);
                }
            }
            if(rope)
            {
                s.Flight.ropeDeploySeconds=FastRope.DeploymentSeconds(carrier);
                foreach(int portal in availableRopes.Keys){FastRope.Lane dummy;if(!s.Flight.TryPinnedRopeLane(carrier,portal,out dummy))throw new InvalidOperationException("Rope landing anchor unavailable");}
            }
            s.Flight.cabinDelay=delay;
            // Aft-ramp operations prioritize seats nearest the rear exit.
            // Fast-roping prioritizes the actual door anchor. On the Ibis these
            // are FRONT side doors; on Tarantula the ropes are beside the rear
            // ramp. Both are based on measured geometry, not soldier ID.
            var exitOrder=Enumerable.Range(0,s.Flight.Members.Length)
                .Where(i=>s.Flight.Members[i].Phase==FlightPhase.Waiting);
            if(rope)exitOrder=exitOrder.OrderBy(i=>
            {
                var m=s.Flight.Members[i];
                Vector3 seated=carrier.transform.TransformPoint(m.CabinStart);
                return Cabin.WalkLength(seated,CompactAirTransport.Passage(carrier,m.CabinStart,
                    availableRopes[m.ExitLane].Inside,true),carrier.transform.right);
            }).ThenBy(i=>i);
            else exitOrder=exitOrder.OrderBy(i=>
                Cabin.WalkLength(carrier.transform.TransformPoint(s.Flight.Members[i].CabinStart),
                    CompactAirTransport.Passage(carrier,s.Flight.Members[i].CabinStart,entry,false),carrier.transform.right))
                .ThenBy(i=>i);
            int ordinal=0;
            foreach(int i in exitOrder)
            {
                var m=s.Flight.Members[i];
                m.ExitOrdinal=ordinal;
                if(!rope)m.ExitLane=CompactAirTransport.Vandal(carrier.definition)?(m.CabinStart.x<0?-1:1):s.Flight.FileWidth==1?0:ordinal%2==0?-1:1;
                m.ExitVariation=ExitFlow.AirOffset(s.Flight.dropPatternSeed,i,TransportPolicy.AirdropLateralVariation);
                // Stagger walk START, not only release. The rope has no hard
                // occupant limit but the cabin doorway still has physical width.
                // Aircraft-wide planning below provides actual per-lane headway.
                ordinal++;
            }
            List<AirDrop> queue;if(!releaseQueues.TryGetValue(carrier.persistentID.Id,out queue))releaseQueues[carrier.persistentID.Id]=queue=new List<AirDrop>();
            queue.RemoveAll(f=>f.owner==null||f.owner.Vehicle==null||f.owner.Vehicle.disabled||f.Waiting==0);
            queue.Add(s.Flight);
            PlanQueue(queue,s.Flight,carrier);
            s.SetMode(SquadMode.Paradropping,carrier.persistentID.Id,0);
            s.ProtectFrom(carrier);if(rope&&Transport.Supported(carrier.definition)){PhysicalRopes.Ensure(carrier);FastRope.DoorsReady(carrier);}else DoorRouting.Open(carrier,s.Flight.Portal);
        }
        // The deployed cable has ONE anchored ground point per door for the
        // entire session. Every passenger follows this same pinned line.
        private bool TryPinnedRopeLane(Aircraft carrier,int side,out FastRope.Lane lane)
        {
            lane=default(FastRope.Lane);
            if(carrier==null||carrier.disabled)return false;
            if(!ropeLanes.TryGetValue(side,out lane))
            {
                string error;
                if(!FastRope.TryLane(carrier,side,out lane,out error))return false;
                ropeLanes[side]=lane;ropeFeet[side]=lane.Foot.ToGlobalPosition();
                ropeLocalTops[side]=carrier.transform.InverseTransformPoint(lane.Top);
                ropeLocalInsides[side]=carrier.transform.InverseTransformPoint(lane.Inside);
            }
            lane.Foot=ropeFeet[side].ToLocalPosition();
            lane.Top=carrier.transform.TransformPoint(ropeLocalTops[side]);
            lane.Inside=carrier.transform.TransformPoint(ropeLocalInsides[side]);
            return true;
        }
        private bool RopeStillAligned(Aircraft carrier)
        {
            if(carrier==null)return false;
            // Physical cables follow their moving fairleads and ground contact.
            // An absolute 3m displacement from the original hover permanently
            // locked the last passengers even after a safe hover was restored.
            if(Transport.Supported(carrier.definition))return PhysicalRopes.Ready(carrier);
            foreach(var side in DoorRouting.Options(carrier,DoorOperation.Rope))
            {
                FastRope.Lane lane;
                if(!TryPinnedRopeLane(carrier,side,out lane))return false;
                Vector3 initial=ropeLanes[side].Top;
                Vector2 delta=new Vector2(lane.Top.x-initial.x,lane.Top.z-initial.z);
                if(delta.magnitude>3f)return false;
            }
            return true;
        }
        // The player's parallel formation can use two independent files per
        // aisle when both the benches and the real ramp provide enough space.
        // Single-file, alternating, side doors and ropes retain their own paths.
        internal static int RampWidth(Aircraft a,Cabin.Layout deck,float limit)
        {
            if(!Transport.DoubleFile(a))return 1;
            return deck!=null&&deck.DoubleBenches&&DoorRouting.RearRampOnly(a.definition)&&
                deck.Seat(3).x-deck.Seat(1).x>=1.92f&&limit>=1.80f?4:2;
        }
        // A broad single-aisle deck can feed the ramp and side doors at a
        // jog. Keep rope spacing and the player's single/alternating choices.
        internal static bool BriskDeck(Aircraft a,Cabin.Layout deck) =>
            deck!=null&&!deck.DoubleBenches&&deck.HalfWidth>=2f&&deck.Seats>=24&&
            !DoorRouting.RearRampOnly(a.definition)&&Transport.DoubleFile(a);
        internal static float RampPace(int width,bool brisk=false) => width==4||brisk?
            Mathf.Min(7.5f,DeploymentTempo.Walking*1.6f):DeploymentTempo.Walking;
        internal static float RampInterval(Aircraft a,int width,bool brisk=false)
        {
            if(width==4)return Mathf.Max(.12f,DeploymentTempo.Duration(TransportPolicy.AirdropPairInterval)*.36f);
            if(!brisk)return WaveInterval(a);
            float requested=DeploymentTempo.Duration(TransportPolicy.AirdropPairInterval)*.6f;
            return Mathf.Max(.12f,requested,.78f/RampPace(width,true)+Time.fixedDeltaTime);
        }
        // Keep the 0.12 s floor used by the network flight format.
        internal static float WaveInterval(Aircraft carrier) =>
            Mathf.Max(.12f,DeploymentTempo.Duration(TransportPolicy.AirdropPairInterval)*
                (carrier!=null&&MercatorCompatibility.Is(carrier.definition)?.6f:1f));
        internal static float PartnerInterval(Aircraft carrier) =>
            DeploymentTempo.Duration(TransportPolicy.AirdropPartnerDelay)*
                (carrier!=null&&MercatorCompatibility.Is(carrier.definition)?.6f:1f);
        private float PartnerDelay(int wave)
        {
            // Never let a trailing jumper overrun the minimum next-wave window,
            // including when users customize wave cadence via BepInEx config.
            return Mathf.Min(ExitFlow.AirPartnerDelay(dropPatternSeed,wave,configuredPartnerDelay),
                Mathf.Max(.04f,Interval-.05f));
        }
        private void ScheduleWaves(float firstWave,int waveStride)
        {
            int ordinal=0;
            foreach(var m in Members.Where(member=>member.Phase==FlightPhase.Waiting).OrderBy(member=>member.ExitOrdinal))
            {
                int wave=ordinal/FileWidth;
                float variation=ExitFlow.AirWaveShift(dropPatternSeed,wave,configuredWaveJitter);
                float partner=FileWidth>1&&ordinal%FileWidth==1
                    ?PartnerDelay(wave):0f;
                // Only hold THIS jumper for their seat and aisle traversal.
                // The previous flight-wide maximum imposed an artificial pause
                // on the first guard / nearby seats and made late pickups slow.
                m.CabinExitAt=Mathf.Max(firstWave+wave*waveStride*Interval+variation+partner,m.MinimumExitAt);
                ordinal++;
            }
        }
        // Both the pilot's forecast and the actual manifest walk the same path.
        // Keep each rider on the same side of the aisle all the way to the lip.
        // The outer bench has the outer track, so the two columns never cross.
        internal static void RampPath(FlightMember member,int width,float limit,bool wide,Vector3 right,
            ref Vector3 inside,ref Vector3 lip)
        {
            if(width==4)
            {
                int side=member.CabinStart.x<0f?-1:1;
                bool outer=Mathf.Abs(member.CabinStart.x)>1.75f;
                member.RampFile=(outer?2:0)+(side>0?1:0);
                member.ExitLane=side;
                float gap=Mathf.Clamp(TransportPolicy.AirdropPairSpacing,.94f,(limit-.06f)/1.5f);
                float variation=Mathf.Clamp(member.ExitVariation,-.05f,.05f);
                inside+=right*(side*(outer?2.16f:1.28f));
                lip+=right*(side*gap*(outer?1.5f:.5f)+variation);
                return;
            }
            float baseWidth=Mathf.Min(TransportPolicy.AirdropPairSpacing*.5f,Mathf.Max(.08f,limit-.08f));
            float offset=Mathf.Clamp(member.ExitLane*baseWidth+(width==1?member.ExitVariation*.15f:member.ExitVariation),-limit,limit);
            inside+=right*(wide?(member.CabinStart.x<0f?-1.75f:1.75f):offset);
            lip+=right*offset;
        }

        internal static float EarliestExit(Vector3 seat,Vector3 inside,Vector3 lip,Vector3 right,bool standing,int width=2,bool brisk=false)
        {
            float travel=Cabin.WalkLength(seat,inside,right)+Vector3.Distance(inside,lip);
            return travel/RampPace(width,brisk)+(standing?0f:DeploymentTempo.Duration(.8f))+.45f;
        }

        // A passenger cannot close the physical gap in less than gap/walkingSpeed.
        // Round up to a physics tick because lastWaveStarted gates actual releases.
        private static float RampCadence(float interval,int width)
        {
            float seconds=Mathf.Max(interval,.72f/RampPace(width));
            return Mathf.Ceil(seconds/Time.fixedDeltaTime-.0001f)*Time.fixedDeltaTime;
        }

        internal static float ScheduleRamp(IEnumerable<FlightMember> passengers,float interval,float partnerDelay,int width=2,float after=0f)
        {
            var ordered=passengers.OrderBy(m=>m.MinimumExitAt).ToArray();
            if(ordered.Length==0)return 0f;
            float spacing=RampCadence(interval,width);
            if(width==4)
            {
                float start=Mathf.Max(after,Mathf.Max(1.5f,ordered[0].MinimumExitAt));
                float offset=Mathf.Min(partnerDelay*.5f,spacing*.25f);
                var available=new float[4];
                for(int i=0;i<4;i++)available[i]=start+i*offset;
                float total=0f;
                int sequence=0;
                foreach(var m in ordered)
                {
                    m.CabinExitAt=Mathf.Max(m.MinimumExitAt,available[m.RampFile]);
                    available[m.RampFile]=m.CabinExitAt+spacing;
                    m.ExitOrdinal=sequence++;
                    total+=m.CabinExitAt;
                }
                return total/ordered.Length;
            }
            var left=ordered.Where(m=>m.ExitLane<=0).ToArray();
            var right=ordered.Where(m=>m.ExitLane>0).ToArray();
            float stagger=Mathf.Min(partnerDelay,Mathf.Max(.04f,interval-.05f));
            float next=Mathf.Max(1.5f,DeploymentTempo.Duration(.85f)),sum=0f;
            int ordinal=0;
            for(int i=0;i<Mathf.Max(left.Length,right.Length);i++)
            {
                var a=i<left.Length?left[i]:null;
                var b=i<right.Length?right[i]:null;
                float second=a!=null&&b!=null?stagger:0f;
                if(a!=null)next=Mathf.Max(next,a.MinimumExitAt);
                if(b!=null)next=Mathf.Max(next,b.MinimumExitAt-second);
                if(a!=null){a.CabinExitAt=next;a.ExitOrdinal=ordinal++;sum+=next;}
                if(b!=null){b.CabinExitAt=next+second;b.ExitOrdinal=ordinal++;sum+=next+second;}
                next+=spacing;
            }
            return sum/ordered.Length;
        }

        private static void PlanQueue(List<AirDrop> flights,AirDrop newcomer,Aircraft carrier)
        {
            // Plan by aircraft-wide waves, not whole squads. Each wave may contain
            // two soldiers with a SHORT but nonzero offset. Later squads take
            // turns without interrupting an already committed partner exit.
            bool moving=flights.Any(f=>f.cabinClock>.01f||f.Members.Any(m=>m.Phase!=FlightPhase.Waiting&&m.Phase!=FlightPhase.Dead));
            // Lock in the running deck layout when an additional squad is
            // committed while others are moving. Never re-time them mid-step.
            if(!newcomer.RopeMode&&newcomer.Portal==0&&newcomer.wideAisles)
            {
                var running=flights.FirstOrDefault(f=>f!=newcomer&&!f.RopeMode&&f.Portal==0);
                if(running!=null)
                {
                    newcomer.FileWidth=running.FileWidth;
                    newcomer.Interval=running.Interval;
                    newcomer.alternating=running.alternating;
                }
                if(newcomer.FileWidth==4)
                {
                    newcomer.fileFreeAt=running?.fileFreeAt??new float[4];
                    newcomer.timedRamp=true;
                    DoorRouting.Geometry(carrier,0,false,out var entry,out var lip,out _);
                    foreach(var m in newcomer.Members)
                    {
                        if(m.Phase!=FlightPhase.Waiting)continue;
                        var inside=entry;var exit=lip;
                        RampPath(m,4,newcomer.rampLaneLimit,true,carrier.transform.right,ref inside,ref exit);
                        m.MinimumExitAt=EarliestExit(carrier.transform.TransformPoint(m.CabinStart),inside,exit,
                            carrier.transform.right,m.StartedStanding,4);
                    }
                    // Flights still in their seats can be planned as one
                    // manifest. Later requests append to the existing stream.
                    float after=0f;
                    if(moving)
                        foreach(var f in flights)if(f!=newcomer&&f.FileWidth==4)
                            foreach(var passenger in f.Members)if(passenger.Phase==FlightPhase.Waiting)
                                after=Mathf.Max(after,passenger.CabinExitAt-f.cabinClock+newcomer.Interval);
                    var staged=flights.Where(f=>f.FileWidth==4&&(!moving||f==newcomer))
                        .SelectMany(f=>f.Members).Where(m=>m.Phase==FlightPhase.Waiting);
                    ScheduleRamp(staged,newcomer.Interval,newcomer.configuredPartnerDelay,4,after);
                    return;
                }
            }
            if(!moving)
            {
                // Schedule physical exit lanes across the entire committed aircraft,
                // rather than taking a wave from a distant squad ahead of nearer seats.
                var people=flights.SelectMany(f=>Enumerable.Range(0,f.Members.Length).Where(i=>f.Members[i].Phase==FlightPhase.Waiting).Select(i=>new KeyValuePair<AirDrop,int>(f,i))).ToArray();
                foreach(var person in people)
                {
                    var f=person.Key;var m=f.Members[person.Value];Vector3 entry,exit;
                    if(f.RopeMode){FastRope.Lane lane;f.TryPinnedRopeLane(carrier,m.ExitLane,out lane);entry=lane.Inside;exit=lane.Top;}
                    else
                    {
                        bool split=CompactAirTransport.Vandal(carrier.definition);
                        m.ExitLane=split||f.FileWidth>1?(m.CabinStart.x<0?-1:1):0;
                        DoorRouting.Geometry(carrier,split?m.ExitLane:f.Portal,false,out entry,out exit,out _);
                        if(split)CompactAirTransport.FlightAisle(carrier,m.CabinStart,ref entry,ref exit);
                        RampPath(m,f.FileWidth,f.rampLaneLimit,f.wideAisles,carrier.transform.right,ref entry,ref exit);
                    }
                    entry=CompactAirTransport.Passage(carrier,m.CabinStart,entry,f.RopeMode);
                    m.MinimumExitAt=PrimroseCompatibility.Is(carrier.definition)?.35f:
                        EarliestExit(carrier.transform.TransformPoint(m.CabinStart),entry,exit,carrier.transform.right,m.StartedStanding,f.FileWidth,f.briskDeck);
                }
                if(DoorRouting.RearRampOnly(carrier.definition)&&flights.All(f=>!f.RopeMode&&f.Portal==0))
                {
                    foreach(var flight in flights)flight.timedRamp=true;
                    ScheduleRamp(people.Select(p=>p.Key.Members[p.Value]),newcomer.Interval,newcomer.configuredPartnerDelay);
                    return;
                }
                foreach(int side in people.Select(p=>p.Key.Portal*10+p.Key.Members[p.Value].ExitLane).Distinct())
                {
                    float next=DeploymentTempo.Duration(.85f)+(side==1?newcomer.PartnerDelay(0):0);
                    foreach(var person in people.Where(p=>p.Key.Portal*10+p.Key.Members[p.Value].ExitLane==side).OrderBy(p=>p.Key.Members[p.Value].MinimumExitAt).ThenBy(p=>p.Key.owner.Vehicle.persistentID.Id).ThenBy(p=>p.Value))
                    {var f=person.Key;var m=f.Members[person.Value];m.CabinExitAt=Mathf.Max(next,m.MinimumExitAt);next=m.CabinExitAt+f.Interval;}
                }
                int ordinal=0;foreach(var person in people.OrderBy(p=>p.Key.Members[p.Value].CabinExitAt).ThenBy(p=>p.Key.owner.Vehicle.persistentID.Id).ThenBy(p=>p.Value))person.Key.Members[person.Value].ExitOrdinal=ordinal++;
            }
            else
            {
                float untilFree=0f;
                foreach(var f in flights)if(f!=newcomer)
                    foreach(var m in f.Members)if(m.Phase==FlightPhase.Waiting)
                        untilFree=Mathf.Max(untilFree,m.CabinExitAt-f.cabinClock);
                newcomer.ScheduleWaves(Mathf.Max(DeploymentTempo.Duration(.85f),untilFree+newcomer.Interval),1);
            }
        }
        internal static void RecoverPositions(Squad s,Vector3[] positions,Aircraft carrier,bool groundedPickup=false)
        {
            s.Flight=new AirDrop{owner=s,Origin=s.transform.position.ToGlobalPosition(),Yaw=s.transform.eulerAngles.y,Started=Time.time,Interval=DeploymentTempo.Duration(TransportPolicy.AirdropPairInterval),Members=new FlightMember[s.Members.Length]};
            for(int i=0;i<s.Members.Length;i++)
            {
                Vector3 ground;
                bool landed=groundedPickup||WalkSurface.GroundNear(positions[i],s.Vehicle,carrier,.04f,.75f,.9f,out ground)&&Mathf.Abs(ground.y-positions[i].y)<.9f;
                // Ground pickup failures are *assembly-only*. Do not set the
                // Chute phase even for a person who had stepped onto the ramp.
                var point=positions[i];
                if(groundedPickup&&WalkSurface.GroundNear(point,s.Vehicle,carrier,.04f,.5f,1.5f,out ground))point=ground;
                s.Flight.Members[i]=new FlightMember{Position=s.transform.InverseTransformPoint(point),Phase=s.Members[i].Part.hitPoints<=0?FlightPhase.Dead:landed?FlightPhase.Assembling:FlightPhase.Chute,Velocity=Vector3.zero};
                if(landed){s.Flight.Members[i].Landed=true;s.Flight.Members[i].LandingPoint=point.ToGlobalPosition();}
            }
            if(groundedPickup)s.CompactAfterGroundPickup=true;
            s.SetMode(SquadMode.Paradropping,carrier==null?0:carrier.persistentID.Id,0);
            if(carrier!=null)s.ProtectFrom(carrier);SquadNet.Dirty=true;
        }
        internal void CopyFrom(AirDrop value)
        {
            JumpMode=value.JumpMode;HasLZ=value.HasLZ;LZ=value.LZ;Origin=value.Origin;Yaw=value.Yaw;Started=value.Started;Interval=value.Interval;RopeMode=value.RopeMode;Portal=value.Portal;
            ReceivedAt=value.ReceivedAt;Gathering=value.Gathering;Members=value.Members;
            if(ropeDeploySeconds<=0&&value.ropeDeploySeconds>0)ropeDeploySeconds=value.ropeDeploySeconds;
            // Keep local presentation smoothing across reliable network snapshots.
        }
        internal int Waiting{get{return Members.Count(m=>m.Phase==FlightPhase.Waiting);}}
        internal int Roping{get{return Members.Count(m=>m.Phase==FlightPhase.Roping);}}
        internal bool CombatReady(int index)
        {var m=Members[index];return m.Phase==FlightPhase.Assembling||m.Phase==FlightPhase.Ready;}
        // A sweep that starts in contact may report a zero distance and a
        // sentinel point at the local world origin. Resolve it against the
        // actual collider before any landing, approach or recovery uses it.
        internal static bool ResolveContact(Collider obstacle,Vector3 centre,Vector3 dir,out RaycastHit contact)
        {
            contact=default;
            if(obstacle==null)return false;
            if(obstacle.Raycast(new Ray(centre-dir*.55f,dir),out contact,.84f)&&
               (contact.point-centre).sqrMagnitude<.32f*.32f)return true;
            return obstacle.Raycast(new Ray(centre+Vector3.up*.62f,Vector3.down),out contact,.95f)&&
                   (contact.point-centre).sqrMagnitude<.34f*.34f;
        }

        private static bool FallHit(Squad squad,Aircraft carrier,Vector3 from,Vector3 motion,out RaycastHit result)
        {
            result=default;
            if(motion.sqrMagnitude<.000001f)return false;
            float closest=float.MaxValue;
            var centre=from+Vector3.up*.3f;
            float length=motion.magnitude;
            var direction=motion/length;
            int count=Physics.SphereCastNonAlloc(centre,.22f,direction,fallHits,length,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var hit=fallHits[i];
                if(WalkSurface.Ignore(hit.collider,squad.Vehicle,carrier)||hit.distance>=closest)continue;
                float distance=hit.distance;
                if(distance<=.0001f||(hit.point-(centre+direction*distance)).sqrMagnitude>.30f*.30f)
                {
                    if(!ResolveContact(hit.collider,centre,direction,out hit))continue;
                    distance=0f;
                }
                closest=distance;
                result=hit;
            }
            return closest<float.MaxValue;
        }
        private bool ReleaseFiles(Squad s,Aircraft carrier)
        {
            // StageCabin has already validated the door, envelope, aisle spacing
            // and walk. Check again at the actual transfer of authority.
            if(fileFreeAt==null)return false;
            bool changed=false;
            for(int i=0;i<Members.Length;i++)
            {
                var m=Members[i];
                if(!ReadyToJump(i)||Time.time+.001f<fileFreeAt[m.RampFile])continue;
                if(!changed&&(!DoorRouting.Ready(carrier,0)||!Validate(carrier,out _,s.Spec,JumpMode)))return false;
                ReleaseMember(s,carrier,Vector3.zero,i,m.ExitLane);
                fileFreeAt[m.RampFile]=Time.time+RampCadence(Interval,4);
                changed=true;
            }
            if(changed)SquadNet.Dirty=true;
            return changed;
        }
        private bool ReleasePair(Squad s,Aircraft carrier)
        {
            if(Waiting==0)return false;
            if(carrier==null||carrier.disabled||Time.time<Started+1.5f||
                RopeMode&&Transport.Supported(carrier.definition)&&!PhysicalRopes.Ready(carrier)||
                RopeMode&&(Time.time<Started+(ropeDeploySeconds>0?ropeDeploySeconds:FastRope.DeploymentSeconds(carrier))||!RopeStillAligned(carrier)))return false;
            List<AirDrop> queue;if(!releaseQueues.TryGetValue(s.CarrierId,out queue))return false;
            queue.RemoveAll(f=>f.owner==null||f.owner.Vehicle==null||f.owner.Vehicle.disabled||f.owner.Flight!=f||f.Waiting==0);
            if(queue.Count==0||!queue.Contains(this))return false;
            if(RopeMode)return ReleaseRope(s,carrier,queue);
            if(FileWidth==4)return ReleaseFiles(s,carrier);
            ulong stream=((ulong)s.CarrierId<<3)|(uint)DoorRouting.Bit(Portal);
            PendingPartner pending;
            if(pendingPartners.TryGetValue(stream,out pending))
            {
                bool expired=Time.time>pending.NotBefore+.35f;
                if(expired||pending.Flight==null||pending.Flight.owner==null||pending.Flight.owner.Flight!=pending.Flight||
                   pending.Member<0||pending.Member>=pending.Flight.Members.Length||
                   pending.Flight.Members[pending.Member].Phase!=FlightPhase.Waiting||
                   pending.Flight.owner.Members[pending.Member].Model.Dead||
                   pending.Flight.owner.Members[pending.Member].Part.hitPoints<=0)
                {
                    pendingPartners.Remove(stream);
                }
                else if(Time.time<pending.NotBefore)return false;
                else if(!pending.Flight.ReadyToJump(pending.Member))
                {
                    // A paired reservation is optional. If its jumper lost the
                    // exit, the lane stays in the regular queue and can try again.
                    // On a staggered ramp the other squad may not have run its
                    // physics step yet. Give it a tick, but never block on a lost exit.
                    if(pending.Flight.timedRamp&&Time.time<pending.NotBefore+2f*Time.fixedDeltaTime)return false;
                    pendingPartners.Remove(stream);
                }
                else
                {
                    if(pending.Flight!=this)return false;
                    string pausedReason;if(!Validate(carrier,out pausedReason,s.Spec,JumpMode)){if(!unsafeNotice)
                        {Plugin.Log.LogWarning("Paired insertion paused; pending partner retained aboard: "+pausedReason);
                            TransportUI.NoticeFor(carrier,"Troops holding at the exit. "+pausedReason);}
                        unsafeNotice=true;return false;}
                    unsafeNotice=false;
                    if(RopeMode&&Transport.Supported(carrier.definition)&&!IbisDoors.Hold(carrier))return false;
                    if(!RopeMode&&!DoorRouting.Ready(carrier,Portal))return false;
                    Vector3 inside,partnerExit,step;if(!DoorRouting.Geometry(carrier,Portal,false,out inside,out partnerExit,out step)&&!RopeMode)return false;
                    ReleaseMember(s,carrier,partnerExit,pending.Member,Members[pending.Member].ExitLane);
                    pendingPartners.Remove(stream);
                    SquadNet.Dirty=true;
                    return true;
                }
            }
            float last;
            if(lastWaveStarted.TryGetValue(stream,out last)&&Time.time<last+Interval)return false;
            string reason;if(!Validate(carrier,out reason,s.Spec,JumpMode))
            {if(!unsafeNotice)
                {Plugin.Log.LogWarning("Staggered airdrop paused; waiting passengers retained: "+reason);
                    TransportUI.NoticeFor(carrier,"Troops holding at the exit. "+reason);}
                unsafeNotice=true;return false;}
            unsafeNotice=false;
            if(RopeMode&&Transport.Supported(carrier.definition)&&!IbisDoors.Hold(carrier))return false;
            if(!RopeMode&&!DoorRouting.Ready(carrier,Portal))return false;
            Vector3 entry,exit,step2;if(!DoorRouting.Geometry(carrier,Portal,false,out entry,out exit,out step2)&&!RopeMode)return false;
            int first=FirstReadyJumper();
            if(first<0)return false;
            foreach(var other in queue)
            {
                if(other==this||other.RopeMode||other.Portal!=Portal)continue;
                int next=other.FirstReadyJumper();
                if(next>=0&&other.ScheduledBefore(next,this,first))return false;
            }
            ReleaseMember(s,carrier,exit,first,Members[first].ExitLane);
            lastWaveStarted[stream]=Time.time;
            if(FileWidth>1)
            {
                AirDrop partnerFlight=null;int partner=-1;
                foreach(var f in queue)
                {
                    if(f.RopeMode||f.Portal!=Portal)continue;
                    for(int i=0;i<f.Members.Length;i++)
                    {
                        var candidate=f.Members[i];
                        if(candidate.ExitLane==Members[first].ExitLane)continue;
                        // Reserve an imminent partner even though their staggered
                        // walk ends after this tick. ReadyToJump is still mandatory
                        // at actual release, including a live soldier and open ramp.
                        if(!f.ReadyToJump(i)&&!(timedRamp&&f.timedRamp&&candidate.Phase==FlightPhase.Waiting&&
                            candidate.ExitOrdinal==Members[first].ExitOrdinal+1&&
                            candidate.CabinExitAt-f.cabinClock<=configuredPartnerDelay+2f*Time.fixedDeltaTime))continue;
                        if(partnerFlight==null||f.ScheduledBefore(i,partnerFlight,partner)){partnerFlight=f;partner=i;}
                    }
                }
                if(partnerFlight!=null)pendingPartners[stream]=new PendingPartner{Flight=partnerFlight,Member=partner,NotBefore=Time.time+PartnerDelay(Members[first].ExitOrdinal/FileWidth)};
            }
            SquadNet.Dirty=true;
            return true;
        }
        private bool ReadyToJump(int index)
        {
            var m=Members[index];
            var soldier=owner.Members[index];
            return m.Phase==FlightPhase.Waiting&&m.CabinReady&&cabinClock>=m.CabinExitAt&&
                !soldier.Model.Dead&&soldier.Part.hitPoints>0;
        }
        private int FirstReadyJumper()
        {
            int first=-1;
            for(int i=0;i<Members.Length;i++)
                if(ReadyToJump(i)&&(first<0||ScheduledBefore(i,this,first)))first=i;
            return first;
        }
        private bool ScheduledBefore(int index,AirDrop other,int otherIndex)
        {
            float difference=(Members[index].CabinExitAt-cabinClock)-
                (other.Members[otherIndex].CabinExitAt-other.cabinClock);
            if(Mathf.Abs(difference)>.001f)return difference<0;
            if(this==other)return Members[index].ExitOrdinal<Members[otherIndex].ExitOrdinal;
            return owner.Vehicle.persistentID.Id<other.owner.Vehicle.persistentID.Id;
        }
        private bool ReleaseRope(Squad s,Aircraft carrier,List<AirDrop> queue)
        {
            string reason;if(!FastRope.Validate(carrier,out reason)||!FastRope.DoorsReady(carrier))return false;
            foreach(int i in Enumerable.Range(0,Members.Length).Where(i=>Members[i].Phase==FlightPhase.Waiting&&Members[i].CabinReady).OrderBy(i=>Members[i].CabinExitAt)){
                var m=Members[i];if(cabinClock<m.CabinExitAt||!RopePortalFree(carrier,m.ExitLane))continue;
                bool earlier=queue.Any(f=>f!=this&&f.Members.Any(o=>o.Phase==FlightPhase.Waiting&&o.ExitLane==m.ExitLane&&o.CabinReady&&o.CabinExitAt-f.cabinClock<m.CabinExitAt-cabinClock-.001f));
                if(earlier)continue;ReleaseMember(s,carrier,Vector3.zero,i,m.ExitLane);SquadNet.Dirty=true;return true;
            }
            return false;
        }
        private bool RopePortalFree(Aircraft carrier,int lane)
        {
            float last=float.NegativeInfinity;
            foreach(var squad in Squad.Live)if(squad!=null&&squad.CarrierId==carrier.persistentID.Id&&squad.Flight!=null&&squad.Flight.RopeMode)
                foreach(var person in squad.Flight.Members)if(person.ExitLane==lane&&person.Phase!=FlightPhase.Waiting&&person.Phase!=FlightPhase.Dead){if(person.Phase==FlightPhase.Roping&&person.Age*TransportPolicy.FastRopeDescentSpeed<2.0f)return false;last=Mathf.Max(last,person.ExitTime);}
            return Time.time>=last+Interval;
        }
        private void StageCabin(Squad s,Aircraft carrier,float dt)
        {
            if(carrier==null||carrier.disabled||Waiting==0)return;
            List<AirDrop> queue;string reason;Vector3 entry,exit;
            float pace=RampPace(FileWidth,briskDeck);
            bool sideDoorReady=RopeMode?FastRope.DoorsReady(carrier):Portal==0||DoorRouting.Ready(carrier,Portal);
            bool envelope=RopeMode?FastRope.Validate(carrier,out reason):Validate(carrier,out reason,s.Spec,JumpMode);
            bool active=releaseQueues.TryGetValue(s.CarrierId,out queue)&&queue.Contains(this)&&envelope;
            bool exitOpen=sideDoorReady&&(RopeMode?Time.time>=Started+ropeDeploySeconds&&RopeStillAligned(carrier)&&(!Transport.Supported(carrier.definition)||PhysicalRopes.Ready(carrier)):DoorRouting.Ready(carrier,Portal));
            if(active)cabinClock+=dt;
            if(PrimroseCompatibility.Is(carrier.definition))
            {
                Vector3 container,release;if(!PrimroseCompatibility.Anchors(carrier,out container,out release))return;
                for(int i=0;i<Members.Length;i++)
                {
                    var m=Members[i];if(m.Phase!=FlightPhase.Waiting)continue;
                    var point=release+carrier.transform.right*((i%2==0?-1:1)*.5f);
                    m.CarrierLocal=carrier.transform.InverseTransformPoint(point);m.Position=s.transform.InverseTransformPoint(point);
                    m.CabinStand=1;m.StartedStanding=true;m.CabinSpeed=0;m.CabinReady=active&&exitOpen;
                }
                return;
            }
            if(RopeMode)
            {
                // The ropes have their own door anchors; finding the rear ramp
                // hierarchy every frame is unnecessary, especially on an Ibis.
                entry=exit=Vector3.zero;
            }
            else if(cabinPathPinned)
            {
                // Once the ramp pose is pinned, reconstruct the exit from the
                // moving carrier without scanning its entire transform tree.
                entry=carrier.transform.TransformPoint(cabinInsideLocal);
                exit=carrier.transform.TransformPoint(cabinExitLocal);
            }
            else
            {
                Vector3 groundStep;if(!DoorRouting.Geometry(carrier,Portal,false,out entry,out exit,out groundStep))return;
                if(active&&exitOpen)
                {
                    // Pin the ramp only after its hinge reaches the open pose.
                    cabinInsideLocal=carrier.transform.InverseTransformPoint(entry);
                    cabinExitLocal=carrier.transform.InverseTransformPoint(exit);
                    cabinPathPinned=true;
                }
            }
            for(int i=0;i<Members.Length;i++)
            {
                var m=Members[i];if(m.Phase!=FlightPhase.Waiting)continue;
                var start=carrier.transform.TransformPoint(m.CabinStart);
                FastRope.Lane ropeLane;
                Vector3 inside=entry,portal=exit;
                if(RopeMode)
                {
                    if(!TryPinnedRopeLane(carrier,m.ExitLane,out ropeLane))continue;
                    inside=ropeLane.Inside;portal=ropeLane.Top;
                }
                if(!RopeMode&&CompactAirTransport.Vandal(carrier.definition))
                {
                    DoorRouting.Geometry(carrier,m.CabinStart.x<0?-1:1,false,out inside,out portal,out _);
                    CompactAirTransport.FlightAisle(carrier,m.CabinStart,ref inside,ref portal);
                }
                if(!RopeMode)RampPath(m,FileWidth,rampLaneLimit,wideAisles,carrier.transform.right,ref inside,ref portal);
                inside=CompactAirTransport.Passage(carrier,m.CabinStart,inside,RopeMode);
                var walkRoute=new Cabin.WalkRoute(start,inside,carrier.transform.right);
                float cabinLength=walkRoute.Length;
                float total=cabinLength+Vector3.Distance(inside,portal);
                float moveAt=m.CabinExitAt-total/pace;
                float standAt=Mathf.Max(0,moveAt-(m.StartedStanding?0:DeploymentTempo.Duration(.8f))-.45f);
                float distance=Mathf.Max(0,cabinClock-moveAt)*pace;Vector3 direction;
                // Keep passengers separated along each physical exit corridor.
                // Rope occupants may descend concurrently; the hold applies
                // only while earlier soldiers are still INSIDE the aircraft.
                int ahead=0;
                // The walk clock includes time spent rounding a corner. Two
                // passengers can be a metre apart on that clock but share the
                // same physical doorway. Keep the nearest predecessor in the
                // carrier frame, including a different squad using this rope.
                float nearest=.94f*.94f;
                Vector3 prior=default(Vector3);
                bool hasPrior=false;
                if(queue!=null)foreach(var otherFlight in queue)
                {
                    if(otherFlight.owner==null||otherFlight.owner.Vehicle==null||otherFlight.owner.Vehicle.disabled||
                        otherFlight.owner.Flight!=otherFlight||otherFlight.RopeMode!=RopeMode||!RopeMode&&otherFlight.Portal!=Portal)continue;
                    for(int j=0;j<otherFlight.Members.Length;j++)
                    {
                        var other=otherFlight.Members[j];
                        if(other==m||other.Phase!=FlightPhase.Waiting||
                            (RopeMode||FileWidth>1||CompactAirTransport.Vandal(carrier.definition))&&other.ExitLane!=m.ExitLane||
                            FileWidth==4&&other.RampFile!=m.RampFile||!otherFlight.ScheduledBefore(j,this,i))continue;
                        var soldier=otherFlight.owner.Members[j];
                        if(soldier.Model.Dead||soldier.Part.hitPoints<=0)continue;
                        ahead++;
                        if(!RopeMode)continue;
                        float reach=(m.CarrierLocal-other.CarrierLocal).sqrMagnitude;
                        if(reach>=nearest)continue;
                        prior=other.CarrierLocal;nearest=reach;hasPrior=true;
                    }
                }
                float holdGap=Mathf.Max(.85f,pace*DeploymentTempo.Duration(.42f));
                if(timedRamp||briskDeck)holdGap=Mathf.Max(.72f,Mathf.Min(holdGap,(Interval-Time.fixedDeltaTime)*pace));
                distance=Mathf.Min(distance,Mathf.Max(0,total-ahead*holdGap));
                if(!exitOpen)distance=CompactAirTransport.Vandal(carrier.definition)?0f:
                    Mathf.Min(distance,Mathf.Max(0,cabinLength-.65f-(FileWidth==4||briskDeck?ahead*holdGap:0f)));
                if(RopeMode&&(ahead>0||cabinClock<m.CabinExitAt||!RopePortalFree(carrier,m.ExitLane)))
                {
                    // The first passenger waits 75 cm back from the rope.
                    // Queue spacing is measured from that waiting point.
                    distance=Mathf.Min(distance,Mathf.Max(0,total-.75f-ahead*.65f));
                    // Vandal benches feed the same rope from opposite ends.
                    // Hold the next row short of the exposed sill until its
                    // predecessor has crossed. Remaining travel time over the
                    // rounded aisle corner is not usable standing room.
                    if(ahead>0&&CompactAirTransport.Vandal(carrier.definition))
                    {
                        float across=Mathf.Abs(Vector3.Dot(inside-start,carrier.transform.right));
                        distance=Mathf.Min(distance,Mathf.Max(0,across-.56f));
                    }
                }
                // Queue release must not convert elapsed waiting time into a one-frame leap.
                distance=active?Mathf.Max(m.LastCabinDistance,Mathf.Min(distance,m.LastCabinDistance+pace*dt)):m.LastCabinDistance;
                var world=distance<cabinLength?walkRoute.At(distance,out direction):Dismount.Point(inside,portal,portal,Mathf.Min(total,distance)-cabinLength,out direction);
                if(distance<cabinLength&&distance>.01f)
                    direction=Cabin.FaceExit(direction,portal-inside,cabinLength-distance,pace);
                if(hasPrior&&distance>m.LastCabinDistance)
                {
                    var next=(carrier.transform.InverseTransformPoint(world)-prior).sqrMagnitude;
                    // Yield only to earlier waiting people, and only while
                    // approaching them. The head of the line cannot deadlock.
                    if(next<.56f*.56f&&next<nearest)
                    {
                        distance=m.LastCabinDistance;
                        world=carrier.transform.TransformPoint(m.CarrierLocal);
                        direction=Vector3.zero;
                    }
                }
                // The native ramp is hinged and has thickness/curvature. A
                // straight line between nominal anchors can hover above it.
                if(!RopeMode&&distance>=cabinLength&&rampSupport!=null)
                {
                    // The pinned portal is an aisle guide, often well above
                    // the end of the hinged ramp. Follow the actual floor
                    // around the last boot, including on a banking aircraft.
                    var probe=carrier.transform.InverseTransformPoint(world);
                    float floor=probe.y;
                    if(m.OnRampSurface)probe.y=m.CarrierLocal.y;
                    if(rampSupport.TryFoot(carrier.transform.TransformPoint(probe),out var supported))
                    {
                        float rampProgress=Mathf.Clamp01((distance-cabinLength)/
                            Mathf.Max(.01f,Vector3.Distance(entry,exit)));
                        float blend=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(rampProgress/.16f));
                        m.AtRampHinge=rampProgress<.28f;
                        var deckHeight=carrier.transform.InverseTransformPoint(supported).y;
                        floor=Mathf.Max(deckHeight,Mathf.Lerp(floor,deckHeight,blend));
                        // On some ramps the rounded hinge rises between the
                        // ankles. Sample the leading tread during that stride
                        // instead of blending a foot below the higher panel.
                        if(rampProgress<.23f)
                        {
                            var toeProbe=carrier.transform.TransformPoint(probe+Vector3.back*.29f);
                            if(rampSupport.TryFoot(toeProbe,out var tread))
                            {
                                float rise=carrier.transform.InverseTransformPoint(tread).y-floor;
                                floor+=Mathf.Clamp(rise,0,.075f)*(1f-JumpMotion.Ease(.16f,.23f,rampProgress));
                            }
                        }
                        m.OnRampSurface=true;
                    }
                    // At the last triangle the ray can miss. Carry the last
                    // supported height through the lip instead of stepping up
                    // to the nominal portal. Ignore discontinuities at seams.
                    else if(m.OnRampSurface)floor=m.CarrierLocal.y;
                    if(m.OnRampSurface)
                    {
                        float walk=Mathf.Max(0f,distance-m.LastCabinDistance);
                        // The thin bevel folds underneath the deck. It isn't
                        // a second, lower walking surface at the last stride.
                        if(total-distance<.55f&&floor<m.CarrierLocal.y-walk*.44f-.005f)
                            floor=m.CarrierLocal.y;
                        probe.y=Mathf.MoveTowards(m.CarrierLocal.y,floor,walk*.8f+dt*.16f);
                        world=carrier.transform.TransformPoint(probe);
                    }
                }
                m.CabinStand=m.StartedStanding?1:Mathf.Clamp01((cabinClock-standAt)/DeploymentTempo.Duration(.8f));
                // Turn in the moving cabin frame. A seat facing away from a
                // side door must finish the pivot before the first step.
                var heading=carrier.transform.InverseTransformDirection(direction);
                heading.y=0;
                if(m.CabinStand>=1f&&heading.sqrMagnitude>.001f)
                {
                    float yaw=Quaternion.LookRotation(heading).eulerAngles.y;
                    m.CabinHeading=Mathf.MoveTowardsAngle(m.CabinHeading,yaw,240f*dt);
                    if(m.LastCabinDistance<=.001f&&distance>.001f&&Mathf.Abs(Mathf.DeltaAngle(m.CabinHeading,yaw))>60f)
                    {
                        distance=0f;
                        world=start;
                    }
                }
                m.CabinYaw=(Quaternion.Inverse(s.transform.rotation)*carrier.transform.rotation*
                    Quaternion.Euler(0,m.CabinHeading,0)).eulerAngles.y;
                var local=carrier.transform.InverseTransformPoint(world);
                var step=local-m.CarrierLocal;
                step.y=0f;
                // Queue distance includes extra time to turn. Compute cadence
                // from the actual travel on deck instead of that virtual length.
                m.CabinSpeed=active&&distance>m.LastCabinDistance?
                    Mathf.Min(pace,step.magnitude/Mathf.Max(.001f,dt)):0f;
                m.CabinDisplayFrom=m.CarrierLocal;
                m.CabinDisplayTick=Time.fixedTime;
                // Ease out the one-tick display delay before the launch pose.
                m.CabinDisplayWeight=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.06f,.06f+pace*.16f,total-distance));
                m.LastCabinDistance=distance;
                // No jump from a position that never reached the exit; safety
                // pauses also invalidate readiness until staging resumes.
                m.CabinReady=active&&exitOpen&&distance>=total-.06f&&m.CabinStand>=.99f;
                if(active&&!m.CabinReady&&cabinClock>m.CabinExitAt+3f&&!m.StagingWarningSent)
                {m.StagingWarningSent=true;Plugin.Log.LogWarning("Airdrop staging delayed: squad="+s.Vehicle.persistentID.Id+", soldier="+i+", remaining="+Mathf.Max(0,total-distance).ToString("F2")+"m. Waiting rather than teleporting to exit.");}
                m.Velocity=s.transform.InverseTransformDirection((world-s.transform.TransformPoint(m.Position))/Mathf.Max(dt,.001f));
                m.CarrierLocal=local;
                m.Position=s.transform.InverseTransformPoint(world);
            }
        }
        private void ReleaseMember(Squad s,Aircraft carrier,Vector3 exit,int index,int side)
        {
            var m=Members[index];
            if(RopeMode)
            {
                FastRope.Lane lane;
                if(!TryPinnedRopeLane(carrier,m.ExitLane,out lane)||!RopeStillAligned(carrier))return;
                m.RopeTop=lane.Top.ToGlobalPosition();m.RopeFoot=lane.Foot.ToGlobalPosition();m.CarrierLocal=carrier.transform.InverseTransformPoint(lane.Top);
                m.Position=s.transform.InverseTransformPoint(lane.Top);m.Velocity=s.transform.InverseTransformDirection(Vector3.down*TransportPolicy.FastRopeDescentSpeed);
                m.Phase=FlightPhase.Roping;m.Age=0;m.ExitTime=Time.time;m.CabinReady=false;
                Plugin.Log.LogInfo("Fast rope: squad="+s.Vehicle.persistentID.Id+", member="+index+", lane="+m.ExitLane);
                return;
            }
            if(alternating)
            {
                int count;alternatingJumpCount.TryGetValue(s.CarrierId,out count);
                side=(count&1)==0?-1:1;
                alternatingJumpCount[s.CarrierId]=count+1;
            }
            // Exit from the actual finished ramp-walk pose. Reconstructing a
            // second point from the approximate mesh-edge anchor can snap a
            // passenger vertically or sideways at the exact jump frame.
            bool divided=CompactAirTransport.Vandal(carrier.definition);
            if(divided)side=m.CabinStart.x<0?-1:1;
            var outward=PrimroseCompatibility.Is(carrier.definition)?-carrier.transform.up:Portal==0?-carrier.transform.forward:carrier.transform.right*(divided?side:Portal);
            Vector3 point=carrier.transform.TransformPoint(m.CarrierLocal)+outward*.35f;
            m.Position=s.transform.InverseTransformPoint(point);
            m.CabinYaw=Quaternion.LookRotation(s.transform.InverseTransformDirection(outward)).eulerAngles.y;
            float kick=FileWidth==4?(m.RampFile<2?.90f:2.70f):1.8f;
            // Carry the run through the lip. Forcing a downward kick while a
            // trailing foot is still in the aircraft puts it through the floor.
            m.RampDeparture=Portal==0&&!divided&&!PrimroseCompatibility.Is(carrier.definition);
            m.Velocity=s.transform.InverseTransformDirection(carrier.rb.GetPointVelocity(point)+
                ParaFlight.ExitStride(outward,m.RampDeparture)+outward*ExitFlow.AirForwardKick(dropPatternSeed,index)+
                carrier.transform.right*(side*kick+m.ExitVariation*.8f));
            m.Phase=FlightPhase.Falling;m.Age=0;m.ExitTime=Time.time;m.CabinReady=false;
            Plugin.Log.LogInfo("Staggered exit: squad="+s.Vehicle.persistentID.Id+", member="+index+", side="+side+", velocity="+m.Velocity);
        }
        private static readonly int Mask=PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask;
        private static bool Ground(Vector3 point,out RaycastHit hit)
        {return Physics.Raycast(point+Vector3.up*5,Vector3.down,out hit,15,Mask,QueryTriggerInteraction.Ignore)&&hit.point.y>=Datum.LocalSeaY-.05f&&hit.normal.y>=Mathf.Cos(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad);}
        private void Anchor(Squad s)
        {
            var pos=Origin.ToLocalPosition();s.transform.SetPositionAndRotation(pos,Quaternion.Euler(0,Yaw,0));
            if(s.Vehicle.rb!=null){s.Vehicle.rb.position=pos;s.Vehicle.rb.rotation=s.transform.rotation;}
        }
        internal void Tick(Squad s,float dt)
        {
            Anchor(s);Unit unit;Aircraft carrier=null;
            if(new PersistentID{Id=s.CarrierId}.TryGetUnit(out unit))carrier=unit as Aircraft;
            if(Waiting>0&&Portal==0&&carrier!=null&&!carrier.disabled&&!RopeMode)
            {if(doors==null)doors=Dismount.RampDoors(carrier);Transport.HoldDeploymentDoors(doors);}
            if(Waiting>0&&Portal!=0&&carrier!=null&&!RopeMode)DoorRouting.Open(carrier,Portal);
            long preparation=NavigationProfiling.Begin();StageCabin(s,carrier,dt);bool massChanged=ReleasePair(s,carrier);NavigationProfiling.End("Airborne cabin staging + exit queue",preparation);
            for(int i=0;i<Members.Length;i++)
            {
                var m=Members[i];var soldier=s.Members[i];
                if(soldier.Model.Dead||soldier.Part.hitPoints<=0){if(m.Phase==FlightPhase.Waiting)massChanged=true;if(m.Path!=null)m.Path.Cancelled=true;m.Phase=FlightPhase.Dead;continue;}
                m.Age+=dt;
                if(m.Phase==FlightPhase.Waiting)
                {
                    if(carrier==null||carrier.disabled){Kill(s,i);massChanged=true;continue;}
                    continue; // The carrier owns the release queue.
                }
                else if(m.Phase==FlightPhase.Roping)
                {
                    // The rope endpoint is fixed at release to avoid dragging a
                    // suspended soldier sideways if the aircraft briefly drifts.
                    // A lost carrier causes a real fall, not a formation teleport.
                    if(carrier==null||carrier.disabled)
                    {m.Phase=FlightPhase.Falling;m.Age=0;SquadNet.Dirty=true;continue;}
                    if(Transport.Supported(carrier.definition))
                    {
                        Vector3 grip,tangent;
                        if(PhysicalRopes.Grip(carrier,m.ExitLane,m.Age*TransportPolicy.FastRopeDescentSpeed,out grip,out tangent))
                        {
                            var worldFeet=grip-Vector3.up*1.45f-s.Members[i].Part.transform.forward*.18f;
                            var previousFeet=s.transform.TransformPoint(m.Position);m.Position=s.transform.InverseTransformPoint(worldFeet);m.Velocity=s.transform.InverseTransformDirection((worldFeet-previousFeet)/Mathf.Max(.001f,dt));
                            Vector3 supported;
                            if(WalkSurface.GroundNear(worldFeet,s.Vehicle,carrier,.05f,.30f,.32f,out supported)&&WalkSurface.Free(supported,s.Vehicle,carrier))
                            {m.Position=s.transform.InverseTransformPoint(supported);m.Velocity=Vector3.zero;m.Phase=FlightPhase.Landing;m.Age=0;m.Landed=true;m.LandingPoint=supported.ToGlobalPosition();rallyDirty=true;SquadNet.Dirty=true;}
                            else if(m.Age*TransportPolicy.FastRopeDescentSpeed>=PhysicalRopes.Length-.5f){m.Phase=FlightPhase.Falling;m.Age=0;SquadNet.Dirty=true;}
                        }
                        else {m.Phase=FlightPhase.Falling;m.Age=0;SquadNet.Dirty=true;}
                        continue;
                    }
                    var top=carrier!=null&&!carrier.disabled?carrier.transform.TransformPoint(m.CarrierLocal):m.RopeTop.ToLocalPosition();
                    var foot=m.RopeFoot.ToLocalPosition();
                    if(!m.RopeDriftWarned&&Vector3.Distance(m.RopeTop.ToLocalPosition(),top)>1.5f)
                    {
                        m.RopeDriftWarned=true;
                        Plugin.Log.LogWarning("Fast-rope aircraft moved away from an occupied rope. Soldier will continue descending at the verified original ground point; halt new departures.");
                    }
                    float length=Vector3.Distance(top,foot);
                    if(length<1f){m.Phase=FlightPhase.Falling;m.Age=0;continue;}
                    float down=Mathf.Min(length,m.Age*TransportPolicy.FastRopeDescentSpeed);
                    var world=Vector3.Lerp(top,foot,Mathf.Clamp01(down/length));
                    m.Position=s.transform.InverseTransformPoint(world);
                    m.Velocity=s.transform.InverseTransformDirection((foot-top).normalized*TransportPolicy.FastRopeDescentSpeed);
                    if(down>=length-.03f)
                    {
                        Vector3 supported;
                        if(WalkSurface.GroundNear(foot,s.Vehicle,carrier,.05f,.35f,.35f,out supported)&&WalkSurface.Free(supported,s.Vehicle,carrier))
                        {
                            m.Position=s.transform.InverseTransformPoint(supported);m.Velocity=Vector3.zero;
                            m.Phase=FlightPhase.Landing;m.Age=0;m.Landed=true;
                            m.LandingPoint=supported.ToGlobalPosition();rallyDirty=true;SquadNet.Dirty=true;
                        }
                        else {m.Phase=FlightPhase.Falling;m.Age=0;SquadNet.Dirty=true;}
                    }
                }
                else if(m.Phase==FlightPhase.Falling||m.Phase==FlightPhase.Chute)
                {
                    if(m.Phase==FlightPhase.Falling&&m.Age>=.75f&&
                        ParaFlight.Opens(JumpMode,m.Age,(JumpMode==1||JumpMode==2&&m.Age<ParaFlight.HahoBodyTime)?ParaFlight.OpeningHeight(s,m,carrier):0f))
                    {m.Phase=FlightPhase.Chute;m.Age=0;m.NextGlideProbe=0f;SquadNet.Dirty=true;}
                    var before=s.transform.TransformPoint(m.Position);
                    if(m.Phase==FlightPhase.Chute)
                    {
                        if(JumpMode>0&&!VerticalSpawnDescent)m.Velocity=ParaFlight.Glide(this,s,m,i,dt,carrier);
                        else m.Velocity=ParaFlight.StandardVelocity(m.Velocity,dt,true,TransportPolicy.ChuteSpeed);
                    }
                    else if(m.RampDeparture&&m.Age<=ParaFlight.ExitClearTime)
                        m.Velocity=ParaFlight.StandardVelocity(m.Velocity,dt,false,TransportPolicy.ChuteSpeed);
                    else if(JumpMode>0&&!VerticalSpawnDescent)m.Velocity=ParaFlight.BodyGlide(this,s,m,i,dt);
                    else m.Velocity=ParaFlight.StandardVelocity(m.Velocity,dt,false,TransportPolicy.ChuteSpeed);
                    var motion=s.transform.TransformDirection(m.Velocity*dt);RaycastHit hit;
                    if(FallHit(s,carrier,before,motion,out hit))
                    {
                        if(hit.point.y<Datum.LocalSeaY-.05f||m.Velocity.y< -9||WalkSurface.Owner(hit.collider) is Aircraft)
                        {
                            AIAircraftChecks.RecordLoss(s,i,m,s.transform.TransformDirection(m.Velocity),hit.collider.name);
                            Kill(s,i);continue;
                        }
                        if(hit.normal.y<Mathf.Cos(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad))
                        {
                            // Continue descending/sliding under the canopy instead of
                            // accepting an unwalkable incline as an assembly location.
                            var slide=Vector3.ProjectOnPlane(Vector3.down*TransportPolicy.ChuteSpeed,hit.normal);
                            m.Position=s.transform.InverseTransformPoint(hit.point+hit.normal*.28f+Vector3.up*.02f);
                            m.Velocity=s.transform.InverseTransformDirection(slide);m.Phase=FlightPhase.Chute;m.Age=Mathf.Max(.5f,m.Age);continue;
                        }
                        var foot=hit.point+Vector3.up*.04f;
                        if (JumpMode>0 && !VerticalSpawnDescent && WalkSurface.Owner(hit.collider) is Building)
                        {
                            m.NextGlideProbe=0;
                            var heading=ParaFlight.Horizontal(s.transform.TransformDirection(m.Velocity));
                            m.Position=s.transform.InverseTransformPoint(foot+Vector3.up*.31f);
                            m.Velocity=s.transform.InverseTransformDirection(heading+Vector3.up*.8f);
                            continue;
                        }
                        if(JumpMode>0&&!VerticalSpawnDescent&&!ParaFlight.SlotClear(this,s,i,foot,2.6f,false))
                        {
                            m.HasGlideAim=false;m.NextGlideProbe=0;
                            m.Position=s.transform.InverseTransformPoint(foot+Vector3.up*.45f);
                            var sideways=Quaternion.Euler(0,i%2==0?50f:-50f,0)*m.GlideHeading;
                            m.Velocity=s.transform.InverseTransformDirection(sideways*6f+Vector3.up*.8f);
                            m.GlideHeading=sideways;
                            continue;
                        }
                        if(!WalkSurface.Free(foot,s.Vehicle,carrier))
                        {
                            // Drift away from wall/roof-edge contact under the existing
                            // canopy instead of accepting an obstructed landing capsule.
                            var bias=new Vector3(m.Velocity.x,0,m.Velocity.z);bool found=false;
                            for(int attempt=0;attempt<16;attempt++)
                            {
                                float angle=attempt*45*Mathf.Deg2Rad,radius=attempt<8?.6f:1.2f;Vector3 candidate;
                                if(WalkSurface.Ground(foot+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius),s.Vehicle,carrier,.04f,out candidate)&&WalkSurface.Free(candidate,s.Vehicle,carrier))
                                {bias=candidate-foot;bias.y=0;found=true;break;}
                            }
                            if(!found&&bias.sqrMagnitude<.01f)bias=Vector3.right*(i%2==0?-1:1);
                            var worldVelocity=bias.normalized*1.2f+Vector3.down*TransportPolicy.ChuteSpeed;
                            m.Position=s.transform.InverseTransformPoint(foot+Vector3.up*.1f);m.Velocity=s.transform.InverseTransformDirection(worldVelocity);m.Phase=FlightPhase.Chute;m.Age=Mathf.Max(.5f,m.Age);continue;
                        }
                        m.Position=s.transform.InverseTransformPoint(foot);m.Velocity=Vector3.zero;m.Phase=FlightPhase.Landing;m.Age=0;m.Landed=true;m.LandingPoint=foot.ToGlobalPosition();rallyDirty=true;SquadNet.Dirty=true;
                    }
                    else
                    {
                        m.Position+=m.Velocity*dt;
                        if(s.transform.TransformPoint(m.Position).y<Datum.LocalSeaY+.1f)
                        {
                            AIAircraftChecks.RecordLoss(s,i,m,s.transform.TransformDirection(m.Velocity),"sea");
                            Kill(s,i);
                        }
                    }
                }
                else if(m.Phase==FlightPhase.Landing&&m.Age>=LandingDuration)
                {
                    m.Phase=FlightPhase.Assembling;m.Age=0;SquadNet.Dirty=true;
                    if(s.MemberMotion!=null)MemberNavigation.Reseed(s,i,s.transform.TransformPoint(m.Position));
                }
                else if(CombatReady(i)&&Dismount.OwnsFeet(s,i))
                {
                    if(m.Path!=null)m.Path.Cancelled=true;
                    m.Path=null;m.HasGoal=false;
                    var motion=s.MemberMotion?[i];
                    if(motion!=null)
                    {
                        var local=s.transform.InverseTransformPoint(motion.GlobalWorld.ToLocalPosition());
                        m.Velocity=Vector3.ClampMagnitude((local-m.Position)/Mathf.Max(.001f,dt),8f);
                        m.Position=local;
                    }
                }
            }
            if(massChanged){Transport.UpdateMasses();SquadNet.Dirty=true;}
            if(s.AliveCount==0){Finish(s);return;}
            if(!Gathering&&Members.Any(m=>m.Phase==FlightPhase.Assembling||m.Phase==FlightPhase.Ready))StartGathering(s);
            else if(Gathering&&rallyDirty)StartGathering(s);
            if(!Gathering)return;
            // Keep the cable, touchdown and landing animation barriers. Once
            // everyone has landed the ordinary ground walkers own their feet.
            // No regroup timeout or slot relocation is needed for handoff.
            for(int i=0;i<Members.Length;i++)
                if(Members[i].Phase!=FlightPhase.Dead&&!CombatReady(i)){Assemble(s,dt);return;}
            Finish(s);
        }
        private void Kill(Squad s,int i)
        {Members[i].Phase=FlightPhase.Dead;Members[i].Velocity=Vector3.zero;s.Members[i].Part.hitPoints=0;s.RefreshCasualties(false);SquadNet.Dirty=true;}
        private void StartGathering(Squad s)
        {
            var positions=Members.Select(m=>s.transform.TransformPoint(m.Position)).ToArray();Vector3 center=Vector3.zero;int alive=0;
            for(int i=0;i<Members.Length;i++)if(Members[i].Phase!=FlightPhase.Dead&&(Members[i].Landed||CombatReady(i)))
            {center+=Members[i].Landed?Members[i].LandingPoint.ToLocalPosition():positions[i];alive++;}
            center/=Mathf.Max(1,alive);Vector3 point;
            // Averages of soldiers on different ledges can lie INSIDE the cliff.
            // Anchor the search to the nearest actual supported landing height.
            float supportY=center.y,bestDistance=float.MaxValue;
            for(int i=0;i<Members.Length;i++)if(Members[i].Phase!=FlightPhase.Dead&&Members[i].Landed)
            {
                var land=Members[i].LandingPoint.ToLocalPosition();
                float distance=(new Vector2(land.x-center.x,land.z-center.z)).sqrMagnitude;
                if(distance<bestDistance){bestDistance=distance;supportY=land.y;}
            }
            center.y=supportY;
            bool found=WalkSurface.GroundNear(center,s.Vehicle,null,Plugin.GroundHeight.Value,.65f,.8f,out point)&&WalkSurface.Free(point,s.Vehicle,null);
            for(int attempt=0;!found&&attempt<32;attempt++)
            {
                float angle=attempt*137.5f*Mathf.Deg2Rad,radius=1+attempt*.45f;
                found=WalkSurface.GroundNear(center+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius),s.Vehicle,null,Plugin.GroundHeight.Value,.65f,.8f,out point)&&WalkSurface.Free(point,s.Vehicle,null);
            }
            if(!found)
            {
                // A disconnected cliff is not a reason to teleport soldiers to
                // an invented center. Keep them on their verified landing ledge.
                for(int i=0;i<Members.Length;i++)if(Members[i].Landed&&Members[i].Phase!=FlightPhase.Dead)
                {var land=Members[i].LandingPoint.ToLocalPosition();if(WalkSurface.GroundNear(land,s.Vehicle,null,Plugin.GroundHeight.Value,.4f,.5f,out point)&&WalkSurface.Free(point,s.Vehicle,null)){found=true;break;}}
            }
            if(!found)
            {
                // A new obstruction can invalidate the centroid and every
                // standing capsule. A previously verified touchdown is still
                // a better anchor than leaving a landed squad in the air.
                for(int i=0;i<Members.Length;i++)
                {
                    if(!Members[i].Landed||!CombatReady(i))continue;
                    point=Members[i].LandingPoint.ToLocalPosition();
                    found=true;break;
                }
                if(!found){rallyDirty=false;return;}
            }
            if(separateAssembly)point=AssemblyAreas.Claim(s,point);
            // R122 adaptive centered regroup already existed. Avoid restaging
            // early landers for insignificant changes as additional troops land.
            Vector3 oldCenter=Origin.ToLocalPosition();
            bool stillLanding=Members.Any(m=>m.Phase==FlightPhase.Waiting||m.Phase==FlightPhase.Falling||m.Phase==FlightPhase.Chute||m.Phase==FlightPhase.Roping);
            float centerDelta=Vector2.Distance(new Vector2(oldCenter.x,oldCenter.z),new Vector2(point.x,point.z));
            // Avoid repathing eight soldiers for every new parachute landing.
            // Once all soldiers are down, allow a final center correction.
            if(Gathering&&(centerDelta<(stillLanding?8f:1.25f)||stillLanding&&Time.time<nextCenterRebuildAt))
            {rallyDirty=false;return;}
            nextCenterRebuildAt=Time.time+2f;
            Origin=point.ToGlobalPosition();Anchor(s);
            for(int i=0;i<Members.Length;i++)
            {
                var m=Members[i];m.Position=s.transform.InverseTransformPoint(positions[i]);
                s.Members[i].Part.transform.localPosition=m.Position;
                if(m.Path!=null)m.Path.Cancelled=true;m.Path=null;m.HasGoal=false;m.NoProgress=0;m.LastDistance=float.MaxValue;
                if(m.Phase==FlightPhase.Ready)m.Phase=FlightPhase.Assembling;
            }
            Gathering=true;rallyDirty=false;SquadNet.Dirty=true;
        }

        private void Assemble(Squad s,float dt)
        {
            for(int i=0;i<Members.Length;i++)
            {
                var m=Members[i];if(!CombatReady(i)||Dismount.OwnsFeet(s,i))continue;
                var world=s.transform.TransformPoint(m.Position);
                var goal=world;
                bool directed=Dismount.WalkingOrder(s,i,ref goal);
                if(m.Directed!=directed||directed&&(m.LastOrder-goal.ToGlobalPosition()).sqrMagnitude>6.25f)
                {
                    if(m.Path!=null)m.Path.Cancelled=true;
                    m.Path=null;m.HasGoal=false;m.Directed=directed;m.LastOrder=goal.ToGlobalPosition();
                    m.NoProgress=m.Blocked=0;m.LastDistance=float.MaxValue;m.Phase=FlightPhase.Assembling;
                }
                if(m.Phase==FlightPhase.Ready)continue;
                if(!m.HasGoal)
                {
                    Vector3 grounded;
                    if(!directed)goal=s.transform.TransformPoint(Catalog.Formation(i,s.Members.Length));
                    goal.y=world.y;
                    // A moving aircraft can put the first and last jumper
                    // hundreds of metres apart. Navigate in short, verified
                    // halfway legs instead of asking a 24m path query to
                    // cross the entire landing footprint in one leap.
                    var towards=goal-world;towards.y=0;
                    float far=towards.magnitude;
                    if(far>IntermediateStep+2f)
                    {
                        // Try shorter verified segments if a full intermediate
                        // step crosses a slope break or steep hill.
                        bool intermediateFound=false;
                        for(int divisor=1;divisor<=4;divisor*=2)
                        {
                            float length=Mathf.Min(IntermediateStep/divisor,far*.5f);
                            if(length<1.5f)break;
                            Vector3 halfway=world+towards.normalized*length;
                            if(!FormationSupport(s,world,halfway,out grounded)||
                               !SlotFree(s,i,grounded))continue;
                            m.Goal=s.transform.InverseTransformPoint(grounded);
                            m.HasGoal=true;m.IntermediateGoal=true;intermediateFound=true;
                            break;
                        }
                        if(intermediateFound)continue;
                    }
                    m.IntermediateGoal=false;
                    if(!FormationSupport(s,world,goal,out grounded)||!SlotFree(s,i,grounded))
                    {
                        bool found=false;
                        // Search wider rings rather than collapsing survivors back
                        // into a grenade-sized clump when an ideal slot is blocked.
                        for(int attempt=0;attempt<40;attempt++)
                        {
                            float radius=1.3f+(attempt/8)*1.5f,angle=(attempt%8)*45*Mathf.Deg2Rad;
                            var candidate=goal+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius);
                            if(FormationSupport(s,world,candidate,out grounded)&&SlotFree(s,i,grounded)){found=true;break;}
                        }
                        if(!found){Settle(m,"no safe formation slot",s);continue;}
                    }
                    m.Goal=s.transform.InverseTransformPoint(grounded);m.HasGoal=true;
                }
                var destination=s.transform.TransformPoint(m.Goal);var delta=destination-world;delta.y=0;
                if(delta.magnitude<.3f&&Mathf.Abs(destination.y-world.y)<.56f)
                {
                    if(m.IntermediateGoal)
                    {
                        m.HasGoal=false;m.IntermediateGoal=false;m.NoProgress=0;
                        m.LastDistance=float.MaxValue;
                    }
                    else Settle(m,null,s);
                    continue;
                }
                if(delta.magnitude<m.LastDistance-.08f){m.LastDistance=delta.magnitude;m.NoProgress=0;}else m.NoProgress+=dt;
                if(m.Path!=null)
                {
                    if(!m.Path.Done){m.Velocity=Vector3.zero;m.NoProgress=0;continue;}
                    if(m.Path.Points.Count==0)
                    {
                        if(!NearbyAssembly(s,i,m,world,destination))
                            Settle(m,"no connected formation path (will retry if distant)",s);
                        continue;
                    }
                    while(m.PathIndex<m.Path.Points.Count&&Vector2.Distance(new Vector2(world.x,world.z),new Vector2(m.Path.Points[m.PathIndex].ToLocalPosition().x,m.Path.Points[m.PathIndex].ToLocalPosition().z))<.3f)m.PathIndex++;
                    if(m.PathIndex>=m.Path.Points.Count)
                    {
                        if(!m.Path.ReachedGoal&&NearbyAssembly(s,i,m,world,destination))continue;
                        Settle(m,m.Path.ReachedGoal?null:"nearest reachable formation position",s);
                        continue;
                    }
                    delta=m.Path.Points[m.PathIndex].ToLocalPosition()-world;delta.y=0;
                }
                Vector3 next;
                if(WalkSurface.Step(world,world+delta.normalized*Mathf.Min(DeploymentTempo.Walking*dt,delta.magnitude),s.Vehicle,null,.04f,out next))
                {
                    var local=s.transform.InverseTransformPoint(next);
                    m.Velocity=(local-m.Position)/Mathf.Max(dt,.001f);m.Position=local;m.Blocked=0;
                    // If a player takes over this walker between two render
                    // frames, use the same feet as the host's flight state.
                    var motion=s.MemberMotion?[i];
                    if(motion!=null)
                    {
                        motion.PreviousGlobalWorld=motion.GlobalWorld;
                        motion.World=next;motion.GlobalWorld=next.ToGlobalPosition();
                        motion.LastStep=motion.LastMoved=Time.time;
                    }
                }
                else{m.Velocity=Vector3.zero;m.Blocked+=dt;}
                if((m.Blocked>.2f||m.NoProgress>1.5f)&&m.Path==null)
                {m.Path=LocalPaths.Request(s.Vehicle,world,destination,16,.04f);m.PathIndex=0;m.Attempts++;m.NoProgress=0;}
                if(m.Blocked>2||m.NoProgress>6)Settle(m,"formation movement blocked; holding safe landed position",s);
            }

        }
        // Find the level the jumper is standing on. A tall ray picking the
        // highest hit put the formation on shed roofs above an open apron.
        // Leave lateral detours to LocalPaths, even if a wall is in the way.
        private static bool FormationSupport(Squad squad,Vector3 foot,Vector3 guess,out Vector3 support)
        {
            float run=new Vector2(guess.x-foot.x,guess.z-foot.z).magnitude;
            float range=.55f+Mathf.Tan(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad)*run;
            guess.y=foot.y;
            return WalkSurface.GroundNear(guess,squad.Vehicle,null,.04f,Mathf.Min(4,range),
                Mathf.Min(8,range),out support);
        }
        // Only after a real path search exhausts its alternatives. Try a
        // neighbouring slot on the same connected surface, walk it normally,
        // and never mark a character on another floor as having arrived.
        private bool NearbyAssembly(Squad s,int index,FlightMember m,Vector3 world,Vector3 requested)
        {
            if(m.Attempts>1||m.IntermediateGoal)return false;
            var delta=requested-world;delta.y=0f;
            if(delta.sqrMagnitude>16f*16f)return false;
            for(int ring=0;ring<3;ring++)
            for(int side=0;side<8;side++)
            {
                float angle=side*45f*Mathf.Deg2Rad;
                var guess=requested+new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle))*(1.15f+ring*1.35f);
                if(!FormationSupport(s,world,guess,out var floor)||!SlotFree(s,index,floor)||
                    !WalkSurface.Step(world,floor,s.Vehicle,null,.04f,out var end)||
                    Mathf.Abs(end.y-floor.y)>.2f)continue;
                m.Goal=s.transform.InverseTransformPoint(end);
                m.Path=null;m.PathIndex=0;m.Blocked=0;m.NoProgress=0;
                m.LastDistance=float.MaxValue;
                return true;
            }
            return false;
        }
        private bool SlotFree(Squad s,int index,Vector3 point)
        {
            if(!WalkSurface.Free(point,s.Vehicle,null))return false;
            // LocalPaths validates connectivity and detours. A straight-line
            // ground check here rejected every candidate behind an obstacle
            // before the pathfinder ever had a chance to route around it.
            for(int i=0;i<Members.Length;i++)
            {
                if(i==index||Members[i].Phase==FlightPhase.Dead)continue;
                var other=Members[i];if(!other.HasGoal&&other.Phase!=FlightPhase.Ready)continue;
                var pos=s.transform.TransformPoint(other.HasGoal?other.Goal:other.Position);var delta=pos-point;
                float minimum=Catalog.MinimumAssemblySeparation;
                if(Mathf.Abs(delta.y)<1&&delta.x*delta.x+delta.z*delta.z<minimum*minimum)return false;
            }
            return true;
        }
        private static void Settle(FlightMember member,string reason,Squad squad)
        {
            if(member.Path!=null)member.Path.Cancelled=true;member.Path=null;member.Velocity=Vector3.zero;member.Phase=FlightPhase.Ready;member.Age=0;SquadNet.Dirty=true;
            if(reason!=null)Plugin.Log.LogWarning(squad.Spec.Name+": "+reason+"; no teleport used.");
        }
        // For waiting troops the smoothing frame is aircraft-local. For freefall
        // it is the squad-root frame. Reset on phase changes to avoid mixing frames.
        private Vector3 SmoothPose(int index,FlightPhase phase,Vector3 target,float dt,bool client)
        {
            if(!client)return target;
            if(smoothPositions==null||smoothPositions.Length!=Members.Length)
            {
                smoothPositions=new Vector3[Members.Length];smoothVelocities=new Vector3[Members.Length];
                smoothPhases=new FlightPhase[Members.Length];smoothInitialized=new bool[Members.Length];
            }
            bool opening=smoothPhases[index]==FlightPhase.Falling&&phase==FlightPhase.Chute;
            if(!smoothInitialized[index]||smoothPhases[index]!=phase&&!opening||
                (smoothPositions[index]-target).sqrMagnitude>400f)
            {
                smoothInitialized[index]=true;smoothPositions[index]=target;
                smoothVelocities[index]=Vector3.zero;smoothPhases[index]=phase;
                return target;
            }
            smoothPhases[index]=phase;
            smoothPositions[index]=Vector3.SmoothDamp(smoothPositions[index],target,
                ref smoothVelocities[index],phase==FlightPhase.Waiting?.075f:.055f,
                Mathf.Infinity,Mathf.Max(0,dt));
            return smoothPositions[index];
        }
        internal void Render(Squad s)
        {
            Anchor(s);
            if(s.Server&&doors!=null&&Portal==0&&(Waiting>0||RopeMode&&Roping>0))Transport.HoldDeploymentDoors(doors);
            Unit carrierUnit;Aircraft carrier=null;
            if(new PersistentID{Id=s.CarrierId}.TryGetUnit(out carrierUnit))carrier=carrierUnit as Aircraft;
            if(RopeMode)RenderRopes(carrier);
            for(int i=0;i<Members.Length;i++)
            {
                var m=Members[i];var soldier=s.Members[i];bool visible=m.Phase!=FlightPhase.Dead&&!soldier.Model.Dead;
                // Late-joining clients may receive a squad before the carrier.
                // Never show its waiting passengers at their stale squad-local
                // positions in empty sky until the aircraft reference resolves.
                bool cabinVisible=!(m.Phase==FlightPhase.Waiting&&(carrier==null||carrier.disabled||PrimroseCompatibility.Is(carrier.definition)));
                Dismount.Visibility(soldier,visible&&cabinVisible);
                soldier.Hitbox.enabled=visible&&m.Phase!=FlightPhase.Waiting&&m.Phase!=FlightPhase.Roping;
                if (!visible)
                {
                    if (canopies.TryGetValue(i,out var deadView) && deadView!=null) DestroyCanopy(i,deadView);
                    continue;
                }
                Vector3 pos;
                if(m.Phase==FlightPhase.Waiting&&carrier!=null&&!carrier.disabled)
                {
                    // This is the crucial moving-airframe fix: do not use 10Hz
                    // world-position snapshots for seated/walking passengers.
                    var cabinPose=SmoothPose(i,m.Phase,m.CarrierLocal,Time.deltaTime,!s.Server);
                    if(s.Server&&m.CabinDisplayWeight>0f)
                    {
                        float remaining=1f-Mathf.Clamp01((Time.time-m.CabinDisplayTick)/Time.fixedDeltaTime);
                        cabinPose=Vector3.LerpUnclamped(cabinPose,m.CabinDisplayFrom,remaining*m.CabinDisplayWeight);
                    }
                    pos=s.transform.InverseTransformPoint(carrier.transform.TransformPoint(cabinPose));
                    if(!RopeMode&&cabinVisible)
                    {
                        if(jumpViews==null||jumpViews.Length!=Members.Length)jumpViews=new JumpMotion[Members.Length];
                        (jumpViews[i]??(jumpViews[i]=new JumpMotion())).RememberDeck(cabinPose,carrier.transform,
                            Portal==0&&m.CabinStand>.99f&&(s.Server?m.OnRampSurface:!CompactAirTransport.Vandal(carrier.definition)),
                            m.AtRampHinge?rampSupport:null);
                    }
                }
                else
                {
                    var target=m.Position;
                    if(!s.Server&&(m.Phase==FlightPhase.Falling||m.Phase==FlightPhase.Chute||m.Phase==FlightPhase.Assembling))
                        target+=m.Velocity*Mathf.Min(.15f,Mathf.Max(0,Time.time-ReceivedAt));
                    pos=SmoothPose(i,m.Phase,target,Time.deltaTime,!s.Server);
                }
                // Render from this frame's rebased cable on hosts and clients.
                // Keep the visual feet and hand IK in the same scene coordinates.
                if(m.Phase==FlightPhase.Roping&&PhysicalRopes.MemberGrip(s,i,out var grip,out _))
                    pos=s.transform.InverseTransformPoint(grip-Vector3.up*1.45f-soldier.Part.transform.forward*.18f);
                if(!s.Server&&(m.Phase==FlightPhase.Assembling||m.Phase==FlightPhase.Ready||m.Phase==FlightPhase.Landing))
                {
                    // Network smoothing must not interpolate boots below their
                    // authoritative supported height. No extra frame-time rays.
                    var presented=s.transform.TransformPoint(pos);var actual=s.transform.TransformPoint(m.Position);
                    if(presented.y<actual.y)presented.y=actual.y;pos=s.transform.InverseTransformPoint(presented);
                }
                soldier.Part.transform.localPosition=pos;
                var flat=m.Velocity;flat.y=0;
                bool inAir=m.Phase==FlightPhase.Falling||m.Phase==FlightPhase.Chute;
                if(inAir)
                {
                    if(jumpViews==null||jumpViews.Length!=Members.Length)jumpViews=new JumpMotion[Members.Length];
                    var jump=jumpViews[i]??(jumpViews[i]=new JumpMotion());
                    jump.Present(m,soldier.Part.transform,JumpMode,s.Server,ReceivedAt,
                        carrier!=null&&!RopeMode&&!VerticalSpawnDescent&&!PrimroseCompatibility.Is(carrier.definition),i,CanopyFor(i),
                        carrier?carrier.transform:null,Portal==0&&carrier&&!CompactAirTransport.Vandal(carrier.definition));
                }
                else if(m.Phase==FlightPhase.Waiting&&cabinVisible)
                {
                    // Keep the seat and boots aligned with a banking deck.
                    // Clients still receive the same squad-relative yaw field.
                    float localYaw=s.Server?m.CabinHeading:
                        (Quaternion.Inverse(carrier.transform.rotation)*s.transform.rotation*Quaternion.Euler(0,m.CabinYaw,0)).eulerAngles.y;
                    var target=carrier.transform.rotation*Quaternion.Euler(0,localYaw,0);
                    soldier.Part.transform.rotation=Quaternion.RotateTowards(soldier.Part.transform.rotation,target,240f*Time.deltaTime);
                }
                else if(m.Phase==FlightPhase.Roping)soldier.Part.transform.localRotation=Quaternion.RotateTowards(soldier.Part.transform.localRotation,Quaternion.Euler(0,m.CabinYaw,0),160*Time.deltaTime);
                else if(flat.sqrMagnitude>.01f)soldier.Part.transform.localRotation=Quaternion.RotateTowards(soldier.Part.transform.localRotation,Quaternion.LookRotation(flat),180*Time.deltaTime);
                bool ready=CombatReady(i);if(!ready)CombatSafety.ReleaseTrigger(soldier.Weapon);
                soldier.Weapon.enabled=ready;soldier.Turret.SetStowed(!ready);
                bool chute=m.Phase==FlightPhase.Chute;
                if (chute && !canopies.ContainsKey(i))
                {
                    var fabric=JumpMode>0 ? RamAirCanopy.Create(soldier.Part.transform) :
                        NativeCanopy.Create(soldier.Part.transform);
                    canopies[i]=fabric==null ? null : fabric.AddComponent<CanopyPresentation>();
                }
                canopies.TryGetValue(i,out var canopy);
                if (canopy!=null)
                {
                    var velocity=s.transform.TransformDirection(m.Velocity);
                    if (chute) canopy.Bank(velocity,jumpViews[i].Age,jumpViews[i].Interpolation);
                    else if (m.Phase==FlightPhase.Landing || m.Phase==FlightPhase.Assembling || m.Phase==FlightPhase.Ready)
                    {
                        canopy.Release();
                        canopies.Remove(i);
                    }
                    else DestroyCanopy(i,canopy);
                }
                soldier.Model.Chute.SetActive(chute&&canopy==null);
            }
            s.UpdateExposure();
        }
        internal CanopyPresentation CanopyFor(int index)
        {
            canopies.TryGetValue(index,out var view);
            return view;
        }

        private void DestroyCanopy(int index,CanopyPresentation view)
        {
            canopies.Remove(index);
            UnityEngine.Object.Destroy(view.gameObject);
        }

        private void RenderRopes(Aircraft carrier)
        {
            if(carrier!=null&&Transport.Supported(carrier.definition)){if(Waiting>0||Roping>0)PhysicalRopes.Ensure(carrier);return;}
            if(carrier==null||carrier.disabled)return;
            var lead=Squad.Live.Where(s=>s!=null&&s.CarrierId==carrier.persistentID.Id&&s.Flight!=null&&s.Flight.RopeMode&&(s.Flight.Waiting>0||s.Flight.Roping>0)).OrderBy(s=>s.Flight.Started).ThenBy(s=>s.Vehicle.persistentID.Id).FirstOrDefault();
            if(lead!=null&&lead.Flight!=this){foreach(var view in ropeViews.Values)if(view!=null)view.enabled=false;return;}
            if(Transport.Supported(carrier.definition)&&(Waiting>0||Roping>0))IbisDoors.Hold(carrier);
            if(ropeDeploySeconds<=0)ropeDeploySeconds=FastRope.DeploymentSeconds(carrier);
            if(cableMaterial==null)
            {
                var shader=Shader.Find("Sprites/Default")??Shader.Find("Unlit/Color");
                if(shader!=null)
                {cableMaterial=new Material(shader);cableMaterial.color=Color.white;
                    var braid=new Texture2D(16,32,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};
                    var pixels=new Color[16*32];for(int y=0;y<32;y++)for(int x=0;x<16;x++){float twist=.5f+.5f*Mathf.Cos((x/16f+y/8f)*Mathf.PI*2);pixels[y*16+x]=Color.Lerp(new Color(.20f,.18f,.13f),new Color(.62f,.56f,.39f),twist);}braid.SetPixels(pixels);braid.Apply();cableMaterial.mainTexture=braid;}
            }
            for(int side=-1;side<=1;side+=2)
            {
                FastRope.Lane lane;
                if(!TryPinnedRopeLane(carrier,side,out lane))continue;
                LineRenderer line;
                if(!ropeViews.TryGetValue(side,out line)||line==null)
                {
                    var go=new GameObject("Deployed infantry fast rope "+side);
                    line=go.AddComponent<LineRenderer>();line.useWorldSpace=true;
                    line.positionCount=25;line.startWidth=.046f;line.endWidth=.040f;line.textureMode=LineTextureMode.Tile;
                    line.numCapVertices=4;line.numCornerVertices=2;
                    if(cableMaterial!=null)line.sharedMaterial=cableMaterial;
                    line.startColor=line.endColor=new Color(.38f,.37f,.33f,1f);
                    ropeViews[side]=line;
                }
                var top=carrier.transform.TransformPoint(ropeLocalTops[side])+carrier.transform.up*1.55f;
                float height=Mathf.Max(.01f,top.y-lane.Foot.y);
                float age=Mathf.Max(0f,Time.time-Started);
                float fall=Mathf.Min(height,.5f*9.81f*age*age);
                Vector3 end=Vector3.Lerp(top,lane.Foot,Mathf.Clamp01(fall/height));
                // Slight bow in the cable, not a swinging laser line.
                for(int index=0;index<25;index++)
                {
                    float t=index/24f;
                    Vector3 pos=Vector3.Lerp(top,end,t);
                    pos+=carrier.transform.forward*((.05f+.025f*Mathf.Sin(Time.time*1.7f))*Mathf.Sin(t*Mathf.PI));
                    line.SetPosition(index,pos);
                }
                line.enabled=true;
            }
        }
        internal void Clean()
        {
            foreach(var view in canopies.Values)if(view!=null)UnityEngine.Object.Destroy(view.gameObject);canopies.Clear();
            foreach(var view in ropeViews.Values)if(view!=null)UnityEngine.Object.Destroy(view.gameObject);ropeViews.Clear();
            foreach(var member in Members)if(member.Path!=null)member.Path.Cancelled=true;
            if(owner!=null)
            {
                ulong stream=((ulong)owner.CarrierId<<3)|(uint)DoorRouting.Bit(Portal);
                PendingPartner pending;
                if(pendingPartners.TryGetValue(stream,out pending)&&pending.Flight==this)
                    pendingPartners.Remove(stream);
                List<AirDrop> queue;
                if(releaseQueues.TryGetValue(owner.CarrierId,out queue))
                {
                    queue.Remove(this);
                    if(queue.Count==0)
                    {
                        releaseQueues.Remove(owner.CarrierId);
                        foreach(var key in lastWaveStarted.Keys.Where(k=>(k>>3)==owner.CarrierId).ToArray())lastWaveStarted.Remove(key);
                        pendingPartners.Remove(stream);
                        alternatingJumpCount.Remove(owner.CarrierId);
                    }
                }
            }
        }
        private void Finish(Squad s)
        {
            Clean();
            for(int i=0;i<s.Members.Length;i++)s.Members[i].Part.transform.localPosition=Members[i].Position;
            var feet=Array.ConvertAll(s.Members,m=>m.Part.transform.position);var facing=Array.ConvertAll(s.Members,m=>m.Part.transform.rotation);
            s.Flight=null;s.SetMode(SquadMode.Ground,0,0);Cabin.PreserveWorldPoses(s,feet,facing);MemberNavigation.Reset(s);s.RefreshCasualties();
            MemberNavigation.AfterExit(s,airborne:true);
            // A completed airborne deployment is also a valid CSAR fallback rally.
            AssemblyAreas.Remember(s,s.transform.position);SquadNet.Dirty=true;
        }
    }
    internal static class NativeCanopy
    {
        internal static int NativeInstances;
        internal static GameObject Create(Transform body)
        {
            ModelAssets.Init();
            var go=new GameObject("Infantry round canopy");
            go.transform.SetParent(body,false);go.transform.localPosition=Vector3.up*5.9f;
            ModelAssets.MeshObject("Round fabric",go.transform,Vector3.zero,ChuteTextiles.Round).sharedMaterial=ChuteTextiles.Fabric;
            go.AddComponent<RoundCanopySuspension>().Initialize(body);
            NativeInstances++;return go;
        }
    }
}
