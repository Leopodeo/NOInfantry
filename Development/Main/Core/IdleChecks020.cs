using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Diagnostics;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class IdleChecks020
    {
        [Serializable] internal sealed class Sample
        {
            public string mode;public int squads,soldiers,frames;public float seconds,framesPerSecond;
            public double groundMsPerSecond,nativeGunMsPerSecond,nativeTurretMsPerSecond;
            public long fullSteps,maintenanceSteps,skippedSteps,gunCalls,turretCalls;public int suspendedGuns;
        }
        [Serializable] sealed class Report {public string scope;public Sample[] samples;}
        static readonly HashSet<Gun> guns=new HashSet<Gun>();static readonly HashSet<Turret> turrets=new HashSet<Turret>();
        static long gunTicks,turretTicks,gunCalls,turretCalls;
        static void GunBefore(Gun __instance,out long __state){__state=IdleMaintenance.Measure&&guns.Contains(__instance)?Stopwatch.GetTimestamp():0;if(__state!=0)gunCalls++;}
        static void GunAfter(long __state){if(__state!=0)gunTicks+=Stopwatch.GetTimestamp()-__state;}
        static void TurretBefore(Turret __instance,out long __state){__state=IdleMaintenance.Measure&&turrets.Contains(__instance)?Stopwatch.GetTimestamp():0;if(__state!=0)turretCalls++;}
        static void TurretAfter(long __state){if(__state!=0)turretTicks+=Stopwatch.GetTimestamp()-__state;}
        static void Check(bool b,string m){if(!b)throw new Exception(m);}
        static void Record(string m){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"idle020.txt"),m+"\n");Plugin.Log.LogInfo("IDLE020 "+m);}
        static FactionHQ HQ(string name){var go=new GameObject(name);go.SetActive(false);go.AddComponent<Mirage.NetworkIdentity>();var h=go.AddComponent<FactionHQ>();h.enabled=false;go.SetActive(true);return h;}
        static async UniTask<Sample> Measure(List<Squad> list,bool optimized,int sequence)
        {
            Plugin.IdleMaintenanceBudget.Value=optimized;Plugin.OffscreenAnimationBudget.Value=optimized;
            foreach(var s in list)CombatIdleBudget.Tick(s);await UniTask.Delay(1800);
            IdleMaintenance.ResetCounters();gunTicks=turretTicks=gunCalls=turretCalls=0;
            float began=Time.realtimeSinceStartup;int frame=Time.frameCount;IdleMaintenance.Measure=true;
            while(Time.realtimeSinceStartup-began<6f)await UniTask.Yield();
            IdleMaintenance.Measure=false;float elapsed=Time.realtimeSinceStartup-began;
            var sample=new Sample{mode=(optimized?"optimized":"previous-cadence")+sequence,squads=list.Count,soldiers=list.Sum(s=>s.AliveCount),seconds=elapsed,frames=Time.frameCount-frame,fullSteps=IdleMaintenance.FullSteps,maintenanceSteps=IdleMaintenance.QuietSteps,skippedSteps=IdleMaintenance.SkippedSteps,gunCalls=gunCalls,turretCalls=turretCalls,groundMsPerSecond=IdleMaintenance.CpuTicks*1000.0/Stopwatch.Frequency/elapsed,nativeGunMsPerSecond=gunTicks*1000.0/Stopwatch.Frequency/elapsed,nativeTurretMsPerSecond=turretTicks*1000.0/Stopwatch.Frequency/elapsed,suspendedGuns=list.Sum(s=>s.Members.Count(m=>CombatIdleBudget.Suspended(m.Weapon))+s.Members.Count(m=>CombatIdleBudget.Suspended(m.Secondary)))};
            sample.framesPerSecond=sample.frames/elapsed;
            Record(JsonUtility.ToJson(sample));return sample;
        }
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"idle020.txt"),"Controlled103-squad A/B cadence stress test, not the friend's mission or universal FPS benchmark. All settings changed only in disposable copy.\n");
            Plugin.IdleCombatBudget.Value=true;Plugin.NavigationDiagnostics.Value=false;Plugin.DiagnosticRecorder.Value=false;Plugin.IdleMaintenanceInterval.Value=.5f;Plugin.AnimationDistance.Value=200;
            var platform=GameObject.CreatePrimitive(PrimitiveType.Cube);platform.layer=PhysicsLayers.Statics;platform.transform.position=new Vector3(130,499.5f,130);platform.transform.localScale=new Vector3(4000,1,4000);Physics.SyncTransforms();
            var own=HQ("103-squad friendly HQ");var list=new List<Squad>();
            for(int i=0;i<103;i++)
            {
                int type=i<84?6:i<94?4:i<99?5:8;
                var s=Spawner.i.SpawnVehicle(Catalog.Definitions[type].unitPrefab,new Vector3((i%11)*24,500.15f,(i/11)*24).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Idle test "+i,1,true,null).GetComponent<Squad>();s.Vehicle.HQ.Value=own;list.Add(s);
                NavigationPolicy.SetSquad(s,false);if(s.Spec.Key=="CSAR_SF")SFRescue.Set(s,false);
                if(i%8==0)await UniTask.Yield();
            }
            var oldCamera=Camera.main;if(oldCamera!=null)oldCamera.tag="Untagged";
            var cameraObject=new GameObject("Idle comparison main camera");cameraObject.tag="MainCamera";var camera=cameraObject.AddComponent<Camera>();camera.transform.position=new Vector3(130,505,110);camera.transform.rotation=Quaternion.LookRotation(Vector3.up,Vector3.forward);camera.farClipPlane=10000;
            await UniTask.Delay(6000);Check(list.All(s=>s.Initialized&&s.Mode==SquadMode.Ground&&!s.HasDestination),"Stress squads failed to settle");
            // Encyclopedia suppresses native weapon activation; explicitly load/enable
            // the same real Guns for both phases, with trigger released and safety on.
            foreach(var s in list)foreach(var m in s.Members)foreach(var w in new[]{m.Weapon,m.Secondary}){var g=w as Gun;if(g==null)continue;g.LoadFirstMag();g.enabled=true;g.Safety=true;F.Set(g,"lastFired",Time.timeSinceLevelLoad-10f);F.Set(g,"timeUntilReload",0f);CombatSafety.ReleaseTrigger(g);}
            foreach(var s in list.Take(1).Concat(list.Skip(94).Take(1)))foreach(var m in s.Members.Take(2)){var g=m.Weapon as Gun;Record("Gun initial "+m.Role+" active="+g.gameObject.activeInHierarchy+" enabled="+g.enabled+" loaded="+g.GetAmmoLoaded()+" last="+F.Get<float>(g,"lastFired")+" reload="+F.Get<float>(g,"timeUntilReload"));}
            QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
            foreach(var s in list)foreach(var m in s.Members){if(m.Weapon is Gun)guns.Add((Gun)m.Weapon);if(m.Secondary is Gun)guns.Add((Gun)m.Secondary);turrets.Add(m.Turret);if(m.SecondaryTurret!=null)turrets.Add(m.SecondaryTurret);}
            var harmony=new Harmony("NOInfantry.Idle020Fixture");
            harmony.Patch(AccessTools.Method(typeof(Gun),"FixedUpdate"),new HarmonyMethod(typeof(IdleChecks020),nameof(GunBefore)),new HarmonyMethod(typeof(IdleChecks020),nameof(GunAfter)));
            harmony.Patch(AccessTools.Method(typeof(Turret),"FixedUpdate"),new HarmonyMethod(typeof(IdleChecks020),nameof(TurretBefore)),new HarmonyMethod(typeof(IdleChecks020),nameof(TurretAfter)));
            var results=new List<Sample>();try{results.Add(await Measure(list,false,1));results.Add(await Measure(list,true,1));results.Add(await Measure(list,false,2));results.Add(await Measure(list,true,2));}finally{IdleMaintenance.Measure=false;harmony.UnpatchSelf();}
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"idle020.json"),JsonUtility.ToJson(new Report{scope="Controlled native-host Encyclopedia103-squad ABAB; same DLL, new budgets disabled/enabled. Instrumented component CPU and local frame throughput, not ordinary mission/remote/stream FPS.",samples=results.ToArray()},true));
            double before=results.Where(s=>s.mode.StartsWith("previous")).Average(s=>(s.fullSteps+s.maintenanceSteps)/s.seconds),after=results.Where(s=>s.mode.StartsWith("optimized")).Average(s=>(s.fullSteps+s.maintenanceSteps)/s.seconds);
            Check(after<before*.15,"Idle maintenance did not reduce heavy physics work by85percent");Check(results.Where(s=>s.mode.StartsWith("optimized")).All(s=>s.suspendedGuns>600&&s.gunCalls<1000),"Loaded idle guns kept expensive native updates");
            Check(list.All(s=>s.AliveCount==s.Members.Length&&s.Mode==SquadMode.Ground),"Idle budget altered survivors or modes");Record("PASS103squads/"+list.Sum(s=>s.AliveCount)+" living soldiers; heavy idle steps reduced="+(100*(1-after/before)).ToString("F1")+"percent; snapshots above are controlled cost, not player mission FPS.");

            var ordered=list[0];Check(IdleMaintenance.Quiet(ordered),"Ordered test squad not initially asleep");Check(GroundMovement.SetDestination(ordered,(ordered.transform.position+Vector3.right*12).ToGlobalPosition(),true),"Manual order refused");Check(!CombatIdleBudget.Sleeping(ordered)&&ordered.Members[0].Weapon.enabled&&IdleMaintenance.ShouldRun(ordered),"Manual move did not wake weapons/work immediately");
            float until=Time.time+10;while(ordered.HasDestination&&Time.time<until)await UniTask.Yield();Check(!ordered.HasDestination,"Budgeted squad failed actual movement after waking");Record("PASS sleeping squad woke immediately for map move and physically reached destination.");
            var hit=list[1];Check(CombatIdleBudget.Sleeping(hit),"Damage test squad not asleep");hit.Members[0].Part.TakeDamage(2,0,1,0,0,PersistentID.None);Check(!CombatIdleBudget.Sleeping(hit)&&hit.Members[0].Weapon.enabled,"Damage did not wake immediately");Record("PASS native part damage wakes idle guns without waiting for maintenance timer.");
            var reloading=list[2];CombatIdleBudget.WakeNow(reloading);var gun=(Gun)reloading.Members[3].Weapon;F.Set(gun,"bulletsLoaded",0);F.Set(gun,"timeUntilReload",0f);F.Set(gun,"magazines",2);gun.ammo=60;float wait=Time.time+8;
            while(gun.GetAmmoLoaded()==0&&Time.time<wait)await UniTask.Yield();Check(gun.GetAmmoLoaded()>0,"Native reload stalled under idle budget");Record("PASS native reload completed while no enemies present.");
            var enemy=HQ("Wake test enemy HQ");var def=Encyclopedia.i.vehicles.First(d=>d.unitName.Contains("Linebreaker"));var target=Spawner.i.SpawnVehicle(def.unitPrefab,new Vector3(0,500.15f,3500).ToGlobalPosition(),Quaternion.identity,Vector3.zero,enemy,"Range-only wake fixture",1,true,null);target.enabled=false;target.rb.isKinematic=true;target.HQ.Value=enemy;UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
            var rifle=Spawner.i.SpawnVehicle(Catalog.Definitions[0].unitPrefab,new Vector3(0,500.15f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Rifle range policy",1,true,null).GetComponent<Squad>();NavigationPolicy.SetSquad(rifle,false);await UniTask.Delay(200);var report=new TrackingInfo(target);own.trackingDatabase[target.persistentID]=report;report.UpdateInfo(target.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;NativeContacts.Reset();
            Check(!CombatIdleBudget.NearEnemy(rifle),"Rifle-only squad woke at global mortar range");target.transform.position=new Vector3(0,500.15f,200);report.UpdateInfo(target.transform.position.ToGlobalPosition());NativeContacts.Reset();Check(CombatIdleBudget.NearEnemy(rifle),"Nearby reported hostile did not wake rifle range policy");
            foreach(var s in list)foreach(var m in s.Members){m.Weapon.Safety=true;if(m.Secondary!=null)m.Secondary.Safety=true;}
            Record("PASS wake range uses actual weapons and contact type; rifle team ignores3.5km ground target and detects200m reported target. GSR remains enabled.");
        }
    }
}
