using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class CombatChecks045
    {
        private static Gun activeGun;private static int shots;private static Squad victim;
        private static bool OnlyProbe(Gun __instance)=>__instance==activeGun;
        private static void Count(Gun __instance){if(__instance==activeGun)shots++;}
        private static void Hit(Unit __instance,Unit __0,WeaponInfo __3){if(victim!=null&&__0==victim.Vehicle)Record("Native hit owner="+__instance.persistentID.Id+" info="+__3.weaponName+" pierce="+__3.pierceDamage);}
        private static void Damaged(UnitPart __instance){if(victim!=null&&__instance.parentUnit==victim.Vehicle)Record("Hit part="+__instance.name+" remaining="+__instance.hitPoints);}
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"combat045.txt"),text+"\n");Plugin.Log.LogInfo("COMBAT045 "+text);}
        private static Squad Spawn(int index,Vector3 at,FactionHQ hq)
        {
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Combat045",1,true,null);unit.HQ.Value=hq;
            UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);var s=unit.GetComponent<Squad>();s.Initialize();NavigationPolicy.Hold(s);
            var gsr=s.GetComponent<ReconGSR>();if(gsr!=null)gsr.enabled=false;
            foreach(var detector in s.GetComponentsInChildren<TargetDetector>(true))detector.enabled=false;
            foreach(var m in s.Members){m.Turret.enabled=false;m.Weapon.Safety=true;if(m.Secondary!=null){m.SecondaryTurret.enabled=false;m.Secondary.Safety=true;}}
            return s;
        }
        private static void Observe(FactionHQ own,Unit target)
        {var report=new TrackingInfo(target);report.UpdateInfo(target.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;own.trackingDatabase[target.persistentID]=report;NativeContacts.Reset();}
        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            own.missionStatsTracker=UnityEngine.Object.FindObjectsOfType<MissionStatsTracker>().FirstOrDefault(t=>t.IsServer);Check(own.missionStatsTracker!=null,"Native mission statistics service missing");
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"combat045.txt"),"Actual native world: passenger-owned physics isolation, precision bullets/ammo and optical scope.\n");
            var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Tarantula"));var loadout=new Loadout();int fresh=0;
            foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets){var mount=fresh<2&&set.weaponOptions.Contains(Catalog.CargoMounts[6])?Catalog.CargoMounts[6]:null;loadout.WeaponSlots().Add(mount);if(mount!=null)fresh++;}
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),new Vector3(0,y+100,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Dense cabin physics045",1,1);carrier.HQ.Value=own;
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);await UniTask.Delay(180);
            try{carrier.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            foreach(var part in carrier.GetAllParts())if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
            // A dynamic native airframe must not be frozen by passenger cleanup.
            carrier.enabled=false;foreach(var aero in carrier.GetComponentsInChildren<AeroPart>(true))aero.enabled=false;
            carrier.rb.isKinematic=false;carrier.rb.useGravity=false;carrier.rb.velocity=Vector3.zero;carrier.rb.angularVelocity=Vector3.zero;
            float mass=carrier.cockpit.GetMass();var carried=Spawn(6,carrier.transform.position,own);carried.SetMode(SquadMode.Carried,carrier.persistentID.Id,16);
            var dense=new System.Collections.Generic.List<Squad>{carried};
            for(int i=1;i<4;i++){var s=Spawn(6,carrier.transform.position,own);s.SetMode(SquadMode.Carried,carrier.persistentID.Id,16+i*8);dense.Add(s);}
            var extra=new GameObject("Late passenger rigidbody");extra.transform.SetParent(carried.Members[0].Part.transform,false);var shape=extra.AddComponent<BoxCollider>();var body=extra.AddComponent<Rigidbody>();body.mass=3;var joint=extra.AddComponent<FixedJoint>();joint.connectedBody=carrier.rb;
            var guard=carried.GetComponent<CabinPhysics>();AccessTools.Method(typeof(CabinPhysics),"Ensure").Invoke(guard,new object[]{true});
            Check(carried.GetComponentsInChildren<Rigidbody>(true).All(r=>r.isKinematic&&!r.detectCollisions&&!r.useGravity)&&carried.GetComponentsInChildren<Collider>(true).All(c=>!c.enabled),"Embarked hierarchy still owns live physics");
            Check(joint.connectedBody==null&&!carrier.rb.isKinematic&&carrier.rb.detectCollisions,"Isolation froze carrier or retained a force-transmitting joint");
            Check(Transport.Fresh(carrier).Length==2&&Transport.Fresh(carrier).All(c=>c.GetComponent<CabinPhysics>()!=null),"Fresh native infantry cargo lacks passive physics guard");
            foreach(var member in carried.Members)Check(member.Part.hitPoints>0,"Physics guard changed passenger health");
            Transport.UpdateMasses();float loaded=carrier.cockpit.GetMass();for(int i=0;i<5;i++)Transport.UpdateMasses();
            Record("Passenger mass baseline="+mass+" loaded="+loaded+" repeated="+carrier.cockpit.GetMass());Check(Mathf.Abs(loaded-mass-32*95)<.1f&&Mathf.Abs(carrier.cockpit.GetMass()-loaded)<.1f,"Passenger mass removed or repeatedly accumulated");
            float hullHP=carrier.GetAllParts().Sum(p=>Mathf.Max(0,p.hitPoints));await UniTask.Delay(2500);
            Check(dense.All(s=>s.GetComponentsInChildren<Rigidbody>(true).All(r=>r.isKinematic&&!r.detectCollisions))&&carrier.GetAllParts().Sum(p=>Mathf.Max(0,p.hitPoints))==hullHP&&carrier.rb.angularVelocity.magnitude<.02f,"Dense passive cabin generated physics or damaged its carrier");
            Record("PASS48 passengers:16 fresh+32 recovered, full hierarchy passive over fixed-step dwell, dynamic cockpit angular speed="+carrier.rb.angularVelocity.magnitude);
            carried.SetMode(SquadMode.Deploying,carrier.persistentID.Id,16);Dismount.Visibility(carried.Members[0],true);carried.Members[0].Hitbox.enabled=true;
            AccessTools.Method(typeof(CabinPhysics),"Ensure").Invoke(guard,new object[]{true});
            Check(carried.Members[0].Hitbox.enabled&&carried.Vehicle.rb.detectCollisions&&body.isKinematic&&joint.connectedBody==null,"Transition lost outside hitboxes or reactivated a passenger body/link");
            carried.SetMode(SquadMode.Ground,0,0);Check(carried.Members.All(m=>m.Hitbox.enabled),"Ground deployment did not restore living hitboxes");
            Check(!carrier.rb.isKinematic,"Transport mode changes froze real aircraft");
            Record("PASS fresh cargo and recovered hierarchy passive; late RB/collider/joint isolated; dynamic Tarantula remains dynamic; native passenger mass retained once; transition hitboxes and ground vulnerability restored.");
            UnityEngine.Object.Destroy(extra);carrier.rb.isKinematic=true;foreach(var s in dense)s.enabled=false;
            // Explicit crash handling still creates independent dynamic handles
            // after the cabin guard releases its owned hierarchy.
            CrashEjection.EjectAll(carrier,"combat045 regression");
            Check(dense.Skip(1).All(s=>s.Mode==SquadMode.Ejected&&CrashEjection.Active(s)),"Passive cabin blocked native crash ejection");
            Check(UnityEngine.Object.FindObjectsOfType<Rigidbody>().Count(b=>b.name.StartsWith("NO Infantry ejected passenger")&&!b.isKinematic&&b.useGravity)>=24,"Crash handles lost independent gravity/physics");
            foreach(var s in dense.Skip(1)){CrashEjection.Clean(s);UnityEngine.Object.Destroy(s.gameObject);}
            Record("PASS carried isolation releases for crash ejection;24 independent dynamic passenger handles retain gravity.");
            var marksman=Catalog.Definitions[6].unitPrefab.GetComponent<Squad>().Members.First(m=>m.Role==Role.Sniper);
            Check(marksman.Weapon.info.shortName=="7.62 DMR"&&marksman.Weapon.info.targetRequirements.maxRange==1400&&F.Get<int>(marksman.Weapon,"magazineCapacity")==20,"Embedded marksman did not receive distinct primary profile");
            var sniper=Spawn(9,new Vector3(-250,y+.1f,0),own);
            foreach(var old in Camera.allCameras.Where(c=>c.CompareTag("MainCamera")))old.tag="Untagged";
            var camera=new GameObject("Combat045 close inspection").AddComponent<Camera>();camera.tag="MainCamera";camera.transform.position=sniper.Members[1].Part.transform.position+new Vector3(3,2,4);camera.transform.LookAt(sniper.Members[1].Part.transform.position+Vector3.up);
            await UniTask.Delay(1800);
            var spotter=sniper.Members.Single(m=>m.Role==Role.Recon);var appearance=spotter.Part.GetComponent<SoldierAppearance>();
            Check(F.Get<SpottingScopePose>(appearance,"spotterPose")?.Active==true,"Stationary spotter did not deploy actual telescope visual");
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            var pose=F.Get<SpottingScopePose>(appearance,"spotterPose");var palms=F.Get<Transform[]>(pose,"palms");var root=F.Get<Transform>(pose,"root");
            for(int i=0;i<2;i++){float gap=Vector3.Distance(palms[i].position,root.TransformPoint(new Vector3(i==0?-.005f:.12f,1.52f,i==0?.45f:.37f)));Record("Scope grip"+i+" gap="+gap);Check(gap<.08f,"Stationary scope hand not aligned");}
            await AnimationChecks.Capture(spotter,"spotter045.png",new Vector3(2.5f,1.8f,1.6f));
            GroundMovement.SetDestination(sniper,new Vector3(-235,y+.1f,0).ToGlobalPosition(),true);await UniTask.Delay(200);
            Check(!F.Get<SpottingScopePose>(appearance,"spotterPose").Active,"Spotter carried deployed tripod while moving");NavigationPolicy.Hold(sniper);
            Record("PASS embedded1400m/20-round7.62 DMR versus dedicated2700m.50; scope deployed with stationary hands/rifle sling and packed on movement.");
            var isolate=new Harmony("NOInfantry.Combat045Fixture");isolate.Patch(AccessTools.Method(typeof(Gun),"FixedUpdate"),prefix:new HarmonyMethod(typeof(CombatChecks045),nameof(OnlyProbe)));isolate.Patch(AccessTools.Method(typeof(Gun),"SpawnBullet"),postfix:new HarmonyMethod(typeof(CombatChecks045),nameof(Count)));isolate.Patch(AccessTools.Method(typeof(Unit),"RegisterHit"),prefix:new HarmonyMethod(typeof(CombatChecks045),nameof(Hit)));
            isolate.Patch(AccessTools.Method(typeof(UnitPart),"ApplyDamage"),postfix:new HarmonyMethod(typeof(CombatChecks045),nameof(Damaged)));
            foreach(bool moving in new[]{false,true})
            {
                var target=Spawn(9,new Vector3(-250,y+.1f,300),enemy);victim=target;target.enabled=false;foreach(var m in target.Members.Take(target.Members.Length-1))m.Part.hitPoints=0;target.RefreshCasualties();
                var survivor=target.Members.Last();Check(target.AliveCount==1&&survivor.Hitbox.enabled,"Surviving infantry target invalid");
                await UniTask.Delay(250);Check(target.AliveCount==1&&!target.Vehicle.disabled,"Surviving spotter died before native shot");Observe(own,target.Vehicle);
                if(moving){target.enabled=true;GroundMovement.SetDestination(target,new Vector3(-180,y+.1f,300).ToGlobalPosition(),true);await UniTask.Delay(900);}else target.enabled=false;
                var member=sniper.Members.Single(m=>m.Role==Role.Sniper);var gun=(Gun)member.Weapon;sniper.enabled=false;foreach(var m in sniper.Members){m.Turret.enabled=false;m.Weapon.enabled=false;}
                F.Set(member.Turret,"target",target.Vehicle);var solver=F.Get<AimSolver>(member.Turret,"aimSolver");var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];var station=F.Get<WeaponStation[]>(member.Turret,"weaponStations")[0];solver.SetTarget(sniper.Vehicle,target.Vehicle,muzzle,gun.info);
                var aim=solver.GetAimVector(out _);muzzle.rotation=Quaternion.LookRotation(aim);if(moving)Record("Moving member velocity="+InfantryAimPoints.TargetVelocity(target.Vehicle.rb,solver));
                activeGun=gun;shots=0;int ammo=SquadSupply.GunAmmo(gun);Record("Before fire loaded="+gun.GetAmmoLoaded()+" reserves="+F.Get<int>(gun,"magazines")+" hp="+survivor.Part.hitPoints+" CanFire="+sniper.CanFire(gun));gun.enabled=true;gun.Safety=false;F.Set(gun,"lastFired",Time.timeSinceLevelLoad-10f);gun.Fire(sniper.Vehicle,target.Vehicle,Vector3.zero,station,target.transform.position.ToGlobalPosition());
                float until=Time.time+4;while(Time.time<until&&survivor.Part.hitPoints>0)await UniTask.Yield();
                gun.Safety=true;CombatSafety.ReleaseTrigger(gun);target.RefreshCasualties();int used=ammo-SquadSupply.GunAmmo(gun);
                Record("Heavy native shot moving="+moving+" shots="+shots+" consumed="+used+" survivors="+target.AliveCount+" base_pierce="+gun.info.pierceDamage);
                Check(target.AliveCount==0&&used==1&&shots==1,"One actual native precision round did not kill exposed surviving infantry with finite ammo");Check(gun.info.pierceDamage==72f,"Infantry shot mutated ordinary vehicle/aircraft damage profile");
                UnityEngine.Object.Destroy(target.gameObject);await UniTask.Delay(3200);
            }
            isolate.UnpatchSelf();activeGun=null;victim=null;
            var armorTarget=Spawner.i.SpawnVehicle(Encyclopedia.i.vehicles.First(d=>d.unitName.Contains("Linebreaker")).unitPrefab,new Vector3(-450,y+.1f,300).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Armor gate045",1,true,null);armorTarget.HQ.Value=enemy;
            foreach(var part in armorTarget.GetAllParts())F.Set(part,"armorProperties",new ArmorProperties{pierceArmor=400,pierceTolerance=100,blastArmor=10000,blastTolerance=100});
            var standard=Catalog.Definitions[6].unitPrefab.GetComponent<Squad>();var rifle=standard.Members.First(m=>m.Role==Role.Rifle).Weapon;var guided=standard.Members.First(m=>m.Role==Role.GuidedAntiTank).Secondary;
            Check(!BuildingDamage.CanDamage(rifle,armorTarget)&&BuildingDamage.CanDamage(guided,armorTarget),"Armor gate rejects valid AT or permits immune rifle target");
            var knownSolver=F.Get<AimSolver>(sniper.Members.First(m=>m.Role==Role.Sniper).Turret,"aimSolver");
            armorTarget.rb.velocity=Vector3.zero;Check(InfantryAimPoints.TargetVelocity(armorTarget.rb,knownSolver)==Vector3.zero,"Infantry body velocity leaked into subsequent native vehicle target");
            Record("PASS live native-part armor gate rejects immune rifle fire and retains suitable native AT145; aircraft/missiles use existing policy.");
            Record("PASS single native heavy precision rounds killed stationary and moving surviving members; exact one-round inventory, native travel/terrain and unchanged ordinary profile.");
        }
    }
}
