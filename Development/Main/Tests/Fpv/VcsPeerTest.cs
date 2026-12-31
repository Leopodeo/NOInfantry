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
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    ConfigEntry<int> step;
    Harmony hooks;
    Squad team;
    static KeyCode pulse;
    int seen,errors,blasts,heat;
    float stable,next,trigger;
    bool camera,bank,neutral=true,wrongDenied,done;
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
            .Concat(new[]{AccessTools.Method(typeof(VcsScout),"Commands")}))
            hooks.Patch(method,transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(Missile),"Detonate"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Blast)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    static void Blast(Missile __instance)
    {
        if(self&&self.team&&self.team.Server&&self.F?.Status==VcsFpv.Event.Impact&&__instance&&__instance.definition?.jsonKey=="AGM1")
        {self.blasts++;self.Logger.LogInfo("FPV native AGM-48 impact yield "+__instance.GetYield());}
    }
    static bool Down(KeyCode k)=>pulse!=0&&k==pulse;
    static bool Held(KeyCode k)
    {
        if(!self||!self.Own)return false;
        int n=self.seen;
        if(n==3)return k==KeyCode.W;
        if(n==4)return k==KeyCode.W||k==KeyCode.D&&Time.time-self.motion<.16f;
        if(n==8)return k==KeyCode.S&&Time.unscaledTime-self.trigger<.32f;
        if(n==10)return k==KeyCode.X;
        return false;
    }
    float motion;
    bool positive,negative,coasting,downed,fall,pointed;
    static float Axis(string name)
    {
        if(!self||!self.Own||self.seen!=4||Time.time-self.motion>=.19f)return 0;
        return (name=="Mouse Y"?(Vcs.LookInverted?1:-1)*145f:165f)*Time.deltaTime/Vcs.LookScale;
    }
    static IEnumerable<CodeInstruction> Device(IEnumerable<CodeInstruction> codes)
    {
        var down=AccessTools.Method(typeof(Input),"GetKeyDown",new[]{typeof(KeyCode)});
        var held=AccessTools.Method(typeof(Input),"GetKey",new[]{typeof(KeyCode)});
        var axis=AccessTools.Method(typeof(Input),"GetAxisRaw",new[]{typeof(string)});
        foreach(var op in codes)
        {
            if(op.Calls(down))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Down));
            if(op.Calls(held))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Held));
            if(op.Calls(axis))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Axis));
            yield return op;
        }
    }
    void Key(KeyCode edge)
    {
        pulse=edge;
        try{if(!VcsScout.Commands(team))throw new Exception("Operator rejected "+edge);}
        finally{pulse=0;}
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",team&&team.AliveCount==3&&team.Members.Length==3&&VcsFpv.Payload&&VcsFpv.Payload.unitPrefab.GetComponent<Missile>().GetYield()==9},
        {"step",seen},{"foot",Own},{"active",team&&VcsLink.Assignment(team)!=0},{"desk",VcsScout.Open},
        {"alive",F?.Active==true},{"stock",VcsFpv.Stock(team)},{"id",(int)(F?.FlightId??0)},
        {"bank",bank},{"alt",F?.Altitude??0},{"dist",F?.Range??0},{"coast",coasting},{"reverse",negative},{"power",positive},{"downed",downed},{"fall",fall},{"pointed",pointed},
        {"cam",camera},{"safe",neutral},{"thermal",VcsScout.Infrared&&VcsThermal.Frames>heat+2},
        {"impact",F?.Status==VcsFpv.Event.Impact},{"blasts",blasts},{"denied",wrongDenied},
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
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&VcsFpv.Team(x)&&x.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(x,player)&&VcsRules.Leader(x)>=0);
            if(!team)return;
            if(team.Server)NavigationPolicy.Hold(team);
        }
        if(seen!=step.Value)
        {
            seen=step.Value;trigger=Time.unscaledTime;
            switch(seen)
            {
                case 1:VcsLink.Take(team,VcsRules.Leader(team));break;
                case 2:case 6:case 7:Key(KeyCode.Alpha9);break;
                case 3:case 9:case 11:case 13:case 15:Key(KeyCode.Return);break;
                case 4:motion=Time.time;break;
                case 5:heat=VcsThermal.Frames;Key(KeyCode.N);break;
                case 16:Key(KeyCode.Alpha9);VcsLink.Release();break;
            }
        }
        if(Own&&VcsScout.Open&&GameManager.IsHeadless)Key(0);
        if(Own&&seen>=9&&seen<=15&&seen%2==1&&!VcsFpv.Live(team)&&Time.unscaledTime-trigger>1.3f)
        {
            trigger=Time.unscaledTime;Key(KeyCode.Return);
        }
        var f=F;
        if(f!=null&&f.Active)
        {
            if(!Own&&team.Server&&!wrongDenied)
            {
                VcsFpv.Submit(team,VcsFpv.Command.Cut,default);wrongDenied=f.Active;
            }
            if(team.Server&&f.FlightId==3&&f.Age>.68f)
            {
                var point=f.Position.ToLocalPosition();
                var args=new object[]{point-Vector3.right,point+Vector3.right,new RaycastHit(),ShotPath.PhysicalMask,team.Vehicle,false};
                AccessTools.Method(typeof(InfantryNearImpacts),"TraceImpact").Invoke(null,args);
                downed=f.Status==VcsFpv.Event.Intercepted;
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

