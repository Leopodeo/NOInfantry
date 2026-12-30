using System;using System.Linq;using System.Collections.Generic;using UnityEngine;using HarmonyLib;
namespace NOInfantry.Squads
{
    internal sealed class FieldHowitzer:MonoBehaviour
    {
        internal const float Range=30000,Velocity=700;
        private FieldWeapon field;private Transform barrel,muzzle;internal string FireStatus {get;private set;}="Ready for fire mission";private Vector3 aim;private float charge;
        private Unit automaticTarget,blockedTarget;
        private float nextContactSearch,blockedUntil;
        internal static void Build(FieldWeapon field,Encyclopedia e)
        {
            var gun=field.Gun;var v=field.Vehicle;
            gun.info.name=gun.info.weaponName="155mm Guided Howitzer";gun.info.shortName="155AT";gun.info.massPerRound=43.5f;gun.info.blastDamage=32;gun.info.pierceDamage=2400;gun.info.muzzleVelocity=gun.info.maxSpeed=Velocity;gun.info.gravMult=1;gun.info.dragCoef=0;
            var req=gun.info.targetRequirements;req.minRange=60;req.maxRange=Range;req.lineOfSight=false;gun.info.targetRequirements=req;gun.info.effectiveness=new RoleIdentity{antiSurface=1};
            F.Set(gun,"guidedProjectile",InfantryProjectiles.HowitzerShell);F.Set(gun,"magazineCapacity",1);F.Set(gun,"bulletsLoaded",1);F.Set(gun,"maxMagazines",35);F.Set(gun,"magazines",35);F.Set(gun,"reloadTime",12f);F.Set(gun,"fireRate",5f);F.Set(gun,"bulletSpread",0f);gun.ammo=36;
            ConfigureShotAudio(gun,e);
            foreach(var r in field.Turret.GetComponentsInChildren<Renderer>(true))r.enabled=false;
            var elevation=F.Get<Transform>(field.Turret,"elevationTransform");
            var commonCarriage=v.transform.Find("Field gun transport carriage");
            if(commonCarriage!=null)UnityEngine.Object.DestroyImmediate(commonCarriage.gameObject);
            ModelAssets.MeshObject("155mm carriage and split trails",v.transform,Vector3.zero,
                ModelAssets.Get("155mm detailed carriage",FieldEquipmentModels.HowitzerCarriage));
            ModelAssets.MeshObject("155mm rotating shield",field.Turret.transform,Vector3.zero,
                ModelAssets.Get("155mm detailed shield",FieldEquipmentModels.HowitzerShield));
            ModelAssets.MeshObject("155mm breech and barrel",elevation,Vector3.zero,
                ModelAssets.Get("155mm detailed elevating tube",FieldEquipmentModels.HowitzerTube));
            var muzzles=F.Get<Transform[]>(gun,"muzzles");muzzles[0].SetParent(elevation,false);muzzles[0].localPosition=Vector3.forward*3.7f;muzzles[0].localRotation=Quaternion.identity;
            field.gameObject.AddComponent<FieldHowitzer>();
        }
        private static void ConfigureShotAudio(Gun gun,Encyclopedia encyclopedia)
        {
            foreach(var definition in encyclopedia.vehicles)
            {
                if(definition?.unitPrefab==null)continue;
                foreach(var donor in definition.unitPrefab.GetComponentsInChildren<Gun>(true))
                {
                    if(donor==gun||donor.info==null||!(donor.info.weaponName??"").Contains("155"))continue;
                    var clips=F.Get<AudioClip[]>(donor,"fireSounds")?.Where(clip=>clip!=null).ToArray();
                    if(clips==null||clips.Length==0)
                    {
                        var start=F.Get<AudioClip>(donor,"fireStart");
                        if(start==null)continue;
                        clips=new[]{start};
                    }
                    F.Set(gun,"fireSounds",clips);
                    return;
                }
            }
        }

