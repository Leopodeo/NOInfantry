using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class DroneFlight
    {
        internal uint Id;
        internal FactionHQ HQ;
        internal Player LaunchPilot;
        internal GlobalPosition Position, Patrol, RemotePosition;
        internal GlobalPosition? Waypoint;
        internal float Age, Heading, Pitch, Roll, Speed, DesiredY, NextTerrain, NextScan;
        internal float RemoteHeading, RemotePitch, RemoteRoll;
        internal bool Loiter,Terminal,Scouting,ReconOnly;
        internal DroneAssignment Automatic;
        internal ushort CruiseHeight=DroneFlightProfile.DefaultHeight;
        internal byte CruiseSpeed=DroneFlightProfile.DefaultCruise;
        internal DroneAttackMode AttackMode;
        internal float AttackTime,NextPower,AttackSpeed=ReconDrones.Cruise;
        internal uint StrikeTargetId;
        internal DroneSwarm Swarm;
        internal GlobalPosition StrikePoint,StrikeSetupPoint;
        internal Collider StrikeContact;
        internal float StrikeAge,StrikeDeadline,StrikeLastSeen,NextStrikeTrack,StrikeRetryUntil;
        internal bool StrikeSearch,StrikeVisible,StrikeReposition;
        internal bool Committing => StrikeAge > 0;
        internal Vector3 Velocity;
        internal Aircraft TubeCarrier;
        internal Vector3 TubeOrigin,TubeDirection;
        internal GlobalPosition PreviousTubeAnchor;
        internal DroneReleaseStyle ReleaseStyle;
        internal ReconDroneAirframe Airframe;
        internal float TerrainHeight;
        internal float TerrainSpeedLimit=float.PositiveInfinity;
        internal float CruiseCrestUntil;
        internal GlobalPosition CruiseCrest;
        internal DronePresentation View=>Airframe!=null?Airframe.View:null;
        internal byte Health=100;
        internal string HealthLabel=>Health+"% hull";
        internal const float Duration = 65f * 60f;
        internal const float PitchLimit=78f;
        internal const float FlightAcceleration=24f, LaunchAcceleration=32f, StrikeAcceleration=48f;

        internal Vector3 Accelerate(Vector3 desired,float dt,float limit)
        {
            Velocity=Vector3.MoveTowards(Velocity,desired,limit*dt);
            return Velocity;
        }
        internal int EnduranceSeconds => Mathf.CeilToInt(Mathf.Max(0, Duration - Age));
        internal string EnduranceLabel
        {
            get
            {
                int seconds = EnduranceSeconds;
                return seconds >= 60 ? (seconds / 60) + "m " + (seconds % 60).ToString("D2") + "s" :
                    seconds + "s";
            }
        }
        internal Vector3 Direction=>Quaternion.Euler(0,Heading,0)*Vector3.forward;
        internal Quaternion Attitude=>Quaternion.Euler(-Pitch,Heading,Roll);
        internal Vector3 Nose=>Attitude*Vector3.forward;
        internal string Label => (ReleaseStyle==DroneReleaseStyle.Rail&&!ReconOnly?"Strike Drone #":"Recon Drone #") + Id;
        internal string State => Age < 2f ? "Launching" : Committing ? "Final approach" : StrikeReposition ? "Repositioning for strike" : StrikeSearch ? "Reacquiring target" : Terminal ? "Terminal attack" :
            StrikeTargetId != 0 ? "Strike en route" : Scouting ? (Loiter?"Watching contact":"Scouting last report") : Waypoint.HasValue ? "Flying via waypoint" : Loiter ? "Patrolling" : "En route";
    }

    internal static class ReconDrones
    {
        internal const int PerFaction=48;
        private const int Limit=PerFaction*2;
        private const float PatrolRadius = 145f, ReconRadius=6200f;
        internal const float Cruise = 43f;
        internal const float TubeClearanceDistance=4.8f;
        private const float TubeClearanceTime=.32f;
        private static readonly Dictionary<uint, DroneFlight> flights = new Dictionary<uint, DroneFlight>();
        private static readonly List<uint> retired = new List<uint>();
        private static readonly List<Unit> contacts = new List<Unit>();
        private static readonly Dictionary<FactionHQ, Dictionary<PersistentID, float>> reports =
            new Dictionary<FactionHQ, Dictionary<PersistentID, float>>();
        private static readonly HashSet<FactionHQ> pulseFactions = new HashSet<FactionHQ>();
        private static readonly Dictionary<Aircraft, float> launchTime = new Dictionary<Aircraft, float>();
        private static float nextRefresh, pulseAt;

        internal static IEnumerable<DroneFlight> For(FactionHQ hq) => flights.Values.Where(d => hq != null && d.HQ == hq);
        internal static bool TryGet(uint id, FactionHQ hq, out DroneFlight drone)
        {
            return flights.TryGetValue(id, out drone) && hq != null && drone.HQ == hq;
        }

        internal static bool HasCapacity(FactionHQ faction,int count)
        {
            var reserved=DroneRackRelease.Reserved(faction);
            return flights.Count+reserved.total+count<=Limit&&For(faction).Count()+reserved.friendly+count<=PerFaction;
        }

        internal static bool Launch(Aircraft carrier, Vector3 position, FactionHQ hq, out string reason, DroneReleaseStyle style=DroneReleaseStyle.Tube,Vector3? releasedVelocity=null,float? releaseHeading=null,Player launchPilot=null,Vector3? tubeDirection=null,bool reservedRound=false,DroneAssignment assignment=null)
        {
            bool gravity=style==DroneReleaseStyle.Pallet;
            bool rail=style==DroneReleaseStyle.Rail;
            if(rail&&(assignment==null||!assignment.Active||!tubeDirection.HasValue||!releaseHeading.HasValue))
            {reason="No ground launch assignment.";return false;}
            if (!rail&&!gravity&&launchTime.TryGetValue(carrier, out var time) && Time.time < time)
            { reason = "Wait for the drone launch rail to clear."; return false; }
            if (!HasCapacity(hq,reservedRound?0:1))
            { reason = "Recon drone limit reached. Wait for an active drone to finish its patrol."; return false; }
            if (!rail&&(!gravity&&carrier.transform.up.y<.25f||Clearance(position)<8f))
            { reason = "Level the aircraft and climb clear of nearby terrain."; return false; }

            float yaw=Mathf.Repeat(releaseHeading??carrier.transform.eulerAngles.y,360f);
            Vector3 forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            var airframe=ReconDroneAirframe.Spawn(position,yaw,hq);
            if(airframe==null||airframe.Aircraft==null||!airframe.Aircraft.persistentID.IsValid)
            {reason="The native drone airframe could not launch.";return false;}
            uint id=airframe.Aircraft.persistentID.Id;
            var inherited=releasedVelocity??carrier.rb.GetPointVelocity(position);
            var initialVelocity=rail?tubeDirection.Value*9f:tubeDirection.HasValue
                ?inherited+tubeDirection.Value*(TubeClearanceDistance/TubeClearanceTime)
                :inherited+Vector3.down*(gravity?1.6f:2f);
            var drone = new DroneFlight {
                Id=id,HQ=hq,LaunchPilot=rail?null:launchPilot??carrier.Player,ReconOnly=rail&&assignment.Scout,Position=position.ToGlobalPosition(),
                Patrol=(position+forward*360f).ToGlobalPosition(),Heading=yaw,Speed=initialVelocity.magnitude,
                Pitch=rail?Mathf.Asin(tubeDirection.Value.y)*Mathf.Rad2Deg:gravity?-76f:-8f,ReleaseStyle=style,Velocity=initialVelocity,
                DesiredY = position.ToGlobalPosition().y,
                Airframe=airframe,TerrainHeight=Terrain(position)
            };
            if(!rail&&tubeDirection.HasValue)
            {
                drone.TubeCarrier=carrier;
                drone.TubeOrigin=carrier.transform.InverseTransformPoint(position);
                drone.TubeDirection=carrier.transform.InverseTransformDirection(tubeDirection.Value);
                drone.PreviousTubeAnchor=position.ToGlobalPosition();
            }
            if(!rail&&!gravity)launchTime[carrier]=Time.time+1.15f;
            flights.Add(id, drone);
            assignment?.Bind(drone);
            airframe.Position(drone);
            reason = null;
            SquadCommandUI.InvalidateMap();
            return true;
        }

        internal static string Order(FactionHQ hq, IEnumerable<uint> selected, GlobalPosition order, bool viaWaypoint=false)
        {
            if (!MissionManager.IsRunning) return "Drone orders are available during a mission.";
            if (!ValidPoint(order)) return "Choose a valid point on the map.";
            var destination = new GlobalPosition(order.x, 0, order.z);
            int updated = 0;
            bool mayExpire = false;
            foreach (uint id in selected.Distinct())
            {
                if (!TryGet(id, hq, out var drone)) continue;
                drone.Automatic?.Release();
                drone.Swarm=null;
                DroneStrike.Clear(drone);
                drone.Waypoint = viaWaypoint ? destination : (GlobalPosition?)null;
                if(!viaWaypoint)drone.Patrol=destination;
                drone.Loiter = false;
                updated++;
                var remaining = new Vector2(order.x - drone.Position.x, order.z - drone.Position.z);
                float distanceBudget = Mathf.Max(0, DroneFlight.Duration - drone.Age) * drone.CruiseSpeed / DroneFlightProfile.FuelRate(drone.CruiseSpeed) + PatrolRadius;
                mayExpire |= remaining.sqrMagnitude > distanceBudget * distanceBudget;
            }
            if (updated == 0) return "The selected drones are no longer available to your faction.";
            string message=viaWaypoint?(updated==1?"Drone waypoint assigned.":updated+" drone waypoints assigned."):
                (updated==1?"Drone patrol assigned.":updated+" drone patrols assigned.");
            SquadCommandUI.InvalidateMap();
            return message+(mayExpire?" A drone may run out of endurance en route.":"");
        }

        internal static bool ValidPoint(GlobalPosition point)
        {
            if (!(Mathf.Abs(point.x) < 120000 && Mathf.Abs(point.z) < 120000 && Mathf.Abs(point.y) < 20000)) return false;
            var settings = LevelInfo.i == null ? null : LevelInfo.i.LoadedMapSettings;
            return settings == null || settings.MapSize.x <= 0 ||
                Mathf.Abs(point.x) <= settings.MapSize.x * .5f && Mathf.Abs(point.z) <= settings.MapSize.y * .5f;
        }

        internal static void Tick()
        {
            var net = NetworkManagerNuclearOption.IsLoaded ? NetworkManagerNuclearOption.i : null;
            if (net==null || !MissionManager.IsRunning || !net.Server.Active && !net.Client.Active)
            {
                if (flights.Count > 0 || pulseFactions.Count > 0 || launchTime.Count > 0 || reports.Count>0) Reset();
                return;
            }
            bool host = net.Server.Active;
            if (!host && flights.Count>0 && GameManager.GetLocalPlayer<Player>(out var player))
            {
                foreach(var drone in flights.Values)
                    if(drone.HQ!=player?.HQ)retired.Add(drone.Id);
            }
            if(flights.Count==0&&pulseFactions.Count==0&&launchTime.Count==0)return;
            float elapsed = Mathf.Min(Time.deltaTime, .08f);
            foreach (var drone in flights.Values)
            {
                drone.Age += elapsed * (drone.Age<2f?1f:DroneFlightProfile.FuelRate(drone.Speed));
                if (host && (drone.Age >= DroneFlight.Duration || drone.HQ == null ||
                    drone.Airframe==null||!drone.Airframe.HasHull))
                { retired.Add(drone.Id); continue; }
                if(host)
                {
                    Advance(drone,elapsed);
                    // A native hit can remove the cockpit during this tick.
                    if(drone.Airframe==null||!drone.Airframe.HasHull){retired.Add(drone.Id);continue;}
                    drone.Airframe.Position(drone,elapsed);
                    drone.Health=(byte)Mathf.Clamp(Mathf.RoundToInt(drone.Airframe.Aircraft.cockpit.hitPoints),0,100);
                }
                else Smooth(drone,elapsed);
            }
            foreach (var id in retired) Remove(id);
            retired.Clear();
            if(host)DroneSwarm.Tick();
            if (!host || Time.unscaledTime < pulseAt) return;
            pulseAt = Time.unscaledTime + .22f;
            foreach (var drone in flights.Values) if (drone.HQ != null) pulseFactions.Add(drone.HQ);
            foreach (var hq in pulseFactions)
                if (hq != null) SquadNet.BroadcastFaction(hq, DroneNetwork.StateKind, DroneNetwork.Snapshot(hq));
            pulseFactions.RemoveWhere(hq => hq == null || !For(hq).Any()); // Includes one empty update after last expiry.
            foreach (var carrier in launchTime.Keys.Where(a => a == null || launchTime[a] <= Time.time).ToArray()) launchTime.Remove(carrier);
        }

        private static void Advance(DroneFlight drone, float dt)
        {
            Vector3 at = drone.Position.ToLocalPosition();
            if(drone.ReleaseStyle==DroneReleaseStyle.Rail&&drone.Age<DronePresentation.UnfoldTime)
            {
                drone.Speed=Mathf.MoveTowards(drone.Speed,Cruise,DroneFlight.LaunchAcceleration*dt);
                if(drone.Age>.32f)drone.Pitch=Mathf.MoveTowards(drone.Pitch,32f,24f*dt);
                drone.Velocity=drone.Nose*drone.Speed;
                TryMove(drone,at,at+drone.Velocity*dt);
                return;
            }
            if(drone.TubeCarrier!=null)
            {
                var carrier=drone.TubeCarrier;
                if(!carrier.disabled&&carrier.rb!=null)
                {
                    float travel=TubeClearanceDistance*Mathf.Clamp01(drone.Age/TubeClearanceTime);
                    var anchor=carrier.transform.TransformPoint(drone.TubeOrigin);
                    var globalAnchor=anchor.ToGlobalPosition();
                    var railDirection=carrier.transform.TransformDirection(drone.TubeDirection);
                    var clearPosition=anchor+railDirection*travel;
                    drone.Heading=carrier.transform.eulerAngles.y;
                    drone.Pitch=-8f;
                    var inherited=carrier.rb.GetPointVelocity(clearPosition);
                    if(carrier.rb.isKinematic&&Time.deltaTime>.0001f)
                        inherited=(globalAnchor-drone.PreviousTubeAnchor)/Time.deltaTime;
                    drone.PreviousTubeAnchor=globalAnchor;
                    drone.Velocity=inherited+railDirection*(TubeClearanceDistance/TubeClearanceTime);
                    drone.Speed=drone.Velocity.magnitude;
                    TryMove(drone,at,clearPosition);
                    if(drone.Age>=TubeClearanceTime)drone.TubeCarrier=null;
                    return;
                }
                drone.TubeCarrier=null;
            }
            if(drone.ReleaseStyle==DroneReleaseStyle.Pallet&&drone.Age<1.65f)
            {
                if(drone.Age<.47f)drone.Velocity+=Vector3.down*(9.81f*dt);
                else
                {
                    float lift=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.47f,1.65f,drone.Age));
                    var glide=drone.Direction*Mathf.Lerp(16f,Cruise,lift)+Vector3.up*Mathf.Lerp(-8f,2f,lift);
                    drone.Accelerate(glide,dt,DroneFlight.FlightAcceleration);
                }
                drone.Pitch=Mathf.SmoothStep(-76f,3f,Mathf.InverseLerp(.38f,1.65f,drone.Age));
                drone.Speed=Mathf.Min(Cruise,drone.Velocity.magnitude);
                TryMove(drone,at,at+drone.Velocity*dt);
                return;
            }
            if (drone.ReleaseStyle!=DroneReleaseStyle.Pallet&&drone.Age<DronePresentation.UnfoldTime)
            {
                // Boost propels the released drone. Folding wings level the
                // separation dive gradually while the inherited speed carries through.
                float burn=Mathf.Clamp(DronePresentation.BoosterTime-(drone.Age-dt),0f,dt);
                drone.Velocity+=drone.Direction*(DroneFlight.LaunchAcceleration*burn);
                var velocity=drone.Velocity;
                velocity.y=Mathf.MoveTowards(velocity.y,0f,DroneFlight.LaunchAcceleration*dt);
                drone.Velocity=velocity;
                drone.Speed=drone.Velocity.magnitude;
                if(!TryMove(drone,at,at+drone.Velocity*dt))return;
                float blend=Mathf.InverseLerp(.2f,DronePresentation.UnfoldTime,drone.Age);
                drone.Pitch = Mathf.Lerp(-8f, 7f, blend);
                return;
            }

            if (DroneStrike.Advance(drone, at, dt)) return;
            bool onStrike = drone.StrikeTargetId != 0;
            if(!onStrike&&drone.Waypoint is GlobalPosition waypoint)
            {
                var toWaypoint=waypoint.ToLocalPosition()-at;
                toWaypoint.y=0;
                if(toWaypoint.sqrMagnitude<=90f*90f)
                {
                    drone.Waypoint=null;
                    SquadCommandUI.InvalidateMap();
                }
            }
            bool reposition=onStrike&&drone.StrikeReposition;
            var aim=(onStrike?drone.StrikePoint:drone.Waypoint??drone.Patrol).ToLocalPosition();
            Vector3 airAim=default;
            bool airApproach=onStrike&&DroneStrike.TryAirApproach(drone,at,out airAim);
            if(airApproach)aim=airAim;
            var target=reposition?drone.StrikeSetupPoint.ToLocalPosition():aim;
            Vector3 offset = target - at;
            offset.y = 0;
            if (!onStrike && !drone.Waypoint.HasValue && offset.sqrMagnitude < PatrolRadius * PatrolRadius * 1.7f) drone.Loiter = true;
            float targetDistance=offset.magnitude;
            Vector3 desired=onStrike&&!reposition?DroneFlightProfile.Weave(drone,offset,targetDistance):offset;
            if(drone.Scouting)desired=DroneDispatch.ScoutCourse(drone,offset,targetDistance);
            else if(onStrike&&!reposition&&drone.StrikeSearch||!onStrike&&drone.Loiter)
            {
                Vector3 toward = offset.normalized;
                if (toward.sqrMagnitude < .001f) toward = drone.Direction;
                var tangent = Vector3.Cross(Vector3.up, toward);
                float distance = offset.magnitude;
                float radius=onStrike?380f:PatrolRadius;
                desired = tangent + toward * Mathf.Clamp((distance - radius) / 100f, -1.4f, 2f);
            }
            // Use the attitude already presented on the previous frame.
            // The visual turn begins before that attitude steers the flight path.
            var previousNose=drone.Nose;
            if (desired.sqrMagnitude > .01f)
            {
                float heading = Mathf.Atan2(desired.x, desired.z) * Mathf.Rad2Deg;
                float turnRate=drone.Terminal?42f:19f;
                float step=Mathf.Clamp(Mathf.DeltaAngle(drone.Heading,heading),-turnRate*dt,turnRate*dt);
                drone.Heading = Mathf.Repeat(drone.Heading + step, 360f);
                drone.Roll = Mathf.MoveTowards(drone.Roll, Mathf.Clamp(-step/Mathf.Max(.002f,dt)*1.55f,-58f,58f),72f*dt);
            }

            if (Time.time >= drone.NextTerrain)
            {
                drone.NextTerrain = Time.time + .4f;
                Vector3 forward = drone.Direction;
                drone.TerrainHeight=Terrain(at);
                float altitude;
                if(!onStrike)
                {
                    altitude=DroneCruiseTerrain.Altitude(drone,at,out drone.TerrainSpeedLimit);
                }
                else
                {
                    float lookAhead=reposition?340f:Mathf.Clamp(targetDistance*.85f,35f,340f);
                    float floor=Mathf.Max(drone.TerrainHeight,Terrain(at+forward*Mathf.Min(130f,lookAhead*.5f)),
                        Terrain(at+forward*lookAhead));
                    altitude=airApproach?Mathf.Max(floor+20f,aim.y):DroneFlightProfile.ApproachHeight(drone,floor,aim.y,targetDistance);
                }
                drone.DesiredY=(new Vector3(at.x,altitude,at.z)).ToGlobalPosition().y;
            }
            float climb=Mathf.Clamp((drone.DesiredY-drone.Position.y)*.30f,onStrike?-25f:-16f,32f);
            float speed=onStrike?DroneFlightProfile.ApproachSpeed(drone,targetDistance):
                Mathf.Min(drone.CruiseSpeed,drone.TerrainSpeedLimit);
            if(drone.Waypoint.HasValue)
                speed=Mathf.Lerp(Mathf.Min(28f,speed),speed,Mathf.InverseLerp(90f,430f,targetDistance));
            float throttleRate=!onStrike&&drone.TerrainSpeedLimit<drone.CruiseSpeed&&speed<drone.Speed?31f:19f;
            drone.Speed=Mathf.MoveTowards(drone.Speed,speed,throttleRate*dt);
            drone.Pitch = Mathf.MoveTowards(drone.Pitch, Mathf.Atan2(climb, drone.Speed) * Mathf.Rad2Deg, 24f * dt);
            var desiredVelocity=previousNose*drone.Speed;
            var next=at+drone.Accelerate(desiredVelocity,dt,drone.Terminal?DroneFlight.StrikeAcceleration:DroneFlight.FlightAcceleration)*dt;
            if(!TryMove(drone,at,next))return;
            if (Time.time < drone.NextScan) return;
            drone.NextScan = Time.time + 1.15f + (drone.Id % 13u) * .025f;
            Scan(drone);
        }

        private static bool TryMove(DroneFlight drone,Vector3 current,Vector3 next)
        {
            if(drone.Scouting)next=DroneDispatch.ProtectOrbit(drone,current,next);
            if (Physics.Linecast(current,next,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore))
            {
                retired.Add(drone.Id);
                return false;
            }
            drone.Position=next.ToGlobalPosition();
            return true;
        }

        internal static float Terrain(Vector3 position)
        {
            var top = new Vector3(position.x, Datum.LocalSeaY + 14000f, position.z);
            return Physics.Raycast(top, Vector3.down, out var hit, 14030f,
                PhysicsLayers.StaticsMask | PhysicsLayers.ShipsMask, QueryTriggerInteraction.Ignore) ?
                Mathf.Max(Datum.LocalSeaY, hit.point.y) : Datum.LocalSeaY;
        }

        internal static float AboveTerrain(DroneFlight drone)=>Mathf.Max(0,drone.Position.ToLocalPosition().y-drone.TerrainHeight);

        internal static float Clearance(Vector3 position) => position.y - Terrain(position);

        private static void Scan(DroneFlight drone)
        {
            if (Time.time >= nextRefresh)
            {
                nextRefresh = Time.time + 1.75f;
                contacts.Clear();
                foreach (var pair in UnitRegistry.persistentUnitLookup)
                    if (pair.Key.TryGetUnit(out var unit) && unit != null &&
                        (unit is GroundVehicle||unit is Building||unit is Aircraft||unit is Ship))
                        contacts.Add(unit);
                foreach (var list in reports.Values)
                    foreach (var id in list.Keys.Where(id => list[id] < Time.time).ToArray()) list.Remove(id);
            }

            if (!reports.TryGetValue(drone.HQ, out var reported))
            {
                reported = new Dictionary<PersistentID, float>();
                reports.Add(drone.HQ, reported);
            }

            Vector3 from = drone.Position.ToLocalPosition();
            foreach (var unit in contacts)
            {
                if (unit == null || unit.disabled || unit.HQ.Value == null || unit.HQ.Value == drone.HQ) continue;
                Vector3 target = unit.transform.position + Vector3.up * .85f;
                float distance = (target - from).sqrMagnitude;
                if (distance > ReconRadius * ReconRadius) continue;
                var infantry = unit.GetComponent<Squad>();
                if (infantry != null && (infantry.Mode != SquadMode.Ground || infantry.AliveCount == 0)) continue;
                float range = ReconDroneAirframe.Is(unit)?DroneVisibility.VisualRange:
                    infantry==null?ReconRadius:Mathf.Clamp(unit.GetVisibility()*2.8f,1800f,4700f);
                if (distance > range * range || reported.TryGetValue(unit.persistentID, out var expiry) && Time.time < expiry) continue;
                if (Physics.Linecast(from, target, out var hit,
                        PhysicsLayers.StaticsMask | PhysicsLayers.ShipsMask, QueryTriggerInteraction.Ignore) &&
                    WalkSurface.Owner(hit.collider) != unit) continue;
                drone.HQ.RpcUpdateTrackingInfo(unit.persistentID);
                reported[unit.persistentID] = Time.time + 1.9f;
            }
        }

        private static void Smooth(DroneFlight drone, float dt)
        {
            float blend = Mathf.Clamp01(7f * dt);
            drone.Position = Vector3.Lerp(drone.Position.ToLocalPosition(), drone.RemotePosition.ToLocalPosition(), blend).ToGlobalPosition();
            drone.Heading = Mathf.LerpAngle(drone.Heading, drone.RemoteHeading, blend);
            drone.Pitch = Mathf.Lerp(drone.Pitch, drone.RemotePitch, blend);
            drone.Roll = Mathf.Lerp(drone.Roll, drone.RemoteRoll, blend);
        }

        internal static void Mirror(DroneFlight[] state, FactionHQ hq)
        {
            var seen = new HashSet<uint>();
            foreach (var drone in state)
            {
                drone.HQ = hq;
                seen.Add(drone.Id);
                if (!flights.TryGetValue(drone.Id, out var current))
                {
                    current = drone;
                    flights.Add(drone.Id, current);
                }
                current.RemotePosition = drone.Position;
                current.RemoteHeading = drone.Heading;
                current.RemotePitch = drone.Pitch;
                current.RemoteRoll = drone.Roll;
                current.Age = drone.Age;
                current.Patrol = drone.Patrol;
                current.Waypoint = drone.Waypoint;
                current.Loiter = drone.Loiter;
                current.Health = drone.Health;
                current.ReleaseStyle=drone.ReleaseStyle;
                current.ReconOnly=drone.ReconOnly;
                current.Scouting=drone.Scouting;
                current.CruiseHeight=drone.CruiseHeight;
                current.CruiseSpeed=drone.CruiseSpeed;
                current.AttackMode=drone.AttackMode;
                current.Terminal=drone.Terminal;
                current.StrikeSearch=drone.StrikeSearch;
                current.StrikeReposition=drone.StrikeReposition;
                current.Speed=drone.Speed;
                current.StrikeTargetId = drone.StrikeTargetId;
                current.StrikePoint = drone.StrikePoint;
                current.StrikeAge = drone.StrikeAge;
            }
            foreach (uint id in flights.Keys.Where(id => !seen.Contains(id)).ToArray()) Remove(id);
            SquadCommandUI.InvalidateMap();
        }

        private static void Remove(uint id)
        {
            if (!flights.TryGetValue(id, out var drone)) return;
            drone.Automatic?.Release();
            flights.Remove(id);
            drone.Swarm=null;
            var frame=drone.Airframe;
            drone.Airframe=null;
            // Client mirrors also hold an airframe. Only the authoritative
            // server owns its retirement, and Mirage may already have removed it.
            if(frame!=null&&frame.Aircraft!=null&&frame.Aircraft.IsServer&&
                NetworkManagerNuclearOption.IsLoaded&&NetworkManagerNuclearOption.i.Server.Active)
                NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(frame.gameObject);
        }

        private static void Reset()
        {
            if(NetworkManagerNuclearOption.IsLoaded&&NetworkManagerNuclearOption.i.Server.Active)
                foreach(uint id in flights.Keys.ToArray())Remove(id);
            else flights.Clear();
            pulseFactions.Clear();
            contacts.Clear();
            reports.Clear();
            launchTime.Clear();
            retired.Clear();
            DroneSwarm.Reset();
            nextRefresh = 0;
            pulseAt = 0;
        }
    }
}

