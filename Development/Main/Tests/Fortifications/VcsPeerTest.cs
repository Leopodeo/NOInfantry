using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Rendering;

// Two pre-placed crewman teams. Use the same defense spawn as a completed
// engineer project, then real leases, crew orders, input and gun discharge.
// Do not force ammo, ownership, ready flags, positions or message handlers.
[BepInPlugin("leo.vcs.ports","BattleSpace fortification peer check","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest running;
    Harmony hooks;
    ConfigEntry<bool> start,capture,survey;
    ConfigEntry<int> advance;
    readonly Plane[] planes=new Plane[6];
    int aligned,frames,lastFrame,sample,frameMask;
    bool meshVisible;
    float angleError,offsetError,zoom;
    bool Rendered=>!GameManager.IsHeadless&&SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null;
    // A one-window survey runs both crew positions consecutively. Its
    // local second crew is never counted as a remote player in the MP case.
    bool second;
    int soloMask,firstShots;
    bool Bunker=>host&&!second;
    int ViewBase=>(second?6:0)+pick*2;
    bool Sight=>!capture.Value||advance.Value>=ViewBase+1;
    Player local;
    Squad alpha,bravo;
    FieldWeapon bunker,pillbox;
    int errors,stage,shots,ports,remoteShots,remoteMask,ownMask,pick,previous,ammo;
    bool host,ready,spawned,working,switched,fired,released,trigger,camera,confirmed,seenRemote;
    float parkedSince,progressAt,after,direction=180;
    string reason="";
    Squad Team=>Bunker?alpha:bravo;
    FieldWeapon Home=>Bunker?bunker:pillbox;
    Member Gunner=>Team.Members[0];
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"host",host},{"ready",ready},{"working",working},{"switched",switched},{"fired",fired},
        {"released",released},{"stage",stage},{"shots",shots},{"ports",ports},{"remoteShots",remoteShots},
        {"confirmed",confirmed},{"camera",camera},{"direction",direction},
        {"surveyDone",second&&released&&ownMask==7&&soloMask==3&&firstShots>=3&&shots>=2},
        {"second",second},{"firstShots",firstShots},{"localMask",ownMask},{"secondMask",soloMask},
        {"rendered",Rendered},{"alignment",aligned},{"frameMask",frameMask},{"gunMesh",meshVisible},
        {"angleError",angleError},{"offsetError",offsetError},{"fov",zoom},{"renderCount",frames},
        {"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        running=this;
        start=Config.Bind("Probe","Start",false,"Start this player's crew order");
        capture=Config.Bind("Probe","Capture",false,"Hold each gun for rendered hip and aim checks");
        advance=Config.Bind("Probe","Advance",0,"Last view acknowledged by the screenshot runner");
        survey=Config.Bind("Probe","Survey",false,"Single-player camera survey with both gun teams");
        RenderPipelineManager.endCameraRendering+=OnView;
        hooks=new Harmony("leo.vcs.ports");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsLink),"Tick"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(Gun),"SpawnBullet"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Shot)));
    }
    void OnDestroy(){RenderPipelineManager.endCameraRendering-=OnView;running=null;hooks?.UnpatchSelf();}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var sets)&&sets is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    float Yaw=>Mathf.Repeat(Home.transform.eulerAngles.y+(pick==1?7:-7),360);
    static void Device(ref VcsInput __0)
    {
        var q=running;
        if(!q||!q.ready||q.errors!=0||VcsLink.Local!=q.Team||VcsLink.Index!=0)return;
        __0=new VcsInput{Slot=(byte)(FieldOperators.Detached(q.Gunner)?2:0),Yaw=q.Yaw,Pitch=-3,Aim=q.Sight,Fire=q.trigger};
        // The unselected window does not receive physical mouse events.
        // Supply the same ADS input to the local view and to the network.
        if(q.capture.Value)Vcs.Current=__0;
    }
    // Only a completed frame of the real player camera counts. Do not rely
    // on a transform sampled in LateUpdate before the renderer has run.
    void OnView(ScriptableRenderContext context,Camera view)
    {
        if(!capture.Value||!running||!ready||errors!=0||stage!=3||!view||view!=VcsView.Camera||
           !Rendered||Time.frameCount==lastFrame||Time.time<after||VcsLink.Local!=Team)return;
        try
        {
            lastFrame=Time.frameCount;
            bool ads=Sight;
            int id=ViewBase+(ads?2:1);
            if(id!=sample){sample=id;frames=0;aligned=0;meshVisible=false;}
            var gun=VcsFortification.Selected(Gunner);
            if(!gun||gun!=VcsFortification.At(Home,pick)||!VcsFortification.Visual(Gunner,out var tip,out var actual))
            {frames=aligned=0;return;}
            var sockets=F.Get<Transform[]>(gun,"muzzles");
            Require(sockets!=null&&sockets.Length>0&&sockets[0],"Missing physical gun socket");
            MeshRenderer renderer;
            if(Bunker)
            {
                // Both the native LMG and grenade launcher point to the same
                // muzzle transform. A name lookup returns the first (stowed)
                // housing when the grenade launcher is selected.
                var seat=VcsFortification.Driver(gun)?.Fort;
                var port=seat?.Selected;
                Require(port!=null&&port.Gun==gun&&seat.Index==pick&&port.Rank==pick&&
                    port.Rack&&port.Rack.transform.parent==sockets[0],"Wrong gun model or attachment");
                renderer=port.Rack;
                foreach(var other in seat.Site.Ports)
                    Require(other==port||!other.Rack||!other.Rack.gameObject.activeInHierarchy,"Duplicate mounted receiver");
            }
            else renderer=gun.GetComponent<MeshRenderer>();
            GeometryUtility.CalculateFrustumPlanes(view,planes);
            meshVisible=renderer&&renderer.enabled&&!renderer.forceRenderingOff&&renderer.gameObject.activeInHierarchy&&
                (view.cullingMask&(1<<renderer.gameObject.layer))!=0&&renderer.isVisible&&
                GeometryUtility.TestPlanesAABB(planes,renderer.bounds);
            // Compare to the real native muzzle. A parallel free camera, a
            // stale port across a gun change or an eye inside the barrel fails.
            Vector3 expected=Bunker?(ads?new Vector3(0,-.095f,.45f):new Vector3(.06f,-.123f,.53f)):
                (ads?new Vector3(0,-.143f,1.65f):new Vector3(0,-.171f,1.67f));
            var relative=Quaternion.Inverse(view.transform.rotation)*(tip-view.transform.position);
            offsetError=Vector3.Distance(relative,expected);
            angleError=Vector3.Angle(view.transform.forward,actual);
            zoom=view.fieldOfView;
            bool stable=meshVisible&&angleError<1f&&offsetError<.085f&&direction<2&&
                !DynamicMap.mapMaximized&&Mathf.Abs(Vcs.Aim-(ads?1f:0f))<.025f&&
                (ads?zoom>16&&zoom<48:zoom>48&&zoom<95);
            if(!stable){frames=aligned=0;return;}
            if(++frames<4)return;
            camera=true;aligned=id;
            if((frameMask&(1<<(id-1)))==0)
            {
                frameMask|=1<<(id-1);
                Logger.LogInfo($"PORTS rendered host={host} shot={id} gun={gun.name} ADS={ads} axis={angleError:0.00} offset={offsetError:0.000} fov={zoom:0.0} mesh={renderer.name}");
            }
        }
        catch(Exception ex){Fail(ex);}
    }
    static void Shot(Gun __instance)
    {
        var q=running;
        if(!q||!q.ready||!q.host||q.errors!=0||!__instance)return;
        try
        {
            bool remote=__instance.attachedUnit==q.pillbox.Vehicle;
            if(!remote&&__instance.attachedUnit!=q.bunker.Vehicle)return;
            var team=remote?q.bravo:q.alpha;
            int port=VcsFortification.Number(remote?q.pillbox:q.bunker,__instance);
            Require(port>=0&&VcsFortification.Selected(team.Members[0])==__instance&&VcsLink.Active(team,0),
                "Shot came from an unselected or released port");
            if(q.survey.Value)
            {
                Require(team==q.Team&&VcsLink.Controller(team)==q.local,"Survey gunner lost local control");
                if(remote)q.soloMask|=1<<port;else q.ownMask|=1<<port;
                return;
            }
            Require((VcsLink.Controller(team)==q.local)!=remote,"Wrong gunner was credited");
            if(remote){q.remoteMask|=1<<port;q.remoteShots++;}
            else q.ownMask|=1<<port;
        }
        catch(Exception ex){q.Fail(ex);}
    }
    static void Require(bool good,string message)
    {
        if(!good)throw new InvalidOperationException(message);
    }
    void Fail(Exception ex){if(errors++==0){reason=ex.GetBaseException().Message;Logger.LogError(ex);}trigger=false;}
    void LateUpdate()
    {
        if(!running||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!ready){Setup();return;}
            if(start.Value)Run();
            if(host)
            {
                if(VcsLink.Active(bravo,0)&&VcsLink.Controller(bravo)!=local)seenRemote=true;
                confirmed=seenRemote&&remoteMask==3&&remoteShots>=2&&ownMask==7&&
                    !VcsLink.Active(bravo,0)&&!VcsFortification.Owned(pillbox.Turret)&&pillbox.AssignedCrew==0;
            }
            if(Time.unscaledTime>=progressAt&&(!released||host&&!confirmed&&!survey.Value))
            {
                progressAt=Time.unscaledTime+2;
                var a=FieldOperators.For(Gunner);
                var p=VcsFortification.Selected(Gunner);
                var drive=VcsMotor.Driver(Gunner);
                Logger.LogInfo($"PORTS host={host} stage={stage} crew={Home.AssignedCrew}/{Home.ReadyCrew} assigned={a!=null} route={a?.AccessIndex} ready={a?.Ready} returning={a?.Returning} at={VcsLink.Index} gun={p?.name} ports={drive?.Fort?.Site?.Ports?.Length} yawerr={direction:0.0} ammo={VcsLink.Ammo}/{VcsLink.Reserve} shots={shots} mask={ownMask}/{remoteMask} view={aligned}/{advance.Value} frames={frames} mesh={meshVisible} angle={angleError:0.00} offset={offsetError:0.000} FOV={zoom:0.0} notice={Vcs.Notice}");
            }
        }
        catch(Exception ex){Fail(ex);}
    }
    void Setup()
    {
        if(!GameManager.GetLocalPlayer<Player>(out local)||!local.HQ||!local.Aircraft||
            !local.Aircraft.IsLanded()||!VcsLink.CanEnter(local)||!DynamicMap.i)return;
        foreach(var s in Squad.Live)
        {
            if(!s||!s.Initialized||!s.Vehicle||s.Spec.Key!="CREWMEN"||s.Mode!=SquadMode.Ground||
                !SquadOwnership.CanCommand(s,local)||s.Members.Length<2)continue;
            float x=s.transform.position.ToGlobalPosition().x;
            if(Mathf.Abs(x-27884)<18)alpha=s;
            if(Mathf.Abs(x-27927)<18)bravo=s;
        }
        if(!alpha||!bravo||alpha==bravo)return;
        host=alpha.Server;
        if(parkedSince==0)
        {
            parkedSince=Time.unscaledTime;
            if(host){NavigationPolicy.Hold(alpha);NavigationPolicy.Hold(bravo);}
        }
        if(Time.unscaledTime-parkedSince<1.6f)return;
        if(host&&!spawned)
        {
            Place(alpha,0,16.5f);Place(bravo,1,11.5f);spawned=true;
        }
        foreach(var f in FieldEmplacements.Live)
        {
            if(!f||!f.Vehicle||f.Vehicle.disabled||f.Vehicle.HQ.Value!=local.HQ)continue;
            if(f.Kind==4)bunker=f;
            if(f.Kind==5)pillbox=f;
        }
        ready=bunker&&pillbox&&VcsRules.Leader(Team)==0;
        if(ready)Logger.LogInfo($"PORTS team={Team} hatch={(FieldDefenseAccess.Entrance(Home)-Gunner.Part.transform.position).magnitude:0.0} m guns={Home.GetComponentsInChildren<Gun>(true).Length}");
    }
    static void Place(Squad squad,int kind,float offset)
    {
        Vector3 position=squad.Members[0].Part.transform.position+squad.transform.forward*offset;
        Require(SquadCommandUI.TryMapGround(position.ToGlobalPosition(),out var ground),"No supported placement");
        var unit=FieldDefenses.Spawn(kind,squad,ground.ToLocalPosition());
        Require(unit&&unit.IsServer&&unit.GetComponent<FieldWeapon>(),"Native defense spawn failed");
    }
    void Run()
    {
        if(stage==0)
        {
            if(survey.Value)
            {
                Require(host&&!SquadNet.HasRemotePeers&&capture.Value,"One-window survey needs a solo player and graphics");
                if(second&&(Time.time<after||VcsLink.Pending||!VcsLink.CanEnter(local)))return;
            }
            VcsLink.Take(Team,0);stage=1;return;
        }
        if(VcsLink.Pending||released)return;
        if(stage==8)
        {
            if(VcsLink.Local||VcsLink.Active(Team,0))return;
            Require(!VcsFortification.Selected(Gunner)&&!VcsFortification.Owned(Home.Turret)&&Home.AssignedCrew==0,
                "Firing position survived release");
            if(survey.Value&&!second)
            {
                Require(ownMask==7&&ports==3&&frameMask==63,"Bunker survey incomplete");
                firstShots=shots;second=true;stage=pick=frames=aligned=sample=0;
                working=switched=fired=camera=meshVisible=false;
                after=Time.time+.75f;
                return;
            }
            released=true;
            Logger.LogInfo($"PORTS released host={host} shots={shots} ports={ports} camera={camera} remote={remoteShots}");
            return;
        }
        Require(VcsLink.Local==Team&&VcsLink.Index==0,"Local team unavailable "+Vcs.Notice);
        if(stage==1)
        {
            if(VcsStation.Nearest(Team,Gunner)!=Home)return;
            VcsTools.Station(Team,Gunner,Home);stage=2;return;
        }
        if(stage==7)
        {
            if(FieldOperators.Detached(Gunner)||Home.AssignedCrew!=0||Time.time<after)return;
            Require(VcsLink.Shots==shots&&!VcsFortification.Selected(Gunner)&&!VcsFortification.Owned(Home.Turret),
                "Shot or stale reservation after exit");
            VcsLink.Release();stage=8;return;
        }
        var a=FieldOperators.For(Gunner);
        if(a==null||a.Field!=Home||a.Returning||!a.Ready||!Home.CanFire)return;
        var gun=VcsFortification.Selected(Gunner);
        if(!gun||gun!=VcsFortification.At(Home,pick))return;
        if(stage==2||stage==5)
        {
            if(VcsLink.Ammo<=0)return;
            Require(Home.ReadyCrew==2&&VcsFortification.At(Home,Bunker?2:1),"Expected full crew and native port set");
            working=true;switched|=pick>0;
            ammo=VcsLink.Ammo+VcsLink.Reserve;previous=VcsLink.Shots;
            frames=aligned=0;meshVisible=false;
            stage=3;after=Time.time+.45f;return;
        }
        if(stage==3)
        {
            if(!VcsFortification.Visual(Gunner,out var tip,out var actual))return;
            direction=Vector3.Angle(Quaternion.Euler(-3,Yaw,0)*Vector3.forward,actual);
            var view=VcsView.Camera;
            if(!capture.Value)camera|=view&&(view.transform.position-tip).sqrMagnitude<5f&&Vector3.Angle(view.transform.forward,actual)<5;
            if(direction>3||Time.time<after)return;
            if(capture.Value)
            {
                int final=ViewBase+2;
                if(advance.Value<final||aligned!=final)return;
                Require(frameMask==(1<<final)-1,"Skipped a rendered gun view");
            }
            trigger=true;stage=4;return;
        }
        if(stage==4)
        {
            if(VcsLink.Shots<=previous)return;
            trigger=false;
            if(VcsLink.Ammo+VcsLink.Reserve>=ammo)return;
            stage=6;after=Time.time+.65f;return;
        }
        if(stage!=6||Time.time<after)return;
        shots=VcsLink.Shots;ports++;
        if(++pick<(Bunker?3:2))
        {
            VcsTools.SelectPort(Team,Home,pick);stage=5;return;
        }
        Require(shots>=(second?ports-3:ports),"Missing port discharge");
        fired=true;VcsTools.Station(Team,Gunner,null);stage=7;after=Time.time+.8f;
    }
}
