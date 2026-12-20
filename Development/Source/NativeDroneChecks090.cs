using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class NativeDroneChecks090
    {
        private static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("NativeDrone090: "+reason);
        }

        private static bool SamePoint(GlobalPosition a,GlobalPosition b) =>
            Vector2.Distance(new Vector2(a.x,a.z),new Vector2(b.x,b.z))<1f;

        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            var carrierDef=Encyclopedia.i.aircraft.First(def=>Transport.IsIbis(def));
            var sets=carrierDef.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            var loadout=LoadoutWeaponSlots.Create(sets.Select(_=>(WeaponMount)null).ToList());
            var start=new Vector3(0,y+140,0);
            Aircraft Carrier(FactionHQ faction,Vector3 at)
            {
                var carrier=Spawner.i.SpawnAircraft(null,carrierDef.unitPrefab,loadout,1,default(LiveryKey),
                    at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,faction,"Native drone control fixture",1,1);
                carrier.enabled=false;
                foreach(var part in carrier.GetAllParts())
                    if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
                return carrier;
            }
            var carriers=new[]{Carrier(own,start),Carrier(own,start+Vector3.right*20),Carrier(own,start+Vector3.right*40),
                Carrier(enemy,start+Vector3.left*30)};
            for(int i=0;i<carriers.Length;i++)
            {
                var faction=i==3?enemy:own;
                Check(ReconDrones.Launch(carriers[i],carriers[i].transform.position,faction,out var reason),reason);
            }
            var drones=ReconDrones.For(own).OrderBy(drone=>drone.Id).ToArray();
            player.HQ.trackingDatabase.Clear();
            var target=IndirectChecks068.Target(new Vector3(150,y+.1f,450),enemy);
            IndirectChecks068.Observe(own,target);
            var map=DynamicMap.i;
            map.Maximize();
            foreach(var drone in drones)map.AddIcon(drone.Airframe.Aircraft.persistentID);
            map.AddIcon(target.persistentID);
            await UniTask.Delay(220);
            var mfd=Resources.FindObjectsOfTypeAll<VirtualMFD>()
                .First(m=>m.gameObject.scene.IsValid()&&m.gameObject.activeInHierarchy);
            var screens=F.Get<List<MFDScreen>>(mfd,"rightScreens");
            int inf=screens.FindIndex(screen=>screen!=null&&screen.shortName=="INF");
            Check(inf>=0&&DynamicMap.mapMaximized,"native map controls not initialized");
            var buttons=F.Get<List<Button>>(mfd,"rightButtons");
            map.UnselectAll();
            Check(!NativeDroneOrders.Dispatch(map,default,new Vector2(10,10),false),"empty selection intercepted the native map");
            map.SelectIcon(drones[0].Airframe.Aircraft);
            map.SelectIcon(drones[1].Airframe.Aircraft);
            var ids=drones.Take(2).Select(drone=>drone.Id).ToArray();
            Check(NativeDroneOrders.Selection(map,own).Select(drone=>drone.Id).SequenceEqual(ids),
                "native selected unit icons did not yield both drones");

            var patrol=new GlobalPosition(1600,0,1900);
            var waypoint=new GlobalPosition(1100,0,1300);
            var noIcon=new Vector2(30,30);
            Check(NativeDroneOrders.Dispatch(map,patrol,noIcon,false)&&
                drones.Take(2).All(drone=>SamePoint(drone.Patrol,patrol))&&!SamePoint(drones[2].Patrol,patrol),
                "right-click patrol did not target just the selected drones");
            Check(NativeDroneOrders.Dispatch(map,waypoint,noIcon,true)&&drones.Take(2).All(drone=>
                drone.Waypoint.HasValue&&SamePoint(drone.Waypoint.Value,waypoint)&&SamePoint(drone.Patrol,patrol)),
                "Shift-right-click did not preserve the patrol");
            Check(DroneNetwork.Decode(DroneNetwork.Snapshot(own),own,out var mirrored)&&
                mirrored.Count(drone=>drone.Waypoint.HasValue&&SamePoint(drone.Waypoint.Value,waypoint))==2,
                "waypoint state was lost in faction telemetry");

            var nearby=drones[0].Position;
            var droneAt=nearby.ToLocalPosition();
            drones[0].Age=Mathf.Max(drones[0].Age,2f);
            drones[0].Waypoint=(droneAt+drones[0].Direction*10f).ToGlobalPosition();
            await UniTask.Delay(150);
            Check(!drones[0].Waypoint.HasValue&&SamePoint(drones[0].Patrol,patrol),"fly-by did not return to its preserved patrol");
            var marker=F.Get<Dictionary<Unit,UnitMapIcon>>(map,"iconLookup")[target];
            Check(marker.isActiveAndEnabled,"reported hostile did not get an active native map icon");
            var canvas=marker.GetComponentInParent<Canvas>();
            var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            var screenPoint=RectTransformUtility.WorldToScreenPoint(camera,marker.transform.position);
            Check(NativeDroneOrders.Dispatch(map,target.GlobalPosition(),screenPoint,false)&&
                drones.Take(2).All(drone=>drone.StrikeTargetId==target.persistentID.Id&&!drone.Waypoint.HasValue)&&
                drones[2].StrikeTargetId==0,"right-clicking the native hostile icon did not order two strikes");

            DroneFlightProfile.Set(own,drones[1].Id,0,100);
            DroneFlightProfile.Set(own,drones[1].Id,2,(ushort)DroneAttackMode.SeaSkim);
            buttons[inf].onClick.Invoke();
            var page=F.Get<GameObject>(screens[inf],"displayPanel");
            Check(page.activeInHierarchy,"INF could not open for the native drone selection");
            var ui=page.GetComponent<NativeInfantryPage>();
            Check(F.Get<TMP_Text>(ui,"droneAltitude").text.Contains("MIXED")&&
                F.Get<Button>(ui,"droneMode").GetComponentInChildren<TMP_Text>().text.Contains("MIXED"),
                "INF silently represented differing drone settings as equal");
            F.Get<Button>(ui,"droneAltitudeUp").onClick.Invoke();
            F.Get<Button>(ui,"droneSpeedUp").onClick.Invoke();
            F.Get<Button>(ui,"droneMode").onClick.Invoke();
            F.Get<Button>(ui,"droneCancel").onClick.Invoke();
            Check(drones.Take(2).All(drone=>drone.CruiseHeight==250&&drone.CruiseSpeed==55&&
                drone.AttackMode==DroneAttackMode.Normal&&drone.StrikeTargetId==0)&&
                drones[2].CruiseHeight==DroneFlightProfile.DefaultHeight&&drones[2].CruiseSpeed==DroneFlightProfile.DefaultCruise,
                "INF controls updated the wrong drones or missed a field");
            F.Get<Button>(ui,"markStrike").onClick.Invoke();
            Check(ui.Commit(target.GlobalPosition(),screenPoint)&&drones.Take(2).All(drone=>
                drone.StrikeTargetId==target.persistentID.Id)&&drones[2].StrikeTargetId==0,
                "native INF strike picker did not reach the selected drones");
            F.Get<Button>(ui,"markPatrol").onClick.Invoke();
            Check(ui.Commit(patrol,noIcon)&&drones.Take(2).All(drone=>drone.StrikeTargetId==0&&SamePoint(drone.Patrol,patrol)),
                "native INF patrol picker did not replace the strikes");
            F.Get<Button[]>(ui,"tabs")[1].onClick.Invoke();
            var swarm=F.Get<Button>(ui,"swarm");
            Check(swarm.gameObject.activeInHierarchy,"INF Support did not offer a swarm order for the selected drones.");
            swarm.onClick.Invoke();
            Check(ui.Commit(target.GlobalPosition(),screenPoint)&&drones.Take(2).All(drone=>drone.Swarm!=null)&&
                drones[2].Swarm==null&&!SquadCommandUI.IsOpen,"INF did not dispatch the swarm to just the selected drones.");
            F.Get<Button[]>(ui,"tabs")[0].onClick.Invoke();
            F.Get<Button>(ui,"markPatrol").onClick.Invoke();
            ui.Commit(patrol,noIcon);

            var foreign=ReconDrones.For(enemy).Single();
            var order=DroneNetwork.Setting(new[]{ids[0],foreign.Id},0,400);
            DroneNetwork.Command(player,order);
            Check(drones[0].CruiseHeight==400&&foreign.CruiseHeight==DroneFlightProfile.DefaultHeight&&
                DroneNetwork.Command(player,order.Take(order.Length-1).ToArray()).Contains("unavailable"),
                "batch setting packet accepted a foreign drone or truncated payload");

            var holder=new GameObject("Native drone F7 fixture");
            var f7=holder.AddComponent<SquadCommandUI>();
            var open=page.GetComponentsInChildren<Button>(true).Single(button=>
                button.GetComponentInChildren<TMP_Text>(true)?.text=="OPEN F7 COMMAND MAP");
            open.onClick.Invoke();
            Check(SquadCommandUI.IsOpen&&F.Get<HashSet<uint>>(f7,"selected").SetEquals(ids),
                "native-to-F7 handoff dropped part of the drone selection");
            var altitude=F.Get<Button>(f7,"droneAltitudeDown");
            Check(altitude.gameObject.activeInHierarchy&&altitude.interactable,"F7 hid the batch altitude control");
            altitude.onClick.Invoke();
            F.Get<Button>(f7,"droneSpeedDown").onClick.Invoke();
            F.Get<Button>(f7,"droneMode").onClick.Invoke();
            Check(drones.Take(2).All(drone=>drone.CruiseHeight==150&&drone.CruiseSpeed==43&&
                drone.AttackMode==DroneAttackMode.SeaSkimPopup)&&drones[2].CruiseHeight==190,
                "F7 did not apply shared height, speed and mode to both selected drones");
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"drone090.txt"),
                "PASS: native drone icon selection and right-click dispatch, patrol and fly-by with previous patrol retained, reported hostile strike, INF swarm and batch flight controls, faction validation and replicated waypoint state."+Environment.NewLine);
        }
    }
}
