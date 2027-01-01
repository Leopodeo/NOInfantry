using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class MortarContactChecks049
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string message){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"mortar049.txt"),message+"\n");Plugin.Log.LogInfo("MORTAR049 "+message);}
        private static float Health(Unit unit)=>unit.GetAllParts().Where(p=>p!=null).Sum(p=>Mathf.Max(0,p.hitPoints));
        private static void Observe(FactionHQ own,Unit target)
        {var report=new TrackingInfo(target);report.UpdateInfo(target.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;own.trackingDatabase[target.persistentID]=report;NativeContacts.Reset();}
        internal static async UniTask Run(FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"mortar049.txt"),"Native radar-station target/ground-point contact versus intervening obstacles.\n");
            var candidates=Encyclopedia.i.buildings.Where(d=>d.unitName.IndexOf("radar",StringComparison.OrdinalIgnoreCase)>=0||d.name.IndexOf("radar",StringComparison.OrdinalIgnoreCase)>=0).ToArray();
            Record("Native radar candidates: "+string.Join(", ",candidates.Select(d=>d.name+" / "+d.unitName)));
            var definition=candidates.FirstOrDefault(d=>d.unitName.IndexOf("station",StringComparison.OrdinalIgnoreCase)>=0)??candidates.FirstOrDefault();Check(definition!=null,"No native radar definition");
            var building=Spawner.i.SpawnUnit(definition,new Vector3(0,y,600),Quaternion.identity,Vector3.zero,null,null);building.HQ.Value=enemy;
            UnitRegistry.persistentUnitLookup[building.persistentID]=new PersistentUnit(building,building.persistentID);
            foreach(var turret in building.GetComponentsInChildren<Turret>(true))turret.enabled=false;
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[12].unitPrefab,new Vector3(0,y+.1f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Mortar049",1,true,null);unit.HQ.Value=own;
            UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
            var team=unit.GetComponent<Squad>();team.Initialize();NavigationPolicy.Hold(team);team.MortarAutomatic=false;
            await UniTask.Delay(250);
            var member=team.Members.First(m=>m.Role==Role.Mortar);var gun=(Gun)member.Weapon;var point=building.transform.position.ToGlobalPosition();float speed;Vector3 aim;
            var colliders=building.GetComponentsInChildren<Collider>(true).Where(c=>c.enabled&&!c.isTrigger).ToArray();
            foreach(var collider in colliders)Record("Native collider "+collider.name+" size="+collider.bounds.size+" owner="+WalkSurface.Owner(collider)?.persistentID.Id+" target="+building.persistentID.Id);
            MortarTrajectory.Reset();bool named=MortarTrajectory.Try(gun,building,out speed,out aim);Record("Named unit: "+named+" | "+MortarTrajectory.Problem(gun));
            MortarTrajectory.Reset();bool marked=MortarTrajectory.Try(gun,point,Vector3.zero,null,out speed,out aim);Record("Ground point inside native station: "+marked+" | "+MortarTrajectory.Problem(gun));
            Check(named&&marked,"Native radar station incorrectly blocks its own intended unit or point impact");
            Record("PASS native radar station unit and ground-point trajectories");
            var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];var start=muzzle.position;
            float charge,flight;Vector3 shot,impact;float gravity=9.81f*gun.info.gravMult;
            Check(MortarTrajectory.AtElevation(point.ToLocalPosition()-start,Vector3.zero,gravity,25,gun.info.muzzleVelocity,out charge,out shot,out flight,out impact),"Missing fixed native low-arc test solution");
            var end=start+impact;
            // Put the second station's foundation on this exact flight path,
            // as on elevated terrain; a ground-level dish may lie below it.
            float crossing=(500f-start.z)/(shot.z*charge);
            var otherAt=start+shot*(charge*crossing)+Vector3.down*(.5f*gravity*crossing*crossing)-Vector3.up;
            var other=Spawner.i.SpawnUnit(definition,otherAt,Quaternion.identity,Vector3.zero,null,null);other.HQ.Value=enemy;
            UnitRegistry.persistentUnitLookup[other.persistentID]=new PersistentUnit(other,other.persistentID);
            foreach(var turret in other.GetComponentsInChildren<Turret>(true))turret.enabled=false;
            Physics.SyncTransforms();string problem;
            Check(!ShotPath.MortarArc(start,shot,charge,gravity,flight,end,unit,null,out problem),"Point fire ignored an intervening same-name radar");
            Record("Other same-name unit blocked: "+problem);
            Check(problem.StartsWith("blocked by "+other.unitName+" at ")&&!problem.Contains("#"),"Unexpected obstruction label");
            Check(!ShotPath.MortarArc(start,shot,charge,gravity,flight,end,unit,building,out problem),"Named fire ignored another unit sharing target name");
            UnityEngine.Object.Destroy(other.gameObject);await UniTask.Yield();Physics.SyncTransforms();
            Check(ShotPath.MortarArc(start,shot,charge,gravity,flight,end,unit,building,out problem),
                "Removing the intervening radar did not clear the same shot: "+problem);
            building.HQ.Value=own;own.factionUnits.Add(building.persistentID);Physics.SyncTransforms();
            Check(!ShotPath.MortarArc(start,shot,charge,gravity,flight,end,unit,null,out problem),"Point contact waiver accepted friendly building");
            Check(!CombatSafety.FriendlyImpactClear(team,point),"Friendly impact safety accepted friendly radar");
            own.factionUnits.Remove(building.persistentID);building.HQ.Value=enemy;
            // This is one broad TerrainCollider spanning the landing point,
            // with a ridge midway. A footprint-only terrain waiver would fail.
            var terrainData=new TerrainData{heightmapResolution=33,size=new Vector3(80,150,800)};
            var heights=new float[33,33];for(int z=11;z<=16;z++)for(int x=0;x<33;x++)heights[z,x]=.9f;terrainData.SetHeights(0,0,heights);
            var ridge=new GameObject("Intervening terrain ridge049");ridge.layer=PhysicsLayers.Statics;ridge.transform.position=new Vector3(-40,y-.5f,-20);ridge.AddComponent<TerrainCollider>().terrainData=terrainData;Physics.SyncTransforms();
            Check(!ShotPath.MortarArc(start,shot,charge,gravity,flight,end,unit,null,out problem),"Point target waiver ignored intervening terrain");
            Record("Terrain ridge blocked: "+problem);
            UnityEngine.Object.Destroy(ridge);await UniTask.Yield();UnityEngine.Object.Destroy(terrainData);Physics.SyncTransforms();
            MortarTrajectory.Reset();Check(MortarTrajectory.Try(gun,point,Vector3.zero,null,out speed,out aim),"Radar point failed after obstacle removal");
            Record("PASS real target accepted while same-name second unit, friendly impact and intervening broad terrain collider remain blocked.");
            Observe(own,building);string result=MortarOrders.Designate(team,building);Check(MortarOrders.Target(team)==building,"Manual station target rejected: "+result);
            float hp=Health(building);int ammo=gun.GetAmmoTotal();float until=Time.time+22;
            while(building!=null&&!building.disabled&&Health(building)>=hp&&Time.time<until)
            {Observe(own,building);MortarFireControl.Tick(team);await UniTask.Yield();}
            Check(gun.GetAmmoTotal()<ammo&&(building==null||building.disabled||Health(building)<hp),"Native named mortar mission did not fire/damage radar: "+MortarTrajectory.Problem(gun));
            Record("PASS manually designated native radar takes real custom-shell damage; finite ammo "+ammo+" -> "+gun.GetAmmoTotal());
            MortarOrders.Clear(team);MortarFireControl.OnDesignated(team);CombatSafety.ReleaseTriggers(team);team.MortarAutomatic=false;
            var pointBuilding=Spawner.i.SpawnUnit(definition,new Vector3(200,y,600),Quaternion.identity,Vector3.zero,null,null);pointBuilding.HQ.Value=enemy;
            UnitRegistry.persistentUnitLookup[pointBuilding.persistentID]=new PersistentUnit(pointBuilding,pointBuilding.persistentID);
            foreach(var turret in pointBuilding.GetComponentsInChildren<Turret>(true))turret.enabled=false;
            await UniTask.Delay(250);Observe(own,pointBuilding);point=pointBuilding.transform.position.ToGlobalPosition();hp=Health(pointBuilding);ammo=gun.GetAmmoTotal();
            var camouflage=Encyclopedia.i.scenery.FirstOrDefault(d=>d.name=="camoNet1"||d.jsonKey=="camoNet1");
            Check(camouflage!=null,"Missing native camouflage net scenery.");
            start=F.Get<Transform[]>(gun,"muzzles")[0].position;
            Check(MortarTrajectory.AtElevation(point.ToLocalPosition()-start,Vector3.zero,gravity,25,
                gun.info.muzzleVelocity,out charge,out shot,out flight,out impact),"Missing fixture arc through scenery.");
            float screenTime=flight*.84f;
            Vector3 screenPoint=start+shot*(charge*screenTime)+Vector3.down*(.5f*gravity*screenTime*screenTime);
            var net=Spawner.i.SpawnUnit(camouflage,screenPoint-Vector3.up*1.4f,Quaternion.identity,Vector3.zero,null,null);
            var netBox=net.GetComponentsInChildren<BoxCollider>(true)
                .First(c=>c.gameObject.layer==PhysicsLayers.IgnoreCollisions&&!c.isTrigger);
            var clearance=new GameObject("city1_buildings_clearance");
            clearance.layer=PhysicsLayers.ExclusionZones;
            clearance.transform.position=screenPoint+Vector3.up*2f;
            clearance.AddComponent<BoxCollider>().size=new Vector3(30,18,30);
            Physics.SyncTransforms();

            Vector3 above=screenPoint+Vector3.up*20f,below=screenPoint-Vector3.up*10f;
            Check(netBox.Raycast(new Ray(above,Vector3.down),out _,30f)&&
                Physics.Linecast(above,below,out _,PhysicsLayers.ExclusionZonesMask,QueryTriggerInteraction.Ignore),
                "Fixture line missed the actual scenery and clearance colliders.");
            Check(ShotPath.Segment(above,below,unit,null),"Decorative colliders blocked direct clearance.");
            var wall=new GameObject("Solid ground obstruction");
            wall.layer=PhysicsLayers.Statics;
            wall.transform.position=screenPoint+Vector3.up*10f;
            wall.AddComponent<BoxCollider>().size=new Vector3(6,1,6);
            Physics.SyncTransforms();
            Check(!ShotPath.Segment(above,below,unit,null),"Direct clearance ignored a solid obstacle.");
            UnityEngine.Object.Destroy(wall);
            await UniTask.Yield();
            Physics.SyncTransforms();
            Check(ShotPath.MortarArc(start,shot,charge,gravity,flight,start+impact,unit,null,out problem),
                "Camouflage and city clearance blocked the selected arc: "+problem);
            Record("PASS native camoNet1 and city exclusion volume are ignored by clearance; solid direct obstruction still blocks.");
            result=MortarOrders.DesignatePoint(team,point);Check(MortarOrders.PointRounds(team)==3,"Station point salvo rejected: "+result);
            until=Time.time+28;
            while(Time.time<until&&(MortarOrders.PointRounds(team)>0||pointBuilding!=null&&!pointBuilding.disabled&&Health(pointBuilding)>=hp))
            {MortarFireControl.Tick(team);await UniTask.Yield();}
            Check(MortarOrders.PointRounds(team)==0&&gun.GetAmmoTotal()==ammo-3,"Station point salvo did not consume exactly three shells: "+MortarTrajectory.Problem(gun));
            Check(pointBuilding==null||pointBuilding.disabled||Health(pointBuilding)<hp,"Ground-point native shells did not damage radar");
            await UniTask.Delay(1000);Check(gun.GetAmmoTotal()==ammo-3,"Completed station point salvo continued firing");
            Record("PASS ground-point station mission fires exactly three native custom mortar shells, passes camouflage/clearance geometry, damages the actual station and stops.");
        }
    }
}
