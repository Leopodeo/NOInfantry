using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NOInfantry.Squads
{
    public sealed class SupplyGlideStore : Weapon
    {
        internal const string Key = "LEO_GRASSHOPPER_SUPPLY_GLIDER";
        internal const string Title = "Grasshopper Supply Glider";
        internal static WeaponMount Mount;
        private static Aircraft heldAircraft;
        private static bool triggerUsed;
        private sealed class RampRelease
        {
            internal Aircraft Carrier;
            internal FactionHQ Faction;
            internal WeaponStation Station;
            internal SupplyGlideStore Store;
            internal GlobalPosition Point;
            internal BayDoor[] Doors;
            internal float Deadline, Distance, Speed;
            internal bool Rolling, Returning, ContactDrop;
        }
        private static readonly List<RampRelease> pending = new();

        internal const string PylonKey = "LEO_GRASSHOPPER_SUPPLY_GLIDER_PYLON";
        internal const string PylonTitle = "Grasshopper Supply Glider (Pylon)";
        internal static WeaponMount PylonMount;
        [SerializeField] private bool pylonCarriage;
        private const float PylonOffset = .27f;

        internal static void Install(Encyclopedia encyclopedia)
        {
            if (Mount == null) Mount = CreateMount(false);
            if (PylonMount == null) PylonMount = CreateMount(true);
            foreach (var mount in new[] { Mount, PylonMount })
                if (!encyclopedia.weaponMounts.Contains(mount)) encyclopedia.weaponMounts.Add(mount);
            foreach (var definition in encyclopedia.aircraft)
            {
                if (definition?.unitPrefab == null || !definition.unitPrefab.TryGetComponent<Aircraft>(out var carrier) ||
                    carrier.weaponManager?.hardpointSets == null) continue;
                foreach (var set in carrier.weaponManager.hardpointSets)
                {
                    if (set?.hardpoints == null || set.hardpoints.Count == 0 || set.weaponOptions == null ||
                        set.hardpoints.Any(p => p?.transform == null)) continue;
                    WeaponMount option = null;
                    if ((definition.jsonKey == "QuadVTOL1" || definition.jsonKey == "UtilityHelo1") &&
                        CargoBayOccupancy.Bay(set) == CargoBayOccupancy.Bays.Rear)
                        option = Mount;
                    else if (ExternalPylon(definition.jsonKey, set)) option = PylonMount;
                    if (option != null && !set.weaponOptions.Contains(option)) set.weaponOptions.Add(option);
                }
            }
        }

        private static WeaponMount CreateMount(bool pylon)
        {
            string key = pylon ? PylonKey : Key;
            string title = pylon ? PylonTitle : Title;
            var mount = ScriptableObject.CreateInstance<WeaponMount>();
            mount.name = mount.jsonKey = key;
            mount.mountName = title;
            mount.emptyMass = 8f;
            mount.emptyDrag = pylon ? .04f : .02f;
            mount.ammo = 1;
            var info = ScriptableObject.CreateInstance<WeaponInfo>();
            info.name = key;
            info.shortName = pylon ? "Grasshopper Pylon" : "Grasshopper";
            info.weaponName = title;
            info.description = (pylon ? "Externally mounted supply glider" : "Rear-ramp powered glider")
                + " carrying a 100 kg ammunition cache. Press Fire to drop near the selected ground contact, or choose a landing zone on the tactical map.";
            info.weaponIcon = SupplyGlideView.Icon();
            info.weaponPrefab = SupplyGlideMunition.Definition.unitPrefab;
            info.massPerRound = FieldStructures.Definitions[0].mass;
            info.costPerRound = Economy.Dollars(40000);
            info.fireInterval = .4f;
            info.rearmGround = info.rearmShip = true;
            var prefab = new GameObject(key);
            prefab.transform.SetParent(Catalog.Templates.transform, false);
            mount.prefab = prefab;
            mount.info = info;
            var store = prefab.AddComponent<SupplyGlideStore>();
            store.info = info;
            store.ammo = 1;
            store.Rearmable = true;
            store.pylonCarriage = pylon;
            store.loadedModel = GrasshopperModel.Create(prefab.transform).gameObject;
            if (pylon)
            {
                store.loadedModel.transform.localPosition = Vector3.down * PylonOffset;
                store.loadedModel.GetComponent<GrasshopperModel>().PylonStowed();
            }
            return mount;
        }

        internal static bool PylonName(string carrier, string slot)
        {
            switch (carrier)
            {
                case "UtilityHelo1": return slot == "Left Fuselage Pylon" || slot == "Right Fuselage Pylon";
                case "AttackHelo1": return slot == "Stub Pylons";
                case "QuadVTOL1": return slot == "Left Sponson Pylon" || slot == "Right Sponson Pylon";
                case "CAS1": case "Multirole1": case "EW1":
                    return string.Equals(slot, "Inner Wing Pylons", StringComparison.OrdinalIgnoreCase);
                case "Fighter1": case "FastBomber1": case "Aryx_CargoPlane1": return slot == "Wing Pylons";
                default: return false;
            }
        }

        private static bool ExternalPylon(string carrier, HardpointSet slot) =>
            PylonName(carrier, slot.name) && (CargoBayOccupancy.Bay(slot) & (CargoBayOccupancy.Bays.Front | CargoBayOccupancy.Bays.Rear)) == 0 &&
            slot.hardpoints.All(h => h?.transform != null && (h.bayDoors == null || h.bayDoors.All(d => d == null)));

        internal static bool IsStore(WeaponInfo info) => info != null && (info == Mount?.info || info == PylonMount?.info);
        internal static bool Carries(Aircraft aircraft) => aircraft != null && !aircraft.disabled &&
            aircraft.weaponStations.Any(station => station.Weapons.Any(w => w is SupplyGlideStore));

        [SerializeField] private GameObject loadedModel;
        private GrasshopperModel model;
        private float mirrorStart=-1f;
        private float mirrorReturnAt,mirrorReturnDistance;
        private bool mirroredDeparture;
        public override int GetFullAmmo() => 1;
        public override int GetAmmoLoaded() => ammo;
        public override int GetAmmoTotal() => ammo;

        private void Update()
        {
            if(loadedModel==null)return;
            bool visible=ammo>0&&!mirroredDeparture;
            if(loadedModel.activeSelf!=visible)loadedModel.SetActive(visible);
            if(mirrorStart<0f||!visible||attachedUnit is not Aircraft carrier)return;
            float elapsed=Mathf.Max(0f,Time.time-mirrorStart);
            float distance=mirrorReturnAt>0f?
                Mathf.Max(0f,mirrorReturnDistance-(Time.time-mirrorReturnAt)*2.7f):RollDistance(elapsed);
            if(elapsed>16f||mirrorReturnAt>0f&&distance<=0f)MirrorRoll(0);
            else PoseRoll(carrier,distance,out _);
        }

        public override void Rearm(int quantity, WeaponStation station)
        {
            ammo = Mathf.Clamp(ammo + quantity, 0, GetFullAmmo());
            if(ammo>0)mirroredDeparture=false;
            UpdateStation(station);
        }

        internal void UpdateStation(WeaponStation station)
        {
            if (station == null) return;
            station.AccountAmmo();
            station.Updated();
            if (attachedUnit is Aircraft aircraft && aircraft.IsServer)
                SupplyGlideDelivery.ShareAmmo(aircraft, station, this);
        }

        internal static void ReleaseTrigger(Aircraft aircraft)
        {
            if (heldAircraft == aircraft) triggerUsed = false;
        }

        internal static string Launch(Aircraft aircraft, byte stationNumber)
            => QueueLaunch(aircraft,stationNumber,null,out _);

        internal static string QueueLaunch(Aircraft aircraft, byte stationNumber, GlobalPosition? selected, out bool queued, bool fromContact = false)
        {
            queued=false;
            if (aircraft == null || !aircraft.IsServer || aircraft.disabled || !MissionManager.IsRunning ||
                aircraft.HQ.Value is not FactionHQ faction || aircraft.rb == null)
                return "Supply delivery unavailable.";
            var station = aircraft.weaponStations.FirstOrDefault(s => s.Number == stationNumber);
            if (station == null || !IsStore(station.WeaponInfo)) return "Select the Grasshopper Supply Glider station.";
            var store = station.Weapons.OfType<SupplyGlideStore>()
                .FirstOrDefault(w => w != null && w.attachedUnit == aircraft && w.ammo > 0 && w.IsAttached());
            if (store == null) return "Supply glide store empty.";
            if (aircraft.IsLanded()) return "Climb clear of the ground before releasing supplies.";
            GlobalPosition existing=default;
            if (!selected.HasValue&&!SupplyGlideDelivery.TryGetPoint(aircraft,out existing))
                return "Mark a supply drop on the tactical map’s INF page first.";
            var point=selected??existing;
            var anchor = F.Get<Hardpoint>(store, "hardpoint");
            if (store.pylonCarriage)
            {
                if (anchor?.transform == null || (anchor.bayDoors != null && anchor.bayDoors.Any(d => d != null)))
                    return "The Grasshopper requires a compatible exterior pylon.";
                if (!store.TryPylonExit(aircraft, out var releasePoint))
                    return "Supply glider retained. The space below the pylon is blocked.";
                string result = Release(aircraft, faction, station, store, releasePoint, point, fromContact, fromContact);
                queued = store.ammo == 0;
                if (queued && selected.HasValue && !fromContact) SupplyGlideDelivery.SetPoint(aircraft, point, out _);
                return result;
            }
            if (anchor?.transform != null && (anchor.transform.name == "cargoBayMount_R" ||
                anchor.transform.name == "cargoBayRearMount"))
            {
                if (pending.Any(item => item.Carrier == aircraft)) return "A supply glider is already leaving the rear bay.";
                if (FieldCabin.RampBusy(aircraft) || FieldCabin.HasLoad(aircraft))
                    return "Clear the rear ramp before releasing the supply glider.";
                var doors = Dismount.RampDoors(aircraft);
                if (doors.Length == 0) return "The supply glider has no usable rear ramp.";
                var dropStart=aircraft.transform.position-aircraft.transform.forward*9f;
                if (!SupplyGlideDelivery.TryReleasePlan(aircraft, dropStart, point, fromContact, out var plan, out var error))
                    return error;
                pending.Add(new RampRelease
                {
                    Carrier = aircraft, Faction = faction, Station = station, Store = store, Point = plan.Land, Doors = doors,
                    ContactDrop = fromContact,
                    Deadline = Time.time + 16f
                });
                queued=true;
                if(selected.HasValue&&!fromContact)SupplyGlideDelivery.SetPoint(aircraft,plan.Land,out _);
                return "Opening the rear ramp for the supply glider.";
            }
            return "The Grasshopper requires a compatible rear cargo bay.";
        }

        private static string Release(Aircraft aircraft, FactionHQ faction, WeaponStation station,
            SupplyGlideStore store, Vector3 start, GlobalPosition mark, bool chooseNearContact, bool contactDrop)
        {
            if (!SupplyGlideDelivery.TryReleasePlan(aircraft, start, mark, chooseNearContact, out var path, out var message) ||
                !SupplyGlideDelivery.Launch(aircraft, faction, path, !contactDrop, out message)) return message;
            store.ammo = 0;
            store.loadedModel.SetActive(false);
            store.UpdateStation(station);
            return message;
        }

        private bool TryPylonExit(Aircraft carrier, out Vector3 start)
        {
            start = default;
            if (loadedModel == null) return false;
            // Keep the folded model on the native rack until departure. Release
            // just below/outboard of that model; this never opens a ramp or bay.
            var origin = loadedModel.transform.position;
            float side = carrier.transform.InverseTransformPoint(origin).x;
            var direction = (-carrier.transform.up +
                (Mathf.Abs(side) > .3f ? carrier.transform.right * (Mathf.Sign(side) * .28f) : Vector3.zero)).normalized;
            const float distance = .75f, radius = .28f;
            int mask = WalkSurface.Mask | PhysicsLayers.CockpitAndExternalMask;
            start = origin + direction * distance;
            return !Physics.CheckSphere(start, radius, mask, QueryTriggerInteraction.Ignore) &&
                !Physics.SphereCast(origin, radius, direction, out _, distance, mask, QueryTriggerInteraction.Ignore);
        }

        private const float RollSpeed=3.45f,RollAcceleration=3.1f;
        private static float RollDistance(float elapsed)
        {
            float rampUp=Mathf.Min(elapsed,RollSpeed/RollAcceleration);
            return .5f*RollAcceleration*rampUp*rampUp+Mathf.Max(0f,elapsed-rampUp)*RollSpeed;
        }
        private bool PoseRoll(Aircraft carrier,float distance,out bool clear)
        {
            clear=false;
            if(loadedModel==null||!Dismount.TryAnchors(carrier,out var sill,out var edge))return false;
            if(model==null)model=loadedModel.GetComponent<GrasshopperModel>();
            var start=transform.position;
            var up=carrier.transform.up;
            sill+=up*.328f;
            edge+=up*.328f;
            var ramp=(edge-sill).normalized;
            float deck=Vector3.Distance(start,sill),run=Vector3.Distance(sill,edge);
            float travel=Mathf.Clamp(distance,0f,deck+run+.73f);
            Vector3 at=travel<deck?Vector3.MoveTowards(start,sill,travel):sill+ramp*(travel-deck);
            var deckRotation=Quaternion.LookRotation(carrier.transform.forward,up);
            var rampRotation=Quaternion.LookRotation(-ramp,up);
            float lean=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(deck-.65f,deck+.65f,travel))*
                (1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(deck+run-.15f,deck+run+.73f,travel)));
            loadedModel.transform.SetPositionAndRotation(at,Quaternion.Slerp(deckRotation,rampRotation,lean));
            model?.Stowed(travel);
            clear=travel>=deck+run+.728f;
            return true;
        }

        internal void MirrorRoll(byte state)
        {
            if(pylonCarriage)return;
            if(state==3)
            {
                if(mirrorStart>=0f)
                {
                    mirrorReturnDistance=RollDistance(Mathf.Max(0f,Time.time-mirrorStart));
                    mirrorReturnAt=Time.time;
                }
                return;
            }
            mirrorReturnAt=0f;
            mirrorStart=state==1?Time.time:-1f;
            mirroredDeparture=state==2;
            if(state!=1)Restow();
        }

        private void Restow()
        {
            if(loadedModel==null)return;
            loadedModel.transform.localPosition=Vector3.zero;
            loadedModel.transform.localRotation=Quaternion.identity;
            model?.Stowed(0);
        }

        internal static void Tick()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var job = pending[i];
                var carrier = job.Carrier;
                var store = job.Store;
                string outcome = null;
                if (!MissionManager.IsRunning || carrier == null || !carrier.IsServer || carrier.disabled ||
                    carrier.HQ.Value != job.Faction || store == null || store.attachedUnit != carrier ||
                    store.ammo == 0 || !store.IsAttached())
                    outcome = "";
                else if (Time.time>=job.Deadline||FieldCabin.RampBusy(carrier))
                    outcome = "Supply glider retained. The rear ramp could not clear.";
                else
                {
                    Transport.HoldDeploymentDoors(job.Doors);
                    if (job.Doors.Any(door => door == null || (door is CargoRamp ramp ?
                        !ramp.IsOpen() : F.Get<float>(door, "openAmount") < .9f))) continue;
                    if(carrier.IsLanded()&&!job.Returning)
                    {
                        job.Returning=true;
                        if(job.Rolling)SupplyGlideDelivery.ShareRollout(carrier,job.Station,3);
                    }
                    if(job.Returning)
                    {
                        job.Distance=Mathf.Max(0f,job.Distance-Time.deltaTime*2.7f);
                        store.PoseRoll(carrier,job.Distance,out _);
                        if(job.Distance>0f)continue;
                        outcome=carrier.IsLanded()?"Supply glider retained. The carrier landed.":"";
                    }
                    else
                    {
                        if(!job.Rolling)
                        {
                            job.Rolling=true;
                            SupplyGlideDelivery.ShareRollout(carrier,job.Station,1);
                        }
                        job.Speed=Mathf.MoveTowards(job.Speed,RollSpeed,Time.deltaTime*RollAcceleration);
                        job.Distance+=Time.deltaTime*job.Speed;
                        if(!store.PoseRoll(carrier,job.Distance,out bool clear))
                        outcome = "Supply glider retained. The ramp exit is unavailable.";
                        else if(!clear)continue;
                        else
                        {
                            // Keep the accepted location fixed during the rollout and revalidate it at departure.
                            outcome=Release(carrier,job.Faction,job.Station,store,store.loadedModel.transform.position,
                                job.Point,false,job.ContactDrop);
                            if(store.ammo>0)
                            {
                                NotifyRestore(job,outcome);
                                continue;
                            }
                        }
                    }
                }
                if(store!=null)
                {
                    if(job.Rolling&&carrier!=null)SupplyGlideDelivery.ShareRollout(carrier,job.Station,store.ammo==0?(byte)2:(byte)0);
                    store.Restow();
                }
                if (outcome.Length > 0) SupplyGlideDelivery.NotifyPilot(carrier, outcome);
                pending.RemoveAt(i);
            }
        }

        private static void NotifyRestore(RampRelease job,string message)
        {
            job.Returning=true;
            job.Deadline=Time.time+8f;
            SupplyGlideDelivery.NotifyPilot(job.Carrier,message);
            SupplyGlideDelivery.ShareRollout(job.Carrier,job.Station,3);
        }

        private static bool TryContactLocation(WeaponManager manager,Aircraft aircraft,out GlobalPosition point)
        {
            point=default;
            bool IsGroundContact(Unit unit) => unit!=null&&unit!=aircraft&&!unit.disabled&&
                unit is not Aircraft&&unit is not Missile&&unit is not Ship;
            var pilots=F.Get<Pilot[]>(aircraft,"pilots");
            var player=aircraft.Player;
            var pilot=player==null?null:pilots?.FirstOrDefault(p=>p!=null&&F.Get<Player>(p,"player")==player);
            var contact=pilot?.GetPrimaryTarget();
            if (!IsGroundContact(contact)) contact=manager.GetTargetList()?.FirstOrDefault(IsGroundContact);
            if(contact==null)
            {
                contact=pilots?.Select(p=>p?.GetPrimaryTarget()).FirstOrDefault(IsGroundContact);
            }
            if(contact==null)return false;
            point=contact.transform.position.ToGlobalPosition();
            return true;
        }

        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.Fire))]
        private static class FireStore
        {
            private static bool Prefix(WeaponManager __instance)
            {
                var station = F.Get<WeaponStation>(__instance, "currentWeaponStation");
                if (!IsStore(station?.WeaponInfo)) return true;
                var aircraft = F.Get<Aircraft>(__instance, "aircraft");
                if (!MenuFlightSafety.Local(aircraft) || MenuFlightSafety.Blocked) return false;
                if (heldAircraft != aircraft)
                {
                    heldAircraft = aircraft;
                    triggerUsed = false;
                }
                if (triggerUsed) return false;
                triggerUsed = true;
                MenuFlightSafety.ArmFor(aircraft);
                if(!station.Weapons.Any(w=>w is SupplyGlideStore&&w.GetAmmoTotal()>0))
                    TransportUI.Notice("Supply glide store empty.");
                else if(TryContactLocation(__instance,aircraft,out var contact))
                    SupplyGlidePicker.ReleaseAtContact(aircraft,station.Number,contact);
                else SupplyGlidePicker.Open(aircraft,station.Number);
                return false;
            }
        }
    }

    internal static class SupplyGlideDelivery
    {
        internal const byte LaunchKind = 44, StateKind = 45;
        internal const string NoReachableContact = "No clear and reachable supply landing zone near the selected contact.";
        private const byte PointState=1,Released=2,Finished=3,Ammo=4,Rollout=5,Observed=6;
        private const int MaxFlights = 48;
        private static readonly Dictionary<Aircraft, GlobalPosition> points = new();
        private static readonly List<SupplyGlideFlight> flying = new();
        private static readonly RaycastHit[] blockers = new RaycastHit[24];
        private readonly struct FlightState
        {
            internal readonly SupplyGlidePath Path;
            internal readonly float Age, Received, Terminal, JetTime;
            internal readonly uint NetId;
            internal FlightState(SupplyGlidePath path,float age,uint netId=0,float terminal=0,float jetTime=0)
            {
                Path=path;Age=age;Received=Time.time;
                NetId=netId;Terminal=terminal;JetTime=jetTime;
            }
        }
        private static readonly Dictionary<uint,FlightState> awaitingUnit=new();
        private static readonly List<uint> processed=new();
        private static bool missionActive;
        private static float nextObservers,nextBinding;

        internal static bool TryGetPoint(Aircraft carrier, out GlobalPosition point) => points.TryGetValue(carrier, out point);

        internal static string SetPoint(Aircraft aircraft, GlobalPosition? requested, out bool applied)
        {
            applied = false;
            if (aircraft == null || !aircraft.IsServer || aircraft.HQ.Value is not FactionHQ faction || !SupplyGlideStore.Carries(aircraft))
                return "Equip a Grasshopper Supply Glider on your aircraft first.";
            GlobalPosition supported = default;
            if (requested.HasValue && !FindSite(requested.Value, out supported))
                return "Choose clear, reasonably level land for the supply drop.";
            if (requested.HasValue) points[aircraft] = supported;
            else points.Remove(aircraft);
            Broadcast(faction, PointState, writer =>
            {
                writer.Write(aircraft.persistentID.Id);
                writer.Write(requested.HasValue);
                if (requested.HasValue) WritePoint(writer, supported);
            });
            applied = true;
            return requested.HasValue ? "Supply drop point set for the next release." : "Supply drop point cleared.";
        }

        private readonly struct ReleaseEnvelope
        {
            internal readonly Vector3 Start, Forward;
            internal readonly float Speed, Closest;
            internal ReleaseEnvelope(Vector3 start, Vector3 forward, float speed)
            {
                Start=start; Forward=forward; Speed=speed;
                Closest=Mathf.Max(100f,speed*1.45f+45f);
            }
        }

        internal static bool TryReleasePlan(Aircraft carrier, Vector3 mount, GlobalPosition mark, bool fromContact,
            out SupplyGlidePath path, out string message)
        {
            if (!fromContact) return TryPlan(carrier,mount,mark,out path,out message);
            path=default;
            if (!TryEnvelope(carrier,mount,out var launch,out message)) return false;
            message=NoReachableContact;
            if (!Finite(mark)) return false;

            var origin=mark.ToLocalPosition();
            // Cheap terrain and flight-envelope checks can consider every patch. Cap full route sweeps.
            int sweeps=6;
            for (int ring=0; ring<=3 && sweeps>0; ring++)
            {
                int count=ring==0?1:8;
                float radius=ring==0?0f:12f*(1<<(ring-1));
                for (int i=0; i<count && sweeps>0; i++)
                {
                    float angle=i*Mathf.PI/4f;
                    var point=origin+new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle))*radius;
                    if (FindSite(point.ToGlobalPosition(),out var land) &&
                        TryPlanToSite(carrier,launch,land,ref sweeps,out path,out _)) return true;
                }
            }
            return false;
        }

        // Game logistics only: query the existing Grasshopper supply-path model
        // using hypothetical carrier states; never launch a store from this preview.
        // SupplyGlidePath already contains the glider's finite powered phase.
        internal static bool TryAIApproachProfile(Aircraft carrier, GlobalPosition mark, bool fixedWing,
            out float height, out float speed)
        {
            height = speed = 0f;
            if(carrier == null || carrier.rb == null || carrier.disabled || !Finite(mark)) return false;
            float current = carrier.radarAlt;
            if(float.IsNaN(current) || float.IsInfinity(current)) return false;
            // Reuse the game's existing clear-ground site search around the recipient.
            var sites = new List<GlobalPosition>(3);
            var origin = mark.ToLocalPosition();
            for(int ring=0; ring<=3 && sites.Count<3; ring++)
            {
                int count=ring==0?1:8;
                float radius=ring==0?0f:12f*(1<<(ring-1));
                for(int i=0; i<count && sites.Count<3; i++)
                {
                    float angle=i*Mathf.PI/4f;
                    var point=origin+new Vector3(Mathf.Cos(angle),0f,Mathf.Sin(angle))*radius;
                    if(FindSite(point.ToGlobalPosition(),out var land)) sites.Add(land);
                }
            }
            if(sites.Count==0) return false;

            // Prefer a usable existing aircraft flight state. Fixed-wing cargo
            // cruise is adjustable through its existing native throttle input;
            // helicopter transport uses its stock speed, sampled on each refresh.
            float actualSpeed=Vector3.ProjectOnPlane(carrier.rb.velocity,Vector3.up).magnitude;
            var speeds=new List<float>(3);
            if(fixedWing)
            {
                float cruise=Mathf.Clamp(carrier.GetAircraftParameters().takeoffSpeed*1.5f,65f,115f);
                float low=Mathf.Clamp(carrier.GetAircraftParameters().takeoffSpeed*1.2f,60f,cruise);
                speeds.Add(Mathf.Clamp(actualSpeed,low,115f));
                if(Mathf.Abs(cruise-speeds[0])>1f) speeds.Add(cruise);
                bool hasLow=false; foreach(float v in speeds) if(Mathf.Abs(v-low)<=1f) hasLow=true; if(!hasLow) speeds.Add(low);
            }
            else speeds.Add(Mathf.Clamp(actualSpeed,0f,125f));

            // Probe a bounded set of hypothetical game cargo profiles, starting
            // at current altitude; the existing powered/glide/chute path and
            // terrain clearance checks decide feasibility, not a bespoke formula.
            // If no profile is currently viable the aircraft continues approaching.
            float candidate=Mathf.Max(current,45f);
            int sweeps=6;
            for(int level=0; level<9 && sweeps>0; level++)
            {
                var start=carrier.transform.position+Vector3.up*(candidate-current);
                foreach(var requestedSpeed in speeds)
                {
                    foreach(var land in sites)
                    {
                        if(sweeps<=0) return false;
                        var forward=Vector3.ProjectOnPlane(land.ToLocalPosition()-start,Vector3.up);
                        if(forward.sqrMagnitude<1f) continue;
                        var preview=new ReleaseEnvelope(start,forward.normalized,requestedSpeed);
                        if(TryPlanToSite(carrier,preview,land,ref sweeps,out _,out _))
                        { height=candidate; speed=requestedSpeed; return true; }
                    }
                }
                candidate+=Mathf.Max(80f,candidate*.45f);
            }
            return false;
        }

        internal static bool FindSite(GlobalPosition mark, out GlobalPosition site)
        {
            site = default;
            if (!Finite(mark)) return false;
            Vector3 at = mark.ToLocalPosition();
            bool Ground(Vector3 sample, out RaycastHit hit)
            {
                if (!Physics.Raycast(new Vector3(sample.x, Datum.LocalSeaY + 18000f, sample.z),
                    Vector3.down, out hit, 18500f, WalkSurface.Mask, QueryTriggerInteraction.Ignore)) return false;
                return hit.point.y >= Datum.LocalSeaY + .04f && hit.normal.y >= .92f && WalkSurface.Owner(hit.collider) == null;
            }
            if (!Ground(at, out var center)) return false;
            Vector3 foot = center.point;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                if (!Ground(foot + new Vector3(x, 0, z) * .9f, out var edge) ||
                    Mathf.Abs(edge.point.y - foot.y) > .3f) return false;
            if (Physics.CheckBox(foot + Vector3.up * .86f, new Vector3(1f, .50f, 1f),
                Quaternion.identity, WalkSurface.Mask, QueryTriggerInteraction.Ignore)) return false;
            site = (foot + Vector3.up * .03f).ToGlobalPosition();
            return true;
        }

        internal static bool Launch(Aircraft carrier, FactionHQ faction, SupplyGlidePath path, bool clearMarker, out string message)
        {
            message = "Supply cache definition is unavailable.";
            if (faction == null || FieldStructures.Definitions[0] == null || Spawner.i == null ||
                SupplyGlideMunition.Definition == null) return false;
            message = "Too many supplies are already in flight.";
            if (flying.Count >= MaxFlights) return false;
            var start=path.Position(0f);
            var direction=path.Position(.002f)-start;
            var missile=Spawner.i.SpawnMissile(SupplyGlideMunition.Definition,start,Quaternion.LookRotation(direction),
                direction/(.002f*path.Seconds),null,carrier);
            if(missile==null||!missile.persistentID.IsValid)
            {
                message="The Grasshopper could not be released.";
                return false;
            }
            var flight=missile.GetComponent<SupplyGlideFlight>();
            flight.ClearMarker=clearMarker;
            // Capture delivery provenance once; later carrier ownership/removal cannot alter cache lifetime.
            flight.AICache=carrier!=null && carrier.Player==null;
            flight.Initialize(path,0f);
            flying.Add(flight);
            UpdateObservers();
            message=$"Grasshopper released. Landing in about {Mathf.CeilToInt(path.Seconds)} seconds.";
            return true;
        }

        internal static bool TryPlan(Aircraft carrier,Vector3 mount,GlobalPosition mark,out SupplyGlidePath path,out string message)
        {
            path=default;
            message="Choose a clear, level supply LZ.";
            if(!FindSite(mark,out var land))return false;
            if (!TryEnvelope(carrier,mount,out var launch,out message)) return false;
            int sweeps=1;
            return TryPlanToSite(carrier,launch,land,ref sweeps,out path,out message);
        }

        private static bool TryEnvelope(Aircraft carrier, Vector3 mount, out ReleaseEnvelope launch, out string message)
        {
            launch=default;
            message="Level the aircraft and slow below 450 km/h before releasing the glider.";
            if(carrier==null||carrier.rb==null||carrier.IsLanded()||Vector3.Dot(carrier.transform.up,Vector3.up)<.82f||
                carrier.rb.velocity.sqrMagnitude>125f*125f)return false;
            message="Climb at least 45 m above the LZ and terrain before releasing.";
            if (Physics.Raycast(mount,Vector3.down,45f,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,
                QueryTriggerInteraction.Ignore)) return false;
            var forward=Vector3.ProjectOnPlane(carrier.transform.forward,Vector3.up).normalized;
            launch=new ReleaseEnvelope(mount,forward,Mathf.Clamp(Vector3.Dot(carrier.rb.velocity,forward),0f,125f));
            return true;
        }

        private static bool TryPlanToSite(Aircraft carrier, ReleaseEnvelope launch, GlobalPosition land, ref int sweeps,
            out SupplyGlidePath path, out string message)
        {
            path=default;
            Vector3 start = launch.Start;
            Vector3 end = land.ToLocalPosition();
            Vector3 difference = end - start;
            Vector3 toward = Vector3.ProjectOnPlane(difference, Vector3.up);
            float distance = toward.magnitude;
            message="Climb at least 45 m above the LZ and terrain before releasing.";
            if(-difference.y<45f)return false;
            float reach=Mathf.Min(28500f,4500f+(-difference.y-35f)*7f);
            var forward = launch.Forward;
            float releaseSpeed=launch.Speed;
            float closest=launch.Closest;
            message=$"Choose a supply LZ between {Mathf.CeilToInt(closest)} m and {reach/1000f:F1} km from the aircraft.";
            if(distance<closest||distance>reach)return false;
            message = "Turn toward the marked supply point before releasing.";
            if (Vector3.Dot(forward, toward.normalized) < .52f) return false;
            message = "The glide route is blocked. Try a higher approach.";
            var bend=start+forward*Mathf.Max(SupplyGlidePath.ClearanceDistance(releaseSpeed)+8f,Mathf.Min(420f,distance*.29f));
            path = new SupplyGlidePath(start.ToGlobalPosition(),bend.ToGlobalPosition(),land,releaseSpeed);
            if(!path.Valid){message="The glider cannot reach that mark with room to open its chute. Change speed, height, or the landing zone.";return false;}
            sweeps--;
            var previous = start;
            int samples=Mathf.Clamp(Mathf.CeilToInt(distance/90f),30,320);
            for (int i = 1; i <= samples; i++)
            {
                var next = path.Position(i / (float)samples);
                bool nearExit=(i-1)*path.Seconds/samples<SupplyGlidePath.ClearanceSeconds;
                if(Blocked(previous,next,nearExit?carrier:null))return false;
                previous = next;
            }
            return true;
        }

        internal static bool Blocked(Vector3 from,Vector3 to,Unit excluded=null,Unit self=null)
            =>Sweep(from,to,out _,excluded,self);

        internal static bool Sweep(Vector3 from,Vector3 to,out RaycastHit contact,Unit excluded=null,Unit self=null)
        {
            contact=default;
            Vector3 delta = to - from;
            if (delta.sqrMagnitude < .0001f) return false;
            int count = Physics.SphereCastNonAlloc(from, .24f, delta.normalized, blockers, delta.magnitude,
                WalkSurface.Mask, QueryTriggerInteraction.Ignore);
            float nearest=float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit=blockers[i];
                var owner=WalkSurface.Owner(hit.collider);
                if(owner!=null&&(owner==excluded||owner==self)||hit.distance>=nearest)continue;
                nearest=hit.distance;
                contact=hit;
            }
            return contact.collider!=null||count==blockers.Length;
        }

        internal static void NotifyPilot(Aircraft carrier, string message)
        {
            if (carrier == null) return;
            if (MenuFlightSafety.Local(carrier)) TransportUI.Notice(message);
            else if (carrier.Player?.Owner != null)
                carrier.Player.Owner.Send(new InfantryPacket
                {
                    Kind = 3, Data = System.Text.Encoding.UTF8.GetBytes(message)
                }, Channel.Reliable);
        }

        internal static void Complete(SupplyGlideFlight flight,bool arrived,GlobalPosition? collision=null)
        {
            if(!flying.Remove(flight))return;
            Unit cache=null;
            if(arrived)flight.Round.SetTangible(false); // The delivery itself must not block its own cache footprint.
            if (arrived && flight.Round.HQ.Value is FactionHQ faction && FindSite(flight.Path.Land, out var land) &&
                Vector3.Distance(land.ToLocalPosition(), flight.Path.Land.ToLocalPosition()) < .55f)
                cache=FieldStructures.Spawn(0,faction,land.ToLocalPosition(),Quaternion.identity);
            bool landed=cache!=null;
            if(landed && flight.AICache) cache.GetComponent<FieldStructure>()?.MarkAIDelivered();
            float yaw=Vector3.SignedAngle(Vector3.forward,
                Vector3.ProjectOnPlane(flight.Path.Land-flight.Path.Bend,Vector3.up),Vector3.up);
            var contact=landed||arrived?flight.Path.Land:collision;
            bool parachute=flight.Age>=flight.Path.Terminal;
            if(contact.HasValue)GrasshopperModel.Impact(contact.Value.ToLocalPosition(),yaw,flight.Id,parachute);
            var finished=Packet(Finished, writer =>
            {
                writer.Write(flight.Id);
                writer.Write(contact.HasValue?(parachute?(byte)2:(byte)1):(byte)0);
                if(contact.HasValue)
                {
                    WritePoint(writer,contact.Value);
                    writer.Write(yaw);
                    writer.Write(landed?cache.persistentID.Id:0u);
                }
            });
            // A visible impact does not disclose the ID of an enemy cache.
            byte[] impact=finished;
            if(landed)
            {
                impact=(byte[])finished.Clone();
                Array.Clear(impact,impact.Length-4,4);
            }
            SquadNet.ForConnected((peer,player)=>
            {
                if(player?.HQ!=null&&SquadNet.VisibleTo(peer,flight.Round))
                    SquadNet.SendAuthenticated(peer,StateKind,player.HQ==flight.Round.HQ.Value?finished:impact);
            });
            if(landed)FollowDeliveredCache(flight.Id,cache);
            var carrier=flight.Carrier;
            if(flight.ClearMarker&&carrier!=null&&TryGetPoint(carrier,out var mark)&&mark==flight.Path.Land)
                SetPoint(carrier,null,out _);
            NotifyPilot(carrier, landed ? "Supply glider delivered a 100 kg ammunition cache."
                : flight.Round.disabled?"Supply glider intercepted. No cache delivered."
                : "Supply glider lost. The landing path or drop point became blocked.");
            if(!flight.Round.disabled)
            {
                flight.Round.DisableUnit();
                Spawner.i.ServerObjectManager.Destroy(flight.gameObject);
            }
        }

        private static void FollowDeliveredCache(uint id,Unit cache)
        {
            var camera=CameraStateManager.i;
            if(camera==null||cache==null)return;
            var followed=F.Get<Unit>(camera,"followingUnit");
            if(SupplyGlideMunition.Is(followed)&&followed.persistentID.Id==id&&followed.HQ.Value==cache.HQ.Value)
                camera.SetFollowingUnit(cache);
        }

        internal static void Tick()
        {
            SupplyGlideStore.Tick();
            SupplyGlidePicker.Tick();
            bool running = MissionManager.IsRunning;
            for(int i=flying.Count-1;i>=0;i--)
                if(flying[i]==null)flying.RemoveAt(i);
            if (missionActive && !running)
            {
                points.Clear();
                flying.Clear();
                awaitingUnit.Clear();
                nextObservers=nextBinding=0f;
                StoreInventory.Clear();
            }
            missionActive = running;
            if(running&&flying.Count!=0&&Time.unscaledTime>=nextObservers)UpdateObservers();
            if(running&&awaitingUnit.Count>0&&Time.unscaledTime>=nextBinding)
            {
                nextBinding=Time.unscaledTime+.1f;
                processed.Clear();
                foreach(var pending in awaitingUnit)
                {
                    if(Time.time-pending.Value.Received>12f||Bind(pending.Key,pending.Value))processed.Add(pending.Key);
                }
                foreach(uint id in processed)awaitingUnit.Remove(id);
            }
            if (!running || points.Count == 0 || Time.frameCount % 60 != 0) return;
            foreach (var carrier in points.Keys.Where(a => a == null || a.disabled).ToArray()) points.Remove(carrier);
        }

        private static void Broadcast(FactionHQ faction, byte action, Action<BinaryWriter> payload) =>
            SquadNet.BroadcastFaction(faction, StateKind, Packet(action, payload));
        private static byte[] Packet(byte action, Action<BinaryWriter> payload)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(action);
            payload(writer);
            return stream.ToArray();
        }

        private static byte[] FlightPacket(SupplyGlideFlight flight,byte kind)=>Packet(kind,writer=>
        {
            writer.Write(flight.Id);
            // Other observers already have a MissileNetworkTransform.
            // They only need the model's animation clock, never the route.
            if(kind==Observed)
            {
                writer.Write(flight.Round.NetId);
                writer.Write(flight.Age);
                writer.Write(flight.Path.Terminal);
                writer.Write(flight.Path.JetTime);
                return;
            }
            WritePoint(writer, flight.Path.Start);
            WritePoint(writer, flight.Path.Bend);
            WritePoint(writer, flight.Path.Land);
            writer.Write(flight.Path.Seconds);
            writer.Write(flight.Path.ReleaseSpeed);
            writer.Write(flight.Age);
        });

        // The native spawn and the infantry handshake can arrive in either
        // order. Send once on visibility gain, including a change of faction.
        // The regular hello also repairs a profile lost during scene loading.
        private static void UpdateObservers()
        {
            nextObservers=Time.unscaledTime+.4f;
            if(SquadNet.HasRemotePeers)SquadNet.ForConnected(RefreshObserver);
        }

        private static void RefreshObserver(INetworkPlayer peer,Player player)=>Share(peer,player,false);

        internal static void ShareFlights(INetworkPlayer peer)
        {
            if(PlayerHelper.TryGetPlayer<Player>(peer,out var player)&&player!=null&&player.Owner==peer)
                Share(peer,player,true);
        }

        private static void Share(INetworkPlayer peer,Player player,bool refresh)
        {
            foreach (var flight in flying)
            {
                if(!flight||!flight.Round||flight.Round.disabled)continue;
                var round=flight.Round;
                if(player?.HQ==null||round.HQ.Value==null||!SquadNet.VisibleTo(peer,round))
                {
                    flight.Announced?.Remove(peer);
                    continue;
                }
                byte kind=player.HQ==round.HQ.Value?Released:Observed;
                var sent=flight.Announced??=new Dictionary<INetworkPlayer,byte>();
                if(!refresh&&sent.TryGetValue(peer,out var previous)&&previous==kind)continue;
                sent[peer]=kind;
                SquadNet.SendAuthenticated(peer,StateKind,FlightPacket(flight,kind));
            }
        }

        internal static void ShareAmmo(Aircraft carrier, WeaponStation station, SupplyGlideStore store)
        {
            if (carrier.HQ.Value is not FactionHQ faction) return;
            int index = station.Weapons.IndexOf(store);
            if (index < 0 || index > byte.MaxValue) return;
            StoreInventory.Remember(carrier);
            SquadNet.BroadcastFaction(faction, StateKind, AmmoPacket(carrier, station, store, index));
        }

        internal static byte[] AmmoPacket(Aircraft carrier, WeaponStation station, SupplyGlideStore store, int index)
        {
            return Packet(Ammo, writer =>
            {
                writer.Write(carrier.persistentID.Id);
                writer.Write(station.Number);
                writer.Write((byte)index);
                writer.Write((byte)store.ammo);
            });
        }

        internal static void ShareRollout(Aircraft carrier,WeaponStation station,byte phase)
        {
            var data=Packet(Rollout,writer=>
            {
                writer.Write(carrier.persistentID.Id);
                writer.Write(station.Number);
                writer.Write(phase);
            });
            SquadNet.ForConnected((peer,player)=>
            {
                if(player?.HQ!=null&&SquadNet.VisibleTo(peer,carrier))
                    SquadNet.SendAuthenticated(peer,StateKind,data);
            });
        }

        internal static void Receive(byte[] data)
        {
            if (data == null || data.Length < 5) return;
            if (data[0] == Ammo) { StoreInventory.Receive(data, true); return; }
            GameManager.GetLocalPlayer<Player>(out var player);
            using var stream = new MemoryStream(data);
            using var reader = new BinaryReader(stream);
            byte action = reader.ReadByte();
            uint id = reader.ReadUInt32();
            if (id == 0) return;
            if (action == PointState && (data.Length == 6 || data.Length == 18))
            {
                if (player?.HQ==null||player.Aircraft == null || player.Aircraft.persistentID.Id != id) return;
                bool hasPoint = reader.ReadBoolean();
                if (hasPoint && data.Length == 18)
                {
                    var point = ReadPoint(reader);
                    if (Finite(point)) points[player.Aircraft] = point;
                }
                else if (!hasPoint && data.Length == 6) points.Remove(player.Aircraft);
            }
            else if (action == Released && data.Length == 53)
            {
                var start = ReadPoint(reader);
                var bend = ReadPoint(reader);
                var land = ReadPoint(reader);
                float seconds=reader.ReadSingle(),speed=reader.ReadSingle(),age=reader.ReadSingle();
                if(Finite(start)&&Finite(bend)&&Finite(land)&&seconds>0f&&seconds<=355f&&speed>=0f&&speed<=125f&&age>=0f&&age<seconds)
                {
                    var path=new SupplyGlidePath(start,bend,land,speed);
                    if(!path.Valid||Mathf.Abs(path.Seconds-seconds)>.3f)return;
                    ReceiveFlight(id,new FlightState(path,age));
                }
            }
            else if(action==Observed&&data.Length==21)
            {
                uint netId=reader.ReadUInt32();
                float age=reader.ReadSingle(),terminal=reader.ReadSingle(),jet=reader.ReadSingle();
                if(netId!=0&&age>=0f&&age<=355f&&terminal>0f&&terminal<=355f&&jet>=0f&&jet<=terminal)
                    ReceiveFlight(id,new FlightState(default,age,netId,terminal,jet));
            }
            else if (action == Finished && (data.Length == 6 || data.Length == 26))
            {
                awaitingUnit.Remove(id);
                if(new PersistentID{Id=id}.TryGetUnit(out var round)&&SupplyGlideMunition.Is(round)&&!round.IsServer)
                    round.GetComponent<SupplyGlideFlight>()?.StopReplica();
                if(player?.HQ==null)return;
                byte fx=reader.ReadByte();
                if(fx>0&&fx<=2&&data.Length==26)
                {
                    var at = ReadPoint(reader);
                    float yaw=reader.ReadSingle();
                    if(Finite(at)&&Mathf.Abs(yaw)<=180f)GrasshopperModel.Impact(at.ToLocalPosition(),yaw,id,fx==2);
                    uint cacheId=reader.ReadUInt32();
                    if(cacheId!=0&&new PersistentID{Id=cacheId}.TryGetUnit(out var cache)&&cache.HQ.Value==player.HQ)
                        FollowDeliveredCache(id,cache);
                }
            }
            else if(action==Rollout&&data.Length==7&&player?.HQ!=null&&new PersistentID{Id=id}.TryGetUnit(out var unitWithRamp)&&
                unitWithRamp is Aircraft transport&&!transport.IsServer&&!transport.disabled&&transport.weaponStations!=null)
            {
                byte number=reader.ReadByte(),phase=reader.ReadByte();
                var mount=transport.weaponStations.FirstOrDefault(s=>s!=null&&s.Number==number);
                if(phase<=3&&mount?.Weapons!=null)
                    foreach(var weapon in mount.Weapons)if(weapon is SupplyGlideStore store)store.MirrorRoll(phase);
            }
        }

        private static void ReceiveFlight(uint id,FlightState state)
        {
            awaitingUnit.Remove(id);
            if(!Bind(id,state)&&awaitingUnit.Count<MaxFlights)awaitingUnit[id]=state;
        }

        private static bool Bind(uint id,FlightState state)
        {
            if(!MissionManager.IsRunning||!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.NetId==0)return false;
            if(!SupplyGlideMunition.Is(unit)||unit.IsServer||unit.disabled||
                state.NetId!=0&&unit.NetId!=state.NetId)return true;
            if(!unit.IsClient||!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||
               unit.HQ.Value==null||!unit.rb||(player.HQ==unit.HQ.Value)!=state.Path.Valid)return false;
            var flight=unit.GetComponent<SupplyGlideFlight>();
            if(!flight)return false;
            float age=state.Age+(Time.time-state.Received);
            if(!state.Path.Valid)flight.Observe(age,state.Terminal,state.JetTime);
            else if(age<state.Path.Seconds)flight.Initialize(state.Path,age);
            return true;
        }

        internal static GlobalPosition ReadPoint(BinaryReader reader) => new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

        internal static void WritePoint(BinaryWriter writer, GlobalPosition point)
        {
            writer.Write(point.x);
            writer.Write(point.y);
            writer.Write(point.z);
        }

        private static bool Finite(GlobalPosition point) =>
            Mathf.Abs(point.x) < 120000 && Mathf.Abs(point.y) < 20000 && Mathf.Abs(point.z) < 120000;
    }

    internal sealed class SupplyGlideFlight : MonoBehaviour
    {
        internal uint Id=>Round.persistentID.Id;
        internal Aircraft Carrier=>Round.owner as Aircraft;
        internal Missile Round {get;private set;}
        internal bool Ready {get;private set;}
        internal bool ClearMarker;
        internal bool AICache;
        internal SupplyGlidePath Path;
        internal float Age;
        internal Vector3 Velocity {get;private set;}
        internal Dictionary<INetworkPlayer,byte> Announced;
        private Rigidbody body;
        private GrasshopperModel model;
        private bool wasKinematic,usedGravity,wasTangible;
        private GlobalPosition lastSeen;
        private Vector3 heading;
        private float terminal,jetTime,pitch;

        private void Awake()=>Round=GetComponent<Missile>();

        internal void Initialize(SupplyGlidePath path,float age)
        {
            if(Ready&&Path.Valid)return;
            Path = path;
            Age = age;
            body=Round.rb;
            wasKinematic=body.isKinematic;
            usedGravity=body.useGravity;
            wasTangible=Round.IsTangible();
            Round.SetTangible(true);
            Round.rb.isKinematic=true;
            Round.rb.useGravity=false;
            DroneWeaponVelocity.RegisterSupply(body,this);
            ShowModel();
            Pose();
        }

        private void ShowModel()
        {
            if(!model)model=GrasshopperModel.Create(transform);
            model.transform.localRotation=Quaternion.identity;
            model.gameObject.SetActive(true);
            GrasshopperAudio.Preload();
            Ready=true;
        }

        // An observer outside the owner's faction uses the game's own position
        // stream. Only the model rotates. Do not write the missile transform,
        // change its body or simulate a second flight.
        internal void Observe(float age,float opening,float cutoff)
        {
            if(Round.IsServer||Ready&&!Path.Valid)return;
            if(Ready)StopReplica();
            Age=age;terminal=opening;jetTime=cutoff;pitch=0f;
            lastSeen=transform.position.ToGlobalPosition();
            heading=Vector3.ProjectOnPlane(transform.forward,Vector3.up).normalized;
            if(heading.sqrMagnitude<.01f)heading=Vector3.forward;
            ShowModel();
            PoseObserved();
        }

        private void PoseObserved()
        {
            var now=transform.position.ToGlobalPosition();
            var delta=now-lastSeen;
            lastSeen=now;
            var flat=Vector3.ProjectOnPlane(delta,Vector3.up);
            if(flat.sqrMagnitude>.0001f)
            {
                heading=flat.normalized;
                pitch=Mathf.Clamp(-Mathf.Atan2(delta.y,flat.magnitude)*Mathf.Rad2Deg,-24f,32f);
            }
            float canopy=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(terminal,terminal+1.55f,Age));
            model.transform.rotation=Quaternion.LookRotation(heading,Vector3.up)*Quaternion.Euler(Mathf.Lerp(pitch,87f,canopy),0,0);
            model.Airborne(Age,terminal,jetTime,heading);
        }

        internal void StopReplica()
        {
            if(!Ready||Round.IsServer)return;
            if(body)
            {
                DroneWeaponVelocity.UnregisterSupply(body);
                body.isKinematic=wasKinematic;
                body.useGravity=usedGravity;
                if(!Round.disabled)Round.SetTangible(wasTangible);
                body=null;
            }
            if(model)model.gameObject.SetActive(false);
            Path=default;
            Ready=false;
        }

        private void Pose()
        {
            float t = Mathf.Clamp01(Age / Path.Seconds);
            Vector3 at = Path.Position(t);
            float canopy=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(Path.Terminal,Path.Terminal+Path.OpeningSeconds,Age));
            float dt=.08f/Path.Seconds;
            Vector3 forward=Path.Position(t+dt)-Path.Position(t-dt);
            var heading=Vector3.ProjectOnPlane(Age<Path.Terminal?Path.Bend-Path.Start:Path.Land-Path.Bend,Vector3.up).normalized;
            Quaternion rotation=Quaternion.LookRotation(heading,Vector3.up);
            Velocity=forward/.16f;
            Round.speed=Velocity.magnitude;
            if (forward.sqrMagnitude > .000001f)
            {
                var flat=Vector3.ProjectOnPlane(forward,Vector3.up);
                if(flat.sqrMagnitude>.0001f)heading=flat.normalized;
                float descentPitch=Mathf.Atan2(forward.y,Mathf.Max(.035f,flat.magnitude))*Mathf.Rad2Deg;
                Quaternion glide=Quaternion.LookRotation(heading,Vector3.up)*Quaternion.Euler(-Mathf.Clamp(descentPitch,-32f,24f),0,0);
                float sway=Mathf.Sin((Age-Path.Terminal)*2.8f)*2.3f*canopy;
                Quaternion noseDown=Quaternion.LookRotation(heading,Vector3.up)*Quaternion.Euler(87f+sway,0,0);
                var ahead=Path.Position(t+dt*6f)-Path.Position(t+dt*2f);
                float bank=Mathf.Clamp(Vector3.SignedAngle(forward,ahead,Vector3.up)*-3f,-24f,24f);
                var flight=Quaternion.Slerp(glide*Quaternion.Euler(0,0,bank),noseDown,canopy);
                rotation=Quaternion.Slerp(rotation,flight,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.12f,1.26f,Age)));
            }
            Round.rb.position=at;
            Round.rb.rotation=rotation;
            transform.SetPositionAndRotation(at,rotation);
            model.Airborne(Age,Path.Terminal,Path.JetTime,heading);
        }

        private void Update()
        {
            if(!Ready)return;
            if(!MissionManager.IsRunning){StopReplica();return;}
            if(Round.disabled)
            {
                if(Round.IsServer)SupplyGlideDelivery.Complete(this,false);
                else StopReplica();
                return;
            }
            if(!Round.IsServer)
            {
                if(!Round.IsClient||!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||
                   (Round.HQ.Value==player.HQ)!=Path.Valid){StopReplica();return;}
                if(!Path.Valid){Age+=Time.deltaTime;PoseObserved();return;}
            }
            float next = Age + Time.deltaTime;
            if(Round.IsServer&&SupplyGlideDelivery.Sweep(Path.Position(Age/Path.Seconds),
                Path.Position(next/Path.Seconds),out var contact,Age<1.38f?Carrier:null,Round))
            {
                GlobalPosition? point=contact.collider==null?null:contact.point.ToGlobalPosition();
                SupplyGlideDelivery.Complete(this,false,point);
                return;
            }
            Age = next;
            if (Age >= Path.Seconds)
            {
                if(Round.IsServer)SupplyGlideDelivery.Complete(this,true);
                else StopReplica();
                return;
            }
            Pose();
        }
        private void OnDestroy()=>DroneWeaponVelocity.UnregisterSupply(body);
    }

    internal static class SupplyGlideView
    {
        internal static Sprite Icon()
        {
            const int size = 48;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];
            for (int y = 5; y < 43; y++)
            for (int x = 5; x < 43; x++)
                if ((x >= 13 && x <= 34 && y >= 9 && y <= 28 && (x <= 15 || x >= 32 || y <= 11 || y >= 26)) ||
                    (x >= 21 && x <= 26 && y >= 17 && y <= 23) ||
                    (y >= 30 && y <= 40 && Mathf.Abs(x - 24) <= (42 - y) * 1.45f))
                    pixels[y * size + x] = Color.white;
            texture.SetPixels(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
        }

        private static TMP_Text pin;

        [HarmonyPatch(typeof(DynamicMap), "UpdateMap")]
        private static class DrawPin
        {
            private static void Postfix(DynamicMap __instance)
            {
                if (!DynamicMap.mapMaximized || !GameManager.GetLocalAircraft(out var aircraft) || aircraft == null ||
                    !SupplyGlideDelivery.TryGetPoint(aircraft, out var point))
                {
                    if (pin != null) pin.gameObject.SetActive(false);
                    return;
                }
                var image = F.Get<GameObject>(__instance, "mapImage");
                if (image == null) return;
                if (pin == null || pin.transform.parent != image.transform)
                {
                    if (pin != null) Object.Destroy(pin.gameObject);
                    var go = new GameObject("Supply drop map pin", typeof(RectTransform));
                    go.transform.SetParent(image.transform, false);
                    pin = go.AddComponent<TextMeshProUGUI>();
                    pin.alignment = TextAlignmentOptions.Center;
                    pin.fontSize = 14;
                    pin.color = new Color(.86f, 1f, .4f);
                    pin.text = "+\nSUPPLY DROP";
                    pin.raycastTarget = false;
                    pin.rectTransform.sizeDelta = new Vector2(115f, 45f);
                }
                float factor = F.Get<float>(__instance, "mapDisplayFactor");
                pin.transform.localPosition = new Vector3(point.x * factor, point.z * factor, 0f);
                pin.transform.localScale = Vector3.one / Mathf.Max(.0001f, Mathf.Abs(image.transform.localScale.x));
                pin.transform.rotation = Quaternion.identity;
                if (!pin.gameObject.activeSelf) pin.gameObject.SetActive(true);
            }
        }
    }
}
