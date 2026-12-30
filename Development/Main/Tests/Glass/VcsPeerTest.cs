using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// The scenario sends E, RMB, wheel notches and F9. The only view input
// supplied here is a repeatable bearing towards the middle parked carrier.
[BepInPlugin("leo.vcs.glass","BattleSpace optical inspection","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    Harmony hooks;
    Squad team;
    Member gunner;
    Gun gun;
    Collider target;
    ulong owner;
    int stage,releases,errors,power,settled,seen,labels,baseline,layoutFrame=-1,quiet;
    float start,slant,fov,drop,sixDrop,residual,edge;
    string readout="",reason="",sample="";
    bool six,twenty,cannon,stowed,captured,spacing;
    string Key=>releases==0?"SNIPER_TEAM":"CANNON120";
    bool Control=>team&&VcsLink.Local==team&&VcsView.Active&&VcsLink.Index==0&&
        team.Mode==SquadMode.Ground&&team.Members[0]==gunner&&VcsMotor.Driver(gunner)!=null;

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        VcsCaptureFrame.Attach(gameObject);
        self=this;hooks=new Harmony("leo.vcs.glass");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(Focus));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input,
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Point)));
        hooks.Patch(AccessTools.Method(typeof(VcsRangeScale),"Layout"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Ladder)));
        hooks.Patch(AccessTools.Method(typeof(VcsHud),"RifleReticle"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(RifleDisplay)));
        hooks.Patch(AccessTools.Method(typeof(VcsHud),"GlassNumbers"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Display)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    // Existing Kit fixture accommodation for minimized virtual input and
    // the framework's hardpoint reply size. Keep the actual aircraft intact.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    static void Point()
    {
        var t=self;
        if(!t||t.stage!=4||!t.Control||!VcsView.Camera)return;
        var axis=t.target?t.target.bounds.center-VcsView.Camera.transform.position:new Vector3(0,-1.6f,155);
        var a=Quaternion.LookRotation(axis).eulerAngles;
        Vcs.Yaw=a.y;Vcs.Pitch=Mathf.DeltaAngle(0,a.x);
    }
    static void Ladder(int __0,float __1,int __result)
    {
        if(!self||!self.Control||!VcsKit.Zoomed||!VcsView.Camera||__0<10)return;
        try{self.CheckScale(__1,__result);}catch(Exception e){self.Fail(e);}
    }
    void CheckScale(float focal,int n)
    {
        layoutFrame=Time.frameCount;labels=0;spacing=true;
        float previous=0;
        for(int i=0;i<n;i++)
        {
            var tick=VcsRangeScale.Ticks[i];
            if(tick.Delta.y-previous<3.98f)spacing=false;
            previous=tick.Delta.y;
            if(tick.Label!=null&&tick.Label.EndsWith(" m")&&
                int.TryParse(tick.Label.Substring(0,tick.Label.Length-2),out int value)&&value>0)labels++;
        }
        // Invert the rendered 1000 m sample through the separate moving-target
        // predictor. The recovered launch direction must be the actual bore.
        var eye=VcsView.Camera.transform;
        var mark=VcsRangeScale.Marks[9];
        var point=new Vector3(mark.Tangent.x,-mark.Tangent.y,1).normalized*mark.Metres;
        var offset=releases==0?VcsMotor.RifleOffset:
            eye.InverseTransformPoint(gunner.Part.transform.TransformPoint(new Vector3(0,.9f,.75f)))+Vector3.forward*1.9f;
        var axis=releases==0?(Vector3.forward*VcsMotor.RifleConvergence-offset).normalized:Vector3.forward;
        var info=gun.info;
        residual=mark.Metres==1000&&VcsBearing.Predict(eye.TransformDirection(point-offset),Vector3.zero,
            info.muzzleVelocity,info.dragCoef,info.gravMult,Time.fixedDeltaTime,out var recovered)?
            (recovered-eye.TransformDirection(axis)).magnitude*1000:999;
        drop=mark.Tangent.y*focal*VcsDismount.Scale;
    }
    static void RifleDisplay()
    {
        if(!self||self.releases!=0||!VcsRifleGlass.Active||!VcsRifleGlass.LensCamera)return;
        int metres=(int)AccessTools.Field(typeof(VcsRangeDisplay),"value").GetValue(null);
        Display($"{metres} m");
    }
    static void Display(string __2)
    {
        if(!self||!self.Control||!VcsKit.Zoomed||!VcsView.Camera||Vcs.Aim<.99f)return;
        try{self.Measure(__2);}catch(Exception e){self.Fail(e);}
    }
    void Measure(string text)
    {
        var camera=VcsView.Camera;
        int now=Mathf.RoundToInt(VcsKit.Magnification);
        if(now!=power){power=now;settled=seen=0;captured=false;baseline=VcsOpticalGlass.Frames;}
        bool rifle=releases==0;
        if(rifle)
        {
            // Recover on-screen focal length from the off-axis lens camera
            // and its actual aperture. The peripheral image stays at 67 deg.
            if(!VcsRifleGlass.Active||!VcsRifleGlass.LensCamera)return;
            fov=VcsRifleGlass.LensCamera.fieldOfView;
            float focal=VcsRifleGlass.Radius*VcsRifleGlass.Overscan/Mathf.Tan(fov*.5f*Mathf.Deg2Rad);
            float reference=.5f*Screen.height/Mathf.Tan(33.5f*Mathf.Deg2Rad);
            if(Mathf.Abs(camera.fieldOfView-67)>.16f||Mathf.Abs(focal/reference-power)>.02f||
                Mathf.Abs(focal-VcsRifleGlass.Focal)>.08f)return;
        }
        else
        {
            fov=camera.fieldOfView;
            if(Mathf.Abs(fov-2*Mathf.Atan(.6619f/power)*Mathf.Rad2Deg)>.16f)return;
        }
        if(++settled<4)return;
        seen=power;
        if(captured||power!=6&&power!=20&&power!=4)return;
        var eye=camera.transform;
        var hit=Physics.RaycastAll(eye.position,eye.forward,30000,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)
            .Where(x=>x.distance>.05f&&!x.collider.transform.IsChildOf(gunner.Part.transform))
            .OrderBy(x=>x.distance).FirstOrDefault();
        slant=hit.distance;readout=text;
        float r=rifle?VcsRifleGlass.Radius:Screen.height*VcsOpticalGlass.Radius;
        edge=.9f*r-(rifle?VcsRifleGlass.Offset(.9f*r,r):VcsOpticalGlass.Offset(.9f*r,r));
        bool measured=slant>3&&VcsKit.Measured&&Mathf.Abs(VcsKit.Range-slant)<1.5f&&string.Equals(text,$"{VcsKit.Range:0} m");
        bool bent=VcsOpticalGlass.Frames>baseline&&edge>1&&(rifle?VcsRifleGlass.Offset(10,r):VcsOpticalGlass.Offset(10,r))==10;
        bool calibrated=layoutFrame==Time.frameCount&&spacing&&labels>=2&&drop>0&&residual<.25f;
        bool fit=measured&&bent&&calibrated;
        if(power==6&&releases==0){six=fit;sixDrop=drop;}
        if(power==20&&releases==0)twenty=fit&&six&&Mathf.Abs(drop/sixDrop-20f/6)<.08f;
        if(power==4&&releases==1)cannon=fit&&CannonRules.IsGun(gun);
        string info=$"{gun.info.shortName} {power}x FOV {fov:F2}, {readout} vs {slant:F1} m on {(hit.collider?hit.collider.name:"none")}, "+
            $"rim {edge:F1}px, labels {labels}, 1 km {drop:F2}px, error {residual:F3} mrad";
        if(settled==4||fit&&sample!=info)Logger.LogInfo(info);
        sample=info;captured=fit;
    }
    void Fail(Exception e){if(errors++==0){reason=e.Message;Logger.LogError(e);}}
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>
    {
        {"selected",stage==3?Key:""},{"controlled",stage==4&&Control?Key:""},
        {"seen",seen},{"power",VcsKit.Magnification},{"six",six},{"twenty",twenty},{"cannon",cannon},
        {"stowed",stowed},{"released",releases},{"sample",sample},{"frames",VcsOpticalGlass.Frames},
        {"reason",reason},{"errors",errors},{"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(!self||errors>0||releases==2||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||!player.Aircraft)return;
            if(stage==0)
            {
                if(!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4||!DynamicMap.i)return;
                team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key==Key&&SquadOwnership.CanCommand(x,player));
                if(!team||VcsRules.Leader(team)!=0)return;
                gunner=team.Members[0];gun=gunner.Weapon as Gun;owner=team.CommandOwner;
                if(!gun||releases==0&&!PrecisionWeapons.Heavy(gunner))throw new Exception("Unexpected gun profile");
                var centre=new GlobalPosition(27923,139,-19165).ToLocalPosition();
                var vehicle=UnitRegistry.allUnits.Where(u=>u&&u.definition&&u.definition.jsonKey=="6x6_1_APC")
                    .OrderBy(u=>(u.transform.position-centre).sqrMagnitude).FirstOrDefault();
                if(vehicle)target=vehicle.GetComponentsInChildren<Collider>().Where(c=>c.enabled&&!c.isTrigger&&
                    ShotPath.IsPhysicalLayer(c.gameObject.layer)).OrderByDescending(c=>c.bounds.size.sqrMagnitude).FirstOrDefault();
                NavigationPolicy.Hold(team);start=Time.time;stage=1;
            }
            if(stage==1&&Time.time-start>1.5f&&(releases==0||Emplacements.Deployed(team,gunner,team.WalkingSpeed)))
            {DynamicMap.i.Maximize();stage=2;start=Time.time;}
            if(stage==2&&Time.time-start>.55f)
            {
                DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(team.Vehicle);
                if(NativeInfantryPage.Selection(DynamicMap.i).Contains(team))stage=3;
            }
            if(stage==3&&Control){stage=4;captured=false;seen=power=quiet=0;}
            if(stage!=4)return;
            if(Control)
            {
                if(!VcsKit.Zoomed&&Vcs.Aim<.01f&&VcsView.Camera&&VcsView.Camera.fieldOfView>64)
                {
                    if(baseline!=VcsOpticalGlass.Frames){baseline=VcsOpticalGlass.Frames;quiet=0;}
                    if(++quiet>=4&&seen==20&&releases==0)stowed=true;
                }
                else quiet=0;
                return;
            }
            var manager=CameraStateManager.i;
            if(VcsLink.Local||VcsView.Active||!manager||team.CommandOwner!=owner||VcsMotor.Driver(gunner)!=null||
                manager.followingUnit!=player.Aircraft)return;
            releases++;stage=seen=0;team=null;gunner=null;gun=null;
        }
        catch(Exception e){Fail(e);}
    }
}
