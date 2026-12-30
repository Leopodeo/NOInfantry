using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private NO Agentic fixture. Use a genuine flight and real native delivery.
// Re-submit stale callbacks only after completion, without changing the live
// flight, original assignment, live account, crew ownership or aircraft state.
[BepInPlugin("leo.vcs.evacproof","VCS rescue identity and replay check","1.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    sealed class Slot
    {
        internal Member Soldier;
        internal readonly Role Job;
        internal object Body,Primary,Secondary;
        internal int Rounds,Frag,Smoke;
        internal float Health;
        internal Slot(Member m)
        {
            Soldier=m;Job=m.Role;Body=m.Part;Primary=m.Weapon;Secondary=m.Secondary;
            Health=m.Part.hitPoints;Rounds=Ammo(m);
            Frag=VcsGrenades.Count(m,6);Smoke=VcsGrenades.Count(m,7);
        }
        static int Ammo(Member m)=>m.Weapon is Gun g?SquadSupply.GunAmmo(g):m.Weapon?m.Weapon.ammo:0;
        internal bool Kit(Member m)=>m.Role==Job&&Rounds==Ammo(m)&&
            Frag==VcsGrenades.Count(m,6)&&Smoke==VcsGrenades.Count(m,7);
        internal bool Unchanged(Member m)=>ReferenceEquals(m,Soldier)&&ReferenceEquals(Body,m.Part)&&
            ReferenceEquals(Primary,m.Weapon)&&ReferenceEquals(Secondary,m.Secondary)&&m.Part&&!m.Model.Dead&&
            Mathf.Approximately(m.Part.hitPoints,Health)&&Kit(m);
    }
    static VcsPeerTest self;
    Harmony hooks;
    ConfigEntry<int> step;
    Player player;
    Aircraft parked;
    Squad team,patients;
    Slot[] slots;
    Rearmer supply;
    uint token,id,carrier;
    ulong owner;
    int leader,patient,errors,orders,boards,handoffs,heals,awards;
    float stable,credited,deliveryAt,next;
    bool ready,requested,blocked,boarded,landed,returning,complete,replayed,confirmed;
    bool conserved=true,retained=true,stock=true,early,foreign;
    int protectedStages;
    bool claimDenied,claimReopened;
    object original,delivered;
    string reason="";
    VcsMedicalEvac.Stage phase;

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"1 wound one supplier and request actual AI evacuation");
        hooks=new Harmony("leo.vcs.evacproof");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsMedicalEvac),"Board"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Board)));
        hooks.Patch(AccessTools.Method(typeof(VcsMedicalEvac),"Deliver"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Deliver)));
        hooks.Patch(AccessTools.Method(typeof(VcsMedical),"Recovered"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Heal)));
        hooks.Patch(AccessTools.Method(typeof(FactionHQ),"RewardPlayer"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Before)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Reward)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Board(object __0,bool __result)
    {
        if(!self||!__result)return;
        self.original=__0;self.boards++;
    }
    static void Deliver(object __0,int __result)
    {
        if(!self||__result==0)return;
        self.delivered=__0;self.handoffs+=__result;
    }
    static void Heal(Squad __0)
    {
        if(!self||!__0||__0!=self.patients)return;
        self.heals++;
    }
    static void Before(Player __0,out float __state)=>__state=__0?__0.Allocation:0;
    static void Reward(Player __0,Unit __1,float __2,FactionHQ.RewardType __4,float __state)
    {
        if(!self||!self.requested||!__0||__1||__4!=FactionHQ.RewardType.None||
            !Mathf.Approximately(__2,VcsMedicalEvac.RescueValue))return;
        self.awards++;
        self.foreign|=__0!=self.player;
        self.credited+=__0.Allocation-__state;
        self.early|=!self.returning||!self.patients||self.patients.Mode!=SquadMode.Ground||
            self.patients.Members[self.patient].Part.hitPoints<99;
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"asked",requested},{"orders",orders},{"blocked",blocked},{"boarded",boarded},
        {"returning",returning},{"landed",landed},{"complete",complete},{"conserved",conserved},
        {"retained",retained},{"stock",stock},{"early",early},{"foreign",foreign},{"boards",boards},
        {"handoffs",handoffs},{"heals",heals},{"awards",awards},{"credited",credited},{"replayed",replayed},
        {"protectedStages",protectedStages},{"claimDenied",claimDenied},{"claimReopened",claimReopened},
        {"confirmed",confirmed},{"phase",phase.ToString()},{"errors",errors},{"reason",reason}
    };
    void LateUpdate()
    {
        if(!self||errors>0||confirmed||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            Frame();
            if(requested)VcsEquipmentProbe.Observe(team,patients,patient,leader,carrier,complete);
        }
        catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void StartTrial()
    {
        if(!GameManager.GetLocalPlayer<Player>(out player)||!player?.Aircraft||
           !player.Aircraft.IsLanded()||player.Aircraft.rb.velocity.sqrMagnitude>.8f)
        {stable=0;return;}
        if(stable==0)stable=Time.time;
        if(Time.time-stable<1.6f)return;
        if(!team)
        {
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Spec.Key=="PARA_SUPPLY"&&
                x.Mode==SquadMode.Ground&&(x.transform.position-player.Aircraft.transform.position).sqrMagnitude<10000f&&
                SquadOwnership.CanCommand(x,player)&&VcsRules.Leader(x)>=0);
            if(!team)return;
            parked=player.Aircraft;leader=VcsRules.Leader(team);
            NavigationPolicy.Hold(team);
        }
        if(!VcsLink.Local&&Time.time>=next&&VcsLink.CanEnter(player))
        {
            VcsLink.Take(team,leader);
            next=Time.time+.45f;
        }
        if(team!=VcsLink.Local||VcsLink.Index!=leader||VcsMotor.Driver(team.Members[leader])==null)return;
        patient=team.Members.First(m=>m.RuntimeIndex!=leader&&m.Role==Role.Rifle&&VcsRules.Eligible(team,m.RuntimeIndex)).RuntimeIndex;
        token=VcsLink.Assignment(team);owner=team.CommandOwner;id=team.Vehicle.persistentID.Id;
        if(!team.TryGetComponent(out supply)||supply.Capacity<137)throw new Exception("No usable supply station");
        supply.Capacity=137;
        slots=team.Members.Select(m=>new Slot(m)).ToArray();
        ready=true;
    }
    void Frame()
    {
        if(!ready){StartTrial();return;}
        if(!requested)
        {
            if(step.Value!=1)return;
            var m=team.Members[patient];
            m.Part.TakeDamage(0,0,0,0,m.Part.hitPoints+1,PersistentID.None);
            if(!VcsMedical.Down(m))throw new Exception("Expected a serious injury");
            requested=true;
            AccessTools.Method(typeof(VcsTactical),"Send").Invoke(null,new object[]{team,TacticalTask.Evacuate});
            orders++;
        }
        VcsMedicalEvac.Status(team,out byte value,out uint assigned);
        phase=(VcsMedicalEvac.Stage)value;
        if(phase==VcsMedicalEvac.Stage.Aborted)throw new Exception("Flight aborted");
        if(!blocked&&phase==VcsMedicalEvac.Stage.Inbound&&assigned!=0)
        {
            carrier=assigned;
            if(!VcsMedicalEvac.Mark(team,out var site))throw new Exception("Missing original pickup");
            VcsMedicalEvac.Order(player,team,false,out bool accepted);
            orders++;
            VcsMedicalEvac.Status(team,out byte still,out uint after);
            blocked=!accepted&&after==carrier&&still==value&&VcsMedicalEvac.Mark(team,out var check)&&
                (site-check).sqrMagnitude<.01f;
            if(!blocked)throw new Exception("Duplicate request changed the flight");
        }
        if(!patients&&original!=null)patients=(Squad)AccessTools.Field(original.GetType(),"Lift").GetValue(original);
        if(patients)
        {
            var casualty=patients.Members[patient];
            boarded|=patients.Mode==SquadMode.Boarding&&patients.CarrierId==carrier;
            returning|=patients.Mode==SquadMode.Carried&&patients.CarrierId==carrier&&phase==VcsMedicalEvac.Stage.Returning;
            landed|=returning&&patients.Mode==SquadMode.Deploying;
            int leg=patients.Mode==SquadMode.Boarding?1:patients.Mode==SquadMode.Carried?2:
                patients.Mode==SquadMode.Deploying?4:0;
            if(leg!=0)
            {
                if(VcsTransport.PassengerAllowed(player,patients))
                    throw new Exception("New patient claim permitted during "+patients.Mode);
                protectedStages|=leg;
            }
            if(returning&&!claimDenied)
            {
                if(!VcsRules.Eligible(patients,patient))throw new Exception("Not an otherwise eligible passenger");
                VcsLink.Take(patients,patient);
                claimDenied=VcsLink.Assignment(patients)==0&&VcsLink.Local==team&&VcsLink.Assignment(team)==token;
                if(!claimDenied)throw new Exception("An AI medical passenger was taken over");
            }
            conserved&=patients!=team&&patients.AliveCount==1&&team.AliveCount==slots.Length-1&&
                casualty.Part&&casualty.Part.hitPoints>0&&team.Members[patient].Part.hitPoints<=0&&
                VcsMedicalEvac.Transferred(team.Members[patient])&&VcsMedicalEvac.Absence(team.Members[patient])=="EVAC";
            // During boarding nothing has had a chance to rearm the transferred kit.
            if(patients.Mode==SquadMode.Boarding)conserved&=slots[patient].Kit(casualty);
            stock&=patients.TryGetComponent<Rearmer>(out var stores)&&stores.Capacity==0&&!stores.AvailableForMission;
            if(phase==VcsMedicalEvac.Stage.Complete&&!complete)
            {
                if(!ReferenceEquals(delivered,original)||!landed||patients.Mode!=SquadMode.Ground||
                   casualty.Part.hitPoints<99||!VcsRules.Eligible(patients,patient))throw new Exception("Invalid handover");
                claimReopened=VcsTransport.PassengerAllowed(player,patients)&&!VcsMedicalEvac.Assigned(patients);
                if(!claimReopened)throw new Exception("A recovered patient is still reserved");
                complete=true;deliveryAt=Time.time;Replay();
            }
        }
        retained&=parked&&player.Aircraft==parked&&team.Vehicle.persistentID.Id==id&&team.CommandOwner==owner&&
            VcsLink.Local==team&&VcsLink.Index==leader&&VcsLink.Assignment(team)==token&&team.Mode==SquadMode.Ground;
        stock&=supply&&supply.Capacity>0&&supply.Capacity<=137;
        for(int i=0;i<slots.Length;i++)
            if(i!=patient&&!slots[i].Unchanged(team.Members[i]))
                throw new Exception("Healthy member "+i+" or their kit changed");
        if(complete&&Time.time-deliveryAt>2.5f)
        {
            confirmed=replayed&&blocked&&boards==1&&handoffs==1&&heals==1&&awards==1&&
                protectedStages==7&&claimDenied&&claimReopened&&
                !early&&!foreign&&retained&&conserved&&stock&&Mathf.Abs(credited-.4f)<.011f;
            if(!confirmed)throw new Exception("Conservation or payment check failed");
        }
    }
    void Replay()
    {
        // Replay the real completed callbacks, then a stale copy without
        // the delivered flag. Neither owns the now released reservation.
        var replay=AccessTools.Method(typeof(VcsMedicalEvac),"Deliver");
        var board=AccessTools.Method(typeof(VcsMedicalEvac),"Board");
        float before=player.Allocation;
        var copy=AccessTools.Method(typeof(object),"MemberwiseClone").Invoke(delivered,null);
        var type=copy.GetType();
        AccessTools.Field(type,"Delivered").SetValue(copy,false);
        AccessTools.Field(type,"Phase").SetValue(copy,VcsMedicalEvac.Stage.Returning);
        if((bool)board.Invoke(null,new[]{original})||(int)replay.Invoke(null,new[]{delivered})!=0||
           (int)replay.Invoke(null,new[]{copy})!=0||!Mathf.Approximately(player.Allocation,before))
            throw new Exception("A stale callback reopened a completed rescue");
        replayed=true;
    }
}
