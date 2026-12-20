using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class SoldierCoverChecks
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath,"cover041.txt");

        private static void Check(bool state,string text)
        {
            if(!state)throw new InvalidOperationException(text);
        }

        private static async UniTask<bool> WaitFor(Func<bool> ready,float seconds)
        {
            float end=Time.realtimeSinceStartup+seconds;
            while(!ready()&&Time.realtimeSinceStartup<end)await UniTask.Yield();
            return ready();
        }

        internal static GameObject LowCover(Vector3 at,Vector3 size)
        {
            var objectAt=GameObject.CreatePrimitive(PrimitiveType.Cube);
            objectAt.name="Isolated low cover fixture";
            objectAt.layer=PhysicsLayers.Statics;
            objectAt.transform.position=at;
            objectAt.transform.localScale=size;
            Physics.SyncTransforms();
            return objectAt;
        }

        internal static async UniTask Run(FactionHQ own,FactionHQ other,float y)
        {
            File.WriteAllText(Report,"Individual game cover, pose and clearance.\n");
            int standard=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="STANDARD_SQUAD");
            var center=new Vector3(150f,y+.05f,0f);
            var team=IndirectChecks068.Spawn(standard,center,own);
            var hostile=IndirectChecks068.Spawn(standard,center+Vector3.forward*95f,other);
            var cover=LowCover(center+new Vector3(0f,.65f,10f),new Vector3(5.5f,1.3f,1.3f));
            var cover2=LowCover(center+new Vector3(6f,.63f,7f),new Vector3(3.1f,1.25f,1.7f));
            cover2.transform.rotation=Quaternion.Euler(0,29f,0);Physics.SyncTransforms();
            team.AutonomousObjectives=true;
            var standing=team.Members.Select(m=>m.Hitbox.height).ToArray();
            var injury=team.Members[0].Part;
            injury.TakeDamage(2f,0f,1f,0f,0f,hostile.Vehicle.persistentID);
            injury.TakeDamage(2f,0f,1f,0f,0f,hostile.Vehicle.persistentID);
            var feet=team.Combat.CoverFeet;
            var poses=team.Combat.CoverPoses;
            Check(feet!=null&&poses.Count(p=>p!=0)>=2,
                "The squad did not reserve multiple individual spots behind the low obstacles.");
            var assigned=feet.Where((_,i)=>poses[i]!=0).ToArray();
            for(int i=0;i<assigned.Length;i++)
                for(int j=i+1;j<assigned.Length;j++)
                    Check(((Vector3)(assigned[i]-assigned[j])).sqrMagnitude>1.2f*1.2f,"Two soldiers claimed the same cover.");
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            using(var reader=new BinaryReader(stream))
            {
                SquadNet.WriteState(writer,SquadState.Capture(team));
                stream.Position=0;
                var copy=SquadNet.ReadState(reader);
                Check(copy.SoldierCoverFeet.SequenceEqual(feet)&&copy.SoldierCoverPoses.SequenceEqual(poses)&&
                    stream.Position==stream.Length,"Position or pose was lost in the multiplayer record.");
            }
            File.AppendAllText(Report,$"PASS: {assigned.Length} soldiers claimed separate physical cover positions, and the snapshot preserved them.\n");

            await UniTask.Delay(100);
            bool arrived=await WaitFor(()=>team.Members.Where((m,i)=>m.CoverPose!=null&&m.Hitbox.height<standing[i]-.20f).Any(),9f);
            Check(arrived,"No member reached its cover or lowered its hitbox.");
            File.AppendAllText(Report,"PASS: soldiers moved to their cover and used a lower collision stance.\n");
            bool leaning=await WaitFor(()=>team.Members.Any(m=>Mathf.Abs(m.CoverPose?.Lean??0f)>.25f),3f);
            Check(leaning,$"No soldier used a checked muzzle peek around the obstacle. Planned stances={string.Join(",",poses)}; " +
                string.Join("; ",team.Members.Select((m,i)=>$"{i} at {m.Part.transform.position:F2}, goal {feet[i].ToLocalPosition():F2}, lean={m.CoverPose?.Lean:F2}")));
            File.AppendAllText(Report,"PASS: a soldier shifted its native weapon around cover after checking the exposed firing lane.\n");
            var order=(center-Vector3.forward*16f).ToGlobalPosition();
            Check(GroundMovement.SetDestination(team,order,true),"The manual route did not apply.");
            Check(await WaitFor(()=>team.Members.All(m=>m.CoverPose==null)&&team.Combat.CoverFeet==null,4f),
                "Leaving cover left the leaned muzzle or collision stance active.");
            File.AppendAllText(Report,"PASS: a manual order clears individual cover and restores normal muzzle and collision transforms.\n");
            UnityEngine.Object.Destroy(cover);
            UnityEngine.Object.Destroy(cover2);
        }
    }
}
