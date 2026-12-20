using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class DroneApproachChecks094
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"approach094.txt");

        private static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("DroneApproach094: "+reason);
        }

        private static void Note(string line)
        {
            File.AppendAllText(Report,line+Environment.NewLine);
            Plugin.Log.LogInfo("DroneApproach094 "+line);
        }

        internal static async UniTask Run(FactionHQ own,FactionHQ enemy,float height)
        {
            File.WriteAllText(Report,"Isolated game strikes with real contact, flight positions and impact."+Environment.NewLine);
            var def=Encyclopedia.i.aircraft.First(d=>Transport.IsIbis(d));
            var prefab=def.unitPrefab.GetComponent<Aircraft>();
            var empty=LoadoutWeaponSlots.Create(prefab.weaponManager.hardpointSets.Select(_=>(WeaponMount)null).ToList());
            var at=new Vector3(-800,height+600,-800);
            var carrier=Spawner.i.SpawnAircraft(null,def.unitPrefab,empty,1,default(LiveryKey),
                at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,own,"Approach checks carrier",1,1);
            carrier.enabled=false;
            foreach(var part in carrier.GetAllParts())
                if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}

            await Strike(carrier,own,enemy,DroneAttackMode.SeaSkim,
                new Vector3(-850,height+34,36),new Vector3(-910,height+.15f,0),90f,8f,30f);
            await Strike(carrier,own,enemy,DroneAttackMode.Normal,
                new Vector3(350,height+225,-45),new Vector3(350,height+.15f,0),90f,0,36f);
            await Strike(carrier,own,enemy,DroneAttackMode.SeaSkimPopup,
                new Vector3(1100,height+176,-830),new Vector3(1100,height+.15f,0),0f,5f,36f);
        }

        private static async UniTask Strike(Aircraft carrier,FactionHQ own,FactionHQ enemy,DroneAttackMode mode,
            Vector3 position,Vector3 ground,float heading,float targetSpeed,float timeout)
        {
            var target=IndirectChecks068.Target(ground,enemy);
            IndirectChecks068.Observe(own,target);
            Check(ReconDrones.Launch(carrier,position,own,out var reason,releaseHeading:heading),reason);
            var drone=ReconDrones.For(own).Single();
            drone.AttackMode=mode;
            drone.Age=2f;
            drone.CruiseHeight=250;
            drone.Speed=60;
            drone.Velocity=drone.Direction*drone.Speed;
            var message=DroneStrike.Assign(own,drone.Id,target.persistentID.Id);
            Check(message.Contains("assigned"),message);

            float start=Time.time,stamp=start,previous=start,maxRange=0,maxCommitAngle=0;
            bool committed=false;
            while(ReconDrones.TryGet(drone.Id,own,out _)&&Time.time<start+timeout)
            {
                float now=Time.time;
                if(!target.disabled&&targetSpeed>0)
                {
                    target.transform.position+=Vector3.right*(now-previous)*targetSpeed;
                    Physics.SyncTransforms();
                }
                previous=now;
                var offset=target.transform.position-drone.Position.ToLocalPosition();
                offset.y=0;
                float range=offset.magnitude;
                maxRange=Mathf.Max(maxRange,range);
                if(drone.Committing&&!committed)
                {
                    committed=true;
                    maxCommitAngle=Vector3.Angle(Vector3.ProjectOnPlane(drone.Velocity,Vector3.up),offset);
                    Note($"{mode} first dive after {now-start:F1}s at range {range:F0} m; velocity alignment {maxCommitAngle:F1}°.");
                }
                if(now>=stamp)
                {
                    Note($"{mode} {now-start:F1}s  {drone.State}, range {range:F0} m, height {drone.Position.ToLocalPosition().y-ground.y:F0} m.");
                    stamp=now+4;
                }
                await UniTask.Yield();
            }
            Check(committed&&maxCommitAngle<33f,$"{mode} committed before lining up ({maxCommitAngle:F1} degrees).");
            Check(mode==DroneAttackMode.SeaSkimPopup||maxRange>=200f,$"{mode} did not make room for a close order.");
            Check(target.disabled&&!ReconDrones.TryGet(drone.Id,own,out _),$"{mode} did not hit the designated contact.");
            Note($"PASS {mode}: native collision and damage after {Time.time-start:F1}s; furthest horizontal range {maxRange:F0} m.");
        }
    }
}
