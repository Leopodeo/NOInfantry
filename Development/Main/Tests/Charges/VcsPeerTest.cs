using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private NO Agentic probe. The user build never references this assembly.
[BepInPlugin(Guid,"VCS equipment regression","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.charges";
    static VcsPeerTest probe;
    Harmony hooks;
    ConfigEntry<int> step;
    Squad team,radio,station;
    Member gunner;
    Gun gun;
    GroundVehicle carrier;
    Vector3 anchor;
    GlobalPosition initialCarrier;
    bool host,peerHost,ready,aimed,attached,moved,installed,during,mid,primed,sprinting,shortFlash;
    float start,lastFlash=-1,vehicleYaw,vehiclePitch;
    int seen,errors,rounds,impacts,afterReceipt=-1,charged,baseline,fragBefore,blastCount;
    string reason="";
    Light lightAtBurst;
    GameObject flashAtBurst,dustAtBurst;
    bool sawLight,movedPrimed,timedStroke,carrierSpawn;
    GlobalPosition readyAt;
    float armTime,power,timeDuring;
    int loadedBefore,initialStock,deltaStock;
    const int ShortBelt=12;
    const string JoinDescription="VCS equipment join regression. Prime charges and a partial spare before client startup.";
    static bool Late=>MissionManager.CurrentMission?.missionSettings.description==JoinDescription;
    bool alone,requested,denied;
    int early,unresolved,refreshes;
    float plantedAt,delayUntil;
    bool smokeThrown,smokeReady,smokeCleared,blockedOnArrival;
    int smokeBefore,smokePackets,liveReports;
    uint smokeId;
    float smokeAge,smokeEnd;
    GlobalPosition smokePoint;
    IList screens;
    GameObject smokeView;
    bool Corrected=>gun&&gun.GetAmmoLoaded()>0&&gun.GetAmmoLoaded()<F.Get<int>(gun,"magazineCapacity")&&
        Total==gun.GetFullAmmo()&&gun.ammo==Total;
    int notifications;
    bool shortRun,partialLoaded;
    float deliveryAt;
    ushort midSerial;
    int midStage,midProgress;
    bool Radio=>VcsLink.Local==radio&&VcsLink.Index==0;
    bool Demo=>VcsLink.Local==team&&VcsLink.Index==0;
    VcsDirect.Feed Feed=>gunner==null?null:VcsDirect.For(gunner);
    bool AtGun=>station&&VcsLink.Active(station,0)&&Feed!=null&&Feed.Deployed;
    bool Parked=>GameManager.GetLocalPlayer<Player>(out var p)&&p&&p.Aircraft&&
        p.Aircraft.IsLanded()&&!p.Aircraft.disabled&&p.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
    int Total=>gun?SquadSupply.GunAmmo(gun):0;

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        probe=this;step=Config.Bind("Probe","Step",0,"Scenario action.");
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var focus=new HarmonyMethod(typeof(VcsPeerTest),nameof(Focus));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(VcsKit),"DemolitionInput"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(VcsLink),"Tick"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),
            typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Emit)));
        hooks.Patch(AccessTools.Method(typeof(Missile),"Detonate"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Detonate)));
        hooks.Patch(AccessTools.Method(typeof(VcsGrenadeEffects),"Blast"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Flash)));
        // The check-only probe compiler may still target a previous stage.
        // Leave that stage's other fixtures untouched until the next build.
        var sync=AccessTools.TypeByName("NOInfantry.Squads.VcsEquipmentSync");
        if(sync!=null)
        {
            hooks.Patch(AccessTools.Method(sync,"Send"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(HoldReady)),
                postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(SentReady)));
            hooks.Patch(AccessTools.Method(typeof(VcsCharges),"Receive"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(EarlyCase)));
            hooks.Patch(AccessTools.Method(typeof(VcsSupply),"Resolve"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(LoadingGun)));
            hooks.Patch(AccessTools.Method(typeof(VcsGrenades),"Receive"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(SmokeReport)));
            hooks.Patch(AccessTools.Method(typeof(VcsGrenades),"Detonate"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(GrenadeEvent)));
        }
        hooks.Patch(AccessTools.Method(typeof(VcsSupply),"Receive"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(EarlyBelt)));
        Application.logMessageReceived+=CheckLog;
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=CheckLog;
        hooks?.UnpatchSelf();probe=null;
    }
    // Only the private late join scene delays these client prerequisites.
    // The host never receives a fabricated case, weapon or inventory packet.
    static bool HoldReady(bool __0)
    {
        if(!probe||!Late||__0)return true;
        // The process may load faster or slower than the host. Open this
        // gate only after the scenario has observed an actual mature screen.
        if(!probe.requested&&probe.step.Value!=35)return false;
        if(probe.delayUntil<=0)probe.delayUntil=Time.unscaledTime+2.5f;
        return Time.unscaledTime>=probe.delayUntil;
    }
    static void SentReady(bool __0,bool __result)
    {
        if(!probe||!Late||!__result)return;
        if(__0)probe.refreshes++;
        else probe.requested=true;
    }
    static void EarlyCase(byte[] __0)
    {
        if(probe&&!probe.requested&&__0!=null&&__0.Length==45)probe.early++;
    }
    static void EarlyBelt(byte[] __0)
    {
        if(probe&&!probe.requested&&__0!=null&&__0.Length==25)probe.early++;
    }
    static bool CrossesSmoke(GlobalPosition ground)
    {
        var eye=ground.ToLocalPosition()+Vector3.up*2;
        return VcsGrenades.Blocked(eye-Vector3.right*12,eye+Vector3.right*12);
    }
    static void GrenadeEvent()
    {
        if(probe&&Late&&!NetworkManagerNuclearOption.i.Server.Active)probe.liveReports++;
    }
    static void SmokeReport(byte[] __0)
    {
        var q=probe;
        if(!q||!Late||__0==null)return;
        if(!q.requested)q.early++;
        if(__0.Length==30){q.liveReports++;return;}
        q.smokePackets++;
        if(q.smokePackets!=1||__0.Length!=24)return;
        q.smokeId=BitConverter.ToUInt32(__0,4);
        q.smokePoint=new GlobalPosition(BitConverter.ToSingle(__0,8),BitConverter.ToSingle(__0,12),BitConverter.ToSingle(__0,16));
        q.smokeAge=MissionManager.i.MissionTime-BitConverter.ToSingle(__0,20);
        q.smokeEnd=Time.time+26-q.smokeAge;
        q.blockedOnArrival=CrossesSmoke(q.smokePoint);
    }
    static bool LoadingGun()
    {
        if(!probe||!Late||probe.refreshes>0)return true;
        probe.unresolved++;return false;
    }
    static void CheckLog(string text,string trace,LogType type)
    {
        if(probe&&text.Contains("Can't remove Light")&&text.Contains("UniversalAdditionalLightData"))
        {++probe.errors;probe.reason=text;}
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        foreach(var row in rows)row.Remove("mounts");
    }
    static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    static void Emit(MissileDefinition __0,Vector3 __1,Unit __4,Missile __result)
    {
        if(!probe||!__0||__0!=InfantryProjectiles.Charge||!__result||!__result.IsServer)return;
        ++probe.rounds;
        if(probe.seen==32){probe.legacyRound=__result;probe.legacyLaunch=Time.time;}
        if(!probe.moved||!__4||__4!=probe.carrier)return;
        // The native spawn happens before the passive case is retired.
        // Compare its real position and target with the live attachment.
        var cases=(IEnumerable)AccessTools.Field(typeof(VcsCharges),"placed").GetValue(null);
        foreach(var c in cases)
        {
            var t=c.GetType();
            if((Unit)AccessTools.Field(t,"Unit").GetValue(c)!=__4)continue;
            var at=(Vector3)AccessTools.Property(t,"Point").GetValue(c);
            if((at-__1).sqrMagnitude<.0001f)probe.carrierSpawn=true;
        }
    }
    static void Detonate(Missile __instance)
    {
        if(!probe||!__instance||!__instance.IsServer||__instance.definition!=InfantryProjectiles.Charge)return;
        ++probe.impacts;
        if(probe.legacyRound==__instance)probe.legacyDelay=Time.time-probe.legacyLaunch;
    }
    // A literal slash in a Unity object name is treated as a hierarchy path
    // by GameObject.Find. Inspect the active light component itself instead.
    static Light FindFlash()=>UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
        .FirstOrDefault(l=>l&&l.name=="VCS / fragmentation flash");
    static void Flash()
    {
        var q=probe;
        if(!q)return;
        q.lastFlash=Time.time;q.blastCount++;
        q.lightAtBurst=FindFlash();
        q.flashAtBurst=q.lightAtBurst?q.lightAtBurst.gameObject:null;
        q.dustAtBurst=q.flashAtBurst&&q.flashAtBurst.transform.parent?
            q.flashAtBurst.transform.parent.gameObject:null;
        q.sawLight=q.lightAtBurst&&q.lightAtBurst.enabled&&q.lightAtBurst.type==LightType.Point&&
            q.lightAtBurst.range>0&&q.lightAtBurst.intensity>0&&q.dustAtBurst;
    }

    // The headless peer has no devices. Supply intent before the ordinary
    // VcsLink packet. Never inject server inventory, feedback or charge state.
    static void Device(ref VcsInput __0)
    {
        var q=probe;
        if(!q||!q.ready||!VcsLink.Local)return;
        if(VcsLink.Local==q.station)
        {
            var feed=q.Feed;
            var input=new VcsInput{Slot=2,Yaw=28,Pitch=-6};
            if(feed!=null&&feed.Deployed)
            {
                if(q.seen==2)input.Fire=VcsLink.Shots<3;
                if(q.seen==4)input.Fire=VcsLink.Shots<q.baseline+2;
                if(q.seen==5||q.seen==7)
                {
                    if(!feed.Open)input.Fire=true;
                    else if(feed.Stage==0){input.Handle=1;input.Breech=feed.Serial;input.Stroke=117;}
                }
                if(q.seen==8)
                {
                    if(feed.Open&&feed.Stage<4)
                    {input.Handle=(byte)(feed.Stage+1);input.Breech=feed.Serial;input.Stroke=255;}
                    else if(!feed.Open)input.Fire=true;
                }
            }
            __0=input;return;
        }
        if((q.seen==30||q.seen==32)&&q.Demo)
        {
            __0.Yaw=q.wallBearing;__0.Pitch=q.wallPitch;__0.Y=q.approach?1:0;__0.X=0;
            return;
        }
        if(q.host&&!q.peerHost)return;
        if(q.Demo||q.Radio)
        {
            var input=new VcsInput{Slot=1,Yaw=90,Pitch=71};
            if(q.seen==34&&q.Radio){input.Slot=7;input.Pitch=14;}
            if(q.seen==14||q.seen==15){input.Yaw=q.vehicleYaw;input.Pitch=q.vehiclePitch;}
            __0=input;
        }
    }

    static void Assert(bool condition,string text)
    {if(!condition)throw new InvalidOperationException(text);}
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"step",seen},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""},
        {"alone",alone},{"requested",requested},{"early",early},{"unresolved",unresolved},{"refreshes",refreshes},
        {"corrected",Corrected},{"bounded",refreshes>=1&&refreshes<=4},{"denied",denied},
        {"smokeReady",smokeReady},{"smokeAge",smokeAge},{"smokePackets",smokePackets},
        {"smokeCleared",smokeCleared},{"liveReports",liveReports},
        {"parked",Parked},{"atGun",AtGun},{"shots",gunner==null?0:VcsLink.ShotsFor(gunner)},{"more",seen==4&&VcsLink.Shots>=baseline+2},
        {"loaded",gun?gun.GetAmmoLoaded():0},{"total",Total},{"full",gun&&Total==gun.GetFullAmmo()},
        {"delivered",during},{"stable",installed},{"timer",mid},{"open",Feed!=null&&Feed.Open},
        {"progress",Feed==null?0:(int)Feed.Progress},{"free",!VcsLink.Local&&!VcsLink.Pending},
        {"demo",Demo},{"radio",Radio},{"equipped",VcsKit.Slot==1&&VcsKit.DrawTime<=0&&VcsKit.CanPlant},
        {"stock",VcsLink.Ammo},{"surface",VcsKit.Surface??""},{"aimed",aimed},{"attached",attached},
        {"moved",moved},{"carrierSpawn",carrierSpawn},{"carrierLost",moved&&(!carrier||carrier.disabled)},
        {"primed",primed},{"sprinting",sprinting},{"blast",blastCount},{"shortFlash",shortFlash},
        {"sawLight",sawLight},{"noLight",sawLight&&!lightAtBurst&&!flashAtBurst&&shortFlash},
        {"dustAlive",dustAtBurst&&dustAtBurst.activeInHierarchy},{"movedPrimed",movedPrimed},
        {"belt",loadedBefore},{"initialStock",initialStock},{"delta",deltaStock},{"strokeHeld",timedStroke},
        {"notices",notifications},{"partialLoaded",partialLoaded},
        {"spentFinal",shortRun&&partialLoaded&&Feed!=null&&Feed.Exhausted&&Total==0&&gun.ammo==0&&VcsLink.ShotsFor(gunner)==ShortBelt+3},
        {"validTrigger",VcsLink.Local&&(Demo||Radio)&&VcsLink.Ammo>0&&VcsLink.Ammo<=20},
        {"wallReady",wallInReach},{"wallRange",wallDistance},{"wallAttachment",remoteOnWall},
        {"wallHit",wallHit},{"timedHit",timedHit},{"timed",VcsKit.Timed},{"legacy",legacyRunning},
        {"wallBefore",wallHealth},{"wallNow",wallHealth>0?Integrity:0},{"legacyDelay",legacyDelay},{"expectedDelay",expectedDelay},
        {"caseload",VcsCharges.Total},{"mine",VcsCharges.Count},{"rounds",rounds},{"impacts",impacts},
        {"planting",VcsKit.Planting},{"paid",Demo&&charged-VcsLink.Ammo==VcsCharges.Count},
        {"fragReady",VcsKit.Slot==6&&VcsKit.DrawTime<=0},{"spent",Radio&&fragBefore>0&&VcsGrenades.Count(radio.Members[0],6)==fragBefore-1}
    };

    void Find()
    {
        if(!Parked||!GameManager.GetLocalPlayer<Player>(out var player)||!player.HQ)return;
        host=NetworkManagerNuclearOption.i.Server.Active;
        bool Eligible(Squad s)=>s&&s.Initialized&&s.Vehicle&&s.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(s,player);
        var demo=Squad.Live.Where(s=>Eligible(s)&&s.Spec.Key=="SOLO_DEMOLITION")
            .OrderBy(s=>s.transform.position.ToGlobalPosition().x).ThenBy(s=>s.transform.position.ToGlobalPosition().z).ToArray();
        if(demo.Length<4){reason="Waiting for demolition teams "+demo.Length;return;}
        station=Squad.Live.FirstOrDefault(s=>Eligible(s)&&s.Spec.Key=="MG_TEAM");
        if(!station)return;
        // The local host uses Alpha in SP. In MP the host first takes
        // Bravo. Each player later changes to a different radio operator.
        team=demo[2];radio=demo[0];other=demo[3];otherRadio=demo[1];
        if(!carrier)carrier=UnityEngine.Object.FindObjectsByType<GroundVehicle>(FindObjectsSortMode.None).FirstOrDefault(v=>
            v&&v.definition&&v.definition.jsonKey=="6x6_1_APC"&&v.NetworkHQ==player.HQ);
        if(!carrier){reason="Waiting for carrier";return;}
        if(start==0)
        {
            start=Time.unscaledTime;
            if(host){foreach(var s in demo)NavigationPolicy.Hold(s);NavigationPolicy.Hold(station);}
        }
        if(Time.unscaledTime-start<2)return;
        gunner=station.Members[0];gun=gunner.Weapon as Gun;
        Assert(gun&&gunner.Role==Role.MachineGun,"No .50 crew weapon");
        Assert(team.Members[0].Secondary is DemolitionWeapon d&&d.ammo>=2,"Need at least two issued demolition charges");
        ready=true;reason="";
    }
    Squad other,otherRadio;

    // This private fixture starts the operator with only twelve rounds and
    // no spares. Both subsequent deliveries use the real station and reload.
    void ShortRun()
    {
        Assert(host&&AtGun&&!Feed.Open&&!Feed.Waiting,"Operator must be at a ready station");
        Assert(F.Get<int>(gun,"magazineCapacity")>=ShortBelt&&VcsLink.ShotsFor(gunner)==0,"Expected a fresh belt");
        F.Set(gun,"magazines",0);F.Set(gun,"bulletsLoaded",ShortBelt);gun.ammo=ShortBelt;
        gunner.Turret.GetWeaponStation().AccountAmmo();
        station.PushWeaponState=true;SquadNet.Dirty=true;
        shortRun=true;
    }
    void AuditedDelivery(WeaponStation ws,int addition,bool loading)
    {
        var driver=VcsMotor.Driver(gunner);
        Assert(driver!=null&&(loading||driver.Pulling&&driver.Input.Fire),"Trigger was not held during delivery");
        var turret=gunner.Turret;
        var axis=driver.Muzzle.rotation;
        bool pulling=driver.Pulling,enabled=turret.enabled;
        float queued=F.Get<float>(gun,"queuedBullets");
        bool consistent=true;
        int callbacks=0;
        void Observe(){callbacks++;consistent&=ws.Reloading==loading;}
        ws.OnUpdated+=Observe;
        try{ws.Rearm(addition);}
        finally{ws.OnUpdated-=Observe;}
        notifications+=callbacks;
        Assert(callbacks==1&&consistent,"Delivery published duplicate or false reload notifications");
        Assert(gunner.Turret==turret&&turret.enabled==enabled&&turret.GetWeaponStation()==ws&&
            Quaternion.Angle(axis,driver.Muzzle.rotation)<.1f,"Delivery changed the turret or aim");
        Assert(driver.Pulling==pulling&&F.Get<float>(gun,"queuedBullets")==queued,"Delivery interrupted queued fire");
        if(!loading)deliveryAt=Time.time;
    }

    void Supply(bool loading)
    {
        var b=Feed;int loaded=F.Get<int>(gun,"bulletsLoaded");
        float remaining=F.Get<float>(gun,"timeUntilReload");
        int serial=b.Serial;byte progress=b.Progress,stage=b.Stage;
        bool open=b.Open;int total=Total;
        Assert(total<gun.GetFullAmmo(),"Expected a deficit before station rearm");
        Assert(loading?remaining>0&&loaded==0&&open&&progress>0:loaded>0&&!open&&remaining<=0,"Unexpected service state");
        var ws=gunner.Turret.GetWeaponStation();
        Assert(ws!=null&&ws.Weapons.Contains(gun),"Native weapon station missing");
        int addition=loading?1:shortRun?2:gun.GetFullAmmo()-total;
        // Exercise the exact native station callback used by Unit.RpcRearm.
        if(shortRun)AuditedDelivery(ws,addition,loading);
        else ws.Rearm(addition);
        Assert(Total==total+addition&&gun.ammo==Total,"Received rounds changed or were counted twice");
        Assert(loaded==F.Get<int>(gun,"bulletsLoaded"),"Station changed the loaded belt");
        Assert(Mathf.Abs(remaining-F.Get<float>(gun,"timeUntilReload"))<.0001f,"Timer was reset");
        Assert(b.Serial==serial&&b.Stage==stage&&b.Progress==progress&&b.Open==open,"Service stroke reset");
        if(loading)
        {
            Assert(ws.Reloading,"Station hid a running reload");mid=true;
            timeDuring=Time.time;midStage=stage;midSerial=b.Serial;midProgress=progress;
        }
        else
        {
            during=true;afterReceipt=Time.frameCount;loadedBefore=loaded;
            initialStock=total;deltaStock=Total-total;
        }
    }

    void Sight()
    {
        if(!team||!carrier||!team.Members[0].Part)return;
        var eye=team.Members[0].Part.transform.position+Vector3.up*1.62f;
        Vector3 flat=carrier.transform.position-eye;flat.y=0;
        float heading=Mathf.Atan2(flat.x,flat.z)*Mathf.Rad2Deg;
        for(int i=0;i<5;i++)
        {
            float pitch=10+i*8;
            var direction=Quaternion.Euler(pitch,heading,0)*Vector3.forward;
            if(!Physics.Raycast(eye,direction,out var hit,3.15f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)||
               WalkSurface.Owner(hit.collider)!=carrier)continue;
            aimed=true;vehicleYaw=heading;vehiclePitch=pitch;return;
        }
        reason="No vehicle contact at "+flat.magnitude+" m horizontal";
    }
    void Inspect()
    {
        if(!carrier||VcsCharges.Total==0||moved)return;
        var list=(IEnumerable)AccessTools.Field(typeof(VcsCharges),"placed").GetValue(null);
        foreach(var c in list)
        {
            var t=c.GetType();
            if((Unit)AccessTools.Field(t,"Unit").GetValue(c)!=carrier)continue;
            var world=(Vector3)AccessTools.Property(t,"Point").GetValue(c);
            var model=(GameObject)AccessTools.Field(t,"Model").GetValue(c);
            if(!GameManager.IsHeadless)
                Assert(model&&(model.transform.position-world).sqrMagnitude<.25f,"Visual case detached from host vehicle");
            var point=carrier.transform.InverseTransformPoint(world);
            if(!attached){anchor=point;initialCarrier=carrier.transform.position.ToGlobalPosition();attached=true;}
            Assert((point-anchor).sqrMagnitude<.25f,"Attachment drifted in vehicle coordinates");
            moved=(carrier.transform.position-initialCarrier.ToLocalPosition()).sqrMagnitude>16;
        }
    }
    // Private wall fixture. The only authored scene change is a genuine
    // hostile pillbox for each test. The planter walks up under VcsLink.
    Squad original;
    Building wall;
    bool approach,wallInReach,remoteOnWall,wallHit,timedHit,legacyRunning;
    float wallBearing,wallPitch,wallDistance,wallHealth,legacyLaunch,legacyDelay;
    Missile legacyRound;
    float expectedDelay;
    int wallBaseline,stockBefore;
    float Integrity
    {
        get
        {
            if(!wall||wall.disabled)return 0;
            float hp=0;
            foreach(var part in wall.GetAllParts())
                if(part&&!part.IsDetached())hp+=Mathf.Max(0,part.hitPoints);
            return hp;
        }
    }
    void Wall(bool legacy)
    {
        Assert(host,"Wall test requires authority");
        if(!legacy)original=team;
        team=legacy?original:other;
        var own=team.Vehicle.HQ.Value as FactionHQ;
        var hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase)
            .Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
        Assert(hostile,"Missing hostile HQ");
        station.HoldFire=team.HoldFire=true;
        foreach(var turret in carrier.GetComponentsInChildren<Turret>(true))turret.SetStowed(true);
        var point=team.Members[0].Part.transform.position+Vector3.right*8.15f;
        Assert(WalkSurface.GroundNear(point,team.Vehicle,null,.03f,18,18,out var ground),"No pillbox footing");
        wall=FieldDefenses.Spawn(1,team,ground) as Building;
        Assert(wall,"Missing native pillbox");
        wall.HQ.Value=hostile;
        Physics.SyncTransforms();
        approach=true;wallBaseline=impacts;wallInReach=false;wallHealth=0;
        stockBefore=team.Members[0].Secondary.ammo;
        wallBearing=90;wallPitch=4;
        VcsLink.Take(team,0);
    }
    void WalkToWall()
    {
        if(wallInReach||!Demo||!wall||wall.disabled)return;
        if(wallHealth<=0)wallHealth=Integrity;
        var eye=team.Members[0].Part.transform.position+Vector3.up*1.62f;
        var delta=wall.transform.position-eye;
        float heading=Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg;
        float nearest=100;
        for(int i=0;i<9;i++)
        {
            var dir=Quaternion.Euler(i*4,heading,0)*Vector3.forward;
            if(Physics.Raycast(eye,dir,out var contact,12f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)&&
                WalkSurface.Owner(contact.collider)==wall&&contact.distance<nearest)
            {nearest=contact.distance;wallPitch=i*4;}
        }
        wallBearing=heading;wallDistance=nearest;
        if(nearest==100)
        {
            if(delta.sqrMagnitude<25)throw new InvalidOperationException("No contact with native wall");
            return;
        }
        if(nearest<=2.46f)
        {
            wallInReach=true;approach=false;
            Assert(wallHealth>0&&BuildingDamage.CanDamage(team.Members[0].Secondary,wall),"Expected damageable building");
        }
    }
    void WallStatus()
    {
        if(seen==30||seen==32)
        {
            WalkToWall();
            if(Demo){Vcs.Yaw=wallBearing;Vcs.Pitch=wallPitch;}
        }
        if(seen==30&&wallInReach&&VcsCharges.Count==1&&!remoteOnWall)
        {
            var list=(IEnumerable)AccessTools.Field(typeof(VcsCharges),"placed").GetValue(null);
            foreach(var c in list)
            {
                if((Unit)AccessTools.Field(c.GetType(),"Unit").GetValue(c)!=wall)continue;
                var point=(Vector3)AccessTools.Property(c.GetType(),"Point").GetValue(c);
                var model=(GameObject)AccessTools.Field(c.GetType(),"Model").GetValue(c);
                Assert(model&&(model.transform.position-point).sqrMagnitude<.01f,"No wall case at contact");
                Assert(rounds==0&&impacts==0&&Integrity>0,"Damage before the remote command");
                Assert(team.Members[0].Secondary.ammo==stockBefore-1,"Remote placement did not consume one charge");
                remoteOnWall=true;
            }
        }
        if(seen==32&&!legacyRunning&&rounds==2)
        {
            Assert(VcsCharges.Count==0&&impacts==1,"Timed placement changed remote inventory");
            Assert(legacyRound&&legacyRound.targetID==wall.persistentID&&legacyRound.ownerID==team.Vehicle.persistentID,
                "Timed projectile lost the planter or target");
            Assert(team.Members[0].Secondary.ammo==stockBefore-1,"Timed placement did not consume one charge");
            // NOInfantry extends the minimum fuse to cover the configured withdrawal.
            // Observe the armed deadline and actual detonation without changing either.
            expectedDelay=Mathf.Max(DemolitionFuse.Delay,Demolition.WithdrawalDistance/
                Mathf.Max(1f,NOInfantry.Squads.Plugin.MoveSpeed.Value)*1.5f+8f);
            var fuse=legacyRound.GetComponent<DemolitionFuse>();
            Assert(fuse&&Mathf.Abs(F.Get<float>(fuse,"expires")-legacyLaunch-expectedDelay)<.15f,
                "Native withdrawal deadline changed");
            legacyRunning=true;
        }
        if((seen==31||seen==33)&&impacts>wallBaseline&&Integrity<wallHealth)
        {
            if(seen==31)wallHit=true;
            else if(!timedHit)
            {
                Assert(Mathf.Abs(legacyDelay-expectedDelay)<.3f,"Legacy wall fuse fired outside its native delay");
                timedHit=true;
            }
        }
    }
    // Host execution starts while the runner is still starting the second
    // process. Use actual VCS leases and station delivery for the initial state.
    void PrepareJoin()
    {
        if(seen==0){peerHost=true;Action(1);}
        else if(seen==1&&AtGun)Action(2);
        else if(seen==2&&VcsLink.ShotsFor(gunner)>=3&&Time.timeSinceLevelLoad-F.Get<float>(gun,"lastFired")>.45f)Action(3);
        else if(seen==3&&installed&&Corrected)Action(10);
        else if(seen==10&&Demo&&VcsMotor.Driver(team.Members[0]) is VcsMotor.Drive d&&d.Slot==1&&
            d.Input.Pitch>70&&Time.time>=d.ReadyAt)Action(12);
        else if(seen==12&&VcsCharges.Count==1){plantedAt=Time.time;Action(14);}
        else if(seen==14&&aimed&&Time.time-plantedAt>1.7f)Action(15);
        else if(seen==15&&VcsCharges.Count==2&&attached)
        {
            alone=!SquadNet.HasRemotePeers&&GameManager.GetLocalPlayer<Player>(out var me)&&
                !UnityEngine.Object.FindObjectsByType<Player>(FindObjectsSortMode.None).Any(p=>p&&p!=me);
            Assert(alone,"Second player was already connected before pre-join state was established");
            Action(17);
        }
    }
    // The host throws one issued smoke grenade while the client's VCS
    // handshake is held. Inspect the production cloud, including its view on
    // the rendering host and first-frame visibility on the headless client.
    void SmokeStatus()
    {
        if(smokeCleared)return;
        if(host&&seen==34&&!smokeThrown&&Radio&&VcsMotor.Driver(radio.Members[0]) is VcsMotor.Drive d&&
           d.Slot==7&&Time.time>=d.ReadyAt)
        {
            smokeBefore=VcsGrenades.Count(radio.Members[0],7);
            Assert(smokeBefore>0,"Host has no smoke grenade");
            VcsTools.Throw(radio,7,101);
            smokeThrown=true;
        }
        if(screens==null)
        {
            if(!VcsGrenades.HasSmoke)return;
            screens=(IList)AccessTools.Field(typeof(VcsGrenades),"smoke").GetValue(null);
            Assert(screens.Count==1,"Expected a single screen");
            var cloud=screens[0];var type=cloud.GetType();
            var point=(GlobalPosition)AccessTools.Field(type,"Ground").GetValue(cloud);
            float startTime=(float)AccessTools.Field(type,"Start").GetValue(cloud);
            if(host)
            {
                Assert(smokeThrown&&VcsGrenades.Count(radio.Members[0],7)==smokeBefore-1,"Expected one issued smoke grenade");
                smokeView=(GameObject)AccessTools.Field(type,"View").GetValue(cloud);
                smokePoint=point;smokeEnd=startTime+26;
            }
            else
            {
                Assert(smokeId!=0&&smokeId==(uint)AccessTools.Field(type,"Id").GetValue(cloud)&&
                    (point.ToLocalPosition()-smokePoint.ToLocalPosition()).sqrMagnitude<.01f,"Wrong recovered cloud");
                Assert(blockedOnArrival&&smokeAge>=2.9f&&smokeAge<22&&Mathf.Abs(startTime+26-smokeEnd)<.2f,
                    "Smoke did not resume at its authoritative age with instant concealment");
            }
        }
        if(!VcsGrenades.HasSmoke)
        {
            Assert(smokeReady&&!CrossesSmoke(smokePoint)&&Mathf.Abs(Time.time-smokeEnd)<.65f,
                "Smoke outlived its original deadline or left a blocked sightline");
            smokeCleared=true;return;
        }
        Assert(screens.Count==1,"Refresh duplicated the concealment cloud");
        if(smokeReady||Time.time<smokeEnd-22.7f)return;
        Assert(CrossesSmoke(smokePoint),"Developed screen left an open sightline");
        if(!GameManager.IsHeadless&&host)
            Assert(smokeView&&smokeView.GetComponent<ParticleSystem>().particleCount>0,"Missing rendered smoke");
        smokeReady=true;
    }
    void Action(int action)
    {
        seen=action;
        switch(action)
        {
            case 1:VcsLink.Take(station,0);break;
            case 3:if(host)Supply(false);break;
            case 4:baseline=VcsLink.Shots;break;
            case 6:VcsLink.Release();break;
            case 7:ShortRun();break;
            case 10:VcsLink.Take(team,0);break;
            case 11:peerHost=true;team=other;radio=otherRadio;VcsLink.Take(team,0);break;
            case 12:case 13:VcsTools.PlantRemote(team,0);break;
            case 14:Sight();break;
            case 15:VcsTools.PlantRemote(team,carrier.persistentID.Id);break;
            case 16:
                Assert(host&&attached,"Missing attached charge");
                carrier.SetHoldPosition(false);
                var desired=carrier.transform.position+carrier.transform.forward*43;
                Assert(SquadCommandUI.TryMapGround(desired.ToGlobalPosition(),out var destination),"No drive route");
                carrier.UnitCommand.SetDestination(destination,true,false);break;
            case 17:VcsLink.Take(radio,0);break;
            case 18:case 19:case 20:VcsTools.Trigger(radio);break;
            case 21:radio=otherRadio;VcsLink.Take(radio,0);break;
            case 24:fragBefore=VcsGrenades.Count(radio.Members[0],6);break;
            case 25:VcsLink.Release();break;
            case 30:case 32:Wall(action==32);break;
            case 31:case 33:VcsLink.Take(radio,0);break;
        }
    }
    void LateUpdate()
    {
        if(!probe||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!ready){Find();return;}
            if(Late&&host&&step.Value==0)PrepareJoin();
            else if(step.Value!=seen)Action(step.Value);
            if(Late&&!host&&seen==18&&Vcs.Notice=="No remote charges deployed")denied=true;
            if(AtGun&&host)
            {
                if(shortRun&&!during&&VcsLink.ShotsFor(gunner)>=3)Supply(false);
                if(shortRun&&during&&!installed)
                {
                    int spent=loadedBefore-F.Get<int>(gun,"bulletsLoaded");
                    Assert(!Feed.Open&&!Feed.Waiting&&Total==initialStock+deltaStock-spent,"Delivery disturbed the firing belt");
                    Assert(Time.time-deliveryAt<1.6f,"Continuous fire stalled after delivery");
                    if(spent>=3)installed=true;
                }
                if(!shortRun&&during&&!installed&&Time.frameCount-afterReceipt>=12)
                {
                    Assert(!Feed.Open&&!Feed.Waiting&&Total==gun.GetFullAmmo(),"Resupply opened the cover or blocked the gun");
                    installed=true;
                }
                if(shortRun&&mid&&!partialLoaded&&F.Get<float>(gun,"timeUntilReload")<=0)
                {
                    Assert(Feed.Open&&F.Get<int>(gun,"bulletsLoaded")==3&&F.Get<int>(gun,"magazines")==0&&
                        gun.ammo==3&&Total==3,"The last partial belt did not retain exactly the three delivered rounds");
                    partialLoaded=true;
                }
                if(!mid&&Feed.Open&&Feed.Progress>20)Supply(true);
                if(mid&&!timedStroke&&Time.time-timeDuring>.21f)
                {
                    Assert(Feed.Open&&Feed.Serial==midSerial&&Feed.Stage==midStage&&Feed.Progress>=midProgress,
                        "Next station update interrupted the service gesture");
                    timedStroke=true;
                }
            }
            if(Demo||Radio)
            {
                if(Demo&&charged==0)charged=team.Members[0].Secondary.ammo;
                if(seen==14&&!aimed)Sight();
                Vcs.Yaw=seen==14||seen==15?vehicleYaw:seen==24?0:90;
                Vcs.Pitch=seen==14||seen==15?vehiclePitch:seen==24?-8:71;
            }
            if(seen>=30&&seen<=33)WallStatus();
            if(Late)SmokeStatus();
            Inspect();
            if(VcsGrenades.Charging&&Radio&&seen==24)
            {
                if(!primed){readyAt=VcsLink.Feet.ToGlobalPosition();armTime=Time.time;}
                primed=true;sprinting|=Vcs.Current.Sprint;
                Assert(VcsGrenades.Power>=power-.001f,"Power reset during movement");
                power=VcsGrenades.Power;
                var d=VcsLink.Feet-readyAt.ToLocalPosition();
                movedPrimed|=Vcs.Current.Sprint&&Time.time-armTime>.25f&&d.x*d.x+d.z*d.z>.25f;
            }
            if(lastFlash>0&&!shortFlash&&Time.time-lastFlash>.23f)
            {
                Assert(!lightAtBurst&&!flashAtBurst&&!FindFlash(),"Point light outlived its flash");
                shortFlash=true;
            }
        }
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
}
