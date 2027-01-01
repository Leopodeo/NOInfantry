using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.tube","VCS mortar test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    // Keep the actual saved loadout and stock spawner. Only trim optional
    // weapon lists from the framework's oversized hardpoint-count reply.
    static int sets;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        gunline=Config.Bind("Probe","GunLine",false,"Use the authored range and its spotters");
        mobile=Config.Bind("Probe","Moving",false,"Issue a native vehicle order during the tracked mortar scenario");
        tracked=Config.Bind("Probe","Tracked",false,"Independent target and AI cap check");
        revision=Config.Bind("Probe","Retask",0,"Test replacing only the unserved balance of a manual order");
        var h=new Harmony("leo.vcs.tube");
        h.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        h.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        h.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        sets=rows.Count;
        foreach(var row in rows)row.Remove("mounts");
    }
    // The minimized runner sends the ordinary key events without OS focus.
    // Leave all menu, map, pause and text-entry guards in place.
    static IEnumerable<CodeInstruction> AllowFrameworkKeys(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }

    BepInEx.Configuration.ConfigEntry<bool> gunline;
    bool pickedOnRange,destroyed;
    float scan;
    void Lane(Player player)
    {
        if(pickedOnRange)
        {
            if(!destroyed&&(!contact||contact.disabled))
            {
                destroyed=true;
                Logger.LogInfo($"NEAR target disabled t={Time.time:F1}, spent={before-ammo}");
            }
            return;
        }
        if(!Controlling||!VcsFirePanel.Open||Time.time<scan)return;
        scan=Time.time+.35f;
        foreach(var u in NativeContacts.For(player.HQ))
        {
            if(!(u is GroundVehicle candidate)||!candidate||candidate.disabled||
                !candidate.definition||candidate.definition.jsonKey!="Truck2-M"||
                !IndirectFire.IsTarget(player.HQ,candidate)||!player.HQ.TryGetKnownPosition(candidate,out var known))continue;
            float metres=Vector3.Distance(known.ToLocalPosition(),team.transform.position);
            if(metres<3000||metres>5650)continue;
            VcsFirePanel.Designate(known);
            contact=AccessTools.Field(typeof(VcsFirePanel),"selected").GetValue(null) as GroundVehicle;
            if(!contact)continue;
            pickedOnRange=designatedTrack=true;
            Logger.LogInfo($"NEAR gunner chose live report {contact} at {metres:F0} m t={Time.time:F1}");
            break;
        }
    }
    BepInEx.Configuration.ConfigEntry<bool> tracked,mobile;
    GlobalPosition departure,arrival;
    int movingSalvos;
    float orderTime,travel;
    bool dispatched;
    // The scenario adds a real enemy vehicle, supplies the reconnaissance
    // report and asks the game's AI driver to move. Do not animate it by hand,
    // modify the mortar, or change the launch checks to force a result.
    void RouteTarget()
    {
        if(!mobile.Value||!contact||contact.disabled)return;
        var now=contact.transform.position.ToGlobalPosition();
        travel=Mathf.Max(travel,Vector2.Distance(new Vector2(now.x,now.z),new Vector2(departure.x,departure.z)));
        if(dispatched||Time.time<orderTime||!contact.UnitCommand)return;
        contact.UnitCommand.SetDestination(arrival,false,false);
        dispatched=true;
        Logger.LogInfo("TUBE issued native move on hostile MBT");
    }

    GroundVehicle contact,alternate;
    BepInEx.Configuration.ConfigEntry<int> revision;
    int revised,firstId;
    bool changeOK=true;
    void Revise(Player player)
    {
        if(!Controlling||!contact||revision.Value==revised)return;
        var active=IndirectFire.missions.FirstOrDefault(x=>x.Crews.Contains(team.Vehicle.persistentID.Id)&&x.TargetId==contact.persistentID.Id);
        if(revision.Value==5&&alternate)
        {
            revised=5;
            var at=alternate.transform.position.ToGlobalPosition();
            var point=new GlobalPosition(at.x+57f,0,at.z+29f);
            if(!SquadCommandUI.TryMapGround(point,out var ground))throw new InvalidOperationException("No second point");
            int prior=VcsIndirect.InFlight(gunner);
            VcsTools.Order(team,ground,3);
            int after=VcsIndirect.InFlight(gunner);
            changeOK&=prior>0&&after==prior&&VcsIndirect.Remaining(gunner)==3&&
                IndirectFire.missions.Count(x=>x.Crews.Contains(team.Vehicle.persistentID.Id)&&x.Remaining>0)==1&&
                IndirectFire.missions.Any(x=>x.Crews.Contains(team.Vehicle.persistentID.Id)&&x.TargetId==0&&x.Remaining==3);
            Logger.LogInfo($"TUBE point change valid={changeOK} flights {prior} -> {after} left={VcsIndirect.Remaining(gunner)} notice={Vcs.Notice}");
            return;
        }
        if(active==null)throw new InvalidOperationException("Original job missing");
        if(revised==0)firstId=(int)active.Id;
        revised=revision.Value;
        var own=player.HQ;
        if(revised==1)
        {
            VcsTools.Track(team,contact,contact.transform.position.ToGlobalPosition(),250);
            changeOK&=VcsIndirect.Remaining(gunner)==4&&active.Remaining==4&&active.ActiveFlights>=3;
        }
        else if(revised==2||revised==3)
        {
            int amount=revised==2?1:8;
            VcsTools.Track(team,contact,contact.transform.position.ToGlobalPosition(),amount);
            changeOK&=firstId==(int)active.Id&&active.Remaining==amount&&active.ActiveFlights>=3&&
                IndirectFire.missions.Count(x=>x.Crews.Contains(team.Vehicle.persistentID.Id)&&x.TargetId==contact.persistentID.Id)==1;
        }
        else if(revised==4)
        {
            var p=contact.transform.position.ToGlobalPosition();
            if(!SquadCommandUI.TryMapGround(new GlobalPosition(p.x+145,0,p.z+180),out var at))
                throw new InvalidOperationException("No dry land for second target");
            var d=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="MBT1");
            alternate=Spawner.i.SpawnVehicle(d.unitPrefab,at,Quaternion.identity,Vector3.zero,contact.NetworkHQ,"Alternate",1f,true,null);
            foreach(var t in alternate.GetComponentsInChildren<Turret>(true))t.enabled=false;
            alternate.rb.constraints=RigidbodyConstraints.FreezeAll;
            RefreshOther(own);
            VcsTools.Track(team,alternate,at,2);
            changeOK&=active.Remaining==0&&active.ActiveFlights>0&&VcsIndirect.Remaining(gunner)==2&&
                IndirectFire.missions.Count(x=>x.Crews.Contains(team.Vehicle.persistentID.Id)&&x.Remaining>0)==1;
        }
        Logger.LogInfo($"TUBE revision #{revised} valid={changeOK} first={active.Id} remaining={active.Remaining} current={VcsIndirect.Remaining(gunner)} inAir={VcsIndirect.InFlight(gunner)} notice={Vcs.Notice}");
    }
    void RefreshOther(FactionHQ own)
    {
        if(!alternate)return;
        var report=new TrackingInfo(alternate);
        report.UpdateInfo(alternate.transform.position.ToGlobalPosition());
        report.lastSpottedTime=Time.timeSinceLevelLoad;
        own.trackingDatabase[alternate.persistentID]=report;
        NativeContacts.Reset();
    }
    bool designatedTrack,manualPermit,aiLimit;
    float refreshAt;
    void ObserveTrack(Player player)
    {
        if(tracked==null||!tracked.Value||range<100)return;
        var own=player.HQ;
        if(!contact)
        {
            if(!Controlling||!VcsFirePanel.Open)return;
            var point=VcsFirePanel.Target;
            if(!SquadCommandUI.TryMapGround(new GlobalPosition(point.x,0,point.y),out var at))
                throw new InvalidOperationException("No dry land");
            var hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=own);
            var d=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="MBT1");
            Quaternion facing=Quaternion.identity;
            if(mobile.Value)
            {
                departure=at;
                bool found=false;
                foreach(float bearing in new[]{90f,-90f,0f,180f})
                {
                    var q=Quaternion.Euler(0,bearing,0);
                    var delta=q*Vector3.forward*550f;
                    if(!SquadCommandUI.TryMapGround(new GlobalPosition(at.x+delta.x,0,at.z+delta.z),out var end))continue;
                    facing=q;arrival=end;found=true;break;
                }
                if(!found)throw new InvalidOperationException("No dry destination for movement test");
                orderTime=Time.time+.75f;
            }
            contact=Spawner.i.SpawnVehicle(d.unitPrefab,at,facing,Vector3.zero,hostile,"Tracked",1f,true,null);
            foreach(var t in contact.GetComponentsInChildren<Turret>(true))t.enabled=false;
            if(!mobile.Value)contact.rb.constraints=RigidbodyConstraints.FreezeAll;
        }
        RouteTarget();
        if(Time.time>=refreshAt)
        {
            refreshAt=Time.time+.12f;
            var report=new TrackingInfo(contact);
            report.UpdateInfo(contact.transform.position.ToGlobalPosition());
            report.lastSpottedTime=Time.timeSinceLevelLoad;
            own.trackingDatabase[contact.persistentID]=report;
            RefreshOther(own);
            NativeContacts.Reset();
        }
        if(VcsFirePanel.Open&&!designatedTrack)
        {
            VcsFirePanel.Designate(contact.transform.position.ToGlobalPosition());
            designatedTrack=AccessTools.Field(typeof(VcsFirePanel),"selected").GetValue(null) as Unit==contact;
        }
        int live=MortarSalvos.Count(own,contact);
        if(live>=3)
        {
            bool permit=MortarSalvos.Allowed(team,contact);
            if(Controlling&&permit&&VcsIndirect.Remaining(gunner)>0)manualPermit=true;
            if(!Controlling&&!permit&&VcsMotor.Driver(gunner)==null)
            {
                if(!aiLimit)Logger.LogInfo($"TUBE AI cap restored with {live} rounds in flight");
                aiLimit=true;
            }
        }
    }

    Squad team;
    Member gunner;
    Gun tube;
    ulong owner;
    int stage,errors,before=-1,ammo=-1;
    float start,range;
    int peak,lastUsed;
    bool four;
    float firstRound;
    bool restored,sawLoading,sawLoaded,fired;
    string reason="";
    bool Controlling=>team&&VcsLink.Local==team&&VcsView.Active&&VcsLink.Index==0&&
        team.Mode==SquadMode.Ground&&team.Members[0]==gunner&&VcsMotor.Driver(gunner)!=null;
    bool Deployed=>team&&gunner!=null&&Emplacements.Deployed(team,gunner,team.WalkingSpeed)&&
        !team.HasDestination&&!team.HoldFire;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"detail",VcsFirePanel.Detail&&VcsFirePanel.Span<=1600&&VcsFirePanel.TargetSet&&
            contact&&ReferenceEquals(AccessTools.Field(typeof(VcsFirePanel),"selected").GetValue(null),contact)&&
            VcsFirePanel.TargetLabel==contact.definition.unitName.Trim().ToUpperInvariant()&&
            Vector2.Distance(VcsFirePanel.Target,VcsFirePanel.Center)<.1f},
        {"overview",VcsFirePanel.Open&&!VcsFirePanel.Detail&&VcsFirePanel.Span>=16000&&VcsFirePanel.TargetSet},
        {"hitRange",destroyed},{"revision",revised},{"changeOK",changeOK},{"airborne",Controlling?VcsIndirect.InFlight(gunner):0},
        {"other",alternate&&team&&MortarOrders.Target(team)==alternate},
        {"claimed",alternate&&team&&IndirectFire.missions.Any(x=>x.TargetId==alternate.persistentID.Id&&x.Fired==1&&x.Remaining==1)},
        {"clean",team&&!IndirectFire.missions.Exists(x=>x.Crews.Contains(team.Vehicle.persistentID.Id)&&x.Remaining>0)},
        {"movingShots",movingSalvos},{"distanceMoved",travel},{"routed",dispatched},
        {"track",designatedTrack},{"manual",manualPermit},{"ai",aiLimit},
        {"peak",peak},{"four",four},{"following",VcsFollow.Active(team)},{"selected",stage>=3},{"control",stage>=4&&Controlling},{"deployed",Deployed},
        {"panel",Controlling&&VcsFirePanel.Open&&VcsKit.Slot==2},
        {"allStock",Controlling&&VcsFirePanel.Open&&VcsFirePanel.Salvo>7&&VcsFirePanel.Salvo==VcsIndirect.Available(gunner)},
        {"salvo",VcsFirePanel.Salvo},{"remaining",Controlling?VcsIndirect.Remaining(gunner):0},
        {"used",before>0?before-ammo:0},{"busy",Controlling&&VcsIndirect.Loading(gunner)},
        {"active",Controlling&&VcsIndirect.Active(gunner)},{"focus",VcsTube.Looking},
        {"unlock",!VcsTube.Locked&&!VcsFirePanel.Open},{"hasTube",Controlling&&VcsVisualMotion.Tube(gunner)!=null},
        {"loading",sawLoading},{"loaded",sawLoaded},{"before",before},{"ammo",ammo},
        {"designated",range>100f},{"range",range},
        {"fired",fired},{"restored",restored},{"errors",errors},{"reason",reason},
        {"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||!player.Aircraft)return;
            if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="GROUND_MORTAR"&&SquadOwnership.CanCommand(x,player));
            if(!team)return;
            if(stage==0)
            {
                if(!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4||!DynamicMap.i)return;
                if(VcsRules.Leader(team)!=0||team.Members[0].Role!=Role.Mortar)return;
                gunner=team.Members[0];tube=gunner.Weapon as Gun;owner=team.CommandOwner;
                if(!tube)throw new InvalidOperationException("Native mortar missing");
                if(!gunline.Value)NavigationPolicy.Hold(team);
                start=Time.time;stage=1;
            }
            if(stage==1&&Time.time-start>2&&Deployed)
            {DynamicMap.i.Maximize();stage=2;start=Time.time;}
            if(stage==2&&Time.time-start>.55f)
            {
                DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(team.Vehicle);
                if(NativeInfantryPage.Selection(DynamicMap.i).Contains(team))stage=3;
            }
            if(stage==3&&Controlling&&Deployed)
            {stage=4;before=SquadSupply.GunAmmo(tube);}
            if(stage<4)return;
            ammo=SquadSupply.GunAmmo(tube);
            if(gunline.Value)Lane(player);else ObserveTrack(player);
            Revise(player);
            if(Controlling)
            {
                if(VcsKit.Slot==2)
                {
                    sawLoading|=VcsIndirect.Loading(gunner);
                    sawLoaded|=VcsIndirect.Loaded(gunner);
                    if(VcsFirePanel.TargetSet)
                        range=Vector2.Distance(VcsFirePanel.Gun(gunner),VcsFirePanel.Target);
                }
                fired|=sawLoading&&range>100f&&ammo==before-1;
                if(before>0&&ammo<before&&before-ammo!=lastUsed)
                {
                    if(lastUsed==0)firstRound=Time.time;
                    lastUsed=before-ammo;
                    int flying=0;
                    foreach(var mission in IndirectFire.missions)
                        if(mission.Crews.Contains(team.Vehicle.persistentID.Id))
                            flying+=mission.Flights.Count(x=>x&&!x.disabled)+mission.Timed.Count(t=>t>Time.time);
                    if(mobile.Value&&contact)
                    {
                        Vector3 speed=MortarFireControl.EstimatedTargetVelocity(contact);
                        var m=IndirectFire.missions.FirstOrDefault(x=>x.Crews.Contains(team.Vehicle.persistentID.Id)&&x.TargetId==contact.persistentID.Id&&x.Fired==lastUsed);
                        if(m!=null&&speed.x*speed.x+speed.z*speed.z>1&&travel>1)movingSalvos++;
                        Logger.LogInfo($"TUBE MOBILE used={lastUsed} travel={travel:F1} velocity={speed.magnitude:F1} target={contact.persistentID.Id} movingShots={movingSalvos}");
                    }
                    peak=Mathf.Max(peak,flying);
                    if(flying>=4)four=true;
                    Logger.LogInfo($"TUBE STACK used={lastUsed} time={Time.time-firstRound:0.00}s inAir={flying} pending={VcsIndirect.Remaining(gunner)}");
                }
            }
            if(fired&&!VcsLink.Local&&!VcsView.Active)
            {
                var camera=CameraStateManager.i;
                restored=!VcsFirePanel.Open&&team.CommandOwner==owner&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
                    camera.followingUnit==player.Aircraft&&(camera.currentState==camera.cockpitState||camera.currentState==camera.chaseState);
            }
        }
        catch(Exception ex){errors++;reason=ex.Message;Logger.LogError(ex);}
    }
}
