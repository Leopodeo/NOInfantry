using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsHands
    {
        static GameObject root;
        static readonly Transform[] parts=new Transform[6];
        static Role role;
        static float run,barrel,reloadAt=-1,reloadPhase;
        static byte slot;
        static bool iron,station,belt,cannon,prismatic;
        static float sightLift;
        static Weapon equipped;
        static Member operatorMember;
        static Vector3 line;
        static Transform zoomRing;
        static float drumAngle;
        static bool Rotary=>slot==1&&role==Role.Grenadier;
        static SkinnedMeshRenderer movingBelt;
        static readonly Dictionary<(int type,Role role,int slot,int style),Mesh> shapes=new();
        internal static bool DotAligned=>prismatic&&VcsKit.TopDot&&sightLift>.985f&&root&&root.activeSelf&&Vcs.Aim>.942f;
        internal static Vector3 Muzzle=>root&&root.activeSelf?root.transform.TransformPoint(P(0,Rotary?.028f:0,barrel)):Vector3.zero;
        static Mesh Shape(Member m,int i,bool tan)
        {
            // Sleeves and gloves are shared across the full catalogue. The
            // magazine and action need no sight-specific copy of their own.
            int style=i>=3?(tan?1:0):(i==0&&iron?1:0)|(VcsVisualMotion.Heavy(m)?2:0)|
                (equipped is MissileLauncher?4:equipped is DemolitionWeapon?8:0)|
                (station?16:0)|
                // Portable tubes and 120 mm guns both use Role.Mortar, slot two.
                // Keep their meshes independent when switching between operators.
                (cannon?32:0)|
                (slot==1&&VcsFieldWeapons.LightTube(m)?64:0)|
                (slot==2&&VcsRecoilless.Gunner(m)?128:0)|(i==0&&prismatic?256:0);
            var key=(i,i>=3?Role.Rifle:role,i>=3?0:(int)slot,style);
            if(shapes.TryGetValue(key,out var existing)&&existing)return existing;
            var mesh=i==1&&Rotary?VcsFieldWeapons.RotaryCylinder():i==1&&cannon?VcsFieldWeapons.Handwheel():i<3?(slot>=6?VcsFieldWeapons.Grenade(slot==7):
                slot!=0&&!station?VcsFieldWeapons.Equipment(m,slot):
                VcsFieldWeapons.BuildHands(m,slot,i,iron)):
                i==5?VcsFieldWeapons.BuildArm(tan):VcsFieldWeapons.BuildGlove(i==3,tan);
            if(i==1&&station)VcsFieldWeapons.MovingBelt(mesh);
            mesh.hideFlags=HideFlags.DontSave;
            mesh.UploadMeshData(true);
            return shapes[key]=mesh;
        }
        static void Build(Member member,Camera camera)
        {
            DestroyView();
            role=member.Role;slot=VcsKit.Slot;equipped=slot==1?member.Secondary:member.Weapon;
            operatorMember=member;
            drumAngle=0;
            iron=VcsVisualMotion.Iron(member);
            prismatic=VcsKit.CombatScope(member,slot,iron);sightLift=VcsKit.TopDot?1:0;
            station=slot==2&&member.Owner.Spec.Key=="MG_TEAM";
            // The 120 mm AT missile is fired from the same barrel. Switching
            // ammunition must keep the station, wheel and optical axis intact.
            cannon=(slot==1||slot==2)&&CannonRules.IsGun(member.Weapon);
            belt=member.Role==Role.MachineGun||member.Role==Role.LightMachineGun;
            line=VcsFieldWeapons.SightLine(member,slot,iron);
            barrel=VcsFieldWeapons.Barrel(member,slot);
            bool tan=FactionUniform.For(member.Owner.Vehicle)==InfantryFactionLook.PALA;
            root=new GameObject("VCS / shoulder");
            root.transform.SetParent(camera.transform,false);
            for(int i=0;i<parts.Length;i++)
            {
                var go=new GameObject(i switch {0=>"Receiver",1=>"Feed",2=>"Action",3=>"Support hand",4=>"Trigger hand",_=>"Support sleeve"});
                parts[i]=go.transform;parts[i].SetParent(root.transform,false);
                if(slot!=0&&!station&&(i==1&&!cannon&&!Rotary||i==2)){go.SetActive(false);continue;}
                Mesh mesh=Shape(member,i,tan);
                Renderer r;
                if(i==1&&station&&mesh.blendShapeCount>0)
                {
                    movingBelt=go.AddComponent<SkinnedMeshRenderer>();
                    movingBelt.rootBone=parts[i];movingBelt.bones=new[]{parts[i]};
                    movingBelt.quality=SkinQuality.Bone1;movingBelt.skinnedMotionVectors=false;
                    movingBelt.sharedMesh=mesh;
                    var bounds=mesh.bounds;bounds.Expand(.08f);movingBelt.localBounds=bounds;
                    r=movingBelt;
                }
                else
                {
                    go.AddComponent<MeshFilter>().sharedMesh=mesh;
                    r=go.AddComponent<MeshRenderer>();
                }
                r.sharedMaterial=VcsFieldWeapons.HandMaterial;
                r.shadowCastingMode=ShadowCastingMode.Off;
                r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            }
            if(slot!=2||!VcsRecoilless.Gunner(member))VcsOptic.Attach(parts[0],member,slot,iron);
            if(slot==0&&member.Role==Role.Sniper)zoomRing=VcsFieldWeapons.Collar(parts[0]);
            if(slot==0&&!VcsVehicle.Active&&(prismatic||role==Role.Sniper))VcsRangeDisplay.Fit(parts[0],prismatic);
        }

        static float Ease(float a,float b,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
        // The door station reports its own confirmed gun state. It never sets
        // the foot controller's ammunition, reload or trigger flags.
        internal static bool Reloading=>VcsVehicle.Door?
            VcsVehicle.ReticleState==VehicleSignal.Reload:VcsLink.Reloading;
        static float Reload()
        {
            if(!Reloading){reloadAt=-1;reloadPhase=0;return 0;}
            if(reloadAt<0)reloadAt=Time.time;
            var gun=equipped as Gun;
            float remaining=gun?gun.GetReloadProgress():0f;
            float duration=gun?F.Get<float>(gun,"reloadTime"):1.6f;
            float phase=remaining>0?1-remaining:(Time.time-reloadAt)/Mathf.Max(.3f,duration);
            reloadPhase=Mathf.Max(reloadPhase,Mathf.Clamp01(phase));
            return reloadPhase;
        }
        static void Shoulder(float t,Camera cam)
        {
            if(zoomRing)zoomRing.localRotation=Quaternion.AngleAxis(47-(VcsKit.Magnification-4)*15,Vector3.forward);
            float a=Mathf.SmoothStep(0,1,Vcs.Aim);
            float walk=Vcs.Travel*(1-a);
            float wave=Mathf.Sin(Vcs.Stride),up=Mathf.Cos(Vcs.Stride*2);
            float inhale=Mathf.Sin(Time.time*1.76f),lean=VcsLean.Amount;
            var lag=VcsVisualMotion.Acceleration;
            bool rifle=slot==0&&equipped is Gun&&(!VcsVehicle.Active||VcsVehicle.Door);
            // A long rendering hitch must not skip the arc across the body.
            // Cap only the visual blend. Do not slow the soldier or the weapon.
            float poseStep=Mathf.Min(Time.deltaTime,.05f);
            run=Mathf.MoveTowards(run,Vcs.Current.Sprint&&(rifle||!Vcs.Current.Aim)?1:0,poseStep*(rifle?4.8f:6));
            float pull=VcsVisualMotion.Pulse*VcsVisualMotion.Impulse;
            float reload=Mathf.SmoothStep(0,1,Vcs.Restore);
            float draw=Mathf.SmoothStep(0,1,VcsKit.DrawTime);
            bool tube=slot==1&&equipped is MissileLauncher&&!cannon;
            bool crew=slot==2||cannon;
            var hip=station?P(.103f,-.163f,.180f):tube?P(.190f,-.224f,.139f):crew?P(.151f,-.226f,.137f):
                role==Role.Sniper?P(.149f,-.204f,.130f):slot==1?P(.167f,-.201f,.074f):P(.156f,-.170f,.068f);
            var ads=P(-line.x,-line.y,station?.111f:tube?.16f:crew?.145f:iron?.094f:.066f);
            bool ocular=rifle&&VcsKit.Tube&&(!VcsRifleGlass.Unavailable||VcsKit.TopDot);
            if(ocular)
            {
                // Both apertures are on the same receiver. Shift the entire
                // weapon and grip beneath the eye without rotating the camera.
                sightLift=Mathf.MoveTowards(sightLift,VcsKit.TopDot?1:0,poseStep*7.7f);
                float rise=Mathf.SmoothStep(0f,1f,sightLift);
                var aperture=VcsFieldWeapons.Ocular(operatorMember);
                var hold=P(0,0,role==Role.Sniper?.077f:.061f)-aperture;
                var top=P(0,0,.107f)-VcsFieldWeapons.DotEye;
                ads=Vector3.Lerp(hold,top,rise)+P(.0025f,-.002f,.009f)*(4*rise*(1-rise));
            }
            var bearing=station?P(-5,-7,0):tube?P(-6,-8,-2):role==Role.Sniper?P(-6,-9,-3):P(-6,-11,2);
            if(slot==2&&VcsRecoilless.Gunner(operatorMember))
            {
                // In motion the sight is folded and capped. It only opens
                // when the direct station has taken over the camera.
                hip=P(.154f,-.266f,.137f);bearing=P(1,-8,3);
                ads=hip+P(-.016f,.026f,.018f);a*=.28f;
            }
            var shoulder=P(.011f*lag.x-.005f*lean,.002f*inhale-.012f*Mathf.Abs(lag.y),-.015f*lag.y);
            float carry=rifle?1-reload:0;
            if(rifle)RifleCarry(cam,shoulder,carry,ref hip,ref bearing);
            walk*=1-carry;
            var position=Vector3.Lerp(hip,ads,a);
            // The support arm leads the stock slightly around the sling.
            // Endpoints are unchanged, including the optical axis at full aim.
            float arc=4*a*(1-a)*(1-reload)*(rifle||tube?1:0);
            position+=P(.005f,-.008f,.009f)*arc;
            // Roll the feed opening towards the free hand. The heavier tripod
            // stays planted, so it only needs a small change of eye position.
            var exchange=station?P(.006f,.065f,.058f):slot==0?P(-.014f,.081f,.056f):P(-.035f,.023f,.043f);
            var tilt=station?P(-4,1,-11):slot==0?P(-7,3,-35):P(-13,10,31);
            var strain=Ease(.165f,.222f,t)*(1-Ease(.222f,.28f,t));
            var seat=Ease(.72f,.789f,t)*(1-Ease(.789f,.872f,t));
            var transfer=Ease(.25f,.42f,t)*(1-Ease(.46f,.74f,t));
            float lower=rifle?0:Mathf.SmoothStep(0,1,run)*(1-reload);
            position+=new Vector3(.009f*walk*wave,.006f*up*walk,-(station?.013f:.041f)*pull)+
                P(.009f,-.059f,-.02f)*lower+exchange*reload+
                P(.007f*transfer,.008f*seat-.004f*strain,-.009f*seat)*reload+
                shoulder*(1-a);
            position.y-=.265f*draw;
            Vector3 angles=Vector3.Lerp(bearing,Vector3.zero,a)+P(.62f,-.47f,-2.36f)*arc;
            angles+=P(-pull*Mathf.Lerp(2.35f,.48f,a),0,wave*walk*1.15f+VcsVisualMotion.Roll*VcsVisualMotion.Pulse)+
                (1-a)*(P(Vcs.Sway.y,-Vcs.Sway.x,-Vcs.Sway.x)*Mathf.Lerp(.52f,.29f,carry)+
                    P(.21f*inhale*(1-carry),lag.x*(1-carry),-2.8f*lean))+
                (tilt+P(-1.6f*seat,1.3f*transfer,1.8f*strain-1.6f*seat))*reload+
                P(12,-17,14)*lower+P(19,-4,9)*draw;
            if(ocular&&a>.001f)
            {
                // The camera already receives shot impulse. Keep the ocular
                // clear of its near plane even on the heavy rifle. Constrain
                // the horizontal sight line only when settled against the eye.
                float hold=Ease(.85f,1f,a)*(1-reload)*(1-draw);
                var reference=ads+P(0,0,-.0048f*Mathf.Min(1.7f,pull));
                position=Vector3.Lerp(position,reference,hold);
                angles=Vector3.Lerp(angles,Vector3.zero,hold);
            }
            else if(a>0&&slot==0&&role!=Role.Sniper&&!iron)
            {
                // With a projected sight the shooter's eye can move slightly
                // behind the window. Keep the reticle on the player camera ray.
                // Mechanical sights still align the rear and front exactly.
                float move=Vcs.Travel;
                position+=P(.00125f*wave*move+.00085f*lag.x,
                    .00082f*up*move-.0009f*Mathf.Abs(lag.y),-.001f*lag.y)*a;
                angles+=P(Vcs.Sway.y*.051f,-Vcs.Sway.x*.058f,
                    wave*move*.26f-Vcs.Sway.x*.035f)*a;
            }
            root.transform.SetLocalPositionAndRotation(position,Quaternion.Euler(angles));
        }
        static void Manipulate(float t)
        {
            FlexSupport(slot==0||station?t:0,belt);
            float reach=Ease(.005f,.17f,t)*(1-Ease(.795f,.975f,t));
            float release=Ease(.17f,.405f,t),insert=Ease(.51f,.775f,t);
            float outOfWell=release*(1-insert);
            float snap=Ease(.765f,.81f,t)*(1-Ease(.81f,.86f,t));
            float rack=Ease(.805f,.855f,t)*(1-Ease(.855f,.9f,t));
            var palm=VcsFieldWeapons.Palm;
            if(slot!=0&&!station)
            {
                var support=Quaternion.Euler(-90,-74,0);
                if(Rotary)
                {
                    var axis=VcsFieldWeapons.DrumAxis;
                    float open=Ease(.06f,.28f,t)*(1-Ease(.73f,.92f,t));
                    float next=(6-Mathf.Clamp(VcsLink.Ammo,0,6))*60;
                    if(Reloading)drumAngle=360+360*Ease(.24f,.78f,t);
                    else drumAngle=Mathf.MoveTowardsAngle(drumAngle,next,Time.deltaTime*650);
                    var spin=Quaternion.Euler(0,-12*open,drumAngle);
                    var shift=P(-.112f,-.025f,-.008f)*open;
                    parts[1].SetLocalPositionAndRotation(axis+shift-spin*axis,spin);
                    var hand=Vector3.Lerp(VcsFieldWeapons.RotaryGrip,axis+shift+P(-.073f,-.027f,.012f),reach);
                    parts[3].SetLocalPositionAndRotation(hand-support*palm,support);
                }
                else if(cannon)
                {
                    var hub=VcsFieldWeapons.WheelCentre;
                    var turn=Quaternion.AngleAxis(Vcs.Current.Pitch*3.1f,Vector3.forward);
                    parts[1].SetLocalPositionAndRotation(hub,turn);
                    // The hand holds the freely rotating knob, so it travels
                    // with the crank without twisting the operator's elbow.
                    var point=hub+turn*VcsFieldWeapons.WheelHandle;
                    parts[3].SetLocalPositionAndRotation(point-palm,Quaternion.identity);
                    parts[4].localPosition=VcsFieldWeapons.CannonGrip-P(0,-.081f,.186f);
                }
                else if(slot==2)
                {
                    parts[3].SetLocalPositionAndRotation(VcsFieldWeapons.StationPalm(-1)-support*palm,support);
                    parts[4].localPosition=VcsFieldWeapons.StationPalm(1)-P(0,-.081f,.186f);
                }
                else if(slot==1&&equipped is not DemolitionWeapon)
                {
                    var handle=VcsFieldWeapons.LauncherGrip;
                    parts[3].SetLocalPositionAndRotation(handle-support*palm,support);
                }
                else parts[3].SetLocalPositionAndRotation(P(-.06f,-.034f,-.037f),Quaternion.identity);
                LinkSleeve();
                return;
            }
            var grip=station?VcsFieldWeapons.StationBox:P(0,belt?-.116f:-.118f,.302f);
            var ready=station?VcsFieldWeapons.StationPalm(-1):palm;
            var stance=station?Quaternion.Euler(-90,-74,0):Quaternion.identity;
            if(station)
                parts[4].localPosition=VcsFieldWeapons.StationPalm(1)-P(0,-.081f,.186f);
            var drawAway=Ease(.29f,.405f,t)*(1-Ease(.51f,.64f,t));
            var mag=grip+P((insert-release)*.082f,-outOfWell*(belt?.235f:.265f)+.005f*snap-.046f*drawAway,-.061f*outOfWell);
            mag+=P(-.034f,-.027f,0)*drawAway;
            var rot=Quaternion.Euler(-9*outOfWell,-12*outOfWell,21*outOfWell);
            parts[1].SetLocalPositionAndRotation(mag-rot*grip,rot);
            parts[1].gameObject.SetActive(t<.407f||t>.501f);
            var contact=station?VcsFieldWeapons.StationBox:belt?P(-.034f,-.142f,.268f):VcsVisualMotion.Heavy(operatorMember)?
                P(0,-.113f,.303f):P(0,-.122f,.307f);
            var hold=Vector3.Lerp(ready,mag+rot*(contact-grip),reach);
            // The hand clears the lower edge of the receiver and trigger guard.
            hold+=(station?P(-.064f,-.036f,-.018f):P(-.053f,-.023f,-.009f))*(4*reach*(1-reach));
            var glove=Quaternion.Slerp(stance,rot*FeedRotation(belt),reach);
            parts[3].SetLocalPositionAndRotation(hold-glove*palm,glove);
            if(movingBelt)movingBelt.SetBlendShapeWeight(0,VcsVisualMotion.BeltAdvance(operatorMember)*100f);
            float cycle=VcsVisualMotion.BoltTravel(operatorMember);
            parts[2].localPosition=Vector3.back*(Mathf.Max(cycle,rack)*(belt?.062f:.052f));
            Action(operatorMember,VcsVisualMotion.Pending(operatorMember));
            LinkSleeve();
        }
        internal static void Tick(Member m,Camera cam,bool show)
        {
            VcsVisualMotion.DoorWeapon(m);
            bool indirect=VcsKit.Slot==2&&VcsKit.FireScreen(m);
            bool loading=indirect&&VcsIndirect.Loading(m);
            bool deployed=VcsVisualMotion.Mortar(m);
            if(!deployed)VcsVisualMotion.Stow();
            if(!show||!cam||!VcsKit.Picture||VcsMedical.Assisting(m))VcsRifleGlass.Stow();
            if(AidPose(m,cam,show)){if(root&&root.activeSelf)root.SetActive(false);return;}
            if(!show||!cam||VcsKit.Optical||VcsKit.DoorScope||VcsKit.Zoomed&&!loading&&(!VcsKit.Tube||VcsRifleGlass.Unavailable)||
                VcsRecoilless.Gunner(m)&&m.Owner.Mode!=SquadMode.Ground||
                FieldOperators.Detached(m)&&(!loading||VcsHowitzer.StationFor(m,VcsKit.Slot))||
                VcsVehicle.Active&&!VcsVehicle.Door||deployed&&!loading)
            {if(root&&root.activeSelf)root.SetActive(false);return;}
            if(!root||operatorMember!=m||root.transform.parent!=cam.transform||slot!=VcsKit.Slot||
                prismatic!=VcsKit.CombatScope(m,slot,iron)||iron!=VcsVisualMotion.Iron(m)||equipped!=(slot==1?m.Secondary:m.Weapon))Build(m,cam);
            if(!root.activeSelf)root.SetActive(true);
            if(slot>=6){ThrowPose(m);LinkSleeve();return;}
            if(indirect)
            {
                for(int i=0;i<parts.Length;i++)
                {
                    bool visible=!deployed&&i!=1&&i!=2&&(!loading||i!=3&&i!=5);
                    if(parts[i].gameObject.activeSelf!=visible)parts[i].gameObject.SetActive(visible);
                }
                var pivot=deployed?VcsVisualMotion.Tube(m):null;
                var position=pivot?cam.transform.InverseTransformPoint(pivot.position):P(.145f,-.225f,.139f);
                var angles=pivot?(Quaternion.Inverse(cam.transform.rotation)*pivot.rotation).eulerAngles:P(-8,-10,-4);
                LoadPose(m,ref angles,ref position);
                root.transform.SetLocalPositionAndRotation(position,Quaternion.Euler(angles));
                // Also hide the separate elbow and sleeve meshes when the
                // deployed loader takes over from the folded carry pose.
                LinkSleeve();
                return;
            }
            float phase=Reload();
            VcsHandling.Magazine(m,phase);
            Shoulder(phase,cam);
            Manipulate(phase);
            if(VcsKit.Tube)VcsRangeDisplay.Update(!loading&&Vcs.Aim>.87f&&!VcsView.Blocked&&!Vcs.Roster);
            if(VcsKit.Picture&&sightLift<.045f&&!VcsRifleGlass.Unavailable)
                VcsRifleGlass.Update(cam,parts[0],VcsFieldWeapons.Ocular(m),VcsFieldWeapons.Aperture(m));
            else VcsRifleGlass.Stow();
        }
        static void DestroyView()
        {
            VcsRangeDisplay.Detach();VcsRifleGlass.Stow();ForgetAction();ForgetHands();carryDirection=Vector2.zero;firingGrip=0;
            ClearRound();
            if(root){root.SetActive(false);Object.Destroy(root);}
            root=null;zoomRing=null;movingBelt=null;equipped=null;operatorMember=null;run=0;reloadAt=-1;reloadPhase=0;
        }
        internal static void Clear()
        {
            ForgetAid();DestroyView();VcsRangeDisplay.Clear();VcsRifleGlass.Clear();VcsVisualMotion.Release();
        }
    }
}
