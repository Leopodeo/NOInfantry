using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using RoadPathfinding;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class NavigationUpgradeChecks
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string message){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"navigation-upgrade.txt"),message+"\n");Plugin.Log.LogInfo("NAV UPGRADE "+message);}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"navigation-upgrade.txt"),"Native graph geometry / blocked-order recovery checks; not real mission route acceptance or an FPS benchmark.\n");
            var network=new RoadNetwork();var road=new Road();
            road.AddPoint(new GlobalPosition(-100,20,0));road.AddPoint(new GlobalPosition(100,20,0));network.roads.Add(road);network.RegenerateNetwork();
            GlobalPosition point;Check(RoadRoute.NearestPolylinePoint(network,new GlobalPosition(0,20,10),out point)&&Mathf.Abs(point.x)<.01f&&Mathf.Abs(point.z)<.01f,"Road projection used control points rather than the native segment.");
            var added=new Road();added.AddPoint(new GlobalPosition(-100,20,10));added.AddPoint(new GlobalPosition(100,20,10));network.roads.Add(added);network.RegenerateNetwork();
            Check(RoadRoute.NearestPolylinePoint(network,new GlobalPosition(0,20,10),out point)&&Mathf.Abs(point.z-10)<.01f,"Regenerated native graph retained stale spatial geometry.");
            Record("PASS: exact native segment projection and cache invalidation after native graph regeneration.");
            if(MissionManager.i==null)
            {var clock=new GameObject("Recovery fixture command clock");clock.SetActive(false);clock.AddComponent<Mirage.NetworkIdentity>();clock.AddComponent<MissionManager>().enabled=false;clock.SetActive(true);}
            Player player;Check(GameManager.GetLocalPlayer<Player>(out player),"No native player identity.");
            RaycastHit floor;Check(Physics.Raycast(new Vector3(150,5000,-100),Vector3.down,out floor,10000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask),"Missing recovery terrain.");
            var s=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,(floor.point+Vector3.up*.2f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Blocked order recovery",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(150);GroundMovement.Snap(s);NavigationPolicy.SetSquad(s,false);var here=s.transform.position;
            var cage=new GameObject("Temporary route obstruction");
            for(int side=0;side<4;side++)
            {
                var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);cube.transform.SetParent(cage.transform,false);cube.layer=PhysicsLayers.Statics;
                cube.transform.position=here+Quaternion.Euler(0,side*90,0)*Vector3.forward*1.5f+Vector3.up*1.5f;
                cube.transform.rotation=Quaternion.Euler(0,side*90,0);cube.transform.localScale=new Vector3(5,5,.8f);
            }
            Physics.SyncTransforms();var target=(here+Vector3.forward*15).ToGlobalPosition();var commands=s.GetComponent<UnitCommand>();
            AccessTools.Method(typeof(UnitCommand),"ServerSetDestination").Invoke(commands,new object[]{target,player,false});
            await UniTask.WaitUntil(()=>!s.HasDestination).Timeout(TimeSpan.FromSeconds(15));
            Check(s.ManualDestination&&s.BlockedRetryAt>0,"Blocked manual order lost ownership or did not schedule bounded recovery.");
            UnityEngine.Object.Destroy(cage);await UniTask.Yield();Physics.SyncTransforms();
            float start=Time.time;bool resumed=false;
            while(Time.time-start<20&&Vector3.Distance(s.transform.position,target.ToLocalPosition())>1)
            {resumed|=s.HasDestination;Check(s.Destination==target&&commands.GetCommandCached().position==target,"Recovery replaced the native player destination.");await UniTask.Yield();}
            Check(resumed&&Vector3.Distance(s.transform.position,target.ToLocalPosition())<1&&s.RouteRecoveries>0,"Removing a temporary obstacle did not resume the same held order.");
            Record("PASS: after an enclosing obstruction was removed, the existing native player order retried and reached its original goal without a new command or AI takeover.");
        }
    }
}
