using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// NO Agentic ends a real sortie using act eject. The player keeps their faction.
// Neutral spectators have no command authority. Do not impersonate a pilot or
// override permissions, input, camera restoration, navigation or membership.
[BepInPlugin("leo.vcs.spectator","VCS spectator test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    ConfigEntry<int> step;
    Squad team;
    Member original;
    GroundVehicle target;
    ulong owner;
    uint id;
    int stage, index, errors, stable;
    bool parked, onFoot, detached, free, orbit, route, moved, changed, noAircraft, released;
    GlobalPosition start, reference, goal;
    Quaternion rotation;
    float due, near, positionError, angleError, walked, progress;
    string reason="", state="";

    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
            step=Config.Bind("Probe","Step",0,"Set up the second spectator mode after the first has been verified.");
    }

    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"parked",parked},{"no_aircraft",noAircraft},{"stage",stage},{"state",state},
        {"on_foot",onFoot},{"free",free},{"follow",orbit},{"released",released},
        {"route",route},{"ai_walk_m",walked},{"ai_progress_m",progress},{"moved",moved},
        {"changed",changed},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""},
        {"free_distance_m",positionError},{"free_angle_deg",angleError},
        {"flags",CursorManager.GetFlags().ToString()},{"map",DynamicMap.mapMaximized}
    };

    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try { Observe(); }
        catch(Exception ex){errors++;reason=ex.Message;Logger.LogError(ex);}
    }

    void Observe()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player.HQ||!CameraStateManager.i||!DynamicMap.i)return;
        var cam=CameraStateManager.i;
        state=cam.currentState?.GetType().Name??"";
        noAircraft=!GameManager.GetLocalAircraft(out var ac)&&!player.Aircraft;
        if(!parked)
        {
            if(!ac||!ac.IsLanded()||!ac.rb||ac.rb.linearVelocity.sqrMagnitude>1)return;
            team=Squad.Live.FirstOrDefault(s=>s&&s.Server&&s.Initialized&&s.Mode==SquadMode.Ground&&
                s.Spec.Key=="RIFLE_SQUAD"&&SquadOwnership.CanCommand(s,player));
            if(!team||team.AliveCount!=6||(index=VcsRules.Leader(team))<0)return;
            target=UnityEngine.Object.FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>
                v&&!v.disabled&&v.definition?.jsonKey=="6x6_1_APC"&&v.HQ.Value==player.HQ);
            if(!target||!target.rb)return;
            NavigationPolicy.Hold(team);
            original=team.Members[index];owner=team.CommandOwner;id=team.Vehicle.persistentID.Id;
            parked=true;
            return;
        }
        if(!noAircraft){changed|=detached;return;}
        changed|=!team||team.Vehicle.persistentID.Id!=id||team.CommandOwner!=owner||team.Members[index]!=original||
            !SquadOwnership.CanCommand(team,player)||team.AliveCount!=6||team.Mode!=SquadMode.Ground;
        if(changed)return;
        onFoot=VcsView.Active&&VcsLink.Local==team&&VcsLink.Index==index&&VcsMotor.Driver(original)!=null&&
            !VcsView.Seated&&!DynamicMap.mapMaximized;
        released=VcsLink.Local==null&&!VcsView.Active&&!VcsLink.Active(team,index)&&
            !MenuFlightSafety.Blocked&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&!DynamicMap.mapMaximized;
        float now=Time.unscaledTime;
        switch(stage)
        {
            case 0:
                detached=true;due=now+1.5f;stage=1;break;
            case 1:
                if(now<due)return;
                if(DynamicMap.mapMaximized)DynamicMap.i.Minimize();
                var eye=team.transform.position+new Vector3(-7f,8f,-12f);
                cam.SetCameraPosition(eye.ToGlobalPosition(),Quaternion.LookRotation(team.transform.position-eye));
                due=now+.65f;stage=2;break;
            case 2:
            case 8:
                if(now<due)return;
                if(stage==2?(cam.currentState!=cam.freeState||cam.followingUnit):
                    (cam.currentState!=cam.orbitState||cam.followingUnit!=target))return;
                DynamicMap.i.Maximize();due=now+.5f;stage++;break;
            case 3:
            case 9:
                if(now<due||!DynamicMap.mapMaximized)return;
                DynamicMap.i.UnselectAll();
                DynamicMap.i.SelectIcon(team.Vehicle);
                if(!NativeInfantryPage.Selection(DynamicMap.i).Contains(team))return;
                stage++;break;
            case 4:
            case 10:
                if(!onFoot)
                {
                    if(stage==4)
                    {
                        if(cam.currentState!=cam.freeState||cam.followingUnit)return;
                        cam.GetCameraPosition(out reference,out rotation);
                    }
                    else if(cam.currentState!=cam.orbitState||cam.followingUnit!=target)return;
                    near=cam.mainCamera.nearClipPlane;
                    return;
                }
                stable=0;stage++;break;
            case 5:
            case 11:
                if(!released)return;
                bool clip=Mathf.Abs(cam.mainCamera.nearClipPlane-near)<.001f;
                if(stage==5)
                {
                    cam.GetCameraPosition(out var at,out var turn);
                    positionError=Vector3.Distance(at.ToLocalPosition(),reference.ToLocalPosition());
                    angleError=Quaternion.Angle(turn,rotation);
                    stable=clip&&cam.currentState==cam.freeState&&!cam.followingUnit&&
                        positionError<.6f&&angleError<2f?stable+1:0;
                    if(stable>=12){free=true;stage=6;}
                }
                else
                {
                    stable=clip&&cam.currentState==cam.orbitState&&cam.followingUnit==target?stable+1:0;
                    if(stable>=12){orbit=true;stage=12;}
                }
                break;
            case 6:
                if(step.Value!=1)return;
                cam.SetFollowingUnit(target);
                due=now+.65f;stage=8;break;
            case 12:
                if(!released||step.Value!=2)return;
                start=team.MemberMotion[index].GlobalWorld;
                goal=(team.transform.position+Vector3.back*25f).ToGlobalPosition();
                MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},goal,false));
                route=MapRoutes.Count(team)>0;
                if(!route)throw new InvalidOperationException("AI order rejected after F9");
                stage=13;break;
            case 13:
                if(!released||cam.currentState!=cam.orbitState||cam.followingUnit!=target){changed=true;return;}
                var motion=team.MemberMotion[index];
                Vector3 from=start.ToLocalPosition(),atNow=motion.GlobalWorld.ToLocalPosition(),to=goal.ToLocalPosition();
                walked=Vector3.ProjectOnPlane(atNow-from,Vector3.up).magnitude;
                progress=Vector3.Distance(from,to)-Vector3.Distance(atNow,to);
                moved|=walked>2&&progress>1.5f&&motion.Speed>.1f&&team.HasDestination;
                break;
        }
    }
}
