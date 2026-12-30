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
using NuclearOption.SavedMission;
using UnityEngine;

// Private single-host exercise. The opposing vehicle fires its actual
// mounted launcher. Sensors, HQ tracking, aim, missile physics, beam damage
// and death all run in stock code. Only cockpit input is substituted.
[BepInPlugin("leo.vcs.intercept","VCS | defensive fire proof","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.intercept";
    static readonly Type V=typeof(VcsVehicle);
    static VcsPeerTest self;
    static T Field<T>(string name)=>(T)AccessTools.Field(V,name).GetValue(null);
    static object Value(object o,string name)=>o==null?null:AccessTools.Field(o.GetType(),name).GetValue(o);
    static object Call(string name,params object[] args)=>AccessTools.Method(V,name).Invoke(null,args);
    static object Lease=>Field<object>("mine");
    static object Card=>Value(Lease,"Order");
    static bool Tracking=>Card!=null&&!(bool)Value(Card,"Lost");
    static bool click,holding;
    static Vector3 pixel=new Vector3(-50,-50);
    static bool Pressed(int n)=>n==0&&click;
    static bool Held(int n)=>n==0&&(holding||click);
    static Vector3 Pointer()=>pixel;
    static bool Matches(Missile m)=>self&&self.launched&&ReferenceEquals(m,self.incoming);
    ConfigEntry<int> step;
    Harmony adapter;
    GroundVehicle defence,radar,attacker;
    Player player,owner;
    Aircraft pilot;
    FactionHQ own,hostile;
    MissileLauncher launcher;
    Missile incoming,starting;
    Laser emitter;
    Renderer beam;
    WeaponStation attackRack,beamRack;
    int current,errors,faults,ammoStart,ammoSpent,pointerHits,fireCalls,damageTicks,frames,detectorEvents;
    uint threatId,startOwner,startTarget,lastTarget;
    float began,settling,launchTime,firstReport,selectedAt,fireAt,initialRange,range,hitRange,
        firstHp,lastHp,shotAt,nextSelect,summaryAt,finishedAt;
    bool ready,console,picture,launched,direct,seen,selected,idleTrack,fireReady,mask,command,
        beamLit,credited,lethal,detonated,killed,proof,finished,stopped,released,manual=true,ownerOK=true;
    bool warned,liveGlyph,namedOnGlass;
    string deskText="",hudText="";
    static void WatchRow(int __0,string __2)
    {
        var q=self;
        if(!q||__0!=0||!q.incoming||q.namedOnGlass||!q.selected||
           !ReferenceEquals(Value(Card,"Track"),q.incoming)||!Field<bool>("operatorPage"))return;
        q.deskText=__2;
        q.hudText=VcsDatalink.Identifier(q.incoming);
        string tag="#"+q.threatId.ToString("000");
        string title=VcsDatalink.MissileName(q.incoming);
        string type=title.Substring(0,Math.Min(6,title.Length));
        q.namedOnGlass=title!="MISSILE"&&__2.StartsWith(type)&&__2.EndsWith(tag)&&
           q.hudText.StartsWith(type)&&q.hudText.EndsWith(tag);
        if(q.namedOnGlass)q.Logger.LogInfo("INTERCEPT native="+q.missileName+" display="+__2+" HUD="+q.hudText);
    }
    float nextPlot;
    bool falseLock;
    static bool PathChecks()
    {
        Vector3 straight=Vector3.forward*1500f,closing=-Vector3.forward*250f;
        return VcsDatalink.NearCourse(straight,closing)&&
            VcsDatalink.NearCourse(new Vector3(1480,67,17),new Vector3(-244,23,4.6f))&&
            !VcsDatalink.NearCourse(new Vector3(1480,67,17),new Vector3(-244,23,40))&&
            !VcsDatalink.NearCourse(new Vector3(1480,420,17),new Vector3(-244,23,4.6f))&&
            !VcsDatalink.NearCourse(straight,Vector3.right*200f)&&
            !VcsDatalink.NearCourse(straight,-closing)&&
            !VcsDatalink.NearCourse(straight,Vector3.zero)&&
            !VcsDatalink.NearCourse(straight*6f,closing)&&
            !VcsDatalink.NearCourse(straight+Vector3.right*110f,closing)&&
            !VcsDatalink.NearCourse(straight+Vector3.up*450f,closing);
    }
    bool sourceVerified,targetVerified,directOnScreen,directAtSelection,trackedAfterLaunch;
    string reason="",prior="",missileName="",device="",reportedBy="",outcome="",missing="";
    bool Occupied=>VcsVehicle.Active&&VcsVehicle.Local==defence&&VcsVehicle.Seat==VehicleSeat.Gunner;
    bool ActiveMask=>defence&&beamRack!=null&&defence.NetworkremoteWeaponStates.Get(beamRack.Number);
    bool Emitting=>emitter&&F.Get<bool>(emitter,"fireCommanded");
    bool Visible=>beam&&beam.enabled&&beam.gameObject.activeInHierarchy;
    bool HasReport=>incoming&&!incoming.disabled&&own&&NativeContacts.KnownEnemy(own,incoming)&&
        own.TryGetKnownPosition(incoming,out _);
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"named",namedOnGlass},{"desk",deskText},{"hud",hudText},
        {"ready",ready},{"step",current},{"console",console},{"picture",picture},{"device",device},
        {"own",Occupied},{"seat",VcsVehicle.Seat.ToString()},{"status",VcsVehicle.ReticleState.ToString()},
        {"manual",manual},{"ownerOK",ownerOK},{"launched",launched},{"missile",missileName},{"threatId",threatId},
        {"direct",direct},{"ammoSpent",ammoSpent},{"launchRange",initialRange},{"detectorEvents",detectorEvents},
        {"launchOwner",startOwner},{"launchTarget",startTarget},{"ownerVerified",sourceVerified},{"targetVerified",targetVerified},
        {"warned",warned},{"glyph",liveGlyph},{"directOnScreen",directOnScreen},{"directAtSelection",directAtSelection},{"lastTarget",lastTarget},{"missing",missing},
        {"reportedBy",reportedBy},{"seen",seen},{"firstReport",firstReport},{"selected",selected},
        {"idleTrack",idleTrack},{"fireReady",fireReady},{"calls",fireCalls},{"frames",frames},{"mask",mask},
        {"command",command},{"beam",beamLit},{"damageTicks",damageTicks},{"initialHp",firstHp},{"lastHp",lastHp},
        {"credited",credited},{"lethal",lethal},{"detonated",detonated},{"killed",killed},
        {"hitRange",hitRange},{"range",range},{"proof",proof},{"finished",finished},{"stopped",stopped},
        {"released",released},{"clicks",pointerHits},{"outcome",outcome},{"faults",faults},{"errors",errors},
        {"reason",reason},{"notice",Vcs.Notice??""}
    };
    void Awake()
    {
        VcsCaptureFrame.Attach(gameObject);
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"1 gunner, 2 picture, 3 threat, 4 crew handback");
        self=this;
        adapter=new Harmony(Guid);
        HarmonyMethod Patch(string name)=>new HarmonyMethod(typeof(VcsPeerTest),name);
        foreach(var name in new[]{"Commands","ReadControls","ConsoleInput","CursorPoint","HoldingKeyFire"})
            adapter.Patch(AccessTools.Method(V,name),transpiler:Patch(nameof(IsolatedInput)));
        adapter.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),postfix:Patch(nameof(CountOnly)));
        adapter.Patch(AccessTools.Method(typeof(Missile),"StartMissile",Type.EmptyTypes),postfix:Patch(nameof(InitialLink)));
        adapter.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),
            typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),postfix:Patch(nameof(Launch)));
        adapter.Patch(AccessTools.Method(typeof(TargetDetector),"DetectTarget",new[]{typeof(Unit)}),postfix:Patch(nameof(Detection)));
        adapter.Patch(AccessTools.Method(typeof(Laser),"Fire"),postfix:Patch(nameof(Emission)));
        adapter.Patch(AccessTools.Method(typeof(Missile),"TakeDamage"),prefix:Patch(nameof(BeforeDamage)),postfix:Patch(nameof(AfterDamage)));
        adapter.Patch(AccessTools.Method(typeof(Unit),"RecordDamage"),postfix:Patch(nameof(Credit)));
        adapter.Patch(AccessTools.Method(V,"DataRow"),postfix:Patch(nameof(WatchRow)));
        adapter.Patch(AccessTools.Method(typeof(Unit),"ReportKilled",Type.EmptyTypes),postfix:Patch(nameof(Kill)));
        adapter.Patch(AccessTools.Method(typeof(Missile),"Detonate"),prefix:Patch(nameof(Detonation)));
        Application.logMessageReceived+=Log;
    }
    void OnDestroy(){Application.logMessageReceived-=Log;click=holding=false;self=null;adapter?.UnpatchSelf();}
    void Log(string text,string stack,LogType kind)
    {
        if(!ready||current==0||kind!=LogType.Error&&kind!=LogType.Exception&&kind!=LogType.Assert)return;
        if(faults++==0)reason=text.Length>140?text.Substring(0,140):text;
    }
    static void Check(bool success,string detail){if(!success)throw new Exception(detail+" / "+Vcs.Notice);}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static IEnumerable<CodeInstruction> IsolatedInput(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var pos=AccessTools.PropertyGetter(typeof(Input),"mousePosition");
        var pressed=AccessTools.Method(typeof(Input),"GetMouseButtonDown");
        var held=AccessTools.Method(typeof(Input),"GetMouseButton");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(pos))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Pointer));
            else if(op.Calls(pressed))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Pressed));
            else if(op.Calls(held))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Held));
            yield return op;
        }
    }
    static Vector3 Hardware(int button)
    {
        var pivot=(Vector3)Call("CabPivot",button);
        var p=VcsView.Camera.WorldToScreenPoint(Field<Transform>("face").TransformPoint(pivot));
        Check(p.z>0&&p.x>=0&&p.x<Screen.width&&p.y>=0&&p.y<Screen.height&&
            (int)Call("HardwareIndex",p)==Array.IndexOf(Field<int[]>("keyRows"),button),"Button outside projection "+button);
        return p;
    }
    void Key(int button,bool sustain=false)
    {
        Check(console&&Occupied,"No physical controls");
        pixel=Hardware(button);click=true;holding=sustain;
        try{Call("ConsoleInput");pointerHits++;}
        finally{click=false;if(!sustain)Up();}
    }
    static void Up(){holding=false;pixel=new Vector3(-50,-50);}

    // OnStartNetwork calls StartMissile to resolve both persistent IDs, then
    // LocalStart starts the seeker. It can already clear or replace the lock
    // before LateUpdate. Observe this boundary without touching either link.
    void ReadLink(Missile m)
    {
        var source=m.NetworkownerID;
        var target=m.targetID;
        starting=m;startOwner=source.Id;startTarget=target.Id;
        sourceVerified=source.IsValid&&source.Id==attacker.persistentID.Id&&m.owner==attacker&&
            source.TryGetUnit(out var unit)&&unit==attacker;
        targetVerified=target.IsValid&&target.Id==defence.persistentID.Id&&m.CheckIsTarget(defence)&&
            target.TryGetUnit(out var victim)&&victim==defence;
    }
    static void InitialLink(Missile __instance)
    {
        var q=self;
        if(!q||(q.current!=3&&q.current!=5)||q.launched||!q.attacker||!q.defence||!__instance||!__instance.IsServer||
            __instance.NetworkHQ!=q.hostile||__instance.NetworkownerID.Id!=q.attacker.persistentID.Id)return;
        q.ReadLink(__instance);
    }
    // Also require the matching returned missile and the actual native
    // spawner arguments. Never inherit a link from another round in flight.
    static void Launch(Missile __result,MissileDefinition __0,Unit __4,Unit __5)
    {
        var q=self;
        if(!q||(q.current!=3&&q.current!=5)||q.launched||!__result||!__result.IsServer||
            __5!=q.attacker||__4!=q.defence||__result.NetworkHQ!=q.hostile)return;
        q.incoming=__result;q.launched=true;q.launchTime=Time.time;q.threatId=__result.persistentID.Id;
        bool beforeSeeker=ReferenceEquals(q.starting,__result);
        if(!beforeSeeker)q.ReadLink(__result);
        q.direct=q.sourceVerified&&q.targetVerified;
        q.lastTarget=__result.targetID.Id;
        q.missileName=__0?__0.jsonKey:__result.name;
        q.initialRange=Vector3.Distance(__result.transform.position,q.defence.transform.position);
        q.lastHp=q.firstHp=F.Get<float>(__result,"hitpoints");
        q.Logger.LogInfo($"Native launch {q.missileName} #{q.threatId} from {__5.definition.jsonKey} to {__4.definition.jsonKey}, initial HP {q.firstHp}, "+
            $"preSeeker={beforeSeeker} owner={q.startOwner}/{__5.persistentID.Id} verified={q.sourceVerified} "+
            $"target={q.startTarget}/{__4.persistentID.Id} verified={q.targetVerified} returnedTarget={q.lastTarget}");
    }
    static void Detection(TargetDetector __instance,Unit __0)
    {
        if(!self||!self.launched||!ReferenceEquals(__0,self.incoming))return;
        var source=Value(__instance,"attachedUnit") as Unit;
        if(!source||source.NetworkHQ!=self.own)return;
        self.detectorEvents++;
        if(self.reportedBy=="")self.reportedBy=source.definition?source.definition.jsonKey:source.name;
    }
    static void Emission(Laser __instance)
    {
        if(!self||!self.launched||__instance!=self.emitter||!self.Occupied)return;
        if(holding&&VcsVehicle.Shooter(__instance)==self.player)
        {self.fireCalls++;self.command|=self.Emitting;}
    }
    static void BeforeDamage(Missile __instance,PersistentID __5,out float __state)
    {
        __state=-1;
        if(!Matches(__instance)||!self.Occupied||__5.Id!=self.defence.persistentID.Id||
            !holding||!Tracking||Value(Card,"Track") as Unit!=__instance||
            VcsVehicle.Shooter(self.emitter)!=self.player||!self.Emitting)return;
        __state=F.Get<float>(__instance,"hitpoints");
        self.command=true;self.mask|=self.ActiveMask;
        self.hitRange=Vector3.Distance(__instance.transform.position,self.defence.transform.position);
    }
    static void AfterDamage(Missile __instance,float __state)
    {
        if(__state<=0||!Matches(__instance))return;
        self.lastHp=F.Get<float>(__instance,"hitpoints");
        if(self.lastHp<__state)self.damageTicks++;
        if(self.lastHp<=0)self.lethal=true;
    }
    static void Credit(Unit __instance,PersistentID __0,float __1)
    {
        if(self&&self.launched&&ReferenceEquals(__instance,self.incoming)&&__1>0&&__0.Id==self.defence.persistentID.Id)
            self.credited=true;
    }
    static void Kill(Unit __instance)
    {
        if(self&&self.launched&&ReferenceEquals(__instance,self.incoming))self.killed=true;
    }
    static void Detonation(Missile __instance)
    {
        if(Matches(__instance))self.detonated=true;
    }
    void Prepare(Player p)
    {
        if(!p.Aircraft||p.Aircraft.disabled||!p.Aircraft.IsLanded()||!p.Aircraft.rb||
            p.Aircraft.rb.linearVelocity.sqrMagnitude>4||!NetworkManagerNuclearOption.i.Server.Active)return;
        player=p;pilot=p.Aircraft;own=p.HQ;
        hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
        if(!hostile)return;
        var units=FindObjectsOfType<GroundVehicle>().Where(v=>v&&v.IsServer&&v.definition&&v.HQ.Value==own).ToArray();
        defence=units.FirstOrDefault(v=>v.definition.jsonKey=="Truck2-LADS");
        radar=units.FirstOrDefault(v=>v.definition.jsonKey=="HLT-R");
        if(!radar||!VcsVehicle.Eligible(defence))return;
        if(settling==0)settling=Time.unscaledTime;
        if(Time.unscaledTime-settling<2)return;
        owner=defence.Networkowner;
        emitter=defence.GetComponentInChildren<Laser>(true);
        Check(emitter&&emitter.info&&emitter.info.effectiveness.antiMissile>.001f,"No native anti-missile laser");
        beam=F.Get<Renderer>(emitter,"beamRenderer");
        device=emitter.info.name;
        Logger.LogInfo($"LADS native emitter {device} range {emitter.info.targetRequirements.maxRange}, sensor support {radar.definition.unitName}");
        ready=true;
    }
    void StageAttacker()
    {
        VehicleDefinition model=null;
        foreach(string key in new[]{"LightTruck1_AT","6x6_1_AT"})
        {
            var d=Encyclopedia.i.vehicles.FirstOrDefault(v=>v&&v.jsonKey==key&&v.unitPrefab);
            if(!d)continue;
            if(!d.unitPrefab.GetComponentsInChildren<MissileLauncher>(true).Any(Suitable))continue;
            model=d;break;
        }
        Check(model,"No conventional stock AT truck available");
        var footprint=new AirfieldFootprint(MissionManager.CurrentMission,LevelInfo.i.roadNetwork);
        var forward=Vector3.ProjectOnPlane(defence.transform.forward,Vector3.up).normalized;
        var origin=defence.transform.position;
        var battery=model.unitPrefab.GetComponentsInChildren<MissileLauncher>(true).First(Suitable);
        var limits=battery.info.targetRequirements;
        for(int i=0;i<32&&!attacker;i++)
        {
            var d=Quaternion.AngleAxis((i%2==0?1:-1)*((i+1)/2)*11.25f,Vector3.up)*forward;
            var facing=Quaternion.LookRotation(-d);
            foreach(var distance in new[]{2100f,1750f,2450f,1500f,1250f,950f})
            {
                if(distance<limits.minRange+50||distance>limits.maxRange)continue;
                var guess=(origin+d*distance).ToGlobalPosition();
                if(!footprint.Fit(guess,facing,1,7,out var soil)||Mathf.Abs(soil.ToLocalPosition().y-origin.y)>135||
                    Physics.Linecast(origin+Vector3.up*5,soil.ToLocalPosition()+Vector3.up*5,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))continue;
                attacker=Spawner.i.SpawnVehicle(model.unitPrefab,soil,facing,Vector3.zero,hostile,"Opposing native launcher",1,true,null);
                if(attacker)break;
            }
        }
        Check(attacker&&attacker.NetworkHQ==hostile,"No open spawn site for the native opposing launcher");
        launcher=attacker.GetComponentsInChildren<MissileLauncher>(true).First(Suitable);
        attackRack=attacker.weaponStations.FirstOrDefault(r=>r?.Weapons!=null&&r.Weapons.Contains(launcher));
        Check(attackRack!=null&&attackRack.OwnerUnit==attacker,"Launcher is not attached to its own stock station");
        ammoStart=launcher.GetAmmoTotal();
        Check(ammoStart>0,"No live launcher ammunition");
        Logger.LogInfo($"Staged {model.jsonKey} store {launcher.info.name} at {attacker.transform.position.ToGlobalPosition()}, ammo {ammoStart}");
    }
    static bool Suitable(MissileLauncher w)=>w&&w.info&&!w.info.strategic&&!w.info.nuclear&&
        !w.info.cargo&&!w.info.troops&&w.info.effectiveness.antiSurface>0&&w.info.targetRequirements.maxRange>950;
    void Advance(int next)
    {
        current=next;began=Time.unscaledTime;
        switch(next)
        {
            case 1:
                VcsVehicle.Take(defence,VehicleSeat.Gunner);
                Check(Occupied&&Value(Value(Lease,"Selected"),"Weapon") as Laser==emitter,"Stock LADS gunner unavailable");
                beamRack=(WeaponStation)Value(Value(Lease,"Selected"),"Rack");
                Call("ToggleConsole",true);break;
            case 2:
                Key(6);Key(1); // R1 air defence, L2 picture
                picture=Field<bool>("operatorPage")&&Field<bool>("missilePicture")&&Card==null;
                Check(picture,"R1/L2 did not open the missile picture");
                Key(9);Check(!Tracking&&!Emitting&&!ActiveMask,"R4 fired without a designation");
                break;
            case 5:
            case 3:Check(picture&&manual,"Start from a manual air defence desk");StageAttacker();break;
            case 4:
                Up();
                if(Occupied&&console)Key(11);
                if(VcsVehicle.Active)VcsVehicle.Release();
                break;
        }
    }
    void Finish(string message=null)
    {
        var gaps=new List<string>();
        void Need(bool ok,string gate){if(!ok)gaps.Add(gate);}
        Need(manual,"manual gunner");Need(ownerOK,"unchanged seat owner");Need(launched,"native launch");
        Need(sourceVerified,"launcher ID and object");Need(targetVerified,"initial target ID and object");
        Need(direct,"authenticated launch");Need(ammoSpent>0,"ammo debit");Need(seen,"live HQ report");
        Need(warned,"observed inbound warning");Need(!falseLock,"false lock");Need(PathChecks(),"approach gates");
        Need(liveGlyph,"reported munition in HUD feed");
        Need(selected,"matching mark");Need(idleTrack,"idle lock");Need(fireReady,"READY");Need(fireCalls>0,"Laser.Fire");
        Need(command,"beam command");Need(mask,"remote firing bit");Need(damageTicks>0,"gunner damage");
        Need(lethal,"lethal HP crossing");Need(credited,"damage credit");Need(killed,"ReportKilled");
        Need(detonated,"detonation");Need(hitRange>10,"hit beyond 10 m");
        proof=message==null&&gaps.Count==0;
        missing=gaps.Count==0?"none":string.Join(", ",gaps);
        Up();outcome=message??(proof?"Confirmed gunner intercept":"Incomplete intercept proof");
        finished=true;finishedAt=Time.unscaledTime;
        Logger.LogInfo($"INTERCEPT {outcome} target={threatId} direct={direct} liveDirect={directOnScreen} atMark={directAtSelection} "+
            $"reports={detectorEvents} live={seen} mark={selected} idle={idleTrack} ready={fireReady} calls={fireCalls} "+
            $"command={command} mask={mask} ammoSpent={ammoSpent} damage={damageTicks} hp={firstHp}->{lastHp} lethal={lethal} "+
            $"credited={credited} killed={killed} detonate={detonated} range={hitRange} owner={ownerOK} missing=[{missing}]");
    }
    void Engage()
    {
        if(!Occupied||!defence||defence.disabled){Finish("Defender unavailable");return;}
        if(launcher)ammoSpent=ammoStart-launcher.GetAmmoTotal();
        if(!launched)
        {
            if(Time.unscaledTime-began>18){Finish("No native launch");return;}
            if(!attacker||attacker.disabled||!launcher||Time.unscaledTime-began<1||shotAt!=0)return;
            // The game owns launcher timing, spawn, target link, ammunition
            // debit, seeker acquisition and the whole ensuing trajectory.
            if(Time.timeSinceLevelLoad-F.Get<float>(launcher,"lastFired")<=F.Get<float>(launcher,"fireInterval"))return;
            shotAt=Time.time;
            attackRack.AssessAmmo();
            launcher.Fire(attacker,defence,attacker.rb.linearVelocity,attackRack,defence.transform.position.ToGlobalPosition());
            return;
        }
        if(detonated||!incoming||incoming.disabled){Finish();return;}
        if(Time.time-launchTime>38||Time.unscaledTime-began>55){Finish("No intercept before timeout");return;}
        range=Vector3.Distance(incoming.transform.position,defence.transform.position);
        bool live=HasReport;
        bool locked=incoming.CheckIsTarget(defence)&&incoming.targetID.Id==defence.persistentID.Id;
        if(!trackedAfterLaunch||lastTarget!=incoming.targetID.Id)
        {
            trackedAfterLaunch=true;lastTarget=incoming.targetID.Id;
            Logger.LogInfo($"INTERCEPT link t={Time.time-launchTime:F3} owner={incoming.NetworkownerID.Id} "+
                $"nativeOwner={incoming.owner==attacker} target={lastTarget} matches={locked} reported={live}");
        }
        directOnScreen|=live&&locked;
        if(live&&VcsView.Camera)
        {
            // Read the same faction-filtered picture as the HUD. A native
            // missile can go ballistic and lose its target ID after launch.
            var contacts=VcsDatalink.MonitorContacts(defence,VcsView.Camera.transform.position);
            foreach(var c in contacts)
                if(c.Unit==incoming&&!c.Friendly&&c.Missile)
                {
                    bool closest=VcsDatalink.ClosestThreat==incoming;
                    bool directMatch=locked&&c.Threat&&!VcsDatalink.EstimatedThreat;
                    bool fallback=!locked&&c.Closing&&VcsDatalink.EstimatedThreat&&incoming.targetID.Id==0;
                    if(!liveGlyph||!warned&&(Time.time>=nextPlot||closest))
                    {
                        Logger.LogInfo($"INTERCEPT plot #{incoming.persistentID.Id} d={c.Metres:F1} threat={c.Threat} locked={locked} estimated={c.Closing} warning={closest} relative={c.Point-defence.transform.position} v={incoming.rb.linearVelocity}");
                        nextPlot=Time.time+.45f;
                    }
                    falseLock|=!locked&&c.Threat||closest&&(!directMatch&&!fallback);
                    liveGlyph=true;
                    warned|=closest&&(directMatch||fallback);
                    break;
                }
        }
        if(live&&!seen){seen=true;firstReport=Time.time-launchTime;}
        if(!selected&&live&&Time.time>=nextSelect&&own.TryGetKnownPosition(incoming,out var point)&&
            Field<Rect>("chart").Contains((Vector2)Call("ToChart",point.ToLocalPosition())))
        {
            nextSelect=Time.time+.2f;
            Key(2); // L3 NEXT must acquire the reported missile via the desk.
            selected=Value(Card,"Track") as Unit==incoming;
            if(selected){selectedAt=Time.time;directAtSelection=locked;}
        }
        if(current==5)return;
        if(selected&&live&&!idleTrack&&Time.time-selectedAt>.08f)
        {
            Check(Value(Card,"Track") as Unit==incoming,"Desk changed target during acquisition");
            idleTrack=Tracking&&!holding&&!Emitting&&!ActiveMask;
        }
        if(!fireReady&&idleTrack&&Tracking&&live&&VcsVehicle.ReticleState==VehicleSignal.Ready)
        {
            Check(Value(Card,"Track") as Unit==incoming,"Desk changed target before fire");
            Key(9,true);fireAt=Time.time;fireReady=true;
        }
        if(holding)
        {
            if(!Tracking||Value(Card,"Track") as Unit!=incoming||Time.time-fireAt>12)Up();
            else pixel=Hardware(9);
        }
    }
    void LateUpdate()
    {
        if(step==null||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception e){Up();errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Observe()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ)return;
        if(!ready){Prepare(p);return;}
        if(current!=step.Value)Advance(step.Value);
        if(current==0)return;
        console=VcsVehicle.ConsoleOpen&&VcsView.Camera&&Field<float>("transition")>.985f;
        ownerOK&=defence&&defence.Networkowner==owner&&player==p&&pilot==p.Aircraft;
        if(Occupied)
        {
            manual&=!((VehicleIntent)Value(Lease,"Input")).AutoGun&&Value(Lease,"Player") as Player==player;
            if(holding)
            {
                mask|=ActiveMask;command|=Emitting;beamLit|=Visible;
                if(ActiveMask&&Emitting&&Visible)frames++;
            }
        }
        if(current==3||current==5)
        {
            if(!finished)Engage();
            else stopped=Time.unscaledTime-finishedAt>.45f&&!Emitting&&!ActiveMask&&!Visible;
        }
        if(current==4)
        {
            var camera=CameraStateManager.i;
            released=Time.unscaledTime-began>.7f&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen&&
                !VcsVehicle.Driving(defence)&&Field<IDictionary>("reserved").Count==0&&Field<IDictionary>("armed").Count==0&&
                camera&&camera.followingUnit==pilot;
        }
        var line=$"{current} {VcsVehicle.ReticleState} launched={launched} report={seen} selected={selected} tracking={Tracking} firing={holding} end={finished}";
        if(prior!=line||!finished&&current==3&&Time.time>summaryAt)
        {
            Logger.LogInfo($"INTERCEPT {line} range={range:0} calls={fireCalls} hp={lastHp} detectors={detectorEvents} / {Vcs.Notice}");
            prior=line;summaryAt=Time.time+1;
        }
    }
}
