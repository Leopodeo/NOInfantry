using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class InsertionChecks
    {
        private static void Check(bool value,string message){if(!value)throw new Exception(message);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"insertion-validation.txt"),text+"\n");Plugin.Log.LogInfo("INSERTION "+text);}
        internal static async UniTask Run()
        {
            var probe=Environment.GetCommandLineArgs().Contains("--infantry-motion-metrics")?new GameObject("Cabin motion regression").AddComponent<CabinMotionProbe>():null;
            bool dense=Environment.GetCommandLineArgs().Contains("--infantry-dense");
            bool intact=dense||Environment.GetCommandLineArgs().Contains("--infantry-intact");
            int oldCapacity=Plugin.TarantulaSeats.Value;
            try
            {
            if(dense)Plugin.TarantulaSeats.Value=40;
            bool rope=Environment.GetCommandLineArgs().Contains("--infantry-rope-recovery-test");
            float ropeHeight=Environment.GetCommandLineArgs().Contains("--infantry-agreed-rope052")?30f:12f;
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"insertion-validation.txt"),"Native controlled mixed-manifest "+(rope?"Ibis fast-rope":"three-squad hot-drop")+" fixture; not ordinary pilot, multiplayer or all-terrain acceptance.\n");
            var def=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains(rope&&!Environment.GetCommandLineArgs().Contains("--infantry-tarantula-fixture")?"Ibis":"Tarantula"));var loadout=new Loadout();int mounts=0;
            foreach(var set in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
            {bool take=CargoConfiguration.Extra(set)&&mounts<(dense?3:rope?1:2);loadout.WeaponSlots().Add(take?Catalog.CargoMounts[6]:null);if(take)mounts++;}
            RaycastHit ground;Check(Physics.Raycast(new Vector3(240,5000,0),Vector3.down,out ground,10000,WalkSurface.Mask),"No insertion test ground.");
            var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),(ground.point+Vector3.up*(rope?ropeHeight:4.7f)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Insertion recovery fixture",1,1);
            await UniTask.Delay(200);TransportOverhaulChecks.Register(a);
            if(rope&&Environment.GetCommandLineArgs().Contains("--infantry-all-portals"))DoorRouting.Set(a,DoorOperation.Rope,4);
            foreach(var old in Camera.allCameras.Where(c=>c.CompareTag("MainCamera")))old.tag="Untagged";
            var observer=new GameObject("Insertion fixture main view").AddComponent<Camera>();observer.tag="MainCamera";observer.depth=100;observer.transform.position=a.transform.position+a.transform.right*10-a.transform.forward*12+Vector3.up*3;observer.transform.LookAt(a.transform.position-Vector3.up*3);
            if(rope){foreach(var body in a.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;F.Set(a,"radarAlt",ropeHeight);}
            if(rope&&DoorRouting.Options(a,DoorOperation.Rope).Contains(0))foreach(var ramp in Dismount.RampDoors(a).OfType<CargoRamp>()){var part=F.Get<AeroPart>(ramp,"rampPart");part.rb.isKinematic=false;part.rb.useGravity=true;}
            try{a.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(CombatHUD.i!=null||!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            await UniTask.Delay(250);foreach(var c in Transport.Fresh(a))c.GetComponent<CabinPassengers>().Ensure();
            var s=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,(ground.point+Vector3.right*15).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Returned survivors",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(100);if(!intact)s.Members[7].Part.TakeDamage(1000,0,1,0,0,PersistentID.None);uint id=s.Vehicle.persistentID.Id;s.SetMode(SquadMode.Carried,a.persistentID.Id,mounts*8);
            await UniTask.Delay(150);int before=Transport.SeatsUsed(a);Check(before==mounts*8+(intact?8:7),"Initial mixed manifest count incorrect.");
            Record("Manifest before: "+InfantryManifest.Describe(a).Replace("\n","; "));
            if(dense)
            {
                var layout=Cabin.For(a);Check(layout.Seats>=32,"Dense Tarantula cannot seat four intact squads.");
                var seats=Enumerable.Range(0,32).Select(layout.Seat).ToArray();Check(seats.All(p=>p.z>layout.Rear&&p.z<layout.Front&&Mathf.Abs(p.x)>.6f),"Dense seated passengers occupy the ramp or middle aisle.");
                for(int i=0;i<seats.Length;i++)for(int j=i+1;j<seats.Length;j++)Check(Vector3.Distance(seats[i],seats[j])>.5f,"Dense seats overlap.");
                TransportOverhaulChecks.Capture(a,"tarantula-32-seated");Record("PASS: 32 measured bench seats inside the Tarantula cabin with clear center aisle and ramp.");
            }
            var loaded=s.Members[0].Part.GetComponentInChildren<Animation>(true);Check(loaded!=null&&loaded["FastRope"]!=null&&loaded["Board"]!=null&&loaded["TurnLeft"]!=null,"New authored animation bundle did not load.");
            if(rope)Check(s.Members[0].Part.GetComponentsInChildren<Transform>(true).Any(n=>n.name=="Weapon"),"New weapon-sling bone did not load.");
            if(!rope)Transport.SetHotDrop(a.persistentID.Id,true);
            var doorNodes=a.GetAllParts().Where(p=>p!=null).SelectMany(p=>p.GetComponentsInChildren<Transform>(true)).Where(t=>t.name=="slidingDoor_L"||t.name=="slidingDoor_R"||t.name=="door_L"||t.name=="door_R").Distinct().ToArray();
            var doorStart=doorNodes.Select(t=>t.localPosition).ToArray();Vector3 portalBefore=Vector3.zero;
            if(rope){Check(IbisDoors.Portal(a,-1,out portalBefore),"Missing fixed Ibis portal.");portalBefore=a.transform.InverseTransformPoint(portalBefore);}
            bool ai=Plugin.AllowAIAircraftInfantry.Value;Plugin.AllowAIAircraftInfantry.Value=true;
            string result;try{result=InfantryManifest.Release(a,rope?Insertion.Rope:Insertion.Ground);}finally{Plugin.AllowAIAircraftInfantry.Value=ai;}
            Record("Command: "+result);await UniTask.Yield();
            var squads=Squad.Live.Where(t=>t.CarrierId==a.persistentID.Id&&(t.Mode==SquadMode.Deploying||t.Mode==SquadMode.Paradropping)).ToArray();
            Check(squads.Length==mounts+1&&Transport.Fresh(a).Length==0&&squads.Contains(s),"Unified release failed to include both mission cargo and returned squad exactly once.");
            float start=Time.time;float appliedDrift=0;bool recorded=false,captured=false,ropePose=false;var exits=new System.Collections.Generic.Dictionary<string,Tuple<int,float>>();
            while(squads.Any(t=>t.Mode!=SquadMode.Ground)&&Time.time-start<100f)
            {
                if(!rope)TransportOverhaulChecks.Landed(a);
                if(rope&&Environment.GetCommandLineArgs().Contains("--infantry-rope-drift-test")&&Time.time-start>5f&&Time.time-start<10f){RepairChecks.MoveAircraft(a,a.transform.right*Time.deltaTime);appliedDrift+=Time.deltaTime;}
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                if(!rope&&squads.All(t=>t.Deployment!=null&&t.Deployment.Ready)&&!recorded)
                {
                    Check(squads.Select(t=>t.Deployment.BatchId).Distinct().Count()==1,"Mixed squads split into separate unload sessions.");
                    Check(squads.All(t=>t.Deployment.HotDrop),"Safe open fixture did not select hot-drop profile.");
                    Check(squads.Sum(t=>t.Deployment.GuardSides.Count(side=>side!=0))==2,"Three squads did not share exactly two guards.");
                    using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream)){SquadNet.WriteState(writer,SquadState.Capture(s));stream.Position=0;var copy=SquadNet.ReadState(new BinaryReader(stream));Check(copy.Deployment.HotDrop&&stream.Position==stream.Length,"Hot-drop profile did not survive the network codec.");}
                    Record("PASS: one shared hot-drop session for three mixed squads; exactly two guards; profile round-trips through protocol 22.");recorded=true;
                }
                if(rope)foreach(var t in squads.Where(t=>t.Flight!=null))for(int i=0;i<t.Flight.Members.Length;i++){var m=t.Flight.Members[i];if(m.ExitTime>0&&m.Phase!=FlightPhase.Waiting)exits[t.Vehicle.persistentID.Id+":"+i]=Tuple.Create(m.ExitLane,m.ExitTime);}
                if(rope&&squads.Any(t=>t.Flight!=null&&t.Flight.Roping>0))
                {
                    Vector3 portal;Check(IbisDoors.Portal(a,-1,out portal)&&Vector3.Distance(portalBefore,a.transform.InverseTransformPoint(portal))<.01f,"Sliding panel dragged the rope portal.");
                    Check(doorNodes.Length==2&&doorNodes.Select((t,i)=>Vector3.Distance(t.localPosition,doorStart[i])>1f).All(v=>v),"Rope released before both actual sliding door panels opened.");
                    foreach(var t in squads.Where(t=>t.Flight!=null))for(int i=0;i<t.Members.Length;i++)if(t.Flight.Members[i].Phase==FlightPhase.Roping){Check(!t.CanFire(t.Members[i].Weapon),"Roping soldier may fire.");var animation=t.Members[i].Part.GetComponentInChildren<Animation>(true);ropePose|=animation.IsPlaying("FastRope");
                        if(t.Flight.Members[i].Age>.5f){Vector3 grip,tangent;if(PhysicalRopes.MemberGrip(t,i,out grip,out tangent)){var hands=t.Members[i].Part.GetComponentsInChildren<Transform>(true).Where(n=>n.name.StartsWith("Rope hand grip")).ToArray();if(hands.Length==2)foreach(var hand in hands)Check(Vector3.Distance(hand.position,grip)<.40f,"Hand IK is detached from the simulated cable: "+Vector3.Distance(hand.position,grip)+" hand="+hand.position+" grip="+grip+" feet="+t.Members[i].Part.transform.position+" age="+t.Flight.Members[i].Age);}}
}
                    if(!captured&&squads.Any(t=>t.Flight!=null&&t.Flight.Members.Any(m=>m.Phase==FlightPhase.Roping&&m.ExitLane==1&&m.Age>1.2f))){Capture(a,ground.point,"ibis-fast-rope-"+Plugin.Version+".png");captured=true;Record("Actual rope renderers while active="+UnityEngine.Object.FindObjectsOfType<LineRenderer>().Count(l=>l.enabled&&(l.name.StartsWith("Deployed infantry fast rope")||l.name.StartsWith("Physical Ibis rope"))));}
                }
                if(!rope&&!captured&&Time.time-start>12){Capture(a,ground.point,"tarantula-hot-drop-"+Plugin.Version+".png");TransportOverhaulChecks.Capture(a,"cabin-0.5.36-tarantula");captured=true;}
                Check(squads.All(t=>t.AliveCount>0),"Controlled safe insertion lost a squad.");await UniTask.Yield();
            }
            Check(squads.All(t=>t.Mode==SquadMode.Ground)&&s.AliveCount==(intact?8:7)&&s.Vehicle.persistentID.Id==id&&Transport.SeatsUsed(a)==0,"Insertion did not finish with survivors, original identity and empty cabin.");
            if(rope)
            {
                if(Environment.GetCommandLineArgs().Contains("--infantry-rope-drift-test")){Check(appliedDrift>4.5f,"Drift regression did not cross the old three-metre lock.");Record("PASS: all passengers completed after "+appliedDrift+"m of hover translation; no permanently stranded final passengers.");}
                float minCenter=float.MaxValue;for(int i=0;i<squads.Length;i++)for(int j=i+1;j<squads.Length;j++)minCenter=Mathf.Min(minCenter,Vector3.Distance(squads[i].transform.position,squads[j].transform.position));
                Check(minCenter>10f,"Different roped squads were assigned the same formation area: "+minCenter);Record("PASS: separate squad assembly areas; minimum center separation="+minCenter+"m.");
            }
            if(rope){foreach(int lane in new[]{-1,1}){var times=exits.Values.Where(e=>e.Item1==lane).Select(e=>e.Item2).OrderBy(e=>e).ToArray();Check(times.Length>=2,"Rope cadence fixture missed one lane.");for(int i=1;i<times.Length;i++)Check(times[i]-times[i-1]>=Mathf.Max(DeploymentTempo.Duration(Plugin.RopeReleaseInterval.Value),2f/Plugin.FastRopeDescentSpeed.Value)-.15f,"Passengers violated the configured per-rope cadence or physical headway.");}Record("PASS: measured native release times maintain configured cadence and physical headway on each rope across squads.");Check(captured&&ropePose,"New rope animation was not observed.");await UniTask.Delay(1800);Check(!PhysicalRopes.Deployed(a),"Ropes remained attached after passenger clearance.");Check(doorNodes.Select((t,i)=>Vector3.Distance(t.localPosition,doorStart[i])<.03f).All(v=>v),"Ibis doors did not close after the final passenger cleared.");}
            if(probe!=null)probe.Verify();
            Record("PASS: "+(rope?"both real aircraft side doors opened, fixed portals remained stable, authored FastRope played with fire blocked, two mixed squads landed and regrouped, panels closed after clearance":"three mixed squads completed shared hot-drop and regrouped")+"; original seven-survivor identity retained, no remaining/duplicate cargo. Elapsed="+(Time.time-start));
            }
            finally{Plugin.TarantulaSeats.Value=oldCapacity;}
        }
        private static void Capture(Aircraft a,Vector3 ground,string filename)
        {
            var obj=new GameObject("Insertion review camera");var camera=obj.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=60;camera.nearClipPlane=.1f;
            camera.transform.position=a.transform.position+a.transform.right*14-a.transform.forward*16+Vector3.up*5;camera.transform.LookAt((a.transform.position+ground)*.5f);
            var rt=new RenderTexture(1400,900,24);camera.targetTexture=rt;camera.Render();var previous=RenderTexture.active;RenderTexture.active=rt;var tex=new Texture2D(1400,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1400,900),0,0);tex.Apply();RenderTexture.active=previous;File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,filename),tex.EncodeToPNG());camera.targetTexture=null;rt.Release();UnityEngine.Object.Destroy(rt);UnityEngine.Object.Destroy(tex);UnityEngine.Object.Destroy(obj);
        }
    }
}
