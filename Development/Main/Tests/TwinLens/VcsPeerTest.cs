using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Rendering;

// Private graphics probe. The only setup changes in play are holding Atlas,
// selecting it on the map and facing a visible APC once per new soldier.
// The scenario supplies possession, aim, pointer movement, toggles and zoom.
[BepInPlugin("leo.vcs.twinlens","BattleSpace dual optic check","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    static VcsPeerTest self;
    Harmony hooks;
    Squad team;
    Member soldier;
    Player player;
    Aircraft home;
    GroundVehicle northWest,northEast,southWest,southEast,target,anchor;
    Camera main;
    MeshRenderer image;
    RenderTexture originalTarget;
    ulong owner;
    uint token;
    int mask,stage,index=-1,mode=-1,observed=-1,errors,clicks,wheel,pairs,settled,seen,stows;
    int lastFrames,changes,renderFrame=-100,renderCount,dotFrame=-100;
    int sideSamples,lastPrompt=-1000;
    MeshRenderer side;
    float parkedSince,start,bearingAt,previousYaw,zeroYaw,scale,normalized,lean,baseFocal,fov,peripheral,baseline;
    float radius,focal,lensFov,lensAspect,lensScale,worldScale,projection,range,settling,lastRender,rayAt;
    int pixels;
    string label="",reason="",sample="",status="";
    bool moved,wasAimed,restored;
    Func<bool> picture,tube,dot,aligned,active,unavailable;
    Func<float> opticFocal,opticRadius;
    Func<int> frames;
    Func<Vector2> center;
    Func<Camera> lens;
    float overscan;
    bool Control=>team&&VcsLink.Local==team&&VcsView.Active&&team.Mode==SquadMode.Ground;
    static float Now=>Time.unscaledTime;
    static float Round(float v)=>Mathf.Round(v*1000f)/1000f;

    // A previous release can compile this observer. Running it with an old or
    // incomplete renderer fails explicitly, with the missing member's name.
    static Func<T> Read<T>(Type type,string name)
    {
        var prop=AccessTools.Property(type,name);
        if(prop!=null)return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>),prop.GetGetMethod(true));
        var field=AccessTools.Field(type,name)??throw new MissingFieldException(type.FullName,name);
        return ()=> (T)field.GetValue(null);
    }
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        try
        {
            var glass=typeof(Vcs).Assembly.GetType("NOInfantry.Squads.VcsRifleGlass",true);
            picture=Read<bool>(typeof(VcsKit),"Picture");tube=Read<bool>(typeof(VcsKit),"Tube");
            dot=Read<bool>(typeof(VcsKit),"TopDot");active=Read<bool>(glass,"Active");
            aligned=Read<bool>(typeof(VcsHands),"DotAligned");
            unavailable=Read<bool>(glass,"Unavailable");lens=Read<Camera>(glass,"LensCamera");
            frames=Read<int>(glass,"Frames");center=Read<Vector2>(glass,"Center");
            opticFocal=Read<float>(glass,"Focal");opticRadius=Read<float>(glass,"Radius");
            overscan=Read<float>(glass,"Overscan")();
            VcsCaptureFrame.Attach(gameObject);
            hooks=new Harmony("leo.vcs.twinlens");
            var focus=new HarmonyMethod(typeof(VcsPeerTest),nameof(Focus));
            hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:focus);
            hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:focus);
            hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
                postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
            hooks.Patch(AccessTools.Method(typeof(VcsHud),"GlassNumbers"),
                postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Display)));
            hooks.Patch(AccessTools.Method(typeof(VcsHud),"Prompt"),
                postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Hint)));
            hooks.Patch(AccessTools.Method(typeof(VcsReticle),"Point"),
                postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(RedDot)));
            hooks.Patch(AccessTools.Method(typeof(VcsReticle),"ScopeCentre"),
                postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CentreMark)));
            RenderPipelineManager.beginCameraRendering+=OnCamera;
        }
        catch(Exception ex){Fail(ex);}
    }
    void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering-=OnCamera;
        hooks?.UnpatchSelf();self=null;
    }
    // Same narrow allowances for an unfocused graphics runner as Kit/Field.
    static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var sets)&&sets is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Display(string __2)
    {
        if(self&&self.Control&&Vcs.Aim>.99f&&self.tube())self.Fail(new Exception("Unexpected range or magnification strip inside the rifle optic"));
    }
    static void Hint(string __0)
    {
        if(self&&self.Control&&Vcs.Aim>.99f&&self.tube()&&__0!=null&&(__0.Contains("Wheel")||__0.Contains("Prism")))self.lastPrompt=Time.frameCount;
    }
    static readonly byte[] Codes={63,6,91,79,102,109,125,7,127,111};
    bool ReadReceiver()
    {
        if(!side||!side.enabled||!side.gameObject.activeInHierarchy)
            side=main.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r=>r&&r.enabled&&
                r.gameObject.activeInHierarchy&&r.name=="BattleSpace / range display");
        if(!side||side.forceRenderingOff||!side.sharedMaterial||!image||image.transform.parent!=side.transform.parent)return false;
        var m=side.sharedMaterial;
        var readout=m.GetTexture(m.HasProperty("_BaseMap")?"_BaseMap":"_MainTex") as Texture2D;
        if(!readout||readout.width!=240||readout.height!=80)return false;
        var tr=side.transform;
        var left=main.WorldToScreenPoint(tr.TransformPoint(new Vector3(-.5f,0,0)));
        var right=main.WorldToScreenPoint(tr.TransformPoint(new Vector3(.5f,0,0)));
        if(left.z<=0||left.x<=center().x+radius||right.x>=Screen.width||right.x-left.x<Screen.height*.07f)return false;
        // Independently decode all seven lit segments per digit from the actual
        // live receiver material. The test APCs are at a three-digit range.
        int number=0;
        for(int i=0;i<3;i++)
        {
            int x=64+36*i;
            int Bit(int dx,int dy,int code)=>readout.GetPixel(x+dx,40+dy).g>.5f?code:0;
            int seg=Bit(1,24,1)|Bit(11,12,2)|Bit(11,-12,4)|Bit(-1,-24,8)|Bit(-11,-12,16)|Bit(-11,12,32)|Bit(0,0,64);
            int digit=Array.IndexOf(Codes,(byte)seg);
            if(digit<0)return false;
            number=10*number+digit;
        }
        label=number+" m";sideSamples++;
        return Mathf.Abs(number-range)<1.5f;
    }
    static void CentreMark(float __0,float __1,float __2,bool __3)=>RedDot(__0,__1,__2,!__3);
    static void RedDot(float __0,float __1,float __2,bool __3)
    {
        if(!self||!__3||!self.Control||!self.dot()||!self.aligned()||__2<=0)return;
        if(Mathf.Abs(__0/__2-Screen.width*.5f/Screen.height)<.02f&&Mathf.Abs(__1/__2-.5f)<.02f)
            self.dotFrame=Time.frameCount;
    }
    void OnCamera(ScriptableRenderContext context,Camera camera)
    {
        if(!self||!camera||camera!=lens())return;
        renderFrame=Time.frameCount;
        renderCount++;
        CaptureProjection(camera);
    }
    void CaptureProjection(Camera camera)
    {
        lensFov=camera.fieldOfView;
        lensAspect=camera.aspect;
        projection=Mathf.Abs(camera.projectionMatrix.m11);
    }
    void Fail(Exception ex)
    {
        if(errors++!=0)return;
        reason=ex.Message;
        Logger.LogError("TwinLens stage "+stage+" "+status+" "+ex);
    }
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}

    GroundVehicle Parked(int side,int end)
    {
        var mark=new GlobalPosition(27884+side*52,139,-19080+end*172).ToLocalPosition();
        return UnitRegistry.allUnits.OfType<GroundVehicle>().FirstOrDefault(v=>v&&!v.disabled&&
            v.HQ.Value==player.HQ&&v.definition?.jsonKey=="6x6_1_APC"&&(v.transform.position-mark).sqrMagnitude<100);
    }
    void Setup()
    {
        if(stage==0)
        {
            if(Now<start)return;
            start=Now+.25f;
            if(!GameManager.GetLocalPlayer<Player>(out player)||!player||!player.HQ||!DynamicMap.i)return;
            home=player.Aircraft;
            if(!home||!home.IsLanded()||!home.rb||home.rb.linearVelocity.sqrMagnitude>4f)return;
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="STANDARD_SQUAD"&&SquadOwnership.CanCommand(x,player));
            if(!team||!(northWest=Parked(-1,1))||!(northEast=Parked(1,1))||
                !(southWest=Parked(-1,-1))||!(southEast=Parked(1,-1)))return;
            Check(Screen.width==1600&&Screen.height==900,"Run graphics at 1600 x 900");
            Check(VcsRules.Leader(team)==0&&team.Members.Length==8&&team.Members[0].Role==Role.Rifle&&
                team.Members[7].Role==Role.Sniper,"Expected Kit Atlas rifleman 1 and sniper 8");
            owner=team.CommandOwner;
            NavigationPolicy.Hold(team);
            baseFocal=Screen.height*.5f/Mathf.Tan(33.5f*Mathf.Deg2Rad);
            stage=1;start=Now;
        }
        if(stage==1)
        {
            // Menus and load screens can consume unscaled time before the
            // landing gear has settled. Use actual physics time at rest.
            if(!home||!home.IsLanded()||!home.rb||home.rb.linearVelocity.sqrMagnitude>4f||
                player.AircraftSpawnPending){parkedSince=0;return;}
            if(parkedSince==0)parkedSince=Time.time;
            if(Time.time-parkedSince<2.8f)return;
            DynamicMap.i.Maximize();stage=2;start=Now;
        }
        if(stage==2&&Now-start>.55f&&VcsLink.CanEnter(player)&&!player.AircraftSpawnPending)
        {
            DynamicMap.i.UnselectAll();
            DynamicMap.i.SelectIcon(team.Vehicle);
            if(NativeInfantryPage.Selection(DynamicMap.i).Contains(team))stage=3;
        }
        if(stage==3&&Control&&!DynamicMap.mapMaximized&&VcsLink.Index==0&&VcsMotor.Driver(team.Members[0])!=null)
        {
            main=VcsView.Camera;
            stage=4;
        }
    }

    RaycastHit FirstHit(Vector3 direction)
    {
        var eye=main.transform;
        return Physics.RaycastAll(eye.position,direction,300f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)
            .Where(h=>h.collider&&h.distance>.05f&&!h.collider.transform.IsChildOf(soldier.Part.transform))
            .OrderBy(h=>h.distance).FirstOrDefault();
    }
    static bool On(RaycastHit hit,GroundVehicle v)=>hit.collider&&hit.collider.transform.IsChildOf(v.transform);

    // Sample the hull and turret on actual physical colliders. A shot to a
    // collider's centre alone can miss an irregular mesh or graze a rotor.
    static readonly Vector2[] aimPoints={Vector2.zero,new(0,.35f),new(-.35f,0),new(.35f,0),
        new(-.55f,.25f),new(.55f,.25f),new(0,.6f),new(0,-.25f)};
    string blocked;
    float retry;
    bool AimOnce(GroundVehicle vehicle,GroundVehicle reference)
    {
        if(!vehicle||!reference)return false;
        var t=main.transform;
        foreach(var c in vehicle.GetComponentsInChildren<Collider>().Where(c=>c.enabled&&!c.isTrigger&&
            ShotPath.IsPhysicalLayer(c.gameObject.layer)).OrderByDescending(c=>c.bounds.size.sqrMagnitude))
        {
            var box=c.bounds;
            foreach(var uv in aimPoints)
            {
                var delta=box.center+new Vector3(box.extents.x*uv.x,box.extents.y*uv.y,0)-t.position;
                var hit=FirstHit(delta.normalized);
                if(!On(hit,vehicle))
                {
                    if(blocked==null&&hit.collider)blocked=$"{hit.collider.name} at {hit.distance:F1} m";
                    continue;
                }
                // Leave a margin for the camera's breathing motion.
                if(!On(FirstHit((delta+Vector3.up*.07f).normalized),vehicle)||
                    !On(FirstHit((delta-Vector3.up*.07f).normalized),vehicle))continue;
                var a=Quaternion.LookRotation(delta).eulerAngles;
                Vcs.Yaw=previousYaw=a.y;
                Vcs.Pitch=Mathf.DeltaAngle(0,a.x);
                target=vehicle;anchor=reference;
                Logger.LogInfo($"Atlas {index+1} facing {vehicle.transform.position.ToGlobalPosition()}, hull at {hit.distance:F2} m");
                return true;
            }
        }
        return false;
    }
    bool FaceRow(bool north)
    {
        var east=north?northEast:southEast;
        var west=north?northWest:southWest;
        return AimOnce(east,west)||AimOnce(west,east);
    }
    void MemberChanged()
    {
        Check(index==-1&&VcsLink.Index==0||index==0&&VcsLink.Index==7,"Unexpected soldier switch");
        index=VcsLink.Index;
        soldier=team.Members[index];
        token=VcsLink.Assignment(team);
        target=anchor=null;
        baseline=0;mode=observed=-1;settled=0;
        retry=bearingAt=Now+.65f;
        wasAimed=false;
    }

    void InputSample()
    {
        lean=Mathf.Max(lean,Mathf.Max(Mathf.Abs(VcsLean.Amount),Mathf.Abs(Vcs.Current.Lean)));
        Check(lean<.005f,"Unexpected lean during sight selection");
        Check(!Vcs.Current.Fire&&VcsLink.Shots==0,"A view control fired the weapon");
        if(Input.GetKeyDown(KeyCode.Mouse3))
        {
            Check(Input.GetMouseButtonDown(3)&&Input.GetMouseButton(1)&&Vcs.Current.Aim&&index==0,
                "Mouse 4 was not received during rifle ADS");
            clicks++;
        }
        if(Input.mouseScrollDelta.y>0&&index==7)
        {
            Check(index==7&&Input.GetMouseButton(1)&&Vcs.Current.Aim,"Wheel received outside sniper ADS");
            wheel++;
        }

        // Two equal and opposite real pointer motions. Calibrate the mouse
        // scale at the hip, then compare actual rotation at each sight power.
        var axis=Input.GetAxisRaw("Mouse X");
        var turn=Mathf.DeltaAngle(previousYaw,Vcs.Yaw);
        if(Mathf.Abs(axis)>.01f)
        {
            Check(Mathf.Abs(axis-(moved?-4f:4f))<.01f,"Unexpected pointer displacement");
            var expected=pairs switch {0=>0,1=>4,2=>1,3=>6,4=>20,_=>-1};
            var power=Vcs.Current.Aim?Mathf.RoundToInt(VcsKit.Magnification):0;
            Check(expected==power,"Pointer pulse in the wrong optic");
            var gain=turn/axis;
            if(pairs==0&&!moved)scale=gain;
            normalized=gain/scale;
            Check(Mathf.Abs(scale-2.3f)<.015f&&Mathf.Abs(normalized*Math.Max(1,power)-1)<.025f,
                $"Yaw gain {gain:F4} disagrees with {power}x and hip scale {scale:F4}");
            if(!moved)zeroYaw=previousYaw;
            else
            {
                Check(Mathf.Abs(Mathf.DeltaAngle(Vcs.Yaw,zeroYaw))<.02f,"Returning pointer failed to restore aim");
                pairs++;
                Logger.LogInfo($"Atlas {index+1} {power}x measured yaw response {normalized:F4} relative to hip");
            }
            moved=!moved;
            observed=mode=-1;settled=0;
        }
        previousYaw=Vcs.Yaw;
    }

    bool Peripheral()
    {
        fov=main.fieldOfView;
        if(!main.enabled||main.targetTexture!=originalTarget||main.cullingMask!=mask||Mathf.Abs(fov-67)>.35f)return false;
        // A second parked APC stays outside the lens. Project it through the
        // native world camera independently of its reported fieldOfView.
        var p=anchor.transform.position+Vector3.up;
        var local=main.transform.InverseTransformPoint(p);
        var screen=main.WorldToScreenPoint(p);
        if(local.z<=0||Mathf.Abs(local.x)<10||screen.x<0||screen.x>=Screen.width||screen.y<0||screen.y>=Screen.height)return false;
        var offset=screen.x-Screen.width*.5f;
        peripheral=offset*local.z/local.x/baseFocal;
        if(Mathf.Abs(peripheral-1)>.015f)return false;
        if(baseline==0&&!Vcs.Current.Aim)baseline=offset;
        return baseline!=0&&Mathf.Abs(offset-baseline)<4&&
            (!active()||Mathf.Abs(screen.x-center().x)>opticRadius()+8);
    }

    bool Magnified(int power)
    {
        var glass=lens();
        status="picture and lens renders";
        if(!picture()||!active()||dot()||unavailable()||!glass||glass==main||changes<2||Now-lastRender>.4f)return false;
        status="live square image on the receiver";
        var texture=glass.targetTexture;
        if(!texture||!texture.IsCreated()||texture.width!=texture.height||texture.width<384||texture.width>960)return false;
        pixels=texture.width;
        if(!image||!image.enabled||!image.gameObject.activeInHierarchy)
            image=main.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r=>r&&r.enabled&&
                r.gameObject.activeInHierarchy&&r.name=="VCS / rifle image");
        if(!image||image.forceRenderingOff||!image.sharedMaterial)return false;
        var material=image.sharedMaterial;
        if(!(material.HasProperty("_BaseMap")&&material.GetTexture("_BaseMap")==texture||
             material.HasProperty("_MainTex")&&material.GetTexture("_MainTex")==texture))return false;
        var c=center();
        radius=opticRadius();focal=opticFocal();
        status="lens bounds";
        if(radius<35||radius>Screen.height*.46f||c.x-radius<0||c.x+radius>Screen.width||
            c.y-radius<0||c.y+radius>Screen.height)return false;

        // Prefer the actual SRP render projection. Some URP versions run
        // RenderSingleCamera without a begin event. Use that camera directly
        // only after observing fresh successful draws from the renderer.
        if(Time.frameCount-renderFrame>3)CaptureProjection(glass);
        status="render projection";
        if(lensFov<=0||lensFov>=67||Mathf.Abs(lensAspect-1)>.02f||overscan<1)return false;
        lensScale=overscan*radius/Mathf.Tan(lensFov*Mathf.Deg2Rad*.5f)/baseFocal;
        var matrixScale=overscan*radius*projection/baseFocal;
        if(!(Mathf.Abs(lensScale/power-1)<.03f&&Mathf.Abs(matrixScale/power-1)<.03f&&
            Mathf.Abs(focal/baseFocal/power-1)<.015f))return false;
        // Project two points on a plane passing through the measured hull.
        // Their separation in displayed lens pixels must reproduce the real
        // power, including the texture margins used by the circular mesh.
        status="world projection inside the picture";
        var axis=main.transform;
        var hit=axis.position+axis.forward*range;
        var half=axis.right*(range*radius*.20f/(baseFocal*power));
        float span=main.WorldToScreenPoint(hit+half).x-main.WorldToScreenPoint(hit-half).x;
        var left=glass.WorldToViewportPoint(hit-half);
        var right=glass.WorldToViewportPoint(hit+half);
        worldScale=(right.x-left.x)*overscan*radius*2f/span;
        if(!(left.z>0&&right.z>0&&left.x>0&&left.x<.5f&&right.x>.5f&&right.x<1&&
            Mathf.Abs(left.y-.5f)<.1f&&Mathf.Abs(right.y-.5f)<.1f&&Mathf.Abs(worldScale/power-1)<.035f))return false;
        status="metres at the reticle";
        status="decoding physical range LCD";
        return ReadReceiver()&&VcsKit.Measured&&range>135&&range<220&&
            Mathf.Abs(VcsKit.Range-range)<1.5f&&label==Mathf.RoundToInt(VcsKit.Range)+" m";
    }

    bool Quiet()
    {
        var glass=lens();
        return !active()&&!picture()&&(!glass||!glass.enabled&&!glass.targetTexture)&&
            (!image||!image.enabled||!image.gameObject.activeInHierarchy)&&
            opticRadius()==0&&opticFocal()==0&&center()==Vector2.zero&&
            Now-lastRender>.35f&&Time.frameCount-renderFrame>3;
    }

    void Observe()
    {
        var ads=Vcs.Current.Aim;
        var power=ads?Mathf.RoundToInt(VcsKit.Magnification):0;
        if(observed!=power)
        {
            observed=power;mode=-1;settled=changes=0;settling=Now;range=0;rayAt=0;
            status="settling";
        }
        if(moved||Now-settling<.28f||(ads?Vcs.Aim<.999f:Vcs.Aim>.001f))return;
        if(!Peripheral()){mode=-1;settled=0;status="world camera";return;}
        if(Now>=rayAt)
        {
            var hit=FirstHit(main.transform.forward);
            range=On(hit,target)?hit.distance:0;
            rayAt=Now+.13f;
        }
        if(range<=0){mode=-1;settled=0;status="reference vehicle outside centre ray";return;}
        if(ads&&(!tube()||!Input.GetMouseButton(1)||Mathf.Abs(VcsKit.Sensitivity(1)*power-1)>.02f))
        {mode=-1;settled=0;status="sight selection or sensitivity";return;}
        if(power>1)
        {
            if(!Magnified(power)){mode=-1;settled=0;return;}
        }
        else
        {
            status="stowed camera";
            if(!Quiet()){mode=-1;settled=0;return;}
            status="aligned red dot";
            if(ads&&(!dot()||!aligned()||Time.frameCount-dotFrame>3)){mode=-1;settled=0;return;}
            lensScale=worldScale=1;lensFov=radius=pixels=0;focal=baseFocal;
        }
        if(++settled<3)return;
        status="verified";
        if(mode==power)return;
        mode=power;
        if(mode==0&&wasAimed){stows++;wasAimed=false;}
        if(mode>0)wasAimed=true;
        if(index==0&&mode==4&&clicks==0)seen|=1;
        if(index==0&&mode==1&&clicks==1)seen|=2;
        if(index==0&&mode==8&&clicks==2)seen|=4;
        if(index==7&&mode==6&&wheel==0)seen|=8;
        if(index==7&&mode==20&&wheel==7)seen|=16;
        sample=$"Atlas {index+1} {mode}x, surrounding {fov:F2} deg / {peripheral:F3}x, "+
            $"render {lensFov:F3} deg / {lensScale:F3}x, projected {worldScale:F3}x, {pixels}px feed, focal {focal:F1} px, radius {radius:F1} px, "+
            $"LCD {(mode>1?label:"off")}, reference {range:F2} m";
        Logger.LogInfo(sample);
    }

    float report;
    void LateUpdate()
    {
        if(!self||errors>0||restored||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(stage<4){Setup();return;}
            int count=frames();
            if(lastFrames!=count)
            {
                lastFrames=count;changes++;lastRender=Now;
            }
            Check(home&&player.Aircraft==home&&team&&team.CommandOwner==owner,"Lost original aircraft or Atlas ownership");
            if(stage==4&&Input.GetKeyDown(KeyCode.F9))
            {
                Check(index==7&&mode==20&&stows==2,"F9 was not exercised under the raised 20x sight");
                stage=5;start=Now;mode=-1;status="restoring native camera";
            }
            if(stage==5)
            {
                var manager=CameraStateManager.i;
                restored=Now-start>.55f&&!VcsLink.Local&&!VcsView.Active&&Quiet()&&manager&&
                    manager.mainCamera==main&&main.targetTexture==originalTarget&&manager.followingUnit==home&&
                    (manager.currentState==manager.cockpitState||manager.currentState==manager.chaseState)&&
                    team.Members.All(m=>VcsMotor.Driver(m)==null);
                return;
            }
            if(!Control)return;
            if(index!=VcsLink.Index)MemberChanged();
            Check(main==VcsView.Camera&&VcsLink.Controls(player,team)&&token!=0&&token==VcsLink.Assignment(team)&&
                VcsMotor.Driver(soldier)!=null,"Soldier, camera or control assignment changed");
            if(Vcs.Roster||DynamicMap.mapMaximized)return;
            if(!target)
            {
                if(Now<retry)return;
                retry=Now+.3f;
                if(index==0){originalTarget=main.targetTexture;mask=main.cullingMask;}
                blocked=null;
                if(!FaceRow(index==0)&&!FaceRow(index!=0))
                {
                    status="waiting for a clear APC sightline";
                    Check(Now-bearingAt<3,$"Atlas {index+1} at {main.transform.position.ToGlobalPosition()} blocked by {blocked??"terrain or no hit"}");
                }
                return;
            }
            InputSample();
            Observe();
            if(mode<0&&Now>report&&Now-settling>1)
            {
                report=Now+1;
                Logger.LogInfo($"TwinLens waiting for {status}. Slot {index+1}, {observed}x, peripheral {fov:F2} / {peripheral:F3}, "+
                    $"lens {lensFov:F3} / {lensScale:F3}, aspect {lensAspect:F2}, radius {radius:F1}, frames {lastFrames}, "+
                    $"reads {label} vs {range:F1} m, active={active()}, fallback={unavailable()}");
            }
        }
        catch(Exception ex){Fail(ex);}
    }

    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"selected",stage==3},{"rifle",index==0&&mode==0},{"sniper",index==7&&mode==0},
        {"roster",Vcs.Roster},{"stage",stage},{"index",index+1},{"role",soldier?.Role.ToString()??""},
        {"optic",mode},{"zoom",observed},{"clicks",clicks},{"wheel",wheel},{"pairs",pairs},
        {"moved",moved},{"gain",Round(normalized)},{"lean",Round(lean)},{"stows",stows},
        {"fov",Round(fov)},{"peripheral",Round(peripheral)},{"lens_fov",Round(lensFov)},
        {"lens_gain",Round(lensScale)},{"world_gain",Round(worldScale)},{"focal_px",Round(focal)},{"radius_px",Round(radius)},
        {"frames",lastFrames},{"render_events",renderCount},{"label",label},{"ray_m",Round(range)},
        {"sample",sample},{"status",status},{"errors",errors},{"reason",reason},{"restored",restored},
        {"hints",Time.frameCount-lastPrompt<=3},{"lcdSamples",sideSamples},
        {"complete",errors==0&&sideSamples>3&&restored&&seen==31&&pairs==5&&!moved&&lean<.005f&&clicks==2&&wheel==7&&stows==2}
    };
}
