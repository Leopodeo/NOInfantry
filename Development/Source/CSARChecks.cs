using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class CSARChecks
    {
        static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        static void Record(string message){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"csar-validation.txt"),message+"\n");}
        static string Geometry(Aircraft a,int portal){Vector3 i,o,s;return DoorRouting.Geometry(a,portal,true,out i,out o,out s)+" entry="+i+" exit="+o+" step="+s;}
        static string Waiting(Squad sf,Aircraft a){if(sf.Boarding==null)return "none";var b=sf.Boarding;var paths=F.Get<LocalPaths.Query[]>(b,"paths");return string.Join(";",Enumerable.Range(0,b.Phases.Length).Where(i=>b.Phases[i]!=4).Select(i=>i+":"+a.transform.InverseTransformPoint(sf.transform.TransformPoint(b.Positions[i]))+" side="+b.ApproachSides[i]+" portal="+b.Portals[i]+" offset="+F.Get<float[]>(b,"groundOffsets")[i]+" route="+(paths[i]==null?"none":paths[i].Done+"/"+paths[i].Points.Count+"/"+paths[i].Expanded)).ToArray());}
        static void CaptureSeat(PilotDismounted p,Aircraft a,Vector3 floor){var go=new GameObject("Native seated pilot review camera");var c=go.AddComponent<Camera>();c.enabled=false;c.nearClipPlane=.02f;c.fieldOfView=64;float side=a.transform.InverseTransformPoint(floor).x<0?1:-1;c.transform.position=floor+a.transform.right*(side*.95f)+a.transform.forward*.7f+a.transform.up*1.15f;c.transform.LookAt(floor+a.transform.up*.9f);var rt=new RenderTexture(1100,900,24);c.targetTexture=rt;c.Render();var prev=RenderTexture.active;RenderTexture.active=rt;var t=new Texture2D(1100,900,TextureFormat.RGB24,false);t.ReadPixels(new Rect(0,0,1100,900),0,0);t.Apply();RenderTexture.active=prev;File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"pilot-seat018.png"),t.EncodeToPNG());c.targetTexture=null;rt.Release();UnityEngine.Object.Destroy(t);UnityEngine.Object.Destroy(rt);UnityEngine.Object.Destroy(go);}
        static bool SkipMissionMessage(){return false;}
        // Optional isolated host check. Drive the game's actual connected and
        // recovered transitions, moving only the test hook to the winch limit.
        static void CheckHook(Aircraft a,PilotDismounted pilot)
        {
            var hook=a.weaponStations.SelectMany(s=>s.Weapons).OfType<SlingloadHook>().First();
            var winch=F.Get<Transform>(hook,"winch");
            var end=F.Get<Transform>(hook,"hook");
            if(MessageManager.i==null)
            {
                var go=new GameObject("Winch test message manager");
                go.SetActive(false);go.AddComponent<Mirage.NetworkIdentity>();
                var messages=go.AddComponent<MessageManager>();go.SetActive(true);
                AccessTools.Field(typeof(MessageManager).BaseType,"i").SetValue(null,messages);
            }
            new Harmony("NOInfantry.WinchFixture").Patch(AccessTools.Method(typeof(MessageManager),"RpcPilotCaptureMessage"),
                prefix:new HarmonyMethod(typeof(CSARChecks),nameof(SkipMissionMessage)));
            int passengers=CSAR.PassengerCount;
            pilot.Capture(a);
            Check(!pilot.disabled&&!F.Get<bool>(pilot,"captured"),"Proximity rescue bypassed CSAR.");
            pilot.rb.position=winch.position-Vector3.up*5;
            pilot.transform.position=pilot.rb.position;
            a.SetSlingLoadAttachment(pilot,SlingloadHook.DeployState.Connected);
            Check(pilot.IsSlung()&&hook.GetSuspendedUnit()==pilot&&!CSAR.CanCapture(pilot,a),"Hook attachment or proximity guard failed.");
            AccessTools.Method(typeof(SlingloadHook),"SetState").Invoke(hook,null);
            Check(F.Get<SlingloadHook.DeployState>(hook,"deployState")==SlingloadHook.DeployState.RescuePilot,"Recovery command failed.");
            end.position=winch.position-Vector3.up*.5f;
            AccessTools.Method(typeof(SlingloadHook),"RescuePilotState").Invoke(hook,null);
            Check(pilot.disabled&&F.Get<bool>(pilot,"captured"),"Native winch rescue was suppressed.");
            Check(!CSAR.CanCapture(pilot,a)&&passengers==CSAR.PassengerCount,"Winch leaked capture permission or a cabin seat.");
            Record("PASS native winch capture at the top, no passive rescue, no cabin record.");
        }
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"csar-validation.txt"),"Native ejected-pilot boarding and return fixture. Player reward and remote acceptance separate.\n");
            var hqObject=new GameObject("CSAR fixture HQ");hqObject.SetActive(false);hqObject.AddComponent<Mirage.NetworkIdentity>();var hq=hqObject.AddComponent<FactionHQ>();hq.enabled=false;hqObject.SetActive(true);
            RaycastHit floor;Check(Physics.Raycast(new Vector3(240,5000,0),Vector3.down,out floor,10000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask),"Missing fixture terrain.");
            bool two=Environment.GetCommandLineArgs().Contains("--infantry-two-pilots019");int expected=two?2:1;
            bool side=Environment.GetCommandLineArgs().Contains("--infantry-csar-side");bool tarantula=Environment.GetCommandLineArgs().Contains("--infantry-csar-tarantula");
            var def=Encyclopedia.i.aircraft.First(d=>tarantula?d.unitName.Contains("Tarantula"):Transport.IsIbis(d));var loadout=new Loadout();foreach(var set in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            bool hookTest=Environment.GetCommandLineArgs().Contains("--infantry-csar-hook");
            if(hookTest)
            {
                var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
                int slot=Array.FindIndex(sets,s=>s.weaponOptions.Any(m=>m!=null&&m.slingloadHook));
                Check(slot>=0,"No compatible hook on this transport.");
                loadout.WeaponSlots()[slot]=sets[slot].weaponOptions.First(m=>m!=null&&m.slingloadHook);
            }
            if(side){var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;int rear=Array.FindIndex(sets,set=>CargoBayOccupancy.Bay(set)==CargoBayOccupancy.Bays.Rear);loadout.WeaponSlots()[rear]=sets[rear].weaponOptions.First(m=>m!=null&&!Catalog.CargoMounts.Contains(m)&&m.name.Contains("Munitions"));}
            var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),(floor.point+Vector3.up*(tarantula?4.7f:2.5f)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"CSAR carrier",1,1);a.HQ.Value=hq;
            await UniTask.Delay(200);try{a.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            UnitRegistry.persistentUnitLookup[a.persistentID]=new PersistentUnit(a,a.persistentID);
            foreach(var body in a.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;
            foreach(var ramp in Dismount.RampDoors(a).OfType<CargoRamp>()){var part=F.Get<AeroPart>(ramp,"rampPart");part.rb.isKinematic=false;part.rb.useGravity=true;}
            TransportOverhaulChecks.Landed(a);
            var pilot=Spawner.i.SpawnPilot(GameAssets.i.pilotDismounted,(floor.point+new Vector3(-4,.1f,-18)).ToGlobalPosition(),Quaternion.identity,hq,"CSAR fixture pilot");
            await UniTask.Delay(250);UnitRegistry.persistentUnitLookup[pilot.persistentID]=new PersistentUnit(pilot,pilot.persistentID);uint pilotId=pilot.persistentID.Id;
            pilot.NetworkisKinematic=true;pilot.rb.isKinematic=true;pilot.transform.position=floor.point+new Vector3(-4,.1f,-18);
            PilotDismounted second=null;uint secondId=0;
            if(two){second=Spawner.i.SpawnPilot(GameAssets.i.pilotDismounted,(floor.point+new Vector3(-6,.1f,-18)).ToGlobalPosition(),Quaternion.identity,hq,"Second CSAR pilot");second.NetworkisKinematic=true;second.rb.isKinematic=true;secondId=second.persistentID.Id;UnitRegistry.persistentUnitLookup[second.persistentID]=new PersistentUnit(second,second.persistentID);}
            Record("Native pilot ready id="+pilotId+" health="+F.Get<float>(pilot,"hitPoints")+" state="+F.Get<object>(pilot,"animationState"));
            Check(!CSAR.CanCapture(pilot,a),"Friendly proximity capture bypasses return-to-base requirement.");
            if(hookTest){CheckHook(a,pilot);return;}
            TransportOverhaulChecks.Landed(a);
            Record("Prepickup safe="+Transport.GroundSafe(a)+" pilotRail="+pilot.IsOnEjectionRail+" pilotPos="+pilot.transform.position+" seats="+Transport.SeatsUsed(a)+" cap="+CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))+" bay="+CargoBayOccupancy.ForLoadout(a));
            if(MissionManager.i==null){var clock=new GameObject("CSAR fixture native command clock");clock.SetActive(false);clock.AddComponent<Mirage.NetworkIdentity>();clock.AddComponent<MissionManager>().enabled=false;clock.SetActive(true);}
            var sf=Spawner.i.SpawnVehicle(Catalog.Definitions[8].unitPrefab,(floor.point+new Vector3(-4,.1f,-40)).ToGlobalPosition(),Quaternion.identity,Vector3.zero,hq,"CSAR Special Forces",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(300);NavigationPolicy.SetSquad(sf,false);SFRescue.Set(sf,false);
            float normalUntil=Time.time+1.5f;while(Time.time<normalUntil){TransportOverhaulChecks.Landed(a);await UniTask.Yield();}
            Check(!SFRescue.Owns(sf)&&CSAR.Count(a)==0,"Normal SF mode acquired a rescue task");
            Check(CSAR.Begin(a)==0,"Direct transport pickup bypassed Special Forces escort");
            SFRescue.Set(sf,true);
            using(var mem=new System.IO.MemoryStream()){using(var writer=new System.IO.BinaryWriter(mem,System.Text.Encoding.UTF8,true))SquadNet.WriteState(writer,SquadState.Capture(sf));mem.Position=0;Check(SquadNet.ReadState(new System.IO.BinaryReader(mem)).AutoRescue,"Rescue mode lost in squad codec");}
            float until=Time.time+110;bool walked=false,entered=false;float nextTrace=0;
            while(Time.time<until&&(CSAR.Count(a,true)<expected||sf.Mode!=SquadMode.Carried))
            {if(sf.Mode==SquadMode.Boarding)entered=true;if(entered&&sf.Mode==SquadMode.Ground)throw new Exception("Escort boarding aborted; see phases and route diagnostics above.");TransportOverhaulChecks.Landed(a);var pose=pilot.GetComponent<CSARPilotPose>();walked|=pose!=null&&pose.WalkSpeed>.1f;if(Time.time>=nextTrace){nextTrace=Time.time+5;Record("t="+Time.time+" sf="+sf.Mode+" root="+sf.transform.position+" order="+sf.HasDestination+" goal="+sf.Destination.ToLocalPosition()+" phases="+(sf.Boarding==null?"none":string.Join(",",sf.Boarding.Phases.Select(x=>x.ToString()).ToArray())+" blocked="+string.Join(",",F.Get<float[]>(sf.Boarding,"blocked").Select(x=>x.ToString("F1")).ToArray()))+" waiting="+Waiting(sf,a)+" pilot="+pilot.transform.position+" passengers="+string.Join(";",CSAR.Passengers.Select(p=>p.Phase+" offset="+p.FootOffset+" portal="+p.Portal+" geometry="+Geometry(a,p.Portal)).ToArray()));}await UniTask.Yield();}
            Record("SF stage="+sf.Mode+" root="+sf.transform.position+" waiting="+Waiting(sf,a)+" pilot="+pilot.transform.position+" passengers="+CSAR.Count(a)+" walked="+walked);
            Check(walked&&CSAR.Count(a,true)==expected&&sf.Mode==SquadMode.Carried,"Production SF reach/escort/boarding failed");
            Check(CSAR.Begin(a)==0,"Duplicate pilot pickup accepted");
            await UniTask.Delay(100);await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);var hip=pilot.GetComponentsInChildren<Transform>(true).First(t=>t.name=="pelvis");var seatFloor=a.transform.TransformPoint(Cabin.Seat(a,CSAR.Passengers.Single(p=>p.Pilot==pilot).Seat));float hipHeight=Vector3.Dot(hip.position-seatFloor,a.transform.up);Record("Seated pilot pelvis above cabin floor="+hipHeight);Check(Mathf.Abs(hipHeight-.65f)<.06f,"Pilot hips below intended cabin seat height");var thigh=pilot.GetComponentsInChildren<Transform>(true).First(t=>t.name=="thigh_L");var shin=pilot.GetComponentsInChildren<Transform>(true).First(t=>t.name=="shin_L");float thighAngle=Vector3.Angle(shin.position-thigh.position,a.transform.up);Record("Seated thigh angle from up="+thighAngle);Check(Mathf.Abs(thighAngle-90)<25,"Pilot thigh did not hold seated pose");CaptureSeat(pilot,a,seatFloor);
            var passenger=CSAR.Passengers.Single(p=>p.Pilot==pilot);Check(!side||passenger.Portal!=0,"Rear cargo pilot used blocked ramp");Check(CSAR.Snapshot().Length==1+expected*25,"Protocol26 pilot pose record changed");
            if(side){Check(CargoBayOccupancy.ForLoadout(a)==CargoBayOccupancy.Bays.Rear,"Native rear cargo lost");Check(Cabin.Seat(a,passenger.Seat).z>CargoBayOccupancy.Boundary(a),"Pilot seated inside native cargo");}
            var allCargo=a.GetComponentsInChildren<RescuedPilotCargo>(true);Check(allCargo.Sum(c=>c.GetAmmoTotal())==expected,"Pilot missing from native cargo selector.");Check(Transport.SeatsUsed(a)==sf.AliveCount+expected,"Pilot or SF counted twice after boarding.");
            float started=Time.time;while(Time.time-started<4){TransportOverhaulChecks.Landed(a);CSAR.Tick();await UniTask.Yield();}Check(pilot!=null&&!pilot.disabled,"Pilot was credited before friendly-base return.");
            var messageObject=new GameObject("CSAR fixture native message manager");messageObject.SetActive(false);messageObject.AddComponent<Mirage.NetworkIdentity>();var messages=messageObject.AddComponent<MessageManager>();messageObject.SetActive(true);AccessTools.Field(typeof(MessageManager).BaseType,"i").SetValue(null,messages);
            var harmony=new Harmony("NOInfantry.CSARFixture");harmony.Patch(AccessTools.Method(typeof(MessageManager),"RpcPilotCaptureMessage"),prefix:new HarmonyMethod(typeof(CSARChecks),nameof(SkipMissionMessage)));
            var baseObject=new GameObject("CSAR friendly return base");baseObject.SetActive(false);baseObject.AddComponent<Mirage.NetworkIdentity>();var airbase=baseObject.AddComponent<Airbase>();airbase.enabled=false;AccessTools.Property(typeof(Airbase),"SavedAirbase").SetValue(airbase,new SavedAirbase{CaptureRange=120},null);AccessTools.Property(typeof(Airbase),"CurrentHQ").SetValue(airbase,hq,null);baseObject.transform.position=a.transform.position;baseObject.SetActive(true);
            until=Time.time+8;while(Time.time<until){TransportOverhaulChecks.Landed(a);CSAR.Tick();await UniTask.Yield();}
            Check(pilot!=null&&!pilot.disabled&&CSAR.Count(a,true)==expected,"Landing alone delivered the pilot without a drop-off command");
            CSAR.Unload(a,pilotId);
            until=Time.time+35;while(pilot!=null&&!pilot.disabled&&Time.time<until){TransportOverhaulChecks.Landed(a);CSAR.Tick();await UniTask.Yield();}
            Check(pilot==null||pilot.disabled,"Friendly-base delivery did not invoke native rescue completion.");if(two){
                Check(second!=null&&!second.disabled&&CSAR.Count(a,true)==1,"First handover removed second pilot");
                // A native speed/radar-altitude bounce, without movement, previously
                // cancelled valid parked handovers. Keep the aircraft physically parked.
                F.Set(a,"radarAlt",6f);F.Set(a,"speed",3f);
                Check(!Transport.GroundSafe(a)&&CSAR.FriendlyBase(a),"Parked handover latch lost after first delivery");
                string result=CSAR.Unload(a,secondId);Record("Second explicit drop-off: "+result);
                Check(CSAR.Passengers.Single(p=>p.Pilot==second).Phase==7,"Second pilot refused base drop-off");
                until=Time.time+35;while(second!=null&&!second.disabled&&Time.time<until){TransportOverhaulChecks.Landed(a);CSAR.Tick();await UniTask.Yield();}
                Check(second==null||second.disabled,"Second pilot native handover failed");
                var parked=a.transform.position;a.transform.position+=Vector3.right*4;F.Set(a,"radarAlt",6f);F.Set(a,"speed",3f);Check(!CSAR.FriendlyBase(a),"Parked latch authorized aircraft after departure");a.transform.position=parked;
            }
            Check(CSAR.Count(a)==0&&Transport.SeatsUsed(a)==sf.AliveCount&&allCargo.Sum(c=>c.GetAmmoTotal())==0,"Delivered pilot retained cargo or a reserved seat.");
            harmony.UnpatchSelf();
            Record("PASS: normal/active SF toggle and codec passed, SF reached/escorted original pilot, both boarded as real cargo, native pilot identity preserved, duplicate pickup rejected, native cargo selector populated, no premature rescue, explicit base disembark/native Capture completed, seat/cargo released exactly once. Player monetary reward and remote peers still require mission acceptance.");
        }
    }
}
