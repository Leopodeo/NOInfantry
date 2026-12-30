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
            if(Environment.GetCommandLineArgs().Contains("--infantry-urban-reactions"))
            {
                ModelAssets.Init();
                var matte=new Material(ModelAssets.Material.shader);
                if(matte.HasProperty("_BaseColor"))matte.SetColor("_BaseColor",new Color(.25f,.289f,.29f));
                if(matte.HasProperty("_Smoothness"))matte.SetFloat("_Smoothness",.07f);
                objectAt.GetComponent<Renderer>().sharedMaterial=matte;
            }
            objectAt.layer=PhysicsLayers.Statics;
            objectAt.transform.position=at;
            objectAt.transform.localScale=size;
            Physics.SyncTransforms();
            return objectAt;
        }

        // Repeat the normal damage to movement path with two separate squads
        // sharing the same cover. Classify destinations by the collider that
        // actually blocks the view, not by a nominal side of the fixture.
        internal static async UniTask SharedBlock(FactionHQ own,FactionHQ other,float y)
        {
            var c=new Vector3(-230,y+.05f,-325);
            int type=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            var truck=Encyclopedia.i.vehicles.Single(d=>d.jsonKey=="Truck2-MRAP");
            var source=GroundTransportChecks.Spawn(truck,c+new Vector3(-170,1.3f,-170),own);
            GroundTransport.SetAuto(source,false);
            var barrier=LowCover(c+new Vector3(-4.3f,.62f,9f),new Vector3(8.5f,1.3f,.88f));
            var shell=WalkerMissionChecks.Wreck(source,c+new Vector3(4.5f,.26f,8.5f),84f);
            var pieces=shell.GetComponentsInChildren<Collider>();
            var hostile=IndirectChecks068.Spawn(type,c+Vector3.forward*95,other);
            var teams=new[]{IndirectChecks068.Spawn(type,c-Vector3.right*5.7f,own),
                            IndirectChecks068.Spawn(type,c+Vector3.right*5.7f,own)};
            try
            {
                Physics.SyncTransforms();
                int wall=0,wreck=0;
                var claims=new System.Collections.Generic.List<Vector3>();
                float nearest=float.MaxValue;
                int[,] fixture=new int[2,teams[0].Members.Length];
                for(int t=0;t<teams.Length;t++)
                {
                    var team=teams[t];
                    team.AutonomousObjectives=true;
                    team.Members[0].Part.TakeDamage(2f,0f,1f,0f,0f,hostile.Vehicle.persistentID);
                    var plan=team.Combat;
                    Check(plan.CoverFeet!=null&&plan.CoverPoses.Any(v=>v!=0),"No occupied post for adjacent squad "+t);
                    for(int i=0;i<plan.CoverPoses.Length;i++)
                    {
                        if(plan.CoverPoses[i]==0)continue;
                        var foot=plan.CoverFeet[i].ToLocalPosition();
                        foreach(var p in claims)nearest=Mathf.Min(nearest,Vector3.Distance(p,foot));
                        claims.Add(foot);
                        var origin=foot+Vector3.up*.90f;
                        var ray=new Ray(origin,hostile.transform.position+Vector3.up-origin);
                        if(pieces.Any(o=>o&&!o.isTrigger&&o.Raycast(ray,out _,3.5f))){fixture[t,i]=2;wreck++;}
                        else if(barrier.GetComponent<Collider>().Raycast(ray,out _,3.5f)){fixture[t,i]=1;wall++;}
                        else throw new InvalidOperationException($"Member {t}/{i} claimed a point without adjacent cover at {foot-c:F2}.");
                    }
                }
                File.AppendAllText(Report,$"Two squads reserved wall={wall}, wreck={wreck}, minimum gap={nearest:F2} m.\n");
                Check(wall>0&&wreck>0&&nearest>=1.249f,"Invalid shared cover assignment.");
                var used=new bool[3];
                var arrived=new bool[teams.Length];
                bool reached=await WaitFor(()=>
                {
                    for(int t=0;t<teams.Length;t++)
                    {
                        var team=teams[t];
                        for(int i=0;i<team.Members.Length;i++)
                        {
                            var m=team.Members[i];
                            if(fixture[t,i]==0||m.CoverPose==null||team.Combat.CoverFeet==null)continue;
                            if((m.Part.transform.position-team.Combat.CoverFeet[i].ToLocalPosition()).sqrMagnitude>.53f*.53f)continue;
                            used[fixture[t,i]]=true;
                            arrived[t]=true;
                        }
                    }
                    return arrived.All(v=>v)&&used[1]&&used[2];
                },9f);
                Check(reached,$"Shared post arrival L={arrived[0]} R={arrived[1]}, wall={used[1]}, wreck={used[2]}.");
                File.AppendAllText(Report,"PASS: both squads moved into separate cover, including the MRAP wreck and the low wall.\n");
            }
            finally
            {
                foreach(var team in teams)team.Vehicle.DisableUnit();
                hostile.Vehicle.DisableUnit();source.DisableUnit();
                UnityEngine.Object.Destroy(shell);UnityEngine.Object.Destroy(barrier);
            }
        }

        internal static async UniTask Run(FactionHQ own,FactionHQ other,float y)
        {
            File.WriteAllText(Report,"Individual game cover, pose and clearance.\n");
            int standard=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="STANDARD_SQUAD");
            var center=new Vector3(150f,y+.05f,0f);
            var mains=Camera.allCameras.Where(c=>c.CompareTag("MainCamera")).ToArray();
            foreach(var c in mains)c.tag="Untagged";
            var observer=new GameObject("Street cover check").AddComponent<Camera>();
            observer.tag="MainCamera";
            observer.transform.position=center+new Vector3(15,4,0);
            observer.transform.LookAt(center+Vector3.forward*9);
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
            var actor=team.Members.First(m=>Mathf.Abs(m.CoverPose?.Lean??0f)>.25f);
            await UniTask.Delay(245);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            var rig=actor.Part.GetComponent<SoldierAppearance>();
            Check(rig!=null&&F.Get<GameObject>(rig,"visual")!=null,"The cover rig was not visible.");
            LookoutChecks.Capture(observer,rig,"urban031-lean.png");
            LookoutChecks.Capture(observer,rig,"urban031-cover.png",true);
            // Remove cover while a soldier is using it. Other members' good
            // posts must be left intact during the recheck.
            int affected=Array.IndexOf(team.Members,actor);
            var old=(GlobalPosition[])feet.Clone();
            var before=(byte[])poses.Clone();
            var removed=(cover.transform.position-actor.Part.transform.position).sqrMagnitude<
                (cover2.transform.position-actor.Part.transform.position).sqrMagnitude?cover:cover2;
            removed.SetActive(false);Physics.SyncTransforms();
            int keeper=Array.FindIndex(Enumerable.Range(0,poses.Length).ToArray(),i=>poses[i]!=0&&i!=affected&&
                !ShotPath.Segment(old[i].ToLocalPosition()+Vector3.up*.90f,hostile.transform.position+Vector3.up,team.Vehicle,hostile.Vehicle));
            Check(await WaitFor(()=>team.Combat.CoverFeet!=null&&
                (poses[affected]==0||(feet[affected]-old[affected]).sqrMagnitude>.08f),3.7f),
                "A walker kept leaning at a removed obstacle");
            if(keeper>=0)Check(feet[keeper]==old[keeper]&&poses[keeper]==before[keeper],"Replanning interrupted another valid post");
            File.AppendAllText(Report,$"PASS: member {affected} gave up vanished cover. Still-valid comparison post {keeper}.\n");
            var order=(center-Vector3.forward*16f).ToGlobalPosition();
            Check(GroundMovement.SetDestination(team,order,true),"The manual route did not apply.");
            Check(await WaitFor(()=>team.Members.All(m=>m.CoverPose==null)&&team.Combat.CoverFeet==null,4f),
                "Leaving cover left the leaned muzzle or collision stance active.");
            File.AppendAllText(Report,"PASS: a manual order clears individual cover and restores normal muzzle and collision transforms.\n");
            UnityEngine.Object.Destroy(cover);
            UnityEngine.Object.Destroy(cover2);
            team.Vehicle.DisableUnit();
            hostile.Vehicle.DisableUnit();
            observer.gameObject.SetActive(false);UnityEngine.Object.Destroy(observer.gameObject);
            foreach(var c in mains)if(c)c.tag="MainCamera";
        }
    }
}
