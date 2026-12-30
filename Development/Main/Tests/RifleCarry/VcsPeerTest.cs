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
using Item=NOInfantry.Squads.VcsDeployment.Item;
using UnityEngine;

// Private NO Agentic probe. The user build never references this assembly.
[BepInPlugin(Guid,"VCS rifle carriage regression","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.riflecarry";
    static VcsPeerTest probe;
    Harmony hooks;
    ConfigEntry<int> step;


    int errors,seen,oldCount,oldField,spend,expected,entered;
    bool ready,slotTests,deployed,paid,firstAboard,unloaded,hands,returned,everWalked,lost;
    float start;
    string reason="";
    GlobalPosition walkingFrom;
    bool walking,observerLod,observedPack;
    MeshRenderer external;
    bool External=>external&&external.enabled&&external.gameObject.activeInHierarchy;
    Squad team,operators;
    FieldWeapon mount;
    GroundVehicle carrier;
    Player pilot;
    readonly Type deployment=typeof(VcsDeployment);
    static readonly System.Reflection.FieldInfo arms=AccessTools.Field(typeof(VcsHands),"root");
    bool Parked=>pilot&&pilot.Aircraft&&pilot.Aircraft.IsLanded()&&!pilot.Aircraft.disabled&&pilot.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
    bool Free=>!VcsLink.Local&&!VcsLink.Pending;
    bool AtTeam=>team&&VcsLink.Local==team&&VcsLink.Index==0;
    bool Seated=>AtTeam&&team.Mode==SquadMode.Carried&&VcsDismount.InSeat;
    bool OnFoot=>AtTeam&&team.Mode==SquadMode.Ground;
    bool Packed=>arms.GetValue(null) is GameObject go&&go&&go.activeInHierarchy&&
        go.transform.Find("Receiver") is Transform receiver&&receiver&&
        receiver.TryGetComponent<MeshFilter>(out var mf)&&mf.sharedMesh&&mf.sharedMesh.name=="VCS / Packed VR-96";
    bool ActiveRifle=>VcsDirectLoad.Station&&VcsDirectLoad.Kind==VcsRecoilless.FeedKind;
    bool Gunner=>operators&&VcsLink.Local==operators&&VcsLink.Index==2&&
        mount&&FieldOperators.For(operators.Members[2])?.Field==mount&&ActiveRifle;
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

    static void Assert(bool condition,string text)
    {if(!condition)throw new InvalidOperationException(text);}

    public Dictionary<string,object> AgenticState()=>new(){
        {"ready",ready},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""},{"step",seen},
        {"slots",slotTests},{"field",deployed},{"paid",paid},{"seated",Seated},{"free",Free},{"onFoot",OnFoot},
        {"journey",VcsJourney.Phase??""},{"exit",VcsJourney.Ready},{"opened",firstAboard},
        {"observer",External},{"observerLod",observerLod},{"observerWalked",observedPack},
        {"walked",everWalked},{"moving",walking},{"packed",Packed},{"hands",hands},
        {"returned",returned},{"lost",lost},{"active",ActiveRifle},{"unloaded",unloaded},{"gunner",Gunner},
        {"mode",team?team.Mode.ToString():"Waiting"},{"crew",mount?mount.ReadyCrew:0},
        {"stock",VcsLink.Ammo+VcsLink.Reserve},{"near",carrier&&VcsOrders.Nearby==carrier},{"parked",Parked}
    };
    void Menu(string method,params object[] args)=>AccessTools.Method(deployment,method).Invoke(null,args);
    T Read<T>(string name)=>(T)AccessTools.Field(deployment,name).GetValue(null);
    void Write(string name,object value)=>AccessTools.Field(deployment,name).SetValue(null,value);
    Item Choice=>(Item)AccessTools.PropertyGetter(deployment,"Choice").Invoke(null,null);
    int Points()
    {
        var wallet=AccessTools.Method(deployment,"Wallet").Invoke(null,new object[]{pilot});
        return (int)AccessTools.Method(wallet.GetType(),"Points").Invoke(wallet,null);
    }
    void Initialize()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ||!Catalog.Ready)return;
        pilot=p;if(!Parked)return;
        if(start==0)start=Time.unscaledTime;
        if(Time.unscaledTime-start<2)return;
        Assert(NetworkManagerNuclearOption.i.Server.Active,"Host scenario required");
        var site=MissionManager.CurrentMission.airbases.First(s=>s!=null&&s.Airbase&&!s.Disabled&&
            s.Airbase.CurrentHQ==p.HQ&&(s.Center-p.Aircraft.transform.position.ToGlobalPosition()).sqrMagnitude<s.CaptureRange*s.CaptureRange);
        // Drive the real FIRE tab, profile selection, carrier cycle and cart.
        Menu("SetTab",2);Write("site",site);Write("join",true);
        var list=Read<List<Item>>("types");
        int a=list.FindIndex(i=>i.Position);
        int b=list.FindIndex(i=>!i.Position&&i.Team==VcsRecoilless.TeamIndex);
        Assert(a>=0&&b>=0&&a!=b,"Missing FIRE tab profile");
        Menu("Select",a);
        foreach(int kind in new[]{VcsRecoilless.FieldKind,0,1,2,3})
        {
            var c=Choice;
            Assert(c.Valid()&&c.Position&&c.GunType==kind&&c.Seat==2&&c.Symbol&&c.Name.Length>0&&
                FieldEmplacements.Crew(Catalog.Specs[c.Team]),"Bad crew selector for kind "+kind);
            Menu("Transport",1);
        }
        Assert(Choice.GunType==VcsRecoilless.FieldKind,"Cannot wrap mount selector");
        var invalid=Choice;invalid.Team=(byte)VcsRecoilless.TeamIndex;
        Assert(!invalid.Valid(),"Non-crew squad accepted as emplacement");
        invalid=Choice;invalid.Solo=true;
        Assert(!invalid.Valid(),"Solo crew accepted as emplacement");
        Menu("Select",b);
        Assert(Choice.Valid()&&Choice.Seat==0&&Choice.Carrier==0&&Choice.Team==VcsRecoilless.TeamIndex,"Invalid portable profile");
        for(int i=0;i<9&&Choice.Carrier!=5;i++)Menu("Transport",1);
        Assert(Choice.Valid()&&Choice.Mounted&&Choice.Carrier==5&&
            GroundTransport.Capacity(VcsDeployment.Chassis(5))>=3,"No AFV6 carrier option");
        Menu("Add");Menu("Select",a);Menu("Add");
        var cart=Read<List<Item>>("cart");
        Assert(cart.Count==2&&cart[1].Position&&cart[0].Mounted,"Invalid combined cart");
        spend=Points();expected=cart.Sum(i=>i.Cost(p.PlayerRank));
        Assert(spend>=expected,"Insufficient deployment allowance");
        oldCount=Squad.Live.Count;oldField=FieldEmplacements.Live.Count;
        slotTests=ready=true;
    }
    void Action(int action)
    {
        seen=action;
        switch(action)
        {
            case 1:Menu("Send");break;
            case 2:Assert(OnFoot,"Not on foot");walkingFrom=VcsLink.Feet.ToGlobalPosition();walking=true;break;
            case 3:walking=false;VcsOrders.Hold(team);break;
            case 4:VcsOrders.Use(team);break;
            case 5:VcsLink.Release();break;
            case 6:VcsLink.Take(operators,2);break;
            case 7:VcsLink.Release();break;
        }
    }
    void ReadGroup()
    {
        if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&VcsRecoilless.Is(x));
        if(!mount)mount=FieldEmplacements.Live.FirstOrDefault(VcsRecoilless.Is);
        if(!mount||!team)return;
        if(!operators)operators=mount.Crew;
        if(!operators)return;
        if(!carrier&&team.CarrierId!=0&&new PersistentID{Id=team.CarrierId}.TryGetUnit(out var unit))
            carrier=unit as GroundVehicle;
        if(!carrier)return;
        Assert(Squad.Live.Count==oldCount+2&&FieldEmplacements.Live.Count==oldField+1,"Duplicate deployment units");
        Assert(mount.RequiredCrew==2&&mount.AssignedCrew==2&&mount.OperatorIndex==2&&
            FieldOperators.For(operators.Members[1])?.Slot==1,"Crew roles not assigned");
        Assert(operators!=team&&operators.AliveCount==3&&team.AliveCount==3&&
            carrier.definition==VcsDeployment.Chassis(5),"Incorrect carrier or casualty");
        Assert(Points()==spend-expected,"Unexpected debit");
        paid=deployed=true;
    }
    void LateUpdate()
    {
        if(!probe||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!ready){Initialize();return;}
            if(step.Value!=seen)Action(step.Value);
            if(seen==0)return;
            if(!deployed){ReadGroup();return;}
            if(Seated)
            {
                if(!firstAboard){firstAboard=true;entered=Time.frameCount;}
                if(unloaded&&seen>=4)returned=true;
                Assert(carrier&&team.CarrierId==carrier.persistentID.Id,"Switched transport");
                if(Time.frameCount-entered>2)
                    Assert(!Packed&&!ActiveRifle,"Packed weapon or tripod visible in cabin");
            }
            if(firstAboard&&seen<5&&!AtTeam)lost=true;
            if(OnFoot&&firstAboard)unloaded=true;
            if(OnFoot&&walking)
            {
                var d=VcsLink.Feet-walkingFrom.ToLocalPosition();
                if(Packed)hands=true;
                var m=team.Members[0];
                if(m.Model.DetailedRig&&m.Part&&!external)
                {
                    external=m.Part.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r=>r&&r.name=="VR-96 folded tripod");
                    if(external)
                    {
                        var levels=m.Model.LOD.GetLODs();
                        observerLod=levels.Length==2&&levels[0].renderers.Contains(external)&&!levels[1].renderers.Contains(external);
                        Assert(observerLod,"Folded tripod missing from soldier LOD");
                    }
                }
                if(External&&!m.Model.Tripod.activeSelf&&Packed)observedPack=true;
                if(Packed&&!ActiveRifle&&d.x*d.x+d.z*d.z>1.0f)everWalked=true;
            }
        }
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
}
