using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Objectives;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class RecoveryChecks
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"recovery-validation.txt"),text+"\n");Plugin.Log.LogInfo("RECOVERY "+text);}
        private static FactionHQ HQ(string label)
        {
            var go=new GameObject(label);go.SetActive(false);go.AddComponent<Mirage.NetworkIdentity>();var hq=go.AddComponent<FactionHQ>();hq.enabled=false;go.SetActive(true);return hq;
        }
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"recovery-validation.txt"),"Controlled native objective/contact/cargo recovery fixture. Not ordinary mission, pilot or remote acceptance.\n");
            await NavigationChecks.Run();
            var owner=HQ("Recovery fixture friendly HQ");var enemy=HQ("Recovery fixture hostile HQ");
            RaycastHit floor;Check(Physics.Raycast(new Vector3(160,5000,0),Vector3.down,out floor,10000,WalkSurface.Mask),"No recovery ground.");
            var squad=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,(floor.point+Vector3.up*.2f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Native objective fixture",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(150);squad.Vehicle.HQ.Value=owner;squad.AutonomousObjectives=true;squad.HasDestination=false;
            foreach(var member in squad.Members){member.Turret.enabled=false;member.Weapon.Safety=true;}
            var previous=MissionManager.Runner;var runner=new MissionRunner(null);F.Set(MissionManager.i,"<Runner>k__BackingField",runner);
            var objective=new ReachWaypointsObjective(new ReachWaypointsSavedObjective());F.Set(objective,"hq",owner);objective.Status=ObjectiveStatus.Running;
            Vector3 expected=floor.point+Vector3.forward*35;
            F.Get<List<ObjectivePosition>>(objective,"positions").Add(new ObjectivePosition(expected.ToGlobalPosition(),null));runner.ActiveObjectives.Add(objective);F.Get<Dictionary<FactionHQ,List<Objective>>>(runner,"activeByFaction")[owner]=new List<Objective>{objective};
            MissionObjectiveResolver.Reset();GlobalPosition goal;
            Check(MissionPosition.TryGetClosestPosition(squad.Vehicle,out goal),"Native vehicle objective selector did not see fixture objective.");
            Check(MissionObjectiveResolver.TryAcquire(squad,out goal)&&Vector3.Distance(goal.ToLocalPosition(),expected)<1f,"Native running waypoint goal not resolved.");
            MissionObjectiveResolver.Reset();NavigationPolicy.ResumePending(squad);Check(squad.HasDestination&&squad.Destination==goal&&squad.GetComponent<UnitCommand>().GetCommandCached().position==goal,"Resolved native vehicle objective did not become a real cached movement order.");
            objective.Status=ObjectiveStatus.Complete;MissionObjectiveResolver.Reset();Check(!MissionObjectiveResolver.TryAcquire(squad,out goal),"Completed goal was acquired.");
            objective.Status=ObjectiveStatus.Running;F.Set(objective,"hq",enemy);MissionObjectiveResolver.Reset();Check(!MissionObjectiveResolver.TryAcquire(squad,out goal),"Other faction's goal was acquired.");
            F.Set(MissionManager.i,"<Runner>k__BackingField",previous);MissionObjectiveResolver.Reset();
            Record("PASS: actual MissionRunner active waypoint / IObjectiveWithPosition / running state / faction filter; completed and other-faction goals rejected.");
            var targetDef=Encyclopedia.i.buildings.First(d=>d.name=="Emplacement1_ATGM");
            var target=Spawner.i.SpawnUnit(targetDef,(floor.point+Vector3.forward*150).ToGlobalPosition().ToLocalPosition(),Quaternion.identity,Vector3.zero,null,null);target.HQ.Value=enemy;
            NativeContacts.Reset();Check(!NativeContacts.KnownEnemy(owner,target)&&NativeContacts.For(owner).Length==0,"Hidden scene enemy leaked into fallback targeting.");
            var report=new TrackingInfo(target);report.lastSpottedTime=Time.timeSinceLevelLoad;owner.trackingDatabase[target.persistentID]=report;NativeContacts.Reset();
            Check(NativeContacts.KnownEnemy(owner,target)&&NativeContacts.For(owner).Contains(target),"Native reported hostile contact was ignored.");
            report.lastSpottedTime=Time.timeSinceLevelLoad-10;NativeContacts.Reset();Check(!NativeContacts.KnownEnemy(owner,target)&&NativeContacts.For(owner).Length==0,"Expired contact remained in fallback targeting.");
            Record("PASS: unreported and expired hostiles excluded; fresh native faction reports accepted.");
            Vector3 lead;Check(MortarBallistics.SolveLead(new Vector3(0,0,500),new Vector3(10,0,0),160,9.81f,1,out lead)&&lead.x>.01f,"Mortar predictive arc failed.");
            Record("PASS: native mortar lead solver produced a cross-range prediction; actual firing is tested separately.");
            squad.Vehicle.HQ.Value=null;target.HQ.Value=null;
            var secondary=squad.Members.First(m=>m.Secondary!=null).Secondary;
            ShortAT.Restore(secondary,1);Check(secondary.ammo==1&&ShortAT.Remaining(secondary)==1,"Stowed secondary ammo cache did not restore.");
            ShortAT.Restore(secondary,0);Check(secondary.ammo==0&&ShortAT.Remaining(secondary)==0,"Empty secondary was replenished.");
            Record("PASS: secondary native ammo cache follows partial and zero-round restoration.");
            var recon=Spawner.i.SpawnVehicle(Catalog.Definitions[4].unitPrefab,(floor.point+Vector3.right*40).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Native GSR fixture",1,true,null).GetComponent<Squad>();recon.Vehicle.HQ.Value=owner;
            await UniTask.Delay(1200);var gsr=recon.GetComponent<ReconGSR>().Sensor;
            Check(gsr!=null&&gsr.GetAttachedUnit()==recon.Vehicle&&gsr.GetRadarRange()>500,"Recon native GSR did not bind or obtain an operational range.");
            Record("PASS: recon native Radar attached to real unit and reports range "+gsr.GetRadarRange()+"m; battlefield detection acceptance remains separate.");
            await CargoRetry();
            await GroupedCargoRetry();
            await SettledRegroup();
        }
        internal static async UniTask CargoRetry()
        {
            var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));var prefab=definition.unitPrefab.GetComponent<Aircraft>();var manifest=new Loadout();bool loaded=false;
            foreach(var set in prefab.weaponManager.hardpointSets)
            {bool take=!loaded&&CargoConfiguration.Extra(set);manifest.WeaponSlots().Add(take?Catalog.CargoMounts[6]:null);loaded|=take;}
            RaycastHit ground;Check(Physics.Raycast(new Vector3(240,5000,0),Vector3.down,out ground,10000,WalkSurface.Mask),"No cargo retry ground.");
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,manifest,1,default(LiveryKey),(ground.point+Vector3.up*2.5f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Native cargo retry fixture",1,1);
            await UniTask.Delay(200);UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            try{carrier.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(CombatHUD.i!=null||!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            await UniTask.Delay(200);var cargo=Transport.Fresh(carrier).Single();var station=F.Get<WeaponStation>(cargo,"weaponStation");
            bool ai=Plugin.AllowAIAircraftInfantry.Value;Plugin.AllowAIAircraftInfantry.Value=true;
            carrier.rb.isKinematic=false;carrier.rb.velocity=Vector3.forward*20;F.Set(carrier,"radarAlt",0f);int before=Squad.Live.Count;
            int noticeBefore=TransportUI.NoticeRevision;
            cargo.Fire(carrier,null,carrier.rb.velocity,station,default(GlobalPosition));
            Check(cargo.ammo==1&&!F.Get<bool>(cargo,"fired")&&Squad.Live.Count==before,"Rejected deployment consumed or spawned cargo.");
            Check(TransportUI.NoticeRevision==noticeBefore,"A rejected AI cargo release posted a player HUD notice.");
            Check(GameManager.GetLocalPlayer<Player>(out var player)&&player!=null,"No local player for the cargo notice check.");
            var previousAircraft=player.Aircraft;
            try
            {
                F.Set(player,"<Aircraft>k__BackingField",carrier);
                cargo.Fire(carrier,null,carrier.rb.velocity,station,default(GlobalPosition));
                Check(TransportUI.NoticeRevision==noticeBefore+1,"The local aircraft did not receive its cargo warning.");
                if(Environment.GetCommandLineArgs().Contains("--infantry-cargo-notices"))
                    CheckCockpitNotice(carrier);
            }
            finally { F.Set(player,"<Aircraft>k__BackingField",previousAircraft); }
            carrier.rb.velocity=Vector3.zero;carrier.rb.isKinematic=true;F.Set(carrier,"radarAlt",0f);F.Set(carrier,"speed",0f);
            NativeCargoRetry.Tick();cargo.Fire(carrier,null,Vector3.zero,station,default(GlobalPosition));await UniTask.Yield();
            Check(cargo.ammo==0&&Squad.Live.Count==before+1,"Valid retry did not release exactly one squad.");
            NativeCargoRetry.Tick();Check(cargo.ammo==0&&F.Get<bool>(cargo,"fired"),"Successfully spent cargo was replenished.");
            Plugin.AllowAIAircraftInfantry.Value=ai;
            Record("PASS: invalid native cargo Fire warned only the local aircraft and retained ammo; safe retry released once.");
        }
        private static void CheckCockpitNotice(Aircraft carrier)
        {
            var mode=CameraStateManager.cameraMode;
            var report=UnityEngine.Object.Instantiate(GameAssets.i.aircraftActionsReport).GetComponent<AircraftActionsReport>();
            try
            {
                report.Initialize(carrier);
                var text=F.Get<TMPro.TextMeshProUGUI>(report,"actionsText");
                var show=AccessTools.Method(typeof(TransportUI),"ShowCockpitNotice");
                CameraStateManager.cameraMode=CameraMode.chase;
                show.Invoke(null,null);
                Check(text.text=="","Cargo warning appeared in chase view.");
                CameraStateManager.cameraMode=CameraMode.cockpit;
                show.Invoke(null,null);
                Check(text.text==TransportUI.RecentNotice,"Cargo warning did not reach the native aircraft action feed.");
                show.Invoke(null,null);
                Check(text.text==TransportUI.RecentNotice,"The cockpit warning was posted twice.");
            }
            finally
            {
                CameraStateManager.cameraMode=mode;
                UnityEngine.Object.Destroy(report.gameObject);
            }
            Record("PASS: the native aircraft action feed showed the warning once in cockpit view.");
        }
        private static async UniTask GroupedCargoRetry()
        {
            var def=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));var loadout=new Loadout();int selected=0;
            foreach(var set in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets){bool take=CargoConfiguration.Extra(set)&&selected<3;loadout.WeaponSlots().Add(take?Catalog.CargoMounts[3]:null);if(take)selected++;}
            RaycastHit floor;Check(Physics.Raycast(new Vector3(300,5000,0),Vector3.down,out floor,10000,WalkSurface.Mask),"No grouped cargo ground.");
            var a=Spawner.i.SpawnAircraft(null,def.unitPrefab,loadout,1,default(LiveryKey),(floor.point+Vector3.up*2.5f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Grouped selector retry",1,1);
            await UniTask.Delay(200);TransportOverhaulChecks.Register(a);UnitRegistry.persistentUnitLookup[a.persistentID]=new PersistentUnit(a,a.persistentID);
            try{a.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(CombatHUD.i!=null||!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            await UniTask.Delay(300);var cargo=Transport.Fresh(a);Check(cargo.Length==3,"Three grouped native cargos not mounted.");var station=F.Get<WeaponStation>(cargo[0],"weaponStation");F.Set(a.weaponManager,"currentWeaponStation",station);
            bool ai=Plugin.AllowAIAircraftInfantry.Value;Plugin.AllowAIAircraftInfantry.Value=true;int before=Squad.Live.Count;
            a.rb.isKinematic=false;a.rb.velocity=Vector3.forward*20;F.Set(a,"radarAlt",0f);F.Set(a,"speed",20f);foreach(var c in cargo){F.Set(a.weaponManager,"currentWeaponStation",F.Get<WeaponStation>(c,"weaponStation"));a.weaponManager.Fire();}
            Check(cargo.All(c=>c.ammo==1)&&F.Get<int>(station,"weaponIndex")==0,"Unsafe native selector advanced its grouped cargo cursor.");
            a.rb.velocity=Vector3.zero;a.rb.isKinematic=true;F.Set(a,"speed",0f);NativeCargoRetry.Tick();
            for(int i=0;i<3;i++){var selectedStation=F.Get<WeaponStation>(cargo[i],"weaponStation");F.Set(a.weaponManager,"currentWeaponStation",selectedStation);await UniTask.WaitUntil(()=>selectedStation.Ready()).Timeout(TimeSpan.FromSeconds(6));Record("Selector retry "+i+": weapons="+selectedStation.Weapons.Count+", index="+F.Get<int>(selectedStation,"weaponIndex")+", ammo="+selectedStation.GetAmmoTotal()+", ready="+selectedStation.Ready()+", safety="+selectedStation.SafetyIsOn(a)+", disabled="+a.disabled+", attached="+cargo[i].IsAttached());a.weaponManager.Fire();Record("After selector: remaining="+Transport.Fresh(a).Length+", squads="+(Squad.Live.Count-before));}
            Check(Transport.Fresh(a).Length==0&&Squad.Live.Count==before+3,"Native selector could not release all three cargos after refusal.");Plugin.AllowAIAircraftInfantry.Value=ai;
            Record("PASS: actual native WeaponManager.Fire -> station LaunchMount refused without index advance, then deployed all three grouped squads exactly once when stopped.");
        }
        private static async UniTask SettledRegroup()
        {
            RaycastHit floor;Check(Physics.Raycast(new Vector3(100,5000,-80),Vector3.down,out floor,10000,WalkSurface.Mask),"No regroup fixture terrain.");
            var s=Spawner.i.SpawnVehicle(Catalog.Definitions[7].unitPrefab,(floor.point+Vector3.up*.1f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Regroup deadlock reproduction",1,true,null).GetComponent<Squad>();await UniTask.Delay(100);NavigationPolicy.SetSquad(s,false);
            var feet=new Vector3[8];for(int i=0;i<8;i++){var guess=floor.point+new Vector3((i%2==0?-1:1)*(i<2?20f:6f),(i/2)*0f,i/2*2f);Vector3 ground;Check(WalkSurface.Ground(guess,s.Vehicle,null,.04f,out ground),"No support for settled member.");feet[i]=ground;}
            AirDrop.RecoverPositions(s,feet,null,true);s.Flight.Gathering=true;foreach(var m in s.Flight.Members){m.Phase=FlightPhase.Ready;m.Landed=true;}
            float start=Time.time;while(s.Mode==SquadMode.Paradropping&&Time.time-start<7)await UniTask.Yield();
            Check(s.Mode==SquadMode.Ground&&s.AliveCount==8,"A bounded safely landed group remained in the airborne regroup deadlock.");
            Check(s.Members.Select((m,i)=>Vector3.Distance(m.Part.transform.position,feet[i])<.15f).All(v=>v),"Ground handoff teleported a settled member.");
            Record("PASS: reproduced eight settled members up to 20m from center, completed ground handoff while preserving every world foot; no infinite 15-20m airborne barrier.");
        }
    }
}
