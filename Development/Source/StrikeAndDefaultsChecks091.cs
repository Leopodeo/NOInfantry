using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class StrikeAndDefaultsChecks091
    {
        private static void Check(bool pass,string message)
        {
            if(!pass)throw new InvalidOperationException("StrikeAndDefaults091: "+message);
        }

        internal static async UniTask Run(FactionHQ own,FactionHQ enemy,float groundY)
        {
            var definition=Encyclopedia.i.aircraft.First(d=>Transport.IsIbis(d));
            var prefab=definition.unitPrefab.GetComponent<Aircraft>();
            var native=LoadoutWeaponSlots.Create(prefab.weaponManager.hardpointSets.Select(_=>(WeaponMount)null).ToList());
            var start=new Vector3(300,groundY+135,-450);
            var aircraft=Spawner.i.SpawnAircraft(null,definition.unitPrefab,native,1,default(LiveryKey),
                start.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,own,"Drone observer",1,1);
            aircraft.enabled=false;
            foreach(var part in aircraft.GetAllParts())
                if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
            foreach(var detector in aircraft.GetComponentsInChildren<TargetDetector>(true))detector.enabled=false;
            Check(ReconDrones.Launch(aircraft,start,own,out var reason),reason);
            var drone=ReconDrones.For(own).Single();
            // Let the booster hand off before asserting flight-controller tracking.
            float armedBy=Time.time+3f;
            while(drone.Age<1.65f&&Time.time<armedBy)await UniTask.Yield();
            Check(drone.Age>=1.65f,"Launch phase did not hand off to the flight controller.");
            var airframe=drone.Airframe.Aircraft;

            var observer=new GameObject("Detection boundary fixture");
            var detectorFixture=observer.AddComponent<TargetDetector>();
            detectorFixture.enabled=false;
            F.Set(detectorFixture,"scanner",observer.transform);
            F.Set(detectorFixture,"magnification",6f);
            var visual=AccessTools.Method(typeof(TargetDetector),"InVisualRange");
            observer.transform.position=airframe.transform.position+Vector3.forward*2100f;
            Check(!(bool)visual.Invoke(detectorFixture,new object[]{airframe}),"Magnified vision extended past 2 km.");
            observer.transform.position=airframe.transform.position+Vector3.forward*1900f;
            Check((bool)visual.Invoke(detectorFixture,new object[]{airframe}),"Vision inside 2 km unexpectedly rejected.");
            observer.transform.position=airframe.transform.position+Vector3.forward*6100f;
            Check(!DroneVisibility.Within(detectorFixture,airframe,DroneVisibility.RadarRange),"Radar beyond 6 km accepted.");
            observer.transform.position=airframe.transform.position+Vector3.forward*5900f;
            Check(DroneVisibility.Within(detectorFixture,airframe,DroneVisibility.RadarRange),"Radar gate rejected the drone inside 6 km.");

            var cover=GameObject.CreatePrimitive(PrimitiveType.Cube);
            cover.layer=PhysicsLayers.Statics;
            cover.transform.position=new Vector3(300,groundY+77,-130);
            cover.transform.localScale=new Vector3(200,160,45);
            var target=IndirectChecks068.Target(new Vector3(300,groundY+.12f,155),enemy);
            Physics.SyncTransforms();
            IndirectChecks068.Observe(own,target);
            uint targetId=target.persistentID.Id;
            Check(DroneStrike.Assign(own,drone.Id,targetId).Contains("assigned"),"Could not start controlled strike.");
            var known=drone.StrikePoint;
            own.trackingDatabase.Remove(target.persistentID);
            target.transform.position+=Vector3.right*40f;
            Physics.SyncTransforms();
            await UniTask.Delay(650);
            Check(DroneStrike.ReportedTarget(own,targetId)==null&&drone.StrikeTargetId==targetId&&!drone.StrikeVisible&&
                Mathf.Abs(drone.StrikePoint.x-known.x)<2f,
                $"Hidden contact state: order={drone.StrikeTargetId} expected={targetId}, visible={drone.StrikeVisible}, "+
                $"report={DroneStrike.ReportedTarget(own,targetId)!=null}, last X={drone.StrikePoint.x}, expected X={known.x}.");
            cover.SetActive(false);
            Physics.SyncTransforms();
            float trackBy=Time.time+2f;
            while(!drone.StrikeVisible&&Time.time<trackBy)await UniTask.Yield();
            Check(drone.StrikeTargetId==targetId&&drone.StrikeVisible&&drone.StrikePoint.x>known.x+20f,
                $"Reacquisition failed. State={drone.State}, aim={drone.StrikePoint.x}, expected ahead of {known.x}.");
            drone.CruiseHeight=650;
            float far=DroneFlightProfile.ApproachHeight(drone,groundY,groundY+2,4000);
            float near=DroneFlightProfile.ApproachHeight(drone,groundY,groundY+2,400);
            Check(far-near>300&&near>groundY+30&&near<groundY+100,
                "Normal attack did not lower the pre-commit approach from high cruise.");
            Check(DroneNetwork.Decode(DroneNetwork.Snapshot(own),own,out var state)&&state[0].StrikeTargetId==targetId,
                "New strike state failed to round-trip in native telemetry.");
            bool previousDefault=Plugin.AutonomousObjectives.Value;
            Plugin.AutonomousObjectives.Value=true;
            try
            {
                foreach(var key in new[]{"PARA_AA","MANPADS","RECON","CREWMEN","SUPPLY_TEAM","PARA_SUPPLY",
                    "SNIPER_TEAM","PARA_AT","MG_TEAM","ENGINEER","GROUND_MORTAR","SAR_TEAM","CSAR_SF"})
                    Check(!InitiallyFollows(key,own,groundY),"Specialist moved by default: "+key);
                foreach(var key in new[]{"ASSAULT_SQUAD","RIFLE_SQUAD","STANDARD_SQUAD","PARATROOPER","MOTORBIKE"})
                    Check(InitiallyFollows(key,own,groundY),"Mobile squad held by default: "+key);
            }
            finally{Plugin.AutonomousObjectives.Value=previousDefault;}

            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"strike091.txt"),
                "PASS: specialist/autonomous spawn defaults, drone spotting limits, moving contact retained through cover and reacquired, rate-controlled normal approach altitude and network state."+Environment.NewLine);
        }

        private static bool InitiallyFollows(string key,FactionHQ faction,float height)
        {
            int index=Array.FindIndex(Catalog.Specs,spec=>spec.Key==key);
            var position=new Vector3(-800+(index%6)*40,height+.1f,400+(index/6)*52);
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,position.ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,faction,"Default policy test",1,true,null);
            var squad=unit.GetComponent<Squad>();
            squad.Initialize();
            return squad.AutonomousObjectives;
        }
    }
}
