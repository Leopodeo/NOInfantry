using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using Loadout=NuclearOption.SavedMission.Loadout;

// Private framework fixture. Only the optics cursor and input actions are scripted.
// All invitations, recipients, responses, mission marks and AI orders cross the
// ordinary BattleSpace channels. Neither side writes any support state.
[BepInPlugin("leo.vcs.supportdeskcheck","BattleSpace air support desk checks","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class SupportDeskProbe:BaseUnityPlugin
{
    const int Take=1,Invite=2,Retry=3,Cancel=4,Release=5,SendTracks=6,SendMixed=7;
    const int PilotArea=11,Refuse=12,Accept=13,PilotTracks=14,PilotMixed=15;
    static readonly GlobalPosition Atlas=new GlobalPosition(27920f,139f,-19320f);
    ConfigEntry<int> step;
    Harmony hooks;
    Player me;
    Aircraft parked,patrol,recipient;
    Squad team;
    Unit first,second;
    GlobalPosition aim;
    object originalWeapon;
    readonly List<SupportStores.Option> stores=new();
    int action,errors,index=-1,invites,submitted,offeredStation=-2,station=-1,patrolStation=-1;
    uint token;
    float stable,readyAt,nextTake,lastSend,activeSince,nextLog,nextSelect;
    bool ready,duty,tracks,mixed,begin,opened,selecting,remoteOptics,declined,accepted,hadOffer;
    bool retained=true,ownership=true,privateOnly=true,marker,customerMark,wasActive,aiAssigned,aiReleased;
    bool clean,restored,controls,aiSelected,offerCorrect,retryReady,authorized,serverClosed;
    string reason="",weaponName="",pilotPoint="",customerPoint="",requestedIds="",shownIds="";

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"1–7 soldier orders, 11–15 pilot actions");
        hooks=new Harmony("leo.vcs.supportdeskcheck");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(SupportDeskProbe),nameof(BriefCatalogue)));
    }
    void OnDestroy()=>hooks?.UnpatchSelf();
    static void BriefCatalogue(string type,Dictionary<string,object> __result)
    {
        // The framework cap is much smaller than the full mod cargo catalogue.
        // Return the mission's real ATGM option for each compatible hardpoint.
        // This touches diagnostic output only. The game keeps its complete list.
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var sets)||
           !(sets is List<Dictionary<string,object>> rows))return;
        foreach(var row in rows)
            if(row.TryGetValue("mounts",out var value)&&value is List<Dictionary<string,object>> mounts)
                mounts.RemoveAll(m=>!m.TryGetValue("key",out var key)||!Equals(key,"ATGM1_quad"));
    }
    bool Mine=>team&&VcsLink.Local==team&&VcsLink.Index==index;
    bool Sighted=>Mine&&token!=0&&VcsLink.Assignment(team)==token&&VcsKit.Slot==3&&Time.time>=readyAt;
    bool PatrolReady=>patrol&&!patrol.disabled&&!patrol.Player&&!patrol.IsLanded()&&
        patrol.pilots!=null&&patrol.pilots.Any(p=>p&&p.aircraft==patrol&&p.currentState is AIHeloCombatState);
    Vector3 Eye=>team.Members[index].Part.transform.position+Vector3.up*1.62f;
    static string Location(GlobalPosition p)=>$"{p.x:0.0}, {p.y:0.0}, {p.z:0.0}";
    static object Selected(Aircraft a)=>AccessTools.Field(typeof(WeaponManager),"currentWeaponStation").GetValue(a.weaponManager);
    static T Field<T>(object instance,string key)=>(T)AccessTools.Field(instance.GetType(),key).GetValue(instance);
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>
    {
        {"ready",ready},{"action",action},{"pilot",duty},{"patrol",PatrolReady},{"sighted",Sighted},
        {"optics",remoteOptics},{"picker",opened},{"submitted",submitted},{"invites",invites},
        {"offer",offerCorrect},{"declined",declined},{"retry",retryReady},{"accepted",accepted},
        {"pilotMark",marker},{"pilotPoint",pilotPoint},{"customerMark",customerMark},{"customerPoint",customerPoint},
        {"selectedIds",requestedIds},{"pilotIds",shownIds},{"weapon",weaponName},{"station",station},
        {"offeredStation",offeredStation},{"aiSelected",aiSelected},{"aiAssigned",aiAssigned},{"aiReleased",aiReleased},
        {"controls",controls},{"retained",retained},{"ownership",ownership},{"private",privateOnly},
        {"authorized",authorized},{"closed",serverClosed},
        {"clean",clean},{"released",restored},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Begin()
    {
        if(!GameManager.GetLocalPlayer<Player>(out me)||!me?.Aircraft||!me.HQ||me.AircraftSpawnPending||
           !me.Aircraft.rb||!me.Aircraft.IsLanded()||me.Aircraft.rb.linearVelocity.sqrMagnitude>4f)
        {stable=0;return;}
        if(stable==0)stable=Time.unscaledTime;
        if(Time.unscaledTime-stable<1.6f)return;
        team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="STANDARD_SQUAD"&&
            x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,me)&&VcsRules.Leader(x)>=0);
        if(!team||team.Server&&!SquadNet.HasRemotePeers)return;
        parked=me.Aircraft;
        if(!parked.weaponManager||parked.Player!=me||!PickStore(parked,out _,out _))return;
        if(team.Server){NavigationPolicy.Hold(team);team.HoldFire=true;}
        ready=true;
    }
    bool PickStore(Aircraft a,out int slot,out string name)
    {
        SupportStores.List(a,stores);
        foreach(var option in stores)
        {
            if(option.Index<0||option.Ammo<=0||!SupportStores.Valid(a,option.Index))continue;
            slot=option.Index;name=option.Name;return true;
        }
        slot=-1;name="";return false;
    }
    static int Advertised(Aircraft a,out string label)
    {
        // A far-away flight can have incomplete local ammunition data.
        // Use the advertised host list, exactly as the picker does.
        var rows=(IList)AccessTools.Field(typeof(VcsRecon),"flights").GetValue(null);
        foreach(var row in rows)
        {
            if(Field<Aircraft>(row,"Plane")!=a)continue;
            var options=Field<IList>(row,"Stores");
            if(options.Count<2||Field<int>(options[0],"Index")!=-1)
                throw new Exception("No named store or pilot choice in picker");
            var option=options[1];
            label=Field<string>(option,"Label");
            int i=Field<int>(option,"Index");
            if(string.IsNullOrWhiteSpace(label)||i<0||Field<uint>(option,"Key")==0)
                throw new Exception("Invalid station advertised by host");
            return i;
        }
        throw new Exception("Picker lost the selected aircraft");
    }
    void Frame()
    {
        if(!ready){Begin();return;}
        if(action!=step.Value)
        {
            action=step.Value;
            switch(action)
            {
                case PilotArea:case PilotTracks:case PilotMixed:
                    duty=true;tracks=action==PilotTracks;mixed=action==PilotMixed;
                    originalWeapon=Selected(parked);
                    if(mixed)SpawnPatrol();
                    break;
                case Take:index=VcsRules.Leader(team);break;
                case Invite:case Retry:case SendTracks:case SendMixed:
                    tracks=action==SendTracks;mixed=action==SendMixed;
                    if(tracks)StageContacts();
                    begin=true;break;
                case Refuse:case Accept:
                    if(!VcsRecon.HasOffer||!offerCorrect)throw new Exception("Missing complete pilot offer");
                    if(!VcsRecon.Answer(action==Accept))throw new Exception("Pilot reply failed");
                    if(action==Accept)accepted=true;
                    break;
                case Cancel:
                    if(!VcsRecon.SupportActive||!customerMark)throw new Exception("No accepted order to cancel");
                    VcsRecon.CancelSupport();break;
                case Release:VcsLink.Release();break;
            }
        }
        if(action==0)return;
        if(duty)ObservePilot();else ObserveCaller();
        if(team.Server)ObserveHost();
        if(Time.unscaledTime>=nextLog)
        {
            nextLog=Time.unscaledTime+2;
            Logger.LogInfo($"Support desk step={action} host={team.Server} pilot={duty} slot={VcsKit.Slot} flights={VcsRecon.FlightCount} submit={submitted} invites={invites} offer={VcsRecon.HasOffer} active={VcsRecon.PilotActive} mark={pilotPoint} targets={shownIds} station={offeredStation} assigned={VcsRecon.SupportActive} clean={clean} notice={Vcs.Notice}");
        }
    }
    void ObserveCaller()
    {
        privateOnly&=!VcsRecon.HasOffer&&!VcsRecon.PilotActive;
        if(action==Take)
        {
            if(!Mine)
            {
                if(!VcsLink.Pending&&Time.unscaledTime>=nextTake)
                {VcsLink.Take(team,index);nextTake=Time.unscaledTime+.85f;}
                return;
            }
            if(token==0)
            {
                token=VcsLink.Assignment(team);
                if(GameManager.IsHeadless||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
                    VcsKit.SelectMember(team,index);
                VcsKit.Equip(3);
                aim=FindMark();
                readyAt=Time.time+1.1f;
            }
        }
        if(action==Release)
        {
            restored=!VcsLink.Local&&!VcsLink.Pending&&!VcsRecon.SupportActive&&!VcsRecon.DeskOpen;
            return;
        }
        if(token==0)return;
        ownership&=Mine&&token==VcsLink.Assignment(team);
        if(!ownership)return;
        if(!tracks)
        {
            var rot=Quaternion.LookRotation(aim.ToLocalPosition()-Eye).eulerAngles;
            Vcs.Yaw=rot.y;Vcs.Pitch=Mathf.DeltaAngle(0,rot.x);
        }
        if(begin&&Sighted){OpenPicker();begin=false;}
        if(selecting&&action!=SendTracks&&Time.unscaledTime>=nextSelect)
        {
            nextSelect=Time.unscaledTime+.1f;
            SubmitWhenReady();
        }
        if(VcsRecon.SupportActive)
        {
            wasActive=true;
            if(tracks)
            {
                customerMark|=!VcsRecon.AreaMark(out _)&&VcsTactical.StrikeCount==2&&
                    VcsTactical.StrikeTrack(0)==first&&VcsTactical.StrikeTrack(1)==second;
            }
            else if(VcsRecon.AreaMark(out var mark))
            {
                customerPoint=Location(mark);
                if((mark-aim).sqrMagnitude<.25f)customerMark=true;
            }
        }
        if(action==Invite&&wasActive&&!VcsRecon.SupportActive&&Time.time>=lastSend+6f&&!VcsRecon.DeskOpen)
            retryReady=!VcsRecon.AreaMark(out _);
        if(action==Cancel&&wasActive&&!VcsRecon.SupportActive&&!VcsRecon.AreaMark(out _)&&
           !VcsRecon.DeskOpen&&VcsTactical.StrikeCount==0)clean=true;
    }
    void OpenPicker()
    {
        // Supply exactly the same data the sight cursor or E selection produces.
        // Do runs the normal validation, opens the picker and requests the list.
        var t=typeof(VcsTactical);
        AccessTools.Method(t,"ValidateTracks").Invoke(null,new object[]{team});
        var list=(List<Unit>)AccessTools.Field(t,"strikeTracks").GetValue(null);
        list.Clear();
        if(tracks){list.Add(first);list.Add(second);}
        AccessTools.Field(t,"hover").SetValue(null,null);
        AccessTools.Field(t,"mark").SetValue(null,tracks?default(GlobalPosition):aim);
        AccessTools.Field(t,"hasMark").SetValue(null,!tracks);
        AccessTools.Method(t,"Do").Invoke(null,new object[]{team,TacticalTask.Strike});
        if(!VcsRecon.DeskOpen)throw new Exception("Air support picker did not open: "+Vcs.Notice);
        opened=selecting=true;wasActive=customerMark=false;
    }
    void SubmitWhenReady()
    {
        if(!VcsRecon.DeskOpen)throw new Exception("Picker closed before confirmation: "+Vcs.Notice);
        Aircraft person=null,ai=null;
        for(int i=0;i<VcsRecon.FlightCount;i++)
        {
            var a=VcsRecon.Flight(i);
            if(!a||a==parked)continue;
            if(a.IsLanded()||a.Player)person=a;else ai=a;
        }
        if(!person||mixed&&!ai)return;
        station=Advertised(person,out weaponName);
        if(mixed)patrolStation=Advertised(ai,out _);
        if(action==Invite)station=-1;
        if(!VcsRecon.Choose(person,station))throw new Exception("Human pilot selection failed");
        if(mixed)
        {
            if(!VcsRecon.Choose(ai,patrolStation))throw new Exception("AI pilot selection failed");
            aiSelected=true;
        }
        if(!VcsRecon.Submit())throw new Exception("Request was not submitted: "+Vcs.Notice);
        selecting=false;submitted++;lastSend=Time.time;
        Logger.LogInfo($"Requested {person.persistentID.Id} station {station} {weaponName}, AI {aiSelected} station {patrolStation} point {Location(aim)} targets {requestedIds}");
    }
    void ObservePilot()
    {
        privateOnly&=!VcsRecon.SupportActive&&!VcsLink.Local;
        retained&=parked&&parked.Player==me&&me&&me.Aircraft==parked&&!parked.disabled&&
            Equals(Selected(parked),originalWeapon);
        if(VcsRecon.HasOffer&&!hadOffer)
        {
            invites++;hadOffer=true;offerCorrect=false;
            offeredStation=VcsRecon.PilotWeapon;
            if(!PickStore(parked,out station,out weaponName))throw new Exception("Pilot lost its available stores");
            if(tracks)shownIds=$"{VcsRecon.PilotTarget(0)}, {VcsRecon.PilotTarget(1)}";
            Logger.LogInfo($"Pilot received offer {invites}, requested station {offeredStation}, targets {shownIds}");
        }
        if(VcsRecon.HasOffer)
        {
            bool autoWeapon=!mixed&&!tracks&&invites==1;
            offerCorrect|=!VcsRecon.PilotActive&&offeredStation==(autoWeapon?-1:station)&&
                VcsRecon.PilotTargets==(tracks?2:0);
        }
        else
        {
            hadOffer=false;
            if(action==Refuse&&!VcsRecon.PilotActive)declined=true;
        }
        if(accepted&&VcsRecon.PilotActive)
        {
            if(activeSince==0)activeSince=Time.unscaledTime;
            bool valid=VcsRecon.PilotWeapon==offeredStation&&VcsRecon.PilotTargets==(tracks?2:0);
            if(VcsRecon.PilotMark(out var pin))
            {
                pilotPoint=Location(pin);
                if(tracks)
                {
                    uint a=VcsRecon.PilotTarget(0),b=VcsRecon.PilotTarget(1);
                    shownIds=$"{a}, {b}";
                    valid&=a!=b&&Contact(a,out var aPos)&&Contact(b,out var bPos)&&
                        ((pin-aPos).sqrMagnitude<400f||(pin-bPos).sqrMagnitude<400f);
                }
                else valid&=VcsRecon.PilotTarget(0)==0&&ExpectedTerrain(pin);
                marker|=valid;
            }
            controls|=retained&&marker&&Time.unscaledTime-activeSince>=1.1f;
        }
        else if(accepted&&controls&&!VcsRecon.HasOffer&&!VcsRecon.PilotMark(out _))clean=true;
    }
    bool Contact(uint id,out GlobalPosition p)
    {
        p=default;
        if(id==0||!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.NetworkHQ==me.HQ||
           !unit.definition||unit.definition.jsonKey!="MBT1"||unit.disabled)return false;
        p=unit.GlobalPosition();return true;
    }
    void ObserveHost()
    {
        int active=VcsLink.ControlledMember(team);
        if(active>=0)
        {
            var driver=VcsMotor.Driver(team.Members[active]);
            remoteOptics=driver!=null&&driver.Slot==3&&Time.time>=driver.ReadyAt;
            if(!recipient)
            {
                var operatorPlayer=VcsLink.Controller(team);
                foreach(var id in me.HQ.factionUnits)
                    if(id.TryGetUnit(out var unit)&&unit is Aircraft a&&a&&a.Player&&a.Player!=operatorPlayer)
                    {recipient=a;break;}
            }
        }
        if(recipient)
        {
            retained&=SquadNet.Controls(recipient.Player,recipient);
            if(VcsRecon.Assigned(recipient))
            {
                var assignments=(IDictionary)AccessTools.Field(typeof(VcsRecon),"sorties").GetValue(null);
                var request=assignments[recipient];
                retained&=request!=null&&Field<bool>(request,"Human")&&Field<Player>(request,"Crew")==recipient.Player&&
                    Field<Pilot>(request,"Pilot")==null&&Field<Squad>(request,"Caller")==team;
                if(retained&&!Field<bool>(request,"Offered"))
                {
                    var slot=Field<int>(request,"WeaponIndex");
                    bool valid=slot>=0&&SupportStores.Valid(recipient,slot)&&
                        SupportStores.Key(recipient,slot)==Field<uint>(request,"WeaponKey");
                    if(tracks)
                    {
                        var targets=Field<List<Unit>>(request,"Selections");
                        valid&=targets!=null&&targets.Count==2&&targets[0]==first&&targets[1]==second;
                    }
                    else valid&=Field<bool>(request,"AreaCall")&&ExpectedTerrain(Field<GlobalPosition>(request,"Area"));
                    authorized|=valid;
                }
            }
            else if(authorized)serverClosed=true;
        }
        if(patrol)
        {
            if(VcsRecon.Assigned(patrol))
            {
                var flights=(IDictionary)AccessTools.Field(typeof(VcsRecon),"sorties").GetValue(null);
                if(!flights.Contains(patrol))throw new Exception("Assigned AI has no sortie");
                var assignment=flights[patrol];
                var slot=Field<int>(assignment,"WeaponIndex");
                if(!PickStore(patrol,out patrolStation,out _))throw new Exception("Archer's selected station was lost");
                aiAssigned|=slot==patrolStation&&slot>=0&&Field<Squad>(assignment,"Caller")==team&&
                    Field<bool>(assignment,"AreaCall")&&Field<bool>(assignment,"Searching")&&PatrolReady&&
                    ExpectedTerrain(Field<GlobalPosition>(assignment,"Area"))&&
                    SupportStores.Preference(patrol,slot,patrol.weaponStations[slot])==1f;
            }
            else if(aiAssigned&&PatrolReady)aiReleased=true;
        }
        if(active<0&&clean&&recipient&&VcsLink.Assignment(team)==0&&
           team.Members.All(m=>VcsMotor.Driver(m)==null))restored=true;
    }
    static Vector3 Candidate(float distance,int i)=>Atlas.ToLocalPosition()+Quaternion.Euler(0,15*i-12,0)*Vector3.forward*distance;
    static readonly float[] distances={195f,140f,95f,64f};
    GlobalPosition FindMark()
    {
        foreach(float d in distances)
        for(int i=0;i<24;i++)
        {
            var center=Candidate(d,i);
            if(!Physics.Raycast(center+Vector3.up*70,Vector3.down,out var hit,140,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)||
                hit.normal.y<.85f||WalkSurface.Owner(hit.collider)||!ShotPath.Segment(Eye,hit.point+Vector3.up*.45f,team.Vehicle,null))continue;
            return hit.point.ToGlobalPosition();
        }
        throw new Exception("No visible terrain near Atlas");
    }
    static bool ExpectedTerrain(GlobalPosition point)
    {
        // The two peers have separate floating origins. Check a point against
        // the authored footprint, and record exact global coordinates on both.
        var pos=point.ToLocalPosition();
        foreach(float d in distances)
        for(int i=0;i<24;i++)
        {
            if(ParaFlight.Horizontal(Candidate(d,i)-pos).sqrMagnitude>.25f)continue;
            if(Physics.Raycast(pos+Vector3.up*3,Vector3.down,out var hit,6f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)&&
                Mathf.Abs(hit.point.y-pos.y)<.8f)return true;
        }
        return false;
    }
    void StageContacts()
    {
        // The two MBTs are the only hostile ground vehicles in this mission.
        // Register observations in the host faction database, as in Tracks.
        if(!team.Server)throw new Exception("Contacts are host-only");
        var hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase)
            .Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=me.HQ);
        var prefab=Encyclopedia.i.vehicles.First(x=>x&&x.jsonKey=="MBT1").unitPrefab;
        for(int i=0;i<18;i++)
        {
            var p=Eye+Vector3.back*(2900f-120f*(i/2))+Vector3.right*((i%2==0?1:-1)*260);
            if(!Physics.Raycast(p+Vector3.up*1100f,Vector3.down,out var hit,1320f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                hit.normal.y<.90f||WalkSurface.Owner(hit.collider))continue;
            var target=Spawner.i.SpawnVehicle(prefab,(hit.point+Vector3.up*.22f).ToGlobalPosition(),Quaternion.identity,
                Vector3.zero,hostile,"Support contact "+i,1,true,null);
            if(!target)continue;
            target.HQ.Value=hostile;
            if(!target.persistentID.TryGetUnit(out var unit)||unit!=target)
                UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
            foreach(var turret in target.GetComponentsInChildren<Turret>(true))turret.enabled=false;
            var info=new TrackingInfo(target);
            info.UpdateInfo(target.transform.position.ToGlobalPosition());info.lastSpottedTime=Time.timeSinceLevelLoad;
            me.HQ.trackingDatabase[target.persistentID]=info;
            me.HQ.RpcUpdateTrackingInfo(target.persistentID);
            if(!first)first=target;else{second=target;break;}
        }
        if(!second)throw new Exception("Two reported MBTs could not be staged");
        Physics.SyncTransforms();NativeContacts.Reset();
        requestedIds=$"{first.persistentID.Id}, {second.persistentID.Id}";
        readyAt=Time.time+.75f;
    }
    void SpawnPatrol()
    {
        if(!team.Server)throw new Exception("AI patrol is host-only");
        var type=Encyclopedia.i.aircraft.First(d=>d&&d.jsonKey=="UtilityHelo1");
        var sets=type.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
        var mounts=Enumerable.Repeat(Loadout.Mount.Empty,sets.Length).ToList();
        for(int i=0;i<sets.Length;i++)
        {
            var missile=sets[i]?.weaponOptions?.FirstOrDefault(w=>w&&w.jsonKey=="ATGM1_quad");
            if(!missile)continue;
            mounts[i]=new Loadout.Mount(missile);
            patrol=Spawner.i.SpawnAircraft(null,type.unitPrefab,new Loadout(mounts),.75f,default(LiveryKey),
                new GlobalPosition(27906,560,-26800),Quaternion.identity,Vector3.forward*36f,null,
                me.HQ,"Archer One",1f,.5f);
            if(!patrol||!patrol.rb)throw new Exception("Native Ibis spawn failed");
            patrol.HQ.Value=me.HQ;
            return;
        }
        throw new Exception("No compatible ATGM station for Archer One");
    }
}
