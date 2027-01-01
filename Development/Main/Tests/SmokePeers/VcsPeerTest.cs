using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private NO Agentic probe. The user build never references this assembly.
[BepInPlugin(Guid,"BattleSpace colored smoke peers","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.smokepeers";
    static VcsPeerTest probe;
    ConfigEntry<int> step;
    Harmony hooks;
    Squad thrower,observer;
    bool host,ready,taken,selected,thrown,seen,cleared;
    int before,errors,particles,launches,ends,round=1;
    string hud="";
    uint launchId,endId,cloudId;
    float start;
    string reason="";
    GlobalPosition point,packet;
    GameObject view;
    Squad Local=>host?observer:thrower;
    bool InControl=>Local&&VcsLink.Local==Local&&VcsLink.Index==0&&!VcsLink.Pending;
    bool Equipped=>InControl&&(host?VcsMotor.Driver(thrower.Members[0]) is VcsMotor.Drive d&&
        d.Slot==7&&Time.time>=d.ReadyAt:selected&&VcsKit.Slot==7&&VcsKit.DrawTime<=0);
    bool Spent=>thrower&&before>=round&&VcsGrenades.Count(thrower.Members[0],7)==before-round;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"holding",InControl},{"equipped",Equipped},{"sent",thrown},{"visible",seen},
        {"cleared",cleared},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""},
        {"id",cloudId.ToString("X8")},{"particles",particles},{"spent",Spent},{"localColor",VcsGrenades.Tint.ToString()},
        {"launches",launches},{"ends",ends},{"x",point.x},{"z",point.z},{"round",round},{"hud",hud}
    };
    bool Parked=>GameManager.GetLocalPlayer<Player>(out var p)&&p&&p.Aircraft&&
        p.Aircraft.IsLanded()&&!p.Aircraft.disabled&&p.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        probe=this;step=Config.Bind("Probe","Step",0,"Scenario action.");
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var focus=new HarmonyMethod(typeof(VcsPeerTest),nameof(Focus));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(VcsCommand),"Ready"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(VcsGrenades),"Receive"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Report)));
        hooks.Patch(AccessTools.Method(typeof(VcsHud),"Caption"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Caption)));
    }
    // Observe the actual equipped-item caption, independent of the menu and network value.
    static void Caption(float __2,string __3)
    {
        if(!probe||probe.host||VcsKit.Slot!=7||__3!=(probe.round==1?"GRAY":"PURPLE")||probe.hud==__3)return;
        float width=(float)AccessTools.Method(typeof(VcsHud),"TypeWidth").Invoke(null,new object[]{__3,14,true});
        if(__2>=width)probe.hud=__3;
    }
    void OnDestroy(){hooks?.UnpatchSelf();probe=null;}
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        foreach(var row in rows)row.Remove("mounts");
    }
    static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    // Observe authenticated live launch and detonation deliveries. Do not synthesize a screen.
    static void Report(byte[] __0)
    {
        if(!probe||probe.host||__0==null||__0.Length!=30||__0[4]!=1)return;
        uint id=BitConverter.ToUInt32(__0,0);
        if(__0[5]==0){probe.launches++;probe.launchId=id;return;}
        probe.ends++;probe.endId=id;
        probe.packet=new GlobalPosition(BitConverter.ToSingle(__0,6),BitConverter.ToSingle(__0,10),BitConverter.ToSingle(__0,14));
    }
    static void Assert(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    void Find()
    {
        if(!Parked||!GameManager.GetLocalPlayer<Player>(out var player)||!player.HQ)return;
        host=NetworkManagerNuclearOption.i.Server.Active;
        var teams=Squad.Live.Where(s=>s&&s.Initialized&&s.Vehicle&&s.Mode==SquadMode.Ground&&
            s.Spec.Key=="SOLO_DEMOLITION"&&SquadOwnership.CanCommand(s,player))
            .OrderBy(s=>s.transform.position.ToGlobalPosition().x).ToArray();
        if(teams.Length<4)return;
        thrower=teams[0];observer=teams[1];
        if(start==0)
        {
            start=Time.unscaledTime;
            if(host)foreach(var squad in teams)NavigationPolicy.Hold(squad);
        }
        if(Time.unscaledTime-start<2||!host&&!(bool)AccessTools.Field(typeof(VcsEquipmentSync),"ready").GetValue(null))return;
        Assert(!GameManager.IsHeadless&&!VcsGrenades.HasSmoke,"Expected a graphical scene with no existing screens");
        before=VcsGrenades.Count(thrower.Members[0],7);
        Assert(before>=2&&VcsGrenades.Tint==SmokeTint.Gray,"Expected a fresh gray smoke pouch");
        ready=true;
    }
    // Run the same menu entries as Q > Equipment. The production menu performs all state changes.
    void Select()
    {
        var menu=typeof(VcsCommand);
        VcsCommand.Show();
        if(!VcsCommand.Open)return;
        int FindRow(string group,string name)
        {
            var rows=(List<VcsCommand.Item>)AccessTools.Field(menu,group).GetValue(null);
            int i=rows.FindIndex(row=>row.Label==name);
            Assert(i>=0,"Missing Q entry "+name);
            return i;
        }
        AccessTools.Method(menu,"SelectGroup").Invoke(null,new object[]{FindRow("groups","Equipment"),false});
        void Choose(string label)=>AccessTools.Method(menu,"Execute").Invoke(null,new object[]{FindRow("items",label)});
        var colors=new[]{"Gray","Red","Green","Purple","Yellow"};
        // First use the untouched default. On the second visit verify all five live
        // menu values and wraparound before leaving the selection at purple.
        for(int i=0;i<=(round==1?0:8);i++)
        {
            if(i!=0)Choose("Smoke color");
            var items=(List<VcsCommand.Item>)AccessTools.Field(menu,"items").GetValue(null);
            var row=items[FindRow("items","Smoke color")];
            Assert(VcsCommand.Open&&row.Stay&&row.Key==colors[i%5]&&(int)VcsGrenades.Tint==i%5&&
                row.Help.Contains("gray"),"Smoke color menu value did not match "+colors[i%5]);
        }
        Choose("SMOKE GRENADE");
        Assert(!VcsCommand.Open&&VcsKit.Slot==7&&VcsGrenades.Tint==(round==1?SmokeTint.Gray:SmokeTint.Purple),
            "Expected equipped smoke with the selected tint");
        selected=true;
    }
    static bool Crosses(Vector3 mid)=>VcsGrenades.Blocked(mid-Vector3.right*12,mid+Vector3.right*12);
    void Inspect()
    {
        if(!VcsGrenades.HasSmoke)
        {
            if(seen&&!view)
            {
                Assert(!Crosses(point.ToLocalPosition()+Vector3.up*2),"Expired smoke still blocks sight");
                cleared=true;
            }
            return;
        }
        if(seen)return;
        var clouds=(IList)AccessTools.Field(typeof(VcsGrenades),"smoke").GetValue(null);
        Assert(clouds.Count==1,"Duplicate screens");
        object c=clouds[0];
        T Read<T>(string field)=>(T)AccessTools.Field(c.GetType(),field).GetValue(c);
        point=Read<GlobalPosition>("Ground");
        cloudId=Read<uint>("Id");
        // Two consecutive throws in an isolated mission. Gray must use the legacy wire value.
        bool gray=round==1;
        Assert(cloudId==(gray?1u:0x60000002u)&&VcsGrenadeRules.ReportTint(cloudId)==(gray?SmokeTint.Gray:SmokeTint.Purple),
            "Wrong replicated cloud ID or tint");
        if(Time.time-Read<float>("Start")<3.3f)return;
        if(!host)Assert(launches==round&&ends==round&&launchId==cloudId&&endId==cloudId&&
            (packet.ToLocalPosition()-point.ToLocalPosition()).sqrMagnitude<.01f,"Cloud differs from actual host reports");
        Assert(Spent,"Throw did not spend exactly one issued smoke");
        var mid=point.ToLocalPosition()+Vector3.up*2;
        Assert(Crosses(mid)&&!Crosses(mid+Vector3.forward*12),"Wrong smoke obstruction");
        view=Read<GameObject>("View");
        Assert(view&&view.activeInHierarchy&&view.GetComponent<ParticleSystemRenderer>().enabled,"Missing smoke renderer");
        var ps=view.GetComponent<ParticleSystem>();
        var puffs=new ParticleSystem.Particle[ps.particleCount];
        int n=ps.GetParticles(puffs);
        int matching=0;
        for(int i=0;i<n;i++)
        {
            Color32 rgb=puffs[i].startColor;
            bool neutral=rgb.r==rgb.g&&rgb.g==rgb.b&&rgb.r>15&&rgb.r<200;
            if(rgb.a>80&&(gray?neutral:rgb.b>rgb.r&&rgb.r>rgb.g*1.6f))matching++;
        }
        Assert(n>0&&matching>n/2,gray?"Particle colors are not neutral gray":"Particle colors are not purple");
        particles=matching;
        var camera=VcsView.Camera;
        if(!camera)return;
        var pixel=camera.WorldToViewportPoint(mid);
        seen=pixel.z>0&&pixel.x>.05f&&pixel.x<.95f&&pixel.y>.05f&&pixel.y<.95f;
    }
    void LateUpdate()
    {
        if(!probe||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!ready){Find();return;}
            if(step.Value<1)return;
            if(!taken){taken=true;VcsLink.Take(Local,0);return;}
            if(!InControl||!VcsView.Camera)return;
            if(round==1&&cleared&&step.Value>=3)
            {
                round=2;selected=thrown=seen=cleared=false;
                cloudId=0;hud="";particles=0;
            }
            // A network grant can arrive after this frame's kit selection.
            if(!host&&!selected&&AccessTools.Field(typeof(VcsKit),"member").GetValue(null)!=thrower.Members[0])return;
            Vcs.Yaw=90;Vcs.Pitch=10;
            if(!host&&!selected){Select();return;}
            if(!host&&step.Value>=round*2&&!thrown&&Equipped)
            {
                Assert(VcsGrenades.Count(thrower.Members[0],7)==before-round+1,"Selection changed inventory");
                VcsTools.Throw(thrower,7,101);thrown=true;
            }
            Inspect();
            if(cloudId!=0&&VcsView.Camera)
            {
                var look=point.ToLocalPosition()+Vector3.up*2-VcsView.Camera.transform.position;
                Vcs.Yaw=Mathf.Atan2(look.x,look.z)*Mathf.Rad2Deg;
                Vcs.Pitch=-Mathf.Asin(Mathf.Clamp(look.normalized.y,-1,1))*Mathf.Rad2Deg;
            }
        }
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
}
