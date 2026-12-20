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

        private static async UniTask Cross(Squad s,bool leaving)
        {
            Check(s.Passage!=null&&s.Passage.Leaving==leaving,"Wrong passage direction");
            Packet(s);
            var from=s.Passage.From;
            int samples=0;float maxStep=0,minGap=100;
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
                for(int i=0;i<s.Members.Length;i++)
                {
                    var p=s.MemberMotion[i].GlobalWorld;
                    float step=(p-last[i]).magnitude;
                    maxStep=Mathf.Max(maxStep,step);
                    Check(step<.115f+elapsed*3.1f,$"Jump {i} {step:F2} over {elapsed:F3}s");
                    for(int j=0;j<i;j++)
                        minGap=Mathf.Min(minGap,ParaFlight.Horizontal(p-last[j]).magnitude);
                    last[i]=p;
                }
                samples++;
                Check(samples<1500,"Crossing hung");
            }
            Note($"{(leaving?"Exit":"Entry")} {samples} physics steps, largest displacement {maxStep:F3} m, closest pair {minGap:F3} m.");
            Check(samples>5&&minGap>=.39f,"Occupants crossed each other at the threshold");
            Note("PASS physical transition and packet round trip");
        }

        internal static async UniTask Run(FactionHQ hq)
        {
            File.WriteAllText(PathName,"Building transition regression\n");
            int standard=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="STANDARD_SQUAD");
            var street=UrbanShelterChecks716.FindStreet(8);
            var squad=IndirectChecks068.Spawn(standard,street,hq);
            var id=squad.Vehicle.persistentID;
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
        }
    }
}
