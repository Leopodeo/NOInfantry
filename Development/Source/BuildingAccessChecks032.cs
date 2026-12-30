using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class BuildingAccessChecks032
    {
        private static string PathName=>Path.Combine(BepInEx.Paths.GameRootPath,"house032.txt");
        private static void Note(string line)=>File.AppendAllText(PathName,line+"\n");
        private static void Check(bool success,string problem)
        {
            if(!success)throw new InvalidOperationException(problem);
        }

        private static async UniTask Until(Func<bool> done,string reason,float timeout)
        {
            float end=Time.time+timeout;
            while(!done()&&Time.time<end)await UniTask.Yield();
            Check(done(),reason);
        }

        private static void Packet(Squad squad)
        {
            using var ms=new MemoryStream();
            using var bw=new BinaryWriter(ms);
            using var br=new BinaryReader(ms);
            SquadNet.WriteState(bw,SquadState.Capture(squad));
            ms.Position=0;
            var state=SquadNet.ReadState(br);
            Check(ms.Position==ms.Length&&state.ShelterApproachFeet!=null&&state.ShelterSlots!=null&&
                state.ShelterInsideMask==squad.Passage.Mask&&state.ShelterWindows.Mask==0,"Bad passage state");
            for(int i=0;i<state.ShelterApproachFeet.Length;i++)
                Check((state.ShelterApproachFeet[i]-squad.Passage.To[i]).sqrMagnitude<.01f,"Lost approach goal");
        }

        private static async UniTask Cross(Squad s,bool leaving,Collider blocked=null)
        {
            Check(s.Passage!=null&&s.Passage.Leaving==leaving,"Wrong passage direction");
            Packet(s);
            var leg=s.Passage.To;
            var from=s.Passage.From;
            int samples=0;float maxStep=0,minGap=100;
            ushort mask=s.Passage.Mask;
            string pair="";
            Note("Start "+(leaving?"exit":"entry")+" mask="+mask);
            for(int j=0;j<from.Length;j++)
                Note($"  {j} from {from[j]-s.Passage.Center:F2} to {s.Passage.To[j]-s.Passage.Center:F2}");
            var last=(GlobalPosition[])from.Clone();
            var stamp=Time.fixedTime;
            while(s.Passage!=null)
            {
                Check(s.ShelterSlots==null&&s.ShelterWindows==null,"Premature shelter state");
                Check(UrbanShelter.Description(s).StartsWith(leaving?"Leaving":"Entering"),"Missing crossing label");
                await UniTask.Yield(PlayerLoopTiming.LastFixedUpdate);
                float elapsed=Time.fixedTime-stamp;
                if(elapsed<.0001f)continue;
                stamp=Time.fixedTime;
                if(s.Passage!=null&&leg!=s.Passage.To)
                {
                    leg=s.Passage.To;
                    Packet(s);
                    Note("PASS changed exit leg and checked its new packet destinations");
                }
                for(int i=0;i<s.Members.Length;i++)
                {
                    var p=s.MemberMotion[i].GlobalWorld;
                    if(blocked)
                    {
                        var torso=p.ToLocalPosition()+Vector3.up*.92f;
                        Check((blocked.ClosestPoint(torso)-torso).sqrMagnitude>.26f*.26f,
                            $"Member {i} was {Vector3.Distance(blocked.ClosestPoint(torso),torso):F3} m from the obstruction at {blocked.transform.InverseTransformPoint(torso):F2} on sample {samples}");
                    }
                    float step=(p-last[i]).magnitude;
                    maxStep=Mathf.Max(maxStep,step);
                    Check(step<.115f+elapsed*3.1f,$"Jump {i} {step:F2} over {elapsed:F3}s");
                    for(int j=0;j<i;j++)
                    {
                        float gap=ParaFlight.Horizontal(p-last[j]).magnitude;
                        if(gap>=minGap)continue;
                        minGap=gap;
                        pair=$"{i} to {j} at sample {samples}";
                    }
                    last[i]=p;
                }
                samples++;
                Check(samples<1500,"Crossing hung");
            }
            Note($"{(leaving?"Exit":"Entry")} {samples} physics steps, largest displacement {maxStep:F3} m, closest pair {minGap:F3} m ({pair}).");
            Check(samples>5&&minGap>=.39f,"Occupants crossed each other at the threshold");
            if(!leaving&&s.ShelterWindows!=null)
            {
                var assigned=Enumerable.Range(0,s.Members.Length).Where(i=>UrbanShelter.Inside(s,i))
                    .Select(i=>s.ShelterWindows.RoomFor(i)).ToArray();
                Check(assigned.Length==assigned.Distinct().Count(),"Entrance sorting duplicated a room");
                Note("Occupied room assignments "+string.Join(",",assigned));
            }
            Note("PASS physical transition and packet round trip");
        }

        internal static async UniTask Run(FactionHQ hq)
        {
            File.WriteAllText(PathName,"Building transition regression\n");
            int standard=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="STANDARD_SQUAD");
            var street=UrbanShelterChecks716.FindStreet(8);
            var squad=IndirectChecks068.Spawn(standard,street,hq);
            var id=squad.Vehicle.persistentID;
            for(int i=0;i<squad.Members.Length;i++)
            {
                var point=squad.Members[i].Part.transform.position;
                Note($"Starting foot {i} at {point} clear={WalkSurface.Free(point,squad.Vehicle,null)} on same side={WalkSurface.Segment(squad.transform.position,point,squad.Vehicle,null)}");
            }
            await Until(()=>squad.Passage!=null,"No physical entrance",24f);
            var building=squad.Passage.Building;
            var normal=squad.Passage.Windows.Outward;
            var centre=squad.Passage.Center;
            await Cross(squad,false);
            Check(squad.ShelterSlots!=null&&UrbanShelter.TryGetOccupiedSquad(building,out var owner)&&owner==squad,
                "No registered occupants");
            Note("PASS "+UrbanShelter.Description(squad));
            var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.layer=PhysicsLayers.Statics;
            blocker.transform.SetPositionAndRotation(centre.ToLocalPosition()+normal*1.65f,Quaternion.LookRotation(normal));
            blocker.transform.localScale=new Vector3(19,3,2.4f);
            Physics.SyncTransforms();
            var waypoint=(street+normal*14f).ToGlobalPosition();
            Check(GroundMovement.SetDestination(squad,waypoint,true),"Move command rejected");
            await UniTask.Delay(900);
            Check(squad.ExitBlocked&&squad.ShelterSlots!=null&&squad.Passage==null&&
                  squad.ManualDestination&&squad.Destination==waypoint,"Did not wait at the blocked frontage");
            Note("PASS blocked exit retained occupants, original order and "+UrbanShelter.Description(squad));
            blocker.SetActive(false);Physics.SyncTransforms();
            await Until(()=>squad.Passage?.Leaving==true,"No retry after clearance",2.5f);
            await Cross(squad,true);
            Check(!squad.ExitBlocked&&squad.ShelterSlots==null&&!UrbanShelter.TryGetOccupiedSquad(building,out _)
                &&squad.Vehicle.persistentID==id&&squad.ManualDestination&&squad.Destination==waypoint,
                "Lost identity or destination on the way out");
            await Until(()=>squad.WalkingSpeed>.1f,"Waypoint never resumed",3f);
            Note("PASS root resumed the original route after reopening");
            squad.Vehicle.DisableUnit();
            var second=IndirectChecks068.Spawn(standard,street,hq);
            await Until(()=>second.Passage!=null,"Building stayed reserved",24f);
            await UniTask.Delay(360);
            var turn=second.Passage;
            Check(turn!=null&&!turn.Leaving,"No entry to reverse");
            Check(GroundMovement.SetDestination(second,waypoint,true),"Reversal rejected");
            Check(second.Passage?.Leaving==true&&second.ShelterSlots==null,"New order ignored during entrance");
            await Until(()=>second.Passage==null&&second.WalkingSpeed>.1f,"Reversal stalled",5f);
            Check(second.Destination==waypoint&&second.ShelterBuilding==null,"Reversal lost command or leaked reservation");
            Note("PASS interrupted crossing reversed without acquiring indoor protection");
            second.Vehicle.DisableUnit();
            // The alternative must be usable without deleting the obstacle.
            // Keep the original marker and verify the actual swept positions.
            bool otherFace=Environment.GetCommandLineArgs().Contains("--infantry-other-facade");
            var origin=otherFace?WalkerMissionChecks.FindCorner(8):street;
            var third=IndirectChecks068.Spawn(standard,origin,hq);
            await Until(()=>third.Passage!=null,"No entrance for alternate-exit check",24f);
            var arrival=third.Passage;
            var outside=arrival.Windows.Outward;
            var original=arrival.Center;
            int inside=third.Members.Select((m,i)=>(arrival.Mask&(1<<i))!=0).Count(v=>v);
            Check(inside>0,"No occupants on the repeat entry");
            await Cross(third,false);
            // Street-side cover can leave soldiers already outside. Shut only
            // the threshold. A full-size box here would spawn *on* those people,
            // making their starting position fail before anyone takes a step.
            blocker.transform.SetPositionAndRotation(original.ToLocalPosition()+outside*.245f,Quaternion.LookRotation(outside));
            blocker.transform.localScale=new Vector3(otherFace?38:19,3,.24f);
            blocker.SetActive(true);Physics.SyncTransforms();
            var shutter=blocker.GetComponent<Collider>();
            for(int i=0;i<third.Members.Length;i++)
            {
                var chest=third.MemberMotion[i].GlobalWorld.ToLocalPosition()+Vector3.up*.92f;
                Check((shutter.ClosestPoint(chest)-chest).sqrMagnitude>.26f*.26f,
                    $"Bad fixture, shutter intersects member {i} before the order");
            }
            var onward=origin+outside*13f;
            if(!WalkSurface.GroundNear(onward,third.Vehicle,null,.10f,3,3,out var goal)||
                !WalkSurface.Free(goal,third.Vehicle,null))
                throw new Exception("Fixture needs a reachable walk after evacuation");
            var destination=goal.ToGlobalPosition();
            Note($"Evacuation from {origin} to {goal}");
            Check(GroundMovement.SetDestination(third,destination,true),"No order on the blocked street");
            await Until(()=>third.ExitBlocked,"No traffic hold at the blocked entrance",1f);
            Note($"Alternate exit trial with {inside} occupants in {arrival.Building.name} at {original.ToLocalPosition()} facing {outside}");
            await Until(()=>third.Passage?.Leaving==true,"No alternate opening chosen for persistent obstruction",6f);
            await Cross(third,true,blocker.GetComponent<Collider>());
            Check(third.ShelterSlots==null&&third.ShelterBuilding==null&&!third.ExitBlocked&&third.ManualDestination&&
                  third.Destination==destination&&!UrbanShelter.TryGetOccupiedSquad(arrival.Building,out _),
                  "Alternate exit lost its order or reservation");
            await Until(()=>third.WalkingSpeed>.1f,"Did not resume after using another opening",4f);
            Note("PASS different opening used without crossing the obstruction or dropping the route");
            await WalkerMissionChecks.ConfirmEvacuation(third,destination,arrival.Building,shutter);
            Note("PASS entire squad walked away after leaving via the alternate opening");
            third.Vehicle.DisableUnit();
            if(otherFace){UnityEngine.Object.Destroy(blocker);return;}
            blocker.SetActive(false);Physics.SyncTransforms();
            UnityEngine.Object.Destroy(blocker);
            var mapGroup=IndirectChecks068.Spawn(standard,street,hq);
            var under=original-outside*1.35f;
            Check(SquadCommandUI.TryMapGround(under,out var roof),"Native roof unavailable");
            var exit=(street+outside*7f).ToGlobalPosition();
            MapRoutes.Restore(mapGroup,new[]{roof,exit});
            var queued=MapRoutes.Pending(mapGroup);
            Check(queued.Length==2&&queued[0]!=roof&&queued[0]==mapGroup.Destination&&queued[1]==exit&&
                WalkSurface.Free(queued[0].ToLocalPosition(),mapGroup.Vehicle,null),
                $"Building waypoint could not reach a pavement. Roof {roof}, destination {mapGroup.Destination}");
            await Until(()=>MapRoutes.Count(mapGroup)==1&&mapGroup.Destination==exit,
                "The next queued point did not follow the roof order",18f);
            Note($"PASS roof {roof} routed to {queued[0]}, next waypoint retained");
            mapGroup.Vehicle.DisableUnit();
        }
    }
}
