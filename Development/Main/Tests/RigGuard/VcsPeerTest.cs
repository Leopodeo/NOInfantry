using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Rendering;

// Agentic only. Aim the real camera between near, distant, out-of-frame and
// optical views before the ordinary infantry pose pass at execution order 450.
[BepInPlugin("leo.vcs.rigguard","VCS thermal LOD exercise","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(355)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest probe;
    static readonly Vector2[] views=new[]{
        new Vector2(3,53),new Vector2(23,53),new Vector2(163,55),new Vector2(-4,50),
        new Vector2(-23,50),new Vector2(23,53),new Vector2(23,12),new Vector2(4,51)};
    Harmony hooks;
    Squad team;
    GroundVehicle vehicle;
    Camera eye;
    SkinnedMeshRenderer gun,trim;
    Mesh nearGun,midGun,nearTrim,midTrim;
    Material weapon,clothes;
    bool released,started,finished,oldMotionGun,oldMotionTrim;
    int first,sim,close,medium,actual,accepted,delayed,weaponChanges,trimChanges,strideErrors,errors,restores;
    string reason="";
    float settled;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        probe=this;
        hooks=new Harmony("leo.vcs.rigguard");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsRigGuard),"Ready"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Read)));
        Application.logMessageReceived+=CheckLog;
        RenderPipelineManager.beginCameraRendering+=Thermal;
        RenderPipelineManager.endCameraRendering+=Observe;
    }
    void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering-=Thermal;
        RenderPipelineManager.endCameraRendering-=Observe;
        Application.logMessageReceived-=CheckLog;
        hooks?.UnpatchSelf();probe=null;
    }
    static void CheckLog(string text,string trace,LogType type)
    {
        if(probe&&text.Contains("expected mesh data size and vertex stride"))
        {++probe.strideErrors;probe.reason=text;}
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        foreach(var row in rows)row.Remove("mounts");
    }
    static void Read(SkinnedMeshRenderer __0,Mesh __1,bool __result)
    {
        var q=probe;
        if(!q||!q.started||q.finished||(__0!=q.gun&&__0!=q.trim))return;
        if(__result)++q.accepted;else ++q.delayed;
        if(__result&&__0.sharedMesh!=__1)
        {q.reason="Accepted stale mesh for extra draw";q.errors++;}
    }
    void Thermal(ScriptableRenderContext context,Camera rendered)
    {
        if(eye&&eye==rendered&&started&&!finished&&errors==0)
            VcsThermal.Cab(rendered);
    }
    Mesh previousGun,previousTrim;
    void Observe(ScriptableRenderContext context,Camera rendered)
    {
        if(!started||finished||!eye||rendered!=eye||errors!=0||!gun||!trim)return;
        if(gun.sharedMesh==nearGun&&trim.sharedMesh==nearTrim)close++;
        if(gun.sharedMesh==midGun&&trim.sharedMesh==midTrim)medium++;
        if(previousGun&&gun.sharedMesh!=previousGun)weaponChanges++;
        if(previousTrim&&trim.sharedMesh!=previousTrim)trimChanges++;
        previousGun=gun.sharedMesh;previousTrim=trim.sharedMesh;
        if(gun.sharedMaterial!=weapon||trim.sharedMaterial!=clothes||!gun.enabled||!trim.enabled||
            gun.skinnedMotionVectors!=oldMotionGun||trim.skinnedMotionVectors!=oldMotionTrim||
            previousGun!=nearGun&&previousGun!=midGun||previousTrim!=nearTrim&&previousTrim!=midTrim)
        {reason="Original materials or renderer state changed";errors++;}
        else restores++;
        actual=VcsThermal.Frames-first;
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"started",started},{"finished",finished},{"restored",released},{"frames",sim},{"thermal",actual},
        {"close",close},{"medium",medium},{"accepted",accepted},{"delayed",delayed},{"checks",restores},
        {"gunSwaps",weaponChanges},{"kitSwaps",trimChanges},{"strideErrors",strideErrors},{"errors",errors},{"reason",reason}
    };
    void LateUpdate()
    {
        if(!probe||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    void Frame()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player.HQ||!player.Aircraft||
            !player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4||!CameraStateManager.i)return;
        if(finished){released=!VcsVehicle.Active&&!VcsVehicle.Pending;return;}
        if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Mode==SquadMode.Ground&&
            x.Spec.Key=="RIFLE_SQUAD"&&SquadOwnership.CanCommand(x,player));
        if(!team)return;
        if(!vehicle)vehicle=UnityEngine.Object.FindObjectsByType<GroundVehicle>(FindObjectsSortMode.None)
            .FirstOrDefault(v=>v&&v.NetworkHQ==player.HQ&&v.definition&&v.definition.jsonKey=="MBT1");
        if(!vehicle)return;
        if(settled==0){NavigationPolicy.Hold(team);settled=Time.unscaledTime;return;}
        if(Time.unscaledTime-settled<2)return;
        if(!started)
        {
            if(!VcsVehicle.Active){if(!VcsVehicle.Pending)VcsVehicle.Take(vehicle,VehicleSeat.Gunner);return;}
            if(VcsVehicle.Local!=vehicle)throw new Exception("Test seat unavailable");
            eye=CameraStateManager.i.mainCamera;
            if(!eye)return;
            var soldier=team.Members.First(x=>x.Role==Role.Rifle).Part.transform;
            var skins=soldier.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            gun=skins.FirstOrDefault(x=>x&&FieldWeapons.Pair(x.sharedMesh,out var full,out _)&&full.name=="Field_Rifle_IbisWeapons");
            trim=skins.FirstOrDefault(x=>x&&FieldUniform.Pair(x.sharedMesh,out _,out _));
            if(!gun||!trim)
            {
                var point=soldier.position+Vector3.up*1.14f;
                // Wait for the core's normal proximity-based rig activation.
                eye.transform.SetPositionAndRotation(point+Vector3.back*4,Quaternion.identity);
                eye.fieldOfView=53;
                reason="Waiting for normal field rig";return;
            }
            if(!FieldWeapons.Pair(gun.sharedMesh,out nearGun,out midGun)||!FieldUniform.Pair(trim.sharedMesh,out nearTrim,out midTrim)||
                nearGun.vertexCount==midGun.vertexCount||nearTrim.vertexCount==midTrim.vertexCount)throw new Exception("Missing LOD pairs");
            weapon=gun.sharedMaterial;clothes=trim.sharedMaterial;oldMotionGun=gun.skinnedMotionVectors;oldMotionTrim=trim.skinnedMotionVectors;
            first=VcsThermal.Frames;started=true;reason="";
        }
        if(sim>=640){finished=true;VcsVehicle.Release();return;}
        Vector2 v=views[(sim/10)%views.Length];
        var focus=team.Members.First(x=>x.Role==Role.Rifle).Part.transform.position+Vector3.up*1.14f;
        var axis=new Vector3(.73f,.075f,.67f).normalized;
        eye.transform.SetPositionAndRotation(focus+axis*Mathf.Abs(v.x),Quaternion.LookRotation(v.x<0?axis:-axis));
        eye.fieldOfView=v.y;
        sim++;
    }
}
