using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Two private peers and two parked, player-owned helicopters. The only
// scripted casualty is a rifleman. No changing balances, AI or vehicles.
[BepInPlugin("leo.vcs.medpurchase","BattleSpace private MEDEVAC purchase check","1.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class MedPurchaseProbe:BaseUnityPlugin
{
    static MedPurchaseProbe self;
    ConfigEntry<int> step;
    Harmony hooks;
    Player user,customer;
    Aircraft parked,lift;
    Squad team,patients;
    Member wounded;
    MedicalOffer offer;
    int action,leader,healthy,errors,quotes;
    float stable,original,hostFunds,price,travel;
    uint carrier,lease,repeat;
    GlobalPosition start;
    bool ready,host,privateQuote=true,crew=true,tracked,dispatched,departed,rejected,paidOnce,success;
    bool separated=true,boarded,returning,delivered,healed;
    string reason="",prior="";
    VcsMedicalEvac.Stage phase;
    bool Own=>team&&VcsLink.Local==team&&VcsLink.Index==leader;
    bool Assigned=>team&&VcsLink.Assignment(team)!=0;
    float Debit=>customer?original-customer.Allocation:0;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"1 possess, 2 injury, 3 request, 4 pilot declines, 5 buy, 6 replay");
        hooks=new Harmony("leo.vcs.medpurchase");
        hooks.Patch(AccessTools.Method(typeof(MapOrderReceipt),"Deliver"),postfix:new HarmonyMethod(typeof(MedPurchaseProbe),nameof(Receipt)));
        // Avoid transmitting every mod mount label in the framework sample.
        // This touches diagnostics only, never the game or weapon manager.
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(MedPurchaseProbe),nameof(CountOnly)));
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Receipt(MapOrderReceipt.Result __0)
    {
        if(!self||self.host||self.repeat==0||self.repeat!=__0.Id)return;
        self.rejected=__0.Accepted==0&&__0.Text!=null&&__0.Text.Contains("quote expired");
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"own",Own},{"assigned",Assigned},{"step",action},
        {"follow",team&&VcsFollow.Active(team)},
        {"injury",wounded!=null&&VcsMedical.Down(wounded)},{"offered",VcsTransport.PilotOffer},
        {"quote",offer!=null&&offer.Price>0&&offer.Seats>=1&&offer.Field.Length>0},
        {"choices",quotes},{"price",price},{"name",offer?.Name??""},{"private",privateQuote},
        {"free",customer&&Math.Abs(Debit)<.01f&&!lift},{"amount",Debit},{"paid",paidOnce},
        {"rejected",rejected},{"single",paidOnce&&Math.Abs(Debit-price)<.01f},{"crew",crew},
        {"tracked",tracked},{"ai",dispatched},{"carrier",carrier},{"flight",phase.ToString()},
        {"airborne",departed},{"travel",travel},{"boarded",boarded},{"returning",returning},
        {"delivered",delivered},{"healed",healed},{"separate",separated},{"reward",success},
        {"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(!self||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void StartTrial()
    {
        if(!GameManager.GetLocalPlayer<Player>(out user)||!user?.Aircraft||!user.Aircraft.IsLanded()||
           user.Aircraft.rb.linearVelocity.sqrMagnitude>4f){stable=0;return;}
        if(stable==0)stable=Time.unscaledTime;
        if(Time.unscaledTime-stable<1.6f)return;
        team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&x.Spec.Key=="RIFLE_SQUAD"&&
            x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,user)&&VcsRules.Leader(x)>=0);
        if(!team)return;
        host=team.Server;parked=user.Aircraft;leader=VcsRules.Leader(team);healthy=team.AliveCount-1;
        wounded=team.Members.First(m=>m.RuntimeIndex!=leader&&m.Role==Role.Rifle&&VcsRules.Eligible(team,m.RuntimeIndex));
        if(host){NavigationPolicy.Hold(team);hostFunds=user.Allocation;}
        ready=true;
    }
    void Buy()
    {
        if(host||!Own||offer==null)throw new Exception("No personal MEDEVAC offer");
        // Exercise the real compact Q rows and their click handlers without
        // claiming a headless client rendered the menu or captured a pointer.
        var type=typeof(VcsCommand);
        var items=(List<VcsCommand.Item>)AccessTools.Field(type,"items").GetValue(null);
        items.Clear();
        AccessTools.Method(type,"Capture").Invoke(null,new object[]{user});
        AccessTools.Method(type,"MedicalFlight").Invoke(null,null);
        var item=items.Single(x=>x.Label.StartsWith("Buy ",StringComparison.Ordinal));
        if(item.Run==null||!item.Key.StartsWith("$")||!item.Help.Contains(offer.Field))
            throw new Exception("Incomplete or disabled purchase control");
        item.Run();items.Clear();
    }
    void Frame()
    {
        if(!ready){StartTrial();return;}
        if(Assigned&&!customer)
        {
            customer=host?VcsLink.Controller(team):user;
            if(customer){original=customer.Allocation;lease=VcsLink.Assignment(team);}
        }
        if(action!=step.Value)
        {
            action=step.Value;
            switch(action)
            {
                case 1:VcsLink.Take(team,leader);break;
                case 2:
                    if(!host||!customer||customer==user)throw new Exception("No remote soldier");
                    wounded.Part.TakeDamage(0,0,0,0,wounded.Part.hitPoints+1,PersistentID.None);break;
                case 3:VcsTactical.FromMenu(team,TacticalTask.Evacuate);break;
                case 4:VcsTransport.PilotReply(false);break;
                case 5:Buy();break;
                case 6:
                    // Spend the same quote again with a fresh request ID so
                    // this tests the host ledger, not the receipt cache.
                    AccessTools.Method(typeof(VcsTactical),"SendPacket").Invoke(null,new object[]{team,TacticalTask.BuyEvac,offer.Id});
                    repeat=(uint)AccessTools.Field(typeof(VcsTactical),"pending").GetValue(null);
                    if(repeat==0)throw new Exception("No repeated purchase sent");
                    break;
            }
        }
        if(host)
        {
            privateQuote&=VcsMedicalEvac.SelectedOffer(team,out _,out _)==null;
            VcsMedicalEvac.Status(team,out byte value,out carrier);phase=(VcsMedicalEvac.Stage)value;
        }
        else
        {
            var report=VcsSquadTactics.Find(team);
            phase=(VcsMedicalEvac.Stage)(report?.Evac??0);carrier=report?.AircraftId??0u;
            if(offer==null)
            {
                offer=VcsMedicalEvac.SelectedOffer(team,out _,out quotes);
                if(offer!=null)price=offer.Price;
            }
        }
        crew&=user&&parked&&user.Aircraft==parked&&parked.Player==user&&!parked.disabled&&
            (!host||Mathf.Abs(hostFunds-user.Allocation)<.01f);
        if(lease!=0)separated&=team.Mode==SquadMode.Ground&&VcsLink.Assignment(team)==lease&&
            (host?VcsLink.Controller(team)==customer:Own);
        if(!lift&&(host?action>=4:action>=5)&&carrier!=0&&phase==VcsMedicalEvac.Stage.Inbound&&
           new PersistentID{Id=carrier}.TryGetUnit(out var unit)&&unit is Aircraft a&&a&&!a.Player&&
           a!=parked&&a.NetworkHQ==team.Vehicle.NetworkHQ)
        {
            lift=a;start=a.GlobalPosition();
            if(host)price=a.definition.value;
        }
        if(lift)
        {
            crew&=!lift.Player;
            if(phase==VcsMedicalEvac.Stage.Inbound&&VcsMedicalEvac.Mark(team,out var mark)&&
               (mark-team.transform.position.ToGlobalPosition()).sqrMagnitude<2500)
            {
                tracked=true;
                if(host&&VcsMedicalEvac.Assigned(lift)&&VcsAirPolicy.Trip(lift,out var route,out _,out _)&&
                   (route.Site-mark).sqrMagnitude<1)dispatched=true;
            }
            if(phase==VcsMedicalEvac.Stage.Inbound)
            {
                travel=Mathf.Max(travel,ParaFlight.Horizontal(lift.GlobalPosition()-start).magnitude);
                departed|=!lift.IsLanded()&&lift.radarAlt>3f&&travel>15f;
            }
            paidOnce|=customer&&price>0&&Mathf.Abs(Debit-price)<.01f;
        }
        if(lift&&!patients&&phase!=VcsMedicalEvac.Stage.Inbound)
            patients=Squad.Live.FirstOrDefault(x=>x&&x!=team&&x.Initialized&&x.SpecIndex==team.SpecIndex&&
                x.CarrierId==lift.persistentID.Id&&(x.Mode==SquadMode.Boarding||x.Mode==SquadMode.Carried));
        if(patients)
        {
            var patient=patients.Members[wounded.RuntimeIndex];
            bool exact=team.AliveCount==healthy&&patients.AliveCount==1&&patient.Part&&patient.Part.hitPoints>0&&
                VcsMedicalEvac.Absence(wounded)=="EVAC";
            boarded|=exact&&patients.Mode==SquadMode.Carried&&patients.CarrierId==lift.persistentID.Id;
            returning|=boarded&&phase==VcsMedicalEvac.Stage.Returning;
            delivered|=returning&&phase==VcsMedicalEvac.Stage.Complete;
            healed|=delivered&&exact&&patients.Mode==SquadMode.Ground&&patient.Part.hitPoints>=99f;
            success|=healed&&paidOnce&&price-Debit>.01f&&price-Debit<=VcsMedicalEvac.RescueValue+.01f;
        }
        string state=phase+" / "+(lift?"AI":"-")+" / "+(patients?patients.Mode.ToString():"none");
        if(state==prior)return;
        prior=state;Logger.LogInfo("Private purchase "+state+" / price "+price+" / debit "+Debit);
    }
}