        // The chassis inherits an autocannon's audio sources. Artillery donors
        // can supply only a start clip, or no playable clip at all. Keep the
        // single shot independent of the native sustained-fire audio path.
        [HarmonyPatch(typeof(Gun),"ShotSound")]
        private static class PlayHowitzerShot
        {
            private static bool Prefix(Gun __instance)
            {
                if(__instance.info?.shortName!="155AT"||__instance.attachedUnit==null||
                    __instance.attachedUnit.GetComponent<FieldHowitzer>()==null)return true;
                if(F.Get<float>(__instance.attachedUnit,"displayDetail")<1f)return false;
                var sources=F.Get<AudioSource[]>(__instance,"sources");
                if(sources==null||sources.Length==0||sources[0]==null)return false;
                var clips=F.Get<AudioClip[]>(__instance,"fireSounds");
                var clip=clips!=null&&clips.Length>0?clips[UnityEngine.Random.Range(0,clips.Length)]:null;
                if(clip!=null)sources[0].PlayOneShot(clip);
                return false;
            }
        }

        private void Start(){field=GetComponent<FieldWeapon>();barrel=F.Get<Transform>(field.Turret,"elevationTransform");muzzle=F.Get<Transform[]>(field.Gun,"muzzles")[0];}
        private void Update()
        {
            if(field==null||!field.Vehicle.IsServer)return;
            var gun=field.Gun;
            string blocked=PrepareShot(gun);
            if(blocked!=null)CombatSafety.ReleaseTrigger(gun);
            FireStatus=blocked??"Firing";
        }

        private string PrepareShot(Gun gun)
        {
            if(!field.CanFire)return field.FiringBlock;
            if(gun.GetAmmoTotal()==0)return "Out of shells";
            var mission=IndirectFire.ForField(field);
            bool automatic=mission==null;
            bool hasOrders=automatic&&IndirectFire.HasOrders(field.Vehicle);
            if(Time.timeScale<=0&&(hasOrders||!automatic||field.AutomaticFire))
                return "Simulation paused";
            if(hasOrders)return "Mission queued, waiting for a reported target or rounds in flight";
            if(automatic&&!field.AutomaticFire)return "Waiting for fire mission";
            Unit target=automatic?SelectAutomaticTarget():mission.Target;
            if(automatic&&target==null)return "Scanning reported ground contacts";
            var point=target==null?mission.Point:target.transform.position.ToGlobalPosition();
            bool solved=target==null
                ?MortarTrajectory.Try(gun,point,Vector3.zero,null,out charge,out aim)
                :MortarTrajectory.Try(gun,target,out charge,out aim);
            if(!solved)
            {
                if(automatic)SkipAutomaticTarget(target);
                return MortarTrajectory.Problem(gun)??"No valid firing arc";
            }

            var traverse=field.Turret.transform;
            var horizontal=Vector3.ProjectOnPlane(aim,Vector3.up);
            float turnRate=field.Trained?35:20;
            if(horizontal.sqrMagnitude>.001f)
                traverse.rotation=Quaternion.RotateTowards(traverse.rotation,Quaternion.LookRotation(horizontal),turnRate*Time.deltaTime);
            barrel.rotation=Quaternion.RotateTowards(barrel.rotation,Quaternion.LookRotation(aim),turnRate*Time.deltaTime);
            float error=Vector3.Angle(barrel.forward,aim);
            if(error>1)return "Laying the gun ("+error.ToString("F1")+"°)";
            muzzle.localRotation=Quaternion.identity;

            float reload=F.Get<float>(gun,"timeUntilReload");
            if(reload>0)return "Reloading ("+Mathf.CeilToInt(reload)+" s)";
            if(gun.GetAmmoLoaded()==0)return "Waiting for a shell to load";
            if(!ClearImpact(point,target))
            {
                if(automatic)SkipAutomaticTarget(target);
                return "Friendly units near impact point";
            }
            var station=F.Get<WeaponStation>(gun,"weaponStation");
            if(station==null)return "Weapon station unavailable";

            // The station caches ammunition independently of the gun's magazine.
            if(station.Ammo<=0)station.AccountAmmo();
            if(station.Ammo<=0)return "Weapon station cannot read the loaded shell";
            var mount=F.Get<Hardpoint>(gun,"hardpoint");
            if(mount!=null&&mount.part!=null&&mount.part.IsDetached())return "Weapon mount detached";

            F.Set(gun,"muzzleVelocity",charge);
            gun.Safety=false;
            gun.SetTarget(target);
            gun.Fire(field.Vehicle,target,Vector3.zero,station,point);
            return F.Get<int>(gun,"ticksSinceTriggerPull")<2?null:"Native gun rejected the trigger";
        }

