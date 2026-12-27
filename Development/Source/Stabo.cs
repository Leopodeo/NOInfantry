using System;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class Stabo
    {
        internal const byte Action = 39;
        private const float LiftSeconds = 2.6f;
        private const float LowerSeconds = 2.8f;
        private const float HoverCeiling = 22f;
        private const float MemberReach = 18f;
        private static Material cableMaterial;

        internal static bool Supported(Aircraft aircraft)
        {
            if (aircraft == null || aircraft.definition == null || DoorRouting.RearRampOnly(aircraft.definition) ||
                PrimroseCompatibility.Is(aircraft.definition) || KarTransport.Is(aircraft.definition)) return false;
            return Transport.Supported(aircraft.definition);
        }

        internal static bool Eligible(Squad squad)
        {
            return squad != null && squad.Initialized && (SFRescue.Capable(squad) || ParachutePlan.Capable(squad.Spec));
        }

        internal static Squad Attached(Aircraft aircraft)
        {
            if (aircraft == null) return null;
            uint id = aircraft.persistentID.Id;
            foreach (var squad in Squad.Live)
                if (squad != null && squad.Mode == SquadMode.ExternalLift && squad.CarrierId == id &&
                    squad.Vehicle != null && !squad.Vehicle.disabled) return squad;
            return null;
        }

        private static Aircraft Carrier(Squad squad)
        {
            return new PersistentID { Id = squad.CarrierId }.TryGetUnit(out var unit) ? unit as Aircraft : null;
        }

        private static Vector3 Anchor(Aircraft aircraft)
        {
            return aircraft.transform.TransformPoint(new Vector3(0, Cabin.For(aircraft).Floor - .65f, 0));
        }

        internal static Vector3 LoadPoint(Aircraft aircraft) => Anchor(aircraft);
        private static Vector3 Aft(Aircraft aircraft)
        {
            var direction = -aircraft.transform.forward;
            direction.y = 0;
            return direction.normalized;
        }

        private static bool Hover(Aircraft aircraft, bool pickup, out float height)
        {
            height = 0f;
            if (aircraft.rb == null || aircraft.rb.velocity.sqrMagnitude > 9f ||
                aircraft.transform.up.y < .84f) return false;
            Vector3 anchor = Anchor(aircraft);
            if (!WalkSurface.GroundNear(anchor, aircraft, null, 0, .3f, HoverCeiling, out var floor)) return false;
            height = anchor.y - floor.y;
            return !pickup || height >= 6f && !aircraft.IsLanded();
        }

        private static bool OnLandingSurface(Aircraft aircraft)
        {
            // Stock IsLanded also reports a slow hover below 5 m. Check
            // clearance under the airframe on the host, including remote aircraft.
            return Transport.GroundSafe(aircraft) &&
                WalkSurface.GroundNear(Anchor(aircraft), aircraft, null, 0f, 1f, .85f, out _);
        }

        internal static string Request(Aircraft aircraft, bool allowSetDown = true)
        {
            if (!Supported(aircraft)) return "STABO requires a compatible hover transport.";
            var squad = Attached(aircraft);
            if (squad != null)
                return allowSetDown ? SetDown(squad, aircraft, false) :
                    "STABO: team already on the line. Land for automatic set-down.";
            if (!Hover(aircraft, true, out _))
                return "STABO: hold a low, steady hover above the extraction area.";
            if (PhysicalRopes.Deployed(aircraft) || FieldCabin.RampBusy(aircraft) ||
                Squad.Live.Any(s => s != null && s.CarrierId == aircraft.persistentID.Id &&
                    (s.Mode == SquadMode.Boarding || s.Mode == SquadMode.Deploying || s.Mode == SquadMode.Paradropping)))
                return "STABO: finish the current aircraft transport operation first.";
            Vector3 anchor = Anchor(aircraft);
            var candidate = Squad.Live.Where(s => Eligible(s) && s.Server && s.Mode == SquadMode.Ground &&
                    !s.Vehicle.disabled && s.AliveCount > 0 && aircraft.HQ.Value != null &&
                    s.Vehicle.HQ.Value == aircraft.HQ.Value && InReach(s.transform.position, anchor, 12f))
                .OrderBy(s => (s.transform.position - anchor).sqrMagnitude)
                .FirstOrDefault(s => FieldOperators.Count(s) == 0 &&
                    s.Members.All(m => m.Part.hitPoints <= 0 || InReach(m.Part.transform.position, anchor, MemberReach)) &&
                    SFRescue.EscortsInReach(s, anchor, MemberReach));
            if (candidate == null)
                return "STABO: bring a friendly SAR, Special Forces or paratrooper squad and its escorts directly below the aircraft.";
            candidate.External = StaboFlight.Begin(candidate);
            SFRescue.SuspendEscorts(candidate, aircraft);
            candidate.SetMode(SquadMode.ExternalLift, aircraft.persistentID.Id, 0);
            Transport.TrackCarrier(aircraft);
            InfantryDiagnostics.Event("stabo_pickup", candidate, "aircraft=" + aircraft.persistentID.Id);
            return candidate.Spec.Name + ": lifting onto the extraction line. Hold the hover until secured.";
        }

        private static bool InReach(Vector3 point, Vector3 anchor, float radius)
        {
            Vector3 delta = point - anchor;
            return delta.x * delta.x + delta.z * delta.z <= radius * radius && delta.y <= 2f && delta.y >= -30f;
        }

        internal static string SetDown(Squad squad, Aircraft aircraft, bool handover)
        {
            var state = squad.External;
            if (state == null || state.Phase == StaboFlight.Stage.Lifting) return "STABO: wait until the team is secured.";
            if (state.Phase == StaboFlight.Stage.Lowering)
            {
                if (handover && CSAR.FriendlyBase(aircraft)) state.Handover = true;
                return "STABO: the team is already lowering.";
            }
            bool landed = OnLandingSurface(aircraft);
            if (!landed && !Hover(aircraft, false, out _))
                return "STABO: hold a low, steady hover or land before setting the team down.";
            if (!TryLower(squad, aircraft, handover, landed))
                return "STABO: no clear ground for the team near the aircraft. Move to another spot.";
            return handover ? "STABO: lowering the team and pilots for base handover." :
                "STABO: lowering the team.";
        }

        private static bool TryLower(Squad squad, Aircraft aircraft, bool handover, bool landed)
        {
            if (!FindSetDown(squad, aircraft, out var center, out var yaw, out var feet) ||
                !CSAR.StaboPlanLanding(squad, aircraft, center, Quaternion.Euler(0, yaw, 0))) return false;
            squad.External.GroundSetDown = landed;
            BeginLowering(squad, center, yaw, feet, handover);
            return true;
        }

        private static void AutomaticSetDown(Squad squad, Aircraft aircraft, StaboFlight state)
        {
            if (!OnLandingSurface(aircraft))
            {
                state.SetDownBlocked = false;
                state.NextSetDownAttempt = 0f;
                return;
            }
            if (Time.time < state.NextSetDownAttempt) return;
            state.NextSetDownAttempt = Time.time + 1f;
            bool handover = CSAR.ExternalCount(aircraft)>0 && CSAR.FriendlyBase(aircraft);
            if (TryLower(squad, aircraft, handover, true))
                TransportUI.NoticeFor(aircraft, "Lowering the team. Stay on the ground.");
            else if (!state.SetDownBlocked)
            {
                state.SetDownBlocked = true;
                TransportUI.NoticeFor(aircraft, "Can't lower the team here. Move to clear ground.");
            }
        }

        private static bool FindSetDown(Squad squad, Aircraft aircraft, out Vector3 center, out float yaw,
            out GlobalPosition[] feet)
        {
            Vector3 aft = Aft(aircraft), right = Vector3.Cross(aft, Vector3.up);
            Vector3 anchor = Anchor(aircraft);
            float distance = Mathf.Max(11f, Mathf.Abs(Cabin.For(aircraft).Rear) + 8f);
            var rotation = Quaternion.LookRotation(aft);
            yaw = rotation.eulerAngles.y;
            feet = new GlobalPosition[squad.Members.Length];
            for (int attempt = 0; attempt < 5; attempt++)
            {
                int side = attempt == 0 ? 0 : (attempt % 2 == 1 ? 1 : -1) * ((attempt + 1) / 2);
                var guess = anchor + aft * distance + right * (side * 6f);
                if (!WalkSurface.GroundNear(guess, squad.Vehicle, aircraft, Plugin.GroundHeight.Value, 2, HoverCeiling + 3, out center) ||
                    !WalkSurface.Free(center, squad.Vehicle, null)) continue;
                bool clear = true;
                for (int i = 0; i < feet.Length; i++)
                {
                    var member = center + rotation * Catalog.Formation(i, feet.Length);
                    if (!WalkSurface.GroundNear(member, squad.Vehicle, aircraft, 0, 1.5f, 2.5f, out var grounded) ||
                        !WalkSurface.Free(grounded, squad.Vehicle, null))
                    {
                        clear = false;
                        break;
                    }
                    feet[i] = grounded.ToGlobalPosition();
                }
                if (clear) return true;
            }
            center = default(Vector3);
            return false;
        }

        private static void BeginLowering(Squad squad, Vector3 center, float yaw, GlobalPosition[] feet, bool handover)
        {
            var state = squad.External;
            state.SampleStart(squad);
            state.StartRoot = squad.transform.position.ToGlobalPosition();
            state.Phase = StaboFlight.Stage.Lowering;
            state.Recovering = false;
            state.Progress = 0f;
            state.Landing = center.ToGlobalPosition();
            state.LandingYaw = yaw;
            state.LandingFeet = feet;
            state.Handover = handover;
            CSAR.StaboLower(squad);
            SquadNet.Dirty = true;
        }

        internal static void Tick(Squad squad)
        {
            var state = squad.External;
            if (state == null) return;
            var aircraft = Carrier(squad);
            if (aircraft == null || aircraft.disabled)
            {
                if (squad.Server)
                {
                    CSAR.StaboCrash(squad, aircraft);
                    CrashEjection.Begin(squad, aircraft, "external transport lost");
                }
                return;
            }

            if (squad.Server)
            {
                float dt = Time.deltaTime;
                var anchor = Anchor(aircraft);
                if (state.Phase == StaboFlight.Stage.Lifting && !state.Recovering && state.Progress < .5f &&
                    (!InReach(state.StartRoot.ToLocalPosition(), anchor, 25f) || aircraft.rb.velocity.sqrMagnitude > 64f))
                {
                    Vector3 initial = state.StartRoot.ToLocalPosition();
                    RestoreGround(squad, initial, squad.transform.rotation, state.StartFeet);
                    CSAR.StaboReleased(squad, aircraft, false, initial, true);
                    TransportUI.NoticeFor(aircraft, "Pickup cancelled. Hold your hover until the team is secured.");
                    return;
                }
                if (state.Phase == StaboFlight.Stage.Suspended)
                {
                    if (Time.time >= state.NextGroundProbe)
                    {
                        state.NextGroundProbe = Time.time + .15f;
                        state.DesiredAftOffset = 0f;
                        if (WalkSurface.GroundNear(anchor, squad.Vehicle, aircraft, 0, .3f, 16f, out var floor))
                        {
                            float height = anchor.y - floor.y;
                            state.DesiredAftOffset = Mathf.Max(11f, Mathf.Abs(Cabin.For(aircraft).Rear) + 8f) * Mathf.InverseLerp(10f, 2f, height);
                        }
                    }
                    state.AftOffset = Mathf.MoveTowards(state.AftOffset, state.DesiredAftOffset, dt * 7f);
                    AutomaticSetDown(squad, aircraft, state);
                }
                if (state.Phase == StaboFlight.Stage.Lowering && (state.GroundSetDown ?
                    !OnLandingSurface(aircraft) : !Transport.GroundSafe(aircraft) && aircraft.rb.velocity.sqrMagnitude > 16f))
                {
                    state.SampleStart(squad);
                    state.StartRoot = squad.transform.position.ToGlobalPosition();
                    state.Phase = StaboFlight.Stage.Lifting;
                    state.Progress = 0f;
                    state.Recovering = true;
                    state.Handover = false;
                    CSAR.StaboLower(squad);
                    SquadNet.Dirty = true;
                    TransportUI.NoticeFor(aircraft, "Set-down cancelled. Team still on the line.");
                }
                if (state.Phase != StaboFlight.Stage.Suspended)
                {
                    float seconds = state.Phase == StaboFlight.Stage.Lifting ? LiftSeconds : LowerSeconds;
                    state.Progress = Mathf.Clamp01(state.Progress + dt / seconds);
                }
            }

            Render(squad, aircraft, state);
            if (!squad.Server) return;

            CSAR.StaboFollow(squad, aircraft, state);
            if (state.Progress < 1f) return;
            if (state.Phase == StaboFlight.Stage.Lifting)
            {
                state.Phase = StaboFlight.Stage.Suspended;
                SquadNet.Dirty = true;
                TransportUI.NoticeFor(aircraft, "Team secured on the line. Land on clear ground to set them down.");
            }
            else if (state.Phase == StaboFlight.Stage.Lowering)
            {
                var ground = state.Landing.ToLocalPosition();
                bool handover = state.Handover && CSAR.FriendlyBase(aircraft);
                RestoreGround(squad, ground, Quaternion.Euler(0, state.LandingYaw, 0), state.LandingFeet);
                int credit = CSAR.StaboReleased(squad, aircraft, handover, ground);
                TransportUI.NoticeFor(aircraft, credit==1?"Team down. Rescued pilot handed over.":
                    credit>1?$"Team down. {credit} rescued pilots handed over.":"Team down and clear of the line.");
            }
        }

        private static void RestoreGround(Squad squad, Vector3 center, Quaternion facing, GlobalPosition[] feet)
        {
            squad.Vehicle.rb.position = center;
            squad.Vehicle.rb.rotation = facing;
            squad.transform.SetPositionAndRotation(center, facing);
            for (int i = 0; i < feet.Length; i++)
                if (squad.Members[i].Part.hitPoints > 0)
                    squad.Members[i].Part.transform.SetPositionAndRotation(feet[i].ToLocalPosition(), facing);
            squad.SetMode(SquadMode.Ground, 0, 0);
            if (squad.Server)
            {
                GroundPose.Capture(squad);
                AssemblyAreas.Remember(squad, center);
            }
        }

        private static void Render(Squad squad, Aircraft aircraft, StaboFlight state)
        {
            if (state.Lines == null) state.Lines = new LineRenderer[squad.Members.Length];
            if (state.RenderedFeet == null) state.RenderedFeet = new Vector3[squad.Members.Length];
            Vector3 anchor = Anchor(aircraft);
            var aft = Aft(aircraft);
            var right = Vector3.Cross(aft, Vector3.up);
            var facing = Quaternion.LookRotation(aft);
            float blend = Mathf.SmoothStep(0f, 1f, state.Progress);
            float bottom = anchor.y - 14f;
            if (WalkSurface.GroundNear(anchor + aft * state.AftOffset, squad.Vehicle, aircraft, 0, 3f, 16f, out var floor))
                bottom = floor.y + .15f;
            Vector3 root = anchor + aft * state.AftOffset - Vector3.up * 5f;
            root.y = Mathf.Max(root.y, bottom);
            if (state.Phase == StaboFlight.Stage.Lifting) root = Vector3.Lerp(state.StartRoot.ToLocalPosition(), root, blend);
            if (state.Phase == StaboFlight.Stage.Lowering) root = Vector3.Lerp(state.StartRoot.ToLocalPosition(), state.Landing.ToLocalPosition(), blend);
            squad.Vehicle.rb.position = root;
            squad.transform.SetPositionAndRotation(root, facing);
            float spread = Mathf.Clamp01((bottom - anchor.y + 8f) / 4f);
            for (int i = 0, rank = 0; i < squad.Members.Length; i++)
            {
                var member = squad.Members[i];
                if (member.Part.hitPoints <= 0 || member.Model.Dead)
                {
                    if (state.Lines[i] != null) state.Lines[i].enabled = false;
                    continue;
                }
                int lane = rank % 2;
                int level = rank++ / 2;
                float side = lane == 0 ? -1f : 1f;
                var foot = anchor + right * (side * .88f) +
                    aft * (state.AftOffset + level * spread * .95f) -
                    Vector3.up * (2.9f + level * 1.25f);
                foot.y = Mathf.Max(foot.y, bottom);
                if (state.Phase == StaboFlight.Stage.Lifting)
                    foot = Vector3.Lerp(state.StartFeet[i].ToLocalPosition(), foot, blend);
                if (state.Phase == StaboFlight.Stage.Lowering)
                    foot = Vector3.Lerp(state.StartFeet[i].ToLocalPosition(), state.LandingFeet[i].ToLocalPosition(), blend);
                member.Part.transform.SetPositionAndRotation(foot, facing);
                state.RenderedFeet[i] = foot;
                var line = state.Lines[i];
                if (line == null) state.Lines[i] = line = Cable(squad.transform);
                if (line == null) continue;
                line.enabled = true;
                line.SetPosition(0, anchor + right * (.52f * side));
                line.SetPosition(1, GripPoint(foot, facing));
            }
        }

        private static Vector3 GripPoint(Vector3 foot, Quaternion facing) =>
            foot + facing * new Vector3(0, 1.32f, .38f);

        internal static bool MemberGrip(Squad squad, int index, out Vector3 grip)
        {
            grip = Vector3.zero;
            var state = squad.External;
            if (squad.Mode != SquadMode.ExternalLift || state == null || state.RenderedFeet == null || index < 0)
                return false;
            grip = GripPoint(state.RenderedFeet[index], squad.Members[index].Part.transform.rotation);
            return true;
        }

        internal static LineRenderer Cable(Transform owner)
        {
            if (cableMaterial == null)
            {
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) return null;
                cableMaterial = new Material(shader) { name = "STABO braided line",mainTexture=ArtSurface.Rope() };
            }
            var cable = new GameObject("STABO extraction line");
            cable.transform.SetParent(owner, false);
            var line = cable.AddComponent<LineRenderer>();
            line.positionCount = 2;line.textureMode=LineTextureMode.Tile;
            line.sharedMaterial = cableMaterial;
            line.widthMultiplier = .045f;
            line.startColor = line.endColor = new Color(.072f, .069f, .06f, 1f);
            return line;
        }
    }
}
