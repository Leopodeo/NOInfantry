using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class WorkflowChecks050
    {
        private static void Check(bool value,string text){if(!value)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"workflow050.txt"),text+"\n");Plugin.Log.LogInfo("WORKFLOW050 "+text);}
        private static Squad Spawn(int index,Vector3 at,FactionHQ hq)
        {var v=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,hq,"Workflow050",1,true,null);UnitRegistry.persistentUnitLookup[v.persistentID]=new PersistentUnit(v,v.persistentID);var s=v.GetComponent<Squad>();s.Initialize();NavigationPolicy.Hold(s);return s;}
        private static void MoveCarrier(Aircraft aircraft,Vector3 position)
        {
            var bodies=aircraft.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Concat(new[]{aircraft.rb}).Distinct().ToArray();
            var points=bodies.Select(b=>b.position).ToArray();var delta=position-aircraft.transform.position;
            aircraft.transform.position=position;for(int i=0;i<bodies.Length;i++)bodies[i].position=points[i]+delta;Physics.SyncTransforms();
        }
        private static WeaponStation watched;private static int launches;
        private static bool CountLaunch(WeaponStation __instance,bool __runOriginal){if(__instance!=watched)return true;if(__runOriginal)launches++;return false;}
        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"workflow050.txt"),"Native offline world: jump minimums, copied HALO plans, input isolation and editor airborne guidance.\n");
            int paraIndex=System.Array.FindIndex(Catalog.Specs,spec=>spec.Key=="PARATROOPER");
            var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));var loadout=new Loadout();bool added=false;
            foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
            {var mount=!added&&set.weaponOptions.Contains(Catalog.CargoMounts[paraIndex])?Catalog.CargoMounts[paraIndex]:null;loadout.WeaponSlots().Add(mount);added|=mount!=null;}
            Check(added,"No native airborne cargo hardpoint");
            var a=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),new Vector3(0,y+35,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Workflow050 transport",1,1);
            a.HQ.Value=own;UnitRegistry.persistentUnitLookup[a.persistentID]=new PersistentUnit(a,a.persistentID);await UniTask.Delay(150);
            try{a.weaponManager.InitializeWeaponManager();}catch(NullReferenceException e){if(!e.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            a.enabled=false;foreach(var part in a.GetAllParts())if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
            a.rb.isKinematic=false;a.rb.useGravity=false;foreach(var aero in a.GetComponentsInChildren<AeroPart>(true))aero.enabled=false;
            a.rb.velocity=Vector3.zero;
            var cargo=Transport.Fresh(a).Single();
            foreach(float height in new[]{1f,10f,45f,49.99f,50f,50.01f,Plugin.HahoAltitude.Value,Plugin.HaloAltitude.Value,4000f,20000f})
            {
                F.Set(a,"radarAlt",height);
                foreach(byte mode in new byte[]{0,1,2})
                {
                    ParachutePlan.Set(a,mode,false,default(GlobalPosition));
                    float minimum=mode==0?50f:mode==1?Plugin.HaloAltitude.Value:Plugin.HahoAltitude.Value;
                    Check(AirDrop.Validate(a,out var why,Catalog.Specs[paraIndex])==(height>=minimum),"Height "+height+" mode "+mode+": "+why);
                }
            }
            MoveCarrier(a,new Vector3(0,y+15,0));F.Set(a,"radarAlt",15f);
            bool ropeSafe=FastRope.Validate(a,out var ropeWhy);
            Check(AutomaticInsertion.Choose(a,Catalog.Specs[paraIndex],true,out var automatic,out _)==ropeSafe&&(!ropeSafe||automatic==Insertion.Rope),"AUTO did not respect configured/physical rope eligibility: "+ropeWhy);
            TransportOverhaulChecks.Landed(a);
            Check(AutomaticInsertion.Choose(a,Catalog.Specs[paraIndex],true,out automatic,out _)&&automatic==Insertion.Ground,"AUTO did not choose landed unload");
            MoveCarrier(a,new Vector3(0,y+1600,0));F.Set(a,"radarAlt",1600f);
            a.rb.velocity=Vector3.forward*500;Check(Transport.DropSafe(a,Catalog.Specs[paraIndex]),"Removed airdrop speed limit still enforced");a.rb.velocity=Vector3.zero;
            Record("PASS 50 m threshold, mode-specific jump minimums and 500 m/s release.");

            AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,a,null);
            Check(MenuFlightSafety.Local(a),"Native local-aircraft lookup missing");
            CargoRoutingChecks041.Run(a,cargo,null);
            var manager=a.weaponManager;var old=F.Get<WeaponStation>(manager,"currentWeaponStation");
            watched=new WeaponStation(a,false,false,false,false);watched.WeaponInfo=UnityEngine.Object.Instantiate(cargo.info);watched.WeaponInfo.gun=false;watched.WeaponInfo.sling=false;watched.WeaponInfo.cargo=false;watched.WeaponInfo.troops=false;watched.WeaponInfo.fireInterval=0;watched.Ammo=1;
            var patch=new Harmony("NOInfantry.Workflow050Firing");patch.Patch(AccessTools.Method(typeof(WeaponStation),"LaunchMount"),prefix:new HarmonyMethod(typeof(WorkflowChecks050),nameof(CountLaunch)){priority=Priority.Last});
            try
            {
                MenuFlightSafety.ArmFor(a);F.Set(manager,"currentWeaponStation",watched);launches=0;
                Record("Dispatch preflight local="+MenuFlightSafety.Local(a)+" gate="+MenuFlightSafety.StationFire(watched,a)+" patches="+string.Join(",",Harmony.GetPatchInfo(AccessTools.Method(typeof(WeaponStation),"LaunchMount")).Prefixes.Select(p=>p.PatchMethod.DeclaringType.FullName)));
                manager.Fire();Record("After manager launches="+launches);watched.LaunchMount(a,null,default(GlobalPosition));Record("After station launch launches="+launches);watched.Fire(a,null);
                Check(launches==0,"Delayed/manager combat dispatch escaped cargo-held guard");
                MenuFlightSafety.AllowFire(false,false);watched.LaunchMount(a,null,default(GlobalPosition));Check(launches==1,"Combat could not resume after release");
            }
            finally{patch.UnpatchSelf();UnityEngine.Object.Destroy(watched.WeaponInfo);watched=null;F.Set(manager,"currentWeaponStation",old);}
            Record("PASS local native manager and station dispatch block combat after cargo while repeated cargo remains allowed; terminal launch becomes available after release. Terminal launch intercepted, hardware input acceptance pending.");

            var lz=new Vector3(240,y+.04f,260).ToGlobalPosition();TransportUI.Notice(CommandLandingZones.MarkNative(lz));
            Check(ParachutePlan.For(a).HasLZ&&ParachutePlan.For(a).Mode==2,"Native map LZ did not default HAHO");
            NativeLandingZoneMarkers.Refresh(DynamicMap.i);var image=F.Get<GameObject>(DynamicMap.i,"mapImage");
            Check(image.GetComponentsInChildren<TMPro.TMP_Text>(true).Any(t=>t.name=="Infantry native-map landing zone"&&t.gameObject.activeSelf),"Native map LZ marker not created");
            var f6=Spawn(paraIndex,new Vector3(-50,y+.2f,-40),own);f6.SetMode(SquadMode.Carried,a.persistentID.Id,10);
            var f7=Spawn(paraIndex,new Vector3(-80,y+.2f,-40),own);f7.SetMode(SquadMode.Carried,a.persistentID.Id,20);
            // No cockpit is spawned by this fixture. Native ramp HUD callbacks
            // require one, so clear only the local cockpit association for release.
            AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,null,null);
            var freshBefore=Squad.Live.ToArray();cargo.Fire(a,null,Vector3.zero,F.Get<WeaponStation>(cargo,"weaponStation"),default(GlobalPosition));await UniTask.Delay(80);
            var fresh=Squad.Live.FirstOrDefault(s=>s!=null&&!freshBefore.Contains(s)&&s.CarrierId==a.persistentID.Id);
            Check(cargo.ammo==0&&fresh?.Flight!=null&&fresh.Flight.JumpMode==2&&fresh.Flight.HasLZ,"Native cargo lost accepted HAHO LZ");
            string f6Result=Transport.Execute(a,15);Check(f6.Flight!=null&&f7.Flight!=null&&f6.Flight.JumpMode==2,"F6 shared release failed "+f6Result);
            // Test F7 independently on a returning identity.
            var selected=Spawn(paraIndex,new Vector3(-110,y+.2f,-40),own);selected.SetMode(SquadMode.Carried,a.persistentID.Id,30);AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,a,null);
            string f7Result=SquadCommands.Execute(player,selected.Vehicle.persistentID.Id,4,0);Check(selected.Flight!=null&&selected.Flight.JumpMode==2,"F7 release failed "+f7Result);
            await NativeLzChecks053.Run(a,fresh,y);
            CommandLandingZones.Tick();await UniTask.Delay(400);CommandLandingZones.Tick();
            ParachutePlan.Set(a,1,true,lz);Check(fresh.Flight.JumpMode==2&&selected.Flight.JumpMode==2,"Explicit HALO override changed an airborne copy");
            foreach(var s in new[]{fresh,f6,f7,selected})s.SetMode(SquadMode.Ground,0,0);
            CommandLandingZones.Tick();await UniTask.Delay(400);CommandLandingZones.Tick();NativeLandingZoneMarkers.Refresh(DynamicMap.i);
            Check(!CommandLandingZones.All.Any()&&!ParachutePlan.For(a).HasLZ,"Completed LZ was not cleared");
            Record("PASS native cargo and F6/F7 releases copy HAHO destination; explicit HALO does not redirect released flights; completed marker/plan removed.");

            foreach(int index in new[]{6,paraIndex})
            {
                var s=Spawn(index,new Vector3(-300+index*10,y+.2f,-300),own);s.transform.position+=Vector3.up*300;s.Vehicle.rb.position=s.transform.position;Physics.SyncTransforms();
                var saved=new SavedVehicle{holdPosition=true,waypoints=new List<VehicleWaypoint>{new VehicleWaypoint{position=lz,objective="Unit Spawn"},new VehicleWaypoint{position=new Vector3(330,y+.04f,350).ToGlobalPosition(),objective="Unit Spawn"}}};
                s.Vehicle.LinkSavedUnit(saved);AccessTools.Method(typeof(GroundVehicle),"GetMissionWaypoints").Invoke(s.Vehicle,new object[]{saved});
                Check(s.Mode==SquadMode.Paradropping&&s.Flight.Members.All(m=>m.Phase==FlightPhase.Chute),"Editor air spawn did not use individual parachutes "+index);
                Check(index==paraIndex?s.Flight.JumpMode==2&&s.Flight.HasLZ&&s.GetComponent<EditorWaypoints>().Remaining==1:s.Flight.JumpMode==0&&!s.Flight.HasLZ&&s.GetComponent<EditorWaypoints>().Remaining==2,"Editor waypoint guidance wrong "+index);
                Check(!s.OptionalParachutes,"Editor spawn charged optional kit/ammo penalty");
            }
            Record("PASS native saved-unit link/GetMissionWaypoints: normal editor-airborne unit gets round parachutes; capable unit consumes first spawn waypoint as HAHO LZ and retains next waypoint, without optional ammo penalty.");

            var radarDefinition=Encyclopedia.i.buildings.First(d=>d.unitName.IndexOf("radar",StringComparison.OrdinalIgnoreCase)>=0);
            var building=Spawner.i.SpawnUnit(radarDefinition,new Vector3(850,y,-100),Quaternion.identity,Vector3.zero,null,null);building.HQ.Value=enemy;
            UnitRegistry.persistentUnitLookup[building.persistentID]=new PersistentUnit(building,building.persistentID);var buildingReport=new TrackingInfo(building);buildingReport.UpdateInfo(building.transform.position.ToGlobalPosition());buildingReport.lastSpottedTime=Time.timeSinceLevelLoad;own.trackingDatabase[building.persistentID]=buildingReport;NativeContacts.Reset();
            foreach(var turret in building.GetComponentsInChildren<Turret>(true))turret.enabled=false;
            var demo=Spawn(paraIndex,new Vector3(885,y+.2f,-100),own);await UniTask.Delay(120);
            var demoOrder=Demolition.Designate(demo,building);Check(demo.ChargeOrder!=null,"Demolition approach rejected at edge: "+demoOrder);
            var retreat=F.Get<GlobalPosition>(demo.ChargeOrder,"retreat").ToLocalPosition();
            Check(retreat.x<900f,"Retreat fallback left the only supported floor");
            Record("PASS native demolition order accepted near supported floor edge with best-effort retreat point="+retreat+" withdrawal="+Demolition.WithdrawalDistance);
            NavigationPolicy.Hold(demo);

            var shooter=Spawn(6,new Vector3(-450,y+.2f,100),own);var cricketDef=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Cricket"));
            var target=Spawner.i.SpawnAircraft(null,cricketDef.unitPrefab,new Loadout(),1,default(LiveryKey),new Vector3(-450,y+4,280).ToGlobalPosition(),Quaternion.Euler(0,80,0),Vector3.zero,null,null,"Parked Cricket050",1,1);target.HQ.Value=enemy;
            UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);target.enabled=false;foreach(var part in target.GetAllParts())if(part?.rb!=null)part.rb.isKinematic=true;
            await UniTask.Delay(100);var report=new TrackingInfo(target);report.UpdateInfo(target.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;own.trackingDatabase[target.persistentID]=report;NativeContacts.Reset();
            var gunner=shooter.Members.First(m=>m.Role==Role.MachineGun);var stations=F.Get<WeaponStation[]>(gunner.Turret,"weaponStations");foreach(var station in stations)station.AssessAmmo();
            float priority=0;AccessTools.Method(typeof(Turret),"AssessTargetPriority").Invoke(gunner.Turret,new object[]{target,priority});
            Check(F.Get<Unit>(gunner.Turret,"target")==target,"Native turret refused reported parked Cricket");
            var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.layer=PhysicsLayers.Statics;wall.transform.position=new Vector3(-450,y+15,190);wall.transform.localScale=new Vector3(120,30,2);Physics.SyncTransforms();await UniTask.Delay(700);
            Check(!PrimaryAircraftOpportunity.Clear((Gun)gunner.Weapon,target),"Aircraft opportunity ignored terrain obstruction");
            Record("PASS native primary turret acquires reported parked Cricket without assigning its target; clear-shot fallback refuses intervening obstacle. Actual moving-aircraft battle and hardware/remote acceptance remain separate.");
            AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,null,null);
        }
    }
}
