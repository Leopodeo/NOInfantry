using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class AnimationChecks
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"animation-validation.txt"),text+"\n");Plugin.Log.LogInfo("ANIMATION "+text);}
        internal static async UniTask Run(Squad s = null)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"animation-validation.txt"),"Native loaded-bundle recoil/death fixture, controlled trigger and damage; not player combat acceptance.\n");
            bool testCombatLifecycle=s==null;
            if (testCombatLifecycle)
            {
                Check(Physics.Raycast(new Vector3(100,5000,0),Vector3.down,out var floor,10000,
                    PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask),"Missing animation terrain.");
                s=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,(floor.point+Vector3.up*.2f).ToGlobalPosition(),
                    Quaternion.identity,Vector3.zero,null,"Animation validation",1,true,null).GetComponent<Squad>();
            }
            var origin=s.Members[0].Part.transform.position;
            foreach(var previous in Camera.allCameras.Where(c=>c.CompareTag("MainCamera")))previous.tag="Untagged";
            var camera=new GameObject("Detailed animation acceptance camera").AddComponent<Camera>();camera.tag="MainCamera";camera.depth=100;camera.fieldOfView=55;
            camera.transform.position=origin+new Vector3(7,3,8);camera.transform.LookAt(origin+Vector3.up);
            foreach(var m in s.Members){m.Turret.enabled=false;m.Weapon.Safety=true;}
            NavigationPolicy.Hold(s);
            foreach (var role in new[]{Role.Rifle,Role.MachineGun,Role.AntiTank,Role.Manpads,Role.Sniper})
            {
                var body=SoldierAppearance.CreateVisual(role,s.transform);
                Check(body!=null,"Missing exported "+role+" bundle prefab");
                var transforms=body.GetComponentsInChildren<Transform>(true);
                Check(new[]{"Grip_L","Grip_R","MuzzleVisual","Sling","Magazine","ButtStock","BoreRear","ShoulderPocket","Palm_L","Palm_R"}.All(n=>transforms.Any(t=>t.name==n)),
                    role+" missing authored attachment points");
                UnityEngine.Object.Destroy(body);
            }
            await UniTask.WaitUntil(()=>s.Members.All(m=>m.Part.GetComponentInChildren<SkinnedMeshRenderer>(true)!=null)).Timeout(TimeSpan.FromSeconds(8));
            foreach(var m in s.Members)
            {
                var clips=m.Part.GetComponentInChildren<Animation>(true);
                foreach(var clip in new[]{"Idle","Walk","Run","Dismount","Aim","Fire","Crouch","Death","Freefall","Parachute","Land","Sit","StandUp","Board","FastRope","TurnLeft","TurnRight","CombatCrouch","LowReady","Shoulder","Reload","CrewAim","CrewLoad","GoProne","Prone","ProneDeath","ClimbIn","StepOut","SeatDown","BraceLand"})Check(clips[clip]!=null,"Loaded visual missing "+clip);
            }
            Record("PASS: five actual Blueprinter prefabs, new anchors and thirty clips loaded.");
            var member=s.Members[0];var view=member.Part.transform.Find("Blueprinter soldier visual");var animation=view.GetComponentInChildren<Animation>();
            var pelvis=view.GetComponentsInChildren<Transform>().First(t=>t.name=="Pelvis");
            animation.Play("Sit");
            animation.Sample();
            float sitting=pelvis.position.y;
            animation.Play("StandUp");
            animation["StandUp"].normalizedTime=1f;
            animation.Sample();
            Check(pelvis.position.y-sitting>.22f,"Loaded stand-up clip did not raise the seated pelvis.");
            animation.Stop();
            Check(animation["Fire"].layer==2 && animation["Reload"].layer==1,"Weapon layers are not isolated above the gait.");
            var gun=(Gun)member.Weapon;
            var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];
            var anchor=view.GetComponentsInChildren<Transform>().First(t=>t.name=="MuzzleVisual");
            F.Set(member.Turret,"target",s.Vehicle);
            muzzle.rotation=Quaternion.LookRotation(member.Part.transform.forward);
            var originalAim=muzzle.rotation;
            var originalPosition=muzzle.position;
            await UniTask.Delay(450);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            Check(animation.IsPlaying("CombatCrouch"),"Stationary rifle did not use its safe firing crouch.");
            var bones=view.GetComponentsInChildren<Transform>();
            var stock=bones.First(t=>t.name=="ButtStock");
            var pocket=bones.First(t=>t.name=="ShoulderPocket");
            var boreRear=bones.First(t=>t.name=="BoreRear");
            float gap=Vector3.Distance(stock.position,pocket.position);
            Check(gap<.025f && Mathf.Abs(view.InverseTransformPoint(stock.position).x)>.16f &&
                Vector3.Angle(anchor.position-boreRear.position,muzzle.forward)<.5f &&
                Vector3.Distance(muzzle.position,originalPosition)<.02f &&
                Quaternion.Angle(muzzle.rotation,originalAim)<.02f,
                "Rifle butt missed the shoulder pocket or altered native aim. Gap="+gap);
            foreach (string side in new[]{"L","R"})
            {
                float gripGap=Vector3.Distance(bones.First(t=>t.name=="Palm_"+side).position,
                    bones.First(t=>t.name=="Grip_"+side).position);
                Check(gripGap<.06f,"Rifle "+side+" palm missed its grip by "+gripGap);
            }
            Record("PASS: rifle butt contacts shoulder pocket and both authored palms meet their rifle grips.");
            CheckSkinBinding(member,bones.First(t=>t.name=="Weapon"));
            await Capture(member,"visual-crouch-022.png",new Vector3(2.85f,1.51f,.42f));
            await Capture(member,"visual-rifle-front-022.png",new Vector3(1.2f,1.55f,2.65f));
            muzzle.rotation=Quaternion.Euler(-82f,member.Part.transform.eulerAngles.y,0f);
            await UniTask.Delay(650);
            var appearance=member.Part.GetComponent<SoldierAppearance>();
            string upright=F.Get<string>(appearance,"current");
            Record("Steep aim: current="+upright+", native forward="+muzzle.forward+
                ", crouch weight="+animation["CombatCrouch"].weight);
            Check(upright=="Aim" && Mathf.Abs(muzzle.forward.y)>.95f &&
                (!animation.IsPlaying("CombatCrouch") || animation["CombatCrouch"].weight<.1f),
                "Rifle did not finish its transition to upright steep aim.");
            F.Set(member.Turret,"target",null);
            int loaded=gun.GetAmmoLoaded();
            F.Set(gun,"bulletsLoaded",0);
            F.Set(gun,"timeUntilReload",F.Get<float>(gun,"reloadTime")*.62f);
            await UniTask.Delay(200);
            Check(animation.IsPlaying("Reload") &&
                Mathf.Abs(animation["Reload"].normalizedTime-(1-gun.GetReloadProgress()))<.08f,
                "Visible reload did not follow the native magazine countdown.");
            F.Set(gun,"bulletsLoaded",loaded);
            F.Set(gun,"timeUntilReload",0f);
            await UniTask.Delay(240);
            Record("PASS: safe rifle crouch and upright steep aim preserved native muzzle; reload sampled the actual native countdown.");
            // The appearance fixture shares a staging map without traversable
            // terrain. The full locomotion/shot fixture owns its ground spawn.
            if (!testCombatLifecycle) return;
            await UniTask.Delay(250);Check(!animation.IsPlaying("Fire"),"Fresh spawn played recoil without a native shot.");
            GroundMovement.SetDestination(s,(s.transform.position+Vector3.forward*10).ToGlobalPosition(),true);
            var station=F.Get<WeaponStation[]>(member.Turret,"weaponStations")[0];station.AssessAmmo();gun.Safety=false;
            muzzle.rotation=Quaternion.LookRotation(Vector3.up);
            int oldFlash=WeaponDischarge.Flashes,oldBrass=WeaponDischarge.Ejected,oldSmoke=WeaponDischarge.Plumes;
            int before=gun.GetAmmoTotal();float until=Time.time+3;bool sawLayered=false;
            while(gun.GetAmmoTotal()==before&&Time.time<until){gun.Fire(s.Vehicle,null,Vector3.zero,station,default(GlobalPosition));await UniTask.Yield();}
            gun.Safety=true;
            for(int i=0;i<8;i++){await UniTask.Yield();sawLayered|=animation.IsPlaying("Fire")&&(animation.IsPlaying("Walk")||animation.IsPlaying("Run"));}
            Check(gun.GetAmmoTotal()<before&&sawLayered,"Actual native shot did not trigger recoil alongside locomotion.");
            Record("PASS: no spawn recoil; a real native shot consumed ammo and played Fire on its upper-body layer while Walk/Run remained active on layer 0.");
            Record($"View {Camera.main?.name} gunner {member.Role} distance {Vector3.Distance(camera.transform.position,view.position):F2} device {SystemInfo.graphicsDeviceType} URP unlit {Shader.Find("Universal Render Pipeline/Unlit")!=null}, basic unlit {Shader.Find("Unlit/Color")!=null}");
            Record($"Shot effects: flash {WeaponDischarge.Flashes-oldFlash} cases {WeaponDischarge.Ejected-oldBrass} plumes {WeaponDischarge.Plumes-oldSmoke}");
            Check(WeaponDischarge.Flashes>oldFlash&&WeaponDischarge.Ejected>oldBrass&&WeaponDischarge.Plumes>oldSmoke,"Real fire failed to emit local visual effects");
            var lastPosition=view.position;int alive=s.AliveCount;member.Part.TakeDamage(10000,0,1,0,0,PersistentID.None);await UniTask.Yield();
            var corpse=UnityEngine.Object.FindObjectsOfType<Animation>().FirstOrDefault(a=>a.transform.root.name=="Animated fallen infantry");
            Check(corpse!=null&&corpse.IsPlaying("Death")&&!member.Hitbox.enabled&&s.AliveCount==alive-1,"Damage did not produce a detailed animated death and one native casualty.");
            // The new fall is articulated at the hips and spine. Rotating the
            // entire Root would put a standing soldier flat on their face.
            var corpseRoot=corpse.transform.root;
            var joints=corpse.GetComponentsInChildren<Transform>(true);
            var bodyBone=joints.First(t=>t.name=="Pelvis");
            var helmet=joints.First(t=>t.name=="Head");
            var startRotation=bodyBone.localRotation;
            var height=helmet.position.y-corpseRoot.position.y;
            await UniTask.Delay(900);
            float down=helmet.position.y-corpseRoot.position.y;
            Record("Death observation: pelvis rotation="+Quaternion.Angle(startRotation,bodyBone.localRotation)+
                ", head before/after="+height+"/"+down+", state time="+corpse["Death"].time+
                ", wrapping="+corpse["Death"].wrapMode);
            Check(Quaternion.Angle(startRotation,bodyBone.localRotation)>30&&height-down>.60f&&
                corpse["Death"].wrapMode==WrapMode.ClampForever,"Death clip did not collapse the loaded skeleton or retain its final pose.");
            await UniTask.Delay(400);
            float resting=helmet.position.y-corpseRoot.position.y;
            Check(resting<.48f&&resting>-.06f,"Fallen head position invalid after settling: "+resting);
            Check(Vector3.Distance(corpseRoot.position,lastPosition)<.1f,"Corpse moved with its former squad root.");
            EquipmentChecks088.Capture("presentation031-fallen.png",corpseRoot.position+Vector3.up*.33f,
                new Vector3(2f,.81f,1.35f),50);
            Check(UnityEngine.Object.FindObjectsOfType<Transform>().All(t=>t.name!="Fallen infantry"),"Custom death also spawned a duplicate legacy corpse.");
            Record("PASS: detailed loaded mesh played Death, skeleton rotated, final pose held, world position stayed independent of the moving squad, native casualty/hitbox persisted, no duplicate legacy corpse.");
            await ProneCasualty(s);
        }

        private static async UniTask ProneCasualty(Squad s)
        {
            NavigationPolicy.Hold(s);
            int index=Array.FindIndex(s.Members,m=>CombatProne.Qualified(s,m));
            Check(index>=0,"No live rifle member for prone test.");
            var subject=s.Members[index];
            var unit=subject.Part.transform;
            var view=unit.Find("Blueprinter soldier visual");
            var sequence=view.GetComponentInChildren<Animation>();
            var bones=view.GetComponentsInChildren<Transform>();
            var head=bones.First(t=>t.name=="Head");
            var support=bones.First(t=>t.name=="Palm_L");
            var rail=bones.First(t=>t.name=="Grip_L");
            float start=Time.time;
            bool descending=false;
            float brace=0;
            while(Time.time-start<1.38f)
            {
                CombatProne.Apply(s,(ushort)(1<<index));
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                if(sequence.IsPlaying("GoProne"))
                {
                    descending=true;
                    brace=Mathf.Max(brace,Vector3.Distance(support.position,rail.position));
                }
                await UniTask.NextFrame();
            }
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            float contact=Vector3.Distance(support.position,rail.position);
            float headY=head.position.y-unit.position.y;
            Record($"Prone entry {descending} released grip {brace:F3}, head {headY:F3}, grip after {contact:F3}, combat posture {subject.CombatProne}, prone clip {sequence.IsPlaying("Prone")}");
            Check(descending&&brace>.075f&&sequence.IsPlaying("Prone")&&headY>.28f&&headY<.83f&&contact<.027f,
                "Prone entry did not brace, raise the head and return to the weapon.");
            EquipmentChecks088.Capture("presentation031-active-prone.png",unit.position+Vector3.up*.29f,
                unit.right*1.94f+unit.forward*.71f+Vector3.up*.56f,51);
            int alive=s.AliveCount;
            subject.Part.TakeDamage(10000,0,1,0,0,PersistentID.None);
            await UniTask.Yield();
            var fallen=UnityEngine.Object.FindObjectsOfType<Animation>().FirstOrDefault(a=>
                a.transform.root.name=="Animated fallen infantry"&&a.IsPlaying("ProneDeath"));
            Check(fallen!=null&&s.AliveCount==alive-1&&!subject.Hitbox.enabled,"Prone death failed to consume exactly one casualty.");
            float max=0;var helmet=fallen.GetComponentsInChildren<Transform>().First(t=>t.name=="Head");
            float since=Time.time;
            while(Time.time-since<.89f)
            {
                max=Mathf.Max(max,helmet.position.y-fallen.transform.root.position.y);
                await UniTask.Yield();
            }
            float down=helmet.position.y-fallen.transform.root.position.y;
            Record($"Prone death peak {max:F3}, settled {down:F3}");
            Check(max<.90f&&down<.39f&&down<headY-.060f,"Prone casualty stood up or did not drop their head.");
            EquipmentChecks088.Capture("presentation031-fallen-prone.png",unit.position+Vector3.up*.29f,
                unit.right*1.94f+unit.forward*.71f+Vector3.up*.56f,51);
            Record("PASS: live prone brace, grip, weapon, body and casualty transition.");
        }

        internal static void CheckSkinBinding(Member member,Transform weapon)
        {
            var skin=member.Part.GetComponentInChildren<SkinnedMeshRenderer>();
            Check(skin.bones.Contains(weapon),"The visible rifle is not bound to its weapon transform.");
            var mesh=new Mesh();
            skin.BakeMesh(mesh);
            var before=mesh.vertices;
            Vector3 pose=weapon.position;
            weapon.position+=Vector3.up*.12f;
            skin.BakeMesh(mesh);
            weapon.position=pose;
            var after=mesh.vertices;
            UnityEngine.Object.Destroy(mesh);
            int moved=before.Zip(after,(a,b)=>(a-b).sqrMagnitude).Count(delta=>delta>.010f);
            Check(moved>100,"Weapon transform did not move the actual skinned rifle vertices. Moved="+moved);
        }

        internal static async UniTask Capture(Member member,string filename,Vector3 viewpoint)
        {
            if (SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var camera=new GameObject("Infantry model review camera").AddComponent<Camera>();
            camera.fieldOfView=34;
            camera.nearClipPlane=.04f;
            camera.transform.position=member.Part.transform.TransformPoint(viewpoint);
            camera.transform.LookAt(member.Part.transform.position+Vector3.up*.96f);
            var target=new RenderTexture(1100,900,24);
            camera.targetTexture=target;
            bool rendered=false;
            void Frame(UnityEngine.Rendering.ScriptableRenderContext _,Camera active)
            {
                if (active==camera) rendered=true;
            }
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering+=Frame;
            try
            {
                float deadline=Time.realtimeSinceStartup+.6f;
                while (!rendered && Time.realtimeSinceStartup<deadline) await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                if (!rendered) camera.Render();
            }
            finally { UnityEngine.Rendering.RenderPipelineManager.endCameraRendering-=Frame; }
            var previous=RenderTexture.active;
            RenderTexture.active=target;
            var texture=new Texture2D(1100,900,TextureFormat.RGB24,false);
            texture.ReadPixels(new Rect(0,0,1100,900),0,0);
            texture.Apply();
            File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,filename),texture.EncodeToPNG());
            RenderTexture.active=previous;
            camera.targetTexture=null;
            target.Release();
            UnityEngine.Object.Destroy(target);
            UnityEngine.Object.Destroy(texture);
            UnityEngine.Object.Destroy(camera.gameObject);
        }
    }
}

