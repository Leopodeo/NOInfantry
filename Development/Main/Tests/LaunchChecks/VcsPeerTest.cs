using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

// Private -agentic fixture. A stationary Chicane and a controlled sensor
// report isolate the operator logic from probabilistic radar search. No
// gates, orders, actuators, firing, ammunition or reload data are replaced.
[BepInPlugin("leo.vcs.launch","Private vehicle launch checks","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static object Call(string method,params object[] args)=>AccessTools.Method(V,method).Invoke(null,args);
    static T Field<T>(string field)=>(T)AccessTools.Field(V,field).GetValue(null);
    static object Lease=>Field<object>("mine");
    static object Get(object obj,string key)=>obj==null?null:AccessTools.Field(obj.GetType(),key).GetValue(obj);
    static VehicleSignal Signal=>VcsVehicle.ReticleState;
    static VcsPeerTest active;
    ConfigEntry<int> step;
    Harmony hooks;
    GroundVehicle hull;
    FactionHQ own,hostile;
    Player owner;
    Aircraft contact;
    MissileLauncher weapon;
    object mount;
    Radar sensor;
    float parkedSince,spawnAt,reportAt,sinceReady,initialAngle,agl,range,floor,bodyAngle,cycleTime,launchAt;
    float minimum=2,maximum=-1,previous,remaining;
    int errors,before,spent,shots,spawned,samples,fixtureReports;
    bool entered,marked,returned,permitted,noShot=true,pressed,matched,vertical,cyclic,finished,unchanged=true,envelope;
    string key="",reason="",status="";
    bool bolt=>key=="RadarSAM1";
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"key",key},{"entered",entered},{"radar",sensor!=null},{"target",contact!=null},
        {"fixtureReports",fixtureReports},{"envelope",envelope},{"marked",marked},{"ready",permitted},{"quiet",noShot},
        {"angle",bodyAngle},{"agl",agl},{"metres",range},{"minAltitude",floor},
        {"pressed",pressed},{"matched",matched},{"vertical",vertical},{"spent",spent},
        {"shots",shots},{"spawned",spawned},{"duration",cycleTime},{"left",remaining},
        {"fraction",previous},{"progressed",cyclic},{"finished",finished},{"samples",samples},
        {"returned",returned},{"unchanged",unchanged},{"signal",Signal.ToString()},
        {"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };

    static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"1 triggers once. 2 releases the completed station.");
        active=this;
        hooks=new Harmony("leo.vcs.launch");
        foreach(var method in new[]{"Commands","ReadControls","ConsoleInput","CursorPoint"})
            hooks.Patch(AccessTools.Method(V,method),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(Focus)));
        hooks.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),
            typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(ObserveLaunch)));
    }
    void OnDestroy(){active=null;hooks?.UnpatchSelf();}
    static void Check(bool good,string message){if(!good)throw new Exception(message);}
    static void ObserveLaunch(Missile __result,Vector3 __1,Quaternion __2,Unit __4,Unit __5)
    {
        var q=active;
        if(!q||!q.entered||q.returned||__5!=q.hull||!__result||!__result.IsServer)return;
        q.spawned++;
        q.launchAt=Time.time;
        q.vertical=Vector3.Dot(__2*Vector3.forward,Vector3.up)>.95f;
        q.matched=q.pressed&&__4==q.contact&&Vector3.Distance(__1,q.hull.transform.position)<18;
        q.Logger.LogInfo($"Launch {q.spawned}, pitch axis={__2*Vector3.forward}, target={__4}, matched={q.matched}");
    }

    void Enter()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||
            !player.Aircraft||player.Aircraft.disabled||!player.Aircraft.IsLanded()||
            !player.Aircraft.rb||player.Aircraft.rb.linearVelocity.sqrMagnitude>4){parkedSince=0;return;}
        if(parkedSince==0)parkedSince=Time.unscaledTime;
        if(Time.unscaledTime-parkedSince<2)return;
        own=player.HQ;
        hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
        if(!hostile)return;
        hull=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>v&&v.definition&&v.HQ.Value==own&&
            v.IsServer&&(v.definition.jsonKey=="RadarSAM1"||v.definition.jsonKey=="Truck2-RSAM"));
        if(!hull||!VcsVehicle.Eligible(hull)){reason="Waiting for launcher";return;}
        owner=hull.Networkowner;key=hull.definition.jsonKey;
        VcsVehicle.Take(hull,VehicleSeat.Gunner);
        Check(VcsVehicle.Local==hull&&VcsVehicle.Seat==VehicleSeat.Gunner,"Could not occupy "+key);
        Call("ToggleConsole",true);
        Call("SetOperatorPage",true);
        Check(Field<bool>("operatorPage"),"Gun station missing fire panel");
        entered=true;reason="";
    }

    void InsertAircraft()
    {
        var port=(Transform)Call("FiringPort",mount);
        Check(port,"Missing live launcher cell");
        var from=port.position;
        // Put it off-axis on a clear bearing. Keep its AGL at 397 m and
        // its slant range close to 5.6 km across terrain / world shifts.
        var position=Vector3.zero;
        for(int i=0;i<32;i++)
        {
            float angle=(i%2==0?1:-1)*(26+9*(i/2));
            Vector3 axis=Quaternion.AngleAxis(angle,Vector3.up)*hull.transform.forward;
            axis.y=0;axis.Normalize();
            var point=from+axis*5586;
            if(!Physics.Raycast(point+Vector3.up*2500,Vector3.down,out var hit,5000,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                Mathf.Abs(hit.point.y-from.y)>115)continue;
            point=hit.point+Vector3.up*397;
            if(!ShotPath.Segment(from,point,hull,null))continue;
            position=point;break;
        }
        Check(position.sqrMagnitude>0,"No line of sight to the flight corridor");
        var model=Encyclopedia.i.aircraft.First(d=>d&&d.jsonKey=="AttackHelo1");
        var load=new Loadout();
        foreach(var p in model.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)load.WeaponSlots().Add(null);
        contact=Spawner.i.SpawnAircraft(null,model.unitPrefab,load,1,default(LiveryKey),position.ToGlobalPosition(),
            Quaternion.identity,Vector3.zero,null,hostile,"Launch check aircraft",1,1);
        Check(contact&&contact.rb,"Could not spawn stock Chicane");
        contact.HQ.Value=hostile;
        contact.rb.constraints=RigidbodyConstraints.FreezeAll;
        foreach(var t in contact.GetComponentsInChildren<Turret>(true))t.enabled=false;
        Physics.SyncTransforms();
        spawnAt=Time.time;
        range=Vector3.Distance(from,position);
        floor=VcsVehicle.MinimumHeight(weapon.info.targetRequirements,range);
        initialAngle=Vector3.Angle(port.forward,position-from);
        if(!bolt)Check(Mathf.Abs(floor-56)<2,"R9 range-scaled minimum should be approximately 56 m");
        Check(range>5500&&range<5700,"Flight corridor moved");
    }

    void PublishContact()
    {
        if(!contact||contact.disabled||Time.time<reportAt)return;
        reportAt=Time.time+.12f;
        agl=contact.radarAlt;
        if(!sensor||!sensor.isActiveAndEnabled||sensor.IsJammed())return;
        if(sensor.detectedTargets!=null&&!sensor.detectedTargets.Contains(contact))
        {
            // Feed a known test report through the native detection event.
            // An offline or jammed sensor is never made operational here.
            AccessTools.Method(typeof(TargetDetector),"DetectTarget").Invoke(sensor,new object[]{contact});
            fixtureReports++;
        }
        var report=new TrackingInfo(contact);
        report.UpdateInfo(contact.transform.position.ToGlobalPosition());
        report.lastSpottedTime=Time.timeSinceLevelLoad;
        own.trackingDatabase[contact.persistentID]=report;
        NativeContacts.Reset();
        if(marked||Time.time-spawnAt<.5f||agl<300||agl>480||!NativeContacts.KnownEnemy(own,contact))return;
        // Use the real target AGL twice. At 5.6 km it must pass; at
        // the R9's maximum range the same helicopter is below the floor.
        var limits=weapon.info.targetRequirements;
        var close=(VehicleSignal)Call("TrackEnvelope",limits,contact,range);
        var far=(VehicleSignal)Call("TrackEnvelope",limits,contact,limits.maxRange);
        envelope=close==VehicleSignal.Ready&&(bolt||far==VehicleSignal.Below);
        Check(envelope,$"Range-scaled floor check failed near={close} far={far} agl={agl}");
        Call("SelectMark",contact,Vector2.zero);
        marked=ReferenceEquals(Get(Get(Lease,"Order"),"Track"),contact);
        Check(marked,"Rejected known Chicane "+Vcs.Notice);
    }

    void Progress()
    {
        object[] args={Lease,0f,0f};
        bool loading=(bool)Call("ReloadProgress",args);
        remaining=(float)args[2];
        if(!loading)
        {
            if(cyclic&&Time.time-launchAt>=cycleTime-.12f&&Signal!=VehicleSignal.Reload)finished=true;
            return;
        }
        float f=(float)args[1];
        float duration=(float)Get(Lease,"CycleLength");
        float expected=Time.timeSinceLevelLoad-(float)Get(weapon,"lastFired");
        Check(f>=0&&f<=1&&remaining>0&&remaining<=duration&&Mathf.Abs(f+remaining/duration-1)<.01f,"Invalid cycle scale");
        Check(Mathf.Abs(duration-remaining-expected)<.24f,"Clock differs from native lastFired");
        if(samples>0)Check(f>=previous-.002f,"Bar moved backwards");
        cycleTime=duration;
        minimum=Mathf.Min(minimum,f);maximum=Mathf.Max(maximum,f);previous=f;samples++;
        cyclic=samples>=3&&maximum-minimum>.28f;
    }

    void LateUpdate()
    {
        if(step==null||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||errors!=0||returned)return;
        try{Observe();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }

    void Observe()
    {
        if(!entered){Enter();return;}
        unchanged&=hull&&hull.Networkowner==owner;
        Check(Lease!=null&&hull&&hull.IsServer&&VcsVehicle.Local==hull&&unchanged,"Changed vehicle or network owner");
        mount=Get(Lease,"Selected");
        if(mount==null||!VcsVehicle.ConsoleOpen||Field<float>("transition")<.98f)return;
        if(!weapon)
        {
            weapon=Get(mount,"Weapon") as MissileLauncher;
            if(!weapon)
            {
                var mounts=(Array)Get(Lease,"Mounts");
                Check(mounts.Cast<object>().Any(m=>Get(m,"Weapon") is MissileLauncher),"No missile store");
                Call("SelectStore");return;
            }
            before=weapon.GetAmmoTotal();
            Check(before>1,"Not enough cells for the launch test");
        }
        sensor=(Radar)Call("LinkedRadar",Lease,mount);
        var port=(Transform)Call("FiringPort",mount);
        if(port&&contact)bodyAngle=Vector3.Angle(port.forward,contact.transform.position-port.position);
        if(!contact&&!pressed)
        {
            if(sensor&&(bool)Call("LiveRadar",sensor)&&Signal!=VehicleSignal.Deploying)
                InsertAircraft();
            else reason="Waiting for live radar / deployment";
        }
        if(contact)PublishContact();
        spent=before-weapon.GetAmmoTotal();shots=VcsVehicle.ShotCount;
        var line=$"{key} {Signal} radar={(bool)sensor} tracking={marked} fired={shots}/{spawned} spent={spent} owner={unchanged}";
        if(line!=status)
        {
            status=line;
            Logger.LogInfo($"{line} altitude={agl} minimum={floor} range={range} offBore={bodyAngle} firstAngle={initialAngle} seeded={fixtureReports}");
        }
        if(!pressed)
        {
            noShot&=spent==0&&shots==0&&spawned==0;
            Check(noShot,"Weapon consumed a round without input");
            if(!marked||Signal!=VehicleSignal.Ready){sinceReady=0;permitted=false;return;}
            if(sinceReady==0)sinceReady=Time.time;
            if(Time.time-sinceReady<.6f)return;
            Check(ReferenceEquals(Get(Get(Lease,"Order"),"Track"),contact),"Lost designation");
            Check(agl>=300&&agl<485&&agl>=floor,"Chicane outside the controlled AGL band");
            if(bolt)Check(bodyAngle>60,"A vertical launcher should not have to aim the tube at the helicopter");
            permitted=true;reason="";
            if(step.Value!=1)return;
            pressed=true;
            Call("OperatorSwitch",8);
            return;
        }
        Check(shots<=1&&spent<=1&&spawned<=1,"More than one launch per control edge");
        if(shots==1&&spent==1&&spawned==1)
        {
            Check(matched&&(!bolt||vertical),"Wrong missile target, position or launch axis");
            Progress();
        }
        if(step.Value==2&&finished)
        {
            if(contact&&!contact.disabled)contact.DisableUnit();
            VcsVehicle.Release();
            returned=!VcsVehicle.Active&&!Field<System.Collections.IDictionary>("armed").Contains(weapon)&&hull.Networkowner==owner;
            Check(returned,"Weapon or seat retained after release");
            Logger.LogInfo($"PASS {key} {shots}/{spawned} reload {cycleTime}s samples={samples}, fraction={minimum}..{maximum}, radar insertions={fixtureReports}");
        }
    }
}
