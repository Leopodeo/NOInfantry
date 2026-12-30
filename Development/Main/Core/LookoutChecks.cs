using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class LookoutChecks
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath,"lookout040.txt");

        private static async UniTask WaitFor(Func<bool> ready,string error,float seconds=8f)
        {
            float end=Time.realtimeSinceStartup+seconds;
            while(!ready()&&Time.realtimeSinceStartup<end)await UniTask.Yield();
            if(!ready())throw new InvalidOperationException(error);
        }

        internal static void Capture(Camera camera,SoldierAppearance observer,string file="urban032-lookout.png",bool fromSide=false)
        {
            var oldPosition=camera.transform.position;
            var oldRotation=camera.transform.rotation;
            var oldFlags=camera.clearFlags;
            var oldColor=camera.backgroundColor;
            var at=observer.transform.position;
            var view=F.Get<GameObject>(observer,"visual").transform;
            camera.transform.position=fromSide?
                at-view.forward*1.4f+view.right*3.6f+Vector3.up*1.8f:
                at+view.forward*3.2f+view.right*1.6f+Vector3.up*1.8f;
            bool gesture=file.StartsWith("urban031-headset",StringComparison.Ordinal);
            if(gesture)camera.transform.position=at+view.forward*(fromSide?1.90f:1.04f)-view.right*(fromSide?.55f:1.32f)+Vector3.up*1.75f;
            camera.transform.LookAt(at+Vector3.up*(gesture?1.31f:1f));
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.27f,.34f,.39f);
            var target=new RenderTexture(1000,700,24);
            var previous=RenderTexture.active;
            var light=new GameObject("Lookout capture light").AddComponent<Light>();
            light.type=LightType.Directional;
            light.intensity=2.2f;
            light.transform.rotation=Quaternion.Euler(38f,40f,0f);
            var floors=UnityEngine.Object.FindObjectsOfType<BoxCollider>().Where(c=>c.name=="Cube"&&c.bounds.size.x>1500f&&
                Mathf.Abs(c.bounds.center.y-at.y)<1f).Select(c=>c.GetComponent<MeshRenderer>()).Where(r=>r!=null&&r.enabled).ToArray();
            foreach(var renderer in floors)if(!renderer.sharedMaterial.HasProperty("_BaseColor"))renderer.enabled=false;
            camera.targetTexture=target;
            camera.Render();
            RenderTexture.active=target;
            var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0f,0f,target.width,target.height),0,0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,file),image.EncodeToPNG());
            RenderTexture.active=previous;
            camera.targetTexture=null;
            camera.transform.SetPositionAndRotation(oldPosition,oldRotation);
            camera.clearFlags=oldFlags;
            camera.backgroundColor=oldColor;
            foreach(var renderer in floors)renderer.enabled=true;
            UnityEngine.Object.Destroy(light.gameObject);
            UnityEngine.Object.Destroy(image);
            UnityEngine.Object.Destroy(target);
        }

        internal static async UniTask Run(FactionHQ own,FactionHQ other,float y)
        {
            File.WriteAllText(Report,"Stationary infantry lookout presentation in the native game.\n");
            foreach(var main in Camera.allCameras.Where(c=>c.CompareTag("MainCamera")))main.tag="Untagged";
            var observer=new GameObject("Lookout pose observer").AddComponent<Camera>();
            observer.tag="MainCamera";
            observer.depth=100;
            var at=new Vector3(75f,y+.05f,0f);
            observer.transform.position=at+new Vector3(9f,5f,14f);
            observer.transform.LookAt(at);
            int standard=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="STANDARD_SQUAD");
            var squad=IndirectChecks068.Spawn(standard,at,own);
            var poses=squad.Members.Select(m=>m.Part.GetComponent<SoldierAppearance>()).ToArray();
            string Clip(SoldierAppearance pose)=>F.Get<string>(pose,"current");
            GameObject Rig(SoldierAppearance pose)=>F.Get<GameObject>(pose,"visual");
            int Sectors()=>poses.Select(p=>Mathf.FloorToInt(Mathf.Repeat(Rig(p).transform.eulerAngles.y,360f)/60f)).Distinct().Count();
            await WaitFor(()=>squad.SettledIdle&&poses.All(p=>Rig(p)!=null)&&
                poses.Any(p=>Clip(p)=="CombatCrouch")&&poses.Any(p=>Clip(p)=="LowReady")&&Sectors()>=4,
                "The visual bundle did not produce both lookout stances with four separate headings.",13f);
            File.AppendAllText(Report,$"PASS: loaded soldier rigs use {Sectors()} headings with both standing and crouched lookout poses.\n");
            // Place an obstruction exactly in the idle view, away from the test actors.
            var origin=at+Vector3.left*28f;
            var blocker=SoldierCoverChecks.LowCover(origin+Vector3.forward*1.1f+Vector3.up,new Vector3(3.2f,2f,.25f));
            var yaw=CityPosture.View(squad,origin,0f,0,true,out float sweep);
            if(Mathf.Abs(yaw)<45f||sweep<.5f)throw new InvalidOperationException("Lookout stared straight into a wall.");
            blocker.SetActive(false);Physics.SyncTransforms();
            if(CityPosture.View(squad,origin,0f,0,false,out _)!=0f)throw new InvalidOperationException("Open heading stayed blocked.");
            var peer=squad.Members[1].Part.transform.position;
            if(CityPosture.Room(squad,0,peer-Vector3.forward,Vector3.forward,0))
                throw new InvalidOperationException("Prone pose passed through a standing neighbour.");
            if(!CityPosture.Room(squad,0,origin,Vector3.forward,0))
                throw new InvalidOperationException("Open prone pose rejected.");
            File.AppendAllText(Report,"PASS: idle view turned clear of a wall. A neighbouring body blocked prone, open space allowed it.\n");
            var firstCrouch=poses.Select(p=>Clip(p)=="CombatCrouch").ToArray();
            await WaitFor(()=>poses.Where((p,i)=>(Clip(p)=="CombatCrouch")!=firstCrouch[i]).Any(),
                "The stationary crouch mix never changed.",11f);
            File.AppendAllText(Report,"PASS: crouch timing is staggered while the squad remains stationary.\n");

            await WaitFor(()=>poses.Any(p=>Rig(p).transform.Find("Lookout binoculars") is Transform item&&item.gameObject.activeSelf),
                "No stationary soldier took out binoculars.",16f);
            var active=poses.Where(p=>Rig(p).transform.Find("Lookout binoculars") is Transform item&&item.gameObject.activeSelf).ToArray();
            File.AppendAllText(Report,"PASS: a stationary observer raised a binocular prop using both hand poses.\n");

            await UniTask.Delay(550);
            Capture(observer,active[0]);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            if(Environment.GetCommandLineArgs().Contains("--infantry-urban-reactions"))
            {
                int tap=-1;
                float until=Time.time+34;
                while(Time.time<until&&tap<0)
                {
                    await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                    for(int i=0;i<poses.Length;i++)if(IdleExchange.Sample(squad,i).Tap>.998f)
                    {
                        var aim=F.Get<WeaponAimPose>(poses[i],"weaponPose");
                        var head=F.Get<Transform>(poses[i],"headBone");
                        var wrist=aim==null?null:F.Get<Transform[]>(aim,"hands")[0];
                        if(!wrist||!head||Vector3.Distance(wrist.position,head.position)>.30f)continue;
                        var off=Rig(poses[i]).transform.InverseTransformDirection(wrist.position-head.position);
                        var face=F.Get<Transform>(aim,"face");
                        if(face)
                        {
                            var error=face.InverseTransformDirection(wrist.position-aim.HeadsetCup);
                            File.AppendAllText(Report,$"Hand relative to left receiver {error:F3} m.\n");
                            if(error.x<-.055f||error.x>-.008f||Mathf.Abs(error.y)>.05f||Mathf.Abs(error.z)>.035f)
                                throw new InvalidOperationException("Headset gesture missed the moving ear cup: "+error.ToString("F3"));
                        }
                        else if(off.x>-.078f||off.y<.03f)continue;
                        tap=i;
                        File.AppendAllText(Report,$"PASS headset pose on member {tap}, hand to head {Vector3.Distance(wrist.position,head.position):F3} m offset {off:F2}.\n");
                        Capture(observer,poses[i],"urban031-headset.png");
                        File.AppendAllText(Report,$"Hand after render={Vector3.Distance(wrist.position,head.position):F3} m clip={Clip(poses[i])}.\n");
                        await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                        if(IdleExchange.Sample(squad,i).Tap>.88f)
                        {
                            Capture(observer,poses[i],"urban031-headset-front.png",true);
                            File.AppendAllText(Report,$"Next hand after render={Vector3.Distance(wrist.position,head.position):F3} m.\n");
                        }
                        break;
                    }
                }
                if(tap<0)throw new InvalidOperationException("No headset gesture reached the head within the observation period.");
                await WaitFor(()=>poses.Any(p=>Rig(p).transform.Find("Lookout binoculars") is Transform item&&item.gameObject.activeSelf),
                    "An idle exchange prevented scanning from resuming.",16f);
                active=poses.Where(p=>Rig(p).transform.Find("Lookout binoculars") is Transform item&&item.gameObject.activeSelf).ToArray();
            }
            var rival=IndirectChecks068.Spawn(standard,at+Vector3.forward*130f,other);
            var fallen=squad.Members.First(m=>m.Part.GetComponent<SoldierAppearance>()==active[0]);
            var before=UnityEngine.Object.FindObjectsOfType<FallenAppearance>().ToHashSet();
            bool leave=Plugin.LeaveBodies.Value;
            try
            {
                Plugin.LeaveBodies.Value=true;
                fallen.Part.TakeDamage(1000f,0f,0f,0f,0f,rival.Vehicle.persistentID);
                var corpse=UnityEngine.Object.FindObjectsOfType<FallenAppearance>().FirstOrDefault(c=>!before.Contains(c));
                var clip=corpse?.GetComponentInChildren<Animation>();
                var prop=corpse?.transform.Find("Lookout binoculars");
                if(!fallen.Model.Dead||clip==null||!clip.enabled||!clip.IsPlaying("Death")||prop==null||prop.gameObject.activeSelf)
                    throw new InvalidOperationException("The casualty cloned a live binocular pose or a paused death animation.");
            }
            finally{Plugin.LeaveBodies.Value=leave;}
            File.AppendAllText(Report,"PASS: an observer killed mid-scan drops the binocular pose and plays the death clip.\n");
            squad.Members.First(m=>m.Part.hitPoints>0).Part.TakeDamage(2f,0f,1f,0f,0f,rival.Vehicle.persistentID);
            await WaitFor(()=>squad.Combat.UnderFire&&poses.Where(p=>p!=active[0]&&Clip(p)=="CombatCrouch")
                .All(p=>Mathf.Abs(Mathf.DeltaAngle(Rig(p).transform.eulerAngles.y,p.transform.eulerAngles.y))<22f),
                "An idle lookout direction stayed active during combat.");
            File.AppendAllText(Report,"PASS: incoming fire releases the lookout yaw for combat poses.\n");
            await WaitFor(()=>active.All(p=>!p||!Rig(p)||!Rig(p).transform.Find("Lookout binoculars")||
                !Rig(p).transform.Find("Lookout binoculars").gameObject.activeSelf),
                "An observer kept binoculars raised after taking fire.");

            if(!GroundMovement.SetDestination(squad,(at+Vector3.right*25f).ToGlobalPosition(),true))
                throw new InvalidOperationException("The movement regression order was refused.");
            await WaitFor(()=>squad.HasDestination&&poses.Any(p=>Clip(p)=="Walk"||Clip(p)=="Run"),
                "Stationary lookout did not yield to walking.");
            File.AppendAllText(Report,"PASS: a manual ground order leaves the lookout poses and plays the moving rig.\n");
            UnityEngine.Object.Destroy(observer.gameObject);
        }
    }
}
