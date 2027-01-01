using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

// Agentic-only private scenario. No test hooks are linked into the expansion.
// The six teams and the parked helicopter are actual units from the mission.
[BepInPlugin("leo.vcs.battery","VCS crewed emplacement probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed partial class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest running;
    readonly PullCheck pull=new();
    Harmony hooks;
    ConfigEntry<bool> gunline,shellTracking;
    static bool victory;
    static void CheckFinish(object __instance)
    {
        var saved=AccessTools.Field(__instance.GetType(),"SavedOutcome").GetValue(__instance);
        string name=(string)AccessTools.Field(saved.GetType(),"UniqueName").GetValue(saved);
        victory=name=="Finish";
        Debug.Log($"FAR native conclusion {name}");
    }
    bool ranged,disabled;
    float rangeScan;
    GroundVehicle farTarget;
    void CheckRange(Player player)
    {
        if(ranged)
        {
            if(!disabled&&(!farTarget||farTarget.disabled))
            {
                disabled=true;
                Logger.LogInfo($"FAR target disabled t={Time.time:F1} shells={shots}");
            }
            return;
        }
        if(!station||!VcsFirePanel.Open||Time.time<rangeScan)return;
        rangeScan=Time.time+.35f;
        foreach(var u in NativeContacts.For(player.HQ))
        {
            if(!(u is GroundVehicle candidate)||!candidate||candidate.disabled||
                !candidate.definition||candidate.definition.jsonKey!="Truck2-M"||
                !IndirectFire.IsTarget(player.HQ,candidate)||!player.HQ.TryGetKnownPosition(candidate,out var known))continue;
            float distance=Vector3.Distance(field.transform.position,known.ToLocalPosition());
            if(distance<10000||distance>30000)continue;
            VcsFirePanel.Designate(known);
            farTarget=AccessTools.Field(typeof(VcsFirePanel),"selected").GetValue(null) as GroundVehicle;
            if(!farTarget)continue;
            ranged=true;
            Logger.LogInfo($"FAR crew selected {farTarget} at {distance:F0} m t={Time.time:F1}");
            break;
        }
    }
    ConfigEntry<int> request,resume,flightCount;
    int ProgramSize=>Mathf.Clamp(flightCount.Value,1,7);
    int peakFlights,cycles,delivered;
    bool FourLive=>peakFlights>=4;
    Aircraft plane;
    Squad team;
    Member gunner;
    Member[] members;
    FieldWeapon field;
    Weapon weapon;
    Unit tank;
    ulong owner;
    uint token;
    int profile,done,errors,faults,ammo,initial,spent,shots,firstBurst,firstBelt,lockState;
    float parked,stable,reportAt,pitch,yaw,lastShot,waitSince;
    bool ready,station,locked,ordered,servicing,cycled,canReturn,empty,blocked;
    string reason="";
    bool Howitzer=>profile==6;
    bool MissileTest=>profile==5;
    bool ShortFeed=>profile==3;
    bool Portable=>profile==1||profile==2;
    bool Controlling=>team&&VcsLink.Local==team&&VcsLink.Index==0&&VcsView.Active&&
        team.Mode==SquadMode.Ground&&team.Members[0]==gunner&&VcsMotor.Driver(gunner)!=null;
    bool Nearby=>!Portable&&this.field&&Controlling&&VcsKit.Nearby==this.field;
    bool Assigned
    {
        get
        {
            if(Portable)return Emplacements.Deployed(team,gunner,team.WalkingSpeed)&&
                !team.HasDestination&&!team.HoldFire;
            var a=FieldOperators.For(gunner);
            return a!=null&&a.Ready&&!a.Returning&&a.Field==this.field&&a.Slot==0&&this.field&&this.field.Operating&&this.field.CanFire;
        }
    }
    int Stock=>weapon is Gun gun?SquadSupply.GunAmmo(gun):ShortAT.Remaining(weapon);
    int Belt=>weapon?weapon.GetAmmoLoaded():-1;
    bool Settled=>Howitzer||Mathf.Abs(Vcs.Pitch-pitch)<.24f&&Mathf.Abs(Mathf.DeltaAngle(Vcs.Yaw,yaw))<.24f;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"shellMoving",probe?.Moving??false},{"shellGone",probe?.Ended??false},{"shellFrames",probe?.Samples??0},
        {"shellTravel",probe?.Distance??0f},{"shellError",probe?.MaxError??0f},
        {"detail",VcsFirePanel.Detail&&VcsFirePanel.Span<=1600&&VcsFirePanel.TargetSet&&
            farTarget&&ReferenceEquals(AccessTools.Field(typeof(VcsFirePanel),"selected").GetValue(null),farTarget)&&
            VcsFirePanel.TargetLabel==farTarget.definition.unitName.Trim().ToUpperInvariant()&&
            Vector2.Distance(VcsFirePanel.Target,VcsFirePanel.Center)<.1f},
        {"overview",VcsFirePanel.Open&&!VcsFirePanel.Detail&&VcsFirePanel.Span>=16000&&VcsFirePanel.TargetSet},
        {"finish",victory},{"fourLive",FourLive},{"peakFlights",peakFlights},{"cycles",cycles},
        {"range",ranged},{"rangeHit",disabled},{"panel",VcsFirePanel.Open},{"salvo",VcsFirePanel.Salvo},
        {"clu",clu?.Active??false},{"cluEquipped",clu?.Equipped??false},{"cluFrames",clu?.Frames??0},
        {"cluZoom",clu?.Zoom??0},{"cluWhite",clu?.White??false},{"cluGain",clu?.Gain??0f},
        {"cluLive",clu?.Live??false},{"cluAdjusted",clu?.Adjusted??false},{"cluQuiet",clu?.Quiet??false},
        {"cluClosed",clu?.Closed??false},{"cluReopened",clu?.Reopened??false},{"cluCleared",clu?.Cleared??false},
        {"ready",ready},{"profile",profile},{"control",Controlling},{"near",Nearby},{"slot",VcsKit.Slot},{"ads",Vcs.Aim},
        {"following",VcsFollow.Active(team)},{"crew",field?field.ReadyCrew:0},{"station",station},{"lock",locked},{"sight",lockState},
        {"mission",ordered},{"rounds",ammo},{"fixtureBelt",initial-nativeReserves},{"preserved",nativeReserves>0&&ammo==nativeReserves},{"consumed",initial-ammo},{"initial",initial},{"belt",Belt},{"shots",shots},
        {"first",firstBurst},{"spent",spent},{"empty",empty},{"blocked",blocked},{"service",servicing},
        {"active",Active},{"step",Step},{"accepted",acceptedMask},{"partial",partialMask},{"strokes",completed},
        {"gesture",phase},{"photo",photo},{"cycle",cycled},{"return",canReturn},{"done",done},
        {"pulls",pull.Count},{"peaks",pull.PeakMask},{"turned",pull.MotionMask},{"returned",pull.ReturnMask},
        {"photos",pull.Images},{"peak",pull.Peak},{"turn",pull.Turn},{"framePull",pull.FramePull},{"rigClear",pull.Cleared},
        {"errors",errors},{"faults",faults},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        running=this;VcsCaptureFrame.Attach(gameObject);
        shellTracking=Config.Bind("Probe","ShellTracking",false,"Verify the live howitzer fire-control map against a spawned shell");
        gunline=Config.Bind("Probe","GunLine",false,"Check an authored 155 mm gun, including a real team and contacts");
        flightCount=Config.Bind("Probe","FlightCount",1,"Howitzer program size");
        request=Config.Bind("Probe","Station",0,"1 MG, 2 airborne AA, 3 PIVADS, 4 twin AA, 5 AT, 6 howitzer.");
        resume=Config.Bind("Probe","Resume",0,"Continue the pointer after the requested photo.");
        observeClu=Config.Bind("Probe","ObserveCLU",0,"1 enables rendered AT-145 sight checks.");
        hooks=new Harmony("leo.vcs.battery");
        var ending=AccessTools.TypeByName("NuclearOption.SavedMission.Outcomes.EndGameOutcome");
        hooks.Patch(AccessTools.Method(ending,"Complete"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CheckFinish)));
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(Controls));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
        foreach(var type in new[]{typeof(VcsDirectLoad),typeof(VcsHowitzer)})
            hooks.Patch(AccessTools.Method(type,"PollPointer"),
                transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(DragControls)));
        hooks.Patch(AccessTools.Method(typeof(Gun),"SpawnBullet"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Bullet)));
        hooks.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),
            typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Emission)));
        Application.logMessageReceived+=Log;
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=Log;
        hooks?.UnpatchSelf();if(running==this)running=null;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    void Log(string text,string trace,LogType kind)
    {
        if(profile==0||kind==LogType.Warning||kind==LogType.Log)return;
        if(faults++==0&&reason.Length==0)reason=text.Substring(0,Math.Min(132,text.Length));
    }
    static void Bullet(Gun __instance)
    {
        var q=running;
        if(q&&q.Controlling&&!q.MissileTest&&!q.Howitzer&&q.weapon==__instance)
        {q.shots++;q.lastShot=Time.time;}
    }
    static void Emission(MissileDefinition __0,Unit __4,Unit __5,Missile __result)
    {
        var q=running;
        if(!q||!q.Controlling||!q.field||__5!=q.field.Vehicle||!__result||!__result.IsServer)return;
        if(q.MissileTest&&q.tank&&__4==q.tank||q.Howitzer&&__0==InfantryProjectiles.HowitzerShell)
        {q.shots++;q.lastShot=Time.time;if(q.probe!=null)q.probe.Round=__result;}
    }
    static void Require(bool good,string message)
    {if(!good)throw new InvalidOperationException(message);}

    // Match each distinct crew to its own mission pad in world coordinates.
    static readonly int[] east={0,27937,27923,27884,27937,27884,27923};
    static readonly int[] north={0,-19355,-19320,-19320,-19320,-19355,-19355};
    static readonly int[] kind={-1,-1,-1,1,0,2,3};
    static Squad FindTeam(int id,Player player)
    {
        string key=id==1?"MG_TEAM":id==2?"PARA_AA":"CREWMEN";
        var pad=new GlobalPosition(east[id],139,north[id]);
        return Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Vehicle&&x.Spec.Key==key&&
            x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,player)&&
            ParaFlight.Horizontal(x.transform.position.ToGlobalPosition()-pad).sqrMagnitude<100);
    }
    void StartStation(int id,Player player)
    {
        Require(id>=1&&id<=6&&id>done,"Unexpected station request "+id);
        profile=id;team=FindTeam(id,player);
        if(Howitzer&&shellTracking.Value&&probe==null)probe=new ShellProbe(hooks);
        Require(team&&VcsRules.Leader(team)==0,"Missing leader on pad "+id);
        owner=team.CommandOwner;members=team.Members.ToArray();gunner=members[0];
        Require(members.Length==team.AliveCount&&members.Length==(id==2?5:3),"Incomplete squad on pad "+id);
        ResetGesture();
        station=locked=ordered=servicing=cycled=canReturn=empty=blocked=false;
        token=0;initial=spent=shots=firstBurst=firstBelt=lockState=0;
        stable=reportAt=lastShot=waitSince=0;
        tank=null;field=null;weapon=gunner.Weapon;
        yaw=12;pitch=-13;
        if(!gunline.Value){NavigationPolicy.Hold(team);team.HoldFire=false;}
        if(gunline.Value)
        {
            Require(Howitzer,"Wrong lane");
            field=FindObjectsOfType<FieldWeapon>().SingleOrDefault(f=>f&&f.Kind==3&&f.Vehicle&&f.Vehicle.NetworkHQ==player.HQ);
            Require(field&&field.Gun&&field.AssignedCrew==0,"Missing uncrewed gun");
            weapon=field.Armament;
        }
        else if(!Portable)
        {
            var site=gunner.Part.transform.position+Vector3.forward*5.25f;
            Require(WalkSurface.GroundNear(site,team.Vehicle,null,.04f,4f,4f,out var floor),"Missing field ground");
            field=FieldEmplacements.Spawn(kind[id],player.HQ,floor+Vector3.up*.09f,Quaternion.identity,player);
            Require(field&&field.Armament&&field.Kind==kind[id]&&field.AssignedCrew==0,"Incorrect or already crewed field gun");
            weapon=field.Armament;
        }
        else Require(Emplacements.CrewServed(team,gunner),"Expected a crew-served leader");
        Require(weapon,"Missing weapon on pad "+id);
        VcsLink.Take(team,0);
        Logger.LogInfo($"Pad {id} requested. Weapon {weapon.name} stock {Stock}.");
    }

    // Only the private PIVADS fixture shortens its *initial* belt. Its
    // normal reserves, original maximum, reload clock and actual gun survive.
    int nativeReserves;
    void ShortenInitialBelt()
    {
        var gun=(Gun)weapon;
        int capacity=F.Get<int>(gun,"magazineCapacity"),spares=F.Get<int>(gun,"magazines");
        Logger.LogInfo($"PIVADS native belt {Belt}/{capacity}, reserve magazines {spares}, total {Stock}.");
        Require(capacity==500&&Belt==capacity&&spares>=1&&Stock==(spares+1)*capacity,"Expected full native PIVADS belt and reserves");
        nativeReserves=Stock-Belt;
        F.Set(gun,"bulletsLoaded",3);gun.ammo=SquadSupply.GunAmmo(gun);
        var station=F.Get<WeaponStation>(gun,"weaponStation")??field.Turret.GetWeaponStation();
        station.AccountAmmo();station.AssessAmmo();
        Require(Stock==nativeReserves+3&&Belt==3,"PIVADS fixture accounting mismatch");
        Logger.LogInfo($"Private PIVADS start shortened from 500 to 3, all {spares} 500-round reserves unchanged.");
    }

    bool StageTarget(FactionHQ own)
    {
        if(!VcsStation.Eye(gunner,out var eye))return false;
        if(!tank)
        {
            var enemy=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase)
                .Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
            Require(enemy,"No opposing airbase in this mission");
            var prefab=Encyclopedia.i.vehicles.First(x=>x&&x.jsonKey=="MBT1").unitPrefab;
            foreach(float distance in new[]{195f,145f,275f})
            {
                foreach(float bearing in new[]{28f,55f,85f,-33f,-50f,-75f,117f,-124f})
                {
                    var aim=eye+Quaternion.Euler(0,bearing,0)*Vector3.forward*distance;
                    if(!WalkSurface.GroundNear(aim,team.Vehicle,null,.03f,18,18,out var floor)||
                       !WalkSurface.Free(floor,team.Vehicle,field.Vehicle)||
                       !ShotPath.Segment(eye,floor+Vector3.up*1.35f,field.Vehicle,null)||
                       !CombatSafety.FriendlyImpactClear(team,floor.ToGlobalPosition()))continue;
                    tank=Spawner.i.SpawnVehicle(prefab,(floor+Vector3.up*.12f).ToGlobalPosition(),
                        Quaternion.identity,Vector3.zero,enemy,"Battery target",1,true,null);
                    Require(tank,"MBT staging failed");
                    tank.HQ.Value=enemy;
                    if(!tank.persistentID.TryGetUnit(out var unit)||unit!=tank)
                        UnitRegistry.persistentUnitLookup[tank.persistentID]=new PersistentUnit(tank,tank.persistentID);
                    foreach(var turret in tank.GetComponentsInChildren<Turret>(true))turret.enabled=false;
                    foreach(var body in tank.GetComponentsInChildren<Rigidbody>(true))body.constraints=RigidbodyConstraints.FreezeAll;
                    Physics.SyncTransforms();
                    Logger.LogInfo($"Stationary target {tank.persistentID.Id} at {distance} m, bearing {bearing}.");
                    break;
                }
                if(tank)break;
            }
            Require(tank,"No clear terrain for the test contact");
        }
        Require(!tank.disabled,"MBT disabled before player release");
        if(Time.time>=reportAt)
        {
            var report=new TrackingInfo(tank);
            report.UpdateInfo(tank.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;
            own.trackingDatabase[tank.persistentID]=report;NativeContacts.Reset();reportAt=Time.time+.72f;
        }
        var angles=Quaternion.LookRotation(RocketFireControl.TargetPoint(tank)-eye).eulerAngles;
        pitch=Mathf.DeltaAngle(0,angles.x);yaw=angles.y;
        VcsLauncher.Status(gunner,out var state,out var id,out var progress);
        lockState=state;
        locked=state==4&&progress==255&&id==tank.persistentID.Id;
        return true;
    }
    void Mission()
    {
        // Use the ordinary fire-table order receipt and all stock trajectory
        // checks. No target, loaded flag, muzzle orientation or shot is forced.
        foreach(float distance in ProgramSize>1?new[]{24900f,22600f,20000f,18100f,16000f,14500f,12700f,11100f}:probe!=null?new[]{7200f,6700f,5350f,4150f}:new[]{1800f,2650f,4150f,5350f})
        foreach(float bearing in new[]{0f,22f,-22f,45f,-45f,65f})
        {
            var at=field.transform.position+Quaternion.Euler(0,bearing,0)*Vector3.forward*distance;
            if(!SquadCommandUI.TryMapGround(at.ToGlobalPosition(),out var p)||
               !CombatSafety.FriendlyImpactClear(team,p)||
               !MortarTrajectory.Try(field.Gun,p,Vector3.zero,null,out _,out _))continue;
            VcsTools.Order(team,p,ProgramSize);
            Logger.LogInfo($"155 mm {ProgramSize}-round fire mission via VcsTools.Order, {distance} m at {bearing} degrees.");
            return;
        }
        throw new InvalidOperationException("No valid impact point found");
    }

    // Enabled only by the AT-145 scenario. Observe the actual CLU properties
    // without forcing a render, changing a setting or supplying a lock state.
    ConfigEntry<int> observeClu;
    ThermalWitness clu;
    sealed class ThermalWitness
    {
        readonly Func<bool> active,equipped,white;
        readonly Func<int> frames,zoom;
        readonly Func<float> gain;
        int previous=-1,focusAt,gainAt=-1,stillFrames;
        float stillSince,entryGain;
        bool focused,seenDefault,changed;
        internal bool Equipped,Active,White,Live,Adjusted,Quiet,Closed,Reopened,Cleared;
        internal int Frames,Zoom;
        internal float Gain;

        static Func<T> Read<T>(Type type,string key)
        {
            const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Static|
                System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;
            var getter=type.GetProperty(key,flags)?.GetGetMethod(true);
            if(getter!=null)return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>),getter);
            var f=type.GetField(key,flags);
            if(f!=null)return ()=>(T)f.GetValue(null);
            throw new MissingMemberException(type.FullName,key);
        }
        internal ThermalWitness()
        {
            var type=typeof(VcsLink).Assembly.GetType("NOInfantry.Squads.VcsThermal",true);
            active=Read<bool>(type,"Active");equipped=Read<bool>(type,"Equipped");
            frames=Read<int>(type,"Frames");zoom=Read<int>(type,"Zoom");
            white=Read<bool>(type,"White");gain=Read<float>(type,"Gain");
        }
        internal void Sample(VcsPeerTest q)
        {
            Active=active();Equipped=equipped();Frames=frames();Zoom=zoom();White=white();Gain=gain();
            if(Active||previous!=Frames){stillSince=Time.unscaledTime;stillFrames=0;}
            else ++stillFrames;
            Quiet=!Active&&stillFrames>=6&&Time.unscaledTime-stillSince>=.45f;
            if(!Active||!focused||Frames<previous)focusAt=Frames;
            focused=Active;previous=Frames;
            bool view=q.Controlling&&q.MissileTest&&q.station&&!q.Active&&Active&&Equipped&&Frames-focusAt>=3;
            bool target=view&&q.shots==0&&q.locked;
            Live=target&&White&&Zoom==4&&Mathf.Abs(Gain-1.1f)<.005f;
            if(Live&&!seenDefault)
            {
                entryGain=Gain;seenDefault=true;
                q.Logger.LogInfo($"AT-145 CLU has a live tracked image at frame {Frames}, zoom {Zoom}, gain {Gain:F3}.");
            }
            if(seenDefault&&Gain>entryGain+.001f&&gainAt<0)gainAt=Frames;
            Adjusted=target&&gainAt>=0&&Frames-gainAt>=2&&Gain>entryGain+.001f;
            if(Adjusted&&!changed)
            {
                changed=true;
                q.Logger.LogInfo($"AT-145 CLU refreshed after gain change at frame {Frames}, gain {Gain:F3}.");
            }
            if(changed&&q.shots==1&&q.Controlling&&!q.Active&&Quiet&&Vcs.Aim<.10f)Closed=true;
            if(Closed&&q.cycled&&q.canReturn&&view)Reopened=true;
            Cleared=Reopened&&q.done==5&&Quiet&&!Equipped&&!VcsView.Active&&!VcsLink.Local;
        }
    }

    void SampleClu()
    {
        if(observeClu.Value!=1)return;
        if(clu==null&&MissileTest&&station&&Controlling)clu=new ThermalWitness();
        clu?.Sample(this);
    }

    void LateUpdate()
    {
        if(!running||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();SampleClu();}
        catch(Exception ex)
        {
            inject=down=held=up=false;errors++;
            reason=ex.GetBaseException().Message;Logger.LogError(ex);
        }
    }

    void Observe()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player.HQ||!player.Aircraft)return;
        if(gunline.Value)CheckRange(player);
        if(!ready)
        {
            if(!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4||!DynamicMap.i)return;
            if(parked==0)
            {
                if(gunline.Value)
                {
                    if(!FindTeam(6,player))return;
                }
                else
                {
                    var teams=Enumerable.Range(1,6).Select(i=>FindTeam(i,player)).ToArray();
                    if(teams.Any(t=>!t)||teams.Distinct().Count()!=6)return;
                    foreach(var t in teams){NavigationPolicy.Hold(t);t.HoldFire=true;}
                }
                plane=player.Aircraft;parked=Time.time;
            }
            ready=Time.time-parked>1.8f;
            return;
        }
        if(profile==0)
        {
            if(request.Value>done&&!VcsLink.Local&&!VcsLink.Pending)StartStation(request.Value,player);
            return;
        }
        Require(team&&team.CommandOwner==owner&&player.Aircraft==plane&&team.AliveCount==members.Length&&
            members.SequenceEqual(team.Members)&&SquadOwnership.CanCommand(team,player),"Squad or original aircraft changed");
        if(!Controlling)
        {
            if(canReturn&&!VcsView.Active&&!VcsLink.Local&&!VcsLink.Pending)
            {
                var c=CameraStateManager.i;
                if(!c||c.followingUnit!=plane||c.currentState!=c.cockpitState&&c.currentState!=c.chaseState||
                    VcsVehicle.Active||VcsVehicle.Pending||DynamicMap.mapMaximized||Active||
                    VcsLink.Assignment(team)!=0||members.Any(m=>VcsMotor.Driver(m)!=null)||!Assigned)return;
                Require(Stock==ammo,"Unexpected round count during release");
                Logger.LogInfo($"Pad {profile} returned to AI, stock {initial} to {ammo}, emissions {shots}.");
                done=profile;profile=0;team=null;gunner=null;field=null;weapon=null;
            }
            return;
        }
        if(token==0)token=VcsLink.Assignment(team);
        if(Howitzer)pull.Observe("Howitzer");
        Require(token!=0&&token==VcsLink.Assignment(team),"Unexpected player lease change");
        ammo=Stock;
        if(!station)
        {
            if(!Assigned||VcsKit.Slot!=2||VcsKit.DrawTime>0||Time.time<VcsMotor.Driver(gunner).ReadyAt)return;
            if(Howitzer)
            {
                if(!VcsIndirect.Eligible(gunner)||!VcsHowitzer.Station)return;
            }
            else if(!VcsDirectLoad.Station||!VcsDirectLoad.Ready||
                (!Portable&&VcsMotor.Driver(gunner).Mount!=field))return;
            if(MissileTest&&!StageTarget(player.HQ))return;
            stable=Settled?stable+Mathf.Min(.06f,Time.deltaTime):0;
            if(stable<.85f)return;
            if(ShortFeed)ShortenInitialBelt();
            initial=ammo=Stock;
            Require(initial>3,"Missing stock ammunition");
            station=true;
            Logger.LogInfo($"Pad {profile} ready, stock {initial}, crew {(field?field.ReadyCrew:team.AliveCount)}.");
            if(Howitzer&&!gunline.Value)Mission();
            return;
        }
        if(MissileTest&&shots==0)StageTarget(player.HQ);
        if(!servicing)
        {
            if(Howitzer)
            {
                if(VcsIndirect.Remaining(gunner)!=ProgramSize)return;
                Require(shots==0&&ammo==initial,"155 mm fired before loading");
                ordered=true;
            }
            else
            {
                if(shots==0||Vcs.Current.Fire||Time.time-lastShot<.35f)return;
                Require(ammo<initial&&ammo>0,"No actual stock consumption");
                if(MissileTest)
                    Require(shots==1&&initial==4&&ammo==3&&VcsDirect.For(gunner).Open,"AT accounting or interlock failed");
                else if(ShortFeed)
                {
                    Require(shots==3&&ammo==nativeReserves&&VcsDirect.For(gunner).Open,"Initial short belt failed");
                    empty=true;
                    // Let the *native* cycle finish before the negative trigger.
                    if(Belt!=500||weapon.GetReloadProgress()>0)return;
                    blocked=!VcsDirectLoad.Ready;
                    Require(blocked,"Open feed is fireable after native reload");
                }
                else Require(Belt>0&&Belt<F.Get<int>(weapon,"magazineCapacity")&&
                    !VcsDirect.For(gunner).Open,"Expected a partially used belt");
            }
            firstBurst=shots;spent=ammo;firstBelt=Belt;
            servicing=true;
            return;
        }
        if(!cycled)
        {
            Gesture();
            if(!Howitzer)Require(ammo==spent&&shots==firstBurst,"Round spent or gained while servicing");
            if(completed!=Strokes||Active)return;
            Require(partialMask==(1<<Strokes)-1&&partialMask==acceptedMask,"Missing host acknowledgement");
            if(!Howitzer)
            {
                if(!VcsDirectLoad.Ready||Time.time<VcsMotor.Driver(gunner).ReadyAt)return;
                Require(MissileTest||Belt==firstBelt,"Native belt was replaced during partial service");
            }
            cycled=true;cycles++;waitSince=Time.time;
        }
        if(Howitzer)
        {
            if(shots<=delivered&&delivered==ProgramSize){canReturn=Time.time-waitSince>.45f;return;}
            if(shots<=delivered||ammo!=initial-shots||VcsIndirect.Remaining(gunner)!=ProgramSize-shots)return;
            if(ProgramSize>1)
            {
                int live=0;
                foreach(var m in IndirectFire.missions)
                    if(m.Crews.Contains(field.Vehicle.persistentID.Id))
                        live+=m.Flights.Count(x=>x&&!x.disabled)+m.Timed.Count(t=>t>Time.time);
                peakFlights=Math.Max(peakFlights,live);
                if(Time.time-lastShot<.5f)return;
                delivered=shots;
                Logger.LogInfo($"155 STACK t={Time.time:0.00} delivered={shots} live={live} peak={peakFlights} cycles={cycles}");
                if(shots<ProgramSize)
                {
                    Require(shots==cycles,"155 discharged more than once for one load");
                    ResetGesture();cycled=false;return;
                }
            }
            Require(shots==ProgramSize&&ammo==initial-ProgramSize,"155 ammunition mismatch");
        }
        else if(MissileTest)
        {
            Require(shots==1&&ammo==3,"Unexpected second AT launch");
        }
        else
        {
            if(shots<=firstBurst||Vcs.Current.Fire||Time.time-lastShot<.45f)return;
            Require(ammo<spent&&ammo>0,"No second live burst after service");
        }
        canReturn=Time.time-waitSince>.45f;
    }
}
