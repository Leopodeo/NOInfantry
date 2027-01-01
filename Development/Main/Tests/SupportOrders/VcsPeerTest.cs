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

// Isolated framework fixture. The headless peer supplies its picked terrain
// point and sight direction, then uses the game's actual possession, input,
// tactical order, authorization, AI and status channels on both machines.
[BepInPlugin("leo.vcs.supportcheck","BattleSpace air support orders","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    ConfigEntry<int> step;
    Squad team;
    Aircraft support;
    int seen,errors,operatorIndex=-1,originalIndex=-1;
    uint initialLease,firstOrder,setup;
    float stable,readyAt,nextTake,nextLog,assignedAt=-1,releaseAt=-1;
    bool ready,remoteOptics,requested,forwarded,denied,searched,held,rebound,locked,selected,cleared,released,returned;
    bool ownOnly=true;
    string reason="";
    GlobalPosition aim;
    Unit first,second;
    bool Mine=>team&&VcsLink.Local==team&&VcsLink.Index>=0;
    bool Sighted=>Mine&&setup==VcsLink.Assignment(team)&&VcsKit.Slot==3&&Time.time>=readyAt;
    bool Assigned=>support&&VcsRecon.Assigned(support);
    bool PilotReady=>support&&!support.disabled&&!support.Player&&!support.IsLanded()&&
        support.pilots!=null&&support.pilots.Any(p=>p&&p.aircraft==support&&p.currentState is AIHeloCombatState);
    static MissionStrip.Row Card=>((List<MissionStrip.Row>)AccessTools.Field(typeof(MissionStrip),"entries")
        .GetValue(null)).Find(c=>c.id=="air");
    object Assignment
    {
        get
        {
            var flights=(IDictionary)AccessTools.Field(typeof(VcsRecon),"sorties").GetValue(null);
            return support&&flights.Contains(support)?flights[support]:null;
        }
    }
    static T Field<T>(object instance,string name)=>(T)AccessTools.Field(instance.GetType(),name).GetValue(instance);
    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
            step=Config.Bind("Probe","Step",0,"1..5 terrain (client), 11..14 reported tracks (host)");
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"step",seen},{"sighted",Sighted},{"remoteOptics",remoteOptics},
        {"private",ownOnly},{"locked",locked},{"searched",searched},{"denied",denied},
        {"held",held},{"rebound",rebound},{"selected",selected},{"cleared",cleared},
        {"assigned",Assigned},{"released",released},{"returned",returned},
        {"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    void SpawnPatrol(Player player)
    {
        // Keep the mission's two spawn slots identical to MP/PeerMotion.
        // A preloaded AI slot caused the framework's hardpoint catalogue
        // validation to fail before the second player could even connect.
        var type=Encyclopedia.i.aircraft.First(d=>d&&d.jsonKey=="UtilityHelo1");
        var sets=type.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
        var mounts=Enumerable.Repeat(Loadout.Mount.Empty,sets.Length).ToList();
        for(int i=0;i<sets.Length;i++)
        {
            var store=sets[i]?.weaponOptions?.FirstOrDefault(w=>w&&w.jsonKey=="ATGM1_quad");
            if(!store)continue;
            mounts[i]=new Loadout.Mount(store);
            support=Spawner.i.SpawnAircraft(null,type.unitPrefab,new Loadout(mounts),.75f,default(LiveryKey),
                new GlobalPosition(27906,560,-26800),Quaternion.identity,Vector3.forward*36f,null,
                player.HQ,"Archer One",1f,.5f);
            if(!support||!support.rb)throw new Exception("Native patrol Ibis spawn failed");
            support.HQ.Value=player.HQ;
            Logger.LogInfo("Spawned airborne Ibis from live loadout, ATGM1_quad slot "+i);
            return;
        }
        throw new Exception("Ibis has no compatible ATGM1_quad hardpoint");
    }
    void Frame()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player?.Aircraft||!player.HQ)return;
        if(!ready)
        {
            if(player.AircraftSpawnPending||!player.Aircraft.rb||!player.Aircraft.IsLanded()||
                player.Aircraft.rb.linearVelocity.sqrMagnitude>4f){stable=0;return;}
            if(stable==0)stable=Time.unscaledTime;
            if(Time.unscaledTime-stable<1.6f)return;
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="STANDARD_SQUAD"&&
                x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,player)&&VcsRules.Leader(x)>=0);
            if(!team)return;
            if(team.Server)
            {
                if(!SquadNet.HasRemotePeers)return;
                if(ReferenceEquals(support,null))SpawnPatrol(player);
                if(!PilotReady||!player.HQ.factionUnits.Contains(support.persistentID)||
                    support.weaponStations==null||!support.weaponStations.Any(w=>w!=null&&!w.Cargo&&w.Ammo>0))return;
                NavigationPolicy.Hold(team);team.HoldFire=true;
            }
            ready=true;
        }
        if(seen!=step.Value)
        {
            seen=step.Value;
            if(seen==1||seen==11)operatorIndex=originalIndex=VcsRules.Leader(team);
            if(seen==3)
            {
                operatorIndex=Enumerable.Range(0,team.Members.Length).First(i=>i!=originalIndex&&VcsRules.Eligible(team,i));
                nextTake=0;
            }
            if(seen==4||seen==13)
            {
                if(!VcsRecon.SupportActive||seen==4&&!VcsRecon.UnlockArea(false))throw new Exception("No live order to cancel");
                VcsRecon.CancelSupport();forwarded=true;
            }
            if(seen==5||seen==14)VcsLink.Release();
        }
        if(seen==1||seen==3||seen==11)
        {
            if(!Mine||VcsLink.Index!=operatorIndex)
            {
                if(!VcsLink.Pending&&Time.unscaledTime>=nextTake)
                {VcsLink.Take(team,operatorIndex);nextTake=Time.unscaledTime+.85f;}
            }
            else if(setup!=VcsLink.Assignment(team))
            {
                setup=VcsLink.Assignment(team);
                if(initialLease==0)initialLease=setup;
                // Headless Vcs.Update intentionally skips SetMember (view and audio).
                if(GameManager.IsHeadless||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
                    VcsKit.SelectMember(team,VcsLink.Index);
                VcsKit.Equip(3);
                if(seen==1)aim=FindMark();
                readyAt=Time.time+1.1f;
            }
        }
        if(Mine&&seen>0&&seen<=2)
        {
            var delta=aim.ToLocalPosition()-Eye;
            if(delta.sqrMagnitude>.1f)
            {
                var rot=Quaternion.LookRotation(delta).eulerAngles;
                Vcs.Yaw=rot.y;Vcs.Pitch=Mathf.DeltaAngle(0,rot.x);
            }
        }
        if(!requested&&Sighted&&(seen==2||seen==12))
        {
            requested=true;
            if(seen==12)StageContacts(player);
            Call(seen==12);
        }
        if(!Mine&&(VcsRecon.SupportActive||Card!=null))ownOnly=false;
        if(team.Server)ObserveServer(player);
        if(Mine&&requested)
        {
            if(VcsRecon.AreaMark(out var mark)&&Card!=null&&Card.title.Length>0&&Card.detail.Contains("m")&&
                (mark-aim).sqrMagnitude<.25f)
            {
                if(seen==2)locked=true;
                if(seen==3&&setup!=initialLease&&VcsLink.Index==operatorIndex&&setup==VcsLink.Assignment(team))
                    rebound=true;
            }
            if(forwarded&&!VcsRecon.SupportActive&&!VcsRecon.AreaMark(out _)&&Card==null&&
                VcsTactical.StrikeCount==0&&(!team.Server||!Assigned))cleared=true;
        }
        if(Time.unscaledTime>=nextLog)
        {
            nextLog=Time.unscaledTime+1.6f;
            Logger.LogInfo($"Support {seen} host={team.Server} owner={Mine} lease={VcsLink.Assignment(team)} pilot={PilotReady} assigned={Assigned} slot={VcsKit.Slot} lock={locked} rebound={rebound} private={ownOnly} message={Vcs.Notice}");
        }
    }
    void ObserveServer(Player player)
    {
        int i=VcsLink.ControlledMember(team);
        if(i>=0&&!Mine)
        {
            var driver=VcsMotor.Driver(team.Members[i]);
            remoteOptics=driver!=null&&driver.Slot==3&&Time.time>=driver.ReadyAt;
        }
        if(Assigned)
        {
            var r=Assignment;
            uint id=Field<uint>(r,"Order");
            if(assignedAt<0)
            {
                assignedAt=Time.time;firstOrder=id;initialLease=VcsLink.Assignment(team);
                if(!Mine)
                {
                    VcsRecon.Recall(player,team,id,out bool accepted);
                    denied=!accepted&&Assigned;
                }
            }
            if(!Mine)
            {
                if(Field<bool>(r,"AreaCall")&&Field<bool>(r,"Searching")&&PilotReady&&id==firstOrder&&
                    Field<Squad>(r,"Caller")==team&&Time.time>assignedAt+2.3f)searched=true;
                if(searched&&VcsLink.Assignment(team)!=initialLease&&Field<uint>(r,"Lease")==VcsLink.Assignment(team)
                    &&i>=0&&id==firstOrder&&PilotReady)held=true;
            }
            else if(seen==12)
            {
                var current=Field<Unit>(r,"Target");
                var other=Field<List<Unit>>(r,"Selections");
                selected|=VcsRecon.SupportActive&&!VcsRecon.AreaMark(out _)&&Card!=null&&
                    Card.status=="ENGAGING"&&VcsTactical.StrikeCount==2&&!Field<bool>(r,"AreaCall")&&
                    (current==first||current==second)&&other?.Count==1&&other[0]==(current==first?second:first);
            }
        }
        else if(assignedAt>=0)
        {
            if(releaseAt<0)releaseAt=Time.time;
            if(Time.time>releaseAt+.55f&&support&&!support.disabled&&!support.Player&&
                support.pilots.Any(p=>p&&p.aircraft==support&&p.currentState!=null))released=true;
            returned=released&&VcsLink.Assignment(team)==0&&team.Members.All(m=>VcsMotor.Driver(m)==null);
        }
    }
    Vector3 Eye=>team.Members[VcsLink.Index].Part.transform.position+Vector3.up*1.62f;
    GlobalPosition FindMark()
    {
        var eye=Eye;
        foreach(float d in new[]{195f,140f,95f,64f})
        for(int i=0;i<24;i++)
        {
            var center=eye+Quaternion.Euler(0,15*i,0)*Vector3.right*d;
            if(!Physics.Raycast(center+Vector3.up*70,Vector3.down,out var hit,140,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)||
                hit.normal.y<.85f||WalkSurface.Owner(hit.collider)||!ShotPath.Segment(eye,hit.point+Vector3.up*.45f,team.Vehicle,null))continue;
            return hit.point.ToGlobalPosition();
        }
        throw new Exception("No visible terrain near Atlas");
    }
    void Call(bool tracks)
    {
        // Only synthesize the menu's selection. Do performs the normal
        // validation, sends the order and processes its real acknowledgment.
        var t=typeof(VcsTactical);
        AccessTools.Method(t,"ValidateTracks").Invoke(null,new object[]{team});
        var list=(List<Unit>)AccessTools.Field(t,"strikeTracks").GetValue(null);
        list.Clear();
        if(tracks){list.Add(first);list.Add(second);}
        AccessTools.Field(t,"hover").SetValue(null,null);
        AccessTools.Field(t,"mark").SetValue(null,tracks?default(GlobalPosition):aim);
        AccessTools.Field(t,"hasMark").SetValue(null,!tracks);
        AccessTools.Method(t,"Do").Invoke(null,new object[]{team,TacticalTask.Strike});
        // This legacy fixture covers automatic assignment. The new
        // aircraft picker leaves the request uncommitted until Auto.
        if(!VcsRecon.DeskOpen||!VcsRecon.Auto())throw new Exception("Air support Auto did not submit the request");
        Logger.LogInfo("Issued air support at "+(tracks?"two surface contacts":aim.ToString())+"  "+Vcs.Notice);
    }
    void StageContacts(Player player)
    {
        var hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=player.HQ);
        var prefab=Encyclopedia.i.vehicles.First(x=>x&&x.jsonKey=="MBT1").unitPrefab;
        var axis=ParaFlight.Horizontal(support.transform.position-Eye).normalized;
        for(int i=0;i<18;i++)
        {
            var p=Eye+axis*(2900f-120f*(i/2))+Vector3.Cross(axis,Vector3.up)*((i%2==0?1:-1)*260);
            if(!Physics.Raycast(p+Vector3.up*1100f,Vector3.down,out var hit,1320f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)
                ||hit.normal.y<.90f||WalkSurface.Owner(hit.collider))continue;
            var target=Spawner.i.SpawnVehicle(prefab,(hit.point+Vector3.up*.22f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,hostile,"Support contact "+i,1,true,null);
            if(!target)continue;
            target.HQ.Value=hostile;
            if(!target.persistentID.TryGetUnit(out var unit)||unit!=target)
                UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
            foreach(var turret in target.GetComponentsInChildren<Turret>(true))turret.enabled=false;
            var info=new TrackingInfo(target);
            info.UpdateInfo(target.transform.position.ToGlobalPosition());info.lastSpottedTime=Time.timeSinceLevelLoad;
            player.HQ.trackingDatabase[target.persistentID]=info;
            if(!first)first=target;else{second=target;break;}
        }
        if(!second)throw new Exception("Unable to stage two support contacts");
        Physics.SyncTransforms();NativeContacts.Reset();
    }
}
