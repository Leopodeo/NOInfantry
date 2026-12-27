using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Limited to the isolated, explicitly opted-in native host checks. No test
    // hooks, camera changes or audio capture are run in a normal client.
    internal static class PresentationChecks031
    {
        private static string PathTo(string file)=>Path.Combine(BepInEx.Paths.GameRootPath,file);
        private static void Note(string line)
        {
            File.AppendAllText(PathTo("presentation031.txt"),line+"\n");
            Plugin.Log.LogInfo("PRESENTATION "+line);
        }
        private static void Verify(bool value,string label)
        {
            if(!value)throw new InvalidOperationException(label);
        }
        internal static bool recording;
        private static bool Quiet()=>false;
        internal static void SilenceMusic(Harmony patches)
        {
            if(Environment.GetEnvironmentVariable("NO_INFANTRY_SELFTEST")!="1"||
               !Environment.GetCommandLineArgs().Contains("--infantry-record031"))return;
            foreach(string name in new[]{"Play","PlayMenuMusic","PlayMusic","CrossFadeMusic"})
                patches.Patch(AccessTools.Method(typeof(MusicManager),name),
                    prefix:new HarmonyMethod(typeof(PresentationChecks031),nameof(Quiet)));
            AudioListener.pause=true;
            Plugin.Log.LogInfo("Music muted, waiting for offline render.");
        }
        private static void Sample(GameObject model,string clip,float t)
        {
            var a=model.GetComponentInChildren<Animation>();
            a.cullingType=AnimationCullingType.AlwaysAnimate;
            a.Stop(); a.Play(clip);
            a[clip].speed=0;a[clip].normalizedTime=t;a.Sample();
        }
        private static void Image(string file,Vector3 focus,Vector3 offset,float degrees)
        {
            EquipmentChecks088.Capture("presentation031-"+file+".png",focus,offset,degrees);
        }
        // A contact transform can be exact while the fingers and jacket are deformed.
        // Measure the actual baked surface in addition to the hand markers.
        private static void Cloth(GameObject view,string name)
        {
            var body=view.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(t=>t.name=="Ibis animated native body");
            if(body==null || !IbisHeadAssets.TryGetSeatedBody(out var source,out _))return;
            var t=view.transform;
            var rig=body.bones;
            var weights=body.sharedMesh.boneWeights;
            var posed=new Mesh();body.BakeMesh(posed);
            var vertices=posed.vertices;
            var donor=source.vertices;
            var original=UniformCut.SourceIndex?.Select(j=>donor[j]).ToArray()??donor;
            var indices=posed.triangles;
            var sizes=new List<float>[rig.Length];
            for(int i=0;i<rig.Length;i++)sizes[i]=new List<float>();
            for(int i=0;i<indices.Length;i++)
            {
                int a=indices[i],b=indices[i%3==2?i-2:i+1];
                if(a>=original.Length||b>=original.Length)continue; // added seam triangle
                float length=Vector3.Distance(original[a],original[b]);
                if(length>.025f)sizes[weights[a].boneIndex0].Add(Vector3.Distance(vertices[a],vertices[b])/length);
            }
            UnityEngine.Object.Destroy(posed);
            for(int i=0;i<rig.Length;i++)
            {
                var set=sizes[i];if(set.Count==0)continue;set.Sort();
                Note($"{name} {rig[i].name} min/5/median/95/max {set.First():F2} {set[set.Count/20]:F2} {set[set.Count/2]:F2} {set[set.Count*19/20]:F2} {set.Last():F2} bad {set.Count(f=>f<.47f||f>1.82f)}/{set.Count}");
            }
            var uniform=view.GetComponentsInChildren<SkinnedMeshRenderer>().SingleOrDefault(x=>x.name=="Ibis fitted equipment");
            if(uniform!=null)
            {
                var baked=new Mesh();uniform.BakeMesh(baked);
                var dressed=baked.vertices;var baseline=uniform.sharedMesh.vertices;var panel=uniform.sharedMesh.triangles;
                float worst=0, peak=0;int checkedEdges=0;
                // FBX vertices are stored in source units. Unity bakes them
                // in scene units. Derive the conversion from the bind pose.
                var boneList=uniform.bones;
                var bind=uniform.sharedMesh.bindposes;
                int thigh=Array.FindIndex(boneList,x=>x!=null&&x.name=="RigTrim_Thigh_L");
                int knee=Array.FindIndex(boneList,x=>x!=null&&x.name=="RigTrim_Shin_L");
                float scale=Vector3.Distance(boneList[thigh].position,boneList[knee].position)/
                    Vector3.Distance(bind[thigh].inverse.MultiplyPoint3x4(Vector3.zero),bind[knee].inverse.MultiplyPoint3x4(Vector3.zero));
                for(int j=0;j<panel.Length;j++)
                {
                    int a=panel[j],b=panel[j%3==2?j-2:j+1];
                    float baseLength=scale*Vector3.Distance(baseline[a],baseline[b]);
                    if(baseLength<.006f)continue;
                    float dist=Vector3.Distance(dressed[a],dressed[b]);
                    worst=Mathf.Max(worst,Mathf.Abs(1f-dist/baseLength));
                    peak=Mathf.Max(peak,dist);checkedEdges++;
                }
                Verify(checkedEdges>12000,"Missing in-scale garment measurements");
                Note($"{name} articulated garment {checkedEdges} edges; max strain {worst:P2}, longest {peak:F3}, bounds {baked.bounds}");
                UnityEngine.Object.Destroy(baked);
            }
            if(name!="Aim")return;
            var all=view.GetComponentsInChildren<Transform>();
            foreach(var x in all.Where(v=>new[]{"ShoulderPocket","Grip_L","Grip_R","Arm_L","Arm_R","Forearm_L","Forearm_R","Head","Spine","ButtStock","MuzzleVisual"}.Contains(v.name)))
                Note($"{x.name} in visual {t.InverseTransformPoint(x.position):F3}");
        }

        private static async UniTask Review(Member member,Transform root,int i)
        {
            var stage=new GameObject("Role view "+member.Role);
            stage.transform.SetParent(root,false);
            stage.transform.localPosition=new Vector3(i*8f,0,0);
            var view=SoldierAppearance.CreateVisual(member.Role,stage.transform);
            Verify(view!=null,"missing visual for "+member.Role);
            var rig=view.GetComponentsInChildren<Transform>();
            Transform Bone(string name)=>rig.First(t=>t.name==name);
            var weapon=new WeaponAimPose(view,member);
            var native=F.Get<Transform[]>(member.Weapon,"muzzles")[0];
            if(i==0)
            {
                view.SetActive(false);
                var demo=SoldierAppearance.CreateVisual(Role.Rifle,stage.transform);
                Motorbikes.Preview(demo);
                var frame=demo.transform;
                var pivot=frame.position;
                await UniTask.NextFrame();
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                Image("bike",pivot+Vector3.up*.83f,new Vector3(2.06f,.42f,1.60f),47);
                Image("bike-side",pivot+Vector3.up*.83f,new Vector3(-2.39f,.39f,-1.05f),47);
                var all=demo.GetComponentsInChildren<Transform>();
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var joint=all.First(t=>t.name==(sign<0?"Palm_L":"Palm_R"));
                    var shoe=all.First(t=>t.name==(sign<0?"Foot_L":"Foot_R"));
                    float gap=(frame.InverseTransformPoint(joint.position)-new Vector3(sign*.322f,1.065f,.491f)).magnitude;
                    float peg=(frame.InverseTransformPoint(shoe.position)-new Vector3(sign*.204f,.451f,-.165f)).magnitude;
                    Note($"Rider {sign} hand {gap:F3} ankle {peg:F3}");
                    Verify(gap<.012f&&peg<.012f,"rider did not connect with bike");
                }
                demo.SetActive(false);UnityEngine.Object.Destroy(demo);view.SetActive(true);
            }
            var forward=native.forward;
            var at=native.position;
            stage.transform.rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(forward,Vector3.up).normalized);
            var center=stage.transform.position;
            var right=stage.transform.right;
            var front=stage.transform.forward;
            var up=Vector3.up;
            await UniTask.NextFrame(PlayerLoopTiming.LastPreLateUpdate);
            if(Environment.GetCommandLineArgs().Contains("--infantry-grips031"))
            {
                var arm=Bone("Arm_L");var elbow=Bone("Forearm_L");
                var lh=Bone("Palm_L");var rh=Bone("Palm_R");
                var rail=Bone("Grip_L");var trigger=Bone("Grip_R");
                float upper=(elbow.position-arm.position).magnitude,lower=(lh.position-elbow.position).magnitude;
                foreach(string action in new[]{"Walk","Run","Dismount","Board","ClimbIn","StepOut","Sit","StandUp","SeatDown","Idle","Crouch","CombatCrouch","Aim","TurnLeft","TurnRight","Land","Prone"})
                {
                    float reach=0,centerGap=0,primaryGap=0,strain=0;
                    for(int t=0;t<=18;t++)
                    {
                        Sample(view,action,t/18f);
                        bool cargo=action=="Board"||action=="Dismount"||action=="ClimbIn"||action=="StepOut"||action=="StandUp"||action=="SeatDown"||action=="Sit"||action=="Land";
                        if(cargo)weapon.Carry(action);
                        else weapon.Apply(action=="Aim"||action=="Prone"||action=="CombatCrouch",false,false,false,false,0,false,action=="Run"?4:action=="Walk"?1.5f:0,0);
                        centerGap=Mathf.Max(centerGap,(lh.position-rail.position).magnitude);
                        primaryGap=Mathf.Max(primaryGap,(rh.position-trigger.position).magnitude);
                        reach=Mathf.Max(reach,(arm.position-rail.position).magnitude-upper-lower);
                        strain=Mathf.Max(strain,Mathf.Abs((lh.position-elbow.position).magnitude-lower));
                    }
                    Verify(centerGap<.008f&&primaryGap<.008f&&strain<.003f,
                        member.Role+" "+action+" arm length or grip error.");
                    Note($"GRIP {member.Role} {action} L={centerGap:F4} R={primaryGap:F4} over={reach:F4} stretch={strain:F4}");
                }
            }
            Sample(view,"Aim",.36f);
            weapon.Apply(true,false,false,false,false,0,false,0,0);
            Verify(forward==native.forward&&at==native.position,"native aim changed");
            float angle=Vector3.Angle((Bone("MuzzleVisual").position-Bone("BoreRear").position),forward);
            float left=Vector3.Distance(Bone("Palm_L").position,Bone("Grip_L").position);
            float rightGap=Vector3.Distance(Bone("Palm_R").position,Bone("Grip_R").position);
            float stock=Vector3.Distance(Bone("ShoulderPocket").position,Bone("ButtStock").position);
            Note($"{member.Role} equipped, bore error {angle:F2} degrees, grip gaps L={left:F3} R={rightGap:F3}, butt gap={stock:F3} m");
            Verify(angle<1&&stock<.017f,"off-axis stock or muzzle");
            if(Plugin.IbisBodyModels.Value)
            {
                var detail=view.GetComponentsInChildren<SkinnedMeshRenderer>().SingleOrDefault(s=>s.name=="Ibis fitted equipment");
                Verify(detail!=null&&detail.sharedMesh.vertexCount>500,"missing fitted equipment");
            }
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            Verify(Vector3.Distance(Bone("ButtStock").position,Bone("ShoulderPocket").position)<.025f,"late pose was overwritten");
            Image("shoulder-"+member.Role,center+up*1.17f+front*.21f,right*1.71f+front*.35f+up*.16f,39);
            if(member.Role==Role.Rifle)
            {
                Cloth(view,"Aim");
                Image("sight",center+up*1.345f+front*.29f,-right*.97f+front*.5f+up*.138f,37);
                await UniTask.NextFrame(PlayerLoopTiming.LastPreLateUpdate);
                Sample(view,"Reload",.47f);
                weapon.Apply(false,false,true,false,false,0,false,0,.47f);
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                Cloth(view,"Reload");
                Image("magazine",center+up*1.205f+front*.15f,-right*1.32f+front*1.3f+up*.48f,37);
                if(Environment.GetCommandLineArgs().Contains("--infantry-tailor031"))
                {
                    foreach(var state in new[]{"Walk","Run","Sit","StandUp","SeatDown","ClimbIn","StepOut","Dismount","Board","TurnLeft","TurnRight","Freefall","Parachute","BraceLand","Land","FastRope","Crouch","CombatCrouch","Aim","GoProne","Prone","ProneDeath","Death"})
                    {
                        await UniTask.NextFrame(PlayerLoopTiming.LastPreLateUpdate);
                        Verify(view.GetComponentInChildren<Animation>()[state]!=null,"Missing clip "+state);
                        Sample(view,state,state.EndsWith("Death")?.96f:state=="GoProne"?.52f:.31f);
                        if(state=="Prone"||state=="Walk"||state=="Run"||state=="Crouch"||state=="CombatCrouch"||state=="Aim")
                            weapon.Apply(state=="Prone"||state=="Aim"||state=="CombatCrouch",false,false,false,false,0,false,state=="Run"?4:state=="Walk"?1.5f:0,0);
                        else if(state=="GoProne")weapon.Apply(true,false,false,false,false,0,false,0,0,true);
                        else weapon.Carry(state);
                        await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                        if(state!="Aim")Cloth(view,state);
                        bool low=state.EndsWith("Death")||state=="GoProne"||state=="Prone";
                        Image("fit-"+state,center+up*(low?.39f:state=="FastRope"?1.09f:.86f),low?right*2.7f+front*.50f+up*.62f:
                            front*2.52f+right*(state=="Walk"?-1.6f:.75f)+up*.52f,43);
                    }
                }
            }
            if(member.Secondary!=null&&member.Secondary is not DemolitionWeapon)
            {
                await UniTask.NextFrame(PlayerLoopTiming.LastPreLateUpdate);
                Sample(view,"Aim",.1f);
                weapon.Apply(false,true,false,false,true,0,true,0,0);
                var spare=view.GetComponentsInChildren<Transform>().Where(x=>x.name=="Grip_L"||x.name=="Grip_R").Except(rig).ToArray();
                foreach(var grip in spare)
                {
                    var gap=Vector3.Distance(Bone(grip.name.Replace("Grip","Palm")).position,grip.position);
                    Note(member.Role+" launcher "+grip.name+" hand gap "+gap.ToString("F3"));
                }
                Note(member.Role+" primary sling gap "+Vector3.Distance(Bone("ButtStock").position,Bone("Sling").position));
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                Verify(Vector3.Distance(Bone("ButtStock").position,Bone("Sling").position)<.025f,"late sling was overwritten");
                Image("launcher-"+member.Role,center+up*1.19f,right*1.93f+front*.72f+up*.4f,45);
            }
            UnityEngine.Object.Destroy(stage);
        }

        private static void Airframes(Vector3 center)
        {
            var stand=new GameObject("Airframe stage").transform;
            stand.position=center;
            var drone=new DronePresentation(101,stand,true);
            Verify(drone.Cruising,"deployed preview wings");
            Image("recon",center+Vector3.up*.020f,new Vector3(1.28f,1.00f,1.35f),49);
            Image("recon-nose",center+Vector3.forward*.175f,new Vector3(-1.07f,-.45f,.99f),48);
            drone.Root.gameObject.SetActive(false);
            var box=GrasshopperModel.Create(stand);
            Image("supply-stowed",center,new Vector3(2.31f,.83f,1.81f),41);
            box.Airborne(3,10,1,Vector3.forward);
            Image("supply",center,new Vector3(2.58f,2.1f,2.46f),47);
            Image("supply-tail",center,new Vector3(1.64f,.69f,-1.34f),52);
            box.Airborne(6,4,1,Vector3.forward);
            Image("supply-chute",center+Vector3.up*1.85f,new Vector3(3.84f,1.52f,-4.58f),51);
            Verify(!stand.GetComponentsInChildren<Collider>(true).Any(),"display meshes must not add physics");
            UnityEngine.Object.Destroy(stand.gameObject);
            Note("PASS previewed drone, glider and recovery canopy without new colliders");
        }

        private static async UniTask Portable(FactionHQ own,float y)
        {
            var cameras=Camera.allCameras.Where(c=>c.CompareTag("MainCamera")).ToArray();
            foreach(var c in cameras)c.tag="Untagged";
            var observer=new GameObject("Portable operator viewer").AddComponent<Camera>();
            observer.tag="MainCamera";observer.depth=-100;observer.cullingMask=0;
            var oldBudget=Plugin.OffscreenAnimationBudget.Value;
            var weapons=new[]{"GROUND_MORTAR","CANNON120","PARA_AA"};
            int count=0;float biggest=0;
            try
            {
                Plugin.OffscreenAnimationBudget.Value=false;
                foreach(string key in weapons)
                {
                    var position=new Vector3(30+count*17,y+.09f,80);
                    observer.transform.position=position+new Vector3(4,3,7);
                    observer.transform.LookAt(position);
                    var team=IndirectChecks068.Spawn(Array.FindIndex(Catalog.Specs,s=>s.Key==key),position,own);
                    NavigationPolicy.Hold(team);
                    var op=team.Members.First(m=>m.Role==Role.Mortar||AirDefense.HasCannon(team.Spec,m.Role));
                    var part=op.Part.transform;
                    team.SetDugIn(true);
                    await UniTask.Delay(1650);
                    await UniTask.NextFrame(PlayerLoopTiming.LastPostLateUpdate);
                    var sight=part.Find("Portable sight and grips");
                    var model=part.Find("Blueprinter soldier visual");
                    Note($"{key} deployed {team.DugIn} speed {team.WalkingSpeed:F3} visual {model!=null} controls {sight!=null}");
                    Verify(sight!=null&&sight.gameObject.activeInHierarchy&&model!=null,key+" missing controls");
                    var bones=model.GetComponentsInChildren<Transform>();
                    for(int i=0;i<2;i++)
                    {
                        var palm=bones.Single(b=>b.name==(i==0?"Palm_L":"Palm_R"));
                        var arm=bones.Single(b=>b.name==(i==0?"Arm_L":"Arm_R"));
                        float gap=Vector3.Distance(palm.position,PortableControls.Contact(sight,i));
                        Note($"{key} hand{i} {gap:F4}, shoulder {sight.InverseTransformPoint(arm.position):F3} body {sight.InverseTransformPoint(model.position):F3}");
                        biggest=Mathf.Max(biggest,gap);count++;
                    }
                    if(key=="PARA_AA")
                    {
                        var baseFrame=part.Find("Airborne field carriage");
                        Verify(baseFrame!=null&&baseFrame.gameObject.activeInHierarchy&&
                            baseFrame.GetComponentInChildren<Collider>()==null&&
                            baseFrame.GetComponentsInChildren<MeshRenderer>().Length==3,"missing wheels or colliding 23 mm base");
                        for(int i=0;i<2;i++)
                        {
                            var boot=bones.Single(b=>b.name==(i==0?"Foot_L":"Foot_R"));
                            var pedal=sight.TransformPoint(new Vector3(i==0?-.139f:.139f,.224f,.28f));
                            float offset=Vector3.Distance(boot.position,pedal);
                            Note($"{key} boot{i} {offset:F4}");
                            Verify(offset<.012f,"missed 23 mm footplate");
                        }
                        Image("section-complete-AA",sight.position+Vector3.up*.83f+sight.forward*1.35f,
                            sight.rotation*new Vector3(-3.2f,1.3f,-3.3f),41);
                    }
                    var at=sight.position+Vector3.up*.83f+sight.forward*.44f;
                    Image("section-"+key,at,sight.rotation*new Vector3(-2.8f,1.04f,1.79f),40);
                    Image("section-"+key+"-rear",at,sight.rotation*new Vector3(-1.82f,.83f,-1.23f),45);
                    for(int i=0;i<2;i++)
                    {
                        var palm=bones.Single(b=>b.name==(i==0?"Palm_L":"Palm_R"));
                        float rendered=Vector3.Distance(palm.position,PortableControls.Contact(sight,i));
                        biggest=Mathf.Max(biggest,rendered);
                        Note($"{key} hand{i} after render {rendered:F4}");
                    }
                    // A stationary HOLD squad immediately digs in again. Give a
                    // real movement order to exercise the actual teardown path.
                    Verify(GroundMovement.SetDestination(team,(team.transform.position+Vector3.forward*24f).ToGlobalPosition(),true),key+" command failed");
                    await UniTask.Delay(280);
                    await UniTask.NextFrame(PlayerLoopTiming.LastPostLateUpdate);
                    Verify(!sight.gameObject.activeSelf,key+" remained deployed");
                    Note(key+" stows OK");
                }
            }
            finally
            {
                Plugin.OffscreenAnimationBudget.Value=oldBudget;
                observer.tag="Untagged";UnityEngine.Object.Destroy(observer.gameObject);
                foreach(var c in cameras)if(c!=null)c.tag="MainCamera";
            }
            Verify(count==6&&biggest<.008f,"portable hand contact "+biggest);
            Note($"PASS {count} portable grip points, worst error {biggest:F4}m.");
        }

        private static async UniTask Stations(FactionHQ own,float y)
        {
            var mounts=new FieldWeapon[4];
            var squads=new Squad[4];
            int crew=Array.FindIndex(Catalog.Specs,s=>s.Key=="CREWMEN");
            for(int i=0;i<4;i++)
            {
                var place=new Vector3(80+i*35,y+.08f,140);
                squads[i]=IndirectChecks068.Spawn(crew,place+Vector3.back*7f,own);
                squads[i].HoldFire=false;
                mounts[i]=FieldEmplacements.Spawn(i,own,place,Quaternion.identity);
            }
            await UniTask.Delay(500);
            for(int i=0;i<4;i++)Note($"Field piece {i} {mounts[i].Assign(squads[i])}");
            float end=Time.time+21;
            while(Time.time<end&&!mounts.All(f=>f!=null&&f.CanFire))await UniTask.Yield();
            await UniTask.Delay(1300);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            int contacts=0;float biggest=0;
            foreach(var gun in mounts)
            {
                var at=gun.transform.position;
                int i=gun.Kind;
                Note($"Gun {i} ready {gun.ReadyCrew}/{gun.RequiredCrew}, view {gun.StationView!=null}");
                foreach(var op in FieldOperators.Operators(gun))
                {
                    var model=op.Member.Part.transform.Find("Blueprinter soldier visual");
                    if(model==null || gun.StationView==null)continue;
                    var bones=model.GetComponentsInChildren<Transform>();
                    for(int h=0;h<2;h++)
                    {
                        var palm=bones.Single(b=>b.name==(h==0?"Palm_L":"Palm_R"));
                        var target=gun.StationView.Handle(op.Slot,h);
                        float gap=Vector3.Distance(palm.position,target);
                        if(h==0)
                        {
                            var frame=gun.StationView.Station(op.Slot);
                            var arm=bones.Single(b=>b.name=="Arm_L");
                            var pos=frame.InverseTransformPoint(palm.position);
                            var origin=frame.InverseTransformPoint(arm.position);
                            Note($"Local contact {i}.{op.Slot} {pos:F3} elbow parent {origin:F3} body {frame.InverseTransformPoint(model.position):F3} yaw {Quaternion.Angle(frame.rotation,model.rotation):F3}");
                        }
                        contacts++;biggest=Mathf.Max(biggest,gap);
                        Note($"Station {i}.{op.Slot} hand{h} {gap:F3} working {op.WorkingPose:F2}");
                    }
                }
            }
            // Measure every animated skeleton before any diagnostic camera
            // renders. A second camera can advance Unity's visibility pass.
            foreach(var gun in mounts)
            {
                await UniTask.NextFrame(PlayerLoopTiming.LastPostLateUpdate);
                int i=gun.Kind;
                var at=gun.transform.position;
                Image("gun-"+i,at+Vector3.up*.83f,i==3?new Vector3(5.35f,2.1f,3.7f):new Vector3(3.75f,1.77f,2.76f),i==3?44:42);
                Image("station-"+i,at+Vector3.up*.85f+(i==3?Vector3.back*.75f:Vector3.zero),
                    i==3?new Vector3(-3.3f,2.05f,-4.21f):new Vector3(3.78f,1.6f,-3.15f),41);
            }
            Note($"Field station contacts {contacts} maximum gap {biggest:F3}");
            Verify(contacts==16&&biggest<.034f&&mounts.All(f=>f.CanFire),"Field handles or readiness");
            foreach(var gun in mounts)gun.ReleaseCrew();
            await UniTask.Delay(400);
            Note("Released four field crews");
        }

        private static void Dump(List<float> pcm,int rate,int channels)
        {
            if(pcm.Count==0)return;
            using var file=new BinaryWriter(File.Create(PathTo("audio031-mix.wav")));
            int bytes=pcm.Count*2;
            file.Write(0x46464952);file.Write(bytes+36);file.Write(0x45564157);file.Write(0x20746d66);file.Write(16);
            file.Write((short)1);file.Write((short)channels);file.Write(rate);file.Write(rate*channels*2);
            file.Write((short)(2*channels));file.Write((short)16);file.Write(0x61746164);file.Write(bytes);
            float peak=0;double sum=0;
            foreach(float v in pcm)
            {
                peak=Math.Max(peak,Math.Abs(v));sum+=v*v;
                file.Write((short)Math.Round(Mathf.Clamp(v,-1,1)*32766));
            }
            Note($"Offline audio {rate} Hz, {channels} channels, peak {peak:F5}, RMS {Math.Sqrt(sum/pcm.Count):F5}");
        }

        private static async UniTask Mix()
        {
            var listener=UnityEngine.Object.FindObjectOfType<AudioListener>();
            var cam=Camera.main;
            if(listener==null||cam==null){Note("No game listener");return;}
            // The native camera also owns several AudioSources. Attaching a filter
            // there can record one arbitrary source instead of the listener mix.
            // Only the explicit presentation test uses this silent listener.
            var monitor=new GameObject("Infantry mix test listener");
            monitor.transform.SetParent(listener.transform,false);
            var active=UnityEngine.Object.FindObjectsOfType<AudioSource>().Where(v=>v!=null&&!v.mute).ToArray();
            bool previousPause=AudioListener.pause;
            var previousVolume=AudioListener.volume;
            int rate=AudioSettings.outputSampleRate;
            float started=Time.realtimeSinceStartup;
            try
            {
                AudioListener.pause=true;
                foreach(var src in active)if(src!=null)src.mute=true;
                listener.enabled=false;
                var tap=monitor.AddComponent<AudioListener>();
                var sink=monitor.AddComponent<MixProbe031>();
                SourceProbe031.Peak=0;
                SourceProbe031.Frame=sink;
                Note($"Engine sample rate {rate} Hz, speaker={AudioSettings.speakerMode}");
                while(sink.Count==0&&Time.realtimeSinceStartup-started<2f)await UniTask.NextFrame();
                Verify(sink.Count>0&&sink.Channels>0,"No in-process audio callback");
                // Only the isolated virtual listener receives this gain.
                // Its terminal callback discards the complete hardware output.
                AudioListener.volume=1f;
                Note($"Gain {AudioListener.volume}, listener enabled {tap.isActiveAndEnabled}, paused {AudioListener.pause}, camera mode {CameraStateManager.cameraMode}");
                AudioListener.pause=false;
                recording=true;
                int position=sink.Count;
                for(int frame=0;frame<888;frame++)
                {
                    int threshold=position+frame*rate*sink.Channels/60;
                    while(sink.Count<threshold&&Time.realtimeSinceStartup-started<23f)await UniTask.NextFrame();
                    if(Time.realtimeSinceStartup-started>=23f)break;
                    if(frame==4||frame==63||frame==421)
                    {
                        foreach(var voiceTap in UnityEngine.Object.FindObjectsOfType<SourceProbe031>())
                        {
                            var v=voiceTap.GetComponent<AudioSource>();
                            if(v==null||v.clip==null)continue;
                            var pcmTest=new float[(int)Mathf.Min(v.clip.samples,48000)];
                            bool ok=v.clip.GetData(pcmTest,0);
                            var live=new float[512];v.GetOutputData(live,0);
                            Note($"Audio {v.clip.name} at {v.timeSamples} gain {v.volume}, plays {v.isPlaying}, virtual {v.isVirtual}, clip {ok} peak {pcmTest.Max()}, raw {live.Max()}, head {Vector3.Distance(tap.transform.position,voiceTap.transform.position)} m, muted {v.mute}.");
                        }
                    }
                    var start=listener.transform.position;
                    Vector3 p=start+cam.transform.forward*2.7f+cam.transform.right*.79f;
                    if(frame<180&&frame%20==0)
                        FieldAudio.Play(frame<60?Recording.Turf:frame<120?Recording.Gravel:Recording.Deck,p,FieldAudio.Bus.Foot,.32f,35);
                    if(frame==185||frame==244)FieldAudio.Play(frame==185?Recording.HatchOpen:Recording.HatchClose,p,FieldAudio.Bus.Hardware,.56f,66f);
                    if(frame==312||frame==345||frame==372)FieldAudio.Play(frame==312?Recording.MagOut:frame==345?Recording.MagIn:Recording.Bolt,p,FieldAudio.Bus.Hardware,.30f,26);
                    if(frame==416||frame==442)FieldAudio.Report(Recording.Rifle,p);
                    if(frame>=520&&frame<=561&&frame%7==0)FieldAudio.Report(Recording.MachineGun,p);
                    if(frame==671)FieldAudio.Report(Recording.FieldGun,start+cam.transform.forward*24f);
                }
                recording=false;
                AudioListener.pause=true;
                Note($"Voice events {FieldAudio.Emitted}, reports {FieldAudio.Reports}, tails {FieldAudio.Reflections}, input peak {SourceProbe031.Peak}");
                var pcm=new ArraySegment<float>(sink.Pcm,0,sink.Count);
                bool rawMaster=pcm.Any(v=>Math.Abs(v)>.0001f);
                Note(rawMaster?"Monitor at game mix":"Monitor at source filters (pre-master, mono)");
                if(rawMaster)Dump(new List<float>(pcm),rate,sink.Channels);
                else Dump(new List<float>(new ArraySegment<float>(sink.Dry,0,sink.Count/sink.Channels)),rate,1);
                Verify(sink.Count>=rate*12*sink.Channels,"Short audio capture");
                Verify(rawMaster||sink.Dry.Any(v=>Math.Abs(v)>.001f),"Infantry mix had no audible signal");
            }
            finally
            {
                recording=false;
                FieldAudio.Shutdown();
                SourceProbe031.Frame=null;
                AudioListener.volume=previousVolume;
                if(monitor!=null){monitor.SetActive(false);UnityEngine.Object.Destroy(monitor);}
                if(listener!=null)listener.enabled=true;
                foreach(var src in active)if(src!=null)src.mute=false;
                AudioListener.pause=previousPause;
            }
        }
        internal static async UniTask Run(FactionHQ own,float y)
        {
            File.WriteAllText(PathTo("presentation031.txt"),Plugin.Version+" presentation\n");
            await RecordingBank.Load();
            Verify(RecordingBank.Ready,"Recording bank missing cuts");
            Note("Decoded "+RecordingBank.Decoded+" audio clips, "+(int)Recording.Count+" families.");
            for(int i=0;i<(int)Recording.Count;i++)
            {
                var take=RecordingBank.Pick((Recording)i);
                Verify(take!=null&&take.channels==1&&take.samples>700,"Invalid clip "+(Recording)i);
                if(RecordingIndex.Variants[i]>1)Verify(RecordingBank.Pick((Recording)i)!=take,"Repeated "+(Recording)i);
            }
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.transform.position=new Vector3(250,y+5,82);
            foreach(string name in new[]{"Grass","Gravel","Deck","Wood","Helipad"})
            {
                go.name="Inspection "+name;
                var shape=go.GetComponent<Collider>();
                var result=InfantryFootsteps.Classify(shape,1f);
                Note(name+" floor classified "+result);
                UnityEngine.Object.DestroyImmediate(shape);
                go.AddComponent<BoxCollider>();
            }
            UnityEngine.Object.Destroy(go);
            if(Environment.GetCommandLineArgs().Contains("--infantry-record031"))await Mix();
            if(Environment.GetCommandLineArgs().Contains("--infantry-portable031"))
            {
                await Portable(own,y);
                if(!Environment.GetCommandLineArgs().Contains("--infantry-stations031"))return;
            }
            var stage=new GameObject("Equipment tests");
            stage.transform.position=new Vector3(240,y+81,42);
            Airframes(stage.transform.position+Vector3.right*50);
            int type=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            var squad=IndirectChecks068.Spawn(type,new Vector3(200,y+.045f,42),own);
            await UniTask.WaitUntil(()=>squad.Members.All(m=>m.Part.transform.Find("Blueprinter soldier visual")!=null)).Timeout(TimeSpan.FromSeconds(15));
            int row=0;
            foreach(var m in squad.Members.Where(m=>m.Weapon is Gun).GroupBy(m=>m.Role).Select(a=>a.First()))
                await Review(m,stage.transform,row++);
            var field=squad.Members.First(m=>m.Weapon is Gun);
            Verify(FieldAudio.ReplaceReport((Gun)field.Weapon),"no recording for live squad member");
            UnityEngine.Object.Destroy(stage);
            await UniTask.Yield();
            if(Environment.GetCommandLineArgs().Contains("--infantry-stations031"))await Stations(own,y);
            Note("PASS inspected "+row+" loadouts on native host.");
        }
    }

    internal sealed class SourceProbe031:MonoBehaviour
    {
        internal static volatile float Peak;
        internal static volatile MixProbe031 Frame;
        internal volatile float Gain;
        private void OnAudioFilterRead(float[] samples,int channels)
        {
            var sink=Frame;
            if(ReferenceEquals(sink,null)||sink.Channels==0)return;
            int start=sink.Count/sink.Channels;
            int count=Math.Min(sink.Dry.Length-start,samples.Length/channels);
            float gain=Gain/channels;
            for(int i=0;i<count;i++)
                for(int c=0;c<channels;c++)sink.Dry[start+i]+=samples[i*channels+c]*gain;
            float peak=Peak;
            for(int i=0;i<samples.Length;i++)peak=Math.Max(peak,Math.Abs(samples[i]));
            Peak=peak;
        }
    }

    internal sealed class MixProbe031:MonoBehaviour
    {
        internal readonly float[] Pcm=new float[48000*2*28];
        internal readonly float[] Dry=new float[48000*28];
        internal volatile int Count;
        internal volatile int Channels;
        private void OnAudioFilterRead(float[] samples,int channels)
        {
            Channels=channels;
            int n=Math.Min(samples.Length,Pcm.Length-Count);
            if(n>0){Array.Copy(samples,0,Pcm,Count,n);Count+=n;}
            Array.Clear(samples,0,samples.Length);
        }
    }
}
