using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Offline native-host fixtures. These tests issue ordinary squad movement
    // orders, then inspect every member's authoritative, origin-stable feet.
    // They never supply navigation with a path, speed, or timeout exemption.
    internal static partial class WalkerMissionChecks
    {
        private static string Log => Path.Combine(Paths.GameRootPath,"walker-checks.txt");
        internal static void Record(string line)=>File.AppendAllText(Log,line+"\n");
        private static GameObject Box(Vector3 center,Vector3 size,float angle=0f)
        {
            var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.layer=PhysicsLayers.Statics;
            obj.transform.SetPositionAndRotation(center,Quaternion.Euler(0,angle,0));
            obj.transform.localScale=size;
            return obj;
        }
        private sealed class Lane
        {
            internal string Name;
            internal GlobalPosition Origin,Goal;
            internal Squad Unit;
            internal GlobalPosition[] Last;
            internal float LastAt,Finished,NextReport,MaxStep,MinGap=99f;
            internal int Errors,Arrived,Penetrations,ClosePairs;
            // A collapse can kill members before the return order. Freeze that
            // roster once. Any further casualty or resurrection still fails.
            internal int PriorLosses;
            internal bool Excluded(int i)=>(PriorLosses&(1<<i))!=0;
            internal int Expected=>PriorLosses==0?Last.Length:Last.Length-CountBits(PriorLosses);
            static int CountBits(int value)
            {
                int n=0;
                for(;value>0;value&=value-1)n++;
                return n;
            }
            internal bool Blocked,Opened,City;
            // Non-convex house meshes do not support Collider.ClosestPoint.
            // Sample the torso against every static building, including the
            // next block if a walker diverts there. This is diagnostic only.
            static readonly Collider[] streetWalls=new Collider[32];
            internal static bool TouchesBuilding(Vector3 at)
            {
                int n=Physics.OverlapCapsuleNonAlloc(at+Vector3.up*.83f,at+Vector3.up*1.35f,
                    .21f,streetWalls,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
                if(n==streetWalls.Length)throw new InvalidOperationException("City contact monitor saturated");
                for(int i=0;i<n;i++)if(streetWalls[i].GetComponentInParent<MapBuilding>())return true;
                return false;
            }
            internal int Enclosed=-1;
            internal bool SawBlocked,SawWait;
            internal readonly List<Collider> Walls=new List<Collider>();
            internal float StopZ;
            internal float Reach=8f;
            internal float Slip,StableSince;
            internal Vector3 Center=>Origin.ToLocalPosition();
            internal GameObject Wall(float x,float z,float w,float d,float h=5f,float angle=0f)
            {
                var obj=Box(Center+new Vector3(x,h*.5f,z),new Vector3(w,h,d),angle);
                if(h>.65f)Walls.Add(obj.GetComponent<Collider>());
                return obj;
            }
            internal void Door(float z,float at,float gap,float width=46f)
            {
                float left=width/2f+at-gap/2f,right=width/2f-at-gap/2f;
                Wall((left-width)/2f,z,left,.55f);
                Wall((width-right)/2f,z,right,.55f);
            }
            internal void Begin()
            {
                var s=Unit;
                if(s.MemberMotion==null)MemberNavigation.Reset(s);
                Last=s.MemberMotion.Select(m=>m.GlobalWorld).ToArray();
                LastAt=Time.time;
                if(!GroundMovement.SetDestination(s,Goal,true))throw new InvalidOperationException("Order rejected "+Name);
            }
            internal string Trace(int i)
            {
                var m=Unit.MemberMotion[i];
                Vector3 p=m.GlobalWorld-Origin;
                var pos=m.GlobalWorld.ToLocalPosition();
                bool free=WalkSurface.Free(pos,Unit.Vehicle,null);
                bool support=WalkSurface.GroundNear(pos,Unit.Vehicle,null,0f,4f,4f,out var floor);
                string route="";
                if(m.Route!=null&&m.RouteIndex<m.Route.Points.Count)
                    route=$" to={m.Route.Points[m.RouteIndex]-m.GlobalWorld:F2}";
                else if(m.TrailUntil>Time.time)route=$" trail={m.TrailGoal-m.GlobalWorld:F2}";
                else if(m.YieldUntil>Time.time)route=$" yield={m.YieldGoal-m.GlobalWorld:F2}";
                if(Time.time-m.LastMoved>.38f||m.CatchingUp)
                {
                    var aim=m.Route!=null&&m.RouteIndex<m.Route.Points.Count?
                        m.Route.Points[m.RouteIndex].ToLocalPosition():m.TrailUntil>Time.time?
                        m.TrailGoal.ToLocalPosition():Unit.transform.position;
                    Vector3 dir=ParaFlight.Horizontal(aim-pos).normalized;
                    string surface="";
                    foreach(float d in new[]{.02f,.06f,.12f,.29f,.45f,.85f})
                    {
                        var here=pos+dir*d;
                        bool g=WalkSurface.GroundNear(here,Unit.Vehicle,null,0f,.7f,.6f,out var floorAt,true);
                        bool c=WalkSurface.Free(g?floorAt:here,Unit.Vehicle,null);
                        surface+=!g?"g":WalkSurface.Step(pos,here,Unit.Vehicle,null,0f,out _)?"y":c?"s":"w";
                    }
                    var near=Physics.OverlapCapsule(pos+Vector3.up*.5f,pos+Vector3.up*1.75f,.49f,WalkSurface.Mask,
                        QueryTriggerInteraction.Ignore).Where(v=>!WalkSurface.Ignore(v,Unit.Vehicle,null)).Select(v=>v.name).Distinct();
                    route+=" probes="+surface+" by="+string.Join(",",near);
                }
                return $"{i}@{p:F2} {m.Motion} r{m.RouteIndex}/{m.Route?.Points.Count} e{m.Route?.Expanded} f{m.RouteFailures} t{m.TrailCursor} v{m.Speed:F1} free={free} floor={(support?floor.y-pos.y:-99f):F2}{route} catch={m.CatchingUp}";
            }
            internal void Sample(float t)
            {
                if(Finished>0f)return;
                var s=Unit;
                if(s==null||!s.Vehicle||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||s.AliveCount!=Expected)
                {
                    string reason=s==null||!s.Vehicle?"unit removed":
                        $"disabled={s.Vehicle.disabled} mode={s.Mode} alive={s.AliveCount} underFire={s.Combat.UnderFire} attacker={s.Combat.Attacker?.name} "+
                        string.Join(",",s.Members.Select(m=>m?.Part==null?"absent":m.Part.hitPoints.ToString("F1")));
                    Record($"ROSTER {Name} {reason} at {t:F2}");
                    throw new InvalidOperationException("Missing walker in "+Name+" "+reason);
                }
                float dt=Time.time-LastAt;
                if(dt<=0f)return;
                LastAt=Time.time;
                int close=0,arrived=0;
                for(int i=0;i<Last.Length;i++)
                {
                    if(PriorLosses!=0)
                    {
                        if(Excluded(i)!=(s.Members[i].Part.hitPoints<=0f||s.Members[i].Model.Dead))
                            throw new InvalidOperationException("Return roster changed in "+Name);
                        if(Excluded(i))continue;
                    }
                    var m=s.MemberMotion[i];
                    var p=m.GlobalWorld;
                    float step=ParaFlight.Horizontal(p-Last[i]).magnitude;
                    MaxStep=Mathf.Max(MaxStep,step);
                    if(step>9f*(dt+Time.fixedDeltaTime)+.035f)
                    {
                        if(Errors<4)Record($"JUMP {Name} t={t:F2} dt={dt:F3} moved={step:F2} old={Last[i]-Origin:F2} {Trace(i)}");
                        Errors++;
                    }
                    Last[i]=p;
                    var local=p.ToLocalPosition();
                    if(City&&TouchesBuilding(local))
                    {
                        if(Penetrations==0)Record($"IN CITY WALL {Name} t={t:F2} {Trace(i)}");
                        Penetrations++;
                    }
                    foreach(var solid in Walls)
                    {
                        if(!solid||!solid.gameObject.activeInHierarchy)continue;
                        var at=local+Vector3.up*.83f;
                        if((solid.ClosestPoint(at)-at).sqrMagnitude<.21f*.21f)
                        {
                            if(Penetrations==0)Record($"IN WALL {Name} t={t:F2} {Trace(i)}");
                            Penetrations++;
                        }
                    }
                    for(int j=0;j<i;j++)
                    {
                        if(Excluded(j))continue;
                        var peer=p-Last[j];
                        if(Mathf.Abs(peer.y)>.9f)continue;
                        float dist=ParaFlight.Horizontal(peer).magnitude;
                        MinGap=Mathf.Min(MinGap,dist);
                        if(dist<.40f)close++;
                    }
                    if((Name!="last-wall"||(p-Origin).z>20.3f)&&ParaFlight.Horizontal(p-Goal).magnitude<=Reach && Mathf.Abs((p-Goal).y)<1.25f &&
                        (!Blocked||(p-Origin).z>StopZ+1f))arrived++;
                    if(Enclosed==i&&!Opened)
                    {
                        if(m.RestUntil>Time.time)SawWait=true;
                        if((p-Origin).z>-24.5f)throw new InvalidOperationException("Escaped a closed cell in "+Name);
                    }
                    if(Blocked&&!Opened&&(p-Origin).z>StopZ+.1f)
                        throw new InvalidOperationException("Walked through a sealed wall in "+Name);
                }
                if(close>0){ClosePairs++;Slip+=dt;}
                Arrived=arrived;
                if(Blocked&&!Opened&&!SawBlocked&&!s.HasDestination&&s.BlockedRetryAt>0)
                {
                    SawBlocked=true;
                    Record($"BLOCKED {Name} retry scheduled at {t:F2} s.");
                }
                var root=s.transform.position-Center;
                float left=ParaFlight.Horizontal(s.transform.position-Goal.ToLocalPosition()).magnitude;
                if(t>=NextReport)
                {
                    NextReport=t+5f;
                    var lag=Enumerable.Range(0,Last.Length).Where(i=>!Excluded(i)).OrderByDescending(i=>ParaFlight.Horizontal(Last[i]-Goal).sqrMagnitude).First();
                    Record($"{Name} t={t:F1} arrived={arrived}/{Expected} root={root:F1} active={s.HasDestination} retry={s.BlockedRetryAt>0} r={s.LocalPathIndex}/{s.LocalPath?.Points.Count} expanded={s.LocalPath?.Expanded} outcome={s.Route?.Outcome} {Trace(lag)}");
                }
                if(left<.85f&&!s.HasDestination&&arrived==Expected&&!s.MemberMotion.Where((x,i)=>!Excluded(i)).Any(x=>x.CatchingUp))
                {
                    if(StableSince<=0f)StableSince=t;
                    if(t-StableSince<1.5f)return;
                    Finished=t;
                    Record($"COMPLETE {Name} {arrived}/{Expected} at {t:F2} s, minimum spacing={MinGap:F2}, close={Slip:F2}s, jumps={Errors}, in wall={Penetrations}.");
                }
                else StableSince=0f;
            }
        }

        internal static GameObject Wreck(GroundVehicle prototype,Vector3 center,float angle)
        {
            var asset=F.Get<object>(prototype,"wreckage");
            var source=asset as GameObject ?? (asset as Component)?.gameObject;
            if(source==null)throw new InvalidOperationException("Wreck prefab missing.");
            var shell=UnityEngine.Object.Instantiate(source,center,Quaternion.Euler(0,angle,0));
            shell.SetActive(true);
            foreach(var rb in shell.GetComponentsInChildren<Rigidbody>())rb.isKinematic=true;
            return shell;
        }
        // An extruded strip supplies actual triangle support under the feet.
        // Its sides are closed so a skirt cannot be crossed as a low curb.
        private static void Slope(Lane lane,float width,float rise,float run)
        {
            var verts=new List<Vector3>();var indices=new List<int>();
            float[] z={-7f,-7f+run,5f,5f+run};
            for(int i=0;i<4;i++)
            {
                float h=i==0||i==3?.01f:rise;
                float x=width*.5f;
                verts.Add(new Vector3(-x,h,z[i]));verts.Add(new Vector3(x,h,z[i]));
                verts.Add(new Vector3(-x,-.1f,z[i]));verts.Add(new Vector3(x,-.1f,z[i]));
                int a=i*4;
                if(i==3)continue;
                indices.AddRange(new[]{a,a+4,a+1,a+1,a+4,a+5,
                    a,a+2,a+4,a+2,a+6,a+4,a+1,a+5,a+3,a+3,a+5,a+7});
            }
            var go=new GameObject("Walking grade");
            go.layer=PhysicsLayers.Statics;go.transform.position=lane.Center;
            var mesh=new Mesh{vertices=verts.ToArray(),triangles=indices.ToArray()};
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            go.AddComponent<MeshCollider>().sharedMesh=mesh;
        }

        internal static async UniTask Run(FactionHQ own,float y)
        {
            File.WriteAllText(Log,"In-game walkers. Individual arrival, displacement and contact checks.\n");
            // The live terrain uses static, nonconvex sheets. Match the support
            // geometry here so the mid-walk change in floor height is meaningful.
            var ground=new GameObject("Walking test surface");
            ground.layer=PhysicsLayers.Statics;ground.transform.position=Vector3.up*y;
            var plane=new Mesh{vertices=new[]{new Vector3(-900,0,-900),new Vector3(-900,0,900),
                new Vector3(900,0,900),new Vector3(900,0,-900)},triangles=new[]{0,1,2,0,2,3}};
            plane.RecalculateBounds();plane.RecalculateNormals();
            ground.AddComponent<MeshCollider>().sharedMesh=plane;
            Physics.SyncTransforms();
            if(Environment.GetCommandLineArgs().Contains("--infantry-distant-walkers"))
            {
                await StrideChecks.Distant(own,ground,y);
                return;
            }
            if(Environment.GetCommandLineArgs().Contains("--infantry-stride"))
            {
                await StrideChecks.Run(own,y);
                return;
            }
            var cases=new List<Lane>();
            var type=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            if(type<0)throw new InvalidOperationException("Missing standard squad.");
            var mrap=Encyclopedia.i.vehicles.Single(d=>d.jsonKey=="Truck2-MRAP");
            var apc=Encyclopedia.i.vehicles.Single(d=>d.jsonKey=="6x6_1_APC");
            var source=GroundTransportChecks.Spawn(mrap,new Vector3(-740,y+1.3f,-760),own);
            GroundTransport.SetAuto(source,false);
            var heavy=GroundTransportChecks.Spawn(apc,new Vector3(-714,y+1.3f,-760),own);
            GroundTransport.SetAuto(heavy,false);
            Func<string,Lane> add=name=>{
                var c=new Vector3(-575+(cases.Count%5)*245,y,-560+(cases.Count/5)*236);
                var s=IndirectChecks068.Spawn(type,c+new Vector3(0,.15f,-22),own);
                var lane=new Lane{Name=name,Unit=s,Origin=c.ToGlobalPosition(),Goal=(c+Vector3.forward*24f).ToGlobalPosition()};
                cases.Add(lane);
                return lane;
            };
            if(Environment.GetCommandLineArgs().Contains("--infantry-district"))
            {
                await District(cases,add,heavy,source);
                return;
            }
            var plain=add("open");
            var parked=add("parked");
            var truck=GroundTransportChecks.Spawn(apc,parked.Center+Vector3.up*1.35f,own);
            GroundTransport.SetAuto(truck,false);
            var moving=add("crossing");
            var crossing=GroundTransportChecks.Spawn(mrap,moving.Center+new Vector3(-16f,1.35f,0f),own);
            GroundTransport.SetAuto(crossing,false);
            var wrecks=add("wrecks");
            Wreck(source,wrecks.Center+new Vector3(-1f,.26f,-4f),27f);
            Wreck(heavy,wrecks.Center+new Vector3(1,.27f,4f),-22f);
            var sudden=add("new-wreck");
            var street=add("street");
            street.Wall(-4,-6,15,7);
            street.Wall(5,5,16,6);
            var doors=add("offset-doors");
            doors.Door(-5,.78f,1.24f);
            doors.Door(5,-1.45f,1.2f);
            var narrow=add("doorway");
            narrow.Door(1f,0f,1.03f,55f);
            var rough=add("curbs");
            for(int j=0;j<4;j++)rough.Wall(0,5*j-8,20,2,.19f+j*.094f,j*3-5);
            var slope=add("slope");
            Slope(slope,34f,3.8f,5.4f);
            var steep=add("steep");
            Slope(steep,16f,5f,1.8f);
            var crowd=add("crowded");
            crowd.Door(0f,0f,1.18f);
            var blocked=add("sealed");
            blocked.Blocked=true;blocked.StopZ=-6;
            blocked.Wall(0,7,30,1);
            blocked.Wall(-14.5f,.5f,1,14);
            blocked.Wall(14.5f,.5f,1,14);
            var gate=blocked.Wall(0,-6,30,1);
            blocked.Goal=(blocked.Center+Vector3.forward*.5f).ToGlobalPosition();
            var floating=add("vertical");
            var pressed=add("pinch");
            pressed.Door(0,1.31f,1.10f,55f);
            pressed.Wall(-1.9f,-5,2.1f,5,4f,-17);
            Wreck(source,pressed.Center+new Vector3(3.55f,.34f,4f),19f);
            var pocket=add("cell-opens");
            pocket.Enclosed=7;
            pocket.Wall(-1.6f,-27, .45f,4);
            pocket.Wall(1.6f,-27, .45f,4);
            pocket.Wall(0,-29,3.8f,.45f);
            var cellDoor=pocket.Wall(0,-25,3.8f,.45f);
            var line=add("heavy-wrecks");
            var lineA=GroundTransportChecks.Spawn(Encyclopedia.i.vehicles.Single(d=>d.jsonKey=="Linebreaker_APC"),new Vector3(-672,y+1.3f,-760),own);
            var lineI=GroundTransportChecks.Spawn(Encyclopedia.i.vehicles.Single(d=>d.jsonKey=="Linebreaker_IFV"),new Vector3(-625,y+1.3f,-760),own);
            GroundTransport.SetAuto(lineA,false);GroundTransport.SetAuto(lineI,false);
            Wreck(lineA,line.Center+new Vector3(-2,.35f,-5f),77f);
            Wreck(lineI,line.Center+new Vector3(1,.38f,4f),-44f);
            var buried=add("wreck-on-shift");
            var alley=add("narrow-alley");
            alley.Wall(-6f,-3,11f,10f);
            alley.Wall(6.05f,-3,11f,10f);
            var wrongSide=add("last-wall");
            wrongSide.Door(20f,.75f,1.15f);
            await UniTask.Delay(900);
            Physics.SyncTransforms();
            var parts=crossing.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct().ToArray();
            foreach(var rb in parts)rb.isKinematic=true;
            var lead=crossing.transform.position;
            var roots=parts.Select(b=>b.transform).Where(t=>!parts.Any(p=>p.transform!=t&&t.IsChildOf(p.transform))).ToArray();
            var startPoints=roots.Select(t=>t.position.ToGlobalPosition()).ToArray();
            if(crowd.Unit.MemberMotion==null)MemberNavigation.Reset(crowd.Unit);
            // Start the queue at realistic close spacing, not in the same point.
            for(int i=0;i<crowd.Unit.Members.Length;i++)
            {
                var p=crowd.Center+new Vector3((i%2-.5f)*.65f,.03f,-18f-i/2*.72f);
                MemberNavigation.Reseed(crowd.Unit,i,p);
                crowd.Unit.Members[i].Part.transform.position=p;
            }
            // One isolated cell, seven free teammates. Keep all spawn points
            // outside the colliders of the sealed cell itself.
            if(pocket.Unit.MemberMotion==null)MemberNavigation.Reset(pocket.Unit);
            for(int i=0;i<8;i++)
            {
                var cell=i==7?new Vector3(0,0,-27f):new Vector3((i%4-1.5f)*1.25f,0,-21f-(i/4)*1.3f);
                var p=pocket.Center+cell;
                MemberNavigation.Reseed(pocket.Unit,i,p);
                pocket.Unit.Members[i].Part.transform.position=p;
            }
            foreach(var l in cases)l.Begin();
            float start=Time.time;
            bool wreckPlaced=false,offFloor=false;
            Time.timeScale=Environment.GetCommandLineArgs().Contains("--infantry-walkers-realtime")?1f:2.5f;
            while(Time.time-start<96f)
            {
                float t=Time.time-start;
                if(t<12f)
                {
                    Vector3 delta=Vector3.right*Mathf.Clamp(t*2.7f,0f,31f);
                    for(int k=0;k<roots.Length;k++)roots[k].position=startPoints[k].ToLocalPosition()+delta;
                    Physics.SyncTransforms();
                }
                if(!wreckPlaced&&t>=5f)
                {
                    var pos=sudden.Unit.MemberMotion[3].GlobalWorld.ToLocalPosition();
                    Wreck(heavy,pos+Vector3.up*.24f,31f);
                    var hit=buried.Unit.MemberMotion[4].GlobalWorld.ToLocalPosition();
                    Wreck(lineI,hit+Vector3.up*.39f,43f);
                    MemberNavigation.Reseed(buried.Unit,4,hit-Vector3.up*.89f);
                    buried.Unit.Members[4].Part.transform.position=hit-Vector3.up*.89f;
                    Physics.SyncTransforms();wreckPlaced=true;
                    Record("New native wreck at "+(pos-sudden.Center));
                }
                if(!offFloor&&t>=3f)
                {
                    var m=floating.Unit.MemberMotion;
                    for(int i=0;i<2;i++)
                    {
                        Vector3 p=m[i].GlobalWorld.ToLocalPosition()+Vector3.up*(i==0?2.39f:-1.16f);
                        MemberNavigation.Reseed(floating.Unit,i,p);
                        floating.Unit.Members[i].Part.transform.position=p;
                    }
                    offFloor=true;
                }
                if(!blocked.Opened&&t>=28f)
                {
                    Record($"Sealed case before opening: stopped={!blocked.Unit.HasDestination} retry={blocked.Unit.BlockedRetryAt>0} position={blocked.Unit.transform.position-blocked.Center:F1}");
                    // The last physics update can publish the blocked state in
                    // this frame, before Sample sees the reopened gate.
                    blocked.SawBlocked|=!blocked.Unit.HasDestination&&blocked.Unit.BlockedRetryAt>0;
                    gate.SetActive(false);Physics.SyncTransforms();blocked.Opened=true;
                }
                if(!pocket.Opened&&t>=54f)
                {
                    Record($"Individual sealed case before opening: waiting={pocket.SawWait} arrived={pocket.Arrived} leader={pocket.Unit.transform.position-pocket.Center:F2}");
                    cellDoor.SetActive(false);Physics.SyncTransforms();pocket.Opened=true;
                }
                foreach(var l in cases)l.Sample(t);
                if(cases.All(l=>l.Finished>0))break;
                await UniTask.Yield();
            }
            int failures=0;
            foreach(var l in cases)
            {
                bool ok=l.Finished>0&&l.Errors==0&&l.Penetrations==0&&l.MinGap>=.39f &&
                    (l!=pocket||l.SawWait)&&(l!=blocked||l.SawBlocked);
                Record($"{(ok?"PASS":"FAIL")} {l.Name} {l.Arrived}/{l.Last.Length} time={l.Finished:F1} jumps={l.Errors} penetrations={l.Penetrations} close={l.Slip:F1} minGap={l.MinGap:F2}");
                if(!ok)
                {
                    failures++;
                    for(int i=0;i<l.Last.Length;i++)
                        Record("  "+l.Trace(i));
                }
            }
            if(failures!=0)throw new InvalidOperationException(failures+" walking cases failed. See walker-checks.txt.");
        }
    }
}
