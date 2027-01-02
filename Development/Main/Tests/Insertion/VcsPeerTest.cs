using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// This fixture observes a saved AI airframe. It never writes a flight plan,
// moves a pilot, spawns a soldier, advances a chute or commands a release.
[BepInPlugin(Guid,"Private AI passenger paradrop","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.jumpproof";
    const int Size=10;
    static VcsPeerTest self;
    Harmony hooks;
    ConfigEntry<int> step;
    Player player;
    Aircraft ride,parked;
    MountedUnit mount;
    Squad team;
    Member[] original;
    Member rider;
    GlobalPosition mark,origin,openedAt;
    uint carrier,teamId,token,requestId;
    int index=-1,errors,orders,acks,stepSeen,observedMode=-1,requestedMode=-1,peakOpen,seenChutes;
    float start,lastLog,orderedAt,settleAt,openedTime,initialDistance,distance,progress,travel,releaseHeight;
    float releaseRange,canopyLoss,canopyTravel,landedRange,elapsed,dropTime;
    bool ready,joining,aboard,ordering,accepted,route,pilot,approach,release,opened,descending,guidedAim,landed,done;
    bool retained=true;
    string reason="",reply="",state="",phase="";
    readonly bool[] witnessed=new bool[Size];

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"1 claim the mission cargo, 2 straight drop, 3 guided drop");
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsOrders),"Send"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Sending)));
        hooks.Patch(AccessTools.Method(typeof(VcsOrders),"Receipt"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Receipt)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    // Keep the normal Ibis payload. Bound the framework's hardpoint telemetry.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Sending(byte[] __0)
    {
        if(!self||!self.ordering||__0==null||__0.Length<4)return;
        self.requestId=BitConverter.ToUInt32(__0,0);self.orders++;
    }
    static void Receipt(MapOrderReceipt.Result __0)
    {
        if(!self||self.requestId==0||__0.Id!=self.requestId)return;
        self.acks++;self.reply=__0.Text??"";
        self.accepted=__0.Accepted>0;
    }
    static void Check(bool good,string text){if(!good)throw new InvalidOperationException(text);}
    static float Range(GlobalPosition a,GlobalPosition b)=>ParaFlight.Horizontal(a-b).magnitude;
    string Trace()=>$"step={stepSeen} team={teamId} aircraft={carrier} mode={team?.Mode} pilot={state} "+
        $"phase={phase} lease={token} command={requestId} reply={reply} notice={Vcs.Notice} "+
        $"distance={distance:F0} flight={elapsed:F1}s chuteLoss={canopyLoss:F1} chutes={seenChutes}";
    public Dictionary<string,object> AgenticState()=>new(){
        {"ready",ready},{"aboard",aboard},{"step",stepSeen},{"carrier",carrier},{"teamId",teamId},{"token",token},
        {"orders",orders},{"acks",acks},{"accepted",accepted},{"reply",reply},{"route",route},{"pilot",pilot},
        {"approach",approach},{"distance",distance},{"startRange",initialDistance},{"progress",progress},{"travel",travel},
        {"markX",mark.x},{"markZ",mark.z},{"requestedMode",requestedMode},{"jumpMode",observedMode},
        {"phase",phase},{"pilotState",state},{"released",release},{"releaseHeight",releaseHeight},{"releaseRange",releaseRange},
        {"dropTime",dropTime},{"opened",opened},{"descending",descending},{"canopyLoss",canopyLoss},{"canopyTravel",canopyTravel},
        {"peakOpen",peakOpen},{"chutes",seenChutes},{"guidedAim",guidedAim},{"landed",landed},{"landedRange",landedRange},
        {"alive",team?team.AliveCount:0},{"retained",retained},{"elapsed",elapsed},{"choosing",VcsCommand.ChoosingInsertion},{"done",done},
        {"errors",errors},{"reason",reason},{"trace",Trace()}
    };

    bool FindRide()
    {
        if(!GameManager.GetLocalPlayer<Player>(out player)||!player||!player.HQ||!player.Aircraft||
            !player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return false;
        parked=player.Aircraft;
        if(!ride)ride=FindObjectsOfType<Aircraft>().FirstOrDefault(a=>a&&a.IsServer&&!a.Player&&a!=parked&&
            a.HQ.Value==player.HQ&&Transport.IsIbis(a.definition)&&!a.IsLanded()&&Transport.Fresh(a).Length==1);
        if(!ride)return false;
        mount=Transport.Fresh(ride).SingleOrDefault();
        if(!mount||!VcsCabin.Eligible(ride,mount)||!ride.LocalSim||ride.radarAlt<50||
            !VcsAirMission.Plan(ride,out var old,out _)||Mathf.Abs(old.z+19100)>15)return false;
        if(start==0)start=Time.time;
        if(Time.time-start<.8f)return false;
        carrier=ride.persistentID.Id;
        Check(Transport.SeatsUsed(ride)==Size&&ParachuteKit.Available(mount)&&
            mount.definition.unitPrefab.GetComponent<Squad>().Spec.Key=="PARATROOPER","Missing the ten airborne paratroopers");
        return true;
    }
    void Claim()
    {
        if(!joining)
        {
            if(step.Value!=1)return;
            joining=true;stepSeen=1;
            VcsManifest.Request(ride,mount);
        }
        var s=VcsLink.Local;
        if(!s||s.Mode!=SquadMode.Carried||s.CarrierId!=carrier||!VcsView.Seated||!VcsJourney.Tracking)return;
        var occupants=Transport.Carried(ride);
        Check(s.Server&&s.Spec.Key=="PARATROOPER"&&ParachuteKit.Available(s)&&s.AliveCount==Size&&
            occupants.Length==1&&occupants[0]==s&&Transport.Fresh(ride).Length==0&&Transport.SeatsUsed(ride)==Size,
            "The live paratroopers did not replace the original cargo mount");
        team=s;teamId=s.Vehicle.persistentID.Id;token=VcsLink.Assignment(s);index=VcsLink.Index;
        Check(index==VcsRules.Leader(s)&&index>=0&&token!=0&&VcsLink.Controls(player,s),"Passenger control was not granted");
        original=s.Members.ToArray();rider=original[index];aboard=true;
    }
    // Use real terrain and the same two landing checks as the order handler.
    // Avoid a roof or slope if the first mark no longer has a clear footprint.
    bool SelectSite(bool straight,out GlobalPosition site)
    {
        foreach(float x in straight?new[]{27877f,27930f,27817f}:new[]{28025f,27965f,27922f})
        foreach(float z in new[]{-18860f,-18922f,-18788f})
        {
            if(!AircraftLandingZones.Surface(new GlobalPosition(x,139,z),out var surface)||
                !ParachutePlan.LandingZone(surface,out var center))continue;
            bool clear=true;
            foreach(var d in new[]{Vector3.forward,Vector3.right,Vector3.back,Vector3.left})
            {
                var sample=(center.ToLocalPosition()+d*24f).ToGlobalPosition();
                if(!ParachutePlan.LandingZone(sample,out var edge)||Mathf.Abs(edge.y-center.y)>3f){clear=false;break;}
            }
            if(clear&&(n>1||AIAircraftPolicy.TryLandSurface(center.ToLocalPosition(),ride,out var g)&&
                AIAircraftPolicy.GroundFootprint(ride,g)&&AIAircraftPolicy.GroundFootprint(ride,g,true))){site=center;return true;}
        }
        site=default;return false;
    }

    bool retryChecked,waitingOnBadSite;
    float badSiteAt;
    void BadSite()
    {
        if(waitingOnBadSite)
        {
            if(acks==0||Time.unscaledTime-badSiteAt<.85f)return;
            Check(!accepted&&acks==1&&orders==1,"Expected one refused order "+reply);
            Check(VcsCommand.Marking&&!VcsCommand.ChoosingInsertion&&DynamicMap.mapMaximized,"Rejected LZ closed map");
            Logger.LogInfo("Rejected landing, picker retained: "+reply);
            orders=acks=0;requestId=0;ordering=false;retryChecked=true;
            return;
        }
        VcsJourney.OpenDropMap(0);
        Check(VcsCommand.Marking,"Map not open at rejection check");
        VcsCommand.ChooseInsertion(new GlobalPosition(500000,0,500000));
        Check(!VcsCommand.ChoosingInsertion&&VcsCommand.Marking&&DynamicMap.mapMaximized&&orders==0,"Invalid point left placement");
        // Look for terrain where a passenger can place a pin but the
        // server cannot safely put the entire helicopter down.
        for(int i=1;i<=180;i++)
        {
            var p=parked.transform.position+Quaternion.Euler(0,i*61f,0)*Vector3.forward*i*1.6f;
            if(!AircraftLandingZones.Surface(p.ToGlobalPosition(),out var at))continue;
            if(AIAircraftPolicy.TryLandSurface(at.ToLocalPosition(),ride,out var floor)&&AIAircraftPolicy.GroundFootprint(ride,floor))continue;
            ordering=true;waitingOnBadSite=true;badSiteAt=Time.unscaledTime;
            VcsCommand.ChooseInsertion(at);
            Check(VcsCommand.ConfirmInsertion(0),"Invalid footprint not sent");
            return;
        }
        throw new InvalidOperationException("No unsuitable footprint");
    }
    int n;
    float last;
    static readonly int[] modes={0,1,4,3,2};
    void Frame()
    {
        if(!ready){ready=FindRide();return;}
        if(!aboard){Claim();return;}
        Check(VcsLink.Local==team&&VcsLink.Assignment(team)==token&&team.Mode==SquadMode.Carried,"Lost passenger");
        if(step.Value==1||orders==n&&Time.unscaledTime-last<.32f)return;
        if(!retryChecked){BadSite();return;}
        if(!ordering)
        {
            Check(SelectSite(modes[n]==4,out mark),"No pin site");
            ordering=true;
            if(n!=0)VcsJourney.OpenDropMap(0);
            Check(VcsCommand.Marking,"Map not open. Focus "+Application.isFocused+" notice "+Vcs.Notice);
            VcsCommand.ChooseInsertion(mark);
            Check(VcsCommand.ChoosingInsertion&&orders==n,"Pin dispatched early");
            Check(VcsCommand.SetApproach(modes[n]==0?RotorStyle.Flare:RotorStyle.Tight),"Approach unavailable");
            if(n==0)Check(Vcs.Until<=Time.unscaledTime||Vcs.Notice!=reply,"Old refusal above new pin");
            Check(!VcsCommand.ConfirmInsertion(-1)&&!VcsCommand.ConfirmInsertion(5),"Bad index accepted");
            stepSeen=2;last=Time.unscaledTime;
            return;
        }
        if(step.Value!=3)return;
        int row=modes[n];
        if(orders==n)
        {
            Check(VcsCommand.ChoosingInsertion,"Choice lost");
            Check(VcsCommand.ConfirmInsertion(row),"Cannot choose row "+row+" "+Vcs.Notice);
            Check(!VcsCommand.ConfirmInsertion(row)&&orders==n+1,"Duplicate order");
            last=Time.unscaledTime;
        }
        if(acks!=orders)return;
        Check(!VcsCommand.Marking&&!DynamicMap.mapMaximized,"Accepted LZ did not close picker");
        Check(accepted,"Choice "+row+" rejected "+reply);
        Check(VcsAirPolicy.Trip(ride,out var plan,out _,out _)&&plan.Authored&&Range(plan.Site,mark)<8,"Lost plan");
        Check(plan.ArrivalStyle==(row==0?RotorStyle.Flare:row==1?RotorStyle.Tight:RotorStyle.Auto),"Wrong pilot preference");
        Check(row==0?plan.Method==Insertion.Ground:row==1?plan.Method==Insertion.Rope:
          plan.Method==Insertion.Parachute&&plan.AuthoredJumpMode==4-row,"Wrong sortie method");
        Logger.LogInfo("Choice "+row+" accepted "+plan.Method+" "+plan.AuthoredJumpMode+" "+reply);
        ordering=false;n++;last=Time.unscaledTime;
        done=n==modes.Length;
    }
    void LateUpdate()
    {
        if(!self||done||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            Frame();
            if(Time.unscaledTime>=lastLog)
            {lastLog=Time.unscaledTime+4f;Logger.LogInfo(Trace());}
        }
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(Trace()+" "+ex);}
    }
}
