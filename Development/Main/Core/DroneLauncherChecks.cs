using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static class DroneLauncherChecks
    {
        private static string PathTo(string file)=>Path.Combine(BepInEx.Paths.GameRootPath,file);
        private static void Record(string text)=>File.AppendAllText(PathTo("msv-checks.txt"),text+"\n");
        private static void Check(bool ok,string message)
        {
            if(!ok){Record("FAIL "+message);throw new Exception("MSV: "+message);}
            Record("PASS "+message);
        }

        private static GroundVehicle Spawn(string key,Vector3 position,FactionHQ hq)
        {
            var def=Encyclopedia.i.vehicles.Single(d=>d.jsonKey==key);
            var u=Spawner.i.SpawnVehicle(def.unitPrefab,position.ToGlobalPosition(),Quaternion.identity,
                Vector3.zero,null,"Launcher fixture",1,true,null);
            u.HQ.Value=hq;
            UnitRegistry.persistentUnitLookup[u.persistentID]=new PersistentUnit(u,u.persistentID);
            u.enabled=false;
            foreach(var p in u.GetAllParts())if(p?.rb!=null){p.rb.isKinematic=true;p.rb.useGravity=false;}
            foreach(var t in u.GetComponentsInChildren<Turret>(true))t.enabled=false;
            return u;
        }

        private static void Stale(FactionHQ hq,Unit unit,Vector3 point)
        {
            var report=new TrackingInfo(unit);
            report.UpdateInfo(point.ToGlobalPosition());
            report.lastSpottedTime=Time.timeSinceLevelLoad-12f;
            hq.trackingDatabase[unit.persistentID]=report;
        }

        private static void Photo(string name,Transform root,Vector3 eye,Vector3 at)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            var camera=new GameObject("Drone kit review").AddComponent<Camera>();
            camera.enabled=false;
            camera.fieldOfView=38;
            camera.farClipPlane=50;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.27f,.36f,.42f,1);
            camera.transform.position=root.TransformPoint(eye);
            camera.transform.LookAt(root.TransformPoint(at));
            var target=new RenderTexture(1280,800,24);
            var old=RenderTexture.active;
            var image=new Texture2D(1280,800,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;camera.Render();RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,1280,800),0,0);image.Apply();
                File.WriteAllBytes(PathTo(name+".png"),image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=null;RenderTexture.active=old;target.Release();
                Object.Destroy(image);Object.Destroy(target);Object.Destroy(camera.gameObject);
            }
        }

        private static async UniTask AircraftCheck(FactionHQ own,Unit lost,Vector3 position,bool bay=false)
        {
            string key=bay?"trainer":"UtilityHelo1";
            var mount=bay?ReconDroneRack.BayMount:ReconDroneRack.Mount;
            var def=Encyclopedia.i.aircraft.First(d=>d.jsonKey==key);
            var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            int pylon=Array.FindIndex(sets,set=>set.weaponOptions.Contains(mount));
            var loadout=LoadoutWeaponSlots.Create(sets.Select((set,i)=>i==pylon?mount:null).ToList());
            var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),position.ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,null,own,key+" recon fixture",1,1);
            a.HQ.Value=own;
            UnitRegistry.persistentUnitLookup[a.persistentID]=new PersistentUnit(a,a.persistentID);
            await UniTask.Delay(230);
            try{a.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException error){if(!error.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            foreach(var part in a.GetAllParts())if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
            foreach(var sensor in a.GetComponentsInChildren<TargetDetector>(true))sensor.enabled=false;
            var pod=a.weaponStations.First(s=>s.Weapons.Any(w=>w is ReconDroneRack));
            int initial=pod.GetAmmoTotal();
            Check(initial==mount.ammo,key+" retains all rounds without demand");
            Stale(own,lost,lost.transform.position);
            float until=Time.time+(bay?16f:5f);
            while(Time.time<until&&pod.GetAmmoTotal()==initial)await UniTask.Yield();
            await UniTask.Delay(1500);
            Record($"AI ready {AIReconStore.Autonomous(a)} piloted {a.pilots.Length} stores {DroneDispatch.Stores.Count} rounds {pod.GetAmmoTotal()} alt {a.radarAlt:F0}");
            var scout=ReconDrones.For(own).FirstOrDefault(d=>d.Automatic?.Contact==lost.persistentID.Id&&d.Scouting);
            Check(scout!=null&&pod.GetAmmoTotal()==initial-1,key+" AI spends one real round");
            ReconDrones.Order(own,new[]{scout.Id},a.GlobalPosition());
            Check(!scout.Scouting&&scout.Automatic==null,"Manual map order takes over");
            own.trackingDatabase.Remove(lost.persistentID);
        }

        internal static async UniTask Run(FactionHQ own,FactionHQ enemy,float y,GameObject floor)
        {
            File.WriteAllText(PathTo("msv-checks.txt"),"Offline drone launcher fixture\n");
            Check(DroneDispatch.InRange(15000f*15000f,false)&&!DroneDispatch.InRange(15001f*15001f,false)&&
                !DroneDispatch.InRange(2999f*2999f,true),"Dispatch boundaries");
            Check(DroneDispatch.Slots(.5f,0,1,2)==1&&DroneDispatch.Slots(5,0,1,2)==2&&
                DroneDispatch.Slots(1,.8f,1,2)==2&&DroneDispatch.Slots(1,0,3,2)==2,"Game rating and pair limits");
            floor.transform.localScale=new Vector3(35000,.5f,35000);
            var surface=new Material(ModelAssets.Material){mainTexture=Texture2D.whiteTexture};
            if(surface.HasProperty("_BaseMap"))surface.SetTexture("_BaseMap",Texture2D.whiteTexture);
            surface.color=new Color(.27f,.3f,.27f);
            floor.GetComponent<Renderer>().sharedMaterial=surface;
            Physics.SyncTransforms();
            foreach(var sensor in Object.FindObjectsByType<TargetDetector>(FindObjectsSortMode.None))sensor.enabled=false;
            var origin=new Vector3(0,y,0);
            // The camera can trigger a floating-origin shift during this long fixture.
            var center=origin.ToGlobalPosition();
            var crew=IndirectChecks068.Spawn(Array.FindIndex(Catalog.Specs,s=>s.Key==GroundDroneLauncher.TeamKey),
                origin+Vector3.up*.12f,own);
            var team=crew.GetComponent<GroundDroneLauncher>();
            var target=Spawn("Truck2-L",origin+new Vector3(0,1.22f,7250),enemy);
            var last=origin+new Vector3(400,1.22f,7400);
            var lastReport=last.ToGlobalPosition();
            Stale(own,target,last);
            await UniTask.Delay(1000);
            Check(team!=null&&crew.AliveCount==6&&!team.SettingUp,"Six carriers respect hold fire");
            foreach(var sensor in Object.FindObjectsByType<TargetDetector>(FindObjectsSortMode.None))sensor.enabled=false;
            Stale(own,target,lastReport.ToLocalPosition());
            Record($"Crew HQ {crew.Vehicle.NetworkHQ==own} target {target.NetworkHQ==enemy} team ground {crew.Mode} server {crew.Server} registered {DroneDispatch.Ground.Contains(team)}");
            var camera=Camera.main;
            if(camera!=null)camera.transform.position=center.ToLocalPosition()+new Vector3(3,3,6);
            Photo("team-carry",team.transform,new Vector3(5,4,-7.3f),Vector3.up);
            crew.HoldFire=false;
            await UniTask.Delay(1900);
            Check(team.SettingUp,"Team reserves a lost report");
            crew.HoldFire=true;
            await UniTask.Delay(200);
            Check(!team.SettingUp&&team.Fired==0&&!DroneDispatch.Active.Any(j=>j.Contact==target.persistentID.Id),
                "Interrupted setup releases the reservation and preserves the kit");
            crew.HoldFire=false;
            float until=Time.time+23f;
            int shot=0;
            while(Time.time<until&&team.Fired==0)
            {
                if(shot<3&&team.Elapsed>new[]{4.8f,7.94f,10.43f}[shot])
                {
                    Record($"Setup {team.Elapsed:F1} "+string.Join(" ",crew.Members.Select(m=>crew.transform.InverseTransformPoint(m.Part.transform.position).ToString("F1"))));
                    Photo("team-"+shot,team.transform,new Vector3(3.75f,2.7f,4.4f),Vector3.up*.97f);
                    shot++;
                }
                await UniTask.Yield();
            }
            Record($"Scout target {target.persistentID.Id} stale {own.trackingDatabase.TryGetValue(target.persistentID,out var known)&&!known.Observed()} demand {DroneDispatch.Demand(own,crew.Vehicle.GlobalPosition())}, mode {crew.Mode}, moving {crew.HasDestination}, hold {crew.HoldFire}");
            Record($"Team fired={team.Fired} ready={team.SettingUp} time={team.Elapsed} reports={own.trackingDatabase.Count} flights={ReconDrones.For(own).Count()}");
            await UniTask.Delay(160);
            Photo("team-launch",team.transform,new Vector3(6.7f,3.2f,4.1f),Vector3.up*1.1f+Vector3.forward*.67f);
            var scout=ReconDrones.For(own).FirstOrDefault(d=>d.Scouting);
            Check(team.Fired==1&&scout!=null&&scout.ReconOnly,"Assemble and release one team drone");
            Check(DroneDispatch.DistanceSquared(scout.Patrol,lastReport)<1,"Use last fix instead of hidden position");
            Check(DroneNetwork.Decode(DroneNetwork.Snapshot(own),own,out var mirrors)&&mirrors.Any(d=>d.Scouting&&d.ReconOnly),"Host flight packet round trip");
            await UniTask.Delay(3800);
            Check(scout.CruiseSpeed==82&&scout.CruiseHeight==1000&&scout.Position.y>center.y+18f,"High maximum cruise departure");
            origin=center.ToLocalPosition();
            var trucks=new[]{"STRIKE","MIXED","RECON"}.Select((mode,i)=>
                Spawn("LEO_MSV_DRONE_"+mode,origin+new Vector3(30+86*i,1.22f,0),own).GetComponent<GroundDroneLauncher>()).ToArray();
            Check(trucks[0].Count==5&&Enumerable.Range(0,5).Count(i=>trucks[1].Scout(i))==2&&
                Enumerable.Range(0,5).All(i=>!trucks[0].Scout(i)&&trucks[2].Scout(i)),"Strike, Mixed and Recon inventories");
            var aa=Spawn("6x6_1_AA",origin+new Vector3(8500,1.1f,0),enemy);
            var low=Spawn("Truck2-L",origin+new Vector3(-7500,1.22f,500),enemy);
            var far=Spawn("Truck2-L",origin+new Vector3(-16000,1.22f,0),enemy);
            Record($"Defense {aa.persistentID.Id} role {aa.definition.roleIdentity.antiAir} value {aa.definition.value}, ordinary {low.persistentID.Id}, far {far.persistentID.Id}");
            foreach(var sensor in Object.FindObjectsByType<TargetDetector>(FindObjectsSortMode.None))sensor.enabled=false;
            float start=Time.time;
            bool preview=false;
            while(Time.time-start<12f)
            {
                IndirectChecks068.Observe(own,aa);IndirectChecks068.Observe(own,low);IndirectChecks068.Observe(own,far);
                if(!preview&&trucks[1].Elapsed>1.92f)
                {
                    Photo("msv-mixed",trucks[1].transform,new Vector3(9,4.8f,-8.7f),new Vector3(0,1,0));
                    preview=true;
                }
                await UniTask.Delay(150);
            }
            var flights=ReconDrones.For(own).ToArray();
            foreach(var d in flights)Record($"Flight {d.Id} automatic={d.Automatic?.Contact} strike={d.StrikeTargetId} state={d.State}");
            Record($"Native HE {DroneImpact.Native?.unitPrefab.GetComponent<Missile>()?.GetYield()} / trucks {string.Join(",",trucks.Select(t=>t.Fired))} / flights {flights.Length}");
            Check(flights.Count(d=>d.StrikeTargetId==aa.persistentID.Id)==2&&flights.Count(d=>d.StrikeTargetId==low.persistentID.Id)==1&&
                flights.All(d=>d.StrikeTargetId!=far.persistentID.Id)&&trucks[0].Fired!=0&&trucks[1].Fired!=0,"Two launchers share a pair, one ordinary strike and no out-of-range shots");
            Check(flights.Count(d=>d.Scouting)==1&&trucks[2].Fired==0,"No duplicated scout");
            own.trackingDatabase.Remove(far.persistentID);
            // Advance just the transit section of the fixture. The real scan and steering run on the next frames.
            scout.Position=(lastReport.ToLocalPosition()+new Vector3(0,1000,-3880)).ToGlobalPosition();
            scout.Heading=0;scout.Pitch=0;scout.Velocity=Vector3.forward*82;
            scout.NextScan=scout.NextTerrain=0;
            float minimum=float.MaxValue;
            float untilWatch=Time.time+12f;
            while(Time.time<untilWatch)
            {
                minimum=Mathf.Min(minimum,Mathf.Sqrt(DroneDispatch.DistanceSquared(scout.Position,scout.Patrol)));
                await UniTask.Yield();
            }
            Record($"Orbit min {minimum:F0}, speed {scout.Speed:F1}, patrol {scout.Patrol}, observed {own.trackingDatabase[target.persistentID].Observed()}");
            Check(scout.Loiter&&minimum>=3000&&scout.CruiseSpeed==43,"Watch orbit respects the minimum distance");
            Check(own.trackingDatabase[target.persistentID].Observed()&&
                DroneDispatch.DistanceSquared(scout.Patrol,target.GlobalPosition())<4,"Native optics reacquire and follow the real fix");
            origin=center.ToLocalPosition();
            var convoy=Spawn("Truck2-L",origin+new Vector3(0,1.22f,-12500),enemy);
            var escort=Spawn("Truck2-L",origin+new Vector3(240,1.22f,-12500),enemy);
            await UniTask.Delay(500);
            foreach(var sensor in Object.FindObjectsByType<TargetDetector>(FindObjectsSortMode.None))sensor.enabled=false;
            Stale(own,convoy,convoy.transform.position);
            Stale(own,escort,escort.transform.position);
            Record($"Convoy at {convoy.GlobalPosition()} from {crew.Vehicle.GlobalPosition()}. Reports {convoy.persistentID.Id}/{escort.persistentID.Id}");
            // Other jobs can still be elevating, or cooling down from the earlier test.
            for(int t=0;t<10;t++)
            {
                await UniTask.Delay(1000);
                Record($"Convoy +{t+1}s, trucks "+string.Join(" ",trucks.Select(l=>$"{l.Fired}/{l.Slot}"))+
                    ", scouts "+string.Join(" ",DroneDispatch.Active.Where(job=>job.Scout).Select(job=>$"{job.Contact}/{job.Flight?.Id}"))+
                    ", observed "+string.Join(" ",new[]{convoy,escort}.Select(u=>own.trackingDatabase.TryGetValue(u.persistentID,out var r)?r.Observed().ToString():"none"))+
                    ", strikes "+string.Join(" ",DroneDispatch.Active.Where(job=>!job.Scout).Select(job=>job.Contact.ToString())));
            }
            var near=ReconDrones.For(own).Where(d=>d.Scouting&&DroneDispatch.DistanceSquared(d.Patrol,convoy.GlobalPosition())<500*500).ToArray();
            Check(near.Length==1&&near[0].ReconOnly,"One truck scout covers two neighboring reports");
            Check(DroneStrike.Assign(own,near[0].Id,aa.persistentID.Id).Contains("reconnaissance equipment"),
                "Unarmed ground scouts reject attack orders");
            await AircraftCheck(own,far,center.ToLocalPosition()+new Vector3(-10600,400,0));
            origin=center.ToLocalPosition();
            var east=Spawn("Truck2-L",origin+new Vector3(16450,1.22f,3400),enemy);
            await AircraftCheck(own,east,origin+new Vector3(11300,550,3400),true);
            Record("END");
        }
    }
}
