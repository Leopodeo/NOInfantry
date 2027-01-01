using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private two-peer test. One real server round, two real player-controlled
// mortars. Never invoke Send or Receive, create a track or manufacture a grant.
[BepInPlugin("leo.vcs.shellnet","BattleSpace shell handoff probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest running;
    Harmony hooks;
    ConfigEntry<bool> start;
    Player local;
    Squad alpha,bravo;
    Missile shell;
    uint first,second,third,id;
    int errors,stage,packets,resumed,empty,blank;
    bool host,ready,fired,swapped,returned,ended,released;
    float parkedSince,blankSince,clearSince,progressAt,travel,maxError;
    Vector2 origin;
    string reason="";
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"host",host},{"ready",ready},{"fired",fired},{"swapped",swapped},{"returned",returned},
        {"ended",ended},{"released",released},{"stage",stage},{"packets",packets},{"resumed",resumed},
        {"empty",empty},{"blank",blank},{"id",id},{"travel",travel},{"errorM",maxError},
        {"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        running=this;
        start=Config.Bind("Probe","Start",false,"Client starts its first lease");
        hooks=new Harmony("leo.vcs.shellnet");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsLink),"Tick"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(VcsShellTracks),"Receive"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Report)));
    }
    void OnDestroy(){running=null;hooks?.UnpatchSelf();}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var sets)&&sets is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Device(ref VcsInput __0)
    {
        var q=running;
        if(q&&q.ready&&!q.host&&q.errors==0&&VcsLink.Local&&VcsLink.Index==0)
            __0=new VcsInput{Slot=2,Yaw=0,Pitch=-5};
    }
    static void Require(bool good,string message)
    {
        if(!good)throw new InvalidOperationException(message);
    }
    void Fail(Exception ex){if(errors++==0){reason=ex.GetBaseException().Message;Logger.LogError(ex);}}
    void LateUpdate()
    {
        if(!running||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!ready){FindTeams();return;}
            if(host)Server();else if(start.Value)Client();
            if(Time.unscaledTime>=progressAt&&!released)
            {
                progressAt=Time.unscaledTime+3;
                Logger.LogInfo($"SHELLNET host={host} stage={stage} grants={first}/{second}/{third} object={id} packets={packets}/{resumed}/{empty} travel={travel:F1} m notice={Vcs.Notice}");
            }
        }
        catch(Exception ex){Fail(ex);}
    }
    void FindTeams()
    {
        if(!GameManager.GetLocalPlayer<Player>(out local)||!local.HQ||!local.Aircraft||
            !local.Aircraft.IsLanded()||!VcsLink.CanEnter(local)||!DynamicMap.i)return;
        foreach(var s in Squad.Live)
        {
            if(!s||!s.Initialized||!s.Vehicle||s.Spec.Key!="GROUND_MORTAR"||s.Mode!=SquadMode.Ground||
                !SquadOwnership.CanCommand(s,local)||s.Members.Length==0||s.Members[0].Role!=Role.Mortar)continue;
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
        ready=Time.unscaledTime-parkedSince>1.5f&&VcsRules.Leader(alpha)==0&&VcsRules.Leader(bravo)==0;
    }
    bool Remote(Squad s)
    {
        var p=VcsLink.Controller(s);
        if(!p||p==local||!VcsLink.Active(s,0))return false;
        var drive=VcsMotor.Driver(s.Members[0]);
        return drive!=null&&drive.Slot==2&&drive.Input.Slot==2;
    }
    void Launch()
    {
        // Start in flight above a clear point on this mission's native map.
        // Leave the game to move, replicate and remove the projectile.
        var pos=alpha.transform.position;
        foreach(float yaw in new[]{0f,55f,-55f,125f,-125f,180f})
        {
            var axis=Quaternion.Euler(0,yaw,0)*Vector3.forward;
            if(!SquadCommandUI.TryMapGround((pos+axis*2100).ToGlobalPosition(),out var goal)||
                !CombatSafety.FriendlyImpactClear(alpha,goal))continue;
            var at=pos+axis*110+Vector3.up*1500;
            var direction=axis*100+Vector3.up*22;
            shell=Spawner.i.SpawnMissile(InfantryProjectiles.Mortar,at,Quaternion.LookRotation(direction),
                direction,null,alpha.Vehicle);
            Require(shell&&shell.IsServer&&shell.owner==alpha.Vehicle,"Server did not spawn the mortar round");
            shell.SetAimpoint(goal,Vector3.zero);
            var seeker=shell.GetComponent<InertialSeekerShell>();
            if(seeker)
            {
                F.Set(seeker,"useDatalink",false);
                F.Set(seeker,"knownPos",goal);F.Set(seeker,"aimPos",goal);
            }
            fired=true;stage=1;
            Logger.LogInfo($"SHELLNET server spawned one shell for {alpha.Vehicle} on lease {first}");
            return;
        }
        throw new InvalidOperationException("No clear test ground");
    }
    void Server()
    {
        Require(!VcsLink.Local,"Host unexpectedly acquired the client gun");
        if(!fired)
        {
            if(!Remote(alpha))return;
            first=VcsLink.Assignment(alpha);
            Launch();
        }
        if(shell&&!shell.disabled)
        {
            var actual=VcsShellTracks.Read(alpha.Vehicle,VcsLink.Assignment(alpha));
            Require(actual.Count==1,"Server expected exactly one in-flight round");
            var point=actual[0];
            if(id==0)id=point.Id;
            Require(id!=0&&point.Id==id&&Vector3.Distance(point.At.ToLocalPosition(),shell.transform.position)<.25f,
                "Server shell data disagrees with game object");
            Require(VcsShellTracks.Read(bravo.Vehicle,VcsLink.Assignment(bravo)).Count==0,"Server mixed mortar tracks");
            if(!swapped&&Remote(bravo))
            {
                second=VcsLink.Assignment(bravo);
                Require(second!=0&&second!=first&&!VcsLink.Active(alpha,0),"Old server gun was not handed back");
                swapped=true;stage=2;
            }
            if(swapped&&!returned&&Remote(alpha))
            {
                third=VcsLink.Assignment(alpha);
                Require(third!=0&&third!=first&&third!=second&&!VcsLink.Active(bravo,0),"Server lease did not rotate");
                returned=true;stage=3;
            }
            return;
        }
        Require(returned,"Projectile expired before the return handoff");
        Require(VcsShellTracks.Read(alpha.Vehicle,third).Count==0,"Server retained the spent shell");
        ended=true;stage=4;
        released=VcsLink.Assignment(alpha)==0&&VcsLink.Assignment(bravo)==0;
    }
    // Called after the real packet handler. Compare with the received fix in
    // this same Unity frame before the display extrapolates network latency.
    static void Report(byte[] __0)
    {
        var q=running;
        if(!q||!q.ready||q.host||q.errors!=0||__0==null||__0.Length<17)return;
        try{q.Packet(__0);}catch(Exception ex){q.Fail(ex);}
    }
    void Packet(byte[] b)
    {
        uint token=BitConverter.ToUInt32(b,0);
        if(VcsLink.Local!=alpha||VcsLink.Assignment(alpha)!=token||VcsLink.Index!=0)return;
        Require(alpha.Vehicle.persistentID.Id==BitConverter.ToUInt32(b,8)&&alpha.Vehicle.NetId==BitConverter.ToUInt32(b,12),
            "Wrong mortar on the client feed");
        var data=VcsShellTracks.Read(alpha.Vehicle,token);
        if(b[16]==0)
        {
            if(third==token&&resumed>=3&&data.Count==0)empty++;
            return;
        }
        Require(b[16]==1&&b.Length==45&&data.Count==1,"Client expected one live marker");
        var p=data[0];
        uint wire=BitConverter.ToUInt32(b,17);
        if(id==0){id=wire;origin=VcsFirePanel.XZ(p.At);}
        Require(id!=0&&wire==id&&p.Id==id,"Client acquired a duplicate or different shell");
        // Disregard a reordered older datagram. The newer track must survive it.
        var raw=new Vector3(BitConverter.ToSingle(b,21),BitConverter.ToSingle(b,25),BitConverter.ToSingle(b,29));
        var error=Vector3.Distance(raw,new Vector3(p.At.x,p.At.y,p.At.z));
        if(error>.25f&&progressToken==token&&progressFrame!=0&&unchecked((int)(BitConverter.ToUInt32(b,4)-progressFrame))<0)return;
        Require(error<.25f&&p.Speed.sqrMagnitude>4,"Wire coordinates differ from the live readout");
        var frame=BitConverter.ToUInt32(b,4);
        if(progressToken==token&&progressFrame==frame)return;
        progressToken=token;progressFrame=frame;
        maxError=Mathf.Max(maxError,error);
        travel=Mathf.Max(travel,Vector2.Distance(origin,VcsFirePanel.XZ(p.At)));
        if(first==0)first=token;
        if(token==first)packets++;
        else resumed++;
    }
    uint progressFrame,progressToken;
    void Client()
    {
        if(stage==0){VcsLink.Take(alpha,0);stage=1;return;}
        if(VcsLink.Pending)return;
        var s=VcsLink.Local;
        if(stage==6)
        {
            released=!s&&VcsLink.Assignment(alpha)==0&&VcsLink.Assignment(bravo)==0;
            return;
        }
        Require(s&&VcsLink.Index==0&&!s.Server,"Client lost control: "+Vcs.Notice);
        var token=VcsLink.Assignment(s);
        Require(token!=0&&VcsShellTracks.Gun(s.Members[0])==s.Vehicle,"Client source mismatch");
        if(stage==1)
        {
            Require(s==alpha,"First grant is not the selected mortar");
            if(first==0)first=token;
            Require(token==first,"First lease changed");
            if(packets<3||travel<12)return;
            fired=true;stage=2;
            VcsLink.Take(bravo,0);return;
        }
        if(stage==2)
        {
            Require(s==bravo&&token!=first,"Old client lease was not retired");
            second=token;
            Require(VcsShellTracks.Read(s.Vehicle,token).Count==0&&VcsShellTracks.Read(alpha.Vehicle,token).Count==0&&
                VcsShellTracks.Read(s.Vehicle,first).Count==0,"Stale Alpha marker on Bravo display");
            if(blank++==0)blankSince=Time.unscaledTime;
            if(Time.unscaledTime-blankSince<.75f||blank<3)return;
            Require(VcsShellTracks.Read(alpha.Vehicle,first).Count==0,"Retired Alpha feed remained live");
            swapped=true;stage=3;
            VcsLink.Take(alpha,0);return;
        }
        Require(s==alpha&&token!=first&&token!=second,"Failed to reacquire Alpha");
        third=token;
        Require(VcsShellTracks.Read(alpha.Vehicle,first).Count==0&&VcsShellTracks.Read(bravo.Vehicle,third).Count==0,
            "Old grant read the new feed");
        if(resumed<3)return;
        returned=true;stage=4;
        if(empty==0||VcsShellTracks.Read(alpha.Vehicle,third).Count>0){clearSince=0;return;}
        if(clearSince==0)clearSince=Time.unscaledTime;
        if(Time.unscaledTime-clearSince<.55f)return;
        ended=true;stage=6;
        Logger.LogInfo($"SHELLNET client confirmed id={id} samples={packets}/{resumed} travel={travel:F1} m blank={blank} empty={empty} error={maxError:F3} m");
        VcsLink.Release();
    }
}

