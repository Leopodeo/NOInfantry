using System;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One frozen controller at the staging point; only subordinate soldier parts walk.
    // Local path coordinates remain stable across floating-origin translations.
    internal sealed class Dismount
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
        private float nextDoorRefresh;private float allOutsideSince=-1;
        private BayDoor[] heldDoors;
        internal RampSurface RampSupport;
        private ExitWalk[] walks;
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
        {return Supported(a)&&!PrimroseCompatibility.Is(a.definition)&&(KarTransport.Is(a.definition)||(Transport.IsIbis(a.definition)?Plugin.AnimatedIbisDismount.Value:Plugin.AnimatedDismount.Value));}
        internal static BayDoor[] RampDoors(Aircraft a)
        {if(a!=null&&PrimroseCompatibility.Is(a.definition))return PrimroseCompatibility.Doors(a);var cached=DeploymentGeometry.For(a);return cached==null?new BayDoor[0]:cached.Doors;}
        internal static bool TryAnchors(Aircraft a,out Vector3 entry,out Vector3 exit)
        {
            if(a!=null&&PrimroseCompatibility.Is(a.definition))return PrimroseCompatibility.Anchors(a,out entry,out exit);
            if(a!=null&&KarTransport.Is(a.definition))return KarTransport.Anchors(a,out entry,out exit);
            entry=exit=Vector3.zero;var e=DeploymentGeometry.For(a);
            if(e==null||e.Normal==null||e.Ramp==null||e.Mesh==null)return false;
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

        internal static bool Begin(Squad s,Aircraft carrier)
        {
            if(!s.Server||!Enabled(carrier)||!Transport.GroundSafe(carrier)||s.Mode==SquadMode.Deploying)return false;
            Vector3 entry,exit,step;int portal=Motorbikes.Is(s.Spec)?0:DoorAssignments.Pick(carrier,DoorOperation.Ground,s);
            if(Motorbikes.Is(s.Spec)&&!Motorbikes.RampAvailable(carrier))return false;
            if(!DoorRouting.Geometry(carrier,portal,false,out entry,out exit,out step))
            {Plugin.Log.LogWarning(carrier.definition.unitName+" ramp anchors unavailable; retained safe ground deployment.");return false;}
            if(portal!=0)
            {
                Vector3 inside,outside,landing;
                if(DoorRouting.Geometry(carrier,portal,true,out inside,out outside,out landing))
                {
                    float radius=1;for(int i=0;i<s.Members.Length;i++)radius=Mathf.Max(radius,GroundFormation.CompactSlot(i,s.Members.Length).magnitude);
                    var outward=carrier.transform.right*portal;var tangent=carrier.transform.forward;Vector3 center;
                    var desired=landing+outward*(radius+8)+tangent*((NextSector(carrier)/3)*Mathf.Max(7,radius*2));
                    if(WalkSurface.GroundNear(desired,s.Vehicle,carrier,Plugin.GroundHeight.Value,2,3,out center)&&WalkSurface.Free(center,s.Vehicle,carrier))
                    {var feet=s.Members.Select(m=>m.Part.transform.position).ToArray();var yaw=s.Members.Select(m=>m.Part.transform.rotation).ToArray();s.Vehicle.rb.position=center;s.transform.position=center;Cabin.PreserveWorldPoses(s,feet,yaw);}
                    else throw new InvalidOperationException("Side-door regroup area blocked; reposition the aircraft.");
                }
            }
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
            s.Deployment=new Dismount{Portal=portal,Entry=s.transform.InverseTransformPoint(entry),Exit=s.transform.InverseTransformPoint(exit),Started=Time.time,Interval=DeploymentTempo.Duration(Plugin.DismountInterval.Value),Speed=Motorbikes.Is(s.Spec)?3f:DeploymentTempo.Walking,DoorDelay=DefaultDoorDelay,CoverSector=NextSector(carrier),CabinStarts=cabinStarts,Standing=standing,CabinRight=s.transform.InverseTransformDirection(carrier.transform.right)};
            s.SetMode(SquadMode.Deploying,carrier.persistentID.Id,s.SeatOffset);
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
        {var goal=GroundFormation.DeploymentSlot(squad,member);return RampDistance+(HotDrop?Vector3.Distance(StepOff+ExitRight*(LaneOffset(squad,member)*1.8f),TrailPoint(member))+Vector3.Distance(TrailPoint(member),goal):Vector3.Distance(StepOff,goal));}
        private float Distance(int member){return Ready&&ReleaseTimes!=null&&ReleaseTimes[member]>=0?Mathf.Max(0,Time.time-ReleaseTimes[member])*Speed:0;}
        internal float CabinLength(int member)
        {
            if(CabinStarts==null)return 0;
            float lane=GuardSides!=null&&member<GuardSides.Length&&GuardSides[member]!=0?
                GuardSides[member]*Mathf.Clamp(RampClearance*.70f,.12f,.55f):0f;
            return Cabin.WalkLength(CabinStarts[member],Entry+ExitRight*lane,PathRight);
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
        {return Standing!=null&&Standing[member]?1f:!Ready?PreparationStand(member):Ready?Mathf.Clamp01((Time.time-WalkStart(member))/Mathf.Max(.01f,StandDuration(member))):0f;}
        internal float RampDistance {get{return Vector3.Distance(Entry,Exit)+Vector3.Distance(Exit,StepOff);}}
        private float CoverDistance(int member)
        {return RampDistance+Vector3.Distance(StepOff,GuardPoint(member));}
        internal bool Covering(int member)
        {return Ready&&GuardSides!=null&&GuardSides[member]!=0&&(RegroupAt<0||Time.time<RegroupAt)&&Distance(member)>=CoverDistance(member);}
        internal bool Outside(int member){return Ready&&ReleaseTimes!=null&&ReleaseTimes[member]>=0&&Time.time>=ReleaseTimes[member]&&Distance(member)>=RampDistance;}
        internal bool AtRegroup(Squad squad,int member)
        {
            if(!Ready||ReleaseTimes==null||ReleaseTimes[member]<0)return false;
            return Distance(member)>=AssemblyDistance(squad,member);
        }
        internal static bool HotPathsSafe(Aircraft carrier)
        {Vector3 entry,exit;if(!TryAnchors(carrier,out entry,out exit))return false;var rear=-carrier.transform.forward;foreach(int side in new[]{-1,1}){var guard=exit+carrier.transform.right*(side*5.5f)+rear*3.1f;var trail=exit+carrier.transform.right*(side*4.2f)+rear*4.9f;if(!ClearLeg(exit,guard,carrier)||!ClearLeg(exit,trail,carrier))return false;}return true;}
        internal bool CombatReady(int member){return Covering(member);}
        internal int Inside(Squad squad)
        {return Enumerable.Range(0,squad.Members.Length).Count(i=>!squad.Members[i].Model.Dead&&squad.Members[i].Part.hitPoints>0&&!Outside(i));}
        private static bool ClearLeg(Vector3 from,Vector3 to,Aircraft carrier)
        {
            int steps=Mathf.Max(1,Mathf.CeilToInt(Vector2.Distance(new Vector2(from.x,from.z),new Vector2(to.x,to.z))));Vector3 previous=Vector3.zero;
            for(int step=0;step<=steps;step++)
            {
                Vector3 point=Vector3.Lerp(from,to,(float)step/steps),ground;
                if(!WalkSurface.Ground(point,null,carrier,.04f,out ground)||!WalkSurface.Free(ground,null,carrier))return false;
                if(step>0&&(Mathf.Abs(ground.y-previous.y)>.65f||!WalkSurface.Segment(previous,ground,null,carrier)))return false;
                previous=ground;
            }
            return true;
        }
        internal static bool ClearAssemblyPaths(Aircraft carrier,Vector3 staging,int members)
        {
            Vector3 entry,exit;if(!TryAnchors(carrier,out entry,out exit))return false;
            var rotation=Quaternion.Euler(0,carrier.transform.eulerAngles.y,0);
            for(int member=0;member<members;member++)
            {
                Vector3 end=staging+rotation*GroundFormation.CompactSlot(member,members);
                if(!ClearLeg(exit,end,carrier))return false;
            }
            foreach(int side in new[]{-1,1})if(!ClearLeg(exit,exit+rotation*new Vector3(side*2.8f,0,-1.8f),carrier))return false;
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
            for(int i=0;i<squad.Members.Length;i++){Vector3 direction;Cabin.Walk(CabinStarts[i],Entry+ExitRight*LaneOffset(squad,i),PathRight,0,out direction);direction.y=0;TurnSeconds[i]=direction.sqrMagnitude<.001f?0:Vector3.Angle(squad.Members[i].Part.transform.forward,squad.transform.TransformDirection(direction))/180f+.08f;}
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
                if(!squad.Server&&prepRanks[i]<0&&CabinStarts!=null)
                {
                    m.Part.transform.localPosition=CabinStarts[i];
                    SoldierModel.Animate(m.Model,0,0,false,false);
                    continue;
                }
                if(prepRanks[i]<0)continue;
                float stand=PreparationStand(i),walk=Mathf.Max(0,Time.time-Started-prepRanks[i]*.35f-DeploymentTempo.Duration(.8f)-.8f)*Speed;
                float side=Vector3.Dot(CabinStarts[i]-Entry,PathRight)<0?-1:1;var rear=Exit-Entry;rear.y=0;rear=rear.sqrMagnitude>.01f?rear.normalized:-Vector3.forward;var threshold=Entry-rear*.65f;Vector3 direction;
                m.Part.transform.localPosition=Cabin.Walk(CabinStarts[i],threshold,PathRight,walk,out direction);direction.y=0;
                if(stand>=1&&direction.sqrMagnitude>.001f)m.Part.transform.localRotation=Quaternion.RotateTowards(m.Part.transform.localRotation,Quaternion.LookRotation(direction),240*Time.deltaTime);
                SoldierModel.Animate(m.Model,walk*4,stand<1||walk<=0?0:1,false,false);
            }
        }
        private float LaneOffset(Squad squad,int i)
        {return GuardSides[i]!=0?GuardSides[i]*Mathf.Clamp(RampClearance*.70f,.12f,.55f):ExitFlow.GroundOffset(squad.Vehicle.persistentID.Id,BatchId,i,Plugin.GroundExitSpread.Value,RampClearance);}
        private Vector3 GroundPath(Squad s,int i,Vector3 goal,float distance,float lane,out Vector3 direction,bool guard)
        {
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
                    if(remoteCarrier!=null&&Portal==0&&GameManager.IsLocalAircraft(remoteCarrier))
                    {
                        // The owning client must unlatch and hold its own physical AeroPart.
                        // A remote observer still follows normal native replication.
                        if(heldDoors==null)heldDoors=RampDoors(remoteCarrier).Where(d=>d is CargoRamp).ToArray();
                        Transport.HoldDeploymentDoors(heldDoors);
                    }
                    if(remoteCarrier!=null&&Time.time>=nextDoorRefresh)
                    {
                        if(Portal!=0)IbisDoors.Hold(remoteCarrier,Portal);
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
                        if(ReleaseTimes==null||!Enumerable.Range(0,s.Members.Length).Any(i=>ReleaseTimes[i]>=0&&Time.time>=ReleaseTimes[i]))
                        {int seat=Transport.ReturnSeat(carrier,s);s.Deployment=null;s.SetMode(SquadMode.Carried,carrier.persistentID.Id,seat);RecoveredCargo.Sync();return;}
                        Finish(s);Plugin.Log.LogWarning("Dismount interrupted before aircraft clearance; legacy staging recovery used. Remain landed until the all-clear notice.");return;
                    }
                    if(Portal==0){if(heldDoors==null)heldDoors=RampDoors(carrier);Transport.HoldDeploymentDoors(heldDoors);}else IbisDoors.Hold(carrier,Portal);
                    if(!Ready)UnloadBatches.Prepare(s,carrier);
                }
                else heldDoors=null;

            }
            bool hiddenCabin=KarTransport.Carries(s.CarrierId);
            if(!Ready){PrepareCabin(s,hiddenCabin);return;}
            if(walks==null||walks.Length!=s.Members.Length)walks=new ExitWalk[s.Members.Length];
            bool animate=InfantryViewCache.Near(s.transform.position,Plugin.AnimationDistance.Value);
            bool complete=true;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];if(m.Model.Dead)continue;
                // A sealed batch can briefly transmit an unassigned member. Keep
                // that passenger in its own seat, not stacked at the ramp entrance.
                if(!s.Server&&ReleaseTimes[i]<0&&CabinStarts!=null)
                {
                    Visibility(m,!hiddenCabin&&!GroundCarrier);m.Hitbox.enabled=false;
                    m.Part.transform.localPosition=CabinStarts[i];
                    if(animate)SoldierModel.Animate(m.Model,0,0,false,false);
                    complete=false;continue;
                }
                float distance=Distance(i);
                bool visible=hiddenCabin?Outside(i):!GroundCarrier||Time.time>=ReleaseTimes[i];
                Visibility(m,visible);
                m.Hitbox.enabled=Outside(i);
                bool ready=CombatReady(i);if(!ready)CombatSafety.ReleaseTrigger(m.Weapon);
                m.Weapon.enabled=ready;m.Turret.SetStowed(!ready);
                if(!visible){complete=false;continue;}
                var destination=GroundFormation.DeploymentSlot(s,i);bool guard=GuardSides[i]!=0;
                var cover=guard?GuardPoint(i):destination;Vector3 direction=Vector3.forward;
                // A left guard should enter the left ramp lane from the start,
                // never veer right due to a random ground-exit offset.
                float rampOffset=LaneOffset(s,i);
                bool regrouping=guard&&RegroupAt>=0&&Time.time>=RegroupAt;
                bool inCabin=Time.time<ReleaseTimes[i]&&CabinStarts!=null;
                var p=inCabin?Cabin.Walk(CabinStarts[i],Entry+(guard?ExitRight*rampOffset:Vector3.zero),PathRight,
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
                else if(inCabin){ /* direction already computed by the common cabin path */ }
                else GroundPath(s,i,cover,distance,rampOffset,out direction,guard);
                // Keep the side-wall seat's original inward-facing yaw throughout
                // Sit and StandUp. Only turn toward the aisle once fully upright.
                bool standingUp=inCabin&&Standing!=null&&!Standing[i]&&StandProgress(i)<1f;
                if(ready&&m.Turret.GetTarget()!=null){direction=s.transform.InverseTransformDirection(m.Turret.transform.forward);direction.y=0;}
                if(!inCabin&&(regrouping||distance>=RampDistance))
                {
                    new PersistentID{Id=s.CarrierId}.TryGetUnit(out Unit carrier);
                    var point=walks[i].Advance(s,i,!guard||regrouping,carrier,s.transform.TransformPoint(StepOff),
                        s.transform.TransformPoint(p),s.transform.TransformPoint(regrouping?destination:cover),
                        Speed*Time.deltaTime*1.25f,Covering(i)||ready&&m.Turret.GetTarget()!=null,ref arrived,ref direction);
                    p=s.transform.InverseTransformPoint(point);
                }
                if(!arrived)complete=false;
                m.Part.transform.localPosition=p;
                // Keep the body upright on a sloping ramp; feet follow the path's
                // height while yaw follows its horizontal travel direction.
                direction.y=0;
                if(!standingUp&&direction.sqrMagnitude>.001f)m.Part.transform.localRotation=Quaternion.RotateTowards(m.Part.transform.localRotation,Quaternion.LookRotation(direction),(inCabin||GroundCarrier?240:120)*Time.deltaTime);
                if(animate)SoldierModel.Animate(m.Model,distance*4f+i*.65f,arrived||Covering(i)||standingUp||Time.time<WalkStart(i)?0:1,false,false);
            }
            s.UpdateExposure();
            // A squad must not terminate the shared deployment while guards
            // still cover other squads. Release guards only after the entire
            // aircraft-wide group reaches its own rally slots.
            if(s.Server&&Enumerable.Range(0,s.Members.Length).All(i=>s.Members[i].Model.Dead||Outside(i)))
            {
                if(allOutsideSince<0)allOutsideSince=Time.time;
                // All survivors are physically outside. A path blocked after
                // release transfers to the normal walking controller in place.
                if(!complete&&Time.time-allOutsideSince>=40f)
                {
                    InfantryDiagnostics.Event("exit_walk_handoff",s,"outside, destination blocked");
                    RegroupAt=Time.time;
                    Finish(s);
                    MemberNavigation.FinishWalk(s);
                    return;
                }
            }
            if(complete&&s.Server&&RegroupAt>=0)Finish(s);
        }
        private void RecoverOutside(Squad s,Aircraft carrier)
        {
            // Carrier destruction must not teleport already-cleared survivors to
            // formation slots. Reuse individual landing/assembly at their actual feet.
            var positions=new Vector3[s.Members.Length];
            for(int i=0;i<positions.Length;i++)
                positions[i]=s.Members[i].Part.transform.position;
            s.Deployment=null;s.RefreshCasualties(false);
            if(s.AliveCount==0){Finish(s);return;}
            AirDrop.RecoverPositions(s,positions,carrier);
        }
        internal static void Finish(Squad s)
        {
            if(s.Deployment?.walks!=null)
                for(int i=0;i<s.Deployment.walks.Length;i++)s.Deployment.walks[i].Cancel();
            var feet=Array.ConvertAll(s.Members,m=>m.Part.transform.position);var facing=Array.ConvertAll(s.Members,m=>m.Part.transform.rotation);
            Vector3 center=Vector3.zero;int count=0;for(int i=0;i<s.Members.Length;i++)if(!s.Members[i].Model.Dead&&s.Members[i].Part.hitPoints>0){center+=feet[i];count++;}
            if(count>0){center/=count;Vector3 support;if(WalkSurface.Ground(center,s.Vehicle,null,Plugin.GroundHeight.Value,out support))center=support;s.transform.position=center;s.Vehicle.rb.position=center;Cabin.PreserveWorldPoses(s,feet,facing);}
            uint carrierId=s.CarrierId;bool groundCarrier=s.Deployment?.GroundCarrier==true;
            s.SetMode(SquadMode.Ground,0,0);s.Deployment=null;Cabin.PreserveWorldPoses(s,feet,facing);MemberNavigation.Reset(s);s.RefreshCasualties();if(count>0)AssemblyAreas.Remember(s,s.transform.position);
            if(groundCarrier)GroundTransport.Dismounted(s,carrierId);
        }
    }
}
