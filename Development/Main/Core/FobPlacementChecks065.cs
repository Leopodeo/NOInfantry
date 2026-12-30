using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;
namespace NOInfantry.Squads
{
    internal static class FobPlacementChecks065
    {
        private static string path;
        private static void Check(bool ok,string text){if(!ok)throw new Exception("FOB065: "+text);}
        private static void Record(string text){File.AppendAllText(path,text+"\n");Plugin.Log.LogInfo("FOB065 "+text);}
        internal static async UniTask Run(Player player,FactionHQ own)
        {
            path=Path.Combine(BepInEx.Paths.GameRootPath,"fob065.txt");File.WriteAllText(path,"Actual native elevated terrain,F7zero-height map click,authoritative placement and full timed FOB. Ordinary terrain/remote acceptance separate.\n");
            GlobalPosition ground;Check(SquadCommandUI.TryMapGround(new GlobalPosition(42140,0,-213),out ground),"Native Opal land not loaded");
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[21].unitPrefab,ground,Quaternion.identity,Vector3.zero,own,"FOB065 engineers",1,true,null);unit.HQ.Value=own;UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
            var team=unit.GetComponent<Squad>();team.Initialize();NavigationPolicy.Hold(team);team.HoldFire=true;await UniTask.Delay(250);
            Record("Initial native ground="+ground+" globalY="+ground.y);
            VerifyClearance(team,ground.ToLocalPosition()+Vector3.up*160);
            GlobalPosition site=default(GlobalPosition);FobPlacement.Site fit=default(FobPlacement.Site);bool found=false;int logged=0;
            foreach(var seed in new[]{new Vector2(42140,-213),new Vector2(13000,18956)})
            {
                for(int z=-5;z<=5&&!found;z++)for(int x=-5;x<=5&&!found;x++)
                {
                    GlobalPosition candidate;if(!SquadCommandUI.TryMapGround(new GlobalPosition(seed.x+x*20,0,seed.y+z*20),out candidate))continue;
                    if(logged<5){Record("Native candidate="+candidate+" Y="+candidate.y);logged++;}
                    if(candidate.y<5)continue;
                    if(!FobPlacement.TryFit(team,candidate.ToLocalPosition(),out fit,out var reason))
                    {if(logged<10){Record("Rejected native site: "+reason);logged++;}continue;}
                    site=fit.Ground.ToGlobalPosition();found=true;
                }
                if(found)break;
            }
            Check(found,"No elevated flat unoccupied native terrain candidate near Opal");
            // Put this fixture's crew at its native surface before the UI order;
            // this is not a walking/navigation acceptance test.
            var origin=site.ToLocalPosition()+Vector3.left*10;team.transform.position=origin;team.Vehicle.rb.position=origin;
            for(int i=0;i<team.Members.Length;i++){Vector3 foot;var desired=origin+GroundFormation.CompactSlot(i,12);Check(WalkSurface.Ground(desired,unit,null,.04f,out foot),"Crew start lacks native ground");team.Members[i].Part.transform.position=foot;}
            MemberNavigation.Reset(team);GroundMovement.Snap(team);NavigationPolicy.Hold(team);Physics.SyncTransforms();
            var f7=UnityEngine.Object.FindObjectOfType<SquadCommandUI>()??new GameObject("FOB065 F7").AddComponent<SquadCommandUI>();SquadCommandUI.Toggle();
            var selected=F.Get<HashSet<uint>>(f7,"selected");selected.Clear();selected.Add(unit.persistentID.Id);AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            var map=F.Get<CommandMapView>(f7,"commandMap");var raw=map.Unproject(map.Project(site));Check(raw.y==0&&site.y>=5,"Test failed to exercise the map-height discrepancy");
            var button=F.Get<Button>(f7,"buildFob");Check(button.interactable&&button.gameObject.activeInHierarchy,"Engineer build control not available");button.onClick.Invoke();
            // BUILD now opens the shared construction list; select the FOB.
            var choice=F.Get<Button[]>(f7,"constructionButtons")[0];Check(choice.interactable&&choice.gameObject.activeInHierarchy,"FOB choice unavailable");choice.onClick.Invoke();
            Check(F.Get<SquadCommandUI.MapTool>(f7,"mapTool")==SquadCommandUI.MapTool.BuildSite,"F7 did not enter placement mode");
            AccessTools.Method(typeof(SquadCommandUI),"MapClick").Invoke(f7,new object[]{raw,0,0u});
            var work=team.GetComponent<EngineeringWork>();Check(F.Get<bool>(work,"ordered"),"Actual F7 map click rejected valid elevated native land");
            var accepted=F.Get<GlobalPosition>(work,"site");Check(Mathf.Abs(accepted.y-site.y)<.1f,"Authoritative FOB height does not match actual terrain");
            Check(SupportTeams.Materials(team)==480,"Placement spent supplies before construction");Record("PASS F7rawY="+raw.y+" actual terrainY="+site.y+" acceptedY="+accepted.y+"; nearby site accepted with480supplies retained.");SquadCommandUI.CloseMenu();
            float until=Time.time+40;while(work.LastBuilt==null&&Time.time<until)await UniTask.Yield();
            Check(work.LastBuilt!=null&&SupportTeams.Materials(team)==240,"Timed native FOB did not complete/charge240materials");
            var built=work.LastBuilt;var pad=F.Get<Unit>(built,"attachedUnit");Check(built.CurrentHQ==own&&built.GetAvailableAircraft().Any(d=>d.unitName.Contains("Ibis")),"Native friendly FOB/hangar availability missing");
            Check(Vector3.Distance(pad.transform.position,fit.Position)<.15f&&Quaternion.Angle(pad.transform.rotation,fit.Rotation)<.5f,
                "FOB pad did not spawn at the fitted height and orientation.");
            float deck=(pad.transform.position+pad.transform.up*fit.DeckHeight).ToGlobalPosition().y;
            Check(Mathf.Abs(built.SavedAirbase.ServicePoints.Single().y-deck)<.06f&&
                Mathf.Abs(built.SavedAirbase.VerticalLandingPoints.Single().y-deck-.1f)<.06f,
                "Landing or service point remained below the fitted deck.");
            Record("PASS timed F7 FOB on native elevated terrain uses the fitted pose and deck landing/service heights, keeps Ibis availability and consumes exactly 240 materials.");
        }

