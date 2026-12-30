using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static class UrbanShelterChecks716
    {
        private static void Check(bool passed, string message)
        {
            if (!passed) throw new InvalidOperationException("City shelter: " + message);
        }

        private static async UniTask WaitFor(Func<bool> ready, string message)
        {
            float deadline = Time.time + 12f;
            while (!ready() && Time.time < deadline) await UniTask.Yield();
            Check(ready(), message);
        }

        internal static Vector3 FindStreet(int count)
        {
            foreach (var building in Object.FindObjectsOfType<MapBuilding>().Where(UrbanShelter.IsCityBuilding))
            {
                var shell = building.GetComponentInChildren<Collider>();
                if (shell == null) continue;
                var bounds = shell.bounds;
                for (int i = 0; i < 4; i++)
                {
                    var direction = Quaternion.Euler(0, i * 90f, 0) * Vector3.forward;
                    var extent = Vector3.Dot(new Vector3(Mathf.Abs(direction.x), 0f, Mathf.Abs(direction.z)), bounds.extents);
                    var across = Vector3.Cross(Vector3.up, direction);
                    for (int sample = -2; sample <= 2; sample++)
                    {
                        var probe = bounds.center + direction * (extent + 5f) + across * (sample * 8f);
                        probe.y = bounds.max.y + 10f;
                        if (!Physics.Raycast(probe, Vector3.down, out var ground, 350f, PhysicsLayers.StaticsMask, QueryTriggerInteraction.Ignore) ||
                            ground.collider.GetComponentInParent<MapBuilding>() != null || ground.normal.y < .8f ||
                            ground.point.y < Datum.LocalSeaY + 1f) continue;
                        var street = ground.point + Vector3.up * .09f;
                        if (UrbanShelter.TryFind(street, count, out _, out _)) return street;
                    }
                }
            }
            throw new InvalidOperationException("No stock city facade reachable from the fixture's street probes.");
        }

        internal static async UniTask Run(FactionHQ own, FactionHQ enemy)
        {
            string report = Path.Combine(BepInEx.Paths.GameRootPath, "urban716.txt");
            File.WriteAllText(report, "Automatic shelter on stock city scenery.\n");
            int standard = Array.FindIndex(Catalog.Specs, spec => spec.Key == "STANDARD_SQUAD");
            var street = FindStreet(Catalog.Specs[standard].Members.Length);
            var back=street.ToGlobalPosition();
            var squad = IndirectChecks068.Spawn(standard, street, own);
            var id = squad.Vehicle.persistentID;
            squad.HoldFire = false;
            Check(squad.ShelterSlots == null, "shelter activated before the squad settled");
            await WaitFor(() => squad.ShelterSlots != null, "stationary infantry did not enter stock city scenery");
            var building = squad.ShelterBuilding;

            Check(UrbanShelter.IsCityBuilding(building) && squad.AliveCount == 8 && squad.ShelterInsideMask==255 &&
                SquadCommandUI.NavigationStatus(squad).Contains("Inside city building") &&
                squad.Members.Select((m, i) => Vector3.Distance(m.Part.transform.localPosition, squad.ShelterSlots[i])).All(d => d < .1f) &&
                !squad.CanFire(squad.Members[0].Weapon),
                "live occupants, pose, or status do not match the city building state");
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            using (var reader = new BinaryReader(stream))
            {
                SquadNet.WriteState(writer, SquadState.Capture(squad));
                stream.Position = 0;
                var decoded = SquadNet.ReadState(reader);
                Check(decoded.ShelterSlots.SequenceEqual(squad.ShelterSlots) &&
                    decoded.ShelterWindows.Mask == squad.ShelterWindows.Line.Mask &&
                    decoded.ShelterWindows.Center == squad.ShelterWindows.Line.Center && stream.Position == stream.Length,
                    "the squad codec lost a shelter position");
            }
            File.AppendAllText(report, $"PASS: eight stationary members occupied {building.name} autonomously, and the squad codec and F7 status carry the shelter pose.\n");

            UrbanLossChecks.Curve(report);
            if(Environment.GetCommandLineArgs().Contains("--infantry-loss-wipe"))
            {
                await UrbanLossChecks.Wounded(squad,report);
                return;
            }
            if(Environment.GetCommandLineArgs().Contains("--infantry-loss-crossing"))
            {
                await UrbanLossChecks.Crossing(squad,report);
                return;
            }

            var damageMember = squad.Members.Last();
            float inside = Damage(damageMember);
            await CheckWindowShot(squad, own, enemy, report);

            var second = IndirectChecks068.Spawn(standard, street + Vector3.up * .1f, own);
            await UniTask.Delay(4100);
            Check(second.ShelterBuilding != building, "a second squad shared the same scenery reservation");
            var destination = street.ToGlobalPosition() + Vector3.right * 55f;
            Check(GroundMovement.SetDestination(squad, destination, true) &&
                squad.ShelterSlots == null && squad.ManualDestination && squad.Destination == destination && squad.Vehicle.persistentID == id &&
                squad.Members.All(member => member.Hitbox.enabled), "the move order did not restore the squad outside");
            await WaitFor(()=>!UrbanShelter.IsApproaching(squad),"squad never crossed the facade");
            float outside = Damage(damageMember);
            Check(outside > 0f && Mathf.Abs(inside / outside - .6f) < .02f,
                $"direct native damage indoors {inside:F2}, outdoors {outside:F2}");
            File.AppendAllText(report, $"PASS: combined native damage was {inside:F2} indoors and {outside:F2} after exit (40% reduced).\n");
            File.AppendAllText(report, "PASS: move order walks out with native squad identity and hitboxes. The scenery reservation stays exclusive.\n");

            Check(UrbanShelter.TryFind(street, squad.Members.Length, out var vacant, out _) && vacant == building,
                "the original facade did not become available after exit");
            // The first building was reserved when the second squad searched.
            // If it already chose another street, measure the walk separately
            // from the original twelve-second entrance check. A stuck walk,
            // order loss or wall crossing is still a failure.
            if(second.Combat.WalkingToCover)
            {
                var goal=second.Destination;
                float initial=ParaFlight.Horizontal(goal-second.transform.position.ToGlobalPosition()).magnitude;
                float best=initial,progress=Time.time,started=Time.time;
                while(second.Combat.WalkingToCover)
                {
                    float left=ParaFlight.Horizontal(goal-second.transform.position.ToGlobalPosition()).magnitude;
                    if(left<best-.25f){progress=Time.time;best=left;}
                    Check(Time.time-progress<4f&&Time.time-started<5f+2f*initial/Mathf.Max(1f,Motorbikes.Speed(second)),
                        $"No progress to the second facade, {left:F2} m remaining");
                    await UniTask.Yield();
                }
                Check(ParaFlight.Horizontal(goal-second.transform.position.ToGlobalPosition()).magnitude<1.6f,
                    "The second squad abandoned its chosen approach");
                File.AppendAllText(report,$"PASS: the second squad finished a separate {initial:F1} m approach in {Time.time-started:F2} s.\n");
            }
            float approachStart=Time.time;
            await WaitFor(CityCombatChecks044.Monitor(second,"second",() => second.ShelterBuilding != null), "the second squad could not enter an available building");
            int entrants=Enumerable.Range(0,second.Members.Length).Count(i=>UrbanShelter.Inside(second,i));
            Check(entrants>0&&second.Vehicle!=null&&second.AliveCount==8,"No living occupants on the second approach");
            File.AppendAllText(report,$"PASS: {entrants}/8 now inside {second.ShelterBuilding.name} after {Time.time-approachStart:F2} s at the entrance.\n");
            await UrbanLossChecks.Collapse(second,report,true);
            await UniTask.Delay(120);
            Check(GroundMovement.SetDestination(second,back,true),"Couldn't issue move after destruction");
            await WalkerMissionChecks.ConfirmEvacuation(second,back,null,null);
            File.AppendAllText(report,$"PASS: all {second.AliveCount} survivors returned to the street after their shelter was destroyed.\n");

            var highGround = new Vector3(300f, 6000.1f, 300f);
            var industrial = IndirectChecks068.Spawn(standard, highGround, own);
            foreach (var type in new[] { BuildingType.FAC, BuildingType.DEP })
            {
                var definition = Encyclopedia.i.buildings.First(b => b.buildingType == type && b.unitPrefab != null);
                var site = highGround + (type == BuildingType.FAC ? Vector3.forward : Vector3.back) * 9f;
                Spawner.i.SpawnUnit(definition, site, Quaternion.identity, Vector3.zero, industrial.Vehicle, null);
            }
            await UniTask.Delay(4700);
            Check(industrial.SettledIdle && industrial.ShelterSlots == null, "a factory or depot was treated as urban shelter");
            File.AppendAllText(report, "PASS: native destruction evicted the occupants, and nearby native factories and depots did not attract idle squads.\n");
        }
        private static float Damage(Member member)
        {
            float before = member.Part.hitPoints;
            member.Part.TakeDamage(9f, 8f, .75f, 4f, 3f, PersistentID.None);
            return before - member.Part.hitPoints;
        }

        private static Unit windowShooter;
        private static Vector3 windowMuzzle;
        private static Transform observedBarrel;
        private static int windowShots;
        private static bool wrongOrigin;

        private static void ObserveBullet(BulletSim __instance, Transform __0)
        {
            // A second soldier can legitimately use a different aperture in the
            // same tick. Validate the selected barrel against its own room.
            if (__0 != observedBarrel || F.Get<Unit>(__instance, "owner") != windowShooter) return;
            windowShots++;
            wrongOrigin |= Vector3.Distance(__0.position, windowMuzzle) > .08f;
        }

        private static async UniTask CheckWindowShot(Squad squad, FactionHQ own, FactionHQ enemy, string report)
        {
            var windows = squad.ShelterWindows;
            Check(windows != null, "occupied stock facade has no validated firing window");
            var occupants=Enumerable.Range(0,squad.Members.Length).Where(i=>UrbanShelter.Inside(squad,i)).ToArray();
            Check(occupants.Select(windows.RoomFor).Distinct().Count()==occupants.Length,
                "Two occupants share one room");
            int index=occupants.First(i=>windows.RoomFor(i)<3&&windows.HasWindow(i)&&
                squad.Members[i].Weapon is Gun held&&held.info.blastDamage==0f);
            var member = squad.Members[index];
            var gun = (Gun)member.Weapon;
            var station = F.Get<WeaponStation[]>(member.Turret, "weaponStations")[0];
            var origin = windows.Muzzle(squad, index);
            var outward = squad.transform.TransformDirection(windows.Line.Outward);
            var expected=squad.transform.TransformPoint(windows.Line.Window(windows.RoomFor(index),squad.Members.Length));
            Check(Vector3.Distance(origin,expected+outward*.22f)<.035f,
                "The entry aperture drifted away from the occupied wall.");
            File.AppendAllText(report,$"PASS: {occupants.Length} unique rooms. Checked front aperture {windows.RoomFor(index)} on the actual facade.\n");
            Vector3 at = default;
            bool found = false;
            for (int distance = 10; distance <= 44 && !found; distance += 4)
            {
                var probe = origin + outward * distance;
                if (!WalkSurface.GroundNear(probe, squad.Vehicle, null, .04f, .3f, 3f, out var support) ||
                    !WalkSurface.Free(support, squad.Vehicle, null) ||
                    !ShotPath.Segment(origin, support + Vector3.up * .9f, squad.Vehicle, null)) continue;
                at = support;
                found = true;
            }
            Check(found, "no clear stock street in the firing window's arc");
            int rifle = Array.FindIndex(Catalog.Specs, spec => spec.Key == "RIFLE_SQUAD");
            var target = IndirectChecks068.Spawn(rifle, at, enemy);
            target.EditorHold = true;
            foreach (var other in target.Members.Skip(1)) other.Part.hitPoints = 0f;
            target.RefreshCasualties();
            var victim = target.Members[0];
            victim.Part.transform.position = at;
            MemberNavigation.Reseed(target, 0, at);
            Physics.SyncTransforms();
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.layer = PhysicsLayers.Statics;
            blocker.transform.position = (origin + victim.Hitbox.bounds.center) * .5f;
            blocker.transform.rotation = Quaternion.LookRotation(outward);
            blocker.transform.localScale = new Vector3(3f, 3f, .2f);
            Physics.SyncTransforms();

            windowShooter = squad.Vehicle;
            windowMuzzle = origin;
            observedBarrel = F.Get<Transform[]>(gun,"muzzles")[0];
            Check(observedBarrel!=null,"missing native rifle barrel");
            windowShots = 0;
            wrongOrigin = false;
            var patch = new Harmony("NOInfantry.WindowFixture");
            patch.Patch(AccessTools.Method(typeof(BulletSim), nameof(BulletSim.AddBullet)),
                prefix: new HarmonyMethod(typeof(UrbanShelterChecks716), nameof(ObserveBullet)));
            try
            {
                F.Set(gun, "timeUntilReload", 0f);
                F.Set(gun, "bulletsLoaded", 12);
                gun.ammo = 12;
                gun.Safety = false;
                station.AccountAmmo();

                IndirectChecks068.Observe(own, target.Vehicle);
                await UniTask.Delay(850);
                Check(windowShots == 0 && gun.GetAmmoLoaded() == 12, "window fire penetrated an intervening solid wall");
                Object.Destroy(blocker);
                squad.HoldFire = true;
                await UniTask.Delay(650);
                Check(windowShots == 0, "window fire ignored Hold Fire");

                squad.HoldFire = false;
                float health = victim.Part.hitPoints;
                float deadline = Time.time + 8f;
                while (Time.time < deadline && victim.Part.hitPoints >= health)
                {
                    IndirectChecks068.Observe(own, target.Vehicle);
                    await UniTask.Delay(50);
                }
                Check(windowShots > 0 && !wrongOrigin && victim.Part.hitPoints < health && gun.GetAmmoLoaded() < 12,
                    $"native window shot or damage missing. shots={windowShots}, ammo={gun.GetAmmoLoaded()}, HP={victim.Part.hitPoints:F1}, wrong origin={wrongOrigin}");
                File.AppendAllText(report, "PASS: autonomous native window fire used the firing aperture, depleted ammo, damaged a hostile and respected a solid obstruction and Hold Fire.\n");
            }
            finally
            {
                squad.HoldFire = true;
                CombatSafety.ReleaseTrigger(gun);
                windowShooter = null;
                observedBarrel = null;
                patch.UnpatchSelf();
                if (blocker != null) Object.Destroy(blocker);
            }
        }
    }
}
