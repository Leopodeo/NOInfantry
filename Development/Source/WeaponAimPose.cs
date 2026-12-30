using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // The mesh and its hands follow the native muzzle. This class only writes visual transforms.
    internal sealed class WeaponAimPose
    {
        private readonly Transform weapon, muzzle, leftGrip, rightGrip, sling, magazine, stock, shoulderPocket;
        private Transform primaryMuzzle, secondaryMuzzle;
        private readonly Transform receiver;
        internal void BindMember(Member member)
        {
            primaryMuzzle=NativeMuzzle(member.Weapon);
            secondaryMuzzle=NativeMuzzle(member.Secondary);
        }
        internal void DoorAim(Transform axis,bool rocket,float shot)
        {
            // A cargo template has no moving turret. Give the same grip and
            // shoulder solver a temporary sight without rotating the template.
            var main=primaryMuzzle;var tube=secondaryMuzzle;
            try
            {
                primaryMuzzle=secondaryMuzzle=axis;
                if(shot>flashAt&&Time.time-shot<.16f)Shot(rocket);
                UpdateFlash();
                Apply(!rocket,rocket,false,false,rocket,.014f*Mathf.Clamp01(1f-(Time.time-shot)*10f),rocket,0,0);
            }
            finally{primaryMuzzle=main;secondaryMuzzle=tube;}
        }
        private readonly Vector3 slideTravel;
        private bool movingSlide;
        private readonly Transform[] arms = new Transform[2], forearms = new Transform[2], hands = new Transform[2];
        private readonly Transform root,head,spine,face;
        private readonly Transform tubeHarness;
        private readonly Quaternion torsoAxes;
        private readonly float tubeHeight;
        private readonly bool armoredIbis;
        private readonly GloveFit gloves;
        private readonly SkinnedMeshRenderer ibisWeaponRenderer;
        private readonly Quaternion weaponAxes;
        private readonly Vector3 weaponScale;
        private readonly GameObject launcher;
        private readonly Transform launcherLeft, launcherRight, launcherRest;
        private float shoulderBlend;
        private bool operatorStowed;
        internal bool LauncherRaised=>shoulderBlend>.001f;
        internal bool AtLauncherRest(bool holding)=>!movingSlide && (holding?shoulderBlend>=.999f:shoulderBlend<=.001f);
        private GameObject flash;
        private float flashAt = -100f;
        private readonly bool heavyGun;
        private bool ejectOnPose,secondaryShot;
        private float flashSize;
        private Quaternion flashBore;

        internal WeaponAimPose(GameObject visual, Member member) : this(visual,member,null) { }
        internal WeaponAimPose(GameObject visual, Member member, SoldierRigIndex shared)
        {
            root = visual.transform;
            heavyGun=member.Role==Role.MachineGun||member.Role==Role.Sniper;
            gloves=visual.GetComponent<GloveFit>();
            armoredIbis = root.Find("Ibis animated native body") != null;
            if(armoredIbis)
                ibisWeaponRenderer=visual.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                    .FirstOrDefault(renderer=>renderer.sharedMesh!=null&&renderer.sharedMesh.name.EndsWith("_IbisWeapons"));
            using var owned=shared==null?SoldierRigIndex.Open(visual):null;
            var bones=shared??owned;
            head = bones["Head"];
            face = bones["Ibis soldier head"];
            spine=bones["Spine"];
            torsoAxes=spine==null?Quaternion.identity:Quaternion.Inverse(spine.rotation)*root.rotation;
            weapon = bones["Weapon"];
            muzzle = bones["MuzzleVisual"];
            leftGrip = bones["Grip_L"];
            rightGrip = bones["Grip_R"];
            sling = bones["Sling"];
            magazine = bones["Magazine"];
            stock = bones["ButtStock"];
            shoulderPocket = bones["ShoulderPocket"];
            var boreRear = bones["BoreRear"];
            primaryMuzzle = NativeMuzzle(member.Weapon);
            secondaryMuzzle = NativeMuzzle(member.Secondary);
            if (weapon == null || muzzle == null || leftGrip == null || rightGrip == null) return;

            if(member.Weapon!=null&&member.Weapon.info!=null&&member.Weapon.info.shortName=="7.62 DMR"&&
               (ibisWeaponRenderer==null||!FieldWeapons.Fit(ibisWeaponRenderer,ibisWeaponRenderer.bones,member.Role,true)))
                DMRVisual.Add(weapon,muzzle,stock,root.up);
            weaponScale=weapon.localScale;
            var bore = boreRear==null ? root.forward : muzzle.position-boreRear.position;
            weaponAxes = Quaternion.Inverse(Quaternion.LookRotation(bore,root.up))*weapon.rotation;
            receiver=weapon.Find("ReceiverMotion");
            if(receiver!=null)slideTravel=weapon.InverseTransformVector(-bore.normalized*(heavyGun?.055f:.046f));
            for (int i=0;i<2;i++)
            {
                arms[i] = bones[i==0?"Arm_L":"Arm_R"];
                forearms[i] = bones[i==0?"Forearm_L":"Forearm_R"];
                if (arms[i]==null || forearms[i]==null) continue;
                hands[i] = bones[i==0?"Palm_L":"Palm_R"];
            }
            if (member.Secondary == null || member.Secondary is DemolitionWeapon) return;
            string launcherName = InfantryProjectiles.IsLightRocket(member.Secondary.info)||LightGuidedLauncher.Is(member.Secondary) ? "LightRPG" :
                member.Secondary is Gun ? "RPG" : member.Role==Role.Manpads ? "MANPADS" : "AT145";
            launcher = member.Role==Role.Grenadier?ParatrooperKits.GrenadeVisual(root):SoldierAppearance.CreateLauncher(launcherName,root);
            if (launcher==null) return;
            if(member.Role==Role.Grenadier)launcher.AddComponent<LauncherScaleGuard>().Bind("Grenade");
            launcherLeft = launcher.transform.Find("Grip_L");
            launcherRight = launcher.transform.Find("Grip_R");
            launcherRest = launcher.transform.Find("ShoulderRest");
            tubeHeight=member.Role==Role.Grenadier?.401f:launcherName=="LightRPG"?.501f:
                launcherName=="MANPADS"?.762f:launcherName=="AT145"?.701f:.61f;
            // Keep the retainers on the pack. Their orientation and the tube share
            // the animated chest frame when walking, crouching and going prone.
            if(spine!=null)
            {
                var socket=ModelAssets.MeshObject("Pack launcher retainers",root,Vector3.zero,
                    ModelAssets.Get("Launcher cradle v1",b=>
                {
                    b.Box(new Vector3(.033f,0,0),new Vector3(.036f,.34f,.09f),2);
                    foreach(float y in new[]{-.136f,.12f})
                    {
                        b.Box(new Vector3(.018f,y,0),new Vector3(.081f,.042f,.158f),1);
                        b.Box(new Vector3(-.017f,y,-.066f),new Vector3(.079f,.037f,.024f),0);
                        b.Box(new Vector3(-.047f,y,-.07f),new Vector3(.022f,.033f,.025f),10);
                    }
                }));
                tubeHarness=socket.transform;
            }
            CarryLauncher();
        }

        private static Transform NativeMuzzle(Weapon weapon)
        {
            var points = weapon is Gun ? F.Get<Transform[]>(weapon,"muzzles") :
                weapon is MissileLauncher ? F.Get<Transform[]>(weapon,"launchTransforms") : null;
            return points != null && points.Length>0 ? points[0] : null;
        }

        private Quaternion AimRotation(Transform native)
        {
            var forward = native.forward;
            var up = Mathf.Abs(Vector3.Dot(forward,Vector3.up))>.96f ? root.forward : Vector3.up;
            return Quaternion.LookRotation(forward,up);
        }

        // The fallback walk has a shoulder tuck baked into the helmet.
        // Leave the native sight alone. Only settle the unoccupied gaze
        // while walking or running with the primary held low.
        internal void TravelLook(float speed,float turn,float phase)
        {
            if(!face||!head||shoulderBlend>.001f||speed<=.2f)return;
            var yaw=Mathf.Clamp(turn/Mathf.Max(.014f,Time.deltaTime)*.058f,-13f,13f);
            float look=Mathf.SmoothStep(0f,.88f,Mathf.InverseLerp(.22f,1.21f,speed));
            var level=root.rotation*Quaternion.Euler(3.2f+1.4f*Mathf.Cos(phase*4f*Mathf.PI),yaw,Mathf.Sin(phase*2f*Mathf.PI)*.82f);
            head.rotation=Quaternion.Slerp(face.rotation,level,look)*Quaternion.Inverse(face.rotation)*head.rotation;
        }

        internal bool CanCrouch()
        {
            return shoulderPocket!=null && stock!=null && primaryMuzzle!=null &&
                Mathf.Abs(primaryMuzzle.forward.y)<.26f;
        }

        private static Vector3 MountedPosition(Transform item,Transform mount,Quaternion rotation,Vector3 contact)
        {
            return contact-rotation*(Quaternion.Inverse(item.rotation)*(mount.position-item.position));
        }

        private void CarryLauncher(float cabin=0,float threshold=0)
        {
            if (launcher==null)return;
            var back=spine==null?root.rotation:spine.rotation*torsoAxes;
            var p=spine==null?root.TransformPoint(Vector3.up):spine.position;
            float side=shoulderPocket==null?1:Mathf.Sign(Vector3.Dot(shoulderPocket.position-p,back*Vector3.right));
            var mount=p+back*new Vector3(-side*.177f,0,-.213f);
            var cradle=mount+back*Vector3.up*.218f;
            // Tilt the tube and both retainers about the same point on the
            // pack, instead of letting the muzzle poke through a low hatch.
            if(cabin>0)
            {
                float angle=Vector3.Angle(root.up,back*Vector3.up);
                float clearance=Mathf.Lerp(31f,64f,threshold);
                float tilt=Mathf.Clamp(clearance-angle,0f,56f);
                back=Quaternion.AngleAxis(tilt*cabin,root.right)*back;
                cradle-=root.up*cabin*Mathf.Lerp(.064f,.122f,threshold);
            }
            if(tubeHarness!=null)tubeHarness.SetPositionAndRotation(cradle,back);
            launcher.transform.SetPositionAndRotation(cradle+back*Vector3.up*(tubeHeight-.218f),
                back*Quaternion.Euler(-90f,0,-side*10f));
        }

        internal void Settle()
        {
            if(flash!=null)flash.SetActive(false);
            if(movingSlide&&receiver){receiver.localPosition=Vector3.zero;movingSlide=false;}
            if(launcher==null||spine==null)return;
            CarryLauncher();
            launcher.transform.SetParent(spine,true);
            if(tubeHarness!=null)tubeHarness.SetParent(spine,true);
        }

        // Sampling at low frame rates must still show at least one open
        // frame for each confirmed primary shot. No timers run on idle guns.
        private void ActionCycle(bool reload,float progress)
        {
            if(!receiver)return;
            float age=Time.time-flashAt;
            if(!reload&&!movingSlide&&(secondaryShot||age>.1f))return;
            float amount=0;
            if(reload)
                amount=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.08f,.23f,progress))*
                    (1-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.74f,.79f,progress)));
            else if(!secondaryShot&&age>=0&&age<.1f)
                amount=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.018f,heavyGun?.094f:.074f,age));
            receiver.localPosition=slideTravel*amount;
            movingSlide=amount>.0001f;
        }
        internal void Apply(bool aimPrimary,bool shoulder,bool reload,bool crew,bool forceShoulder,float kick,
            bool activeLauncher,float speed,float reloadProgress,bool braceHand=false)
        {
            ActionCycle(reload,reloadProgress);
            shoulderBlend = forceShoulder ? 1f : Mathf.MoveTowards(shoulderBlend,shoulder ? 1f : 0f,Time.deltaTime*7f);
            float raised=Mathf.SmoothStep(0f,1f,shoulderBlend);
            if (launcher != null)
            {
                CarryLauncher();
                if (secondaryMuzzle!=null && shoulderBlend>0 && launcherRest!=null && shoulderPocket!=null)
                {
                    var view=launcher.transform;
                    var rotation=activeLauncher?AimRotation(secondaryMuzzle):root.rotation;
                    var contact=shoulderPocket.position+root.up*.028f+root.right*.049f+root.forward*.019f-(rotation*Vector3.forward)*kick;
                    var launchPosition=MountedPosition(view,launcherRest,rotation,contact);
                    view.position=Vector3.Lerp(view.position,launchPosition,raised);
                    view.rotation=Quaternion.Slerp(view.rotation,rotation,raised);
                }
            }
            if (weapon==null || muzzle==null) return;
            weapon.localScale=crew ? Vector3.zero : weaponScale;
            if (crew) {gloves?.Free();return;}

            if (stock!=null && shoulderPocket!=null && !reload)
            {
                bool aimed=aimPrimary && primaryMuzzle!=null;
                float moving=Mathf.InverseLerp(.25f,3.8f,speed);
                var rotation=(aimed ? AimRotation(primaryMuzzle) :
                    root.rotation*Quaternion.Euler(Mathf.Lerp(23f,33f,moving),-6f*moving,4f*moving))*weaponAxes;
                var contact=shoulderPocket.position;
                contact+=aimed ? -primaryMuzzle.forward*kick :
                    root.forward*(armoredIbis ? .077f : .05f)-root.up*(armoredIbis ? .085f : .11f);
                weapon.SetPositionAndRotation(MountedPosition(weapon,stock,rotation,contact),rotation);
            }
            // A carried rifle can pivot around the stock. A live shot always
            // follows the native muzzle. Solve reach before the second arm.
            if(!aimPrimary&&!reload&&raised<.01f)BringRailWithinReach();
            var rifleLeft=leftGrip.position;
            var rifleRight=rightGrip.position;
            if (raised>0 && stock!=null && sling!=null)
            {
                float side=Mathf.Sign(root.InverseTransformPoint(sling.position).x);
                var rotation=Quaternion.LookRotation(root.forward*.27f+root.right*(side*.3f)-root.up,root.forward)*weaponAxes;
                var position=MountedPosition(weapon,stock,rotation,sling.position);
                float stow=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.24f,.84f,shoulderBlend));
                weapon.SetPositionAndRotation(Vector3.Lerp(weapon.position,position,stow),
                    Quaternion.Slerp(weapon.rotation,rotation,stow));
            }
            bool useLauncher=launcherLeft!=null && launcherRight!=null;
            float support=useLauncher ? Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.08f,.64f,shoulderBlend)) : 0f;
            float trigger=useLauncher ? Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.24f,.88f,shoulderBlend)) : 0f;
            float removal=0;
            if (reload && magazine!=null)
            {
                float reach=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.04f,.25f,reloadProgress)) *
                    (1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.72f,.98f,reloadProgress)));
                removal=reach;
                rifleLeft=Vector3.Lerp(rifleLeft,magazine.position,reach);
            }
            // GoProne keys the off hand letting go to take body weight. Keep
            // that arc until the hand is almost back around the fore-end.
            bool bracing=braceHand&&!reload&&raised<.01f&&hands[0]!=null&&
                (hands[0].position-leftGrip.position).sqrMagnitude>.034f*.034f;
            if(!bracing)SolveHand(0,useLauncher ? Vector3.Lerp(rifleLeft,launcherLeft.position,support) : rifleLeft,
                armoredIbis && !reload ? 1f-support : 0f);
            SolveHand(1,useLauncher ? Vector3.Lerp(rifleRight,launcherRight.position,trigger) : rifleRight,
                armoredIbis ? 1f-trigger : 0f);
            var gripFrame=weapon.rotation*Quaternion.Inverse(weaponAxes);
            if(bracing)gloves?.Brace(gripFrame);
            else gloves?.Equipped(gripFrame,launcher==null?gripFrame:launcher.transform.rotation,support,trigger,removal);
            var sight=activeLauncher?secondaryMuzzle:aimPrimary?primaryMuzzle:null;
            if(head!=null&&sight!=null&&!reload)
            {
                var look=root.InverseTransformDirection(sight.forward);
                float pitch=Mathf.Clamp(Mathf.Asin(look.y)*Mathf.Rad2Deg,-14f,22f);
                float yaw=Mathf.Clamp(Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg,-24f,24f);
                float glance=activeLauncher?raised:1f;
                // Draw the eye in towards the stock instead of lifting the bore.
                // Legacy animation samples each transform before the IK pass.
                if(gloves!=null&&shoulderPocket!=null&&Vector3.Dot(root.up,head.position-shoulderPocket.position)<.13f)
                {
                    head.position+=((activeLauncher?.009f:.044f)*root.right+root.forward*.029f-root.up*(activeLauncher?0f:.017f))*glance;
                }
                if(face!=null && Vector3.Dot(root.up,Vector3.up)>.65f)
                {
                    // The authored head bone is canted in Aim and carries a
                    // second local axis correction. Align the actual visor once.
                    var neutral=root.rotation*Quaternion.Euler(-pitch+2f,yaw,activeLauncher?-2f:-5f);
                    head.rotation=Quaternion.Slerp(face.rotation,neutral,glance*.95f)*
                        Quaternion.Inverse(face.rotation)*head.rotation;
                }
                else head.rotation=Quaternion.AngleAxis(yaw*glance,root.up)*
                    Quaternion.AngleAxis(-pitch*glance,root.right)*head.rotation;
            }
            if(ejectOnPose||flash!=null&&flash.activeSelf)
            {
                // Commit only after native aiming and the two weapon poses have
                // finished, so the first frame cannot emit through the chest.
                bool alternate=secondaryShot&&useLauncher&&raised>.5f;
                Vector3 outlet=alternate?launcher.transform.position:muzzle.position;
                if(flash!=null)flash.transform.position=outlet;
                if(ejectOnPose)
                {
                    ejectOnPose=false;
                    var port=rightGrip.position+flashBore*new Vector3(.039f,.069f,.067f);
                    WeaponDischarge.Emit(outlet,port,flashBore,secondaryShot,heavyGun);
                }
            }
        }

        private void BringRailWithinReach()
        {
            if(stock==null||arms[0]==null||forearms[0]==null||hands[0]==null||leftGrip==null)return;
            var shoulder=arms[0].position;
            var origin=stock.position;
            var toShoulder=shoulder-origin;
            var toRail=leftGrip.position-origin;
            float radius=toRail.magnitude,distance=toShoulder.magnitude;
            if(distance<.01f||radius<.01f)return;
            float reach=(forearms[0].position-shoulder).magnitude+
                (hands[0].position-forearms[0].position).magnitude-.029f;
            if(reach<.1f||(leftGrip.position-shoulder).sqrMagnitude<=reach*reach)return;
            // Law of cosines on the two spheres centred on stock and shoulder.
            // Retain a bend in the arm, even at the long end of the gun's reach.
            float lower=(distance*distance+radius*radius-reach*reach)/(2*radius*distance);
            float maxAngle=Mathf.Acos(Mathf.Clamp(lower,-1,1))*Mathf.Rad2Deg;
            float drop=Mathf.Clamp(Vector3.Angle(toRail,toShoulder)-maxAngle,0,29f);
            var axis=Vector3.Cross(toRail,toShoulder);
            if(axis.sqrMagnitude<.000001f)return;
            var rotation=Quaternion.AngleAxis(drop,axis)*weapon.rotation;
            weapon.SetPositionAndRotation(MountedPosition(weapon,stock,rotation,origin),rotation);
        }

        private void SolveHand(int index,Vector3 grip,float tuck)
        {
            var arm=arms[index];
            if (arm==null) return;
            float sign=Mathf.Sign(root.InverseTransformPoint(arm.position).x);
            // The off hand goes under the guard with a dropped elbow.
            // Keep the butt seated even when the support arm is near full reach.
            var pole=root.right*(sign*(index==0?.62f:.78f))-root.up*Mathf.Lerp(1f,index==0?1.66f:1.55f,tuck)-root.forward*.16f;
            RopeGripPose.Solve(arm,forearms[index],hands[index],grip,pole);
        }

        // Outer cover of the left receiver in FieldHelmetShell, after FitProfile.
        internal Vector3 HeadsetCup=>face.TransformPoint(new Vector3(-.1235f,.1415f,-.004f));

        internal void Headset(Transform ear,float weight)
        {
            if(weight<=0||ear==null||arms[0]==null||forearms[0]==null||hands[0]==null||operatorStowed)return;
            // The fitted mesh uses a corrected visor frame. The head joint's
            // axes alone do not follow the ear cup during a sideways glance.
            var frame=face?face:root;
            var at=face?HeadsetCup-face.right*.021f-face.up*.013f+face.forward*.018f:
                ear.position-root.right*.15f+root.up*.094f+root.forward*.015f;
            RopeGripPose.Solve(arms[0],forearms[0],hands[0],Vector3.Lerp(hands[0].position,at,weight),
                -root.right*.88f-root.up*1.05f+root.forward*.35f);
            gloves?.Headset(Quaternion.LookRotation(frame.up,-frame.forward),weight);
        }

        internal void Sight(Transform controls,float yaw,float kick)
        {
            OperatorVisibility(true);
            if(spine!=null)
                spine.rotation=Quaternion.AngleAxis(7.5f-kick,controls.right)*spine.rotation;
            if(head!=null)head.rotation=Quaternion.AngleAxis(yaw*.56f,controls.up)*
                Quaternion.AngleAxis(16f,controls.right)*head.rotation;
            for(int i=0;i<2;i++)if(hands[i]!=null)
                SolveHand(i,PortableControls.Contact(controls,i),.88f);
            gloves?.Handles(controls.rotation);
        }

        internal void OperatorVisibility(bool operating)
        {
            if(ibisWeaponRenderer!=null&&ibisWeaponRenderer.forceRenderingOff!=operating)
                ibisWeaponRenderer.forceRenderingOff=operating;
            if (launcher!=null && launcher.activeSelf==operating) launcher.SetActive(!operating);
            if(tubeHarness!=null&&tubeHarness.gameObject.activeSelf==operating)tubeHarness.gameObject.SetActive(!operating);
            if (!operating)
            {
                if(operatorStowed&&weapon!=null)weapon.localScale=weaponScale;
                operatorStowed=false;
                return;
            }
            operatorStowed=true;
            // This is a skinning bone, so deactivating its GameObject cannot
            // hide weapon geometry from the soldier's shared skinned mesh.
            if (weapon!=null) weapon.localScale=Vector3.zero;
            if (flash!=null) flash.SetActive(false);
        }
        internal void SlingPrimary(float weight=1f)
        {
            if(weapon==null||stock==null||sling==null)return;
            var rotation=Quaternion.LookRotation(root.forward*.25f+root.right*.25f-root.up,root.forward)*weaponAxes;
            var position=MountedPosition(weapon,stock,rotation,sling.position);
            weapon.SetPositionAndRotation(Vector3.Lerp(weapon.position,position,weight),Quaternion.Slerp(weapon.rotation,rotation,weight));
        }
        internal void Carry(string action,float cabin=0,float threshold=0)
        {
            // Entering a seat or a rope can interrupt a magazine change.
            // Never freeze the visual action half open on a slung weapon.
            if(movingSlide&&receiver){receiver.localPosition=Vector3.zero;movingSlide=false;}
            shoulderBlend=0;
            CarryLauncher(cabin,threshold);
            if(weapon==null||muzzle==null||leftGrip==null||rightGrip==null)return;
            weapon.localScale=weaponScale;
            if(action=="Freefall"||action=="Parachute"||action=="FastRope"||action=="BraceLand"||
               action=="ProneDeath"||action=="Death"||action=="GoProne")
            {
                gloves?.Authored();return;
            }
            BringRailWithinReach();
            SolveHand(0,leftGrip.position,1f);
            SolveHand(1,rightGrip.position,1f);
            gloves?.Authored();
        }

        internal void Shot(bool secondary)
        {
            var native=secondary?secondaryMuzzle:primaryMuzzle;
            if(native==null||operatorStowed||weapon==null||muzzle==null||rightGrip==null)return;
            flashAt=Time.time;
            // Do not blend through the previous weapon after the native gun
            // has fired. Normal switching still uses the shoulder transition.
            if(!secondary)shoulderBlend=0f;
            flashBore=AimRotation(native);
            secondaryShot=secondary;
            // Smoke and brass still use the final pose if a graphics preset
            // has stripped the optional emissive muzzle flash shader.
            ejectOnPose=true;
            if(flash==null)flash=WeaponDischarge.Flash(root);
            if(flash==null)return;
            flashSize=(secondary?1.38f:heavyGun?1.12f:.77f)*(.83f+.34f*RecordingBank.Variation());
            flash.transform.SetPositionAndRotation(native.position,flashBore*Quaternion.Euler(0,0,360*RecordingBank.Variation()));
            flash.transform.localScale=Vector3.one*flashSize;
            flash.SetActive(true);
        }

        // The small figure uses the native outlet. Its hidden detailed
        // rifle can still be in the pose from the previous close-up view.
        internal void DistantShot(bool secondary)
        {
            Shot(secondary);
            if(!ejectOnPose)return;
            ejectOnPose=false;
            var source=secondary?secondaryMuzzle:primaryMuzzle;
            if(source!=null)WeaponDischarge.Emit(source.position,source.position,flashBore,secondary,heavyGun);
        }

        internal void UpdateFlash()
        {
            if(Time.time-flashAt>.1f)ejectOnPose=false;
            if(flash==null||!flash.activeSelf)return;
            float age=(Time.time-flashAt)/(secondaryShot?.062f:.042f);
            if(age>=1f){flash.SetActive(false);ejectOnPose=false;}
            else flash.transform.localScale=Vector3.one*(flashSize*Mathf.Lerp(1f,.12f,age));
        }
    }
}