        private static void VerifyClearance(Squad team,Vector3 position)
        {
            var slope=new GameObject("FOB terrain following slope");
            var bump=new GameObject("FOB narrow deck-edge protrusion");
            var obstruction=new GameObject("FOB high obstruction");
            try
            {
                slope.layer=bump.layer=obstruction.layer=PhysicsLayers.Statics;
                slope.transform.SetPositionAndRotation(position,Quaternion.Euler(0,0,4f));
                slope.AddComponent<BoxCollider>().size=new Vector3(84f,1f,84f);
                Physics.SyncTransforms();
                Check(FobPlacement.TryFit(team,position+Vector3.up,out var level,out var reason),
                    "Terrain Follow could not seat the pad on a continuous slight slope: "+reason);
                Check(Vector3.Angle(level.Rotation*Vector3.up,slope.transform.up)<.1f,"Pad did not match the terrain normal.");

                bump.transform.position=slope.transform.TransformPoint(new Vector3(17.37f,.85f,18.19f));
                bump.AddComponent<BoxCollider>().size=new Vector3(.26f,.70f,.26f);
                Physics.SyncTransforms();
                Check(FobPlacement.TryFit(team,position+Vector3.up,out var raised,out reason),
                    "Pad was not raised over a narrow protrusion inside its full deck: "+reason);
                Check(raised.Position.y-level.Position.y>=.55f&&raised.Position.y-level.Position.y<=1.05f,
                    "Edge clearance did not raise the pad by the minimum practical amount: "+(raised.Position.y-level.Position.y));

                obstruction.transform.position=slope.transform.TransformPoint(new Vector3(-17f,4f,17f));
                obstruction.AddComponent<BoxCollider>().size=new Vector3(1f,2f,1f);
                Physics.SyncTransforms();
                Check(!FobPlacement.TryFit(team,position+Vector3.up,out _,out _),
                    "Pad placement accepted a tall obstruction in its deck clearance.");
                Record("PASS Terrain Follow aligns with the slope, stepped lift clears a narrow outer-deck protrusion, and an overhead solid obstruction rejects placement.");
            }
            finally
            {
                slope.SetActive(false);bump.SetActive(false);obstruction.SetActive(false);
                UnityEngine.Object.Destroy(slope);UnityEngine.Object.Destroy(bump);UnityEngine.Object.Destroy(obstruction);
                Physics.SyncTransforms();
            }
        }
    }
}
