using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.ridepeers","VCS passenger loopback","1.0.0")]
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
        step=Config.Bind("Probe","Step",0,"Passenger test action");var h=new Harmony("leo.vcs.ridepeers");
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
    BepInEx.Configuration.ConfigEntry<int> step;
    Squad team;
    GroundVehicle bus;
    Player player;
    bool ready,host,plan,aboard,switched,wrongOwner,exit,done,unchanged=true,invalid,stale;
    int prev,leader,alternate,errors,drivers,active;
    byte[] old;
    ulong owner;
    uint id,token;
    float start,progress,atExit,door,speed,stopPoint;
    bool rolling,open,stopped,resumed,second,manualExit;
    GlobalPosition from,goal;
    string reason="";
    bool Own=>team&&VcsLink.Local==team;

    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"rolling",rolling},{"open",open},{"speed",speed},{"door",door},{"stopped",stopped},
        {"resumed",resumed},{"second",second},{"manualExit",manualExit},
        {"ready",ready},{"host",host},{"own",Own},{"active",active},{"drivers",drivers},{"phase",VcsJourney.Phase??""},
        {"step",prev},{"mode",team?team.Mode.ToString():"none"},{"notice",Vcs.Notice??""},{"invalid",invalid},
        {"stale",stale},{"switched",switched},{"rejected",wrongOwner},{"reason",reason},{"errors",errors},
        {"aboard",aboard},{"plan",plan},{"advance",progress},{"atExit",atExit},{"exit",exit},{"done",done},{"unchanged",unchanged}
    };

    void LateUpdate()
    {
        if(step==null||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    void Observe()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out player)||player?.HQ==null||!player.Aircraft||
                !player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4f){reason="waiting for parked slot";return;}
            if(!bus)bus=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>v&&v.definition?.jsonKey=="6x6_1_APC"&&v.HQ.Value==player.HQ);
            if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&SquadOwnership.CanCommand(x,player)&&
                x.Spec.Key=="RIFLE_SQUAD"&&x.Mode==SquadMode.Ground&&VcsRules.Leader(x)>=0);
            if(!team||!bus){reason="waiting for squad and carrier";return;}
            host=team.Server;
            if(start==0)
            {
                if(host)NavigationPolicy.Hold(team);
                start=Time.time;
            }
            if(Time.time-start<2f)return;
            leader=VcsRules.Leader(team);
            alternate=VcsRules.Cycle(team,leader,1);
            id=team.Vehicle.persistentID.Id;owner=team.CommandOwner;
            if(leader<0||alternate<0||alternate==leader||id==0||bus.persistentID.Id==0)return;
            from=bus.transform.position.ToGlobalPosition();
            goal=new GlobalPosition(28104f,139f,-19320f);
            ready=true;reason="";
        }
        active=drivers=0;
        for(int i=0;i<team.Members.Length;i++)
        {
            if(VcsLink.Active(team,i))active++;
            if(VcsMotor.Driver(team.Members[i])!=null)drivers++;
        }
        unchanged&=team.Vehicle.persistentID.Id==id&&team.CommandOwner==owner&&team.AliveCount==6&&active<=1&&drivers<=1;
        if(prev!=step.Value)
        {
            prev=step.Value;
            if(!host)
            {
                if(prev==1)VcsLink.Take(team,leader);
                if(prev==2)VcsOrders.Use(team);
                if(prev==3)
                {
                    token=VcsLink.Assignment(team);
                    old=VcsJourney.Packet(team,bus,new GlobalPosition(27970,139,-19320));
                    VcsLink.Take(team,alternate);
                }
                if(prev==4)
                {
                    if(!switched||old==null)throw new InvalidOperationException("old assignment missing");
                    MapOrderReceipt.Send(old);
                    stale=true;
                }
                if(prev==5)VcsJourney.Order(goal);
                if(prev==6)VcsLink.Release();
                if(prev==7||prev==9||prev==10)VcsJourney.Door();
                if(prev==8)VcsJourney.Door(cancel:true);
            }
            else
            {
                if(prev==1)
                {
                    var r=VcsJourney.Apply(player,null,VcsJourney.Packet(team,bus,goal),default);
                    wrongOwner=r.Accepted==0&&active==1&&!Own&&VcsLink.Active(team,leader);
                }
                if(prev==2)
                    invalid=!VcsGroundTransport.PassengerPlan(team,out _,out _)&&team.Mode==SquadMode.Carried&&VcsLink.Active(team,alternate);
            }
        }
        aboard=team.Mode==SquadMode.Carried&&team.CarrierId==bus.persistentID.Id&&active==1&&drivers==0;
        switched|=aboard&&VcsLink.Active(team,alternate)&&
            (host||Own&&VcsLink.Index==alternate&&VcsLink.Assignment(team)!=token);
        if(aboard)
        {
            if(host)
            {
                if(VcsGroundTransport.PassengerPlan(team,out var point,out var status)&&status=="DRIVING TO LZ")
                    plan|=Mathf.Abs(point.x-goal.x)<3&&Mathf.Abs(point.z-goal.z)<3&&bus.UnitCommand.GetCommandCached().player!=player;
            }
            else if(VcsJourney.Tracking&&VcsJourney.Phase=="DRIVING TO LZ")
                plan|=Mathf.Abs(VcsJourney.Point.x-goal.x)<3&&Mathf.Abs(VcsJourney.Point.z-goal.z)<3;
        }
        progress=VcsFerry.Range(bus,from);
        speed=bus.rb.linearVelocity.magnitude;
        var hatch=bus.GetComponent<GroundTransportHatch>();
        door=hatch?hatch.Fraction:0;
        rolling=aboard&&plan&&progress>20&&speed>5;
        bool signal=host?VcsGroundTransport.PassengerPlan(team,out _,out var state)&&state=="READY TO EXIT":VcsJourney.Ready;
        open=aboard&&signal&&speed<.65f&&door>=.999f;
        if(open&&plan&&!stopped){stopped=true;stopPoint=progress;}
        resumed|=stopped&&rolling&&!signal&&door<.1f&&progress-stopPoint>15;
        second|=resumed&&open&&progress-stopPoint>15;
        if(second&&team.Mode==SquadMode.Deploying&&active==1&&drivers==0&&speed<1f&&VcsFerry.Range(bus,goal)>18f)
            manualExit=true;
        if(plan&&!exit&&team.Mode==SquadMode.Deploying)
        {
            atExit=VcsFerry.Range(bus,goal);
            exit=atExit<17&&progress>160&&active==1&&drivers==0;
        }
        if((exit||manualExit)&&team.Mode==SquadMode.Ground&&team.CarrierId==0&&active==1)
            done|=unchanged&&VcsLink.Active(team,alternate)&&(host?drivers==1:Own&&!VcsJourney.Tracking);
    }
}

