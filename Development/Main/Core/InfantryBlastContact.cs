using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    [HarmonyPatch(typeof(DamageEffects), nameof(DamageEffects.FragTrace))]
    internal static class InfantryBlastContact
    {
        // BlastFrag aims each ray at the target transform. A soldier's transform
        // is the boot pivot, outside the body when the soldier goes prone. Keep
        // the native ray length, occlusion, falloff, dealer and damage pipeline.
        // No second overlap query or independent splash pass.
        private static bool Prefix(Vector3 __0, ref Vector3 __1, float __2, float __3,
            Collider __4, PersistentID __5)
        {
            if (!(__4 is CapsuleCollider body) || !body.enabled || body.isTrigger ||
                !body.TryGetComponent<UnitPart>(out var part)) return true;
            var unit = part.parentUnit;
            if (unit == null || !unit.IsServer || !Catalog.Is(unit.definition) ||
                !unit.TryGetComponent<Squad>(out var squad) || !squad.Initialized ||
                squad.Find(part)?.Hitbox != body) return true;
            if (part.hitPoints <= 0f || !(__2 > 0f) || !(__3 > 0f)) return false;

            var origin = __0;
            var bounds = body.bounds;
            var offset = bounds.center - origin;
            // A Unity ray starting inside its target cannot hit that collider.
            // Resolve this contact once, using the native peak and area factor.
            // The native shelter modifier still applies via UnitPart.TakeDamage.
            if (bounds.Contains(origin) &&
                (body.ClosestPoint(origin) - origin).sqrMagnitude <= 1e-8f)
            {
                var extents = bounds.extents;
                float radius = (extents.x + extents.y + extents.z) / 3f;
                float area = Mathf.Clamp01(__3 * __3 / Mathf.Max(.0001f, radius * radius));
                part.TakeDamage(0f, 25000f, area, 0f, 0f, __5);
                return false;
            }
            // A detonation at the exact pivot has no original direction. In that
            // one case recover the same trace length BlastFrag uses.
            float length = __1.magnitude;
            __1 = offset.normalized * (length > 0f ? length : 20f * __3);
            return true;
        }
    }
}
