using System;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class HmgPresentation
    {
        internal static Gun Donor { get; private set; }
        // Gun.Awake in 0.35 caches these four surface slots in this exact order.
        // In particular, ordinary unmaterialled scenery uses the concrete slot.
        internal static readonly string[] ImpactFields =
            { "impactEffectGround", "impactEffectConcrete", "impactEffectArmor", "impactEffectWater" };
        private static readonly GameObject[] bullets = new GameObject[ImpactFields.Length];

        internal static void FindNative(Encyclopedia encyclopedia)
        {
            Array.Clear(bullets, 0, bullets.Length);
            var emplacement = encyclopedia.buildings.FirstOrDefault(b => b != null && b.name == "Emplacement1_MG");
            Donor = emplacement?.unitPrefab?.GetComponentsInChildren<Gun>(true)
                .FirstOrDefault(gun => gun.info != null && gun.info.shortName == "GUN 12.7MM" && gun.info.blastDamage == 0f);
            if (Donor == null)
                Plugin.Log.LogWarning("Native infantry HMG effects donor unavailable.");
            // The MG and the stock coaxial guns share the small bulletHit_* assets.
            // If another mod replaced the stock emplacement, use a matching gun.
            if (CacheImpacts(Donor)) return;
            foreach (var vehicle in encyclopedia.vehicles)
            {
                if (vehicle == null || vehicle.unitPrefab == null) continue;
                foreach (var gun in vehicle.unitPrefab.GetComponentsInChildren<Gun>(true))
                    if (CacheImpacts(gun)) return;
            }
            Plugin.Log.LogWarning("Native small-arms impact assets unavailable. Suppressing inherited grenade effects.");
        }

        private static bool CacheImpacts(Gun gun)
        {
            if (gun == null || gun.info == null || gun.info.blastDamage != 0f) return false;
            for (int i = 0; i < ImpactFields.Length; i++)
            {
                var asset = F.Get<GameObject>(gun, ImpactFields[i]);
                if (asset == null || !asset.name.StartsWith("bulletHit_", StringComparison.Ordinal)) return false;
            }
            for (int i = 0; i < ImpactFields.Length; i++)
                bullets[i] = F.Get<GameObject>(gun, ImpactFields[i]);
            return true;
        }

        internal static void ConfigureSmallArms(Gun gun, bool heavy)
        {
            // The base turret belongs to the Hexhound's grenade launcher. Zero
            // blast damage alone never replaces that gun's explosion visuals.
            // Only write to the inactive infantry clone, never to the donor.
            if (gun.info.blastDamage != 0f) return;
            for (int i = 0; i < ImpactFields.Length; i++)
                F.Set(gun, ImpactFields[i], bullets[i]);

            // Leave rifle audio, muzzle flashes and tracer choices alone.
            if (!heavy || Donor == null) return;

            F.Set(gun, "fireSounds", F.Get<AudioClip[]>(Donor, "fireSounds")?.ToArray() ?? Array.Empty<AudioClip>());
            foreach (var field in new[] { "fireStart", "fireSustained", "fireEnd" })
                F.Set(gun, field, F.Get<AudioClip>(Donor, field));
            F.Set(gun, "pitch", F.Get<float>(Donor, "pitch"));
            F.Set(gun, "modifyPitch", F.Get<bool>(Donor, "modifyPitch"));

            var particles = F.Get<ParticleSystem[]>(Donor, "muzzleParticles");
            if (particles == null || !particles.Any(particle => particle != null)) return;

            foreach (var particle in F.Get<ParticleSystem[]>(gun, "muzzleParticles") ?? Array.Empty<ParticleSystem>())
                if (particle != null) particle.gameObject.SetActive(false);

            var muzzle = F.Get<Transform[]>(gun, "muzzles")[0];
            var flashes = particles.Where(particle => particle != null).Select(particle =>
            {
                var flash = UnityEngine.Object.Instantiate(particle, muzzle, false);
                flash.transform.localPosition = Vector3.zero;
                flash.transform.localRotation = Quaternion.identity;
                flash.transform.localScale = particle.transform.localScale * .7f;
                flash.gameObject.SetActive(true);
                return flash;
            }).ToArray();
            F.Set(gun, "muzzleParticles", flashes);
        }
    }
}
