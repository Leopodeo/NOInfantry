using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.sprint","VCS sprint recovery test","1.0.0")]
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
        var h=new Harmony("leo.vcs.sprint");
        h.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        h.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        h.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Drive)));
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

    static Squad squad;
    static float start,heading;
    static int stage;
    int errors;
    float travel,root,maxGap,aiTravel,peakSpeed,parked;
    bool caught,inherited,ownership,held,fireOrders,active;
    ulong owner;
    uint token;
    string reason="";
    GlobalPosition initial,atStart,other;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"waiting",stage>0},{"active",active},{"complete",stage>=4},{"travel",travel},{"root",root},
        {"aiTravel",aiTravel},{"peakSpeed",peakSpeed},{"maxGap",maxGap},{"caught",caught},
        {"inherited",inherited},{"fireOrders",fireOrders},{"ownership",ownership},{"held",held},
        {"errors",errors},{"reason",reason}
    };
    // Drive only the ordinary local input object. No position, squad speed,
    // pathfinder or follow result is substituted by this fixture.
    static void Drive(ref VcsInput __result)
    {
        if(stage==0||!squad||VcsLink.Local!=squad)return;
        float age=Time.time-start;
        bool moving=stage==1&&age>=0&&age<11;
        __result=new VcsInput{Yaw=heading,Y=moving?1f:0f,
            Sprint=moving&&(age<5||age>=8),Crouch=moving&&age>=5&&age<6.5f};
    }
    static bool Fire(Player p,byte command,bool stale=false)
    {
        uint id=MapOrderReceipt.NextId();
        using var stream=new System.IO.MemoryStream();
        using var w=new System.IO.BinaryWriter(stream);
        w.Write(id);w.Write(VcsDeployment.GroupOrder);w.Write(command);w.Write((byte)1);
        w.Write(squad.Vehicle.persistentID.Id);w.Write(squad.Vehicle.NetId^(stale?1u:0u));
        var result=VcsDeployment.ApplyGroup(p,null,stream.ToArray(),new MapOrderReceipt.Result{Id=id});
        return result.Accepted==1;
    }
    void LateUpdate()
    {
        if(errors!=0||stage>=4||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||!player.Aircraft)return;
            if(!squad)squad=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="RIFLE_SQUAD"&&SquadOwnership.CanCommand(x,player));
            if(!squad)return;
            if(stage==0)
            {
                // The Field School helicopter reports an initial wheel touch
                // followed by a bounce. Taking the soldier during that bounce
                // returns control to the aircraft before the test can start.
                if(!player.Aircraft.IsLanded()||!player.Aircraft.rb||
                    player.Aircraft.rb.linearVelocity.sqrMagnitude>.04f||!DynamicMap.i)
                {parked=0;return;}
                parked+=Time.deltaTime;
                if(parked<1.6f)return;
                if(VcsRules.Leader(squad)!=0||!VcsRules.Eligible(squad,1))return;
                if(DynamicMap.mapMaximized)DynamicMap.i.Minimize();
                NavigationPolicy.Hold(squad);
                owner=squad.CommandOwner;
                atStart=squad.transform.position.ToGlobalPosition();
                initial=squad.Members[0].Part.transform.position.ToGlobalPosition();
                other=squad.Members[1].Part.transform.position.ToGlobalPosition();
                // Pick a clear runway direction away from any parked aircraft.
                float best=0;
                foreach(float yaw in new float[]{90,270,0,180,45,135,225,315})
                {
                    var path=Quaternion.Euler(0,yaw,0)*Vector3.forward;
                    var pos=initial.ToLocalPosition();
                    int step=0;
                    while(step<112&&WalkSurface.Step(pos,pos+path*.5f,squad.Vehicle,null,0f,out var floor))
                    {pos=floor;step++;}
                    if(step>best){best=step;heading=yaw;}
                    if(best>=112)break;
                }
                if(best<68)throw new InvalidOperationException("No clear 34 m fixture lane");
                squad.SafeDropPosition=atStart;squad.SafeDropUntil=Time.time+1.6f;
                start=squad.SafeDropUntil+.1f;
                VcsLink.Take(squad,0);
                if(VcsLink.Local!=squad)throw new InvalidOperationException("Lease declined");
                token=VcsLink.Assignment(squad);stage=1;return;
            }
            if(stage==1)
            {
                if(VcsLink.Local!=squad||VcsLink.Assignment(squad)!=token)
                    throw new InvalidOperationException("Lost infantry lease before sprint, aircraft landed="+player.Aircraft.IsLanded());
                active|=VcsFollow.Active(squad);
                float elapsed=Time.time-start;
                if(elapsed<0)return;
                travel=ParaFlight.Horizontal(VcsLink.Feet-initial.ToLocalPosition()).magnitude;
                root=ParaFlight.Horizontal(squad.transform.position-atStart.ToLocalPosition()).magnitude;
                aiTravel=ParaFlight.Horizontal(squad.Members[1].Part.transform.position-other.ToLocalPosition()).magnitude;
                float gap=ParaFlight.Horizontal(VcsLink.Feet-squad.transform.position).magnitude;
                peakSpeed=Mathf.Max(peakSpeed,squad.WalkingSpeed);
                maxGap=Mathf.Max(maxGap,gap);
                if(elapsed<12.5f)return;
                caught=VcsFollow.Active(squad)&&travel>=32&&aiTravel>=travel-12&&root>=travel-7&&gap<6.5f&&maxGap<14&&peakSpeed>=5.85f;
                fireOrders=!Fire(player,4,true)&&Fire(player,7)&&!squad.HoldFire&&Fire(player,4)&&squad.HoldFire&&
                    Fire(player,5)&&!squad.HoldFire&&Fire(player,6)&&Fire(player,4)&&Fire(player,5)&&squad.HoldFire&&
                    Fire(player,7)&&!squad.HoldFire&&VcsFollow.Active(squad);
                VcsLink.Take(squad,1);stage=2;start=Time.time;return;
            }
            if(stage==2&&Time.time-start>.55f)
            {
                inherited=VcsLink.Local==squad&&VcsLink.Index==1&&VcsLink.Assignment(squad)!=token&&VcsFollow.Active(squad);
                NavigationPolicy.Hold(squad);
                start=Time.time;stage=3;return;
            }
            if(stage==3&&Time.time-start>1f)
            {
                ownership=owner==squad.CommandOwner&&VcsLink.Local==squad&&VcsLink.Index==1;
                held=!VcsFollow.Active(squad)&&!squad.HasDestination;
                VcsLink.Release();stage=4;
            }
        }
        catch(Exception ex){errors++;reason=ex.Message;stage=4;Logger.LogError(ex);}
    }
}
