using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class GroundTransport
    {
        private struct DismountBattle
        {
            internal float HostileFoot, HostileArmor, HostileOther, FriendlyFoot, FriendlyArmor, Incoming;
            internal float Readiness, AntiArmor, DistanceToGoal, FrontDistance;
            // 0.7.49.17: Separate own combat capability and air exposure from friendly ground support.
            internal float CarrierFirepower, ArmorTier, SoftTier, ArmorRange, SoftRange, AirPressure;
            internal GlobalPosition AirPoint;
            internal bool Objective, Exchanging, HasFront;
            internal GlobalPosition FrontGlobal, SecondFrontGlobal;
            internal bool HasSecondFront;
            internal uint ContactId;
            internal float Demand => HostileFoot + HostileArmor + HostileOther;
            internal float Support => FriendlyFoot + FriendlyArmor;
            internal float Strength => Readiness + Support + CarrierFirepower + AntiArmor * Mathf.Min(HostileArmor, 3f) * .32f;
            internal bool NeedCover => Incoming > .6f && Demand > Strength * .93f ||
                HostileArmor > HostileFoot + 1.8f && Demand > Strength * 1.08f;
        }

        private enum DismountDecision { Passing, Assault, Fight, Outmatched, NoSafeExit }
        private static float CombatSector => Plugin.GroundDismountSector.Value;
        private const float AirCoverRequired = .55f; // 0.7.49.17: Shared air exposure threshold.
        private static readonly RaycastHit[] dismountCoverHits = new RaycastHit[16];

        private static bool ArmedGroundUnit(Unit unit)
        {
            if (unit == null || unit.GetComponent<FieldStructure>() != null) return false;
            if (unit.GetComponent<Squad>() is Squad squad)
                return squad.Mode == SquadMode.Ground && squad.AliveCount > 0;
            if (unit.GetComponent<FieldWeapon>() is FieldWeapon field)
                return field.CanFire && UsableGroundWeapon(field.Armament, 0f, 0f);
            return GroundWeaponScore(unit, 0f) > 0f;
        }

        // 0.7.49.17: Use the native armor-tier field and count the best available capability once.
        private static float GroundWeaponScore(Unit unit, float armorTier, float distance = 0f)
        {
            if (unit == null || unit.weaponStations == null) return 0f;
            float best = 0f;
            foreach (var station in unit.weaponStations)
            {
                if (station == null || station.Cargo || station.Weapons == null) continue;
                foreach (var weapon in station.Weapons)
                {
                    if (UsableGroundWeapon(weapon, armorTier, distance))
                        best = Mathf.Max(best, weapon.info.effectiveness.antiSurface);
                }
            }
            return best;
        }

        private static bool UsableGroundWeapon(Weapon weapon, float armorTier, float distance)
        {
            if (weapon == null || !weapon.gameObject.activeInHierarchy) return false;
            var info = weapon.info;
            return info != null && !info.sling && info.effectiveness.antiSurface > .01f &&
                info.armorTierEffectiveness >= armorTier && weapon.GetAmmoTotal() > 0 &&
                (distance <= 0f || info.targetRequirements.maxRange >= distance);
        }

        private static bool HostileAircraft(Aircraft aircraft, Mirage.NetworkBehaviour faction) =>
            aircraft != null && !aircraft.disabled && faction != null && aircraft.HQ.Value != null &&
            aircraft.HQ.Value != faction;

        private static void RateAirThreat(Aircraft aircraft, Vector3 reported, Vector3 at, ref DismountBattle battle)
        {
            var delta = reported - at;
            float range = Plugin.GroundDismountAirRange.Value;
            float height = reported.y - at.y;
            if (range <= 0f || delta.sqrMagnitude >= range * range ||
                height < 12f || GroundWeaponScore(aircraft, 0f, delta.magnitude) <= 0f) return;
            float pressure = 1f - delta.magnitude / range;
            if (pressure <= battle.AirPressure) return;
            battle.AirPressure = pressure;
            battle.AirPoint = reported.ToGlobalPosition();
        }

        private static float GroundArmor(Unit unit) => unit.definition?.armorTier ?? 0f;
        private static Vector3 Flat(Vector3 delta) => Vector3.ProjectOnPlane(delta, Vector3.up);

        private static DismountBattle ObserveBattle(Transfer order, bool objective, GlobalPosition goal)
        {
            var carrier = order.Vehicle;
            var at = carrier.transform.position;
            Vector3 motion = carrier.rb == null ? Vector3.zero : Flat(carrier.rb.velocity);
            Vector3 heading = motion.sqrMagnitude > 4f ? motion.normalized : Flat(carrier.transform.forward).normalized;
            Vector3 approach = objective ? Flat(goal.ToLocalPosition() - at).normalized : heading;
            float sinceHit = Time.time - order.IncomingAt;
            var battle = new DismountBattle
            {
                Objective = objective,
                DistanceToGoal = objective ? Flat(goal.ToLocalPosition() - at).magnitude : float.PositiveInfinity,
                Incoming = HostileGroundContact(order.IncomingContact, carrier.HQ.Value)
                    ? Mathf.Clamp01(1f - sinceHit / Plugin.GroundDismountMemory.Value) : 0f,
                Exchanging = Time.time < order.ThreatUntil && HostileGroundContact(order.CombatContact, carrier.HQ.Value),
                Readiness = .4f
            };
            foreach (var member in order.Squad.Members)
            {
                if (member.Part == null || member.Part.hitPoints <= 0f || member.Model.Dead || FieldOperators.Detached(member)) continue;
                if (member.Weapon is Gun gun && SquadSupply.GunAmmo(gun)>0) battle.Readiness += .15f;
                if (member.Secondary != null && ShortAT.Remaining(member.Secondary) > 0 &&
                    (member.Role == Role.AntiTank || member.Role == Role.GuidedAntiTank ||
                     InfantryProjectiles.IsRocket(member.Secondary.info)))
                    battle.AntiArmor += 1f;
            }

            if (!(carrier.HQ.Value is FactionHQ faction)) return battle;
            if (Plugin.GroundDismountAirRange.Value > 0f && HostileAircraft(order.AirAttacker, faction))
            {
                battle.AirPressure = Mathf.Clamp01(1f - (Time.time - order.AirIncomingAt) / Plugin.GroundDismountMemory.Value);
                battle.AirPoint = order.AirIncomingPoint;
            }
            // A nearby hit is a report, not a second direct hit. Prefer a newer
            // native track and never count the same unit twice.
            bool shared = Time.time < order.GroupHitUntil && HostileGroundContact(order.GroupContact, faction) &&
                !(battle.Incoming > 0f && order.GroupContact == order.IncomingContact) &&
                !(battle.Exchanging && order.GroupContact == order.CombatContact);
            float primary = 0f, secondary = 0f;
            foreach (var contact in NativeContacts.For(faction))
            {
                // 0.7.49.17: Reports are already cached. Air contacts do not create a ground unload trigger.
                if (contact is Aircraft aircraft && HostileAircraft(aircraft, faction))
                    RateAirThreat(aircraft, AIAircraftPolicy.ReportedPosition(faction, aircraft), at, ref battle);
                if (contact == order.IncomingContact && battle.Incoming > 0f) continue;
                if (contact == order.CombatContact && battle.Exchanging) continue;
                if (!HostileGroundContact(contact, faction)) continue;
                if (shared && contact == order.GroupContact) shared = false;
                Vector3 point = AIAircraftPolicy.ReportedPosition(faction, contact);
                RateContact(contact, point, at, motion, approach, 0f, ref battle, ref primary, ref secondary);
            }
            if (shared)
                RateContact(order.GroupContact, order.GroupPoint.ToLocalPosition(), at, motion, approach, 0f,
                    ref battle, ref primary, ref secondary);
            if (battle.Exchanging && !(order.CombatContact == order.IncomingContact && battle.Incoming > 0f))
                RateContact(order.CombatContact, order.CombatPoint.ToLocalPosition(), at, motion, approach, .45f,
                    ref battle, ref primary, ref secondary, true);
            if (battle.Incoming > 0f && HostileGroundContact(order.IncomingContact, faction))
                RateContact(order.IncomingContact, order.IncomingPoint.ToLocalPosition(), at, motion, approach, battle.Incoming,
                    ref battle, ref primary, ref secondary, battle.Exchanging && order.CombatContact == order.IncomingContact);

            if (battle.Demand > 0f)
            {
                float armored = battle.HostileArmor > 0f ? GroundWeaponScore(carrier, battle.ArmorTier, battle.ArmorRange) : 0f;
                float soft = battle.HostileFoot + battle.HostileOther > 0f ? GroundWeaponScore(carrier, battle.SoftTier, battle.SoftRange) : 0f;
                battle.CarrierFirepower = Plugin.GroundDismountOwnWeapons.Value *
                    (armored * battle.HostileArmor + soft * (battle.HostileFoot + battle.HostileOther)) / battle.Demand;
            }
            if (!battle.Objective && battle.Demand < .5f) return battle;
            Vector3 front = battle.FrontGlobal.ToLocalPosition();
            foreach (var id in faction.factionUnits)
            {
                if (!id.TryGetUnit(out var unit) || unit == carrier || unit == null ||
                    unit.disabled || unit.HQ.Value != faction || !GroundContactKind(unit)) continue;
                Vector3 offset = unit.transform.position - at;
                float radius = battle.HasFront ? Plugin.GroundDismountSupportRange.Value : CombatSector;
                float distance = Flat(offset).magnitude;
                if (distance > radius || Mathf.Abs(offset.y) > 25f || !ArmedGroundUnit(unit)) continue;
                float relevance = 1f - distance / radius * .75f;
                if (battle.HasFront && Flat(unit.transform.position - front).sqrMagnitude >
                    (battle.FrontDistance + 100f) * (battle.FrontDistance + 100f)) relevance *= .35f;
                if (unit.GetComponent<Squad>() is Squad friendly)
                    battle.FriendlyFoot += friendly.AliveCount * .12f * relevance;
                else battle.FriendlyArmor += (GroundArmor(unit) >= 3f ? 1f : .45f) * relevance;
            }
            battle.FriendlyArmor = Mathf.Min(battle.FriendlyArmor, 4f);
            battle.FriendlyFoot = Mathf.Min(battle.FriendlyFoot, 4f);
            return battle;
        }

        private static void RateContact(Unit unit, Vector3 point, Vector3 at, Vector3 motion, Vector3 approach,
            float exchange, ref DismountBattle battle, ref float primary, ref float secondary, bool firing = false)
        {
            var delta = point - at;
            var flat = Flat(delta);
            float distance = flat.magnitude;
            var direction = flat.normalized;
            var troops = unit.GetComponent<Squad>();
            // Some stock staffed structures do not expose a normal vehicle
            // station list. Only a direct exchange qualifies them. Scenery
            // and unoccupied player-built positions still do not trigger it.
            bool directPost=exchange>0f && unit is Building && unit.GetComponent<FieldWeapon>()==null &&
                (unit.definition?.jsonKey=="gabionBunker1" || unit.definition?.jsonKey=="pillbox");
            // The carrier itself has engaged this live, hostile ground unit.
            // Distance, elevation and a missing station list only filter reports.
            if (!firing && (Mathf.Abs(delta.y) > 40f || !directPost && !ArmedGroundUnit(unit))) return;
            float range = troops != null ? Plugin.GroundDismountInfantry.Value : Plugin.GroundDismountVehicles.Value;
            if (range > 0f)
                range += Mathf.Clamp(Vector3.Dot(motion, direction) * Plugin.GroundDismountLookAhead.Value, -range * .4f, 90f);
            if (exchange > 0f) range = Mathf.Max(range, Plugin.GroundDismountExchangeRange.Value);
            if (!firing && (range <= 0f || distance > range)) return;
            // Keep the floor of the existing falloff even with all radii set to zero.
            if (firing) range = Mathf.Max(1f, Mathf.Max(range, distance));
            float alignment = Vector3.Dot(direction, approach);
            if (exchange == 0f && alignment < -.45f && (motion.sqrMagnitude > 4f || battle.Objective)) return;
            float factor = Mathf.Lerp(.38f, 1f, 1f - distance / range) *
                Mathf.Lerp(.55f, 1f, (alignment + 1f) * .5f) + exchange * .40f;
            float pressure;
            if (troops != null)
            {
                battle.HostileFoot += pressure = troops.AliveCount * .25f * factor;
                TrackWeaponTarget(0f, distance, ref battle.SoftTier, ref battle.SoftRange);
            }
            else if (GroundArmor(unit) >= 3f)
            {
                battle.HostileArmor += pressure = GroundArmor(unit) * .95f * factor;
                TrackWeaponTarget(GroundArmor(unit), distance, ref battle.ArmorTier, ref battle.ArmorRange);
            }
            else
            {
                battle.HostileOther += pressure = (unit is Building ? 2.8f : 1.6f) * factor;
                TrackWeaponTarget(GroundArmor(unit), distance, ref battle.SoftTier, ref battle.SoftRange);
            }
            if (pressure > primary)
            {
                battle.SecondFrontGlobal = battle.FrontGlobal;
                battle.HasSecondFront = battle.HasFront;
                secondary = primary;
                primary = pressure;
                battle.FrontGlobal = point.ToGlobalPosition();
                battle.HasFront = true;
                battle.ContactId = unit.persistentID.Id;
                battle.FrontDistance = distance;
            }
            else if (pressure > secondary)
            {
                secondary = pressure;
                battle.SecondFrontGlobal = point.ToGlobalPosition();
                battle.HasSecondFront = true;
            }
        }

        private static void TrackWeaponTarget(float tier, float distance, ref float toughest, ref float nearest)
        {
            if (tier < toughest || tier == toughest && nearest > 0f && distance >= nearest) return;
            toughest = tier;
            nearest = distance;
        }

        private static DismountDecision Decide(Transfer order, DismountBattle battle)
        {
            // Explicit triggers take priority over convoy quotas and pressure holds.
            // Bridge, speed, door clearance and lane reservations are still checked.
            if (battle.Objective && AssaultDistance > 0f &&
                (battle.DistanceToGoal <= AssaultDistance || order.ApproachUntil > Time.time))
                return DismountDecision.Assault;
            if (order.HitUntil > Time.time) return DismountDecision.Fight;
            bool engaged = battle.Exchanging || battle.Demand >= .5f;
            // 0.7.49.17: A brief dwell and a lower release threshold prevent stop/resume oscillation.
            bool heldForThreat = order.LastDecision == DismountDecision.Outmatched;
            if (heldForThreat && Time.time < order.DecisionSince + Plugin.GroundDismountDecisionLock.Value)
                return DismountDecision.Outmatched;
            if (!engaged) return DismountDecision.Passing;
            float ratio = Plugin.GroundDismountOutmatchedRatio.Value - (heldForThreat ? .15f : 0f);
            if (engaged && (battle.Demand > battle.Strength * ratio ||
                battle.HostileArmor > battle.HostileFoot + 2.1f && battle.AntiArmor == 0f &&
                battle.FriendlyArmor < 1f && battle.HostileArmor > battle.Strength))
                return DismountDecision.Outmatched;
            // A second transport can use a separate clear lane even when
            // both are reacting to the same report. Reserve physical space only.
            return DismountDecision.Fight;
        }

        private static bool NearCover(Vector3 foot, Vector3 contact, Squad squad, GroundVehicle carrier)
        {
            // 0.7.49.17: Two of three body-height/offset samples must see solid cover.
            var side = Vector3.Cross(Vector3.up, Flat(contact - foot).normalized) * .38f;
            var target = contact + Vector3.up;
            bool low = CoverRay(foot + Vector3.up * .5f - side, target, contact, squad, carrier);
            bool middle = CoverRay(foot + Vector3.up * .95f, target, contact, squad, carrier);
            return low && middle || (low || middle) &&
                CoverRay(foot + Vector3.up * 1.35f + side, target, contact, squad, carrier);
        }

        private static bool CoverRay(Vector3 origin, Vector3 target, Vector3 contact, Squad squad, GroundVehicle carrier)
        {
            var ray = target - origin;
            int hits = Physics.RaycastNonAlloc(origin, ray.normalized, dismountCoverHits,
                Mathf.Min(24f, ray.magnitude), WalkSurface.Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                var collider = dismountCoverHits[i].collider;
                if (collider == null || WalkSurface.Ignore(collider, squad.Vehicle, carrier)) continue;
                var owner = WalkSurface.Owner(collider);
                if ((dismountCoverHits[i].point - contact).sqrMagnitude < 9f || owner is Aircraft) continue;
                if (owner is GroundVehicle vehicle && (vehicle.HQ.Value != carrier.HQ.Value ||
                    vehicle.rb != null && vehicle.rb.velocity.sqrMagnitude > 1f)) continue;
                return true;
            }
            return false;
        }

        private static bool CombatRouteScore(GroundVehicle carrier, Squad squad, DismountBattle battle,
            Vector3 step, Vector3 rally, out float score)
        {
            score = 0f;
            // 0.7.49.17: A nearby armed aircraft favors overhead cover. Recent attack vetoes exposed exits.
            if (battle.AirPressure > 0f)
            {
                bool shelter = NearCover(rally, battle.AirPoint.ToLocalPosition(), squad, carrier);
                if (!shelter && battle.AirPressure >= AirCoverRequired) return false;
                if (shelter) score += 3f * battle.AirPressure;
            }
            if (!battle.HasFront) return true;
            var advance = Flat(rally - step).normalized;
            var front = battle.FrontGlobal.ToLocalPosition();
            var direction = Flat(front - step).normalized;
            bool cover = NearCover(rally, front, squad, carrier);
            score += (cover ? 4f : 0f) - Vector3.Dot(advance, direction) * 2.5f;
            if (battle.HasSecondFront)
            {
                var second = battle.SecondFrontGlobal.ToLocalPosition();
                score -= Vector3.Dot(advance, Flat(second - step).normalized) * 1.4f;
                if (NearCover(rally, second, squad, carrier)) score += 1.5f;
            }
            return !battle.NeedCover || cover;
        }
    }
}
