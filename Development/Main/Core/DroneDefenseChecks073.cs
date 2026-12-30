using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class DroneDefenseChecks073
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"defense073.txt");
        private static void Check(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException(message);
        }
        private static void Record(string line)=>File.AppendAllText(Report,line+"\n");

        private static DroneFlight Launch(Vector3 at,FactionHQ faction,Vector3 direction)
        {
            var carrier=DroneContactChecks096.TestAircraft(faction,at-Vector3.right*70f);
            Check(ReconDrones.Launch(carrier,at,faction,out var reason,releasedVelocity:direction*55f,
                releaseHeading:Quaternion.LookRotation(direction).eulerAngles.y,tubeDirection:direction),reason);
            return ReconDrones.For(faction).OrderByDescending(d=>d.Id).First();
        }

        internal static async UniTask Run(FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Report,"Native drone air-defense checks.\n");
            var at=new Vector3(-500,y+240,-750);
            var shooter=DroneContactChecks096.TestAircraft(enemy,at-Vector3.forward*680);
            var infrared=Encyclopedia.i.missiles.First(d=>d.unitPrefab!=null&&d.unitPrefab.GetComponent<IRSeeker>()!=null);
            var crossing=Launch(at,own,Vector3.right);
            var drone=crossing.Airframe.Aircraft;
            var weapon=infrared.unitPrefab.GetComponent<Missile>().GetWeaponInfo();
            await UniTask.Delay(1800);
            var aim=new AimSolver();
            aim.SetTarget(shooter,drone,shooter.transform,weapon);
            var aimVector=(Vector3)AccessTools.Method(typeof(AimSolver),"GetAimVector").Invoke(aim,new object[]{0f});
            var direct=drone.GlobalPosition()-shooter.GlobalPosition();
            var lead=Vector3.Dot(aimVector-direct,crossing.Velocity.normalized);
            Check(lead>2f,$"Native aim lead={lead:F2}; speed={drone.speed:F1}; travel={crossing.Velocity}; " +
                $"weapon velocity={DroneWeaponVelocity.Read(drone.rb)}; definition={infrared.jsonKey}; muzzle limit={weapon.GetMaxSpeed()}; missile={weapon.missile}.");
            Check(drone.HasIRSignature(),"No native infrared signature was registered.");
            var missile=Spawner.i.SpawnMissile(infrared,shooter.transform.position,Quaternion.LookRotation(aimVector),
                aimVector.normalized*235f,drone,shooter);
            Check(missile!=null&&F.Get<IRSource>(missile.GetComponent<IRSeeker>(),"IRTarget")!=null,
                "The native IR seeker failed to acquire the drone.");
            var until=Time.time+12f;
            while(drone!=null&&!drone.disabled&&Time.time<until)await UniTask.Yield();
            Check(drone==null||drone.disabled,$"Native {infrared.unitName} failed to destroy the crossing drone; shot disabled={missile==null||missile.disabled}.");
            Record($"PASS: native fire-control lead, IR acquisition and shoot-down in flight by {infrared.unitName}.");

            var blast=Launch(at+Vector3.right*350f,own,Vector3.right).Airframe.Aircraft;
            var near=blast.transform.position+Vector3.left*2f;
            var radar=Encyclopedia.i.missiles.First(d=>d.unitPrefab!=null&&d.unitPrefab.GetComponent<ARHSeeker>()!=null);
            var shell=Spawner.i.SpawnMissile(radar,near,Quaternion.identity,Vector3.zero,blast,shooter);
            Physics.SyncTransforms();
            AccessTools.Method(typeof(Missile),"Arm").Invoke(shell,null);
            AccessTools.Method(typeof(Missile),"Detonate").Invoke(shell,new object[]{Vector3.up,true,false});
            until=Time.time+2f;
            while(blast!=null&&!blast.disabled&&Time.time<until)await UniTask.Yield();
            Check(blast==null||blast.disabled,$"A nearby native {radar.unitName} detonation did not destroy the hull.");
            Record($"PASS: native {radar.unitName} airburst off the hull destroyed a drone through blast/fragment damage.");

            var definition=Encyclopedia.i.vehicles.First(d=>d.jsonKey=="CRAMTrailer1");
            var batteryAt=new Vector3(650,y+1f,200);
            var battery=Spawner.i.SpawnVehicle(definition.unitPrefab,batteryAt.ToGlobalPosition(),Quaternion.identity,
                Vector3.zero,enemy,"Drone C-RAM fixture",1,true,null);
            var station=battery.GetComponentsInChildren<Turret>(true).SelectMany(t=>F.Get<WeaponStation[]>(t,"weaponStations"))
                .First(s=>s.WeaponInfo.gun);
            var inbound=Launch(batteryAt+new Vector3(140,95,550),own,Vector3.back);
            var target=inbound.Airframe.Aircraft;
            var initialAmmo=station.Ammo;
            until=Time.time+15f;
            while(target!=null&&!target.disabled&&Time.time<until)
                await UniTask.Yield();
            Check(station.Ammo<initialAmmo,$"{definition.unitName} never fired. Native contact={target!=null&&NativeContacts.KnownEnemy(enemy,target)}.");
            Check(target==null||target.disabled,$"{definition.unitName} fired {initialAmmo-station.Ammo} rounds without destroying the drone.");
            Record($"PASS: native {definition.unitName} acquired and destroyed an inbound drone with its own detection, gun and fire control.");

            var tracked=Launch(at+Vector3.forward*2150f,own,Vector3.right);
            var radarTarget=tracked.Airframe.Aircraft;
            await UniTask.Delay(1700);
            IndirectChecks068.Observe(enemy,radarTarget);
            aim.SetTarget(shooter,radarTarget,shooter.transform,radar.unitPrefab.GetComponent<Missile>().GetWeaponInfo());
            var radarAim=(Vector3)AccessTools.Method(typeof(AimSolver),"GetAimVector").Invoke(aim,new object[]{0f});
            var radarShot=Spawner.i.SpawnMissile(radar,shooter.transform.position,Quaternion.LookRotation(radarAim),
                radarAim.normalized*260f,radarTarget,shooter);
            var seeker=radarShot.GetComponent<ARHSeeker>();
            bool locked=false;
            until=Time.time+20f;
            float nextReport=0f;
            while(radarTarget!=null&&!radarTarget.disabled&&Time.time<until&&radarShot!=null&&!radarShot.disabled)
            {
                locked|=F.Get<bool>(seeker,"radarLockEstablished")||F.Get<bool>(seeker,"achievedLock");
                if(Time.time>=nextReport)
                {
                    IndirectChecks068.Observe(enemy,radarTarget);
                    nextReport=Time.time+.4f;
                }
                await UniTask.Yield();
            }
            Check(locked&&(radarTarget==null||radarTarget.disabled),
                $"Native {radar.unitName} terminal check: lock={locked}, target down={radarTarget==null||radarTarget.disabled}.");
            Record($"PASS: native {radar.unitName} transitioned to radar lock and intercepted a reported drone in flight.");
        }
    }
}
