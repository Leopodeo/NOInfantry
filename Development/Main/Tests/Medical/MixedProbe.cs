using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Loaded only by Mixed.scenario.jsonc. A scripted passenger establishes
// the mixed cabin found after a departing pilot leaves the AI in charge.
// The medical return plan, pilot, deployment and treatment are untouched.
[BepInPlugin("leo.vcs.mixedproof","VCS mixed medical return check","1.0")]
[BepInDependency("leo.vcs.evacproof")]
public sealed class VcsMixedCheck:BaseUnityPlugin
{
    Squad patients,other;
    Aircraft a;
    Player holder;
    InfantrySortiePlan plan;
    int offset,size,errors;
    uint net,carrier;
    float clear;
    bool enabledCheck,mixed,releasing,ground,finished,retained=true;
    string reason="";
    void Awake()=>enabledCheck=Environment.GetCommandLineArgs().Contains("-agentic");
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"mixed",mixed},{"releasing",releasing},{"ground",ground},{"finished",finished},
        {"retained",retained},{"others",size},{"errors",errors},{"reason",reason}
    };
    void LateUpdate()
    {
        if(!enabledCheck||finished||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||
            !NetworkManagerNuclearOption.i.Server.Active)return;
        try{Frame();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Seed()
    {
        if(!GameManager.GetLocalPlayer<Player>(out holder)||!holder)return;
        foreach(var s in Squad.Live)
        {
            if(!s||!s.Server||!s.Initialized||s.Mode!=SquadMode.Carried||s.Spec.Key!="PARA_SUPPLY"||
               s.AliveCount!=1)continue;
            VcsMedicalEvac.Status(s,out byte phase,out uint flight);
            if(phase!=(byte)VcsMedicalEvac.Stage.Returning||s.CarrierId!=flight)continue;
            patients=s;carrier=flight;break;
        }
        if(!patients)return;
        foreach(var id in holder.HQ.factionUnits)
            if(id.Id==carrier&&id.TryGetUnit(out var unit)&&unit is Aircraft helicopter)
            {a=helicopter;break;}
        if(!a||a.Player!=null||!VcsAirPolicy.Trip(a,out plan,out _,out _))
            throw new Exception("No matching AI patient flight");
        // Use the SAME team type so a type-based filter would fail.
        var body=Spawner.i.SpawnVehicle(Catalog.Definitions[patients.SpecIndex].unitPrefab,
            a.transform.position.ToGlobalPosition(),a.transform.rotation,Vector3.zero,
            holder.HQ,"Unrelated passenger fixture",1f,false,null);
        if(!body||!body.TryGetComponent(out other))throw new Exception("Passenger fixture could not spawn");
        other.Initialize();
        size=other.AliveCount;net=other.Vehicle.NetId;
        offset=Transport.ReturnSeat(a,other);
        if(!other.Initialized||size<2||offset<0)throw new Exception("No contiguous seats for the control squad");
        NavigationPolicy.Hold(other,false);
        VcsDeployment.AssignPassenger(other,holder);
        other.SetMode(SquadMode.Carried,carrier,offset);
        Cabin.Pose(other,a);
        Transport.UpdateMasses();
        mixed=Transport.Carried(a).Length==2;
        if(!mixed)throw new Exception("Expected two original airborne squads");
    }
    void Frame()
    {
        if(!mixed){Seed();return;}
        retained&=other&&other.Vehicle&&!other.Vehicle.disabled&&other.Vehicle.NetId==net&&
            other.Mode==SquadMode.Carried&&other.CarrierId==carrier&&other.SeatOffset==offset&&
            other.AliveCount==size&&VcsDeployment.PassengerOwner(other,holder)&&SquadOwnership.CanCommand(other,holder);
        if(!retained)throw new Exception("A non-patient team lost its seat, membership or owner");
        if(!patients||!a||a.disabled)throw new Exception("Lost the medical flight");
        releasing|=patients.Mode==SquadMode.Deploying;
        ground|=releasing&&patients.Mode==SquadMode.Ground;
        if(!ground||VcsMedicalEvac.Assigned(a))return;
        if(VcsAirPolicy.Trip(a,out var current,out _,out _)&&current==plan)return;
        // Longer than the pilot's .75 s retry cadence. Native clearance
        // must conclude this plan while the unrelated passengers stay put.
        if(clear<=0)clear=Time.time;
        finished=Time.time-clear>2.5f&&Transport.Carried(a).Contains(other);
    }
}
