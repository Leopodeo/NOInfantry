using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private solo fixture. Claim one authored squad through the normal take
// request. After that, only observe. Every menu action is a framework tap.
[BepInPlugin("leo.vcs.missioncheck","BattleSpace mission tracker QA","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    bool enabledProbe,requested,owned,quoted,review,painted,detail,returnedToList,kept,back,finished;
    float stable,price,balance,spent;
    uint lease,ticket,net;
    int errors,stage;
    Squad squad;
    Player user;
    string last="",failure="",status="",vehicle="",reading="";
    static T Command<T>(string name)=>(T)AccessTools.Field(typeof(VcsCommand),name).GetValue(null);
    static T Transport<T>(string name)=>(T)AccessTools.Field(typeof(VcsTransport),name).GetValue(null);
    static T Member<T>(object source,string name)=>(T)AccessTools.Field(source.GetType(),name).GetValue(source);
    static void Check(bool valid,string reason){if(!valid)throw new InvalidOperationException(reason);}
    void Awake()
    {
        enabledProbe=Environment.GetCommandLineArgs().Contains("-agentic")&&!Application.isBatchMode;
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>
    {
        {"stage",stage},{"claimed",owned},{"quoted",quoted},{"review",review},{"painted",painted},
        {"ticket",ticket},{"vehicle",vehicle},{"net",net},{"status",status},{"readout",reading},
        {"spent",spent},{"quotedPrice",price},{"detail",detail},{"kept",kept},{"finished",finished},
        {"errors",errors},{"last",last},{"failure",failure}
    };
    void LateUpdate()
    {
        if(!enabledProbe||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try { Frame(); }
        catch(Exception ex){errors++;failure=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    void Advance(int n,string label)
    {
        stage=n;last=label;
        Logger.LogInfo("Tracker "+n+"   "+label);
    }
    void Frame()
    {
        if(!requested)
        {
            if(!GameManager.GetLocalPlayer<Player>(out user)||!user||!user.HQ||!user.Aircraft||
                !user.Aircraft.rb||!user.Aircraft.IsLanded()||user.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return;
            if(!squad)
            {
                squad=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&SquadOwnership.CanCommand(x,user)&&
                    x.Spec.Key=="RIFLE_SQUAD"&&x.Mode==SquadMode.Ground&&VcsRules.Leader(x)>=0&&
                    (x.transform.position.ToGlobalPosition()-new GlobalPosition(27899,139,-19320)).sqrMagnitude<100f);
                if(!squad)return;
                NavigationPolicy.Hold(squad);
                stable=Time.time;
            }
            if(Time.time-stable<1.6f)return;
            Check(Screen.width==1600&&Screen.height==900,"Run Tracker with -Resolution 1600x900");
            Check(VcsTransport.ReturnCount==0,"Mission should start without prior purchases");
            requested=true;
            VcsLink.Take(squad,VcsRules.Leader(squad));
            return;
        }
        if(!owned)
        {
            if(VcsLink.Pending||VcsLink.Local!=squad||VcsLink.Index!=VcsRules.Leader(squad)||
                DynamicMap.mapMaximized||VcsView.InMenu||Time.timeScale<=0)return;
            lease=VcsLink.Assignment(squad);
            if(lease==0)return;
            owned=true;Advance(1,"Ground leader");return;
        }
        Check(squad&&VcsLink.Local==squad&&VcsLink.Assignment(squad)==lease,"Lost the original squad assignment");
        if(stage<=4)
        {
            if(VcsTransport.Menu)
            {
                string page=Transport<object>("page").ToString();
                if(stage==1&&page=="Home"&&Transport<uint>("pending")==0&&Transport<uint>("quote")!=0&&
                    Time.unscaledTime>=Transport<float>("actionAt"))
                {Advance(2,"Host catalogue");return;}
                if(stage==2&&page=="Purchase")
                {
                    var offer=Transport<IList>("choices")[Transport<int>("item")];
                    Check(Member<bool>(offer,"Buy")&&!Member<bool>(offer,"Air"),"Ground package required");
                    price=Member<float>(offer,"Cost");
                    Check(price>0&&user.Allocation>=price,"No affordable ground package");
                    vehicle=Member<string>(offer,"Name");quoted=true;Advance(3,vehicle);return;
                }
                if(stage==3&&page=="Review"&&Time.unscaledTime>=Transport<float>("actionAt"))
                {balance=user.Allocation;review=true;Advance(4,"Purchase confirmation");}
                return;
            }
            if(stage<4)return;
        }
        var card=Transport<object>("card");
        if(card==null)
        {
            Check(stage==4&&ticket==0,"Original pickup closed or changed during review");
            return;
        }
        uint id=Member<uint>(card,"Id");
        if(ticket==0)ticket=id;
        Check(id==ticket&&id!=0&&!Member<bool>(card,"Crew")&&Member<string>(card,"Name")==vehicle,
            "The original passenger ticket was replaced");
        var sale=VcsTransport.PaidEntry(ticket);
        if(stage==4&&sale==null)return;
        Check(sale!=null&&!sale.Inbound&&VcsTransport.ReturnCount==1&&sale.Net!=0,"Expected one paid pickup and no recall");
        if(net==0)net=sale.Net;
        Check(net==sale.Net&&net==Member<uint>(card,"Net")&&
            new PersistentID{Id=Member<uint>(card,"UnitId")}.TryGetUnit(out var unit)&&unit is GroundVehicle&&
            unit&&unit.NetId==net&&!unit.disabled,"Ticket and physical ground vehicle must agree");
        spent=balance-user.Allocation;
        Check(Mathf.Abs(spent-price)<.002f,"Expected exactly one quoted debit and no refund");
        if(stage==4)
        {
            var row=MissionStrip.Find("ride");
            int drawn=(int)AccessTools.Field(typeof(MissionStrip),"rideDrawn").GetValue(null);
            if(drawn<0||Time.frameCount-drawn>2||!MissionStrip.Live(row)||row.ticket!=ticket||row.deskOnly||
                !row.detail.Contains("km/h")||string.IsNullOrEmpty(row.status)||VcsCommand.Open)return;
            reading=row.detail;status=row.status;painted=true;
            Advance(5,status+"   "+vehicle+"   "+reading);return;
        }
        if(!VcsCommand.Open)
        {
            if(stage==13&&back&&kept&&returnedToList&&!VcsCommand.Busy&&!VcsTransport.Menu)
            {finished=true;Advance(14,"Same lease, same paid carrier, no return requested");}
            return;
        }
        var groups=Command<List<VcsCommand.Item>>("groups");
        var items=Command<List<VcsCommand.Item>>("items");
        var sheet=Command<VcsCommand.Sheet>("sheet");
        int section=Command<int>("section");
        bool expanded=Command<bool>("expanded");
        bool Entry(int i,string name)=>i<items.Count&&items[i].Label==name&&items[i].Run!=null;
        bool missions=sheet==VcsCommand.Sheet.Actions&&groups.Count==7&&groups[6].Label=="Missions";
        bool list=missions&&expanded&&section==6&&Entry(0,"Transport")&&Entry(1,"Purchased transports");
        bool fleet=sheet==VcsCommand.Sheet.Returns&&expanded&&groups.Count==1&&groups[0].Label=="Transport fleet";
        bool paid=fleet&&Entry(0,sale.Name+"  #"+ticket)&&Entry(1,"Back to orders");
        if(stage==5&&missions)Advance(6,"Q exposes Missions");
        else if(stage==6&&list)Advance(7,"Active transport and fleet links");
        else if(stage==7&&missions&&expanded&&section==6&&Entry(0,"Back to missions")&&
            Command<MissionStrip.Row>("focusedMission")?.ticket==ticket&&items.Any(x=>x.Label=="Transport status"&&x.Run!=null))
        {detail=true;Advance(8,"Selected dispatch matches the receipt");}
        else if(stage==8&&list){returnedToList=true;Advance(9,"Back to missions");}
        else if(stage==9&&paid)Advance(10,"Purchased transports");
        else if(stage==10&&fleet&&Command<uint>("returnChoice")==ticket&&Entry(1,"Confirm return")&&
            items[1].Key==sale.Price&&Entry(2,"Keep in service"))Advance(11,"Confirm return for "+sale.Price);
        else if(stage==11&&paid&&Command<uint>("returnChoice")==0)
        {kept=true;Advance(12,"Keep in service");}
        else if(stage==12&&missions){back=true;Advance(13,"Back to orders");}
    }
}
