using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class GroundTransport
    {
        private const float BoardingRange = 100f;
        private const float WalkingSpeed = 2.8f;
        private const float ArrivalRadius = 2.5f;
        private const float StopSpeed = .65f;
        private static readonly Dictionary<uint, Transfer> active = new Dictionary<uint, Transfer>();
        private static readonly List<uint> pending = new List<uint>();
        private static float nextTick;
        private sealed class DestinationOrder
        {
            internal GlobalPosition Target;
            internal bool Used;
            internal uint MapRevision;
            // A held editor waypoint can outlive the squad's entire round trip.
            internal GlobalPosition ServedWaypoint;
        }
        private static readonly ConditionalWeakTable<GroundVehicle,DestinationOrder> destinations =
            new ConditionalWeakTable<GroundVehicle,DestinationOrder>();

        // Native manpower includes the vehicle crew. On the AFV chassis, the
        // corresponding weapons-only variants specify a crew of three.
        internal static int Capacity(UnitDefinition definition)
        {
            switch (definition?.jsonKey)
            {
                case "Truck2-MRAP":
                    return 6; // One mechanized team, excluding the vehicle crew.
                case "6x6_1_APC":
                case "AFV8_APC":
                case "Linebreaker_APC":
                case "6x6_1_IFV":
                case "AFV8_IFV":
                case "Linebreaker_IFV":
                    return Mathf.Max(0, (int)definition.manpower - 3);
                default:
                    return 0;
            }
        }

        internal static GroundVehicle Carrier(uint id)
        {
            if (id == 0 || !new PersistentID { Id = id }.TryGetUnit(out var unit)) return null;
            return unit is GroundVehicle vehicle && Capacity(vehicle.definition) > 0 ? vehicle : null;
        }

        // 0.7.49.17: UI and commands may query a carrier as it despawns.
        internal static Squad Passenger(GroundVehicle carrier) => carrier == null ? null : Squad.Live.FirstOrDefault(s =>
            s != null && s.Vehicle != null && !s.Vehicle.disabled && s.AliveCount > 0 && s.CarrierId == carrier.persistentID.Id &&
            (s.Mode == SquadMode.Carried || s.Mode == SquadMode.Deploying || s.Mode == SquadMode.Boarding));

        private sealed class Transfer
        {
            internal GroundVehicle Vehicle;
            internal Squad Squad;
            internal bool Holding, OriginalHold, ResumeVehicleRoute;
            private Rigidbody yawBody;
            private bool addedYawConstraint;
            internal void LockHeading()
            {
                var body=Vehicle==null?null:Vehicle.rb;
                if(body==null||body.isKinematic)return;
                if(yawBody!=body){
                    ReleaseHeading();
                    yawBody=body;
                    addedYawConstraint=(body.constraints&RigidbodyConstraints.FreezeRotationY)==0;
                }
                var rotation=body.angularVelocity;
                if(Mathf.Abs(rotation.y)>.0001f)body.angularVelocity=new Vector3(rotation.x,0f,rotation.z);
                body.constraints|=RigidbodyConstraints.FreezeRotationY;
            }
            internal void ReleaseHeading()
            {
                if(yawBody!=null&&addedYawConstraint)yawBody.constraints&=~RigidbodyConstraints.FreezeRotationY;
                yawBody=null;
                addedYawConstraint=false;
            }
            internal GlobalPosition VehicleGoal, RestoreGoal;
            internal bool Unloading, Boarding;
            internal bool PreviousAutonomy, PreviousEditorHold;
            internal bool PreviousManual;
            internal GlobalPosition[] PreviousRoute;
            internal GlobalPosition PreviousDestination;
            internal float Deadline, NextMovementCheck, LastSpeed, HatchReadyAt;
            internal GlobalPosition LastPosition;
            internal float LastSample;
            internal GlobalPosition Gate, Step, Rally;
            internal int[] BoardingOrder;
            internal int QueueLeader = -1;
            internal float QueueProgressAt, QueueBestGap;
            internal BoardingRoute[] BoardingRoutes;
            internal float[] WalkPhases;
            internal bool Recovery;
            internal bool LaneConflict;
            internal string UnloadReason;
            internal float LastApproachProgress, BestApproachDistance;
            internal bool AutoDismount = true;
            internal uint BoardingRevision;
            internal float EarliestAuto;
            internal bool RecoveryCooldown;
            internal float ThreatUntil, IncomingAt, NextExitCheck, HitUntil, GroupHitUntil, ApproachUntil;
            internal Unit CombatContact, IncomingContact, GroupContact;
            internal GlobalPosition GroupPoint;
            internal GlobalPosition CombatPoint, IncomingPoint;
            internal DismountBattle Battle;
            internal DismountDecision LastDecision;
            // 0.7.49.17: Host-only decision, air-hit memory and transient native movement state.
            internal float DecisionSince, NextReposition, AirIncomingAt;
            internal Aircraft AirAttacker;
            internal GlobalPosition AirIncomingPoint, LocalMoveGoal, LocalMoveOrigin;
            internal float LocalMoveStarted, LocalMoveUntil, LocalMoveLimitSq;
            internal FailedDismountMove LastFailedMove, PreviousFailedMove;
            internal bool PostureOwned, LocalMoveActive;
            internal GlobalPosition PlayerMoveGoal;
            internal bool PlayerMovePending;
            internal bool Assault, AutomaticRelease, ReservedExit, HeldAssault;
            internal bool MissileRelease, NewMissileThreat;
            internal HashSet<Missile> IncomingMissiles;
            internal NuclearOption.SavedMission.Objective AssaultObjective;
            internal GlobalPosition AssaultGoal, AssaultDriverGoal;


            // The native pathfinder also receives editor routes and AI moves which never
            // pass our command cache. Capture its live target before StopImmediately clears it.
            private static bool NativeRoute(GroundVehicle vehicle, out GlobalPosition target)
            {
                target=default;
                var path=F.Get<PathfindingAgent>(vehicle,"pathfinder");
                if(path==null)return false;
                target=F.Get<GlobalPosition>(path,"targetPos");
                var current=vehicle.transform.position.ToGlobalPosition();
                return target!=default(GlobalPosition) && HorizontalDistanceSq(current,target)>25f*25f;
            }

            internal void Stop()
            {
                if (Holding || Vehicle == null || Vehicle.IsSlung() || F.Get<PathfindingAgent>(Vehicle,"pathfinder")==null) return;
                Holding = true;
                OriginalHold = Vehicle.GetHoldPosition();
                VehicleGoal = Vehicle.GetDestination();
                RestoreGoal = VehicleGoal;
                ResumeVehicleRoute = !OriginalHold && NativeRoute(Vehicle,out RestoreGoal);
                if(!ResumeVehicleRoute && !OriginalHold && destinations.TryGetValue(Vehicle,out var order) &&
                    order.Target==VehicleGoal && HorizontalDistanceSq(Vehicle.transform.position.ToGlobalPosition(),VehicleGoal)>625f)
                {
                    RestoreGoal=VehicleGoal;
                    ResumeVehicleRoute=true;
                }
                Vehicle.SetHoldPosition(true);
                Vehicle.StopImmediately();
            }

            // 0.7.49.17: Stop our temporary path while retaining the original route snapshot.
            internal void StopLocalMove()
            {
                LocalMoveActive = false;
                Vehicle.SetHoldPosition(true);
                Vehicle.StopImmediately();
            }

            internal void HandOffToPlayer()
            {
                if (Holding && Vehicle != null && !Vehicle.disabled && Vehicle.GetHoldPosition())
                    Vehicle.SetHoldPosition(OriginalHold);
                ReleaseHeading();
                Holding = LocalMoveActive = false;
                LocalMoveGoal = default;
            }

            internal void Resume(bool restoreRoute = true)
            {
                ReleaseHeading();
                var moveGoal = LocalMoveGoal;
                LocalMoveGoal = default;
                LocalMoveActive = false;
                if (!Holding) return;
                Holding = false;
                if (Vehicle == null || Vehicle.disabled || !Vehicle.IsServer) return;
                bool ourLocalRoute = moveGoal != default && Vehicle.GetDestination() == moveGoal;
                if (ourLocalRoute && F.Get<PathfindingAgent>(Vehicle,"pathfinder") != null) StopLocalMove();
                if (!Vehicle.GetHoldPosition()) return;
                Vehicle.SetHoldPosition(OriginalHold);
                if (!restoreRoute || Vehicle.IsSlung()) return;
                bool newerGoal=!ourLocalRoute && Vehicle.GetDestination()!=VehicleGoal;
                bool activeRoute=NativeRoute(Vehicle,out _);
                if(CarrierResumePolicy.ShouldResume(OriginalHold,ResumeVehicleRoute,newerGoal,activeRoute,
                    HorizontalDistanceSq(Vehicle.transform.position.ToGlobalPosition(),RestoreGoal)))
                {
                    Vehicle.UnitCommand.SetDestination(RestoreGoal,false);
                    InfantryDiagnostics.Event("ground_carrier_route_restored",Squad,
                        $"carrier={Vehicle.persistentID.Id} target={RestoreGoal}");
                }
                else
                    InfantryDiagnostics.Event("ground_carrier_release",Squad,
                        $"carrier={Vehicle.persistentID.Id} held={OriginalHold} capturedRoute={ResumeVehicleRoute} newGoal={newerGoal} activeRoute={activeRoute}");
            }


            internal float Speed
            {
                get
                {
                    if (Time.time >= NextMovementCheck)
                    {
                        var point = Vehicle.transform.position.ToGlobalPosition();
                        LastSpeed = LastSample <= 0f ? float.PositiveInfinity :
                            ((Vector3)(point - LastPosition)).magnitude / Mathf.Max(.001f, Time.time - LastSample);
                        LastPosition = point;
                        LastSample = Time.time;
                        NextMovementCheck = Time.time + .12f;
                    }
                    if (Vehicle.rb != null && !Vehicle.rb.isKinematic)
                        return Mathf.Max(LastSpeed, Vehicle.rb.velocity.magnitude);
                    return LastSpeed;
                }
            }
        }

        internal static string Board(GroundVehicle vehicle, Squad squad, out bool accepted, bool recovering=false)
        {
            accepted = false;
            if (vehicle == null || !vehicle.IsServer || vehicle.disabled || vehicle.IsSlung() || !vehicle.isActiveAndEnabled ||
                vehicle.HQ.Value == null || squad == null || !squad.Initialized || !squad.Server || squad.Vehicle == null || squad.Vehicle.disabled ||
                squad.Vehicle.HQ.Value != vehicle.HQ.Value || squad.Mode != SquadMode.Ground || squad.AliveCount == 0)
                return "Select a deployed squad and a friendly ground transport.";
            int capacity = Capacity(vehicle.definition);
            if (capacity == 0) return "This vehicle has no verified troop compartment.";
            if (squad.AliveCount > capacity) return $"{vehicle.unitName} carries at most {capacity} soldiers.";
            if (Motorbikes.Is(squad.Spec) || FieldOperators.Count(squad) > 0)
                return "Recover deployed operators or use aircraft cargo for motorbikes first.";
            if (active.ContainsKey(vehicle.persistentID.Id) || Passenger(vehicle) != null ||
                active.Values.Any(order => order.Squad == squad))
                return "The transport or squad already has an active transport assignment.";
            if ((vehicle.transform.position - squad.transform.position).sqrMagnitude > (recovering ? RecoveryRange * RecoveryRange : BoardingRange * BoardingRange))
                return $"Move the squad within {BoardingRange:0} m of the transport.";
            if (!TryRoute(vehicle, squad, out _, out _, out var rally)) return "The rear exit or assembly area is blocked.";

            var transfer = Track(vehicle, squad);
            transfer.Boarding = true;
            transfer.Recovery = recovering;
            transfer.LastApproachProgress=Time.time;
            transfer.BestApproachDistance=float.PositiveInfinity;
            transfer.Deadline = Time.time + (recovering ? 160f : 80f);
            transfer.BoardingRevision = squad.GroundOrderRevision;
            transfer.ReservedExit = true;
            transfer.Rally = rally.ToGlobalPosition();
            transfer.PreviousAutonomy = squad.AutonomousObjectives;
            transfer.PreviousEditorHold = squad.EditorHold;
            transfer.PreviousManual = !recovering && squad.HasDestination && squad.ManualDestination;
            transfer.PreviousDestination = squad.Destination;
            transfer.PreviousRoute = MapRoutes.Pending(squad);
            transfer.Stop();
            if (GroundMovement.SetDestination(squad, rally.ToGlobalPosition(), true, boardingApproach:true))
            {
                accepted = true;
                squad.GroundPickupCarrier = vehicle;
                transfer.Rally = squad.Destination;
                return $"{squad.Spec.Name} ordered to board {vehicle.unitName}.";
            }
            active.Remove(vehicle.persistentID.Id);
            transfer.Resume();
            RestorePolicy(transfer, true);
            return "The squad could not approach the rear exit.";
        }

        internal static bool Load(GroundVehicle vehicle, Squad squad, bool startingEmbarked = false)
        {
            if (vehicle == null || !vehicle.IsServer || vehicle.disabled || vehicle.IsSlung() && !startingEmbarked ||
                squad == null || !squad.Server || squad.Vehicle.disabled || Capacity(vehicle.definition) < squad.AliveCount ||
                squad.AliveCount == 0 || (squad.Mode != SquadMode.Ground && !(startingEmbarked && squad.Mode == SquadMode.Airborne)) ||
                squad.Vehicle.HQ.Value != vehicle.HQ.Value || Passenger(vehicle) != null) return false;
            if (active.TryGetValue(vehicle.persistentID.Id, out var previous))
            {
                if (previous.Vehicle != null && previous.Vehicle == vehicle) return false;
                active.Remove(vehicle.persistentID.Id);
            }
            var transfer = Track(vehicle, squad);
            transfer.PreviousAutonomy = squad.AutonomousObjectives;
            transfer.PreviousEditorHold = squad.EditorHold;
            transfer.EarliestAuto = Time.time + 3f;
            squad.GroundAutoDismount = true;
            squad.SetMode(SquadMode.Carried, vehicle.persistentID.Id, 0);
            return true;
        }

        private static Transfer Track(GroundVehicle vehicle, Squad squad)
        {
            var transfer = new Transfer { Vehicle = vehicle, Squad = squad };
            active.Add(vehicle.persistentID.Id, transfer);
            return transfer;
        }

        internal static string Unload(GroundVehicle vehicle, out bool accepted)
        {
            accepted = false;
            if (vehicle == null || !vehicle.IsServer || vehicle.disabled || vehicle.IsSlung() ||
                !active.TryGetValue(vehicle.persistentID.Id, out var transfer) || !ValidPassengers(transfer) ||
                transfer.Squad.Mode != SquadMode.Carried)
                return "There is no squad aboard this ground transport.";
            // 0.7.49.17: Explicit unload cancels tactical vetoes, even if a physical exit check rejects it.
            CancelAutoAction(transfer, playerRoute: false);
            transfer.RecoveryCooldown = false;
            transfer.PlayerMovePending = false;
            transfer.EarliestAuto = Time.time + Plugin.GroundDismountManualGrace.Value;
            if (!QueueUnload(transfer)) return "Clear the rear exit before dismounting.";
            accepted = true;
            return $"{transfer.Squad.Spec.Name} will dismount when {vehicle.unitName} stops.";
        }

        private static bool QueueUnload(Transfer transfer)
        {
            if (transfer.Unloading) return true;
            if (!TryRoute(transfer.Vehicle, transfer.Squad, out _, out _, out var rally)) return false;
            CommitUnload(transfer, rally);
            return true;
        }

        private static void CommitUnload(Transfer transfer, Vector3 rally)
        {
            transfer.Rally = rally.ToGlobalPosition();
            transfer.RecoveryCooldown=false;
            transfer.ReservedExit = true;
            Measure(transfer,"brake");
            transfer.Unloading = true;
            transfer.Deadline = Time.time + 10f;
            transfer.Stop();
        }

        internal static bool SetAuto(GroundVehicle vehicle, bool enabled)
        {
            if (vehicle == null || !vehicle.IsServer || !active.TryGetValue(vehicle.persistentID.Id, out var transfer) ||
                !ValidPassengers(transfer) || transfer.Boarding || transfer.Squad.Mode != SquadMode.Carried) return false;
            transfer.RecoveryCooldown = false;
            transfer.AutoDismount = enabled;
            if (!enabled)
            {
                transfer.ApproachUntil = transfer.GroupHitUntil = transfer.HitUntil = 0f;
                CancelAutoAction(transfer, playerRoute: false);
            }
            else
            {
                // Repeated AUTO orders must not erase a protected player route.
                transfer.EarliestAuto = Mathf.Max(transfer.EarliestAuto, Time.time);
            }
            transfer.Squad.GroundAutoDismount = enabled;
            SquadNet.Dirty = true;
            return true;
        }

        private static string ReleaseCause(Transfer order)
        {
            if(!order.AutomaticRelease)return "Manual order";
            if(order.MissileRelease)return "Incoming warning";
            if(order.HitUntil>Time.time)return "Carrier hit";
            if(order.Assault)return order.ApproachUntil>Time.time?"Group advance":"Objective nearby";
            if(order.Battle.Exchanging || order.ThreatUntil>Time.time)return "In contact";
            if(order.GroupHitUntil>Time.time)return "Convoy contact";
            return "Nearby contact";
        }

        // Reuse the native INF summary and F7 inspector. A remote client only
        // has passenger state, never infer a private host decision from it.
        internal static string Status(GroundVehicle vehicle,bool detail=false)
        {
            if(vehicle==null || vehicle.disabled)return "Transport unavailable";
            var squad=Passenger(vehicle);
            active.TryGetValue(vehicle.persistentID.Id,out var order);
            if(order!=null && (order.Vehicle!=vehicle || !ValidPassengers(order)))order=null;
            string split=detail?"\n":" · ";
            if(squad==null && order!=null && order.Boarding)
                return "Pickup · "+order.Squad.AliveCount+" approaching"+(detail?split+order.Squad.Spec.Name:"");
            if(squad==null && escorts.TryGetValue(vehicle,out var pair) && pair.Squad!=null)
            {
                string state=pair.Returning?"Returning for squad":pair.WaitingForFoot?"Waiting for infantry":
                    pair.Squad.HasDestination?"Following infantry":"Supporting infantry";
                return state+(detail?split+pair.Squad.Spec.Name+" · "+
                    Flat(pair.Squad.transform.position-vehicle.transform.position).magnitude.ToString("F0")+" m":"");
            }
            if(squad==null)return $"Empty · {Capacity(vehicle.definition)} troop places";
            string action;
            if(squad.Mode==SquadMode.Deploying)action="Unloading"+(detail && order?.UnloadReason!=null?" · "+order.UnloadReason:"");
            else if(squad.Mode==SquadMode.Boarding)action="Boarding";
            else if(order==null)action=squad.GroundAutoDismount?"Auto enabled":"Manual only";
            else if(order.Unloading)action=(order.Speed>StopSpeed?"Braking":"Checking exit")+
                (detail?" · "+ReleaseCause(order):"");
            else if(!order.AutoDismount)action="Manual only";
            else if(vehicle.IsSlung())action="Sling transport";
            else if(order.PlayerMovePending || ModCompatibility.PlayerDriving(vehicle))action="Player control";
            else if(order.LastDecision==DismountDecision.NoSafeExit)
                action=OnNativeBridge(vehicle)?"Clearing bridge":order.LocalMoveActive?"Finding another exit":
                    order.LaneConflict?"Exit lane busy":order.Battle.AirPressure>=AirCoverRequired?"Waiting for cover":"Exit blocked";
            else if(Time.time<order.EarliestAuto)action=$"Auto resumes in {Mathf.CeilToInt(order.EarliestAuto-Time.time)} s";
            else if(order.LastDecision==DismountDecision.Outmatched)action=order.LocalMoveActive?"Pulling back":"Awaiting support";
            else action="Aboard · No dismount needed";
            return detail?$"{squad.Spec.Name} · {squad.AliveCount}/{Capacity(vehicle.definition)}{split}{action}":
                $"{squad.AliveCount}/{Capacity(vehicle.definition)} · {action}";
        }

        internal static void RecordHostileHit(Unit victim, PersistentID source)
        {
            if (!source.TryGetUnit(out var attacker) || !LoadedCarrier(victim)) return;
            // IncomingDamage only calls this for a positive damage event. Track that
            // independently of the contact list, weapon range and the attacker's lifetime.
            if (HostileGroundContact(attacker, victim.HQ.Value) &&
                active.TryGetValue(victim.persistentID.Id, out var hit) && hit.Vehicle == victim &&
                hit.Squad != null && hit.Squad.Mode == SquadMode.Carried && hit.AutoDismount && !victim.IsSlung())
            {
                hit.HitUntil = Time.time + Plugin.GroundDismountMemory.Value;
                hit.NextExitCheck = 0f;
                // A real hit alerts close carriers once. A received alert never propagates.
                foreach (var other in active.Values)
                {
                    if (other == hit || !other.AutoDismount || !ValidPassengers(other) ||
                        other.Squad.Mode != SquadMode.Carried || other.Vehicle.IsSlung() ||
                        other.Vehicle.HQ.Value != victim.HQ.Value ||
                        HorizontalDistanceSq(other.Vehicle.transform.position.ToGlobalPosition(),
                            victim.transform.position.ToGlobalPosition()) > CombatSector * CombatSector) continue;
                    other.GroupHitUntil = hit.HitUntil;
                    other.NextExitCheck = 0f;
                    // An alert wakes the decision tick, never a protected player route
                    // or a newly recovered squad. Use a single shared contact report.
                    other.GroupContact = attacker;
                    other.GroupPoint = attacker.transform.position.ToGlobalPosition();
                }
                if (!hit.PlayerMovePending && !hit.Unloading)
                    hit.EarliestAuto = Time.time;
            }
            // Incoming aircraft damage is independent of remembered ground pressure.
            if (attacker is Aircraft aircraft && HostileAircraft(aircraft, victim.HQ.Value) &&
                active.TryGetValue(victim.persistentID.Id, out var order))
            {
                order.AirIncomingAt = Time.time;
                order.AirAttacker = aircraft;
                order.AirIncomingPoint = aircraft.transform.position.ToGlobalPosition();
            }
            else RecordGroundExchange(victim, attacker, incoming:true);
        }

        private static bool LoadedCarrier(Unit carrier) =>
            carrier is GroundVehicle && carrier.IsServer && active.TryGetValue(carrier.persistentID.Id, out var transfer) &&
            transfer.Vehicle == carrier && ValidPassengers(transfer) && !carrier.IsSlung() && transfer.Squad.Mode == SquadMode.Carried ||
            carrier is GroundVehicle support && support.IsServer && escorts.ContainsKey(support);

        // PlayableVehicles replaces native ground locomotion while the current
        // driver is in control by disabling the vehicle behaviour, not despawning
        // its active hull. Keep only already embarked/unloading APC/IFV passengers
        // tracked in that verified driver context; all other validity remains native.
        private static bool PassengerCarrierActive(Transfer order) => order.Vehicle.isActiveAndEnabled ||
            (order.Vehicle.gameObject.activeInHierarchy && order.Squad != null &&
             (order.Squad.Mode == SquadMode.Carried || order.Squad.Mode == SquadMode.Deploying) &&
             PassengerDeployCompatibility.IsPassengerTransportKey(order.Vehicle.definition?.jsonKey) &&
             PassengerDeployCompatibility.NativeDriveReplaced(order.Vehicle));

        private static bool ValidPassengers(Transfer order) =>
            order.Vehicle != null && order.Vehicle.IsServer && PassengerCarrierActive(order) && !order.Vehicle.disabled && order.Vehicle.HQ.Value != null &&
            order.Squad != null && order.Squad.Vehicle != null && order.Squad.Server && !order.Squad.Vehicle.disabled &&
            order.Squad.AliveCount > 0 && order.Squad.Vehicle.HQ.Value == order.Vehicle.HQ.Value;

        private static bool GroundContactKind(Unit unit) => unit is GroundVehicle || unit is Building;

        private static bool HostileGroundContact(Unit unit, Mirage.NetworkBehaviour faction) =>
            faction!=null && unit!=null && GroundContactKind(unit) && !unit.disabled &&
            !(unit is GroundVehicle && unit.IsSlung()) && unit.HQ.Value!=null &&
            unit.HQ.Value!=faction && unit.GetComponent<FieldStructure>()==null;

        private static void RecordGroundExchange(Unit carrier, Unit enemy,bool incoming=false)
        {
            if (!LoadedCarrier(carrier) || !HostileGroundContact(enemy,carrier.HQ.Value)) return;
            if (active.TryGetValue(carrier.persistentID.Id, out var transfer))
            {
                if (transfer.Squad?.Mode == SquadMode.Carried && measurements!=null)
                {
                    Measure(transfer,incoming?"hit":"exchange");
                    var timing=measurements[transfer];
                    if(timing.Range<0f)
                    {
                        timing.Range=Flat(carrier.transform.position-enemy.transform.position).magnitude;
                        timing.Contact=enemy.definition?.jsonKey??enemy.GetType().Name;
                    }
                }
                var point = enemy.transform.position.ToGlobalPosition();
                if (incoming)
                {
                    transfer.IncomingAt = Time.time;
                    transfer.IncomingContact = enemy;
                    transfer.IncomingPoint = point;
                }
                else
                {
                    // A fresh exchange ends only an automatic pickup cooldown.
                    // Ordinary reports, manual pickup and player waits remain protected.
                    if (transfer.RecoveryCooldown && transfer.AutoDismount && !transfer.PlayerMovePending &&
                        !transfer.Unloading && transfer.Squad?.Mode==SquadMode.Carried &&
                        !ModCompatibility.PlayerDriving(transfer.Vehicle))
                    {
                        transfer.RecoveryCooldown=false;
                        transfer.EarliestAuto=Time.time;
                        transfer.NextExitCheck=0f;
                    }
                    if (transfer.CombatContact != enemy || transfer.ThreatUntil <= Time.time)
                        transfer.NextExitCheck = 0f;
                    transfer.ThreatUntil = Time.time + Plugin.GroundDismountMemory.Value;
                    transfer.CombatContact = enemy;
                    transfer.CombatPoint = point;
                }
            }
            if (escorts.TryGetValue((GroundVehicle)carrier, out var escort))
                escort.QuietUntil = Time.time + QuietSeconds;
        }

        internal static void Tick()
        {
            if (active.Count == 0 && escorts.Count == 0 && clearances.Count==0) return;
            if (Time.time >= nextTick)
            {
                nextTick = Time.time + .18f;
                pending.Clear();
                foreach (var pair in active)
                {
                    var order = pair.Value;
                    var squad = order.Squad;
                    var carrier = order.Vehicle;
                    if (!ValidPassengers(order))
                    {
                        if (squad != null && squad.Vehicle != null && squad.Server && !squad.Vehicle.disabled &&
                            (squad.Mode == SquadMode.Boarding || order.Boarding))
                            AbortBoarding(order);
                        // Never reinstate an old faction's route after losing the passengers.
                        order.Resume(restoreRoute: carrier != null && squad != null && squad.Vehicle != null &&
                            carrier.HQ.Value == squad.Vehicle.HQ.Value);
                        pending.Add(pair.Key);
                        continue;
                    }
                    if (order.Boarding)
                    {
                        if (squad.Mode == SquadMode.Ground)
                        {
                            // Renewed ground contact can interrupt automatic recall up to
                            // the hatch. Keep manual pickup and physical entry uninterrupted.
                            bool interrupted = order.Recovery && escorts.TryGetValue(carrier, out var recovery) &&
                                recovery.Squad == squad && (squad.Combat.UnderFire || squad.Engagement != null ||
                                recovery.QuietUntil > Time.time);
                            float distance=Mathf.Sqrt(HorizontalDistanceSq(squad.transform.position.ToGlobalPosition(),order.Rally));
                            if(distance<order.BestApproachDistance-1f)
                            {
                                order.BestApproachDistance=distance;
                                order.LastApproachProgress=Time.time;
                            }
                            bool abandoned=order.Recovery && (ModCompatibility.PlayerDriving(carrier) ||
                                Time.time-order.LastApproachProgress>28f || !escorts.TryGetValue(carrier,out var escort) ||
                                escort.Squad!=squad);
                            if (interrupted || abandoned || carrier.IsSlung() || Time.time > order.Deadline || squad.GroundOrderRevision != order.BoardingRevision ||
                                squad.Destination != order.Rally)
                            {
                                if (interrupted && escorts.TryGetValue(carrier, out var retry))
                                    retry.QuietUntil = Time.time + QuietSeconds;
                                if(abandoned && escorts.TryGetValue(carrier,out var stale) && stale.Squad==squad)
                                    escorts.Remove(carrier);
                                squad.GroundPickupCarrier = null;
                                if(ModCompatibility.PlayerDriving(carrier))order.HandOffToPlayer();
                                else order.Resume();
                                if (squad.GroundOrderRevision == order.BoardingRevision && squad.Destination == order.Rally)
                                {
                                    NavigationPolicy.Hold(squad,explicitOrder:false);
                                    RestorePolicy(order, true);
                                }
                                pending.Add(pair.Key);
                            }
                            else if (order.Speed <= StopSpeed && TryRoute(carrier, squad, out var gate, out var step, out var rally))
                            {
                                if (HorizontalDistanceSq(squad.transform.position.ToGlobalPosition(), rally.ToGlobalPosition()) <= ArrivalRadius * ArrivalRadius)
                                    BeginBoarding(order, gate, step);
                                else if ((!squad.HasDestination || HorizontalDistanceSq(order.Rally, rally.ToGlobalPosition()) >
                                    ArrivalRadius * ArrivalRadius) && squad.BlockedRetryAt <= 0f &&
                                    GroundMovement.SetDestination(squad, rally.ToGlobalPosition(), true, boardingApproach:true))
                                    order.Rally = squad.Destination;
                            }
                        }
                        else if (squad.Mode != SquadMode.Boarding)
                        {
                            order.Resume();
                            pending.Add(pair.Key);
                        }
                        continue;
                    }
                    if (squad.Mode == SquadMode.Deploying && squad.Deployment?.GroundCarrier == true)
                    {
                        if (carrier.IsSlung()) order.ReleaseHeading();
                        else if(!squad.Deployment.AirframeClear)order.LockHeading();
                        continue;
                    }
                    if (squad.Mode != SquadMode.Carried)
                    {
                        order.Resume();
                        pending.Add(pair.Key);
                        continue;
                    }
                    if (carrier.IsSlung())
                    {
                        order.Unloading = order.Assault = order.AutomaticRelease = order.ReservedExit = false;
                        CancelAutoAction(order, playerRoute: false);
                        order.Resume();
                        continue;
                    }
                    if ((!order.Unloading || order.AutomaticRelease) && ModCompatibility.PlayerDriving(carrier))
                    {
                        if (order.PostureOwned || order.AutomaticRelease) CancelAutoAction(order, playerRoute:true);
                        continue;
                    }
                    if (!order.Unloading && order.AutoDismount && !ManualMoveContinues(order))
                    {
                        if (HasIncomingMissile(order)) CheckMissileDismount(order);
                        else if (Time.time >= order.EarliestAuto) CheckAutomaticDismount(order);
                    }
                    if (!order.Unloading) continue;
                    if (order.Speed <= StopSpeed)
                    {
                        if (order.AutomaticRelease)
                        {
                            // 0.7.49.17: The pre-exit check feeds the same decision handler as cruising.
                            if (order.Assault && !DeploymentGoalCurrent(order))
                            {
                                CancelAutoAction(order, playerRoute: false);
                                order.AssaultGoal = default;
                                order.AssaultObjective = null;
                                order.NextExitCheck = Time.time + .52f;
                                continue;
                            }
                            var battle = ObserveBattle(order, order.Assault, order.AssaultGoal);
                            var decision = order.MissileRelease ? DismountDecision.Fight : Decide(order, battle);
                            if (!OnNativeBridge(carrier) && (decision == DismountDecision.Assault || decision == DismountDecision.Fight) &&
                                TryExitRoute(carrier, squad, out var portal, out var foot, out var assembly, true, null,
                                    order.MissileRelease ? default : battle))
                            {
                                order.Battle = battle;
                                BeginDismount(order, portal, foot, assembly);
                                continue;
                            }
                            if (decision == DismountDecision.Assault || decision == DismountDecision.Fight)
                                decision = DismountDecision.NoSafeExit;
                            order.Unloading = order.AutomaticRelease = order.Assault = order.HeldAssault = order.ReservedExit = false;
                            order.MissileRelease = false;
                            order.EarliestAuto = Time.time + Plugin.GroundDismountDecisionLock.Value;
                            order.PostureOwned = order.Holding;
                            PublishDecision(order, battle, decision);
                            ApplyDismountPosture(order, decision);
                            continue;
                        }
                        else if (TryRoute(carrier, squad, out var portal, out var foot, out var assembly))
                        {
                            BeginDismount(order, portal, foot, assembly);
                            continue;
                        }
                    }
                    if (Time.time > order.Deadline)
                    {
                        order.EarliestAuto = Mathf.Max(order.EarliestAuto, Time.time + (order.AutomaticRelease ? 3f : 12f));
                        order.Unloading = order.Assault = order.HeldAssault = order.AutomaticRelease = order.ReservedExit = false;
                        order.MissileRelease = false;
                        order.PostureOwned = false;
                        order.Resume();
                    }
                }
                foreach (uint id in pending) active.Remove(id);
                TickAssaultEscorts();
                RefreshConvoySpeed();
            }
        }

        private static bool NearAssignedDestination(GroundVehicle carrier)
        {
            return destinations.TryGetValue(carrier, out var order) && !order.Used &&
                HorizontalDistanceSq(carrier.transform.position.ToGlobalPosition(), order.Target) <=
                    (AssaultDistance + GoalMatchDistance) * (AssaultDistance + GoalMatchDistance);
        }

        internal static void RecordDestination(GroundVehicle carrier, GlobalPosition position, bool fromPlayer=false)
        {
            if (!carrier.IsServer || Capacity(carrier.definition) == 0) return;
            // 0.7.49.17: Ignore our internal waypoint and yield immediately to accepted player routes.
            if (active.TryGetValue(carrier.persistentID.Id, out var transfer))
            {
                if (!fromPlayer && transfer.LocalMoveGoal != default && position == transfer.LocalMoveGoal) return;
                if (fromPlayer && transfer.Boarding && ValidPassengers(transfer) && transfer.Squad.Mode == SquadMode.Ground)
                {
                    // Let the transfer tick retire this approach outside the dictionary iteration.
                    transfer.HandOffToPlayer();
                    transfer.Deadline = -1f;
                }
                if (fromPlayer && ValidPassengers(transfer) && transfer.Squad.Mode == SquadMode.Carried)
                {
                    if (transfer.Unloading)
                    {
                        transfer.Unloading = transfer.ReservedExit = transfer.AutomaticRelease = false;
                        transfer.HandOffToPlayer();
                    }
                    transfer.Assault = transfer.HeldAssault = false;
                    transfer.AssaultGoal = default;
                    transfer.AssaultObjective = null;
                    CancelAutoAction(transfer, playerRoute: true);
                    transfer.EarliestAuto = Time.time + Plugin.GroundDismountManualGrace.Value;
                    transfer.ApproachUntil = transfer.GroupHitUntil = transfer.HitUntil = 0f;
                    transfer.PlayerMoveGoal = position;
                    transfer.RecoveryCooldown = false;
                    transfer.PlayerMovePending = true;
                }
            }
            var order = destinations.GetOrCreateValue(carrier);
            if (fromPlayer) order.MapRevision++;
            if (HorizontalDistanceSq(position, order.Target) > 100f)
            {
                order.Used = false;
                if (fromPlayer) order.ServedWaypoint = default;
            }
            order.Target = position;
        }

        private static bool TryRoute(GroundVehicle carrier, Squad squad, out Vector3 gate, out Vector3 step, out Vector3 rally,
            bool automatic=false, Unit threat=null)
            => TryExitRoute(carrier,squad,out gate,out step,out rally,automatic,threat,default);

        private static bool TryExitRoute(GroundVehicle carrier, Squad squad, out Vector3 gate, out Vector3 step, out Vector3 rally,
            bool automatic, Unit threat, DismountBattle battle)
        {
            var forward = Vector3.ProjectOnPlane(carrier.transform.forward, Vector3.up).normalized;
            gate = step = rally = default;
            if(automatic && active.TryGetValue(carrier.persistentID.Id,out var check))check.LaneConflict=false;
            if (forward.sqrMagnitude < .9f || Vector3.Dot(carrier.transform.up, Vector3.up) < .85f) return false;
            if (!GroundTransportHatch.RearSill(carrier, out var hull, out var sill)) return false;
            gate = hull.transform.TransformPoint(sill);
            // The shared threshold and step drive both the ramp and the feet.
            // Probe at the nominal reach, then let the ramp follow the slope.
            var mount = GroundTransportHatch.Placement(carrier, hull);
            float reach = mount.Sampled ? Mathf.Clamp(mount.Height * .94f * .8910065f - .005f, .8f, 1.65f) : 1.15f;
            var probe = gate - forward * reach;
            if (!WalkSurface.GroundNear(probe, squad.Vehicle, carrier, .04f, .65f, 1.8f, out step) ||
                !WalkSurface.Free(step, squad.Vehicle, carrier) || !WalkSurface.Segment(gate, step, squad.Vehicle, carrier)) return false;
            float side = (carrier.persistentID.Id & 1u) == 0 ? 1f : -1f;
            float best = float.NegativeInfinity;
            var candidateRally = Vector3.zero;
            bool congested=false;
            var enemyDirection = threat != null && !threat.disabled
                ? Vector3.ProjectOnPlane(threat.transform.position - step, Vector3.up).normalized : Vector3.zero;
            var right = Vector3.Cross(Vector3.up, forward);
            foreach (float bearing in exitBearings)
            {
                probe = step + Quaternion.AngleAxis(bearing * side, Vector3.up) * -forward * 8f;
                if(!ExitIsClear(carrier,gate,probe)){congested=true;continue;}
                var supported = probe;
                if (automatic && (!WalkSurface.GroundNear(probe,squad.Vehicle,carrier,.04f,2.4f,2.4f,out supported) ||
                    !WalkSurface.Free(supported,squad.Vehicle,carrier) ||
                    !UsableMusterArea(carrier,squad,step,supported,right,forward))) continue;
                float score=automatic?Mathf.Abs(bearing)*.025f-Vector3.Dot((probe-step).normalized,enemyDirection)*3f:0f;
                if (automatic)
                {
                    bool preferred = CombatRouteScore(carrier, squad, battle, step, supported, out var tacticalScore);
                    if (!preferred)
                    {
                        // A cover preference must not reject an otherwise walkable exit
                        // at an objective or after confirmed damage. Prefer covered exits.
                        if (!battle.Objective && !(active.TryGetValue(carrier.persistentID.Id, out var owner) &&
                            owner.Squad == squad && owner.HitUntil > Time.time)) continue;
                        tacticalScore = -100f;
                    }
                    score += tacticalScore;
                }
                if(score<=best||!WalkSurface.Step(step,probe,squad.Vehicle,carrier,.04f,out var reached)||
                    !WalkSurface.Free(reached,squad.Vehicle,carrier))continue;
                best=score;
                candidateRally=reached;
                if(!automatic)break;
            }
            if(automatic && active.TryGetValue(carrier.persistentID.Id,out var transfer))
                transfer.LaneConflict=congested && float.IsNegativeInfinity(best);
            rally=candidateRally;
            return !float.IsNegativeInfinity(best);
        }

        private static void BeginBoarding(Transfer order, Vector3 gate, Vector3 step)
        {
            var squad = order.Squad;
            if(squad.ShelterSlots!=null||UrbanShelter.IsApproaching(squad))
            {
                UrbanShelter.Exit(squad);
                if(squad.Passage!=null||squad.ExitBlocked)return;
            }
            squad.GroundPickupCarrier = null;
            int n = squad.Members.Length;
            order.Gate = gate.ToGlobalPosition();
            order.Step = step.ToGlobalPosition();
            order.Deadline = Time.time + 32f;
            order.HatchReadyAt = Time.time + GroundTransportHatch.OpeningSeconds;
            GroundTransportHatch.Hold(order.Vehicle.persistentID.Id,step);
            order.QueueLeader=-1;
            order.WalkPhases=new float[n];
            order.BoardingOrder = Enumerable.Range(0,n).OrderBy(i =>
                (squad.Members[i].Part.transform.position - step).sqrMagnitude).ToArray();
            squad.Boarding = new Embark
            {
                GroundCarrier = true,
                Positions = Array.ConvertAll(squad.Members, m => m.Part.transform.localPosition),
                Yaws = Array.ConvertAll(squad.Members, m => m.Part.transform.localEulerAngles.y),
                Phases = new byte[n]
            };
            // Capture the last world-space footprint before the ground
            // controller gives up ownership. A rendered local pose can be
            // tilted with the proxy, putting the outside files underground.
            var feet=new GlobalPosition[n];
            for(int i=0;i<n;i++)
            {
                var state=squad.MemberMotion?[i];
                var point=state!=null && state.Ready?state.GlobalWorld.ToLocalPosition():squad.Members[i].Part.transform.position;
                if(WalkSurface.RecoverTerrainHeight(point,squad.Vehicle,order.Vehicle,.04f,out var floor))point=floor;
                feet[i]=point.ToGlobalPosition();
            }
            squad.SetMode(SquadMode.Boarding, order.Vehicle.persistentID.Id, 0);
            for(int i=0;i<n;i++)
                squad.Boarding.Positions[i]=squad.transform.InverseTransformPoint(feet[i].ToLocalPosition());
            squad.ProtectFrom(order.Vehicle);
        }

        internal static void TickBoarding(Squad squad, float dt)
        {
            if (!active.TryGetValue(squad.CarrierId, out var order) || order.Squad!=squad || !order.Boarding)
            {
                // A despawn or ID reuse can remove the assignment before the
                // passenger update. Do not leave survivors in Boarding forever.
                var lost=Carrier(squad.CarrierId);
                if(lost==null || lost.disabled)
                    for(int i=0;i<squad.Members.Length;i++)
                        if(squad.Boarding.Phases[i]==4)squad.Members[i].Part.hitPoints=0f;
                squad.GroundPickupCarrier=null;
                Dismount.Finish(squad);
                return;
            }
            if (!ValidPassengers(order) || order.Vehicle.IsSlung() || order.Speed > StopSpeed * 2f || Time.time > order.Deadline)
            {
                if(Time.time>order.Deadline)RecordPathEvent("board_timeout");
                Plugin.Log.LogInfo("Ground transport boarding interrupted: " +
                    (order.Vehicle == null || order.Vehicle.disabled ? "carrier lost" : !ValidPassengers(order) || order.Vehicle.IsSlung() ? "carrier unavailable" : order.Speed > StopSpeed * 2f ? "carrier moved" :
                        $"rear access timed out (squad {squad.CarrierId}, leader {order.QueueLeader}, best gap {order.QueueBestGap:F2}, phases " + string.Join(",", squad.Boarding.Phases) + ")"));
                uint id = squad.CarrierId;
                AbortBoarding(order);
                order.Resume(restoreRoute: ValidPassengers(order));
                active.Remove(id);
                return;
            }
            if (Time.time < order.HatchReadyAt) return;
            var boarding = squad.Boarding;
            var step = order.Step.ToLocalPosition();
            var gate = order.Gate.ToLocalPosition();
            int rank = 0;
            // Follow the walkable rally lane, including angled approaches around nearby vehicles.
            var rear = Vector3.ProjectOnPlane(order.Rally.ToLocalPosition() - step, Vector3.up).normalized;
            if (rear.sqrMagnitude < .5f) rear = Vector3.ProjectOnPlane(step - gate, Vector3.up).normalized;
            var right = Vector3.Cross(rear, Vector3.up);
            CheckBoardingLead(order,step);
            bool walkingIn=false;
            foreach (int i in order.BoardingOrder)
            {
                if (squad.Members[i].Part.hitPoints <= 0f || boarding.Phases[i] == 4) continue;
                if (boarding.Independent(i)) { walkingIn = true; continue; }
                bool crossing = boarding.Phases[i] == 2;
                int queueSlot = rank++;
                float offset=queueSlot==0?0f:(queueSlot%2==0?-.21f:.21f);
                var target = crossing ? gate : step + rear * (1.02f * queueSlot) + right * offset;
                AdvanceBoarder(order, i, queueSlot==0, target, dt * DeploymentTempo.Value);
            }
            if (rank == 0 && !walkingIn)
            {
                ClearBoardingRoute(order);
                squad.GroundAutoDismount = order.AutoDismount;
                squad.GroundPickupCarrier = null;
                squad.SetMode(SquadMode.Carried, order.Vehicle.persistentID.Id, 0);
                order.RecoveryCooldown=order.Recovery;
                order.Boarding = order.ReservedExit = order.Recovery = order.MissileRelease = false;
                order.UnloadReason=null;
                order.GroupHitUntil = 0f;
                order.GroupContact = null;
                order.EarliestAuto = Time.time + 25f;
                order.Resume();
                return;
            }

        }

        private static void AdvanceBoarder(Transfer order, int index, bool first, Vector3 target, float dt)
        {
            var squad = order.Squad;
            var boarding = squad.Boarding;
            var world = squad.transform.TransformPoint(boarding.Positions[index]);
            bool approaching = boarding.Phases[index] == 0;
            if (approaching && WalkSurface.GroundNear(target, squad.Vehicle, order.Vehicle, .04f, .8f, 1.1f, out var support))
                target = support;
            if(approaching && order.BoardingRoutes?[index] is BoardingRoute route &&
               Time.time-route.ProgressAt>.85f && Time.time>=route.NextFootCheck)
            {
                route.NextFootCheck=Time.time+1f;
                if(WalkSurface.RecoverTerrainHeight(world,squad.Vehicle,order.Vehicle,.04f,out var floor))
                {
                    world=floor;
                    boarding.Positions[index]=squad.transform.InverseTransformPoint(world);
                    route.Reset(index,Vector3.Distance(world,target));
                }
            }
            var waypoint = approaching ? BoardingWaypoint(order, index, world, target) : target;
            if (approaching && waypoint==world && (world-target).sqrMagnitude>=.035f) return;
            var facing=Vector3.ProjectOnPlane(waypoint-world,Vector3.up);
            if(facing.sqrMagnitude>.001f)
            {
                var local=squad.transform.InverseTransformDirection(facing);
                float desired=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
                boarding.Yaws[index]=desired;
                var angle=Mathf.Abs(Mathf.DeltaAngle(squad.Members[index].Part.transform.localEulerAngles.y,desired));
                if(angle>100f)return;
                dt*=Mathf.Lerp(1f,.42f,Mathf.InverseLerp(30f,100f,angle));
            }
            var next = Vector3.MoveTowards(world, waypoint, WalkingSpeed * dt);
            if (approaching && !BoardStep(order,index,world,next,out next))
            {
                // A blocked head of the queue used to repeat the identical failed step until timeout.
                var toward = Vector3.ProjectOnPlane(waypoint - world, Vector3.up);
                float stride = Mathf.Min(WalkingSpeed * dt, toward.magnitude);
                if (stride <= .0001f) return;
                float side = (index & 1) == 0 ? 1f : -1f;
                bool clear = false;
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    float angle = (attempt < 2 ? 45f : attempt<4?80f:106f) * ((attempt & 1) == 0 ? side : -side);
                    var probe = world + Quaternion.AngleAxis(angle, Vector3.up) * toward.normalized * stride;
                    if (!BoardStep(order,index,world,probe,out next)) continue;
                    clear = true;
                    break;
                }
                if(!clear && order.BoardingRoutes?[index] is BoardingRoute blocked &&
                   blocked.Escape.TryStep(world,squad.Vehicle,BoardingHullException(order,world),.04f,dt*2.2f,out next))
                {
                    var escape=blocked.Escape;
                    blocked.Reset(index,Vector3.Distance(next,target));
                    blocked.Escape=escape;
                    clear=true;
                }
                if (!clear) return;
            }
            var move = squad.transform.InverseTransformDirection(next - world);
            move.y = 0f;
            if (move.sqrMagnitude > .000001f) boarding.Yaws[index] = Mathf.Atan2(move.x, move.z) * Mathf.Rad2Deg;
            boarding.Positions[index] = squad.transform.InverseTransformPoint(next);
            order.WalkPhases[index]+=move.magnitude*4f;
            if (InfantryViewCache.Near(world,Plugin.AnimationDistance.Value))
                SoldierModel.Animate(squad.Members[index].Model, order.WalkPhases[index] + index * .43f,
                    Mathf.Clamp01(move.magnitude / Mathf.Max(.001f,dt)), false, false);
            if (first && (next - target).sqrMagnitude < .035f)
            {
                boarding.Phases[index] = approaching ? (byte)2 : (byte)4;
                // Only a completed entry can extend the deadline, once per surviving passenger.
                if (!approaching) order.Deadline = Mathf.Max(order.Deadline, Time.time + 8f);
                SquadNet.Dirty = true;
            }
        }

        private static void AbortBoarding(Transfer order)
        {
            ClearBoardingRoute(order);
            var squad = order.Squad;
            if (order.Vehicle != null && escorts.TryGetValue(order.Vehicle, out var escort) && escort.Squad == squad)
            {
                if(!ValidPassengers(order) || order.Vehicle.IsSlung() || order.Recovery && Time.time>order.Deadline)
                    escorts.Remove(order.Vehicle);
                else escort.RetryAt = Time.time + Mathf.Max(8f, QuietSeconds);
            }
            squad.GroundPickupCarrier = null;
            if (squad.Mode == SquadMode.Boarding)
            {
                var boarding = squad.Boarding;
                for (int i = 0; i < squad.Members.Length; i++)
                {
                    // The network despawn clears server ownership before Unity
                    // destroys the GameObject at the end of the frame.
                    if (boarding.Phases[i] == 4 && (order.Vehicle == null || order.Vehicle.disabled ||
                        !order.Vehicle.IsServer || !order.Vehicle.isActiveAndEnabled))
                        squad.Members[i].Part.hitPoints = 0;
                    if (boarding.Phases[i] >= 2 && WalkSurface.Ground(order.Step.ToLocalPosition() +
                        squad.transform.right * (i % 3 - 1) * .54f - squad.transform.forward * (i / 3) * .7f,
                        squad.Vehicle, order.Vehicle, .04f, out var foot))
                        squad.Members[i].Part.transform.position = foot;
                }
                Dismount.Finish(squad);
            }
            else if (squad.GroundOrderRevision != order.BoardingRevision || squad.Mode!=SquadMode.Ground || squad.Destination!=order.Rally) return;
            else if (squad.Mode == SquadMode.Ground && squad.ManualDestination && !squad.Vehicle.disabled)
                NavigationPolicy.Hold(squad,explicitOrder:false);
            RestorePolicy(order, true);
        }

        private static void RestorePolicy(Transfer transfer, bool restoreManual)
        {
            var squad = transfer.Squad;
            squad.AutonomousObjectives = transfer.PreviousAutonomy;
            squad.EditorHold = transfer.PreviousEditorHold;
            if (!restoreManual || !transfer.PreviousManual || squad.Mode != SquadMode.Ground) return;
            ResumeSquadOrder(transfer);
        }

        private static void BeginDismount(Transfer order, Vector3 gate, Vector3 step, Vector3 rally)
        {
            var squad = order.Squad;
            var carrier = order.Vehicle;
            Plugin.Log.LogInfo($"[Vehicle deployment] {carrier.persistentID.Id} unloading {squad.AliveCount}, reason=" +
                (!order.AutomaticRelease ? "manual" : order.MissileRelease ? "incoming missile" : order.HitUntil > Time.time ? "hostile hit" :
                order.Assault && order.ApproachUntil > Time.time ? "group advance" :
                order.Assault ? "objective" :
                order.GroupHitUntil > Time.time && order.GroupContact != null &&
                    order.GroupContact.persistentID.Id == order.Battle.ContactId ? "shared contact" : "contact"));
            order.UnloadReason=ReleaseCause(order);
            Measure(order,"door");
            order.LockHeading();
            var facing = Quaternion.Euler(0, carrier.transform.eulerAngles.y, 0);
            squad.Vehicle.rb.position = rally;
            squad.Vehicle.rb.rotation = facing;
            squad.transform.SetPositionAndRotation(rally, facing);
            Vector3 localGate = squad.transform.InverseTransformPoint(gate);
            Vector3 localStep = squad.transform.InverseTransformPoint(step);
            int count = squad.Members.Length;
            var dismount = new Dismount
            {
                GroundCarrier = true, Ready = true, Entry = localGate,
                Exit = localStep, StepOff = localStep - Vector3.forward * .35f,
                Started = Time.time, Interval = DeploymentTempo.Duration(.48f), Speed = WalkingSpeed * DeploymentTempo.Value, DoorDelay = 0f,
                RegroupAt = Time.time, CabinRight = Vector3.right,
                ReleaseTimes = new float[count], GuardSides = new int[count],
                CabinStarts = new Vector3[count], Standing = new bool[count], TurnSeconds = new float[count]
            };
            GroundTransportHatch.Hold(carrier.persistentID.Id,step);
            float hatchReady = Time.time + GroundTransportHatch.OpeningSeconds;
            int rank = 0;
            for (int i = 0; i < count; i++)
            {
                bool alive = squad.Members[i].Part.hitPoints > 0;
                dismount.ReleaseTimes[i] = alive ? hatchReady + rank++ * dismount.Interval : -1f;
                dismount.CabinStarts[i] = localGate;
                dismount.Standing[i] = true;
                squad.Members[i].Part.transform.SetPositionAndRotation(gate,
                    Quaternion.LookRotation(-carrier.transform.forward, Vector3.up));
            }
            squad.Deployment = dismount;
            // Keep the committed lane in world coordinates for other drivers.
            order.Gate=gate.ToGlobalPosition();
            order.Step=step.ToGlobalPosition();
            squad.SetMode(SquadMode.Deploying, carrier.persistentID.Id, 0);
            squad.ProtectFrom(carrier);
            RestorePolicy(order, false);
            order.Rally = rally.ToGlobalPosition();
            // Consume a matched assignment only when the door really opens. Never
            // consume a transit waypoint for a contact dismount or a failed stop.
            if (order.Assault && !order.PreviousManual && !order.PreviousEditorHold)
            {
                var route = destinations.GetOrCreateValue(carrier);
                if (order.AssaultDriverGoal != default && HorizontalDistanceSq(route.Target, order.AssaultDriverGoal) <= 100f)
                    route.Used = true;
                if (order.HeldAssault || (order.AssaultObjective == null && order.AssaultDriverGoal != default))
                    route.ServedWaypoint = order.AssaultGoal;
            }
            if (order.AutomaticRelease && !order.PreviousManual && !order.PreviousEditorHold) BeginEscort(order);
        }

        internal static void Dismounted(Squad squad, uint carrierId)
        {
            if (!active.TryGetValue(carrierId, out var transfer) || transfer.Squad != squad || squad.AliveCount == 0) return;
            transfer.ReleaseHeading();
            if(transfer.Vehicle!=null&&!transfer.Vehicle.disabled)RememberExit(transfer.Vehicle,squad);
            if (transfer.AutomaticRelease)
            {
                transfer.Resume();
                if (escorts.TryGetValue(transfer.Vehicle, out var escort) && escort.Squad == squad)
                    escort.QuietUntil = Mathf.Max(escort.QuietUntil, Time.time + QuietSeconds);
            }
            if (transfer.PreviousManual) ResumeSquadOrder(transfer);
            else if (transfer.Assault && !transfer.PreviousEditorHold)
            {
                transfer.Resume();
                squad.AutonomousObjectives = true;
                NavigationPolicy.RememberObjective(squad, transfer.AssaultGoal);
                GroundMovement.SetDestination(squad, transfer.AssaultGoal);
            }
        }

        private static void ResumeSquadOrder(Transfer transfer)
        {
            if (transfer.PreviousRoute?.Length > 0)
                MapRoutes.Restore(transfer.Squad,transfer.PreviousRoute);
            else GroundMovement.SetDestination(transfer.Squad,transfer.PreviousDestination,true);
        }

        internal static bool CheckDismount(Squad squad, Dismount dismount)
        {
            if (dismount.AirframeClear) return true;
            var carrier = Carrier(squad.CarrierId);
            if (carrier == null || carrier.disabled || carrier.HQ.Value != squad.Vehicle.HQ.Value)
            {
                for (int i = 0; i < squad.Members.Length; i++)
                    if (!dismount.Outside(i)) squad.Members[i].Part.hitPoints = 0f;
                Dismount.Finish(squad);
                return false;
            }
            if(measurements!=null && active.TryGetValue(squad.CarrierId,out var timing))
                for(int i=0;i<squad.Members.Length;i++)
                    if(squad.Members[i].Part.hitPoints>0f&&dismount.Outside(i)){Measure(timing,"clear");break;}
            for (int i = 0; i < squad.Members.Length; i++)
                if (squad.Members[i].Part.hitPoints>0f&&!dismount.Outside(i)) return true;
            dismount.AirframeClear = true;
            if (active.TryGetValue(squad.CarrierId,out var order))
            {
                order.ReservedExit = false;
                order.ReleaseHeading();
                order.Resume(); // The last living passenger has cleared the ramp.
            }
            SquadNet.Dirty = true;
            return true;
        }
    }
}
