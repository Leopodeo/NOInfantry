using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.IO;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using Newtonsoft.Json;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Rendering;

// Isolated fixture. The input driver supplies gunner commands to the existing
// station. It never writes a trigger to Gun, touches ammo, sets the weapon bit,
// creates bullets or changes the gun's tracer configuration.
[BepInPlugin("leo.vcs.tracernet","Private SPAAG peer observer","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static T Field<T>(string name)=>(T)AccessTools.Field(V,name).GetValue(null);
    static object Get(object o,string name)=>o==null?null:AccessTools.Field(o.GetType(),name).GetValue(o);
    static VcsPeerTest self;
    static FieldInfo sample;
    Harmony probes;
    ConfigEntry<int> step;
    GroundVehicle bus;
    Player original;
    Aircraft plane;
    Gun gun;
    Transform nozzle;
    WeaponStation station;

    bool ready,host,parked,unchanged=true,claimed,seenMask,visualOnly=true,seatOut,observed;
    int prev,errors,faults,rounds,tagged,spawned,starts,visible,active,baseAmmo,gunIndex=-1;
    float began,settled,stoppedAt;
    string reason="",photo;
    bool Own=>bus&&VcsVehicle.Active&&VcsVehicle.Local==bus;
    bool Mask=>bus&&station!=null&&bus.NetworkremoteWeaponStates.Get(station.Number);
    bool Headless=>GameManager.IsHeadless||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null;
    bool Clear=>Field<IDictionary>("armed").Count==0&&Field<IDictionary>("reserved").Count==0;
    bool Quiet=>ready&&!Mask&&Time.unscaledTime-stoppedAt>.42f;
    bool RoundA=>prev==1||prev==2;
    bool OwnerPhase=>RoundA?host:!host;
    bool Sampled=>seenMask&&rounds>=3&&starts==rounds&&spawned>0&&tagged>=1&&
        visualOnly&&(Headless||active>0&&visible>0);
    bool Released=>!VcsVehicle.Pending&&!Own&&Clear&&Quiet;
    bool HasPhoto=>host||Headless||photo!=null&&File.Exists(photo+".png")&&File.Exists(photo+".json");
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"step",prev},{"parked",parked},{"seat",VcsVehicle.Seat.ToString()},
        {"status",VcsVehicle.ReticleState.ToString()},{"claimed",claimed},{"mask",Mask},
        {"rendered",!Headless},{"owner",Own},{"seenMask",seenMask},{"quiet",Quiet},
        {"sampled",Sampled},{"observer",observed},{"released",Released},{"unchanged",unchanged},
        {"rounds",rounds},{"spawned",spawned},{"tagged",tagged},{"trajectories",starts},
        {"visible",visible},{"active",active},{"authority",visualOnly},{"screen",HasPhoto},
        {"ammo",gun?gun.GetAmmoTotal():0},{"ammoOk",gun&&gun.GetAmmoTotal()==baseAmmo-spawned},
        {"errors",errors},{"faults",faults},{"reason",reason}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"Private peer sequence");
        probes=new Harmony("leo.vcs.tracernet");
        var read=AccessTools.Method(V,"ReadControls");
        sample=AccessTools.Field(read.GetParameters()[0].ParameterType,"Input");
        probes.Patch(read,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Sample)));
        probes.Patch(AccessTools.Method(typeof(Gun),"SpawnBullet"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Fired)));
        probes.Patch(AccessTools.Method(typeof(BulletSim),"AddBullet"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Round)){priority=Priority.Last});
        probes.Patch(AccessTools.Method(typeof(BulletSim.Bullet),"TrajectoryTrace"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Trace)){priority=Priority.Last});
        probes.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        Application.logMessageReceived+=WatchLogs;
        RenderPipelineManager.beginCameraRendering+=Side;
        RenderPipelineManager.endCameraRendering+=Restore;
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=WatchLogs;
        RenderPipelineManager.beginCameraRendering-=Side;
        RenderPipelineManager.endCameraRendering-=Restore;
        if(lens)ResetLens();
        self=null;probes?.UnpatchSelf();
    }
    void WatchLogs(string text,string stack,LogType kind)
    {
        if(ready&&(kind==LogType.Exception||kind==LogType.Error||kind==LogType.Assert))faults++;
    }
    static void Sample(object __0)
    {
        var q=self;
        if(!q||!q.ready||!q.Own||q.errors!=0)return;
        var intent=(VehicleIntent)sample.GetValue(__0);
        intent.Weapon=(byte)q.gunIndex;intent.AutoGun=false;intent.Aim=false;
        intent.Azimuth=0;intent.Pitch=-16;
        intent.Fire=(q.prev==2||q.prev==4)&&Time.unscaledTime-q.began<1.6f;
        sample.SetValue(__0,intent);
    }
    static void Fired(Gun __instance,bool __runOriginal)
    {
        if(self&&self.ready&&self.gun==__instance&&__runOriginal)self.spawned++;
    }
    static void Round(Gun ___gun,Transform __0,bool __4,bool ___visualOnly)
    {
        var q=self;
        if(!q||!q.ready||___gun!=q.gun||!__0)return;
        q.rounds++;q.nozzle=__0;
        if(__4)q.tagged++;
        q.visualOnly&=___visualOnly!=q.host;
        q.stoppedAt=Time.unscaledTime;
    }
    static void Trace(BulletSim.Bullet __instance,Transform __0,Unit __2,bool __5)
    {
        var q=self;
        if(!q||!q.ready||!__0||__2!=q.bus||q.nozzle!=__0)return;
        q.starts++;q.visualOnly&=__5!=q.host;
        if(!__instance.tracer||!__instance.tracer.gameObject.activeInHierarchy)return;
        q.active++;
        var r=__instance.tracer.GetComponentInChildren<Renderer>(true);
        if(r&&r.enabled&&!r.forceRenderingOff)q.visible++;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Require(bool good,string message){if(!good)throw new InvalidOperationException(message);}
    void Begin(int n)
    {
        prev=n;began=Time.unscaledTime;
        if(n==1||n==3)
        {
            seenMask=claimed=seatOut=observed=false;photo=null;
            rounds=tagged=spawned=starts=active=visible=0;baseAmmo=gun.GetAmmoTotal();
            if(OwnerPhase)VcsVehicle.Take(bus,VehicleSeat.Gunner);
        }
        else if(n==2||n==4)Require(Own&&claimed,"Gunner lease not ready");
        else if(n==5||n==6){Require(Own&&Quiet,"Burst has not settled");VcsVehicle.Release();}
        Log("begin");
    }
    void Log(string tag)
    {
        Logger.LogInfo($"TRACER {tag} server={host} step={prev} role={VcsVehicle.Seat} state={VcsVehicle.ReticleState} "+
            $"mask={Mask} seen={seenMask} rounds={rounds} original={spawned} tagged={tagged} active={active} "+
            $"renderers={visible} starts={starts} authority={visualOnly} ammo={baseAmmo}->{gun.GetAmmoTotal()} ");
    }
    void LateUpdate()
    {
        if(!self||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||errors!=0)return;
        try{Observe();}
        catch(Exception e)
        {
            errors++;reason=e.GetBaseException().Message;
            Logger.LogError($"TRACER step={prev} {e}");
            if(Own)VcsVehicle.Release();
        }
    }
    int logged;
    void Observe()
    {
        parked=GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&
            player.Aircraft&&!player.Aircraft.disabled&&!player.Aircraft.HasEjected()&&
            player.Aircraft.IsLanded()&&player.Aircraft.rb&&player.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
        if(!ready)
        {
            if(!parked)return;
            if(!bus)bus=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>
                v&&v.definition&&v.definition.jsonKey=="SPAAG1"&&v.HQ.Value==player.HQ);
            if(!bus||bus.NetId==0||!VcsVehicle.Eligible(bus))return;
            if(settled==0)settled=Time.unscaledTime;
            if(Time.unscaledTime-settled<2)return;
            var mounts=(Array)AccessTools.Method(V,"WeaponsOn").Invoke(null,new object[]{bus});
            for(int i=0;i<mounts.Length;i++)
                if(Get(mounts.GetValue(i),"Weapon") is Gun g)
                {
                    gun=g;station=(WeaponStation)Get(mounts.GetValue(i),"Rack");gunIndex=i;
                    break;
                }
            Require(gun&&station!=null&&station.OwnerUnit==bus&&bus.weaponStations.Contains(station),"Missing station");
            plane=player.Aircraft;original=bus.Networkowner;host=bus.IsServer;ready=true;
            Logger.LogInfo($"TRACER {gun.info.weaponName} index={gunIndex} station={station.Number} weapons={station.Weapons.Count} "+
                $"interval={Get(gun,"fireInterval")} info={gun.info.fireInterval} ratio={Get(gun,"tracerRatio")} headless={Headless}");
            Log("ready");
        }
        if(prev!=step.Value)Begin(step.Value);
        unchanged&=bus&&bus.Networkowner==original&&parked&&player.Aircraft==plane;
        Require(unchanged,"Pilot or native owner changed");
        if(Own&&!seatOut&&!Headless)
        {
            AccessTools.Method(V,"SetInterior")?.Invoke(null,new object[]{false});seatOut=true;
        }
        var now=Time.unscaledTime;
        if(Mask){stoppedAt=now;seenMask=true;}
        if(!OwnerPhase&&!Own&&Mask)observed=true;
        claimed=Own&&VcsVehicle.Seat==VehicleSeat.Gunner&&
            Field<IDictionary>("armed").Contains(gun)&&VcsVehicle.ReticleState==VehicleSignal.Ready;
        if(!host&&!Headless&&visible>=2&&photo==null&&Mask&&prev>=1&&prev<=4&&
            lastRender!=visible&&nozzle)
        {
            captureFrame=Time.frameCount;
            photo=FirePicture(RoundA?"01-ClientObserves":"02-ClientGunner");
        }
        lastRender=visible;
        if(prev!=0&&now-began>3&&logged!=prev){logged=prev;Log("settled");}
    }
    // A one-frame observer angle only for the first, unseated client shot.
    // The second shot uses the real local gunner camera without overrides.
    int captureFrame=-1,lastRender;
    Camera lens;
    Matrix4x4 prior;
    bool custom;
    static void Side(ScriptableRenderContext _,Camera camera)
    {
        var q=self;
        if(!q||q.captureFrame!=Time.frameCount||q.lens||!q.RoundA||q.host||
            !q.nozzle||!CameraStateManager.i||camera!=CameraStateManager.i.mainCamera)return;
        q.lens=camera;q.prior=camera.worldToCameraMatrix;camera.ResetWorldToCameraMatrix();
        q.custom=q.prior!=camera.worldToCameraMatrix;
        var tr=q.nozzle;
        var origin=tr.position+tr.right*12-tr.forward*15+Vector3.up*3;
        var rotation=Quaternion.LookRotation(tr.position+tr.forward*10-origin,Vector3.up);
        camera.worldToCameraMatrix=Matrix4x4.Scale(new Vector3(1,1,-1))*Matrix4x4.TRS(origin,rotation,Vector3.one).inverse;
    }
    static void Restore(ScriptableRenderContext _,Camera camera)
    {
        if(self&&self.lens&&self.lens==camera)self.ResetLens();
    }
    void ResetLens()
    {
        if(custom)lens.worldToCameraMatrix=prior;
        else lens.ResetWorldToCameraMatrix();
        lens=null;
    }

    static string FirePicture(string name)
    {
        var host=Chainloader.PluginInfos["com.baanish.nuclearoption.agenticframework"].Instance;
        var type=host.GetType();
        var run=(string)AccessTools.Field(type,"runDir").GetValue(host);
        var trace=AccessTools.Field(type,"trace").GetValue(host);
        var sample=(Action<JsonTextWriter,Dictionary<string,string>>)AccessTools.Field(type,"writeSample").GetValue(host);
        Action<JsonTextWriter> read=w=>sample(w,null);
        var args=new Dictionary<string,string>{{"name",name},{"hide_chat","true"}};
        var reply=(Dictionary<string,object>)AccessTools.Method("NoAgenticFramework.Act:Screenshot")
            .Invoke(null,new object[]{args,host,run,trace,read});
        if(!reply.TryGetValue("accepted",out var ok)||!true.Equals(ok))
            throw new InvalidOperationException("Framework rejected flash capture");
        return Path.Combine(run,"shots",name);
    }
}

