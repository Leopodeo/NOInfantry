using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private, single-player NO Agentic fixture. Never include the probe in the mod.
[BepInPlugin("leo.vcs.tactical","VCS orders and aid probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    Harmony hooks;
    Squad team;
    Member casualty;
    float start,dragDistance;
    GlobalPosition initial;
    ulong owner;
    int stage,errors;
    bool spread,down,revived,staleRejected,restored;
    string reason="";
    bool Active=>team&&VcsLink.Local==team&&VcsView.Active&&VcsLink.Index==0&&
        team.Mode==SquadMode.Ground&&VcsMotor.Driver(team.Members[0])!=null;
    bool Dragging=>Active&&VcsMedical.Dragging(team.Members[0]);

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        hooks=new Harmony("leo.vcs.tactical");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(VcsTactical),"Inputs"),transpiler:input);
        hooks.Patch(AccessTools.Method(typeof(VcsPad),"Tick"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(WheelVector)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    // A minimized runner has no foreground window. Do not remove any in-game guard.
    static IEnumerable<CodeInstruction> AllowFrameworkKeys(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    // Same public command-wheel path as LB with a stick held down/right.
    // The test runner drives the real MMB dwell and release. It does not expose
    // Unity's raw right stick, so only that analog vector is supplied here.
    static void WheelVector()
    {
        if(Input.GetMouseButton(2))VcsTactical.Pad(true,new Vector2(.8f,-.8f),false,false,false,false);
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"selected",stage>=3},{"active",Active},{"stage",stage},{"wheel",VcsTactical.Open&&VcsTactical.Selected==3},
        {"spread",spread},{"down",down},{"staleRejected",staleRejected},{"dragging",Dragging},
        {"dragDistance",dragDistance},{"treating",Active&&VcsMedical.Treating(team.Members[0])},
        {"revived",revived},{"hp",casualty?.Part?.hitPoints??0},{"restored",restored},
        {"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(hooks==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||!player.Aircraft)return;
            if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Spec.Key=="STANDARD_SQUAD"&&SquadOwnership.CanCommand(x,player));
            if(!team)return;
            if(stage==0)
            {
                if(!player.Aircraft.IsLanded()||player.Aircraft.rb.velocity.sqrMagnitude>4||!DynamicMap.i||VcsRules.Leader(team)!=0)return;
                NavigationPolicy.Hold(team);owner=team.CommandOwner;start=Time.time;stage=1;
            }
            if(stage==1&&Time.time-start>2){DynamicMap.i.Maximize();stage=2;start=Time.time;}
            if(stage==2&&Time.time-start>.55f)
            {
                DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(team.Vehicle);
                if(NativeInfantryPage.Selection(DynamicMap.i).Contains(team))stage=3;
            }
            if(stage==3&&Active)
            {
                var invalid=new byte[39];
                BitConverter.GetBytes(MapOrderReceipt.NextId()).CopyTo(invalid,0);
                invalid[4]=VcsTactical.Action;
                BitConverter.GetBytes(VcsLink.Assignment(team)+1).CopyTo(invalid,5);
                BitConverter.GetBytes(team.Vehicle.persistentID.Id).CopyTo(invalid,9);
                BitConverter.GetBytes(team.Vehicle.NetId).CopyTo(invalid,13);
                invalid[18]=3;
                staleRejected=MapOrderReceipt.Apply(player,invalid).Accepted==0;
                stage=4;
            }
            if(stage==4&&Active&&VcsSquadTactics.Find(team)?.Disperse==true)
            {spread=true;stage=5;start=Time.time;}
            if(stage==5&&Active&&Time.time-start>1)
            {
                // Place one real member in arm's reach in a supported test spot,
                // then deliver a normally lethal hit through the real damage RPC.
                NavigationPolicy.Hold(team);
                casualty=team.Members.Skip(1).First(m=>m.Role==Role.Rifle&&!m.Model.Dead);
                var desired=VcsLink.Feet+Quaternion.Euler(0,Vcs.Yaw,0)*Vector3.forward*1.65f;
                if(!WalkSurface.GroundNear(desired,team.Vehicle,null,.04f,1f,1f,out var floor))
                    throw new Exception("Test casualty has no ground");
                MemberNavigation.Reseed(team,casualty.RuntimeIndex,floor);
                casualty.Part.transform.position=floor;initial=floor.ToGlobalPosition();
                casualty.Part.TakeDamage(0,0,0,0,casualty.Part.hitPoints+1,PersistentID.None);
                stage=6;
            }
            if(stage==6&&casualty!=null)
            {
                down=VcsMedical.Down(casualty)&&!VcsRules.Eligible(team,casualty.RuntimeIndex)&&
                    !casualty.Model.Dead&&casualty.CombatProne&&!team.CanFire(casualty.Weapon);
                if(down)stage=7;
            }
            if(stage==7&&Active)
            {
                dragDistance=Mathf.Max(dragDistance,Vector3.Distance(initial.ToLocalPosition(),casualty.Part.transform.position));
                if(!VcsMedical.Down(casualty)&&VcsRules.Eligible(team,casualty.RuntimeIndex)&&
                   casualty.Part.hitPoints>30&&casualty.Part.hitPoints<60)
                {revived=true;stage=8;}
            }
            if(stage==8&&!VcsLink.Local&&!VcsView.Active)
            {
                restored=team.CommandOwner==owner&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
                    !VcsMedical.Down(casualty)&&!VcsTactical.Blocked;
            }
        }
        catch(Exception ex){errors++;reason=ex.Message;Logger.LogError(ex);}
    }
}
