using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Cysharp.Threading.Tasks;

namespace NOInfantry.Squads
{
    internal static partial class WalkerMissionChecks
    {
        internal static async UniTask Alleys(FactionHQ hq,float height)
        {
            File.WriteAllText(Log,"Feldspar and controlled long narrow gaps\n");
            bool large=Environment.GetCommandLineArgs().Contains("--infantry-alley-large");
            bool both=Environment.GetCommandLineArgs().Contains("--infantry-return-route");
            int type=Array.FindIndex(Catalog.Specs,s=>s.Key==(large?GroundTransportEditor.MechanizedSquad:GroundTransportEditor.MechanizedTeam));
            var lanes=new List<Lane>();
            bool shelter=Plugin.AutoUrbanShelter.Value;
            Plugin.AutoUrbanShelter.Value=false;
            try
            {
                var widths=new[]{.68f,.84f,1f,1.15f,1.42f,1.75f};
                for(int i=0;i<widths.Length;i++)
                {
                    var center=new Vector3(-350+i*130,height,-120);
                    var from=center+new Vector3(i%2==0?0:1.75f,.08f,-24);
                    var to=center+new Vector3(i%2==0?0:-1.75f,0,24);
                    var lane=new Lane{Name="channel"+i,Origin=center.ToGlobalPosition(),Goal=to.ToGlobalPosition()};
                    foreach(var sign in new[]{-1,1})lane.Wall(sign*(8+widths[i]*.5f),0,16,24);
                    Physics.SyncTransforms();
                    lane.Unit=IndirectChecks068.Spawn(type,from,hq);
                    lanes.Add(lane);
                }
                var airport=new GlobalPosition(2206,8,4153).ToLocalPosition();
                var city=UnityEngine.Object.FindObjectsOfType<MapBuilding>().Where(b=>ParaFlight.Horizontal(b.transform.position-airport).sqrMagnitude<6500f*6500f).OrderBy(b=>(b.transform.position-airport).sqrMagnitude).ToArray();
                int boxes=0,pairs=0;
                Record($"Nearby buildings {city.Length} near {airport}");
                foreach(var b in city)
                {
                    if(lanes.Count>=16)break;
                    foreach(var box in b.GetComponentsInChildren<Collider>())
                    {
                        if(!box.enabled||box.isTrigger||box.gameObject.layer!=PhysicsLayers.Statics||box.bounds.size.y<4)continue;
                        boxes++;
                        if(boxes<=4)Record($"Collider {b.name} {box.GetType().Name} {box.bounds} pivot {b.transform.position}");
                        for(int dir=0;dir<8;dir++)
                        {
                            var n=Quaternion.Euler(0,45*dir,0)*Vector3.forward;
                            var interior=box.bounds.center;interior.y=b.transform.position.y+2;
                            if(!box.Raycast(new Ray(interior+n*125,-n),out var face,124.5f)||Mathf.Abs(face.normal.y)>.12f)continue;
                            n=ParaFlight.Horizontal(face.normal).normalized;
                            var forward=Vector3.Cross(Vector3.up,n);
                            var edge=face.point;
                            if(!Physics.Raycast(edge+n*.04f,n,out var hit,1.98f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                               hit.distance<.59f||Vector3.Dot(hit.normal,n)>-.997f||!hit.collider.GetComponentInParent<MapBuilding>())continue;
                            pairs++;
                            if(!Pavement((edge+hit.point)*.5f,out var floor)||lanes.Any(l=>(l.Center-floor).sqrMagnitude<80f*80f))continue;
                            bool Clear(Vector3 dir,out Vector3 p)
                            {
                                for(float d=10;d<=38;d+=3)
                                {
                                    if(!Pavement(floor+dir*d,out p))continue;
                                    if(Pavement(p+n*3,out var r)&&Pavement(p-n*3,out var l)&&
                                        Reachable(l,r,Vector3.zero)&&Reachable(floor,p,Vector3.zero))return true;
                                }
                                p=default;return false;
                            }
                            if(!Clear(-forward,out var start)||!Clear(forward,out var goal))continue;
                            var s=IndirectChecks068.Spawn(type,start+Vector3.up*.12f,hq);
                            var lane=new Lane{City=true,Name="native"+lanes.Count,Origin=floor.ToGlobalPosition(),Goal=goal.ToGlobalPosition(),Unit=s};
                            Record($"{lane.Name} {b.name} at {lane.Origin} gap={hit.distance+.04f:F2} m from {start-floor:F1} to {goal-floor:F1}");
                            lanes.Add(lane);
                            break;
                        }
                    }
                }
                Record($"Examined {boxes} colliders and {pairs} candidate pairs. Testing {lanes.Count} full teams.");
                await UniTask.Delay(900);
                var starts=lanes.Select(l=>l.Unit.transform.position.ToGlobalPosition()).ToArray();
                int fail=0;
                for(int leg=0;leg<(both?2:1);leg++)
                {
                    if(leg>0)
                    {
                        if(fail>0)break;
                        for(int i=0;i<lanes.Count;i++)
                        {
                            var old=lanes[i];
                            var lane=new Lane{Name=old.Name+"-return",City=old.City,Origin=old.Origin,Unit=old.Unit,Goal=starts[i]};
                            lane.Walls.AddRange(old.Walls);
                            lanes[i]=lane;
                        }
                    }
                    foreach(var lane in lanes)lane.Begin();
                    float snapshot=0;
                    float begin=Time.time;Time.timeScale=2.2f;
                    while(Time.time-begin<60f&&lanes.Any(l=>l.Finished==0))
                    {
                        await UniTask.Yield(PlayerLoopTiming.LastFixedUpdate);
                        foreach(var l in lanes)l.Sample(Time.time-begin);
                        if(Time.time>=snapshot)
                        {
                            snapshot=Time.time+2;
                            foreach(var l in lanes)
                                if(l.Finished==0)
                                    Record($"LINE {l.Name} {Time.time-begin:F1}s "+string.Join(" ",l.Unit.MemberMotion.Select(m=>
                                        $"{m.GlobalWorld-l.Origin:F1}{m.Door.Gate?.Describe(m)}{(m.CatchingUp?"*":"")}{(m.YieldUntil>Time.time?"y":"")}"))+
                                        " "+l.Unit.WalkTrail?.Passage?.Geometry(l.Unit.transform.position));
                        }
                    }
                    foreach(var l in lanes)
                    {
                        if(l.Finished>0&&l.Penetrations==0&&l.Errors==0&&l.MinGap>=.39f)continue;
                        fail++;
                        Record($"FAIL {l.Name} arrived={l.Arrived} gap={l.MinGap} jumps={l.Errors} penetrations={l.Penetrations}");
                        for(int i=0;i<l.Last.Length;i++)
                        {
                            var m=l.Unit.MemberMotion[i];
                            Record(l.Trace(i)+$" door={m.Door.Gate?.Describe(m)} tight={m.TightArrival} col={m.ColumnUntil>Time.time} join={m.ProbeJoin-Time.time:F1} block={m.BlockedSince} root={l.Unit.transform.position-l.Center}");
                        }
                    }
                    Record($"RESULT {lanes.Count-fail}/{lanes.Count} passed. Doors entered={DoorTraffic.Entered}, clear={DoorTraffic.Cleared}, replanned={DoorTraffic.Released}");
                }
                if(fail>0||lanes.Count==widths.Length)throw new Exception("Check failed or missing native samples");
            }
            finally{Plugin.AutoUrbanShelter.Value=shelter;}
        }
    }
}
