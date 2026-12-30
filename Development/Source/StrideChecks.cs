using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Offline host only, via WalkerMissionChecks. Measure actual feet each
    // physics tick, including stops too brief to appear in the route diagnostics.
    internal static class StrideChecks
    {
        private sealed class Lane
        {
            internal string Name;
            internal Squad Unit;
            internal GlobalPosition Origin,Goal;
            internal int[] Live;
            internal Vector3[] LastDirection;
            internal GlobalPosition[] LastFoot;
            internal bool[] Resting;
            internal int Stops,Snaps,Jumps,Samples;
            internal float Gap=99f,FinalGap,Finished;
            internal bool Turned;

            internal void Start()
            {
                if(Unit.MemberMotion==null)MemberNavigation.Reset(Unit);
                Live=Enumerable.Range(0,Unit.Members.Length).Where(i=>Unit.Members[i].Part.hitPoints>0).ToArray();
                LastDirection=new Vector3[Unit.Members.Length];
                Resting=new bool[Unit.Members.Length];
                Origin=Unit.transform.position.ToGlobalPosition();
                for(int n=0;n<Live.Length;n++)
                {
                    int i=Live[n];
                    var p=Unit.Members[i].Part.transform.position;
                    if(Name=="cross")p=Origin.ToLocalPosition()+new Vector3(n==0?-1.5f:1.5f,0,0);
                    if(Name=="packed")p=Origin.ToLocalPosition()+new Vector3((n%2-.5f)*.74f,0,1.3f-n/2*.88f);
                    if(Name=="solo")p=Origin.ToLocalPosition();
                    Unit.Members[i].Part.transform.position=p;
                    MemberNavigation.Reseed(Unit,i,p);
                }
                LastFoot=Unit.MemberMotion.Select(m=>m.GlobalWorld).ToArray();
                Order(Vector3.forward*58f);
            }

            private void Order(Vector3 offset)
            {
                Goal=Origin+offset;
                if(!GroundMovement.SetDestination(Unit,Goal,true))throw new Exception("Rejected order "+Name);
            }

            internal void Sample(float t,StreamWriter trace)
            {
                if(Finished>0)return;
                if(Unit.AliveCount!=Live.Length)throw new Exception("Unexpected casualty "+Name);
                var root=Unit.transform.position.ToGlobalPosition();
                if(Name=="corner"&&!Turned&&(root-Origin).z>22f)
                {
                    Turned=true;
                    Order(new Vector3(43,0,22));
                }
                bool moving=Unit.HasDestination&&Unit.WalkingSpeed>.5f&&t>.6f&&
                    ParaFlight.Horizontal(Goal-root).sqrMagnitude>4f;
                bool done=!Unit.HasDestination&&ParaFlight.Horizontal(Goal-root).sqrMagnitude<1f;
                FinalGap=99f;
                foreach(int i in Live)
                {
                    var m=Unit.MemberMotion[i];
                    var p=m.GlobalWorld-Origin;
                    var step=ParaFlight.Horizontal(m.GlobalWorld-LastFoot[i]);
                    LastFoot[i]=m.GlobalWorld;
                    float speed=step.magnitude/Time.fixedDeltaTime;
                    if(speed>9.6f)Jumps++;
                    if(moving)
                    {
                        Samples++;
                        if(speed<.08f&&!Resting[i])Stops++;
                        Resting[i]=speed<.08f;
                        if(speed>.4f)
                        {
                            if(LastDirection[i].sqrMagnitude>.5f&&Vector3.Dot(step.normalized,LastDirection[i])<.5f)Snaps++;
                            LastDirection[i]=step.normalized;
                        }
                    }
                    foreach(int j in Live)if(j<i)FinalGap=Mathf.Min(FinalGap,
                        ParaFlight.Horizontal(m.GlobalWorld-Unit.MemberMotion[j].GlobalWorld).magnitude);
                    if(m.CatchingUp||ParaFlight.Horizontal(m.GlobalWorld-Goal).sqrMagnitude>8f*8f)done=false;
                    if(trace!=null)trace.WriteLine(FormattableString.Invariant(
                        $"{Name},{i},{t:F3},{p.x:F3},{p.z:F3},{speed:F3},{(root-Origin).x:F3},{(root-Origin).z:F3},{m.Motion}"));
                }
                Gap=Mathf.Min(Gap,FinalGap);
                if(done)Finished=t;
            }
        }

        // A spectator or a fast aircraft can be many kilometres from the
        // walkers. The first fixed-step from rest can be below one local float.
        internal static async UniTask Distant(FactionHQ own,GameObject ground,float y)
        {
            var middle=new Vector3(80000f,y,81000f);
            ground.transform.position=middle;
            Physics.SyncTransforms();
            int type=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            var squad=IndirectChecks068.Spawn(type,middle+Vector3.up*.15f,own);
            await UniTask.Delay(900);
            if(squad.MemberMotion==null)MemberNavigation.Reset(squad);
            float dt=Time.fixedDeltaTime;
            var first=middle+Vector3.forward*(12f*dt*dt);
            WalkerMissionChecks.Record($"Distant scene at {squad.transform.position:F3} dt={dt:F5} requested start={12f*dt*dt:F6} m stored={first.z-middle.z:F6} m.");
            Time.timeScale=2f;
            foreach(var leg in new[]{Vector3.forward*36f,new Vector3(-26f,0f,-26f),Vector3.right*36f})
            {
                var origin=squad.transform.position.ToGlobalPosition();
                var goal=origin+leg;
                var before=squad.MemberMotion.Select(m=>m.GlobalWorld).ToArray();
                var last=(GlobalPosition[])before.Clone();
                CheckMove(GroundMovement.SetDestination(squad,goal,true),"Order rejected.");
                float began=Time.time,next=1f,closest=99f,peak=0f;
                int count=0;
                while(Time.time-began<24f)
                {
                    await UniTask.WaitForFixedUpdate();
                    count=0;
                    float least=float.MaxValue;
                    for(int i=0;i<8;i++)
                    {
                        var state=squad.MemberMotion[i];
                        var pos=state.GlobalWorld;
                        if(ParaFlight.Horizontal(pos-goal).sqrMagnitude<64f)count++;
                        least=Mathf.Min(least,ParaFlight.Horizontal(pos-before[i]).magnitude);
                        peak=Mathf.Max(peak,ParaFlight.Horizontal(pos-last[i]).magnitude);
                        last[i]=pos;
                        for(int j=0;j<i;j++)closest=Mathf.Min(closest,ParaFlight.Horizontal(pos-last[j]).magnitude);
                    }
                    if(Time.time-began>=next)
                    {
                        WalkerMissionChecks.Record($"T+{next:F1} m={least:F3} slowest, root={(squad.transform.position.ToGlobalPosition()-origin).magnitude:F2} speed0={squad.MemberMotion[0].Speed:F3} blocked0={squad.MemberMotion[0].BlockedSince:F1} arrived={count}/8");
                        if(next==1f)CheckMove(least>.5f,"At least one soldier did not accelerate on clear ground.");
                        next+=4f;
                    }
                    if(count==8&&!squad.HasDestination&&squad.MemberMotion.All(m=>!m.CatchingUp))break;
                }
                CheckMove(count==8&&!squad.HasDestination&&squad.AliveCount==8&&squad.MemberMotion.All(m=>!m.CatchingUp),"An outlying soldier failed to arrive.");
                CheckMove(peak<10.5f*dt&&closest>=.42f,"A distant walker jumped or collided.");
                NavigationPolicy.Hold(squad);
                await UniTask.Delay(450);
                CheckMove(squad.MemberMotion.All(m=>m.Speed==0f)&&!squad.MemberMotion.Where((m,i)=>ParaFlight.Horizontal(m.GlobalWorld-last[i]).sqrMagnitude>.000625f).Any(),"Distant HOLD drifted.");
                WalkerMissionChecks.Record($"PASS far-{leg.x:F0}-{leg.z:F0} 8/8 time={Time.time-began:F1} jumps=0 minGap={closest:F2} peakStep={peak:F3}.");
            }
        }
        private static void CheckMove(bool ok,string message)
        {
            if(!ok)throw new InvalidOperationException(message);
        }

        internal static async UniTask Run(FactionHQ own,float y)
        {
            var lanes=new List<Lane>();
            foreach(string name in new[]{"straight","solo","pair","cross","packed","corner","reduced"})
            {
                string key=name=="pair"||name=="cross"?"MANPADS":"STANDARD_SQUAD";
                int type=Array.FindIndex(Catalog.Specs,s=>s.Key==key);
                var unit=IndirectChecks068.Spawn(type,new Vector3(-430f+lanes.Count*132f,y+.15f,-270),own);
                lanes.Add(new Lane{Name=name,Unit=unit});
            }
            await UniTask.Delay(900);
            foreach(var l in lanes)
            {
                if(l.Name=="solo"||l.Name=="reduced")
                {
                    for(int i=0;i<l.Unit.Members.Length;i++)
                        if(i!=7&&(l.Name=="solo"||i!=1&&i!=4))l.Unit.Members[i].Part.hitPoints=0;
                    l.Unit.RefreshCasualties(false);
                }
                l.Start();
            }
            float start=Time.time;
            Time.timeScale=2f;
            using(var trace=Environment.GetCommandLineArgs().Contains("--infantry-stride-trace")?
                new StreamWriter(Path.Combine(Paths.GameRootPath,"stride.csv")):null)
            {
                trace?.WriteLine("lane,member,t,x,z,speed,rootX,rootZ,state");
                while(Time.time-start<85f)
                {
                    await UniTask.WaitForFixedUpdate();
                    foreach(var l in lanes)l.Sample(Time.time-start,trace);
                    if(lanes.All(l=>l.Finished>0))break;
                }
            }
            WalkerMissionChecks.Record($"MoveSpeed={Plugin.MoveSpeed.Value:F1} m/s. Sharp turns exceed 60 degrees in one step. Stops exclude arrival.");
            int failed=0;
            foreach(var l in lanes)
            {
                bool ok=l.Finished>0&&l.Jumps==0&&l.Samples>0&&l.Snaps==0&&l.Stops==0&&l.Gap>=.52f&&l.FinalGap>=1f;
                var gaps=l.Live.Length==1?"solo":$"minGap={l.Gap:F2} finalGap={l.FinalGap:F2}";
                WalkerMissionChecks.Record($"{(ok?"PASS":"FAIL")} {l.Name} alive={l.Live.Length} finish={l.Finished:F1}s stops={l.Stops} sharp={l.Snaps} jumps={l.Jumps} {gaps} samples={l.Samples}");
                if(!ok)failed++;
            }
            if(failed!=0)throw new InvalidOperationException(failed+" stride checks failed. See walker-checks.txt.");
            var group=lanes[0].Unit;
            if(!GroundMovement.SetDestination(group,lanes[0].Origin,true))throw new Exception("Return order rejected");
            await UniTask.Delay(1350);
            if(group.WalkingSpeed<.5f)throw new Exception("No motion before HOLD");
            NavigationPolicy.Hold(group);
            var held=group.MemberMotion.Select(m=>m.GlobalWorld).ToArray();
            await UniTask.Delay(1200);
            if(group.HasDestination||group.MemberMotion.Where((m,i)=>
                ParaFlight.Horizontal(m.GlobalWorld-held[i]).magnitude>.025f).Any())
                throw new Exception("Foot movement continued after HOLD");
            WalkerMissionChecks.Record("PASS explicit HOLD stopped all eight walkers without further drift.");
        }
    }
}
