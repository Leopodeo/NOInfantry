using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class CombatChecks
    {
        private static void Check(bool value,string message){if(!value)throw new Exception(message);}
        private static void Record(string value)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"combat-validation.txt"),value+"\n");Plugin.Log.LogInfo("COMBAT "+value);}
        // The isolated encyclopedia host has no mission economy. Exclude only
        // accounting on the fixture receiver. All actual game shots still use
        // native station, bullet simulation, health and collision handling.
        private static MissionStatsTracker fixtureStats;
        private static bool RealMission(MissionStatsTracker __instance)=>__instance!=fixtureStats;
        private static FactionHQ HQ(string name)
        {
            var go=new GameObject(name);
            go.SetActive(false);
            go.AddComponent<Mirage.NetworkIdentity>();
            var hq=go.AddComponent<FactionHQ>();
            hq.enabled=false;
            var supply=go.AddComponent<RearmMissionController>();
            supply.enabled=false;
            F.Set(hq,"RearmMissionController",supply);
            go.SetActive(true);
            return hq;
        }
        private static void Observe(FactionHQ hq,Squad target)
        {
            IndirectChecks068.Observe(hq,target.Vehicle);
            Check(hq.TryGetKnownPosition(target.Vehicle,out _),"Native target report was not registered.");
        }
        private static Squad Spawn(Vector3 position,string name,FactionHQ hq=null,int type=0)
        {
            var squad=Spawner.i.SpawnVehicle(Catalog.Definitions[type].unitPrefab,position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,name,1,true,null).GetComponent<Squad>();
            if(hq!=null)
            {
                var unit=squad.Vehicle;
                unit.HQ.Value=hq;
                UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
                NavigationPolicy.Hold(squad);
                // Keep the controlled stationary test geometry fixed between
                // the two comparisons. Native turret, gun, collision and HP
                // callbacks remain active independently of squad movement.
                squad.enabled=false;
            }
            foreach(var member in squad.Members)
            {
                member.Turret.enabled=false;member.Weapon.Safety=true;
                if(member.Secondary!=null){member.Secondary.Safety=true;if(member.SecondaryTurret!=null)member.SecondaryTurret.enabled=false;}
            }
            return squad;
        }
        private static async UniTask<int> Shoot(Squad shooter,Squad target,Member member,bool repaired,int rounds,int stopSurvivors=0)
        {
            InfantryAimPoints.Enabled=repaired;var gun=(Gun)member.Weapon;
            Observe((FactionHQ)shooter.Vehicle.HQ.Value,target);
            F.Set(member.Turret,"target",target.Vehicle);
            var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];var solver=F.Get<AimSolver>(member.Turret,"aimSolver");
            solver.SetTarget(shooter.Vehicle,target.Vehicle,muzzle,gun.info);
            var station=F.Get<WeaponStation[]>(member.Turret,"weaponStations")[0];station.AssessAmmo();gun.Safety=false;
            F.Set(gun,"lastFired",Time.timeSinceLevelLoad-10f);
            int before=gun.GetAmmoTotal();float until=Time.unscaledTime+12;
            while(before-gun.GetAmmoTotal()<rounds&&target.AliveCount>stopSurvivors&&Time.unscaledTime<until)
            {
                float range;var aim=solver.GetAimVector(out range);
                muzzle.rotation=Quaternion.LookRotation(aim);
                gun.Fire(shooter.Vehicle,target.Vehicle,Vector3.zero,station,target.Vehicle.transform.position.ToGlobalPosition());
                await UniTask.Yield();
            }
            gun.Safety=true;await UniTask.Delay(500);
            int fired=before-gun.GetAmmoTotal();Record((repaired?"Body":"Original root")+" aim: "+fired+" rounds, "+target.AliveCount+"/"+target.Members.Length+" survivors.");
            Check(fired>0,"Native gun never fired.");return target.Members.Length-target.AliveCount;
        }
        // Isolated offline host: --infantry-lifecycle-test --infantry-combat-test --infantry-hit-registration
        private static async UniTask HitRegistration()
        {
            var origin = new Vector3(250f, Mathf.Max(0, Datum.LocalSeaY) + 80f, 90f);
            var squad = Spawn(origin, "Infantry hit registration");
            await UniTask.Delay(100);
            squad.enabled = false;
            var m = squad.Members;
            Check(squad.Server && m.Length >= 6, "Expected six native server damageables.");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var offsets = new[] {
                    new Vector3(0, 0, 30), new Vector3(0, 0, 34),
                    new Vector3(-3, 0, 0), new Vector3(3, 0, 0),
                    new Vector3(0, 0, -12), new Vector3(0, 0, 40)
                };
                var upright = m[5].Hitbox.center;
                var width = m[5].Hitbox.radius;
                CombatProne.Apply(squad, 1 << 5);
                var heldYaw = m[5].Turret.transform.rotation;
                CombatProne.FaceCheckedDirection(m[5], Vector3.right);
                Check(Quaternion.Angle(heldYaw, m[5].Turret.transform.rotation) < .1f &&
                    Vector3.Dot(m[5].Part.transform.forward, Vector3.right) > .999f,
                    "Prone turn moved weapon twice or left body behind.");
                CombatProne.Apply(squad, 0);
                Check(m[5].Hitbox.center == upright && m[5].Hitbox.direction == 1 &&
                    m[5].Hitbox.radius == width, "Standing capsule failed to restore.");
                CombatProne.Apply(squad, (1 << 2) | (1 << 5));
                for (int i = 0; i < offsets.Length; i++)
                    m[i].Part.transform.SetPositionAndRotation(origin + offsets[i], Quaternion.identity);
                wall.transform.position = origin + new Vector3(1.5f, 1f, 0);
                wall.transform.localScale = new Vector3(.3f, 3f, 3f);
                Physics.SyncTransforms();

                var rifle = m[0].Weapon.info;
                var hmg = m[2].Weapon.info;
                Check(hmg.blastDamage == 0f, "Machine gun must remain non-explosive.");
                var first = m[0].Hitbox.bounds.center;
                DamageEffects.ArmorPenetrate(first - Vector3.right, Vector3.right * rifle.muzzleVelocity,
                    rifle.muzzleVelocity, rifle.pierceDamage, 0, PersistentID.None);
                float rifleHealth = m[0].Part.hitPoints;
                Check(Mathf.Abs(rifleHealth - 55f) < .1f, "Expected one direct rifle hit, remaining HP=" + rifleHealth);
                var prone = m[5].Hitbox;
                Check(prone.enabled && prone.direction == 2 && prone.radius == width, "Prone capsule changed width or was disabled.");
                DamageEffects.ArmorPenetrate(prone.bounds.center - Vector3.right, Vector3.right * rifle.muzzleVelocity,
                    rifle.muzzleVelocity, rifle.pierceDamage, 0, PersistentID.None);
                Check(Mathf.Abs(m[5].Part.hitPoints - rifleHealth) < .1f, "Prone rifle hit differed from standing hit.");
                DamageEffects.ArmorPenetrate(m[1].Hitbox.bounds.center - Vector3.right, Vector3.right * hmg.muzzleVelocity,
                    hmg.muzzleVelocity, hmg.pierceDamage, 0, PersistentID.None);
                Check(m[1].Part.hitPoints <= 0f && m[0].Part.hitPoints == rifleHealth,
                    "HMG centre hit failed or damaged a bystander.");
                DamageEffects.BlastFrag(1f, origin + Vector3.up * .01f, PersistentID.None, PersistentID.None);
                Check(m[2].Part.hitPoints <= 0f, "Ground-level explosion missed exposed prone capsule.");
                Check(m[3].Part.hitPoints == 100f, "Explosion passed through a solid wall.");
                Check(m[4].Part.hitPoints > 80f && m[4].Part.hitPoints < 90f,
                    "Single native blast falloff expected, remaining HP=" + m[4].Part.hitPoints);
                Check(Mathf.Abs(m[5].Part.hitPoints - rifleHealth) < .1f, "Explosion affected distant soldier.");
                DamageEffects.ArmorPenetrate(prone.bounds.center - Vector3.right, Vector3.right * hmg.muzzleVelocity,
                    hmg.muzzleVelocity, hmg.pierceDamage, 0, PersistentID.None);
                Check(m[5].Part.hitPoints <= 0f, "HMG centre hit on prone soldier failed.");
                DamageEffects.BlastFrag(1f, m[0].Hitbox.bounds.center, PersistentID.None, PersistentID.None);
                Check(m[0].Part.hitPoints <= 0f, "Explosion inside capsule failed.");
                Record("PASS: standing/prone rifle and HMG, pose restoration and yaw, no HMG splash, prone blast, wall, falloff, interior contact.");
            }
            finally
            {
                UnityEngine.Object.Destroy(wall);
                UnityEngine.Object.Destroy(squad.gameObject);
            }
        }

        internal static async UniTask Run()
        {
            if (Environment.GetCommandLineArgs().Contains("--infantry-hit-registration"))
            { await HitRegistration(); return; }
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"combat-validation.txt"),"Native AimSolver + native Gun/BulletSim damage fixture; controlled stationary aim, not a full mission AI engagement.\n");
            Check(Catalog.CargoMounts.Select((m,i)=>m.info.weaponIcon==ModelAssets.CargoFor(i)).All(v=>v),"Native loadout/HUD weapon info lost the infantry icon.");
            File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"infantry-cargo-icon.png"),ModelAssets.CargoIcon.texture.EncodeToPNG());
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Infantry combat fixture surface";
            for(int layer=0;layer<32;layer++)if((PhysicsLayers.StaticsMask&(1<<layer))!=0){floor.layer=layer;break;}
            float y=Mathf.Max(0,Datum.LocalSeaY)+10;floor.transform.position=new Vector3(0,y-.5f,0);floor.transform.localScale=new Vector3(300,1,300);Physics.SyncTransforms();
            var own=HQ("Combat fixture friendly");var enemy=HQ("Combat fixture opposing");
            own.missionStatsTracker=UnityEngine.Object.FindObjectsByType<MissionStatsTracker>(FindObjectsSortMode.None).FirstOrDefault(t=>t.IsServer);
            if(own.missionStatsTracker==null)
            {
                fixtureStats=own.gameObject.AddComponent<MissionStatsTracker>();
                fixtureStats.enabled=false;
                own.missionStatsTracker=fixtureStats;
                new HarmonyLib.Harmony("NOInfantry.OfflineAccounting").Patch(
                    HarmonyLib.AccessTools.Method(typeof(MissionStatsTracker),"MunitionCost"),
                    prefix:new HarmonyLib.HarmonyMethod(typeof(CombatChecks),nameof(RealMission)));
            }
            var shooter=Spawn(new Vector3(0,y+.2f,0),"Native rifle damage regression",own);var target=Spawn(new Vector3(0,y+.2f,30),"Native infantry damage target",enemy);
            Check(!InfantryAimPoints.KnownMemberPosition(null,target.Vehicle,out _,null),"Missing HQ granted a contact.");
            await UniTask.Delay(200);GroundMovement.Snap(shooter);GroundMovement.Snap(target);Physics.SyncTransforms();
            var rifleInfo=shooter.Members[0].Weapon.info;var mgInfo=shooter.Members[2].Weapon.info;
            Check(rifleInfo.muzzleVelocity==830&&rifleInfo.pierceDamage==18&&Mathf.Abs(rifleInfo.massPerRound-.024f)<.0001f,"7.62 native projectile profile was not applied.");
            Check(mgInfo.muzzleVelocity==890&&mgInfo.pierceDamage==62&&mgInfo.armorTierEffectiveness==1&&Mathf.Abs(mgInfo.massPerRound-.115f)<.0001f,"12.7 native projectile profile was not applied.");
            Record("Actual native profiles: rifle velocity="+rifleInfo.muzzleVelocity+", damage="+rifleInfo.pierceDamage+"; HMG velocity="+mgInfo.muzzleVelocity+", damage="+mgInfo.pierceDamage+", armor tier="+mgInfo.armorTierEffectiveness);
            // Preserve the reported original grid geometry for a stable before/after
            // reproduction, even after the normal catalogue formation is improved.
            for(int i=0;i<target.Members.Length;i++)target.Members[i].Part.transform.localPosition=new Vector3(i%2==0?-1.05f:1.05f,0,1.4f-(i/2)*1.6f);
            Physics.SyncTransforms();
            Record("Rifle inherited drag="+((Gun)shooter.Members[0].Weapon).info.dragCoef+", target member HP="+target.Members[0].Part.hitPoints+", collider layer="+target.Members[0].Hitbox.gameObject.layer+", native correctShots="+F.Get<bool>(F.Get<AimSolver>(shooter.Members[0].Turret,"aimSolver"),"correctShots"));
            try
            {
                int original=await Shoot(shooter,target,shooter.Members[0],false,20);
                Check(original==0,"Original centre-gap reproduction unexpectedly hit a member; inspect geometry before comparing.");
                int fixedHits=await Shoot(shooter,target,shooter.Members[0],true,20,3);
                Check(fixedHits>=3,"Repaired native rifle aim did not produce reliable close-range casualties.");
                Check(target.AliveCount>0,"Rifle fixture needs survivors to check dead-member retargeting.");
                int before=target.AliveCount;int deadIndex=Array.FindIndex(target.Members,m=>m.Part.hitPoints<=0);
                Check(deadIndex>=0&&!target.Members[deadIndex].Hitbox.enabled,"Casualty remained targetable/collidable.");
                var retarget=F.Get<AimSolver>(shooter.Members[0].Turret,"aimSolver");
                F.Set(retarget,"aimCorrection",Vector3.one*50);float retargetRange;retarget.GetAimVector(out retargetRange);
                Check(F.Get<Vector3>(retarget,"aimCorrection").sqrMagnitude<.001f,"A new living body inherited the dead member's shot correction.");
                Record("PASS: selecting a survivor within the same native unit clears the dead member's shot correction.");
                await Shoot(shooter,target,shooter.Members[2],true,20,before-1);
                Check(target.AliveCount<before,"MG failed to retarget survivors after rifle casualties.");
                Record("PASS: reproduced empty-root misses, native rifle body hits, dead-member exclusion and native MG survivor hits.");
                var tracked=Spawn(new Vector3(25,y+.2f,30),"Native turret tracking target",enemy);await UniTask.Delay(100);GroundMovement.Snap(tracked);
                Observe(own,tracked);
                var member=shooter.Members[1];var gun=(Gun)member.Weapon;var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];
                var station=F.Get<WeaponStation[]>(member.Turret,"weaponStations")[0];station.AssessAmmo();gun.Safety=false;
                F.Set(member.Turret,"currentWeaponStation",station);F.Set(member.Turret,"target",tracked.Vehicle);
                F.Get<AimSolver>(member.Turret,"aimSolver").SetTarget(shooter.Vehicle,tracked.Vehicle,muzzle,gun.info);
                int ammo=gun.GetAmmoTotal();float until=Time.unscaledTime+12;int locks=0;
                while(tracked.AliveCount==tracked.Members.Length&&Time.unscaledTime<until)
                {
                    // Exercise the actual native traverse/elevation and station firing path.
                    // Target assignment is controlled; faction discovery/full mission AI is not covered.
                    if((bool)HarmonyLib.AccessTools.Method(typeof(Turret),"AimTurret",new[]{typeof(WeaponStation)}).Invoke(member.Turret,new object[]{station}))
                    {locks++;station.Fire(shooter.Vehicle,tracked.Vehicle);}
                    await UniTask.WaitForFixedUpdate();
                }
                gun.Safety=true;
                Record("Native turret/station tracking: "+locks+" locked fixed ticks, "+(ammo-gun.GetAmmoTotal())+" rounds, "+tracked.AliveCount+" survivors.");
                Check(locks>0&&tracked.AliveCount<tracked.Members.Length,"Native turret/station firing did not damage a body target.");
                Record("PASS: native traverse/elevation and WeaponStation firing produced a casualty without rotating the muzzle in the fixture.");
                var mortar=Spawn(new Vector3(-60,y+.2f,0),"Mortar aim compatibility",own,5);
                Observe(own,tracked);
                await UniTask.Delay(100);var mortarMember=mortar.Members[0];var mortarGun=(Gun)mortarMember.Weapon;
                var mortarSolver=F.Get<AimSolver>(mortarMember.Turret,"aimSolver");
                mortarSolver.SetTarget(mortar.Vehicle,tracked.Vehicle,F.Get<Transform[]>(mortarGun,"muzzles")[0],mortarGun.info);
                float mortarRange;var arc=mortarSolver.GetAimVector(out mortarRange);
                // The live mortar searches from 25 degrees upward. Exercise
                // both its clear path and an actual obstruction requiring >45.
                Check(MortarTrajectory.Try(mortarGun,tracked.Vehicle,out _,out var clear)&&
                    Vector3.Angle(arc,clear)<.1f&&mortarRange>70&&arc.y>.4f,
                    "Open mortar solution mismatch: "+MortarTrajectory.Problem(mortarGun));
                Record("PASS open mortar: "+MortarTrajectory.Problem(mortarGun));
                var barrier=GameObject.CreatePrimitive(PrimitiveType.Cube);
                try
                {
                    var start=F.Get<Transform[]>(mortarGun,"muzzles")[0].position;
                    var end=tracked.Vehicle.transform.position;
                    barrier.layer=floor.layer;
                    barrier.transform.position=Vector3.Lerp(start,end,.5f)+Vector3.up*13;
                    barrier.transform.rotation=Quaternion.LookRotation(end-start);
                    barrier.transform.localScale=new Vector3(14,26,2);
                    Physics.SyncTransforms();MortarTrajectory.Reset();
                    arc=mortarSolver.GetAimVector(out mortarRange);
                    Check(MortarTrajectory.Try(mortarGun,tracked.Vehicle,out _,out var high)&&
                        Vector3.Angle(arc,high)<.1f&&arc.y>.7f&&mortarRange>70,
                        "Blocked mortar solution mismatch: "+MortarTrajectory.Problem(mortarGun));
                    Record("PASS obstructed mortar: "+MortarTrajectory.Problem(mortarGun));
                }
                finally{UnityEngine.Object.DestroyImmediate(barrier);MortarTrajectory.Reset();Physics.SyncTransforms();}
                // Force native observed-shot correction on, using actual bullets and
                // durable target parts so both comparisons keep the same body alive.
                var durable=Spawn(new Vector3(-35,y+.2f,35),"Observed-shot correction target",enemy);await UniTask.Delay(100);GroundMovement.Snap(durable);
                foreach(var soldier in durable.Members)soldier.Part.hitPoints=100000;
                var posture=shooter.Members[1];
                var postureSolver=F.Get<AimSolver>(posture.Turret,"aimSolver");
                Observe(own,durable);
                postureSolver.SetTarget(shooter.Vehicle,durable.Vehicle,F.Get<Transform[]>(posture.Weapon,"muzzles")[0],posture.Weapon.info);
                var standing=postureSolver.GetAimVector(out _);
                CombatProne.Apply(durable,63);Physics.SyncTransforms();
                var lowered=postureSolver.GetAimVector(out _);
                Check(lowered.y<standing.y-.003f,"Aiming stayed high after target went prone.");
                var initial=durable.Members.Sum(m=>m.Part.hitPoints);
                await Shoot(shooter,durable,posture,true,6);
                Check(durable.Members.Sum(m=>m.Part.hitPoints)<initial,"Native fire failed on prone target.");
                CombatProne.Apply(durable,0);Physics.SyncTransforms();
                Check(postureSolver.GetAimVector(out _).y>lowered.y+.003f,"Aiming stayed low after target stood up.");
                Record("PASS standing to prone, prone bullet hits, and standing again.");
                var sample=shooter.Members[3];var sampleGun=(Gun)sample.Weapon;var sampleMuzzle=F.Get<Transform[]>(sampleGun,"muzzles")[0];
                var sampleSolver=F.Get<AimSolver>(sample.Turret,"aimSolver");F.Set(sampleSolver,"correctShots",true);
                float hp=durable.Members.Sum(m=>m.Part.hitPoints);InfantryAimPoints.CorrectObserved=false;
                await Shoot(shooter,durable,sample,true,40);float oldDamage=hp-durable.Members.Sum(m=>m.Part.hitPoints);var oldCorrection=F.Get<Vector3>(sampleSolver,"aimCorrection");
                sampleSolver.SetTarget(shooter.Vehicle,null,sampleMuzzle,sampleGun.info);InfantryAimPoints.CorrectObserved=true;
                hp=durable.Members.Sum(m=>m.Part.hitPoints);
                await Shoot(shooter,durable,sample,true,40);float bodyDamage=hp-durable.Members.Sum(m=>m.Part.hitPoints);var bodyCorrection=F.Get<Vector3>(sampleSolver,"aimCorrection");
                Record("Observed-shot comparison: old root correction="+oldCorrection+", damage="+oldDamage+"; body correction="+bodyCorrection+", damage="+bodyDamage);
                Check(bodyDamage>0&&bodyCorrection.magnitude<.5f,"Observed-shot correction did not remain on the selected body.");
                Check(oldCorrection.magnitude>.5f&&bodyDamage>oldDamage,"Native root-based correction did not reproduce the accuracy regression.");
                Record("PASS: real native observed bullets correct toward the selected living body; sustained fire damage improves over root-based correction.");
            }
            finally{InfantryAimPoints.Enabled=true;InfantryAimPoints.CorrectObserved=true;}
        }
    }
}
