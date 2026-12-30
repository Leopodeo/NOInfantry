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

        internal const float ColumnPitch=.78f, BackInset=1.45f, RowPitch=.65f;

        // Slots are geometric, roster indices are permanent. Occupied room
        // positions already travel in the snapshot, including on a late join.
        internal int Slot(Vector3 room,int members,int fallback)
        {
            if(Outward.sqrMagnitude<.8f||members<=1)return fallback;
            int columns=Mathf.Min(3,members);
            var delta=room-Center;
            int column=Mathf.RoundToInt(Vector3.Dot(delta,Vector3.Cross(Outward,Vector3.up))/ColumnPitch+(columns-1)*.5f);
            int row=Mathf.Max(0,Mathf.RoundToInt((-Vector3.Dot(delta,Outward)-BackInset)/RowPitch));
            int slot=row*columns+column;
            return column>=0&&column<columns&&slot>=0&&slot<members?slot:fallback;
        }

        internal Vector3 Window(int index, int members)
        {
            int columns = Mathf.Min(3, members);
            return Center + Vector3.Cross(Outward, Vector3.up) * ((index - (columns - 1) * .5f) * .85f);
        }
    }

    internal sealed partial class UrbanWindowFire
    {
        private const float MuzzleClearance = .22f;
        internal readonly UrbanWindowLine Line;
        private readonly Unit[] targets;
        private readonly byte fallbackMask;
        private readonly int[] rooms;
        internal int RoomFor(int index)=>index>=0&&index<rooms.Length?rooms[index]:index;
        private Collider surface;
        private float nextSurfaceLookup;
        private float nextScan;
        // Preserve the .31 gun field for other integrations. Only one
        // weapon is authorized during the synchronous native fire call.
        internal Gun CommandedGun;
        internal Weapon CommandedWeapon=>CommandedGun?CommandedGun:commandedLauncher;
        internal bool Engaged {get;private set;}

        internal UrbanWindowFire(Squad squad, UrbanWindowLine line)
        {
            fallbackMask=line.Mask;
            // Keep the existing snapshot format. A populated facade frame is
            // needed on remote clients even when the old window mask was zero.
            if(line.Mask==0&&line.Outward.sqrMagnitude>.8f)line.Mask=1;
            Line = line;
            targets=new Unit[squad.Members.Length];
            rooms=new int[targets.Length];
            for(int i=0;i<rooms.Length;i++)
                rooms[i]=UrbanShelter.Inside(squad,i)?line.Slot(squad.ShelterSlots[i],rooms.Length,i):i;
            // Do not place artificial dark cubes over the scenery facade.
            ResolveSurface(squad);
        }

        internal void Dispose(){ReleaseLaunchers();surface=null;}

        private bool ResolveSurface(Squad squad)
        {
            if(surface!=null&&surface.enabled)return true;
            if(Time.time<nextSurfaceLookup)return false;
            nextSurfaceLookup=Time.time+1f;
            var center=squad.transform.TransformPoint(Line.Center);
            var outward=squad.transform.TransformDirection(Line.Outward);
            if(Physics.Raycast(center+outward*.8f,-outward,out var hit,1.8f,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
            {
                var house=hit.collider.GetComponentInParent<MapBuilding>();
                if(UrbanShelter.IsCityBuilding(house)&&
                   (squad.ShelterBuilding==null||squad.ShelterBuilding==house))
                {surface=hit.collider;return true;}
            }
            // Native occupation already knows which scenery prop was entered.
            // Use its largest active shell when the old facade had no window.
            if(UrbanShelter.IsCityBuilding(squad.ShelterBuilding))
            {
                float best=0f;
                foreach(var candidate in squad.ShelterBuilding.GetComponentsInChildren<Collider>())
                {
                    if(candidate==null||!candidate.enabled||candidate.isTrigger||
                       candidate.GetComponentInParent<MapBuilding>()!=squad.ShelterBuilding)continue;
                    var size=candidate.bounds.size;
                    float area=size.x*size.z;
                    if(size.y<.5f||area<=best)continue;
                    best=area;surface=candidate;
                }
            }
            return surface!=null;
        }

        internal bool HasWindow(int index) => index>=0&&index<targets.Length&&
            (surface!=null&&surface.enabled||rooms[index]<3&&(fallbackMask&(1<<rooms[index]))!=0);

        private bool SurfacePose(Squad squad,int index,Vector3 direction,
            out Vector3 position,out Vector3 outward)
        {
            index=RoomFor(index);
            var wall=squad.transform.TransformPoint(Line.Center);
            var facing=squad.transform.TransformDirection(Line.Outward);
            // The group pivot stays on the pavement, sometimes well away
            // from the occupied side. Keep the validated entry apertures
            // anchored to that side instead of the centre of a world AABB.
            bool entry=index>=0&&index<3&&(fallbackMask&(1<<index))!=0;
            if(Vector3.Dot(facing,ParaFlight.Horizontal(direction).normalized)>=.55f)
            {
                if(entry)
                {
                    outward=facing;
                    position=squad.transform.TransformPoint(Line.Window(index,targets.Length))+facing*MuzzleClearance;
                    return true;
                }
                if(ResolveSurface(squad))
                {
                    // Fill the next columns along the same physical frontage.
                    int column=index<3?index-1:(index+1)/2*(index%2==1?-1:1);
                    var point=wall+Vector3.Cross(facing,Vector3.up)*(column*.85f);
                    if(surface.Raycast(new Ray(point+facing*.7f,-facing),out var panel,1.3f)&&
                       Vector3.Dot(panel.normal,facing)>.95f)
                    {
                        outward=facing;
                        position=panel.point+facing*MuzzleClearance;
                        return true;
                    }
                }
            }
            if(ResolveSurface(squad)&&GarrisonSurfaceLayout.OnShell(surface,direction,index,targets.Length,
                wall.y,out position,out outward))
            {
                position+=outward*MuzzleClearance;
                return true;
            }
            outward=facing;
            position=squad.transform.TransformPoint(Line.Window(index,targets.Length))+facing*MuzzleClearance;
            return entry;
        }
        // Legacy geometry inspection entry point; no change to the weapon implementation.
        internal Vector3 Muzzle(Squad squad,int index)
        {
            SurfacePose(squad,index,squad.transform.TransformDirection(Line.Outward),out var position,out _);
            return position;
        }

        private bool TryAim(Squad squad, Gun gun, int index, Unit target, out Vector3 point)
        {
            point = default;
            if (!NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value, target) || target is Aircraft || target is Missile ||
                !BuildingDamage.CanDamage(gun, target)) return false;
            if(!SurfacePose(squad,index,target.transform.position-squad.transform.TransformPoint(Line.Center),
                out var origin,out var outward))return false;
            float range = Mathf.Min(500f, gun.info.targetRequirements.maxRange);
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
            if (!squad.Server || squad.HoldFire)
            {
                ReleaseLaunchers();
                Array.Clear(targets, 0, targets.Length);
                return;
            }
            bool scan = Time.time >= nextScan;
            if (scan) nextScan = Time.time + .4f;
            Unit[] contacts = null;
            var center = scan ? squad.transform.position : default;
            ResolveSurface(squad);
            for (int i = 0; i < squad.Members.Length; i++)
            {
                var member = squad.Members[i];
                if (!HasWindow(i) || !UrbanShelter.Inside(squad,i) || !member.Part || member.Part.hitPoints <= 0f ||
                    member.Model.Dead || FieldOperators.Detached(member))
                { ResetTrack(launchers?[i]); continue; }
                if(LauncherTick(squad,i,member,scan,ref contacts))
                {
                    if(targets[i])CombatSafety.ReleaseTrigger(member.Weapon);
                    targets[i]=null;Engaged=true;continue;
                }
                if(member.Weapon is not Gun gun || gun.info.blastDamage > 0f)continue;

                if (scan)
                {
                    Unit nearest = null;
                    float best = float.MaxValue;
                    contacts ??= NativeContacts.For(squad.Vehicle.HQ.Value);
                    foreach (var contact in contacts)
                    {
                        // A half-second contact snapshot can outlive a despawn.
                        // Test Unity validity before accessing the native transform.
                        if (!contact || contact.disabled || contact is Aircraft || contact is Missile) continue;
                        float distance = (contact.transform.position - center).sqrMagnitude;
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
                var shooter = InfantryTurretIndex.Shooter(__instance);
                var squad = shooter?.Owner;
                if (squad?.ShelterSlots == null) return true;
                int index = shooter.RuntimeIndex;
                if(!UrbanShelter.Inside(squad,index))return true;
                var windows = squad.ShelterWindows;
                if (windows == null || squad.HoldFire) return false;
                windows.ResolveSurface(squad);
                if (!windows.HasWindow(index) || squad.Members[index].Part.hitPoints <= 0f) return false;
                var muzzle = F.Get<Transform[]>(__instance, "muzzles")?[0];
                if (muzzle == null) return false;
                if(shooter.Secondary==__instance)
                {
                    if(!windows.TakeQueued(squad,index,__instance,out var from,out var axis))return false;
                    __state=new Pose{Muzzle=muzzle,Position=muzzle.localPosition,Rotation=muzzle.localRotation};
                    muzzle.SetPositionAndRotation(from,Quaternion.LookRotation(axis));
                    return true;
                }
                if(__instance.info.blastDamage>0f)return false;
                // Keep native gun behavior; only use the game scenery proxy location.
                var contact=windows.targets[index];
                var presentationDirection=squad.Server&&contact!=null?
                    contact.transform.position-squad.transform.TransformPoint(windows.Line.Center):muzzle.forward;
                if(!windows.SurfacePose(squad,index,presentationDirection,out var position,out var outward))return false;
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
            if(ReferenceEquals(__instance,UrbanBuildingHits.DebrisRecipient))return;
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
