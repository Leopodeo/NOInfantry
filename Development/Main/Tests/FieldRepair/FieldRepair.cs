using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using NuclearOption.Networking;
using UnityEngine;

// Stock core only. Damage is native and authoritative. A client uses the
// actual public-facing repair command. Neither peer writes HP, inventories,
// progress or packets, and the fixture never invokes UnitPart.Repair itself.
[BepInPlugin("leo.test.fieldrepair","Stock field repair checks","1.0.0")]
[BepInDependency("leo.no.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class StockFieldRepairCheck:BaseUnityPlugin
{
    const string Mission="NOInfantry QA / Engineer field repairs";
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static;
    ConfigEntry<int> step;
    Component team,work;
    GroundVehicle engineers,tank;
    UnitPart hull;
    Player local;
    MethodInfo order,eligible,progress,materials,mapGround;
    bool ready,host,damaged,sawProgress,restored,enemyRejected,wreckRejected,complete;
    int observed,stock,orders;
    float retry,started,stable,checkAt,nextLog,observedHp,hit,full;
    string label="",enemyWhy="",wreckWhy="",error="";
    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
            step=Config.Bind("Probe","Step",0,"1 damage on host, 2 repair from local commander, 3 host checks invalid orders");
    }
    static void Check(bool success,string reason){if(!success)throw new InvalidOperationException(reason);}
    static T Read<T>(object source,string key)
    {
        var type=source.GetType();
        var field=type.GetField(key,Flags);
        return (T)(field!=null?field.GetValue(source):type.GetProperty(key,Flags).GetValue(source,null));
    }
    static UnitPart Critical(GroundVehicle vehicle)
    {
        var critical=typeof(UnitPart).GetField("criticalPart",Flags);
        if(vehicle.partLookup==null||vehicle.damageables==null)return null;
        // Use the unit's own part order on both peers. A child mesh alone
        // need not be a registered native damage recipient.
        return vehicle.partLookup.FirstOrDefault(p=>p&&p.parentUnit==vehicle&&p.hitPoints>0&&!p.IsDetached()&&
            p.id.IsValid&&p.id.Index<vehicle.damageables.Count&&!vehicle.damageables[p.id.Index].Removed&&
            ReferenceEquals(vehicle.damageables[p.id.Index].Damageable,p)&&(bool)critical.GetValue(p));
    }
    int Supplies()=>(int)materials.Invoke(null,new object[]{team});
    bool Can(Unit target,out string why)
    {
        var args=new object[]{team,target,null};
        bool result=(bool)eligible.Invoke(null,args);
        why=args[2] as string??"";
        return result;
    }
    bool Progress()
    {
        var args=new object[]{null};
        if(!(bool)progress.Invoke(work,args))return false;
        var p=args[0];
        Check(Read<int>(p,"Recipe")==254,"Wrong engineering job");
        Check(Read<Unit>(p,"Target")==tank,"Progress points to another unit");
        label=Read<string>(p,"Label");
        Check(!string.IsNullOrWhiteSpace(label),"Missing repair label");
        return true;
    }
    void Find()
    {
        if(Time.unscaledTime<retry)return;
        retry=Time.unscaledTime+.2f;
        if(!GameManager.GetLocalPlayer<Player>(out local)||!local||!local.HQ)return;
        Check(!Chainloader.PluginInfos.ContainsKey("leo.vcs.infantry"),"Requires stock NOInfantry only");
        var core=Chainloader.PluginInfos["leo.no.infantry"].Instance.GetType().Assembly;
        Type Stock(string name)=>core.GetType("NOInfantry.Squads."+name,true);
        var all=FindObjectsByType<GroundVehicle>(FindObjectsSortMode.None);
        GroundVehicle FindFriendly(string key)=>all.FirstOrDefault(g=>g&&g.NetworkHQ==local.HQ&&g.definition&&
            g.definition.jsonKey==key&&g.persistentID.IsValid&&g.NetId!=0&&!g.disabled);
        engineers=FindFriendly("LEO_INF_ENGINEER");
        if(!engineers)return;
        tank=all.FirstOrDefault(g=>g&&g.NetworkHQ==local.HQ&&g.definition&&g.definition.jsonKey=="MBT1"&&
            g.persistentID.IsValid&&g.NetId!=0&&!g.disabled&&Vector3.Distance(engineers.transform.position,g.transform.position)<18);
        if(!tank)return;
        team=engineers.GetComponent(Stock("Squad"));
        var repair=Stock("EngineeringWork");
        work=engineers.GetComponent(repair);
        if(!team||!work||!Read<bool>(team,"Initialized")||Read<int>(team,"AliveCount")!=12)return;
        hull=Critical(tank);
        if(!hull)return;
        host=engineers.IsServer;
        Check(host==tank.IsServer,"Mismatched host authority");
        materials=Stock("SupportTeams").GetMethod("Materials",Flags);
        mapGround=Stock("SquadCommandUI").GetMethod("TryMapGround",Flags);
        order=repair.GetMethod("RequestRepair",Flags);
        progress=repair.GetMethod("TryProgress",Flags);
        eligible=repair.GetMethod("RepairEligible",Flags);
        Check(order!=null&&eligible!=null&&progress!=null,"Missing stock field repair APIs");
        stock=Supplies();
        if(stock!=480||!tank.rb||tank.rb.linearVelocity.magnitude>.5f){started=0;return;}
        if(started==0)started=Time.time;
        if(Time.time-started<1.6f)return;
        full=observedHp=hull.hitPoints;
        Check(Mathf.Abs(full-100)<.1f,"Unexpected hull HP "+full);
        Check(!Progress(),"A repair started before damage");
        ready=true;
        Logger.LogInfo($"Stock repair ready host={host}, squad #{engineers.persistentID.Id}, tank #{tank.persistentID.Id}, {hull.name} {full} HP, stock={stock}");
    }
    GroundVehicle Spare(FactionHQ faction,int side)
    {
        var model=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="Truck2-M");
        // Keep both control trucks within the 500 m repair envelope but
        // well beyond the blast radius of a destroyed ammunition carrier.
        foreach(var offset in new[]{285,335,385,435})
        {
            var sample=(engineers.transform.position+Vector3.forward*(offset*side)).ToGlobalPosition();
            object[] args={sample,null};
            if(!(bool)mapGround.Invoke(null,args))continue;
            var ground=(GlobalPosition)args[1];ground.y+=1.35f;
            var spare=Spawner.i.SpawnVehicle(model.unitPrefab,ground,Quaternion.identity,Vector3.zero,faction,
                side>0?"Hostile repair control":"Wreck repair control",1,true,null);
            Check(spare&&spare.rb&&spare.NetworkHQ==faction&&spare.IsServer&&spare.persistentID.IsValid&&spare.NetId!=0,
                "Control vehicle missing or wrong faction");
            spare.rb.constraints=RigidbodyConstraints.FreezeAll;
            return spare;
        }
        throw new InvalidOperationException("No support terrain for control truck");
    }
    string Delta(bool active)
        => $"host={host} step={observed} hull={observedHp:F3}/{full:F3} (delta {observedHp-full:+0.000;-0.000;0.000}), "+
           $"supplies={stock}/470 (delta {stock-470:+0;-0;0}), project={active}, engineers={Read<int>(team,"AliveCount")}/12";
    void InvalidOrders()
    {
        Check(host&&restored&&stock==470,"Run negative commands after the successful repair");
        var other=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ)
            .First(x=>x&&x!=local.HQ);
        var enemy=Spare(other,1);
        try
        {
            var hostile=Critical(enemy);
            Check(hostile,"Missing hostile hull");
            hostile.TakeDamage(0,0,0,0,50,PersistentID.None);
            Check(!enemy.disabled&&hostile.hitPoints>0&&hostile.hitPoints<100,"Hostile is not repairably damaged");
            var before=hostile.hitPoints;
            enemyRejected=!Can(enemy,out enemyWhy)&&enemyWhy.Length>0;
            Check(enemyRejected,"Enemy truck was eligible");
            order.Invoke(null,new object[]{team,enemy});
            Check(!Progress()&&Supplies()==470&&hostile.hitPoints==before,
                "Enemy order started a project, repaired the enemy or cost material");
        }
        finally
        {
            // End this fixture's lifetime before another native AI targeting
            // tick. Even a motionless, unarmed hostile attracts friendly fire.
            if(enemy&&enemy.IsServer)Spawner.i.ServerObjectManager.Destroy(enemy.gameObject);
        }
        var wreck=Spare(engineers.NetworkHQ,-1);
        var body=Critical(wreck);
        Check(body,"Missing friendly hull");
        body.TakeDamage(0,0,0,0,1000,PersistentID.None);
        Check(!wreck||wreck.disabled||!body||body.hitPoints<=0,"Native wreck damage failed");
        wreckRejected=!Can(wreck,out wreckWhy)&&wreckWhy.Length>0;
        Check(wreckRejected,"Destroyed truck was eligible");
        if(wreck&&wreck.NetId!=0)order.Invoke(null,new object[]{team,wreck});
        Check(!Progress()&&Supplies()==470,"Destroyed order started a project or cost material");
        checkAt=Time.time+3.6f;
        Logger.LogInfo("Enemy denied: "+enemyWhy+"   Wreck denied: "+wreckWhy);
    }
    void Observe()
    {
        Check(tank&&!tank.disabled&&engineers&&!engineers.disabled&&team&&work&&hull,"Lost the repair participants");
        if(step.Value!=observed)
        {
            observed=step.Value;
            if(observed==1)
            {
                Check(host&&!damaged&&stock==480,"Only the host can seed damage");
                hull.TakeDamage(0,0,0,0,50,PersistentID.None);
                Check(Mathf.Abs(hull.hitPoints-50)<.15f,"Native impact did not halve hull HP: "+hull.hitPoints);
            }
            if(observed==2)
            {
                Check(damaged&&!sawProgress&&stock==480&&orders==0,"Invalid order preconditions");
                orders++;
                order.Invoke(null,new object[]{team,tank});
                Logger.LogInfo("Repair requested host="+host);
            }
            if(observed==3)InvalidOrders();
        }
        observedHp=hull.hitPoints;
        stock=Supplies();
        if(stock!=480&&stock!=470)throw new InvalidOperationException("Unexpected material balance. "+Delta(Progress()));
        if(!damaged&&Mathf.Abs(observedHp-50)<.15f)
        {
            damaged=true;hit=observedHp;
            Check(stock==480&&!Progress(),"Repair or deduction before request");
            if(host)Check(Can(tank,out var why),"Damaged friendly rejected: "+why);
        }
        bool active=Progress();
        if(active){Check(damaged,"Progress before native damage");sawProgress=true;}
        if(!sawProgress)Check(stock==480,"Material spent before reported progress");
        if(damaged&&observedHp>=full-.1f)
        {
            Check(sawProgress,"Repair occurred without an engineer project");
            if(!active&&stock==470)
            {
                if(stable==0)stable=Time.time;
                restored=Time.time>stable+3.6f;
            }
        }
        bool settled=!active&&stock==470&&Mathf.Abs(observedHp-full)<.1f;
        if(restored&&!settled)
            throw new InvalidOperationException("Repair state changed after completion. "+Delta(active));
        if(checkAt>0&&Time.time>=checkAt)complete=restored&&enemyRejected&&wreckRejected;
        if(Time.unscaledTime>=nextLog)
        {
            nextLog=Time.unscaledTime+2;
            Logger.LogInfo($"{Delta(active)} orders={orders} label={label} stable={restored}");
        }
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"error",error},{"damaged",damaged},{"hit",hit},{"hp",observedHp},
        {"stock",stock},{"hpDelta",observedHp-full},{"stockDelta",stock-470},
        {"progress",sawProgress},{"label",label},{"orders",orders},{"restored",restored},
        {"enemyRejected",enemyRejected},{"enemyWhy",enemyWhy},{"wreckRejected",wreckRejected},{"wreckWhy",wreckWhy},
        {"done",complete},{"vehicle",tank?(int)tank.persistentID.Id:0}};
    void LateUpdate()
    {
        if(step==null||error.Length!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||
           MissionManager.CurrentMission?.missionSettings.description!=Mission)return;
        try {if(!ready)Find();else Observe();}
        catch(Exception ex){error=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
}
