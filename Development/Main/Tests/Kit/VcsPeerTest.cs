using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.kit","VCS equipment smoke test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed partial class VcsPeerTest:BaseUnityPlugin
{
    // Keep the actual saved loadout and stock spawner. Only trim optional
    // weapon lists from the framework's oversized hardpoint-count reply.
    static int sets;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        var h=new Harmony("leo.vcs.kit");
#if HUD_PLOT
        AttachPlot(h);
#endif
        h.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        h.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        h.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
        h.Patch(AccessTools.Method(typeof(VcsCommand),"Ready"),transpiler:input);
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

    Squad team;
    Member gunner;
    ulong owner;
    int stage,errors,shots,icons;
    float start,walk;
    bool flash,restored;
    string reason="";
    GlobalPosition origin;
    bool Controlling=>team&&VcsLink.Local==team&&VcsView.Active&&team.Mode==SquadMode.Ground;
    bool Seventh=>Controlling&&VcsLink.Index==6&&team.Members[6]==gunner&&VcsMotor.Driver(gunner)!=null;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        #if HUD_PLOT
        {"mapWidth",VcsSettings.MapSpan},{"heading",HeadingUp},
        {"anchored",anchored},{"anchorError",anchorError},{"magnified",magnified},{"range",farDistance},
        {"identified",identified},{"identity",identity},{"phase",(int)lockState},
#endif
        {"commanding",VcsCommand.Open},{"visual",VcsInterface.Index},{"category",(int)AccessTools.Field(typeof(VcsCommand),"section").GetValue(null)},
        {"sheet",AccessTools.Field(typeof(VcsCommand),"sheet").GetValue(null).ToString()},{"selected",stage>=3},{"lead",stage>=4&&Controlling&&VcsLink.Index==0},
        {"zoom",VcsKit.Magnification},{"running",Vcs.Current.Sprint},{"ads",Vcs.Current.Aim},{"walk",walk},{"shots",shots},{"flash",flash},{"icons",icons},
        {"binoculars",Controlling&&VcsKit.Slot==3&&VcsKit.Zoomed&&VcsKit.DrawTime<=0f},
        {"primary",Controlling&&VcsKit.Slot==0&&!VcsKit.Zoomed&&VcsKit.DrawTime<=0f},
        {"roster",Vcs.Roster},{"cursor",Vcs.CursorIndex},{"trigger",Vcs.Current.Fire},{"seventh",Seventh},{"role",gunner!=null?gunner.Role.ToString():""},
        {"secondary",Seventh&&gunner.Role==Role.Manpads&&VcsKit.Available(gunner,1)&&VcsKit.Slot==1&&VcsKit.DrawTime<=0f},
        {"aim",Seventh&&VcsKit.Slot==1&&Vcs.Aim>.97f},{"slot",(int)VcsKit.Slot},
        {"restored",restored},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||!player.Aircraft)return;
            if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="STANDARD_SQUAD"&&SquadOwnership.CanCommand(x,player));
            if(!team)return;
            if(stage==0)
            {
                if(!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4||!DynamicMap.i)return;
                if(VcsRules.Leader(team)!=0||team.Members.Length<7)return;
                gunner=team.Members[6];owner=team.CommandOwner;
                NavigationPolicy.Hold(team);
                start=Time.time;stage=1;
            }
            if(stage==1&&Time.time-start>2)
            {DynamicMap.i.Maximize();stage=2;start=Time.time;}
            if(stage==2&&Time.time-start>.55f)
            {
                DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(team.Vehicle);
                if(NativeInfantryPage.Selection(DynamicMap.i).Contains(team))stage=3;
            }
            if(stage==3&&Controlling&&VcsLink.Index==0&&VcsMotor.Driver(team.Members[0])!=null)
            {stage=4;origin=VcsLink.Feet.ToGlobalPosition();}
            if(stage<4)return;
            if(Controlling)
            {
                #if HUD_PLOT
                PlotStep();
#endif
                icons=Math.Max(icons,VcsDatalink.Count);
                if(VcsLink.Index==0)
                {
                    walk=Mathf.Max(walk,ParaFlight.Horizontal(VcsLink.Feet-origin.ToLocalPosition()).magnitude);
                    shots=Math.Max(shots,VcsLink.Shots);
                    flash|=VcsShotFX.Visible;
                }
                if(Seventh)stage=5;
            }
            if(stage==5&&!VcsLink.Local&&!VcsView.Active)
            {
                var camera=CameraStateManager.i;
                restored=team.CommandOwner==owner&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
                    camera.followingUnit==player.Aircraft&&(camera.currentState==camera.cockpitState||camera.currentState==camera.chaseState);
            }
        }
        catch(Exception ex){errors++;reason=ex.Message;Logger.LogError(ex);}
    }
}
