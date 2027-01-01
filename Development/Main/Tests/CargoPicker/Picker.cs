using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[BepInPlugin("leo.test.picker","Stock NOInfantry cargo picker checks","1.0.0")]
[BepInDependency("leo.no.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class StockCargoPicker:BaseUnityPlugin
{
    const string Mission="NOInfantry QA / Rendered cargo selector";
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance|BindingFlags.Static;
    ConfigEntry<int> resume;
    IEnumerator run;
    Assembly core;
    GameObject overlay,holder,root;
    GraphicRaycaster raycaster;
    object view,panel,previous;
    LoadoutSelector selector;
    ScrollRect scroll;
    Button[] plus,minus,filters;
    int stage,teams,tails,airframes;
    bool done;
    string error="",status="Waiting for live selector",capacities="";
    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
            resume=Config.Bind("Probe","Continue",0,"Acknowledge rendered snapshots");
    }
    Type Stock(string name)=>core.GetType("NOInfantry.Squads."+name,true);
    static T Get<T>(object instance,string name)=>(T)instance.GetType().GetField(name,Flags).GetValue(instance);
    static object Call(object instance,string method,params object[] args)=>
        instance.GetType().GetMethod(method,Flags).Invoke(instance,args);
    static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"stage",stage},{"done",done},{"error",error},{"teams",teams},{"tails",tails},
        {"airframes",airframes},{"status",status},{"capacities",capacities}};
    void Update()
    {
        if(done||resume==null)return;
        try
        {
            if(run==null)
            {
                if(!MissionManager.IsRunning||MissionManager.CurrentMission?.missionSettings.description!=Mission||
                   GameplayUI.i==null||EventSystem.current==null||!Get<GameObject>(GameplayUI.i,"aircraftSelectionMenu"))return;
                core=Chainloader.PluginInfos["leo.no.infantry"].Instance.GetType().Assembly;
                if(!(bool)Stock("Catalog").GetField("Ready",Flags).GetValue(null))return;
                Check(!Chainloader.PluginInfos.ContainsKey("leo.vcs.infantry"),"Requires stock NOInfantry only");
                Check(!Application.isBatchMode || SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null,
                    "Requires a rendered client");
                run=Exercise();
            }
            if(run.MoveNext())return;
            done=true;
            Logger.LogInfo("Picker passed "+teams+" teams, "+tails+" final rows. "+capacities);
        }
        catch(Exception ex)
        {
            error=status+": "+ex.GetBaseException().Message;
            Logger.LogError(error+"\n"+ex);
            // Wake the scenario immediately, including when a screenshot has not yet been reached.
            if(stage<2)stage++;
            done=true;
        }
        finally{if(done)Cleanup();}
    }
    void Cleanup()
    {
        if(panel!=null)
        {
            var active=panel.GetType().GetField("active",Flags);
            if(ReferenceEquals(active.GetValue(null),panel))active.SetValue(null,previous);
            panel=null;
        }
        if(overlay){overlay.SetActive(false);Destroy(overlay);}
    }
    void OnDestroy()=>Cleanup();

    void Setup()
    {
        overlay=new GameObject("QA cargo surface",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
        var canvas=overlay.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=32000;
        raycaster=overlay.GetComponent<GraphicRaycaster>();
        // Keep the donor and preview aircraft dormant. Only the real picker modal
        // is rendered, without activating another game menu or registering a pilot.
        holder=new GameObject("Inactive preview",typeof(RectTransform));
        holder.SetActive(false);
        holder.transform.SetParent(overlay.transform,false);
        var donor=Get<GameObject>(GameplayUI.i,"aircraftSelectionMenu");
        selector=Instantiate(donor,holder.transform,false).GetComponentInChildren<LoadoutSelector>(true);
        Check(selector,"Native loadout selector missing");
        previous=Stock("InfantryCargoPanel").GetField("active",Flags).GetValue(null);
    }
    void Bind(string name)
    {
        var definition=Encyclopedia.i.aircraft.First(a=>a&&(name=="Ibis"?a.jsonKey=="UtilityHelo1":
            name=="Mercator"?a.jsonKey=="CargoJet1":a.unitName!=null&&a.unitName.Contains(name)));
        var air=Instantiate(definition.unitPrefab,holder.transform,false).GetComponent<Aircraft>();
        Check(air&&air.weaponManager&&air.weaponManager.hardpointSets.Length>0,"Missing preview hardpoints");
        typeof(LoadoutSelector).GetField("aircraft",Flags).SetValue(selector,air);
        Call(selector,"ShowHardpoints");
        panel=selector.GetComponent(Stock("InfantryCargoPanel"));
        Check(panel!=null,"Missing cargo panel");
        view=Get<object>(panel,"view");
        root=Get<GameObject>(view,"Root");
        if(root.transform.parent!=overlay.transform)root.transform.SetParent(overlay.transform,false);
        filters=Get<Button[]>(view,"filters");
        plus=Get<Button[]>(view,"PlusButtons");
        minus=Get<Button[]>(view,"MinusButtons");
        scroll=Get<ScrollRect>(view,"roster");
        foreach(var row in Get<List<WeaponSelector>>(selector,"weaponSelectors"))
            if(row.GetValue())row.SetValue(null);
        Call(panel,"SyncLoadedManifest");
        Open();
    }
    void Open()
    {
        // The parent menu remains inactive, so only its entry invokes the listener
        // directly. Every action inside the picker is hit-tested on rendered UI.
        Get<Button>(view,"Entry").onClick.Invoke();
        Check(root.activeInHierarchy,"Picker failed to open");
        Refresh();
    }
    void Refresh()
    {
        Canvas.ForceUpdateCanvases();
        scroll.viewport.GetComponent<RectMask2D>().PerformClipping();
    }
    PointerEventData Pointer(Button b)
    {
        Check(b&&b.isActiveAndEnabled&&b.IsInteractable(),"Unavailable "+(b?b.name:"button"));
        var rect=(RectTransform)b.transform;
        var pos=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
        Check(pos.x>0&&pos.y>0&&pos.x<Screen.width&&pos.y<Screen.height,"Outside screen "+b.name);
        var data=new PointerEventData(EventSystem.current){position=pos,button=PointerEventData.InputButton.Left};
        var results=new List<RaycastResult>();
        raycaster.Raycast(data,results);
        Check(results.Count>0&&results[0].gameObject.GetComponentInParent<Button>()==b,
              "Obstructed "+b.name+" at "+pos+" by "+(results.Count==0?"nothing":results[0].gameObject.name));
        return data;
    }
    void Click(Button b)
    {
        Refresh();
        var data=Pointer(b);
        Check(ExecuteEvents.Execute(b.gameObject,data,ExecuteEvents.pointerClickHandler),"No listener on "+b.name);
    }
    void Visible(Button b)
    {
        var row=(RectTransform)b.transform.parent;
        var corners=new Vector3[4];row.GetWorldCorners(corners);
        var area=scroll.viewport.rect;
        foreach(var p in corners){
            var v=scroll.viewport.InverseTransformPoint(p);
            Check(v.x>=area.xMin-1&&v.x<=area.xMax+1&&v.y>=area.yMin-1&&v.y<=area.yMax+1,"Clipped row "+row.name+" at "+v);
        }
        var title=row.GetComponentsInChildren<TMP_Text>().First(t=>t.text==row.name);
        Check(!title.isTextOverflowing&&!title.canvasRenderer.cull,"Title hidden or clipped "+row.name);
        Pointer(b);
    }
    void Reveal(Button b)
    {
        Refresh();
        var row=(RectTransform)b.transform.parent;
        var height=scroll.viewport.rect.height;
        float max=scroll.content.rect.height-height;
        if(max>.1f)
            scroll.verticalNormalizedPosition=1-Mathf.Clamp01((-scroll.content.InverseTransformPoint(row.TransformPoint(row.rect.center)).y-height*.5f)/max);
        Refresh();Visible(b);
    }
    string[] Current()
    {
        var loadout=(Loadout)Call(selector,"GenerateLoadoutFromDropdowns");
        return loadout.mounts.Where(m=>m.WeaponMount&&(m.WeaponMount.jsonKey??"").StartsWith("LEO_INF_",StringComparison.Ordinal))
            .Select(m=>m.WeaponMount.jsonKey).OrderBy(k=>k).ToArray();
    }
    void Save(params string[] expected)
    {
        Click(Get<Button>(view,"BackButton"));
        Check(!root.activeSelf,"Done left picker open");
        var actual=Current();
        Check(actual.SequenceEqual(expected.OrderBy(k=>k)),"Wrong loadout ["+string.Join(", ",actual)+"]");
        Call(panel,"SyncLoadedManifest");Open();Click(filters[6]);
        Check(Get<int[]>(panel,"counts").Sum()==expected.Length,"Wrong number after reopening");
    }

    IEnumerator Exercise()
    {
        status="Native selector clone";Setup();yield return null;
        var specs=((IList)Stock("Catalog").GetField("Specs",Flags).GetValue(null)).Cast<object>().ToArray();
        int Id(string name)=>Array.FindIndex(specs,s=>Get<string>(s,"Key")==name);
        int fpv=Id("FPV_TEAM"),wing=Id("LANCET_TEAM"),davy=Id("DAVY_CROCKETT"),green=Id("GREEN_LIGHT");
        Check(new[]{fpv,wing,davy,green}.All(i=>i>=0),"Missing specialist definition");
        int pair=Array.FindIndex(specs,s=>Get<Array>(s,"Members").Length==2&&!Get<string>(s,"Key").StartsWith("MOTORBIKE"));
        Check(pair>=0,"No two-person squad");
        foreach(string name in new[]{"Ibis","Tarantula","Mercator"})
        {
            status=name+" binding";Bind(name);yield return null;
            var order=(int[])Stock("CargoRosterOrder").GetField("Indices",Flags).GetValue(null);
            int seats=(int)Call(panel,"AvailableSeats"),bays=(int)Call(panel,"SquadSlots");
            Check(seats>=6&&bays>=2,"Not enough space in empty aircraft");
            var eligible=order.Where(i=>(bool)Call(panel,"MayAdd",i)).ToArray();
            Check(eligible.Count()>0&&order.All(i=>plus[i]&&plus[i].isActiveAndEnabled==eligible.Contains(i)),
                "All squads does not match actual fitting rules");
            for(int tab=0;tab<6;tab++)
            {
                status=name+" last row, "+filters[tab].name;
                Click(filters[tab]);yield return null;
                var ids=order.Where(i=>plus[i].isActiveAndEnabled).ToArray();
                Check(ids.Length!=0,"Empty selector category");
                scroll.verticalNormalizedPosition=0;yield return null;
                Refresh();Visible(plus[ids.Last()]);tails++;
                Logger.LogInfo(status+": "+ids.Length+" rows, tail "+plus[ids.Last()].transform.parent.name);
            }

            status=name+" Recon and rescue";Click(filters[4]);yield return null;
            Reveal(plus[fpv]);Visible(plus[wing]);yield return null;
            if(airframes==0){stage=1;while(resume.Value<1)yield return null;}
            status=name+" add both drone teams and equip FPV chutes";
            Click(plus[fpv]);yield return null;
            var chute=Get<Button[]>(view,"ChuteButtons")[fpv];
            Reveal(chute);Click(chute);yield return null;
            Reveal(plus[wing]);Click(plus[wing]);yield return null;
            Check(Current().Length==0,"Staged manifest leaked before commit");
            Save("LEO_INF_FPV_TEAM_CARGO_CHUTES","LEO_INF_LANCET_TEAM_CARGO");yield return null;
            Check(Get<int[]>(panel,"chuteCounts")[fpv]==1&&Get<int[]>(panel,"chuteCounts")[wing]==0,
                "Mixed parachute choices lost");
            Visible(minus[fpv]);Visible(minus[wing]);yield return null;
            if(airframes==0){stage=2;while(resume.Value<2)yield return null;}
            status=name+" remove both drone teams";
            Click(minus[fpv]);yield return null;
            Click(minus[wing]);yield return null;Save();teams+=2;yield return null;

            foreach(var id in new[]{davy,green})
            {
                var key=Get<string>(specs[id],"Key");
                status=name+" "+key;Click(filters[id==davy?2:5]);yield return null;
                Reveal(plus[id]);Click(plus[id]);yield return null;
                Save("LEO_INF_"+key+"_CARGO");yield return null;
                Reveal(minus[id]);Click(minus[id]);yield return null;Save();teams++;yield return null;
            }

            status=name+" seating and slot limits";
            Click(filters[0]);yield return null;
            Call(panel,"ChangeSquad",pair,1,true);yield return null; // Same bulk action as Shift and plus.
            int full=Get<int[]>(panel,"counts")[pair];
            Check(full==Math.Min(seats/2,bays)&&!plus[pair].gameObject.activeSelf,
                "Expected "+Math.Min(seats/2,bays)+" two-person groups, got "+full);
            Save(Enumerable.Repeat("LEO_INF_"+Get<string>(specs[pair],"Key")+"_CARGO",full).ToArray());yield return null;
            Check(Get<int[]>(panel,"counts")[pair]==full,"Reopening clipped final bay");
            Click(Get<Button>(view,"ResetButton"));yield return null;Save();yield return null;
            Click(Get<Button>(view,"BackButton"));
            capacities+=name+" "+seats+" seats / "+bays+" slots / "+full+" pairs. ";
            airframes++;yield return null;
        }
        status="Passed";
    }
}
