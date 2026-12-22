using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Blueprinter owns bundle loading and lifetime. We consume only our original visual
    // prefabs; native UnitParts, hitboxes, weapons and network identity remain unchanged.
    [DefaultExecutionOrder(500)]
    internal sealed class SoldierAppearance : MonoBehaviour
    {
        private static readonly Dictionary<Role,GameObject> prefabs=new Dictionary<Role,GameObject>();
        private Member member;
        private Squad squad;
        private GameObject visual;
        private Animation animation;
        private Renderer[] originals;
        private Renderer[] standingProxies;
        private bool seatingProxiesHidden;
        private GameObject factionVisual;private InfantryFactionLook factionLook;private bool factionSpecial;
        private Vector3 previous;
        private Unit motionCarrier;
        private GroundTransportHatch rearDoor;
        private Transform jacket;
        private float doorBend;
        private uint motionCarrierId,previousMotionFrame;
        private float footstepPhase,poseSpeed;
        private readonly StepSupport strideSupport=new StepSupport();
        private float nextShiftSound;
        private string lastSeatMotion;
        private float nextLookup,previousYaw;
        private string current,fadingBase;
        private float baseFadeUntil;
        private float lastPrimaryShot,lastSecondaryShot,nextShotPoll,nextQuietPose;
        private float lastShotAt=-100f;
        private bool lastShotWasSecondary;
        private AnimationState recoil,reload;
        private Transform pelvisBone,leftThigh,leftShin,leftFoot,rightThigh,rightShin,rightFoot,headBone;
        private bool proceduralSeating;
        private RopeGripPose ropePose;
        private PortableControls sight;
        private bool closeSampling;
        private void SetCloseSampling(bool value)
        {
            if(closeSampling==value)return;
            closeSampling=value;
            if(animation!=null)animation.cullingType=value?AnimationCullingType.AlwaysAnimate:AnimationCullingType.BasedOnRenderers;
        }
        private bool seatingArmed;
        private float sitStarted=-100f;
        private BinocularLookout binocularLookout;
        internal void Bind(Squad owner,Member soldier)
        {
            squad=owner;
            member=soldier;
            footstepPhase=Mathf.Repeat(Array.IndexOf(owner.Members,soldier)*.137f,1f);
            previous=transform.position;
            previousYaw=transform.eulerAngles.y;
            lastPrimaryShot=F.Get<float>(member.Weapon,"lastFired");
            lastSecondaryShot=member.Secondary==null ? 0 : F.Get<float>(member.Secondary,"lastFired");
            member.Model.CustomDeathVisual=DeathVisual;
        }
        private bool CanWatch(bool loading, bool hasTarget, Vector3 displacement)
        {
            return squad.Mode==SquadMode.Ground&&squad.SettledIdle&&!squad.HasDestination&&
                !squad.HasPendingManualOrder&&squad.GroundPickupCarrier==null&&squad.ShelterSlots==null&&
                !UrbanShelter.IsApproaching(squad)&&!squad.Combat.UnderFire&&!member.CombatProne&&
                squad.ChargeOrder==null&&!SFRescue.Owns(squad)&&!EngineeringWork.Backing(squad)&&
                !Emplacements.CrewServed(squad,member)&&!loading&&!hasTarget&&Time.time-lastShotAt>.6f&&
                displacement.x*displacement.x+displacement.z*displacement.z<.000025f;
        }

        private float viewYaw,viewRefresh,viewSweep,leanWeight;
        private bool viewLow;
        private Quaternion LookoutRotation(int index)
        {
            float spacing=360f/squad.Members.Length;
            float seed=squad.Vehicle.persistentID.Id%13;
            float spread=spacing*(index+.5f)+seed*2f;
            float glance=Mathf.Sin(Time.time*.53f+index*1.71f+seed)*Mathf.Min(16f,spacing*.24f);
            bool low=LookoutCrouches(index);
            if(Time.time>=viewRefresh||low!=viewLow)
            {
                viewLow=low;
                viewRefresh=Time.time+1.55f+index*.077f;
                viewYaw=CityPosture.View(squad,transform.position,squad.transform.eulerAngles.y+spread,index,low,out viewSweep);
            }
            float worldYaw=viewYaw+glance*viewSweep;
            return Quaternion.Euler(0f,Mathf.DeltaAngle(transform.eulerAngles.y,worldYaw),0f);
        }

        private bool LookoutCrouches(int index)
        {
            float phase=(Time.time+squad.Vehicle.persistentID.Id%17)*.067f+(index/2)*.13f+(index%2)*.5f;
            return Mathf.Repeat(phase,1f)<.5f;
        }
        private CrashRagdollVisual crashRagdoll;
        private float crashBegan;
        internal void BeginCrashRagdoll(Aircraft carrier,int seat)
        {
            if(crashRagdoll!=null||member==null||member.Model.Dead||!CrashRagdollVisual.Available)return;
            GameObject rig=visual;
            bool temporary=rig==null;
            if(temporary)
            {
                rig=CreateVisual(member.Role,transform,FactionUniform.For(squad.Vehicle),FactionUniform.Special(squad.Spec));
                if(rig==null)return;
                var pose=rig.GetComponentInChildren<Animation>();if(pose!=null&&pose["Idle"]!=null){pose.Play("Idle");pose.Sample();pose.Stop();}
            }
            try{crashRagdoll=CrashRagdollVisual.Spawn(rig,carrier,transform,seat);}
            finally{if(temporary&&rig!=null)Destroy(rig);}
            if(crashRagdoll==null)return;
            crashBegan=Time.time;
            if(visual!=null)visual.SetActive(false);
        }
        private bool DeathVisual(bool leaveBody)
        {
            if(crashRagdoll!=null)
            {
                // Existing casualty callback remains authoritative; its earlier
                // crash visual becomes the one corpse rather than spawning another.
                crashRagdoll.Detach(leaveBody);crashRagdoll=null;
                if(visual!=null)visual.SetActive(false);
                return true;
            }
            if(visual==null||animation==null||animation["Death"]==null)return false;
            if(Plugin.LeaveBodies.Value&&leaveBody&&visual.activeInHierarchy)
            {
                binocularLookout?.Apply(false,weaponPose,animation);
                spotterPose?.Apply(weaponPose,animation);
                var heading=Vector3.ProjectOnPlane(visual.transform.forward,Vector3.up).normalized;
                var yaw=heading.sqrMagnitude>.01f?Quaternion.LookRotation(heading):Quaternion.identity;
                weaponPose?.Settle();
                visual.GetComponent<GloveFit>()?.Free();
                var corpse=UnityEngine.Object.Instantiate(visual,transform.position,yaw);
                corpse.name="Animated fallen infantry";corpse.SetActive(true);
                var death=corpse.GetComponentInChildren<Animation>();death.enabled=true;death.Stop();death.cullingType=AnimationCullingType.AlwaysAnimate;
                string fall=proneBlend>.60f&&death["ProneDeath"]!=null?"ProneDeath":"Death";
                death[fall].layer=0;death[fall].weight=1;death[fall].wrapMode=WrapMode.ClampForever;death.Play(fall);
                foreach(var renderer in corpse.GetComponentsInChildren<Renderer>(true)){renderer.enabled=true;renderer.forceRenderingOff=false;}
                foreach(var renderer in corpse.GetComponentsInChildren<SkinnedMeshRenderer>(true))renderer.updateWhenOffscreen=true;
                var lod=corpse.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.003f,corpse.GetComponentsInChildren<Renderer>(true))});lod.RecalculateBounds();
                corpse.AddComponent<FallenAppearance>().Initialize(death,proneBlend>.6f,
                    (Array.IndexOf(squad.Members,member)&1)==0?1f:-1f);
                UnityEngine.Object.Destroy(corpse,Plugin.CorpseSeconds.Value);
            }
            visual.SetActive(false);return true;
        }
        private static Role VisualRole(Role role)
        {
            if(role==Role.Recon||role==Role.Grenadier||role==Role.Demolition||role==Role.Mortar)return Role.Rifle;
            if(role==Role.LightMachineGun)return Role.MachineGun;
            return role==Role.GuidedAntiTank?Role.AntiTank:role;
        }

        private static GameObject Prefab(Role role)
        {
            role=VisualRole(role);
            GameObject prefab;if(prefabs.TryGetValue(role,out prefab)&&prefab!=null)return prefab;
            prefab=BundlePrefab("NOInfantrySoldier_"+role);
            if (prefab!=null) prefabs[role]=prefab;
            return prefab;
        }

        private static readonly Dictionary<string,GameObject> launcherPrefabs=new Dictionary<string,GameObject>();
        private static GameObject BundlePrefab(string name)
        {
            return BundleAsset<GameObject>("/"+name+".prefab");
        }

        private static T BundleAsset<T>(string suffix) where T:UnityEngine.Object
        {
            var retained=OwnVisualPack.FindBlueprinterAsset<T>(suffix);
            if(retained!=null)return retained;
            foreach (var bundle in AssetBundle.GetAllLoadedAssetBundles())
            {
                if (bundle==null || bundle.name.IndexOf("noinfantryvisuals",StringComparison.OrdinalIgnoreCase)<0) continue;
                string path=bundle.GetAllAssetNames().FirstOrDefault(p=>p.EndsWith(suffix,StringComparison.OrdinalIgnoreCase));
                if (path==null) continue;
                var prefab=bundle.LoadAsset<T>(path);
                if (prefab!=null) return prefab;
            }
            return null;
        }
        internal static GameObject CreateLauncher(string name,Transform parent)
        {
            if (!launcherPrefabs.TryGetValue(name,out var prefab) || prefab==null)
            {
                prefab=BundlePrefab("NOInfantryLauncher_"+name);
                if (prefab==null) return null;
                launcherPrefabs[name]=prefab;
            }
            var view=UnityEngine.Object.Instantiate(prefab,parent,false);
            foreach(var renderer in view.GetComponentsInChildren<Renderer>(true))renderer.sharedMaterials=renderer.sharedMaterials.Select(ArtSurface.Authored).ToArray();
            view.AddComponent<LauncherScaleGuard>().Bind(name);return view;
        }
        private static readonly Dictionary<Role,Mesh> headlessMeshes=new Dictionary<Role,Mesh>();
        private static readonly Dictionary<Role,Mesh> weaponMeshes=new Dictionary<Role,Mesh>();
        private static readonly Dictionary<Role,Mesh> trimMeshes=new Dictionary<Role,Mesh>();
        private static readonly Dictionary<Role,Mesh> kitMeshes=new Dictionary<Role,Mesh>();
        internal static GameObject CreateVisual(Role role,Transform parent,InfantryFactionLook faction=InfantryFactionLook.Unknown,bool special=false)
        {
            var prefab=Prefab(role);
            if(prefab==null)return null;
            var visual=UnityEngine.Object.Instantiate(prefab,parent,false);
            if(Plugin.IbisBodyModels?.Value==true)
            {
                role=VisualRole(role);
                if(!weaponMeshes.TryGetValue(role,out var weapons))
                    weaponMeshes[role]=weapons=BundleAsset<Mesh>("/"+role+"_IbisWeapons.asset");
                if(!kitMeshes.TryGetValue(role,out var kit))
                    kitMeshes[role]=kit=BundleAsset<Mesh>("/"+role+"_IbisKit.asset");
                if(!trimMeshes.TryGetValue(role,out var trim))
                    trimMeshes[role]=trim=BundleAsset<Mesh>("/"+role+"_IbisTrim.asset");
                if(IbisBodyRig.TryAttach(visual,weapons,kit,trim)){GarmentRefinement.Apply(visual);FactionUniform.Apply(visual,faction,special);return visual;}
            }
            if(Plugin.IbisHeadModels?.Value==true)
            {
                role=VisualRole(role);
                if(!headlessMeshes.TryGetValue(role,out var mesh))
                    headlessMeshes[role]=mesh=BundleAsset<Mesh>("/"+role+"_IbisHeadless.asset");
                IbisHeadAssets.TryAttach(visual,mesh);
            }
            GarmentRefinement.Apply(visual);FactionUniform.Apply(visual,faction,special);return visual;
        }
        private WeaponAimPose weaponPose;private SpottingScopePose spotterPose;
        private AnimationState movingLauncher;
        private float bodyGlideBank,proneBlend;
        internal void Adopt(GameObject value)
        {
            if(visual!=null&&visual!=value)UnityEngine.Object.Destroy(visual);
            var levels=member.Model.LOD.GetLODs();
            var distant=levels.Length>1?levels[levels.Length-1].renderers:new Renderer[0];
            standingProxies=distant;
            seatingProxiesHidden=false;
            var crew=Emplacements.CrewServed(squad,member)?member.Model.Tripod.GetComponentsInChildren<Renderer>(true):new Renderer[0];
            originals=member.Model.Details.Where(g=>g!=null).SelectMany(g=>g.GetComponentsInChildren<Renderer>(true)).Distinct().Where(r=>!distant.Contains(r)&&!crew.Contains(r)).ToArray();
            Motorbikes.Adopt(value,squad,member);
            visual=value;FactionUniform.Apply(visual,FactionUniform.For(squad.Vehicle),FactionUniform.Special(squad.Spec));visual.name="Blueprinter soldier visual";visual.transform.SetParent(transform,false);
            visual.transform.localPosition=Vector3.zero;visual.transform.localRotation=Quaternion.identity;visual.transform.localScale=Vector3.one;
            animation=visual.GetComponentInChildren<Animation>();
            if(animation!=null)animation.cullingType=AnimationCullingType.BasedOnRenderers;
            var bones=visual.GetComponentsInChildren<Transform>(true);
            pelvisBone=bones.FirstOrDefault(t=>t.name=="Pelvis");
            headBone=bones.FirstOrDefault(t=>t.name=="Head");
            leftThigh=bones.FirstOrDefault(t=>t.name=="Thigh_L");leftShin=bones.FirstOrDefault(t=>t.name=="Shin_L");leftFoot=bones.FirstOrDefault(t=>t.name=="Foot_L");
            rightThigh=bones.FirstOrDefault(t=>t.name=="Thigh_R");rightShin=bones.FirstOrDefault(t=>t.name=="Shin_R");rightFoot=bones.FirstOrDefault(t=>t.name=="Foot_R");
            proceduralSeating=(animation==null||animation["FastRope"]==null)&&pelvisBone!=null&&leftThigh!=null&&leftShin!=null&&leftFoot!=null&&rightThigh!=null&&rightShin!=null&&rightFoot!=null;
            if (animation!=null)
            {
                var spine=bones.FirstOrDefault(t=>t.name=="Spine");
                jacket=spine;
                if (spine!=null)
                {
                    recoil=UpperBodyClip("Fire",spine,2,WrapMode.Once);
                    reload=UpperBodyClip("Reload",spine,1,WrapMode.ClampForever);
                    if(animation["Shoulder"]!=null)
                    {
                        animation.AddClip(animation["Shoulder"].clip,"MovingLauncher");
                        movingLauncher=UpperBodyClip("MovingLauncher",spine,1,WrapMode.Loop);
                    }
                }
                if(animation["Idle"]!=null)
                {
                    animation.Play("Idle");
                    animation["Idle"].time=0;
                    animation.Sample();
                    animation.Stop();
                }
            }
            strideSupport.Bind(visual.transform,leftFoot,rightFoot);
            ropePose=new RopeGripPose(visual);
            weaponPose=new WeaponAimPose(visual,member);spotterPose=new SpottingScopePose(visual,member);
            var detailed=visual.GetComponentsInChildren<Renderer>(true).Concat(crew).ToArray();
            member.Model.LOD.SetLODs(distant.Length>0 ? new[]{new LOD(SoldierModel.DetailedLODHeight,detailed),new LOD(SoldierModel.DistantLODHeight,distant)} :
                new[]{new LOD(SoldierModel.DistantLODHeight,detailed)});
            member.Model.LOD.RecalculateBounds();previous=transform.position;current=null;
        }
        private void SelectBaseClip(string clip)
        {
            var state=animation[clip];
            if (state==null) return;
            if (clip!=current)
            {
                if (fadingBase!=null && fadingBase!=clip) animation.Stop(fadingBase);
                if (current!=null && animation.IsPlaying(current) && clip!="Sit")
                {
                    fadingBase=current;
                    baseFadeUntil=Time.time+.16f;
                    animation.CrossFade(clip,.14f);
                }
                else
                {
                    fadingBase=null;
                    animation.Play(clip);
                }
                current=clip;
            }
            else if (!animation.IsPlaying(clip)) animation.Play(clip);
            if (fadingBase!=null && Time.time>=baseFadeUntil)
            {
                // Unity can suspend legacy animation advancement between
                // explicit samples. Finish the transition on simulation time.
                animation.Stop(fadingBase);
                state.weight=1f;
                fadingBase=null;
            }
        }

        private AnimationState UpperBodyClip(string name,Transform spine,int layer,WrapMode wrap)
        {
            var state=animation[name];
            if (state==null) return null;
            state.AddMixingTransform(spine,true);
            state.layer=layer;
            state.wrapMode=wrap;
            return state;
        }

        private void ObserveShot()
        {
            if (Time.time<nextShotPoll) return;
            nextShotPoll=Time.time+.025f;
            float primary=F.Get<float>(member.Weapon,"lastFired");
            float secondary=member.Secondary==null ? 0 : F.Get<float>(member.Secondary,"lastFired");
            bool primaryFired=primary>lastPrimaryShot && Time.timeSinceLevelLoad-primary<.2f;
            bool secondaryFired=secondary>lastSecondaryShot && Time.timeSinceLevelLoad-secondary<.2f;
            lastPrimaryShot=primary;
            lastSecondaryShot=secondary;
            if (!primaryFired && !secondaryFired) return;
            lastShotAt=Time.time;
            lastShotWasSecondary=secondaryFired && (!primaryFired || secondary>=primary);
            if (recoil!=null)
            {
                recoil.time=0;
                animation.CrossFade("Fire",.025f);
            }
            if(lastShotWasSecondary||member.Role!=Role.Mortar&&!Emplacements.CrewServed(squad,member))
                weaponPose?.Shot(lastShotWasSecondary);
            if(lastShotWasSecondary && member.Secondary is MissileLauncher && Plugin.RecordedReports.Value)
                FieldAudio.Report(Recording.Launcher,transform.position+Vector3.up);
        }

        private float RecoilDistance()
        {
            if(lastShotWasSecondary)return member.Role==Role.Grenadier?.043f:.016f;
            if(PrecisionWeapons.Heavy(member))return .064f;
            if(member.Role==Role.MachineGun)return .048f;
            if(member.Role==Role.LightMachineGun)return .026f;
            return member.Weapon.info.shortName=="5.56"?.021f:.032f;
        }

        private float reloadCue=-1f;
        private bool ApplyReload(bool eligible)
        {
            if (reload==null) return false;
            var gun=member.Weapon as Gun;
            float left=eligible && gun!=null && gun.GetAmmoLoaded()==0 ? gun.GetReloadProgress() : 0f;
            if (left<=0f)
            {
                reloadCue=-1f;
                if (animation.IsPlaying("Reload")) animation.Stop("Reload");
                return false;
            }
            if (!animation.IsPlaying("Reload")) animation.CrossFade("Reload",.10f);
            reload.speed=0;
            reload.normalizedTime=1-Mathf.Clamp01(left);
            // Crossings follow the native countdown. Do not replay all of the
            // handling noises if a distant soldier first becomes visible mid-reload.
            float now=reload.normalizedTime;
            if(reloadCue<0||now+.08f<reloadCue)reloadCue=now<.20f?0:now;
            if(now>reloadCue&&member.Role!=Role.Mortar)
            {
                Recording cue=reloadCue<.78f && now>=.78f?Recording.Bolt:
                    reloadCue<.52f && now>=.52f?Recording.MagIn:
                    reloadCue<.16f && now>=.16f?Recording.MagOut:Recording.Count;
                if(cue!=Recording.Count)FieldAudio.Play(cue,transform.position+Vector3.up,FieldAudio.Bus.Hardware,.245f,28f,1,.045f);
            }
            reloadCue=now;
            return true;
        }

        // The old FBX Sit animation translates the pelvis in Blender's FORWARD
        // axis and reverses both knee flexion directions. Solve seated joints
        // geometrically using the loaded bone chain instead of time-scaling it.
        // This works with the currently distributed 0.5.3 visual bundle.
        private static void AlignBone(Transform bone,Transform child,Vector3 desired,float weight)
        {
            if(bone==null||child==null||weight<=0)return;
            var existing=child.position-bone.position;
            if(existing.sqrMagnitude<.00001f||desired.sqrMagnitude<.00001f)return;
            var change=Quaternion.FromToRotation(existing,Vector3.Slerp(existing,desired,weight));
            bone.rotation=change*bone.rotation;
        }
        // Preview passengers do not have a SoldierAppearance component.
        // Correct their imported sitting pose as well, exactly once after
        // sampling an unanimated rest frame.
        internal static void PoseCargoPreview(GameObject prefabVisual)
        {
            if(prefabVisual!=null){var clips=prefabVisual.GetComponentInChildren<Animation>();if(clips!=null&&clips["FastRope"]!=null)return;}
            if(prefabVisual==null||Plugin.SeatedIKCorrection==null||!Plugin.SeatedIKCorrection.Value)return;
            var nodes=prefabVisual.GetComponentsInChildren<Transform>(true);
            var pelvis=nodes.FirstOrDefault(t=>t.name=="Pelvis");
            var thighL=nodes.FirstOrDefault(t=>t.name=="Thigh_L");
            var thighR=nodes.FirstOrDefault(t=>t.name=="Thigh_R");
            var shinL=nodes.FirstOrDefault(t=>t.name=="Shin_L");
            var shinR=nodes.FirstOrDefault(t=>t.name=="Shin_R");
            var footL=nodes.FirstOrDefault(t=>t.name=="Foot_L");
            var footR=nodes.FirstOrDefault(t=>t.name=="Foot_R");
            if(pelvis==null||thighL==null||thighR==null||shinL==null||shinR==null||footL==null||footR==null)return;
            var forward=prefabVisual.transform.forward;var up=prefabVisual.transform.up;
            pelvis.position-=up*.27f;
            AlignBone(thighL,shinL,forward*.35f-up*.07f,1f);
            AlignBone(thighR,shinR,forward*.35f-up*.07f,1f);
            AlignBone(shinL,footL,-up*.35f+forward*.025f,1f);
            AlignBone(shinR,footR,-up*.35f+forward*.025f,1f);
        }
        private void PoseSeated(float weight)
        {
            if(!proceduralSeating||weight<=0||visual==null)return;
            weight=Mathf.Clamp01(weight);
            pelvisBone.position-=visual.transform.up*(.27f*weight);
            var forward=visual.transform.forward;var up=visual.transform.up;
            AlignBone(leftThigh,leftShin,forward*.35f-up*.07f,weight);
            AlignBone(rightThigh,rightShin,forward*.35f-up*.07f,weight);
            AlignBone(leftShin,leftFoot,-up*.35f+forward*.025f,weight);
            AlignBone(rightShin,rightFoot,-up*.35f+forward*.025f,weight);
        }

        private void PoseProne(float weight, bool leftKnee)
        {
            var forward=Vector3.ProjectOnPlane(visual.transform.up,Vector3.up).normalized;
            if(forward.sqrMagnitude<.01f)return;
            var side=Vector3.Cross(Vector3.up,forward);
            float blend=Mathf.SmoothStep(0f,1f,weight);
            AlignBone(leftThigh,leftShin,-forward*.6f-side*(leftKnee?.25f:.12f),blend);
            AlignBone(rightThigh,rightShin,-forward*.6f+side*(leftKnee?.12f:.25f),blend);
            AlignBone(leftShin,leftFoot,-forward*.55f+Vector3.up*(leftKnee?.25f:.02f),blend);
            AlignBone(rightShin,rightFoot,-forward*.55f+Vector3.up*(leftKnee?.02f:.25f),blend);
            if(headBone!=null)
                headBone.rotation=Quaternion.AngleAxis(-38f*blend,side)*headBone.rotation;
        }
        private static Camera animationCamera;
        private static float nextCameraRefresh;
        internal void ResetAnimation(){current=null;}
        // The authored stance portion moves one foot by the step length.
        // Divide by the stance fraction to get travel for one full gait cycle.
        internal static float GaitCycleDistance(string clip)
        {
            switch(clip)
            {
                case "Run":return .818f/.39f;
                case "Board":return .438f/.63f;
                case "ClimbIn":return .470f/.60f;
                case "StepOut":return .522f/.56f;
                case "Dismount":return .556f/.57f;
                default:return .650f/.58f;
            }
        }

        private Vector3 VisualDisplacement(int index)
        {
            byte boarding=squad.Boarding==null?(byte)0:squad.Boarding.Phases[index];
            bool inAircraft=squad.Mode==SquadMode.Carried||
                squad.Mode==SquadMode.Deploying&&squad.Deployment!=null&&!squad.Deployment.Outside(index)||
                squad.Mode==SquadMode.Boarding&&boarding>=2&&boarding<=5||
                squad.Mode==SquadMode.Paradropping&&squad.Flight!=null&&squad.Flight.Members[index].Phase==FlightPhase.Waiting;
            uint frame=inAircraft?squad.CarrierId:0;
            if(frame!=motionCarrierId||frame!=0&&motionCarrier==null)
            {
                motionCarrierId=frame;
                motionCarrier=frame!=0&&new PersistentID{Id=frame}.TryGetUnit(out var unit)?unit:null;
                rearDoor=motionCarrier is GroundVehicle?motionCarrier.GetComponent<GroundTransportHatch>():null;
            }
            var reference=motionCarrier==null?null:motionCarrier.transform;
            var at=reference==null?transform.position:reference.InverseTransformPoint(transform.position);
            uint currentFrame=reference==null?0:frame;
            bool changed=previousMotionFrame!=currentFrame;
            if(changed)strideSupport.ChangeFrame();
            var delta=changed?Vector3.zero:at-previous;
            previous=at;previousMotionFrame=currentFrame;
            if(reference!=null)
            {
                delta=reference.TransformVector(delta);
                strideSupport.GradeFromTravel(delta);
            }
            delta.y=0f;
            // Do not advance footsteps through a network snap or origin shift.
            return delta.sqrMagnitude<=.65f*.65f?delta:Vector3.zero;
        }

        internal static string TransferStep(bool boarding,bool armored,bool outside,float speed)
        {
            if(speed<=.24f)return "Idle";
            if(outside)return speed>2.6f?"Run":"Walk";
            if(armored)return boarding?"ClimbIn":"StepOut";
            return boarding?"Board":"Dismount";
        }

        private void DuckThroughHatch(bool crossing,bool boarding)
        {
            // Cross in a crouch. Feet remain on the ramp and the rifle, helmet
            // and pack travel with the chest. The gameplay root never moves.
            if(jacket==null||pelvisBone==null||headBone==null||leftFoot==null||rightFoot==null)return;
            float target=0;
            if(crossing&&rearDoor!=null&&rearDoor.Passage(out var sill,out var lintel))
            {
                var outwards=-rearDoor.transform.forward;
                var clearance=Vector3.Dot(lintel-transform.position,Vector3.up);
                float fromFrame=Vector3.Dot(transform.position-lintel,outwards);
                if(clearance>.28f)
                {
                    float edge=Mathf.InverseLerp(boarding?1.27f:.98f,boarding?.38f:.17f,fromFrame);
                    float needed=Mathf.InverseLerp(1.75f,1.22f,clearance);
                    // The initial step can start with legs at full extension. Check
                    // the animated head too, including the helmet over the bone.
                    float excess=headBone.position.y+.302f-lintel.y;
                    needed=Mathf.Max(needed,Mathf.Clamp01((excess+.05f)/.368f));
                    target=needed*edge;
                }
            }
            if(target>doorBend&&(!boarding||target>.6f))doorBend=target;
            doorBend=Mathf.MoveTowards(doorBend,target,Time.deltaTime*(target>doorBend?10.3f:5.7f));
            if(doorBend<.002f)return;
            var basis=visual.transform;
            var lf=leftFoot.position;var rf=rightFoot.position;
            var lr=leftFoot.rotation;var rr=rightFoot.rotation;
            float bend=Mathf.SmoothStep(0f,1f,doorBend);
            pelvisBone.position-=(Vector3.up*.284f+basis.forward*.049f)*bend;
            jacket.rotation=Quaternion.AngleAxis(37f*bend,basis.right)*jacket.rotation;
            headBone.rotation=Quaternion.AngleAxis(-13f*bend,basis.right)*headBone.rotation;
            if(rearDoor!=null&&rearDoor.Passage(out var ignored,out var headroom))
            {
                float remaining=headBone.position.y+.294f-headroom.y;
                float cross=Vector3.Dot(headBone.position-headroom,-rearDoor.transform.forward);
                if(cross<.4f&&remaining>0f)
                {
                    // In the first blend out of a hidden seat the torso may
                    // still be vertical. Fold through the hips first so a low
                    // opening does not force both knees up into the chest.
                    float weight=Mathf.InverseLerp(.4f,.1f,cross);
                    float extra=18f*weight*Mathf.InverseLerp(.095f,.27f,remaining);
                    jacket.rotation=Quaternion.AngleAxis(extra,basis.right)*jacket.rotation;
                    headBone.rotation=Quaternion.AngleAxis(-.34f*extra,basis.right)*headBone.rotation;
                    float room=Mathf.Max(0,headBone.position.y+.294f-headroom.y);
                    pelvisBone.position-=Vector3.up*(Mathf.Min(.225f,room)*weight);
                }
            }
            RopeGripPose.Solve(leftThigh,leftShin,leftFoot,lf,basis.forward-basis.right*.39f);
            RopeGripPose.Solve(rightThigh,rightShin,rightFoot,rf,basis.forward+basis.right*.39f);
            leftFoot.rotation=lr;rightFoot.rotation=rr;
        }

        // Cue recordings once on entry, never once per render frame.
        private void TransitionSound(string next)
        {
            if(current==next||current==null)return;
            bool cabin=previousMotionFrame!=0;
            var at=transform.position+Vector3.up*.89f;
            if(next=="Land")FieldAudio.Play(Recording.BootLand,transform.position,FieldAudio.Bus.Hardware,.66f,48f,1f,.055f);
            else if(next=="Parachute"&&current=="Freefall")
            {
                if(FieldAudio.Play(Recording.Chute,at,FieldAudio.Bus.Air,.54f,116f,.99f,.087f)&&squad.Flight?.JumpMode>0)
                    FieldAudio.Play(Recording.CellInflate,at,FieldAudio.Bus.Air,.27f,68f,1f,.33f,false,.19f);
            }
            else if(next=="FastRope")FieldAudio.Play(Recording.Latch,at,FieldAudio.Bus.Hardware,.27f,28f,1.08f,.098f);
            else if(next=="StandUp"||next=="SeatDown"||next=="ClimbIn"||next=="StepOut"||next=="GoProne")
            {
                if(lastSeatMotion==next&&Time.time<nextShiftSound)return;
                lastSeatMotion=next;nextShiftSound=Time.time+.75f;
                bool seat=next=="SeatDown"||next=="StepOut";
                FieldAudio.Play(seat?Recording.Pack:Recording.RigShift,at,FieldAudio.Bus.Hardware,seat?.31f:.24f,23f,.985f,.083f,cabin);
            }
        }

        private void LateUpdate()
        {
            if(member==null||squad==null||!squad.Initialized)return;
            if(visual==null&&Time.unscaledTime>=nextLookup)
            {
                nextLookup=Time.unscaledTime+2;
                var view=CreateVisual(PrecisionWeapons.Embedded(member)?Role.Rifle:member.Role,transform,FactionUniform.For(squad.Vehicle),FactionUniform.Special(squad.Spec));
                if(view!=null)
                {
                    Adopt(view);
                    Plugin.Log.LogInfo("Attached Blueprinter visual for "+member.Role+" to squad "+squad.Vehicle.persistentID.Id);
                }
            }
            FieldOperators.Present(member);
            int index=Array.IndexOf(squad.Members,member);
            Vector3 displacement=VisualDisplacement(index);
            float turn=Mathf.DeltaAngle(previousYaw,transform.eulerAngles.y);previousYaw=transform.eulerAngles.y;
            if(visual==null)return;
            var look=FactionUniform.For(squad.Vehicle);bool special=FactionUniform.Special(squad.Spec);
            if(factionVisual!=visual||factionLook!=look||factionSpecial!=special)
            {
                FactionUniform.Apply(visual,look,special);
                factionVisual=visual;factionLook=look;factionSpecial=special;
            }
            // Recovered members keep their live ground LODGroup aboard.
            // Its long-distance impostor is a standing rifleman, never seated.
            // Keep the close passenger rig and restore the distant LOD on exit.
            bool carried=squad.Mode==SquadMode.Carried;
            bool hideProxies=carried||crashRagdoll!=null;
            if(seatingProxiesHidden!=hideProxies&&standingProxies!=null)
            {
                foreach(var renderer in standingProxies)
                    if(renderer!=null)renderer.forceRenderingOff=hideProxies;
                seatingProxiesHidden=hideProxies;
            }
            bool crashVisible=crashRagdoll!=null;
            if(crashVisible&&!member.Model.Dead&&Time.time-crashBegan>.35f&&squad.Mode!=SquadMode.Ejected&&squad.Mode!=SquadMode.Carried)
            {
                // A surviving passenger keeps the pre-existing gameplay
                // journey, and gets their ordinary pose back when grounded/out.
                bool stillInside=squad.Mode==SquadMode.Deploying&&squad.Deployment!=null&&!squad.Deployment.Outside(index)||
                    squad.Mode==SquadMode.Paradropping&&squad.Flight!=null&&squad.Flight.Members[index].Phase==FlightPhase.Waiting||
                    squad.Mode==SquadMode.Boarding&&squad.Boarding!=null&&squad.Boarding.Phases[index]>=2&&squad.Boarding.Phases[index]<=5;
                if(!stillInside){Destroy(crashRagdoll.gameObject);crashRagdoll=null;crashVisible=false;}
            }
            bool visible=!crashVisible&&!member.Model.Dead&&member.Model.LOD.enabled;
            if(visual.activeSelf!=visible)visual.SetActive(visible);
            foreach(var r in originals)if(r!=null&&!r.forceRenderingOff)r.forceRenderingOff=true;
            weaponPose?.UpdateFlash();
            if(!visible||animation==null)
            {
                sight?.Hide();
                if(closeSampling)SetCloseSampling(false);
                return;
            }
            bool detached=FieldOperators.Pose(member,visual,animation,out var atControls);
            bool portable=!detached && (member.Role==Role.Mortar || AirDefense.HasCannon(squad.Spec,member.Role))
                && Emplacements.Deployed(squad,member,squad.WalkingSpeed);
            if(!portable)sight?.Hide();
            bool crossingDoor=!detached && rearDoor!=null &&
                (squad.Mode==SquadMode.Deploying||squad.Mode==SquadMode.Boarding);
            if(closeSampling&&(!portable&&!crossingDoor||!InfantryViewCache.DetailedPose(transform.position,Plugin.AnimationDistance.Value,member.Model.LOD.size)))
                SetCloseSampling(false);
            weaponPose?.OperatorVisibility(atControls||portable);
            if(detached)
            {
                if(!atControls)weaponPose?.Carry("Walk");
                current=null;
                return;
            }
            if(Time.unscaledTime>=nextCameraRefresh)
            {
                nextCameraRefresh=Time.unscaledTime+.5f;
                animationCamera=Camera.main;
            }
            // Still update the member's transform, networking and combat at
            // full rate; only skip expensive visual clip/blend/IK evaluation
            // for soldiers outside the configured animation distance.
            if(animationCamera!=null&&
                (animationCamera.transform.position-transform.position).sqrMagnitude>
                Plugin.AnimationDistance.Value*Plugin.AnimationDistance.Value)return;
            if(Plugin.OffscreenAnimationBudget.Value&&!InfantryViewCache.Visible(transform.position,Plugin.AnimationDistance.Value))return;
            // Ordinary distant walking is handled by the single-renderer low
            // LOD in SoldierModel. Only run imported clips and IK if the
            // detailed model is plausibly rendered (including optical zoom).
            if(!InfantryViewCache.DetailedPose(transform.position,Plugin.AnimationDistance.Value,member.Model.LOD.size))
            {
                if(closeSampling)SetCloseSampling(false);
                return;
            }
            // The first visible render may resample the crouch over our hand pose.
            if(portable||crossingDoor)SetCloseSampling(true);
            bool loading=member.Weapon is Gun visualGun && visualGun.GetAmmoLoaded()==0 && visualGun.GetReloadProgress()>0f;
            bool launcherReady=member.Secondary!=null&&
                (InfantryProjectiles.IsRocket(member.Secondary.info)||member.Secondary is MissileLauncher)&&
                ShortAT.Remaining(member.Secondary)>0&&!Emplacements.CrewServed(squad,member);
            bool hasTarget=member.Turret.GetTarget()!=null||member.SecondaryTurret?.GetTarget()!=null;
            bool watch=CanWatch(loading,hasTarget,displacement);
            if(!watch)viewRefresh=0;
            bool quietPose=leanWeight==0&&member.CoverPose==null&&!portable && proneBlend<=0f && !member.CombatProne && !loading && Time.time-lastShotAt>.25f && Plugin.IdleMaintenanceBudget.Value && squad.Mode==SquadMode.Ground && !squad.HasDestination &&
                Vector3.Dot(visual.transform.up,Vector3.up)>.999f &&
                CombatIdleBudget.Sleeping(squad) && displacement.sqrMagnitude<.00001f &&
                (weaponPose==null || weaponPose.AtLauncherRest(launcherReady)) &&
                !hasTarget;
            bool scan=watch&&BinocularLookout.Scan(squad,member,index)&&!launcherReady;
            if(!scan&&binocularLookout?.Raised==true)binocularLookout.Apply(false,weaponPose,animation);
            if(quietPose&&Time.time<nextQuietPose&&!scan)
            {
                if(watch)visual.transform.localRotation=Quaternion.RotateTowards(visual.transform.localRotation,LookoutRotation(index),42f*Time.deltaTime);
                return;
            }
            nextQuietPose=Time.time+.28f+(squad.Vehicle.persistentID.Id%7)*.01f;
            // Ignore vertical ramp/seat adjustments when selecting footstep clips.
            // In a moving carrier the world transform changes but a seated soldier
            // has no walking speed. Large frame-to-frame corrections must not drive
            // the imported rig at 4x speed and hyperextend its knee animation.
            displacement.y=0;
            float speed=squad.Mode==SquadMode.Carried?0f:Mathf.Min(6f,displacement.magnitude/Mathf.Max(Time.deltaTime,.001f));
            // Keep individual gait decisions stable across a fixed-step lull.
            // Heading, weapon safety and postures still read unfiltered speed.
            poseSpeed=Mathf.Lerp(poseSpeed,speed,1f-Mathf.Exp(-23f*Time.deltaTime));
            bool inTransfer=squad.Mode==SquadMode.Deploying||squad.Mode==SquadMode.Boarding;
            bool gettingIn=squad.Mode==SquadMode.Boarding;
            byte stage=squad.Boarding==null?(byte)0:squad.Boarding.Phases[index];
            bool outside=gettingIn?stage==0||stage==6||stage==7:
                squad.Deployment==null||squad.Deployment.Outside(index);
            bool groundVehicle=gettingIn?squad.Boarding?.GroundCarrier==true:squad.Deployment?.GroundCarrier==true;
            string clip=squad.Mode==SquadMode.Airborne?"Parachute":
                TransferStep(gettingIn,groundVehicle,!inTransfer||outside,poseSpeed);
            float stand=-1,brace=-1;
            if(clip=="ClimbIn"&&animation["ClimbIn"]==null)clip="Board";
            if(clip=="StepOut"&&animation["StepOut"]==null)clip="Dismount";
            if(clip=="Board"&&animation["Board"]==null)clip="Dismount";
            if(squad.Mode==SquadMode.Carried)clip=member.CabinStanding?"Idle":"Sit";
            if(squad.Mode==SquadMode.Boarding&&squad.Boarding!=null&&squad.Boarding.Phases[index]==4)clip=member.CabinStanding?"Idle":"Sit";
            bool boardingWalking=squad.Mode==SquadMode.Boarding&&squad.Boarding!=null&&squad.Boarding.Phases[index]!=4;
            if(boardingWalking)seatingArmed=true;
            bool seated=squad.Mode==SquadMode.Carried||squad.Mode==SquadMode.Boarding&&squad.Boarding!=null&&squad.Boarding.Phases[index]==4;
            if(seated&&seatingArmed){seatingArmed=false;if(!member.CabinStanding)sitStarted=Time.time;}
            if(!seated&&!boardingWalking)seatingArmed=false;
            if(seated&&!member.CabinStanding&&Time.time-sitStarted<DeploymentTempo.Duration(.71f))
            {
                float progress=Mathf.Clamp01((Time.time-sitStarted)/DeploymentTempo.Duration(.71f));
                if(animation["SeatDown"]!=null){clip="SeatDown";stand=progress;}
                else if(animation["StandUp"]!=null){clip="StandUp";stand=1-Mathf.SmoothStep(0,1,progress);}
            }
            if(squad.Mode==SquadMode.Deploying&&squad.Deployment!=null)
            {
                stand=squad.Deployment.StandProgress(index);
                if(stand<=0)clip="Sit";else if(stand<1)clip="StandUp";
            }
            if(squad.Mode==SquadMode.Deploying&&squad.Deployment!=null&&squad.Deployment.Covering(Array.IndexOf(squad.Members,member)))clip="Aim";
            if(squad.Mode==SquadMode.Paradropping&&squad.Flight!=null)
            {
                var passenger=squad.Flight.Members[index];
                switch(passenger.Phase)
                {
                    case FlightPhase.Waiting:
                        speed=passenger.CabinSpeed;stand=passenger.CabinStand;
                        clip=stand>0f&&stand<1f?"StandUp":speed>.2f?"Dismount":stand>=1f?"Idle":"Sit";
                        break;
                    case FlightPhase.Roping:clip="FastRope";break;
                    case FlightPhase.Falling:clip="Freefall";break;
                    case FlightPhase.Chute:
                        clip="Parachute";
                        if(passenger.Age>.45f&&animation["BraceLand"]!=null)
                        {
                            brace=strideSupport.Touchdown(transform.position,squad.Vehicle);
                            if(brace>0f)clip="BraceLand";
                        }
                        break;
                    case FlightPhase.Landing:clip="Land";break;
                    case FlightPhase.Assembling:clip=TransferStep(false,false,true,poseSpeed);break;
                    default:clip="Idle";break;
                }
            }
            if(brace<0f)strideSupport.LeavingCanopy();
            if(squad.Mode==SquadMode.ExternalLift){clip="FastRope";speed=0f;}
            bool ground=squad.Mode==SquadMode.Ground;
            bool guard=squad.Mode==SquadMode.Deploying && squad.Deployment!=null && squad.Deployment.Covering(index);
            bool assembled=squad.Mode==SquadMode.Paradropping && squad.Flight!=null && squad.Flight.CombatReady(index);
            bool combat=ground || guard || assembled;
            if (combat) ObserveShot();
            bool recentShot=Time.time-lastShotAt<.23f;
            bool crewPosition=Emplacements.CrewServed(squad,member) && Emplacements.Deployed(squad,member,speed);
            // The deployed mesh and sight use the same squad speed as the portable
            // equipment view, even when a formation slot is still settling.
            bool crew=portable;
            crewPosition|=portable;
            bool aim=combat && !crew && (guard || member.Turret.GetTarget()!=null || recentShot && !lastShotWasSecondary);
            bool activeLauncher=combat && (LauncherLoadout.SecondaryActive(member) || recentShot && lastShotWasSecondary);
            bool shoulder=activeLauncher||ground&&!aim&&!loading&&speed<.26f&&launcherReady;
            bool crouchRole=member.Role==Role.Rifle || member.Role==Role.Recon || member.Role==Role.Sniper ||
                member.Role==Role.Grenadier || member.Role==Role.Demolition || member.Role==Role.LightMachineGun ||
                member.Role==Role.MachineGun && !Emplacements.CrewServed(squad,member);
            bool reloading=ApplyReload(combat && !crew && !shoulder);
            if (crewPosition && !shoulder) clip=portable&&member.Role==Role.MachineGun&&animation["CrewAim"]!=null?"CrewAim":"Crouch";
            else if (combat && speed<.26f)
            {
                if (shoulder) clip="Shoulder";
                else if (ground && crouchRole && !reloading && (aim||squad.Combat.UnderFire||member.CoverPose!=null||watch&&LookoutCrouches(index)) &&
                    weaponPose!=null && (!aim||weaponPose.CanCrouch()))
                    clip="CombatCrouch";
                else clip=aim ? "Aim" : "LowReady";
            }
            if(ground&&Demolition.Planting(squad,member))clip="Crouch";
            // A supported prone hold is a separate animation. Reversing the
            // entry avoids a pop if an order arrives while going to ground.
            bool low=ground&&member.CombatProne&&!activeLauncher&&!crewPosition;
            bool authoredProne=animation["GoProne"]!=null&&animation["Prone"]!=null;
            proneBlend=ground?Mathf.MoveTowards(proneBlend,low?1f:0f,
                Time.deltaTime*(authoredProne?(low?1.54f:speed>.3f?3.7f:1.75f):4f)):0f;
            if(ground&&(low||proneBlend>.001f)&&!activeLauncher&&!crewPosition)
            {
                clip=authoredProne?(proneBlend>=.999f?"Prone":"GoProne"):"Aim";
                aim=true;shoulder=false;
            }
            bool turnAllowed=squad.Mode==SquadMode.Ground||squad.Mode==SquadMode.Deploying&&stand>=1||squad.Mode==SquadMode.Paradropping&&squad.Flight!=null&&squad.Flight.Members[index].Phase==FlightPhase.Waiting&&stand>=1;
            if(turnAllowed&&!watch&&speed<.18f&&Mathf.Abs(turn)>15f*Time.deltaTime&&clip!="Crouch"&&!portable&&!aim&&!shoulder&&!reloading&&animation[turn<0?"TurnLeft":"TurnRight"]!=null)clip=turn<0?"TurnLeft":"TurnRight";
            bool proceduralSeat=proceduralSeating&&Plugin.SeatedIKCorrection.Value&&
                (clip=="Sit"||clip=="StandUp"||clip=="Crouch"||clip=="Land");
            float seatedWeight=clip=="Sit"?1:clip=="StandUp"?1-Mathf.Clamp01(stand):clip=="Crouch"?.50f:clip=="Land"?.35f:0;
            if(proceduralSeat)clip="Idle"; // Prevent the broken baked seated transforms from competing.
            if(animation[clip]==null&&clip=="Sit")clip="Crouch";
            TransitionSound(clip);
            SelectBaseClip(clip);
            if(clip=="BraceLand")
            {
                var state=animation[clip];state.speed=0f;
                state.normalizedTime=brace;animation.Sample();
            }
            if(clip=="GoProne")
            {
                var state=animation[clip];state.speed=0f;state.normalizedTime=proneBlend;
                animation.Sample();
            }
            if(movingLauncher!=null)
            {
                bool overlay=activeLauncher&&speed>=.26f;
                bool playing=animation.IsPlaying(movingLauncher.name);
                if(overlay&&!playing)animation.CrossFade(movingLauncher.name,.10f);
                else if(!overlay&&playing)animation.Stop(movingLauncher.name);
            }
            if((clip=="StandUp"||clip=="SeatDown")&&animation[clip]!=null){animation[clip].speed=0;animation[clip].normalizedTime=stand;animation.Sample();}
            if (clip=="Land" && squad.Flight!=null && animation[clip]!=null)
            {
                animation[clip].speed=0;
                animation[clip].normalizedTime=Mathf.Clamp01(squad.Flight.Members[index].Age/AirDrop.LandingDuration);
                animation.Sample();
            }
            bool stepping=clip=="Walk"||clip=="Run"||clip=="Dismount"||clip=="Board"||clip=="StepOut"||clip=="ClimbIn";
            if(stepping&&animation[clip]!=null)
            {
                float advanced=footstepPhase+StepSupport.Advance(clip,displacement.magnitude,Time.deltaTime);
                if(Mathf.FloorToInt(advanced*2f)!=Mathf.FloorToInt(footstepPhase*2f) && !member.CombatProne &&
                    (ground||squad.Mode==SquadMode.Boarding||squad.Mode==SquadMode.Deploying||
                        squad.Flight!=null&&(squad.Flight.Members[index].Phase==FlightPhase.Waiting||
                        squad.Flight.Members[index].Phase==FlightPhase.Assembling))&&!Motorbikes.Riding(squad))
                    InfantryFootsteps.Plant(transform.position,animationCamera,previousMotionFrame!=0,clip=="Run",UrbanShelter.Inside(squad,index));
                footstepPhase=Mathf.Repeat(advanced,1f);
                animation[clip].speed=0f;
                animation[clip].normalizedTime=footstepPhase;
                animation.Sample();
            }
            // Native turret yaw remains authoritative; the model follows it while grounded.
            var desired=Quaternion.identity;
            if(squad.Mode==SquadMode.Ground)
            {
                var flat=displacement;flat.y=0;
                if(speed>.2f&&flat.sqrMagnitude>.000001f)desired=Quaternion.Inverse(transform.rotation)*Quaternion.LookRotation(flat);
                else if(activeLauncher&&member.SecondaryTurret!=null)desired=Quaternion.Euler(0,Mathf.DeltaAngle(transform.eulerAngles.y,member.SecondaryTurret.transform.eulerAngles.y),0);
                else if(member.Turret!=null&&member.Turret.GetTarget()!=null)
                    desired=Quaternion.Euler(0,Mathf.DeltaAngle(transform.eulerAngles.y,member.Turret.transform.eulerAngles.y),0);
                else if(watch)desired=LookoutRotation(index);
                else if(!squad.Combat.UnderFire&&!squad.HasDestination)
                {
                    // A soldier can land while outside the animation budget.
                    // Retaining the last freefall root pitch here left living
                    // stationary soldiers lying face-down indefinitely.
                    var facing=visual.transform.localRotation*Vector3.forward;facing.y=0;
                    desired=facing.sqrMagnitude>.001f?Quaternion.LookRotation(facing):Quaternion.Euler(0,visual.transform.localEulerAngles.y,0);
                }
            }
            float lean=ground&&speed<.25f&&!shoulder&&!crewPosition&&proneBlend==0f?member.CoverPose?.Lean??0f:0f;
            leanWeight=ground?Mathf.MoveTowards(leanWeight,lean,Time.deltaTime*6f):0f;
            if(proneBlend>0f&&!authoredProne)
            {
                desired=Quaternion.Slerp(desired,desired*Quaternion.Euler(77f,0f,0f),Mathf.SmoothStep(0f,1f,proneBlend));
                visual.transform.localPosition=Vector3.up*(.29f*proneBlend);
            }
            else if(!portable)
            {
                var place=Vector3.zero;
                visual.transform.localPosition=ground&&sight!=null?Vector3.MoveTowards(visual.transform.localPosition,place,Time.deltaTime*2.7f):place;
            }
            if(!portable)visual.transform.localRotation=Quaternion.RotateTowards(visual.transform.localRotation,desired,(proneBlend>0f?240f:watch?42f:180f)*Time.deltaTime);
            if(squad.Mode==SquadMode.Paradropping&&squad.Flight!=null)
            {
                var flight=squad.Flight.Members[index];
                var canopy=squad.Flight.CanopyFor(index);
                float pitch=flight.Phase==FlightPhase.Falling?85:flight.Phase==FlightPhase.Chute?Mathf.Lerp(85,0,Mathf.Clamp01(flight.Age/.35f)):0;
                float bank=0f;
                if(squad.Flight.JumpMode>0&&flight.Phase==FlightPhase.Falling)
                {
                    float horizontal=ParaFlight.Horizontal(flight.Velocity).magnitude;
                    float dive=Mathf.Atan2(Mathf.Max(0,-flight.Velocity.y),Mathf.Max(1f,horizontal))*Mathf.Rad2Deg;
                    pitch=Mathf.Lerp(78f,116f,Mathf.InverseLerp(20f,70f,dive));
                    bodyGlideBank=Mathf.Lerp(bodyGlideBank,Mathf.Clamp(-turn/Mathf.Max(Time.deltaTime,.02f)*.3f,-25f,25f),Time.deltaTime*6f);
                    bank=bodyGlideBank;
                }
                else if(squad.Flight.JumpMode>0&&flight.Phase==FlightPhase.Chute&&canopy!=null)
                {
                    float slope=Mathf.Atan2(Mathf.Max(0,-flight.Velocity.y),Mathf.Max(1f,ParaFlight.Horizontal(flight.Velocity).magnitude))*Mathf.Rad2Deg;
                    pitch=Mathf.Lerp(72f,Mathf.Clamp(4f+(slope-12f)*.35f,0f,25f),Mathf.SmoothStep(0f,1f,Mathf.Clamp01(flight.Age/.55f)));
                    bank=canopy.BankAngle*.56f;
                }
                if(flight.Phase!=FlightPhase.Waiting)visual.transform.localRotation=Quaternion.Euler(pitch,0,bank);
            }
            if(inTransfer&&groundVehicle&&!combat)
            {
                if(!stepping)animation.Sample();
                DuckThroughHatch(!outside,gettingIn);
            }
            else doorBend=0;
            if (weaponPose!=null)
            {
                if (combat)
                {
                    animation.Sample();
                    if(proneBlend>0f&&!authoredProne)PoseProne(proneBlend,(index&1)==0);
                    // Sample the base rig before bending the spine and before hand IK.
                    // Root, pelvis and both feet stay on the walk surface.
                    if(jacket!=null&&Mathf.Abs(leanWeight)>.001f)
                    {
                        var axis=visual.transform.forward;
                        jacket.rotation=Quaternion.AngleAxis(-22f*leanWeight,axis)*jacket.rotation;
                        if(headBone!=null)headBone.rotation=Quaternion.AngleAxis(12f*leanWeight,axis)*headBone.rotation;
                    }
                    float kick=recentShot ? RecoilDistance()*Mathf.Exp(-22f*(Time.time-lastShotAt)) : 0f;
                    weaponPose.Apply(aim,shoulder,reloading,crew,recentShot&&lastShotWasSecondary,kick,activeLauncher,
                        speed,reloading ? reload.normalizedTime : 0f,clip=="GoProne"&&!recentShot&&proneBlend>.19f&&proneBlend<.81f);
                }
                else if (!combat) weaponPose.Carry(clip);
            }
            if(ropePose!=null&&squad.Mode==SquadMode.Paradropping&&squad.Flight!=null&&squad.Flight.JumpMode>0&&
                squad.Flight.Members[index].Phase==FlightPhase.Chute)
            {
                var canopy=squad.Flight.CanopyFor(index);
                if(canopy!=null){animation.Sample();ropePose.Parachute(canopy,visual.transform);}
            }
            if(ropePose!=null)
            {
                bool gripping=PhysicalRopes.MemberGrip(squad,index,out var ropeGrip,out var ropeTangent);
                if(!gripping&&Stabo.MemberGrip(squad,index,out ropeGrip))
                {gripping=true;ropeTangent=Vector3.down;}
                if(gripping)
                {
                    animation.Sample();
                    weaponPose?.SlingPrimary();
                    ropePose.Apply(ropeGrip,ropeTangent,transform.forward,transform.right);
                }
            }
            // All sampling and arm IK are now complete. Adjust only lower
            // limb rotations. Frame and mocap corrections cannot move the root.
            if(stepping&&!Motorbikes.Riding(squad))
                strideSupport.Adjust(visual.transform,leftThigh,leftShin,leftFoot,rightThigh,rightShin,rightFoot,
                    footstepPhase,clip,previousMotionFrame!=0,animationCamera,groundVehicle?rearDoor:null);
            // Apply after legacy Animation and visual-root orientation, late in
            // the frame. Do not alter native hitboxes, damage or walk animations.
            if(proceduralSeat)
            {
                // Animation culling may stop updating bone tracks. Explicit
                // rest sampling keeps corrections from accumulating every frame.
                if(animation["Idle"]!=null){animation["Idle"].time=0;animation.Sample();}
                PoseSeated(seatedWeight);
            }
            if(portable&&weaponPose!=null)
            {
                if(sight==null)sight=new PortableControls(member,visual.transform);
                sight.Apply(visual.transform,weaponPose,Time.time-lastShotAt,member.Turret?.transform);
            }
            if (quietPose && !scan && fadingBase==null &&
                (clip=="Idle" || clip=="Crouch" || clip=="CombatCrouch" || clip=="LowReady" || clip=="Shoulder"))
            {
                if (weaponPose==null || !combat) animation.Sample();
                animation.Stop();
            }
            spotterPose?.Apply(weaponPose,animation);
            if(scan&&binocularLookout==null)binocularLookout=new BinocularLookout(visual.transform);
            binocularLookout?.Apply(scan,weaponPose,animation);
        }
    }
    internal sealed class FallenAppearance : MonoBehaviour
    {
        private Animation animation;
        private AnimationState collapse;
        private GlobalPosition at;
        private Quaternion yaw;
        private float began,side,duration,settleHeight;
        private Quaternion ground=Quaternion.identity;
        private bool fromProne,articulated,impacted;
        internal void Initialize(Animation value,bool prone,float fallSide)
        {
            animation=value;
            articulated=value["ProneDeath"]!=null;
            collapse=value[prone&&articulated?"ProneDeath":"Death"];
            collapse.speed=0f;
            at=transform.position.ToGlobalPosition();
            yaw=transform.rotation;
            if(articulated&&Physics.Raycast(transform.position+Vector3.up*.27f,Vector3.down,out var hit,.52f,
                PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore)&&hit.normal.y>.65f)
            {
                // A single support sample follows the local slope. The stand-in
                // has no colliders and cannot interact with living members.
                settleHeight=Mathf.Clamp(hit.point.y-transform.position.y-.035f,-.084f,.032f);
                ground=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,hit.normal),35f);
            }
            fromProne=prone;
            duration=prone?.48f:1.04f;
            side=fallSide;
            began=Time.time;
            Update();
        }
        private void Update()
        {
            if(animation==null)return;
            float t=Mathf.Clamp01((Time.time-began)/duration);
            var sideLean=Mathf.SmoothStep(0f,1f,t);
            if(articulated)
            {
                collapse.normalizedTime=t;
                var settle=fromProne?sideLean:Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.39f,.79f,t));
                transform.SetPositionAndRotation(at.ToLocalPosition()+yaw*Vector3.right*(.041f*side*sideLean)+Vector3.up*(settleHeight*settle),
                    Quaternion.Slerp(Quaternion.identity,ground,settle)*yaw*Quaternion.Euler(0f,side*16f*sideLean,side*1.35f*sideLean));
                if(!impacted && t>=(fromProne?.51f:.68f))
                {
                    impacted=true;
                    FieldAudio.Play(fromProne?Recording.Cloth:Recording.Pack,transform.position,FieldAudio.Bus.Hardware,.36f,30f,1f,.07f);
                }
            }
            else
            {
                float sink=fromProne?1f:Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.10f,.85f,t));
                collapse.normalizedTime=fromProne?Mathf.Lerp(.70f,1f,t):sink;
                transform.SetPositionAndRotation(at.ToLocalPosition()+yaw*Vector3.right*(.27f*side*sideLean)+
                    Vector3.up*(.19f*sink),yaw*Quaternion.Euler(0,side*11f*sideLean,side*29f*sideLean));
            }
            animation.Sample();
            if(t<1f)return;
            // Finish once even off-screen, then hold the pose without sampling
            // a skeleton every frame for the entire corpse lifetime.
            animation.enabled=false;
            foreach(var renderer in GetComponentsInChildren<SkinnedMeshRenderer>(true))renderer.updateWhenOffscreen=false;
            GetComponent<LODGroup>().RecalculateBounds();enabled=false;
        }
    }
}