        private void OnDisable()
        {
            if(field!=null)CombatSafety.ReleaseTrigger(field.Gun);
        }

        // Gun.Update normally ages the trigger on render frames. On a fast
        // client it can expire before Gun.FixedUpdate ever sees it. Only this
        // controller supplies the howitzer trigger and clears it when blocked.
        [HarmonyPatch(typeof(Gun),"Update")]
        private static class PreserveTriggerUntilPhysics
        {
            private static bool Prefix(Gun __instance)
            {
                return __instance.info?.shortName!="155AT"||
                    __instance.attachedUnit==null||
                    __instance.attachedUnit.GetComponent<FieldHowitzer>()==null||
                    F.Get<int>(__instance,"ticksSinceTriggerPull")>=2;
            }
        }

        private Unit SelectAutomaticTarget()
        {
            var hq=field.Vehicle.HQ.Value as FactionHQ;
            if(hq==null)return null;
            if(AutomaticCandidate(hq,automaticTarget))return automaticTarget;
            automaticTarget=null;
            if(Time.time<nextContactSearch)return null;
            nextContactSearch=Time.time+1.5f;
            float nearest=float.PositiveInfinity;
            foreach(var target in NativeContacts.For(hq))
            {
                if(!AutomaticCandidate(hq,target))continue;
                var delta=target.transform.position-field.transform.position;
                float distance=delta.x*delta.x+delta.z*delta.z;
                if(distance>=nearest)continue;
                nearest=distance;
                automaticTarget=target;
            }
            return automaticTarget;
        }

        private bool AutomaticCandidate(FactionHQ hq,Unit target)
        {
            return IndirectFire.IsTarget(hq,target)&&
                (target!=blockedTarget||Time.time>=blockedUntil)&&
                IndirectFire.Problem(field.Vehicle,target.transform.position.ToGlobalPosition(),target)==null&&
                MortarSalvos.Count(hq,target)<3;
        }

        private void SkipAutomaticTarget(Unit target)
        {
            blockedTarget=target;
            blockedUntil=Time.time+4f;
            automaticTarget=null;
        }

        private bool ClearImpact(GlobalPosition point,Unit target)
        {
            var p=target==null?point.ToLocalPosition():target.transform.position;
            return !Physics.OverlapSphere(p,18,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore).Any(c=>
            {
                var unit=WalkSurface.Owner(c);
                return unit!=null&&!unit.disabled&&unit!=field.Vehicle&&unit.HQ.Value==field.Vehicle.HQ.Value;
            });
        }
        [HarmonyPatch(typeof(Gun),"SpawnBullet")]
        private static class Alignment
        {private static void Prefix(Gun __instance){var controller=__instance.attachedUnit?.GetComponent<FieldHowitzer>();if(controller==null)return;var launch=controller.aim*controller.charge+Vector3.up*(1.5f*9.81f*Time.fixedDeltaTime);F.Set(__instance,"muzzleVelocity",launch.magnitude);controller.muzzle.rotation=Quaternion.LookRotation(launch);}}
    }
}

