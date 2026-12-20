using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class LightRpgChecks022
    {
        private static string ReportPath=>Path.Combine(BepInEx.Paths.GameRootPath,"light022.txt");
        private static void Check(bool condition,string text){if(!condition)throw new InvalidOperationException(text);}
        private static void Record(string text)
        {
            File.AppendAllText(ReportPath,text+Environment.NewLine);
            Plugin.Log.LogInfo("LIGHT RPG "+text);
        }
        private static bool SkipEscalation()=>false;

        private static FactionHQ HQ(string name)
        {
            var root=new GameObject(name);
            root.SetActive(false);
            root.AddComponent<Mirage.NetworkIdentity>();
            var hq=root.AddComponent<FactionHQ>();
            hq.enabled=false;
            root.SetActive(true);
            return hq;
        }

        private static void Observe(FactionHQ own,Unit target)
        {
            UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
            var report=new TrackingInfo(target);
            report.UpdateInfo(target.transform.position.ToGlobalPosition());
            report.lastSpottedTime=Time.timeSinceLevelLoad;
            own.trackingDatabase[target.persistentID]=report;
        }

        internal static async UniTask Run()
        {
            File.WriteAllText(ReportPath,"Native launcher, contact and pose fixture."+Environment.NewLine);
            var harmony=new Harmony("NOInfantry.LightRpgFixture");
            harmony.Patch(AccessTools.Method(typeof(FactionHQ),"CheckEscalation"),
                prefix:new HarmonyMethod(typeof(LightRpgChecks022),nameof(SkipEscalation)));
            bool debug=Plugin.RocketFireDebug.Value;
            try
            {
                float y=Mathf.Max(550f,Datum.LocalSeaY+550f);
                var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);
                var floorRenderer=ground.GetComponent<Renderer>();
                var floorShader=Shader.Find("Universal Render Pipeline/Unlit");
                if (floorShader!=null)
                {
                    floorRenderer.material=new Material(floorShader);
                    floorRenderer.material.SetColor("_BaseColor",new Color(.26f,.29f,.23f));
                }
                else floorRenderer.enabled=false;
                ground.layer=PhysicsLayers.Statics;
                ground.transform.position=new Vector3(0,y-.25f,0);
                ground.transform.localScale=new Vector3(300,.5f,300);
                Physics.SyncTransforms();
                var own=HQ("RPG fixture friendly HQ");
                var enemy=HQ("RPG fixture hostile HQ");
                var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[10].unitPrefab,new Vector3(0,y+.12f,-30).ToGlobalPosition(),
                    Quaternion.identity,Vector3.zero,null,"Light RPG squad",1,true,null);
                unit.HQ.Value=own;
                UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
                var squad=unit.GetComponent<Squad>();
                await UniTask.Delay(220);
                NavigationPolicy.Hold(squad);
                squad.enabled=false;
                // The new grenadier shares this squad but is not the weapon
                // under test. Keep it from destroying the RPG's target first.
                ShortAT.Restore(squad.Members.Single(m=>m.Role==Role.Grenadier).Secondary,0);
                var member=squad.Members.Single(m=>m.Role==Role.AntiTank);
                var launcher=(Gun)member.Secondary;
                Check(InfantryProjectiles.IsLightRocket(launcher.info) &&
                    F.Get<MissileDefinition>(launcher,"guidedProjectile")==InfantryProjectiles.LightRocket &&
                    InfantryProjectiles.LightRocket.mass<InfantryProjectiles.Rocket.mass,
                    "Paratrooper launcher did not receive a distinct lightweight round.");
                member.Turret.enabled=false;
                member.SecondaryTurret.enabled=false;
                foreach(var camera in Camera.allCameras.Where(c=>c.CompareTag("MainCamera")))camera.tag="Untagged";
                var observer=new GameObject("Light RPG pose camera").AddComponent<Camera>();
                observer.tag="MainCamera";
                observer.transform.position=member.Part.transform.position+new Vector3(3,1.9f,4);
                observer.transform.LookAt(member.Part.transform.position+Vector3.up);
                var prefab=Encyclopedia.i.buildings.First(d=>d.name=="Emplacement1_MANPADS");
                var building=Spawner.i.SpawnUnit(prefab,new Vector3(0,y+.05f,52),Quaternion.identity,Vector3.zero,unit,null);
                building.HQ.Value=enemy;
                foreach(var t in building.GetComponentsInChildren<Turret>(true))t.enabled=false;
                Check(building is Building && !LauncherLoadout.Appropriate(member,building),"An unreported building was accepted.");
                Observe(own,building);
                NativeContacts.Reset();
                F.Set(member.SecondaryTurret,"target",building);
                var muzzle=F.Get<Transform[]>(launcher,"muzzles")[0];
                muzzle.rotation=Quaternion.LookRotation(RocketFireControl.TargetPoint(building)-muzzle.position);
                MortarFireControl.EstimatedTargetVelocity(building);
                await UniTask.Delay(160);
                bool eligible=LauncherLoadout.Appropriate(member,building);
                bool clear=LauncherLoadout.Clear(squad,member,building);
                Record("Building observation: reported="+NativeContacts.KnownEnemy(own,building)+", eligible="+eligible+
                    ", clear="+clear+", ammo="+launcher.GetAmmoTotal()+", current="+(member.SecondaryTurret.GetTarget()==building));
                Check(eligible && clear && squad.CanFire(launcher),
                    "Reported, visible building was refused without an armed ground contact.");
                await UniTask.Delay(420);
                var view=member.Part.transform.Find("Blueprinter soldier visual");
                var visual=view==null ? null : view.transform.Find("NOInfantryLauncher_LightRPG(Clone)");
                var animation=view==null ? null : view.GetComponentInChildren<Animation>();
                Check(visual!=null && animation!=null && animation.IsPlaying("Shoulder") &&
                    !animation.IsPlaying("CombatCrouch"),"Light RPG did not use its standing shoulder pose.");
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                var bones=view.GetComponentsInChildren<Transform>();
                var rifle=bones.First(t=>t.name=="ButtStock");
                var sling=bones.First(t=>t.name=="Sling");
                var shoulder=bones.First(t=>t.name=="ShoulderPocket");
                var rest=visual.Find("ShoulderRest");
                Check(Vector3.Distance(rest.position,shoulder.position)<.11f &&
                    Vector3.Angle(visual.forward,muzzle.forward)<.1f,"Launcher failed to sit on the shoulder and align to native aim.");
                Check(Vector3.Distance(rifle.position,sling.position)<.04f,
                    "Rifle did not move to the sling during launcher aim.");
                foreach (string side in new[]{"L","R"})
                {
                    float gap=Vector3.Distance(bones.First(t=>t.name=="Palm_"+side).position,visual.Find("Grip_"+side).position);
                    Check(gap<.06f,"Launcher "+side+" palm missed its grip by "+gap);
                }
                Record("PASS: launcher contacts shoulder, rifle reaches sling, and both palms reach launcher grips.");
                AnimationChecks.CheckSkinBinding(member,bones.First(t=>t.name=="Weapon"));
                var mesh=visual.GetComponentInChildren<MeshFilter>();
                var size=mesh.sharedMesh.bounds.size;
                int longAxis=size.x>size.y ? (size.x>size.z ? 0 : 2) : (size.y>size.z ? 1 : 2);
                var shaft=Vector3.zero;
                shaft[longAxis]=1;
                Check(Mathf.Abs(Vector3.Dot(mesh.transform.TransformDirection(shaft),muzzle.forward))>.995f,
                    "Imported launcher tube does not point along the native firing direction.");
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                await AnimationChecks.Capture(member,"visual-light-rpg-022.png",new Vector3(2.85f,1.51f,.42f));
                await AnimationChecks.Capture(member,"visual-launcher-front-022.png",new Vector3(1.2f,1.55f,2.65f));

                var armored=Encyclopedia.i.vehicles.First(d=>d.unitName.IndexOf("Linebreaker",StringComparison.OrdinalIgnoreCase)>=0);
                var vehicle=Spawner.i.SpawnVehicle(armored.unitPrefab,new Vector3(35,y+.1f,31).ToGlobalPosition(),
                    Quaternion.identity,Vector3.zero,null,"Nearby armed contact",1,true,null);
                vehicle.HQ.Value=enemy;
                vehicle.enabled=false;
                vehicle.rb.isKinematic=true;
                foreach (var turret in vehicle.GetComponentsInChildren<Turret>(true))turret.enabled=false;
                Observe(own,vehicle);
                Check(!squad.CanFire(launcher),"A newly reported armed vehicle did not stop a building shot.");
                NativeContacts.Reset();
                Check(!LauncherLoadout.Appropriate(member,building) && LauncherLoadout.Appropriate(member,vehicle),
                    "Target assessment did not prioritize a reported armed vehicle.");
                await UniTask.Delay(650);
                var appearance=member.Part.GetComponent<SoldierAppearance>();
                var pose=F.Get<WeaponAimPose>(appearance,"weaponPose");
                Check(pose.LauncherRaised,"The stationary RPG operator did not hold the launcher ready.");
                F.Set(member.Turret,"target",building);
                await UniTask.Delay(330);
                Record("Return to sling: pose="+F.Get<string>(appearance,"current")+
                    ", raised="+pose.LauncherRaised+", distance="+Vector3.Distance(visual.position,muzzle.position));
                Check(!pose.LauncherRaised && F.Get<string>(appearance,"current")!="Shoulder" &&
                    Vector3.Distance(visual.position,muzzle.position)>.20f,
                    "Launcher did not return to its sling when the primary rifle became active.");
                F.Set(member.Turret,"target",null);
                own.trackingDatabase.Remove(vehicle.persistentID);
                NativeContacts.Reset();
                Check(squad.CanFire(launcher),"Building fallback did not resume after the armed contact was removed.");
                Record("PASS: distinct native light round, reported-building fallback, fresh pre-fire armed-vehicle veto, and rifle/shoulder switches with correct muzzle alignment.");
                var primary=(Gun)member.Weapon;
                F.Set(primary,"bulletsLoaded",0);
                F.Set(primary,"magazines",0);
                primary.ammo=0;
                squad.enabled=true;
                member.SecondaryTurret.enabled=true;
                CombatIdleBudget.WakeNow(squad);
                Plugin.RocketFireDebug.Value=true;
                int rounds=launcher.GetAmmoTotal();
                float deadline=Time.time+8f;
                Missile emitted=null;
                while (Time.time<deadline && emitted==null)
                {
                    var report=own.trackingDatabase[building.persistentID];
                    report.UpdateInfo(building.transform.position.ToGlobalPosition());
                    report.lastSpottedTime=Time.timeSinceLevelLoad;
                    RocketFireControl.Tick(squad);
                    emitted=UnityEngine.Object.FindObjectsOfType<Missile>().FirstOrDefault(m=>m.definition==InfantryProjectiles.LightRocket);
                    await UniTask.Yield();
                }
                launcher.Safety=true;
                Record("Shot observation: ammo="+rounds+" -> "+launcher.GetAmmoTotal()+", projectile="+(emitted!=null));
                Check(launcher.GetAmmoTotal()<rounds && emitted!=null,
                    "Allowed building shot did not emit the distinct native light projectile.");
                Record("PASS: native Gun fired its own light projectile at the reported building and consumed finite ammunition.");
            }
            finally { Plugin.RocketFireDebug.Value=debug; harmony.UnpatchSelf(); }
        }
    }
}
