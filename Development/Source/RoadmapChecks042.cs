using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class RoadmapChecks042
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"roadmap042.txt"),text+"\n");Plugin.Log.LogInfo("ROADMAP042 "+text);}
        private static Squad Spawn(int index,Vector3 at,FactionHQ hq,bool hold=true)
        {
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Roadmap042",1,true,null);
            unit.HQ.Value=hq;UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
            var squad=unit.GetComponent<Squad>();squad.Initialize();if(hold)NavigationPolicy.Hold(squad);return squad;
        }
        internal static async UniTask Run(FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"roadmap042.txt"),"Controlled native roadmap integration; player and remote acceptance separate.\n");
            if(Environment.GetCommandLineArgs().Contains("--infantry-waypoint-debug"))
            {
                var idx=Enumerable.Range(0,Catalog.Specs.Length).Single(i=>Catalog.Specs[i].Key=="CSAR_SF");
                var start=new Vector3(0,y+.1f,-180);
                var movers=Enumerable.Range(0,5).Select(i=>Spawn(idx,start+Vector3.right*(25*i),enemy,false)).ToArray();
                var held=Spawn(idx,start-Vector3.right*35,enemy,true);
                var late=new[] {held}.Concat(movers).ToArray();
                var starting=late.Select(s=>s.transform.position.ToGlobalPosition()).ToArray();
                foreach(var s in late)
                {
                    s.AutonomousObjectives=false;
                    var goals=new SavedVehicle{waypoints=new System.Collections.Generic.List<VehicleWaypoint>{
                        new VehicleWaypoint{position=(s.transform.position+Vector3.forward*10).ToGlobalPosition(),objective="Unit Spawn"}}};
                    AccessTools.Method(typeof(GroundVehicle),"GetMissionWaypoints").Invoke(s.Vehicle,new object[]{goals});
                }
                var debugDeadline=Time.time+25;
                while(movers.Any(s=>s.GetComponent<EditorWaypoints>().Remaining>0)&&Time.time<debugDeadline)await UniTask.Yield();
                Check(movers.All(s=>!s.AutonomousObjectives&&s.GetComponent<EditorWaypoints>().Remaining==0),"Five opposing Special Forces squads did not finish their late-loaded waypoints with objective autonomy off.");
                Check(Vector3.Distance(held.transform.position,starting[0].ToLocalPosition())<1.5f&&held.GetComponent<EditorWaypoints>().Remaining==1,"Explicit HOLD was overridden by a late-loaded waypoint.");
                Record("PASS five opposing Special Forces finished editor waypoints with autonomy off, while the explicitly held squad stayed put.");
                return;
            }
            var optional=Encyclopedia.i.aircraft.FirstOrDefault(d=>d.jsonKey=="P220Primrose");
            Record("P220 definition="+(optional==null?"not loaded":optional.unitName));
            if(optional!=null)
            {
                var prefab=optional.unitPrefab.GetComponent<Aircraft>();
                foreach(var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                    Record("P220 render="+renderer.name+" mesh="+(renderer.GetComponent<MeshFilter>()?.sharedMesh?.name??(renderer is SkinnedMeshRenderer skin?skin.sharedMesh?.name:"none"))+" local="+prefab.transform.InverseTransformPoint(renderer.transform.position)+" materials="+string.Join(",",renderer.sharedMaterials.Where(m=>m!=null).Select(m=>m.name)));
                foreach(var door in prefab.GetComponentsInChildren<BayDoor>(true))Record("P220 door="+door.name+" type="+door.GetType().Name);
                foreach(var set in prefab.weaponManager.hardpointSets)Record("P220 hardpoint="+string.Join(",",set.weaponOptions.Where(m=>m!=null).Select(m=>m.name+" cargo="+m.Cargo)));
            }
            var airborne=Spawn(13,new Vector3(-100,y+.1f,0),own);await UniTask.Delay(200);
            Check(airborne.Members.Length==6&&ParachutePlan.Capable(airborne.Spec),"Six-man Airborne AT team missing");
            Check(airborne.Members.Count(m=>LightGuidedLauncher.Is(m.Secondary))==2&&airborne.Members.Count(m=>m.Secondary?.info?.shortName=="AT-145")==2&&airborne.Members.Count(m=>m.Secondary?.info?.shortName=="MANPADS")==1,"AT/MANPADS airborne composition wrong");
            Check(airborne.Members.All(m=>m.Weapon is Gun&&m.Weapon.info.shortName=="7.62 DMR"&&m.Weapon.info.blastDamage==0&&m.Weapon.GetFullAmmo()>0),"Airborne DMR native primary profile/inventory missing");
            Check(Catalog.Specs[6].Members.Length==8&&Catalog.Specs[10].Members.Length==10,"Existing squads changed size");Record("PASS appended six-man Airborne AT team: 2 AT145, 2 LATGM, MANPADS, scout; six native 7.62 DMR primaries and finite ammo.");
            var block=GameObject.CreatePrimitive(PrimitiveType.Cube);block.layer=PhysicsLayers.Statics;block.transform.position=new Vector3(100,y+.15f,0);block.transform.localScale=new Vector3(25,.3f,25);block.transform.rotation=Quaternion.Euler(0,0,7);Physics.SyncTransforms();
            var feet=Spawn(6,new Vector3(100,y+.2f,0),own);await UniTask.Delay(1300);
            foreach(var m in feet.Members)
            {
                Vector3 point;Check(WalkSurface.GroundNear(m.Part.transform.position,feet.Vehicle,null,.04f,1f,1f,out point),"No actual support found for grounded soldier");
                Check(m.Part.transform.position.y>=point.y-.06f,"Grounded soldier sunk under raised/sloping support");
            }
            Record("PASS grounded members correct to individual sloping/raised support instead of remaining below the surface.");
            var mover=Spawn(6,new Vector3(0,y+.1f,-180),own);await UniTask.Delay(150);
            var saved=new SavedVehicle{waypoints=new System.Collections.Generic.List<VehicleWaypoint>{new VehicleWaypoint{position=new Vector3(0,y+.1f,-172).ToGlobalPosition(),objective="Unit Spawn"},new VehicleWaypoint{position=new Vector3(8,y+.1f,-172).ToGlobalPosition(),objective="Unit Spawn"}}};
            var roundtrip=JsonUtility.FromJson<SavedVehicle>(JsonUtility.ToJson(saved));Check(roundtrip.waypoints.Count==2,"Native waypoint save/load roundtrip lost data");
            AccessTools.Method(typeof(GroundVehicle),"GetMissionWaypoints").Invoke(mover.Vehicle,new object[]{roundtrip});
            await UniTask.Delay(300);Check(!mover.HasDestination,"Native saved waypoints overrode HOLD");NavigationPolicy.SetSquad(mover,true);
            float until=Time.time+20;while(mover.GetComponent<EditorWaypoints>().Remaining>0&&Time.time<until)await UniTask.Yield();
            Check(mover.GetComponent<EditorWaypoints>().Remaining==0&&Vector3.Distance(mover.transform.position,new Vector3(8,y+.1f,-172))<1.5f,"Saved editor waypoints did not progress through actual ground movement");
            NavigationPolicy.Hold(mover);Record("PASS native SavedVehicle waypoint serialization, HOLD preservation and actual sequential two-point ground travel.");
            var supplyDef=Encyclopedia.i.vehicles.First(d=>!Catalog.Is(d)&&d.unitPrefab!=null&&d.unitPrefab.GetComponentInChildren<Rearmer>(true)!=null);
            var supply=Spawner.i.SpawnVehicle(supplyDef.unitPrefab,new Vector3(-100,y+1f,8).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Roadmap native supply",1,true,null);supply.HQ.Value=own;supply.enabled=false;supply.rb.isKinematic=true;
            var rearmer=supply.GetComponentInChildren<Rearmer>(true);rearmer.enabled=false;rearmer.SetCapacity(10000);if(!own.RearmMissionController.Rearmers.Contains(rearmer))own.RearmMissionController.Rearmers.Add(rearmer);
            foreach(var m in airborne.Members)foreach(var w in new[]{m.Weapon,m.Secondary})
            {if(w==null)continue;w.enabled=false;if(w is Gun gun){F.Set(gun,"bulletsLoaded",0);F.Set(gun,"magazines",0);F.Set(gun,"timeUntilReload",0f);}w.ammo=0;}
            airborne.Vehicle.radarAlt=50f;float before=rearmer.Capacity;SquadSupply.Reset();SquadSupply.Tick(airborne);await UniTask.Delay(250);
            Check(airborne.Members.All(m=>m.Weapon.GetAmmoTotal()==m.Weapon.GetFullAmmo()&&(m.Secondary==null||m.Secondary.GetAmmoTotal()==m.Secondary.GetFullAmmo())),"Actual footprint lookup failed native all-weapon resupply with stale radar altitude");
            Check(rearmer.Capacity<before,"Native resupply did not consume stock");
            supply.transform.position+=Vector3.right*1000;Check(!SquadSupply.Reachable(airborne,rearmer),"Out-of-range supply accepted");Record("PASS actual native supply lookup/transaction with stale 50m proxy radar altitude; DMR/AT145/LATGM/MANPADS refilled and stock consumed; out-of-range station rejected.");
            var building=Spawner.i.SpawnUnit(Encyclopedia.i.buildings.First(d=>d.name=="Emplacement1_ATGM"),new Vector3(250,y+.1f,200),Quaternion.identity,Vector3.zero,null,null);building.HQ.Value=enemy;
            foreach(var part in building.GetAllParts())F.Set(part,"armorProperties",new ArmorProperties{pierceArmor=100,blastArmor=1,pierceTolerance=1,blastTolerance=1,fireTolerance=1});
            Check(!BuildingDamage.CanDamage(airborne.Members[0].Weapon,building),"Rifle selected an invulnerable building");
            Check(BuildingDamage.CanDamage(airborne.Members[0].Secondary,building),"AT145 rejected damageable building");
            foreach(var part in building.GetAllParts())F.Set(part,"armorProperties",new ArmorProperties{pierceArmor=10000,blastArmor=10000,pierceTolerance=1,blastTolerance=1,fireTolerance=1});
            Check(!BuildingDamage.CanDamage(airborne.Members[0].Secondary,building),"AT145 ignored native immunity");
            Record("PASS live native building armor gates rifle and AT target/fire eligibility without changing building damage.");
            var defenders=Spawn(3,new Vector3(-300,y+.1f,-150),own);await UniTask.Delay(100);
            foreach(var m in defenders.Members){m.Weapon.enabled=false;m.Turret.enabled=false;m.Secondary.enabled=false;m.SecondaryTurret.enabled=false;}
            var aircraftDef=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Cricket"));
            var one=Spawner.i.SpawnAircraft(null,aircraftDef.unitPrefab,new Loadout(),1,default(LiveryKey),new Vector3(-300,y+250,300).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"IR first target",1,1);
            var two=Spawner.i.SpawnAircraft(null,aircraftDef.unitPrefab,new Loadout(),1,default(LiveryKey),new Vector3(-100,y+250,300).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"IR alternative",1,1);
            foreach(var a in new[]{one,two}){a.HQ.Value=enemy;a.rb.isKinematic=true;UnitRegistry.persistentUnitLookup[a.persistentID]=new PersistentUnit(a,a.persistentID);TrackingInfo report=new TrackingInfo(a);report.UpdateInfo(a.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;own.trackingDatabase[a.persistentID]=report;}
            NativeContacts.Reset();
            var launch=(MissileLauncher)defenders.Members[0].Secondary;
            var shot=Spawner.i.SpawnMissile(launch.missile,defenders.Members[0].Part.transform.position+Vector3.up*2,Quaternion.LookRotation(one.transform.position-defenders.transform.position),Vector3.forward*200,one,defenders.Vehicle);
            Record("MANPADS native missile="+launch.missile.jsonKey+" seekers="+string.Join(",",shot.GetComponentsInChildren<MissileSeeker>(true).Select(s=>s.GetType().Name))+" target="+shot.targetID.Id+" expected="+one.persistentID.Id+" owner="+shot.ownerID.Id+" faction="+shot.HQ.Value);
            Check(shot!=null&&ManpadsCoordination.Covered(own,one),"Native MANPADS launch was not tracked");
            Check(!ManpadsCoordination.Allows(defenders,defenders.Members[1],one),"Second MANPADS failed to prefer an unengaged reported aircraft");
            var seeker=shot.GetComponent<IRSeeker>();F.Set(seeker,"IRTarget",new IRSource(one.transform,1,false));F.Set(seeker,"targetUnit",one);F.Set(seeker,"dazzleAmount",1e12f);
            var flare=new GameObject("Native flare-source fixture");flare.transform.position=one.transform.position+Vector3.right*5;
            AccessTools.Method(typeof(IRSeeker),"IRSeeker_OnTargetFlare").Invoke(seeker,new object[]{new IRSource(flare.transform,100,true)});
            Check(shot.targetID!=one.persistentID&&ManpadsCoordination.Covered(own,one),"Native decoy defeat was not retained for alternate-target selection");
            own.trackingDatabase.Remove(two.persistentID);NativeContacts.Reset();
            Check(ManpadsCoordination.Allows(defenders,defenders.Members[1],one),"Recent flare defeat permanently blocked the only suitable target");
            Record("PASS actual native MANPADS launch tracking, alternative-aircraft selection, native flare-induced lock defeat and single-target fallback.");

        }
    }
}
