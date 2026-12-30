using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class Embark
    {
        internal Vector3[] Positions;
        internal bool GroundCarrier;
        internal Vector3[] ReturnPositions; // Safe ground positions captured before pickup began.
        internal float[] Yaws;
        internal byte[] Phases; // 0 direct rear approach, 1 doorway, 2 ramp, 3 aisle, 4 seated, 5 seat, 6 flank, 7 aft flank
        internal float Started,ReceivedAt;
        // Only a presentation buffer on remote peers. The transport remains
        // host-driven, with no speed or config writes on the passenger client.
        private Vector3[] displayFrom;
        private float displaySpan,refreshDoors;
        internal void AdoptBoardingPose(Squad s,Embark previous)
        {
            if(s==null||s.Server||Positions==null||s.Members==null)return;
            bool reuse=previous!=null&&previous.GroundCarrier==GroundCarrier&&
                previous.Positions!=null&&previous.Positions.Length==Positions.Length;
            displayFrom=reuse&&previous.displayFrom!=null?previous.displayFrom:new Vector3[Positions.Length];
            refreshDoors=reuse?previous.refreshDoors:0;
            // Blend from what is on screen. Several reliable deltas can arrive
            // in the same frame after a hitch. Never replay a queue of old poses.
            float interval=reuse?ReceivedAt-previous.ReceivedAt:.09f;
            displaySpan=Mathf.Clamp(interval,.035f,.14f);
            bool measured=Frame(out var center,out var rotation);
            var inverse=Quaternion.Inverse(rotation);
            for(int i=0;i<Positions.Length;i++)
            {
                var member=s.Members[i];
                var start=member?.Part==null?Positions[i]:measured?
                    inverse*(member.Part.transform.position-center):member.Part.transform.localPosition;
                if(!reuse&&(start-Positions[i]).sqrMagnitude>16f)start=Positions[i];
                displayFrom[i]=start;
            }
        }
        // Aircraft-wide seat indices remain unique even when two squads board
        // in the same pickup batch. Never derive queue positions from the
        // squad-local soldier rank: that put two squads on top of each other.
        internal int[] AssignedSeats;internal int[] Portals;
        // Aircraft-wide lane identifiers are separate from seat numbers.
        // They DO NOT determine physical wait positions or entry order.
        internal int[] QueueSlots; // Lane identity only; never a mandatory physical queue.
        internal int[] ApproachSides; // Side chosen for a front/side approach around the aircraft.
        private sealed class RampReservation
        {
            internal Squad Squad;
            internal int MemberIndex;
        }
        private static readonly Dictionary<uint,Dictionary<int,RampReservation>> rampReservations=
            new Dictionary<uint,Dictionary<int,RampReservation>>();
        private sealed class ContactPair { internal Collider A,B;internal Embark First,Second; }
        private static readonly List<ContactPair> boardingContacts=new List<ContactPair>();
        internal static void ResetTraffic(){foreach(var p in boardingContacts)if(p.A!=null&&p.B!=null)Physics.IgnoreCollision(p.A,p.B,false);boardingContacts.Clear();rampReservations.Clear();}
        private void IgnoreBoardingContacts(Squad own,Aircraft carrier)
        {
            // Keep hitboxes available to native projectiles. Only physical
            // passenger/passenger contacts during this pickup are ignored.
            foreach(var other in Squad.Live)
                if(other!=null&&other!=own&&other.Mode==SquadMode.Boarding&&other.CarrierId==carrier.persistentID.Id&&other.Boarding!=null)
                    foreach(var a in own.Members)foreach(var b in other.Members)
                        if(a.Hitbox!=null&&b.Hitbox!=null&&!Physics.GetIgnoreCollision(a.Hitbox,b.Hitbox))
                        {Physics.IgnoreCollision(a.Hitbox,b.Hitbox,true);boardingContacts.Add(new ContactPair{A=a.Hitbox,B=b.Hitbox,First=this,Second=other.Boarding});}
        }
        private LocalPaths.Query[] paths;
        private int[] pathIndices;
        private float[] blocked;
        private float[] groundOffsets;
        private WalkerClearance[] escapes;
        private float[] retryAt,noProgress;
        private GlobalPosition[] progress;
        private byte[] failures;
        // Host only. Once over the threshold each walker follows a path
        // fixed to the cabin, including the last turn into their own row.
        private struct SeatApproach
        {
            internal Cabin.WalkRoute Route;
            internal Quaternion SeatRotation;
            internal float Remaining;
            internal bool Assigned;
        }
        private SeatApproach[] seatApproaches;
        private float nextBlockedDiagnostic;
        private static readonly float[] avoidTurns={55f,-55f,90f,-90f,135f,-135f,180f};
        internal int InsideCount(Squad s){return Enumerable.Range(0,Phases.Length).Count(i=>!FieldOperators.Detached(s.Members[i])&&Phases[i]>=2&&Phases[i]<=5&&!s.Members[i].Model.Dead&&s.Members[i].Part.hitPoints>0);}
        internal static bool Begin(Squad s,Aircraft carrier)
        {
            Vector3 entry,exit;
            if(s==null||!s.Server||s.Mode!=SquadMode.Ground||!Transport.GroundSafe(carrier)||!Dismount.TryAnchors(carrier,out entry,out exit))return false;
            if(!CompactAirTransport.Usable(carrier,s.Spec))return false;
            if(KarTransport.Is(carrier.definition)&&!KarTransport.CanCarry(s.Spec))return false;
            if(FieldCabin.BlocksTroopRamp(carrier))return false;
            if(Squad.Live.Any(other=>other!=s&&other.CarrierId==carrier.persistentID.Id&&other.Mode==SquadMode.Deploying&&!other.Deployment.AirframeClear))return false;
            if(Motorbikes.Is(s.Spec)&&(!Motorbikes.RampAvailable(carrier)||(DoorRouting.Mask(carrier,DoorOperation.Pickup)&1)==0))return false;
            if(Transport.SeatsUsed(carrier)+s.AliveCount*Motorbikes.Stride(s.Spec)>CargoBayOccupancy.MaxInfantry(carrier,CargoBayOccupancy.ForLoadout(carrier)))return false;
            UrbanShelter.Exit(s);
            if(s.Passage!=null||s.ExitBlocked)
            {
                // Leave through the same wall first. Recheck seats, authority,
                // aircraft motion and door availability at the actual pickup.
                if(s.AfterShelterPickup!=null&&s.AfterShelterPickup!=carrier)return false;
                s.AfterShelterPickup=carrier;
                return true;
            }
            bool useAll=!Motorbikes.Is(s.Spec)&&DoorRouting.Mask(carrier,DoorOperation.Pickup)==7;
            int balanced=useAll?DoorAssignments.Pickup(carrier,s):99;
            if(useAll&&balanced==99)return false;
            var selected=s.Members.Select(m=>m.Model.Dead||m.Part.hitPoints<=0?0:
                Motorbikes.Is(s.Spec)?0:useAll?balanced:DoorRouting.Nearest(carrier,DoorOperation.Pickup,m.Part.transform.position)).ToArray();
            if(selected.Any(p=>p==99))return false;
            s.RememberHold();var b=new Embark{Started=Time.time,Positions=s.Members.Select(m=>m.Part.transform.localPosition).ToArray(),ReturnPositions=s.Members.Select(m=>m.Part.transform.position).ToArray(),Yaws=s.Members.Select(m=>m.Part.transform.localEulerAngles.y).ToArray(),Phases=new byte[s.Members.Length],
                paths=new LocalPaths.Query[s.Members.Length],pathIndices=new int[s.Members.Length],blocked=new float[s.Members.Length],groundOffsets=new float[s.Members.Length]};
            int count=s.Members.Length;
            b.escapes=new WalkerClearance[count];
            b.failures=new byte[count];
            b.noProgress=new float[count];b.progress=new GlobalPosition[count];b.retryAt=new float[count];
            int seat=Transport.ReturnSeat(carrier,s);if(seat<0)return false;
            b.Portals=selected;
            b.AssignedSeats=new int[s.Members.Length];
            b.QueueSlots=new int[s.Members.Length];
            b.ApproachSides=new int[s.Members.Length];
            for(int i=0;i<s.Members.Length;i++)
            {
                Vector3 floor,foot=s.Members[i].Part.transform.position;
                b.progress[i]=foot.ToGlobalPosition();
                b.noProgress[i]=Time.time;
                // Aircraft seats are relative to the cabin. Walking feet are
                // relative to their own ground, never the squad proxy height.
                b.groundOffsets[i]=.04f;
                if(WalkSurface.GroundNear(foot,s.Vehicle,carrier,.04f,.55f,.55f,out floor)&&WalkSurface.Free(floor,s.Vehicle,carrier))
                    b.Positions[i]=s.transform.InverseTransformPoint(floor);
                else if(WalkSurface.RecoverTerrainHeight(foot,s.Vehicle,carrier,.04f,out floor))
                    b.Positions[i]=s.transform.InverseTransformPoint(floor);
            }
            int queueStart=0;
            foreach(var other in Squad.Live)
                if(other!=null&&other!=s&&other.Mode==SquadMode.Boarding&&
                   other.CarrierId==carrier.persistentID.Id&&other.Boarding!=null&&
                   other.Boarding.QueueSlots!=null)
                    foreach(int slot in other.Boarding.QueueSlots)
                        if(slot>=queueStart)queueStart=slot+1;
            int rank=0,alive=s.AliveCount;
            for(int i=0;i<s.Members.Length;i++)
            {
                b.AssignedSeats[i]=-1;b.QueueSlots[i]=-1;
                if(s.Members[i].Model.Dead||s.Members[i].Part.hitPoints<=0)continue;
                b.AssignedSeats[i]=Motorbikes.Slot(s.Spec,seat,alive-1-rank);
                if(CompactAirTransport.Vandal(carrier.definition))
                {
                    int side=Cabin.Seat(carrier,b.AssignedSeats[i]).x<0?-1:1;
                    if(!DoorRouting.Geometry(carrier,side,true,out _,out _,out _,s.Vehicle))return false;
                    b.Portals[i]=side; // A centre bulkhead separates the two seating rows.
                }
                b.QueueSlots[i]=queueStart+alive-1-rank;
                // Preserve the soldier's existing position. Only route via the
                // flank when the direct approach would cut through the fuselage.
                var local=carrier.transform.InverseTransformPoint(s.Members[i].Part.transform.position);
                int lanes=Transport.IsIbis(carrier.definition)?2:4;
                int nearest=0;float cost=float.MaxValue;
                for(int lane=0;lane<lanes;lane++){float x=(lane%2==0?-1:1)*(.36f+(lanes==4?(lane/2)*.6f:0));float candidate=Mathf.Abs(local.x-x);if(candidate<cost){cost=candidate;nearest=lane;}}
                b.QueueSlots[i]=((queueStart+alive-1-rank)/lanes)*lanes+nearest;
                b.ApproachSides[i]=Mathf.Abs(local.x)>.25f?(local.x<0?-1:1):
                    ((b.QueueSlots[i]&1)==0?-1:1);
                rank++;
            }
            s.Boarding=b;s.SetMode(SquadMode.Boarding,carrier.persistentID.Id,seat);s.ProtectFrom(carrier);b.IgnoreBoardingContacts(s,carrier);foreach(int portal in b.Portals.Distinct())DoorRouting.Open(carrier,portal);return true;
        }
        internal void Clean()
        {
            for(int i=boardingContacts.Count-1;i>=0;i--){var p=boardingContacts[i];if(p.First!=this&&p.Second!=this)continue;if(p.A!=null&&p.B!=null)Physics.IgnoreCollision(p.A,p.B,false);boardingContacts.RemoveAt(i);}
            if(paths!=null)foreach(var path in paths)if(path!=null)path.Cancelled=true;
            // Release any reservation held by this boarding operation, including
            // aborted pickups and killed soldiers; stale locks must not block
            // another squad or a later pickup on the same airframe.
            foreach(var lanes in rampReservations.Values)
                foreach(var lane in lanes.Where(pair=>pair.Value==null||pair.Value.Squad==null||
                    pair.Value.Squad.Boarding==this).Select(pair=>pair.Key).ToArray())
                    lanes.Remove(lane);
        }
        private static bool ReservationActive(RampReservation owner,Aircraft carrier,Vector3 innerDoor,Vector3 outerDoor)
        {
            if(owner==null||owner.Squad==null||owner.Squad.Boarding==null||
                owner.Squad.Mode!=SquadMode.Boarding||owner.Squad.CarrierId!=carrier.persistentID.Id)
                return false;
            var b=owner.Squad.Boarding;int index=owner.MemberIndex;
            if(index<0||index>=b.Phases.Length||owner.Squad.Members[index].Model.Dead||
                owner.Squad.Members[index].Part.hitPoints<=0)return false;
            byte phase=b.Phases[index];
            Vector3 foot=owner.Squad.transform.TransformPoint(b.Positions[index]);
            // A lane is owned from the OUTER ramp through the inner door,
            // not only inside the cabin. The old narrow radius released lanes
            // while their owners were still on the ramp itself.
            if(phase==1)return true; // Protect the entire ramp approach once admitted.
            if(phase==2)return Vector3.Dot(foot-outerDoor,(innerDoor-outerDoor).normalized)<.85f;
            if(phase==3)return false;
            return false;
        }
        // Coordination exists only for two or more simultaneously boarding
        // squads. It is not a queue. The first passenger physically reaching
        // a narrow ramp lane may use it; unrelated rear approaches proceed.
        private static bool CanUseRamp(Squad squad,int index,Aircraft carrier,Vector3 innerDoor,Vector3 outerDoor,int laneIndex,int portal)
        {
            uint id=carrier.persistentID.Id;
            // Within a single squad, normal proximity avoidance is enough.
            // Never force a single squad to form a line behind the ramp.
            bool otherSquad=false;
            foreach(var other in Squad.Live)
                if(other!=null&&other!=squad&&other.Mode==SquadMode.Boarding&&
                    other.CarrierId==id&&other.Boarding!=null){otherSquad=true;break;}
            if(!otherSquad&&portal==0)return true;
            Dictionary<int,RampReservation> lanes;
            if(!rampReservations.TryGetValue(id,out lanes))
                rampReservations[id]=lanes=new Dictionary<int,RampReservation>();
            RampReservation holder;
            if(lanes.TryGetValue(laneIndex,out holder)&&ReservationActive(holder,carrier,innerDoor,outerDoor))
            {
                byte phase=holder.Squad.Boarding.Phases[holder.MemberIndex];
                if(phase==2||phase==3)return holder.Squad==squad&&holder.MemberIndex==index;
            }
            // Admit the person physically nearest THIS entrance, not whichever
            // squad happened to update first. Reserving for someone behind the
            // crowd prevented the passenger in front from ever clearing it.
            Squad nearest=null;int nearestIndex=-1;float best=float.MaxValue;
            int laneCount=portal==0?(Transport.IsIbis(carrier.definition)?2:4):1;
            foreach(var candidate in Squad.Live)
            {
                if(candidate==null||candidate.Mode!=SquadMode.Boarding||candidate.CarrierId!=id||candidate.Boarding==null)continue;
                var boarding=candidate.Boarding;
                for(int i=0;i<candidate.Members.Length;i++)
                {
                    if(boarding.Independent(i)||boarding.Phases[i]!=1||(boarding.Portals==null?0:boarding.Portals[i])!=portal||boarding.QueueSlots[i]%laneCount!=laneIndex%10||
                       candidate.Members[i].Model.Dead||candidate.Members[i].Part.hitPoints<=0)continue;
                    float distance=(candidate.transform.TransformPoint(boarding.Positions[i])-outerDoor).sqrMagnitude;
                    if(distance<best-.001f||Mathf.Abs(distance-best)<.001f&&
                       (nearest==null||candidate.Vehicle.persistentID.Id<nearest.Vehicle.persistentID.Id||
                        candidate==nearest&&i<nearestIndex))
                    {nearest=candidate;nearestIndex=i;best=distance;}
                }
            }
            if(nearest==null){lanes.Remove(laneIndex);return false;}
            lanes[laneIndex]=new RampReservation{Squad=nearest,MemberIndex=nearestIndex};
            return nearest==squad&&nearestIndex==index;
        }

        // Only the front/side approach needs a detour. Sample the direct
        // ground corridor outside the aircraft and bypass the hull when the
        // soldier would otherwise cross the cabin/fuselage to reach the ramp.
        private static bool NeedsFlank(Aircraft carrier,Vector3 current,Vector3 rearEntry)
        {
            // A short first step can still be under the fuselage even when
            // all eight coarse route samples already lie outside it. Enter
            // the existing outward escape stage instead of stalling in phase0.
            if(PassesThroughHull(carrier,current))return true;
            var c=carrier.transform.InverseTransformPoint(current);
            var e=carrier.transform.InverseTransformPoint(rearEntry);
            if(c.z<=e.z-.5f&&Mathf.Abs(e.x)<.5f)return false;
            for(int step=1;step<=8;step++)
            {
                var sample=Vector3.Lerp(current,rearEntry,step/9f);
                if(PassesThroughHull(carrier,sample))return true;
            }
            return false;
        }

        private static Vector3 FlankPoint(Aircraft carrier,Vector3 current,int side,bool aft,Vector3 ramp)
        {
            var local=carrier.transform.InverseTransformPoint(current);
            var rear=carrier.transform.InverseTransformPoint(ramp);
            float half=Cabin.For(carrier).HalfWidth;
            float lateral=side*(half+1.4f);
            return carrier.transform.TransformPoint(new Vector3(lateral,local.y,
                aft?rear.z-1.45f:Mathf.Max(local.z,rear.z+1.0f)));
        }

        private void FinishWalk(Squad s,Aircraft carrier,int i,Member member,float dt)
        {
            ref var path=ref seatApproaches[i];
            var toSquad=Quaternion.Inverse(s.transform.rotation)*carrier.transform.rotation;
            if(path.Remaining>0f)
            {
                path.Route.At(path.Remaining,out var facing);
                facing=toSquad*(-facing);
                facing.y=0;
                var yaw=facing.sqrMagnitude>.0001f?Quaternion.LookRotation(facing).eulerAngles.y:Yaws[i];
                var error=Mathf.Abs(Mathf.DeltaAngle(member.Part.transform.localEulerAngles.y,yaw));
                Yaws[i]=Mathf.MoveTowardsAngle(Yaws[i],yaw,210f*dt);
                float step=DeploymentTempo.Walking*1.2f*dt*Mathf.SmoothStep(1,0,Mathf.InverseLerp(40,105,error));
                path.Remaining=Mathf.Max(0f,path.Remaining-step);
                if(path.Remaining<=path.Route.SeatRow)Phases[i]=5;
            }
            else
            {
                // Turn in place before sitting. Keep following the airframe
                // while the rest board, even as the suspension settles.
                float seatYaw=(toSquad*path.SeatRotation).eulerAngles.y;
                Yaws[i]=Mathf.MoveTowardsAngle(Yaws[i],seatYaw,210f*dt);
                if(Mathf.Abs(Mathf.DeltaAngle(member.Part.transform.localEulerAngles.y,seatYaw))<5f)Phases[i]=4;
            }
            var cabin=path.Route.At(path.Remaining,out _);
            Positions[i]=s.transform.InverseTransformPoint(carrier.transform.TransformPoint(cabin));
        }

        internal void Tick(Squad s,float dt)
        {
            Unit unit;Aircraft carrier=null;if(new PersistentID{Id=s.CarrierId}.TryGetUnit(out unit))carrier=unit as Aircraft;
            if(carrier==null||carrier.disabled||!Transport.GroundSafe(carrier)||Time.time-Started>120)
            {
                if(carrier==null||carrier.disabled)for(int i=0;i<Phases.Length;i++)if(Phases[i]>=2&&Phases[i]<=5)s.Members[i].Part.hitPoints=0;
                RecoverOnGround(s,carrier,"Pickup interrupted. Survivors are regrouping on the ground; no parachutes.");return;
            }
            // Begin already sprang the hardpoints. Each active door needs one
            // hold per tick, independent of how many passengers share its lane.
            int held=0;
            foreach(int portal in Portals??DoorRouting.Ramp)
            {
                int bit=DoorRouting.Bit(portal);
                if((held&bit)!=0)continue;
                held|=bit;
                if(portal==0&&HelicopterTransport.Available(carrier.definition))
                    Transport.HoldDeploymentDoors(Dismount.RampDoors(carrier));
                else DoorRouting.Open(carrier,portal);
            }
            Vector3 entry,exit;if(!Dismount.TryAnchors(carrier,out entry,out exit))return;
            for(int i=0;i<s.Members.Length;i++)
            {
                var member=s.Members[i];if(FieldOperators.Detached(member)){Phases[i]=4;continue;}if(member.Model.Dead||member.Part.hitPoints<=0)continue;
                if(Independent(i))continue;
                if(Phases[i]>=3&&Phases[i]<=5&&seatApproaches!=null&&seatApproaches[i].Assigned)
                {
                    FinishWalk(s,carrier,i,member,dt);
                    continue;
                }
                var world=s.transform.TransformPoint(Positions[i]);Vector3 target;
                int portal=Portals==null?0:Portals[i];Vector3 doorstep;
                if(!DoorRouting.Geometry(carrier,portal,true,out entry,out exit,out doorstep))
                {
                    if(Time.time-noProgress[i]>15f){Abort(s,carrier);return;}
                    continue;
                }
                // Repeated pending/empty searches used to zero blocked[] and
                // hang until the global boarding deadline. Count actual travel.
                if(Phases[i]==0||Phases[i]>=6)
                {
                    if(ParaFlight.Horizontal(world-progress[i].ToLocalPosition()).sqrMagnitude>.16f)
                    {
                        progress[i]=world.ToGlobalPosition();
                        noProgress[i]=Time.time;failures[i]=0;
                    }
                    if(Time.time-noProgress[i]>20f){Abort(s,carrier);return;}
                }
                else noProgress[i]=Time.time;
                bool doorOpen=DoorRouting.Ready(carrier,portal);var outward=exit-entry;outward.y=0;outward.Normalize();var lateral=portal==0?carrier.transform.right:Vector3.Cross(outward,Vector3.up);

                if(Time.time<Started||!doorOpen&&Phases[i]>=1&&Phases[i]<=5)continue;
                int seatNumber=AssignedSeats[i],lanes=portal==0?(Transport.IsIbis(carrier.definition)?2:4):1;
                member.CabinStanding=Cabin.Standing(carrier,seatNumber);
                int queueSlot=QueueSlots[i];
                int side=queueSlot%2==0?-1:1;
                float lane=portal==0?side*(.36f+(lanes==4?(queueSlot/2)%2*.6f:0)):0;
                if(CompactAirTransport.Vandal(carrier.definition))
                    CompactAirTransport.FlightAisle(carrier,Cabin.Seat(carrier,seatNumber),ref entry,ref exit);
                else if(CompactAirTransport.Vepr(carrier.definition))
                    entry=CompactAirTransport.Passage(carrier,Cabin.Seat(carrier,seatNumber),entry,false);
                var laneExit=exit+lateral*lane;var laneEntry=entry+lateral*lane;
                if(Phases[i]==0)
                {
                    // No assembly/queue point for a clear rear approach. Each
                    // soldier walks from their actual position toward the ramp.
                    // A forward/side origin detours around the hull *only* if
                    // the direct path crosses the fuselage.
                    // Separate traffic by depth before converging on the
                    // shared ramp, without imposing a single-file queue on
                    // ordinary one-squad pickups.
                    bool otherBoarding=Squad.Live.Any(other=>other!=s&&other!=null&&
                        other.Mode==SquadMode.Boarding&&other.CarrierId==s.CarrierId);
                    float backoff=2.5f;
                    var approach=portal==0?laneExit-carrier.transform.forward*backoff:doorstep+outward*1.5f;
                    if(doorOpen)
                    {
                        // This point is on the surface beyond the door, not
                        // the height of the raised door itself.
                        approach.y=doorstep.y;
                    }
                    if(NeedsFlank(carrier,world,approach))
                    {Phases[i]=6;continue;}
                    if(Vector3.Distance(world,laneExit)<1.0f)
                    {Phases[i]=1;continue;}
                    Vector3 ground;
                    if(!(doorOpen?WalkSurface.GroundNear(approach,s.Vehicle,carrier,groundOffsets[i],.7f,1.1f,out ground):WalkSurface.Ground(approach,s.Vehicle,carrier,groundOffsets[i],out ground)))
                    {
                        // On helipad edges the exact final step may not have
                        // terrain directly underneath it. Keep moving toward
                        // a closer supported point instead of halting pickup.
                        var fallback=Vector3.Lerp(world,approach,.5f);
                        if(!WalkSurface.GroundNear(fallback,s.Vehicle,carrier,groundOffsets[i],.7f,1.1f,out ground))
                        {
                            blocked[i]+=dt;
                            if(blocked[i]>14f){Abort(s,carrier);return;}
                            continue;
                        }
                    }
                    target=ground;
                    if(Vector3.Distance(world,target)<.45f){Phases[i]=1;continue;}
                }
                else if(Phases[i]==6)
                {
                    // Front/side arrivals move alongside (not through) the hull.
                    Vector3 re,rx;Dismount.TryAnchors(carrier,out re,out rx);target=FlankPoint(carrier,world,ApproachSides[i],false,rx);
                    // A spread formation may reach pickup with one foot already
                    // UNDER the fuselage projection. A blanket hull predicate
                    // trapped that member forever. First walk straight outward
                    // below cabin-floor height; never cross through the cabin.
                    var local=carrier.transform.InverseTransformPoint(world);
                    if(PassesThroughHull(carrier,world)&&local.y<Cabin.For(carrier).Floor-.10f)
                    {
                        int escapeSide=Mathf.Abs(local.x)>.05f?(local.x<0?-1:1):ApproachSides[i];
                        target=carrier.transform.TransformPoint(new Vector3(escapeSide*(Cabin.For(carrier).HalfWidth+1.4f),local.y,local.z));
                        if(paths[i]!=null){paths[i].Cancelled=true;paths[i]=null;pathIndices[i]=0;}
                    }
                    if(ParaFlight.Horizontal(world-target).sqrMagnitude<.25f){Phases[i]=7;continue;}
                }
                else if(Phases[i]==7)
                {
                    // Once behind the ramp, go directly inside with NO pause.
                    Vector3 re,rx;Dismount.TryAnchors(carrier,out re,out rx);target=FlankPoint(carrier,world,ApproachSides[i],true,rx);
                    if(ParaFlight.Horizontal(world-target).sqrMagnitude<.25f){Phases[i]=(byte)(portal!=0&&ApproachSides[i]!=portal?8:0);continue;}
                }
                else if(Phases[i]==8)
                {
                    Vector3 re,rx;Dismount.TryAnchors(carrier,out re,out rx);target=FlankPoint(carrier,world,portal,true,rx);
                    if(ParaFlight.Horizontal(world-target).sqrMagnitude<.25f){ApproachSides[i]=portal;Phases[i]=0;continue;}
                }
                else if(Phases[i]==1)
                {
                    // Coordination only at the narrow doorway if another squad
                    // is simultaneously boarding; no mandatory single-file queue.
                    if(Vector3.Distance(world,laneExit)<.8f&&!CanUseRamp(s,i,carrier,entry,laneExit,(portal<0?10:portal>0?20:0)+queueSlot%lanes,portal))
                    {
                        blocked[i]+=dt;
                        if(blocked[i]>4f&&Time.time>=nextBlockedDiagnostic)
                        {
                            nextBlockedDiagnostic=Time.time+8f;
                            Plugin.Log.LogInfo("Boarding ramp lane occupied: squad="+s.Vehicle.persistentID.Id+
                                ", member="+(i+1)+", lane="+(queueSlot%lanes));
                        }
                        continue;
                    }
                    target=laneExit;
                    if(Vector3.Distance(world,target)<.32f){Phases[i]=2;continue;}
                }
                else if(Phases[i]==2)
                {
                    // Actual ramp edge then cargo-bay doorway, traversed forward.
                    target=laneExit;
                    if(Vector3.Distance(world,laneExit)<.25f||Vector3.Dot(world-laneExit,-outward)>.05f)target=laneEntry;
                    if(Vector3.Distance(world,laneEntry)<.2f)
                    {
                        if(seatApproaches==null)seatApproaches=new SeatApproach[s.Members.Length];
                        var route=new Cabin.WalkRoute(Motorbikes.Seat(carrier,s.Spec,seatNumber),
                            carrier.transform.InverseTransformPoint(world),Vector3.right);
                        seatApproaches[i]=new SeatApproach{Route=route,Remaining=route.Length,Assigned=true,
                            SeatRotation=Quaternion.Euler(0,Motorbikes.SeatYaw(carrier,s.Spec,seatNumber),0)};
                        Phases[i]=3;
                        FinishWalk(s,carrier,i,member,dt);
                        continue;
                    }
                }
                else continue;
                var delta=target-world;delta.y=0;
                Vector3 next;
                if(Phases[i]>=1&&Phases[i]<=5)
                {next=Vector3.MoveTowards(world,target,DeploymentTempo.Walking*1.2f*dt);}
                else
                {
                    if(paths[i]!=null)
                    {
                        var path=paths[i];
                        if(path.Cancelled){paths[i]=null;pathIndices[i]=0;continue;}
                        if(!path.Done)continue;
                        if(path.Points.Count==0)
                        {
                            path.Cancelled=true;paths[i]=null;pathIndices[i]=0;blocked[i]+=dt;
                            if(blocked[i]>14f){Abort(s,carrier);return;}
                            continue;
                        }
                        while(pathIndices[i]<path.Points.Count&&ParaFlight.Horizontal(world-path.Points[pathIndices[i]].ToLocalPosition()).sqrMagnitude<.0036f)pathIndices[i]++;
                        if(pathIndices[i]>=path.Points.Count)
                        {if(!path.ReachedGoal)
                            {path.Cancelled=true;paths[i]=null;pathIndices[i]=0;blocked[i]+=dt;if(blocked[i]>8f){Abort(s,carrier);return;}continue;}
                            path.Cancelled=true;paths[i]=null;pathIndices[i]=0;continue;}
                        target=path.Points[pathIndices[i]].ToLocalPosition();delta=target-world;delta.y=0;
                    }
                    var tentative=world+delta.normalized*Mathf.Min(delta.magnitude,DeploymentTempo.Walking*dt);
                    if(PassesThroughHull(carrier,tentative)&&!EscapingBelowHull(carrier,world,tentative)||
                       !WalkSurface.Step(world,tentative,s.Vehicle,carrier,groundOffsets[i],out next))
                    {
                        blocked[i]+=dt;
                        if(escapes[i].TryStep(world,s.Vehicle,carrier,groundOffsets[i],DeploymentTempo.Walking*dt,out var edge)&&
                            !PassesThroughHull(carrier,edge))
                        {
                            if(paths[i]!=null)paths[i].Cancelled=true;
                            paths[i]=null;pathIndices[i]=0;
                            Positions[i]=s.transform.InverseTransformPoint(edge);
                            continue;
                        }
                        if(Time.time>=retryAt[i])
                        {
                            if(paths[i]!=null){paths[i].Cancelled=true;paths[i]=null;}
                            else
                            {
                                bool local=ParaFlight.Horizontal(target-world).sqrMagnitude<24f*24f;
                                pathIndices[i]=1;
                                paths[i]=LocalPaths.Request(s.Vehicle,world,target,local?12f:30f,groundOffsets[i],carrier,
                                    point=>!PassesThroughHull(carrier,point),shortWalk:local,refine:local&&failures[i]>0);
                                failures[i]=(byte)Mathf.Min(5,failures[i]+1);
                                retryAt[i]=Time.time+.35f*failures[i];
                            }
                        }
                        if(blocked[i]>14f){Abort(s,carrier);return;}continue;
                    }
                }
                bool occupied=Crowded(s,i,world,next,Phases[i]>=1||Vector3.Distance(world,laneExit)<4f);
                if(blocked[i]>4f&&Time.time>=nextBlockedDiagnostic)
                {
                    nextBlockedDiagnostic=Time.time+8f;
                    Plugin.Log.LogWarning("Boarding path stall: squad="+s.Vehicle.persistentID.Id+
                        ", soldier="+(i+1)+", phase="+Phases[i]+", distance="+
                        Vector3.Distance(world,target).ToString("F1")+"m");
                }
                // Do not dodge sideways across the door/ramp threshold: waiting
                // in the doorway is safer than stepping off the aircraft edge.
                if(occupied&&(Phases[i]==0||Phases[i]==1||Phases[i]>=6)&&Vector3.Distance(world,laneExit)>4f)
                    foreach(float turn in avoidTurns)
                    {
                        var direction=Quaternion.Euler(0,turn,0)*delta.normalized;Vector3 alternative;
                        if(!PassesThroughHull(carrier,world+direction*DeploymentTempo.Walking*dt)&&WalkSurface.Step(world,world+direction*DeploymentTempo.Walking*dt,s.Vehicle,carrier,groundOffsets[i],out alternative)&&!Crowded(s,i,world,alternative,Phases[i]>=1||Vector3.Distance(world,laneExit)<4f))
                        {next=alternative;delta=direction;occupied=false;break;}
                    }
                if(occupied)
                {
                    blocked[i]+=dt;
                    if(blocked[i]>14f){Abort(s,carrier);return;}
                    continue;
                }
                blocked[i]=0;
                if(delta.sqrMagnitude>.001f)
                {
                    float desiredYaw=Quaternion.LookRotation(s.transform.InverseTransformDirection(delta)).eulerAngles.y;
                    float angle=Mathf.Abs(Mathf.DeltaAngle(member.Part.transform.localEulerAngles.y,desiredYaw));
                    next=Vector3.MoveTowards(world,next,Vector3.Distance(world,next)*Mathf.Clamp01((110f-angle)/60f));
                }
                Positions[i]=s.transform.InverseTransformPoint(next);
                if(delta.sqrMagnitude>.001f)Yaws[i]=Mathf.MoveTowardsAngle(Yaws[i],Quaternion.LookRotation(s.transform.InverseTransformDirection(delta)).eulerAngles.y,120*dt);
            }
            if(Enumerable.Range(0,s.Members.Length).All(i=>s.Members[i].Model.Dead||s.Members[i].Part.hitPoints<=0||Phases[i]==4))
            {
                if(Transport.SeatsUsed(carrier)>Transport.Capacity(carrier)){Abort(s,carrier);return;}
                Clean();s.Boarding=null;s.SetMode(SquadMode.Carried,carrier.persistentID.Id,s.SeatOffset);RecoveredCargo.Sync();
                TransportUI.NoticeFor(carrier,s.Spec.Name+" aboard.");
            }
        }
        private static bool PassesThroughHull(Aircraft carrier,Vector3 position)
        {
            if(carrier==null)return false;
            try
            {
                var cabin=Cabin.For(carrier);
                var p=carrier.transform.InverseTransformPoint(position);
                // Protect the central fuselage while routing outside. A point
                // aft of the ramp is always permitted. Once on the ramp the
                // phase-1/2 constrained walk handles entering the aircraft.
                return p.z>cabin.Rear+.12f&&p.z<cabin.Front+.8f&&
                    Mathf.Abs(p.x)<cabin.HalfWidth+.45f;
            }
            catch(Exception){return false;}
        }
        private static bool EscapingBelowHull(Aircraft carrier,Vector3 from,Vector3 next)
        {
            if(!PassesThroughHull(carrier,from))return false;
            var a=carrier.transform.InverseTransformPoint(from);var b=carrier.transform.InverseTransformPoint(next);
            var floor=Cabin.For(carrier).Floor;
            return a.y<floor-.10f&&b.y<floor-.10f&&Mathf.Abs(b.z-a.z)<.02f&&
                Mathf.Abs(b.x)>Mathf.Abs(a.x)+.00001f;
        }
        private void Abort(Squad s,Aircraft carrier)
        {RecoverOnGround(s,carrier,"Boarding stopped. Reposition for another pickup.");}
        private void RecoverOnGround(Squad s,Aircraft carrier,string notice)
        {
            // A failed GROUND pickup must never be recycled through parachute
            // recovery. Troops still in the cabin return to their last verified
            // ground locations; other troops keep their current walk position.
            var positions=new Vector3[Positions.Length];
            for(int i=0;i<positions.Length;i++)
            {
                var current=s.transform.TransformPoint(Positions[i]);
                var fallback=ReturnPositions!=null&&i<ReturnPositions.Length?ReturnPositions[i]:current;
                Vector3 ground;
                bool supported=WalkSurface.GroundNear(current,s.Vehicle,carrier,groundOffsets[i],.75f,1.2f,out ground)&&WalkSurface.Free(ground,s.Vehicle,carrier);
                if(supported)positions[i]=ground;
                else if(WalkSurface.GroundNear(fallback,s.Vehicle,carrier,groundOffsets[i],.75f,1.2f,out ground)&&WalkSurface.Free(ground,s.Vehicle,carrier))positions[i]=ground;
                else positions[i]=fallback;
            }
            Clean();s.Boarding=null;
            AirDrop.RecoverPositions(s,positions,carrier,true);
            Plugin.Log.LogWarning("Ground pickup recovery: squad="+s.Vehicle.persistentID.Id+", grounded member recovery; no parachute states issued.");
            TransportUI.NoticeFor(carrier,notice);
        }
        private static bool Crowded(Squad s,int member,Vector3 world,Vector3 next,bool narrow)
        {
            // Cabin hitboxes are already disabled. Hard mutual avoidance at
            // 0.60m could deadlock passengers in adjacent 0.55m seat rows,
            // especially when four Chimera lanes turn into their seats.
            // Doorway reservations remain authoritative; inside, let each
            // passenger finish its unique seat route without blocking another.
            byte ownPhase=s.Boarding.Phases[member];
            if(ownPhase==3||ownPhase==5)return false;
            foreach(var other in Squad.Live)
            {
                if(other==null||other.Mode!=SquadMode.Boarding||other.CarrierId!=s.CarrierId||other.Boarding==null)continue;
                for(int j=0;j<other.Members.Length;j++)
                {
                    if(other==s&&member==j||other.Members[j].Model.Dead||other.Members[j].Part.hitPoints<=0||(other.Boarding.Phases[j]>=3&&other.Boarding.Phases[j]<=5))continue;
                    var there=other.transform.TransformPoint(other.Boarding.Positions[j]);
                    if(Mathf.Abs(next.y-there.y)>1.15f)continue;
                    var gap=next-there;
                    // Prevent overlapping approach and aisle steps, not only
                    // movements that happen to close a tiny 0.52 m radius.
                    // Ibis lane centres are 0.72m apart. The outer 0.78m
                    // radius could forbid both lanes from ever filling.
                    float threshold=narrow?.52f:other==s?.60f:.78f;
                    var oldGap=world-there;
                    float oldSquare=oldGap.x*oldGap.x+oldGap.z*oldGap.z;
                    float nextSquare=gap.x*gap.x+gap.z*gap.z;
                    if(nextSquare>=threshold*threshold||nextSquare>oldSquare+.00001f)continue;
                    // Deterministic right of way breaks equal-distance mutual
                    // yielding. A person closer to the same doorway can clear
                    // it; the follower waits instead of pushing/dodging around.
                    if((ownPhase==0||ownPhase==1)&&(other.Boarding.Phases[j]==0||other.Boarding.Phases[j]==1))
                    {
                        Unit carrierUnit;int portal=s.Boarding.Portals==null?0:s.Boarding.Portals[member];int otherPortal=other.Boarding.Portals==null?0:other.Boarding.Portals[j];
                        Vector3 inner,outer,step;
                        if(portal==otherPortal&&new PersistentID{Id=s.CarrierId}.TryGetUnit(out carrierUnit)&&carrierUnit is Aircraft&&DoorRouting.Geometry((Aircraft)carrierUnit,portal,true,out inner,out outer,out step))
                        {
                            float mine=(world-outer).sqrMagnitude,theirs=(there-outer).sqrMagnitude;
                            if(mine<theirs-.01f||Mathf.Abs(mine-theirs)<=.01f&&(s.Vehicle.persistentID.Id<other.Vehicle.persistentID.Id||s==other&&member<j))continue;
                        }
                    }
                    // The passenger already furthest through the ramp owns right
                    // of way. A later arrival cannot freeze it from behind.
                    if(s.Boarding.Phases[member]>=1&&s.Boarding.Phases[member]<=3&&
                       other.Boarding.Phases[j]>=1&&other.Boarding.Phases[j]<=3)
                    {
                        Unit carrierUnit;
                        if(new PersistentID{Id=s.CarrierId}.TryGetUnit(out carrierUnit))
                        {
                            int ownPortal=s.Boarding.Portals==null?0:s.Boarding.Portals[member];int otherPortal=other.Boarding.Portals==null?0:other.Boarding.Portals[j];
                            if(ownPortal!=otherPortal)continue;
                            Vector3 inward=ownPortal==0?carrierUnit.transform.forward:-carrierUnit.transform.right*ownPortal;
                            float ahead=Vector3.Dot(world-there,inward);
                            if(ahead>.12f)continue;
                        }
                    }
                    return true;
                }
            }
            return false;
        }
        internal void Render(Squad s)
        {
            bool remote=!s.Server;
            if(remote&&!GroundCarrier&&Portals!=null&&Time.time>=refreshDoors)
            {
                refreshDoors=Time.time+.125f;
                if(new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit)&&unit is Aircraft aircraft)
                {
                    int opened=0;
                    for(int i=0;i<Portals.Length;i++)
                    {
                        if(s.Members[i].Part==null||s.Members[i].Part.hitPoints<=0||s.Members[i].Model.Dead||
                           FieldOperators.Detached(s.Members[i]))continue;
                        int portal=Portals[i],bit=1<<(portal+1);
                        if((opened&bit)!=0)continue;
                        opened|=bit;
                        DoorRouting.Open(aircraft,portal);
                    }
                }
            }
            float blend=remote&&displayFrom!=null&&displaySpan>0?
                Mathf.Clamp01((Time.time-ReceivedAt)/displaySpan):1f;
            bool hiddenCabin=KarTransport.Carries(s.CarrierId);
            bool measured=Frame(out var center,out var rotation);
            for(int i=0;i<s.Members.Length;i++)
            {
                var member=s.Members[i];if(FieldOperators.Detached(member)){Phases[i]=4;continue;}
                Dismount.Visibility(member,!member.Model.Dead&&(!GroundCarrier||Phases[i]!=4)&&
                    (!hiddenCabin||Phases[i]<2||Phases[i]>5));
                member.Hitbox.enabled=!member.Model.Dead&&(Phases[i]<2||Phases[i]==6||Phases[i]==7||Phases[i]==8);
                var foot=blend>=1f?Positions[i]:Vector3.LerpUnclamped(displayFrom[i],Positions[i],blend);
                float turnRate=GroundCarrier?245f:Phases[i]>=3&&Phases[i]<=5?210f:120f;
                var pose=member.Part.transform;
                var heading=Quaternion.Euler(0,Yaws[i],0);
                if(measured)pose.SetPositionAndRotation(center+rotation*foot,Quaternion.RotateTowards(pose.rotation,rotation*heading,turnRate*Time.deltaTime));
                else pose.SetLocalPositionAndRotation(foot,Quaternion.RotateTowards(pose.localRotation,heading,turnRate*Time.deltaTime));
                // SetMode already stows the mount on entry. Repeating that native
                // transition every render frame can touch a destroyed passenger's mount.
                if (member.Weapon != null) {member.Weapon.enabled=false;CombatSafety.ReleaseTrigger(member.Weapon);}
            }
            s.UpdateExposure();
        }
    }
}
