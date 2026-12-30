using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using UnityEngine;
using UnityEngine.Rendering;

// Only built with Build.ps1 -Inspection. This second plugin is absent from
// the firing scenarios. It shares the normal test's mission, leader assignment,
// F interaction, crew approach and F9 release, skipping shots and ammo setup.
[BepInPlugin("leo.vcs.inspect","Battery camera and LOD inspection","1.0.0")]
[BepInDependency("leo.vcs.battery")]
[DefaultExecutionOrder(8401)]
public sealed class BatteryInspection:BaseUnityPlugin
{
    Harmony hooks;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        var view=Config.Bind("Probe","Angle",0,"Pad times ten plus view 1..5.");
        hooks=new Harmony("leo.vcs.inspect");
        VcsPeerTest.SurveySetup(hooks,view);
    }
    void OnDestroy(){hooks?.UnpatchSelf();}
    public Dictionary<string,object> AgenticState()=>VcsPeerTest.SurveyState();
}

public sealed partial class VcsPeerTest
{
    static ConfigEntry<int> surveyAngle;
    static readonly System.Reflection.FieldInfo directRig=AccessTools.Field(typeof(VcsDirectLoad),"rig");
    readonly List<(Renderer renderer,bool prior)> originals=new();
    readonly Dictionary<Renderer,bool> preBind=new();
    Transform assembly,pivot;
    MeshRenderer[] geometry;
    int pad,choice,frameAt,consecutive,surveyView,surveyMask,restored,reviewed;
    int highCount,midCount,nativeCount,highOff,midOff,highTotal,midTotal,highTris,midTris;
    float changedAt,effective,normalDistance;
    bool single,restoredCamera;
    Vector3 normalEye;
    int Requested=>surveyAngle!=null&&surveyAngle.Value/10==profile?surveyAngle.Value%10:0;
    bool Exterior=>profile>0&&pad==profile&&Controlling&&Requested>=1&&Requested<=4;

    internal static void SurveySetup(Harmony h,ConfigEntry<int> angle)
    {
        surveyAngle=angle;
        var type=typeof(VcsPeerTest);
        h.Patch(AccessTools.Method(type,nameof(Observe)),prefix:new HarmonyMethod(type,nameof(Survey)));
        h.Patch(AccessTools.Method(typeof(VcsHud),"Draw"),prefix:new HarmonyMethod(type,nameof(ShowInStation)));
        foreach(var mode in new[]{typeof(VcsDirectLoad),typeof(VcsHowitzer)})
            h.Patch(AccessTools.Method(mode,"Camera"),postfix:new HarmonyMethod(type,nameof(Lens)));
        h.Patch(AccessTools.Method(typeof(DirectModel),"Bind"),prefix:new HarmonyMethod(type,nameof(BeforeDirect)));
        h.Patch(AccessTools.Method(typeof(CannonModel.HowitzerBody),"Bind"),prefix:new HarmonyMethod(type,nameof(BeforeField)));
    }
    internal static Dictionary<string,object> SurveyState()
    {
        var q=running;
        if(!q)return new Dictionary<string,object>();
        return new Dictionary<string,object>{
            {"pad",q.pad},{"view",q.surveyView},{"mask",q.surveyMask},{"effective",q.effective},
            {"level",StationDetail.Level},{"fullTris",q.highTris},{"midTris",q.midTris},
            {"full",q.highCount},{"mid",q.midCount},{"native",q.nativeCount},
            {"fullOff",q.highOff},{"midOff",q.midOff},{"stock",StationDetail.StockVisible},
            {"single",q.single},{"eye",q.normalDistance},{"camera",q.restoredCamera},
            {"restored",q.restored},{"reviewed",q.reviewed},{"originals",q.originals.Count}
        };
    }

