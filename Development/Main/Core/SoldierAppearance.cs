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
        private int memberSlot;
        private bool fullPoseRequired,resetLodWhenVisible;
        private Renderer detailWitness;
        private FieldDetail fieldDetail;
        private float modelSize;
        private Renderer[] standingProxies;
        private bool seatingProxiesHidden;
        private GameObject factionVisual;private InfantryFactionLook factionLook;private bool factionSpecial;
        private Vector3 previous,previousDatum;
        private Unit motionCarrier;
        private Aircraft boardingAircraft;
        private uint boardingCarrierId;
        private GroundTransportHatch rearDoor;
        private CompactPassage compactCabin;
        private Transform jacket;
        private float doorBend;
        private uint motionCarrierId,previousMotionFrame;
        private float footstepPhase,poseSpeed;
        private readonly StepSupport strideSupport=new StepSupport();
        private SoldierSound sounds;
        private float nextShiftSound;
        private string lastSeatMotion;
        private float nextLookup,previousYaw;
        private bool hasProneClips;
        private static int rigFrame=-1,rigStarts;
        // The procedural walker already exists. Limit background construction
        // bursts without delaying nearby, zoomed or transferring soldiers.
        private bool CanBuildRig()
        {
            if(squad.Mode!=SquadMode.Ground||FieldOperators.Detached(member))return true;
            if(rigFrame!=Time.frameCount){rigFrame=Time.frameCount;rigStarts=0;}
            if(rigStarts<4){rigStarts++;return true;}
            return InfantryViewCache.DetailedPose(transform.position,float.MaxValue,2.8f);
        }
        private string current,fadingBase;
        private float baseFadeUntil;
        private float lastPrimaryShot,lastSecondaryShot,nextShotPoll,nextQuietPose;
        private float lastShotAt=-100f;
        private float observedPrimary=-10f,observedSecondary=-10f;
        private bool NewGunCue
        {
            get
            {
                // Native gun events can fall just after LateUpdate. Keep
                // the wake flag through the next presentation pass as well.
                if(unchecked((uint)(Time.frameCount-member.ReportFrame))<=1u)return true;
                var f=member.RemoteEffects;
                return f!=null&&((f.Primary>observedPrimary&&Time.time-f.Primary<.2f)||
                        (f.Secondary>observedSecondary&&Time.time-f.Secondary<.2f));
            }
        }
        private bool lastShotWasSecondary;
        private AnimationState recoil,reload;
        private Transform pelvisBone,leftThigh,leftShin,leftFoot,rightThigh,rightShin,rightFoot,headBone;
        private bool proceduralSeating;
        private RopeGripPose ropePose;
        private PortableControls sight;
        private bool closeSampling;
        private float poseSamplingUntil;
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
            memberSlot=Array.IndexOf(owner.Members,soldier);
            sounds=default;
            footstepPhase=Mathf.Repeat(memberSlot*.137f,1f);
            previous=transform.position;previousDatum=Datum.originPosition;
            previousYaw=transform.eulerAngles.y;
            lastPrimaryShot=F.Get<float>(member.Weapon,"lastFired");
            lastSecondaryShot=member.Secondary==null ? 0 : F.Get<float>(member.Secondary,"lastFired");
            member.Model.CustomDeathVisual=DeathVisual;
        }
        private float farPose,farYaw;
        private void DistantLookout(Vector3 displacement,int index)
        {
            var rig=member.Model;
            if(rig.DistantPose>=0){farPose=farYaw=0;return;}
            bool observing=squad.SettledIdle&&CanWatch(false,false,displacement);
            if(!observing&&farPose==0&&farYaw==0&&rig.DistantDown==0&&rig.DistantYaw==0)return;
            float seed=squad.Vehicle.persistentID.Id%13;
            float bearing=squad.transform.eulerAngles.y+(360f/squad.Members.Length)*(index+.5f)+seed*2f;
            float sweep=Mathf.Sin(Time.time*.53f+index*1.71f+seed)*12f;
            float yaw=observing?Mathf.DeltaAngle(transform.eulerAngles.y,bearing+sweep):0;
            farYaw=Mathf.MoveTowardsAngle(farYaw,yaw,Time.deltaTime*55f);
            farPose=Mathf.MoveTowards(farPose,observing&&LookoutCrouches(index)?1f:0f,Time.deltaTime*2.7f);
            SoldierModel.WatchDistant(rig,Mathf.RoundToInt(farPose*4),farYaw);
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
                rig=SquadVisual(squad.Spec,member.Role,transform,FactionUniform.For(squad.Vehicle),FactionUniform.Special(squad.Spec));
                if(rig==null)return;
                var pose=rig.GetComponentInChildren<Animation>();if(pose!=null&&pose["Idle"]!=null){pose.Play("Idle");pose.Sample();pose.Stop();}
            }
            try{crashRagdoll=CrashRagdollVisual.Spawn(rig,carrier,transform,seat);}
            finally{if(temporary&&rig!=null)Destroy(rig);}
            if(crashRagdoll==null)return;
            crashBegan=Time.time;
            if(visual!=null)visual.SetActive(false);
        }
        internal void ReturnedToDuty()
        {
            // The death animation can take the whole rig and detach both LODs.
            // Reuse the distant proxies until a fresh detailed rig is adopted.
            nextLookup=0;previous=transform.position;previousDatum=Datum.originPosition;
            previousYaw=transform.eulerAngles.y;
            current=fadingBase=null;poseSpeed=proneBlend=0;
            if(visual||standingProxies==null||standingProxies.Length==0)return;
            foreach(var r in standingProxies)if(r)r.forceRenderingOff=false;
            seatingProxiesHidden=false;
            var group=member.Model.LOD;
            if(group)
            {
                group.SetLODs(new[]{new LOD(SoldierModel.DetailedLODHeight,System.Array.Empty<Renderer>()),
                    new LOD(SoldierModel.DistantLODHeight,standingProxies)});
                group.RecalculateBounds();
            }
        }
        private bool DeathVisual(bool leaveBody)
        {
            if(leaveBody&&squad!=null&&squad.Initialized&&squad.Mode==SquadMode.Ground)
                FieldReactions.Say(squad,memberSlot,transform,Reaction.Groan);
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
                // On death the member no longer uses the render-only child.
                // Hand that skeleton to the fall instead of cloning over 100
                // objects and leaving the original dormant under a dead member.
                // Native hitboxes, unit parts and weapon logic stay with the unit.
                var corpse=visual;
                bool transfer=member.Model.Dead && corpse.transform.parent==transform &&
                    !Motorbikes.Is(squad.Spec) && member.Model.LOD && !member.Model.LOD.enabled;
                if(transfer)
                {
                    if(standingProxies!=null)
                        foreach(var p in standingProxies)if(p)p.forceRenderingOff=true;
                    member.Model.LOD.SetLODs(Array.Empty<LOD>());
                    corpse.transform.SetParent(null,true);
                    corpse.transform.SetPositionAndRotation(transform.position,yaw);
                    visual=factionVisual=null;
                }
                else corpse=UnityEngine.Object.Instantiate(visual,transform.position,yaw);
                member.Model.Fallen=corpse;
                corpse.name="Animated fallen infantry";corpse.SetActive(true);
                var death=transfer?animation:corpse.GetComponentInChildren<Animation>();
                death.enabled=true;death.Stop();death.cullingType=AnimationCullingType.AlwaysAnimate;
                string fall=proneBlend>.60f&&death["ProneDeath"]!=null?"ProneDeath":"Death";
                death[fall].layer=0;death[fall].weight=1;death[fall].wrapMode=WrapMode.ClampForever;death.Play(fall);
                var draw=corpse.GetComponentsInChildren<Renderer>(true);
                foreach(var renderer in draw)
                {
                    renderer.enabled=true;renderer.forceRenderingOff=false;
                    if(renderer is SkinnedMeshRenderer skin)skin.updateWhenOffscreen=true;
                }
                var lod=corpse.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.003f,draw)});lod.RecalculateBounds();
                var cloth=standingProxies!=null&&standingProxies.Length>0&&standingProxies[0]!=null?
                    standingProxies[0].sharedMaterial:null;
                corpse.AddComponent<FallenAppearance>().Initialize(death,proneBlend>.6f,
                    (Array.IndexOf(squad.Members,member)&1)==0?1f:-1f,cloth);
                UnityEngine.Object.Destroy(corpse,Plugin.CorpseSeconds.Value);
            }
            if(visual!=null)visual.SetActive(false);
            return true;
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
            WeaponDressing.Launcher(view,name);
            view.AddComponent<LauncherScaleGuard>().Bind(name);return view;
        }
        private static readonly Dictionary<Role,Mesh> headlessMeshes=new Dictionary<Role,Mesh>();
        private static readonly Dictionary<Role,Mesh> weaponMeshes=new Dictionary<Role,Mesh>();
        private static readonly Dictionary<Role,Mesh> trimMeshes=new Dictionary<Role,Mesh>();
        private static readonly Dictionary<Role,Mesh> kitMeshes=new Dictionary<Role,Mesh>();
        internal static GameObject CreateVisual(Role role,Transform parent,InfantryFactionLook faction=InfantryFactionLook.Unknown,bool special=false)
            =>BuildVisual(role,parent,faction,special,false);

        // Allocate the same primary mesh at the seat, on handoff and in the
        // field. Keep the team sniper on the heavier rig and the embedded
        // marksman on the shorter, articulated rifle rig.
        internal static GameObject SquadVisual(TeamSpec spec,Role role,Transform parent,InfantryFactionLook faction,bool special)
        {
            bool marksman=role==Role.Sniper&&spec.Key!="SNIPER_TEAM"&&spec.Key!="SOLO_SNIPER";
            bool dmr=marksman||spec.Key=="PARA_AT"||spec.Key=="PARATROOPER"&&role==Role.Rifle;
            return BuildVisual(marksman?Role.Rifle:role,parent,faction,special,dmr);
        }

        private static GameObject BuildVisual(Role role,Transform parent,InfantryFactionLook faction,bool special,bool dmr)
        {
            var prefab=Prefab(role);
            if(prefab==null)return null;
            var visual=UnityEngine.Object.Instantiate(prefab,parent,false);
            if(Plugin.IbisBodyModels?.Value==true)
            {
                var equipmentRole=role;
                role=VisualRole(role);
                if(!weaponMeshes.TryGetValue(role,out var weapons))
                    weaponMeshes[role]=weapons=BundleAsset<Mesh>("/"+role+"_IbisWeapons.asset");
                if(!kitMeshes.TryGetValue(role,out var kit))
                    kitMeshes[role]=kit=BundleAsset<Mesh>("/"+role+"_IbisKit.asset");
                if(!trimMeshes.TryGetValue(role,out var trim))
                    trimMeshes[role]=trim=BundleAsset<Mesh>("/"+role+"_IbisTrim.asset");
                if(IbisBodyRig.TryAttach(visual,weapons,kit,trim,equipmentRole,dmr)){GarmentRefinement.Apply(visual);FactionUniform.Apply(visual,faction,special);return visual;}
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
        private float proneBlend;
        private WeaponAimPose cabinWeapon;
        internal void AdoptFromCabin(GameObject value,WeaponAimPose pose)
        {
            cabinWeapon=pose;
            try{Adopt(value);}finally{cabinWeapon=null;}
        }
        internal void Adopt(GameObject value)
        {
            if(visual!=null&&visual!=value)UnityEngine.Object.Destroy(visual);
            var levels=member.Model.LOD.GetLODs();
            var distant=levels.Length>1?levels[levels.Length-1].renderers:new Renderer[0];
            standingProxies=distant;
            seatingProxiesHidden=false;
            var crew=Emplacements.CrewServed(squad,member)?member.Model.Tripod.GetComponentsInChildren<Renderer>(true):new Renderer[0];
            var originals=member.Model.Details.Where(g=>g!=null).SelectMany(g=>g.GetComponentsInChildren<Renderer>(true)).Distinct().Where(r=>!distant.Contains(r)&&!crew.Contains(r)).ToArray();
            // Only the original procedural body is retired. The distant gait
            // and the carried weapon station retain their own lifecycle.
            foreach(var r in originals)if(r!=null)r.forceRenderingOff=true;
            member.Model.DetailedRig=true;
            Motorbikes.Adopt(value,squad,member);
            visual=value;FactionUniform.Apply(visual,FactionUniform.For(squad.Vehicle),FactionUniform.Special(squad.Spec));visual.name="Blueprinter soldier visual";visual.transform.SetParent(transform,false);
            visual.transform.localPosition=Vector3.zero;visual.transform.localRotation=Quaternion.identity;visual.transform.localScale=Vector3.one;
            animation=visual.GetComponentInChildren<Animation>();
            if(animation!=null)animation.cullingType=AnimationCullingType.BasedOnRenderers;
            hasProneClips=animation!=null&&animation["GoProne"]!=null&&animation["Prone"]!=null;
            using var bones=SoldierRigIndex.Open(visual);
            pelvisBone=bones["Pelvis"];
            headBone=bones["Head"];
            leftThigh=bones["Thigh_L"];leftShin=bones["Shin_L"];leftFoot=bones["Foot_L"];
            rightThigh=bones["Thigh_R"];rightShin=bones["Shin_R"];rightFoot=bones["Foot_R"];
            proceduralSeating=(animation==null||animation["FastRope"]==null)&&pelvisBone!=null&&leftThigh!=null&&leftShin!=null&&leftFoot!=null&&rightThigh!=null&&rightShin!=null&&rightFoot!=null;
            if (animation!=null)
            {
                var spine=bones["Spine"];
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
            ropePose=new RopeGripPose(visual,bones);
            weaponPose=cabinWeapon??new WeaponAimPose(visual,member,bones);
            if(cabinWeapon!=null)weaponPose.BindMember(member);
            spotterPose=new SpottingScopePose(visual,member,bones);
            var detailed=visual.GetComponentsInChildren<Renderer>(true).Concat(crew).ToArray();
            fieldDetail.Bind(detailed);
            detailWitness=Array.Find(detailed,r=>r!=null&&r.name=="Ibis animated native body")??
                Array.Find(detailed,r=>r is SkinnedMeshRenderer);
            member.Model.LOD.SetLODs(distant.Length>0 ? new[]{new LOD(SoldierModel.DetailedLODHeight,detailed),new LOD(SoldierModel.DistantLODHeight,distant)} :
                new[]{new LOD(SoldierModel.DistantLODHeight,detailed)});
            member.Model.LOD.RecalculateBounds();
            // The common 2.8 m envelope includes a long gun and a stride.
            // Never let an imported accessory decide when the whole soldier switches.
            modelSize=2.8f;
            var group=member.Model.LOD;
            var scale=group.transform.lossyScale;
            group.size=modelSize/Mathf.Max(.001f,Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
            group.localReferencePoint=group.transform.InverseTransformPoint(transform.position+transform.up*.89f);
            fullPoseRequired=false;
            // Pooled and just-spawned bodies can receive the rig before the
            // native group is enabled. Unity rejects ForceLOD in that state.
            // Apply the desired level on the first visible frame instead.
            resetLodWhenVisible=!group.enabled||!group.gameObject.activeInHierarchy;
            if(!resetLodWhenVisible)group.ForceLOD(-1);
            previous=transform.position;previousDatum=Datum.originPosition;current=null;
        }
        private void SelectBaseClip(string clip)
        {
            var state=animation[clip];
            if (state==null) return;
            if (clip!=current)
            {
                bool groundPosture=squad.Mode==SquadMode.Ground&&
                    (current=="LowReady"||current=="Idle"||current=="CombatCrouch"||current=="Crouch"||current=="Aim"||current=="GoProne"||current=="Prone")&&
                    (clip=="Aim"||clip=="LowReady"||clip=="Idle"||clip=="CombatCrouch"||clip=="Crouch"||clip=="GoProne"||clip=="Prone");
                // Sleeping rigs pause their base animation. Restart the old
                // sampled posture before crossfading so a wake cannot snap.
                if(groundPosture&&!animation.IsPlaying(current)&&animation[current]!=null)animation.Play(current);
                if (fadingBase!=null && fadingBase!=clip) animation.Stop(fadingBase);
                if (current!=null && animation.IsPlaying(current) && clip!="Sit")
                {
                    fadingBase=current;
                    float duration=clip=="Freefall"?.31f:clip=="Parachute"&&current=="Freefall"?.43f:
                        groundPosture?(clip=="Prone"||current=="Prone"?.18f:.29f):.14f;
                    baseFadeUntil=Time.time+duration+.02f;
                    animation.CrossFade(clip,duration);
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

        private void ObserveShot(bool simplified=false)
        {
            if (Time.time<nextShotPoll&&!NewGunCue) return;
            nextShotPoll=Time.time+.025f;
            float primary=F.Get<float>(member.Weapon,"lastFired");
            float secondary=member.Secondary==null ? 0 : F.Get<float>(member.Secondary,"lastFired");
            bool primaryFired=primary>lastPrimaryShot && Time.timeSinceLevelLoad-primary<.2f;
            bool secondaryFired=secondary>lastSecondaryShot && Time.timeSinceLevelLoad-secondary<.2f;
            lastPrimaryShot=primary;
            lastSecondaryShot=secondary;
            var remote=member.RemoteEffects;
            if(remote!=null)
            {
                // Both authoritative gun cues and native RPCs share a clock
                // local to this renderer. Never change Gun.lastFired.
                primaryFired=remote.Primary>observedPrimary&&Time.time-remote.Primary<.2f;
                secondaryFired=remote.Secondary>observedSecondary&&Time.time-remote.Secondary<.2f;
                observedPrimary=primary=remote.Primary;
                observedSecondary=secondary=remote.Secondary;
            }
            if (!primaryFired && !secondaryFired) return;
            lastShotAt=Time.time;
            lastShotWasSecondary=secondaryFired && (!primaryFired || secondary>=primary);
            if (recoil!=null&&!simplified)
            {
                recoil.time=0;
                animation.CrossFade("Fire",.025f);
            }
            if(lastShotWasSecondary||member.Role!=Role.Mortar&&!Emplacements.CrewServed(squad,member))
            {
                if(simplified)weaponPose?.DistantShot(lastShotWasSecondary);
                else weaponPose?.Shot(lastShotWasSecondary);
            }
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
            float left=eligible ? ReplicaFire.Countdown(member,gun) : 0f;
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
                if(cue==Recording.MagOut)FieldReactions.Say(squad,memberSlot,transform,Reaction.Reload);
                if(cue!=Recording.Count)FieldAudio.Play(cue,transform.position+Vector3.up,FieldAudio.Bus.Hardware,.245f,28f,1,.045f,follow:transform);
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
            // The camera can shift the local world by a kilometre in a
            // single frame. Preserve the true centimetres travelled and
            // keep both feet pinned. Cabin coordinates are already local.
            if(reference==null)
            {
                var origin=Datum.originPosition;
                var offset=origin-previousDatum;
                if(!changed&&offset.sqrMagnitude>0)
                {
                    previous+=offset;
                    strideSupport.Rebase(offset);
                }
                previousDatum=origin;
            }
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
            if(current==next||current==null||!sounds.Near)return;
            bool cabin=previousMotionFrame!=0;
            var at=transform.position+Vector3.up*.89f;
            // Freefall, openings, ropes and touchdown use FlightPhase so a
            // skipped or blended pose cannot swallow a physical event.
            if(next=="StandUp"&&cabin)
            {
                FieldReactions.Say(squad,memberSlot,transform,Reaction.Ready,true);
                FieldAudio.Play(Recording.Buckle,at,FieldAudio.Bus.Hardware,.21f,19,.98f,.15f,true,follow:transform);
            }
            if(next=="Crouch"||next=="GoProne"||current=="GoProne")
            {
                FieldAudio.Play(Recording.Fabric,at,FieldAudio.Bus.Clothing,next=="GoProne"?.26f:.13f,17f,.96f,.24f,cabin,follow:transform);
            }
            if(next=="StandUp"||next=="SeatDown"||next=="ClimbIn"||next=="StepOut"||next=="GoProne")
            {
                if(lastSeatMotion==next&&Time.time<nextShiftSound)return;
                lastSeatMotion=next;nextShiftSound=Time.time+.75f;
                bool seat=next=="SeatDown"||next=="StepOut";
                FieldAudio.Play(seat?Recording.Pack:Recording.RigShift,at,FieldAudio.Bus.Hardware,seat?.31f:.24f,23f,.985f,.083f,cabin,follow:transform);
            }
        }

        private void LateUpdate()
        {
            if(member==null||squad==null||!squad.Initialized)return;
            // Do not request a new detailed rig after handing off the old one.
            if(member.Model.Dead&&visual==null)return;
            if(visual==null&&Time.unscaledTime>=nextLookup&&CanBuildRig())
            {
                nextLookup=Time.unscaledTime+2;
                var view=SquadVisual(squad.Spec,member.Role,transform,FactionUniform.For(squad.Vehicle),FactionUniform.Special(squad.Spec));
                if(view!=null)Adopt(view);
            }
            FieldOperators.Present(member);
            if(memberSlot<0||memberSlot>=squad.Members.Length||squad.Members[memberSlot]!=member)
                memberSlot=Array.IndexOf(squad.Members,member);
            if(memberSlot<0)return;
            int index=memberSlot;
            uint oldFrame=previousMotionFrame;
            Vector3 displacement=VisualDisplacement(index);
            // A banking or turning aircraft moves everyone aboard together.
            // Don't play pivot steps and clothing rustles for that movement.
            float yaw=motionCarrier!=null&&motionCarrier is Aircraft?
                (Quaternion.Inverse(motionCarrier.transform.rotation)*transform.rotation).eulerAngles.y:
                transform.eulerAngles.y;
            float turn=oldFrame==previousMotionFrame?Mathf.DeltaAngle(previousYaw,yaw):0f;previousYaw=yaw;
            sounds.Track(squad,member,index,transform,displacement,turn,previousMotionFrame!=0,motionCarrier is Aircraft);
            if(visual==null)return;
            var look=squad.VisualFaction();bool special=FactionUniform.Special(squad.Spec);
            if(factionVisual!=visual||factionLook!=look||factionSpecial!=special)
            {
                FactionUniform.Apply(visual,look,special);
                MarchingSilhouette.Dress(standingProxies,look,special);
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
            bool mainTarget=member.Turret.GetTarget()!=null;
            bool otherTarget=member.SecondaryTurret?.GetTarget()!=null;
            bool hasTarget=mainTarget||otherTarget;
            float countdown=ReplicaFire.Countdown(member,member.Weapon as Gun);
            bool gunCue=NewGunCue;
            bool loading=countdown>0f;
            // Do not pay for hundreds of full skinned rigs whenever combat starts.
            // Only a supported stationary gun pose may use the shared small mesh.
            // Transfers, launchers, crew, steep aim, cover lean, stance transitions
            // and close/zoomed views still require the articulated model.
            bool inAction=gunCue||hasTarget||loading||squad.Combat.UnderFire||Time.time-lastShotAt<.23f||
                member.CombatProne||proneBlend>.001f||member.CoverPose!=null;
            bool specialPose=detached||portable||squad.Mode!=SquadMode.Ground||
                standingProxies==null||standingProxies.Length==0;
            bool fieldPose=false;
            if(inAction&&!specialPose)
            {
                fieldPose=!otherTarget&&(mainTarget||gunCue||Time.time-lastShotAt<.23f||loading||member.CombatProne||squad.Combat.UnderFire)&&
                    (!lastShotWasSecondary||Time.time-lastShotAt>=.23f)&&member.Weapon is Gun&&
                    (member.Role==Role.Rifle||member.Role==Role.Recon||member.Role==Role.Grenadier||
                     member.Role==Role.Demolition||member.Role==Role.LightMachineGun||
                     member.Role==Role.Sniper||member.Role==Role.MachineGun&&!Emplacements.CrewServed(squad,member))&&
                    member.Model.DistantPose<0&&member.CoverPose==null&&
                    (member.CombatProne?proneBlend>=.999f:proneBlend<=.001f)&&
                    (!mainTarget||weaponPose!=null&&weaponPose.CanCrouch())&&
                    !InfantryViewCache.DetailedPose(transform.position,Plugin.AnimationDistance.Value,modelSize)&&
                    !Motorbikes.Riding(squad);
                specialPose=!fieldPose;
            }
            if(!fieldPose)DistantActions.Reset(member.Model);
            if((resetLodWhenVisible||fullPoseRequired!=specialPose)&&member.Model.LOD.gameObject.activeInHierarchy)
            {
                member.Model.LOD.ForceLOD(specialPose?0:-1);
                resetLodWhenVisible=false;
                fullPoseRequired=specialPose;
            }
            if(!portable)sight?.Hide();
            var smallAircraft=motionCarrier as Aircraft;
            // The hinged roof overhangs the aircraft. During pickup the
            // soldier reaches it before stepping onto the moving floor.
            // Look up that roof without changing the walking reference frame.
            if(smallAircraft==null&&squad.Mode==SquadMode.Boarding&&squad.CarrierId!=0&&
               squad.Boarding!=null&&!squad.Boarding.GroundCarrier)
            {
                if(squad.CarrierId!=boardingCarrierId)
                {
                    boardingCarrierId=squad.CarrierId;
                    boardingAircraft=new PersistentID{Id=boardingCarrierId}.TryGetUnit(out var unit)?unit as Aircraft:null;
                }
                smallAircraft=boardingAircraft;
            }
            else if(boardingCarrierId!=0){boardingCarrierId=0;boardingAircraft=null;}
            bool confined=smallAircraft!=null&&CompactAirTransport.Is(smallAircraft.definition);
            bool crossingDoor=!detached && (confined||rearDoor!=null &&
                (squad.Mode==SquadMode.Deploying||squad.Mode==SquadMode.Boarding));
            var airborne=squad.Mode==SquadMode.Paradropping&&squad.Flight!=null?squad.Flight.Members[index]:null;
            bool launchWindow=airborne!=null&&
                (airborne.Phase==FlightPhase.Falling&&airborne.Age<1.6f||
                 airborne.Phase==FlightPhase.Chute&&airborne.Age<1.35f||
                 airborne.Phase==FlightPhase.Waiting&&(airborne.CabinSpeed>.1f||airborne.OnRampSurface||
                    !squad.Server&&airborne.CabinStand>.99f)||
                 airborne.Phase==FlightPhase.Landing);
            bool recentGesture=Time.time<poseSamplingUntil&&squad.Mode==SquadMode.Ground&&!detached;
            if(closeSampling&&!recentGesture&&!launchWindow&&!confined&&(!portable&&!crossingDoor||!InfantryViewCache.DetailedPose(transform.position,Plugin.AnimationDistance.Value,modelSize)))
                SetCloseSampling(false);
            weaponPose?.OperatorVisibility(atControls||portable);
            if(detached)
            {
                if(!atControls)weaponPose?.Carry("Walk");
                current=null;
                return;
            }
            animationCamera=InfantryViewCache.CameraForRig;
            // Still update the member's transform, networking and combat at
            // full rate; only skip expensive visual clip/blend/IK evaluation
            // for soldiers outside the configured animation distance.
            Vector3 atRig=transform.position;
            fieldDetail.Project(atRig,animationCamera);
            float radius=Plugin.AnimationDistance.Value;
            // The game can change zoom or render a targeting camera after
            // this frame's main-camera snapshot. The body (not the distant
            // walker) being drawn is stronger evidence than the FOV estimate.
            bool drawn=detailWitness!=null&&detailWitness.isVisible;
            if(!drawn&&!confined)
            {
                if(!InfantryViewCache.Near(atRig,radius))return;
                if(!launchWindow&&!sounds.Near&&Plugin.OffscreenAnimationBudget.Value&&!InfantryViewCache.Visible(atRig,radius))return;
            }
            // Ordinary distant walking is handled by the single-renderer low
            // LOD in SoldierModel. Only run imported clips and IK if the
            // detailed model is plausibly rendered (including optical zoom).
            if(!drawn&&!fullPoseRequired&&!InfantryViewCache.DetailedPose(atRig,radius,modelSize))
            {
                if(closeSampling)SetCloseSampling(false);
                if(fieldPose)
                {
                    ObserveShot(true);
                    var aimYaw=mainTarget?Mathf.DeltaAngle(transform.eulerAngles.y,member.Turret.transform.eulerAngles.y):0f;
                    farYaw=Mathf.MoveTowardsAngle(farYaw,aimYaw,Time.deltaTime*195f);
                    farPose=Mathf.MoveTowards(farPose,loading?0f:1f,Time.deltaTime*4.2f);
                    if(DistantActions.Present(member.Model,member.Role,farPose,member.CombatProne,farYaw,
                        Time.time-lastShotAt,countdown))return;
                }
                DistantLookout(displacement,index);
                return;
            }
            // The first visible render may resample the crouch over our hand pose.
            // A soldier leaves the camera frustum between the cabin camera
            // and the external view. Keep the two short handoffs continuous.
            if(portable||crossingDoor||launchWindow)SetCloseSampling(true);
            bool launcherReady=member.Secondary!=null&&
                (InfantryProjectiles.IsRocket(member.Secondary.info)||member.Secondary is MissileLauncher)&&
                ShortAT.Remaining(member.Secondary)>0&&!Emplacements.CrewServed(squad,member);
            // The first native shot can arrive after a target has cleared. It
            // still owns the hands on this frame. A lookout used to sling the
            // finished rifle again after we placed its flash and ejected brass.
            bool watch=!gunCue&&CanWatch(loading,hasTarget,displacement);
            if(spotterPose?.Active==true&&(gunCue||loading||hasTarget&&!squad.HoldFire||squad.Combat.UnderFire))
                spotterPose.Lower(animation);
            if(!watch)viewRefresh=0;
            // The first visible update after refilling the magazine must stop
            // its additive clip, return the support hand and close the receiver.
            // A sleeping squad can otherwise keep the last sample for 340 ms.
            bool quietPose=!gunCue&&reloadCue<0f&&leanWeight==0&&member.CoverPose==null&&!portable && proneBlend<=0f && !member.CombatProne && !loading && Time.time-lastShotAt>.25f && Plugin.IdleMaintenanceBudget.Value && squad.Mode==SquadMode.Ground && !squad.HasDestination &&
                Vector3.Dot(visual.transform.up,Vector3.up)>.999f &&
                CombatIdleBudget.Sleeping(squad) && displacement.sqrMagnitude<.00001f &&
                (weaponPose==null || weaponPose.AtLauncherRest(launcherReady)) &&
                !hasTarget;
            bool scan=(squad.DroneTeam==null||!squad.DroneTeam.SettingUp)&&watch&&BinocularLookout.Scan(squad,member,index)&&!launcherReady;
            if(!scan&&binocularLookout?.Raised==true)binocularLookout.Apply(false,weaponPose,animation);
            var exchange=watch&&!launcherReady&&!scan&&!detached?IdleExchange.Sample(squad,index):default;
            // The first newly visible frame of a culled legacy clip can
            // resample over the hand or lean that LateUpdate just applied.
            // Keep only nearby, actively gesturing rigs awake through the blend.
            if((exchange.Active||scan||member.CoverPose!=null||member.Street.Until>Time.time)&&
                InfantryViewCache.Near(atRig,175f))
            {
                poseSamplingUntil=Time.time+.24f;
                SetCloseSampling(true);
            }
            quietPose&=!exchange.Active&&fadingBase==null&&Time.time>=member.Street.Until;
            if(quietPose&&Time.time<nextQuietPose&&!scan)
            {
                if(watch)visual.transform.localRotation=Quaternion.RotateTowards(visual.transform.localRotation,LookoutRotation(index),42f*Time.deltaTime);
                strideSupport.Contacts(visual.transform,leftFoot,rightFoot,animationCamera,false);
                return;
            }
            nextQuietPose=Time.time+.28f+(squad.Vehicle.persistentID.Id%7)*.01f;
            // Ignore vertical ramp/seat adjustments when selecting footstep clips.
            // In a moving carrier the world transform changes but a seated soldier
            // has no walking speed. Large frame-to-frame corrections must not drive
            // the imported rig at 4x speed and hyperextend its knee animation.
            displacement.y=0;
            // VisualDisplacement is carrier-relative. A moving, standing
            // passenger can walk; never drive a seated rig from vehicle speed.
            bool walkingCabin=member.CabinStanding&&(squad.Mode==SquadMode.Carried||
                squad.Mode==SquadMode.Boarding&&squad.Boarding?.Phases[index]==4);
            float speed=squad.Mode==SquadMode.Carried&&!walkingCabin?0f:
                Mathf.Min(walkingCabin?1.9f:6f,displacement.magnitude/Mathf.Max(Time.deltaTime,.001f));
            // A single missing movement tick is not a stop. Do not select
            // a stationary turn or shoulder a launcher for that frame.
            // Weapon safety and emplacement checks still read measured speed.
            bool onDeck=motionCarrier is Aircraft;
            if(onDeck&&squad.Mode==SquadMode.Paradropping&&squad.Flight!=null)
            {
                var waiting=squad.Flight.Members[index];
                // Weight the measured travel over the networked cadence so a
                // missed packet never immediately switches feet to idle.
                speed=Mathf.Lerp(speed,waiting.CabinSpeed,.35f);
            }
            poseSpeed=Mathf.Lerp(poseSpeed,speed,1f-Mathf.Exp(-(onDeck?15f:23f)*Time.deltaTime));
            bool atRest=speed<.26f&&poseSpeed<=.26f;
            bool inTransfer=squad.Mode==SquadMode.Deploying||squad.Mode==SquadMode.Boarding;
            bool gettingIn=squad.Mode==SquadMode.Boarding;
            byte stage=squad.Boarding==null?(byte)0:squad.Boarding.Phases[index];
            bool outside=gettingIn?stage==0||stage>=6:
                squad.Deployment==null||squad.Deployment.Outside(index);
            bool groundVehicle=gettingIn?squad.Boarding?.GroundCarrier==true:squad.Deployment?.GroundCarrier==true;
            string clip=squad.Mode==SquadMode.Airborne?"Parachute":
                TransferStep(gettingIn,groundVehicle,!inTransfer||outside,poseSpeed);
            float stand=-1,brace=-1;
            if(clip=="ClimbIn"&&animation["ClimbIn"]==null)clip="Board";
            if(clip=="StepOut"&&animation["StepOut"]==null)clip="Dismount";
            if(clip=="Board"&&animation["Board"]==null)clip="Dismount";
            var post=squad.Mode==SquadMode.Carried?CabinDefense.Station(member):null;
            if(squad.Mode==SquadMode.Carried)clip=post!=null?post.Clip:member.CabinStanding?"Idle":"Sit";
            if(squad.Mode==SquadMode.Boarding&&squad.Boarding!=null&&squad.Boarding.Phases[index]==4)clip=member.CabinStanding?"Idle":"Sit";
            if(walkingCabin&&post==null&&poseSpeed>.24f)clip="Walk";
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
            if(squad.Mode==SquadMode.Deploying&&squad.Deployment!=null&&squad.Deployment.Covering(index))clip="Aim";
            if(squad.Mode==SquadMode.Paradropping&&squad.Flight!=null)
            {
                var passenger=squad.Flight.Members[index];
                switch(passenger.Phase)
                {
                    case FlightPhase.Waiting:
                        stand=passenger.CabinStand;
                        clip=stand>0f&&stand<1f?"StandUp":stand<1f?"Sit":
                            poseSpeed>(current=="Dismount"?.12f:.24f)?"Dismount":"Idle";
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
            bool ground=Dismount.OnFoot(squad,index);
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
            // An empty magazine may already report reloading on the same tick
            // as its last shot. Hold the firing pose through the actual pulse,
            // then sample the live reload clock without restarting the action.
            bool primaryPulse=recentShot&&!lastShotWasSecondary&&Time.time-lastShotAt<.048f;
            bool activeLauncher=combat && !primaryPulse && (LauncherLoadout.SecondaryActive(member) || recentShot && lastShotWasSecondary);
            bool shoulder=activeLauncher||ground&&!aim&&!loading&&atRest&&launcherReady;
            bool crouchRole=member.Role==Role.Rifle || member.Role==Role.Recon || member.Role==Role.Sniper ||
                member.Role==Role.Grenadier || member.Role==Role.Demolition || member.Role==Role.LightMachineGun ||
                member.Role==Role.MachineGun && !Emplacements.CrewServed(squad,member);
            bool reloading=ApplyReload(combat && !crew && !shoulder && !primaryPulse);
            if (crewPosition && !shoulder) clip=portable&&member.Role==Role.MachineGun&&animation["CrewAim"]!=null?"CrewAim":"Crouch";
            else if (combat && atRest)
            {
                if (shoulder) clip="Shoulder";
                else if (ground && crouchRole && !reloading && (aim||squad.Combat.UnderFire||member.CoverPose!=null||watch&&LookoutCrouches(index)||
                    UrbanShelter.Inside(squad,index)&&(squad.ShelterWindows?.RoomFor(index)??index)>=3) &&
                    weaponPose!=null && (!aim||weaponPose.CanCrouch()))
                    clip="CombatCrouch";
                else clip=aim ? "Aim" : "LowReady";
            }
            if(ground&&Demolition.Planting(squad,member))clip="Crouch";
            // A supported prone hold is a separate animation. Reversing the
            // entry avoids a pop if an order arrives while going to ground.
            bool low=ground&&member.CombatProne&&!activeLauncher&&!crewPosition;
            bool authoredProne=hasProneClips;
            proneBlend=ground?Mathf.MoveTowards(proneBlend,low?1f:0f,
                Time.deltaTime*(authoredProne?(low?1.54f:speed>.3f?3.7f:1.75f):4f)):0f;
            if(ground&&(low||proneBlend>.001f)&&!activeLauncher&&!crewPosition)
            {
                clip=authoredProne?(proneBlend>=.999f?"Prone":"GoProne"):"Aim";
                aim=true;shoulder=false;
            }
            // Longer strides for brisk straight stretches. Keep the compact
            // board / dismount gait on tight turns and in the small airframes.
            if(onDeck&&!confined&&(clip=="Dismount"||clip=="Board")&&
                poseSpeed>(current=="Run"?2.45f:2.85f)&&animation["Run"]!=null)
                clip="Run";
            bool turnAllowed=squad.Mode==SquadMode.Ground||squad.Mode==SquadMode.Deploying&&stand>=1||
                onDeck&&gettingIn&&stage!=4||
                squad.Mode==SquadMode.Paradropping&&squad.Flight!=null&&squad.Flight.Members[index].Phase==FlightPhase.Waiting&&stand>=1;
            if(turnAllowed&&!watch&&atRest&&speed<.18f&&Mathf.Abs(turn)>15f*Time.deltaTime&&clip!="Crouch"&&!portable&&!aim&&!shoulder&&!reloading&&animation[turn<0?"TurnLeft":"TurnRight"]!=null)clip=turn<0?"TurnLeft":"TurnRight";
            bool proceduralSeat=proceduralSeating&&Plugin.SeatedIKCorrection.Value&&
                (clip=="Sit"||clip=="StandUp"||clip=="Crouch"||clip=="Land");
            float seatedWeight=clip=="Sit"?1:clip=="StandUp"?1-Mathf.Clamp01(stand):clip=="Crouch"?.50f:clip=="Land"?.35f:0;
            if(proceduralSeat)clip="Idle"; // Prevent the broken baked seated transforms from competing.
            if(clip=="Sit"&&animation[clip]==null)clip="Crouch";
            TransitionSound(clip);
            SelectBaseClip(clip);
            if(clip=="BraceLand")
            {
                var state=animation[clip];state.speed=0f;
                state.normalizedTime=brace;animation.Sample();
            }
            if(clip=="GoProne")
            {
                var state=animation[clip];state.speed=0f;state.normalizedTime=Mathf.SmoothStep(0f,1f,proneBlend);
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
            var stepClip=stepping?animation[clip]:null;
            if(stepClip!=null)
            {
                float advanced=footstepPhase+StepSupport.Advance(clip,displacement.magnitude,Time.deltaTime);
                if(Mathf.FloorToInt(advanced*2f)!=Mathf.FloorToInt(footstepPhase*2f) && !member.CombatProne &&
                    (ground||squad.Mode==SquadMode.Boarding||squad.Mode==SquadMode.Deploying||
                        squad.Flight!=null&&(squad.Flight.Members[index].Phase==FlightPhase.Waiting||
                        squad.Flight.Members[index].Phase==FlightPhase.Assembling))&&!Motorbikes.Riding(squad))
                    InfantryFootsteps.Plant(transform.position,animationCamera,previousMotionFrame!=0,clip=="Run",UrbanShelter.Inside(squad,index),motionCarrier is Aircraft,transform);
                footstepPhase=Mathf.Repeat(advanced,1f);
                stepClip.speed=0f;
                stepClip.normalizedTime=footstepPhase;
                // The combat path samples immediately before foot and weapon
                // IK. Non-combat transfers still need the pose before fitting.
                if(!combat||weaponPose==null)animation.Sample();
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
                else if(UrbanShelter.Inside(squad,index)&&squad.Facade.Outward.sqrMagnitude>.8f)
                {
                    // Hold an outlook from the occupied side of the shell
                    // instead of retaining the entrance heading into the wall.
                    var outward=squad.transform.TransformDirection(squad.Facade.Outward);
                    float sweep=(index%3-1)*15f+5f*Mathf.Sin(Time.time*.48f+index*1.41f);
                    desired=Quaternion.Inverse(transform.rotation)*Quaternion.AngleAxis(sweep,Vector3.up)*Quaternion.LookRotation(outward);
                }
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
            leanWeight=ground?Mathf.MoveTowards(leanWeight,lean,Time.deltaTime*(Mathf.Abs(lean)<Mathf.Abs(leanWeight)?6f:4.7f)):0f;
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
                var phase=squad.Flight.Members[index].Phase;
                var motion=squad.Flight.JumpView(index);
                if((phase==FlightPhase.Falling||phase==FlightPhase.Chute)&&motion!=null)
                {
                    visual.transform.localRotation=motion.Tilt;
                    visual.transform.localPosition=motion.Offset;
                }
            }
            if(stepping&&!combat&&!portable&&!Motorbikes.Riding(squad))
                strideSupport.Balance(visual.transform,pelvisBone,jacket,headBone,footstepPhase,poseSpeed,turn,clip,false,previousMotionFrame!=0);
            if(inTransfer&&groundVehicle&&!combat)
            {
                if(!stepping)animation.Sample();
                DuckThroughHatch(!outside,gettingIn);
            }
            else doorBend=0;
            float cabinBlend=0,threshold=0;
            if(confined&&!combat)
            {
                if(!stepping)animation.Sample();
                if(compactCabin==null||!compactCabin.Matches(visual))compactCabin=new CompactPassage(visual);
                bool vepr=CompactAirTransport.Vepr(smallAircraft.definition);
                var local=smallAircraft.transform.InverseTransformPoint(visual.transform.position);
                float fromCentre=Mathf.Abs(local.x);
                // The Vandal's leaf has a lower lip near the hinge and a
                // raised sill. Bend under the edge before the head reaches it.
                cabinBlend=vepr?Mathf.InverseLerp(2.16f,1.34f,fromCentre):
                    Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(2.82f,2.14f,fromCentre));
                if(local.z<-.95f||local.z>3.32f)cabinBlend=0;
                threshold=vepr?0:Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.435f,.905f,fromCentre));
                compactCabin.Fit(vepr,cabinBlend,threshold,local.y,smallAircraft.transform.up,fromCentre);
            }
            if (weaponPose!=null)
            {
                if (combat)
                {
                    animation.Sample();
                    if(stepping&&!portable&&!Motorbikes.Riding(squad))
                        strideSupport.Balance(visual.transform,pelvisBone,jacket,headBone,footstepPhase,poseSpeed,turn,clip,aim||shoulder||reloading,previousMotionFrame!=0);
                    if(proneBlend>0f&&!authoredProne)PoseProne(proneBlend,(index&1)==0);
                    // Sample the base rig before bending the spine and before hand IK.
                    // Root, pelvis and both feet stay on the walk surface.
                    if(jacket!=null&&Mathf.Abs(leanWeight)>.001f)
                    {
                        var axis=visual.transform.forward;
                        // Transfer weight over the supporting boot, then bend
                        // the torso and counter-rotate the head before hand IK.
                        float shift=Mathf.SmoothStep(0,1,Mathf.Abs(leanWeight))*Mathf.Sign(leanWeight);
                        if(pelvisBone)pelvisBone.position+=visual.transform.right*(.063f*shift);
                        jacket.rotation=Quaternion.AngleAxis(-27f*shift,axis)*jacket.rotation;
                        if(headBone!=null)headBone.rotation=Quaternion.AngleAxis(14f*shift,axis)*headBone.rotation;
                    }
                    if(ground&&!shoulder&&!portable&&!crewPosition)
                    {
                        if(exchange.Active)exchange.Look(squad,visual.transform,headBone);
                        if(Time.time<member.Street.Until&&!reloading)
                            member.Street.Flinch(visual.transform,jacket,headBone,(aim||recentShot?.3f:1f)*(1-proneBlend));
                    }
                    // Separate the short pad compression from the slower
                    // shoulder recovery. Keep feet, hit volumes and the
                    // native sight fixed and solve both palms afterwards.
                    float kick=0;
                    if(recentShot&&!crew&&!reloading)
                    {
                        float age=Mathf.Max(0,Time.time-lastShotAt),amount=RecoilDistance();
                        kick=Mathf.Min(.021f,amount*.56f)*Mathf.Exp(-28f*age);
                        if(jacket&&aim&&!lastShotWasSecondary)
                        {
                            float impulse=Mathf.Clamp01(1-age/.185f);
                            float roll=(1f-proneBlend)*amount*58f*impulse*impulse;
                            jacket.rotation=Quaternion.AngleAxis(-roll,visual.transform.right)*jacket.rotation;
                            if(headBone)headBone.rotation=Quaternion.AngleAxis(roll*.68f,visual.transform.right)*headBone.rotation;
                        }
                    }
                    if(ground&&stepping&&!aim&&!shoulder&&!recentShot&&!reloading&&!crew&&!portable&&
                       (clip=="Walk"||clip=="Run")&&!Motorbikes.Riding(squad))
                        weaponPose.TravelLook(poseSpeed,turn,footstepPhase);
                    weaponPose.Apply(aim,shoulder,reloading,crew,recentShot&&lastShotWasSecondary,kick,activeLauncher,
                        speed,reloading ? reload.normalizedTime : 0f,clip=="GoProne"&&!recentShot&&proneBlend>.19f&&proneBlend<.81f);
                    if(exchange.Tap>0&&!aim&&!shoulder&&!recentShot&&!reloading&&!crewPosition)
                        weaponPose.Headset(headBone,exchange.Tap);
                }
                else if(post!=null&&post.Move>=.97f)
                {
                    if(!confined)animation.Sample();
                    post.Aim(weaponPose);
                }
                else if (!combat) weaponPose.Carry(clip,cabinBlend,threshold);
            }
            if(post==null && cabinBlend>0 && (squad.Mode!=SquadMode.Paradropping||
               squad.Flight!=null&&squad.Flight.Members[index].Phase==FlightPhase.Waiting))
                compactCabin.Tuck(CompactAirTransport.Vepr(smallAircraft.definition),cabinBlend);
            if(squad.Mode==SquadMode.Paradropping&&squad.Flight!=null&&
                squad.Flight.Members[index].Phase==FlightPhase.Falling)
            {
                animation.Sample();
                var jump=squad.Flight.JumpView(index);
                weaponPose?.SlingPrimary(JumpMotion.Ease(0f,.30f,jump?.Age??1f));
                if(jump!=null&&jump.Step>0f&&leftThigh&&leftShin&&leftFoot&&rightThigh&&rightShin&&rightFoot)
                {
                    // Push off with one leg while the lead knee clears the lip.
                    bool left=(index&1)==0;
                    var f=visual.transform.forward;var up=visual.transform.up;
                    AlignBone(left?leftThigh:rightThigh,left?leftShin:rightShin,f*.31f-up*.26f,jump.Step);
                    AlignBone(left?leftShin:rightShin,left?leftFoot:rightFoot,-up*.39f-f*.15f,jump.Step);
                    // Draw the trailing heel up before the body starts to descend.
                    float tuck=Mathf.Max(jump.Step,JumpMotion.Ease(0f,.105f,jump.Age)*(1-JumpMotion.Ease(.16f,.31f,jump.Age)));
                    AlignBone(left?rightThigh:leftThigh,left?rightShin:leftShin,-f*.073f-up*.38f,tuck);
                    AlignBone(left?rightShin:leftShin,left?rightFoot:leftFoot,-f*.386f-up*.112f,tuck);
                }
            }
            if(ropePose!=null&&squad.Mode==SquadMode.Paradropping&&squad.Flight!=null&&
                squad.Flight.Members[index].Phase==FlightPhase.Chute)
            {
                var canopy=squad.Flight.CanopyFor(index);
                if(canopy!=null){animation.Sample();weaponPose?.SlingPrimary();ropePose.Parachute(canopy,visual.transform);}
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
            if(squad.Mode==SquadMode.Paradropping&&squad.Flight!=null)
            {
                var exitPose=squad.Flight.JumpView(index);
                exitPose?.CarryStride(visual.transform,pelvisBone);
                strideSupport.RampContact(exitPose,visual.transform,leftThigh,leftShin,leftFoot,rightThigh,rightShin,rightFoot);
            }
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
            if(squad.Mode==SquadMode.Ground&&!proceduralSeat&&!member.CombatProne&&!Motorbikes.Riding(squad))
                strideSupport.Contacts(visual.transform,leftFoot,rightFoot,animationCamera,stepping);
            // ObserveShot may also catch a late cue from a native launcher.
            // Neither optical instrument should take the grips away again.
            if(recentShot||gunCue||activeLauncher||reloading)
            {
                scan=false;
                spotterPose?.Lower(animation);
            }
            else spotterPose?.Apply(weaponPose,animation);
            if(scan&&binocularLookout==null)binocularLookout=new BinocularLookout(visual.transform);
            binocularLookout?.Apply(scan,weaponPose,animation);
            if(squad.DroneTeam!=null&&(squad.DroneTeam.SettingUp||!scan&&!aim&&!recentShot&&!reloading))
                squad.DroneTeam.Pose(index,visual.transform,weaponPose,animation);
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
        private Material distantCloth;
        internal void Initialize(Animation value,bool prone,float fallSide,Material cloth)
        {
            distantCloth=cloth;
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
            GetComponent<LODGroup>().RecalculateBounds();
            DistantActions.RestingLOD(gameObject,distantCloth,side);
            enabled=false;
        }
    }
}


