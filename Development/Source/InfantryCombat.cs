using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class InfantryCombat
    {
        internal const float SearchRange=100f;
        private static readonly float[] CoverDistances={12f,24f,40f,60f,80f,SearchRange};
        private static readonly float[] CoverBearings={0f,30f,-30f,60f,-60f,90f,-90f,120f,-120f,150f,-150f,180f};

        private static readonly Vector2[] CoverOffsets={
            new Vector2(0,3),new Vector2(-3,0),new Vector2(3,0),
            new Vector2(-4,3),new Vector2(4,3),new Vector2(0,6)
        };
        internal bool UnderFire { get; private set; }
        internal Vector3 CoverOffset { get; private set; }
        internal ushort FlankMask { get; private set; }
        internal ushort ProneMask { get; private set; }
        internal bool Returning { get; private set; }
        internal GlobalPosition[] CoverFeet { get; private set; }
        internal byte[] CoverPoses { get; private set; }
        internal Unit Attacker => attacker;
        internal bool PausedAdvance { get; private set; }
        private float nextContact,impactUntil;
        private float underFireUntil,coverUntil,distantCoverUntil,nextCover,nextFlank,nextStance,nextShelter;
        private float manualCoverUntil,nextManualCover;
        private float lastGroundContact=float.NegativeInfinity;
        private Unit groundContact;
        internal bool WalkingToCover { get; private set; }
        private GlobalPosition previousGoal;
        private bool resumeGoal,building,passiveShelter;
        private float coverTravelUntil;
        private int pressure;
        private SoldierCover.Watch coverWatch;
        private Unit attacker;
        private readonly SquadMorale morale=new SquadMorale();
        private bool moraleWalk;
        internal float MoraleRestUntil {get; private set;}

        internal void Hit(Squad squad,Member victim,Unit source)
        {
            if(!Plugin.CombatReactions.Value||squad.Mode!=SquadMode.Ground||
               source==null||source==squad.Vehicle||source.HQ.Value==null||
               squad.Vehicle.HQ.Value==null||source.HQ.Value==squad.Vehicle.HQ.Value)return;
            pressure=UnderFire?Mathf.Min(4,pressure+1):1;
            victim.Street.Notice(victim,source.transform.position,true);
            impactUntil=Mathf.Max(impactUntil,Time.time+5f);
            underFireUntil=Mathf.Max(underFireUntil,impactUntil);
            attacker=source;
            if(source is GroundVehicle)RecordGroundContact(source);
            Set(true,CoverOffset);
            if(WalkingToCover||FlankMask!=0||UrbanShelter.IsApproaching(squad)||!CanMove(squad)||victim.Model.Dead||victim.Part.hitPoints<=0)return;
            if(pressure>=2&&Time.time>=nextShelter)
            {
                nextShelter=Time.time+4f;
                if(UrbanShelter.TryTakeCombatCover(squad))return;
            }
            if(CoverFeet!=null||Time.time<nextCover)return;
            nextCover=Time.time+9f;
            if(AssignCover(squad,source))return;
            Vector3 offset=FindCover(squad,victim,source);
            if(offset.sqrMagnitude<.01f)return;
            coverUntil=Time.time+4f;
            Set(true,offset);
            MemberNavigation.Wake(squad);
        }

        internal void NearImpact(Squad squad)
        {
            pressure=UnderFire?Mathf.Min(4,pressure+1):1;
            impactUntil=Mathf.Max(impactUntil,Time.time+2f);
            underFireUntil=Mathf.Max(underFireUntil,impactUntil);
            if(UnderFire)return;
            Set(true,CoverOffset);
            CombatIdleBudget.WakeNow(squad);
        }

        internal static bool HasManualRoute(Squad squad) =>
            squad.ManualDestination&&(squad.HasDestination||squad.BlockedRetryAt>0);

        internal bool ManualCoverActive(Squad squad) =>
            HasManualRoute(squad)&&Time.time<manualCoverUntil;

        private void RecordGroundContact(Unit source)
        {
            groundContact=source;
            lastGroundContact=Time.time;
        }

        internal bool HasRecentGroundContact(Squad squad) =>
            Time.time-lastGroundContact<=4f&&groundContact!=null&&!groundContact.disabled&&
            groundContact.HQ.Value!=null&&groundContact.HQ.Value!=squad.Vehicle.HQ.Value;

        internal static bool CanMove(Squad squad, bool requireAutonomy=true, bool allowManual=false)
        {
            bool reactingToManual=allowManual&&HasManualRoute(squad);
            if(squad.ShelterSlots!=null||requireAutonomy&&!squad.AutonomousObjectives&&!reactingToManual||
               squad.EditorHold||squad.HasPendingManualOrder||squad.GroundPickupCarrier!=null||
               !reactingToManual&&(squad.ManualDestination||MapRoutes.Count(squad)>0)||
               EditorWaypoints.Owns(squad)||squad.Engagement!=null||
               squad.ChargeOrder!=null||Motorbikes.Riding(squad)||SFRescue.Owns(squad)||
               IndirectFire.Owns(squad)||MortarOrders.HasMission(squad)||
               EngineeringWork.Backing(squad)||Time.time<squad.SafeDropUntil)return false;
            foreach(var member in squad.Members)
                if(!member.Model.Dead&&member.Part.hitPoints>0&&Emplacements.CrewServed(squad,member))return false;
            return true;
        }

        private void ReactAlongManualRoute(Squad squad)
        {
            if(Time.time>=underFireUntil||Time.time<nextManualCover||!(attacker is GroundVehicle)||attacker.disabled||
                !CanMove(squad,allowManual:true))return;
            nextManualCover=Time.time+4f;
            // These reactions move members around a stationary squad anchor.
            // They never rewrite the waypoint or dispose of its planned path.
            bool entered=UrbanShelter.TryTakeCombatCover(squad,manualRoute:true);
            bool individual=!entered&&AssignCover(squad,attacker);
            if(!entered&&!individual&&pressure<2)return;
            manualCoverUntil=Time.time+(entered?18f:individual?8f:3f);
            if(individual)coverUntil=manualCoverUntil;
            nextManualCover=manualCoverUntil+8f;
            InfantryDiagnostics.Event("manual_route_cover",squad,entered?"building":individual?"individual positions":"temporary suppression");
        }

        private bool AssignCover(Squad squad,Unit threat)
        {
            if(CoverFeet!=null)return true;
            var plan=SoldierCover.Assign(squad,threat);
            if(plan.Feet==null)return false;
            CommitCover(squad,threat,plan.Feet,plan.Poses);
            return true;
        }

        internal bool TryUseStreetCover(Squad squad)
        {
            if(CoverFeet!=null)return true;
            var plan=SoldierCover.Assign(squad,attacker);
            if(plan.Poses==null)return false;
            int protectedMembers=0;
            foreach(var pose in plan.Poses)if(pose!=0)protectedMembers++;
            if(protectedMembers<2)return false;
            CommitCover(squad,attacker,plan.Feet,plan.Poses);
            return true;
        }

        private void CommitCover(Squad squad,Unit threat,GlobalPosition[] feet,byte[] poses)
        {
            CoverFeet=feet;
            CoverPoses=poses;
            coverWatch=default;
            coverUntil=Time.time+12f;
            // Expiring a cover assignment must not manufacture a new contact.
            // A real hit or visible target can still extend the pressure time.
            underFireUntil=Mathf.Max(underFireUntil,coverUntil);
            Set(true,Vector3.zero);
            MemberNavigation.RefreshCover(squad);
            SquadNet.Dirty=true;
            InfantryDiagnostics.Event("individual_cover",squad,threat.unitName);
        }

        private void ClearCoverPosts(Squad squad)
        {
            if(CoverFeet==null)return;
            foreach(var m in squad.Members)IndividualCoverPose.Release(m);
            squad.ActiveCoverStances=false;
            CoverFeet=null;
            CoverPoses=null;
            MemberNavigation.Wake(squad);
            SquadNet.Dirty=true;
        }

        private Vector3 FindCover(Squad squad,Member victim,Unit source)
        {
            if(source is Aircraft||source is Missile)return Vector3.zero;
            var unit=squad.Vehicle;
            Vector3 from=source.transform.position+Vector3.up*.9f;
            Vector3 at=victim.Part.transform.position;
            Vector3 away=at-from;away.y=0f;
            if(away.sqrMagnitude<1f||away.sqrMagnitude>1000f*1000f||
               !ShotPath.Segment(from,at+Vector3.up*.9f,source,unit))return Vector3.zero;
            away.Normalize();
            var across=Vector3.Cross(Vector3.up,away);
            foreach(var choice in CoverOffsets)
            {
                var offset=across*choice.x+away*choice.y;
                if(!WalkSurface.GroundNear(at+offset,unit,null,.04f,.55f,.55f,out var candidate)||
                   ShotPath.Segment(from,candidate+Vector3.up*.9f,source,unit))continue;
                bool reachable=true;
                foreach(var member in squad.Members)
                {
                    if(member.Model.Dead||member.Part.hitPoints<=0||FieldOperators.Detached(member))continue;
                    var start=member.Part.transform.position;
                    if(WalkSurface.Step(start,start+offset,unit,null,.04f,out _))continue;
                    reachable=false;
                    break;
                }
                if(reachable)return offset;
            }
            if(Time.time>=nextShelter&&UrbanShelter.TryNearby(squad))
            {
                nextShelter=Time.time+4f;
                return Vector3.zero;
            }
            var root=squad.transform.position;
            foreach(float distance in CoverDistances)
            foreach(float bearing in CoverBearings)
            {
                var point=root+Quaternion.AngleAxis(bearing,Vector3.up)*away*distance;
                if(!TryCoverGround(squad,point,out var ground)||
                    ShotPath.Segment(from,ground+Vector3.up*.9f,source,unit))continue;
                if(WalkToCover(squad,ground,false))return Vector3.zero;
            }
            return Vector3.zero;
        }

        internal static bool TryCoverGround(Squad squad,Vector3 at,out Vector3 ground)
        {
            var start=squad.transform.position;
            float distance=new Vector2(at.x-start.x,at.z-start.z).magnitude;
            float elevation=distance*Mathf.Tan(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad)+.5f;
            at.y=start.y;
            return WalkSurface.GroundNear(at,squad.Vehicle,null,Plugin.GroundHeight.Value,elevation,elevation,out ground);
        }

        internal bool WalkToCover(Squad squad,Vector3 goal,bool useBuilding,bool idleApproach=false)
        {
            var start=squad.transform.position.ToGlobalPosition();
            var target=goal.ToGlobalPosition();
            if(WalkingToCover||!RoadRoute.DirectClear(squad,start,target)&&
               (!useBuilding||!StreetCorners.ShortAccess(squad,start.ToLocalPosition(),goal)))return false;

            previousGoal=squad.Destination;
            resumeGoal=squad.HasDestination||squad.BlockedRetryAt>0;
            if(!GroundMovement.SetDestination(squad,target,coverApproach:true))return false;

            WalkingToCover=true;
            building=useBuilding;
            passiveShelter=idleApproach;
            coverTravelUntil=Time.time+8f+Vector3.Distance(squad.transform.position,goal)/Motorbikes.Speed(squad)*2f;
            Set(UnderFire,Vector3.zero);
            if(ProneMask!=0){ProneMask=0;CombatProne.Apply(squad,0);}
            SquadNet.Dirty=true;
            SquadCommandUI.InvalidateMap();
            return true;
        }

        private void CancelCoverWalk(Squad squad)
        {
            if(!WalkingToCover)return;
            WalkingToCover=false;
            moraleWalk=false;
            squad.RememberHold();
            if(squad.LocalPath!=null)squad.LocalPath.Cancelled=true;
            squad.LocalPath=null;
            squad.Route=null;
            var here=squad.transform.position.ToGlobalPosition();
            squad.Destination=here;
            F.Set(squad.Vehicle,"destination",here);
            SquadNet.Dirty=true;
            SquadCommandUI.InvalidateMap();
        }

        internal void PreserveCoverObjective(Squad squad)
        {
            if(!WalkingToCover)return;
            if(resumeGoal&&!squad.HasPendingObjective)
                NavigationPolicy.RememberObjective(squad,previousGoal);
            CancelCoverWalk(squad);
        }

        private bool TickCoverWalk(Squad squad)
        {
            var delta=squad.Destination.ToLocalPosition()-squad.transform.position;
            delta.y=0f;
            bool canContinue=CanMove(squad,!passiveShelter)&&(building?Plugin.AutoUrbanShelter.Value:Plugin.CombatReactions.Value);
            if(canContinue&&squad.HasDestination&&Time.time<coverTravelUntil)
            {
                if(UnderFire)underFireUntil=Mathf.Max(underFireUntil,Time.time+.5f);
                return false;
            }

            bool reached=canContinue&&delta.sqrMagnitude<=1f;
            bool withdrawn=moraleWalk;
            CancelCoverWalk(squad);
            if(withdrawn)
            {
                if(resumeGoal&&!squad.HasPendingObjective)NavigationPolicy.RememberObjective(squad,previousGoal);
                MoraleRestUntil=Time.time+12f;
                if(reached)UrbanShelter.TryTakeCombatCover(squad);
                return !WalkingToCover;
            }
            if(resumeGoal&&CanMove(squad))
                GroundMovement.SetDestination(squad,previousGoal);
            if(reached&&building)
            {
                if(passiveShelter)UrbanShelter.TryTakeIdleCover(squad,arrived:true);
                else if(UnderFire)UrbanShelter.TryTakeCombatCover(squad);
            }
            if(reached&&!building)
            {
                distantCoverUntil=Time.time+4f;
                underFireUntil=Mathf.Max(underFireUntil,distantCoverUntil+.1f);
                nextCover=Mathf.Max(nextCover,distantCoverUntil);
                nextFlank=Mathf.Max(nextFlank,distantCoverUntil);
            }
            return reached&&!building;
        }

        // The returning members already walk back to their own CoverHome.
        // End the regroup when the last available walker reaches that spot.
        // Keep the existing deadline only for a newly blocked return path.
        private bool BackInPlace(Squad squad)
        {
            var motion=squad.MemberMotion;
            if(motion==null||motion.Length!=squad.Members.Length)return false;
            for(int i=0;i<motion.Length;i++)
            {
                if((FlankMask&(1<<i))==0)continue;
                var member=squad.Members[i];
                if(member?.Part==null||member.Part.hitPoints<=0||FieldOperators.Detached(member))continue;
                var state=motion[i];
                if(state==null||!state.Ready||!state.HasCoverGoal)return false;
                Vector3 delta=member.Part.transform.position-state.CoverHome.ToLocalPosition();
                if(Mathf.Abs(delta.y)>.65f||delta.x*delta.x+delta.z*delta.z>.65f*.65f)return false;
            }
            return true;
        }

        private bool TryFlank(Squad squad)
        {
            if(attacker==null||attacker.disabled||!(attacker is GroundVehicle enemy)||
                enemy.definition is VehicleDefinition def&&(def.vehicleType==VehicleType.AFV||def.vehicleType==VehicleType.MBT)||
                !NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value,attacker)||squad.AliveCount<4)return false;
            var at=squad.transform.position;
            var target=attacker.transform.position;
            var forward=target-at;forward.y=0f;
            float distance=forward.magnitude;
            if(distance<18f||distance>350f)return false;
            forward/=distance;
            var side=Vector3.Cross(Vector3.up,forward);
            float preference=(squad.Vehicle.persistentID.Id&1)==0?1f:-1f;
            for(int i=0;i<4;i++)
            {
                var offset=side*((i<2?9f:15f)*(i%2==0?preference:-preference))+forward*3f;
                ushort moving=0;
                for(int memberIndex=squad.Members.Length-1;memberIndex>=0;memberIndex--)
                {
                    var member=squad.Members[memberIndex];
                    if(!CombatProne.Qualified(squad,member)||FieldOperators.Detached(member))continue;
                    var start=member.Part.transform.position;
                    if(!WalkSurface.Step(start,start+offset,squad.Vehicle,null,.04f,out var foot)||
                        !ShotPath.Segment(foot+Vector3.up*1.05f,target+Vector3.up*.85f,squad.Vehicle,attacker))
                        continue;
                    moving|=(ushort)(1<<memberIndex);
                    if(Count(moving)>=Mathf.Min(4,squad.AliveCount/2))break;
                }
                if(Count(moving)<2)continue;
                FlankMask=moving;
                Returning=false;
                coverUntil=Time.time+9f;
                nextFlank=Time.time+22f;
                underFireUntil=Mathf.Max(underFireUntil,Time.time+10f);
                Set(true,offset);
                MemberNavigation.RefreshCover(squad);
                return true;
            }
            return false;
        }

        private static int Count(ushort bits)
        {
            int count=0;
            while(bits!=0){bits=(ushort)(bits&(bits-1));count++;}
            return count;
        }

        private void ObserveEngagement(Squad squad)
        {
            if(Time.time<nextContact||squad.HoldFire||squad.ShelterSlots!=null)return;
            nextContact=Time.time+.5f+squad.Vehicle.persistentID.Id%5*.04f;
            foreach(var member in squad.Members)
            {
                if(member.Part.hitPoints<=0||FieldOperators.Detached(member))continue;
                var target=member.Turret?.GetTarget();
                if(target==null||target.disabled)target=member.SecondaryTurret?.GetTarget();
                if(target==null||!(target is GroundVehicle)||target.disabled||target.HQ.Value==null||
                    target.HQ.Value==squad.Vehicle.HQ.Value)continue;
                var at=member.Part.transform.position+Vector3.up*1.1f;
                var point=target.transform.position+Vector3.up*.85f;
                if((point-at).sqrMagnitude>320f*320f||!ShotPath.Segment(at,point,squad.Vehicle,target))continue;
                if(!UnderFire)InfantryDiagnostics.Event("ground_contact",squad,target.unitName);
                attacker=target;
                RecordGroundContact(target);
                pressure=Mathf.Max(1,pressure);
                underFireUntil=Mathf.Max(underFireUntil,Time.time+4.5f);
                Set(true,CoverOffset);
                CombatIdleBudget.WakeNow(squad);
                break;
            }
        }

        private void ObserveMorale(Squad squad)
        {
            // Use damage/count state from the real game; smoke does not affect
            // vision, weapon accuracy, projectiles or any native damage logic.
            bool direct=Plugin.CombatReactions.Value&&UnderFire&&HasRecentGroundContact(squad);
            if(!morale.Observe(squad.AliveCount,squad.Members.Length,direct))return;
            MoraleCloud.Emit(squad);
            InfantryDiagnostics.Event("morale_smoke",squad,"squad strength below 60 percent");
            if(WalkingToCover||UrbanShelter.IsApproaching(squad)||squad.ShelterSlots!=null||
                !CanMove(squad,requireAutonomy:false))return;
            // Retreat is an ordinary game locomotion order in the opposite
            // direction of the squad's visual heading. Existing ground and
            // route validation prevents movement through obstacles/cliffs.
            var at=squad.transform.position;
            var backward=-squad.transform.forward;backward.y=0f;
            if(backward.sqrMagnitude<.01f)return;
            backward.Normalize();
            for(float distance=12;distance>=4;distance-=4)
            {
                if(!TryCoverGround(squad,at+backward*distance,out var ground))continue;
                if(!WalkToCover(squad,ground,false,idleApproach:!squad.AutonomousObjectives))continue;
                moraleWalk=true;ClearCoverPosts(squad);FlankMask=0;Returning=false;
                InfantryDiagnostics.Event("morale_withdraw",squad,"short backward movement using existing cover walk");
                return;
            }
            // Existing nearby cover behavior is the fallback where the game
            // navigation check refuses the short backward move.
            UrbanShelter.TryTakeCombatCover(squad);
        }
        internal bool Tick(Squad squad)
        {
            PausedAdvance=false;
            ObserveMorale(squad);
            if(WalkingToCover)return TickCoverWalk(squad);
            if(Time.time<MoraleRestUntil)return true;
            if(!Plugin.CombatReactions.Value)
            {if(UnderFire){Reset();CombatProne.Apply(squad,0);}return false;}
            ObserveEngagement(squad);
            if(!UnderFire)return false;
            // A cover assignment may outlast a target. Drop that reservation
            // and its hold timer without discarding pressure from genuine hits,
            // a new nearby impact, an ongoing crossing or a return animation.
            if(!ReferenceEquals(attacker,null)&&(attacker==null||attacker.disabled||
                attacker.HQ.Value==null||attacker.HQ.Value==squad.Vehicle.HQ.Value))
            {
                attacker=null;
                if(CoverFeet!=null)ClearCoverPosts(squad);
                if(FlankMask==0&&!UrbanShelter.IsApproaching(squad))
                {
                    if(CoverOffset.sqrMagnitude>.01f)Set(true,Vector3.zero);
                    distantCoverUntil=0;
                    underFireUntil=Mathf.Min(underFireUntil,Mathf.Max(impactUntil,Time.time+.45f));
                }
            }
            bool canMove=CanMove(squad);
            bool manual=HasManualRoute(squad);
            if(manual&&squad.ShelterSlots==null&&CoverFeet==null&&!UrbanShelter.IsApproaching(squad))
                ReactAlongManualRoute(squad);
            bool canContinueCover=canMove||ManualCoverActive(squad)&&CanMove(squad,allowManual:true);
            if(CoverFeet!=null&&(!canContinueCover||Time.time>=coverUntil||attacker==null||attacker.disabled))
                ClearCoverPosts(squad);
            else if(CoverFeet!=null)coverWatch.Update(squad,attacker,CoverFeet,CoverPoses);
            if(distantCoverUntil>Time.time&&canMove)
                return true;
            if(FlankMask!=0)
            {
                if(!canMove||Returning&&(Time.time>=coverUntil||BackInPlace(squad)))
                {
                    // Drop the artificial maneuver hold after contact ends.
                    // Another attacker or a recent real impact keeps priority.
                    if(Returning&&attacker==null)
                        underFireUntil=Mathf.Min(underFireUntil,Mathf.Max(impactUntil,Time.time+.45f));
                    FlankMask=0;Returning=false;
                    Set(true,Vector3.zero);
                    MemberNavigation.Wake(squad);
                }
                else if(!Returning&&(Time.time>=coverUntil||attacker==null||attacker.disabled))
                {
                    Returning=true;
                    coverUntil=Time.time+7f;
                    SquadNet.Dirty=true;
                    SquadCommandUI.InvalidateMap();
                    MemberNavigation.Wake(squad);
                }
                if(FlankMask!=0)underFireUntil=Mathf.Max(underFireUntil,Time.time+.35f);
            }
            else if(CoverOffset.sqrMagnitude>.01f&&(Time.time>=coverUntil||!canMove))Set(true,Vector3.zero);

            // The approach has its own finite budget. Don't release the reaction
            // halfway through a long walk, before it can hand off to shelter state.
            if(UrbanShelter.IsApproaching(squad)&&!squad.ExitBlocked&&squad.Passage?.Leaving!=true)
                underFireUntil=Mathf.Max(underFireUntil,Time.time+.5f);
            if(Time.time>=underFireUntil)
            {Reset();CombatProne.Apply(squad,0);return false;}

            if((attacker is GroundVehicle||pressure>=2)&&canMove&&FlankMask==0&&
                CoverFeet==null&&!UrbanShelter.IsApproaching(squad)&&CoverOffset.sqrMagnitude<.01f&&Time.time>=nextShelter)
            {
                nextShelter=Time.time+6f;
                bool buildingCover=UrbanShelter.TryTakeCombatCover(squad);
                if(buildingCover&&WalkingToCover)return false;
                if(!buildingCover&&Time.time>=nextCover)
                {
                    nextCover=Time.time+9f;
                    AssignCover(squad,attacker);
                }
            }
            if(CoverFeet==null&&FlankMask==0&&!UrbanShelter.IsApproaching(squad)&&CoverOffset.sqrMagnitude<.01f&&canMove&&pressure>=2&&Time.time>=nextFlank)
            {
                nextFlank=Time.time+4f;
                if(!UrbanShelter.IsApproaching(squad)&&CoverOffset.sqrMagnitude<.01f)TryFlank(squad);
            }
            PausedAdvance=squad.HasDestination&&!WalkingToCover&&
                (manual?canContinueCover:canMove&&(attacker is GroundVehicle||pressure>=2));
            if(Time.time>=nextStance)
            {
                nextStance=Time.time+.24f;
                ushort pose=pressure>=2?CombatProne.Choose(squad): (ushort)0;
                if(ProneMask!=pose)
                {
                    ProneMask=pose;
                    CombatProne.Apply(squad,pose);
                    SquadNet.Dirty=true;
                }
            }
            return PausedAdvance||CoverFeet!=null||CoverOffset.sqrMagnitude>.01f||UrbanShelter.IsApproaching(squad);
        }

        internal void ApproachShelter(Squad squad)
        {
            ClearCoverPosts(squad);
            coverUntil=Time.time+8f;
            underFireUntil=Mathf.Max(underFireUntil,coverUntil+.5f);
            Set(true,Vector3.zero);
            CombatProne.Apply(squad,0);ProneMask=0;
            MemberNavigation.RefreshCover(squad);
        }
        // Respect a player's request to leave a current post. A fresh hit on a
        // normal march can still trigger the existing manual-route reactions.
        internal void LeaveForOrder(Squad squad)
        {
            if(CoverFeet==null && ProneMask==0 && !UrbanShelter.IsApproaching(squad) &&
                squad.ShelterSlots==null && !WalkingToCover && CoverOffset.sqrMagnitude<.01f)return;
            nextManualCover=Time.time+4f;
            foreach(var m in squad.Members)IndividualCoverPose.Release(m);
            squad.ActiveCoverStances=false;
        }

        internal void Interrupt(Squad squad,bool clearManualCover=true)
        {
            if(clearManualCover){manualCoverUntil=0;MoraleRestUntil=0;}
            CancelCoverWalk(squad);
            ClearCoverPosts(squad);
            distantCoverUntil=0f;
            if(ProneMask!=0){ProneMask=0;CombatProne.Apply(squad,0);SquadNet.Dirty=true;}
            if(CoverOffset.sqrMagnitude<.01f)return;
            FlankMask=0;Returning=false;
            Set(UnderFire,Vector3.zero);
        }
        internal bool Threat(Unit target)=>UnderFire&&target!=null&&target==attacker;

        internal void ApplyRemote(bool underFire,Vector3 cover,ushort flank,ushort prone,bool returning,GlobalPosition[] feet,byte[] poses)
        {
            UnderFire=underFire;
            CoverOffset=cover;
            FlankMask=flank;ProneMask=prone;Returning=returning;CoverFeet=feet;CoverPoses=poses;
        }

        private void Set(bool underFire,Vector3 cover)
        {
            if(underFire==UnderFire&&cover==CoverOffset)return;
            UnderFire=underFire;
            CoverOffset=cover;
            SquadNet.Dirty=true;
            SquadCommandUI.InvalidateMap();
        }

        internal void Reset()
        {
            attacker=null;
            groundContact=null;
            lastGroundContact=float.NegativeInfinity;
            impactUntil=underFireUntil=coverUntil=distantCoverUntil=nextCover=nextFlank=nextStance=nextShelter=0;
            WalkingToCover=building=passiveShelter=resumeGoal=moraleWalk=false;
            CoverFeet=null;CoverPoses=null;
            PausedAdvance=false;pressure=0;FlankMask=ProneMask=0;Returning=false;
            Set(false,Vector3.zero);
        }
    }

    [HarmonyPatch(typeof(CombatAI),"AnalyzeTarget")]
    internal static class InfantryReturnFire
    {
        private static void Postfix(WeaponStation __0,Unit __1,TrackingInfo __2,ref OpportunityThreat __result)
        {
            if(__result.opportunity<=0||__0?.WeaponInfo==null||__1==null||!Catalog.Is(__1.definition)||
               __2==null||!__2.TryGetUnit(out var target))return;
            var squad=__1.GetComponent<Squad>();
            if(squad!=null&&squad.Server&&squad.Combat.Threat(target)&&
               NativeContacts.KnownEnemy(__1.HQ.Value,target))
                __result=new OpportunityThreat(__result.opportunity*1.35f,__result.threat);
        }
    }

    [HarmonyPatch(typeof(WeaponStation),"CalcOpportunityThreat")]
    internal static class InfantryPrecisionAcquisition
    {
        private static void Postfix(WeaponStation __instance,UnitDefinition __0,Unit __1,ref OpportunityThreat __result)
        {
            if(!Catalog.Is(__0)||__1==null||!Catalog.Is(__1.definition))return;
            var gun=__instance.WeaponInfo?.shortName;
            if(gun==".50"||gun=="7.62 DMR")
                __result=new OpportunityThreat(Mathf.Max(.18f,__result.opportunity),__result.threat);
        }
    }
}
