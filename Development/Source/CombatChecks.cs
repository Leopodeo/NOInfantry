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
        private static Squad Spawn(Vector3 position,string name)
        {
            var squad=Spawner.i.SpawnVehicle(Catalog.Definitions[0].unitPrefab,position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,name,1,true,null).GetComponent<Squad>();
            foreach(var member in squad.Members){member.Turret.enabled=false;member.Weapon.Safety=true;}
            return squad;
        }
        private static async UniTask<int> Shoot(Squad shooter,Squad target,Member member,bool repaired,int rounds,int stopSurvivors=0)
        {
            InfantryAimPoints.Enabled=repaired;var gun=(Gun)member.Weapon;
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
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"combat-validation.txt"),"Native AimSolver + native Gun/BulletSim damage fixture; controlled stationary aim, not a full mission AI engagement.\n");
            Check(Catalog.CargoMounts.Select((m,i)=>m.info.weaponIcon==ModelAssets.CargoFor(i)).All(v=>v),"Native loadout/HUD weapon info lost the infantry icon.");
            File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"infantry-cargo-icon.png"),ModelAssets.CargoIcon.texture.EncodeToPNG());
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Infantry combat fixture surface";
            for(int layer=0;layer<32;layer++)if((PhysicsLayers.StaticsMask&(1<<layer))!=0){floor.layer=layer;break;}
            float y=Mathf.Max(0,Datum.LocalSeaY)+10;floor.transform.position=new Vector3(0,y-.5f,0);floor.transform.localScale=new Vector3(300,1,300);Physics.SyncTransforms();
            var shooter=Spawn(new Vector3(0,y+.2f,0),"Native rifle damage regression");var target=Spawn(new Vector3(0,y+.2f,30),"Native infantry damage target");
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
                await Shoot(shooter,target,shooter.Members[2],true,20);
                Check(target.AliveCount<before,"MG failed to retarget survivors after rifle casualties.");
                Record("PASS: reproduced empty-root misses, native rifle body hits, dead-member exclusion and native MG survivor hits.");
                var tracked=Spawn(new Vector3(25,y+.2f,30),"Native turret tracking target");await UniTask.Delay(100);GroundMovement.Snap(tracked);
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
                var mortar=Spawner.i.SpawnVehicle(Catalog.Definitions[5].unitPrefab,new Vector3(-60,y+.2f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Mortar aim compatibility",1,true,null).GetComponent<Squad>();
                await UniTask.Delay(100);var mortarMember=mortar.Members[0];var mortarGun=(Gun)mortarMember.Weapon;
                var mortarSolver=F.Get<AimSolver>(mortarMember.Turret,"aimSolver");
                mortarSolver.SetTarget(mortar.Vehicle,tracked.Vehicle,F.Get<Transform[]>(mortarGun,"muzzles")[0],mortarGun.info);
                float mortarRange;var arc=mortarSolver.GetAimVector(out mortarRange);
                Check(arc.y>.7f&&mortarRange>70,"Body targeting disturbed the separate native mortar high-arc patch.");
                Record("PASS: existing mortar high arc remains active with body-targeting patch installed.");
                // Force native observed-shot correction on, using actual bullets and
                // durable target parts so both comparisons keep the same body alive.
                var durable=Spawn(new Vector3(-35,y+.2f,35),"Observed-shot correction target");await UniTask.Delay(100);GroundMovement.Snap(durable);
                foreach(var soldier in durable.Members)soldier.Part.hitPoints=100000;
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
