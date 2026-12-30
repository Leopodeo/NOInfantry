using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class TransportOverhaulChecks
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string message){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"transport-overhaul.txt"),message+"\n");Plugin.Log.LogInfo("TRANSPORT "+message);}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"transport-overhaul.txt"),"Native controlled parallel pickup / cabin continuity / extra cargo fixture. Not normal UI or remote acceptance.\n");
            bool chimera=Environment.GetCommandLineArgs().Contains("--infantry-chimera-fixture");if(chimera)await ChimeraChecks.Load();
            bool ibis=Environment.GetCommandLineArgs().Contains("--infantry-ibis-fixture");string name=chimera?"Chimera":ibis?"Ibis":"Tarantula";
            var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains(name));var prefab=definition.unitPrefab.GetComponent<Aircraft>();
            var empty=new Loadout();foreach(var set in prefab.weaponManager.hardpointSets)empty.WeaponSlots().Add(null);
            RaycastHit floor;Check(Physics.Raycast(new Vector3(240,5000,0),Vector3.down,out floor,10000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask),"No transport fixture ground.");
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,empty,1,default(LiveryKey),(floor.point+Vector3.up*(chimera?6.2f:ibis?2.5f:4.7f)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Parallel pickup fixture",1,1);
            await UniTask.Delay(200);Register(carrier);
            foreach(var part in carrier.GetAllParts().Where(p=>p!=null))foreach(var node in part.GetComponentsInChildren<Transform>(true).Where(t=>t.name.Contains("slidingDoor")))
                Record("DOOR "+node.name+" local="+carrier.transform.InverseTransformPoint(node.position)+" parent="+node.parent.name+" components="+string.Join(",",node.GetComponents<Component>().Select(c=>c.GetType().Name).ToArray())+" render="+string.Join(";",node.GetComponentsInChildren<Renderer>(true).Select(r=>r.bounds.ToString()).ToArray()));
            foreach(var info in Resources.FindObjectsOfTypeAll<WeaponInfo>().Where(w=>w.weaponIcon!=null&&!Catalog.CargoMounts.Any(m=>m.info==w)).Take(8))Record("NATIVE ICON "+info.weaponName+" rect="+info.weaponIcon.rect);

            foreach(var oldView in Camera.allCameras.Where(c=>c.CompareTag("MainCamera")))oldView.tag="Untagged";var observer=new GameObject("Pickup transition observer").AddComponent<Camera>();observer.tag="MainCamera";observer.depth=100;observer.transform.position=carrier.transform.position+new Vector3(10,5,-12);observer.transform.LookAt(carrier.transform.position);
            var squads=new Squad[2];var ids=new uint[2];
            for(int i=0;i<2;i++)
            {
                squads[i]=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,(floor.point+new Vector3(i==0?-6:6,.2f,-24)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Parallel infantry "+i,1,true,null).GetComponent<Squad>();ids[i]=squads[i].Vehicle.persistentID.Id;
            }
            squads[0].Members[7].Part.TakeDamage(1000,0,1,0,0,PersistentID.None);
            var at=squads[0].Members.First(m=>m.Secondary!=null).Secondary;ShortAT.Restore(at,1);
            Check(Embark.Begin(squads[0],carrier)&&Embark.Begin(squads[1],carrier),"Both eligible squads could not begin pickup together.");
            Check(Transport.SeatsUsed(carrier)==15&&squads[0].SeatOffset+7<=squads[1].SeatOffset,"Simultaneous pickup overbooked/overlapped reserved seats.");
            float start=Time.time;bool sawSitDown=false,sawClosed=false,earlyApproach=false;var beforePickup=squads.SelectMany(t=>t.Members.Select(m=>m.Part.transform.position)).ToArray();bool parallel=false;int maxOnRamp=0;float nextTrace=Time.time+10;
            while(squads.Any(s=>s.Mode==SquadMode.Boarding)&&Time.time-start<85)
            {
                Landed(carrier);
                bool open=Dismount.RampDoors(carrier).All(d=>d is CargoRamp?((CargoRamp)d).IsOpen():F.Get<float>(d,"openAmount")>=.9f);if(!open){sawClosed=true;earlyApproach|=squads.SelectMany(t=>t.Members).Select((m,i)=>Vector3.Distance(m.Part.transform.position,beforePickup[i])>.25f).Any(v=>v);}
                foreach(var t in squads)foreach(var m in t.Members.Where(m=>!m.Model.Dead)){var anim=m.Part.GetComponentInChildren<Animation>(true);if(t.Mode==SquadMode.Boarding&&t.Boarding!=null&&t.Boarding.Phases[Array.IndexOf(t.Members,m)]==4)sawSitDown|=anim.IsPlaying("StandUp")&&anim["StandUp"].normalizedTime>.05f&&anim["StandUp"].normalizedTime<.95f;}
                int ramp=squads.Where(s=>s.Boarding!=null).Sum(s=>s.Boarding.Phases.Count(p=>p==2));maxOnRamp=Mathf.Max(maxOnRamp,ramp);parallel|=ramp>=2;
                foreach(var s in squads)Check(s.Members.All(m=>m.Model.Dead||m.Model.LOD.enabled),"A living passenger vanished during boarding.");
                if(Time.time>=nextTrace){nextTrace=Time.time+10;foreach(var s in squads.Where(s=>s.Boarding!=null))Record("Pickup phases "+s.SeatOffset+": "+string.Join(",",s.Boarding.Phases.Select((p,i)=>i+"="+p+"@"+s.transform.TransformPoint(s.Boarding.Positions[i])).ToArray()));}
                await UniTask.Yield();
            }
            Record(name+" pickup elapsed="+(Time.time-start)+", max simultaneous ramp passengers="+maxOnRamp+", states="+string.Join(",",squads.Select(s=>s.Mode.ToString()).ToArray()));
            Check((!sawClosed||earlyApproach)&&sawSitDown,"Pickup transition: closed="+sawClosed+", early approach="+earlyApproach+", sit-down observed="+sawSitDown);
            Record("PASS: pickup approach begins while ramp opens; reverse StandUp seating transition observed before native cargo handoff.");
            Check(parallel&&squads.All(s=>s.Mode==SquadMode.Carried)&&Transport.SeatsUsed(carrier)==15,"Parallel pickup failed or fell back to ground.");
            Check(ShortAT.Remaining(at)==1&&squads[0].AliveCount==7&&squads[1].AliveCount==8&&squads.Select((s,i)=>s.Vehicle.persistentID.Id==ids[i]).All(v=>v),"Pickup lost ammo/casualty/identity state.");
            Check(squads.SelectMany(s=>s.Members).Where(m=>!m.Model.Dead).All(m=>m.Part.GetComponentInChildren<Animation>(true)["Sit"]!=null),"Current seated passenger clips did not load.");
            Record("PASS: simultaneous two-squad pickup used parallel ramp lanes, preserved seven + eight survivors, short-AT ammo, original IDs and exact reserved seats; current seated meshes stayed visible.");
            Capture(carrier,"cabin-0.5.3-"+name.ToLowerInvariant());
            var moving=squads[0];var visuals=moving.Members.Where(m=>!m.Model.Dead).Select(m=>m.Part.GetComponentInChildren<SkinnedMeshRenderer>(true).GetInstanceID()).ToArray();
            var feet=moving.Members.Select(m=>m.Part.transform.position).ToArray();moving.Deploy(carrier,false,0);
            Check(moving.Members.Select((m,i)=>Vector3.Distance(m.Part.transform.position,feet[i])).All(d=>d<.05f),"Starting deployment moved passengers out of their seats instantly.");
            start=Time.time;bool cabinWalk=false;var moved=new bool[moving.Members.Length];var initial=moving.Members.Select(m=>m.Part.transform.position.ToGlobalPosition()).ToArray();
            while(moving.Mode==SquadMode.Deploying&&Time.time-start<55)
            {
                Landed(carrier);
                for(int i=0;i<moving.Members.Length;i++)if(!moving.Members[i].Model.Dead)
                {
                    Check(moving.Members[i].Model.LOD.enabled,"A living passenger vanished while waiting to exit.");
                    var firstTravel=moving.Members[i].Part.transform.position.ToGlobalPosition()-initial[i];firstTravel.y=0;
                    if(!moved[i]&&firstTravel.magnitude>.05f)
                    {var facing=moving.Members[i].Part.transform.forward;facing.y=0;Check(Vector3.Dot(facing.normalized,firstTravel.normalized)>.7f,"First cabin facing: member="+i+", dot="+Vector3.Dot(facing.normalized,firstTravel.normalized)+", first travel="+firstTravel+", walk age="+(Time.time-moving.Deployment.WalkStart(i)));moved[i]=true;}
                    if(moving.Deployment.Ready&&Time.time>=moving.Deployment.WalkStart(i)&&!moving.Deployment.Outside(i))cabinWalk=true;
                }
                await UniTask.Yield();
            }
            Check(cabinWalk&&moving.Mode==SquadMode.Ground&&moving.AliveCount==7&&squads[1].Mode==SquadMode.Carried,"Continuous dismount failed or unloaded the other squad.");
            Check(visuals.SequenceEqual(moving.Members.Where(m=>!m.Model.Dead).Select(m=>m.Part.GetComponentInChildren<SkinnedMeshRenderer>(true).GetInstanceID())),"Recovered dismount replaced its visible soldiers.");
            Record("PASS: carried-to-ground exit retained the same detailed mesh instances and seat world positions, walked visibly inside the cabin, then used the ramp; the other squad stayed aboard.");
            Check(moving.Members.Select((m,i)=>m.Model.Dead||moved[i]).All(v=>v),"Initial-walk facing check missed a living passenger.");
            Record("PASS: every living soldier faced its first cabin movement before beginning to walk.");

            var loadout=new Loadout();foreach(var set in prefab.weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var extra=prefab.weaponManager.hardpointSets.Select((s,i)=>new {s,i}).Where(x=>CargoConfiguration.Extra(x.s)).ToArray();int type=ibis?3:6,count=ibis?8:3;
            Check(extra.Length>=count,"Missing native extra cargo selections.");
            for(int i=0;i<count;i++)loadout.WeaponSlots()[extra[i].i]=Catalog.CargoMounts[type];
            var freshCarrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),(floor.point+new Vector3(65,ibis?2.5f:4.7f,0)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Expanded cargo fixture",1,1);
            await UniTask.Delay(200);Register(freshCarrier);
            try{freshCarrier.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(CombatHUD.i!=null||!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            await UniTask.Delay(250);
            var hudGo=new GameObject("Synthetic cargo native pylon regression");hudGo.SetActive(false);var hud=hudGo.AddComponent<PylonIndicator>();
            var elementType=HarmonyLib.AccessTools.Field(typeof(PylonIndicator),"pylonElementSets").FieldType.GetElementType();F.Set(hud,"pylonElementSets",Array.CreateInstance(elementType,0));F.Set(hud,"attachedAircraft",freshCarrier);
            int originalPylons=freshCarrier.weaponManager.HardpointsIndexes.Count;
            Check(originalPylons>0&&CargoPylonHUD.Visible(freshCarrier.weaponManager.HardpointsIndexes,hud).Count==0,"Synthetic pylons were not filtered from the fixed native HUD diagram.");
            HarmonyLib.AccessTools.Method(typeof(PylonIndicator),"UpdateImages").Invoke(hud,null);
            Check(freshCarrier.weaponManager.HardpointsIndexes.Count==originalPylons,"HUD filtering altered the actual cargo manager.");UnityEngine.Object.Destroy(hudGo);
            Record("PASS: actual patched native PylonIndicator.UpdateImages tolerates cargo indexes beyond its fixed display array without mutating weapon-manager stations.");
            var fresh=Transport.Fresh(freshCarrier);Check(fresh.Length==count&&Transport.SeatsUsed(freshCarrier)==count*Catalog.Specs[type].Members.Length,"Expanded native manifest lost squads or exceeded cabin capacity.");
            foreach(var c in fresh)c.GetComponent<CabinPassengers>().Ensure();
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            int seated=0;foreach(var c in fresh){var preview=c.GetComponent<CabinPassengers>();var anims=preview.GetComponentsInChildren<Animation>(true);for(int i=0;i<anims.Length;i++)
            {
                if(preview.SeatBase+anims.Length-1-i>=Cabin.For(freshCarrier).Seats)continue;
                var nodes=anims[i].GetComponentsInChildren<Transform>(true);var thigh=nodes.First(n=>n.name=="Thigh_L");var shin=nodes.First(n=>n.name=="Shin_L");var foot=nodes.First(n=>n.name=="Foot_L");
                float knee=Vector3.Angle(shin.position-thigh.position,foot.position-shin.position);
                Check(knee>45f&&knee<125f,"Fresh cargo has a standing/invalid knee pose: "+knee);seated++;
            }}Check(seated>0,"No actual seated fresh models were checked.");
            Record("PASS: fresh native cargo sampled the seated clip with bent knees in the loaded "+Plugin.VisualsVersion+" bundle ("+seated+" seated passengers).");
            var selected=fresh[0];
            // Detailed infantry can use several skinned renderers per soldier.
            // Verify one actual animated passenger root per seat and preserve
            // those object identities through the native release.
            var views=F.Get<GameObject[]>(selected.GetComponent<CabinPassengers>(),"views");
            Check(views!=null&&views.Length==Catalog.Specs[type].Members.Length&&
                views.All(v=>v!=null&&v.activeInHierarchy&&v.GetComponentsInChildren<Renderer>(true).Any(r=>r.enabled)),
                "Fresh native cargo did not display all current passenger models.");
            var modelIds=views.Select(v=>v.GetInstanceID()).ToArray();
            int units=Squad.Live.Count;var prior=Squad.Live.Select(s=>s.Vehicle.persistentID.Id).ToArray();
            // The broad drop probes should not depend on the encyclopedia
            // terrain near the temporary airframe, which changed in 0.35.
            var pad=GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name="Flat ground for native infantry selector check";
            pad.layer=PhysicsLayers.Statics;
            pad.transform.position=freshCarrier.transform.position-Vector3.up*(ibis?2.75f:4.95f);
            pad.transform.rotation=Quaternion.Euler(0f,freshCarrier.transform.eulerAngles.y,0f);
            pad.transform.localScale=new Vector3(30f,.5f,125f);
            Physics.SyncTransforms();
            Landed(freshCarrier);
            var expectedFoot=Transport.DropPosition(freshCarrier,false,0);
            Check(expectedFoot.y>Datum.LocalSeaY,"Native selector fixture needs surface above water.");
            var station=F.Get<WeaponStation>(selected,"weaponStation");
            Record($"Native release: landed={Transport.GroundSafe(freshCarrier)}, ready={station.Ready()}, safety={station.SafetyIsOn(freshCarrier)}, attached={selected.IsAttached()}, ammo={station.Ammo}, remote={freshCarrier.remoteSim}.");
            F.Set(freshCarrier.weaponManager,"currentWeaponStation",station);
            freshCarrier.weaponManager.Fire();await UniTask.Yield();
            var released=Squad.Live.Where(s=>!prior.Contains(s.Vehicle.persistentID.Id)).ToArray();
            Check(released.Length==1&&Squad.Live.Count==units+1&&Transport.Fresh(freshCarrier).Length==count-1,"Native cargo selector/fire released multiple squads, duplicated cargo or lost other selections.");
            Check(modelIds.All(id=>released[0].Members.Any(m=>m.Part.GetComponentsInChildren<Transform>(true)
                .Any(t=>t.gameObject.GetInstanceID()==id))),"Fresh cargo did not transfer its actual passenger objects into the deployed squad.");
            Record("PASS: "+name+" native loadout carried "+count+" independent squads ("+(count*Catalog.Specs[type].Members.Length)+" soldiers); normal selector/fire released exactly one and transferred its exact passenger meshes, leaving the rest aboard.");
            Record("Native loadout selector objects currently loaded="+Resources.FindObjectsOfTypeAll<LoadoutSelector>().Length);
        }
        internal static void Register(Aircraft a)
        {
            UnitRegistry.persistentUnitLookup[a.persistentID]=new PersistentUnit(a,a.persistentID);
            foreach(var body in a.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;
            foreach(var ramp in Dismount.RampDoors(a).OfType<CargoRamp>()){var p=F.Get<AeroPart>(ramp,"rampPart");p.rb.isKinematic=false;p.rb.useGravity=true;}
            Landed(a);
        }
        internal static void Landed(Aircraft a){F.Set(a,"radarAlt",0f);F.Set(a,"speed",0f);}
        internal static void Capture(Aircraft a,string name)
        {
            var layout=Cabin.For(a);var go=new GameObject("Cabin fixture camera");var c=go.AddComponent<Camera>();c.enabled=false;c.fieldOfView=78;c.nearClipPlane=.05f;
            c.transform.position=a.transform.TransformPoint(new Vector3(0,layout.Floor+1.3f,layout.Rear-2));c.transform.LookAt(a.transform.TransformPoint(new Vector3(0,layout.Floor+.9f,layout.Front)));
            var rt=new RenderTexture(1400,900,24);c.targetTexture=rt;c.Render();var old=RenderTexture.active;RenderTexture.active=rt;
            var picture=new Texture2D(1400,900,TextureFormat.RGB24,false);picture.ReadPixels(new Rect(0,0,1400,900),0,0);picture.Apply();RenderTexture.active=old;
            File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,name+".png"),picture.EncodeToPNG());c.targetTexture=null;rt.Release();UnityEngine.Object.Destroy(rt);UnityEngine.Object.Destroy(picture);UnityEngine.Object.Destroy(go);
        }
    }
}