    // Before Bind masks the donor, take an independent snapshot of the real
    // renderer flags. Compare the selected subset with the saved donor list.
    static void BeforeDirect(Member __0,FieldWeapon __1)
    {
        var q=running;
        if(!q||__0==null||__0!=q.gunner||q.profile==0||q.Howitzer)return;
        q.SaveDonor(__1?__1.transform:__0.Part.transform);
    }
    static void BeforeField(FieldWeapon __0)
    {
        var q=running;
        if(q&&q.Howitzer&&__0&&__0==q.field)q.SaveDonor(__0.transform);
    }
    void SaveDonor(Transform root)
    {
        if(preBind.Count!=0||!root)return;
        foreach(var r in root.GetComponentsInChildren<Renderer>(true))preBind[r]=r.forceRenderingOff;
    }
    static bool ShowInStation()=>!running||!running.Exterior;
    static void Lens(Transform __0,Member __1,ref float __2)
    {
        var q=running;
        if(!q||q.errors!=0||__1==null||__1!=q.gunner||q.pad!=q.profile||!q.pivot)return;
        try
        {
            q.normalEye=__0.position;
            q.frameAt=Time.frameCount;
            if(q.Exterior)q.Viewpoint(__0,ref __2);
        }
        catch(Exception ex){q.errors++;q.reason=ex.GetBaseException().Message;q.Logger.LogError(ex);}
    }
    static bool Drawable(Renderer r)=>r&&r.enabled&&r.gameObject.activeInHierarchy&&!r.forceRenderingOff&&
        r.shadowCastingMode!=ShadowCastingMode.ShadowsOnly;
    static bool Reduced(Renderer r)=>r.name.StartsWith("VCS / LOD1 / ",StringComparison.Ordinal);
    void Viewpoint(Transform eye,ref float fov)
    {
        int n=Requested;
        var axis=n==4?new Vector3(.9f,.51f,-.69f):new Vector3(-1,.42f,.61f);
        var orientation=Quaternion.LookRotation(-pivot.TransformDirection(axis.normalized),pivot.up);
        var target=pivot.position;
        float range=n==2?16f:60f;fov=64;
        if(n==1||n==4)
        {
            // Frame every active source mesh even if the previous frame used
            // the stock rendition. Include ground contact under the carriage.
            fov=40;
            var inverse=Quaternion.Inverse(orientation);
            var low=inverse*(assembly.parent.position-target);
            var high=low;
            foreach(var r in geometry)
            {
                if(!r||Reduced(r)||!r.gameObject.activeInHierarchy||!r.enabled)continue;
                var b=r.bounds;
                for(int k=0;k<8;k++)
                {
                    var p=inverse*(b.center-target+Vector3.Scale(b.extents,
                        new Vector3((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1)));
                    low=Vector3.Min(low,p);high=Vector3.Max(high,p);
                }
            }
            var span=(high-low)*.5f;
            float aspect=(float)Screen.width/Mathf.Max(1,Screen.height);
            float slope=Mathf.Tan(fov*Mathf.Deg2Rad*.5f);
            range=span.z+Mathf.Max(span.x/(aspect*.84f),span.y/.78f)/slope;
            target+=orientation*((high+low)*.5f);
            range=Mathf.Clamp(range,1.3f,11.4f);
        }
        eye.SetPositionAndRotation(target-orientation*Vector3.forward*range,orientation);
    }

    static bool Survey(VcsPeerTest __instance)
    {
        // Keep the normal probe's mission readiness, lease acquisition,
        // driver checks and final release. Inspect only the active station.
        var q=__instance;
        if(!q||q.profile==0||!q.ready)return true;
        if(!q.Controlling)
        {
            if(!q.canReturn||VcsView.Active||VcsLink.Local||VcsLink.Pending)return true;
            if(!q.StockReturned())return false;
            q.restored=q.profile;q.reviewed|=1<<(q.profile-1);q.preBind.Clear();
            return true;
        }
        q.InspectStation();
        return false;
    }
    bool StockReturned()
    {
        if(!restoredCamera||surveyMask!=31||StationDetail.Level!=-1||
           VcsHowitzer.Station||VcsDirectLoad.Station||assembly&&assembly.gameObject.activeInHierarchy)return false;
        foreach(var p in originals)
            if(!p.renderer||p.renderer.forceRenderingOff!=p.prior)return false;
        return originals.Count>0;
    }
    void InspectStation()
    {
        if(token==0)token=VcsLink.Assignment(team);
        Require(token!=0&&token==VcsLink.Assignment(team)&&team.CommandOwner==owner&&
            members.SequenceEqual(team.Members)&&members.Length==team.AliveCount,"Unexpected change while inspecting crew");
        ammo=Stock;
        if(!station)
        {
            if(!Assigned||VcsKit.Slot!=2||VcsKit.DrawTime>0||Time.time<VcsMotor.Driver(gunner).ReadyAt)return;
            if(Howitzer?!VcsHowitzer.Station:!VcsDirectLoad.Station||
                !Portable&&VcsMotor.Driver(gunner).Mount!=field)return;
            stable=Settled?stable+Mathf.Min(.06f,Time.deltaTime):0;
            if(stable<.65f)return;
            StartSurvey();
        }
        Require(initial==ammo&&shots==0&&!Active,"Survey changed ammunition or activated firing controls");
        int n=Requested;
        if(n<1||n>5||Time.frameCount-frameAt>1)return;
        if(choice!=n)
        {
            choice=n;surveyView=consecutive=0;single=false;changedAt=Time.unscaledTime;
        }
        if(surveyView==surveyAngle.Value||Time.unscaledTime-changedAt<.53f)return;
        if(!Sample(n)){consecutive=0;return;}
        if(++consecutive<3)return;
        surveyView=surveyAngle.Value;surveyMask|=1<<(n-1);
        Logger.LogInfo($"Inspection pad {profile} view {n} level {StationDetail.Level}, equivalent range {effective:0.00} m, full {highCount}/{highTotal} ({highTris} triangles), reduced {midCount}/{midTotal} ({midTris} triangles), stock {nativeCount}/{originals.Count}");
        if(n==5&&surveyMask==31)
        {
            restoredCamera=true;canReturn=true;
        }
    }
    void StartSurvey()
    {
        originals.Clear();
        if(Howitzer)
        {
            var body=VcsHowitzer.Body;
            assembly=body.Assembly;pivot=body.Root;originals.AddRange(body.Stock);
        }
        else
        {
            var model=(DirectModel)directRig.GetValue(null);
            assembly=pivot=model.Root;originals.AddRange(model.Stock);
        }
        Require(assembly&&pivot&&originals.Count!=0,"Missing station or native renderers on pad "+profile);
        foreach(var p in originals)
            Require(p.renderer&&preBind.TryGetValue(p.renderer,out bool was)&&was==p.prior,
                "Pre-bind visibility did not match the retained stock renderer");
        geometry=assembly.GetComponentsInChildren<MeshRenderer>(true);
        station=true;pad=profile;initial=ammo=Stock;
        choice=surveyView=surveyMask=consecutive=highTris=midTris=0;
        restoredCamera=single=false;
        Logger.LogInfo($"Reviewing pad {profile}, {originals.Count} original renderers, {initial} rounds.");
    }
    bool Sample(int n)
    {
        var cam=VcsView.Camera;
        if(!cam||!assembly||!pivot)return false;
        var eye=cam.transform.position;
        effective=Vector3.Distance(eye,pivot.position)*Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad)/Mathf.Tan(32*Mathf.Deg2Rad);
        normalDistance=Vector3.Distance(eye,normalEye);
        int level=n==2?1:n==3?2:0;
        if(StationDetail.Level!=level||n==5&&normalDistance>.19f||n!=5&&normalDistance<.6f)return false;
        if(level==0?effective>=9f:Mathf.Abs(effective-(level==1?16f:60f))>(level==1?1.8f:6f))return false;
        highCount=midCount=nativeCount=highOff=midOff=highTotal=midTotal=0;
        highTris=StationDetail.HighTriangles;midTris=StationDetail.MidTriangles;
        // The intermediate children can be created lazily on first use.
        geometry=assembly.GetComponentsInChildren<MeshRenderer>(true);
        foreach(var r in geometry)
        {
            if(Reduced(r)){midTotal++;if(r.forceRenderingOff)midOff++;if(Drawable(r))midCount++;}
            else {highTotal++;if(r.forceRenderingOff)highOff++;if(Drawable(r))highCount++;}
        }
        bool stockFlags=true;
        foreach(var p in originals)
        {
            if(!p.renderer)return false;
            if(Drawable(p.renderer))nativeCount++;
            stockFlags&=p.renderer.forceRenderingOff==(level!=2||p.prior);
        }
        single=stockFlags&&StationDetail.StockVisible==(level==2)&&highTotal>0&&highTris>0&&
            (level==2?nativeCount>0:nativeCount==0)&&
            (level==0?highCount>0:highCount==0&&highOff==highTotal)&&
            (level==1?midCount>0:midCount==0&&midOff==midTotal)&&
            (n==1||midTotal>0&&midTris>0&&midTris<highTris);
        return single;
    }
}
