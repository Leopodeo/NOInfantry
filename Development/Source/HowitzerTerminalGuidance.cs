using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // The stock seeker's fins have little authority on short, reduced-charge
    // shots. Keep the native flight and collision systems and assist the last
    // part of a descent with a bounded, horizontal correction.
    [HarmonyPatch(typeof(Missile), "ServerFixedUpdate")]
    internal static class HowitzerTerminalGuidance
    {
        private static void Postfix(Missile __instance)
        {
            if (__instance.definition != InfantryProjectiles.HowitzerShell || __instance.disabled) return;
            var body = __instance.rb;
            if (body == null || body.velocity.y >= -1f) return;

            var seeker = __instance.GetComponent<InertialSeekerShell>();
            if (seeker == null) return;
            var destination = F.Get<GlobalPosition>(seeker, "knownPos").ToLocalPosition();
            var target = F.Get<Unit>(seeker, "targetUnit");
            var hq = __instance.HQ.Value as FactionHQ;
            bool tracked = target != null && !target.disabled && hq != null && hq.IsTargetBeingTracked(target);
            var targetVelocity = tracked ? F.Get<Vector3>(seeker, "knownVel") : Vector3.zero;
            if (tracked) destination = LightAttackGuidance.HullPoint(target);

            float height = body.position.y - destination.y;
            if (height <= 0) return;

            float gravity = -Physics.gravity.y;
            float verticalSpeed = -body.velocity.y;
            float remaining = 2f * height / (Mathf.Sqrt(verticalSpeed * verticalSpeed + 2f * gravity * height) + verticalSpeed);
            if (remaining > 6f) return;

            var horizontal = Vector3.ProjectOnPlane(destination - body.position, Vector3.up);
            var current = Vector3.ProjectOnPlane(body.velocity, Vector3.up);
            // Drop the assist if the round has already passed the target.
            if (Vector3.Dot(horizontal, current) <= 0f) return;

            float time = Mathf.Max(.12f, remaining);
            var desired = horizontal / time + Vector3.ProjectOnPlane(targetVelocity, Vector3.up);
            var correction = Vector3.ClampMagnitude((desired - current) / .4f, 12f);
            body.AddForce(correction, ForceMode.Acceleration);
        }
    }
}
