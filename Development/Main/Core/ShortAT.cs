using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Shared finite RPG configuration. Native Gun owns loading, firing and
    // ammunition; native Missile owns the unguided visible projectile.
    internal static class ShortAT
    {
        internal static int Remaining(Weapon weapon)
        {
            var gun=weapon as Gun;
            return gun!=null?gun.GetAmmoTotal():weapon==null?0:weapon.ammo;
        }
        internal static void Restore(Weapon weapon,int rounds)
        {
            if(weapon==null)return;
            rounds=Mathf.Clamp(rounds,0,100);
            var gun=weapon as Gun;
            if(gun==null){weapon.ammo=rounds;return;}
            F.Set(gun,"magazineCapacity",1);
            bool reloading=F.Get<float>(gun,"timeUntilReload")>0f;
            if(rounds==0&&reloading)F.Set(gun,"timeUntilReload",0f);
            F.Set(gun,"bulletsLoaded",rounds>0&&!reloading?1:0);
            F.Set(gun,"magazines",Mathf.Max(0,rounds-1));
            // Disabled/stowed native Guns do not run Update to refresh this cache.
            // WeaponStation ammo display and finite cargo snapshots read it directly.
            gun.ammo=rounds;
        }
        internal static void Add(Squad squad,Turret rifle,Turret at,Turret aa)
        {
            if(FieldEmplacements.Crew(squad.Spec)||squad.Spec.Key==FieldSpotter.Key)return;
            bool specialist=squad.Spec.Key=="GREEN_LIGHT"||squad.Members.Any(m=>m.Role==Role.AntiTank||m.Role==Role.GuidedAntiTank||m.Role==Role.Manpads);
            for(int i=0;i<squad.Members.Length;i++)
            {
                var member=squad.Members[i];
                if(member.Role==Role.Mortar&&SupportTeams.Cannon(squad.Spec)){AddMember(squad,member,at);continue;}
                if(squad.Spec.Key=="PARATROOPER"&&i<2&&member.Role==Role.Rifle){AddMember(squad,member,at,true);continue;}
                if(member.Role==Role.Grenadier||member.Role==Role.Demolition)
                {AddMember(squad,member,rifle);continue;}
                if(member.Role!=Role.AntiTank&&member.Role!=Role.GuidedAntiTank&&member.Role!=Role.Manpads&&
                   (specialist||i!=squad.Members.Length-1||squad.Spec.Key.StartsWith("SOLO_",System.StringComparison.Ordinal)||PrecisionWeapons.Twenty(squad.Spec.Key)))continue;
                AddMember(squad,member,member.Role==Role.GuidedAntiTank||squad.Spec.Key=="PARA_AT"&&member.Role==Role.AntiTank?at:member.Role==Role.Manpads?aa:rifle,squad.Spec.Key=="PARA_AT"&&member.Role==Role.AntiTank);
            }
        }
        private static void AddMember(Squad squad,Member member,Turret source,bool lightGuided=false)
        {
            var go=UnityEngine.Object.Instantiate(source.gameObject,member.Part.transform,false);
            go.name="Secondary launcher";go.SetActive(true);
            foreach(var c in go.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(c);
            foreach(var r in go.GetComponentsInChildren<Renderer>(true))r.enabled=false;
            var turret=go.GetComponent<Turret>();turret.transform.localPosition=Vector3.up*1.45f;
            turret.transform.localRotation=Quaternion.identity;turret.transform.localScale=Vector3.one;
            F.Set(turret,"attachedUnit",squad.Vehicle);F.Set(turret,"criticalParts",new[]{member.Part});
            F.Set(turret,"targetDetectors",new List<TargetDetector>());
            F.Set(turret,"targetAcquisitionMode",Enum.ToObject(AccessTools.Field(typeof(Turret),"targetAcquisitionMode").FieldType,3));
            F.Set(turret,"traverseRange",360f);F.Set(turret,"traverseRate",120f);F.Set(turret,"elevationRate",95f);
            F.Set(turret,"minElevation",-18f);F.Set(turret,"maxElevation",65f);F.Set(turret,"onlyDefensive",false);F.Set(turret,"targetAssessmentInterval",.75f);
            var elevation=F.Get<Transform>(turret,"elevationTransform")??turret.transform;
            if(elevation!=turret.transform){elevation.position=turret.transform.position;elevation.localRotation=Quaternion.identity;elevation.localScale=Vector3.one;}
            var weapon=go.GetComponentsInChildren<Weapon>(true).First(w=>w is Gun||w is MissileLauncher);weapon.attachedUnit=squad.Vehicle;
            if(member.Role==Role.Demolition)
            {
                var charges=ParatrooperKits.ConfigureCharges((Gun)weapon,squad.Vehicle,turret);
                if(squad.Spec.Key=="GREEN_LIGHT")
                {
                    charges.info.name=charges.info.weaponName="Green Light SADM";
                    charges.info.nuclear=true;charges.info.strategic=true;
                    var special=InfantryProjectiles.GreenPack.unitPrefab.GetComponent<Missile>();
                    charges.info.blastDamage=special.GetYield();
                    charges.info.pierceDamage=special.GetPierce();
                    charges.info.shortName="GL-PACK";
                    charges.SetCapacity(1);
                    charges.Rearmable=false;
                }
                weapon=charges;
            }
            var gun=weapon as Gun;
            if(gun!=null&&member.Role==Role.Grenadier)ParatrooperKits.ConfigureGrenade(gun,elevation);
            else if(gun!=null)
            {
                bool light=squad.Spec.Key=="PARATROOPER"&&member.Role==Role.AntiTank;
                int rounds=light?Plugin.ParaRockets.Value:Plugin.ShortATRounds.Value;
                if((squad.Spec.Key=="ASSAULT_SQUAD"||Motorbikes.Is(squad.Spec))&&member.Role==Role.AntiTank)rounds=Plugin.AssaultRPGRounds.Value;
                Configure(gun,elevation,rounds,light);
            }
            else if(weapon is MissileLauncher missile)
            {
                if(lightGuided)LightGuidedLauncher.Configure(missile,elevation);else LauncherLoadout.Configure(missile,member.Role,elevation);
                if(ParachutePlan.Capable(squad.Spec)&&member.Role==Role.Manpads)
                {
                    missile.ammo=squad.Spec.Key=="MORTAR"?Mathf.Min(2,Plugin.ParaMissiles.Value):Plugin.ParaMissiles.Value;
                    F.Set(missile,"maxAmmo",missile.ammo);
                }
            }
            foreach(var station in F.Get<WeaponStation[]>(turret,"weaponStations"))
            {station.WeaponInfo=weapon.info;station.Turrets=new List<Turret>();foreach(var w in station.Weapons)w.attachedUnit=squad.Vehicle;}
            member.Secondary=weapon;member.SecondaryTurret=turret;
            InfantryTurretIndex.Register(member);
        }
        internal static void Configure(Gun gun,Transform elevation,int rounds,bool light=false)
        {
            gun.Rearmable=true;gun.info=UnityEngine.Object.Instantiate(gun.info);
            var info=gun.info;info.name=info.weaponName=light ? "Paratrooper Light RPG" : "Infantry RPG-600";
            info.shortName=light ? "L-AT" : "RPG";
            info.description="Unguided short-range explosive anti-armor round (visible native rocket with gravity, no AT-145 seeker or guidance).";
            info.gun=true;info.pierceDamage=light?450f:800f;info.blastDamage=light?1.25f:2.5f;info.muzzleVelocity=230f;
            info.dragCoef=0f;info.gravMult=1f;info.armorTierEffectiveness=2;
            info.massPerRound=light?2f:4.5f;info.costPerRound=Economy.Dollars(light?260:400);info.fireInterval=7f;
            info.visibilityWhenFired=Plugin.FiringVisibility.Value;
            info.effectiveness=new RoleIdentity{antiSurface=1f,antiAir=0f};
            info.targetRequirements=new TargetRequirements{
                lineOfSight=true,minRange=30f,maxRange=light?Mathf.Min(450f,Plugin.ShortATRange.Value):Plugin.ShortATRange.Value,
                minAltitude=-10000,maxAltitude=10000,maxSpeed=65f};
            var muzzle=new GameObject("SRAT muzzle").transform;
            muzzle.SetParent(elevation,false);muzzle.localPosition=new Vector3(-.16f,0,.82f);
            var projectile=light ? InfantryProjectiles.LightRocket : InfantryProjectiles.Rocket;
            F.Set(gun,"guidedProjectile",projectile);
            F.Set(gun,"muzzles",new[]{muzzle});
            F.Set(gun,"muzzleParticles",new ParticleSystem[0]);
            var nativeRocket=projectile.unitPrefab.GetComponent<Missile>();
            var motors=(Array)AccessTools.Field(typeof(Missile),"motors").GetValue(nativeRocket);
            AudioClip sound=null;
            if(motors!=null)foreach(var motor in motors){var startup=F.Get<AudioSource>(motor,"startupSource");if(startup!=null&&startup.clip!=null){sound=startup.clip;break;}var audio=F.Get<AudioSource[]>(motor,"audioSources");if(audio!=null){var source=audio.FirstOrDefault(a=>a!=null&&a.clip!=null);if(source!=null){sound=source.clip;break;}}}
            if(sound!=null){F.Set(gun,"fireSounds",new[]{sound});F.Set(gun,"pitch",1f);F.Set(gun,"volume",.8f);}
            F.Set(gun,"fireStart",null);F.Set(gun,"fireSustained",null);F.Set(gun,"fireEnd",null);
            F.Set(gun,"magazineCapacity",1);F.Set(gun,"magazines",Mathf.Max(0,rounds-1));
            F.Set(gun,"startLoaded",true);F.Set(gun,"reloadTime",7f);
            F.Set(gun,"fireRate",8.6f);F.Set(gun,"bulletSpread",.0035f);
            F.Set(gun,"bulletSelfDestruct",12f);F.Set(gun,"tracerRatio",1);
            F.Set(gun,"tracerSize",.4f);F.Set(gun,"recoilImpulse",2.5f);
            F.Set(gun,"recoilTravel",0f);F.Set(gun,"heatEnabled",false);
            gun.velocityInherit=gun.attachedUnit.GetComponentInChildren<Rigidbody>(true);
        }
        internal static bool Appropriate(Unit target)
        {return target!=null&&!(target is Aircraft)&&!(target is Missile)&&target.GetComponent<Squad>()==null;}
        internal static void AddVisual(GameObject visual)
        {
            if(visual.transform.Find("SRAT carried tube")!=null)return;
            ModelAssets.MeshObject("SRAT carried tube",visual.transform,Vector3.zero,ModelAssets.Get("SRAT tube",b=>{
                b.Beam(new Vector3(-.24f,.95f,-.17f),new Vector3(-.24f,1.66f,-.17f),.105f,0);
                b.Box(new Vector3(-.24f,1.59f,-.17f),new Vector3(.12f,.06f,.12f),2);
            }));
        }
    }
    [HarmonyPatch(typeof(Turret),"AssessTargetPriority")]
    internal static class ShortATTargets
    {
        private static bool Prefix(Turret __instance,Unit __0,ref float __1)
        {
            // Non-launcher primaries make up the bulk of assessments. Unity
            // allocates a managed string whenever Object.name is requested.
            bool registered=InfantryTurretIndex.Registered(__instance,out var member);
            if(registered&&member.SecondaryTurret!=__instance)return true;
            if(__instance.name!="Secondary launcher")return true;
            if(!registered)member=InfantryTurretIndex.Find(__instance);
            if(member!=null&&member.SecondaryTurret!=__instance)member=null;
            var s=member?.Owner;
            if(member!=null&&!CannonRules.IsLauncher(member)&&!(member.Secondary is DemolitionWeapon)&&LauncherLoadout.Appropriate(member,__0)&&ManpadsCoordination.Allows(s,member,__0))return true;
            __1=0;return false;

        }
    }
}
