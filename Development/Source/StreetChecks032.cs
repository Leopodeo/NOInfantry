using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Observe the actual fixed-step movement. No test code directs individual steps.
    internal static class StreetChecks032
    {
        private static string Log => Path.Combine(BepInEx.Paths.GameRootPath,"street032.txt");
        private static void Note(string line)=>File.AppendAllText(Log,line+"\n");

        private sealed class Course
        {
            internal string Label;
            internal Vector3 Center;
            internal Squad[] Teams=new Squad[2];
            internal GlobalPosition[] Goals=new GlobalPosition[2],Last=new GlobalPosition[16];
            internal List<Collider> Barriers=new List<Collider>();
            internal float Gap=999f,TeamGap=999f,Finished,Settled,Next;
            internal int Close,Clipped,Jump,Arrived;
            internal void Wall(float x,float z,float w,float d)
            {
                var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.layer=PhysicsLayers.Statics;
                wall.transform.position=Center+new Vector3(x,1.8f,z);
                wall.transform.localScale=new Vector3(w,3.6f,d);
                Barriers.Add(wall.GetComponent<Collider>());
            }
            internal void Door(float z,float x,float width)
            {
                float l=x-width/2,r=x+width/2;
                Wall((-27+l)/2,z,27+l,.55f);Wall((27+r)/2,z,27-r,.55f);
            }
            internal void Begin()
            {
                for(int j=0;j<2;j++)
                {
                    if(Teams[j].MemberMotion==null)MemberNavigation.Reset(Teams[j]);
                    for(int i=0;i<8;i++)Last[j*8+i]=Teams[j].MemberMotion[i].GlobalWorld;
                    if(!GroundMovement.SetDestination(Teams[j],Goals[j],true))throw new Exception("Test order failed "+Label);
                }
            }
            internal void Observe(float t,float dt)
            {
                if(Finished>0)return;
                Arrived=0;
                for(int k=0;k<16;k++)
                {
                    var team=Teams[k/8];var m=team.MemberMotion[k%8];var p=m.GlobalWorld;
                    var local=p.ToLocalPosition();
                    float step=ParaFlight.Horizontal(p-Last[k]).magnitude;
                    if(step>9.2f*dt+.045f)Jump++;
                    Last[k]=p;
                    foreach(var wall in Barriers)
                    {
                        var chest=local+Vector3.up*.92f;
                        if((wall.ClosestPoint(chest)-chest).sqrMagnitude<.21f*.21f)Clipped++;
                    }
                    for(int b=0;b<k;b++)
                    {
                        float gap=ParaFlight.Horizontal(Last[b]-p).magnitude;
                        if(b/8!=k/8)Gap=Mathf.Min(Gap,gap);else TeamGap=Mathf.Min(TeamGap,gap);
                        if(gap<.39f)Close++;
                    }
                    if(!m.CatchingUp&&ParaFlight.Horizontal(p-Goals[k/8]).sqrMagnitude<=64f)Arrived++;
                }
                if(Arrived==16&&!Teams.Any(s=>s.HasDestination||s.BlockedRetryAt>0))
                {
                    if(Settled<=0)Settled=t;
                    if(t-Settled>1.5f)Finished=t;
                }
                else Settled=0;
                if(t>=Next)
                {
                    Next=t+8;
                    var trace=Last.Select((v,i)=>new { index=i,p=v,dist=ParaFlight.Horizontal(v-Goals[i/8]).sqrMagnitude }).Where(q=>q.dist>64f).Select(q=>$"{q.index}={q.p.ToLocalPosition()-Center:F1}");
                    Note(Label+" "+t.ToString("F1")+" "+Arrived+" gap="+Gap.ToString("F2")+" "+string.Join(" ",trace));
                }
            }
        }
        internal static async UniTask Run(FactionHQ own,float height)
        {
            File.WriteAllText(Log,"Two independent 8-person squads per street, native ground orders.\n");
            int type=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            var list=new List<Course>();
            Course Pair(string name,Vector2 a,Vector2 b,Vector2 endA,Vector2 endB)
            {
                var c=new Course{Label=name,Center=new Vector3(-400+list.Count*170,height,-90)};
                Vector3 At(Vector2 p)=>c.Center+new Vector3(p.x,.075f,p.y);
                c.Teams[0]=IndirectChecks068.Spawn(type,At(a),own);
                c.Teams[1]=IndirectChecks068.Spawn(type,At(b),own);
                c.Goals[0]=At(endA).ToGlobalPosition();c.Goals[1]=At(endB).ToGlobalPosition();
                list.Add(c);
                return c;
            }
            var cross=Pair("crossroads",new Vector2(0,-24),new Vector2(-24,0),new Vector2(0,24),new Vector2(24,0));
            foreach(int x in new[]{-1,1})foreach(int z in new[]{-1,1})cross.Wall(6*x,6*z,8.5f,8.5f);
            var alley=Pair("two-way",new Vector2(0,-23),new Vector2(0,23),new Vector2(0,22),new Vector2(0,-22));
            alley.Wall(-6.5f,0f,10f,16f);alley.Wall(6.5f,0f,10f,16f);
            var door=Pair("shared-door",new Vector2(-5,-21),new Vector2(5,-21),new Vector2(6,24),new Vector2(-6,24));door.Door(0,.35f,1.24f);
            var queue=Pair("in-line",new Vector2(0,-21),new Vector2(0,-33),new Vector2(-5,23),new Vector2(6,22));
            queue.Door(-3,-.6f,1.25f);queue.Door(4,1.5f,1.3f);
            var one=Pair("opposed-door",new Vector2(1,-21),new Vector2(-1,21),new Vector2(1,21),new Vector2(-1,-21));
            one.Door(0,.1f,1.18f);
            await UniTask.Delay(900);
            Physics.SyncTransforms();
            foreach(var c in list)c.Begin();
            float start=Time.time,then=start;Time.timeScale=2.2f;
            while(Time.time-start<85f&&list.Exists(c=>c.Finished==0))
            {
                await UniTask.Yield(PlayerLoopTiming.LastFixedUpdate);
                float now=Time.fixedTime;
                if(now<=then)continue;
                foreach(var c in list)c.Observe(now-start,now-then);
                then=now;
            }
            int failures=0;
            foreach(var c in list)
            {
                bool pass=c.Finished>0&&c.Jump==0&&c.Clipped==0&&c.Close==0;
                if(!pass)failures++;
                Note($"{(pass?"PASS":"FAIL")} {c.Label} arrived={c.Arrived}/16 t={c.Finished:F1} other={c.Gap:F3} own={c.TeamGap:F3} overlaps={c.Close} wall={c.Clipped} jumps={c.Jump}");
            }
            if(failures!=0)throw new InvalidOperationException(failures+" shared street checks failed.");
        }
    }
}