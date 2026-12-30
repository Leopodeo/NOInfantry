using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Local loopback only. The client supplies input samples to its regular
// assignment. Spawn, authentication, work, damage and ammo stay in the game.
[BepInPlugin("leo.vcs.tubenet","VCS paired mortar observer","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest probe;
    Harmony hooks;
    ConfigEntry<int> step;
    Player local;
    Aircraft plane;
    Squad team,partner;
    int secondNative,secondBefore,secondRemaining,secondPeak;
    bool independent,secondReleased;
    bool OwnPartner=>partner&&VcsLink.Local==partner&&VcsLink.Index==0;
    bool OtherReady
    {
        get
        {
            if(!host||!OwnPartner||!partner.DugIn||partner.HasDestination)return false;
            var drive=VcsMotor.Driver(partner.Members[0]);
            return drive!=null&&drive.Slot==2&&drive.Input.Slot==2&&Time.time>=drive.ReadyAt&&Time.time>=drive.SteadyAt;
        }
    }
    Member gunner;
    Member[] original;
    Gun gun;
    ulong owner;
    uint token;
    bool ready,host,authority,denied,intact=true,released,observed,manual,ai;
    int seen,errors,rounds,initial,shots,native,presentations,simulations,peak,remaining;
    int loads,mask,displayPeak;float parkedSince,reportAt,logAt;
    GroundVehicle contact;
    string reason="";
    bool Own=>ready&&VcsLink.Local==team&&VcsLink.Index==0;
    bool Active=>ready&&VcsLink.Active(team,0);
    bool Parked=>local&&plane&&local.Aircraft==plane&&!plane.disabled&&plane.rb&&plane.IsLanded()&&plane.rb.linearVelocity.sqrMagnitude<=4;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"active",Active},{"own",Own},{"authority",authority},{"denied",denied},
        {"other",OtherReady},{"separate",independent},{"partnerLeft",secondRemaining},
        {"partnerPeak",secondPeak},{"partnerNative",secondNative},{"partnerReleased",secondReleased},
        {"step",seen},{"remaining",remaining},{"rounds",rounds},{"shots",shots},{"native",native},{"loads",loads},
        {"targetAlive",contact&&!contact.disabled},{"intact",intact},{"observed",observed},{"released",released},{"parked",Parked},{"peak",peak},{"four",peak>=4},{"airborne",displayPeak},
        {"simulations",simulations},{"manual",manual},{"ai",ai},{"loading",mask},{"spent",initial-rounds},
        {"seenShots",presentations},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        probe=this;step=Config.Bind("Probe","Step",0,"Private peer sequence");
        hooks=new Harmony("leo.vcs.tubenet");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsLink),"Tick"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(VcsMotor),"Step"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Simulation)));
        hooks.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),
            typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Emission)));
    }
    void OnDestroy(){probe=null;hooks?.UnpatchSelf();}
    static void Simulation(Squad __0,int __1)
    {
        var q=probe;
        if(q&&q.ready&&q.team==__0&&__1==0)q.simulations++;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Emission(MissileDefinition __0,Unit __5,Missile __result)
    {
        var q=probe;
        if(!q||!q.ready||!InfantryProjectiles.IndirectShell(__0)||!__result||!__result.IsServer)return;
        if(q.partner&&__5==q.partner.Vehicle)
        {
            q.secondNative++;q.Logger.LogInfo($"TUBENET partner shell {q.secondNative}");return;
        }
        if(__5!=q.team.Vehicle)return;
        q.native++;q.Logger.LogInfo($"TUBENET native shell {q.native} lease {q.token}");
    }
    static void Device(ref VcsInput __0)
    {
        var q=probe;
        if(!q||!q.ready||q.errors!=0||(q.host?!q.OwnPartner:!q.Own))return;
        __0=new VcsInput{Slot=2,Yaw=0,Pitch=-5};
    }
    void Place()
    {
        var hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=local.HQ);
        // Keep the second manual load inside the first round's flight
        // window. The short soft-target lane can end on the first hit.
        var d=Encyclopedia.i.vehicles.First(x=>x.jsonKey==(partner?"MBT1":"Truck2-M"));
        foreach(float distance in partner?new[]{5500f,5120f,4900f,4600f}:new[]{3950f,4250f,3400f,3130f})
        foreach(float angle in new[]{0f,34f,-23f,-90f})
        {
            var point=team.transform.position+Quaternion.Euler(0,angle,0)*Vector3.forward*distance;
            if(!SquadCommandUI.TryMapGround(point.ToGlobalPosition(),out var p)||!CombatSafety.FriendlyImpactClear(team,p)||
                !MortarTrajectory.Try(gun,p,Vector3.zero,null,out _,out _))continue;
            p.y+=1.2f;
            contact=Spawner.i.SpawnVehicle(d.unitPrefab,p,Quaternion.identity,Vector3.zero,hostile,"Relay target",1f,true,null);
            foreach(var t in contact.GetComponentsInChildren<Turret>(true))t.enabled=false;
            contact.rb.constraints=RigidbodyConstraints.FreezeAll;
            Logger.LogInfo("TUBENET contact "+contact+" at "+distance);
            return;
        }
        throw new InvalidOperationException("No valid impact point found");
    }
    void Report()
    {
        if(reportAt>Time.time)return;
        reportAt=Time.time+.12f;
        if(!contact&&!host)contact=FindObjectsOfType<GroundVehicle>().FirstOrDefault(t=>t&&t.definition&&(t.definition.jsonKey=="Truck2-M"||t.definition.jsonKey=="MBT1")&&t.HQ.Value&&t.HQ.Value!=local.HQ);
        if(!contact||contact.disabled)return;
        var report=new TrackingInfo(contact);
        report.UpdateInfo(contact.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;
        local.HQ.trackingDatabase[contact.persistentID]=report;NativeContacts.Reset();
        observed=NativeContacts.KnownEnemy(local.HQ,contact);
    }
    void LateUpdate()
    {
        if(!probe||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    void Observe()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out local)||!local.HQ||!local.Aircraft)return;
            plane=local.Aircraft;if(!Parked)return;
            if(!team)team=Squad.Live.Where(x=>x&&x.Initialized&&x.Vehicle&&x.Spec.Key=="GROUND_MORTAR"&&
                x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,local))
                .OrderBy(x=>Math.Abs(x.transform.position.ToGlobalPosition().x-27884f)).FirstOrDefault();
            if(!team||VcsRules.Leader(team)!=0)return;
            host=team.Server;
            if(parkedSince==0){parkedSince=Time.unscaledTime;if(host)NavigationPolicy.Hold(team);}
            if(Time.unscaledTime-parkedSince<2f)return;
            gunner=team.Members[0];gun=gunner.Weapon as Gun;
            if(!gun||gunner.Role!=Role.Mortar)return;
            owner=team.CommandOwner;original=team.Members.ToArray();ready=true;
            if(host)
            {
                initial=rounds=SquadSupply.GunAmmo(gun);
                partner=Squad.Live.FirstOrDefault(x=>x&&x!=team&&x.Initialized&&x.Vehicle&&
                    x.Spec.Key=="GROUND_MORTAR"&&x.Mode==SquadMode.Ground&&
                    Math.Abs(x.transform.position.ToGlobalPosition().x-27927f)<18&&SquadOwnership.CanCommand(x,local));
                if(partner)
                {
                    NavigationPolicy.Hold(partner);
                    secondBefore=SquadSupply.GunAmmo(partner.Members[0].Weapon as Gun);
                    Logger.LogInfo("TUBENET second weapon "+partner.Vehicle+" ammo="+secondBefore);
                }
            }
        }
        if(seen!=step.Value)
        {
            seen=step.Value;
            if(!host&&seen==1)VcsLink.Take(team,0);
            if(host&&seen==1&&authority&&Active)
            {
                VcsLink.Take(team,0);
                denied=Active&&!VcsLink.Local&&VcsLink.Assignment(team)==token;
                if(!partner)Place();
            }
            if(host&&partner)
            {
                // Let the host claim the second tube before introducing a
                // target. Until then its AI is entitled to fire autonomously.
                if(seen==2){VcsLink.Take(partner,0);Place();}
                if(seen==3)VcsTools.Track(partner,contact,contact.transform.position.ToGlobalPosition(),4);
                if(seen==4||seen==5)VcsTools.Load(partner);
                if(seen==6)VcsLink.Release();
            }
            if(!host&&seen==2)VcsTools.Track(team,contact,contact.transform.position.ToGlobalPosition(),7);
            if(!host&&seen>=3&&seen<=6){VcsTools.Load(team);loads++;}
            if(!host&&seen==8)VcsLink.Release();
            Logger.LogInfo($"TUBENET step={seen} active={Active} own={Own} pending={remaining}");
        }
        Report();
        intact&=team&&team.CommandOwner==owner&&original.SequenceEqual(team.Members)&&gunner.Weapon==gun&&
            team.Mode==SquadMode.Ground&&original.Skip(1).All(m=>VcsMotor.Driver(m)==null);
        if(host){rounds=SquadSupply.GunAmmo(gun);intact&=native<=4;}
        else intact&=simulations==0&&native==0;
        if(host&&partner)
        {
            var second=partner.Members[0];
            if(OwnPartner)
            {
                secondRemaining=VcsIndirect.Remaining(second);
                secondPeak=Math.Max(secondPeak,VcsIndirect.InFlight(second));
                if(contact&&Active&&!independent&&secondRemaining>0)
                {
                    var jobs=IndirectFire.missions.Where(x=>x.TargetId==contact.persistentID.Id&&x.Remaining>0).ToArray();
                    independent=jobs.Length==2&&jobs.All(j=>j.Crews.Count==1)&&jobs[0].Id!=jobs[1].Id&&
                        jobs.Any(j=>j.Crews.Contains(team.Vehicle.persistentID.Id)&&j.Remaining==VcsIndirect.Remaining(gunner))&&
                        jobs.Any(j=>j.Crews.Contains(partner.Vehicle.persistentID.Id)&&j.Remaining==4);
                }
            }
            else if(seen==6&&!VcsLink.Active(partner,0)&&VcsMotor.Driver(second)==null)
                secondReleased=!IndirectFire.missions.Exists(x=>x.Crews.Contains(partner.Vehicle.persistentID.Id)&&x.Remaining>0)&&
                    SquadSupply.GunAmmo(second.Weapon as Gun)==secondBefore-2;
        }
        if(Active&&(host||Own))
        {
            uint id=VcsLink.Assignment(team);
            if(token==0)token=id;
            intact&=id!=0&&id==token;
            var d=VcsMotor.Driver(gunner);
            remaining=VcsIndirect.Remaining(gunner);
            displayPeak=Math.Max(displayPeak,VcsIndirect.InFlight(gunner));
            if(host&&d!=null)
            {
                bool authenticated=false;
                VcsLink.ForControllers((peer,p,s)=>{
                    if(s==team&&peer!=null&&p&&p!=local&&SquadNet.ResolvePlayer(peer)==p)authenticated=true;
                });
                authority=authenticated&&!VcsLink.Local&&d.Slot==2&&d.Input.Slot==2&&simulations>0&&
                    Time.time>=d.ReadyAt&&Time.time>=d.SteadyAt&&team.DugIn;
                shots=d.Shots;
            }
            else if(!host){presentations=VcsLink.Shots;}
            if(VcsIndirect.Loading(gunner))mask|=1<<Mathf.Clamp(7-remaining,0,6);
        }
        else if(token!=0&&!VcsLink.Pending&&VcsMotor.Driver(gunner)==null)
        {
            released=true;
            if(host&&contact&&!contact.disabled&&MortarSalvos.Count(local.HQ,contact)>=3&&
               !MortarSalvos.Allowed(team,contact)&&!IndirectFire.missions.Exists(m=>m.Crews.Contains(team.Vehicle.persistentID.Id)&&m.Remaining>0))ai=true;
        }
        if(host&&contact)
        {
            int flying=MortarSalvos.Count(local.HQ,contact);
            peak=Math.Max(peak,flying);
            if(Active&&flying>=3&&MortarSalvos.Allowed(team,contact))manual=true;
        }
        if(seen>0&&Time.time>logAt)
        {
            logAt=Time.time+3;
            Logger.LogInfo($"TUBENET host={host} lease={token} pending={remaining} seen={presentations} emitted={native} busy={mask} peak={peak} display={displayPeak} ai={ai} second={secondNative}/{secondRemaining} split={independent} alive={contact&&!contact.disabled} t={Time.time:F2} text={Vcs.Notice}");
        }
    }
}
