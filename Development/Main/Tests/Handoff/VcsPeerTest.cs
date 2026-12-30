using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin("leo.vcs.handoff","VCS order continuity test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    ConfigEntry<int> step;
    Squad team;
    Member leader;
    Aircraft ibis;
    uint id,revision;
    ulong owner;
    int stage,index,errors;
    bool changed;
    GlobalPosition start,goal;
    float approach,progress;
    string reason="";

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Continue the order continuity test.");
        new Harmony("leo.vcs.handoff").Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    // Keep the 52 native sets. Omit only their optional weapon catalogs in
    // the test response to fit the game's loopback command buffer.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var items)&&
            items is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"stage",stage},{"progress",progress},{"changed",changed},{"errors",errors},
        {"mode",team?team.Mode.ToString():"none"},{"notice",Vcs.Notice??""},{"reason",reason}
    };
    bool Released()=>!VcsLink.Local&&!VcsView.Active&&!MenuFlightSafety.Blocked&&
        !VcsLink.Active(team,index)&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
        CameraStateManager.i.followingUnit==ibis&&CameraStateManager.i.currentState==CameraStateManager.i.cockpitState;
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception e){errors++;reason=e.Message;Logger.LogError(e);}
    }
    void Observe()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var p)||!p.Aircraft||!p.HQ)return;
        if(stage==0)
        {
            ibis=p.Aircraft;
            if(!ibis.IsLanded()||ibis.rb.linearVelocity.sqrMagnitude>1||!CameraStateManager.i||
                CameraStateManager.i.currentState!=CameraStateManager.i.cockpitState)return;
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Mode==SquadMode.Ground&&
                x.Spec.Key=="RIFLE_SQUAD"&&x.AliveCount==6&&SquadOwnership.CanCommand(x,p));
            if(!team||(index=VcsRules.Leader(team))<0)return;
            id=team.Vehicle.persistentID.Id;owner=team.CommandOwner;leader=team.Members[index];
            NavigationPolicy.Hold(team);
            stage=1;return;
        }
        changed|=ibis!=p.Aircraft||!team||team.Vehicle.persistentID.Id!=id||team.CommandOwner!=owner||
            leader!=team.Members[index]||team.AliveCount!=6;
        if(changed)return;
        switch(stage)
        {
            case 1:
                if(step.Value!=1)return;
                VcsLink.Take(team,index);stage=2;break;
            case 2:
                if(VcsLink.Local!=team||VcsMotor.Driver(leader)==null||!VcsView.Active)return;
                goal=(team.transform.position+Vector3.left*28).ToGlobalPosition();
                MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},goal,false));
                revision=team.GroundOrderRevision;
                stage=3;break;
            case 3:
                if(!team.ManualDestination||!team.HasDestination||VcsMotor.Driver(leader)==null)return;
                stage=4;break;
            case 4:
                if(!Released())return;
                start=team.MemberMotion[index].GlobalWorld;
                approach=Vector3.Distance(start.ToLocalPosition(),goal.ToLocalPosition());
                stage=5;break;
            case 5:
                if(!Released()||team.GroundOrderRevision!=revision||!team.ManualDestination||!team.HasDestination)
                    throw new InvalidOperationException("The original waypoint did not survive F9.");
                var motion=team.MemberMotion[index];
                progress=approach-Vector3.Distance(motion.GlobalWorld.ToLocalPosition(),goal.ToLocalPosition());
                if(progress>2&&motion.Speed>.1f)stage=6;
                break;
            case 6:
                if(step.Value!=2)return;
                VcsLink.Take(team,index);stage=7;break;
            case 7:
                if(VcsMotor.Driver(leader)==null||VcsLink.Local!=team||!VcsView.Active)return;
                VcsOrders.Use(team);stage=8;break;
            case 8:
                if(team.Mode==SquadMode.Boarding&&VcsLink.Local==team)stage=9;
                break;
            case 9:
                if(Released()&&team.Mode==SquadMode.Boarding)stage=10;
                break;
            case 10:
                if(Released()&&team.Mode==SquadMode.Carried&&team.CarrierId==ibis.persistentID.Id&&Transport.SeatsUsed(ibis)==6)stage=11;
                break;
            case 11:
                if(step.Value!=3||!Released())return;
                reason=InfantryManifest.Release(ibis,Insertion.Ground);
                if(team.Mode!=SquadMode.Deploying)throw new InvalidOperationException(reason);
                stage=12;break;
            case 12:
                if(Released()&&team.Mode==SquadMode.Ground&&team.CarrierId==0&&Transport.SeatsUsed(ibis)==0&&
                    team.Members.All(m=>m.Hitbox.enabled))stage=13;
                break;
        }
    }
}
