using System;
using System.IO;
using Cysharp.Threading.Tasks;
using RoadPathfinding;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class RoadNavigationChecks
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string text)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"road-navigation-validation.txt"),text+"\n");Plugin.Log.LogInfo("ROAD "+text);}
        internal static async UniTask Run()
        {
            bool local=Array.IndexOf(Environment.GetCommandLineArgs(),"--infantry-local-path-test")>=0;
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"road-navigation-validation.txt"),"Native road/pathfinding classes on a controlled obstacle course; not normal player map acceptance.\n");
            Record("Fixture process="+System.Diagnostics.Process.GetCurrentProcess().Id+", plugin="+Plugin.Version);
            var actual=LevelInfo.i==null?null:LevelInfo.i.roadNetwork;
            Record("Scene native road graph: "+(actual==null?"none":actual.roads.Count+" roads / "+actual.nodes.Count+" nodes"));
            float oldSpeed=Plugin.MoveSpeed.Value,oldCorridor=Plugin.RoadCorridor.Value,oldApproach=Plugin.RoadFinalApproach.Value;
            try
            {
                Plugin.MoveSpeed.Value=6;Plugin.RoadCorridor.Value=60;Plugin.RoadFinalApproach.Value=10;
                float y=Mathf.Max(0,Datum.LocalSeaY)+25;
                var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="Native road route fixture ground";floor.layer=PhysicsLayers.Statics;
                floor.transform.position=new Vector3(0,y-.5f,50);floor.transform.localScale=new Vector3(500,1,500);
                var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.name="Blocked direct route building";wall.layer=PhysicsLayers.Statics;
                wall.transform.position=new Vector3(0,y+8,10);wall.transform.localScale=new Vector3(40,16,90);Physics.SyncTransforms();
                var graph=new RoadNetwork();var road=new Road();
                foreach(var point in new[]{new Vector3(-60,y,0),new Vector3(-60,y,100),new Vector3(60,y,100),new Vector3(60,y,0)})road.AddPoint(point.ToGlobalPosition());
                graph.roads.Add(road);graph.RegenerateNetwork();Check(graph.Exists(),"Native graph generation produced no connected road.");
                var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,new Vector3(-60,y+.2f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Native road infantry test",1,true,null);
                await UniTask.Delay(100);var squad=unit.GetComponent<Squad>();GroundMovement.Snap(squad);
                var goal=new Vector3(60,y+.15f,0).ToGlobalPosition();Check(GroundMovement.SetDestination(squad,goal,true),"Manual route destination rejected.");
                squad.Route=local?null:RoadRoute.Create(squad,graph);
                if(!local)Check(squad.Route!=null&&squad.Route.FollowingRoads,"Native PathfindingAgent did not obtain a road route.");
                Record(local?"No-road fallback: direct route blocked; shared physical path query must find a detour.":"Native agent accepted the U-shaped road; straight route is blocked by a building.");
                float started=Time.time,maxZ=0,minZ=0,nextTrace=Time.time;bool progressedAway=false;
                while(squad.HasDestination&&Time.time-started<90)
                {
                    maxZ=Mathf.Max(maxZ,squad.transform.position.z);
                    minZ=Mathf.Min(minZ,squad.transform.position.z);
                    if(Time.time-started>8&&Mathf.Abs(squad.transform.position.z)>20)progressedAway=true;
                    if(Time.time>=nextTrace&&squad.Route!=null)
                    {
                        nextTrace=Time.time+2;
                        var points=F.Get<System.Collections.Generic.List<GlobalPosition>>(squad.Route.Agent,"waypoints");
                        Record("t="+(Time.time-started).ToString("F1")+", pos="+squad.transform.position+", nativeRoad="+squad.Route.FollowingRoads+", next="+(points.Count==0?"none":points[0].ToLocalPosition().ToString())+", stall="+squad.StalledSeconds+", progressWait="+squad.NoProgressSeconds+", route="+squad.Route.Outcome);
                    }
                    Check(!squad.Vehicle.enabled&&squad.Vehicle.rb.isKinematic,"Road routing re-enabled native wheeled propulsion.");
                    Check(!(Mathf.Abs(squad.transform.position.x)<20&&squad.transform.position.z<55&&squad.transform.position.z> -35),"Infantry crossed the blocking building.");
                    await UniTask.Delay(100);
                }
                Record("Route end pos="+squad.transform.position+", maximum detour="+maxZ+", manual="+squad.ManualDestination);
                Check(!squad.HasDestination&&!squad.ManualDestination&&Vector3.Distance(squad.transform.position,goal.ToLocalPosition())<1,"Native road route did not reach the commanded destination.");
                Check((local?minZ< -35||maxZ>55:maxZ>55)&&progressedAway,"Route did not take a physical detour away from the direct goal.");
                Check(F.Get<GlobalPosition>(squad.Vehicle,"destination")==goal,"Native destination field disagrees with the infantry order.");
                Record("PASS: "+(local?"bounded no-road physical path fallback":"native road graph + PathfindingAgent")+" traversed the obstacle detour, survived >8 s away-from-goal routing, reached the native destination field and retained kinematic squad control. Detour Z="+minZ+".."+maxZ);
                wall.GetComponent<Collider>().enabled=false;Physics.SyncTransforms();
                if(!local)
                {
                    // Return across the same U-shaped graph with the obstruction removed.
                    var returnGoal=new Vector3(-60,y+.15f,0).ToGlobalPosition();
                    Check(GroundMovement.SetDestination(squad,returnGoal,true),"Return order rejected");
                    var shortcut=RoadRoute.Create(squad,graph);
                    Check(shortcut!=null&&!shortcut.FollowingRoads&&shortcut.Outcome.Contains("cross-country"),"Clear direct route did not replace the long native road detour: "+shortcut?.Outcome);
                    Record("PASS native road retained around a solid obstacle, then replaced by checked direct route after obstacle removal.");
                }

            }
            finally{Plugin.MoveSpeed.Value=oldSpeed;Plugin.RoadCorridor.Value=oldCorridor;Plugin.RoadFinalApproach.Value=oldApproach;}
        }
    }
}
