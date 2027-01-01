using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using RoadPathfinding;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class StabilityChecks
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string s){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"stability-062.txt"),s+"\n");}
        private static FactionHQ HQ(string name)
        {var go=new GameObject(name);go.SetActive(false);go.AddComponent<Mirage.NetworkIdentity>();var h=go.AddComponent<FactionHQ>();h.enabled=false;go.SetActive(true);return h;}
        private static bool SkipFixtureRpc(){return false;}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"stability-062.txt"),"Controlled Encyclopedia fixture: native detector callbacks verified; HQ client RPC suppressed because no mission-networked factions exist. Player/map/remote reporting acceptance remains open.\n");
            var fixtureHarmony=new Harmony("NOInfantry.StabilityFixture");
            fixtureHarmony.Patch(AccessTools.Method(typeof(FactionHQ),"RpcUpdateTrackingInfo"),prefix:new HarmonyMethod(typeof(StabilityChecks),nameof(SkipFixtureRpc)));
            Record("0.6.2 actual native ground movement, narrow-corridor connector and GSR checks. Normal mission/remote acceptance separate.");
            foreach(var d in Catalog.Definitions)
            {
                string key=d.jsonKey.Substring(Catalog.Prefix.Length);
                Check(d.unitPrefab.GetComponentsInChildren<Radar>(true).Length==0,"Inherited air radar remains on "+key);
                Check((d.unitPrefab.GetComponent<ReconGSR>()!=null)==ReconGSR.Eligible(key),"Wrong GSR team eligibility "+key);
            }
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.layer=PhysicsLayers.Statics;
            float y=Mathf.Max(400,Datum.LocalSeaY+400);floor.transform.position=new Vector3(0,y-.5f,0);floor.transform.localScale=new Vector3(15000,1,15000);Physics.SyncTransforms();
            var own=HQ("GSR own HQ");var enemy=HQ("GSR target HQ");
            Plugin.GroundHeight.Value=.3429577f;Plugin.ReconRadarRange.Value=6000;
            var s=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,new Vector3(0,y+.35f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Stability infantry",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(200);NavigationPolicy.SetSquad(s,false);
            var dest=(s.transform.position+Vector3.forward*35).ToGlobalPosition();GroundMovement.SetDestination(s,dest,true);
            float until=Time.time+20,maxError=0,maxRise=0;
            while(s.HasDestination&&Time.time<until)
            {
                maxRise=Mathf.Max(maxRise,Mathf.Abs(s.transform.position.y-y));
                foreach(var m in s.Members)maxError=Mathf.Max(maxError,new Vector2(m.Part.transform.position.x-s.transform.position.x,m.Part.transform.position.z-s.transform.position.z).magnitude);
                await UniTask.Yield();
            }
            Check(Vector3.Distance(s.transform.position,dest.ToLocalPosition())<1,"Held squad failed ordinary native-converted movement");
            Check(maxRise<1&&maxError<28,"Root/feet diverged on flat ground: rise="+maxRise+" error="+maxError);
            Record("PASS flat native movement with saved player offset: maximum root rise="+maxRise+" member distance="+maxError);
            Plugin.RoadCorridor.Value=5;var graph=new RoadNetwork();var road=new Road();
            road.AddPoint((s.transform.position+Vector3.right*30-Vector3.forward*10).ToGlobalPosition());road.AddPoint((s.transform.position+Vector3.right*30+Vector3.forward*300).ToGlobalPosition());graph.roads.Add(road);graph.RegenerateNetwork();
            GroundMovement.SetDestination(s,(s.transform.position+Vector3.forward*200).ToGlobalPosition(),true);s.Route=RoadRoute.Create(s,graph);
            Check(s.Route!=null&&s.Route.FollowingRoads&&s.Route.InsideCorridor(s.transform.position),"5m corridor rejected a physically reachable 30m road connector");
            Record("PASS 5m following corridor accepts separate 30m native-road approach");s.RememberHold();
            var recon=Spawner.i.SpawnVehicle(Catalog.Definitions[4].unitPrefab,new Vector3(100,y+.3f,100).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"GSR recon",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(1200);var sensor=recon.GetComponent<ReconGSR>().Sensor;Check(sensor!=null&&sensor.GetRadarRange()==6000,"GSR did not bind actual 6km native sensor");
            var targetDef=Encyclopedia.i.vehicles.First(d=>d!=null&&d.unitPrefab!=null&&!Catalog.Is(d));
            var near=Spawner.i.SpawnVehicle(targetDef.unitPrefab,(recon.transform.position+Vector3.right*5900).ToGlobalPosition(),Quaternion.identity,Vector3.zero,enemy,"GSR within",1,true,null);
            var far=Spawner.i.SpawnVehicle(targetDef.unitPrefab,(recon.transform.position+Vector3.right*6100).ToGlobalPosition(),Quaternion.identity,Vector3.zero,enemy,"GSR beyond",1,true,null);
            foreach(var v in new[]{near,far}){v.enabled=false;v.rb.isKinematic=true;}
            var def=Encyclopedia.i.buildings.First(d=>d!=null&&d.unitPrefab!=null&&d.name=="Emplacement1_ATGM");
            var building=Spawner.i.SpawnBuilding(def.unitPrefab,(recon.transform.position+Vector3.forward*1000).ToGlobalPosition(),Quaternion.identity,enemy,null,"GSR building",false,default(NuclearOption.SavedMission.SavedBuilding.FactoryOptions));
            var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.layer=PhysicsLayers.Statics;blocker.transform.position=recon.transform.position+Vector3.right*3000+Vector3.up*50;blocker.transform.localScale=new Vector3(30,200,2000);Physics.SyncTransforms();
            Check(Physics.Linecast(sensor.GetScanPoint().position,near.transform.position+Vector3.up,PhysicsLayers.StaticsMask),"Missing deliberate terrain-like LOS blocker");
            // Encyclopedia does not construct a mission battlefield grid.
            // Populate the same native grid API used by mission unit updates.
            BattlefieldGrid.GenerateGrid(20000,1000);
            foreach(var u in new Unit[]{recon.Vehicle,near,far,building}){GridSquare cell=null;BattlefieldGrid.UpdateUnit(u,ref cell);UnitRegistry.persistentUnitLookup[u.persistentID]=new PersistentUnit(u,u.persistentID);}
            await UniTask.Delay(400);var seen=new HashSet<Unit>();sensor.onDetectTarget+=u=>seen.Add(u);
            Check(ReconGSR.EffectiveRange(6000,0)==6000&&ReconGSR.EffectiveRange(6000,30)==1500&&
                ReconGSR.EffectiveRange(6000,90)==375,"GSR attenuation curve changed");
            Check(!sensor.InVisualRange(near)&&!sensor.InVisualRange(far)&&sensor.InVisualRange(building),"GSR obstruction or clear target eligibility incorrect");
            sensor.DetectTarget(near);
            Check(!seen.Contains(near),"GSR shared a blocked contact");
            blocker.transform.localScale=new Vector3(.1f,200,2000);Physics.SyncTransforms();
            Check(sensor.InVisualRange(near),"A thin obstruction blanked the radar completely");
            blocker.SetActive(false);Physics.SyncTransforms();
            Check(sensor.InVisualRange(near)&&!sensor.InVisualRange(far),"Clear GSR range incorrect");
            until=Time.time+12;
            while(Time.time<until&&(!seen.Contains(near)||!seen.Contains(building))){recon.GetComponent<ReconGSR>().Scan();await UniTask.Delay(200);}
            Record("GSR near state: disabled="+near.disabled+" position="+near.transform.position+" radar="+recon.transform.position);
            Record("GSR native reports: near="+seen.Contains(near)+" building="+seen.Contains(building)+" far="+seen.Contains(far)+" operational="+sensor.IsOperational());
            Check(seen.Contains(near)&&seen.Contains(building)&&!seen.Contains(far),"Native detector jobs did not report eligible ground/building targets within 6km");
            fixtureHarmony.UnpatchSelf();
            Record("PASS GSR rejects the 5.9km vehicle behind 30m of material, sees through a thin screen, reports the clear vehicle and building and excludes the 6.1km vehicle.");
        }
    }
}

