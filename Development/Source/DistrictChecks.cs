using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class WalkerMissionChecks
    {
        private static readonly Collider[] debrisHits=new Collider[32];
        private static bool InWreck(Squad s,int i)
        {
            var p=s.MemberMotion[i].GlobalWorld.ToLocalPosition();
            int n=Physics.OverlapCapsuleNonAlloc(p+Vector3.up*.51f,p+Vector3.up*1.72f,.215f,
                debrisHits,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            for(int j=0;j<n;j++)
                if(WalkerClearance.Wreck(debrisHits[j])&&!WalkSurface.Ignore(debrisHits[j],s.Vehicle,null))return true;
            return false;
        }

        // The entire squad receives one normal order per street. Do not repair
        // motion during this check. Read the actual server feet after each step.
        private static async UniTask District(List<Lane> cases,Func<string,Lane> add,GroundVehicle heavy,GroundVehicle light)
        {
            var block=add("apartments");
            block.Wall(0,0,45,24,16);
            var wedge=add("angled-facade");
            wedge.Wall(0,0,30,11,9,24);
            wedge.Wall(11,-9,10,9,4,-12);
            var yard=add("courtyard");
            yard.Wall(0,1,25,2);
            yard.Wall(-12,-7,1,16);yard.Wall(12,-7,1,16);
            var gap=add("arcade");
            gap.Door(-8,-4.25f,1.08f,77f);
            gap.Door(6,4.35f,1.12f,77f);
            var lane=add("row-houses");
            for(int i=0;i<4;i++)lane.Wall((i%2==0?1:-1)*8,i*8-12,20,4,9);
            var passage=add("debris-alley");
            passage.Wall(-10,1,14,30,8);passage.Wall(10,-2,14,26,8);
            Wreck(light,passage.Center+new Vector3(-1.85f,.25f,-6f),23f);
            Wreck(heavy,passage.Center+new Vector3(1.9f,.27f,4f),-18f);
            var returns=add("recessed-entry");
            returns.Wall(0,-16,10,2);
            returns.Wall(-4,-24,1,15);returns.Wall(4,-24,1,15);
            var corners=add("garage-corners");
            corners.Wall(0,0,20,23,12);
            Wreck(heavy,corners.Center+new Vector3(9,.3f,-11f),42f);
            Wreck(light,corners.Center+new Vector3(-10,.2f,11f),-34f);
            var isolated=add("separate-pavements");
            isolated.Wall(-3,-8,1,32,8);isolated.Wall(-10,8,15,2,8);
            var mid=add("new-debris");
            mid.Wall(-9,-7,10,9,6);mid.Wall(10,4,10,10,7);
            var platform=add("covered-walkway");
            var canopy=platform.Wall(0,1,32,6,.45f);
            canopy.transform.position+=Vector3.up*3;
            platform.Wall(-1,-1,.4f,.4f,3.2f);platform.Wall(1,-1,.4f,.4f,3.2f);
            var far=add("deep-block");
            far.Wall(0,5,33,32,9);
            far.Goal=(far.Center+Vector3.forward*52f).ToGlobalPosition();
            var wicket=add("offset-door");
            wicket.Door(-2,4.35f,.755f,82f);
            var passageway=add("tight-corner");
            passageway.Wall(-8,-5,18,4,6);
            passageway.Wall(11.9f,-2,20,13,6);
            passageway.Wall(-5f,6f,19f,1.5f,3.8f);
            var rightAngle=add("dogleg");
            rightAngle.Wall(-10,1,25,11,6);
            rightAngle.Wall(11.55f,-6,16,20,8);
            rightAngle.Wall(-4,12,25,1.75f,5);
            var mixed=add("collapsed-street");
            mixed.Wall(-7,-3,10,26,6,6);
            mixed.Wall(9,3,10,27,6,6);
            Wreck(light,mixed.Center+new Vector3(.9f,.19f,3),-48);
            Wreck(heavy,mixed.Center+new Vector3(1f,.32f,-7),-19);
            await UniTask.Delay(900);
            Physics.SyncTransforms();
            foreach(var l in cases)
            {
                if(l.Unit.MemberMotion==null)MemberNavigation.Reset(l.Unit);
                for(int i=0;i<8;i++)
                {
                    var p=l.Center+new Vector3((i%4-1.5f)*1.45f,0f,-21f-(i/4)*2f);
                    if(l==isolated&&i%4==0)p.x-=3f;
                    if(!WalkSurface.Free(p,l.Unit.Vehicle,null))throw new Exception("Invalid starting position in "+l.Name);
                    MemberNavigation.Reseed(l.Unit,i,p);
                    l.Unit.Members[i].Part.transform.position=p;
                }
                l.Begin();
            }
            float start=Time.time;
            bool wreck=false;
            int thrownOn=0,nowInside=0,entered=0;
            float clearSeconds=0,created=0;
            Time.timeScale=2.5f;
            while(Time.time-start<100f)
            {
                float t=Time.time-start;
                if(!wreck&&t>4f)
                {
                    wreck=true;
                    var p=mid.Unit.MemberMotion[6].GlobalWorld.ToLocalPosition();
                    Wreck(heavy,p+Vector3.up*.29f,17f);
                    Wreck(light,p+new Vector3(2,.22f,2),-38f);
                    Physics.SyncTransforms();
                    created=t;
                    for(int i=0;i<8;i++)if(InWreck(mid.Unit,i))nowInside|=1<<i;
                    thrownOn=nowInside;
                }
                foreach(var c in cases)
                {
                    c.Sample(t);
                    if(c!=mid&&c!=passage&&c!=mixed&&c!=corners)continue;
                    for(int i=0;i<8;i++)
                    {
                        bool trapped=InWreck(c.Unit,i);
                        if(c==mid&&(nowInside&(1<<i))!=0)
                        {
                            if(!trapped)nowInside&=~(1<<i);
                            clearSeconds=t-created;
                        }
                        else if(trapped)
                        {
                            if(entered++<5)Record($"WRECK CONTACT {c.Name} {c.Trace(i)}");
                            c.Penetrations++;
                        }
                    }
                }
                if(cases.All(c=>c.Finished>0))break;
                await UniTask.Yield();
            }
            Record($"WRECK initial mask={thrownOn} remaining mask={nowInside} escape={clearSeconds:F2}s intrusions={entered}");
            int failures=nowInside!=0||thrownOn==0?1:0;
            foreach(var l in cases)
            {
                Record($"TRAFFIC {l.Name} moving queue releases={l.Unit.MemberMotion.Sum(x=>x.ClearedQueues)}");
                bool ok=l.Finished>0&&l.Errors==0&&l.Penetrations==0&&l.MinGap>=.39f;
                Record($"{(ok?"PASS":"FAIL")} {l.Name} {l.Arrived}/8 time={l.Finished:F1} jumps={l.Errors} penetrations={l.Penetrations} minGap={l.MinGap:F2}");
                if(ok)continue;
                failures++;
                for(int i=0;i<l.Last.Length;i++)Record("  "+l.Trace(i));
            }
            if(failures>0)throw new Exception(failures+" district routes failed.");
        }
    }
}

