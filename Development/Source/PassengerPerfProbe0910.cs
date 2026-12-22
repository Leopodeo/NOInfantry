using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using NuclearOption.Networking;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Test-only: real loaded native map, actual faction and cargo geometry.
    // Stationary, matched camera; no changes to weapons, targeting or flight behavior.
    internal static class PassengerPerfProbe0910
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"passenger0910.txt");
        private static void Record(string line){File.AppendAllText(Report,line+"\n");Plugin.Log.LogInfo("PASSENGER0910 "+line);}
        private static void Check(bool state,string text){if(!state)throw new InvalidOperationException(text);}
        private static async UniTask Trace(string name,float seconds)
        {
            FrameHitchCapture.LastPath=null;FrameHitchCapture.Start(seconds);
            float until=Time.realtimeSinceStartup+seconds+20;
            while((FrameHitchCapture.Active||FrameHitchCapture.LastPath==null)&&Time.realtimeSinceStartup<until)await UniTask.Yield();
            Check(!FrameHitchCapture.Active&&FrameHitchCapture.LastPath!=null,"Missing "+name+" trace");
            File.Copy(FrameHitchCapture.LastPath,Path.Combine(BepInEx.Paths.GameRootPath,"passenger0910-"+name+".csv"),true);
            Record(name+" trace complete");
        }
        private static async UniTask Observe(Aircraft a,float seconds)
        {
            float end=Time.realtimeSinceStartup+seconds;int previous=-1;bool previousDisabled=false;
            while(Time.realtimeSinceStartup<end&&a!=null){
                var fresh=Transport.Fresh(a);
                if(fresh.Length!=previous||a.disabled!=previousDisabled){
                    previous=fresh.Length;previousDisabled=a.disabled;
                    var cargo=a.weaponStations.SelectMany(x=>x.Weapons).OfType<MountedUnit>().Where(c=>c!=null&&Catalog.Is(c.definition)).ToArray();
                    Record("WATCH fresh="+fresh.Length+" raw="+cargo.Length+" ammo="+string.Join(",",cargo.Select(c=>c.ammo))+" fired="+string.Join(",",cargo.Select(c=>F.Get<bool>(c,"fired")))+" disabled="+a.disabled+" pos="+a.transform.position+" squads="+Squad.Live.Count+" partHP="+string.Join(",",a.GetAllParts().Where(p=>p!=null).Select(p=>p.hitPoints.ToString("F1"))));
                }
                await UniTask.Delay(500,ignoreTimeScale:true);
            }
        }
        internal static async UniTask Run(Mission mission,bool bake)
        {
            File.WriteAllText(Report,"Passenger performance test: native Inverno terrain, genuine mission HQ, stationary Mercator, no artificial platform.\n");
            await UniTask.Delay(TimeSpan.FromSeconds(8),ignoreTimeScale:true);
            Check(MissionManager.CurrentMission==mission&&MissionManager.IsRunning,"Real native mission not running");
            var faction=UnityEngine.Object.FindObjectsOfType<FactionHQ>().FirstOrDefault(h=>h.IsServer&&h.faction!=null&&FactionUniform.Parse(h.faction.factionName)==InfantryFactionLook.BDF);
            Check(faction!=null,"Real BDF faction absent");
            Record("Game map "+mission.MapKey+"; faction "+faction.faction.factionName+"; version "+Plugin.Version);
            if(bake)
            {
                bool wasBody=Plugin.IbisBodyModels.Value,wasHead=Plugin.IbisHeadModels.Value;
                var parent=new GameObject("Authored visual bake");
                try{
                    foreach(int mode in new[]{0,1,2}) {
                        Plugin.IbisBodyModels.Value=mode==0;
                        Plugin.IbisHeadModels.Value=mode!=2;
                        foreach(var role in new[]{Role.Rifle,Role.AntiTank,Role.MachineGun,Role.Manpads,Role.Sniper})
                        foreach(var look in new[]{InfantryFactionLook.BDF,InfantryFactionLook.PALA})
                        foreach(bool special in new[]{false,true}){
                            var watch=Stopwatch.StartNew();
                            var visual=SoldierAppearance.CreateVisual(role,parent.transform,look,special);
                            Check(visual!=null,"Missing authored visual "+role);
                            var meshes=string.Join(",",visual.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(r=>r.sharedMesh?.name));
                            Record($"BAKE {mode} {role} {look} {special} {watch.Elapsed.TotalMilliseconds:F1} ms {meshes}");
                            UnityEngine.Object.Destroy(visual);await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                        }
                    }
                }finally{Plugin.IbisBodyModels.Value=wasBody;Plugin.IbisHeadModels.Value=wasHead;UnityEngine.Object.Destroy(parent);}
                Record("BAKE COMPLETE");return;
            }
            int cargoN=Environment.GetCommandLineArgs().Contains("--infantry-passenger-empty0910")?0:15;
            var def=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Mercator"));
            var prefab=def.unitPrefab.GetComponent<Aircraft>();
            var sets=prefab.weaponManager.hardpointSets;int extra=Array.FindIndex(sets,CargoConfiguration.Extra);
            Check(extra>=0,"No native passenger slots");
            var loadout=new Loadout();foreach(var set in sets)loadout.WeaponSlots().Add(null);
            int team=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");Check(team>=0,"No standard passenger squad");
            for(int i=0;i<cargoN;i++)loadout.WeaponSlots()[extra+i]=Catalog.MountFor(team,false);
            Check(GameManager.GetLocalPlayer<Player>(out var player)&&player!=null,"Missing native local player");
            AccessTools.Property(typeof(Player),"HQ").SetValue(player,faction,null);
            var runway=UnityEngine.Object.FindObjectsOfType<Airbase>()
                .Where(a=>a.CurrentHQ==faction&&a.runways!=null).SelectMany(a=>a.runways)
                .Where(r=>r!=null&&r.Start!=null&&r.End!=null&&r.Length>=1000&&r.GetWidth()>=35)
                .OrderByDescending(r=>r.Length).ThenBy(r=>r.airbase.name,StringComparer.Ordinal).ThenBy(r=>r.index).FirstOrDefault();
            Check(runway!=null,"No valid real BDF runway");
            Vector3 center=(runway.Start.position+runway.End.position)*.5f;
            Vector3 direction=Vector3.ProjectOnPlane(runway.End.position-runway.Start.position,Vector3.up).normalized;
            Check(direction.sqrMagnitude>.5f,"Runway direction invalid");
            Check(Physics.Raycast(center+Vector3.up*100,Vector3.down,out var hit,400,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)&&hit.normal.y>.98f,"No real runway surface");
            Vector3 point=hit.point;var attitude=Quaternion.LookRotation(direction,Vector3.up);
            Record("Native BDF runway "+runway.airbase.name+"/"+runway.index+" center "+point+" heading "+direction+" standard squads "+cargoN);
            // The benchmark renders the same native world, cabin and graphics
            // without a changing faction-selection/HUD overlay in either version.
            foreach(var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>(true))
                if(canvas.isRootCanvas)canvas.enabled=false;
            foreach(var cam in Camera.allCameras){if(cam.CompareTag("MainCamera"))cam.tag="Untagged";cam.enabled=false;}
            var camera=new GameObject("Passenger matched camera").AddComponent<Camera>();camera.tag="MainCamera";camera.fieldOfView=65;
            camera.transform.position=point-direction*24+Vector3.up*7;camera.transform.LookAt(point+Vector3.up*5);
            await UniTask.Delay(TimeSpan.FromSeconds(3),ignoreTimeScale:true);
            var cold=Trace("cold",30);
            await UniTask.Delay(TimeSpan.FromSeconds(4),ignoreTimeScale:true);
            var watchSpawn=Stopwatch.StartNew();
            var aircraft=Spawner.i.SpawnAircraft(player,def.unitPrefab,loadout,1f,default,
                (point+Vector3.up*4.65f).ToGlobalPosition(),attitude,Vector3.zero,null,faction,"Stationary Mercator comparison",1f,1f);
            // Stabilize the stationary render test before its first physics step.
            foreach(var body in aircraft.GetAllParts().Where(p=>p?.rb!=null).Select(p=>p.rb).Distinct()){body.isKinematic=true;body.useGravity=false;}
            if(aircraft.rb!=null){aircraft.rb.isKinematic=true;aircraft.rb.useGravity=false;}
            Physics.SyncTransforms();
            Record("Native spawn returned in "+watchSpawn.Elapsed.TotalMilliseconds.ToString("F1")+" ms");
            aircraft.HQ.Value=faction;TransportOverhaulChecks.Register(aircraft);
            if(aircraft.pilots!=null)foreach(var pilot in aircraft.pilots)if(pilot!=null)pilot.enabled=false;
            await UniTask.Delay(300,ignoreTimeScale:true);
            foreach(var body in aircraft.GetAllParts().Where(p=>p?.rb!=null).Select(p=>p.rb).Distinct()){body.isKinematic=true;body.useGravity=false;}
            TransportOverhaulChecks.Landed(aircraft);
            foreach(var other in Camera.allCameras)if(other!=camera){if(other.CompareTag("MainCamera"))other.tag="Untagged";other.enabled=false;}
            camera.tag="MainCamera";camera.enabled=true;
            foreach(var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>(true))if(canvas.isRootCanvas)canvas.enabled=false;
            int actual=Transport.Fresh(aircraft).Length;
            Check(actual==cargoN,"Unexpected native cargo count "+actual);
            // Inside aft hold, looking along cabin toward front. Show seated passengers.
            var cabin=Cabin.For(aircraft);camera.transform.position=aircraft.transform.TransformPoint(new Vector3(0,cabin.Floor+1.5f,cabin.Rear-.5f));
            camera.transform.LookAt(aircraft.transform.TransformPoint(new Vector3(0,cabin.Floor+.8f,cabin.Front)));
            Record("Native cargo squads "+actual+" seats="+(actual*8)+"; actual position="+aircraft.transform.position+"; floor="+point.y);
            var observed=Observe(aircraft,60);
            await cold;
            foreach(var canvas in UnityEngine.Object.FindObjectsOfType<Canvas>(true))
                if(canvas.isRootCanvas)canvas.enabled=false;
            await Trace("steady",25);
            var checkSeats=new Cabin.SeatPose(aircraft);
            for(int i=0;i<120;i++){
                checkSeats.At(Catalog.Specs[team],i,out var pos,out float yaw,out bool standing);
                Check((pos-Cabin.Seat(aircraft,i)).sqrMagnitude<1e-8f&&Mathf.Abs(yaw-Cabin.SeatYaw(aircraft,i))<.0001f&&standing==Cabin.Standing(aircraft,i),"Seat pose snapshot differs from original at "+i);
            }
            Record("PASS snapshot agrees with original 120 seat positions and yaw");
            var seats=Transport.Fresh(aircraft).SelectMany(teamMount=>{
                var v=teamMount.GetComponent<CabinPassengers>();v.Ensure();
                return F.Get<GameObject[]>(v,"views")??new GameObject[0];
            }).ToArray();
            Check(seats.Length==cargoN*8&&seats.All(x=>x!=null&&x.activeInHierarchy),"Rendered seat count mismatch "+seats.Length);
            Check(seats.Select(x=>x.transform.position).Distinct().Count()==seats.Length,"Overlapping visual seat coordinates");
            Record("PASS native loaded passengers distinct and visible: "+seats.Length);
            if(cargoN>0){
                foreach(var sample in seats.Take(16)){
                    foreach(var mesh in sample.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        Record("VISUAL "+mesh.name+" "+mesh.sharedMesh?.name+" "+mesh.sharedMesh?.vertexCount);
                }
                TransportReadiness.Set(aircraft,true);
                await UniTask.Delay(TimeSpan.FromSeconds(2),ignoreTimeScale:true);
                Check(TransportReadiness.Ready(aircraft),"Readiness transition failed");
                TransportReadiness.Set(aircraft,false);
                await UniTask.Delay(TimeSpan.FromSeconds(2),ignoreTimeScale:true);
                Record("PASS native cabin stand/sit readiness transition");
            }
            Check(!aircraft.disabled,"Test aircraft became disabled");
            ScreenCapture.CaptureScreenshot(Path.Combine(BepInEx.Paths.GameRootPath,"passenger0910.jpg.png"));
            await UniTask.Delay(1500,ignoreTimeScale:true);
            Record("PERFORMANCE COMPLETE");
        }
    }
}
