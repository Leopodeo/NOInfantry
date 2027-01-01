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
[BepInPlugin(Guid,"VCS engineer rifle regression","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.rifleworks";
    static VcsPeerTest probe;
    Harmony hooks;
    ConfigEntry<int> step;

    int errors,seen,initial,finished,deviceCommands;
    GlobalPosition buildSite,abandoned;
    bool travelling,cancelled,redirected,walkedAgain;
    bool ready,host,checkedIndex,originals,accepted,duplicate,charged;
    float start,deadline;
    string reason="";
    Squad team;
    EngineeringWork work;
    FieldWeapon gun;
    int Stock=>team?SupportTeams.Materials(team):0;
    int Mounts=>FieldEmplacements.Live.Count(f=>VcsRecoilless.Is(f));
    bool Mine=>VcsLink.Local==team&&VcsLink.Index==0;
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
        hooks.Patch(AccessTools.Method(typeof(VcsLink),"Tick"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(VcsTools),"Apply"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Confirm)));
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

    // Headless clients have neither VcsKit.Commands nor a sight camera.
    // Send the slot through the actual input stream and use the exact same
    // order encoder as VcsTools.Build, with the sight ray from the actor.
    // The SP test still exercises key 6, [ and real mouse placement.
    static void Device(ref VcsInput __0)
    {
        if(!probe||probe.host||!probe.ready||!probe.Mine||probe.seen<3)return;
        __0.Slot=5;__0.Yaw=110;__0.Pitch=21;
    }
    GlobalPosition VisibleSite(float distance)
    {
        var eye=team.Members[0].Part.transform.position+Vector3.up*1.62f;
        foreach(float yaw in new[]{110f,20f,200f,290f,65f,155f,245f,335f})
        {
            var point=team.transform.position+Quaternion.Euler(0,yaw,0)*Vector3.forward*distance;
            if(!SquadCommandUI.TryMapGround(point.ToGlobalPosition(),out var supported)||
                !EngineeringWork.ValidGunSite(team,supported.ToLocalPosition(),out var site,out _,VcsRecoilless.Recipe))continue;
            var ray=site-eye;
            if(Physics.Raycast(eye,ray.normalized,out var hit,ray.magnitude+1,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)&&
                (hit.point-site).sqrMagnitude<1&&!VcsGrenades.Blocked(eye,hit.point))
                return hit.point.ToGlobalPosition();
        }
        throw new InvalidOperationException("No visible construction site at "+distance+" m");
    }
    void RequestProject(float distance)
    {
        Assert(Mine&&VcsKit.Available(team.Members[0],5),"Missing local engineer");
        if(distance>0)buildSite=VisibleSite(distance);
        var send=AccessTools.Method(typeof(VcsTools),"Send");
        var kind=Enum.Parse(send.GetParameters()[1].ParameterType,"Works");
        send.Invoke(null,new object[]{team,kind,(uint)VcsRecoilless.Recipe,buildSite});
        deviceCommands++;
    }
    void Redirect()
    {
        Assert(!host&&Mine,"Only the remote leader may redirect this test");
        var point=(team.transform.position+Vector3.right*15f).ToGlobalPosition();
        VcsOrders.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},point,false),"Change destination");
    }
    static void Assert(bool condition,string text)
    {if(!condition)throw new InvalidOperationException(text);}
    static void Confirm(byte[] __2,MapOrderReceipt.Result __result)
    {
        if(!probe||!probe.host||__2?.Length!=35||__2[18]!=4||BitConverter.ToUInt32(__2,19)!=VcsRecoilless.Recipe)return;
        probe.finished++;
        probe.Logger.LogInfo("Engineer receipt "+__result.Text);
        if(probe.finished==3)probe.duplicate=__result.Accepted==0&&probe.work.ordered&&probe.work.completes==probe.deadline;
    }
    public Dictionary<string,object> AgenticState()=>new(){
        {"ready",ready},{"host",host},{"step",seen},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""},
        {"parked",Parked},{"checked",checkedIndex},{"originals",originals},{"mine",Mine},
        {"hostKit",host&&team&&VcsLink.Active(team,0)&&VcsMotor.Driver(team.Members[0])?.Slot==5},
        {"orders",deviceCommands},{"receipts",finished},
        {"trip",travelling&&work&&work.ordered&&work.completes==0&&team.HasDestination},
        {"held",cancelled&&!redirected},{"redirected",redirected},{"walkedAgain",walkedAgain},
        {"project",VcsKit.Recipe},{"selected",Mine&&VcsKit.Slot==5&&VcsKit.DrawTime<=0&&VcsKit.Recipe==VcsRecoilless.Recipe},
        {"kit",Mine&&VcsKit.Slot==5&&VcsKit.DrawTime<=0},{"accepted",accepted},
        {"duplicateRejected",duplicate},{"pending",work&&work.ordered},{"charged",charged},{"stock",Stock},
        {"mounts",Mounts},{"built",gun&&gun.Gun&&gun.RequiredCrew==2&&gun.AssignedCrew==0&&!gun.CanFire&&
            gun.Vehicle.NetworkHQ==team.Vehicle.NetworkHQ&&gun.Gun.GetFullAmmo()==VcsRecoilless.FieldRounds},
        {"free",!VcsLink.Local&&!VcsLink.Pending}
    };
    void CheckIndices()
    {
        var e=Encyclopedia.i;int idx=VcsRecoilless.TeamIndex;
        var special=new HashSet<INetworkDefinition>
        {
            Catalog.Definitions[idx],VcsRecoilless.Emplacement,VcsRecoilless.Round,
            Catalog.MountFor(idx,false),Catalog.MountFor(idx,true)
        };
        Assert(special.Count==5,"Incomplete squad or cargo registrations");
        var ids=e.IndexLookup.ToArray();
        // Recreate Nuclear Option's exact native enumeration order. Excluding
        // new definitions must leave the entire original list as a prefix.
        var ordinary=e.aircraft.Cast<INetworkDefinition>().Concat(e.vehicles).Concat(e.missiles)
            .Concat(e.buildings).Concat(e.ships).Concat(e.scenery).Concat(e.otherUnits)
            .Concat(e.weaponMounts).Concat(e.factions).Where(d=>d is UnityEngine.Object o&&o&&!special.Contains(d)).ToArray();
        Assert(ids.Length==ordinary.Length+5,"Unexpected definition count");
        for(int i=0;i<ids.Length;i++)
        {
            Assert(ids[i].LookupIndex==i,"Reverse lookup mismatch at "+i);
            Assert(i<ordinary.Length?ReferenceEquals(ids[i],ordinary[i]):special.Contains(ids[i]),"Unexpected definition at "+i);
        }
        var normal=Catalog.InfantryMounts.ToArray();
        Assert(special.Contains(normal[normal.Length-1])&&special.Contains(normal[normal.Length-2]),"Chute option order changed");
        Catalog.Build(e);Catalog.Build(e);
        Assert(ids.SequenceEqual(e.IndexLookup)&&normal.SequenceEqual(Catalog.InfantryMounts),"Registration changed on catalog reload");
        checkedIndex=true;
        var old=new[]{"Helipad FOB","23mm AA Gun","20mm PIVADS","AT-145 Launcher","Ammunition Cache (100kg)",
            "Protective Barricade","155mm Howitzer","Infantry Bunker","Pillbox"};
        Assert(old.SequenceEqual(EngineerRecipes.Names.Take(old.Length))&&VcsRecoilless.Recipe==old.Length&&
            EngineerRecipes.Names[VcsRecoilless.Recipe].StartsWith("VR-96"),"Recipe order changed");
        Assert(EngineerRecipes.FieldKind(VcsRecoilless.Recipe)==VcsRecoilless.FieldKind,"Engineer recipe points at the wrong station");
        Assert(FieldVariants.CargoRows==5&&FieldVariants.CargoKind(4)==VcsRecoilless.FieldKind&&
            FieldVariants.Get(FieldVariants.CargoKind(4))==VcsRecoilless.Emplacement,"Missing VR-96 emplacement in aircraft cargo");
        Assert(FieldWeapon.CrewRequirement(VcsRecoilless.FieldKind)==2,"VR-96 crew requirement changed");
        originals=true;
    }
    void Find()
    {
        if(!Parked||!GameManager.GetLocalPlayer<Player>(out var player)||!player.HQ||!Catalog.Ready)return;
        host=NetworkManagerNuclearOption.i.Server.Active;
        if(!checkedIndex)CheckIndices();
        if(!team)team=Squad.Live.FirstOrDefault(s=>s&&s.Initialized&&s.Vehicle&&s.Mode==SquadMode.Ground&&
            SupportTeams.Engineer(s.Spec)&&SquadOwnership.CanCommand(s,player));
        if(!team)return;
        if(start==0)
        {
            start=Time.unscaledTime;
            if(host)NavigationPolicy.Hold(team);
        }
        if(Time.unscaledTime-start<2)return;
        initial=Stock;work=team.GetComponent<EngineeringWork>();
        Assert(work&&initial==480&&Mounts==0,"Expected a fresh engineer team with 480 supplies");
        ready=true;
    }
    void LateUpdate()
    {
        if(!probe||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!ready){Find();return;}
            if(step.Value!=seen)
            {
                seen=step.Value;
                switch(seen)
                {
                    case 8:case 1:VcsLink.Take(team,0);break;
                    case 2:VcsLink.Release();break;
                    case 3:Assert(!host&&Mine&&VcsKit.Available(team.Members[0],5),"Kit not issued");break;
                    case 4:RequestProject(18);break;
                    case 5:RequestProject(0);break;
                    case 6:RequestProject(40);break;
                    case 7:Redirect();break;
                }
            }
            if(Mine){Vcs.Yaw=110;Vcs.Pitch=21;}
            if(host&&travelling&&!cancelled&&!work.ordered)
            {
                Assert(!accepted&&Stock==initial&&Mounts==0,"Superseded trip started construction or spent supplies");
                cancelled=true;
                redirected=team.HasDestination&&(team.Destination-abandoned).sqrMagnitude>10f*10f;
                Assert(redirected||!team.HasDestination,"Abandoned site remained the destination");
            }
            if(host&&work.ordered)
            {
                Assert(Stock==initial&&Mounts==0,"Supply or gun appeared early");
                Assert(work.recipe==VcsRecoilless.Recipe,"Wrong recipe");
                if(work.completes==0&&team.HasDestination)
                {
                    if(!travelling){travelling=true;abandoned=work.site;}
                    else if(cancelled)walkedAgain=true;
                }
                if(work.completes>0)
                {
                    if(!accepted)
                    {
                        if(seen==8)Assert(!travelling&&Mine,"Expected direct placement by the local engineer");else Assert(cancelled&&(work.site-abandoned).sqrMagnitude>10f*10f,"Built at the abandoned site");
                        deadline=work.completes;
                        Assert(deadline-Time.time>16.5f&&deadline-Time.time<18.1f,"Wrong hold duration");
                        accepted=true;
                    }
                    Assert(Mathf.Abs(deadline-work.completes)<.01f,"Timer reset");
                }
            }
            if(!gun)gun=FieldEmplacements.Live.FirstOrDefault(f=>VcsRecoilless.Is(f));
            if(gun)
            {
                Assert(Mounts==1,"Duplicate gun");
                if(host)
                {
                    Assert(accepted&&Time.time>=deadline&&!work.ordered&&work.LastGun==gun&&work.LastStructure==gun.Vehicle,"Incorrect build transaction");
                    Assert(Stock==initial-VcsRecoilless.ConstructionCost,"Incorrect supply debit");
                }
                charged=Stock==initial-VcsRecoilless.ConstructionCost;
            }
        }
        catch(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
}
