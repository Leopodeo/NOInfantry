using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

[BepInPlugin("leo.vcs.hangar","VCS aircraft selector probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed partial class VcsPeerTest:BaseUnityPlugin
{
    ConfigEntry<int> request;
    int seen=-1,errors,buttons;
    string reason="";
    float since;
    AircraftSelectionMenu menu;
    SavedAirbase friendly;
    AircraftDefinition original;
    bool matched,restored,closed,opened,retained,assigned,uiClean,prepared;
    bool ray,preview,draft,live,returned,own,boarding;
    int boarded;
    bool packed;
    bool tank,variant,flank,afv;
    int hits;
    static T Read<T>(string field)=>(T)AccessTools.Field(typeof(VcsDeployment),field).GetValue(null);
    Harmony adapter;
    void Awake()
    {
        VcsCaptureFrame.Attach(gameObject);
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        request=Config.Bind("Probe","View",0,"Select the native hangar page for inspection.");
        adapter=new Harmony("leo.vcs.hangar");
        adapter.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(SummarizeOptions)));
    }
    void OnDestroy()=>adapter?.UnpatchSelf();
    // The full infantry catalogue exceeds the harness response limit. Keep
    // every hardpoint and the actual loadout. Omit only the optional menu list.
    static void SummarizeOptions(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    public Dictionary<string,object> AgenticState()=>seen>=20||request?.Value>=20?SpecialistState():new Dictionary<string,object>{
        {"tank",tank},{"flank",flank},{"variant",variant},{"afv",afv},{"view",seen},{"settled",seen>=0&&Time.unscaledTime-since>1.3f},
        {"ready",opened&&Time.unscaledTime-since>1.3f},{"errors",errors},{"reason",reason},
        {"tabs",buttons},{"open",VcsDeployment.Open},{"sameBase",matched},{"restored",restored},
        {"packed",packed},{"deployedChutes",live&&VcsLink.Local&&VcsLink.Local.OptionalParachutes},{"own",own},{"boarding",boarding},{"boarded",boarded},{"ray",ray},{"hits",hits},{"preview",preview},{"draft",draft},{"live",live},{"returned",returned},
        {"prepared",prepared},{"retained",retained},{"assigned",assigned},{"clean",uiClean},{"closed",closed}
    };
    void LateUpdate()
    {
        if(request==null||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Run();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    Button Tab(string key)=>menu.GetComponentsInChildren<Button>(true).FirstOrDefault(b=>b.gameObject.activeInHierarchy&&(b.name==(key=="Infantry"?"NOInfantry: BattleSpace":"VCS "+key)||b.name==key));
    void Press(string key)
    {
        var b=Tab(key);
        if(!b||!b.isActiveAndEnabled||!b.IsInteractable())throw new InvalidOperationException("Missing available "+key+" tab");
        var canvas=b.GetComponentInParent<Canvas>().rootCanvas;
        var point=RectTransformUtility.WorldToScreenPoint(canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera,((RectTransform)b.transform).TransformPoint(((RectTransform)b.transform).rect.center));
        var data=new PointerEventData(EventSystem.current){position=point,button=PointerEventData.InputButton.Left};
        var results=new List<RaycastResult>();
        EventSystem.current.RaycastAll(data,results);
        var target=results.FirstOrDefault().gameObject;
        if(!target||target.GetComponentInParent<Button>()!=b)
            throw new InvalidOperationException("Selector hit "+(target?target.name:"nothing")+" over "+key+" at "+point);
        ray=true;hits++;
        ExecuteEvents.Execute<IPointerClickHandler>(b.gameObject,data,ExecuteEvents.pointerClickHandler);
    }
    void SelectRide(int id)
    {
        for(int i=0;i<Read<string[]>("carriers").Length&&Read<int>("carrier")!=id;i++)
            Press("Next ride");
        if(Read<int>("carrier")!=id)throw new Exception("Unavailable chassis "+id);
    }
    void Run()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ||!Catalog.Ready||!DynamicMap.i)return;
        if(!opened)
        {
            if(!p.Aircraft||p.Aircraft.disabled||!p.Aircraft.IsLanded()||p.AircraftSpawnPending||
                p.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return;
            if(since==0){since=Time.unscaledTime;return;}
            if(Time.unscaledTime-since<2)return;
            friendly=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&!b.Disabled&&b.Airbase&&!b.Airbase.disabled&&
                !b.Airbase.AttachedAirbase&&b.CaptureRange>=60f&&b.Airbase.CurrentHQ==p.HQ)
                .OrderBy(b=>(b.Center.ToLocalPosition()-p.Aircraft.transform.position).sqrMagnitude).FirstOrDefault();
            var ui=UnityEngine.Object.FindObjectOfType<GameplayUI>();
            if(!ui||friendly==null)return;
            AccessTools.Method(typeof(GameplayUI),"SelectAirbase").Invoke(ui,new object[]{friendly.Airbase});
            AccessTools.Method(typeof(GameplayUI),"SelectAircraft").Invoke(ui,null);
            menu=Read<AircraftSelectionMenu>("menu");
            if(!menu)throw new InvalidOperationException("Native selector failed to open");
            opened=true;since=Time.unscaledTime;return;
        }
        // The direct-support start uses a fresh cart, never the default MRAP.
        if(seen>=20||seen>=0&&request.Value>=20){RunSpecialists(p);return;}
        if(seen==8&&variant)
        {
            if(VcsVehicle.Active&&VcsVehicle.Local&&VcsVehicle.Local.definition.jsonKey=="MBT"&&
                VcsVehicle.Seat==VehicleSeat.Commander&&VcsView.Active)
            {
                tank=true;
                var group=Read<List<uint>>("group");
                if(group.Count==2&&new PersistentID{Id=group[1]}.TryGetUnit(out var unit)&&unit&&
                    unit.TryGetComponent<Squad>(out var section)&&section.Mode==SquadMode.Carried&&
                    new PersistentID{Id=section.CarrierId}.TryGetUnit(out var carrier)&&carrier)
                    flank=carrier.definition.jsonKey=="Linebreaker_IFV";
                if(request.Value==9){VcsVehicle.Release();seen=9;since=Time.unscaledTime;}
            }
            return;
        }
        if(seen==8)
        {
            if(VcsLink.Local&&VcsLink.Local.Mode==SquadMode.Boarding)boarding=true;
            if(own&&VcsLink.Local&&VcsLink.Local.Mode==SquadMode.Carried&&VcsLink.Local.CarrierId==p.Aircraft.persistentID.Id)
                boarded=VcsLink.Local.AliveCount;
            if(VcsLink.Local&&VcsLink.Local.Mode==SquadMode.Carried&&VcsLink.Index==0&&VcsView.Active&&VcsView.Seated)
            {
                if(!live){live=true;since=Time.unscaledTime;}
                if(request.Value==9){VcsLink.Release();seen=9;since=Time.unscaledTime;}
            }
            return;
        }
        if(seen==9)
        {
            var c=CameraStateManager.i;
            returned=!VcsLink.Local&&!VcsView.Active&&c&&c.followingUnit==p.Aircraft;
            if(!returned&&Time.unscaledTime-since>1&&Time.frameCount%60==0)
                Logger.LogInfo("Return state "+c.currentState+" follow="+c.followingUnit+" aircraft="+p.Aircraft+
                    " map="+DynamicMap.mapMaximized+" local="+VcsLink.Local+" camera="+VcsView.Active);
            return;
        }
        if(seen==4){closed=(!menu||!menu.gameObject.activeInHierarchy)&&!VcsDeployment.Open;return;}
        if(!menu)throw new InvalidOperationException("Lost native aircraft menu");
        if(Time.unscaledTime-since<.54f)return;
        if(seen==-1)
        {
            original=F.Get<AircraftDefinition>(menu,"selectedType");
            var list=menu.GetComponentsInChildren<Button>(true);
            buttons=list.Count(b=>b.name=="VCS Aircraft"||b.name=="NOInfantry: BattleSpace");
            foreach(Transform c in menu.transform)
                Logger.LogInfo("MENU_NODE "+c.name+" active="+c.gameObject.activeSelf+" pos="+c.position);
            foreach(var b in list.Where(b=>b.gameObject.activeInHierarchy).Take(45))
                Logger.LogInfo("MENU_ITEM "+b.name+" at="+b.transform.position+" parent="+b.transform.parent.name);
            since=Time.unscaledTime;seen=0;return;
        }
        if(seen!=request.Value)
        {
            seen=request.Value;since=Time.unscaledTime;
            if(seen==1||seen==3)Press("Infantry");
            if(seen==2)Press("Aircraft");
            if(seen==4)menu.ReturnToMap();
            if(seen==5)Press("Single soldier");
            if(seen==6)Press("Category ARMOUR");
            if(seen==7)Press("Category RECON");
            if(seen==10)
            {
                Logger.LogInfo("Lift at "+Math.Round(Vector3.Distance(p.Aircraft.transform.position,friendly.Center.ToLocalPosition()))+
                    "m of "+friendly.CaptureRange+" m. Loadout "+CargoBayOccupancy.MaxInfantry(p.Aircraft,CargoBayOccupancy.ForLoadout(p.Aircraft))+
                    ". Safe "+Transport.GroundSafe(p.Aircraft));
                Press("Remove 0");
                SelectRide(4);
                Press("Add element");
                var items=Read<List<VcsDeployment.Item>>("cart");
                if(items.Count!=1||items[0].Carrier!=4)throw new InvalidOperationException("Own parked aircraft unavailable");
                own=true;
            }
            if(seen==11)
            {
                Press("Remove 0");SelectRide(5);
                afv=VcsDeployment.Chassis(5).jsonKey=="6x6_1_APC";
            }
            if(seen==12)
            {
                Press("Next chassis");
                Press("Add element");
                var items=Read<List<VcsDeployment.Item>>("cart");
                if(items.Count!=1||!items[0].Armor||items[0].Seat!=1)throw new Exception("Type-12 selection lost");
                variant=true;
            }
            if(seen==13)Press("Category ALL");
            if(seen==14)
            {
                SelectRide(8);Press("Add element");
                var items=Read<List<VcsDeployment.Item>>("cart");
                if(items.Count!=2||items[1].Carrier!=8)throw new Exception("Linebreaker selection lost");
            }
            if(seen>=15&&seen<=17)
            {
                Press("Chutes 0");
                var items=Read<List<VcsDeployment.Item>>("cart");
                if(items.Count!=1||items[0].Chutes!=(seen!=16)||!items[0].Valid())
                    throw new Exception("Parachute toggle did not update manifest");
                packed=items[0].Chutes;
            }
            if(seen==8)Press("Deploy");
            return;
        }
        if(seen==1||seen==3||seen>=5)
        {
            preview=GameObject.Find("VCS selection stand")&&GameObject.Find("VCS display models");
            if(seen==3)draft=Read<List<VcsDeployment.Item>>("cart").Count==1&&Read<int>("carrier")==1;
            if(seen==1&&!prepared)
            {
                Press("Next ride");Press("Add element");
                var group=Read<List<VcsDeployment.Item>>("cart");
                if(group.Count!=1||group[0].Carrier!=1)throw new InvalidOperationException("Selector did not add the first MRAP team");
                prepared=true;since=Time.unscaledTime;return;
            }
            matched=VcsDeployment.Open&&Read<SavedAirbase>("site")==friendly;
            assigned=menu.gameObject.activeInHierarchy&&!p.AircraftSpawnPending;
        }
        if(seen==2)
        {
            restored=!VcsDeployment.Open&&menu.gameObject.activeInHierarchy;
            retained=original==F.Get<AircraftDefinition>(menu,"selectedType")&&F.Get<Airbase>(menu,"airbase")==friendly.Airbase;
            uiClean=!Read<GameObject>("shield")&&!GameObject.Find("VCS selection stand")&&
                F.Get<Aircraft>(menu,"previewAircraft").GetComponentsInChildren<Renderer>(true).Any(r=>!r.forceRenderingOff);
        }
    }
}
