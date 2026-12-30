using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using System.Reflection.Emit;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// A private, single-process NO Agentic fixture. Do not distribute in Build.
// Wait for the player helicopter to settle before calling Take directly.
// The real E action owns boarding and deployment, including all movement.
[BepInPlugin("leo.vcs.truck","VCS ground passenger test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    ConfigEntry<int> step;
    Squad team;
    GroundVehicle carrier;
    Member original;
    int leader, command, errors, settled;
    bool ready, foot, boarding, cabin, deploying, returned, restored, interrupted;
    bool turretBefore, turretAfter, turretRestored, released, routeIssued;
    GlobalPosition releasedAt;
    float walked;
    float next, range, cameraRange;
    float speed,hatch,travelled,brakingPoint;
    bool driving, stopped, resumed;
    GlobalPosition drop;
    ulong owner;
    uint teamId, truckId;
    string mode="", message="";

    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
        {
            step=Config.Bind("Probe","Step",0,"One action per NO Agentic test step.");
            new Harmony("leo.vcs.truck").Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),
                transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys)));
        }
    }

    static IEnumerable<CodeInstruction> AllowFrameworkKeys(IEnumerable<CodeInstruction> code)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in code)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }

    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"exitReady",VcsJourney.Ready&&VcsView.Seated},{"doors",VcsJourney.Phase??""},
        {"speed",speed},{"hatch",hatch},{"moving",driving},{"stop",stopped},{"resumed",resumed},
        {"travel",travelled},{"sameStop",VcsJourney.Ready&&speed<.65f&&hatch>=.999f&&team.Mode==SquadMode.Carried},
        {"ready",ready},{"foot",foot},{"boarding",boarding},{"cabin",cabin},{"deploying",deploying},
        {"returned",returned},{"restored",restored},{"interrupted",interrupted},{"range",range},
        {"camera_range",cameraRange},{"errors",errors},{"mode",mode},{"step",command},
        {"turret_before",turretBefore},{"turret_after",turretAfter},{"turret_restored",turretRestored},
        {"released",released},{"route_issued",routeIssued},{"ai_walk_m",walked},
        {"team",teamId},{"carrier",truckId},{"message",message},{"notice",Vcs.Notice??""}
    };

    void Update()
    {
        if(step==null||!NetworkManagerNuclearOption.IsLoaded||!MissionManager.IsRunning||errors!=0)return;
        try
        {
            if(!ready)
            {
                if(Time.unscaledTime<next)return;
                next=Time.unscaledTime+.2f;
                if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return;
                if(!GameManager.GetLocalAircraft(out var parked)||!parked||!parked.IsLanded()||
                    !parked.rb||parked.rb.linearVelocity.sqrMagnitude>4f)return;
                carrier=UnityEngine.Object.FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>
                    !v.disabled&&v.IsServer&&v.definition?.jsonKey=="6x6_1_APC"&&v.HQ.Value==player.HQ);
                if(!carrier)return;
                team=Squad.Live.FirstOrDefault(s=>s&&s.Server&&s.Initialized&&s.Mode==SquadMode.Ground&&
                    s.Spec.Key=="RIFLE_SQUAD"&&SquadOwnership.CanCommand(s,player)&&
                    Vector3.Distance(s.transform.position,carrier.transform.position)<25f);
                if(!team)return;
                if(GroundTransport.Passenger(carrier)!=null){message="APC manifest not empty";return;}
                leader=VcsRules.Leader(team);
                if(leader<0||team.AliveCount!=6)return;
                owner=team.CommandOwner;
                original=team.Members[leader];
                teamId=team.Vehicle.persistentID.Id;
                truckId=carrier.persistentID.Id;
                range=Vector3.Distance(original.Part.transform.position,carrier.transform.position);
                ready=range<26f&&teamId!=0&&truckId!=0&&carrier.rb!=null&&carrier.rb.linearVelocity.sqrMagnitude<.3f;
                return;
            }

            mode=team.Mode.ToString();
            if(command==0&&step.Value==1)
            {
                VcsLink.Take(team,leader);
                command=1;
                return;
            }
            if(command==0)return;
            if(command==4)
            {
                released=!VcsView.Active&&VcsLink.Local==null&&!VcsLink.Active(team,leader)&&
                    VcsMotor.Driver(original)==null&&team.CommandOwner==owner&&team.Members[leader]==original&&
                    team.Mode==SquadMode.Ground&&team.Vehicle.persistentID.Id==teamId;
                if(!released||restored)return;
                // Idle squads can legitimately have a sleeping turret. Prove the
                // former player's feet respond to a real AI movement order.
                if(!routeIssued)
                {
                    releasedAt=team.MemberMotion[leader].GlobalWorld;
                    var target=(team.transform.position+Vector3.back*18f).ToGlobalPosition();
                    MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},target,false));
                    routeIssued=MapRoutes.Count(team)>0;
                    if(!routeIssued)throw new InvalidOperationException("Post-release move not accepted");
                    return;
                }
                var state=team.MemberMotion[leader];
                Vector3 delta=state.GlobalWorld.ToLocalPosition()-releasedAt.ToLocalPosition();
                walked=new Vector2(delta.x,delta.z).magnitude;
                restored=turretRestored&&walked>.8f&&state.Speed>.1f&&team.HasDestination;
                return;
            }
            bool same=VcsLink.Local==team&&VcsLink.Index==leader&&team.Members[leader]==original&&
                team.Vehicle.persistentID.Id==teamId&&team.CommandOwner==owner&&team.AliveCount==6;
            if(!same){interrupted=true;return;}
            if(command==1)
            {
                foot=VcsMotor.Driver(original)!=null&&VcsView.Active&&!VcsView.Seated&&VcsOrders.Nearby==carrier;
                if(foot&&step.Value==2){VcsOrders.Use(team);command=2;}
            }
            else if(command==2)
            {
                boarding|=team.Mode==SquadMode.Boarding&&VcsMotor.Driver(original)==null;
                if(team.Mode==SquadMode.Carried&&VcsView.Seated&&VcsView.Camera)
                {
                    cameraRange=Vector3.Distance(VcsView.Camera.transform.position,carrier.transform.position);
                    cabin=GroundTransport.Passenger(carrier)==team&&team.CarrierId==truckId&&
                        VcsMotor.Driver(original)==null&&cameraRange<5f;
                    if(cabin&&step.Value==3){VcsOrders.Use(team);command=3;}
                    if(cabin&&step.Value==6)
                    {
                        drop=new GlobalPosition(28104f,0f,-19320f);
                        VcsJourney.Order(drop);
                        command=3;
                    }
                }
            }
            else if(command==3)
            {
                speed=Vector3.ProjectOnPlane(carrier.rb.linearVelocity,Vector3.up).magnitude;
                var door=carrier.GetComponent<GroundTransportHatch>();
                hatch=door?door.Fraction:0f;
                if(step.Value==6)
                {
                    travelled=190f-VcsFerry.Range(carrier,drop);
                    bool enRoute=VcsJourney.Tracking&&VcsJourney.Phase=="DRIVING TO LZ"&&Mathf.Abs(VcsJourney.Point.x-drop.x)<3;
                    driving|=enRoute&&speed>5&&travelled>15;
                    if(!stopped&&driving&&speed<.65f&&hatch>=.999f&&VcsJourney.Ready)
                    {brakingPoint=travelled;stopped=true;}
                    resumed|=stopped&&enRoute&&travelled>brakingPoint+15&&speed>5&&hatch<.05f;
                }
                if(step.Value==5&&VcsJourney.Ready)VcsOrders.Use(team);
                deploying|=team.Mode==SquadMode.Deploying&&VcsMotor.Driver(original)==null;
                bool walking=team.Mode==SquadMode.Ground&&team.CarrierId==0&&VcsMotor.Driver(original)!=null&&
                    VcsView.Active&&!VcsView.Seated&&GroundTransport.Passenger(carrier)==null&&original.Hitbox.enabled;
                settled=walking?settled+1:0;
                returned=settled>=12;
                if(returned&&step.Value==4)
                {
                    var saved=VcsMotor.Driver(original);
                    turretBefore=saved.TurretEnabled;
                    VcsLink.Release();
                    turretAfter=original.Turret.enabled;
                    turretRestored=turretBefore==turretAfter&&
                        (!original.SecondaryTurret||saved.SecondaryEnabled==original.SecondaryTurret.enabled);
                    command=4;
                }
            }
        }
        catch(Exception ex){errors++;message=ex.Message;Logger.LogError(ex);}
    }
}
