using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class DroneContactChecks096
    {
        private static void Check(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException("DroneContacts096: "+message);
        }

        internal static Aircraft TestAircraft(FactionHQ faction,Vector3 position)
        {
            var definition=Encyclopedia.i.aircraft.First(Transport.IsIbis);
            var sets=definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            var loadout=LoadoutWeaponSlots.Create(sets.Select(_=>(WeaponMount)null).ToList());
            var aircraft=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),
                position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,faction,"Air contact fixture",1,1);
            aircraft.enabled=false;
            foreach(var part in aircraft.GetAllParts())
                if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
            aircraft.radarAlt=250f;
            return aircraft;
        }

        private static Vector2 ScreenPoint(Component component,Vector3 point)
        {
            var canvas=component.GetComponentInParent<Canvas>();
            var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            return RectTransformUtility.WorldToScreenPoint(camera,point);
        }

        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            var start=new Vector3(-270,y+170,-440);
            var enemyAircraft=TestAircraft(enemy,new Vector3(-270,y+295,190));
            var friendlyAircraft=TestAircraft(own,new Vector3(-500,y+210,-10));
            var friendlyGround=IndirectChecks068.Target(new Vector3(100,y+.15f,-100),own);
            var hiddenAircraft=TestAircraft(enemy,new Vector3(-270,y+295,9000));
            var shipDefinition=Encyclopedia.i.ships.First(s=>s.unitPrefab!=null);
            var ship=Spawner.i.SpawnShip(shipDefinition.unitPrefab,new Vector3(650,y+1f,200).ToGlobalPosition(),
                Quaternion.identity,enemy,"Naval contact fixture",1,false);
            await UniTask.Delay(150);
            IndirectChecks068.Observe(own,ship);
            for(int i=0;i<3;i++)
            {
                var at=start+Vector3.right*i*28;
                Check(ReconDrones.Launch(TestAircraft(own,at),at,own,out string reason),reason);
            }
            var drones=ReconDrones.For(own).OrderBy(drone=>drone.Id).ToArray();
            if(Environment.GetCommandLineArgs().Contains("--infantry-swarm071"))
            {
                await Swarm(player,own,enemy,drones,enemyAircraft,friendlyGround,y);
                return;
            }
            float until=Time.time+8;
            while(!NativeContacts.KnownEnemy(own,enemyAircraft)&&Time.time<until)await UniTask.Yield();
            Check(NativeContacts.KnownEnemy(own,enemyAircraft),"the native tracking database did not receive the drone's aircraft sighting");
            Check(!NativeContacts.KnownEnemy(own,hiddenAircraft)&&DroneStrike.ReportedTarget(own,hiddenAircraft.persistentID.Id)==null,
                "an aircraft outside the reported area could be selected");
            Check(DroneStrike.Assign(own,drones[2].Id,ship.persistentID.Id).Contains("assigned"),
                "a reported native ship was rejected");
            DroneStrike.Clear(drones[2]);

            var map=DynamicMap.i;
            map.Maximize();
            map.SetFaction(own);
            map.UnselectAll();
            map.AddIcon(enemyAircraft.persistentID);
            foreach(var drone in drones)map.AddIcon(drone.Airframe.Aircraft.persistentID);
            await UniTask.Delay(220);
            map.SelectIcon(drones[0].Airframe.Aircraft);
            map.SelectIcon(drones[1].Airframe.Aircraft);
            Check(map.TryGetIcon(enemyAircraft,out var icon)&&icon.isActiveAndEnabled,"the spotted aircraft had no active map icon");
            var aircraftScreen=ScreenPoint(icon,icon.transform.position);
            var picked=IndirectMapInput.IconAt(map,aircraftScreen,unit=>DroneStrike.ReportedTarget(own,unit.persistentID.Id)!=null);
            bool dispatched=NativeDroneOrders.Dispatch(map,enemyAircraft.GlobalPosition(),aircraftScreen,false);
            Check(dispatched&&
                drones.Take(2).All(d=>d.StrikeTargetId==enemyAircraft.persistentID.Id)&&drones[2].StrikeTargetId==0,
                $"native map air target order did not reach each selected drone. Picked {picked}, target {enemyAircraft.persistentID.Id}, " +
                $"selected {string.Join(",",NativeDroneOrders.Selection(map,own).Select(d=>d.Id))}, dispatched {dispatched}, {TransportUI.RecentNotice}.");
            foreach(var drone in drones)DroneStrike.Clear(drone);

            var ui=new GameObject("Drone group order fixture").AddComponent<SquadCommandUI>();
            SquadCommandUI.OpenFromNativeMap(drones.Take(2).Select(d=>d.Id));
            var order=F.Get<Button>(ui,"droneStrike");
            var commandMap=F.Get<CommandMapView>(ui,"commandMap");
            Check(order.isActiveAndEnabled&&order.interactable,"F7 hid the target picker with multiple drones selected");
            order.onClick.Invoke();
            commandMap.Center=new Vector2(friendlyGround.GlobalPosition().x,friendlyGround.GlobalPosition().z);
            commandMap.ChangeZoom(4f);
            var point=commandMap.Viewport.TransformPoint(commandMap.Project(friendlyGround.GlobalPosition()));
            commandMap.OnPointerClick(new PointerEventData(EventSystem.current)
            {button=PointerEventData.InputButton.Left,position=ScreenPoint(commandMap,point)});
            Check(drones.Take(2).All(d=>d.StrikeTargetId==friendlyGround.persistentID.Id)&&
                drones[2].StrikeTargetId==0,"selecting a friendly target in F7 did not order both drones");
            F.Get<GameObject>(ui,"canvas").SetActive(false);

            var attacker=drones[0];
            Check(DroneStrike.Assign(own,attacker.Id,enemyAircraft.persistentID.Id).Contains("assigned"),
                "an active strike could not be redirected");
            var atAir=enemyAircraft.transform.position-new Vector3(0,50,245);
            attacker.Age=5f;
            attacker.Position=atAir.ToGlobalPosition();
            attacker.Heading=0f;
            attacker.Pitch=11f;
            attacker.Speed=62f;
            attacker.Velocity=attacker.Nose*attacker.Speed;
            attacker.Airframe.Position(attacker);
            Physics.SyncTransforms();
            until=Time.time+12f;
            while(enemyAircraft!=null&&!enemyAircraft.disabled&&Time.time<until)await UniTask.Yield();
            Check(enemyAircraft==null||enemyAircraft.disabled,"the drone failed to damage the airborne target on an aligned approach");

            var victim=drones[2];
            var aircraft=victim.Airframe.Aircraft;
            var hull=aircraft.cockpit;
            var wings=hull.GetComponents<BoxCollider>().OrderByDescending(collider=>collider.size.x).First();
            Check(Vector3.Distance(wings.bounds.center,aircraft.transform.position)<.60f,
                "native hull physics lagged behind the visible drone");
            var wingPoint=wings.transform.TransformPoint(wings.center+Vector3.right*.60f);
            var origin=wingPoint+wings.transform.up;
            var impact=-wings.transform.up*800f;
            Physics.SyncTransforms();
            Check(Physics.Raycast(origin,impact.normalized,out var hit,2f)&&WalkSurface.Owner(hit.collider)==aircraft,
                $"the visible wing has no collider registered in the native physics scene. hit={hit.collider?.name} " +
                $"direct={wings.Raycast(new Ray(origin,impact.normalized),out _,2f)} enabled={wings.enabled} trigger={wings.isTrigger} " +
                $"layer={wings.gameObject.layer} bounds={wings.bounds} origin={origin} rb={wings.attachedRigidbody?.name} " +
                $"collision={wings.attachedRigidbody?.detectCollisions} rootPos={aircraft.transform.position} wingPos={wings.transform.position}.");
            float health=hull.hitPoints;
            DamageEffects.ArmorPenetrate(origin,impact,800f,3f,0f,friendlyAircraft.persistentID);
            Check(hull.hitPoints<health&&!aircraft.disabled,"native gun penetration did not register partial hull damage");
            DamageEffects.ArmorPenetrate(origin,impact,800f,100f,0f,friendlyAircraft.persistentID);
            Check(aircraft.disabled,"the native damage path could not shoot down the drone");
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"contacts096.txt"),
                "PASS: drone optics reported an aircraft, hidden aircraft remained unavailable, ship accepted, native map and F7 group strikes assigned, an airborne target was destroyed, and native gun penetration damaged and killed the drone through its wing collider."+Environment.NewLine);
        }

        private static async UniTask Swarm(Player player,FactionHQ own,FactionHQ enemy,DroneFlight[] drones,
            Aircraft aircraft,Unit friendly,float y)
        {
            own.trackingDatabase.Clear();
            var soft=IndirectChecks068.Target(new Vector3(-20,y+.12f,-130),enemy);
            int manpads=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="MANPADS");
            var antiAir=IndirectChecks068.Spawn(manpads,new Vector3(70,y+.12f,-200),enemy);
            IndirectChecks068.Observe(own,aircraft);
            IndirectChecks068.Observe(own,friendly);
            IndirectChecks068.Observe(own,soft);
            IndirectChecks068.Observe(own,antiAir.Vehicle);
            var holder=new GameObject("Swarm map fixture");
            var ui=holder.AddComponent<SquadCommandUI>();
            SquadCommandUI.OpenFromNativeMap(drones.Select(d=>d.Id));
            var button=F.Get<Button>(ui,"swarmArea");
            Check(button.isActiveAndEnabled&&button.interactable,"the multi-drone swarm button was missing");
            button.onClick.Invoke();
            var commandMap=F.Get<CommandMapView>(ui,"commandMap");
            var location=new Vector3(-60,y,-140).ToGlobalPosition();
            commandMap.Center=new Vector2(location.x,location.z);
            Canvas.ForceUpdateCanvases();
            var point=commandMap.Viewport.TransformPoint(commandMap.Project(location));
            var pointer=new PointerEventData(EventSystem.current)
                {button=PointerEventData.InputButton.Left,position=ScreenPoint(commandMap,point),scrollDelta=new Vector2(0,-2)};
            float zoom=commandMap.Zoom;
            commandMap.OnScroll(pointer);
            Check(commandMap.Zoom==zoom&&F.Get<float>(ui,"swarmRadius")<DroneSwarm.DefaultRadius,
                "scrolling resized the map instead of the swarm area");
            commandMap.OnPointerClick(pointer);
            Check(drones.Count(d=>d.StrikeTargetId==antiAir.Vehicle.persistentID.Id)==2&&
                drones.Count(d=>d.StrikeTargetId==soft.persistentID.Id)==1,
                "swarm did not spread across enemies and give the air-defense team an extra drone");

            var newlyReported=IndirectChecks068.Target(new Vector3(-55,y+.12f,-290),enemy);
            IndirectChecks068.Observe(own,newlyReported);
            float until=Time.time+3;
            while(drones.All(d=>d.StrikeTargetId!=newlyReported.persistentID.Id)&&Time.time<until)await UniTask.Yield();
            Check(drones.Select(d=>d.StrikeTargetId).Distinct().Count()==3&&
                drones.Any(d=>d.StrikeTargetId==newlyReported.persistentID.Id),
                "a newly reported contact did not receive a drone from the redundant assignment");
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"swarm071.txt"),
                "PASS: F7 multi-select and wheel resize, hostile-only area order, one drone per contact before extras, AA weighting, and rerouting a reserve drone to a newly reported target.");
        }
    }
}
