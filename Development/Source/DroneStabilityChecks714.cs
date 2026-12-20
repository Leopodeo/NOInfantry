using System;
using System.IO;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class DroneStabilityChecks714
    {
        private static void Check(bool passed,string message)
        {
            if(!passed)throw new InvalidOperationException(message);
        }

        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            string report=Path.Combine(BepInEx.Paths.GameRootPath,"stability714.txt");
            File.WriteAllText(report,"Ibis pallet and native drone blast attribution.\n");
            await DroneChecks079.CheckInternalLaunch(player,own,y,"UtilityHelo1",ReconDroneRack.PalletMount,
                CargoBayOccupancy.Bays.Rear);
            File.AppendAllText(report,"PASS: Ibis rear bay released all 12 drones through its native cargo doors.\n");

            Vector3 at=new Vector3(120,y+320,420);
            var otherOwner=DroneContactChecks096.TestAircraft(enemy,at+Vector3.right*120f);
            var owner=Spawn(at+Vector3.forward*65f,enemy);
            var victim=Spawn(at,own);
            float hull=victim.cockpit.hitPoints;
            Check(DroneImpact.Native!=null&&owner.persistentID.TryGetUnit(out var unit)&&unit==owner&&
                otherOwner.persistentID.IsValid,"AGM-68 or native damage attribution unavailable.");
            Blast(victim,owner);
            await UniTask.Delay(250);
            Check(victim!=null&&!victim.disabled&&Mathf.Approximately(victim.cockpit.hitPoints,hull),
                $"Drone-owned AGM-68 damaged another drone. Initial hull {hull:F1}, current {(victim==null?0:victim.cockpit.hitPoints):F1}.");
            Blast(victim,otherOwner);
            await UniTask.Delay(250);
            Check(victim==null||victim.disabled||victim.cockpit.hitPoints<hull,
                "Control failed: identical non-drone-owned AGM-68 blast did not damage the drone.");
            File.AppendAllText(report,"PASS: drone-owned native AGM-68 blast spared a nearby drone. Aircraft-owned AGM-68 blast at the same offset damaged it.\n");
        }

        private static Aircraft Spawn(Vector3 at,FactionHQ faction)
        {
            var frame=ReconDroneAirframe.Spawn(at,0f,faction);
            Check(frame!=null&&frame.Aircraft!=null&&frame.Aircraft.persistentID.IsValid,
                "Could not spawn a native drone airframe for the blast check.");
            return frame.Aircraft;
        }

        private static void Blast(Aircraft victim,Aircraft owner)
        {
            Vector3 near=victim.cockpit.transform.position+Vector3.left*2f;
            var warhead=Spawner.i.SpawnMissile(DroneImpact.Native,near,Quaternion.identity,Vector3.zero,victim,owner);
            Check(warhead!=null,"Could not spawn native AGM-68 for the blast check.");
            Physics.SyncTransforms();
            warhead.Arm();
            AccessTools.Method(typeof(Missile),"Detonate").Invoke(warhead,new object[]{Vector3.up,true,false});
        }
    }
}
