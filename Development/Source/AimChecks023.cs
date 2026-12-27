using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Controlled offline scene. Sample the live rig at prescribed native barrel
    // angles, then exercise the gun itself. No firing permissions are bypassed.
    internal static class AimChecks023
    {
        private static string Log => Path.Combine(BepInEx.Paths.GameRootPath,"aim-validation.txt");
        private static void Note(string line){File.AppendAllText(Log,line+"\n");Plugin.Log.LogInfo("AIM023 "+line);}
        private static void Check(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}

        internal static async UniTask Run()
        {
            File.WriteAllText(Log,"Controlled bore/pose test plus native discharge. No live target tracking.\n");
            Check(Physics.Raycast(new Vector3(100,5000,0),Vector3.down,out var floor,10000,
                PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask),"No test terrain.");
            int type=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[type].unitPrefab,(floor.point+Vector3.up*.2f).ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,null,"Aim validation",1,true,null);
            var team=unit.GetComponent<Squad>();
            team.Initialize();
            NavigationPolicy.Hold(team);
            foreach(var member in team.Members)
            {
                member.Turret.enabled=false;
                member.Weapon.Safety=true;
                if(member.SecondaryTurret!=null)member.SecondaryTurret.enabled=false;
            }
            await UniTask.Delay(300);
            var rifleman=team.Members.First(m=>m.Role==Role.Rifle&&m.Weapon is Gun);
            var specialist=team.Members.First(m=>m.Role==Role.AntiTank&&m.Secondary is Gun);
            await Probe(rifleman,false);
            await Probe(specialist,true);

            var gun=(Gun)rifleman.Weapon;
            var station=F.Get<WeaponStation[]>(rifleman.Turret,"weaponStations")[0];
            var native=F.Get<Transform[]>(gun,"muzzles")[0];
            station.AssessAmmo();
            F.Set(rifleman.Turret,"target",null);
            int before=gun.GetAmmoTotal();
            Check(before>0&&team.CanFire(gun),"Native rifle not ready.");
            gun.Safety=false;
            float until=Time.realtimeSinceStartup+3;
            try
            {
                while(Time.realtimeSinceStartup<until&&gun.GetAmmoTotal()==before)
                {
                    native.rotation=Quaternion.Euler(-20f,0f,0f);
                    gun.Fire(unit,null,Vector3.zero,station,default);
                    await UniTask.Yield();
                }
            }
            finally{gun.Safety=true;}
            Check(gun.GetAmmoTotal()<before,"No native round expended.");
            Note($"PASS native rifle consumed ammo {before} -> {gun.GetAmmoTotal()}.");
        }

        private static async UniTask Probe(Member member,bool switchTest)
        {
            var stage=new GameObject("Aim validation rig");
            stage.transform.position=new Vector3(0,20,0);
            var model=SoldierAppearance.CreateVisual(member.Role,stage.transform);
            Check(model!=null,"Missing "+member.Role+" bundle.");
            var animation=model.GetComponentInChildren<Animation>();
            animation.cullingType=AnimationCullingType.AlwaysAnimate;
            var rig=model.GetComponentsInChildren<Transform>(true);
            Transform Bone(string name)=>rig.First(t=>t.name==name);
            var pose=new WeaponAimPose(model,member);
            var muzzle=F.Get<Transform[]>(member.Weapon,"muzzles")[0];
            var initial=muzzle.localRotation;
            void Sample(string clip,float phase,bool secondary,float speed)
            {
                animation.Stop();
                Check(animation.Play(clip),"Missing "+clip);
                animation[clip].speed=0;
                animation[clip].normalizedTime=phase;
                animation.Sample();
                pose.Apply(!secondary,secondary,false,false,false,0,secondary,speed,0);
            }
            void Primary(string clip,float degrees,float speed)
            {
                muzzle.rotation=Quaternion.Euler(-degrees,12,0);
                var previous=muzzle.position;
                var forward=muzzle.forward;
                float bore=0,gap=0,stock=0;
                for(int i=1;i<=5;i++)
                {
                    Sample(clip,i/6f,false,speed);
                    bore=Mathf.Max(bore,Vector3.Angle(Bone("MuzzleVisual").position-Bone("BoreRear").position,forward));
                    stock=Mathf.Max(stock,Vector3.Distance(Bone("ShoulderPocket").position,Bone("ButtStock").position));
                    foreach(var side in new[]{"L","R"})gap=Mathf.Max(gap,Vector3.Distance(Bone("Palm_"+side).position,Bone("Grip_"+side).position));
                    Check(muzzle.position==previous&&muzzle.forward==forward,"Presentation moved native muzzle.");
                }
                Note($"{member.Role} {clip} elevation {degrees:F1} bore {bore:F3} deg stock {stock:F4} m grip {gap:F4} m");
                Check(bore<.5f&&stock<.025f&&gap<.06f,"Bore or grip mismatch: "+member.Role+" "+clip);
            }
            try
            {
                Primary("Aim",22,0);
                Check(!pose.CanCrouch(),"Steep aim permitted crouch.");
                if(!switchTest)
                {
                    Primary("CombatCrouch",4,0);
                    Check(pose.CanCrouch(),"Low angle incorrectly rejected.");
                    Primary("Prone",3,0);
                    Primary("Walk",2,1.4f);
                    Primary("Run",2,4f);
                    return;
                }
                var launcher=F.Get<GameObject>(pose,"launcher");
                var tube=F.Get<Transform[]>(member.Secondary,"muzzles")[0];
                Check(launcher!=null,"Missing secondary launcher.");
                foreach(bool up in new[]{true,false})
                {
                    float deadline=Time.realtimeSinceStartup+3;
                    do
                    {
                        await UniTask.NextFrame(PlayerLoopTiming.LastPreLateUpdate);
                        Sample(up?"Shoulder":"Aim",.4f,up,0);
                    }while(!pose.AtLauncherRest(up)&&Time.realtimeSinceStartup<deadline);
                    Check(pose.AtLauncherRest(up),"Weapon switch timed out.");
                    if(up)
                    {
                        float angle=Vector3.Angle(launcher.transform.forward,tube.forward);
                        float gap=Vector3.Distance(Bone("ButtStock").position,Bone("Sling").position);
                        Note($"Launcher bore {angle:F3} deg, rifle sling gap {gap:F4} m");
                        Check(angle<.5f&&gap<.025f,"Launcher bore or sling mismatch.");
                    }
                    else Primary("Aim",0,0);
                }
                Note("PASS rifle to launcher and back.");
            }
            finally{muzzle.localRotation=initial;UnityEngine.Object.Destroy(stage);}
        }
    }
}
