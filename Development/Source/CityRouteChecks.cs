using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class WalkerMissionChecks
    {
        // A city block may be one large object with many individual walls.
        // Look for a near corner on an actual occupied shell, rather than a
        // small object name or a specific set of saved coordinates.
        internal static Vector3 FindCorner(int count)
        {
            foreach(var b in UnityEngine.Object.FindObjectsOfType<MapBuilding>().Where(UrbanShelter.IsCityBuilding))
            foreach(var box in b.GetComponentsInChildren<BoxCollider>())
            {
                if(!box.enabled||box.isTrigger||box.gameObject.layer!=PhysicsLayers.Statics||
                    Mathf.Abs(box.transform.up.y)<.99f||box.bounds.size.y<4f)continue;
                var scale=box.transform.lossyScale;
                var ext=Vector3.Scale(box.size,new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)))*.5f;
                if(Mathf.Min(ext.x,ext.z)<4.5f)continue;
                for(int dir=0;dir<4;dir++)
                {
                    var normal=Quaternion.Euler(0,90*dir,0)*ParaFlight.Horizontal(box.transform.forward).normalized;
                    float depth=dir%2==0?ext.z:ext.x;
                    float width=dir%2==0?ext.x:ext.z;
                    var tangent=Vector3.Cross(Vector3.up,normal);
                    foreach(float sign in new[]{1f,-1f})
                    {
                        var wall=box.bounds.center+normal*depth+tangent*(sign*(width-5.8f));
                        wall.y=b.transform.position.y;
                        if(!Pavement(wall+normal*5.2f,out var street)||
                            !Pavement(wall+normal*18.2f,out var after)||
                            !Pavement(wall-normal*2f+tangent*(sign*7.1f),out var around)||
                            Mathf.Abs(around.y-street.y)>.45f||Mathf.Abs(after.y-street.y)>2f||
                            !Reachable(street,after,tangent*1.6f))continue;
                        street.y+=.09f;
                        if(!UrbanShelter.TryFind(street,count,out var home,out var rooms)||home!=b||
                            Vector3.Dot(street-rooms[1],normal)<4f)continue;
                        bool face=true;
                        foreach(var p in rooms)
                        {
                            var side=tangent*sign;
                            if(!box.Raycast(new Ray(p+side*15f+Vector3.up,-side),out var hit,15f)||
                                !Pavement(hit.point+side*1.1f,out var pavement)||Mathf.Abs(p.y-pavement.y)>.6f)
                            {face=false;break;}
                        }
                        if(face)return street;
                    }
                }
            }
            throw new InvalidOperationException("No stock corner with a walkable second facade");
        }

        // Observe an existing order after a real building exit. Re-issuing
        // it from the test would hide a lost route or stale cover state.
        internal static async UniTask ConfirmEvacuation(Squad s,GlobalPosition mark,MapBuilding building,Collider obstruction)
        {
            bool afterLoss=building==null;
            File.WriteAllText(Log,afterLoss?"Walking back to the original street after the building was destroyed.\n":
                "Walking clear of an obstructed building on the original order.\n");
            var l=new Lane{City=true,Name=afterLoss?"lost-shelter":"exit-rejoin",Unit=s,Goal=mark,Origin=s.transform.position.ToGlobalPosition(),
                Last=s.MemberMotion.Select(m=>m.GlobalWorld).ToArray(),LastAt=Time.time};
            if(afterLoss)
            {
                for(int i=0;i<s.Members.Length;i++)
                    if(s.Members[i].Part.hitPoints<=0f||s.Members[i].Model.Dead)l.PriorLosses|=1<<i;
                if(l.Expected==0)throw new InvalidOperationException("No survivors to test.");
            }
            if(obstruction!=null)l.Walls.Add(obstruction);
            if(!afterLoss)foreach(var wall in building.GetComponentsInChildren<Collider>())
                if(!wall.isTrigger&&wall.enabled&&wall.gameObject.layer==PhysicsLayers.Statics&&
                   (!(wall is MeshCollider mesh)||mesh.convex)&&wall.bounds.size.y>2.8f)l.Walls.Add(wall);
            float start=Time.time;
            while(l.Finished==0&&Time.time-start<64)
            {
                await UniTask.Yield(PlayerLoopTiming.LastFixedUpdate);
                l.Sample(Time.time-start);
            }
            bool ok=l.Finished>0&&l.Errors==0&&l.Penetrations==0&&l.MinGap>=.39f;
            Record($"{(ok?"PASS":"FAIL")} {l.Name} {l.Arrived}/{l.Expected} time={l.Finished:F1} jumps={l.Errors} penetrations={l.Penetrations} minGap={l.MinGap:F2}");
            if(!ok)
            {
                for(int i=0;i<l.Last.Length;i++)if(!l.Excluded(i))Record(l.Trace(i));
                throw new Exception("Stragglers after "+l.Name);
            }
        }

        private static bool Pavement(Vector3 guess,out Vector3 p)
        {
            p=default;
            if(!Physics.Raycast(guess+Vector3.up*120f,Vector3.down,out var hit,300f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                hit.point.y<Datum.LocalSeaY+.5f||hit.normal.y<.85f||hit.collider.GetComponentInParent<MapBuilding>())return false;
            p=hit.point;
            return WalkSurface.Free(p,null,null);
        }
        // Confirm that the course is physically possible without ever handing
        // any hints to the controller, or excluding narrow corners from play.
        private static bool Reachable(Vector3 start,Vector3 end,Vector3 side)
        {
            Vector3 at=start;
            foreach(var next in new[]{start+side,end+side,end})
            {
                int count=Mathf.Max(1,Mathf.CeilToInt(ParaFlight.Horizontal(next-at).magnitude/20f));
                var from=at;
                for(int i=1;i<=count;i++)
                    if(!WalkSurface.Step(at,Vector3.Lerp(from,next,(float)i/count),null,null,0,out at))return false;
            }
            return Mathf.Abs(at.y-end.y)<.45f;
        }
        internal static async UniTask Neighborhood(FactionHQ hq)
        {
            File.WriteAllText(Log,"Unmodified native building colliders. One order to the opposite pavement per squad.\n");
            int type=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            bool shelter=Plugin.AutoUrbanShelter.Value;
            var lanes=new List<Lane>();
            var seen=new HashSet<string>();int valid=0,streets=0,blocks=0,open=0;
            var args=Environment.GetCommandLineArgs();
            bool residential=args.Contains("--infantry-residential");
            bool mixed=args.Contains("--infantry-street-rosters");
            var roster=new[]{"FIELD_SPOTTER","RECON","PARATROOPER","ENGINEER","RIFLE_SQUAD","SAR_TEAM","ASSAULT_SQUAD"};
            bool both=args.Contains("--infantry-return-route");
            bool maris=args.Contains("--infantry-maris037");
            var airport=maris?UnityEngine.Object.FindObjectsOfType<Airbase>().FirstOrDefault(site=>
                (site.SavedAirbase?.DisplayName??site.name).IndexOf("Maris",StringComparison.OrdinalIgnoreCase)>=0):null;
            if(maris&&!airport)throw new Exception("Missing stock Maris airbase");
            var city=airport&&airport.center?airport.center.position:Vector3.zero;
            if(maris)Record("Maris centre "+city.ToGlobalPosition());
            int Rank(MapBuilding b)=>!residential?0:b.name.StartsWith("suburb")||b.name.StartsWith("residential")?0:
                b.name.StartsWith("midrise")?1:2;
            var buildings=UnityEngine.Object.FindObjectsOfType<MapBuilding>().Where(UrbanShelter.IsCityBuilding)
                .Where(x=>!maris||(x.transform.position-city).sqrMagnitude<14500f*14500f)
                .OrderBy(Rank).ThenBy(x=>maris?(x.transform.position-city).sqrMagnitude:0)
                .ThenBy(x=>x.name).ThenBy(x=>x.transform.position.x).ToList();
            var starts=new List<GlobalPosition>();
            try
            {
                // Isolate point-to-point walking. Building occupation has a
                // separate integration check with the normal setting enabled.
                Plugin.AutoUrbanShelter.Value=false;
                for(int pass=0;pass<2&&lanes.Count<14;pass++)
                foreach(var b in buildings)
                {
                    if(!b||pass==0&&seen.Contains(b.name))continue;
                    foreach(var solid in b.GetComponentsInChildren<Collider>())
                    {
                    if(solid.gameObject.layer!=PhysicsLayers.Statics)continue;
                    if(!solid||!solid.enabled||solid.isTrigger)continue;
                    Bounds bounds=solid.bounds;
                    if(valid++<12)Record($"SHELL {b.name} {bounds.center} {bounds.size} {solid.GetType().Name}");
                    if(bounds.size.y<3||bounds.size.x>105||bounds.size.z>105||Mathf.Min(bounds.size.x,bounds.size.z)<3)continue;
                    if(lanes.Any(c=>(c.Center-bounds.center).sqrMagnitude<100*100))continue;
                    Vector3 middle=bounds.center;middle.y=b.transform.position.y;
                    Vector3 ext=bounds.extents;Quaternion rotation=Quaternion.identity;
                    if(solid is BoxCollider box&&Mathf.Abs(solid.transform.up.y)>.99f)
                    {
                        var scale=solid.transform.lossyScale;
                        ext=Vector3.Scale(box.size,new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)))*.5f;
                        rotation=Quaternion.LookRotation(ParaFlight.Horizontal(solid.transform.forward));
                    }
                    for(int dir=0;dir<4;dir++)
                    {
                        Vector3 f=rotation*Quaternion.Euler(0,90*dir,0)*Vector3.forward;
                        Vector3 right=Vector3.Cross(Vector3.up,f);
                        float depth=dir%2==0?ext.z:ext.x;
                        float width=dir%2==0?ext.x:ext.z;
                        var front=middle+right*Mathf.Max(0,width-7);
                        if(!Pavement(front-f*(depth+4.5f),out var a)||!Pavement(front+f*(depth+5f),out var z))continue;
                        streets++;if(!solid.Raycast(new Ray(a+Vector3.up,(z-a).normalized),out _,Vector3.Distance(a,z)))continue;
                        blocks++;Vector3 detour=right*(Mathf.Min(width,7)+2.25f);
                        if(!Reachable(a,z,detour)&&!Reachable(a,z,-right*(width+2.25f+Mathf.Max(0,width-7))))continue;
                        open++;
                        string spec=mixed?roster[lanes.Count%roster.Length]:"STANDARD_SQUAD";
                        int spawn=mixed?Array.FindIndex(Catalog.Specs,k=>k.Key==spec):type;
                        int present=Catalog.Specs[spawn].Members.Length;
                        var feet=new Vector3[present];bool clear=true;
                        for(int i=0;i<present&&!mixed;i++)
                            if(!Pavement(a+right*((i%4-1.5f)*1.25f)-f*((i/4)*1.15f),out feet[i])||
                                !WalkSurface.Step(feet[i],a,null,null,0f,out _)){clear=false;break;}
                        if(!clear)continue;
                        var s=IndirectChecks068.Spawn(spawn,a+Vector3.up*.15f,hq);
                        if(s.MemberMotion==null)MemberNavigation.Reset(s);
                        // Preserve the actual spawn, formation size and centre
                        // for mixed teams. The normal route benchmark instead
                        // uses identical starting footprints between builds.
                        for(int i=0;i<present&&!mixed;i++)
                        {
                            MemberNavigation.Reseed(s,i,feet[i]);
                            s.Members[i].Part.transform.position=feet[i];
                        }
                        var lane=new Lane{City=true,Name=b.name+"-"+lanes.Count,Origin=middle.ToGlobalPosition(),Goal=z.ToGlobalPosition(),Unit=s};
                        if(mixed)
                        {
                            lane.Name=spec+"/"+lane.Name;
                            lane.Reach=Mathf.Max(8f,Enumerable.Range(0,present).Max(i=>Catalog.Formation(i,present).magnitude)+.25f);
                            Record($"ROSTER {spec} {present} formation reach={lane.Reach:F2} m");
                        }
                        if(!(solid is MeshCollider mesh)||mesh.convex)lane.Walls.Add(solid);
                        Record($"ORDER {lane.Name} at {lane.Origin} from {a-middle:F1} to {z-middle:F1} size={bounds.size:F1}");
                        lanes.Add(lane);starts.Add(a.ToGlobalPosition());
                        seen.Add(b.name);
                        break;
                    }
                    if(lanes.Count>=14||lanes.Any(c=>(c.Center-middle).sqrMagnitude<100*100))break;
                    }
                    if(lanes.Count>=14)break;
                }
                Record($"Tested {valid}, pavements {streets}, blocks {blocks}, reachable {open}");
                if(lanes.Count<6)throw new Exception($"Only {lanes.Count} native street crossings among {buildings.Count} buildings");
                for(int direction=0;direction<(both?2:1);direction++)
                {
                if(direction>0)
                {
                    Record("Reversing the same orders from actual final positions");
                    for(int i=0;i<lanes.Count;i++)
                    {
                        var old=lanes[i];
                        lanes[i]=new Lane{City=true,Name=old.Name+"-back",Origin=old.Origin,Goal=starts[i],Unit=old.Unit,Reach=old.Reach};
                        lanes[i].Walls.AddRange(old.Walls);
                    }
                }
                foreach(var c in lanes)c.Begin();
                Time.timeScale=2.5f;
                var frames=new List<float>(1800);
                float start=Time.time;
                int frame=-1;
                while(Time.time-start<85f)
                {
                    await UniTask.Yield(PlayerLoopTiming.LastFixedUpdate);
                    if(frame!=Time.frameCount){frames.Add(Time.unscaledDeltaTime*1000f);frame=Time.frameCount;}
                    foreach(var l in lanes)l.Sample(Time.time-start);
                    if(lanes.All(c=>c.Finished>0))break;
                }
                int failures=0;
                foreach(var l in lanes)
                {
                    bool ok=l.Finished>0&&l.Errors==0&&l.Penetrations==0&&l.MinGap>=.39f;
                    Record($"{(ok?"PASS":"FAIL")} {l.Name} {l.Arrived}/{l.Unit.Members.Length} time={l.Finished:F1} jumps={l.Errors} penetrations={l.Penetrations} minGap={l.MinGap:F2}");
                    if(ok)continue;
                    failures++;
                    for(int i=0;i<l.Unit.Members.Length;i++)Record(l.Trace(i));
                }
                frames.Sort();
                if(frames.Count>2)Record($"Offline host, 2.5x, {lanes.Count} squads. {frames.Count} frame samples (ms) median={frames[frames.Count/2]:F1} P95={frames[frames.Count*95/100]:F1} max={frames[frames.Count-1]:F1}");
                if(failures!=0)throw new Exception(failures+" native walking failures");
                }
            }
            finally{Plugin.AutoUrbanShelter.Value=shelter;}
        }
    }
}
