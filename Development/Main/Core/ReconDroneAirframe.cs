using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NetworkIdentity=Mirage.NetworkIdentity;
using NuclearOption.Networking;
using NuclearOption.NetworkTransforms;
using NuclearOption.SavedMission;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    // The native aircraft owns detection, damage, kill credit and replication.
    // It uses the existing mod flight controller and our compact visual model.
    internal sealed partial class ReconDroneAirframe:MonoBehaviour
    {
        internal const string Key="LEO_RECON_DRONE_AIRFRAME",PreviewName="Recon drone display model";
        internal static AircraftDefinition Definition;
        internal Aircraft Aircraft;
        internal DronePresentation View;
        private float born;
        private bool configured, encyclopediaPreview;
        private Vector3 previousVelocity;
        private GlobalPosition previousRemotePosition;
        private bool remotePositionKnown;
        private Rigidbody weaponBody, weaponHull;
        internal Vector3 WeaponVelocity { get; private set; }
        private static readonly Loadout EmptyStores=LoadoutWeaponSlots.Create(new List<WeaponMount>());

        internal static bool Is(Unit unit)=>unit!=null&&unit.definition!=null&&IsFrame(unit.definition.jsonKey);
        static bool IsFrame(string key)=>key==Key||key==FpvKey||key==WingKey;
        internal bool HasHull=>Aircraft!=null&&!Aircraft.disabled&&Aircraft.rb!=null&&Aircraft.cockpit!=null;

        internal static void Install(Encyclopedia encyclopedia)
        {
            if(Definition!=null)
            {
                if(!encyclopedia.aircraft.Contains(Definition))encyclopedia.aircraft.Add(Definition);
                return;
            }
            Definition=Build(encyclopedia,false);
        }

        private static AircraftDefinition Build(Encyclopedia encyclopedia,bool fpv,bool fixedWing=false)
        {
            var donor=encyclopedia.aircraft.First(d=>d!=null&&d.jsonKey=="COIN");
            var source=Object.Instantiate(donor);
            source.name=source.jsonKey=fixedWing?WingKey:fpv?FpvKey:Key;
            source.unitName=source.bogeyName="Recon Drone";
            source.code="UAV";
            source.description="A pod-launched uncrewed reconnaissance aircraft, directed from the infantry command map.";
            source.friendlyIcon=source.hostileIcon=source.mapIcon=DronePresentation.Icon;
            source.mapOrient=true;
            source.mass=8;
            source.length=1.45f;source.width=1.7f;source.height=.46f;
            source.damageTolerance=8;
            source.armorTier=0;
            source.visibleRange=DroneVisibility.VisualRange;
            source.iconRange=1500;
            source.radarSize=.075f;
            source.IsObstacle=false;
            source.value=Economy.Dollars(16000);
            source.manpower=0;
            source.captureStrength=source.captureDefense=source.captureCapacity=0;
            source.roleIdentity=default(RoleIdentity);
            source.typeIdentity.missile=.8f; // Lets native point defense score a small incoming aircraft.
            source.dontAutomaticallyAddToEncyclopedia=false;
            source.spawnOffset=Vector3.up*.35f;
            source.restRotation=Vector3.zero;
            if(fpv)
            {
                source.unitName=source.bogeyName="FPV Drone";
                source.code="FPV";
                source.description="Squad-launched quadcopter with datalink optics.";
                source.mass=2f;
                source.length=.58f;source.width=.63f;source.height=.24f;
                source.damageTolerance=2f;
                source.visibleRange=FpvOpticalSignature;
                source.iconRange=300f;
                source.radarSize=.00024f;
                source.value=Economy.Dollars(2100);
                if(fixedWing)
                {
                    source.unitName=source.bogeyName="Kestrel";
                    source.code="LCT";
                    source.description="Squad-operated fixed-wing FPV aircraft. Twin crossed wings, rear propeller and a day and thermal sight.";
                    source.friendlyIcon=source.hostileIcon=source.mapIcon=FpvWingArt.Icon;
                    source.mass=7f;
                    source.length=1.6f;source.width=source.height=.99f;
                    source.radarSize=.00048f;
                    source.visibleRange=WingOpticalSignature;
                    source.iconRange=440f;
                    source.damageTolerance=4f;
                    source.value=Economy.Dollars(7200);
                    source.spawnOffset=Vector3.up*.55f;
                }
            }
            source.aircraftParameters=Object.Instantiate(donor.aircraftParameters);
            source.aircraftParameters.aircraftName=source.unitName;
            source.aircraftParameters.rankRequired=int.MaxValue;
            // Native client startup falls back to preset index 1 when all
            // stores are empty. Supply the empty preset there as well.
            source.aircraftParameters.DefaultPlayerLoadout=EmptyStores;
            source.aircraftParameters.StandardLoadouts=Array.Empty<StandardLoadout>();

            var prefab=Object.Instantiate(donor.unitPrefab,Catalog.Templates.transform,false);
            source.unitPrefab=prefab;
            prefab.name=source.jsonKey;
            var aircraft=prefab.GetComponent<Aircraft>();
            ((Unit)aircraft).definition=source;
            prefab.GetComponent<NetworkIdentity>().PrefabHash=fixedWing?1280298284:fpv?1280298283:1280298282;
            aircraft.weaponManager.hardpointSets=Array.Empty<HardpointSet>();
            foreach(var lod in prefab.GetComponentsInChildren<LODGroup>(true))Object.DestroyImmediate(lod);
            foreach(var renderer in prefab.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
            var body=aircraft.cockpit;
            var hitMaterial=body.GetComponent<Collider>()?.sharedMaterial;
            // Keep the hidden donor model inside the compact prefab's own art bounds.
            // Limit the change to the original children; the custom visible model and
            // authored cockpit collision shapes are added afterwards at their original sizes.
            var originalBodyScale=body.transform.lossyScale;
            float donorScale=Mathf.Min(source.length/Mathf.Max(.001f,donor.length),
                Mathf.Min(source.width/Mathf.Max(.001f,donor.width),source.height/Mathf.Max(.001f,donor.height)));
            donorScale=Mathf.Clamp(donorScale,.001f,1f);
            for(int i=0;i<prefab.transform.childCount;i++)
            {
                var child=prefab.transform.GetChild(i);
                child.localPosition*=donorScale;
                child.localScale*=donorScale;
            }
            var fittedBodyScale=body.transform.lossyScale;
            var colliderSizeCompensation=new Vector3(
                Mathf.Abs(originalBodyScale.x)/Mathf.Max(.0001f,Mathf.Abs(fittedBodyScale.x)),Mathf.Abs(originalBodyScale.y)/Mathf.Max(.0001f,Mathf.Abs(fittedBodyScale.y)),Mathf.Abs(originalBodyScale.z)/Mathf.Max(.0001f,Mathf.Abs(fittedBodyScale.z)));
            foreach(var collider in prefab.GetComponentsInChildren<Collider>(true))Object.DestroyImmediate(collider);
            foreach(var sourceAudio in prefab.GetComponentsInChildren<AudioSource>(true))sourceAudio.mute=true;
            foreach(var particle in prefab.GetComponentsInChildren<ParticleSystem>(true))
            {
                var emission=particle.emission;
                emission.enabled=false;
            }
            foreach(var component in prefab.GetComponentsInChildren<MonoBehaviour>(true))
                if(component is TargetDetector||component is Pilot||component is Autopilot||component is IEngine)
                    component.enabled=false;
            foreach(var part in prefab.GetComponentsInChildren<UnitPart>(true))
            {
                part.mass=part==body?source.mass:0f;
                Catalog.CleanPart(part,part==body?(fpv?.055f:.15f):10000f);
                F.Set(part,"integrityThreshold",0f);
                F.Set(part,"criticalPart",part==body);
            }
            // Use the cockpit's native UnitPart so both ray and explosive
            // hits enter the game damage path, including killer attribution.
            // Blast fragments aim at its transform, so the part itself must be centered.
            body.transform.SetPositionAndRotation(prefab.transform.position,prefab.transform.rotation);
            body.gameObject.layer=PhysicsLayers.Default;
            var hit=body.gameObject.AddComponent<BoxCollider>();
            hit.size=Vector3.Scale(fixedWing?new Vector3(.18f,.18f,1.51f):
                fpv?new Vector3(.18f,.18f,.35f):new Vector3(.56f,.44f,1.45f),colliderSizeCompensation);
            hit.sharedMaterial=hitMaterial;
            // Scripted flight performs its own impact sweeps. Keep these
            // hitboxes visible to native weapon queries without rigidbody contacts.
            hit.excludeLayers=PhysicsLayers.Everything;
            hit.layerOverridePriority=int.MaxValue;
            if(fixedWing)FpvWingArt.FitPanels(hit,colliderSizeCompensation);
            else
            {
                var wing=body.gameObject.AddComponent<BoxCollider>();
                wing.size=Vector3.Scale(fpv?new Vector3(.475f,.08f,.32f):new Vector3(1.7f,.24f,.62f),colliderSizeCompensation);
                wing.sharedMaterial=hitMaterial;
                wing.excludeLayers=PhysicsLayers.Everything;
                wing.layerOverridePriority=int.MaxValue;
            }
            var frame=prefab.AddComponent<ReconDroneAirframe>();
            frame.Aircraft=aircraft;
            if(fpv)
            {
                ConfigureFpvOptics(prefab,aircraft);
                FpvSquad.View.Preview(prefab.transform,fixedWing);
            }
            else new DronePresentation(0,prefab.transform,true);
            prefab.SetActive(true);
            encyclopedia.aircraft.Add(source);
            return source;
        }

        internal static ReconDroneAirframe Spawn(Vector3 at,float yaw,FactionHQ faction)
        {
            if(Definition==null||Spawner.i==null)return null;
            var aircraft=Spawner.i.SpawnAircraft(null,Definition.unitPrefab,EmptyStores,0,default(LiveryKey),
                at.ToGlobalPosition(),Quaternion.Euler(0,yaw,0),Vector3.zero,null,faction,"",1,1);
            if(aircraft==null)return null;
            var frame=aircraft.GetComponent<ReconDroneAirframe>();
            frame.Configure();
            return frame;
        }

        private void Awake()
        {
            // Mirage also instantiates the prefab directly on observing peers.
            // Bind the clone's own aircraft before the first LateUpdate.
            Aircraft=GetComponent<Aircraft>();
            born=Time.time;
        }

        internal void Configure()
        {
            if(configured)return;
            if(Aircraft==null)Aircraft=GetComponent<Aircraft>();
            if(!HasHull)return;
            // The drone controller moves the pose. A dynamic donor body would
            // also integrate velocity and inject impulses between controller ticks.
            Aircraft.rb.isKinematic=true;
            Aircraft.rb.useGravity=false;
            Aircraft.rb.detectCollisions=true;
            Aircraft.rb.interpolation=RigidbodyInterpolation.None;
            Aircraft.RCS=Aircraft.definition.radarSize;
            F.Set(Aircraft,"visibility",Aircraft.definition.visibleRange);
            foreach(var part in Aircraft.GetAllParts())
                if(part!=null&&part.rb!=null&&part.rb!=Aircraft.rb)
                {
                    part.rb.isKinematic=true;
                    part.rb.detectCollisions=part==Aircraft.cockpit;
                    part.rb.useGravity=false;
                }
            PositionHull();
            weaponBody=Aircraft.rb;
            weaponHull=Aircraft.cockpit.rb;
            DroneWeaponVelocity.Register(weaponBody,this);
            if(weaponHull!=weaponBody)DroneWeaponVelocity.Register(weaponHull,this);
            // The stock recon aircraft keeps its original source. Neither FPV
            // inherits a jet-engine lock signature from the donor aircraft.
            if(!IsFpv(Aircraft))Aircraft.AddIRSource(new IRSource(Aircraft.transform,.3f,false));
            if(MissionManager.IsRunning)
            {
                var display=transform.Find(PreviewName);
                if(display!=null)display.gameObject.SetActive(false);
                if(!GameManager.IsHeadless&&SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    if(IsFpv(Aircraft))fpvView??=new FpvSquad.View(IsWing(Aircraft));
                    else View??=new DronePresentation(Aircraft.persistentID.Id,Aircraft.transform);
                }
            }
            configured=true;
        }

        internal void Position(DroneFlight flight,float elapsed=0)
        {
            var pose=flight.Position.ToLocalPosition();
            var rotation=flight.Attitude;
            var body=Aircraft.rb;
            Vector3 velocity=flight.Velocity;
            WeaponVelocity=velocity;
            if(body!=null)
            {
                body.position=pose;
                body.rotation=rotation;
            }
            Aircraft.transform.SetPositionAndRotation(pose,rotation);
            PositionHull();
            var acceleration=elapsed>.0001f?(velocity-previousVelocity)/(elapsed*9.81f):Vector3.zero;
            previousVelocity=velocity;
            F.Set(Aircraft,"accel",acceleration);
            F.Set(Aircraft,"gForce",acceleration.magnitude);
            Aircraft.speed=velocity.magnitude;
            Aircraft.radarAlt=ReconDrones.AboveTerrain(flight);
            View?.Animate(flight.Age,flight.Pitch,Aircraft.speed,flight.ReleaseStyle!=DroneReleaseStyle.Pallet,flight.ReleaseStyle==DroneReleaseStyle.Rail);
        }

        private void LateUpdate()
        {
            if(encyclopediaPreview)return;
            if(!HasHull)
            {
                // The native destruction and peer despawn can land on
                // different frames. Don't leave a separate model or loop.
                fpvView?.Dispose();fpvView=null;
                return;
            }
            if(!configured)Configure();
            if(fpvView!=null)UpdateFpvModel();
            if(!Aircraft.IsServer)
            {
                PositionHull();
                var position=Aircraft.GlobalPosition();
                if(remotePositionKnown&&Time.deltaTime>0f)
                {
                    var step=position-previousRemotePosition;
                    const float maxReplicaSpeed=200f;
                    if(step.sqrMagnitude>0f)
                    {
                        var velocity=step/Time.deltaTime;
                        if(velocity.sqrMagnitude<=maxReplicaSpeed*maxReplicaSpeed)
                            WeaponVelocity=Vector3.Lerp(WeaponVelocity,velocity,.5f);
                    }
                    else
                        WeaponVelocity*=Mathf.Exp(-4f*Time.deltaTime);
                }
                previousRemotePosition=position;
                remotePositionKnown=true;
                if(IsFpv(Aircraft))return;
                float age=Time.time-born,pitch=0;
                bool powered=false,assembled=false;
                if(Aircraft.HQ.Value is FactionHQ hq&&ReconDrones.TryGet(Aircraft.persistentID.Id,hq,out var drone))
                {
                    // Telemetry and the native prefab can arrive in either order.
                    if(drone.Airframe==null)drone.Airframe=this;
                    age=Mathf.Max(age,drone.Age);
                    pitch=drone.Pitch;
                    assembled=drone.ReleaseStyle==DroneReleaseStyle.Rail;
                    powered=drone.ReleaseStyle!=DroneReleaseStyle.Pallet;
                }
                View?.Animate(age,pitch,Aircraft.speed,powered,assembled);
            }
        }

        private void PositionHull()
        {
            var hull=Aircraft.cockpit;
            var body=hull.rb;
            // Some donor setups have a separate cockpit rigidbody. Always
            // keep the collision pose centered on the scripted root.
            var position=Aircraft.transform.position;
            var rotation=Aircraft.transform.rotation;
            if(body!=null&&body!=Aircraft.rb)
            {
                body.position=position;
                body.rotation=rotation;
            }
            hull.transform.SetPositionAndRotation(position,rotation);
        }

        private void OnDestroy()
        {
            DroneWeaponVelocity.Unregister(weaponBody);
            DroneWeaponVelocity.Unregister(weaponHull);
            fpvView?.Dispose();fpvView=null;
            View?.Clean();
        }

        // EncyclopediaBrowser uses a native aircraft clone only for its static model.
        // Freeze that local display object independently of the gameplay lifecycle.
        [HarmonyPatch(typeof(EncyclopediaBrowser),nameof(EncyclopediaBrowser.SpawnAircraft))]
        private static class EncyclopediaModel
        {
            private static void Postfix(EncyclopediaBrowser __instance,UnitDefinition __0)
            {
                if(__0==null||!IsFrame(__0.jsonKey))return;
                var unit=__instance.GetSpawnedUnit();
                if(unit==null)return;
                var frame=unit.GetComponent<ReconDroneAirframe>();
                if(frame==null)return;
                frame.encyclopediaPreview=true;
                foreach(var rb in unit.GetComponentsInChildren<Rigidbody>(true))
                {
                    if(rb==null)continue;
                    rb.isKinematic=true;
                    rb.useGravity=false;
                    rb.detectCollisions=false;
                }
                var display=unit.transform.Find(PreviewName);
                if(display!=null)display.gameObject.SetActive(true);
            }
        }
        // UnitPart.TakeDamage has already recorded the attacker, reported a
        // lethal hit and replicated HP before BreakPart. Our single-body drones
        // retire as a whole. Never broadcast a donor part detachment: the
        // Cricket's wheel callbacks require colliders these prefabs don't have.
        [HarmonyPatch(typeof(Unit),"BreakPart")]
        private static class KeepDroneHull
        {
            private static bool Prefix(Unit __instance)=>!Is(__instance);
        }

        [HarmonyPatch(typeof(Aircraft),"FixedUpdate")]
        private static class FlightPhysics
        {
            private static bool Prefix(Aircraft __instance)=>!Is(__instance);
        }

        // CheckRadarAlt schedules a split into independent donor rigidbodies
        // near the host camera, then merges them again at range. Our zero-mass
        // parts share a scripted kinematic root and cannot be split that way.
        // Retain native startup, radar altitude checks and the merged hitboxes.
        [HarmonyPatch(typeof(Aircraft),nameof(Aircraft.SetPhysicsMode))]
        private static class KeepMerged
        {
            private static bool Prefix(Aircraft __instance,bool __0,ref Cysharp.Threading.Tasks.UniTask __result)
            {
                if(__0||!Is(__instance))return true;
                __result=Cysharp.Threading.Tasks.UniTask.CompletedTask;
                return false;
            }
        }

        // Native replication normally treats a kinematic aircraft as parked.
        // A drone still moves. Use the existing snapshot stream and cadence,
        // including for observers who don't receive friendly command telemetry.
        [HarmonyPatch(typeof(AircraftNetworkTransform),nameof(AircraftNetworkTransform.ShouldSend))]
        private static class SendFlight
        {
            private static bool Prefix(AircraftNetworkTransform __instance,ref bool __result)
            {
                var aircraft=__instance.Aircraft;
                if(!Is(aircraft))return true;
                __result=aircraft.IsServer&&aircraft.LocalSim&&!aircraft.disabled&&aircraft.rb!=null;
                return false;
            }
        }

        [HarmonyPatch(typeof(AircraftNetworkTransform),"CreateSnapshot")]
        private static class FlightMotion
        {
            private static void Postfix(AircraftNetworkTransform __instance,ref NetworkTransformBase.NetworkSnapshot __result)
            {
                var aircraft=__instance.Aircraft;
                if(Is(aircraft))__result.velocity=NetworkFloatHelper.Compress(DroneWeaponVelocity.Read(aircraft.rb));
            }
        }

        [HarmonyPatch(typeof(AircraftNetworkTransform),"ApplySnapshot")]
        private static class ReceiveFlight
        {
            private static bool Prefix(AircraftNetworkTransform __instance,NetworkTransformBase.ViewSnapshot __0)
            {
                var aircraft=__instance.Aircraft;
                if(!Is(aircraft))return true;
                var body=aircraft.rb;
                if(aircraft.disabled||body==null)return false;
                if(!body.isKinematic)return true;
                // VisualUpdate has already interpolated the pose. The stock
                // setters for linear and angular velocity reject kinematic
                // bodies every frame, even outside the camera's near range.
                body.position=__0.Position;
                body.rotation=__0.Rotation;
                aircraft.transform.SetPositionAndRotation(__0.Position,__0.Rotation);
                aircraft.speed=__0.Velocity.magnitude;
                return false;
            }
        }

        [HarmonyPatch(typeof(Aircraft),nameof(Aircraft.StartEjectionSequence))]
        private static class Uncrewed
        {
            private static bool Prefix(Aircraft __instance)=>!Is(__instance);
        }
    }
}
