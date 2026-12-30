using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class DroneStrike
    {
        private static readonly RaycastHit[] hits = new RaycastHit[32];
        private const float CommitDistance=265f, NormalCommitDistance=320f, ReacquisitionSeconds=45f;
        private static readonly System.Reflection.MethodInfo reportKilled = AccessTools.Method(typeof(Unit), "ReportKilled");

        internal static Unit ReportedTarget(FactionHQ hq, uint id)
        {
            var target=ActiveTarget(hq,id);
            return Known(hq,target)?target:null;
        }

        private static bool Known(FactionHQ hq,Unit target)=>
            target!=null&&(target.HQ.Value==hq||
                hq.trackingDatabase.TryGetValue(target.persistentID,out var report)&&report!=null&&
                (report.Observed()||target is Building));

        private static Unit ActiveTarget(FactionHQ hq,uint id)
        {
            if(hq==null||id==0||!new PersistentID{Id=id}.TryGetUnit(out var target)||
                target==null||target.disabled||target.SavedUnit is SavedScenery{indestructible:true})
                return null;
            var squad = target.GetComponent<Squad>();
            if (squad != null && (squad.Mode != SquadMode.Ground || squad.AliveCount == 0)) return null;
            var emplacement = target.GetComponent<FieldWeapon>();
            return emplacement != null && FieldCabin.CarrierId(emplacement) != 0 ? null : target;
        }

        internal static string Assign(FactionHQ hq,uint id,uint targetId)=>Assign(hq,id,targetId,out _);

        internal static string Assign(FactionHQ hq,uint[] ids,uint targetId)
        {
            if(ids.Length==1)return Assign(hq,ids[0],targetId);
            int assigned=0;
            string firstRejection=null;
            foreach(uint id in ids.Distinct())
            {
                if(id==targetId)continue;
                var message=Assign(hq,id,targetId,out bool applied);
                if(applied)assigned++;
                else firstRejection??=message;
            }
            if(assigned==0)return firstRejection??"Select an active friendly recon drone.";
            string summary=targetId==0?$"Strike cancelled for {assigned} drones.":$"Strike assigned to {assigned} drones.";
            return firstRejection==null?summary:summary+" "+firstRejection;
        }

        internal static bool AssignSwarm(DroneFlight drone,Unit target)
        {
            Assign(drone.HQ,drone.Id,target.persistentID.Id,out bool accepted,true);
            return accepted;
        }

        private static string Assign(FactionHQ hq,uint id,uint targetId,out bool applied,bool swarm=false)
        {
            applied=false;
            if (!MissionManager.IsRunning || !ReconDrones.TryGet(id, hq, out var drone) ||
                drone.Airframe == null || drone.Airframe.Aircraft.disabled)
                return "Select an active friendly recon drone.";
            if (targetId == 0)
            {
                if (drone.StrikeTargetId == 0&&drone.Swarm==null) return "The drone has no active strike.";
                drone.Automatic?.Release();
                drone.Swarm=null;
                Clear(drone);
                applied=true;
                return "Drone strike cancelled. Resuming patrol.";
            }
            if(drone.ReconOnly)return "This drone carries reconnaissance equipment only.";
            if (id==targetId) return "A drone cannot strike itself.";
            if (drone.StrikeTargetId==targetId)
            {
                drone.Automatic?.Release();
                if(!swarm)drone.Swarm=null;
                applied=true;
                return "The drone is already assigned to that target.";
            }
            var target = ReportedTarget(hq, targetId);
            if (target == null) return "Select a friendly unit or a reported contact on the map.";
            float travelSeconds = Vector3.Distance(target.transform.position, drone.Position.ToLocalPosition()) / ReconDrones.Cruise;
            if (DroneFlightProfile.MinimumStrikeFuel(travelSeconds*ReconDrones.Cruise)>=DroneFlight.Duration-drone.Age)
                return "The drone cannot reach that target on its remaining endurance.";

            var contact=FindContact(target);
            if(contact==null)return "The drone cannot identify a valid impact surface on that contact.";

            if(!swarm||drone.Automatic?.Scout==true)drone.Automatic?.Release();
            if(!swarm)drone.Swarm=null;
            applied=true;
            drone.StrikeDeadline=Time.time+travelSeconds*1.5f+90f;
            drone.StrikeLastSeen=Time.time;
            drone.NextStrikeTrack=drone.StrikeRetryUntil=0;
            drone.StrikeSearch=drone.StrikeVisible=drone.StrikeReposition=drone.Terminal=false;
            drone.StrikeAge=0;
            drone.Waypoint=null;
            drone.AttackTime=0;
            drone.NextPower=drone.NextTerrain=0;
            drone.StrikeTargetId = targetId;
            drone.StrikeContact = contact;
            drone.StrikePoint = contact.bounds.center.ToGlobalPosition();
            SquadCommandUI.InvalidateMap();
            return "Drone strike assigned to " + target.unitName + ".";
        }

        internal static Collider FindContact(Unit target)
        {
            Collider contact = null;
            float best = 0;
            foreach (var collider in target.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || collider.isTrigger || WalkSurface.Owner(collider) != target) continue;
                if (!collider.TryGetComponent<IDamageable>(out _)||
                    collider.GetComponent<UnitPart>() is UnitPart part&&part.hitPoints<=0)continue;
                float area = collider.bounds.size.sqrMagnitude;
                if (contact != null && area <= best) continue;
                contact = collider;
                best = area;
            }
            return contact;
        }

        internal static void Clear(DroneFlight drone)
        {
            if (drone.StrikeTargetId == 0) return;
            drone.StrikeTargetId = 0;
            drone.StrikeContact = null;
            drone.StrikePoint = default;
            drone.StrikeAge=drone.AttackTime=0;
            drone.Terminal=drone.StrikeSearch=drone.StrikeVisible=drone.StrikeReposition=false;
            drone.Loiter = false;
            drone.NextTerrain = 0;
            SquadCommandUI.InvalidateMap();
        }

        // True when the strike stage supplied the flight update for this frame.
        internal static bool Advance(DroneFlight drone, Vector3 at, float dt)
        {
            if (drone.StrikeTargetId == 0) return false;
            var target=ActiveTarget(drone.HQ,drone.StrikeTargetId);
            if(Time.time>drone.StrikeDeadline||target==null||drone.Swarm!=null&&!drone.Swarm.Contains(target))
            {
                Clear(drone);
                return false;
            }

            UpdateTrack(drone,target,at);
            if(Time.time>drone.StrikeLastSeen+ReacquisitionSeconds)
            {
                Clear(drone);
                return false;
            }

            var aim=drone.StrikePoint.ToLocalPosition();
            bool airborne=target is Missile||target is Aircraft aircraft&&!aircraft.IsLanded();
            var offset=aim-at;
            var groundOffset=Vector3.ProjectOnPlane(offset,Vector3.up);
            float distance=airborne?offset.magnitude:groundOffset.magnitude;
            bool terminal=distance<=DroneFlightProfile.TerminalDistance;
            if(terminal!=drone.Terminal)drone.NextTerrain=drone.NextPower=0;
            drone.Terminal=terminal;
            drone.AttackTime+=dt;
            if(Time.time>=drone.NextPower)
            {
                drone.NextPower=Time.time+.42f;
                drone.AttackSpeed=DroneFlightProfile.StrikePower(distance,DroneFlight.Duration-drone.Age);
            }
            if(drone.StrikeReposition&&ContinueSetup(drone,at,aim,distance))return false;

            bool normal=drone.AttackMode==DroneAttackMode.Normal;
            float commitDistance=normal?NormalCommitDistance:CommitDistance;
            if(!drone.Committing)
            {
                bool searching=distance<commitDistance&&(!drone.StrikeVisible||Time.time<drone.StrikeRetryUntil);
                if(drone.StrikeSearch!=searching)drone.NextTerrain=0;
                drone.StrikeSearch=searching;
                if(searching||distance>commitDistance)return false;

                float descent=Mathf.Atan2(at.y-aim.y,Mathf.Max(1f,distance))*Mathf.Rad2Deg;
                var horizontal=Vector3.ProjectOnPlane(drone.Velocity,Vector3.up);
                bool ready=distance>1f&&(airborne?
                    Vector3.Angle(drone.Nose,offset)<42f&&Vector3.Angle(drone.Velocity,offset)<48f:
                    descent<=30f&&Vector3.Angle(drone.Direction,groundOffset)<22f&&Vector3.Angle(horizontal,groundOffset)<28f);
                if(!ready)
                {
                    if(distance<165f)BeginSetup(drone,at,aim);
                    return false;
                }
                if(!FirstHit(drone,at,aim,out var candidate)||candidate.collider==null||
                    WalkSurface.Owner(candidate.collider)!=target)return false;
            }
            else if(!drone.StrikeVisible||drone.StrikeAge>9f||PassedContact(drone,groundOffset,distance))
            {
                if(drone.StrikeVisible)BeginSetup(drone,at,aim);
                else RetryApproach(drone);
                return false;
            }

            var previousNose=drone.Nose;
            drone.StrikeAge+=dt;
            var delta=offset;
            if(airborne)
            {
                var velocity=TargetVelocity(target);
                delta+=velocity*Mathf.Min(.75f,distance/Mathf.Max(40f,drone.Speed));
            }
            var direction = delta.normalized;
            float yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            drone.Heading = Mathf.Repeat(Mathf.MoveTowardsAngle(drone.Heading, yaw, 100f * dt), 360f);
            float aimPitch=Mathf.Asin(direction.y)*Mathf.Rad2Deg;
            drone.Pitch = Mathf.MoveTowards(drone.Pitch, Mathf.Clamp(aimPitch,-DroneFlight.PitchLimit,DroneFlight.PitchLimit), 90f * dt);
            drone.Roll = Mathf.MoveTowards(drone.Roll, 0f, 90f * dt);
            float speed=Mathf.Min(drone.AttackSpeed,normal?90f:105f);
            drone.Speed=Mathf.MoveTowards(drone.Speed,speed,18f*dt);
            var motion=drone.Accelerate(previousNose*drone.Speed,dt,DroneFlight.StrikeAcceleration)*dt;
            var next=at+motion;

            if (FirstHit(drone, at, next, out var hit))
            {
                // A collision with something other than the designated unit ends the run.
                var part = hit.collider == null ? null : hit.collider.GetComponentInParent<UnitPart>();
                if (hit.collider!=null&&WalkSurface.Owner(hit.collider)==target&&
                    ActiveTarget(drone.HQ,drone.StrikeTargetId)==target)
                {
                    DroneImpact.Explode(drone,target,hit);
                    if(target!=null&&!target.disabled&&part!=null&&!(target is Ship)&&!ReconDroneAirframe.Is(target)&&
                        !(drone.Swarm!=null&&target is Building))
                        DestroyTarget(target,part,drone.Airframe.Aircraft.persistentID);
                }
                drone.Position = (hit.collider == null ? at : hit.point).ToGlobalPosition();
                drone.Age = DroneFlight.Duration;
            }
            else drone.Position = next.ToGlobalPosition();
            return true;
        }

        private static void UpdateTrack(DroneFlight drone,Unit target,Vector3 observer)
        {
            if(Time.time<drone.NextStrikeTrack)
            {
                if(drone.StrikeVisible&&drone.StrikeContact!=null)
                    drone.StrikePoint=drone.StrikeContact.bounds.center.ToGlobalPosition();
                return;
            }
            drone.NextStrikeTrack=Time.time+.20f;
            if(drone.StrikeContact==null||!drone.StrikeContact.enabled||
                drone.StrikeContact.GetComponentInParent<UnitPart>()?.hitPoints<=0)
                drone.StrikeContact=FindContact(target);
            var collider=drone.StrikeContact;
            drone.StrikeVisible=false;
            if(collider==null)return;

            Vector3 actual=collider.bounds.center;
            drone.StrikeVisible=(actual-observer).sqrMagnitude<=6200f*6200f&&
                FirstHit(drone,observer,actual,out var line)&&line.collider!=null&&WalkSurface.Owner(line.collider)==target;
            if(drone.StrikeVisible||Known(drone.HQ,target))
            {
                drone.StrikePoint=actual.ToGlobalPosition();
                drone.StrikeLastSeen=Time.time;
            }
        }

        private static Vector3 TargetVelocity(Unit target)=>
            ReconDrones.TryGet(target.persistentID.Id,target.HQ.Value as FactionHQ,out var flight)?
                flight.Velocity:target.rb!=null?target.rb.velocity:Vector3.zero;

        internal static bool TryAirApproach(DroneFlight drone,Vector3 at,out Vector3 approach)
        {
            approach=default;
            if(drone.StrikeSearch||drone.StrikeReposition||
                !new PersistentID{Id=drone.StrikeTargetId}.TryGetUnit(out var target)||
                !(target is Missile||target is Aircraft aircraft&&!aircraft.IsLanded()))return false;
            approach=drone.StrikePoint.ToLocalPosition();
            if(drone.StrikeVisible)
                approach+=TargetVelocity(target)*Mathf.Min(3f,Vector3.Distance(approach,at)/Mathf.Max(50f,drone.Speed));
            return true;
        }

        private static bool PassedContact(DroneFlight drone,Vector3 offset,float distance) =>
            distance<65f&&Vector3.Dot(Vector3.ProjectOnPlane(drone.Velocity,Vector3.up),offset)<0;

        private static void BeginSetup(DroneFlight drone,Vector3 at,Vector3 aim)
        {
            var away=Vector3.ProjectOnPlane(at-aim,Vector3.up).normalized;
            var heading=drone.Direction;
            var right=Vector3.Cross(Vector3.up,heading);
            float lateral=Vector3.Dot(right,away);
            float side=Mathf.Abs(lateral)<.1f?(drone.Id%2==0?1f:-1f):Mathf.Sign(lateral);
            float steer=away.sqrMagnitude>.01f&&Vector3.Dot(heading,away)<.10f?65f*side:0f;

            float leg=Mathf.Clamp(450f+Mathf.Max(0,at.y-aim.y-90f)*.62f,450f,870f);
            drone.StrikeSetupPoint=SetupPoint(at,aim,heading,leg,steer,side);
            drone.StrikeReposition=true;
            drone.StrikeAge=0;
            drone.StrikeSearch=false;
            drone.StrikeRetryUntil=0;
            drone.NextTerrain=0;
            SquadCommandUI.InvalidateMap();
        }

        private static GlobalPosition SetupPoint(Vector3 at,Vector3 aim,Vector3 forward,float leg,float steer,float side)
        {
            var direct=(at+Quaternion.AngleAxis(steer,Vector3.up)*forward*leg).ToGlobalPosition();
            if(ClearSetupLeg(at,aim,direct))return direct;

            // Check both sides before sending the aircraft on a course around
            // a building or a ridge. The existing terrain controller then flies it.
            foreach(float turn in new[]{65f,-65f,112f,-112f,180f})
            {
                var candidate=(at+Quaternion.AngleAxis(turn*side,Vector3.up)*forward*leg).ToGlobalPosition();
                if(ClearSetupLeg(at,aim,candidate))return candidate;
            }

            return ReconDrones.ValidPoint(direct)?direct:(at-forward*leg).ToGlobalPosition();
        }

        private static bool ClearSetupLeg(Vector3 at,Vector3 aim,GlobalPosition point)
        {
            if(!ReconDrones.ValidPoint(point))return false;
            var end=point.ToLocalPosition();
            end.y=Mathf.Min(at.y,aim.y+70f);
            return !Physics.Linecast(at,end,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore);
        }

        private static bool ContinueSetup(DroneFlight drone,Vector3 at,Vector3 aim,float range)
        {
            var remaining=Vector3.ProjectOnPlane(drone.StrikeSetupPoint.ToLocalPosition()-at,Vector3.up);
            if(remaining.sqrMagnitude>80f*80f)return true;
            if(at.y-aim.y>140f&&range<1150f)
            {
                var farther=(at+drone.Direction*300f).ToGlobalPosition();
                if(ClearSetupLeg(at,aim,farther))
                {
                    drone.StrikeSetupPoint=farther;
                    return true;
                }
            }
            drone.StrikeReposition=false;
            drone.NextTerrain=0;
            SquadCommandUI.InvalidateMap();
            return false;
        }

        private static void RetryApproach(DroneFlight drone)
        {
            drone.StrikeAge=0;
            drone.StrikeSearch=true;
            drone.StrikeRetryUntil=Time.time+3f;
            drone.NextTerrain=0;
        }

        private static void DestroyTarget(Unit target, UnitPart struck, PersistentID dealer)
        {
            var squad = target.GetComponent<Squad>();
            if (squad != null)
            {
                foreach (var member in squad.Members)
                    if (member.Part != null && member.Part.hitPoints > 0 && !FieldOperators.Detached(member))
                        FatalImpact(member.Part, dealer);
                squad.RefreshCasualties();
                return;
            }

            // Resolve a confirmed strike through the native critical-part
            // destruction path, even if the collider hit was on another part.
            foreach (var part in target.GetAllParts())
                if (part != null && part.hitPoints > 0 && F.Get<bool>(part, "criticalPart"))
                {
                    FatalImpact(part, dealer);
                    return;
                }

            // Custom units can have a damageable body without a critical part.
            float before = struck.hitPoints;
            FatalImpact(struck, dealer);
            if (target != null && !target.disabled && struck != null && struck.hitPoints < before)
            {
                reportKilled.Invoke(target, null);
                target.DisableUnit();
            }
        }

        private static void FatalImpact(UnitPart part, PersistentID dealer) =>
            part.TakeDamage(0, 0, 0, 0, Mathf.Max(1f, part.hitPoints), dealer);

        private static bool FirstHit(DroneFlight drone, Vector3 from, Vector3 to, out RaycastHit nearest)
        {
            nearest = default;
            var delta = to - from;
            float distance = delta.magnitude;
            if (distance <= .001f) return false;
            int count = Physics.RaycastNonAlloc(from, delta / distance, hits, distance,
                WalkSurface.Mask|PhysicsLayers.CockpitMask|PhysicsLayers.CockpitAndExternalMask,QueryTriggerInteraction.Ignore);
            if (count == hits.Length) return true;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.distance >= closest || WalkSurface.Owner(hit.collider) == drone.Airframe.Aircraft) continue;
                nearest = hit;
                closest = hit.distance;
            }
            return nearest.collider != null;
        }
    }
}
