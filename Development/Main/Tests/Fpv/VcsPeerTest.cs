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

[BepInPlugin("leo.vcs.fpvcheck","FPV flight probe","1.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed partial class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    ConfigEntry<int> step;
    Harmony hooks;
    Squad team;
    static KeyCode pulse;
    int seen,errors,blasts,heat;
    float stable,next,trigger;
    bool camera,bank,neutral=true,wrongDenied,done;
    bool native,scouting,contact,hit;
    uint firstAirframe;
    bool Retired=>firstAirframe!=0&&(!new PersistentID{Id=firstAirframe}.TryGetUnit(out var unit)||!unit||unit.disabled);
    void CheckAirframe(VcsFpv.Flight flight)
    {
        if(flight.FlightId!=1||flight.AirframeId==0||
           !new PersistentID{Id=flight.AirframeId}.TryGetUnit(out var unit)||!(unit is Aircraft a)||!a||
           !ReconDroneAirframe.IsFpv(a)||a.disabled||a.Player||a.NetworkHQ!=team.Vehicle.NetworkHQ||
           !a.cockpit||!a.rb||!a.rb.isKinematic||!a.TryGetComponent<ReconDroneAirframe>(out var frame)||
           !frame.FpvOperational)return;
        if(!native)
        {
            if(team.Members[2].Role!=Role.Manpads||!(team.Members[2].Secondary is MissileLauncher))
                throw new Exception("FPV team did not carry MANPADS");
            if(a.HasIRSignature()||a.RCS>.00025f||a.definition.visibleRange>360f||
                !FpvDefence.Blocked(team.Members[2].Secondary,a)||FpvDefence.Blocked(team.Members[0].Weapon,a))
                throw new Exception("FPV signature or missile exclusion");
            int radar=0,thermal=0;
            foreach(var model in Encyclopedia.i.vehicles)
            {
                if(!model||!model.unitPrefab)continue;
                foreach(var launcher in model.unitPrefab.GetComponentsInChildren<MissileLauncher>(true))
                {
                    if(!launcher||!launcher.missile||!launcher.missile.unitPrefab)continue;
                    var round=launcher.missile.unitPrefab;
                    bool ir=round.GetComponent<IRSeeker>();
                    bool rf=round.GetComponent<ARHSeeker>()||round.GetComponent<SARHSeeker>();
                    if(!ir&&!rf)continue;
                    if(!FpvDefence.Blocked(launcher,a))throw new Exception("Allowed "+model.jsonKey+" launcher");
                    if(ir)thermal++;
                    if(rf)radar++;
                }
            }
            if(radar==0||thermal==0)throw new Exception("No radar or IR examples "+radar+" "+thermal);
            Logger.LogInfo("FPV rejected by "+radar+" radar and "+thermal+" infrared launcher mounts");
            native=true;
            firstAirframe=flight.AirframeId;
            var donor=Encyclopedia.i.aircraft.First(d=>d&&d.jsonKey=="COIN").unitPrefab
                .GetComponentsInChildren<TargetDetector>(true).Where(t=>!(t is Radar)).OrderByDescending(t=>t.GetVisualRange()).First();
            var sensor=a.GetComponentsInChildren<TargetDetector>(true).Single(t=>!(t is Radar)&&t.GetVisualRange()>0);
            if(DroneVisibility.Within(sensor,a,DroneVisibility.RadarRange))throw new Exception("Radar can report FPV");
            scouting=sensor.GetAttachedUnit()==a&&Mathf.Abs(sensor.GetVisualRange()-donor.GetVisualRange()*2/3)<.01f&&
                Mathf.Abs(sensor.GetVisualMagnification()-donor.GetVisualMagnification()*2/3)<.001f&&FShared(sensor);
            Logger.LogInfo($"Native FPV id={firstAirframe}, optic={sensor.GetVisualRange()} m, magnification={sensor.GetVisualMagnification()}, shared={scouting}");
        }
        if(!contact&&!GameManager.IsHeadless&&DynamicMap.i)
        {
            var map=DynamicMap.i;
            // Observe the actual map entry without forcing the state under test.
            contact=map.TryGetIcon(a,out var icon)&&icon!=null;
            if(contact)Logger.LogInfo($"FPV native map icon resolved for #{firstAirframe}");
        }
    }
    static bool FShared(TargetDetector sensor)=>(bool)AccessTools.Field(typeof(TargetDetector),"shared").GetValue(sensor);
    string reason="";
    VcsFpv.Flight F=>VcsFpv.Find(team);
    bool Own=>team&&VcsLink.Local==team&&VcsLink.Index>=0;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"Scenario action.");
        hooks=new Harmony("leo.vcs.fpvcheck");
        foreach(var method in typeof(VcsFpv).GetMethods(AccessTools.all).Where(m=>m.Name=="Pilot"||m.Name.Contains("<Pilot>"))
            .Concat(new[]{AccessTools.Method(typeof(VcsScout),"Commands"),
                AccessTools.Method(typeof(KitNumbers),"Pressed"),
                AccessTools.PropertyGetter(typeof(TacticalInput),"DroneThermalPressed")}))
            hooks.Patch(method,transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(Missile),"Detonate"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Blast)));
        hooks.Patch(AccessTools.Method(typeof(TargetDetector),"DetectTarget"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Found)));
        hooks.Patch(AccessTools.Method(typeof(UnitPart),"TakeDamage"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Damaged)));
    }
    void OnDestroy(){StopRenderProbe();hooks?.UnpatchSelf();self=null;}
    static void Blast(Missile __instance)
    {
        if(!self||!self.team||!self.team.Server||!__instance||__instance.definition?.jsonKey!="AGM1")return;
        if(self.seen==30?self.aiId!=0&&__instance.owner==self.team.Vehicle:self.F?.Status==VcsFpv.Event.Impact)
        {self.blasts++;self.Logger.LogInfo("FPV native AGM-48 impact yield "+__instance.GetYield());}
    }
    static bool Down(KeyCode k)=>pulse!=0&&k==pulse;
    static bool Held(KeyCode k)
    {
        if(!self||!self.Own)return false;
        int n=self.seen;
        if(n==41)return self.AcroHeld(k);
        if(n==3||n>=43&&n<=46)return k==KeyCode.W;
        if(n==4)return k==KeyCode.W||k==KeyCode.D&&Time.time-self.motion<.16f;
        if(n==8)return k==KeyCode.S&&Time.unscaledTime-self.trigger<.32f;
        if(n==10)return k==KeyCode.X;
        return false;
    }
    float motion;
    bool positive,negative,coasting,downed,fall,pointed;
    static float Axis(string name)
    {
        if(self&&self.Own&&self.seen==41)return self.AcroAxis(name);
        if(self&&self.Own&&self.seen==44)return self.ViewAxis(name);
        if(!self||!self.Own||self.seen!=4||Time.time-self.motion>=.19f)return 0;
        return (name=="Mouse Y"?(Vcs.LookInverted?1:-1)*145f:165f)*Time.deltaTime/Vcs.LookScale;
    }
    static IEnumerable<CodeInstruction> Device(IEnumerable<CodeInstruction> codes)
    {
        var down=AccessTools.Method(typeof(Input),"GetKeyDown",new[]{typeof(KeyCode)});
        var held=AccessTools.Method(typeof(Input),"GetKey",new[]{typeof(KeyCode)});
        var axis=AccessTools.Method(typeof(Input),"GetAxisRaw",new[]{typeof(string)});
        var click=AccessTools.Method(typeof(Input),"GetMouseButtonDown",new[]{typeof(int)});
        foreach(var op in codes)
        {
            if(op.Calls(down))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Down));
            if(op.Calls(held))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Held));
            if(op.Calls(axis))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Axis));
            if(op.Calls(click))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Click));
            yield return op;
        }
    }
    void Key(KeyCode edge)
    {
        pulse=edge;
        try{if(!VcsScout.Commands(team))throw new Exception("Operator rejected "+edge);}
        finally{pulse=0;}
    }
    void ReceiverKey()
    {
        int number=VcsKit.KeyNumber(team.Members[VcsLink.Index],VcsKit.Count);
        if(number<1||number>9)throw new Exception("FPV receiver missing from issued kit");
        Key(KeyCode.Alpha0+number);
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",team&&team.AliveCount==3&&team.Members.Length==3&&VcsFpv.Payload&&VcsFpv.Payload.unitPrefab.GetComponent<Missile>().GetYield()==9},
        {"native",native},{"tracked",contact},{"scouting",scouting},{"retired",Retired},
        {"step",seen},{"foot",Own},{"active",team&&VcsLink.Assignment(team)!=0},{"desk",VcsScout.Open},
        {"alive",F?.Active==true},{"stock",VcsFpv.Stock(team)},{"id",(int)(F?.FlightId??0)},
        {"bank",bank},{"alt",F?.Altitude??0},{"dist",F?.Range??0},{"coast",coasting},{"reverse",negative},{"power",positive},{"downed",downed},{"fall",fall},{"pointed",pointed},
        {"cam",camera},{"safe",neutral},{"thermal",VcsScout.Infrared&&VcsThermal.Frames>heat+2},
        {"impact",F?.Status==VcsFpv.Event.Impact},{"blasts",blasts},{"denied",wrongDenied},
        {"ai",ai},{"wingModel",wingModel},{"wingTeam",team&&team.Fpv!=null&&team.Fpv.Wing&&team.Fpv.Maximum==2},{"identity",(int)aiId},{"velocity",velocity},{"reports",detected},{"locked",locked},
        {"fired",fired},{"hitByBattery",hitByBattery},{"cleared",cleared},{"damage",bulletDamage},
        {"observed",observed},{"duplicate",duplicate},{"leaked",leaked},{"hostGone",hostGone},
        {"acro",acro?.Pass??false},{"acroView",acro?.CameraPass??false},{"acroRetired",AcroRetired},
        {"acroHandsReady",AcroHandsReady},{"acroHeld",AcroHandsVisible},
        {"acroDay",AcroDay},{"acroSmooth",acro?.Smooth??false},{"acroMotion",acro?.Stats??""},
        {"acroTiming",acro?.Timing??""},
        {"acroDetail",acro?.Detail??""},{"acroHull",(int)(acro?.Hull??0)},
        {"errors",errors},{"reason",reason},{"done",done}
    };
    void LateUpdate()
    {
        if(!self||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Frame()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player?.Aircraft)return;
        if(!team)
        {
            if(player.AircraftSpawnPending||!player.Aircraft.rb||!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return;
            if(stable==0)stable=Time.unscaledTime;
            if(Time.unscaledTime-stable<1.6f)return;
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Fpv!=null&&FpvSquad.Supports(x.Spec.Key)&&x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,player)&&VcsRules.Leader(x)>=0);
            if(!team)return;
            if(team.Server)NavigationPolicy.Hold(team);
        }
        if(seen!=step.Value)
        {
            if(seen==41)StopRenderProbe();
            seen=step.Value;trigger=Time.unscaledTime;
            switch(seen)
            {
                case 1:VcsLink.Take(team,VcsRules.Leader(team));break;
                case 2:case 6:case 7:ReceiverKey();break;
                case 3:case 9:case 11:case 13:case 15:Key(KeyCode.Return);break;
                case 4:motion=Time.time;break;
                case 5:heat=VcsThermal.Frames;Key(KeyCode.N);break;
                case 16:ReceiverKey();VcsLink.Release();break;
                case 40:case 41:BeginAcro();break;
                case 43:ClickLaunch();break;
                case 44:stickStart=Time.time;break;
                case 45:case 46:stickStart=Time.time;heat=VcsThermal.Frames;Key(KeyCode.N);break;
            }
        }
        if(seen==30){InterceptionFrame();return;}
        if(seen==31){SpectatorFrame();return;}
        if(Own&&VcsScout.Open&&GameManager.IsHeadless)Key(0);
        if(Own&&seen>=9&&seen<=15&&seen%2==1&&!VcsFpv.Live(team)&&Time.unscaledTime-trigger>1.3f)
        {
            trigger=Time.unscaledTime;Key(KeyCode.Return);
        }
        var f=F;
        if(seen==40||seen==41)ObserveAcro(f);
        if(f!=null&&f.FlightId==3&&f.Status==VcsFpv.Event.Intercepted)downed=true;
        if(f!=null&&f.Active)
        {
            if(!native||(!contact&&!GameManager.IsHeadless))CheckAirframe(f);
            if(!Own&&team.Server&&!wrongDenied)
            {
                VcsFpv.Submit(team,VcsFpv.Command.Cut,default);wrongDenied=f.Active;
            }
            if(team.Server&&!hit&&f.FlightId==3&&f.Age>.68f)
            {
                var frame=f.Airframe;
                if(!frame||!frame.FpvOperational)throw new Exception("No live native FPV hull");
                Physics.SyncTransforms();
                var point=frame.transform.position;
                if(!Physics.Linecast(point-Vector3.right,point+Vector3.right,out var impact,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)||
                    WalkSurface.Owner(impact.collider)!=frame.Aircraft)throw new Exception("FPV hull missing from projectile trace");
                hit=true;
                ShootDrone(frame,point);
            }
            if(f.FlightId==4&&f.Velocity.y< -4&&Mathf.Abs(f.Motor)<.05f)fall=true;
            if(f.FlightId==1)
            {
                if(f.Motor>20)positive=true;
                if(f.Motor< -12)negative=true;
                if(f.Age>1&&f.Velocity.magnitude>7&&Mathf.Abs(f.Motor)<1)coasting=true;
                if((f.Rotation*Vector3.forward).y<-.18f)pointed=true;
            }
            if(Mathf.Abs(f.Roll)>14&&f.Velocity.magnitude>1)bank=true;
            if(VcsView.Camera&&VcsScout.Open&&f.Altitude>8&&
                Vector3.Distance(f.Position.ToLocalPosition(),VcsView.Camera.transform.position)<3)camera=true;
            if(VcsLink.TryInput(team,VcsLink.ControlledMember(team),out var intent))
                neutral&=!intent.Fire&&!intent.Reload&&!intent.Aim&&intent.X==0&&intent.Y==0;
        }
        if(seen==15&&f!=null&&f.Status==VcsFpv.Event.Out&&f.FlightId==4&&f.Left==0)done=true;
        if(Time.unscaledTime>=next)
        {
            next=Time.unscaledTime+1.5f;
            Logger.LogInfo($"FPV {seen} host={team.Server} #{f?.FlightId} {f?.Status} {f?.Left} range={f?.Range} alt={f?.Altitude} m={f?.Motor} v={f?.Velocity} roll={f?.Roll} tilt={f?.Rotation*Vector3.forward} t={VcsThermal.Frames} cam={camera} blasts={blasts} msg={Vcs.Notice}");
        }
    }
}

