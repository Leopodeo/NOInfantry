using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    internal static class NavigationChecks
    {
        private static void Check(bool ok,string reason){if(!ok)throw new Exception(reason);}
        private static void Record(string value)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"navigation-validation.txt"),value+"\n");Plugin.Log.LogInfo("NAVIGATION "+value);}
        private static void Send(UnitCommand commands,GlobalPosition target,Player player)
        {AccessTools.Method(typeof(UnitCommand),"ServerSetDestination").Invoke(commands,new object[]{target,player,false});}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"navigation-validation.txt"),"Native server command ownership fixture; not a player mouse/UI acceptance test.\n");
            // Encyclopedia omits MissionManager, but the native command cache timestamps
            // commands through its MissionTime getter. Supply the real native component as
            // a clock only; do not run its mission Update/OnStartServer gameplay lifecycle.
            if(MissionManager.i==null)
            {
                var clock=new GameObject("Navigation fixture native mission clock");clock.SetActive(false);
                clock.AddComponent<Mirage.NetworkIdentity>();var manager=clock.AddComponent<MissionManager>();manager.enabled=false;clock.SetActive(true);
                Check(MissionManager.i!=null,"Native mission clock was not initialized.");
                Record("Fixture supplies a disabled native MissionManager solely for command timestamps; no real mission lifecycle is claimed.");
            }
            Player player;Check(GameManager.GetLocalPlayer<Player>(out player)&&player!=null,"No native local player for manual command identity.");
            var definition=Catalog.Definitions.Single(d=>d.jsonKey==Catalog.Prefix+"STANDARD_SQUAD");
            RaycastHit floor;Check(Physics.Raycast(new Vector3(50,5000,0),Vector3.down,out floor,10000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask),"No navigation fixture terrain.");
            var unit=Spawner.i.SpawnVehicle(definition.unitPrefab,new Vector3(50,floor.point.y+.2f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Command ownership regression",1,true,null);
            await UniTask.Delay(100);var squad=unit.GetComponent<Squad>();var commands=unit.GetComponent<UnitCommand>();
            Check(commands!=null,"Native UnitCommand component is not on the squad root.");
            NavigationPolicy.SetSquad(squad,false);var start=unit.transform.position;
            var goal=(start+Vector3.forward*25).ToGlobalPosition();var objective=(start+Vector3.right*20).ToGlobalPosition();
            Send(commands,objective,null);
            Check(!squad.HasDestination,"Hold-for-map policy accepted an autonomous objective.");
            Send(commands,goal,player);
            Check(squad.HasDestination&&squad.ManualDestination&&squad.Destination==goal,"Native player map order was not accepted/marked manual.");
            // After two seconds enable objectives while the manual move is still in progress.
            // Repeated real dispatcher calls must not replace the destination OR native cache.
            float began=Time.time;int spam=0;
            while(squad.ManualDestination&&Time.time-began<15)
            {
                if(Time.time-began>2)NavigationPolicy.SetSquad(squad,true);
                Send(commands,objective,null);spam++;
                Check(squad.Destination==goal&&commands.GetCommandCached().position==goal&&commands.GetCommandCached().player==player,"An AI order replaced a live player order or its native cache.");
                await UniTask.Delay(200);
            }
            Check(!squad.ManualDestination&&Vector3.Distance(unit.transform.position,goal.ToLocalPosition())<2&&spam>20,"Player destination did not remain authoritative through arrival.");
            Check(!squad.ManualDestination,"Manual move latch did not clear after arrival.");
            Check(squad.HasDestination&&squad.Destination==objective&&commands.GetCommandCached().player==null,"A deferred one-shot native objective did not resume after manual arrival.");
            Record("PASS: deferred native objective resumes after manual arrival without a new AI dispatch.");
            Record("PASS: "+spam+" native objective-order attempts could not replace a player move or its command cache, including after enabling objectives mid-move.");
            Send(commands,objective,null);
            Check(squad.HasDestination&&!squad.ManualDestination&&squad.Destination==objective,"Objective mode did not accept native AI orders after arrival.");
            await UniTask.Delay(300);NavigationPolicy.SetSquad(squad,false);
            Check(!squad.HasDestination&&squad.DugIn,"Switching to map-only did not stop an autonomous move.");
            var held=unit.transform.position;
            for(int i=0;i<10;i++){Send(commands,objective,null);await UniTask.Delay(100);}
            Check(!squad.HasDestination&&Vector3.Distance(unit.transform.position,held)<.15f,"Autonomous commands bypassed map-only hold.");
            Send(commands,(held+Vector3.forward*3).ToGlobalPosition(),player);
            Check(squad.HasDestination&&squad.ManualDestination,"A new map order failed after toggling policy.");
            Record("PASS: autonomous orders resume after manual arrival when enabled; switching to map-only stops AI movement but still accepts new map orders.");
            await UniTask.WaitUntil(()=>!squad.HasDestination).Timeout(TimeSpan.FromSeconds(5));
            NavigationPolicy.SetSquad(squad,true);
            var wall=new GameObject("Manual order enclosed blocked-route fixture");
            for(int side=0;side<4;side++)
            {
                var barrier=GameObject.CreatePrimitive(PrimitiveType.Cube);barrier.transform.SetParent(wall.transform,false);barrier.layer=PhysicsLayers.Statics;
                barrier.transform.position=unit.transform.position+Quaternion.Euler(0,side*90,0)*Vector3.forward*1.5f+Vector3.up*1.5f;
                barrier.transform.rotation=Quaternion.Euler(0,side*90,0);barrier.transform.localScale=new Vector3(5,5,.8f);
            }
            Physics.SyncTransforms();
            var blockedGoal=(unit.transform.position+Vector3.forward*12).ToGlobalPosition();Send(commands,blockedGoal,player);
            await UniTask.WaitUntil(()=>!squad.HasDestination).Timeout(TimeSpan.FromSeconds(15));
            Check(squad.ManualDestination&&squad.DugIn,"Blocked manual move released its priority latch.");
            for(int i=0;i<5;i++)Send(commands,objective,null);
            Check(!squad.HasDestination&&commands.GetCommandCached().position==blockedGoal,"AI took over after a blocked manual order.");
            NavigationPolicy.SetSquad(squad,false);NavigationPolicy.SetSquad(squad,true);Send(commands,objective,null);
            Check(squad.HasDestination&&!squad.ManualDestination,"Explicitly re-enabling objectives did not release a stopped manual hold.");
            UnityEngine.Object.Destroy(wall);
            await UniTask.Yield();squad.RememberHold();
            foreach(var mode in new[]{SquadMode.Deploying,SquadMode.Paradropping})
            {
                NavigationPolicy.SetSquad(squad,true);squad.SetMode(mode,0,0);Send(commands,objective,null);
                Check(!squad.HasDestination&&squad.HasPendingObjective,"Native objective was lost or movement began during deployment.");
                squad.SetMode(SquadMode.Ground,0,0);await UniTask.WaitForFixedUpdate();
                Check(squad.HasDestination&&squad.Destination==objective&&!squad.ManualDestination,"Enabled objectives did not advance after deployment completed.");
                NavigationPolicy.SetSquad(squad,false);squad.SetMode(mode,0,0);Send(commands,goal,null);
                squad.SetMode(SquadMode.Ground,0,0);await UniTask.WaitForFixedUpdate();
                Check(!squad.HasDestination&&squad.DugIn,"Map-only deployment completion started autonomous movement.");
            }
            Record("PASS: native one-shot objectives received during ground/air deployment resume immediately after safe ground completion when enabled; map-only remains stopped.");
            Record("PASS: blocked manual orders keep priority; objectives can resume only after a new explicit delegation or a successful manual arrival.");
            // No aircraft is required by the policy implementation; faction scope is still enforced.
            Check(player.Aircraft==null,"Fixture unexpectedly requires a player aircraft.");
            Check(NavigationPolicy.Apply(null,true).Contains("Choose a faction"),"Navigation policy accepted a missing player/faction.");
            Record("PASS: navigation policy is independent of flying an aircraft; missing faction/player is refused.");
        }
    }
}
