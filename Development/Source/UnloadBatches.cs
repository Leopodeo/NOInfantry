using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One continuous, server-authoritative ground-unloading session per aircraft.
    // Squads keep their native identities; guards belong to the session, not to
    // every two-squad wave. Late committed requests can join while security is
    // covering and before the final guards begin returning to formation.
    internal static class UnloadBatches
    {
        private sealed class Batch
        {
            internal uint Id;
            internal bool Sealed,RegroupIssued,HotDrop;
            internal float NextAssemblyCheck,SealedAt,NextDiagnosticAt;
            internal readonly List<Squad> Squads=new List<Squad>();
            internal Vector3 EntryWorld,ExitWorld,StepWorld;
            internal float LastRampAt,LastWalkStart,Interval,RampClearance;
        }
        private static readonly Dictionary<uint,List<Batch>> carriers=new Dictionary<uint,List<Batch>>();
        private static uint sequence;
        internal static void Reset(){carriers.Clear();sequence=0;}

        internal static void Register(Squad squad)
        {
            List<Batch> queue;
            if(!carriers.TryGetValue(squad.CarrierId,out queue))carriers[squad.CarrierId]=queue=new List<Batch>();
            Prune(queue);
            // A late request becomes part of the currently secured aircraft
            // operation until the guards begin returning. No fresh guards are
            // assigned, and no older squad waits for a completed squad's rally.
            var batch=queue.LastOrDefault(b=>!b.RegroupIssued);
            if(batch==null){batch=new Batch{Id=++sequence};queue.Add(batch);}
            if(batch.Squads.Contains(squad))return;
            batch.Squads.Add(squad);
            squad.Deployment.BatchId=batch.Id;
            if(batch.Sealed)AttachLate(batch,squad);
        }
        private static bool Active(Squad s)
        {return s!=null&&s.Vehicle!=null&&!s.Vehicle.disabled&&s.Mode==SquadMode.Deploying&&s.Deployment!=null;}
        private static void Prune(List<Batch> queue)
        {
            foreach(var batch in queue)batch.Squads.RemoveAll(s=>!Active(s)||s.Deployment.BatchId!=batch.Id);
            queue.RemoveAll(b=>b.Squads.Count==0);
        }
        private static void Initialize(Batch batch,Squad squad)
        {
            var d=squad.Deployment;d.CommitPreparation(squad);
            d.Entry=squad.transform.InverseTransformPoint(batch.EntryWorld);
            d.Exit=squad.transform.InverseTransformPoint(batch.ExitWorld);
            d.StepOff=squad.transform.InverseTransformPoint(batch.StepWorld);
            Unit owner;Vector3 inside,outside,step;
            if(new PersistentID{Id=squad.CarrierId}.TryGetUnit(out owner)&&DoorRouting.Geometry(owner as Aircraft,d.Portal,true,out inside,out outside,out step)){
                d.Entry=squad.transform.InverseTransformPoint(inside);d.Exit=squad.transform.InverseTransformPoint(outside);var carrier=owner as Aircraft;var outward=carrier.transform.right*d.Portal;Vector3 clear;
                if(d.Portal!=0&&!CompactAirTransport.Is(carrier.definition)&&WalkSurface.GroundNear(step+outward*4.5f,squad.Vehicle,carrier,.04f,2,3,out clear)&&WalkSurface.Free(clear,squad.Vehicle,carrier))step=clear;
                d.StepOff=squad.transform.InverseTransformPoint(step);
            }
            d.RampClearance=d.Portal==0?batch.RampClearance:.18f;d.HotDrop=batch.HotDrop&&!Motorbikes.Is(squad.Spec);

            d.ReleaseTimes=new float[squad.Members.Length];d.GuardSides=new int[squad.Members.Length];
            for(int i=0;i<d.ReleaseTimes.Length;i++)d.ReleaseTimes[i]=-1;
        }
        private static bool Alive(Squad squad,int i)
        {return !squad.Members[i].Model.Dead&&squad.Members[i].Part.hitPoints>0;}
        // Allocate each exit from its own seat travel time. One distant seat
        // should not hold EVERY squad at the ramp when guards are already near it.
        private static float Schedule(Batch batch,Squad squad,int member,float earliest,float interval,ref float lastWalkStart)
        {
            var d=squad.Deployment;
            if(Motorbikes.Is(squad.Spec))interval=Mathf.Max(interval,1.4f);
            float travel=d.CabinReadyDuration(member);
            // A distant seat cannot force all passengers to begin their cabin
            // walks on the same frame. Preserve a minimum start-time gap even
            // when a later passenger needs longer to reach the ramp.
            float startGap=DeploymentTempo.Duration(.38f);
            float release=Mathf.Max(earliest,Mathf.Max(Time.time+travel,lastWalkStart+startGap+travel));
            d.ReleaseTimes[member]=release;
            // Do not flag a long queue while the final passengers are still on schedule.
            batch.NextDiagnosticAt=Mathf.Max(batch.NextDiagnosticAt,release+d.ExpectedExitTravelTime(squad,member)+10f);
            lastWalkStart=release-travel;
            return release+interval;
        }
        private static int PickGuard(Squad squad,int side,int exclude=-1)
        {
            if(Motorbikes.Is(squad.Spec))return -1;
            var d=squad.Deployment;int winner=-1;float best=float.MaxValue;
            for(int i=0;i<squad.Members.Length;i++)
            {
                if(i==exclude||!Alive(squad,i)||d.GuardSides!=null&&d.GuardSides[i]!=0)continue;
                var role=squad.Members[i].Role;
                // Prefer a mobile guard. Keep specialists available for depleted teams.
                float rolePenalty=role==Role.Rifle||role==Role.Recon||role==Role.LightMachineGun?0f:
                    role==Role.Mortar||role==Role.Sniper?2000f:1000f;
                float lateral=Vector3.Dot(d.CabinStarts[i]-d.Entry,d.PathRight);
                float score=rolePenalty+d.CabinLength(i)+(role==Role.Mortar?4f:role==Role.Manpads?1f:0f)+(lateral*side<-.10f?.25f:0f);
                if(score<best){best=score;winner=i;}
            }
            return winner;
        }
        internal static KeyValuePair<Squad,int>[] PreparationGuards(Squad squad)
        {
            List<Batch> batches;if(!carriers.TryGetValue(squad.CarrierId,out batches))return new KeyValuePair<Squad,int>[0];
            var batch=batches.FirstOrDefault(b=>b.Id==squad.Deployment.BatchId);if(batch==null)return new KeyValuePair<Squad,int>[0];
            Unit prepCarrier;new PersistentID{Id=squad.CarrierId}.TryGetUnit(out prepCarrier);if(!Transport.HotDrop(prepCarrier as Aircraft))return new KeyValuePair<Squad,int>[0];
            var list=new List<KeyValuePair<Squad,int>>();var active=batch.Squads.Where(s=>Active(s)&&!Motorbikes.Is(s.Spec)).Take(2).ToArray();
            if(active.Length==0)return list.ToArray();
            int left=PickGuard(active[0],-1);if(left>=0)list.Add(new KeyValuePair<Squad,int>(active[0],left));
            if(active.Length>1){int right=PickGuard(active[1],1);if(right>=0)list.Add(new KeyValuePair<Squad,int>(active[1],right));}
            else {int right=PickGuard(active[0],1,left);if(right>=0)list.Add(new KeyValuePair<Squad,int>(active[0],right));}
            return list.ToArray();
        }
        private static void AddGuard(Squad squad,int side,List<KeyValuePair<Squad,int>> order)
        {
            int index=PickGuard(squad,side);
            if(index<0)return;
            squad.Deployment.GuardSides[index]=side;
            order.Add(new KeyValuePair<Squad,int>(squad,index));
        }
        private static void Seal(Batch batch,Aircraft carrier)
        {
            Vector3 entry,exit;
            Vector3 firstStep;if(!DoorRouting.Geometry(carrier,batch.Squads[0].Deployment.Portal,true,out entry,out exit,out firstStep))return;
            foreach(var team in batch.Squads){Vector3 i,o,g;if(!DoorRouting.Geometry(carrier,team.Deployment.Portal,true,out i,out o,out g))return;}
            // Verify the actual, navigable ramp step-off before committing.
            Vector3 step;
            step=firstStep;
            batch.HotDrop=Transport.HotDrop(carrier)&&Dismount.HotPathsSafe(carrier);
            if(Transport.HotDrop(carrier)&&!batch.HotDrop)TransportUI.NoticeFor(carrier,"No room for a hot drop. Troops will use the normal exit.");
            batch.EntryWorld=entry;batch.ExitWorld=exit;batch.StepWorld=step;
            // One native moving-ramp support cache shared by all squads in the
            // aircraft-wide disembark operation.
            var support=RampSurface.For(carrier);
            Vector3 surface;if(support!=null&&support.TryExit(entry,exit,out surface)){exit=surface;batch.ExitWorld=exit;}
            foreach(var s in batch.Squads)s.Deployment.RampSupport=s.Deployment.Portal==0?support:null;
            batch.RampClearance=Dismount.SafeRampLane(carrier);
            batch.Interval=Mathf.Max(.12f,DeploymentTempo.Duration(TransportPolicy.DismountInterval));
            batch.Sealed=true; // Late Register() sees a committed operation.
            batch.SealedAt=Time.time;batch.NextDiagnosticAt=Time.time+10f;
            foreach(var s in batch.Squads){s.Deployment.CommitPrepared(s);Initialize(batch,s);}

            var order=new List<KeyValuePair<Squad,int>>();
            // Exactly two shared guards per aircraft operation, including an
            // operation with 3, 10, or more squads. No repeated guard ceremony.
            if(batch.HotDrop)
            {
            AddGuard(batch.Squads[0],-1,order);
            if(batch.Squads.Count>1)
            {
                for(int j=1;j<batch.Squads.Count;j++)
                {
                    if(PickGuard(batch.Squads[j],1)<0)continue;
                    AddGuard(batch.Squads[j],1,order);break;
                }
            }
            if(order.Count<2)AddGuard(batch.Squads[0],1,order);
            }
            // Keep exactly two guards first. Then interleave squads, using
            // distance to the aft ramp rather than soldier array/role order.
            order.AddRange(batch.Squads.SelectMany(s=>Enumerable.Range(0,s.Members.Length).Where(i=>Alive(s,i)&&s.Deployment.GuardSides[i]==0).Select(i=>new KeyValuePair<Squad,int>(s,i)))
                .OrderBy(p=>p.Key.Deployment.CabinLength(p.Value)).ThenBy(p=>p.Key.Vehicle.persistentID.Id).ThenBy(p=>p.Value));
            foreach(var s in batch.Squads)s.Deployment.PrepareTurns(s);
            float nextExit=Time.time+DeploymentTempo.Duration(.15f);
            float lastWalkStart=Time.time-DeploymentTempo.Duration(.38f);
            var nextByDoor=new Dictionary<int,float>();var walkByDoor=new Dictionary<int,float>();
            for(int ordinal=0;ordinal<order.Count;ordinal++){
                var person=order[ordinal];int portal=person.Key.Deployment.PortalFor(person.Value);float next,walk;
                if(!nextByDoor.TryGetValue(portal,out next)){next=Time.time+DeploymentTempo.Duration(.15f);walk=lastWalkStart;}else walk=walkByDoor[portal];
                nextByDoor[portal]=Schedule(batch,person.Key,person.Value,next,batch.Interval,ref walk);walkByDoor[portal]=walk;
            }
            if(nextByDoor.Count>0){nextExit=nextByDoor.Values.Max();lastWalkStart=walkByDoor.Values.Max();}
            batch.LastWalkStart=lastWalkStart;
            batch.LastRampAt=order.Count==0?Time.time:nextExit-batch.Interval;
            foreach(var s in batch.Squads)Ready(s);
            Plugin.Log.LogInfo("Sealed aircraft-wide ground unload "+batch.Id+", carrier="+carrier.persistentID.Id+
                ", squads="+batch.Squads.Count+", passengers="+order.Count+
                ", shared guards="+batch.Squads.Sum(s=>s.Deployment.GuardSides.Count(side=>side!=0)));
            SquadNet.Dirty=true;
        }
        private static void Ready(Squad squad)
        {
            squad.Deployment.Ready=true;
            squad.Deployment.Started=Time.time-squad.Deployment.DoorDelay;
        }
        private static void AttachLate(Batch batch,Squad squad)
        {
            Initialize(batch,squad);
            var d=squad.Deployment;
            // Late squads use their own cache only once (never per frame).
            Unit carrierUnit;
            if(new PersistentID{Id=squad.CarrierId}.TryGetUnit(out carrierUnit))
                d.RampSupport=d.Portal==0?RampSurface.For(carrierUnit as Aircraft):null;
            // Existing guards remain assigned. Append a fresh path segment to
            // the same physical ramp stream, after a sufficient cabin approach.
            d.PrepareTurns(squad);
            float nextExit=Mathf.Max(batch.LastRampAt+batch.Interval,Time.time);
            int ordinal=0;
            float lastWalkStart=batch.LastWalkStart;
            foreach(int i in Enumerable.Range(0,squad.Members.Length)
                .Where(i=>Alive(squad,i))
                .OrderBy(i=>d.CabinLength(i)).ThenBy(i=>i))
            {
                nextExit=Schedule(batch,squad,i,nextExit,batch.Interval,ref lastWalkStart);
                ordinal++;
            }
            if(ordinal>0)
            {
                batch.LastRampAt=nextExit-batch.Interval;
                batch.LastWalkStart=lastWalkStart;
            }
            Ready(squad);
            Plugin.Log.LogInfo("Appended "+ordinal+" soldiers from squad "+squad.Vehicle.persistentID.Id+
                " to active aircraft-wide unload "+batch.Id+" without restarting guards.");
            SquadNet.Dirty=true;
        }
        private static bool AllOutside(Batch batch)
        {
            return batch.Squads.All(s=>Enumerable.Range(0,s.Members.Length).All(i=>!Alive(s,i)||s.Deployment.Outside(i)));
        }
        private static bool EveryoneAtRegroup(Batch batch)
        {
            foreach(var s in batch.Squads)for(int i=0;i<s.Members.Length;i++)
            {
                if(!Alive(s,i))continue;
                if(s.Deployment.GuardSides[i]!=0)
                {if(!s.Deployment.Covering(i))return false;}
                else if(!s.Deployment.AtRegroup(s,i))return false;
            }
            return true;
        }
        private static int LivingGuards(Batch batch)
        {
            int guards=0;
            foreach(var s in batch.Squads)
                for(int i=0;i<s.Members.Length;i++)
                    if(Alive(s,i)&&s.Deployment.GuardSides[i]!=0)guards++;
            return guards;
        }

        internal static bool Prepare(Squad squad,Aircraft carrier)
        {
            List<Batch> queue;if(!carriers.TryGetValue(squad.CarrierId,out queue))return false;
            // Called once PER DEPLOYING SQUAD PER FRAME. Evaluate the shared
            // aircraft state only once per 0.25s, not N times per frame.
            var batch=queue.FirstOrDefault(b=>b.Id==squad.Deployment.BatchId);
            if(batch==null)return false;
            if(batch.RegroupIssued)return true;
            if(batch.Sealed&&Time.time<batch.NextAssemblyCheck)return true;
            batch.NextAssemblyCheck=Time.time+.25f;
            Prune(queue);
            if(queue.Count==0){carriers.Remove(squad.CarrierId);return false;}
            if(!batch.Squads.Contains(squad))return false;
            if(!batch.Sealed)
            {
                if(carrier==null||!Transport.GroundSafe(carrier))return false;
                if(batch.Squads.Any(s=>Time.time<s.Deployment.Started+s.Deployment.DoorDelay||!s.Deployment.PreparationReady))return false;
                if(batch.Squads.Any(t=>!DoorRouting.Ready(carrier,t.Deployment.Portal)))return false;
                Seal(batch,carrier);
                if(!batch.Sealed)return false;
            }
            if(batch.RegroupIssued)return true;
            if(AllOutside(batch)&&batch.Squads.Any(s=>!s.Deployment.AirframeClear))
            {
                foreach(var s in batch.Squads)s.Deployment.AirframeClear=true;
                SquadNet.Dirty=true;
                if(queue.All(b=>b.Squads.All(s=>s.Deployment.AirframeClear)))
                    TransportUI.NoticeFor(carrier,"Troops clear of the aircraft.");
            }
            // Do not send guards home merely because everybody stepped off the
            // ramp. All non-guards must actually reach their own dispersed rally
            // positions first. This also holds for late-added squads.
            if(AllOutside(batch)&&EveryoneAtRegroup(batch))
            {
                batch.RegroupIssued=true;
                foreach(var s in batch.Squads)if(s.Deployment.RegroupAt<0)s.Deployment.RegroupAt=Time.time;
                SquadNet.Dirty=true;
                int guardCount=LivingGuards(batch);
                Plugin.Log.LogInfo("Aircraft-wide ground unload "+batch.Id+
                    (guardCount>0?$": squads assembled. Releasing {guardCount} remaining guards.":": squads assembled."));
            }
            else if(Time.time>=batch.NextDiagnosticAt)
            {
                // One bounded diagnostic per batch, not one per soldier.
                int waiting=0,guards=0;
                foreach(var s in batch.Squads)for(int i=0;i<s.Members.Length;i++)
                {
                    if(!Alive(s,i))continue;
                    if(s.Deployment.GuardSides[i]!=0)
                    {if(!s.Deployment.Covering(i))guards++;}
                    else if(!s.Deployment.AtRegroup(s,i))waiting++;
                }
                Plugin.Log.LogWarning("Ground unload "+batch.Id+" still awaiting assembly after "+
                    (Time.time-batch.SealedAt).ToString("F1")+"s; soldiers="+waiting+", guards="+guards+
                    ", squads="+batch.Squads.Count+". No teleport or forced premature completion.");
                batch.NextDiagnosticAt=Time.time+12f;
            }
            return true;
        }
    }
}
