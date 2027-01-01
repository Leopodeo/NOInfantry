using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin(Guid,"BattleSpace squad care peers","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.care";
    bool dmr,engraved;int lines;static VcsPeerTest self;
    bool host,ready,dead,care,back,symbol,requested,individual,confirmed;
    ConfigEntry<int> step;
    Squad team,provider;
    Rearmer stock;
    int action;
    string note="boot";
    float torso;
    Harmony hooks;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Scenario action.");
        hooks=new Harmony(Guid);
        self=this;
        hooks.Patch(AccessTools.Method(typeof(VcsRangeScale),"Layout"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Ladder)));
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();if(self==this)self=null;}
    static void Ladder(int __0,int __result)
    {
        if(!self||!self.dmr||__0<25||__result<1||!VcsRifleGlass.Active||!VcsKit.Zoomed)return;
        self.lines=__result;
        self.engraved=VcsRangeScale.Ticks[__result-1].Label=="2500 m";
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        foreach(var row in rows)row.Remove("mounts");
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"controlled",team&&(host?VcsLink.Active(team,0):VcsLink.Local==team&&VcsLink.Index==0&&!VcsLink.Pending)},{"note",note},{"ready",ready},{"symbol",symbol},{"dead",dead},{"care",care},{"back",back},
        {"dmr",dmr},{"engraved",engraved},{"lines",lines},{"individual",individual},{"confirmed",confirmed},{"action",action},{"torso",torso},{"supply",stock?stock.Capacity:-1f}
    };
    void Check(bool state,string text){if(!state)throw new InvalidOperationException(text);}
    void LateUpdate()
    {
        if(step==null||individual&&host||action<0||!MissionManager.IsRunning)return;
        try{Run();}catch(Exception e){action=-1;note=e.ToString();Logger.LogError(e);}
    }
    void Run()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.Aircraft||!p.HQ)return;
        host=NetworkManagerNuclearOption.i.Server.Active;
        if(!ready)
        {
            note="units";
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="STANDARD_SQUAD"&&x.Vehicle.NetworkHQ==p.HQ);
            provider=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="SUPPLY_TEAM");
            if(!team||!provider||!p.Aircraft.IsLanded())return;
            stock=provider.GetComponent<Rearmer>();
            if(!stock)return;
            note="icon "+p.Aircraft.definition.jsonKey;
            symbol=MapSymbols.Lookup(p.Aircraft,true,out var bounds)&&bounds.width>0&&
                Mathf.Abs(Mathf.DeltaAngle(47,MapSymbols.Heading(p.Aircraft,false,p.Aircraft.transform.eulerAngles.y-47)))<.02f&&
                MapSymbols.Heading(p.Aircraft,true,0)==0;
            if(!symbol)return;
            if(host)
            {
                NavigationPolicy.Hold(team);NavigationPolicy.Hold(provider);
                stock.SetCapacity(0);
                var e=new VcsDeployment.Item{Team=(byte)team.SpecIndex,Chutes=true};
                Check(e.Valid(),"kit validity");
                var b=(byte[])AccessTools.Method(typeof(VcsDeployment),"Packet").Invoke(null,new object[]{1u,(ushort)0,true,new List<VcsDeployment.Item>{e}});
                Check(b[12]==2,"kit bit");
                var rifle=(Gun)team.Members.First(x=>x.Role==Role.Sniper).Weapon;
                int n=(int)AccessTools.Method(typeof(VcsRangeScale),"Build").Invoke(null,new object[]{Camera.main,rifle,Vector3.zero,Vector3.forward,Vector3.zero,false});
                Check(n>=25&&VcsRangeScale.Marks[24].Metres==2500,"range "+n);
                int ticks=VcsRangeScale.Layout(25,2400,220,140,300);
                Check(ticks>0&&VcsRangeScale.Ticks[ticks-1].Label=="2500 m","last visible mark "+ticks);
                ParachuteKit.Equip(team);
            }
            else if(!team.OptionalParachutes)return;
            ready=true;note="waiting";
        }
        if(host&&step.Value==6)
        {
            var marksman=team.Members.First(x=>x.Role==Role.Sniper);
            if(!requested){requested=true;VcsLink.Take(team,marksman.RuntimeIndex);return;}
            dmr=VcsLink.Local==team&&VcsLink.Index==marksman.RuntimeIndex&&VcsView.Active&&
                marksman.Weapon.info.shortName=="7.62 DMR";
            return;
        }
        var a=team.Members[0];var b2=team.Members[1];
        if(!host&&back&&requested&&VcsFeedback.Last==VcsFeedback.Kill&&Time.time-VcsFeedback.HitAt<1.4f)confirmed=true;
        if(host&&back&&step.Value==5&&action<5)
        {
            var enemy=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle.NetworkHQ&&x.Vehicle.NetworkHQ!=p.HQ&&
                x.Spec.Key=="STANDARD_SQUAD"&&x.AliveCount>1);
            if(!enemy){note="waiting for opposing squad";return;}
            var shooter=VcsLink.Controller(team);
            Check(shooter&&shooter!=p,"remote shooter");
            var victim=enemy.Members.First(x=>!x.Model.Dead&&x.Hitbox.enabled);
            var col=victim.Hitbox;
            var point=col.transform.TransformPoint(col.center+Vector3.up*(col.height*.5f-.16f));
            var dir=col.transform.forward;
            Physics.SyncTransforms();
            // The probe supplies attribution only. Real part damage, health and
            // the BattleSpace confirmation channel run on the game server.
            var field=AccessTools.Field(typeof(VcsCredit),"current");
            var prior=field.GetValue(null);
            var shot=Activator.CreateInstance(field.FieldType,true);
            AccessTools.Field(field.FieldType,"Source").SetValue(shot,team.Vehicle.persistentID);
            AccessTools.Field(field.FieldType,"Player").SetValue(shot,shooter);
            try
            {
                field.SetValue(null,shot);
                DamageEffects.ArmorPenetrate(point-dir*.6f,dir*830f,830f,18f,0,team.Vehicle.persistentID);
            }
            finally{field.SetValue(null,prior);}
            Check(victim.Model.Dead&&enemy.AliveCount>0&&VcsFeedback.Last!=VcsFeedback.Kill,"individual hit "+victim.Part.hitPoints);
            action=5;individual=true;
        }
        if(host&&action<step.Value&&step.Value<5)
        {
            action=step.Value;
            if(action==1)
            {
                Physics.SyncTransforms();
                void Hit(Member m,float rise)
                {
                    var c=m.Hitbox;
                    var pt=c.transform.TransformPoint(c.center+Vector3.up*rise);
                    var dir=c.transform.forward;
                    DamageEffects.ArmorPenetrate(pt-dir*.6f,dir*830f,830f,18f,0,provider.Vehicle.persistentID);
                }
                Hit(b2,0);torso=b2.Part.hitPoints;
                Check(torso>0&&torso<50,"torso "+torso);
                b2.Part.hitPoints=50;
                Hit(a,a.Hitbox.height*.5f-.16f);
                Check(a.Model.Dead&&!VcsMedical.Down(a),"head "+a.Part.hitPoints);
                SquadNet.Dirty=true;
            }
            if(action==2)
            {
                stock.SetCapacity(5);
                Check(SupplyCare.Service(team,stock)&&stock.Capacity==0&&a.Model.Dead,"healing debit");
            }
            if(action==3)
            {
                stock.SetCapacity(999);
                Check(!SupplyCare.Service(team,stock)&&stock.Capacity==999&&a.Model.Dead,"insufficient funds");
                stock.SetCapacity(1000);
                Check(SupplyCare.Service(team,stock)&&stock.Capacity==0&&!SupplyCare.Service(team,stock),"replacement debit");
            }
        }
        if(a.Model.Dead&&a.Part.hitPoints==0&&!a.Hitbox.enabled&&Mathf.Abs(b2.Part.hitPoints-50)<.05f)dead=true;
        if(dead&&a.Model.Dead&&b2.Part.hitPoints>=99.99f)care=true;
        // Clients keep replica guns asleep. Verify the controller by actually
        // acquiring this returned slot and checking the server lease.
        if(!back)back=care&&!a.Model.Fallen&&a.Model.LOD&&a.Model.LOD.lodCount>0&&!a.Model.Dead&&a.Part.hitPoints==100&&a.Hitbox.enabled&&a.Turret&&a.Weapon&&
            !F.Get<bool>(a.Turret,"disabled")&&(host?a.Weapon.enabled:a.Weapon.enabled==b2.Weapon.enabled)&&team.AliveCount==team.Members.Length;
        if(!host&&back&&!requested&&step.Value==4){requested=true;VcsLink.Take(team,0);}
        note="HP "+a.Part.hitPoints+" / "+b2.Part.hitPoints+" crew "+team.AliveCount+" service "+stock.Capacity+" collider "+a.Hitbox.enabled+" model "+a.Model.Dead+" turret "+(bool)a.Turret+" weapon "+(bool)a.Weapon+"/"+a.Weapon.enabled+" sibling "+b2.Weapon.enabled+" sibling turret "+(bool)b2.Turret+" sibling collider "+b2.Hitbox.enabled;
    }
}
