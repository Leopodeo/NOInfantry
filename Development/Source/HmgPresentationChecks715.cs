using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class HmgPresentationChecks715
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath, "hmg715.txt");
        private static string impactName;
        private static Vector3 impactPoint;
        private static int impacts;
        private static string observed;

        private static void Check(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException("HMG presentation: " + message);
        }

        private static void RecordImpact(object __instance, Vector3 __0)
        {
            var effect = F.Get<GameObject>(__instance, "gameObject");
            if (effect == null || (__0 - impactPoint).sqrMagnitude >= 4f) return;
            observed = effect.name;
            if (effect.name.StartsWith(impactName, StringComparison.Ordinal)) impacts++;
        }

        private static async UniTask ProbeSurfaces(Squad shooter, Gun gun, Vector3 at, GameObject[] expected)
        {
            var sim = BulletSim.Create(shooter.Vehicle, gun, null);
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var source = new GameObject("Small arms test emitter");
            try
            {
                pad.layer = PhysicsLayers.Statics;
                pad.transform.localScale = new Vector3(3f, .8f, 3f);
                var shape = pad.GetComponent<Collider>();
                var materials = new[] { GameAssets.i.terrainMaterial, null, GameAssets.i.debrisMaterial };
                for (int i = 0; i < materials.Length; i++)
                {
                    impactPoint = at + new Vector3(25f + 6f * i, 2f, 0f);
                    pad.transform.position = impactPoint - Vector3.up * .4f;
                    shape.sharedMaterial = materials[i];
                    source.transform.position = impactPoint + Vector3.up * 6f;
                    source.transform.forward = Vector3.down;
                    Physics.SyncTransforms();
                    impactName = expected[i].name;
                    observed = "nothing";
                    impacts = 0;
                    sim.AddBullet(source.transform, Vector3.down * gun.info.muzzleVelocity, 0f, 2f, false, 0f, Color.clear, 0f, null);
                    float until = Time.time + 1f;
                    while (impacts == 0 && Time.time < until) await UniTask.Yield();
                    Check(impacts > 0, $"expected {impactName}, saw {observed}");
                    File.AppendAllText(Report, $"PASS: live rifle BulletSim collision played {impactName}.\n");
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(source);
                UnityEngine.Object.Destroy(pad);
            }
        }

        internal static async UniTask Run(FactionHQ own, FactionHQ enemy, float y)
        {
            File.WriteAllText(Report, "Infantry small-arms impact assets and native shot checks, Nuclear Option 0.35.\n");
            var donor = HmgPresentation.Donor;
            Check(donor != null && donor.info.shortName == "GUN 12.7MM", "stock 12.7 mm emplacement donor missing");
            var impactPrefabs = HmgPresentation.ImpactFields.Select(field => F.Get<GameObject>(donor, field)).ToArray();
            var loop = F.Get<AudioClip>(donor, "fireSustained");
            Check(loop != null && impactPrefabs.All(effect => effect != null), "stock 12.7 mm assets missing");

            Check(impactPrefabs.Select(p => p.name).SequenceEqual(new[] {
                "bulletHit_dirt", "bulletHit_concrete", "bulletHit_armour", "bulletHit_water" }),
                "incorrect native surface order");
            var grenade = Encyclopedia.i.vehicles.First(d => d.name == "UGV1_grenade")
                .unitPrefab.GetComponentsInChildren<Gun>(true).First();
            var grenadeEffects = HmgPresentation.ImpactFields.Select(field => F.Get<GameObject>(grenade, field)).ToArray();
            Check(grenadeEffects[1].name == "grenadeHit_concrete", "grenade donor was changed");
            int count = 0, bullets = 0, grenades = 0;
            foreach (var definition in Catalog.Definitions)
            {
                var squad = definition.unitPrefab.GetComponent<Squad>();
                foreach (var member in squad.Members)
                {
                    if (member.Weapon is Gun primary && primary.info.blastDamage == 0f &&
                        member.Role != Role.Mortar && !AirDefense.HasCannon(squad.Spec, member.Role))
                    {
                        Check(HmgPresentation.ImpactFields.Select(field => F.Get<GameObject>(primary, field))
                            .SequenceEqual(impactPrefabs) && F.Get<GameObject>(primary, "selfDestructEffect") == null,
                            squad.Spec.Key + " still has explosive effects on " + primary.info.shortName);
                        bullets++;
                    }
                    if (member.Role == Role.Grenadier && member.Secondary is Gun launcher)
                    {
                        Check(launcher.info.blastDamage == grenade.info.blastDamage && HmgPresentation.ImpactFields
                            .Select(field => F.Get<GameObject>(launcher, field)).SequenceEqual(grenadeEffects),
                            squad.Spec.Key + " changed grenade effects");
                        grenades++;
                    }
                }
                foreach (var member in squad.Members.Where(member => member.Role == Role.MachineGun && !AirDefense.HasCannon(squad.Spec, member.Role)))
                {
                    var gun = (Gun)member.Weapon;
                    Check(gun.info.blastDamage == 0f && gun.info.muzzleVelocity == 890f && gun.info.pierceDamage == 62f &&
                        F.Get<MissileDefinition>(gun, "guidedProjectile") == null && !F.Get<bool>(gun, "proximityTimer"),
                        "nonexplosive HMG ballistics changed");
                    Check(F.Get<AudioClip>(gun, "fireSustained") == loop &&
                        HmgPresentation.ImpactFields.Select(field => F.Get<GameObject>(gun, field)).SequenceEqual(impactPrefabs),
                        "a catalogue HMG did not receive the stock effect references");
                    count++;
                }
            }
            Check(bullets > count && grenades > 0, "missing firearm or launcher coverage");
            File.AppendAllText(Report, $"PASS: {bullets} infantry guns use dirt, concrete, armour and water bullet effects, with no expiry blast. {grenades} HEDP launchers retain grenade effects.\n");
            Check(count >= 5, "catalogue HMG sweep did not cover the expected members");
            File.AppendAllText(Report, $"PASS: {count} infantry HMGs use stock 12.7 mm sound and impact assets with nonexplosive ballistics.\n");

            int standard = Array.FindIndex(Catalog.Specs, spec => spec.Key == "STANDARD_SQUAD");
            int rifles = Array.FindIndex(Catalog.Specs, spec => spec.Key == "RIFLE_SQUAD");
            var at = new Vector3(340f, y + .04f, 0f);
            var shooter = IndirectChecks068.Spawn(standard, at, own);
            var target = IndirectChecks068.Spawn(rifles, at + Vector3.forward * 45f, enemy);
            shooter.HoldFire = target.HoldFire = true;
            await UniTask.Delay(1200);

            var operatorMember = shooter.Members.First(member => member.Role == Role.MachineGun);
            var liveGun = (Gun)operatorMember.Weapon;
            var station = F.Get<WeaponStation[]>(operatorMember.Turret, "weaponStations")[0];
            var muzzle = F.Get<Transform[]>(liveGun, "muzzles")[0];
            var flashes = F.Get<ParticleSystem[]>(liveGun, "muzzleParticles");
            Check(flashes.Length > 0 && flashes.All(flash => flash != null && flash.transform.parent == muzzle &&
                flash.transform.localPosition == Vector3.zero), "stock flash is not anchored to the live infantry muzzle");
            var rifleGun = (Gun)shooter.Members.First(member => member.Role == Role.Rifle).Weapon;
            foreach (var gun in new[] { rifleGun, liveGun })
                Check(gun.ImpactEffectsPrefabs.Take(4).SequenceEqual(impactPrefabs) && gun.ImpactEffectsPrefabs[4] == null,
                    "the live gun did not initialize native bullet effects correctly");

            var hitMember = target.Members.OrderBy(member => member.Hitbox.bounds.center.z).First();
            impactPoint = hitMember.Hitbox.bounds.center;
            float health = hitMember.Part.hitPoints;
            var patch = new Harmony("NOInfantry.Hmg715Fixture");
            var effect = AccessTools.Inner(typeof(ParticleEffectManager), "PrefabEffect");
            patch.Patch(AccessTools.Method(effect, "Play"), prefix: new HarmonyMethod(typeof(HmgPresentationChecks715), nameof(RecordImpact)));
            try
            {
                await ProbeSurfaces(shooter, rifleGun, at, impactPrefabs);
                var material = hitMember.Hitbox.sharedMaterial;
                impactName = impactPrefabs[material == null ? 1 : material == GameAssets.i.terrainMaterial ? 0 : 2].name;
                impactPoint = hitMember.Hitbox.bounds.center;
                observed = "nothing";
                impacts = 0;
                shooter.enabled = false;
                shooter.HoldFire = false;
                operatorMember.Turret.enabled = false;
                F.Set(operatorMember.Turret, "target", target.Vehicle);
                liveGun.enabled = true;
                liveGun.Safety = false;
                F.Set(liveGun, "timeUntilReload", 0f);
                F.Set(liveGun, "bulletsLoaded", 3);
                liveGun.ammo = 3;
                station.AccountAmmo();
                float deadline = Time.time + 4f;
                while (Time.time < deadline && hitMember.Part.hitPoints >= health && liveGun.GetAmmoLoaded() > 0)
                {
                    muzzle.rotation = Quaternion.LookRotation(impactPoint - muzzle.position);
                    liveGun.Fire(shooter.Vehicle, target.Vehicle, Vector3.zero, station, impactPoint.ToGlobalPosition());
                    await UniTask.Yield();
                }
                await UniTask.Delay(240);
                Check(liveGun.GetAmmoLoaded() < 3 && hitMember.Part.hitPoints < health && impacts > 0,
                    $"native hit did not consume ammo, damage a member and play the stock impact (ammo {liveGun.GetAmmoLoaded()}, HP {health} to {hitMember.Part.hitPoints}, impacts {impacts} expected {impactName}, saw {observed})");
                File.AppendAllText(Report, "PASS: a native infantry HMG shot consumed ammunition, damaged the target, and played the stock 12.7 mm impact. The stock flash is mounted at the live muzzle.\n");
            }
            finally
            {
                liveGun.Safety = true;
                CombatSafety.ReleaseTrigger(liveGun);
                patch.UnpatchSelf();
            }
        }
    }
}
