using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class GroundTransport
    {
        // Pure observers for the two authored battle replays. A completed
        // vehicle transfer is not proof every walker made it through a street.
        private sealed class ConvoySamples
        {
            internal readonly List<GroundVehicle> Carriers=new List<GroundVehicle>();
            private readonly Dictionary<MemberNavigation.State,WalkProgress> tracked=
                new Dictionary<MemberNavigation.State,WalkProgress>();
            private readonly HashSet<ulong> tight=new HashSet<ulong>();
            private int near,unload,frames,feet,warnings,stalls,resumed,longest;
            private float min=999f,minUnloading=999f;
            private sealed class WalkProgress
            {
                internal GlobalPosition Last;
                internal int Since;
                internal bool Reported;
                internal float When;
            }
            internal void Sample(Dictionary<uint,Squad> teams,float t)
            {
                frames++;
                foreach(var v in Carriers)
                {
                    if(!v||v.disabled||v.rb==null||v.IsSlung())continue;
                    var aim=Flat(v.transform.forward).normalized;
                    foreach(var u in Carriers)
                    {
                        if(!u||v==u||u.disabled||u.HQ.Value!=v.HQ.Value||u.rb==null)continue;
                        var d=u.transform.position-v.transform.position;
                        if(d.sqrMagnitude>45*45)continue;
                        float forward=Vector3.Dot(aim,d);
                        if(forward<=0f||Vector3.Dot(v.transform.forward,u.transform.forward)<.88f||
                            !SameRoadHeight(v.transform.forward,d.y,forward))continue;
                        if((Flat(d)-aim*forward).sqrMagnitude>2.6f*2.6f)continue;
                        float gap=forward-.5f*(v.definition.length+u.definition.length);
                        bool open=active.TryGetValue(u.persistentID.Id,out var lead)&&
                            (lead.ReservedExit||lead.Unloading||lead.Squad?.Mode==SquadMode.Deploying);
                        near++;min=Mathf.Min(min,gap);
                        if(open){unload++;minUnloading=Mathf.Min(minUnloading,gap);}
                        if(gap<(open?6f:1f)&&tight.Add(((ulong)v.persistentID.Id<<32)|u.persistentID.Id))
                            BattleRecord($"TIGHT {t:F1}s {v.persistentID.Id} behind {u.persistentID.Id} gap={gap:F1} loading={open} speed={Flat(v.rb.velocity).magnitude:F1}/{Flat(u.rb.velocity).magnitude:F1}");
                    }
                }
                foreach(var entry in teams)
                {
                    var s=entry.Value;
                    if(!s||!s.Vehicle||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||
                       s.MemberMotion==null||s.Combat.PausedAdvance||s.Combat.UnderFire||UrbanShelter.IsApproaching(s)||s.ShelterSlots!=null)continue;
                    for(int i=0;i<s.MemberMotion.Length;i++)
                    {
                        var m=s.MemberMotion[i];
                        if(m==null||!m.Ready||s.Members[i].Part.hitPoints<=0||FieldOperators.Detached(s.Members[i]))continue;
                        feet++;
                        var d=m.GlobalWorld.ToLocalPosition()-s.transform.position;
                        bool late=(s.HasDestination||m.CatchingUp)&&Flat(d).sqrMagnitude>12f*12f;
                        if(!tracked.TryGetValue(m,out var p))
                        {
                            if(!late)continue;
                            tracked[m]=p=new WalkProgress{Last=m.GlobalWorld,When=t};
                        }
                        if(t-p.When>2.3f||!late||Flat(m.GlobalWorld-p.Last).sqrMagnitude>1.3f*1.3f)
                        {
                            if(p.Reported)resumed++;
                            p.Reported=false;p.Since=0;p.Last=m.GlobalWorld;
                        }
                        else
                        {
                            p.Since++;longest=Math.Max(longest,p.Since);
                            if(p.Since==8||p.Since==22)
                            {
                                if(!p.Reported)warnings++;
                                if(p.Since==22)stalls++;
                                p.Reported=true;
                                BattleRecord($"DELAY {t:F1}s vehicle={entry.Key} waiting={p.Since}s");
                                ReportRecovery(s,i,m.GlobalWorld.ToLocalPosition(),Flat(d).magnitude);
                            }
                        }
                        p.When=t;
                    }
                }
            }
            internal void Close()
            {
                BattleRecord($"TRAFFIC {frames} samples, pairs {near} min={min:F2}, unloading pairs {unload} min={minUnloading:F2} closePairs={tight.Count}");
                BattleRecord($"WALK {feet} member samples, delayed8={warnings}, delayed22={stalls}, movedOrEnded={resumed}, max={longest}s");
            }
        }
        // An actual native driver on every vehicle. The fixture only issues
        // map orders and an unload, never writes velocities, poses or brakes.
        internal static async UniTask TestQueueBraking(FactionHQ hq,float y)
        {
            File.WriteAllText(BattleReport,"Four native vehicle drivers with mid-column and lead unload orders.\n");
            var list=new List<GroundVehicle>();
            var subs=new Dictionary<uint,Squad>();
            var statistics=new ConvoySamples();
            foreach(var key in new[]{"6x6_1_APC","Truck2-MRAP","AFV8_IFV","Linebreaker_APC"})
            {
                var d=Encyclopedia.i.vehicles.Single(a=>a.jsonKey==key);
                var carrier=GroundTransportChecks.Spawn(d,new Vector3(-350f,y+1.3f,-300f-list.Count*23f),hq);
                list.Add(carrier);statistics.Carriers.Add(carrier);
            }
            await UniTask.Delay(1600);
            var zero=new Vector3(-350f,y,-300f).ToGlobalPosition();
            foreach(var v in list)
            {
                SetAuto(v,false);
                subs.Add(v.persistentID.Id,Passenger(v));
                v.SetHoldPosition(false);
                v.UnitCommand.SetDestination(zero+Vector3.forward*(605f-30f*list.IndexOf(v)),true);
            }
            Time.timeScale=2f;
            float begin=Time.time,next=0f;
            int stage=0;
            float min=999f,minLane=999f,peak=0f,blockedAt=0f,unloadedAt=0f;
            float[] stopped=new float[list.Count];
            int who=Environment.GetCommandLineArgs().Contains("--infantry-middle030")?1:0;
            var lead=list[who];var team=subs[lead.persistentID.Id];
            while(Time.time-begin<66f)
            {
                float t=Time.time-begin;
                if(t>=next)
                {
                    statistics.Sample(subs,t);next=t+1f;
                    BattleRecord($"COL t={t:F1} stage={stage} "+string.Join(" ",list.Select(v=>{var p=v.transform.position-zero.ToLocalPosition();return $"{p.x:F1}/{p.z:F1}@{Flat(v.rb.velocity).magnitude:F1}";})));
                }
                for(int i=1;i<list.Count;i++)
                {
                    var v=list[i];var u=list[i-1];
                    var gap=u.transform.position-v.transform.position;
                    if(Mathf.Abs(gap.x)>2.6f)continue;
                    float dist=gap.z-.5f*(v.definition.length+u.definition.length);
                    min=Mathf.Min(min,dist);
                    if(stage==1&&i==who+1)minLane=Mathf.Min(minLane,dist);
                }
                peak=Mathf.Max(peak,Flat(lead.rb.velocity).magnitude);
                if(stage==0&&peak>8f&&Flat(list[who+1].rb.velocity).magnitude>7f&&t>5f)
                {
                    var status=Unload(lead,out bool ok);
                    BattleCheck(ok,status);
                    blockedAt=t;stage=1;
                }
                else if(stage==1&&team.Mode==SquadMode.Ground)
                {
                    for(int i=who;i<list.Count;i++)stopped[i]=list[i].transform.position.z-zero.ToLocalPosition().z;
                    var toward=lead.transform.position+Vector3.right*38f;toward.y=y+.15f;
                    BattleCheck(GroundMovement.SetDestination(team,toward.ToGlobalPosition(),true),"Could not clear infantry from lane");
                    unloadedAt=t;stage=2;
                }
                else if(stage==2&&t>unloadedAt+4f)
                {
                    lead.SetHoldPosition(false);
                    lead.UnitCommand.SetDestination(zero+Vector3.forward*(605f-30f*who),true);
                    stage=3;
                }
                else if(stage==3&&list.Skip(who).All(v=>v.transform.position.z-zero.ToLocalPosition().z>stopped[list.IndexOf(v)]+45f))
                {stage=4;break;}
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            }
            statistics.Close();
            BattleRecord($"COLUMN result stage={stage} unload={blockedAt:F2}->{unloadedAt:F2} speed={peak:F1} minimum={min:F2} behind unloading transport={minLane:F2}");
            BattleCheck(stage==4&&min>1.5f&&minLane>=6f&&minLane<999f,"Convoy did not maintain clearance and resume.");
        }

        private sealed class RecoveryLane
        {
            internal GroundVehicle Carrier;
            internal Squad Foot;
            internal int Original,Stage,Crowd,Frames,Jumps;
            internal string Name;
            internal float LastAt,Entered,Started,NextTrace;
            internal float Minimum=100f;
            internal GlobalPosition[] Last;
            internal bool[] Gone;
        }
        // Test actual ground transfers. No removal of obstacles, traffic override,
        // automatic retries by the test or pre-positioning of passengers.
        internal static async UniTask TestReturningWalkers(FactionHQ hq,float y)
        {
            File.WriteAllText(BattleReport,"Return to transport. Unload, movement order, new obstacle, board.\n");
            measurements=new Dictionary<Transfer,TransferTiming>();
            var lanes=new List<RecoveryLane>();
            foreach(var key in new[]{"Truck2-MRAP","AFV8_APC","6x6_1_APC","Linebreaker_APC",
                "6x6_1_IFV","Linebreaker_IFV","AFV8_IFV"})
            {
                var d=Encyclopedia.i.vehicles.Single(a=>a.jsonKey==key);
                var carrier=GroundTransportChecks.Spawn(d,new Vector3(-400f+lanes.Count*116f,y+1.3f,-350f),hq);
                lanes.Add(new RecoveryLane{Name=key,Carrier=carrier});
            }
            await UniTask.Delay(1600);
            foreach(var lane in lanes)
            {
                var v=lane.Carrier;
                SetAuto(v,false);
                lane.Foot=Passenger(v);
                BattleCheck(lane.Foot!=null,lane.Name+" missing default riders.");
                lane.Original=lane.Foot.AliveCount;
                var status=Unload(v,out var ok);
                BattleCheck(ok,lane.Name+" failed to open: "+status);
            }
            Time.timeScale=2.5f;
            float started=Time.time;
            using var observer=MotionCamera031.Open(lanes[1].Carrier.transform,
                new Vector3(0,-.045f,-4.85f),new Vector3(-4.65f,.73f,-2.38f),"apc");
            while(Time.time-started<105f && lanes.Any(l=>l.Stage<4))
            {
                float t=Time.time-started;
                for(int k=0;k<lanes.Count;k++)
                {
                    var lane=lanes[k];
                    var v=lane.Carrier;var s=lane.Foot;
                    if(lane.Stage>=4)continue;
                    BattleCheck(s!=null&&!s.Vehicle.disabled&&s.AliveCount==lane.Original,lane.Name+" survivor lost.");
                    if(lane.Stage==0&&s.Mode==SquadMode.Ground)
                    {
                        var offset=k==0?new Vector3(0,0,-38):k%2==0?new Vector3(17,0,13):new Vector3(-19,0,-32);
                        var p=v.transform.position+offset;p.y=y+.15f;
                        // Place actual stationary and destroyed vehicles on the return route.
                        if(k==1||k==5)
                        {
                            var h=v.transform.position+new Vector3(-9f,0f,-21f);h.y=y+.35f;
                            WalkerMissionChecks.Wreck(lanes[3].Carrier,h,49f+k*7f);
                        }
                        if(k==2||k==6)
                        {
                            var h=v.transform.position+new Vector3(9f,0f,-1f);h.y=y+1.2f;
                            var guard=GroundTransportChecks.Spawn((VehicleDefinition)lanes[1].Carrier.definition,h,hq);
                            SetAuto(guard,false);
                        }
                        BattleCheck(GroundMovement.SetDestination(s,p.ToGlobalPosition(),true),lane.Name+" outbound order rejected");
                        lane.Stage=1;
                        BattleRecord($"OUT {lane.Name} t={t:F1} alive={s.AliveCount}");
                    }
                    else if(lane.Stage==1&&!s.HasDestination&&s.BlockedRetryAt<=0f&&s.WalkingSpeed<.1f)
                    {
                        var msg=Board(v,s,out var ok);
                        BattleCheck(ok,lane.Name+" pickup failed: "+msg);
                        lane.Started=t;lane.Stage=2;
                        BattleRecord($"PICKUP {lane.Name} t={t:F1} gap={Flat(v.transform.position-s.transform.position).magnitude:F1}");
                    }
                    if(lane.Stage==2&&s.Mode==SquadMode.Boarding)
                    {
                        lane.Stage=3;lane.Entered=t;
                        lane.Last=new GlobalPosition[s.Members.Length];lane.Gone=new bool[s.Members.Length];
                        if(k==3||k==4)
                        {
                            int index=active[v.persistentID.Id].BoardingOrder.Last();
                            var at=s.transform.TransformPoint(s.Boarding.Positions[index]);at.y=y+.34f;
                            WalkerMissionChecks.Wreck(lanes[5].Carrier,at,k==3?89f:21f);
                            Physics.SyncTransforms();
                            BattleRecord($"DYNAMIC {lane.Name} t={t:F1} wreck on {index} at {at:F2}");
                        }
                    }
                    if(lane.Stage==3&&s.Mode==SquadMode.Boarding)
                    {
                        bool crowd=false;
                        var b=s.Boarding;
                        for(int i=0;i<lane.Last.Length;i++)
                        {
                            if(b.Phases[i]==4){lane.Gone[i]=true;continue;}
                            var at=s.transform.TransformPoint(b.Positions[i]).ToGlobalPosition();
                            if(lane.LastAt>0&&Flat(at-lane.Last[i]).magnitude>WalkingSpeed*DeploymentTempo.Value*(t-lane.LastAt)+.035f)
                            {
                                if(lane.Jumps<3)BattleRecord($"SHIFT {lane.Name}/{i} t={t:F3} step={Flat(at-lane.Last[i]).magnitude:F3} budget={WalkingSpeed*DeploymentTempo.Value*(t-lane.LastAt):F3} dt={Time.deltaTime:F3} old={lane.Last[i].ToLocalPosition():F2} new={at.ToLocalPosition():F2}");
                                lane.Jumps++;
                            }
                            lane.Last[i]=at;
                            if(b.Phases[i]!=0)continue;
                            for(int j=0;j<i;j++)
                            {
                                if(b.Phases[j]!=0)continue;
                                float gap=(at-lane.Last[j]).magnitude;
                                lane.Minimum=Mathf.Min(lane.Minimum,gap);
                                if(gap<.37f)crowd=true;
                            }
                        }
                        lane.Frames++;if(crowd)lane.Crowd++;
                        lane.LastAt=t;
                    }
                    if(lane.Stage==3&&s.Mode==SquadMode.Carried)
                    {
                        BattleCheck(Passenger(v)==s,lane.Name+" passenger identity changed.");
                        lane.Stage=4;
                        BattleRecord($"BOARDED {lane.Name} {s.AliveCount}/{lane.Original} t={t:F1} queue={t-lane.Entered:F2} min={lane.Minimum:F2} crowdFrames={lane.Crowd}/{lane.Frames} jumps={lane.Jumps}");
                    }
                    if(t>lane.NextTrace&&lane.Stage<4)
                    {
                        lane.NextTrace=t+6f;
                        BattleRecord($"TRACE {lane.Name} t={t:F1} mode={s.Mode} stage={lane.Stage} walk={s.HasDestination} retry={s.BlockedRetryAt>0} at={s.transform.position-v.transform.position:F1} phases="+(s.Boarding==null?"-":string.Join(",",s.Boarding.Phases)));
                    }
                }
                // GroundTransport.TickBoarding runs during Update. Sample
                // after that frame's movement using that frame's exact dt.
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                observer?.Tick(lanes[1].Foot);
            }
            measurements=null;
            foreach(var l in lanes)BattleCheck(l.Stage==4&&l.Jumps==0&&l.Crowd==0,l.Name+" failed to return continuously.");
            BattleRecord("PASS: "+lanes.Sum(l=>l.Original)+" returned aboard their own seven ground vehicles.");
        }
    }
}