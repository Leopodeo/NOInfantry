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
[BepInPlugin("leo.vcs.cannonnet","VCS paired cannon observer","1.0.0")]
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
    Squad team;
    Member gunner;
    Member[] original;
    Gun gun;
    ulong owner;
    uint token;
    ushort initial,spent;
    int seen,errors,rounds,shots,native,helpers,matched,mid,stages,serial,stage,progress,crewWord,sent,snapshots;
    int simulations,weaponTicks,presentations;
    bool replicaFired;
    bool ready,host,denied,authority,held,first,loaded,second,released,intact=true;
    float parkedSince,wrongTime,staleTime,earlyTime,returnedAt;
    string reason="";
    bool Own=>ready&&VcsLink.Local==team&&VcsLink.Index==0;
    bool Active=>ready&&VcsLink.Active(team,0);
    // The test runner launches its remote Unity process with -batchmode
    // -nographics. GameManager.IsHeadless alone is not a network role.
    bool Headless=>Application.isBatchMode&&SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null;
    bool Parked=>local&&plane&&local.Aircraft==plane&&!plane.disabled&&plane.rb&&plane.IsLanded()&&plane.rb.linearVelocity.sqrMagnitude<=4;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"active",Active},{"own",Own},{"authority",authority},{"denied",denied},
        {"headless",Headless},{"gameHeadless",GameManager.IsHeadless},{"motor",VcsMotor.Driver(gunner)!=null},
        {"snapshots",snapshots},{"deployed",gunner!=null&&VcsCannon.For(gunner)?.Deployed==true},
        {"simulations",simulations},{"weaponTicks",weaponTicks},{"presentations",presentations},{"replicaFired",replicaFired},
        {"step",seen},{"token",token},{"serial",serial},{"stage",stage},{"progress",progress},
        {"crew",helpers},{"packed",crewWord},{"sync",matched},{"rounds",rounds},{"shots",shots},{"native",native},
        {"first",first},{"wrong",wrongTime>.4f},{"stale",staleTime>.4f},{"early",earlyTime>.35f},
        {"mid",mid},{"stages",stages},{"loaded",loaded},
        {"second",second},{"released",released},{"parked",Parked},{"intact",intact},{"sent",sent},
        {"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        probe=this;step=Config.Bind("Probe","Step",0,"Private peer exercise");
        hooks=new Harmony("leo.vcs.cannonnet");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsLink),"Tick"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(VcsCannon),"Sync"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Snapshot)));
        hooks.Patch(AccessTools.Method(typeof(VcsMotor),"Step"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Simulation)));
        hooks.Patch(AccessTools.Method(typeof(VcsCannon),"Tick"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(WeaponTick)));
        hooks.Patch(AccessTools.Method(typeof(VcsMotor),"Present"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Presentation)));
        hooks.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),
            typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Emission)));
    }
    void OnDestroy(){probe=null;hooks?.UnpatchSelf();}
    // Both peers can have a Drive. On the non-server peer Present creates
    // one for the replicated pose. Observe actual simulation independently.
    static void Simulation(Squad __0,int __1)
    {
        var q=probe;
        if(q&&q.ready&&q.team==__0&&__1==0)q.simulations++;
    }
    static void WeaponTick(Member __0)
    {
        var q=probe;
        if(q&&q.ready&&q.gunner==__0)q.weaponTicks++;
    }
    static void Presentation(Squad __0)
    {
        var q=probe;
        if(!q||!q.ready||q.host||q.team!=__0||!q.Own)return;
        var d=VcsMotor.Driver(q.gunner);
        if(d==null)return;
        q.presentations++;
        q.replicaFired|=d.Pulling||d.Shots!=0;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Emission(MissileDefinition __0,Unit __5,Missile __result)
    {
        var q=probe;
        if(!q||!q.ready||__0!=InfantryProjectiles.CannonShell||__5!=q.team.Vehicle||!__result)return;
        if(!q.host){q.replicaFired|=__result.IsServer;return;}
        if(__result.IsServer){q.native++;q.Logger.LogInfo($"Atlas remote native shell {q.native} lease {q.token}");}
    }
    static void Device(ref VcsInput __0)
    {
        var q=probe;
        if(!q||!q.ready||q.host||q.errors!=0||!q.Own)return;
        q.sent++;
        var input=new VcsInput{Slot=2,Yaw=12,Pitch=-5};
        var cycle=VcsCannon.For(q.gunner);
        if(cycle!=null&&cycle.Deployed)
        {
            // Keep the edge until the regular shot snapshot confirms it.
            if(q.seen==2||q.seen==7)input.Fire=VcsLink.Shots<(q.seen==2?1:2);
            if(q.seen==5)input.Fire=true;
            if(q.seen==3||q.seen==4)
            {
                // Out-of-order close, then an open from the previous serial.
                input.Breech=q.seen==3?q.spent:q.initial;
                input.Handle=(byte)(q.seen==3?6:1);input.Stroke=255;
            }
            if(q.seen==6&&cycle.Spent&&cycle.Stage!=1&&cycle.Stage<6)
            {
                // Do not advance to the endpoint or to the next control until
                // the server's ordinary state snapshot acknowledges movement.
                input.Breech=q.spent;input.Handle=(byte)(cycle.Stage+1);
                input.Stroke=(byte)((q.mid&(1<<cycle.Stage))==0?118:255);
            }
        }
        __0=input;
    }
    static void Snapshot(Member __0,byte[] __1)
    {
        var q=probe;
        if(!q||!q.Own||q.host||q.gunner!=__0||__1==null||__1.Length!=77||
           BitConverter.ToUInt32(__1,0)!=VcsLink.Assignment(q.team))return;
        q.snapshots++;
        ushort bits=BitConverter.ToUInt16(__1,75);
        if((bits&0x8080)==0)return;
        // Match both remote crew identities to the actual replicated AI
        // members, including a vacant second seat, then check on-station count.
        for(int i=0;i<2;i++)
        {
            int index=((bits>>(8*i))&127)-1;
            var m=VcsCannonCrew.Helper(q.gunner,i);
            if(index<0?m!=null:index>=q.original.Length||index==0||m!=q.original[index]||VcsMotor.Driver(m)!=null)return;
        }
        int count=((bits&128)!=0?1:0)+((bits&32768)!=0?1:0);
        if(VcsCannonCrew.Ready(__0)==count){q.matched++;q.crewWord=bits;}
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
            if(!team)team=Squad.Live.SingleOrDefault(x=>x&&x.Initialized&&x.Vehicle&&x.Spec.Key=="CANNON120"&&
                x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,local));
            if(!team||team.AliveCount!=8||VcsRules.Leader(team)!=0)return;
            host=team.Server;
            if(parkedSince==0){parkedSince=Time.unscaledTime;if(host)NavigationPolicy.Hold(team);}
            if(Time.unscaledTime-parkedSince<2f)return;
            gunner=team.Members[0];gun=gunner.Weapon as Gun;
            if(!gun||!CannonRules.IsGun(gun)||!CannonRules.IsLauncher(gunner))return;
            owner=team.CommandOwner;original=team.Members.ToArray();ready=true;
            if(host)rounds=SquadSupply.GunAmmo(gun);
        }
        if(seen!=step.Value)
        {
            seen=step.Value;
            if(!host&&seen==1)VcsLink.Take(team,0);
            if(host&&seen==1&&authority&&Active)
            {
                VcsLink.Take(team,0);
                denied=Active&&!VcsLink.Local&&VcsLink.Assignment(team)==token;
            }
            if(!host&&seen==8)VcsLink.Release();
        }
        if(released)return;
        intact&=team&&team.CommandOwner==owner&&team.AliveCount==8&&original.SequenceEqual(team.Members)&&
            gunner.Weapon==gun&&team.Mode==SquadMode.Ground&&original.Skip(1).All(m=>VcsMotor.Driver(m)==null);
        if(host)intact&=ShortAT.Remaining(gunner.Secondary)==4&&native<=2;
        else intact&=simulations==0&&weaponTicks==0&&!replicaFired;
        if(Active&&(host||Own))
        {
            returnedAt=0;
            uint id=VcsLink.Assignment(team);
            if(token==0)token=id;
            intact&=id!=0&&id==token;
            var d=VcsMotor.Driver(gunner);
            var b=VcsCannon.For(gunner);
            if(b==null||!b.Deployed||host&&d==null)return;
            if(host)
            {
                bool authenticated=false;
                VcsLink.ForControllers((peer,p,s)=>{
                    if(s==team&&peer!=null&&p&&p!=local&&SquadNet.ResolvePlayer(peer)==p)authenticated=true;
                });
                authority=authenticated&&!VcsLink.Local&&d.Slot==2&&d.Input.Slot==2&&
                    simulations>0&&weaponTicks>0&&id!=0&&id==token;
                rounds=SquadSupply.GunAmmo(gun);shots=d.Shots;crewWord=VcsCannonCrew.Pack(gunner);
            }
            else
            {
                // Require a matching assignment receipt and remote snapshot.
                // A pose-only Drive must never simulate or emit a round.
                replicaFired|=d!=null&&(d.Pulling||d.Shots!=0);
                authority=Own&&!team.Server&&!team.Vehicle.IsServer&&
                    token!=0&&token==id&&sent>0&&snapshots>0&&
                    simulations==0&&weaponTicks==0&&!replicaFired;
                rounds=VcsLink.Ammo+VcsLink.Reserve;shots=VcsLink.Shots;
            }
            if(!authority)return;
            held=true;serial=b.Serial;stage=b.Stage;progress=b.Progress;
            helpers=VcsCannonCrew.Ready(gunner);
            if(shots==0&&!b.Spent&&rounds==25&&initial==0)initial=b.Serial;
            if(initial!=0&&shots==1&&rounds==24&&b.Spent&&stage==0&&b.Serial!=initial&&(!host||native==1))
            {
                first=true;spent=b.Serial;
                if(host&&progress==0&&d.Input.Stroke==255)
                {
                    if(d.Input.Handle==6&&d.Input.Breech==spent)wrongTime+=Mathf.Min(.06f,Time.deltaTime);
                    if(d.Input.Handle==1&&d.Input.Breech==initial&&!b.Working)staleTime+=Mathf.Min(.06f,Time.deltaTime);
                }
                // Confirm a new trigger command actually arrived and remained
                // blocked even after the underlying native gun finished cycling.
                if(host&&staleTime>.4f&&gun.GetAmmoLoaded()==1&&Time.time>=gunner.BreechReadyAt&&
                   VcsLink.TryInput(team,0,out var input)&&input.Fire&&!b.Working&&!b.Direct)
                    earlyTime+=Mathf.Min(.06f,Time.deltaTime);
            }
            if(first&&shots==1&&b.Spent&&b.Serial==spent&&rounds==24)
            {
                if(stage<6&&progress>0&&progress<255)mid|=1<<stage;
                if(stage>=1&&stage<=6)stages|=1<<(stage-1);
            }
            if(first&&shots==1&&rounds==24&&stage==7&&!b.Spent&&b.Serial!=spent&&mid==63&&stages==63&&
               (!host||native==1&&gun.GetAmmoLoaded()==1))loaded=true;
            if(loaded&&shots==2&&rounds==23&&stage==0&&b.Spent&&b.Serial!=spent&&(!host||native==2))second=true;
            return;
        }
        if(!held||!second||Active||VcsLink.Pending||VcsLink.Local||VcsLink.Assignment(team)!=0||
           original.Any(m=>VcsMotor.Driver(m)!=null)){returnedAt=0;return;}
        if(returnedAt==0)returnedAt=Time.unscaledTime;
        if(Time.unscaledTime-returnedAt<.85f)return;
        if(host)rounds=SquadSupply.GunAmmo(gun);
        // Avoid calling a crew accessor that might clear stale work itself.
        var crews=AccessTools.Field(typeof(VcsCannonCrew),"crews").GetValue(null);
        bool assigned=(bool)AccessTools.Method(crews.GetType(),"TryGetValue").Invoke(crews,new object[]{team,null});
        released=Parked&&intact&&!assigned&&rounds==23&&shots==2&&(!host||native==2);
    }
}
