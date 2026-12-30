using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Loaded alongside the existing two-peer rescue probe only in this private
// test profile. The host changes seat through the actual VCS interface.
// The original test pilot still flies the approach and the return.
[BepInPlugin("leo.vcs.pilotshift","VCS medical duty and custody check","1.0")]
[BepInDependency("leo.vcs.rescueprobe")]
public sealed class VcsPilotShiftCheck:BaseUnityPlugin
{
    ConfigEntry<int> step;
    Player pilot,requester;
    Aircraft ibis;
    GroundVehicle tank;
    Squad field,patients;
    uint token;
    GlobalPosition drop;
    bool bound,accepted,pre,stopped,released,loaded,paused,rejoined,atRamp,discharged;
    bool custody=true,original=true,unchanged=true;
    int errors;
    float entered;
    string reason="";
    bool InTank=>VcsVehicle.Active&&VcsVehicle.Local==tank;
    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
            step=Config.Bind("Probe","Step",0,"1 private formation, 2 leave before pickup, 3 return, 4 leave with patient, 5 return, 6 leave on final ramp");
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"bound",bound},{"accepted",accepted},{"pre",pre},{"stopped",stopped},{"released",released},
        {"loaded",loaded},{"paused",paused},{"rejoined",rejoined},{"atRamp",atRamp},
        {"discharged",discharged},{"custody",custody},{"original",original},{"unchanged",unchanged},
        {"errors",errors},{"reason",reason},{"tank",InTank}
    };
    void LateUpdate()
    {
        if(step==null||step.Value<=0||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||
            !NetworkManagerNuclearOption.i.Server.Active)return;
        try{Frame();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Bind()
    {
        if(!GameManager.GetLocalPlayer<Player>(out pilot)||!pilot||!pilot.Aircraft)return;
        ibis=pilot.Aircraft;
        field=Squad.Live.FirstOrDefault(x=>x&&x.Server&&x.Initialized&&x.Spec.Key=="RIFLE_SQUAD"&&
            x.Mode==SquadMode.Ground&&VcsLink.Controller(x)&&VcsLink.Controller(x)!=pilot);
        if(!field)return;
        foreach(var id in pilot.HQ.factionUnits)
            if(id.TryGetUnit(out var unit)&&unit is GroundVehicle v&&v&&v.definition&&v.definition.jsonKey=="MBT1")
            {tank=v;break;}
        if(!tank)return;
        requester=VcsLink.Controller(field);
        token=VcsLink.Assignment(field);
        // Set up the same authenticated private formation as the spawn page.
        // Neither the detached group nor the aircraft ownership is edited.
        VcsDeployment.AssignPassenger(field,requester);
        bound=token!=0&&SquadOwnership.CanCommand(field,requester)&&!SquadOwnership.CanCommand(field,pilot);
        if(!bound)throw new Exception("Test team is not private");
    }
    void LeaveCockpit()
    {
        if(!ibis.IsLanded()||!Transport.GroundSafe(ibis))throw new Exception("Test pilot did not park");
        VcsVehicle.Take(tank,VehicleSeat.Commander);
        if(!InTank)throw new Exception("Host did not acquire the tank");
        entered=Time.time;
    }
    void Frame()
    {
        if(!bound){Bind();return;}
        original&=VcsLink.Controller(field)==requester&&VcsLink.Assignment(field)==token;
        unchanged&=ibis&&pilot.Aircraft==ibis&&ibis.Player==pilot&&SquadNet.Controls(pilot,ibis);
        if(!original||!unchanged)throw new Exception("Aircraft or requester ownership changed");
        VcsMedicalEvac.Status(field,out byte stage,out _);
        var phase=(VcsMedicalEvac.Stage)stage;
        if(!patients&&phase==VcsMedicalEvac.Stage.Returning)
            patients=Squad.Live.FirstOrDefault(x=>x&&x!=field&&x.Server&&x.SpecIndex==field.SpecIndex&&
                x.CarrierId==ibis.persistentID.Id&&x.Mode==SquadMode.Carried);
        if(patients)
        {
            custody&=VcsDeployment.PassengerOwner(patients,requester)&&SquadOwnership.CanCommand(patients,requester)&&
                !SquadOwnership.CanCommand(patients,pilot)&&!SquadOwnership.CanCollect(patients,pilot);
            if(!custody)throw new Exception("Medical transfer lost authenticated private ownership");
            discharged|=phase==VcsMedicalEvac.Stage.Complete&&patients.Mode==SquadMode.Ground&&
                !VcsMedicalEvac.Assigned(ibis)&&!VcsTransport.Assigned(ibis);
        }
        switch(step.Value)
        {
            case 2:
                if(!pre)
                {
                    if(VcsTransport.PilotOffer)VcsTransport.PilotReply(true);
                    if(VcsTransport.PilotStatus!="PICK UP CASUALTIES")return;
                    accepted=true;LeaveCockpit();pre=true;
                }
                stopped|=Time.time-entered>.7f&&InTank&&phase==VcsMedicalEvac.Stage.Aborted&&
                    !VcsMedicalEvac.Assigned(ibis)&&!VcsTransport.Assigned(ibis)&&
                    VcsMedical.Count(field)==1&&field.Mode==SquadMode.Ground;
                break;
            case 3:
                if(!released&&stopped){VcsVehicle.Release();released=!VcsVehicle.Active;}
                break;
            case 4:
                if(!loaded)
                {
                    if(!patients||patients.Mode!=SquadMode.Carried||VcsTransport.PilotStatus!="DELIVER TO BASE")return;
                    drop=VcsTransport.PilotMarker;
                    LeaveCockpit();loaded=true;
                }
                paused|=InTank&&Time.time-entered>1.3f&&phase==VcsMedicalEvac.Stage.Returning&&
                    !VcsTransport.Assigned(ibis)&&VcsMedicalEvac.Assigned(ibis)&&
                    patients.Mode==SquadMode.Carried&&patients.CarrierId==ibis.persistentID.Id;
                break;
            case 5:
                if(paused&&InTank)VcsVehicle.Release();
                rejoined|=paused&&!VcsVehicle.Active&&VcsMedicalEvac.Assigned(ibis)&&VcsTransport.Assigned(ibis)&&
                    VcsTransport.PilotStatus=="DELIVER TO BASE"&&(drop-VcsTransport.PilotMarker).sqrMagnitude<.01f&&
                    patients&&patients.Mode==SquadMode.Carried&&patients.CarrierId==ibis.persistentID.Id;
                break;
            case 6:
                if(!atRamp&&rejoined&&phase==VcsMedicalEvac.Stage.Returning&&patients&&patients.Mode==SquadMode.Deploying)
                {LeaveCockpit();atRamp=true;}
                break;
        }
    }
}
