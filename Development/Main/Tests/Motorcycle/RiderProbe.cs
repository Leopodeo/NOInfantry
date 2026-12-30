using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using Key=NOInfantry.Squads.VcsMotorcycle.Key;
using Ignition=NOInfantry.Squads.VcsMotorcycle.Ignition;

[BepInPlugin("leo.vcs.riderprobe","VCS rider multiplayer and handoff check","1.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    ConfigEntry<int> step;
    Harmony hooks;
    Squad team;
    Player player;
    bool ready,host,accelerated,steered,auto,denied,coast,still,starting,running,display,turn,started,off;
    bool attempted,cutBlocked,sent,remounted,restarted,reversed,parked;
    bool hotspot,firstPark,cutPark,idlePark,recovered,simulated;
    Transform ignition;
    int reports,ownerIndex=-1;
    uint parkToken,priorLease;
    GlobalPosition expectedPark,lastPark;
    float expectedHeading,lastHeading;
    float stable,at,yaw,range,initialAngle,formation;
    GlobalPosition origin,squadStart;
    int seen,errors,packets;
    string reason="";
    bool Own=>team&&VcsLink.Local==team&&VcsLink.Index>=0;
    bool Mounted=>team&&team.BikeRiding&&VcsLink.Assignment(team)!=0;
    bool Lease=>team&&VcsLink.Assignment(team)!=0;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"1 acquire, 2 mount, 3 locked throttle, 4 start, 5 ride, 6 brake, 7 cut, 8 dismount, 9 release, 10 AI route, 11 remount, 12 restart, 13 reverse, 14 brake, 15 end follow, 16 follow, 17 park, 18 release while parked, 19 retake with a stale client view");
        hooks=new Harmony("leo.vcs.riderprobe");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Stick)));
        hooks.Patch(AccessTools.Method(typeof(VcsMotorcycle),"Read"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Pose)));
        hooks.Patch(AccessTools.Method(typeof(VcsMotorcycle),"ReceivePark"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Parking)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static void Pose(byte[] b)
    {
        if(self&&b!=null&&b.Length==76)self.packets++;
    }
    static void Parking(byte[] b)
    {
        if(!self||!self.Own||self.host||b==null||b.Length!=27||b[12]!=VcsLink.Index||
           BitConverter.ToUInt32(b,0)!=VcsLink.Assignment(self.team)||
           BitConverter.ToUInt32(b,4)!=self.team.Vehicle.persistentID.Id||
           BitConverter.ToUInt32(b,8)!=self.team.Vehicle.NetId)return;
        self.parkToken=BitConverter.ToUInt32(b,0);
        self.expectedPark=new GlobalPosition(BitConverter.ToSingle(b,13),BitConverter.ToSingle(b,17),BitConverter.ToSingle(b,21));
        self.expectedHeading=BitConverter.ToUInt16(b,25)*360f/65535f;
        self.reports++;
    }
    void InspectPark()
    {
        if(host||!Own||Mounted||parkToken==0||parkToken!=VcsLink.Assignment(team))return;
        var view=team.Members[VcsLink.Index].Part.GetComponent<MotorbikeView>();
        if(!view||Vector3.Distance(view.parked.ToLocalPosition(),expectedPark.ToLocalPosition())>.04f||
           Mathf.Abs(Mathf.DeltaAngle(view.parkedYaw.eulerAngles.y,expectedHeading))>.1f)return;
        if(seen==1&&reports>=1)firstPark=true;
        if(seen==8&&reports>=2)cutPark=true;
        if(seen==17&&reports>=3)idlePark=true;
        if(seen==19&&reports>=4&&simulated&&parkToken!=priorLease&&VcsLink.Index==ownerIndex&&
           Vector3.Distance(view.parked.ToLocalPosition(),lastPark.ToLocalPosition())<.05f&&
           Mathf.Abs(Mathf.DeltaAngle(view.parkedYaw.eulerAngles.y,lastHeading))<.1f)recovered=true;
    }
    static bool Stick(ref VcsInput __result)
    {
        if(!self||!self.Own||!self.Mounted||VcsMotorcycle.Local is not VcsMotorcycle.Ride r)return true;
        Vcs.Yaw=r.Yaw;Vcs.Pitch=self.seen<5?33:15;
        if(self.seen==3&&self.ignition&&VcsView.Camera)
        {
            var aim=Quaternion.LookRotation(self.ignition.position-VcsView.Camera.transform.position).eulerAngles;
            Vcs.Yaw=aim.y;Vcs.Pitch=Mathf.DeltaAngle(0,aim.x);
        }
        __result=new VcsInput{Yaw=Vcs.Yaw,Pitch=Vcs.Pitch,Slot=0};
        if(self.seen==3)__result.Y=1;
        if(self.seen==5)
        {
            __result.Y=self.range<22?1:0;
            __result.X=self.range>3&&self.range<12?.38f:0;
            __result.Sprint=self.range>=22;
        }
        else if(self.seen==13&&!self.reversed)__result.Y=-1;
        else if(self.seen==6||self.seen>=13)__result.Sprint=true;
        return false;
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"step",seen},{"mine",Own},{"lease",Lease},{"mounted",Mounted},
        {"riding",team&&team.BikeRiding},{"follow",team&&VcsFollow.Active(team)},{"auto",auto},
        {"starting",starting},{"running",running},{"range",range},{"formation",formation},{"still",still},
        {"accelerated",accelerated},{"steered",steered},{"denied",denied},{"stopped",coast},{"off",off},
        {"packets",packets},{"replicated",packets>0},{"formationMoved",formation>2},{"display",display},{"turned",turn},{"errors",errors},{"reason",reason},
        {"cutBlocked",cutBlocked},{"remounted",remounted},{"restarted",restarted},{"reversed",reversed},{"parked",parked},
        {"hotspot",hotspot},{"reports",reports},{"firstPark",firstPark},{"cutPark",cutPark},
        {"idlePark",idlePark},{"simulated",simulated},{"recovered",recovered},
        {"notice",Vcs.Notice??""},{"near",Own&&VcsMotorcycle.Near(team)},{"index",VcsLink.Index},
        {"members",team?team.Members.Length:0},{"yaw",VcsMotorcycle.Local?.Yaw??0},
        {"speed",VcsMotorcycle.Local?.Speed??0},{"phase",VcsMotorcycle.Local?.Phase.ToString()??"Foot"}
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
            if(!GameManager.GetLocalPlayer<Player>(out player)||!player?.Aircraft||
               !player.Aircraft.IsLanded()||player.Aircraft.rb.velocity.sqrMagnitude>4f)return;
            if(stable==0)stable=Time.unscaledTime;
            if(Time.unscaledTime-stable<1.6f)return;
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&Motorbikes.Is(x.Spec)&&
                x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,player)&&VcsRules.Leader(x)>=0);
            if(!team)return;
            host=team.Server;
            if(host)NavigationPolicy.Hold(team);
            squadStart=team.transform.position.ToGlobalPosition();
            ready=true;
        }
        if(seen!=step.Value)
        {
            seen=step.Value;at=Time.time;sent=false;
            switch(seen)
            {
                case 1:VcsLink.Take(team,VcsRules.Leader(team));break;
                case 2:VcsMotorcycle.Request(Key.Mount);break;
                case 3:origin=VcsLink.Feet.ToGlobalPosition();break;
                case 4:VcsMotorcycle.Request(Key.Start);break;
                case 5:origin=VcsLink.Feet.ToGlobalPosition();yaw=VcsMotorcycle.Local.Yaw;break;
                case 7:VcsMotorcycle.Request(Key.Stop);break;
                case 8:VcsMotorcycle.Request(Key.Dismount);break;
                case 9:VcsLink.Release();break;
                case 18:
                    if(host||!idlePark||!Own||Mounted)throw new Exception("Client has not parked");
                    ownerIndex=VcsLink.Index;priorLease=VcsLink.Assignment(team);
                    lastPark=expectedPark;lastHeading=expectedHeading;
                    VcsLink.Release();
                    break;
                case 13:origin=VcsLink.Feet.ToGlobalPosition();yaw=VcsMotorcycle.Local.Yaw;break;
                case 10:
                    if(!host||Lease)throw new Exception("Mounted lease not released");
                    GroundMovement.SetDestination(team,(team.transform.position+Vector3.right*740).ToGlobalPosition(),true);
                    break;
            }
        }
        // Simulate missing a dismount while outside replication range. Only
        // change the unleased client's presentation and let the next real
        // assignment correct it from the host, without a test-side repair.
        if(seen==19&&!simulated&&!Lease&&Time.time-at>.8f)
        {
            if(host||ownerIndex<0||Mounted)throw new Exception("Invalid client retake");
            var m=team.Members[ownerIndex];
            var view=m.Part.GetComponent<MotorbikeView>();
            view.parked=(lastPark.ToLocalPosition()+Vector3.right*75).ToGlobalPosition();
            view.parkedYaw=Quaternion.Euler(0,lastHeading+135,0);
            if(VcsMotorcycle.BikeRange(m,out _)<50)throw new Exception("Stale bike fixture did not move");
            simulated=true;
            VcsLink.Take(team,ownerIndex);
        }
        InspectPark();
        // Leave the previous command's authority cooldown intact even on a
        // very fast local run. Every operation uses the real order channel.
        if(Own&&!sent&&seen>=11&&Time.time-at>.36f)
        {
            sent=true;
            switch(seen)
            {
                case 11:VcsMotorcycle.Request(Key.Mount);break;
                case 12:VcsMotorcycle.Request(Key.Start);break;
                case 15:case 16:VcsFollow.Toggle(team);break;
                case 17:VcsMotorcycle.Request(Key.Dismount);break;
            }
        }
        if(team)
        {
            formation=Vector3.Distance(team.transform.position,squadStart.ToLocalPosition());
            if(seen==10&&!Lease&&team.BikeRiding&&team.HasDestination)auto=true;
        }
        if(host&&!Own&&Mounted&&!denied)
        {
            // Local host cannot submit an action using the remote lease.
            using var stream=new System.IO.MemoryStream(19);
            using var w=new System.IO.BinaryWriter(stream);
            w.Write((uint)1);w.Write(VcsMotorcycle.Action);w.Write(VcsLink.Assignment(team));
            w.Write(team.Vehicle.persistentID.Id);w.Write(team.Vehicle.NetId);
            w.Write((byte)VcsRules.Leader(team));w.Write((byte)Key.Start);
            var result=VcsMotorcycle.Apply(player,null,stream.ToArray(),new MapOrderReceipt.Result{Id=1});
            if(result.Accepted!=0)throw new Exception("Unowned start accepted");
            denied=true;
        }
        if(!Own||!Mounted||VcsMotorcycle.Local is not VcsMotorcycle.Ride r)return;
        if(!GameManager.IsHeadless&&(!display||!turn))
        {
            var key=GameObject.Find("Starter key");
            if(key&&key.transform.parent&&key.transform.parent.name=="Instrument binnacle")
            {
                if(!display){ignition=key.transform;initialAngle=ignition.localEulerAngles.z;display=true;}
                if(seen==3&&VcsMotorcycle.KeyHot)hotspot=true;
                if(Mathf.Abs(Mathf.DeltaAngle(key.transform.localEulerAngles.z,initialAngle))>35)turn=true;
            }
        }
        if(seen>=3)range=Vector3.Distance(origin.ToLocalPosition(),VcsLink.Feet);
        if(seen==3&&Time.time-at>.62f)still=range<.45f&&Mathf.Abs(r.Speed)<.01f&&r.Phase==Ignition.Locked;
        if(r.Phase==Ignition.Starting)starting=true;
        if(r.Phase==Ignition.Running)running=true;
        if(seen==5)
        {
            accelerated|=range>=8&&r.Speed>4;
            if(!attempted&&range>=10&&r.Speed>4)
            {
                attempted=true;
                VcsMotorcycle.Request(Key.Stop);
            }
            cutBlocked|=attempted&&r.Phase==Ignition.Running&&Vcs.Notice!=null&&Vcs.Notice.StartsWith("Brake");
            steered|=Mathf.Abs(Mathf.DeltaAngle(yaw,r.Yaw))>4;
        }
        if(seen==6&&Time.time-at>.4f&&Mathf.Abs(r.Speed)<.10f&&range>8)coast=true;
        if(seen==7&&Time.time-at>.35f&&r.Phase==Ignition.Locked)off=true;
        if(seen==11&&sent&&r.Phase==Ignition.Locked&&Mathf.Abs(r.Speed)<.01f)remounted=true;
        if(seen==12&&sent&&r.Phase==Ignition.Running)restarted=true;
        if(seen==13&&r.Speed<-.4f)
        {
            var heading=Quaternion.Euler(0,yaw,0)*Vector3.forward;
            reversed|=Vector3.Dot(VcsLink.Feet-origin.ToLocalPosition(),heading)<-.5f;
        }
        if(seen==14&&reversed&&Time.time-at>.45f&&Mathf.Abs(r.Speed)<.1f&&r.Phase==Ignition.Running)parked=true;
    }
}
