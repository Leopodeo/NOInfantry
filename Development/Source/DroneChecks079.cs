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
using Object = UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static class DroneChecks079
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath, "drone079.txt");
        private static void Check(bool value, string error)
        {
            if(!value)throw new InvalidOperationException("Drone079: "+error);
        }

        private static void Note(string text)
        {
            File.AppendAllText(Report,text+"\n");
            Plugin.Log.LogInfo("Drone079 "+text);
        }

        private static async UniTask WaitFor(Func<bool> condition, string message, float seconds = 8f)
        {
            float deadline=Time.time+seconds;
            while(!condition()&&Time.time<deadline)await UniTask.Yield();
            Check(condition(),message);
        }

        private static PointerEventData Pointer(CommandMapView map, GlobalPosition at, PointerEventData.InputButton button)
        {
            Vector2 local=map.Project(at);
            var screen=RectTransformUtility.WorldToScreenPoint(null,map.Viewport.TransformPoint(local));
            return new PointerEventData(EventSystem.current){position=screen,pressPosition=screen,button=button};
        }

        private static async UniTask<float> SampleLaunchLoad(DroneFlight drone)
        {
            float peak=0;
            await WaitFor(()=>{
                Check(drone.Airframe.Aircraft.rb.isKinematic,"native airframe became dynamic during deployment");
                float load=F.Get<float>(drone.Airframe.Aircraft,"gForce");
                Check(load>=0&&load<=3.7f,"abnormal reported load during launch and cruise: "+load);
                peak=Mathf.Max(peak,load);
                return drone.Age>=3.5f;
            },"drone launch phase did not advance");
            return peak;
        }

        private static void Capture(string file,Transform target,Vector3 offset,Vector3 focus=default)
        {
            var go=new GameObject("Recon fixture review camera");
            var camera=go.AddComponent<Camera>();
            camera.enabled=false;camera.fieldOfView=39f;camera.nearClipPlane=.03f;camera.farClipPlane=14f;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.16f,.21f,.25f,1f);
            camera.transform.position=target.TransformPoint(offset);
            camera.transform.LookAt(target.TransformPoint(focus));
            var view=new RenderTexture(1100,740,24);
            var previous=RenderTexture.active;
            var screenshot=new Texture2D(view.width,view.height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=view;
                camera.Render();
                RenderTexture.active=view;
                screenshot.ReadPixels(new Rect(0,0,view.width,view.height),0,0);
                screenshot.Apply();
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,file),screenshot.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=null;
                RenderTexture.active=previous;
                view.Release();
                Object.Destroy(view);
                Object.Destroy(screenshot);
                Object.Destroy(go);
            }
        }

        private static async UniTask CheckNativeTarget(DroneFlight drone,Squad observer,FactionHQ enemy)
        {
            var aircraft=drone.Airframe.Aircraft;
            Check(aircraft.GetAllParts().Contains(aircraft.cockpit)&&aircraft.Player==null&&aircraft.weaponStations.Count==0,
                "drone is not a registered uncrewed native aircraft");
            Check(aircraft.persistentID.Id==drone.Id&&aircraft.persistentID.TryGetUnit(out var unit)&&unit==aircraft,
                "native persistent identity did not resolve to the drone");
            var network=NetworkManagerNuclearOption.i;
            int hash=ReconDroneAirframe.Definition.unitPrefab.GetComponent<Mirage.NetworkIdentity>().PrefabHash;
            Check(network.ClientObjectManager.GetSpawnHandler(hash)!=null,"native recon prefab has no Mirage spawn handler");

            var sensorObject=new GameObject("Drone native observer");
            sensorObject.SetActive(false);
            sensorObject.transform.position=observer.transform.position+Vector3.up*1.6f;
            var sensor=sensorObject.AddComponent<TargetDetector>();
            sensor.SetAttachedUnit(observer.Vehicle);
            F.Set(sensor,"scanner",sensorObject.transform);
            F.Set(sensor,"visualRange",2500f);
            F.Set(sensor,"magnification",1f);
            F.Set(sensor,"maxSpeed",200f);
            F.Set(sensor,"activated",true);
            F.Set(sensor,"shared",true);
            F.Set(sensor,"rotators",Array.CreateInstance(AccessTools.Field(typeof(TargetDetector),"rotators").FieldType.GetElementType(),0));
            sensorObject.SetActive(true);
            AccessTools.Method(typeof(Unit),"UpdateGridNow").Invoke(aircraft,null);
            AccessTools.Method(typeof(TargetDetector),"VisualCheck").Invoke(sensor,null);
            await WaitFor(()=>enemy.trackingDatabase.ContainsKey(aircraft.persistentID),
                "native opposing faction optics did not discover the aircraft",6f);
            var map=DynamicMap.i;
            map.SetFaction(enemy);
            map.AddIcon(aircraft.persistentID);
            Check(map.TryGetIcon(aircraft,out var icon)&&icon!=null,"native map did not get a drone contact icon");
            Note("PASS native network prefab, persistent ID, stock visual sensor and opposed faction map contact.");

            var body=aircraft.cockpit;
            var point=body.transform.TransformPoint(body.GetComponent<BoxCollider>().center);
            var ray=new Ray(point+Vector3.up*2f,Vector3.down);
            Physics.SyncTransforms();
            Check(body.GetComponent<BoxCollider>().Raycast(ray,out var hit,3f)&&WalkSurface.Owner(hit.collider)==aircraft,
                "the visible drone has no native damageable collider");
            var id=aircraft.persistentID;
            float before=body.hitPoints;
            body.TakeDamage(2f,0,0,0,0,observer.Vehicle.persistentID);
            await WaitFor(()=>body==null||body.hitPoints<before,"native damage did not reach the hull",4f);
            Check(body!=null&&!aircraft.disabled,"small hit unexpectedly destroyed the drone");
            Note($"Native hull points after partial damage: {before:F1} to {body.hitPoints:F1}.");
            await WaitFor(()=>drone.Health<100,"native damage was not sampled by the flight",4f);
            Check(DroneNetwork.Decode(DroneNetwork.Snapshot(drone.HQ),drone.HQ,out var reports)&&
                reports.Single(d=>d.Id==id.Id).Health<100,"native hull damage did not reach command telemetry");
            body.TakeDamage(50f,0,0,0,0,observer.Vehicle.persistentID);
            await WaitFor(()=>!ReconDrones.TryGet(id.Id,drone.HQ,out _),"destroyed drone kept its patrol and optical reports",6f);
            Check(aircraft==null||aircraft.disabled,"native lethal damage left the aircraft enabled");
            Object.Destroy(sensorObject);
            Note("PASS native damageable hull, partial damage reported in F7 telemetry, lethal damage stops the aircraft and patrol.");
        }

        private static async UniTask CheckStrike(SquadCommandUI ui, CommandMapView map, Player player,
            FactionHQ own, FactionHQ enemy, Unit hidden, float y)
        {
            var active=ReconDrones.For(own).ToArray();
            Check(active.Length==2,"strike fixture needs two surviving drones");
            var drone=active[0];
            var target=IndirectChecks068.Target(new Vector3(80,y+.15f,360),enemy);
            var friendly=IndirectChecks068.Target(new Vector3(480,y+.15f,360),own);
            var targetId=target.persistentID.Id;
            IndirectChecks068.Observe(own,target);
            IndirectChecks068.Observe(own,friendly);
            await UniTask.Delay(100);
            Check(DroneStrike.ReportedTarget(own,hidden.persistentID.Id)==null&&
                DroneStrike.ReportedTarget(own,friendly.persistentID.Id)==friendly,"hidden target eligible or friendly target rejected");
            Check(DroneStrike.Assign(enemy,drone.Id,targetId).Contains("friendly")&&
                DroneNetwork.Command(player,DroneNetwork.StrikeCommand(drone.Id,friendly.persistentID.Id)).Contains("assigned")&&
                DroneNetwork.Command(player,DroneNetwork.StrikeCommand(drone.Id,targetId).Take(8).ToArray()).Contains("unavailable"),
                "strike authority, faction or packet validation failed");

            DroneStrike.Clear(drone);
            var refresh=AccessTools.Method(typeof(SquadCommandUI),"Refresh");
            var canvas=F.Get<GameObject>(ui,"canvas");
            var selected=F.Get<HashSet<uint>>(ui,"selected");
            var order=F.Get<Button>(ui,"droneStrike");
            var cancel=F.Get<Button>(ui,"cancelDroneStrike");
            canvas.SetActive(true);
            selected.Clear();
            selected.Add(drone.Id);
            refresh.Invoke(ui,null);
            Canvas.ForceUpdateCanvases();
            map.Center=new Vector2(target.GlobalPosition().x,target.GlobalPosition().z);
            map.ChangeZoom(2f);
            Check(order.gameObject.activeSelf&&order.interactable,"F7 strike action missing for one recon drone");
            order.onClick.Invoke();
            Check(F.Get<SquadCommandUI.MapTool>(ui,"mapTool")==SquadCommandUI.MapTool.DroneStrike,"target picker did not capture the selected drone");
            map.OnPointerClick(Pointer(map,new Vector3(105,y,445).ToGlobalPosition(),PointerEventData.InputButton.Left));
            Check(drone.StrikeTargetId==0&&F.Get<SquadCommandUI.MapTool>(ui,"mapTool")==SquadCommandUI.MapTool.DroneStrike,"empty click armed a strike or closed the picker");
            map.OnPointerClick(Pointer(map,target.GlobalPosition(),PointerEventData.InputButton.Left));
            Check(drone.StrikeTargetId==targetId&&cancel.gameObject.activeSelf,"F7 did not assign a reported unit or expose cancel");
            Check(DroneNetwork.Decode(DroneNetwork.Snapshot(own),own,out var state)&&
                state.Single(d=>d.Id==drone.Id).StrikeTargetId==targetId&&
                state.Single(d=>d.Id==active[1].Id).StrikeTargetId==0,
                "strike order telemetry did not retain individual selection");
            var patrol=drone.Patrol;
            cancel.onClick.Invoke();
            Check(drone.StrikeTargetId==0&&drone.Patrol.x==patrol.x&&drone.Patrol.z==patrol.z,
                "F7 cancel did not restore the previous patrol");
            var buildingDefinition=Encyclopedia.i.buildings.First(d=>d.name=="Emplacement1_ATGM");
            var building=Spawner.i.SpawnUnit(buildingDefinition,new Vector3(-60,y+.1f,480),Quaternion.identity,Vector3.zero,null,null);
            building.HQ.Value=enemy;
            foreach(var turret in building.GetComponentsInChildren<Turret>())turret.enabled=false;
            // An unattended native emplacement may otherwise fire into the test area.
            foreach(var weapon in building.GetComponentsInChildren<Weapon>())
            {
                weapon.enabled=false;
                weapon.Safety=true;
                weapon.Rearmable=false;
                weapon.ammo=0;
            }
            UnitRegistry.persistentUnitLookup[building.persistentID]=new PersistentUnit(building,building.persistentID);
            IndirectChecks068.Observe(own,building);
            Check(DroneStrike.Assign(own,drone.Id,building.persistentID.Id).Contains("assigned"),"native building was not targetable");
            cancel.onClick.Invoke();
            Check(drone.StrikeTargetId==0,"building order also needs to be cancellable");
            Note("PASS F7 strike targeting and cancel, native building targetability, empty point rejection, hostile-only contact validation and ownership.");

            float Health(Unit unit)=>unit.GetAllParts().Where(p=>p!=null).Sum(p=>p.hitPoints);
            float before=Health(target), friendlyBefore=Health(friendly);
            Check(DroneNetwork.Command(player,DroneNetwork.StrikeCommand(active[1].Id,targetId)).Contains("assigned"),
                "authenticated remote-style command did not assign the second drone");
            await WaitFor(()=>active[1].Committing,"second drone did not start the strike approach",16f);
            active[1].Airframe.Aircraft.cockpit.TakeDamage(50f,0,0,0,0,target.persistentID);
            await WaitFor(()=>!ReconDrones.TryGet(active[1].Id,own,out _),"destroyed strike drone was not removed");
            Check(Health(target)==before,"intercepted drone damaged its target");
            selected.Clear();
            selected.Add(drone.Id);
            refresh.Invoke(ui,null);
            var ground=new Vector3(40,y,510).ToGlobalPosition();
            map.OnPointerClick(Pointer(map,ground,PointerEventData.InputButton.Right));
            Check(drone.StrikeTargetId==0&&Mathf.Abs(drone.Patrol.x-ground.x)<5&&Mathf.Abs(drone.Patrol.z-ground.z)<5,
                "right-click on open ground did not set a patrol point");
            map.OnPointerClick(Pointer(map,target.GlobalPosition(),PointerEventData.InputButton.Right));
            Check(drone.StrikeTargetId==targetId&&cancel.gameObject.activeSelf,
                "right-clicking a reported hostile did not directly assign and display the strike");
            Check(Mathf.Abs(drone.Patrol.x-ground.x)<5&&Mathf.Abs(drone.Patrol.z-ground.z)<5,
                "right-clicking a target incorrectly replaced the patrol point");
            await WaitFor(()=>drone.Terminal,"drone did not enter its terminal stage",6f);
            Check(drone.AttackSpeed>DroneFlightProfile.DefaultCruise,"terminal stage did not command a speed surge");
            DroneFlightProfile.Set(own,drone.Id,2,(ushort)DroneAttackMode.SeaSkim);
            Check(drone.AttackMode==DroneAttackMode.SeaSkim&&DroneFlightProfile.Clearance(drone,2000f)==25f,
                "active attack did not accept a change of profile");
            DroneFlightProfile.Set(own,drone.Id,2,(ushort)DroneAttackMode.Normal);
            await WaitFor(()=>drone.Committing,"drone did not approach the designated vehicle",16f);
            var aimBefore=drone.StrikePoint;
            for(int i=0;i<12;i++)
            {
                target.transform.position+=Vector3.forward*2f;
                Physics.SyncTransforms();
                await UniTask.Delay(75);
            }
            Check(drone.StrikePoint.z>aimBefore.z+16f,"strike did not update the point on the moving vehicle");
            await WaitFor(()=>!ReconDrones.TryGet(drone.Id,own,out _),"strike did not finish and remove the drone",18f);
            Check(target.disabled&&Health(target)<before,"direct strike did not destroy the native moving vehicle");
            Check(Object.FindObjectsOfType<Missile>().Any(m=>m.definition==DroneImpact.Native&&m.disabled),
                "strike did not detonate the game's native AGM-68 warhead");
            Check(Mathf.Abs(Health(friendly)-friendlyBefore)<.001f,$"Non-target friendly health changed from {friendlyBefore} to {Health(friendly)}.");
            Check(DroneNetwork.Decode(DroneNetwork.Snapshot(own),own,out var empty)&&empty.Length==0,
                "used and intercepted drones left stale faction telemetry");
            Note("PASS F7 right-click preserves open-ground patrol, directly strikes a moving vehicle, and destroys it without damaging the nearby friendly.");

            Check(ReconDrones.Launch(player.Aircraft,new Vector3(-70,y+170,310),own,out _),"could not launch the dedicated building fixture");
            var buildingDrone=ReconDrones.For(own).Single();
            selected.Clear();
            selected.Add(buildingDrone.Id);
            refresh.Invoke(ui,null);
            map.OnPointerClick(Pointer(map,building.GlobalPosition(),PointerEventData.InputButton.Right));
            Check(buildingDrone.StrikeTargetId==building.persistentID.Id,"right-click did not assign the building target");
            await WaitFor(()=>!ReconDrones.TryGet(buildingDrone.Id,own,out _),"building strike did not expend the drone",25f);
            Check(building==null||building.disabled,$"direct strike did not destroy the hostile building. Drone retired at "+
                $"{buildingDrone.Position.ToLocalPosition()}, stage {buildingDrone.State}, aim {buildingDrone.StrikePoint.ToLocalPosition()}.");
            canvas.SetActive(false);
            Note("PASS F7 right-click orders and destroys a native hostile building after confirmed impact.");
        }

        internal static async UniTask CheckInternalLaunch(Player player,FactionHQ own,float y,string carrierKey,WeaponMount mount,CargoBayOccupancy.Bays bay=CargoBayOccupancy.Bays.None)
        {
            var def=Encyclopedia.i.aircraft.First(d=>d.jsonKey==carrierKey);
            var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            int selected=Array.FindIndex(sets,set=>set.weaponOptions.Contains(mount)&&
                (bay==CargoBayOccupancy.Bays.None||CargoBayOccupancy.Bay(set)==bay));
            Check(selected>=0,"missing native drone store on "+def.unitName);
            var loadout=LoadoutWeaponSlots.Create(sets.Select((set,i)=>i==selected?mount:null).ToList());
            var aircraft=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),
                new Vector3(-450,y+300,-410).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,own,"Drone release fixture",1,1);
            await UniTask.Delay(160);
            try{aircraft.weaponManager.InitializeWeaponManager();}catch(NullReferenceException error){if(!error.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            aircraft.enabled=false;
            TransportOverhaulChecks.Register(aircraft);
            aircraft.rb.useGravity=false;
            aircraft.radarAlt=300;
            var station=aircraft.weaponStations.Single(s=>s.WeaponInfo==mount.info);
            var rack=station.Weapons.OfType<ReconDroneRack>().First();
            var initial=rack.ammo;
            bool pallet=rack.Style==DroneReleaseStyle.Pallet;
            Check(initial==mount.ammo&&!aircraft.IsLanded(),def.unitName+" native drone store is not loaded in flight");
            bool front=bay==CargoBayOccupancy.Bays.Front;
            Transform visual=null;
            float startZ=0f;
            if(front)
            {
                var offered=new List<WeaponMount>();
                AccessTools.Method("WeaponChecker:GetAvailableWeaponsNonAlloc").Invoke(null,
                    new object[]{player,sets[selected],null,own,true,offered});
                Check(offered.Contains(mount),"front hardpoint was filtered out of the native loadout menu");
                Check(DroneRackRelease.UsesFrontBay(rack),"native rack is mounted outside the front bay");
                var rear=Array.FindIndex(sets,set=>CargoBayOccupancy.Bay(set)==CargoBayOccupancy.Bays.Rear);
                aircraft.loadout.WeaponSlots()[rear]=sets[rear].weaponOptions.First(m=>m!=null&&m.Cargo);
                Check(ReconDroneRack.Launch(aircraft,station.Number).Contains("Clear the rear bay")&&rack.ammo==initial,
                    "front pallet accepted a blocked rear lane");
                aircraft.loadout.WeaponSlots()[rear]=null;
                visual=rack.GetComponent<DroneRackDisplay>().Inserts.Single();
                startZ=aircraft.transform.InverseTransformPoint(visual.position).z;
            }
            var result=ReconDroneRack.Launch(aircraft,station.Number);
            Check(result.StartsWith("Opening")&&rack.ammo==initial,def.unitName+" consumed ammunition before opening its door: "+result);
            float deadline=Time.time+25f;
            bool movedAft=false;
            float firstAt=0;
            DroneFlight first=null;
            if(pallet)
            {
                Check(initial==1&&station.GetAmmoReadout()=="1","Native HUD did not count one physical pallet");
                var loaded=rack.GetComponent<DroneRackDisplay>().Inserts.Single();
                var bounds=loaded.GetComponent<MeshFilter>().sharedMesh.bounds;
                Check(bounds.size.x>=2f&&bounds.size.z>=2.2f&&bounds.size.y>=1.5f&&loaded.childCount==12,
                    "The loaded rack is missing its full-size frame or packed drones");
            }
            while((pallet?ReconDrones.For(own).Count()<DronePallet.Capacity:rack.ammo>0)&&Time.time<deadline)
            {
                if(visual!=null&&rack.ammo==initial)
                    movedAft|=aircraft.transform.InverseTransformPoint(visual.position).z<startZ-1f;
                if(pallet&&first==null&&ReconDrones.For(own).FirstOrDefault() is DroneFlight released)
                {
                    first=released;
                    firstAt=Time.time;
                    Check(first.Pitch<-65f&&first.Velocity.y<0,"The first drone did not start nose-down in freefall");
                    var detached=GameObject.Find("Released recon pallet")?.transform;
                    if(detached!=null)
                    {
                        var frame=detached.Find("Drone pallet frame");
                        Check(frame!=null&&Vector3.Dot(frame.TransformDirection(Vector3.back),Vector3.down)>.96f,
                            "The pallet opened while its outlets were still horizontal");
                        Check(frame.GetComponentsInChildren<MeshRenderer>().Length==DronePallet.Capacity,
                            "The selected cassette did not visibly empty");
                        if(front)Capture("pallet093-down.png",frame,new Vector3(3.5f,1.85f,-6.1f),Vector3.up*.72f);
                    }
                }
                if(pallet)
                    foreach(var falling in ReconDrones.For(own))
                        if(falling.View!=null)
                            Check(!falling.View.Effects.Emitting&&!falling.View.Root.Find("Booster flame").gameObject.activeSelf,
                                "A gravity-released drone activated a booster");
                await UniTask.Yield();
            }
            if(front)Check(movedAft,"front pallet did not traverse the cabin before release");
            if(pallet)
            {
                float span=Time.time-firstAt;
                Check(first!=null&&span>2.5f&&span<4.6f,"Twelve drops did not spool in quick succession: "+span+"s");
                Check(first.Age>=DronePresentation.UnfoldTime&&(first.View==null||first.View.Cruising),
                    "A gravity-released drone could not unfold and transition into cruise");
                Check(DroneNetwork.Decode(DroneNetwork.Snapshot(own),own,out var snapshot)&&
                    snapshot.Length==12&&snapshot.All(drone=>drone.ReleaseStyle==DroneReleaseStyle.Pallet),
                    "The full gravity-release group did not survive a telemetry round trip");
                var patrol=new GlobalPosition(200,0,700);
                DroneNetwork.Request(own,snapshot.Select(drone=>drone.Id),patrol);
                Check(ReconDrones.For(own).All(drone=>Mathf.Abs(drone.Patrol.z-patrol.z)<1f),
                    "A batch command silently dropped part of the twelve-drone group");
                Note($"{def.unitName} {bay}: first to last drop in {span:F2}s; nose-down clearance, no booster and full-group orders confirmed.");
            }
            Check(rack.ammo==0,def.unitName+" left "+rack.ammo+" rounds. Doors: "+
                string.Join(", ",rack.Anchor.bayDoors.Select(d=>d==null?"missing":
                    d.name+":"+(d is CargoRamp ramp?ramp.IsOpen()+", "+F.Get<float>(ramp,"currentAngle")+
                        " hinge "+F.Get<float>(ramp,"hingeAngle")+" gravity "+F.Get<AeroPart>(ramp,"rampPart").rb.useGravity:
                        F.Get<float>(d,"openAmount").ToString("F2")))));
            var drones=ReconDrones.For(own).ToArray();
            Check(drones.Length==(pallet?DronePallet.Capacity:initial)&&drones.All(d=>d.ReleaseStyle==rack.Style),
                def.unitName+" dispatched the wrong count or release style");
            foreach(var drone in drones)drone.Age=DroneFlight.Duration;
            await WaitFor(()=>!ReconDrones.For(own).Any(),"queued drone fixture did not clean up");
            NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(aircraft.gameObject);
            Note($"PASS {def.unitName} {bay}: live native doors, {drones.Length} drones and {rack.Style} release."+
                (front?" Native loadout eligibility, blocked-lane refusal and cabin rollout confirmed.":""));
        }

        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Report,"Native loadout, actual weapon manager, optics and F7 fixture\n");
            var rack=ReconDroneRack.Mount;
            Check(rack!=null&&rack.ammo==3&&Encyclopedia.WeaponLookup[rack.jsonKey]==rack,"pod not registered or native capacity wrong");
            var carrierTypes=Encyclopedia.i.aircraft.Count(d=>d?.unitPrefab!=null&&
                d.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets.Any(set=>
                    set.weaponOptions.Any(m=>m!=null&&ReconDroneRack.IsStore(m.info))));
            Check(carrierTypes>=11,"expanded aircraft rack options did not register");
            Check(Encyclopedia.WeaponLookup[ReconDroneRack.BayMount.jsonKey]==ReconDroneRack.BayMount&&
                Encyclopedia.WeaponLookup[ReconDroneRack.PalletMount.jsonKey]==ReconDroneRack.PalletMount,
                "new native loadout choices not registered");
            Check(DroneImpact.Native!=null&&DroneImpact.Native.jsonKey=="AGM_heavy"&&
                DroneImpact.Native.unitPrefab.GetComponent<Missile>().GetYield()>0,"stock AGM-68 blast profile is unavailable");
            Check(!ReconDroneAirframe.Definition.dontAutomaticallyAddToEncyclopedia&&
                ReconDroneAirframe.Definition.unitPrefab.transform.Find(ReconDroneAirframe.PreviewName)?.gameObject.activeSelf==true,
                "native encyclopedia has no static deployed drone render");
            Check(DroneFlightProfile.StrikePower(2000,1150)>DroneFlightProfile.StrikePower(40000,1150)&&
                DroneFlightProfile.StrikePower(2000,1150)>DroneFlightProfile.DefaultCruise,
                "strike pacing did not spend more power with a short playable route");

            var def=Encyclopedia.i.aircraft.First(d=>d.jsonKey=="UtilityHelo1");
            var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            int pylon=Array.FindIndex(sets.ToArray(),set=>set.weaponOptions.Contains(rack));
            var loadout=LoadoutWeaponSlots.Create(sets.Select((set,i)=>i==pylon?rack:null).ToList());
            var aircraft=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),
                new Vector3(0,y+100,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Recon pod Ibis",1,1);
            aircraft.HQ.Value=own;
            UnitRegistry.persistentUnitLookup[aircraft.persistentID]=new PersistentUnit(aircraft,aircraft.persistentID);
            await UniTask.Delay(180);
            try{aircraft.weaponManager.InitializeWeaponManager();}catch(NullReferenceException error){if(!error.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            aircraft.enabled=false;
            foreach(var sensor in Object.FindObjectsOfType<TargetDetector>())sensor.enabled=false;
            foreach(var part in aircraft.GetAllParts())if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
            var station=aircraft.weaponStations.Single(s=>s.Weapons.Any(weapon=>weapon is ReconDroneRack));
            Check(station.GetAmmoTotal()==3&&station.WeaponInfo.weaponIcon==DronePresentation.Icon&&Transport.SeatsUsed(aircraft)==0,
                "weapon store was not loaded into a native station with exactly three rounds");
            var property=AccessTools.Property(typeof(Player),"Aircraft");
            property.SetValue(player,aircraft,null);
            var managerLive=aircraft.weaponManager;
            F.Set(managerLive,"currentWeaponStation",station);
            var launched=ReconDrones.For(own).ToList();
            Check(launched.Count==0&&MenuFlightSafety.Local(aircraft),"fixture must own the aircraft");
            F.Set(aircraft,"radarAlt",0f);
            F.Set(aircraft,"speed",0f);
            Check(!ReconDroneRack.Launch(aircraft,station.Number).Contains("launched")&&station.GetAmmoTotal()==3,
                "unsafe attempt consumed a tube");
            F.Set(aircraft,"radarAlt",100f);
            MenuFlightSafety.AllowFire(false,false);
            managerLive.Fire();
            var drone=ReconDrones.For(own).SingleOrDefault();
            Check(drone!=null&&drone.View.Visible&&station.GetAmmoTotal()==2&&station.Ammo==2,"native selector/fire failed to launch exactly one visible drone");
            for(int i=0;i<20;i++)managerLive.Fire();
            Check(station.GetAmmoTotal()==2&&ReconDrones.For(own).Count()==1,"held trigger dispatched a second launch");
            var launchLoad=SampleLaunchLoad(drone);
            await WaitFor(()=>drone.Age>.29f,"booster presentation did not start");
            Check(drone.Airframe.Aircraft.rb.isKinematic&&drone.View.Effects.Emitting&&!drone.View.Cruising,
                "release lacks a kinematic airframe, exhaust or folded pose");
            var sources=drone.View.Root.GetComponentsInChildren<AudioSource>();
            Check(sources.Length==2&&sources.All(a=>a.clip!=null&&a.spatialBlend==1f),"local launch and flight sounds were not created");
            var ignition=sources.Single(source=>source.name=="Booster ignition");
            var flame=drone.View.Root.Find("Booster flame");
            var smoke=drone.View.Root.Find("Booster exhaust").GetComponent<ParticleSystem>();
            Check(ignition.volume>.9f&&ignition.maxDistance>=350f&&flame.gameObject.activeSelf&&
                flame.GetComponent<MeshFilter>().sharedMesh.bounds.size.z>1f&&smoke.emission.rateOverTime.constant>=100f,
                "The larger booster core, smoke and loud ignition were not active on the actual tube launch");
            Capture("drone086-launch.png",drone.View.Root,new Vector3(1.65f,.87f,-1.86f),Vector3.back*.25f);
            var pod=station.Weapons.OfType<ReconDroneRack>().Single();
            var rackView=pod.GetComponent<DroneRackDisplay>();
            Check(rackView.Inserts.Count(i=>i.gameObject.activeSelf)==2&&!rackView.Inserts[0].gameObject.activeSelf,
                "three-tube presentation did not show the first empty tube");
            Capture("drone086-pod.png",pod.transform,new Vector3(1.0f,-.94f,1.51f),new Vector3(0,-.21f,.14f));
            Note("PASS actual three-round native rack, safe ground rejection, weapon selector fire and held-trigger isolation.");

            var uiHolder=new GameObject("F7 Recon Fixture");
            var ui=uiHolder.AddComponent<SquadCommandUI>();
            ui.enabled=false;
            AccessTools.Method(typeof(SquadCommandUI),"Build").Invoke(ui,null);
            var refresh=AccessTools.Method(typeof(SquadCommandUI),"Refresh");
            var canvas=F.Get<GameObject>(ui,"canvas");
            var map=F.Get<CommandMapView>(ui,"commandMap");
            canvas.SetActive(true);
            refresh.Invoke(ui,null);
            Canvas.ForceUpdateCanvases();
            map.Center=new Vector2(drone.Position.x,drone.Position.z);
            map.ChangeZoom(56);
            Check(F.Get<System.Collections.IDictionary>(map,"markers").Contains(drone.Id),"friendly drone marker missing");
            map.OnPointerClick(Pointer(map,drone.Position,PointerEventData.InputButton.Left));
            Check(F.Get<HashSet<uint>>(ui,"selected").Contains(drone.Id),"F7 pointer did not select the drone");
            var altitudeButton=F.Get<Button>(ui,"droneAltitudeUp");
            var speedButton=F.Get<Button>(ui,"droneSpeedUp");
            var modeButton=F.Get<Button>(ui,"droneMode");
            Check(altitudeButton.gameObject.activeSelf&&speedButton.gameObject.activeSelf&&modeButton.gameObject.activeSelf,
                "selected drone's settings did not appear in F7");
            altitudeButton.onClick.Invoke();
            speedButton.onClick.Invoke();
            modeButton.onClick.Invoke();
            Check(drone.CruiseHeight==250&&drone.CruiseSpeed==55&&drone.AttackMode==DroneAttackMode.SeaSkimPopup,
                "F7 flight controls did not update all three choices");
            Check(DroneNetwork.Decode(DroneNetwork.Snapshot(own),own,out var settings)&&
                settings[0].CruiseHeight==250&&settings[0].CruiseSpeed==55&&settings[0].AttackMode==DroneAttackMode.SeaSkimPopup,
                "flight choices did not survive faction telemetry");
            Check(DroneFlightProfile.Set(enemy,drone.Id,0,400).Contains("friendly")&&
                DroneFlightProfile.Set(own,drone.Id,0,1).Contains("Invalid"),"host accepted unauthorized or invalid settings");
            DroneFlightProfile.Set(own,drone.Id,0,DroneFlightProfile.DefaultHeight);
            DroneFlightProfile.Set(own,drone.Id,1,DroneFlightProfile.DefaultCruise);
            DroneFlightProfile.Set(own,drone.Id,2,(ushort)DroneAttackMode.Normal);
            var distant=new GlobalPosition(15000,0,15000);
            float distance=new Vector2(distant.x-drone.Position.x,distant.z-drone.Position.z).magnitude;
            Check(ReconDrones.ValidPoint(distant)&&distance>18000f&&DroneFlight.Duration*ReconDrones.Cruise>=160000f,
                "fixture must retain the new range and use a map point beyond the old radius");
            map.Center=new Vector2(distant.x,distant.z);
            map.OnPointerClick(Pointer(map,distant,PointerEventData.InputButton.Right));
            Check(Mathf.Abs(drone.Patrol.x-distant.x)<5&&Mathf.Abs(drone.Patrol.z-distant.z)<5&&
                !TransportUI.RecentNotice.Contains("may run out"),"fresh drone did not accept a distant patrol");

            var targetPosition=new GlobalPosition(distant.x+500f,drone.Position.y-100f,distant.z);
            var distantTarget=IndirectChecks068.Target(targetPosition.ToLocalPosition(),enemy);
            IndirectChecks068.Observe(own,distantTarget);
            Check(DroneStrike.Assign(own,drone.Id,distantTarget.persistentID.Id).Contains("assigned"),
                "reachability still rejected a strike beyond the old launch radius");
            float startAge=drone.Age;
            drone.Age=DroneFlight.Duration-60f;
            Check(DroneStrike.Assign(own,drone.Id,distantTarget.persistentID.Id).Contains("cannot reach"),
                "a distant strike ignored low endurance");
            map.OnPointerClick(Pointer(map,distant,PointerEventData.InputButton.Right));
            Check(drone.StrikeTargetId==0&&TransportUI.RecentNotice.Contains("endurance"),
                "low endurance failed to advise on the accepted patrol");
            Check(DroneNetwork.Decode(DroneNetwork.Snapshot(own),own,out var distantSnapshot)&&
                Mathf.Abs(distantSnapshot[0].Patrol.x-distant.x)<5&&distantSnapshot[0].Age==drone.Age&&
                distantSnapshot[0].EnduranceLabel=="1m 00s","distant patrol and extended endurance did not survive faction telemetry");
            drone.Age=startAge;
            own.trackingDatabase.Remove(distantTarget.persistentID);
            NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(distantTarget.gameObject);
            map.Center=new Vector2(drone.Position.x,drone.Position.z);
            var goal=new Vector3(320,y,390).ToGlobalPosition();
            map.OnPointerClick(Pointer(map,goal,PointerEventData.InputButton.Right));
            Check(Mathf.Abs(drone.Patrol.x-goal.x)<5&&Mathf.Abs(drone.Patrol.z-goal.z)<5,"F7 patrol point missed or command was refused");
            map.Fit();
            Check(!float.IsNaN(map.Center.x)&&ReconDrones.Order(enemy,new[]{drone.Id},distant).Contains("faction")&&
                ReconDrones.Order(own,new[]{drone.Id},new GlobalPosition(float.NaN,0,0)).Contains("on the map")&&
                Mathf.Abs(drone.Patrol.x-goal.x)<5,"F7 framing, hostile order rejection or point validation failed");
            byte[] snapshot=DroneNetwork.Snapshot(own);
            Check(DroneNetwork.Decode(snapshot,own,out var copied)&&copied.Length==1&&copied[0].Id==drone.Id&&
                !DroneNetwork.Decode(snapshot,enemy,out _)&&!DroneNetwork.Decode(snapshot.Take(snapshot.Length-1).ToArray(),own,out _),
                "telemetry identity, validation or faction ownership failed");
            canvas.SetActive(false);
            Note("PASS F7 patrol beyond the former radius, endurance-aware strike acceptance, low-endurance advisory, nearby reordering and faction telemetry.");

            var reportable=IndirectChecks068.Spawn(4,new Vector3(180,y+.1f,180),enemy);
            var hidden=IndirectChecks068.Spawn(4,new Vector3(-450,y+.1f,240),enemy);
            var longRange=IndirectChecks068.Target(new Vector3(3800,y+.1f,3650),enemy);
            var barrier=GameObject.CreatePrimitive(PrimitiveType.Cube);
            barrier.name="Recon sight obstruction";
            barrier.layer=PhysicsLayers.Statics;
            barrier.transform.position=new Vector3(-180,y+250,180);
            barrier.transform.localScale=new Vector3(8,500,850);
            Physics.SyncTransforms();
            await WaitFor(()=>own.trackingDatabase.ContainsKey(reportable.Vehicle.persistentID),
                "unobstructed stealth recon team absent from native reports",12);
            await WaitFor(()=>own.trackingDatabase.ContainsKey(longRange.persistentID),"extended thermal scan did not report the distant vehicle",12f);
            Check(!own.trackingDatabase.ContainsKey(hidden.Vehicle.persistentID),"thermal scan ignored terrain obstruction");
            Check(!enemy.trackingDatabase.ContainsKey(hidden.Vehicle.persistentID),"enemy feed contained unrelated sightings");
            float peakLoad=await launchLoad;
            var point=drone.Position.ToLocalPosition();
            Check(point.y>y+80&&drone.View.Cruising,"drone did not unfold and transition to safe cruise: "+point);
            Check(!drone.View.Effects.Emitting&&drone.View.Root.Find("Dual optical gimbal")!=null,
                "launch effects persisted into cruise or the new optics failed to load");
            Capture("drone079-flight.png",drone.View.Root,new Vector3(1.65f,1.29f,1.82f));
            Capture("drone086-optics.png",drone.View.Root,new Vector3(-1.26f,-.60f,1.67f),new Vector3(0,-.08f,.13f));
            Note($"PASS new folding model, exhaust start/stop, two spatial audio clips and per-tube visuals. Peak sampled load {peakLoad:F2} g.");
            Note("PASS extended thermal vehicle contact, exposed infantry spotting, and wall occlusion.");

            await WaitFor(()=>drone.Loiter,"drone did not fly to F7 patrol and establish loiter",25);
            Vector3 relative=drone.Position.ToLocalPosition()-drone.Patrol.ToLocalPosition();
            relative.y=0;
            Check(relative.magnitude<230f,"loiter engaged outside the vicinity of the selected point");
            for(int i=0;i<2;i++)
            {
                await UniTask.Delay(1200);
                ReconDroneRack.ReleaseTrigger(aircraft);
                MenuFlightSafety.AllowFire(false,false);
                managerLive.Fire();
            }
            Check(ReconDrones.For(own).Count()==3&&station.GetAmmoTotal()==0,"three tubes did not each consume one stored drone");
            Check(ReconDroneRack.Launch(aircraft,station.Number).Contains("empty")&&ReconDrones.For(own).Count()==3,
                "empty pod launched a fourth drone");
            await CheckNativeTarget(drone,reportable,enemy);
            if(Environment.GetCommandLineArgs().Contains("--infantry-drone083"))
            {
                await CheckStrike(ui,map,player,own,enemy,hidden.Vehicle,y);
                await CheckInternalLaunch(player,own,y,"trainer",ReconDroneRack.BayMount);
                await CheckInternalLaunch(player,own,y,"QuadVTOL1",ReconDroneRack.PalletMount);
            }
            else
            {
                foreach(var live in ReconDrones.For(own).ToArray())live.Age=DroneFlight.Duration;
                await WaitFor(()=>!ReconDrones.For(own).Any(),"drone endurance did not retire active map/visual records");
                Check(DroneNetwork.Decode(DroneNetwork.Snapshot(own),own,out var empty)&&empty.Length==0,"expiry left stale drone telemetry");
                Note("PASS expiry clears drone records and telemetry.");
            }
            NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(longRange.gameObject);
            Object.Destroy(barrier);
            Object.Destroy(uiHolder);
            property.SetValue(player,null,null);
            Note("PASS arrival and loiter, all three tubes consumed exactly once, empty-store rejection.");
        }
    }
}

