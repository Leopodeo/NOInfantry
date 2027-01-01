using System;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Let Mirage and the native contact database own one real, damageable
    // aircraft per flight. Neither map symbols nor enemy contacts are faked.
    internal sealed partial class ReconDroneAirframe
    {
        internal const string FpvKey="LEO_FPV_AIRFRAME",WingKey="LEO_LANCET_AIRFRAME";
        internal const float FpvOpticalSignature=360f,WingOpticalSignature=540f;
        internal static AircraftDefinition FpvDefinition,WingDefinition;
        internal static Func<uint,bool> Riding;
        internal static bool IsFpv(Unit unit)=>unit&&unit.definition&&
            (unit.definition.jsonKey==FpvKey||unit.definition.jsonKey==WingKey);
        internal static bool IsWing(Unit unit)=>unit&&unit.definition&&unit.definition.jsonKey==WingKey;

        FpvSquad.View fpvView;
        float motorLevel=22f,altitudeAt;
        static RaycastHit[] obstacles=new RaycastHit[8];

        internal static void InstallFpv(Encyclopedia encyclopedia)
        {
            if(!FpvDefinition)FpvDefinition=Build(encyclopedia,true);
            else if(!encyclopedia.aircraft.Contains(FpvDefinition))encyclopedia.aircraft.Add(FpvDefinition);
            if(!WingDefinition)WingDefinition=Build(encyclopedia,true,true);
            else if(!encyclopedia.aircraft.Contains(WingDefinition))encyclopedia.aircraft.Add(WingDefinition);
        }

        // VisualCheck gathers within the detector radius, then multiplies the
        // target's native visibility by magnification. Scale both limits once.
        // Leave the parent Cricket and its loadout untouched.
        static void ConfigureFpvOptics(GameObject prefab,Aircraft aircraft)
        {
            var detectors=prefab.GetComponentsInChildren<TargetDetector>(true);
            TargetDetector best=null;
            foreach(var detector in detectors)
                if(detector&&!(detector is Radar)&&detector.GetVisualRange()>0&&
                   (!best||detector.GetVisualRange()>best.GetVisualRange()))best=detector;
            if(!best)throw new InvalidOperationException("Cricket has no optical sensor");
            var sensor=prefab.AddComponent<TargetDetector>();
            sensor.SetAttachedUnit(aircraft);
            F.Set(sensor,"scanner",aircraft.transform);
            F.Set(sensor,"part",aircraft.cockpit);
            F.Set(sensor,"rotators",Array.CreateInstance(AccessTools.Field(typeof(TargetDetector),"rotators").FieldType.GetElementType(),0));
            F.Set(sensor,"shared",true);
            F.Set(sensor,"visualRange",best.GetVisualRange()*(2f/3f));
            F.Set(sensor,"magnification",best.GetVisualMagnification()*(2f/3f));
            foreach(string field in new[]{"maxSpeed","checkInterval","alertCheckInterval"})
                F.Set(sensor,field,F.Get<float>(best,field));
            // An inactive donor component still receives Unit.onInitialize
            // from Awake. Zero out its optical range to avoid double scans.
            foreach(var inherited in detectors)
            {
                F.Set(inherited,"visualRange",0f);
                F.Set(inherited,"magnification",0f);
            }
        }
        [HarmonyPatch(typeof(TargetDetector),"TargetDetector_OnInitialize")]
        static class FpvOptics
        {
            static bool Prefix(TargetDetector __instance)
                =>!IsFpv(__instance.GetAttachedUnit())||__instance.GetVisualRange()>0f;
        }

        // Keep the original entry point for add-ons compiled against the
        // quadcopter. The prefab itself identifies each type for late joiners.
        internal static ReconDroneAirframe LaunchFpv(Vector3 position,Quaternion rotation,FactionHQ faction)=>
            LaunchFpv(position,rotation,faction,false);
        internal static ReconDroneAirframe LaunchFpv(Vector3 position,Quaternion rotation,FactionHQ faction,bool wing=false)
        {
            var definition=wing?WingDefinition:FpvDefinition;
            if(!definition||!Spawner.i||!faction||!NetworkManagerNuclearOption.IsLoaded||
                !NetworkManagerNuclearOption.i.Server.Active)return null;
            var vehicle=Spawner.i.SpawnAircraft(null,definition.unitPrefab,EmptyStores,0,default(LiveryKey),
                position.ToGlobalPosition(),rotation,Vector3.zero,null,faction,"",1,1);
            if(!vehicle)return null;
            var body=vehicle.GetComponent<ReconDroneAirframe>();
            if(body&&body.HasHull&&vehicle.persistentID.IsValid&&IsFpv(vehicle)&&IsWing(vehicle)==wing)
            {
                body.Configure();
                return body;
            }
            if(vehicle.IsServer)NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(vehicle.gameObject);
            return null;
        }
        internal static void RetireFpv(ref ReconDroneAirframe airframe)
        {
            var frame=airframe;airframe=null;
            if(!frame||!frame.Aircraft||!IsFpv(frame.Aircraft)||!frame.Aircraft.IsServer||
               !NetworkManagerNuclearOption.IsLoaded||!NetworkManagerNuclearOption.i.Server.Active)return;
            NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(frame.gameObject);
        }
        internal bool FpvOperational=>HasHull&&Aircraft.cockpit.hitPoints>0;
        internal void PlaceFpv(GlobalPosition at,Quaternion rotation,Vector3 velocity,float motor)
        {
            var p=at.ToLocalPosition();
            WeaponVelocity=velocity;
            motorLevel=motor;
            Aircraft.rb.position=p;Aircraft.rb.rotation=rotation;
            Aircraft.transform.SetPositionAndRotation(p,rotation);
            PositionHull();
            Aircraft.speed=velocity.magnitude;
            if(Time.time>=altitudeAt)
            {
                altitudeAt=Time.time+.18f;
                Aircraft.radarAlt=Mathf.Max(0,p.y-ReconDrones.Terrain(p));
            }
        }
        void UpdateFpvModel()
        {
            bool riding=Riding?.Invoke(Aircraft.persistentID.Id)==true;
            float speed=Aircraft.speed>.01f?Aircraft.speed:WeaponVelocity.magnitude;
            float motor=Aircraft.IsServer?motorLevel:Mathf.Min(32f,IsWing(Aircraft)?6f+speed*.32f:11f+speed*.4f);
            fpvView.Update(Aircraft.GlobalPosition(),Aircraft.transform.rotation,motor,riding);
        }

        // Per-step sweeps must ignore the FPV's own collision shapes, including
        // when a low frame rate advances several simulation steps before a pose.
        internal bool FpvContact(Vector3 origin,Vector3 motion,out RaycastHit hit)
        {
            hit=default;
            float distance=motion.magnitude;
            if(distance<.00001f)return false;
            bool wing=IsWing(Aircraft);
            var length=wing?Aircraft.transform.forward*.665f:Vector3.zero;
            int n;
            do
            {
                // Sweep the longer fuselage to the optical nose. Retain the
                // compact quad's original footprint and the common self filter.
                n=wing?Physics.CapsuleCastNonAlloc(origin-length,origin+length,.12f,motion/distance,
                    obstacles,distance,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore):
                    Physics.SphereCastNonAlloc(origin,.135f,motion/distance,obstacles,distance,
                        ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
                if(n<obstacles.Length||obstacles.Length>=256)break;
                Array.Resize(ref obstacles,obstacles.Length*2);
            }while(true);
            float closest=float.PositiveInfinity;
            for(int i=0;i<n;i++)
            {
                ref var contact=ref obstacles[i];
                if(contact.distance>=closest||!contact.collider||
                   contact.collider.transform.IsChildOf(transform)||WalkSurface.Owner(contact.collider)==Aircraft)continue;
                hit=contact;closest=contact.distance;
            }
            return closest<float.PositiveInfinity;
        }
    }

    // Only the AI's shot dispersion changes. Physical hits, player-fired rounds,
    // detection, seekers, fuses and native AA engagement rules still apply.
    [HarmonyPatch(typeof(BulletSim),"AddBullet")]
    static class FpvTrackingError
    {
        internal static Func<Gun,bool> PlayerGun { get; set; }

        static void Prefix(Unit ___owner,Turret ___turret,Gun ___gun,WeaponInfo ___weaponInfo,ref Vector3 __1)
        {
            if(!___turret||!(___owner is GroundVehicle)||!___owner||!___owner.definition||
               !ReconDroneAirframe.IsFpv(___turret.GetTarget())||F.Get<bool>(___turret,"manual")||
               PlayerGun?.Invoke(___gun)==true)return;
            var role=___owner.definition.roleIdentity;
            bool infantry=Catalog.Is(___owner.definition);
            float cone=FpvAccuracy.Cone(infantry,role.antiAir,role.antiSurface,role.antiMissile,
                ___weaponInfo?.shortName,___weaponInfo?.weaponName);
            if(cone<=0f)return;

            // Add a small angular tracking error to AI rounds, leaving native
            // weapon spread intact. Native spread alone samples a uniform radius
            // and clusters too many rounds at the exact centre of a tiny drone.
            float speed=__1.magnitude;
            if(speed<=.01f)return;
            var forward=__1/speed;
            var side=Vector3.Cross(Mathf.Abs(forward.y)<.98f?Vector3.up:Vector3.forward,forward).normalized;
            var sample=UnityEngine.Random.insideUnitCircle*cone;
            __1=(forward+side*sample.x+Vector3.Cross(forward,side)*sample.y).normalized*speed;
        }
    }
}
