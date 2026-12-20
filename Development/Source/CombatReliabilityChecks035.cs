using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class CombatReliabilityChecks035
    {
        private static bool firing;private static Gun probe;private static Squad victim;private static int shots,hits;
        private static bool SkipEscalation()=>false;
        private static bool Isolate(Gun __instance)=>firing&&__instance==probe;
        private static void Hit(Unit __instance,Unit __0,WeaponInfo __3){if(victim!=null&&__0==victim.Vehicle){hits++;Record("Native hit from #"+__instance.persistentID.Id+" with "+__3.weaponName);}}
        private static void Disabled(Unit __instance){if(victim!=null&&__instance==victim.Vehicle)Record("Native target squad disabled.");}
        private static void Count(Gun __instance){if(__instance==probe)shots++;}
        private static void Check(bool value,string message){if(!value)throw new Exception(message);}
        private static void Record(string message){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"combat035.txt"),message+"\n");}
        private static FactionHQ HQ(string name)
        {var go=new GameObject(name);go.SetActive(false);go.AddComponent<Mirage.NetworkIdentity>();var hq=go.AddComponent<FactionHQ>();hq.enabled=false;go.SetActive(true);return hq;}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"combat035.txt"),"Native bullet travel, finite ammo and surviving spotter; controlled offline host.\n");
            var patch=new Harmony("NOInfantry.Combat035Fixture");
            patch.Patch(AccessTools.Method(typeof(FactionHQ),"CheckEscalation"),prefix:new HarmonyMethod(typeof(CombatReliabilityChecks035),nameof(SkipEscalation)));
            patch.Patch(AccessTools.Method(typeof(Gun),"SpawnBullet"),postfix:new HarmonyMethod(typeof(CombatReliabilityChecks035),nameof(Count)));
            patch.Patch(AccessTools.Method(typeof(Gun),"Fire"),prefix:new HarmonyMethod(typeof(CombatReliabilityChecks035),nameof(Isolate)));
            patch.Patch(AccessTools.Method(typeof(Gun),"FixedUpdate"),prefix:new HarmonyMethod(typeof(CombatReliabilityChecks035),nameof(Isolate)));
            patch.Patch(AccessTools.Method(typeof(Unit),"RegisterHit"),prefix:new HarmonyMethod(typeof(CombatReliabilityChecks035),nameof(Hit)));
            patch.Patch(AccessTools.Method(typeof(Unit),"DisableUnit"),prefix:new HarmonyMethod(typeof(CombatReliabilityChecks035),nameof(Disabled)));
            try
            {
                var own=HQ("Combat035 friendly");var enemy=HQ("Combat035 enemy");
                var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.layer=PhysicsLayers.Statics;
                floor.transform.position=new Vector3(0,599.75f,150);floor.transform.localScale=new Vector3(400,.5f,900);Physics.SyncTransforms();
                var shooter=Spawner.i.SpawnVehicle(Catalog.Definitions[9].unitPrefab,new Vector3(0,600.1f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Sniper035",1,true,null).GetComponent<Squad>();
                var target=Spawner.i.SpawnVehicle(Catalog.Definitions[9].unitPrefab,new Vector3(0,600.1f,300).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Spotter035",1,true,null).GetComponent<Squad>();
                victim=target;shooter.Vehicle.HQ.Value=own;target.Vehicle.HQ.Value=enemy;
                UnitRegistry.persistentUnitLookup[target.Vehicle.persistentID]=new PersistentUnit(target.Vehicle,target.Vehicle.persistentID);
                var report=new TrackingInfo(target.Vehicle);own.trackingDatabase[target.Vehicle.persistentID]=report;
                foreach(var s in new[]{shooter,target})
                {NavigationPolicy.Hold(s);foreach(var m in s.Members){m.Turret.enabled=false;m.Weapon.Safety=true;if(m.Secondary!=null)m.Secondary.Safety=true;}}
                await UniTask.Delay(300);
                shooter.enabled=target.enabled=false;
                foreach(var s in new[]{shooter,target})foreach(var m in s.Members){m.Turret.enabled=false;m.Weapon.enabled=false;}
                var member=shooter.Members.First(m=>m.Role==Role.Sniper);probe=(Gun)member.Weapon;
                foreach(var g in shooter.GetComponentsInChildren<Gun>(true))Record("GUN id="+g.GetInstanceID()+" owner="+g.attachedUnit.persistentID.Id+" path="+g.transform.parent.name+" info="+g.info.name+" probe="+(g==probe));
                Check(probe.info.targetRequirements.maxRange==2700f,"Sniper range is not 2700m");
                target.Members[0].Part.hitPoints=0;target.RefreshCasualties();await UniTask.Delay(250);
                Check(target.AliveCount==1&&!target.Vehicle.disabled&&target.Members[1].Hitbox.enabled,"Killing the shooter invalidated the surviving spotter");
                Record("PASS surviving spotter remains exposed, targetable and collider-enabled after shooter casualty.");
                F.Set(member.Turret,"target",target.Vehicle);probe.Safety=false;
                var solver=F.Get<AimSolver>(member.Turret,"aimSolver");
                var station=F.Get<WeaponStation[]>(member.Turret,"weaponStations")[0];
                Record("STATION guns="+string.Join(",",station.Weapons.Select(w=>w.GetInstanceID()+"/"+w.info.name+"/"+(w==probe))));
                var muzzle=F.Get<Transform[]>(probe,"muzzles")[0];solver.SetTarget(shooter.Vehicle,target.Vehicle,muzzle,probe.info);
                Check(InfantryAccuracy.Spread(member,target.Vehicle,.0006f)==0f,"Sniper infantry spread is not zero");
                var selected=InfantryAimPoints.TargetPosition(target.Vehicle,solver).ToLocalPosition();
                Check(Vector3.Distance(selected,target.Members[1].Hitbox.bounds.center)<.3f,"Native aim did not switch to the living spotter");
                float deadline=Time.unscaledTime+8f;int ammo=probe.GetAmmoLoaded()+F.Get<int>(probe,"magazines")*F.Get<int>(probe,"magazineCapacity");shots=hits=0;firing=true;probe.enabled=true;
                while(Time.unscaledTime<deadline&&target.AliveCount>0)
                {
                    report.lastSpottedTime=Time.timeSinceLevelLoad;
                    var aim=solver.GetAimVector(out float distance);
                    if(aim.sqrMagnitude>.001f){muzzle.rotation=Quaternion.LookRotation(aim);probe.Fire(shooter.Vehicle,target.Vehicle,Vector3.zero,station,target.transform.position.ToGlobalPosition());}
                    await UniTask.Yield();
                }
                probe.Safety=true;CombatSafety.ReleaseTrigger(probe);target.RefreshCasualties();
                int remaining=probe.GetAmmoLoaded()+F.Get<int>(probe,"magazines")*F.Get<int>(probe,"magazineCapacity");
                Record("Native shot callbacks="+shots+", hits="+hits+", actual inventory="+ammo+" -> "+remaining+", survivors="+target.AliveCount);
                Check(target.AliveCount==0&&hits>0,"Native sniper bullets did not kill the surviving spotter");
                Record("PASS native .50 bullets kill the surviving spotter at 300m; no direct scripted hit or damage. Exact shot count and finite ammo are unverified in this Encyclopedia fixture.");
                var hmg=Catalog.Definitions[6].unitPrefab.GetComponent<Squad>().Members.First(m=>m.Role==Role.MachineGun).Weapon;
                Check(hmg.info.blastDamage==0&&F.Get<MissileDefinition>(hmg,"guidedProjectile")==null,"HMG has explosive ammunition");
                Record("PASS 12.7 HMG uses native nonguided bullets with zero blast damage.");
                UnityEngine.Object.Destroy(floor);
            }
            finally{firing=false;probe=null;victim=null;patch.UnpatchSelf();}
        }
    }
}
