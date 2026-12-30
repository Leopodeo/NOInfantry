using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.field","VCS Field School test","1.0.0")]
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
        var h=new Harmony("leo.vcs.field");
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
    Aircraft ibis;
    ulong owner;
    Member original;
    GlobalPosition releasedAt,rootAt;
    bool boarding,deploying,broke,issued,ai,waiting,cut,returned;
    float moved,formation,eye,rot,pose,progress;
    GlobalPosition goal;
    int alive;
    string view="";
    float range;
    int space;
    Squad team;
    int leader=-1,stage,ammo,shots,errors,switched;
    float start,walk;
    bool picked,aimed,crouched,boarded,reloaded,low,followed,held,restored;
    GlobalPosition origin;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"exitReady",VcsJourney.Ready&&VcsView.Seated},{"doors",VcsJourney.Phase??""},{"pointer",VcsDismount.Pointer},
        {"selected",picked},{"foot",VcsView.Active&&VcsLink.Local==team&&VcsLink.Index==leader&&team&&VcsMotor.Driver(team.Members[leader])!=null},
        {"switched",switched},{"blocked",VcsView.Blocked},{"focused",Application.isFocused},
        {"roster",Vcs.Roster},{"aim",aimed},{"walk",walk},{"shots",shots},{"crouch",crouched},
        {"ammo",VcsLink.Ammo},{"reloaded",reloaded},{"boarded",boarded},{"following",VcsFollow.Active(team)},{"hold",held},
        {"return",restored},{"errors",errors},{"notice",Vcs.Notice??""},
        {"mode",team?team.Mode.ToString():"none"},{"view",VcsView.Active},{"leader",leader},
        {"flags",CursorManager.GetFlags().ToString()},{"step",stage},{"sets",sets},{"range",range},{"space",space},{"seat",VcsView.Seated},
        {"boarding",boarding},{"deploying",deploying},{"same",!broke},{"ai",ai},{"walk_ai",moved},{"formation",formation},
        {"camera",view},{"issued",issued},{"eye",eye},{"exited",returned},{"waited",waiting},{"cut",cut},{"turn",rot},{"progress",progress}
    };
    void LateUpdate()
    {
        if(errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var p)||p?.HQ==null||!p.Aircraft)return;
            if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="RIFLE_SQUAD"&&SquadOwnership.CanCommand(x,p));
            if(!team)return;
            if(stage==0)
            {
                if(!p.Aircraft.IsLanded()||p.Aircraft.rb.linearVelocity.sqrMagnitude>4||!DynamicMap.i)return;
                leader=VcsRules.Leader(team);
                if(leader<0)return;
                ibis=p.Aircraft;owner=team.CommandOwner;alive=team.AliveCount;original=team.Members[leader];
                NavigationPolicy.Hold(team);
                start=Time.time; stage=1;
            }
            if(stage==1&&Time.time-start>2)
            {
                DynamicMap.i.Maximize();stage=2;start=Time.time;
            }
            if(stage==2&&Time.time-start>.55f)
            {
                DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(team.Vehicle);
                picked=NativeInfantryPage.Selection(DynamicMap.i).Contains(team);
                if(picked)stage=3;
            }
            if(stage==3&&VcsLink.Local==team)
            {
                stage=4;origin=VcsLink.Feet.ToGlobalPosition();ammo=VcsLink.Ammo;
            }
            if(stage<4)return;
            var camera=CameraStateManager.i;
            view=camera.currentState.GetType().Name;
            broke|=team.CommandOwner!=owner||ibis!=p.Aircraft||team.AliveCount!=alive||team.Members[leader]!=original;
            if(VcsLink.Local==team)
            {
                boarding|=team.Mode==SquadMode.Boarding&&VcsMotor.Driver(original)==null;
                deploying|=team.Mode==SquadMode.Deploying&&VcsMotor.Driver(original)==null;
                if(team.Mode==SquadMode.Carried&&VcsView.Seated)
                {
                    eye=Vector3.Distance(camera.mainCamera.transform.position,original.Part.transform.position);
                    pose=camera.mainCamera.transform.eulerAngles.y;
                }
                if(team.Mode==SquadMode.Deploying&&team.Deployment!=null)
                {
                    var d=team.Deployment;
                    if(Time.time+.05f<d.WalkStart(leader))
                    {waiting=true;cut|=!VcsView.Seated;}
                    if(VcsView.Seated)pose=camera.mainCamera.transform.eulerAngles.y;
                    else if(!returned)
                    {
                        rot=Mathf.Abs(Mathf.DeltaAngle(pose,camera.mainCamera.transform.eulerAngles.y));
                        returned=true;
                    }
                }
                range=Vector3.Distance(VcsLink.Feet,p.Aircraft.transform.position);
                space=CargoBayOccupancy.MaxInfantry(p.Aircraft,CargoBayOccupancy.ForLoadout(p.Aircraft))-Transport.SeatsUsed(p.Aircraft);
                if(VcsLink.Index!=leader)switched=1;
                if(VcsLink.Index==leader&&team.Mode==SquadMode.Ground)
                {
                    if(!boarded)walk=Mathf.Max(walk,(VcsLink.Feet-origin.ToLocalPosition()).magnitude);
                    crouched|=Vcs.Current.Crouch;
                    aimed|=Vcs.Aim>.98f;
                    shots=Math.Max(shots,VcsLink.Shots);
                    if(VcsLink.Ammo<ammo&&VcsLink.Reloading)low=true;
                    reloaded|=low&&!VcsLink.Reloading&&VcsLink.Ammo>0;
                    followed|=VcsFollow.Active(team);
                    held=followed&&!VcsFollow.Active(team)&&!team.HasDestination&&MapRoutes.Count(team)==0;
                }
                boarded|=team.Mode==SquadMode.Carried&&VcsView.Seated&&team.CarrierId==p.Aircraft.persistentID.Id;
            }
            else
            {
                restored=!VcsView.Active&&VcsLink.Local==null&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
                    !MenuFlightSafety.Blocked&&camera.followingUnit==ibis&&
                    (camera.currentState==camera.cockpitState||camera.currentState==camera.chaseState);
                if(!restored||!boarded||!deploying||team.Mode!=SquadMode.Ground||ai)return;
                if(!issued)
                {
                    releasedAt=team.MemberMotion[leader].GlobalWorld;
                    rootAt=team.transform.position.ToGlobalPosition();
                    var delta=team.transform.position-ibis.transform.position;delta.y=0;
                    goal=(team.transform.position+delta.normalized*36f).ToGlobalPosition();
                    MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},goal,false));
                    issued=MapRoutes.Count(team)>0;
                    if(!issued)throw new InvalidOperationException("AI route rejected");
                    return;
                }
                var motion=team.MemberMotion[leader];
                var dp=motion.GlobalWorld.ToLocalPosition()-releasedAt.ToLocalPosition();
                var dr=team.transform.position-rootAt.ToLocalPosition();
                moved=new Vector2(dp.x,dp.z).magnitude;
                formation=new Vector2(dr.x,dr.z).magnitude;
                progress=Vector3.Distance(releasedAt.ToLocalPosition(),goal.ToLocalPosition())-
                    Vector3.Distance(motion.GlobalWorld.ToLocalPosition(),goal.ToLocalPosition());
                ai=moved>3&&formation>3&&progress>2&&motion.Speed>.1f&&team.HasDestination&&!broke;
            }
        }
        catch(Exception ex){errors++;Logger.LogError(ex);}
    }
}


