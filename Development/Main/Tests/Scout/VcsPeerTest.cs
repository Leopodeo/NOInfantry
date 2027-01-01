using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin("leo.vcs.scoutprobe","VCS recon rail and remote flight","1.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    ConfigEntry<int> step;
    Harmony hooks;
    Squad team;
    bool ready,host,steered,seenCamera,neutral=true,aborted,authority,downlink,returned,closed;
    bool atStation,airborne,receivedTurn,hostTurn,circle,terrainOrder,terrainObserved;
    GlobalPosition previousPatrol;
    static float tiltAxis;
    float hostHeading;
    int samples;
    static int button=-1;
    float stable,turnStart,heading,checkpoint,next;
    int seen,errors,heatFrames,flights,priorShots;
    uint id;
    string reason="";
    static KeyCode pulse,press;
    void ReceiverKey()
    {
        if(!team||VcsLink.Local!=team||VcsLink.Index<0)throw new Exception("No local recon operator");
        var issued=VcsKit.Numbers(team.Members[VcsLink.Index]);
        if(issued.Count!=6||issued.Number(VcsKit.Count)!=6)throw new Exception("The recon receiver should follow the fifth issued item");
        Key(KeyCode.Alpha6);
    }
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"Scenario action.");
        hooks=new Harmony("leo.vcs.scoutprobe");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(VcsScout),"Commands"),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(KitNumbers),"Pressed"),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(VcsScout),"Apply"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Observed)));
        var locals=typeof(VcsScout).GetMethods(AccessTools.all).Where(m=>m.Name.Contains("<Commands>"));
        foreach(var m in locals)hooks.Patch(m,transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Observed(byte[] __2,MapOrderReceipt.Result __result)
    {
        if(!self||!self.host||__result.Accepted!=1||__2.Length!=30||self.Flight==null)return;
        if((VcsScout.Order)__2[17]==VcsScout.Order.Right&&!self.receivedTurn)
        {
            self.hostHeading=self.Flight.Heading;
            self.receivedTurn=true;
        }
        if((VcsScout.Order)__2[17]==VcsScout.Order.Watch)
        {
            var point=new GlobalPosition(BitConverter.ToSingle(__2,22),0,BitConverter.ToSingle(__2,26));
            self.terrainObserved=DroneDispatch.DistanceSquared(self.Flight.Patrol,point)<1;
        }
    }
    static bool Down(KeyCode k)=>pulse!=0&&k==pulse;
    static bool Held(KeyCode k)=>press!=0&&k==press||k==KeyCode.D&&self&&self.seen==8&&self.Own;
    static bool Mouse(int i)=>button==i;
    static float Axis(string name)=>name=="Mouse Y"?tiltAxis:0;
    static Vector2 Wheel()=>Vector2.zero;
    static IEnumerable<CodeInstruction> Device(IEnumerable<CodeInstruction> codes)
    {
        var down=AccessTools.Method(typeof(Input),"GetKeyDown",new[]{typeof(KeyCode)});
        var held=AccessTools.Method(typeof(Input),"GetKey",new[]{typeof(KeyCode)});
        var mouse=AccessTools.Method(typeof(Input),"GetMouseButtonDown",new[]{typeof(int)});
        var axis=AccessTools.Method(typeof(Input),"GetAxisRaw",new[]{typeof(string)});
        var wheel=AccessTools.PropertyGetter(typeof(Input),"mouseScrollDelta");
        foreach(var op in codes)
        {
            if(op.Calls(down))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Down));
            if(op.Calls(held))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Held));
            if(op.Calls(mouse))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Mouse));
            if(op.Calls(axis))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Axis));
            if(op.Calls(wheel))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Wheel));
            yield return op;
        }
    }
    void Key(KeyCode edge,KeyCode held=KeyCode.None,int mouse=-1)
    {
        pulse=edge;press=held;button=mouse;
        try{if(!VcsScout.Commands(team))throw new Exception("Operator rejected "+edge);}
        finally{pulse=0;press=0;button=-1;}
    }
    bool Own=>team&&VcsLink.Local==team&&VcsLink.Index>=0;
    GroundDroneLauncher Rack=>team?team.DroneTeam:null;
    DroneFlight Flight=>team?VcsScout.Flight(team):null;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"step",seen},{"foot",Own},{"rail",Rack&&Rack.SettingUp},
        {"setup",Rack?Rack.Elapsed:0},{"aborted",aborted},{"active",team&&VcsLink.Assignment(team)!=0},
        {"link",VcsScout.Video&&Flight!=null},{"desk",VcsScout.Open},{"spent",Rack&&Rack.Gone(0)},
        {"steered",steered},{"camera",seenCamera},{"safe",samples>0&&neutral},{"flight",Flight!=null},
        {"terrainOrder",terrainOrder},{"terrainObserved",terrainObserved},{"station",atStation},{"airborne",airborne},{"observedTurn",hostTurn},{"circle",circle},{"samples",samples},
        {"speed",Flight?.CruiseSpeed??0},{"height",Flight?.CruiseHeight??0},{"yaw",Flight?.Heading??0},
        {"zoom",VcsScout.Power},{"thermal",VcsScout.Infrared&&VcsThermal.Frames>heatFrames+1},
        {"invalidDenied",authority},{"orbitsHome",returned},{"closed",closed},{"same",downlink},
        {"flights",flights},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(!self||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Frame()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player?.Aircraft)return;
        if(!ready)
        {
            if(player.AircraftSpawnPending||!player.Aircraft.rb||!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return;
            if(stable==0)stable=Time.unscaledTime;
            if(Time.unscaledTime-stable<1.6f)return;
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&x.Spec.Key=="DRONE_TEAM"&&
                x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,player)&&VcsRules.Leader(x)>=0);
            if(!team||!Rack)return;
            host=team.Server;
            if(host)NavigationPolicy.Hold(team);
            ready=true;
        }
        if(seen!=step.Value)
        {
            seen=step.Value;
            switch(seen)
            {
                case 1:VcsLink.Take(team,VcsRules.Leader(team));break;
                case 2:priorShots=VcsLink.Shots;ReceiverKey();break;
                case 3:case 5:Key(KeyCode.Return);break;
                case 4:Key(KeyCode.X);break;
                case 6:Key(0,KeyCode.LeftShift);break;
                case 7:Key(0,KeyCode.W);break;
                case 8:heading=Flight.Heading;turnStart=Time.time;Key(0,KeyCode.D);break;
                case 9:Key(0);heatFrames=VcsThermal.Frames;Key(KeyCode.N);break;
                case 10:Key(KeyCode.R);break;
                case 11:id=Flight.Id;ReceiverKey();break;
                case 12:ReceiverKey();break;
                case 13:ReceiverKey();VcsLink.Release();break;
                case 15:
                    // Two axes changed during the same frame. Both must reach
                    // the host despite the core's map-command rate limit.
                    Key(0,KeyCode.S);Key(0,KeyCode.LeftControl);break;
                case 16:Key(KeyCode.C);break;
                case 17:Key(KeyCode.Home,mouse:1);break;
                case 18:
                    // Invoke the receiver's actual ground ray and patrol key,
                    // using the live sensor transform on both rendered and
                    // headless operators. Do not write a target to the drone.
                    previousPatrol=Flight.Patrol;
                    Key(KeyCode.Home);
                    tiltAxis=(Vcs.LookInverted?1:-1)*36f/(Vcs.LookScale*.73f);
                    try{Key(0,mouse:0);}finally{tiltAxis=0;}
                    break;
                case 14:
                    // The observing peer or a stale lease cannot steer a real drone.
                    var f=Flight;
                    var bytes=new byte[30];BitConverter.GetBytes(MapOrderReceipt.NextId()).CopyTo(bytes,0);
                    bytes[4]=VcsScout.Action;BitConverter.GetBytes(VcsLink.Assignment(team)+(Own?100u:0u)).CopyTo(bytes,5);
                    BitConverter.GetBytes(team.Vehicle.persistentID.Id).CopyTo(bytes,9);
                    BitConverter.GetBytes(team.Vehicle.NetId).CopyTo(bytes,13);bytes[17]=(byte)VcsScout.Order.Faster;
                    BitConverter.GetBytes(f.Id).CopyTo(bytes,18);
                    byte old=f.CruiseSpeed;
                    authority=MapOrderReceipt.Apply(player,bytes).Accepted==0&&f.CruiseSpeed==old;
                    break;
            }
            Logger.LogInfo($"UAS {seen} host={host} lease={VcsLink.Assignment(team)} id={Flight?.Id} command={Vcs.Notice}");
        }
        if(seen==4&&!Rack.SettingUp&&!VcsScout.Waiting(team)&&!VcsScout.Pending&&!Rack.Gone(0))aborted=true;
        var d=Flight;
        if(seen==8&&d!=null)
        {
            Key(0,KeyCode.D);
            steered|=Time.time-turnStart>1f&&Mathf.DeltaAngle(heading,d.Heading)>10;
        }
        if(d!=null)
        {
            if(host&&receivedTurn&&Mathf.DeltaAngle(hostHeading,d.Heading)>10)hostTurn=true;
            if(seen==18&&DroneDispatch.DistanceSquared(previousPatrol,d.Patrol)>30*30)terrainOrder=true;
            if(d.Age>3.5f&&ReconDrones.Clearance(d.Position.ToLocalPosition())>7)airborne=true;
            // A new local orbit, away from the original rail. Check the
            // actual patrol centre on each peer before requesting home.
            if((seen==16||host&&seen==14&&hostTurn)&&d.Loiter&&
                DroneDispatch.DistanceSquared(d.Patrol,d.Position)<125*125&&
                DroneDispatch.DistanceSquared(d.Patrol,team.Vehicle.GlobalPosition())>60*60)circle=true;
        }
        int who=VcsLink.ControlledMember(team);
        if(host&&who>=0&&Rack.SettingUp&&Rack.Elapsed>3&&Rack.Elapsed<7.6f)
        {
            var gap=Rack.WorkStation(who)-team.Members[who].Part.transform.position;gap.y=0;
            atStation|=gap.sqrMagnitude<.5f*.5f;
        }
        if((VcsScout.Open||host&&(Rack.SettingUp||d!=null))&&who>=0&&VcsLink.TryInput(team,who,out var intent))
        {
            samples++;
            neutral&=VcsLink.ShotsFor(team.Members[who])==priorShots&&!intent.Fire&&!intent.Reload&&
                !intent.Aim&&intent.X==0&&intent.Y==0;
        }
        if(Time.unscaledTime>next)
        {
            next=Time.unscaledTime+.26f;flights=ReconDrones.For(team.Vehicle.NetworkHQ).Count(x=>x.ReconOnly);
        }
        if(VcsScout.Open)
        {
            if(d!=null&&VcsView.Camera&&VcsScout.Video)
            {
                float e=Vector3.Distance(d.Position.ToLocalPosition(),VcsView.Camera.transform.position);
                if(e<4.2f&&d.Age>3.5f&&ReconDrones.Clearance(d.Position.ToLocalPosition())>7)seenCamera=true;
            }
        }
        if(d!=null&&(seen>=10&&seen<=12||host&&seen==14))
        {
            if(DroneDispatch.DistanceSquared(d.Patrol,team.Vehicle.GlobalPosition())<30*30)returned=true;
            if(seen==11&&Own&&!VcsScout.Open&&d.Id==id)closed=true;
            if(seen==12&&VcsScout.Video&&d.Id==id)downlink=true;
        }
        if(Time.time>=checkpoint)
        {
            checkpoint=Time.time+3;
            Logger.LogInfo($"UAS {seen} flight={d?.Id} prep={Rack.SettingUp}/{Rack.Elapsed:0.0}s spent={Rack.Gone(0)} link={VcsScout.Video} h={d?.CruiseHeight} head={d?.Heading:0.0} msg={Vcs.Notice}");
        }
    }
}
