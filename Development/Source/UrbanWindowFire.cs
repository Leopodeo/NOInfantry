using System;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal struct UrbanWindowLine
    {
        internal Vector3 Center, Outward;
        internal byte Mask;

        internal Vector3 Window(int index, int members)
        {
            int columns = Mathf.Min(3, members);
            return Center + Vector3.Cross(Outward, Vector3.up) * ((index - (columns - 1) * .5f) * .85f);
        }
    }

    internal sealed class UrbanWindowFire
    {
        private const float MuzzleClearance = .22f;
        private static Material windowMaterial;
        internal readonly UrbanWindowLine Line;
        private readonly Unit[] targets = new Unit[3];
        private readonly GameObject[] views = new GameObject[3];
        private float nextScan;
        internal Gun CommandedGun;
        internal bool Engaged {get;private set;}

        internal UrbanWindowFire(Squad squad, UrbanWindowLine line)
        {
            Line = line;
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if (windowMaterial == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) return;
                windowMaterial = new Material(shader) { color = new Color(.035f, .046f, .055f) };
            }
            for (int i = 0; i < views.Length; i++)
            {
                if (!HasWindow(i)) continue;
                var view = GameObject.CreatePrimitive(PrimitiveType.Cube);
                view.name = "Infantry firing window";
                var collider = view.GetComponent<Collider>();
                collider.enabled = false;
                Object.Destroy(collider);
                view.transform.SetParent(squad.transform, false);
                view.transform.localPosition = line.Window(i, squad.Members.Length) + line.Outward * .11f;
                view.transform.localRotation = Quaternion.LookRotation(line.Outward);
                view.transform.localScale = new Vector3(.66f, .48f, .02f);
                view.GetComponent<Renderer>().sharedMaterial = windowMaterial;
                views[i] = view;
            }
        }

        internal void Dispose()
        {
            foreach (var view in views)
                if (view != null) Object.Destroy(view);
        }

        internal bool HasWindow(int index) => index >= 0 && index < 3 && (Line.Mask & (1 << index)) != 0;

        internal Vector3 Muzzle(Squad squad, int index) =>
            squad.transform.TransformPoint(Line.Window(index, squad.Members.Length) + Line.Outward * MuzzleClearance);

        private bool TryAim(Squad squad, Gun gun, int index, Unit target, out Vector3 point)
        {
            point = default;
            if (!NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value, target) || target is Aircraft || target is Missile ||
                !BuildingDamage.CanDamage(gun, target)) return false;
            var origin = Muzzle(squad, index);
            float range = Mathf.Min(500f, gun.info.targetRequirements.maxRange);
            var outward = squad.transform.TransformDirection(Line.Outward);
            var enemy = target.GetComponent<Squad>();
            if (enemy == null)
            {
                point = RocketFireControl.TargetPoint(target);
                return Clear(origin, point, range, outward, squad.Vehicle, target);
            }
            foreach (var member in enemy.Members)
            {
                if (member.Part.hitPoints <= 0f || member.Model.Dead || !member.Hitbox.enabled) continue;
                var candidate = member.Hitbox.bounds.center;
                if (!Clear(origin, candidate, range, outward, squad.Vehicle, target)) continue;
                point = candidate;
                return true;
            }
            return false;
        }

        private static bool Clear(Vector3 origin, Vector3 point, float range, Vector3 outward, Unit owner, Unit target)
        {
            var delta = point - origin;
            return delta.sqrMagnitude <= range * range && delta.sqrMagnitude > 1f &&
                Vector3.Dot(delta.normalized, outward) >= .55f && ShotPath.Segment(origin, point, owner, target);
        }

        internal void Tick(Squad squad)
        {
            Engaged=false;
            if (squad.HoldFire)
            {
                Array.Clear(targets, 0, targets.Length);
                return;
            }
            bool scan = Time.time >= nextScan;
            if (scan) nextScan = Time.time + .4f;
            for (int i = 0; i < Mathf.Min(3, squad.Members.Length); i++)
            {
                var member = squad.Members[i];
                if (!HasWindow(i) || !UrbanShelter.Inside(squad,i) || member.Part.hitPoints <= 0f || member.Model.Dead ||
                    member.Weapon is not Gun gun || gun.info.blastDamage > 0f) continue;

                if (scan)
                {
                    Unit nearest = null;
                    float best = float.MaxValue;
                    foreach (var contact in NativeContacts.For(squad.Vehicle.HQ.Value))
                    {
                        float distance = (contact.transform.position - squad.transform.position).sqrMagnitude;
                        if (distance >= best || !TryAim(squad, gun, i, contact, out _)) continue;
                        nearest = contact;
                        best = distance;
                    }
                    targets[i] = nearest;
                }
                var target = targets[i];
                if (target == null || !TryAim(squad, gun, i, target, out var point))
                {
                    CombatSafety.ReleaseTrigger(gun);
                    continue;
                }
                var stations = F.Get<WeaponStation[]>(member.Turret, "weaponStations");
                if (stations == null || stations.Length == 0) continue;
                Engaged|=gun.GetAmmoTotal()>0;
                if (CombatIdleBudget.Sleeping(squad)) CombatIdleBudget.WakeNow(squad);
                F.Set(member.Turret, "target", target);
                gun.SetTarget(target);
                CommandedGun = gun;
                try { gun.Fire(squad.Vehicle, target, Vector3.zero, stations[0], point.ToGlobalPosition()); }
                finally { CommandedGun = null; }
            }
        }

        [HarmonyPatch(typeof(Gun), "SpawnBullet")]
        private static class WindowMuzzle
        {
            private sealed class Pose
            {
                internal Transform Muzzle;
                internal Vector3 Position;
                internal Quaternion Rotation;
            }

            [HarmonyPriority(Priority.First)]
            private static bool Prefix(Gun __instance, out Pose __state)
            {
                __state = null;
                var owner = __instance.attachedUnit;
                if (owner == null || !Catalog.Is(owner.definition)) return true;
                var squad = owner.GetComponent<Squad>();
                if (squad?.ShelterSlots == null) return true;
                int index = Array.FindIndex(squad.Members, m => m.Weapon == __instance||m.Secondary == __instance);
                if(!UrbanShelter.Inside(squad,index))return true;
                var windows = squad.ShelterWindows;
                if (windows == null || squad.HoldFire) return false;
                if (!windows.HasWindow(index) || squad.Members[index].Part.hitPoints <= 0f) return false;
                var muzzle = F.Get<Transform[]>(__instance, "muzzles")?[0];
                if (muzzle == null) return false;
                var position = windows.Muzzle(squad, index);
                var outward = squad.transform.TransformDirection(windows.Line.Outward);
                var direction = muzzle.forward;
                if (squad.Server)
                {
                    if (!windows.TryAim(squad, __instance, index, windows.targets[index], out var point)) return false;
                    float time = Vector3.Distance(position, point) / Mathf.Max(1f, __instance.info.muzzleVelocity);
                    direction = (point - position + Vector3.up * (4.905f * time * time * __instance.info.gravMult)).normalized;
                }
                else if (Vector3.Dot(direction, outward) < .55f) direction = outward;
                __state = new Pose { Muzzle = muzzle, Position = muzzle.localPosition, Rotation = muzzle.localRotation };
                muzzle.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
                return true;
            }

            private static Exception Finalizer(Exception __exception, Pose __state)
            {
                if (__state?.Muzzle != null)
                {
                    __state.Muzzle.localPosition = __state.Position;
                    __state.Muzzle.localRotation = __state.Rotation;
                }
                return __exception;
            }
        }
    }

    [HarmonyPatch(typeof(UnitPart), nameof(UnitPart.TakeDamage))]
    internal static class UrbanShelterDamage
    {
        private const float Taken = .6f;

        private static void Prefix(UnitPart __instance, ref float __0, ref float __1, ref float __3, ref float __4)
        {
            var unit = __instance.parentUnit;
            if (unit == null || !unit.IsServer || !Catalog.Is(unit.definition)) return;
            var squad = unit.GetComponent<Squad>();
            if (squad?.ShelterSlots == null || !UrbanShelter.IsCityBuilding(squad.ShelterBuilding)) return;
            var member = squad.Find(__instance);
            if (member == null || FieldOperators.Detached(member)||
                !UrbanShelter.Inside(squad,Array.IndexOf(squad.Members,member))) return;
            var armor = F.Get<ArmorProperties>(__instance, "armorProperties");
            if (__0 > armor.pierceArmor) __0 = armor.pierceArmor + (__0 - armor.pierceArmor) * Taken;
            if (__3 > armor.fireArmor) __3 = armor.fireArmor + (__3 - armor.fireArmor) * Taken;
            __1 *= Taken;
            __4 *= Taken;
        }
    }
}
