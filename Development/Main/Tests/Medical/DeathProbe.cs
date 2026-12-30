using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;

[BepInPlugin("leo.vcs.transitionprobe","VCS death and vehicle handoff check","1.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    ConfigEntry<int> step;
    Harmony hooks;
    Squad team;
    GroundVehicle carrier,tank;
    bool ready,host,lastBlocked,masked,fade,firstSurvivor,passengerSurvivor,free,console,roster;
    bool inputsClean=true,smooth=true,dead;
    bool crewFirst,footFirst,cancelled;
    int switchIndex=-1;
    float stable,at,duration,opaque,killAll;
    int seen,errors,transitions,finished,prior=-1,packets;
    string reason="",firstBad="";
    int firstBadFrame=-1,firstBadTransition,badFrames;
    float firstBadTime;
    Image veil;
    static readonly System.Reflection.FieldInfo localStation=AccessTools.Field(typeof(VcsVehicle),"mine");
    static readonly System.Reflection.FieldInfo vehicleInput=AccessTools.Field(localStation.FieldType,"Input");
    static readonly System.Reflection.FieldInfo pointer=AccessTools.Field(typeof(VcsVehicle),"overlayPointer");
    static bool Neutral(VcsInput x)=>!x.Fire&&!x.Aim&&!x.Reload&&!x.Sprint&&x.X==0&&x.Y==0&&
        x.Lean==0&&!x.Crouch&&!x.Prone&&x.Handle==0&&x.Stroke==0&&x.Breech==0;
    static string Buttons(VcsInput x)=>$"fire={x.Fire} aim={x.Aim} reload={x.Reload} sprint={x.Sprint} "+
        $"x={x.X} y={x.Y} lean={x.Lean} crouch={x.Crouch} prone={x.Prone} "+
        $"handle={x.Handle} stroke={x.Stroke} breech={x.Breech}";

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"1 take, 2 fatal hit, 3 embark, 4 crew, 5 onboard hit, 6 quick losses, 7 tank, 8 disable, 9-13 simultaneous soldier and crew changes");
        hooks=new Harmony("leo.vcs.transitionprobe");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsDeath),"Message"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Packet)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Packet(InfantryPacket packet,bool __result)
    {
        if(self&&__result&&packet.Kind==140&&packet.Data?.Length==5)self.packets++;
    }
    bool Own=>team&&VcsLink.Local==team&&VcsLink.Index>=0;
    bool Passenger=>Own&&team.Mode==SquadMode.Carried&&team.CarrierId==carrier.persistentID.Id;
    bool OnFoot=>Own&&team.Mode==SquadMode.Ground;
    bool Mounted=>VcsVehicle.Active&&VcsVehicle.Local==carrier;
    bool Armored=>VcsVehicle.Active&&VcsVehicle.Local==tank;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"step",seen},{"foot",OnFoot},{"passenger",Passenger},{"mounted",Mounted},
        {"tank",Armored},{"active",team&&VcsLink.Assignment(team)!=0},{"cockpit",console},{"roster",roster},
        {"blocked",VcsDeath.Blocked},{"masked",masked},{"fade",fade},{"clean",inputsClean},{"smooth",smooth},
        {"transitions",transitions},{"finished",finished},{"duration",duration},{"opaque",opaque},{"packets",packets},
        {"survivor",firstSurvivor},{"borrowedSurvivor",passengerSurvivor},{"free",free},{"errors",errors},
        {"reason",reason},{"notice",Vcs.Notice??""},{"index",VcsLink.Index},{"gone",dead},
        {"badFrames",badFrames},{"firstBad",firstBad},{"firstBadFrame",firstBadFrame},
        {"firstBadTransition",firstBadTransition},{"firstBadTime",firstBadTime},
        {"crewFirst",crewFirst},{"footFirst",footFirst},{"cancelled",cancelled},
        {"different",OnFoot&&VcsLink.Index==switchIndex},{"drive",host&&tank&&VcsVehicle.HasCrew(tank)},
        {"settled",!VcsVehicle.Pending&&!VcsLink.Pending&&!VcsManifest.Pending},
        {"idle",!VcsLink.Local&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsLink.Pending},
        {"liveConsole",VcsVehicle.ConsoleOpen},{"liveRoster",Vcs.Roster},{"liveMenu",VcsTransport.Menu}
    };
    void LateUpdate()
    {
        if(!self||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Frame()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||!player?.Aircraft||
               !player.Aircraft.IsLanded()||player.Aircraft.rb.velocity.sqrMagnitude>4f)return;
            if(stable==0)stable=Time.unscaledTime;
            if(Time.unscaledTime-stable<1.6f)return;
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&x.Spec.Key=="RIFLE_SQUAD"&&
                x.Mode==SquadMode.Ground&&(x.transform.position-player.Aircraft.transform.position).sqrMagnitude<100f*100f&&SquadOwnership.CanCommand(x,player)&&VcsRules.Leader(x)>=0);
            if(!team)return;
            host=team.Server;
            foreach(var id in player.HQ.factionUnits)
                if(id.TryGetUnit(out var unit)&&unit is GroundVehicle u&&u&&u.definition)
                {
                    if(u.definition.jsonKey=="MBT1")tank=u;
                    if(u.definition.jsonKey=="Truck2-MRAP")carrier=u;
                }
            if(!carrier||!tank)return;
            if(host)NavigationPolicy.Hold(team);
            ready=true;
        }
        if(killAll>0&&Time.time>=killAll)
        {
            killAll=0;
            if(team&&team.Vehicle&&!team.Vehicle.disabled)
            {
                foreach(var m in team.Members)if(m.Part&&m.Part.hitPoints>0&&!m.Model.Dead)Fatal(m);
                team.RefreshCasualties();
            }
        }
        if(seen!=step.Value)
        {
            seen=step.Value;
            switch(seen)
            {
                case 1:VcsLink.Take(team,VcsRules.Leader(team));break;
                case 2:
                    if(Own){Vcs.Roster=true;roster=Vcs.Roster;prior=VcsLink.Index;}
                    if(host)KillCurrent();
                    break;
                case 3:
                    if(!host||!GroundTransport.Load(carrier,team,true))throw new Exception("Test boarding rejected");
                    team.GroundAutoDismount=false;
                    break;
                case 4:
                    if(!Passenger)throw new Exception("Passenger not on board");
                    VcsVehicle.Take(carrier,VehicleSeat.Driver);break;
                case 5:
                    if(Own)
                    {
                        prior=VcsLink.Index;
                        if(!GameManager.IsHeadless)
                        {
                            AccessTools.Method(typeof(VcsVehicle),"ToggleConsole").Invoke(null,new object[]{true});
                            console=VcsVehicle.ConsoleOpen;
                        }
                    }
                    if(host)KillCurrent();
                    break;
                case 6:
                    if(host){KillCurrent();killAll=Time.time+.45f;}
                    break;
                case 7:VcsVehicle.Take(tank,VehicleSeat.Commander);break;
                case 8:
                    if(host)tank.DisableUnit();
                    break;
                case 9:
                    if(host||!OnFoot)throw new Exception("Need a remote foot assignment");
                    switchIndex=VcsRules.Cycle(team,VcsLink.Index,1);
                    if(switchIndex<0||switchIndex==VcsLink.Index)throw new Exception("Need another soldier");
                    VcsVehicle.Take(tank,VehicleSeat.Commander);
                    Vcs.TakeSelected(); // F8, then a direct roster request in the same frame.
                    VcsLink.Take(team,switchIndex);
                    crewFirst=VcsVehicle.Pending&&!VcsLink.Pending&&!VcsManifest.Pending&&OnFoot;
                    if(!crewFirst)throw new Exception("Infantry request raced the pending seat request");
                    break;
                case 10:
                    if(host||!Armored||Own)throw new Exception("Independent tank station expected");
                    VcsLink.Take(team,switchIndex);
                    VcsVehicle.Take(carrier,VehicleSeat.Driver);
                    footFirst=VcsLink.Pending&&!VcsVehicle.Pending&&Armored;
                    if(!footFirst)throw new Exception("Crew request raced the pending soldier");
                    break;
                case 11:
                    if(host||!OnFoot)throw new Exception("Infantry control did not return");
                    VcsVehicle.Take(tank,VehicleSeat.Commander);
                    if(!VcsVehicle.Pending)throw new Exception("No remote seat request to cancel");
                    // This is the F9 path while neither authority has acknowledged the switch.
                    VcsVehicle.Release();VcsLink.Release();
                    cancelled=!VcsVehicle.Pending&&!VcsLink.Pending&&!VcsLink.Local&&!VcsVehicle.Active;
                    break;
                case 12:
                    VcsLink.Take(team,VcsRules.Leader(team));break;
                case 13:
                    VcsLink.Release();break;
            }
        }
        bool blocked=VcsDeath.Blocked;
        if(blocked)
        {
            if(!lastBlocked)
            {
                transitions++;
                at=Time.unscaledTime;opaque=0;masked=fade=free=false;
                veil=null;
            }
            var input=Vcs.ReadInput();
            // Check the previous update's cached intent and any borrowed
            // station too. A neutral fresh read alone can hide a one-frame
            // leak between the reliable warning and the seat revocation.
            var station=localStation.GetValue(null);
            var held=station==null?default:(VehicleIntent)vehicleInput.GetValue(station);
            bool overlay=(bool)pointer.GetValue(null);
            bool clean=Neutral(input)&&Neutral(Vcs.Current)&&!held.Fire&&!held.Aim&&held.Throttle==0&&held.Turn==0&&
                !Vcs.Roster&&!VcsTransport.Menu&&!VcsDeployment.Open&&!VcsVehicle.ConsoleOpen&&!VcsScout.Open&&!overlay;
            if(!clean)
            {
                inputsClean=false;
                if(++badFrames==1)
                {
                    firstBadFrame=Time.frameCount;firstBadTransition=transitions;
                    firstBadTime=Time.unscaledTime-at;
                    firstBad=$"read[{Buttons(input)}] cached[{Buttons(Vcs.Current)}] "+
                        $"crew[fire={held.Fire} aim={held.Aim} throttle={held.Throttle} turn={held.Turn}] "+
                        $"roster={Vcs.Roster} ride={VcsTransport.Menu} scout={VcsScout.Open} alt={overlay} "+
                        $"spawn={VcsDeployment.Open} console={VcsVehicle.ConsoleOpen} "+
                        $"mounted={Mounted} station={VcsVehicle.Active} index={VcsLink.Index} packets={packets}";
                    Logger.LogWarning($"First input leak transition {transitions} frame {firstBadFrame} +{firstBadTime:F3}s {firstBad}");
                }
            }
            if(!GameManager.IsHeadless)
            {
                if(!veil)veil=AccessTools.Field(typeof(VcsDeath),"veil").GetValue(null) as Image;
                if(veil&&veil.gameObject.activeInHierarchy)
                {
                    var c=veil.color;
                    if(c.a>.999f&&Mathf.Max(c.r,c.g,c.b)<.01f){masked=true;opaque=Time.unscaledTime-at;}
                    if(c.a>.01f&&c.a<.99f)fade=true;
                }
            }
        }
        if(!blocked&&lastBlocked)
        {
            finished++;
            duration=Time.unscaledTime-at;
            bool lostAll=!VcsLink.Local&&!VcsVehicle.Active&&!VcsView.Active;
            free=lostAll&&(GameManager.IsHeadless||CameraStateManager.i&&
                CameraStateManager.i.currentState==CameraStateManager.i.freeState);
            if(finished==1)firstSurvivor=OnFoot&&prior>=0&&VcsLink.Index!=prior&&VcsRules.Eligible(team,VcsLink.Index);
            if(finished==2)passengerSurvivor=Passenger&&prior>=0&&VcsLink.Index!=prior&&!VcsVehicle.Active&&
                VcsRules.Eligible(team,VcsLink.Index);
            smooth&=duration>=3.1f&&duration<5.9f&&(GameManager.IsHeadless||masked&&fade&&opaque>=2.7f)&&
                (!veil||!veil.gameObject.activeInHierarchy);
            Logger.LogInfo("Transition "+finished+" elapsed "+duration+"s opaque "+opaque+"s survivor "+
                VcsLink.Index+" free "+free+" neutral "+inputsClean);
        }
        lastBlocked=blocked;
        dead=!team||!team.Vehicle||team.Vehicle.disabled;
    }
    static void Fatal(Member m)=>m.Part.TakeDamage(0,0,0,0,m.Part.hitPoints+230,PersistentID.None);
    void KillCurrent()
    {
        int i=VcsLink.ControlledMember(team);
        if(i<0)throw new Exception("No host-authorized soldier to hit");
        Fatal(team.Members[i]);
    }
}
