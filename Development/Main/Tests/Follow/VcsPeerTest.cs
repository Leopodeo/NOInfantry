using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.follow","VCS follow route test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    // Keep the actual saved loadout and stock spawner. Only trim optional
    // weapon lists from the framework's oversized hardpoint-count reply.
    static int sets;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        var h=new Harmony("leo.vcs.follow");
        h.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        h.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        h.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        sets=rows.Count;
        foreach(var row in rows)row.Remove("mounts");
    }
    // The minimized runner sends the ordinary key events without OS focus.
    // Leave all menu, map, pause and text-entry guards in place.
    static IEnumerable<CodeInstruction> AllowFrameworkKeys(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }

    Squad squad;
    int stage,errors;
    float start,travel,gain,root,range,memberTravel,memberRoot;
    GlobalPosition initial,atStart,goal;
    GlobalPosition[] original;
    bool inherited,memberResumed,memberStarted,identityDenied,same=true,arrived,autoStarted,staleDenied;
    bool queued,fullProtected;
    uint firstToken,secondToken;
    ulong owner;
    string reason="";
    bool Paused=>squad&&VcsFollow.Active(squad);
    bool AtLead=>squad&&VcsLink.Local==squad&&VcsLink.Index==0&&VcsView.Active;
    bool OriginalRoute()
    {
        if(!squad||original==null)return false;
        var points=MapRoutes.Pending(squad);
        return points.Length==2&&points[0]==original[0]&&points[1]==original[1];
    }
    bool Direct(Player player,uint token,uint net,bool follow)
    {
        // Keep the correct receipt ID even on negative tests so the token
        // or network identity is the only mismatched field.
        uint id=MapOrderReceipt.NextId();
        using var buf=new System.IO.MemoryStream(18);
        using var w=new System.IO.BinaryWriter(buf);
        w.Write(id);w.Write(VcsFollow.Action);w.Write(token);
        w.Write(squad.Vehicle.persistentID.Id);w.Write(net);w.Write(follow);
        return VcsFollow.Apply(player,null,buf.ToArray(),new MapOrderReceipt.Result{Id=id}).Accepted==1;
    }
    void CheckNativeAppend(Player player,uint token)
    {
        // Use the ordinary map handler, not the formation route writer. This
        // also verifies that the installed Harmony hook targets the overload
        // used by both the legacy F7 tool and the current command panel.
        MapOrderReceipt.Result Append(GlobalPosition mark)=>MapOrderReceipt.Apply(player,
            MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{squad},mark,true));
        uint net=squad.Vehicle.NetId;
        if(Append(new GlobalPosition(float.NaN,0,0)).Accepted!=0||!Paused||MapRoutes.Count(squad)!=0)
            throw new InvalidOperationException("Rejected waypoint changed Follow");
        var result=Append(original[0]);
        var points=MapRoutes.Pending(squad);
        queued=result.Accepted==1&&!Paused&&points.Length==3&&points[0]==original[0]&&points[1]==original[1]&&
            ParaFlight.Horizontal(points[2]-original[0]).sqrMagnitude<.01f;
        if(!queued)throw new InvalidOperationException("Waypoint did not append after the saved native route");

        var full=Enumerable.Range(0,16).Select(i=>original[i%2]).ToArray();
        MapRoutes.Restore(squad,full);
        fullProtected=Direct(player,token,net,true)&&Paused&&Append(original[0]).Accepted==0&&
            Paused&&MapRoutes.Count(squad)==0&&Direct(player,token,net,false)&&MapRoutes.Pending(squad).SequenceEqual(full);
        if(!fullProtected)throw new InvalidOperationException("Full route lost its saved waypoints or Follow state");
        // Resume the two-leg walk and release checks with the original fixture.
        MapRoutes.Restore(squad,original);
        if(!OriginalRoute()||!Direct(player,token,net,true)||!Paused)
            throw new InvalidOperationException("Could not resume Follow after waypoint checks");
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"selected",stage>=3},{"ready",stage>=4},{"lead",AtLead},{"alternate",squad&&VcsLink.Local==squad&&VcsLink.Index==1},
        {"autoStarted",autoStarted},{"staleDenied",staleDenied},{"paused",Paused},{"queue",squad?MapRoutes.Count(squad):-1},{"travel",travel},{"root",root},
        {"same",same},{"original",OriginalRoute()},{"inherited",inherited},{"roster",Vcs.Roster},
        {"identityDenied",identityDenied},{"memberResumed",memberResumed},{"memberStarted",memberStarted},
        {"memberTravel",memberTravel},{"memberRoot",memberRoot},
        {"nativeQueued",queued},{"fullProtected",fullProtected},
        {"progress",gain},{"distance",range},{"arrived",arrived},{"notice",Vcs.Notice??""},
        {"errors",errors},{"reason",reason}
    };
    void LateUpdate()
    {
        if(errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||!player.Aircraft)return;
            if(!squad)squad=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="RIFLE_SQUAD"&&SquadOwnership.CanCommand(x,player));
            if(!squad)return;
            if(stage==0)
            {
                if(!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4||!DynamicMap.i)return;
                if(VcsRules.Leader(squad)!=0||!VcsRules.Eligible(squad,1))return;
                NavigationPolicy.Hold(squad);
                owner=squad.CommandOwner;
                start=Time.time; stage=1;
            }
            if(stage==1&&Time.time-start>2)
            {
                // Taking the leader must suspend an existing route without a G input.
                var origin=squad.transform.position;
                MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{squad},(origin+Vector3.right*50).ToGlobalPosition(),false));
                MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{squad},(origin+Vector3.right*67).ToGlobalPosition(),true));
                original=MapRoutes.Pending(squad);
                if(original.Length!=2)throw new InvalidOperationException("Failed to issue the two native waypoints");
                DynamicMap.i.Maximize();stage=2;start=Time.time;
            }
            if(stage==2&&Time.time-start>.55f)
            {
                DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(squad.Vehicle);
                if(NativeInfantryPage.Selection(DynamicMap.i).Contains(squad))stage=3;
            }
            if(stage==3&&AtLead&&VcsMotor.Driver(squad.Members[0])!=null)
            {
                firstToken=VcsLink.Assignment(squad);
                autoStarted=firstToken!=0&&Paused&&MapRoutes.Count(squad)==0;
                stage=4;goal=original[1];
            }
            if(stage<4)return;
            same&=squad.CommandOwner==owner&&squad.Mode==SquadMode.Ground;
            if(stage==4&&VcsLink.Local==squad&&VcsLink.Index==1&&VcsMotor.Driver(squad.Members[1])!=null)
            {
                secondToken=VcsLink.Assignment(squad);
                inherited=secondToken!=0&&secondToken!=firstToken&&VcsRules.Leader(squad)==0&&Paused&&
                    MapRoutes.Count(squad)==0&&Direct(player,secondToken,squad.Vehicle.NetId,true);
                identityDenied=!Direct(player,firstToken,squad.Vehicle.NetId,false)&&
                    !Direct(player,secondToken,squad.Vehicle.NetId^1u,false)&&Paused&&MapRoutes.Count(squad)==0;
                stage=5;
            }
            if(stage==5&&VcsLink.Local==squad&&VcsLink.Index==1)
            {
                if(!Paused&&OriginalRoute())memberResumed=true;
                if(memberResumed&&Paused&&MapRoutes.Count(squad)==0)
                {
                    if(!memberStarted)
                    {
                        atStart=squad.transform.position.ToGlobalPosition();
                        initial=VcsLink.Feet.ToGlobalPosition();
                        memberStarted=VcsLink.ControlledMember(squad)==1&&VcsRules.Leader(squad)==0;
                    }
                    memberTravel=Math.Max(memberTravel,ParaFlight.Horizontal(VcsLink.Feet-initial.ToLocalPosition()).magnitude);
                    memberRoot=Math.Max(memberRoot,ParaFlight.Horizontal(squad.transform.position-atStart.ToLocalPosition()).magnitude);
                }
            }
            if(stage==5&&AtLead&&Paused)
            {
                uint current=VcsLink.Assignment(squad);
                staleDenied=current!=firstToken&&current!=secondToken&&
                    !Direct(player,firstToken,squad.Vehicle.NetId,false)&&!Direct(player,secondToken,squad.Vehicle.NetId,false)&&
                    Paused&&MapRoutes.Count(squad)==0;
                CheckNativeAppend(player,current);
                atStart=squad.transform.position.ToGlobalPosition();initial=VcsLink.Feet.ToGlobalPosition();stage=6;
            }
            if(stage==6&&Paused)
            {
                travel=ParaFlight.Horizontal(VcsLink.Feet-initial.ToLocalPosition()).magnitude;
                root=ParaFlight.Horizontal(squad.transform.position-atStart.ToLocalPosition()).magnitude;
            }
            if(stage==6&&!Paused&&OriginalRoute()){atStart=squad.transform.position.ToGlobalPosition();stage=7;}
            if(stage==7&&!Paused)
                gain=ParaFlight.Horizontal(atStart-original[0]).magnitude-ParaFlight.Horizontal(squad.transform.position-original[0].ToLocalPosition()).magnitude;
            if(stage==7&&Paused)stage=8;
            if(stage==8&&!VcsView.Active&&!VcsLink.Local&&!Paused&&OriginalRoute()&&squad.Members.All(m=>VcsMotor.Driver(m)==null))
                stage=9;
            if(stage==9)
            {
                range=ParaFlight.Horizontal(squad.transform.position-goal.ToLocalPosition()).magnitude;
                arrived|=MapRoutes.Count(squad)==0&&!squad.HasDestination&&range<1.6f;
            }
        }
        catch(Exception ex){errors++;reason=ex.Message;Logger.LogError(ex);}
    }
}
