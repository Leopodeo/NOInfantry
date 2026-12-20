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
    internal static class CricketLaunchChecks099
    {
        private static void Check(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException("CricketLaunch099: "+message);
        }

        internal static async UniTask Run(Player player,FactionHQ own,float y)
        {
            var def=Encyclopedia.i.aircraft.Single(a=>a.jsonKey=="COIN");
            var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            int index=Array.FindIndex(sets,set=>set.weaponOptions.Contains(ReconDroneRack.Mount));
            Check(index>=0,"Cricket pod is missing from the loadout.");
            var loadout=LoadoutWeaponSlots.Create(sets.Select((_,i)=>i==index?ReconDroneRack.Mount:null).ToList());
            var at=new Vector3(-110,y+250,-590);
            var attitude=Quaternion.Euler(-15f,0,46f);
            var carrier=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),
                at.ToGlobalPosition(),attitude,Vector3.zero,null,own,"Banked Cricket fixture",1,1);
            await UniTask.Delay(160);
            try{carrier.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException error){if(!error.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            TransportOverhaulChecks.Register(carrier);
            carrier.enabled=false;
            carrier.radarAlt=250f;
            var bodies=carrier.GetAllParts().Where(part=>part!=null&&part.rb!=null).Select(part=>part.rb)
                .Append(carrier.rb).Distinct().ToArray();
            foreach(var body in bodies){body.isKinematic=true;body.useGravity=false;}
            AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,carrier,null);
            var station=carrier.weaponStations.Single(s=>s.WeaponInfo==ReconDroneRack.Mount.info);
            carrier.weaponManager.SetActiveStation(station.Number);
            var rack=station.Weapons.OfType<ReconDroneRack>().First();
            int ammo=station.GetAmmoTotal();
            Physics.SyncTransforms();

            var obstruction=GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstruction.layer=PhysicsLayers.Statics;
            obstruction.transform.position=rack.LaunchPoint;
            obstruction.transform.localScale=Vector3.one*12f;
            Physics.SyncTransforms();
            Check(ReconDroneRack.Launch(carrier,station.Number,player).Contains("blocked")&&station.GetAmmoTotal()==ammo,
                "a blocked pod fired or spent ammunition.");
            obstruction.SetActive(false);
            UnityEngine.Object.Destroy(obstruction);
            Physics.SyncTransforms();

            int oldParts=carrier.GetAllParts().Count;
            float oldHealth=carrier.GetAllParts().Sum(part=>part.hitPoints);
            float previousScale=Time.timeScale;
            const float carrierSpeed=142f;
            try
            {
                for(int launch=1;launch<=2;launch++)
                {
                    if(launch==2)Time.timeScale=.05f;
                    ReconDroneRack.ReleaseTrigger(carrier);
                    MenuFlightSafety.AllowFire(false,false);
                    carrier.weaponManager.Fire();
                    Check(station.GetAmmoTotal()==ammo-launch,
                        "Cricket launch did not consume precisely one drone: "+TransportUI.RecentNotice);
                    var drone=ReconDrones.For(own).OrderBy(d=>d.Id).Last();
                    Check(drone.TubeCarrier==carrier&&drone.LaunchPilot==player,"normal Cricket Fire did not start tube clearance.");
                    var hull=drone.Airframe.Aircraft.cockpit;
                    Check(hull.GetComponents<BoxCollider>().All(hit=>hit.excludeLayers.value==-1&&hit.enabled&&!hit.isTrigger),
                        "damage hitboxes permit physical contacts or are disabled.");

                    float deadline=Time.realtimeSinceStartup+18f;
                    float firstPoweredSpeed=0f;
                    float sampleUntil=launch==1?.73f:.40f;
                    while(drone.Age<sampleUntil&&Time.realtimeSinceStartup<deadline)
                    {
                        Vector3 shift=carrier.transform.forward*(carrierSpeed*Time.deltaTime);
                        var positions=bodies.Select(body=>body.position+shift).ToArray();
                        for(int i=0;i<bodies.Length;i++)
                        {
                            bodies[i].position=positions[i];
                            bodies[i].transform.position=positions[i];
                        }
                        Physics.SyncTransforms();
                        var center=hull.GetComponent<BoxCollider>().bounds.center;
                        Check(!Physics.OverlapSphere(center,.8f,WalkSurface.Mask,QueryTriggerInteraction.Ignore)
                            .Any(collider=>WalkSurface.Owner(collider)==carrier),
                            "the moving Cricket and drone overlapped during tube separation.");
                        if(drone.TubeCarrier==null&&firstPoweredSpeed==0f)
                            firstPoweredSpeed=Vector3.Dot(drone.Velocity,carrier.transform.forward);
                        await UniTask.Yield();
                    }
                    var forwardSpeed=Vector3.Dot(drone.Velocity,carrier.transform.forward);
                    Check(drone.Age>=sampleUntil&&drone.TubeCarrier==null&&!carrier.disabled&&
                        carrier.GetAllParts().Count==oldParts&&carrier.GetAllParts().Sum(part=>part.hitPoints)==oldHealth,
                        "tube separation damaged the Cricket or failed to complete.");
                    Check(firstPoweredSpeed>carrierSpeed-3f&&forwardSpeed>carrierSpeed+2f&&
                        (launch!=1||forwardSpeed>firstPoweredSpeed+6f),
                        $"the drone lost carried speed or failed to accelerate after clearing the pod. Carrier {carrierSpeed:F1}, first powered {firstPoweredSpeed:F1}, current {forwardSpeed:F1}.");
                    Time.timeScale=previousScale;
                    if(launch==1)await UniTask.Delay(1250);
                }
            }
            finally{Time.timeScale=previousScale;}
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"cricket099.txt"),
                "PASS: blocked launch retained ammunition. Both releases cleared a 142 m/s banked Cricket without contact, including at 0.05 time scale. Forward speed was inherited and accelerated during the powered release."+Environment.NewLine);
        }
    }
}
