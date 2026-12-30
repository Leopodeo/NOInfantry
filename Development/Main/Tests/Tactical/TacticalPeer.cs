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

// Two-player fixture using the parked Ibis and a native rifle or airborne supply squad.
// Keep this DLL out of the installation. The artificial injury is host-only.
[BepInPlugin("leo.vcs.care","VCS order and casualty loopback probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    Harmony hooks;
    ConfigEntry<int> step;
    Squad team;
    Member casualty;
    float parkedAt,movingAt,nextPulse,dragDistance;
    uint stale;
    ulong owner;
    int seen,errors,leader;
    GlobalPosition initial;
    bool ready,host,staleRejected,ownerChanged,wasDown,positionSet;
    string reason="";
    bool Own=>ready&&VcsLink.Local==team&&VcsLink.Index==leader;
    bool Active=>ready&&VcsLink.Active(team,leader);
    bool Down=>ready&&VcsMedical.Down(casualty);
    bool Driver=>ready&&VcsMotor.Driver(team.Members[leader])!=null;
    bool Dragging=>ready&&VcsMedical.Dragging(team.Members[leader]);
    bool Treating=>ready&&VcsMedical.Treating(team.Members[leader]);
    bool Revived=>ready&&wasDown&&!Down&&casualty.Part.hitPoints>30&&casualty.Part.hitPoints<60&&
        VcsRules.Eligible(team,casualty.RuntimeIndex);

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"One action per framework step.");
        self=this;hooks=new Harmony("leo.vcs.care");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Sample)));
        hooks.Patch(AccessTools.Method(typeof(MapOrderReceipt),"Deliver"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Receipt)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static bool Sample(ref VcsInput __result)
    {
        if(!self||!self.Own)return true;
        float pitch=0,yaw=0;
        if(self.team.Spec.Key=="PARA_SUPPLY"&&self.casualty!=null&&self.casualty.Part)
        {
            // Aim the owning player's view at the actual carrier so the paired
            // captures also show the look of the equipment at treatment range.
            var target=self.casualty.Part.transform.position;
            var here=self.team.Members[self.leader].Part.transform.position;
            var dir=target-here;
            if(self.seen==5){yaw=Vcs.Yaw;pitch=Vcs.Pitch;}
            else if(dir.sqrMagnitude>.04f)
            {
                yaw=Vcs.Yaw=Mathf.Repeat(Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg,360);
                pitch=Vcs.Pitch=Mathf.Clamp(Mathf.Atan2((self.Down?1.32f:.64f)-dir.y,
                    new Vector2(dir.x,dir.z).magnitude)*Mathf.Rad2Deg,-74f,74f);
            }
        }
        __result=new VcsInput{Yaw=yaw,Pitch=pitch,Y=self.seen==5&&Time.time-self.movingAt<1f?-1:0};
        return false;
    }
    static void Receipt(MapOrderReceipt.Result __0)
    {
        if(self&&self.stale!=0&&__0.Id==self.stale)
            self.staleRejected=__0.Accepted==0&&__0.Requested==1&&__0.Text=="Squad unavailable";
    }
    // A headless player has no input device. Use the actual command writer,
    // preserving the authenticated transport, host checks, timing and replies.
    void Send(TacticalTask task)
    {
        if(!Own)throw new Exception("Client has no assignment");
        AccessTools.Method(typeof(VcsTactical),"Send").Invoke(null,new object[]{team,task});
    }
    void OldAssignment()
    {
        var request=new byte[39];stale=MapOrderReceipt.NextId();
        BitConverter.GetBytes(stale).CopyTo(request,0);request[4]=VcsTactical.Action;
        BitConverter.GetBytes(VcsLink.Assignment(team)+1).CopyTo(request,5);
        BitConverter.GetBytes(team.Vehicle.persistentID.Id).CopyTo(request,9);
        BitConverter.GetBytes(team.Vehicle.NetId).CopyTo(request,13);
        request[17]=(byte)leader;request[18]=(byte)TacticalTask.Spread;
        MapOrderReceipt.Send(request);
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"own",Own},{"active",Active},{"driver",Driver},{"step",seen},
        {"spread",ready&&VcsSquadTactics.Find(team)?.Disperse==true},{"stale",staleRejected},
        {"down",Down&&casualty.CombatProne&&!VcsRules.Eligible(team,casualty.RuntimeIndex)},
        {"dragging",Dragging},{"dragDistance",dragDistance},{"treating",Treating},{"revived",Revived},
        {"hp",casualty?.Part?.hitPoints??0},{"ownerChanged",ownerChanged},{"errors",errors},
        {"released",ready&&Revived&&!Driver&&!Active&&!Dragging&&!Treating},
        {"fitted",fitted},{"carried",carried},{"revivePack",revivePack},{"detached",detached},{"looseTubes",looseTubes},
        {"stockVisible",hiddenSlots},{"stowed",stowed},{"raised",drawn},{"packGap",worstPack},{"tubeGap",worstTube},{"kitIssue",kitIssue},
        {"reason",reason},{"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(!self||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();InspectKit();}
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    // The usual rifle-squad scenario uses the same logic without specialist
    // equipment. In CareGear the casualty is a supplier with a real launcher.
    int fitted,carried,revivePack,detached,looseTubes,hiddenSlots;
    int stowed,drawn;
    float worstPack,worstTube,downSince=-1f,nextPose;
    string kitIssue="";
    readonly List<Renderer> gear=new();
    static bool LiveMesh(Renderer r)=>r&&r.enabled&&r.gameObject.activeInHierarchy&&!r.forceRenderingOff&&
        r.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
    void InspectKit()
    {
        if(!ready||casualty.Role!=Role.Manpads||(!Down&&!Revived)||Time.time<nextPose)return;
        nextPose=Time.time+.05f;
        if(downSince<0)downSince=Time.time;
        if(Time.time-downSince<.20f)return;
        var unit=casualty.Part;
        var rig=unit.GetComponent<SoldierAppearance>();
        var pose=rig?rig.weaponPose:null;
        if(pose==null||!pose.spine)return;
        unit.GetComponentsInChildren(true,gear);
        Renderer pack=null,old=null,bracket=null;
        foreach(var r in gear)
        {
            if(r.name=="Fitted support pack")pack=r;
            else if(r.name=="Support supply pack")old=r;
            else if(r.name=="Pack launcher retainers")bracket=r;
        }
        if(!old||LiveMesh(old))
        {
            hiddenSlots++;
            if(kitIssue=="")kitIssue=old?"fallback still visible":"missing fallback";
        }
        bool valid=pack&&pack.transform.IsChildOf(pose.spine);
        float distance=pack?Vector3.Distance(pack.transform.TransformPoint(pack.localBounds.center),pose.spine.position):100;
        worstPack=Mathf.Max(worstPack,distance);
        if(!valid||!(distance<.75f))
        {
            detached++;
            if(kitIssue=="")kitIssue="pack not attached "+distance;
        }
        if(valid&&LiveMesh(pack))
        {
            if(Dragging)carried++;
            else if(Revived)revivePack++;
            else if(Down)fitted++;
        }
        if(!bracket||!pose.launcher||!bracket.transform.IsChildOf(pose.spine)||!pose.launcher.transform.IsChildOf(pose.spine))
        {
            looseTubes++;
            if(kitIssue=="")kitIssue="tube or retainers have no spine parent";
            return;
        }
        if(!Down||!LiveMesh(bracket))return;
        if(pose.LauncherRaised){drawn++;return;}
        var anchor=bracket.transform.TransformPoint(bracket.localBounds.center);
        float gap=float.MaxValue;
        foreach(var r in gear)
        {
            if(!LiveMesh(r)||!r.transform.IsChildOf(pose.launcher.transform))continue;
            var at=r.transform.TransformPoint(r.localBounds.ClosestPoint(r.transform.InverseTransformPoint(anchor)));
            gap=Mathf.Min(gap,Vector3.Distance(at,anchor));
        }
        if(gap==float.MaxValue)return;
        stowed++;
        worstTube=Mathf.Max(worstTube,gap);
        if(!(gap<.45f))
        {
            looseTubes++;
            if(kitIssue=="")kitIssue="tube outside retainers "+gap;
        }
    }

    void Observe()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||!player.Aircraft||
               !player.Aircraft.IsLanded()||!player.Aircraft.rb||player.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return;
            if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&(x.Spec.Key=="RIFLE_SQUAD"||x.Spec.Key=="PARA_SUPPLY")&&
                x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,player)&&VcsRules.Leader(x)>=0);
            if(!team)return;
            host=team.Server;
            if(parkedAt==0){parkedAt=Time.unscaledTime;if(host)NavigationPolicy.Hold(team);}
            if(Time.unscaledTime-parkedAt<2f)return;
            leader=VcsRules.Leader(team);
            casualty=team.Members.FirstOrDefault(m=>m.RuntimeIndex!=leader&&m.Role==(team.Spec.Key=="PARA_SUPPLY"?Role.Manpads:Role.Rifle)&&VcsRules.Eligible(team,m.RuntimeIndex));
            if(casualty==null||leader<0)return;
            owner=team.CommandOwner;ready=true;
        }
        ownerChanged|=team.CommandOwner!=owner;
        if(!team||team.Vehicle.disabled)throw new Exception("Test squad unavailable");
        if(step.Value!=seen)
        {
            seen=step.Value;
            if(host&&seen==1)
            {
                if(!Active||!Driver||Own)throw new Exception("No remote soldier under host simulation");
                var desired=team.Members[leader].Part.transform.position+Vector3.forward*1.65f;
                if(!WalkSurface.GroundNear(desired,team.Vehicle,null,.04f,1.3f,1.3f,out var floor))
                    throw new Exception("No ground for test casualty");
                MemberNavigation.Reseed(team,casualty.RuntimeIndex,floor);
                casualty.Part.transform.position=floor;
                casualty.Part.TakeDamage(0,0,0,0,casualty.Part.hitPoints+1,PersistentID.None);
            }
            if(!host)switch(seen)
            {
                case 1:VcsLink.Take(team,leader);break;
                case 2:OldAssignment();break;
                case 3:Send(TacticalTask.Spread);break;
                case 4:Send(TacticalTask.Drag);break;
                case 5:movingAt=Time.time;break;
                case 6:Send(TacticalTask.Drop);break;
                case 7:nextPulse=0;break;
                case 8:VcsLink.Release();break;
            }
        }
        if(Down)wasDown=true;
        if(Dragging)
        {
            var here=casualty.Part.transform.position.ToGlobalPosition();
            if(!positionSet){positionSet=true;initial=here;}
            dragDistance=Mathf.Max(dragDistance,(initial-here).magnitude);
        }
        if(!host&&seen==7&&Down&&Time.time>=nextPulse)
        {
            Send(TacticalTask.Aid);nextPulse=Time.time+.45f;
        }
    }
}
