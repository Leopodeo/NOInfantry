using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.airpeers","VCS aircraft passenger loopback","1.0.0")]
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
        step=Config.Bind("Probe","Step",0,"Passenger test action");var h=new Harmony("leo.vcs.airpeers");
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
    Aircraft ride;
    Squad team;
    MountedUnit mount;
    Player player;
    bool ready,host,plan,aboard,switched,wrongOwner,exit,done,unchanged=true,matched,tracked,continuity;
    bool manualStop,prepared,manualExit,prematureBlock,flare;
    GlobalPosition directMark;
    float stopRange;
    int prev,leader=-1,alternate,errors,drivers,active,remaining,count,original,peak;
    ulong owner;
    uint id;
    float start,progress,atExit;
    GlobalPosition from,goal;
    string reason="",phase="";
    bool Own=>team&&VcsLink.Local==team;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"prematureBlock",prematureBlock},{"flare",flare},
        {"manual",manualStop},{"prepared",prepared},{"manualExit",manualExit},{"stopRange",stopRange},
        {"ready",ready},{"host",host},{"own",Own},{"active",active},{"drivers",drivers},{"phase",phase},
        {"step",prev},{"mode",team?team.Mode.ToString():"none"},{"notice",Vcs.Notice??""},{"manifest",remaining},
        {"tracked",tracked},{"switched",switched},{"rejected",wrongOwner},{"reason",reason},{"errors",errors},
        {"aboard",aboard},{"plan",plan},{"advance",progress},{"atExit",atExit},{"exit",exit},{"done",done},
        {"unchanged",unchanged},{"passengers",count},{"original",original},{"same",continuity},{"peak",peak},
        {"match",matched},{"id",id},{"pending",VcsManifest.Pending},{"valid",VcsJourney.Tracking},
        {"alt",ride?(int)ride.radarAlt:0},{"range",ride?(int)VcsFerry.Range(ride,goal):0}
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
            if(!ride)ride=FindObjectsOfType<Aircraft>().FirstOrDefault(v=>v&&v.Player==null&&v.HQ.Value==player.HQ&&
                Transport.IsIbis(v.definition)&&!v.IsLanded()&&Transport.Fresh(v).Length==1);
            if(!ride){reason="waiting for airborne Ibis with fresh squad";return;}
            host=ride.IsServer;
            mount=Transport.Fresh(ride).SingleOrDefault();
            if(!mount||!VcsCabin.Eligible(ride,mount)){reason="waiting for eligible mount";return;}
            if(start==0)start=Time.time;
            if(Time.time-start<1f)return;
            original=Transport.SeatsUsed(ride);
            from=ride.transform.position.ToGlobalPosition();
            goal=new GlobalPosition(27877,0,-18860);
            ready=original==6;reason="";
        }
        remaining=Transport.Fresh(ride).Length;
        var aboardUnits=Transport.Carried(ride);
        count=aboardUnits.Length;
        peak=Math.Max(peak,count);
        if(!team&&count>0&&aboardUnits[0].Initialized)
        {
            team=aboardUnits[0];
            id=team.Vehicle.persistentID.Id;owner=team.CommandOwner;
            leader=VcsRules.Leader(team);
            alternate=VcsRules.Cycle(team,leader,1);
        }
        if(prev!=step.Value)
        {
            prev=step.Value;
            if(!host)
            {
                if(prev==1)VcsManifest.Request(ride,mount);
                if(prev==2)VcsJourney.Order(goal);
                if(prev==7)VcsJourney.SendInsertion(goal,VcsJourney.Ground,false,RotorStyle.Flare);
                if(prev==3)VcsLink.Take(team,alternate);
                if(prev==4)VcsLink.Release();
                if(prev==5||prev==6)VcsJourney.Door();
            }
            else if(prev==1)
            {
                VcsLink.Take(team,alternate);
                var r=VcsJourney.Apply(player,null,VcsJourney.Packet(team,ride,goal),default);
                wrongOwner=r.Accepted==0&&active==1&&!Own&&VcsLink.Active(team,leader)&&
                    VcsAirMission.Plan(ride,out var old,out _)&&Mathf.Abs(old.z+19100)<5;
            }
        }
        if(!team)return;
        active=drivers=0;
        for(int i=0;i<team.Members.Length;i++)
        {
            if(VcsLink.Active(team,i))active++;
            if(VcsMotor.Driver(team.Members[i])!=null)drivers++;
        }
        unchanged&=team.Vehicle.persistentID.Id==id&&team.CommandOwner==owner&&team.AliveCount==6&&active<=1&&drivers<=1&&peak<=1;
        aboard=team.Mode==SquadMode.Carried&&team.CarrierId==ride.persistentID.Id&&active==1&&drivers==0&&remaining==0&&count==1;
        if(aboard)
        {
            matched|=Transport.SeatsUsed(ride)==original&&VcsLink.Active(team,leader)&&(host?!Own:Own);
            GlobalPosition point;
            bool available;
            if(host)available=VcsAirMission.Plan(ride,out point,out phase);
            else{available=VcsJourney.Tracking;point=VcsJourney.Point;phase=VcsJourney.Phase??"";}
            tracked|=matched&&available&&Mathf.Abs(point.z+19100)<5;
            bool exact=available&&Mathf.Abs(point.x-goal.x)<3&&Mathf.Abs(point.z-goal.z)<3;
            plan|=exact;
            if(host&&exact&&!flare&&VcsAirPolicy.Trip(ride,out var sortie,out _,out _))
                flare=sortie.ArrivalStyle==RotorStyle.Flare;
            switched|=exact&&VcsLink.Active(team,alternate)&&(host||Own&&VcsLink.Index==alternate);
            continuity|=switched&&exact&&VcsFerry.Range(ride,goal)<250;
            if(switched&&available&&(phase=="LANDING HERE"||phase=="OPENING DOORS"||phase=="READY TO EXIT"))
            {manualStop=true;directMark=point;}
            prematureBlock|=manualStop&&phase=="EXIT BLOCKED"&&ride.radarAlt>12&&ride.rb.linearVelocity.y<-1;
            prepared=manualStop&&phase=="READY TO EXIT"&&VcsFerry.Range(ride,directMark)<28f&&
                VcsLink.Active(team,alternate)&&Transport.SeatsUsed(ride)==original&&
                (host?Transport.GroundSafe(ride):VcsJourney.Ready&&Own);
        }
        progress=VcsFerry.Range(ride,from);
        if(manualStop&&team.Mode==SquadMode.Deploying&&active==1&&drivers==0)
        {
            stopRange=VcsFerry.Range(ride,directMark);
            manualExit=stopRange<28f&&VcsFerry.Range(ride,goal)>150f;
        }
        if(plan&&!exit&&team.Mode==SquadMode.Deploying)
        {
            atExit=VcsFerry.Range(ride,goal);
            exit=atExit<30&&progress>500&&active==1&&drivers==0;
        }
        if((exit||manualExit)&&team.Mode==SquadMode.Ground&&team.CarrierId==0&&active==1&&remaining==0&&Transport.SeatsUsed(ride)==0)
            done|=unchanged&&VcsLink.Active(team,alternate)&&(host?drivers==1:Own&&!VcsJourney.Tracking);
    }
}

