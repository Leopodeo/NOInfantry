using System;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One frozen controller at the staging point; only subordinate soldier parts walk.
    // Local path coordinates remain stable across floating-origin translations.
    internal sealed partial class Dismount
    {
        internal Vector3 Entry, Exit, StepOff;internal int Portal;
        internal float RampClearance=.25f;
        internal float Started, Interval, Speed, DoorDelay;
        internal Vector3 CabinRight;
        internal bool Ready, HotDrop;
        internal bool AirframeClear;
        internal bool GroundCarrier;
        internal int CoverSector;
        internal float RegroupAt=-1;
        internal uint BatchId;
        internal float[] ReleaseTimes;
        internal int[] GuardSides;
        internal Vector3[] CabinStarts;
        internal bool[] Standing;
        private float nextDoorRefresh;
        private BayDoor[] heldDoors;
        internal RampSurface RampSupport;
        private ExitWalk[] walks;
        // A QS-46 seat and its own hatch have a fixed relationship. Store
        // the second row in squad space so movement of a released aircraft
        // never drags passengers back. Clients infer the row from the same
        // transmitted seat coordinates, without a new movement packet.
        private bool divided,wideHatch;
        private Vector3[] narrowAisle;
        private Vector3 secondEntry,secondExit,secondFoot;
        private int opposite;
        private void BindRows(Squad s,Aircraft a)
        {
            if(Portal==0||CabinStarts==null||wideHatch||narrowAisle!=null)return;
            if(CompactAirTransport.Vepr(a.definition))
            {
                narrowAisle=new Vector3[CabinStarts.Length];
                for(int i=0;i<CabinStarts.Length;i++)
                {
                    var seat=a.transform.InverseTransformPoint(s.transform.TransformPoint(CabinStarts[i]));
                    var step=CompactAirTransport.Passage(a,seat,s.transform.TransformPoint(Entry),false);
                    narrowAisle[i]=s.transform.InverseTransformPoint(step);
                }
                return;
            }
            if(!CompactAirTransport.Vandal(a.definition))return;
            wideHatch=true;
            if(CargoBayOccupancy.Doors(a)!=6)return;
            divided=true;
            Vector3 axis=PathRight;
            var middle=Entry-axis*(Portal*.47f);
            for(int i=0;i<CabinStarts.Length;i++)
                if(Vector3.Dot(CabinStarts[i]-middle,axis)*Portal<0)opposite|=1<<i;
            secondEntry=Entry-axis*(.94f*Portal);
            secondExit=Exit-axis*(2.44f*Portal);
            secondFoot=StepOff-axis*(4.84f*Portal);
            if(DoorRouting.Geometry(a,-Portal,true,out var inside,out var lip,out var foot,s.Vehicle))
            {
                secondEntry=s.transform.InverseTransformPoint(inside);
                secondExit=s.transform.InverseTransformPoint(lip);
                secondFoot=s.transform.InverseTransformPoint(foot);
            }
        }
        private bool Across(int i)=>divided&&(opposite&(1<<i))!=0;
        internal int PortalFor(int i)=>Across(i)?-Portal:Portal;
        // The entire QS-46 side panel opens. Step straight out of the
        // assigned seat to the sill, then converge on the checked foot.
        // Using the central anchor inside the bay walks through seated neighbours.
        private Vector3 RowShift(int i)
        {
            if(!wideHatch||CabinStarts==null)return Vector3.zero;
            var inner=Across(i)?secondEntry:Entry;
            return CompactAirTransport.RowShift(CabinStarts[i],inner,PathRight);
        }
        internal Vector3 EntryFor(int i)=>narrowAisle!=null&&i<narrowAisle.Length?narrowAisle[i]:
            (Across(i)?secondEntry:Entry)+RowShift(i);
        internal Vector3 ExitFor(int i)=>(Across(i)?secondExit:Exit)+RowShift(i);
        internal Vector3 FootFor(int i)=>Across(i)?secondFoot:StepOff;
        private Vector3 Around(int i)
        {
            return VandalCorner(FootFor(i),PathRight,PortalFor(i));
        }
        private static Vector3 VandalCorner(Vector3 step,Vector3 right,int side) =>
            step+right*(side*1.15f)+Vector3.Cross(Vector3.up,right).normalized*6f;

        internal static bool ClearFirstLeg(Aircraft a,Vector3 step,int side,out Vector3 corner)
        {
            // Validate the same dogleg as the actual walk on both sides.
            var guess=VandalCorner(step,ParaFlight.Horizontal(a.transform.right).normalized,side);
            return WalkSurface.GroundNear(guess,null,a,.04f,4f,5f,out corner)&&ClearLeg(step,corner,a);
        }

        internal Vector3?[] LocalFeet;
        internal void SetFoot(Squad s,int i,Vector3 local)
        {
            if(LocalFeet==null)LocalFeet=new Vector3?[s.Members.Length];
            LocalFeet[i]=local;
        }
        // Network snapshots arrive at 10 Hz. Preserve only client-owned visual
        // interpolation state; the host remains authoritative for every path/time.
        internal void AdoptRemotePresentation(Dismount previous)
        {
            if(previous==null||previous.BatchId!=BatchId||previous.GroundCarrier!=GroundCarrier||previous.Portal!=Portal)
            {if(previous!=null)previous.CancelPresentation();return;}
            walks=previous.walks;
            grounded=previous.grounded;manual=previous.manual;manualUntil=previous.manualUntil;
            replica=previous.replica;
            narrowAisle=previous.narrowAisle;wideHatch=previous.wideHatch;divided=previous.divided;opposite=previous.opposite;secondEntry=previous.secondEntry;
            secondExit=previous.secondExit;secondFoot=previous.secondFoot;
            LocalFeet=previous.LocalFeet;
            nextDoorRefresh=previous.nextDoorRefresh;
            prepRanks=previous.prepRanks;heldDoors=previous.heldDoors;
        }
        internal void CancelPresentation()
        {
            if(walks!=null)for(int i=0;i<walks.Length;i++)walks[i].Cancel();
        }
        private int[] prepRanks;
        internal float[] TurnSeconds;
        internal const float DefaultDoorDelay=.15f;
        internal static bool Supported(Aircraft a)
        {return a!=null&&Transport.Supported(a.definition);}
        internal static bool Enabled(Aircraft a)
        {return Supported(a)&&!PrimroseCompatibility.Is(a.definition)&&(KarTransport.Is(a.definition)||(Transport.IsIbis(a.definition)?TransportPolicy.AnimatedIbisDismount:TransportPolicy.AnimatedDismount));}
        internal static BayDoor[] RampDoors(Aircraft a)
        {if(a!=null&&PrimroseCompatibility.Is(a.definition))return PrimroseCompatibility.Doors(a);var cached=DeploymentGeometry.For(a);return cached==null?new BayDoor[0]:cached.Doors;}
        internal static bool TryAnchors(Aircraft a,out Vector3 entry,out Vector3 exit)
        {
            if(a!=null&&PrimroseCompatibility.Is(a.definition))return PrimroseCompatibility.Anchors(a,out entry,out exit);
            if(a!=null&&KarTransport.Is(a.definition))return KarTransport.Anchors(a,out entry,out exit);
            if(a!=null&&CompactAirTransport.Is(a.definition))
            {
                entry=exit=Vector3.zero;
                int allowed=CargoBayOccupancy.Doors(a);
                int side=(allowed&2)!=0?-1:1;
                if(allowed==0||!IbisDoors.Portal(a,side,out var point))return false;
                entry=point-a.transform.right*(side*.45f);
                exit=point+a.transform.right*(side*.30f);
                return true;
            }
            entry=exit=Vector3.zero;var e=DeploymentGeometry.For(a);
            if(e==null||e.Normal==null||e.Ramp==null||e.Mesh==null)return false;
            if(HelicopterTransport.Behemoth(a.definition))
            {
                if(e.Toe==null||e.Doors.Length!=4)return false;
                entry=e.Normal.position+a.transform.up*.06f;
                var toe=e.Toe;
                exit=toe.transform.TransformPoint(toe.center+new Vector3(0,toe.size.y*.5f,-toe.size.z*.5f));
                return true;
            }
            entry=e.Normal.position;float rearZ=float.MaxValue;
            for(int i=0;i<4;i++){e.LocalCorners[i]=a.transform.InverseTransformPoint(e.Ramp.TransformPoint(e.Corners[i]));rearZ=Mathf.Min(rearZ,e.LocalCorners[i].z);}
            Vector3 edge=Vector3.zero;int count=0;
            for(int i=0;i<4;i++)if(e.LocalCorners[i].z<=rearZ+.12f){edge+=e.LocalCorners[i];count++;}
            if(count==0)return false;exit=a.transform.TransformPoint(edge/count)+Vector3.up*.025f;
            return Vector3.Distance(entry,exit)>.5f;
        }

        internal static float SafeRampLane(Aircraft a)
        {
            // Use the actual native ramp mesh, not a Tarantula/Ibis-specific width.
            // Leave a margin for boots/arms and the collision hull on both sides.
            if(a==null)return .25f;
            // The same mesh and hinge supply TryAnchors. Reuse the cached
            // hierarchy when the formation label is visible in the command UI.
            var e=DeploymentGeometry.For(a);
            if(e==null||e.Mesh==null||e.Ramp==null)return .25f;
            var bounds=e.Mesh.bounds;
            float low=float.MaxValue,high=float.MinValue;
            for(int i=0;i<8;i++)
            {
                var corner=bounds.center+Vector3.Scale(bounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                float x=a.transform.InverseTransformPoint(e.Ramp.TransformPoint(corner)).x;
                low=Mathf.Min(low,x);high=Mathf.Max(high,x);
            }
            return Mathf.Max(.15f,(high-low)*.5f-.32f);
        }

        internal static bool Begin(Squad s,Aircraft carrier,int portal)
        {
            if(!s.Server||!Enabled(carrier)||!Transport.GroundSafe(carrier)||s.Mode==SquadMode.Deploying)return false;
            Vector3 entry,exit,step;
            if(Motorbikes.Is(s.Spec)&&!Motorbikes.RampAvailable(carrier))return false;
            if(!DoorRouting.Geometry(carrier,portal,false,out entry,out exit,out step))
            {Plugin.Log.LogWarning(carrier.definition.unitName+" ramp anchors unavailable; retained safe ground deployment.");return false;}
            // The chosen exit and the reserved regroup position are a single decision.
            DoorRouting.Open(carrier,portal);
            var cabinStarts=Array.ConvertAll(s.Members,m=>s.transform.InverseTransformPoint(m.Part.transform.position));
            var standing=Array.ConvertAll(s.Members,m=>m.CabinStanding);
            try
            {
                var cabin=Cabin.For(carrier);int rank=0;
                for(int i=0;i<s.Members.Length;i++)
                {
                    if(s.Members[i].Model.Dead||s.Members[i].Part.hitPoints<=0)continue;
                    int seat=Motorbikes.Slot(s.Spec,s.SeatOffset,s.AliveCount-1-rank++);
                    cabinStarts[i]=s.transform.InverseTransformPoint(carrier.transform.TransformPoint(Motorbikes.Seat(carrier,s.Spec,seat)));
                    standing[i]=Motorbikes.Is(s.Spec)||Cabin.Standing(carrier,seat)||TransportReadiness.Ready(carrier);
                }
            }
            catch(Exception e){Plugin.Log.LogWarning("Ground cabin layout unavailable; retaining current positions: "+e.Message);}
            s.Deployment=new Dismount{Portal=portal,Entry=s.transform.InverseTransformPoint(entry),Exit=s.transform.InverseTransformPoint(exit),Started=Time.time,Interval=DeploymentTempo.Duration(TransportPolicy.DismountInterval),Speed=Motorbikes.Is(s.Spec)?3f:DeploymentTempo.Walking,DoorDelay=DefaultDoorDelay,CoverSector=NextSector(carrier),CabinStarts=cabinStarts,Standing=standing,CabinRight=s.transform.InverseTransformDirection(carrier.transform.right)};
            s.SetMode(SquadMode.Deploying,carrier.persistentID.Id,s.SeatOffset);
            s.Deployment.BindRows(s,carrier);
            UnloadBatches.Register(s);
            s.ProtectFrom(carrier);
            return true;
        }

        internal static float DistanceAt(float elapsed,int member,float delay,float interval,float speed)
        {return Mathf.Max(0,elapsed-delay-member*interval)*speed;}
        internal static int NextSector(Aircraft carrier)
        {
            var active=Squad.Live.Where(s=>s!=null&&s.Mode==SquadMode.Deploying&&s.CarrierId==carrier.persistentID.Id&&s.Deployment!=null).Select(s=>s.Deployment.CoverSector);
            return active.Any()?active.Max()+1:0;
        }
        internal static Vector3 CoverPoint(Vector3 exit,int member,int sector)
        {
            float side=sector%2==0?-1:1;int bank=sector/2;
            return exit+new Vector3(side*(2.4f+(member%2)*1.15f+(member/2)*.12f+bank*.4f),0,-(1.6f+(member/2)*1.5f+bank*6));
        }
        private Vector3 RearDirection
        {
            get
            {
                Vector3 rear=StepOff-Exit;
                rear.y=0;
                if(rear.sqrMagnitude<.01f){rear=Exit-Entry;rear.y=0;}
                return rear.sqrMagnitude>.01f?rear.normalized:-Vector3.forward;
            }
        }
        internal Vector3 GuardDirection(int member)
        {
            float side=GuardSides!=null&&member<GuardSides.Length?GuardSides[member]:CoverSector%2==0?-1:1;
            Vector3 facing=ExitRight*side+RearDirection*(HotDrop?-.35f:.6f);
            facing.y=0;
            return facing.sqrMagnitude>.01f?facing.normalized:RearDirection;
        }
        private Vector3 GuardPoint(int member)
        {
            // All ground exit positions are squad-local. PathRight is the carrier's
            // LOCAL right axis expressed in squad space. Never use world X to
            // decide which direction a left/right covering guard should take.
            if(divided)return Around(member)+PathRight*(PortalFor(member)*1.75f);
            return StepOff+ExitRight*(GuardSides[member]*(HotDrop?5.5f:2.8f))+RearDirection*(HotDrop?2.2f:1.1f);
        }
        private Vector3 TrailPoint(int member)
        {return StepOff+ExitRight*((CoverSector%2==0?-1:1)*4.2f)+RearDirection*4.0f;}
        internal float ExpectedExitTravelTime(Squad squad,int member)
        {
            float path=GuardSides[member]!=0?CoverDistance(member):AssemblyDistance(squad,member);
            return path/Mathf.Max(.1f,Speed);
        }
        private float AssemblyDistance(Squad squad,int member)
        {var goal=GroundFormation.DeploymentSlot(squad,member);if(divided)return RampDistance+Vector3.Distance(FootFor(member),Around(member))+Vector3.Distance(Around(member),goal);return RampDistance+(HotDrop?Vector3.Distance(StepOff+ExitRight*(LaneOffset(squad,member)*1.8f),TrailPoint(member))+Vector3.Distance(TrailPoint(member),goal):Vector3.Distance(StepOff,goal));}
        private float Distance(int member){return Ready&&ReleaseTimes!=null&&ReleaseTimes[member]>=0?Mathf.Max(0,Time.time-ReleaseTimes[member])*Speed:0;}
        internal float CabinLength(int member)
        {
            if(CabinStarts==null)return 0;
            float lane=!wideHatch&&narrowAisle==null&&GuardSides!=null&&member<GuardSides.Length&&GuardSides[member]!=0?
                GuardSides[member]*Mathf.Clamp(RampClearance*.70f,.12f,.55f):0f;
            return Cabin.WalkLength(CabinStarts[member],EntryFor(member)+ExitRight*lane,PathRight);
        }
        internal Vector3 ExitRight{get{var delta=Exit-Entry;delta.y=0;return Portal==0?PathRight:Vector3.Cross(delta.normalized,Vector3.up);}}
        internal Vector3 PathRight {get{return CabinRight.sqrMagnitude>.01f?CabinRight:Vector3.Cross(Vector3.up,Exit-Entry).normalized;}}
        // Each seated passenger stands up BEFORE walking. Do not move the
        // soldier's root while the seated-to-standing IK transition is active.
        internal float StandDuration(int member){return Standing!=null&&Standing[member]?0f:DeploymentTempo.Duration(.8f);}
        // Allow a seated body to turn toward its first path segment while
        // stationary. Starting motion during that turn caused sideways exits.
        internal float TurnDuration(int member){return TurnSeconds==null?.8f:TurnSeconds[member];}
        internal float CabinReadyDuration(int member)
        {return StandDuration(member)+TurnDuration(member)+CabinLength(member)/Mathf.Max(.1f,Speed);}
        internal float WalkStart(int member)
        {return Ready&&ReleaseTimes!=null&&ReleaseTimes[member]>=0?ReleaseTimes[member]-CabinReadyDuration(member):float.MaxValue;}
        internal float StandProgress(int member)
        {return Grounded(member)||Manual(member)||Standing!=null&&Standing[member]?1f:!Ready?PreparationStand(member):Ready?Mathf.Clamp01((Time.time-WalkStart(member))/Mathf.Max(.01f,StandDuration(member))):0f;}
        internal float RampDistance {get{return Vector3.Distance(Entry,Exit)+Vector3.Distance(Exit,StepOff);}}
        private float CoverDistance(int member)
        {return RampDistance+Vector3.Distance(FootFor(member),GuardPoint(member));}
        internal bool Covering(int member)
        {return Grounded(member)&&Ready&&GuardSides!=null&&GuardSides[member]!=0&&(RegroupAt<0||Time.time<RegroupAt)&&Distance(member)>=CoverDistance(member);}
        internal bool Outside(int member)=>Grounded(member);
        internal bool AtRegroup(Squad squad,int member)
        {
            if(!Ready||ReleaseTimes==null||ReleaseTimes[member]<0)return false;
            return Distance(member)>=AssemblyDistance(squad,member);
        }
        internal static bool HotPathsSafe(Aircraft carrier)
        {Vector3 entry,exit;if(!TryAnchors(carrier,out entry,out exit))return false;var rear=-carrier.transform.forward;foreach(int side in new[]{-1,1}){var guard=exit+carrier.transform.right*(side*5.5f)+rear*3.1f;var trail=exit+carrier.transform.right*(side*4.2f)+rear*4.9f;if(!ClearLeg(exit,guard,carrier)||!ClearLeg(exit,trail,carrier))return false;}return true;}
        internal bool CombatReady(int member)=>Grounded(member);
        internal int Inside(Squad squad)
        {return Enumerable.Range(0,squad.Members.Length).Count(i=>!squad.Members[i].Model.Dead&&squad.Members[i].Part.hitPoints>0&&!Outside(i));}
        private static bool ClearLeg(Vector3 from,Vector3 to,Aircraft carrier)
        {
            // Preflight previously compared points a metre apart to a fixed .65 m
            // rise. It could refuse a continuous deck slope that every walker fits.
            // Use the same supported short steps, blockers and exact foot height
            // that the live walk will use, including on the far side of the pad.
            if(!WalkSurface.GroundNear(from,null,carrier,.04f,1.3f,2.4f,out var foot)||
               !WalkSurface.Free(foot,null,carrier))return false;
            int legs=Mathf.Max(1,Mathf.CeilToInt(ParaFlight.Horizontal(to-from).magnitude/19f));
            for(int j=1;j<=legs;j++)
            {
                var goal=Vector3.Lerp(from,to,(float)j/legs);
                if(!WalkSurface.Step(foot,goal,null,carrier,.04f,out var end))return false;
                foot=end;
            }
            return WalkSurface.Free(foot,null,carrier)&&Mathf.Abs(foot.y-to.y)<2.5f;
        }
        internal static bool ClearAssemblyPaths(Aircraft carrier,Vector3 staging,int members)
        {
            Vector3 entry,exit;if(!TryAnchors(carrier,out entry,out exit))return false;
            return ClearAssemblyFrom(carrier,exit,staging,members,0);
        }
        internal static bool ClearAssemblyFrom(Aircraft carrier,Vector3 exit,Vector3 staging,int members,int portal)
        {
            var rotation=Quaternion.Euler(0,carrier.transform.eulerAngles.y,0);
            for(int member=0;member<members;member++)
            {
                Vector3 end=staging+rotation*GroundFormation.CompactSlot(member,members);
                if(!ClearLeg(exit,end,carrier))return false;
            }
            if(portal==0&&Transport.HotDrop(carrier))for(int side=-1;side<=1;side+=2)if(!ClearLeg(exit,exit+rotation*new Vector3(side*2.8f,0,-1.8f),carrier))return false;
            return true;
        }
        internal static Vector3 Point(Vector3 entry,Vector3 exit,Vector3 destination,float distance,out Vector3 direction)
        {
            float first=Vector3.Distance(entry,exit);
            if(distance<first){direction=(exit-entry).normalized;return Vector3.MoveTowards(entry,exit,distance);}
            direction=(destination-exit).normalized;return Vector3.MoveTowards(exit,destination,distance-first);
        }
        internal static Vector3 StepPoint(Vector3 entry,Vector3 exit,Vector3 stepOff,Vector3 destination,float distance,out Vector3 direction)
        {
            float first=Vector3.Distance(entry,exit);
            if(distance<first){direction=(exit-entry).normalized;return Vector3.MoveTowards(entry,exit,distance);}
            return Point(exit,stepOff,destination,distance-first,out direction);
        }
        internal static void Visibility(Member m,bool visible)
        {
            if(m.Model.Dead)visible=false;
            if(m.Model.LOD.enabled!=visible)m.Model.LOD.enabled=visible;
            foreach(var go in m.Model.Details)if(go!=null&&go.activeSelf!=visible)go.SetActive(visible);
            if(m.Model.Tripod.activeSelf)m.Model.Tripod.SetActive(false);
            if(m.Model.Chute.activeSelf)m.Model.Chute.SetActive(false);
            if(m.Model.Corpse.activeSelf)m.Model.Corpse.SetActive(false);
            if(m.Hitbox.enabled!=visible)m.Hitbox.enabled=visible;
        }
        private float PreparationStand(int member)
        {return Standing!=null&&Standing[member]?1f:prepRanks!=null&&prepRanks[member]>=0?Mathf.Clamp01((Time.time-Started-prepRanks[member]*.35f)/DeploymentTempo.Duration(.8f)):0f;}
        internal bool PreparationReady {get{return prepRanks!=null&&Enumerable.Range(0,prepRanks.Length).Where(i=>prepRanks[i]>=0).All(i=>Standing[i]||PreparationStand(i)>=1f);}}
        internal void CommitPreparation(Squad squad)
        {
            if(prepRanks==null)return;
            for(int i=0;i<squad.Members.Length;i++)if(prepRanks[i]>=0&&PreparationStand(i)>=1f){CabinStarts[i]=squad.Members[i].Part.transform.localPosition;Standing[i]=true;}
        }
        internal void PrepareTurns(Squad squad)
        {
            TurnSeconds=new float[squad.Members.Length];
            for(int i=0;i<squad.Members.Length;i++)
            {
                // Match the exact path used below. Only guards fan out before
                // the threshold. Other passengers pick their lane on the ramp.
                var entry=EntryFor(i);
                if(GuardSides[i]!=0)entry+=ExitRight*LaneOffset(squad,i);
                Cabin.Walk(CabinStarts[i],entry,PathRight,0,out var direction);
                direction.y=0;
                TurnSeconds[i]=direction.sqrMagnitude<.001f?0:Vector3.Angle(squad.Members[i].Part.transform.forward,squad.transform.TransformDirection(direction))/180f+.08f;
            }
        }
        private void PrepareCabin(Squad squad, bool hiddenCabin)
        {
            if(prepRanks==null)
            {
                prepRanks=Enumerable.Repeat(-1,squad.Members.Length).ToArray();
                var first=UnloadBatches.PreparationGuards(squad);
                for(int rank=0;rank<first.Length;rank++)if(first[rank].Key==squad)prepRanks[first[rank].Value]=rank;
            }
            for(int i=0;i<squad.Members.Length;i++)
            {
                var m=squad.Members[i];Visibility(m,!hiddenCabin);m.Hitbox.enabled=false;if(m.Model.Dead)continue;
                if(Manual(i))continue;
                if(!squad.Server&&prepRanks[i]<0&&CabinStarts!=null)
                {
                    m.Part.transform.localPosition=CabinStarts[i];
                    SoldierModel.Animate(m.Model,0,0,false,false);
                    continue;
                }
                if(prepRanks[i]<0)continue;
                float stand=PreparationStand(i),walk=Mathf.Max(0,Time.time-Started-prepRanks[i]*.35f-DeploymentTempo.Duration(.8f)-.8f)*Speed;
                float side=Vector3.Dot(CabinStarts[i]-Entry,PathRight)<0?-1:1;var rear=Exit-Entry;rear.y=0;rear=rear.sqrMagnitude>.01f?rear.normalized:-Vector3.forward;var threshold=wideHatch||narrowAisle!=null?EntryFor(i):Entry-rear*.65f;Vector3 direction;
                m.Part.transform.localPosition=Cabin.Walk(CabinStarts[i],threshold,PathRight,walk,out direction);direction.y=0;
                if(stand>=1&&direction.sqrMagnitude>.001f)m.Part.transform.localRotation=Quaternion.RotateTowards(m.Part.transform.localRotation,Quaternion.LookRotation(direction),240*Time.deltaTime);
                SoldierModel.Animate(m.Model,walk*4,stand<1||walk<=0?0:1,false,false);
            }
        }
        private float LaneOffset(Squad squad,int i)
        {return wideHatch||narrowAisle!=null?0f:GuardSides[i]!=0?GuardSides[i]*Mathf.Clamp(RampClearance*.70f,.12f,.55f):ExitFlow.GroundOffset(squad.Vehicle.persistentID.Id,BatchId,i,TransportPolicy.GroundExitSpread,RampClearance);}
        private Vector3 GroundPath(Squad s,int i,Vector3 goal,float distance,float lane,out Vector3 direction,bool guard)
        {
            if(wideHatch||narrowAisle!=null)
            {
                var lip=ExitFor(i);var inside=EntryFor(i);var floor=FootFor(i);
                if(distance<RampDistance)
                {
                    var path=Vector3.Distance(inside,lip)+Vector3.Distance(lip,floor);
                    return ExitFlow.GroundPoint(inside,lip,floor,goal,path*distance/Mathf.Max(.1f,RampDistance),0,out direction);
                }
                if(guard||!divided){direction=(goal-floor).normalized;return Vector3.MoveTowards(floor,goal,distance-RampDistance);}
                return Point(floor,Around(i),goal,distance-RampDistance,out direction);
            }
            if(!HotDrop||guard)return ExitFlow.GroundPoint(Entry,Exit,StepOff,goal,distance,lane,out direction,guard);
            var trail=TrailPoint(i);
            if(distance<RampDistance)return ExitFlow.GroundPoint(Entry,Exit,StepOff,trail,distance,lane,out direction,false);
            return Point(StepOff+ExitRight*(lane*1.8f),trail,goal,distance-RampDistance,out direction);
        }
        internal void CommitPrepared(Squad s)
        {
            if(prepRanks==null)return;
            for(int i=0;i<s.Members.Length;i++)if(prepRanks[i]>=0&&PreparationStand(i)>=1f)
            {CabinStarts[i]=s.Members[i].Part.transform.localPosition;Standing[i]=true;}
        }
        internal void Tick(Squad s)
        {
            if(s.Server)UpdateManual(s);
            // Ramp opening/settling continues after the batch is sealed. Keep
            // the physical edge current instead of stepping onto its old height.
            if(Ready&&!AirframeClear&&RampSupport!=null)
            {
                Vector3 edge;if(RampSupport.TryExit(s.transform.TransformPoint(Entry),s.transform.TransformPoint(Exit),out edge))
                {var local=s.transform.InverseTransformPoint(edge);Exit.y=local.y;}
            }
            if(!s.Server&&!AirframeClear&&!GroundCarrier)
            {
                Unit remoteUnit;
                if(new PersistentID{Id=s.CarrierId}.TryGetUnit(out remoteUnit))
                {
                    var remoteCarrier=remoteUnit as Aircraft;
                    if(remoteCarrier!=null&&!wideHatch&&narrowAisle==null)BindRows(s,remoteCarrier);
                    if(remoteCarrier!=null&&Portal==0&&GameManager.IsLocalAircraft(remoteCarrier))
                    {
                        // The owning client must unlatch and hold its own physical AeroPart.
                        // A remote observer still follows normal native replication.
                        if(heldDoors==null)heldDoors=RampDoors(remoteCarrier).Where(d=>d is CargoRamp).ToArray();
                        Transport.HoldDeploymentDoors(heldDoors);
                    }
                    if(remoteCarrier!=null&&Time.time>=nextDoorRefresh)
                    {
                        if(Portal!=0)DoorRouting.Open(remoteCarrier,Portal);
                        else foreach(var door in RampDoors(remoteCarrier))if(!(door is CargoRamp))door.OpenDoor(3f);
                        nextDoorRefresh=Time.time+1;
                    }
                }
            }
            if(GroundCarrier&&!AirframeClear)GroundTransportHatch.Hold(s.CarrierId,s.transform.TransformPoint(Exit));
            if(s.Server&&GroundCarrier&&!GroundTransport.CheckDismount(s,this))return;
            if(s.Server&&!GroundCarrier)
            {
                Unit u;Aircraft carrier=null;
                if(new PersistentID{Id=s.CarrierId}.TryGetUnit(out u))carrier=u as Aircraft;
                // Update the sealed batch's physical all-outside barrier before checking
                // the carrier. Ground regrouping no longer depends on a landed/live aircraft.
                if(Ready)UnloadBatches.Prepare(s,carrier);
                if(!AirframeClear&&(carrier==null||carrier.disabled))
                {
                    // Unexited passengers die with the carrier; already exited survivors remain.
                    for(int i=0;i<s.Members.Length;i++)if(!Outside(i))s.Members[i].Part.hitPoints=0;
                    RecoverOutside(s,carrier);return;
                }
                if(!AirframeClear)
                {
                    if(!Transport.GroundSafe(carrier))
                    {
                        // No soldier has left: cancel the transaction back into the same
                        // cargo identity instead of materialising the squad at its rally point.
                        if(grounded==0&&(ReleaseTimes==null||!Enumerable.Range(0,s.Members.Length).Any(i=>!Manual(i)&&ReleaseTimes[i]>=0&&Time.time>=ReleaseTimes[i])))
                        {int seat=Transport.ReturnSeat(carrier,s);s.Deployment=null;s.SetMode(SquadMode.Carried,carrier.persistentID.Id,seat);RecoveredCargo.Sync();return;}
                        Finish(s);Plugin.Log.LogWarning("Dismount interrupted before aircraft clearance; legacy staging recovery used. Remain landed until the all-clear notice.");return;
                    }
                    if(Portal==0){if(heldDoors==null)heldDoors=RampDoors(carrier);Transport.HoldDeploymentDoors(heldDoors);}else DoorRouting.Open(carrier,Portal);
                    if(!Ready)UnloadBatches.Prepare(s,carrier);
                }
                else heldDoors=null;

            }
            bool hiddenCabin=KarTransport.Carries(s.CarrierId);
            if(!Ready){PrepareCabin(s,hiddenCabin);SyncExit(s);return;}
            // Hand off before any guard takes a new step toward a formation slot.
            if(s.Server&&AirframeClear&&Inside(s)==0){Finish(s);return;}
            if(walks==null||walks.Length!=s.Members.Length)walks=new ExitWalk[s.Members.Length];
            bool animate=InfantryViewCache.Near(s.transform.position,Plugin.AnimationDistance.Value);
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];if(m.Model.Dead||m.Part.hitPoints<=0)continue;
                if(!s.Server&&ShowReplica(s,i,animate))continue;
                if(Manual(i))
                {
                    m.Hitbox.enabled=false;
                    CombatSafety.ReleaseTrigger(m.Weapon);
                    continue;
                }
                if(Grounded(i)&&OwnsFeet(s,i))
                {
                    // After a player releases control the AI resumes at this
                    // actual step, never at the old end of the ramp.
                    walks[i].Seed(m.Part.transform.position);
                    continue;
                }
                // A sealed batch can briefly transmit an unassigned member. Keep
                // that passenger in its own seat, not stacked at the ramp entrance.
                if(!s.Server&&ReleaseTimes[i]<0&&CabinStarts!=null)
                {
                    Visibility(m,!hiddenCabin&&!GroundCarrier);m.Hitbox.enabled=false;
                    m.Part.transform.localPosition=CabinStarts[i];
                    if(animate)SoldierModel.Animate(m.Model,0,0,false,false);
                    continue;
                }
                float distance=Grounded(i)?Mathf.Max(RampDistance,Distance(i)):Distance(i);
                bool visible=Grounded(i)||!hiddenCabin&&(!GroundCarrier||Time.time>=ReleaseTimes[i]);
                Visibility(m,visible);
                m.Hitbox.enabled=Outside(i);
                bool ready=CombatReady(i);if(!ready)CombatSafety.ReleaseTrigger(m.Weapon);
                m.Weapon.enabled=ready;m.Turret.SetStowed(!ready);
                if(!visible&&!hiddenCabin)continue;
                if(hiddenCabin&&!visible&&distance<RampDistance)continue;
                var destination=GroundFormation.DeploymentSlot(s,i);bool guard=GuardSides[i]!=0;
                var cover=guard?GuardPoint(i):destination;Vector3 direction=Vector3.forward;
                // A left guard should enter the left ramp lane from the start,
                // never veer right due to a random ground-exit offset.
                float rampOffset=LaneOffset(s,i);
                bool regrouping=guard&&RegroupAt>=0&&Time.time>=RegroupAt;
                bool inCabin=!Grounded(i)&&Time.time<ReleaseTimes[i]&&CabinStarts!=null;
                var p=inCabin?Cabin.Walk(CabinStarts[i],EntryFor(i)+(guard?ExitRight*rampOffset:Vector3.zero),PathRight,
                    Mathf.Max(0,Time.time-WalkStart(i)-StandDuration(i)-TurnDuration(i))*Speed,out direction):
                    regrouping?Vector3.MoveTowards(cover,destination,Mathf.Max(0,Time.time-RegroupAt)*Speed):
                    GroundPath(s,i,cover,distance,rampOffset,out direction,guard);
                if(!inCabin&&!regrouping&&distance<Vector3.Distance(Entry,Exit)&&RampSupport!=null)
                {
                    Vector3 support;
                    if(RampSupport.TryFoot(s.transform.TransformPoint(p),out support))
                    {
                        var corrected=s.transform.InverseTransformPoint(support);
                        // Blend only at the ramp entrance to preserve cabin IK.
                        float fraction=Mathf.Clamp01(distance/Mathf.Max(.01f,Vector3.Distance(Entry,Exit)));
                        p.y=Mathf.Lerp(p.y,corrected.y,Mathf.SmoothStep(0f,1f,Mathf.Clamp01(fraction/.16f)));
                    }
                }
                bool arrived=guard?regrouping&&Vector3.Distance(p,destination)<.03f:distance>=AssemblyDistance(s,i);
                if(regrouping)direction=(destination-cover).normalized;
                else if(Covering(i))direction=GuardDirection(i);
                else if(inCabin)
                {
                    if(Time.time>WalkStart(i)+StandDuration(i)+TurnDuration(i))
                        direction=Cabin.FaceExit(direction,ExitFor(i)-EntryFor(i),(ReleaseTimes[i]-Time.time)*Speed,Speed);
                }
                else GroundPath(s,i,cover,distance,rampOffset,out direction,guard);
                // Keep the side-wall seat's original inward-facing yaw throughout
                // Sit and StandUp. Only turn toward the aisle once fully upright.
                bool standingUp=inCabin&&Standing!=null&&!Standing[i]&&StandProgress(i)<1f;
                if(ready&&m.Turret.GetTarget()!=null){direction=s.transform.InverseTransformDirection(m.Turret.transform.forward);direction.y=0;}
                if(!inCabin&&distance>=RampDistance)
                {
                    new PersistentID{Id=s.CarrierId}.TryGetUnit(out Unit carrier);
                    if(!Grounded(i))
                    {
                        // A delayed frame may advance the requested stride,
                        // but first contact still belongs at the ramp foot.
                        var end=GroundPath(s,i,cover,RampDistance,rampOffset,out _,guard);
                        var foot=s.transform.TransformPoint(end);
                        if(!WalkSurface.GroundNear(foot,s.Vehicle,carrier,.04f,.78f,.85f,out var floor,true)||
                            !WalkSurface.Free(floor,s.Vehicle,carrier))
                        {
                            foot=s.transform.TransformPoint(FootFor(i));
                            if(!WalkSurface.GroundNear(foot,s.Vehicle,carrier,.04f,.78f,.85f,out floor,true)||
                                !WalkSurface.Free(floor,s.Vehicle,carrier))continue;
                        }
                        Place(s,i,floor);
                        if(OwnsFeet(s,i))continue;
                    }
                    var target=s.transform.TransformPoint(regrouping?destination:cover);
                    bool ordered=WalkingOrder(s,i,ref target);
                    walks[i].Command(ordered,target);
                    var point=walks[i].Advance(s,i,!guard&&!ordered,ordered?null:carrier,
                        s.transform.TransformPoint(FootFor(i)),ordered?target:s.transform.TransformPoint(p),target,
                        Speed*Time.deltaTime*1.25f,!ordered&&Covering(i)||ready&&m.Turret.GetTarget()!=null,ref arrived,ref direction);
                    p=s.transform.InverseTransformPoint(point);
                    var motion=s.MemberMotion?[i];
                    if(motion!=null)
                    {
                        motion.PreviousGlobalWorld=motion.GlobalWorld;
                        motion.World=point;motion.GlobalWorld=point.ToGlobalPosition();
                        float moved=ParaFlight.Horizontal(motion.GlobalWorld-motion.PreviousGlobalWorld).magnitude;
                        motion.Speed=moved/Mathf.Max(.001f,Time.deltaTime);
                        motion.PreviousPhase=motion.Phase;motion.Phase+=moved*3.8f;
                        if(moved>0)motion.LastMoved=Time.time;
                    }
                }
                m.Part.transform.localPosition=p;
                // Keep the body upright on a sloping ramp; feet follow the path's
                // height while yaw follows its horizontal travel direction.
                direction.y=0;
                if(!standingUp&&direction.sqrMagnitude>.001f)m.Part.transform.localRotation=Quaternion.RotateTowards(m.Part.transform.localRotation,Quaternion.LookRotation(direction),(inCabin||GroundCarrier?240:120)*Time.deltaTime);
                if(animate)SoldierModel.Animate(m.Model,distance*4f+i*.65f,arrived||Covering(i)||standingUp||Time.time<WalkStart(i)?0:1,false,false);
            }
            s.UpdateExposure();
            SyncExit(s);
        }
        private void RecoverOutside(Squad s,Aircraft carrier)
        {
            // The surviving members already have supported feet. Dropping
            // them into a new flight would force an unnecessary second landing.
            s.RefreshCasualties(false);
            Finish(s);
        }
        internal static void Finish(Squad s)
        {
            bool exiting=s.Deployment!=null;
            if(s.Deployment?.walks!=null)
                for(int i=0;i<s.Deployment.walks.Length;i++)s.Deployment.walks[i].Cancel();
            var feet=Array.ConvertAll(s.Members,m=>m.Part.transform.position);var facing=Array.ConvertAll(s.Members,m=>m.Part.transform.rotation);
            Vector3 center=Vector3.zero;int count=0;for(int i=0;i<s.Members.Length;i++)if(!s.Members[i].Model.Dead&&s.Members[i].Part.hitPoints>0){center+=feet[i];count++;}
            if(count>0){center/=count;Vector3 support;if(WalkSurface.Ground(center,s.Vehicle,null,Plugin.GroundHeight.Value,out support))center=support;s.transform.position=center;s.Vehicle.rb.position=center;Cabin.PreserveWorldPoses(s,feet,facing);}
            uint carrierId=s.CarrierId;bool groundCarrier=s.Deployment?.GroundCarrier==true;
            s.SetMode(SquadMode.Ground,0,0);s.Deployment=null;Cabin.PreserveWorldPoses(s,feet,facing);MemberNavigation.Reset(s);s.RefreshCasualties();if(count>0)AssemblyAreas.Remember(s,s.transform.position);
            if(groundCarrier)GroundTransport.Dismounted(s,carrierId);
            if(exiting&&count>0)MemberNavigation.AfterExit(s);
        }
    }
}
