using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Keep the native world camera, listener, origin shifting, lighting, map
    // projection and render pipeline. Only its state changes during possession.
    internal static class VcsView
    {
        private static Eye state;
        internal static bool Active => state != null;
        internal static Camera Camera => state?.Manager ? state.Manager.mainCamera : null;
        internal static bool Seated => state?.Seated == true;
        internal static bool RopeGripVisible => state?.Grip.Shown == true;
        internal static bool LostAircraftContext
        {
            get
            {
                if(!Active||!GameManager.GetLocalAircraft(out var local)||!local||local.disabled||local.HasEjected())return false;
                if(local!=state.Parked)return true;
                if(local.IsLanded()||VcsFerry.Steering(local)){state.WheelsOffAt=-1f;return false;}
                // Match RetainSeat's half-second allowance only for a parked
                // aircraft settling on its suspension. Hand flight back
                // immediately if the aircraft is climbing or moving away.
                if(!local.rb||local.rb.linearVelocity.y>1.5f||local.rb.linearVelocity.sqrMagnitude>6.25f)return true;
                if(state.WheelsOffAt<0)state.WheelsOffAt=Time.unscaledTime;
                return Time.unscaledTime-state.WheelsOffAt>=.5f;
            }
        }
        internal static bool InMenu => (CursorManager.GetFlags() & ~(CursorFlags.Map|VcsRecon.Flag|VcsCommand.Flag|VcsDismount.Flag|VcsFirePanel.Flag|VcsVehicle.Flag|VcsDeployment.Flag|VcsCannonLoad.Flag|VcsThermal.Flag|VcsTransport.Flag)) != 0 ||
            GameplayUI.GameIsPaused || InputFieldChecker.InsideInputField || NativeInfantryPage.TextEntryFocused ||
            TransportUI.IsOpen || SquadCommandUI.IsOpen || InfantryCargoPanel.IsOpen ||
            (RadialMenuMain.i && RadialMenuMain.IsInUse());
        internal static bool Blocked => VcsDeath.Blocked || DynamicMap.mapMaximized || InMenu || !Application.isFocused ||
            Time.timeScale <= 0f || !MissionManager.IsRunning;

        internal static void Tick(Squad s, int index, Vector3 feet, float yaw, float pitch,
            bool crouch, float aim, float bob)
        {
            var manager = CameraStateManager.i;
            if ((!VcsVehicle.Direct && (!s || s.Members == null || index < 0 || index >= s.Members.Length ||
                s.Members[index]?.Part == null)) || !manager || !manager.mainCamera ||
                manager.currentState == null || !MissionManager.IsRunning || GameManager.IsHeadless)
            {
                Clear();
                return;
            }
            if (state != null && state.Manager != manager) Clear();
            if (state == null)
            {
                state = new Eye(manager);
                try { state.Take(); }
                catch { Clear(); throw; }
            }
            if (VcsVehicle.Direct) state.SetDriver();
            else state.Set(s, index, feet, yaw, pitch, crouch, aim, bob);
        }

        internal static void Clear()
        {
            var previous = state;
            if (previous == null) return;
            state = null;
            previous.Release();
        }

        // MenuFlightSafety already gates native pilot controls, all station
        // triggers, linked guns and delayed salvoes. The following systems read
        // pilot input separately, bypassing PilotPlayerState.
        [HarmonyPatch]
        private static class ManualAircraftAxes
        {
            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(SwingWingController), "CheckForManualInput");
                yield return AccessTools.Method(typeof(SwivelDuctSystem), "CheckForManualInput");
                yield return AccessTools.Method(typeof(DuctedThrustSystem), "ChooseOperatingMode");
            }
            private static bool Prefix(Aircraft ___aircraft) =>
                !Active || !___aircraft || !GameManager.IsLocalAircraft(___aircraft);
        }
        [HarmonyPatch(typeof(CameraControlUI), "OpenMenu")]
        private static class CameraTools { private static bool Prefix() => !Active; }
        [HarmonyPatch(typeof(RadialMenuMain), "Update")]
        private static class WeaponWheel { private static bool Prefix() => !Active || RadialMenuMain.IsInUse(); }
        [HarmonyPatch(typeof(CombatHUD), "TargetSelect")]
        private static class AircraftTarget { private static bool Prefix() => !Active || DynamicMap.mapMaximized; }

        private sealed class Eye : CameraBaseState
        {
            internal readonly CameraStateManager Manager;
            internal bool Seated { get; private set; }
            private readonly CameraBaseState previous;
            private readonly Unit followed;
            private readonly GlobalPosition previousPosition;
            private readonly Quaternion previousRotation;
            private readonly float oldNear, oldFov, oldTarget;
            internal Aircraft Parked { get; private set; }
            internal float WheelsOffAt=-1f;
            private float brake;
            private Member member;
            private Squad squad;
            private int index;
            private float yaw, pitch, aim, bob, crouched, seatYaw;
            private float seatToWorld, eyeHeight;
            private bool wasMoving;
            private GlobalPosition feet;
            private Bay bay;
            internal readonly VcsRopeGrip Grip = new VcsRopeGrip();
            readonly VcsCanopyView Chute = new VcsCanopyView();
            private readonly List<Renderer> body = new List<Renderer>(48);
            private readonly List<ShadowCastingMode> shadows = new List<ShadowCastingMode>(48);
            private bool masked;
            private readonly ReloadClearance clearance = new ReloadClearance();

            internal Eye(CameraStateManager manager)
            {
                Manager = manager;
                previous = manager.currentState;
                followed = manager.followingUnit;
                manager.GetCameraPosition(out previousPosition, out previousRotation);
                oldNear = manager.mainCamera.nearClipPlane;
                oldFov = manager.mainCamera.fieldOfView;
                oldTarget = manager.desiredFOV;
            }
            internal void Take()
            {
                if (GameManager.GetLocalAircraft(out var aircraft) && aircraft && !aircraft.disabled)
                {
                    MenuFlightSafety.ArmFor(aircraft);
                    aircraft.countermeasureTrigger = false;
                    if (aircraft.IsLanded() && aircraft.GetInputs() != null)
                    {
                        Parked = aircraft;
                        brake = aircraft.GetInputs().brake;
                        aircraft.GetInputs().brake = 1f;
                    }
                }
                // Clear the native orbit panel and detach the old follow event
                // before changing state. Native spectator permissions stay intact.
                Manager.SetFollowingUnit(null);
                Manager.SwitchState(this);
                if (DynamicMap.i && DynamicMap.mapMaximized) DynamicMap.i.Minimize();
                CursorManager.Refresh();
                RenderPipelineManager.beginCameraRendering += Mask;
                RenderPipelineManager.endCameraRendering += Unmask;
            }
            internal void SetDriver()
            {
                if (member != null)
                {
                    RestoreBody();
                    DropBay();
                    Grip.Release();Chute.Release();
                    member = null;
                    squad = null;
                    Seated = false;
                }
                if (Manager.currentState != this && !InMenu && !DynamicMap.mapMaximized)
                {
                    Manager.SetFollowingUnit(null);
                    Manager.SwitchState(this);
                }
            }
            internal void Set(Squad team, int slot, Vector3 at, float heading, float elevation,
                bool low, float sight, float bounce)
            {
                var soldier = team.Members[slot];
                if (member != soldier)
                {
                    DropBay();
                    Grip.Release();Chute.Release();
                    member = soldier;
                    squad = team;
                    index = slot;
                    Seated = wasMoving = false;
                    seatToWorld = eyeHeight = 0;
                    crouched = low ? 1f : 0f;
                }
                feet = at.ToGlobalPosition();
                yaw = heading;
                pitch = Mathf.Clamp(elevation, -88f, 88f);
                aim = Mathf.Clamp01(sight);
                bob = bounce;
                crouched = Mathf.MoveTowards(crouched, low ? 1f : 0f, Time.deltaTime / .14f);
                // A native map double-click can transiently enter orbit. Wait
                // until the map closes before recovering the soldier's view.
                if (Manager.currentState != this && !InMenu && !DynamicMap.mapMaximized)
                {
                    Manager.SetFollowingUnit(null);
                    Manager.SwitchState(this);
                }
            }
            public override void EnterState(CameraStateManager manager)
            {
                // SetFollowingUnit(null) entered the native free state first,
                // including detaching the pivot and disabling cockpit overlays.
                manager.mainCamera.nearClipPlane = .035f;
                manager.cameraVelocity = Vector3.zero;
            }
            public override void LeaveState(CameraStateManager manager)
            {
                RestoreBody();
                VcsFpvHands.Hide();
                Grip.Hide();Chute.Hide();
                if (!manager.mainCamera) return;
                manager.mainCamera.nearClipPlane = oldNear;
                manager.SetDesiredFoV(oldTarget, oldFov);
            }
            public override void ChangeState(CameraStateManager manager) { }
            public override void FixedUpdateState(CameraStateManager manager) { }
            public override void UpdateState(CameraStateManager manager)
            {
                if (VcsScout.Camera(manager)||VcsVehicle.UpdateCamera(manager))
                {
                    Seated = false;
                    Grip.Hide();Chute.Hide();
                    DropBay();
                    return;
                }
                if (!squad || member?.Part == null || !manager.mainCamera) return;
                bool foot = VcsTransit.OnFoot(squad,index);
                bool manual = !foot && VcsTransit.Walking(squad,index);
                bool movingDeck = manual && VcsTransit.SeatedView(squad,index);
                bool seat = !foot && (manual ? movingDeck : AtSeat());
                if (seat && !Seated) seatYaw = yaw;
                if (!seat && Seated)
                {
                    // Convert the view back to world coordinates exactly once. Keep
                    // mouse movement since the last frame and the heading seen on
                    // the bench, even if the carrier turned after boarding.
                    Vcs.Yaw = yaw = Mathf.Repeat(yaw + seatToWorld, 360f);
                    seatToWorld = 0;
                }
                Seated = seat;
                if (Seated && new PersistentID { Id = squad.CarrierId }.TryGetUnit(out var unit) &&
                    unit && !unit.disabled)
                {
                    Grip.Hide();Chute.Hide();
                    Seat(unit, out var point, out var facing);
                    // Preserve the heading at the instant we stand, sit or cross
                    // the sill. Afterwards the deck carries our frame of reference.
                    if(movingDeck && VcsTransit.Aisle(squad,index,out var live,out float h))
                    {
                        facing=unit.transform.rotation;
                        eyeHeight=eyeHeight<=0?h:Mathf.MoveTowards(eyeHeight,h,2.4f*Time.deltaTime);
                        point=live+unit.transform.up*(eyeHeight+bob*.6f);
                    }
                    else eyeHeight=unit is Aircraft?(point-member.Part.transform.position).y:bay.EyeHeight;
                    if(wasMoving!=movingDeck)
                        seatYaw=yaw-Mathf.DeltaAngle(facing.eulerAngles.y,yaw+seatToWorld);
                    wasMoving=movingDeck;
                    var rotation = facing * Quaternion.Euler(pitch, Mathf.DeltaAngle(seatYaw, yaw), 0f);
                    seatToWorld = Mathf.DeltaAngle(yaw, rotation.eulerAngles.y);
                    manager.transform.SetPositionAndRotation(point, rotation);
                }
                else
                {
                    DropBay();
                    wasMoving=false;
                    var position = foot||manual ? feet.ToLocalPosition() : member.Part.transform.position;
                    float height = foot&&Vcs.Current.Prone?.42f:Mathf.Lerp(1.62f, 1.14f, crouched);
                    if (!foot && (squad.Mode == SquadMode.Boarding && squad.Boarding?.Phases != null &&
                        index < squad.Boarding.Phases.Length && squad.Boarding.Phases[index] is >= 1 and <= 5 ||
                        squad.Mode == SquadMode.Deploying && squad.Deployment != null && !squad.Deployment.Outside(index)))
                        height = 1.05f; // duck through the hatch
                    eyeHeight = eyeHeight <= 0 ? height : Mathf.MoveTowards(eyeHeight, height, 3.5f * Time.deltaTime);
                    var offset = Grip.Offset(squad, index, member.Part.transform, position, eyeHeight);
                    manager.transform.SetPositionAndRotation(position + Vector3.up * (eyeHeight + bob) + offset,
                        Quaternion.Euler(pitch, yaw, 0));
                }
                if(!seat&&foot&&VcsStation.Eye(member,out var mount))
                    manager.transform.position=mount;
                // A stowed optic must not magnify the operator's held quad.
                float fov = !seat&&foot&&!VcsScout.Open?VcsKit.Fov(aim):67f;
                if(!seat&&foot&&FieldOperators.Detached(member))VcsFortification.Camera(member,manager.transform,ref fov,aim);
                if(!seat&&foot&&!FieldOperators.Detached(member))
                {
                    VcsVisualMotion.Camera(manager.transform,member);
                    VcsLean.Camera(manager.transform);
                    VcsTube.Camera(manager.transform,member,ref fov);
                    VcsCannonLoad.Camera(manager.transform,member,ref fov);
                }
                if(!seat&&foot&&VcsDirectLoad.Station)
                    VcsDirectLoad.Camera(manager.transform,member,ref fov);
                if(!seat&&foot&&VcsHowitzer.Station)
                    VcsHowitzer.Camera(manager.transform,member,ref fov);
                VcsMotorcycle.Camera(manager.transform,member,ref fov);
                VcsLanyard.Tick(manager.transform,member);
                Chute.Tick(manager.transform, squad, index, member, ref fov);
                manager.SetDesiredFoV(fov, fov);
            }
            private bool AtSeat()
            {
                if (squad.CarrierId == 0) return false;
                if (squad.Mode == SquadMode.Carried) return true;
                // A rope team starts staging as a group. Keep each soldier's
                // view attached to the moving cabin until they reach the door.
                if (squad.Mode == SquadMode.Paradropping && squad.Flight?.Members != null &&
                    (uint)index < squad.Flight.Members.Length)
                    return squad.Flight.Members[index].Phase == FlightPhase.Waiting;
                if (squad.Mode == SquadMode.Boarding)
                    return squad.Boarding?.Phases != null && index < squad.Boarding.Phases.Length &&
                        squad.Boarding.Phases[index] == 4;
                var exit = squad.Deployment;
                if (squad.Mode != SquadMode.Deploying || exit == null) return false;
                if (exit.GroundCarrier)
                    return exit.ReleaseTimes != null && index < exit.ReleaseTimes.Length &&
                        (exit.ReleaseTimes[index] < 0f || Time.time < exit.ReleaseTimes[index]);
                // Aircraft dismounts are staggered. The squad starts deploying
                // before each individual is scheduled to leave the bench.
                return exit.CabinStarts != null && index < exit.CabinStarts.Length &&
                    (exit.ReleaseTimes == null || index >= exit.ReleaseTimes.Length ||
                        Time.time < exit.WalkStart(index));
            }
            private void Seat(Unit carrier, out Vector3 eye, out Quaternion facing)
            {
                if (carrier is Aircraft a && !KarTransport.Is(a.definition))
                {
                    DropBay();
                    // Cabin.Pose places the same physical member in its assigned
                    // bench or overflow spot, accounting for custom layouts.
                    var root = member.Part.transform;
                    facing = root.rotation;
                    float height = member.CabinStanding ? 1.57f : 1.24f;
                    if (squad.Mode == SquadMode.Paradropping && squad.Flight?.Members != null)
                        height = Mathf.Lerp(1.24f, 1.57f, squad.Flight.Members[index].CabinStand);
                    if (CompactAirTransport.Is(a.definition)) height = CompactAirTransport.Vepr(a.definition) ? .89f : 1.02f;
                    eye = root.position + facing * new Vector3(0, height, .06f);
                    return;
                }
                if (bay == null || bay.Vehicle != carrier)
                {
                    DropBay();
                    bay = new Bay(carrier, squad, index);
                }
                bay.View(out eye, out facing);
            }
            private void DropBay() { bay?.Dispose(); bay = null; }

            // Render-only masking preserves local hitboxes, LOD, weapon and
            // animation state, other players' views and the soldier's shadow.
            private void Mask(ScriptableRenderContext context, Camera camera)
            {
                StationDetail.Begin(camera,Manager&&camera==Manager.mainCamera);
                if (masked || !Manager || Manager.currentState != this || camera != Manager.mainCamera) return;
                VcsThermal.Begin(camera);
                VcsOpticalGlass.Begin(camera);
                VcsVehicle.MaskCab();
                if (member?.Part == null || member.Model.Dead) return;
                member.Part.GetComponentsInChildren(false, body);
                shadows.Clear();
                // Compact the mask list in place. Emplacement and LOD renderers
                // left alone here must not receive a redundant shadow update at camera end.
                bool rider=Motorbikes.Is(squad.Spec);
                for (int i=0;i<body.Count;i++)
                {
                    var renderer=body[i];
                    if(!renderer||!renderer.enabled||renderer.forceRenderingOff)continue;
                    if(Chute.Visible(renderer))continue;
                    if(rider&&VcsMotorcycle.Visible(member,renderer)||StationDetail.Visible(renderer)||VcsVisualMotion.VisibleStation(member,renderer)||VcsCannonLoad.Visible(member,renderer)||VcsDirectLoad.Visible(member,renderer))continue;
                    var mode=renderer.shadowCastingMode;
                    if(mode==ShadowCastingMode.ShadowsOnly)continue;
                    body[shadows.Count]=renderer;
                    shadows.Add(mode);
                    renderer.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
                }
                masked = true;
                try { bay?.Mask(camera); clearance.Mask(camera,squad,member); }
                catch { RestoreBody(); throw; }
            }
            private void Unmask(ScriptableRenderContext context, Camera camera)
            {
                if (Manager && camera == Manager.mainCamera) RestoreBody();
                StationDetail.End(Manager&&camera==Manager.mainCamera);
            }
            private void RestoreBody()
            {
                Chute.RestoreLines();
                bay?.Restore();
                clearance.Restore();
                VcsVehicle.UnmaskCab();
                if (!masked) return;
                for (int i = 0; i < shadows.Count; i++)
                    if (body[i]) body[i].shadowCastingMode = shadows[i];
                body.Clear();
                shadows.Clear();
                masked = false;
            }

            internal void Release()
            {
                VcsMotorcycle.DropView();VcsThermal.Clear();
                RenderPipelineManager.beginCameraRendering -= Mask;
                RenderPipelineManager.endCameraRendering -= Unmask;
                RestoreBody();
                Grip.Release();Chute.Release();
                DropBay();
                if (Parked && GameManager.IsLocalAircraft(Parked) && Parked.GetInputs() != null)
                {
                    Parked.GetInputs().brake = Parked.IsLanded() ? brake : 0f;
                    VcsMapHooks.ReturnToAircraft();
                }
                member = null;
                squad = null;
                if (!Manager || Manager != CameraStateManager.i || !Manager.mainCamera) return;
                if (Manager.currentState != this) return;
                if (!Manager.isActiveAndEnabled) { LeaveState(Manager); return; }
                if (!MissionManager.IsRunning)
                {
                    Manager.SwitchState(Manager.freeState);
                    return;
                }
                if (GameManager.GetLocalAircraft(out var local) && local && !local.disabled &&
                    !local.HasEjected() && (local != Parked || !local.IsLanded() ||
                    !followed || previous == Manager.selectionState || followed.disabled ||
                    !followed.gameObject.activeInHierarchy))
                {
                    Manager.SetFollowingUnit(local);
                    Manager.SwitchState(Manager.cockpitState);
                }
                else if (followed && !followed.disabled && followed.gameObject.activeInHierarchy)
                {
                    Manager.SetFollowingUnit(followed);
                    if (followed is Aircraft a && GameManager.IsLocalAircraft(a) && !a.HasEjected() &&
                        (previous == Manager.cockpitState || previous == Manager.chaseState))
                        Manager.SwitchState(previous);
                }
                else Manager.SetCameraPosition(previousPosition, previousRotation);
                CursorManager.Refresh();
            }
        }

        // The stock ground hatch shows its interior only while open. Reuse
        // that exact mesh and its measured sill for the closed compartment.
        // Everything added here is local presentation with no physics or IDs.
        private sealed class Bay
        {
            internal readonly Unit Vehicle;
            private readonly Squad squad;
            private readonly GameObject root, shell, liner;
            private readonly Transform[] passengers;
            private readonly GroundTransportHatch.Mount mount;
            private readonly Quaternion slope;
            private readonly int seat;
            private Transform openInterior;
            private readonly List<Renderer> hullParts=new List<Renderer>(40), muted=new List<Renderer>(16);
            private readonly Transform[] helmets;
            private readonly Renderer[][] seatedParts;
            private Transform rear,hatch;
            private float refresh;
            internal float EyeHeight=>mount.Height*.73f*Mathf.Cos(mount.Tilt*Mathf.Deg2Rad);
            internal Bay(Unit vehicle, Squad squad, int index)
            {
                Vehicle = vehicle;
                this.squad = squad;
                mount=VcsTransit.Mount(vehicle);
                slope = Quaternion.Euler(mount.Tilt, 0, 0);
                root = new GameObject("VCS passenger view");
                root.transform.SetParent(vehicle.transform, false);
                root.transform.localPosition = mount.Sill;
                shell = ModelAssets.MeshObject("Passenger deck", root.transform, Vector3.zero,
                    TroopBayDetail.LevelCabin("VCS " + vehicle.definition.jsonKey, mount.Height, mount.Tilt)).gameObject;
                liner = ModelAssets.MeshObject("Aft closure", root.transform, new Vector3(0, 0, .035f), TroopBayDetail.Liner).gameObject;
                shell.transform.localRotation = liner.transform.localRotation = slope;
                shell.transform.localScale = liner.transform.localScale = new Vector3(mount.Width, mount.Height, 1);
                var light = new GameObject("Bay lamp").AddComponent<Light>();
                light.transform.SetParent(root.transform, false);
                light.transform.localPosition = Point(0f, .82f, .72f);
                light.color = new Color(.83f, .95f, 1f);
                light.range = 1.7f;
                light.intensity = .85f;
                light.shadows = LightShadows.None;
                passengers = new Transform[squad.Members.Length];
                helmets = new Transform[passengers.Length];
                seatedParts = new Renderer[passengers.Length][];
                // Compact carriers have three facing pairs. In a squad larger
                // than six, reserve the controlled passenger's slot first.
                int rank = 0;
                for (int i = 0; i < index; i++)
                {
                    var m = squad.Members[i];
                    if (m.Part && m.Part.hitPoints > 0 && !m.Model.Dead && !FieldOperators.Detached(m)) rank++;
                }
                seat = rank % 6;
                rank = 0;
                for (int i = 0; i < passengers.Length; i++)
                {
                    var m = squad.Members[i];
                    if (m.Part == null || m.Part.hitPoints <= 0 || m.Model.Dead || FieldOperators.Detached(m)) continue;
                    int slot = rank++;
                    if (i == index || slot == seat || slot >= 6) continue;
                    var model = SoldierAppearance.SquadVisual(squad.Spec, m.Role, root.transform,
                        squad.VisualFaction(), FactionUniform.Special(squad.Spec));
                    if (!model) continue;
                    var clip = model.GetComponentInChildren<Animation>();
                    if (clip)
                    {
                        bool correct = Plugin.SeatedIKCorrection.Value && clip["FastRope"] == null && clip["Idle"] != null;
                        clip.Play(correct || clip["Sit"] == null ? "Idle" : "Sit");
                        clip.Sample();
                        clip.Stop();
                        if (correct) SoldierAppearance.PoseCargoPreview(model);
                    }
                    var tr = passengers[i] = model.transform;
                    var offset = Point(Side(slot) * .365f, .022f, Depth(slot)+(slot%2==0?-.035f:.035f));
                    tr.localPosition = offset;
                    tr.localRotation = Quaternion.Euler(0, -Side(slot) * 90f, 0f);
                    var confined = new CompactPassage(model);
                    bool low = mount.Height * Mathf.Cos(mount.Tilt * Mathf.Deg2Rad) < 1.35f;
                    confined.Fit(low, 1f, 0f, low ? -.875f : -1.055f, vehicle.transform.up, Mathf.Abs(offset.x));
                    helmets[i] = Upright(model,mount.Width,mount.Height*Mathf.Cos(mount.Tilt*Mathf.Deg2Rad),slot);
                    confined.Tuck(low, 1f);
                    seatedParts[i] = model.GetComponentsInChildren<Renderer>(true);
                }
            }
            static Transform Upright(GameObject rig,float width,float height,int slot)
            {
                // CompactPassage also supports standing/climbing poses. When two
                // facing benches share a narrow hull, keep helmets on their own
                // side of the aisle by bringing the seated torso back at the hips.
                Transform spine=null,head=null,hips=null,root=rig.transform;
                foreach(var t in rig.GetComponentsInChildren<Transform>(true))
                {
                    if(t.name=="Spine")spine=t;
                    else if(t.name=="Head")head=t;
                    else if(t.name=="Pelvis")hips=t;
                    if(spine&&head&&hips)break;
                }
                if(!spine||!head||!hips)return head;
                float reach=Mathf.Clamp(width*.365f-.361f,.036f,.15f);
                var p=root.InverseTransformPoint(head.position);
                if(p.z>reach)
                {
                    float arm=Mathf.Max(.21f,Vector3.Dot(head.position-spine.position,root.up));
                    float tilt=Mathf.Clamp(Mathf.Atan2(p.z-reach,arm)*Mathf.Rad2Deg,0,33f);
                    spine.rotation=Quaternion.AngleAxis(-tilt,root.right)*spine.rotation;
                    head.rotation=Quaternion.AngleAxis(tilt*.69f,root.right)*head.rotation;
                }
                // Keep the eyepiece and helmet away from the standing
                // passenger without leaning the entire rig through the roof.
                float intrusion=root.InverseTransformPoint(head.position).z-reach;
                hips.position-=root.forward*Mathf.Clamp(intrusion,0,.048f);
                float above=root.InverseTransformPoint(head.position).y+.279f-height*.938f;
                hips.position-=root.up*Mathf.Clamp(above,0,.065f);
                head.rotation=Quaternion.AngleAxis((slot%3-1)*9f,root.up)*head.rotation;
                return head;
            }
            private static float Side(int slot) => (slot & 1) == 0 ? -1 : 1;
            private static float Depth(int slot) => .553f + ((slot / 2) % 3) * .505f;
            private Vector3 Point(float x, float y, float z) =>
                slope * new Vector3(x * mount.Width, y * mount.Height, 0) + Vector3.forward * z;
            internal void View(out Vector3 position, out Quaternion rotation)
            {
                if (Time.unscaledTime>=refresh || !openInterior && squad.Mode!=SquadMode.Carried && Time.unscaledTime>=refresh-.84f) Refresh();
                bool closed = !openInterior || !openInterior.gameObject.activeInHierarchy;
                if (closed != shell.activeSelf) { shell.SetActive(closed); liner.SetActive(closed); }
                for (int i = 0; i < passengers.Length; i++)
                {
                    if (!passengers[i]) continue;
                    var m = squad.Members[i];
                    bool show = m.Part && m.Part.hitPoints > 0 && !m.Model.Dead &&
                        (squad.Mode == SquadMode.Carried || squad.Mode == SquadMode.Boarding && squad.Boarding.Phases[i] == 4 ||
                        squad.Mode == SquadMode.Deploying && Time.time < squad.Deployment.ReleaseTimes[i]);
                    if (passengers[i].gameObject.activeSelf != show) passengers[i].gameObject.SetActive(show);
                }
                position = root.transform.TransformPoint(Point(Side(seat) * .27f, .73f, Depth(seat)));
                rotation = root.transform.rotation * Quaternion.Euler(0, -Side(seat) * 110f, 0);
            }
            // Solid exterior hulls and animated cargo LODs can pass through
            // the passenger space. Only mask this vehicle for the local eye.
            // Keep the real ramp, the aperture and the shared passenger kit.
            private void Refresh()
            {
                refresh=Time.unscaledTime+1f;
                openInterior=Vehicle.transform.Find("Passenger compartment");
                rear=Vehicle.transform.Find("Infantry rear access");
                hatch=Vehicle.transform.Find("Infantry hatch hinge");
                Vehicle.GetComponentsInChildren(true,hullParts);
                int kept=0;
                for(int i=0;i<hullParts.Count;i++)
                {
                    var r=hullParts[i];
                    if(!(r is MeshRenderer || r is SkinnedMeshRenderer))continue;
                    var tr=r.transform;
                    if(tr.IsChildOf(root.transform)||openInterior&&tr.IsChildOf(openInterior)||
                        rear&&tr.IsChildOf(rear)||hatch&&tr.IsChildOf(hatch))continue;
                    hullParts[kept++]=r;
                }
                if(kept<hullParts.Count)hullParts.RemoveRange(kept,hullParts.Count-kept);
            }
            internal void Mask(Camera camera)
            {
                if(!Vehicle||!root||!camera)return;
                var eye=camera.transform.position;
                var local=root.transform.InverseTransformPoint(eye);
                if(local.z<-.15f||local.z>2.18f)return;
                for(int i=0;i<hullParts.Count;i++)
                {
                    var r=hullParts[i];
                    if(!r||!r.enabled||r.forceRenderingOff||!r.gameObject.activeInHierarchy)continue;
                    r.forceRenderingOff=true;muted.Add(r);
                }
                // The native uniform is one skinned mesh with a 2.4 m
                // animation envelope. Its bounding box surrounds most of
                // this cabin. Test the actual helmet in the seated pose.
                // Keep the entire rider together, including rank patches,
                // helmet, boots and separate weapon and armour renderers.
                for (int i=0;i<passengers.Length;i++)
                {
                    if(!helmets[i]||!passengers[i]||!passengers[i].gameObject.activeInHierarchy)continue;
                    var centre=helmets[i].position+passengers[i].up*.076f+passengers[i].forward*.026f;
                    if((eye-centre).sqrMagnitude>.185f*.185f)continue;
                    var parts=seatedParts[i];
                    for(int j=0;j<parts.Length;j++)
                    {
                        var r=parts[j];
                        if(!r||!r.enabled||r.forceRenderingOff||!r.gameObject.activeInHierarchy)continue;
                        r.forceRenderingOff=true;muted.Add(r);
                    }
                }
            }
            internal void Restore()
            {
                for(int i=0;i<muted.Count;i++)if(muted[i])muted[i].forceRenderingOff=false;
                muted.Clear();
            }
            internal void Dispose()
            {
                Restore();
                if (!root) return;
                root.SetActive(false);
                Object.Destroy(root);
            }
        }
    }
}
