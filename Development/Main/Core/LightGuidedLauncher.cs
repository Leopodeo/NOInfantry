using System.Linq;
using Mirage;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Lightweight gameplay launcher using native AT missile seeker, motor,
    // fusing and damage. Native top attack; not an authentic NLAW PLOS simulation.
    internal static class LightGuidedLauncher
    {
        internal static MissileDefinition Projectile;
        internal static bool Is(Weapon weapon)=>weapon?.info?.shortName=="L-ATGM";
        internal static void Build(Encyclopedia e,MissileLauncher donor)
        {
            if(Projectile!=null){if(!e.missiles.Contains(Projectile))e.missiles.Add(Projectile);return;}
            var seed=F.Get<MissileDefinition>(donor,"missile");
            var created=Object.Instantiate(seed);created.name=created.jsonKey="LEO_INF_PROJECTILE_LIGHT_GUIDED";
            created.unitName=created.bogeyName=created.code="Infantry Light Guided AT Rocket";created.mass=3.5f;created.value=Economy.Dollars(1500);
            created.unitPrefab=Object.Instantiate(seed.unitPrefab,Catalog.Templates.transform,false);created.unitPrefab.name=created.jsonKey;created.unitPrefab.transform.localScale*=.6f;
            var missile=created.unitPrefab.GetComponent<Missile>();missile.definition=created;F.Set(missile,"mass",3.5f);created.unitPrefab.GetComponentInChildren<Rigidbody>(true).mass=3.5f;
            // The native donor carries much more propellant. Reducing body
            // mass alone leaves its fuel burn larger than the whole rocket
            // and produces an unstable, vastly overpowered launch.
            float ratio=3.5f/Mathf.Max(3.5f,seed.mass);
            var motors=(System.Array)HarmonyLib.AccessTools.Field(typeof(Missile),"motors").GetValue(missile);
            foreach(var motor in motors){F.Set(motor,"thrust",F.Get<float>(motor,"thrust")*ratio);F.Set(motor,"fuelMass",F.Get<float>(motor,"fuelMass")*ratio);F.Set(motor,"burnRate",F.Get<float>(motor,"burnRate")*ratio);}
            F.Set(missile,"finArea",.04f);
            F.Set(missile,"gLimit",20f);F.Set(missile,"maxTurnRate",140f);
            // Native default pLimit=1 clips large steering errors; configure a
            // critically damped shoulder-missile response, then set its limit
            // after the native PID instance is initialized.
            F.Set(missile,"torque",16f);F.Set(missile,"PIDFactors",new PIDFactors(1f,0f,.09f));
            // Native steering torque uses ForceMode.Acceleration, so it must
            // not be mass-scaled. Give the short-range shoulder shot prompt
            // native fin/guidance activation rather than the heavy donor delay.
            var seeker=missile.GetComponent<OpticalSeeker>();
            if(seeker!=null){ResetAttack(seeker);F.Set(seeker,"searchAngle",110f);F.Set(seeker,"maxTargetSpeed",80f);F.Set(seeker,"guidanceDelay",.05f);F.Set(seeker,"finDelay",.05f);F.Set(seeker,"armDelay",.12f);F.Set(seeker,"tangibleDelay",.02f);}
            F.Set(missile,"blastYield",1.8f);F.Set(missile,"pierceDamage",650f);
            var info=Object.Instantiate(missile.GetWeaponInfo()??donor.info);info.name=info.weaponName=created.unitName;info.shortName="L-ATGM";info.massPerRound=3.5f;info.costPerRound=Economy.Dollars(1500);F.Set(missile,"info",info);
            created.unitPrefab.GetComponent<NetworkIdentity>().PrefabHash=1280198345;e.missiles.Add(created);Projectile=created;
        }
        private static void ResetAttack(OpticalSeeker seeker)
        {
            // Native Initialize can zero Amount for a close shot. Reset each
            // pooled projectile so a later long shot still uses top attack.
            var top=new TopAttack();F.Set(top,"Amount",120f);F.Set(top,"TooCloseRange",120f);F.Set(top,"minRange",250f);F.Set(top,"maxRange",1000f);F.Set(top,"armorSelective",false);F.Set(seeker,"topAttack",top);F.Set(seeker,"loftAmount",0f);
        }
        [HarmonyLib.HarmonyPatch(typeof(OpticalSeeker),"Initialize")]
        private static class ResetPooledAttack
        {
            private static void Prefix(OpticalSeeker __instance)
            {if(__instance.GetComponent<Missile>()?.definition==Projectile)ResetAttack(__instance);}
            private static void Postfix(OpticalSeeker __instance,Unit __0)
            {if(__instance.GetComponent<Missile>()?.definition==Projectile)LightAttackGuidance.Initialize(__instance,__0);}
        }
        internal static void Configure(MissileLauncher launcher,Transform elevation)
        {
            LauncherLoadout.Configure(launcher,Role.GuidedAntiTank,elevation);
            var info=launcher.info;info.name=info.weaponName="Paratrooper light guided AT launcher";info.shortName="L-ATGM";
            info.description="Compact vehicle-only native top-attack launcher; direct approach below 120m. One carried round per operator by default.";
            info.massPerRound=3.5f;info.costPerRound=Economy.Dollars(1500);info.blastDamage=1.8f;info.pierceDamage=650f;
            var requirements=info.targetRequirements;requirements.minRange=40f;requirements.maxRange=Mathf.Min(900f,Plugin.ATRange.Value);requirements.lineOfSight=true;info.targetRequirements=requirements;
            launcher.ammo=Plugin.ParaGuidedRounds.Value;F.Set(launcher,"maxAmmo",launcher.ammo);F.Set(launcher,"missile",Projectile);F.Set(launcher,"ejectionVelocity",new Vector3(0,3f,35f));
        }
    }
}
