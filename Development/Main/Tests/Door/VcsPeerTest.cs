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

// Agentic-only. The pilot, squad, weapons, fire controls, first-person rig,
// camera projection, reload timing and seat grants all remain in the game.
[BepInPlugin("leo.vcs.door","VCS airborne door inspection","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest self;
    Harmony probes;
    ConfigEntry<int> action;
    Aircraft home,ride;
    Squad team;
    Member leader,marksman;
    Gun rifle;
    GlobalPosition site;
    ulong owner;
    uint assignment;
    int phase,errors,step,firstMagazine,totalBefore,shots,lowest=9999,ringFrame=-1,scopeFrame=-1,lastWheel=-1;
    float start,began,seatAt,fov,releaseTime,offset;
    VehicleSeat previous;
    bool opened,joined,stable=true,plan,port,starboard,bench,aimed,cycled,triggered,lowered,reload,refilled;
    bool switched,scope,wide,tight,restored,outboard;
    string reason="";
    void Awake()
    {
        VcsCaptureFrame.Attach(gameObject);
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        action=Config.Bind("Probe","Action",0,"0 idle, 1 rifle ADS, 2 empty one magazine, 3 release, 4 sniper ADS, 5 zoom in, 6 out, 7 lower.");
        probes=new Harmony("leo.vcs.door");
        probes.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(Inputs));
        probes.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        probes.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
        probes.Patch(AccessTools.Method(typeof(VcsVehicle),"Commands"),transpiler:input);
        probes.Patch(AccessTools.Method(typeof(VcsVehicle),"ReadControls"),transpiler:input);
        probes.Patch(AccessTools.Method(typeof(VcsKit),"ZoomStep"),transpiler:input);
        probes.Patch(AccessTools.Method(typeof(VcsHologram),"Draw"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Ring)));
        probes.Patch(AccessTools.Method(typeof(VcsHud),"DoorOptic"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Scope)));
    }
    void OnDestroy(){probes?.UnpatchSelf();self=null;}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        // Keep the hardpoint count reply within the framework's size limit.
        // Leave the actual saved loadout and stock spawner unchanged.
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static IEnumerable<CodeInstruction> Inputs(IEnumerable<CodeInstruction> instructions,System.Reflection.MethodBase original)
    {
        // Test-only substitutions at the specific device reads. Never send
        // operating system inputs or replace the game's input globally.
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var button=AccessTools.Method(typeof(Input),"GetMouseButton",new[]{typeof(int)});
        var wheel=AccessTools.PropertyGetter(typeof(Input),"mouseScrollDelta");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(original.DeclaringType==typeof(VcsVehicle)&&original.Name=="ReadControls"&&op.Calls(button))
                op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(MouseButton));
            else if(original.DeclaringType==typeof(VcsKit)&&original.Name=="ZoomStep"&&op.Calls(wheel))
                op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Wheel));
            yield return op;
        }
    }
    static bool MouseButton(int button)
    {
        var q=self;
        if(!q||!q.team||!VcsVehicle.Door)return false;
        if(button==1)return q.step==1||q.step==2||q.step>=4&&q.step<=6;
        return button==0&&q.step==2&&q.rifle&&!q.reload&&q.rifle.GetAmmoLoaded()>0&&
            Time.unscaledTime-q.began<15&&VcsLink.Local==q.team&&VcsVehicle.Seat==VehicleSeat.Port;
    }
    static Vector2 Wheel()
    {
        var q=self;
        if(!q||!VcsKit.DoorScope||q.lastWheel==Time.frameCount)return Vector2.zero;
        int direction=q.step==5&&VcsKit.Magnification<20?1:q.step==6&&VcsKit.Magnification>4?-1:0;
        // ZoomStep may read the same input twice when testing for negative scroll.
        // Return a stable sample for the whole call.
        if(direction>0)q.lastWheel=Time.frameCount;
        return new Vector2(0,direction);
    }
    static void Ring(bool __result)
    {
        if(self&&__result&&VcsVehicle.Door)self.ringFrame=Time.frameCount;
    }
    static void Scope()
    {
        if(self&&VcsKit.DoorScope)self.scopeFrame=Time.frameCount;
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"opened",opened},{"joined",joined},{"port",port},{"starboard",starboard},{"cycled",cycled},
        {"seat",VcsVehicle.Seat.ToString()},{"bench",bench},{"status",VcsVehicle.ReticleState.ToString()},
        {"step",step},{"role",VcsLink.Local&&VcsLink.Index>=0?VcsLink.Local.Members[VcsLink.Index].Role.ToString():"none"},
        {"aimed",aimed},{"ring",ringFrame>0},{"triggered",triggered},{"shots",shots},{"reload",reload},
        {"lowered",lowered},{"refilled",refilled},{"startAmmo",firstMagazine},{"remaining",rifle?rifle.GetAmmoLoaded():0},
        {"roundsSpent",rifle?totalBefore-rifle.GetAmmoTotal():0},{"lowest",lowest},{"fov",fov},{"eyeOffset",offset},
        {"roster",Vcs.Roster},{"sniper",switched},{"scope",scope},{"wide",wide},{"tight",tight},
        {"power",VcsKit.Magnification},{"steady",stable},{"route",plan},{"restored",restored},
        {"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(!self||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Observe()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player||!player.HQ||!player.Aircraft||!DynamicMap.i)return;
        if(step!=action.Value){step=action.Value;began=Time.unscaledTime;}
        if(phase==0)
        {
            if(!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4)return;
            home=player.Aircraft;
            ride=FindObjectsOfType<Aircraft>().FirstOrDefault(a=>a&&a!=home&&a.HQ.Value==player.HQ&&Transport.IsIbis(a.definition));
            if(!ride||Transport.SeatsUsed(ride)==0)return;
            start=Time.time;phase=1;
        }
        if(!ride||ride.disabled)throw new InvalidOperationException("The AI carrier was lost");
        if(phase==1&&Time.time-start>2)
        {
            DynamicMap.i.Maximize();phase=2;start=Time.time;
        }
        if(phase==2&&Time.time-start>.55f)
        {
            DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(ride);phase=3;start=Time.time;
        }
        if(phase==3&&VcsManifest.Current?.Cargo&&VcsManifest.Carrier==ride&&Time.time-start>.8f)
            opened|=!ride.IsLanded()&&Transport.Fresh(ride).Length>0&&VcsAirPolicy.Pending(ride)!=null;
        if(phase==3&&VcsLink.Local&&VcsView.Seated&&VcsJourney.Tracking)
        {
            team=VcsLink.Local;
            if(team.Spec.Key!="STANDARD_SQUAD"||team.AliveCount!=8||VcsLink.Index!=VcsRules.Leader(team))
                throw new InvalidOperationException("Expected a complete standard squad and its leader");
            leader=team.Members[VcsLink.Index];marksman=team.Members[7];rifle=leader.Weapon as Gun;
            if(!rifle||leader.Role!=Role.Rifle||marksman.Role!=Role.Sniper||!(marksman.Weapon is Gun))
                throw new InvalidOperationException("Unexpected issued roles or weapons");
            site=VcsJourney.Point;owner=team.CommandOwner;assignment=VcsLink.Assignment(team);
            joined=assignment!=0&&team.Mode==SquadMode.Carried&&team.CarrierId==ride.persistentID.Id;
            phase=4;
        }
        if(phase<4)return;
        if(!team||!rifle)throw new InvalidOperationException("Original passengers or rifle were lost");
        plan=VcsAirMission.Plan(ride,out var goal,out _)&&(goal-site).sqrMagnitude<4&&!ride.IsLanded();
        stable&=home==player.Aircraft&&team.CommandOwner==owner&&team.AliveCount==8&&
            Transport.SeatsUsed(ride)==8&&team.CarrierId==ride.persistentID.Id&&team.Mode==SquadMode.Carried&&
            team.Members[7]==marksman&&leader.Weapon==rifle&&ride.Player==null;
        if(!VcsLink.Local)
        {
            if(releaseTime==0)releaseTime=Time.unscaledTime;
            var manager=CameraStateManager.i;
            restored=Time.unscaledTime-releaseTime>.6f&&!VcsView.Active&&!VcsVehicle.Active&&!VcsVehicle.Pending&&
                manager&&manager.followingUnit==home&&(manager.currentState==manager.cockpitState||manager.currentState==manager.chaseState)&&
                !MenuFlightSafety.Blocked&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&VcsLink.Assignment(team)==0&&plan;
            return;
        }
        if(VcsLink.Local!=team||VcsLink.Index<0)return;
        var current=team.Members[VcsLink.Index];
        if(current==leader&&!switched)stable&=VcsLink.Assignment(team)==assignment;
        switched|=current==marksman&&VcsView.Seated&&VcsLink.Assignment(team)!=assignment;
        bench=!VcsVehicle.Active&&VcsView.Seated&&current==leader&&cycled;
        if(!VcsVehicle.Door||!VcsView.Camera)return;
        if(previous!=VcsVehicle.Seat){previous=VcsVehicle.Seat;seatAt=Time.unscaledTime;}
        var cam=VcsView.Camera;fov=cam.fieldOfView;
        int side=VehicleRules.Side(previous);
        outboard=false;
        if(IbisDoors.Portal(ride,side,out var portal))
        {
            offset=Vector3.Distance(cam.transform.position,portal);
            outboard=offset>.35f&&offset<2.8f&&Vector3.Dot(cam.transform.forward,ride.transform.right*side)>.65f;
        }
        bool ready=VcsVehicle.Local==ride&&VcsVehicle.ReticleState==VehicleSignal.Ready&&
            outboard&&Time.unscaledTime-seatAt>.32f;
        if(current==leader&&previous==VehicleSeat.Port)
        {
            port|=ready&&VcsHands.Muzzle!=Vector3.zero;
            if(port&&firstMagazine==0){firstMagazine=rifle.GetAmmoLoaded();totalBefore=rifle.GetAmmoTotal();}
            bool onGlass=VcsHands.HolographicPlane(current,out var centre,out _)&&
                Mathf.Abs(centre.x)<.01465f&&Mathf.Abs(centre.y)<.0111f&&Time.frameCount-ringFrame<=3&&ringFrame>0;
            aimed|=step==1&&ready&&Vcs.Aim>.97f&&onGlass&&Mathf.Abs(fov-41)<1.5f;
            if(step==2)
            {
                shots=Math.Max(shots,VcsVehicle.ShotCount);lowest=Math.Min(lowest,rifle.GetAmmoLoaded());
                triggered|=shots>0&&lowest<firstMagazine&&VcsVisualMotion.Pulse>0;
                reload|=VcsHands.Reloading&&VcsVehicle.ReticleState==VehicleSignal.Reload&&shots>0;
                lowered|=reload&&VcsHands.Reloading&&Vcs.Restore>.45f&&Vcs.Aim<.3f&&VcsHands.Muzzle!=Vector3.zero;
                refilled|=lowered&&ready&&rifle.GetAmmoLoaded()==firstMagazine&&rifle.GetAmmoTotal()<totalBefore&&
                    VcsVehicle.CurrentAmmo==firstMagazine&&Vcs.Aim>.95f;
            }
        }
        if(current==leader&&previous==VehicleSeat.Starboard)
        {
            starboard|=ready&&Vcs.Aim<.06f;
            cycled|=starboard&&VcsLink.Assignment(team)==assignment&&rifle.GetAmmoLoaded()==firstMagazine;
        }
        if(current==marksman&&previous==VehicleSeat.Port)
        {
            bool rendered=VcsKit.DoorScope&&Vcs.Aim>.96f&&scopeFrame>0&&Time.frameCount-scopeFrame<=3&&
                VcsKit.Slot==0&&VcsHands.Muzzle==Vector3.zero&&ready;
            float expected=VcsKit.Fov(1);
            bool settled=rendered&&Mathf.Abs(fov-expected)<.8f&&Time.unscaledTime-began>.42f;
            scope|=step==4&&settled;
            tight|=step==5&&settled&&VcsKit.Magnification==20&&fov<5;
            wide|=step==6&&settled&&VcsKit.Magnification==4&&fov>17;
        }
    }
}
