using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class GrenadePresentationChecks716
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath, "grenade716.txt");

        private static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException("Infantry grenade effects: " + detail);
        }

        private static ParticleSystem[] VerifyMuzzle(Gun launcher)
        {
            var muzzle = F.Get<Transform[]>(launcher, "muzzles").Single();
            var effects = F.Get<ParticleSystem[]>(launcher, "muzzleParticles");
            Check(effects != null && effects.Length > 0 && effects.All(flash => flash != null &&
                flash.transform.parent == muzzle && flash.transform.localPosition == Vector3.zero &&
                flash.GetComponent<ParticleSystemRenderer>()?.enabled == true),
                "native muzzle effects are missing, hidden or not attached to the launcher muzzle");
            return effects;
        }

        internal static async UniTask Run(FactionHQ own, FactionHQ enemy, float y)
        {
            File.WriteAllText(Report, "Native infantry grenade launcher presentation.\n");
            var donor = Encyclopedia.i.vehicles.First(d => d.name == "UGV1_grenade")
                .unitPrefab.GetComponentsInChildren<Gun>(true).First();
            int launchers = 0;
            foreach (var definition in Catalog.Definitions)
            {
                var squad = definition.unitPrefab.GetComponent<Squad>();
                foreach (var member in squad.Members.Where(member => member.Role == Role.Grenadier))
                {
                    var launcher = (Gun)member.Secondary;
                    VerifyMuzzle(launcher);
                    Check(launcher.info.blastDamage == donor.info.blastDamage &&
                        launcher.info.pierceDamage == donor.info.pierceDamage &&
                        launcher.info.muzzleVelocity == donor.info.muzzleVelocity &&
                        F.Get<AudioClip[]>(launcher, "fireSounds").SequenceEqual(F.Get<AudioClip[]>(donor, "fireSounds")),
                        squad.Spec.Key + " changed the native grenade profile or firing audio");
                    launchers++;
                }
            }
            Check(launchers >= 2, "catalogue sweep found fewer than two grenadier loadouts");
            File.AppendAllText(Report, $"PASS: {launchers} catalogue launchers mount and render stock muzzle effects, with native audio and grenade damage.\n");

            int assault = Array.FindIndex(Catalog.Specs, spec => spec.Key == "ASSAULT_SQUAD");
            var squadAt = new Vector3(-310f, y + .04f, 0f);
            var team = IndirectChecks068.Spawn(assault, squadAt, own);
            var target = IndirectChecks068.Target(squadAt + Vector3.forward * 72f, enemy);
            await UniTask.Delay(1200);
            var grenadier = team.Members.First(member => member.Role == Role.Grenadier);
            var gun = (Gun)grenadier.Secondary;
            var muzzle = F.Get<Transform[]>(gun, "muzzles").Single();
            var effects = VerifyMuzzle(gun);
            var station = F.Get<WeaponStation[]>(grenadier.SecondaryTurret, "weaponStations").Single();

            team.enabled = false;
            team.HoldFire = false;
            grenadier.SecondaryTurret.enabled = false;
            F.Set(grenadier.SecondaryTurret, "target", target);
            gun.Safety = false;
            gun.enabled = true;
            IndirectChecks068.Observe(own, target);
            gun.SetTarget(target);
            F.Set(gun, "timeUntilReload", 0f);
            ShortAT.Restore(gun, 2);
            station.AccountAmmo();
            foreach (var flash in effects) flash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var before = gun.GetAmmoTotal();
            var point = RocketFireControl.TargetPoint(target);
            Check(before > 0 && ParatrooperKits.GrenadeAim(gun, target, muzzle.position, out _),
                "native launcher is unloaded or has no firing solution");
            float deadline = Time.time + 4f;
            bool firedEffect = false;
            while (Time.time < deadline && gun.GetAmmoTotal() == before)
            {
                if (ParatrooperKits.GrenadeAim(gun, target, muzzle.position, out var direction))
                {
                    muzzle.rotation = Quaternion.LookRotation(direction);
                    gun.Fire(team.Vehicle, target, Vector3.zero, station, point.ToGlobalPosition());
                }
                await UniTask.Yield();
                firedEffect |= effects.Any(flash => flash.isPlaying || flash.particleCount > 0);
            }
            gun.Safety = true;
            CombatSafety.ReleaseTrigger(gun);
            Check(gun.GetAmmoTotal() == before - 1 && firedEffect,
                $"native shot did not consume one round and play its muzzle flash ({before} to {gun.GetAmmoTotal()}, flash {firedEffect}, active {effects.Count(flash => flash.gameObject.activeInHierarchy)})");
            File.AppendAllText(Report, "PASS: an assault grenadier fired through native Gun.Fire, spent one round and triggered the stock muzzle particles.\n");
        }
    }
}