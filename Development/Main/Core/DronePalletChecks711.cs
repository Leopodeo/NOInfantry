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
    internal static class DronePalletChecks711
    {
        private static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}

        internal static async UniTask Run(FactionHQ own,float y)
        {
            string report=Path.Combine(BepInEx.Paths.GameRootPath,"pallet711.txt");
            File.WriteAllText(report,"Native weapon stations, real game bay doors and batched pallet releases.\n");
            await CheckCarrier(own,y,"QuadVTOL1",2,report);
            await CheckCarrier(own,y,"Darkreach",4,report);
            var soundRoot=new GameObject("Booster audio fixture");
            var effects=new DroneLaunchEffects(soundRoot.transform);
            var launch=soundRoot.transform.Find("Booster ignition").GetComponent<AudioSource>();
            Check(launch.volume<.4f&&launch.maxDistance<250f&&launch.spatialBlend==1f,
                "Powered drone ignition is still using the old level or attenuation.");
            UnityEngine.Object.Destroy(soundRoot);
            File.AppendAllText(report,"PASS lowered spatial booster ignition; gravity-release drones use no booster.\n");
        }

        private static async UniTask CheckCarrier(FactionHQ own,float y,string aircraftKey,int expected,string report)
        {
            var definition=Encyclopedia.i.aircraft.First(d=>d.jsonKey==aircraftKey);
            var template=definition.unitPrefab.GetComponent<Aircraft>();
            var mount=ReconDroneRack.PalletMount;
            var sets=template.weaponManager.hardpointSets;
            var loadout=LoadoutWeaponSlots.Create(sets.Select(set=>set.weaponOptions.Contains(mount)?mount:null).ToList());
            var palletBays=sets.Where(set=>set.weaponOptions.Contains(mount)).ToArray();
            Check(palletBays.Sum(s=>s.hardpoints.Count)==expected&&palletBays.All(s=>!s.BlockedByOtherHardpoint(loadout)),
                definition.unitName+" cannot equip all its designated pallet bays together.");
            var plane=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),
                new Vector3(-250,y+520,-220).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,own,"Pallet group fixture",1,1);
            await UniTask.Delay(200);
            try{plane.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException error){if(!error.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            plane.enabled=false;
            TransportOverhaulChecks.Register(plane);
            plane.rb.useGravity=false;
            plane.radarAlt=520;
            var station=plane.weaponStations.Single(s=>s.WeaponInfo==mount.info);
            var racks=station.Weapons.OfType<ReconDroneRack>().ToArray();
            Check(racks.Length==expected&&station.GetAmmoTotal()==expected&&station.GetAmmoReadout()==expected.ToString(),
                definition.unitName+" flight HUD does not count physical pallets: "+station.GetAmmoReadout());

            var answer=ReconDroneRack.Launch(plane,station.Number);
            Check(answer.StartsWith("Opening")&&answer.Contains(expected+" drone pallets")&&
                DroneRackRelease.Reserved(own).friendly==expected*DronePallet.Capacity,
                definition.unitName+" did not reserve all pallets on one fire order: "+answer);
            Check(station.GetAmmoTotal()==expected,"A pallet was spent before it cleared the doors.");
            Check(!ReconDroneRack.Launch(plane,station.Number).StartsWith("Opening"),"A repeated trigger duplicated the batch.");

            var front=racks.FirstOrDefault(DroneRackRelease.UsesFrontBay);
            var rear=front==null?null:racks.Single(r=>r!=front);
            int flightCountAtLastRelease=-1;
            float firstRelease=-1,lastRelease=-1;
            float until=Time.time+22;
            int expectedDrones=expected*DronePallet.Capacity;
            while(Time.time<until&&ReconDrones.For(own).Count()<expectedDrones)
            {
                int remaining=racks.Sum(r=>r.ammo);
                if(remaining<expected&&firstRelease<0)firstRelease=Time.time;
                if(remaining==0&&lastRelease<0)
                {
                    lastRelease=Time.time;
                    flightCountAtLastRelease=ReconDrones.For(own).Count();
                }
                if(front!=null&&front.ammo==0)Check(rear.ammo==0,"Front pallet released ahead of the rear pallet.");
                await UniTask.Yield();
            }
            var flights=ReconDrones.For(own).ToArray();
            Check(flights.Length==expectedDrones&&station.GetAmmoReadout()=="0"&&lastRelease>=firstRelease&&
                flightCountAtLastRelease<DronePallet.Capacity&&DroneRackRelease.Reserved(own).friendly==0,
                definition.unitName+" pallet release stalled or waited for the first pallet to empty. "+
                "Drones "+flights.Length+", pallets left "+racks.Sum(r=>r.ammo)+", active at last release "+flightCountAtLastRelease+".");
            Check(DroneNetwork.Decode(DroneNetwork.Snapshot(own),own,out var snapshot)&&snapshot.Length==expectedDrones&&
                flights.All(d=>d.ReleaseStyle==DroneReleaseStyle.Pallet&&
                    (d.View==null||!d.View.Effects.Emitting)),
                "The full gravity-drop group did not survive telemetry or disabled boosters.");
            var codec=(byte[])AccessTools.Method(typeof(DroneNetwork),"EncodeRack").Invoke(null,new object[]{plane,station});
            Check(codec[5]==expected&&codec.Skip(6).All(ammo=>ammo==0),"Rack ammo sync lost an attached pallet.");
            File.AppendAllText(report,$"PASS {definition.unitName}: HUD {expected}, then 0. All {expectedDrones} drones released. "+
                $"Pallets cleared in {lastRelease-firstRelease:F2} s, with {flightCountAtLastRelease} drones out when the last pallet detached.\n");
            foreach(var drone in flights)drone.Age=DroneFlight.Duration;
            until=Time.time+5;
            while(ReconDrones.For(own).Any()&&Time.time<until)await UniTask.Yield();
            Check(!ReconDrones.For(own).Any(),"Fixture could not retire all drones.");
            NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(plane.gameObject);
        }
    }
}
