using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    // The native aircraft owns detection, damage, kill credit and replication.
    // It uses the existing mod flight controller and our compact visual model.
    internal sealed class ReconDroneAirframe:MonoBehaviour
    {
        internal const string Key="LEO_RECON_DRONE_AIRFRAME",PreviewName="Recon drone display model";
        internal static AircraftDefinition Definition;
        internal Aircraft Aircraft;
        internal DronePresentation View;
        private float born;
        private bool configured;
        private Vector3 previousVelocity;
        private GlobalPosition previousRemotePosition;
        private bool remotePositionKnown;
        private Rigidbody weaponBody, weaponHull;
        internal Vector3 WeaponVelocity { get; private set; }
        private static readonly Loadout EmptyStores=LoadoutWeaponSlots.Create(new List<WeaponMount>());

        internal static bool Is(Unit unit)=>unit!=null&&unit.definition!=null&&unit.definition.jsonKey==Key;

        internal static void Install(Encyclopedia encyclopedia)
        {
            if(Definition!=null)
            {
                if(!encyclopedia.aircraft.Contains(Definition))encyclopedia.aircraft.Add(Definition);
                return;
            }
            var donor=encyclopedia.aircraft.First(d=>d!=null&&d.jsonKey=="COIN");
            var source=Object.Instantiate(donor);
            source.name=source.jsonKey=Key;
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
            source.aircraftParameters=Object.Instantiate(donor.aircraftParameters);
            source.aircraftParameters.aircraftName=source.unitName;
            source.aircraftParameters.rankRequired=int.MaxValue;
            // Native client startup falls back to preset index 1 when all
            // stores are empty. Supply the empty preset there as well.
            source.aircraftParameters.DefaultPlayerLoadout=EmptyStores;
            source.aircraftParameters.StandardLoadouts=Array.Empty<StandardLoadout>();

            var prefab=Object.Instantiate(donor.unitPrefab,Catalog.Templates.transform,false);
            source.unitPrefab=prefab;
            prefab.name=Key;
            var aircraft=prefab.GetComponent<Aircraft>();
            ((Unit)aircraft).definition=source;
            prefab.GetComponent<NetworkIdentity>().PrefabHash=1280298282;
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
                part.mass=part==body?8f:0f;
                Catalog.CleanPart(part,part==body?.15f:10000f);
                F.Set(part,"integrityThreshold",0f);
                F.Set(part,"criticalPart",part==body);
            }
            // Use the cockpit's native UnitPart so both ray and explosive
            // hits enter the game damage path, including killer attribution.
            // Blast fragments aim at its transform, so the part itself must be centered.
            body.transform.SetPositionAndRotation(prefab.transform.position,prefab.transform.rotation);
            body.gameObject.layer=PhysicsLayers.Default;
            var hit=body.gameObject.AddComponent<BoxCollider>();
            hit.size=Vector3.Scale(new Vector3(.56f,.44f,1.45f),colliderSizeCompensation);
            hit.sharedMaterial=hitMaterial;
            var wing=body.gameObject.AddComponent<BoxCollider>();
            wing.size=Vector3.Scale(new Vector3(1.7f,.24f,.62f),colliderSizeCompensation);
            wing.sharedMaterial=hitMaterial;
            // Scripted flight performs its own impact sweeps. Keep these
            // hitboxes visible to native weapon queries without rigidbody contacts.
            hit.excludeLayers=wing.excludeLayers=PhysicsLayers.Everything;
            hit.layerOverridePriority=wing.layerOverridePriority=int.MaxValue;
            var frame=prefab.AddComponent<ReconDroneAirframe>();
            frame.Aircraft=aircraft;
            new DronePresentation(0,prefab.transform,true);
            prefab.SetActive(true);
            Definition=source;
            encyclopedia.aircraft.Add(source);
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
            born=Time.time;
        }

        internal void Configure()
        {
            if(configured)return;
            if(Aircraft==null)Aircraft=GetComponent<Aircraft>();
            if(Aircraft.rb==null)return;
            // The drone controller moves the pose. A dynamic donor body would
            // also integrate velocity and inject impulses between controller ticks.
            Aircraft.rb.isKinematic=true;
            Aircraft.rb.useGravity=false;
            Aircraft.rb.detectCollisions=true;
            Aircraft.rb.interpolation=RigidbodyInterpolation.None;
            Aircraft.RCS=Definition.radarSize;
            F.Set(Aircraft,"visibility",Definition.visibleRange);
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
            // The scripted electric motor replaces the donor's disabled engine and IR source.
            Aircraft.AddIRSource(new IRSource(Aircraft.transform,.3f,false));
            if(MissionManager.IsRunning)
            {
                var display=transform.Find(PreviewName);
                if(display!=null)display.gameObject.SetActive(false);
                if(View==null&&SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                    View=new DronePresentation(Aircraft.persistentID.Id,Aircraft.transform);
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
            View?.Animate(flight.Age,flight.Pitch,Aircraft.speed,flight.ReleaseStyle!=DroneReleaseStyle.Pallet);
        }

        private void LateUpdate()
        {
            if(Aircraft==null||Aircraft.disabled)return;
            if(!configured)Configure();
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
                float age=Time.time-born,pitch=0;
                bool powered=false;
                if(Aircraft.HQ.Value is FactionHQ hq&&ReconDrones.TryGet(Aircraft.persistentID.Id,hq,out var drone))
                {
                    age=Mathf.Max(age,drone.Age);
                    pitch=drone.Pitch;
                    powered=drone.ReleaseStyle!=DroneReleaseStyle.Pallet;
                }
                View?.Animate(age,pitch,Aircraft.speed,powered);
            }
        }

        private void PositionHull()
        {
            var hull=Aircraft.cockpit;
            var body=hull.rb;
            // The donor cockpit has a separate rigidbody. Move its collision
            // pose with the drone root on both the host and remote clients.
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
            View?.Clean();
        }

        [HarmonyPatch(typeof(Aircraft),"FixedUpdate")]
        private static class FlightPhysics
        {
            private static bool Prefix(Aircraft __instance)=>!Is(__instance);
        }

        [HarmonyPatch(typeof(Aircraft),nameof(Aircraft.StartEjectionSequence))]
        private static class Uncrewed
        {
            private static bool Prefix(Aircraft __instance)=>!Is(__instance);
        }
    }
}
