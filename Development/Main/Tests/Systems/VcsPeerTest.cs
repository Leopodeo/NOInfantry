using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Mirage;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;

// Standalone local framework fixture. No test hooks are shipped in either runtime assembly.
[BepInPlugin("leo.vcs.systems","Private driver systems survey","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    // Build.ps1 embeds Stock.tsv and generates the framework screenshot steps from it.
    const string Stock=@"__STOCK__";
    static readonly Type V=typeof(VcsVehicle);
    static object Call(string method,params object[] args)=>AccessTools.Method(V,method).Invoke(null,args);
    static T Field<T>(string field)=>(T)AccessTools.Field(V,field).GetValue(null);
    static object Get(object obj,string field)=>obj==null?null:AccessTools.Field(obj.GetType(),field).GetValue(obj);
    static object Lease=>Field<object>("mine");
    static Transform[] Parts=>Field<Transform[]>("cabParts");
    static IDictionary Registry(string field)=>Field<IDictionary>(field);
    static bool Systems=>Field<bool>("systemsPage");
    static bool DriverPage=>Field<bool>("drivePage");
    static bool Operator=>Field<bool>("operatorPage");
    static VehicleIntent Intent=>(VehicleIntent)Get(Lease,"Input");
    static void Require(bool good,string message){if(!good)throw new InvalidOperationException(message);}

    sealed class Sample
    {
        public VehicleDefinition Definition;
        public string Family,Shots;
        public bool Wants(char code)=>Shots.IndexOf(code)>=0;
    }
    readonly List<Sample> candidates=new List<Sample>();
    readonly Stack<IEnumerator> tasks=new Stack<IEnumerator>();
    GroundVehicle hull;
    Aircraft plane;
    Player pilot,original;
    ConfigEntry<int> mode,ack;
    Harmony probes;
    GameObject profiler;
    bool ready,parked,running,done,unchanged=true,noShots=true;
    int catalog,skipped,drivers,overview,mobility,mission,released,hulls,removed;
    int limiter,holdTested,holdDisabled,rearTested,rearDisabled,passiveGlass;
    int missionPages,cycles,secondaryGlass,manifests,stores,tracks,service,condition,pickups;
    int storeSteps,storesBrowsed,conditionShortcuts;
    int errors,faults,captured,issues,crowding,frames,modeId;
    float settled,began;
    string key="",stage="Parking",capture="",reason="";
    static Vector3 pixel=new Vector3(-50,-50);
    static bool click;
    static Vector3 Pointer()=>pixel;
    static bool Down(int key)=>key==0&&click;
    bool Clean=>!hull&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen;
    static int Tab=>Field<int>("systemsTab");
    static bool Rear=>Field<bool>("rearView");
    static byte Limit=>(byte)Get(Lease,"Limiter");
    static bool Available(int action)=>(bool)Call("Available",action);
    static int PageIndex=>Field<int>("missionIndex");
    static int Roster=>Field<int>("rosterPage");
    static object SystemsProfile=>Field<object>("systems");
    static string[] Pages=>(string[])Get(SystemsProfile,"Pages");
    static string Detail=>(string)AccessTools.Property(V,"DetailTitle").GetValue(null);
    static string Following=>(string)AccessTools.Property(V,"FollowingPage").GetValue(null);
    static Array Mounts=>(Array)Get(Lease,"Mounts");
    int HoldChecked=>holdTested+holdDisabled;
    int RearChecked=>rearTested+rearDisabled;
    bool Complete=>done&&catalog==49&&skipped==5&&candidates.Count==44&&
        drivers==candidates.Count&&hulls==drivers&&removed==hulls&&released==drivers&&
        overview==drivers&&mobility==drivers&&mission==drivers&&passiveGlass==3*drivers&&
        cycles==drivers&&condition==drivers&&secondaryGlass==missionPages-drivers&&
        missionPages==manifests+stores+tracks+service+condition+pickups&&pickups==manifests&&
        stores>0&&storesBrowsed>0&&tracks>0&&manifests>0&&service>0&&conditionShortcuts>0&&
        limiter==drivers&&HoldChecked==drivers&&holdTested>0&&RearChecked==drivers&&rearTested>0&&
        errors==0&&faults==0&&issues==0&&Clean&&parked&&unchanged&&noShots;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"parked",parked},{"done",done},{"complete",Complete},{"clean",Clean},
        {"catalog",catalog},{"mobile",candidates.Count},{"skipped",skipped},{"hulls",hulls},{"removed",removed},
        {"drivers",drivers},{"released",released},{"overview",overview},{"mobility",mobility},{"mission",mission},
        {"cycles",cycles},{"missionPages",missionPages},{"secondaryGlass",secondaryGlass},
        {"pickups",pickups},{"manifests",manifests},{"stores",stores},{"tracks",tracks},{"service",service},{"condition",condition},
        {"storesBrowsed",storesBrowsed},{"storeSteps",storeSteps},{"conditionShortcuts",conditionShortcuts},
        {"limiter",limiter},{"holdChecked",HoldChecked},{"holdTested",holdTested},{"holdDisabled",holdDisabled},
        {"rearChecked",RearChecked},{"rearTested",rearTested},{"rearDisabled",rearDisabled},
        {"passiveGlass",passiveGlass},{"issues",issues},{"crowding",crowding},
        {"capture",capture},{"captured",captured},{"key",key},{"stage",stage},{"seat",VcsVehicle.Seat.ToString()},
        {"unchanged",unchanged},{"noShots",noShots},{"errors",errors},{"faults",faults},{"reason",reason}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        mode=Config.Bind("Probe","Mode",0,"1 Survey with Agentic captures. 2 Survey without captures.");
        ack=Config.Bind("Probe","Ack",0,"Last completed screenshot.");
        probes=new Harmony("leo.vcs.systems");
        foreach(var method in new[]{"Commands","ReadControls","ConsoleInput","CursorPoint"})
            probes.Patch(AccessTools.Method(V,method),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        probes.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        Application.logMessageReceived+=WatchLogs;
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=WatchLogs;
        if(profiler)profiler.SetActive(true);
        probes?.UnpatchSelf();
    }
    void WatchLogs(string text,string stack,LogType kind)
    {
        if(!running||kind==LogType.Warning||kind==LogType.Log)return;
        if(faults++==0&&reason.Length==0)reason=key+" "+stage+" "+text.Substring(0,Math.Min(125,text.Length));
    }
    void CleanCapture()
    {
        if(profiler)return;
        var ui=UnityEngine.Object.FindObjectOfType<DebugUI>();
        if(!ui)return;
        var graph=AccessTools.Field(typeof(DebugUI),"graphy")?.GetValue(ui) as GameObject;
        if(!graph||!graph.activeSelf)return;
        profiler=graph;
        profiler.SetActive(false);
    }
    // Reduce optional telemetry, without touching any native aircraft or store.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    // Scope simulated pointing and focus to the mod's input readers. No device,
    // OS cursor, turret actuator, seat decision or network data is manipulated.
    static IEnumerable<CodeInstruction> IsolatedInput(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var pos=AccessTools.PropertyGetter(typeof(Input),"mousePosition");
        var press=AccessTools.Method(typeof(Input),"GetMouseButtonDown");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(pos))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Pointer));
            else if(op.Calls(press))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Down));
            yield return op;
        }
    }
    static void Click(Vector3 p)
    {
        pixel=p;click=true;
        try{Call("ConsoleInput");}
        finally{click=false;pixel=new Vector3(-50,-50);}
    }
    static void Press(int action)
    {
        int index=Field<int[]>("keyRows")[action];
        Require(Available(action),"Disabled key for action "+action);
        var camera=VcsView.Camera;
        var cap=Parts[index];
        Require(VcsVehicle.ConsoleOpen&&Field<float>("transition")>.98f&&cap&&camera,"Unfocused console");
        Vector3 p=camera.WorldToScreenPoint(cap.position);
        Require(p.z>0&&p.x>=0&&p.x<Screen.width&&p.y>=0&&p.y<Screen.height,"Offscreen key "+index);
        int hit=(int)Call("HardwareIndex",p);
        Require(hit==action,"Cap "+index+" routed to "+hit+", expected "+action);
        Click(p);
        Require(Field<int>("cabPressed")==index,"Key did not actuate "+index);
    }

    void Catalog()
    {
        stage="Catalog";
        var definitions=Encyclopedia.i.vehicles;
        foreach(string raw in Stock.Split('\n').Skip(1))
        {
            if(string.IsNullOrWhiteSpace(raw))continue;
            var row=raw.TrimEnd('\r').Split('\t');
            key=row[0];
            var d=definitions.SingleOrDefault(x=>x&&x.jsonKey==key);
            Require(d&&d.unitPrefab,"Stock definition missing "+key);
            var p=d.unitPrefab.GetComponent<GroundVehicle>();
            bool mobile=p&&(bool)Get(p,"mobile");
            float top=p?p.GetTopSpeed():0;
            string family=Call("Series",d).ToString();
            catalog++;
            if(d.vehicleType.ToString()!=row[2]||d.unitName!=row[1])
                Logger.LogWarning("Stock description differs from baseline for "+key+" "+row[1]+" "+row[2]);
            if(!mobile||top<=0)
            {
                skipped++;
                Require(row[4]=="-","Selected photo variant has become immobile "+key);
                continue;
            }
            Require(family==row[3],"Wrong family for "+key+": "+family+" vs "+row[3]);
            candidates.Add(new Sample{Definition=d,Family=family,Shots=row[4]});
        }
        Logger.LogInfo($"SYSTEMS catalogue {catalog} mobile={candidates.Count} fixed={skipped} extra={definitions.Count-catalog}");
    }
    IEnumerator Pause(float seconds,int minFrames=2)
    {
        float until=Time.unscaledTime+seconds;
        while(minFrames-->0||Time.unscaledTime<until)yield return null;
    }
    IEnumerator Until(Func<bool> test,string note,float limit=3)
    {
        float end=Time.unscaledTime+limit;
        while(!test())
        {
            Require(Time.unscaledTime<end,"Timeout "+note+" notice="+Vcs.Notice);
            yield return null;
        }
    }
    IEnumerator Capture(Sample sample,char code,string suffix)
    {
        if(modeId!=1||!sample.Wants(code))yield break;
        yield return Pause(.1f,3);
        capture=key+"-"+suffix;
        yield return Until(()=>ack.Value==captured+1,"screenshot "+capture,25);
        captured++;capture="";
    }
    static bool Lit(TextMeshProUGUI t)
    {
        if(!t||!t.isActiveAndEnabled||t.textInfo==null)return false;
        for(int i=0;i<t.textInfo.characterCount;i++)if(t.textInfo.characterInfo[i].isVisible)return true;
        return false;
    }
    static string[] ReadGlass(string field)
    {
        var glass=Field<RectTransform>(field);
        var face=Field<Transform>("face");
        Require(glass&&glass.gameObject.activeInHierarchy&&glass.parent==face,"Missing "+field);
        var panel=glass.GetComponent<Canvas>();
        Require(panel&&panel.renderMode==RenderMode.WorldSpace&&panel.isActiveAndEnabled&&
            panel.worldCamera==VcsView.Camera,"Wrong canvas or event camera "+field);
        var eye=VcsView.Camera;
        var shade=glass.GetComponent<CanvasGroup>();
        Require(shade&&shade.alpha>.02f&&!shade.blocksRaycasts,"Hidden or input-blocking canvas "+field);
        Require(Quaternion.Angle(Quaternion.identity,glass.localRotation)<.1f&&
            Mathf.Abs(glass.localPosition.z+.01615f)<.0001f,"Glass seating "+field+" "+glass.localPosition);
        Require(Mathf.Abs(glass.sizeDelta.x*glass.localScale.x-.410f)<.0001f&&
            Mathf.Abs(glass.sizeDelta.y*glass.localScale.y-.214f)<.0001f,"Panel size "+field+" "+glass.sizeDelta);
        var center=eye.WorldToViewportPoint(glass.position);
        Require((eye.cullingMask&(1<<glass.gameObject.layer))!=0&&center.z>eye.nearClipPlane&&
            center.x>0&&center.x<1&&center.y>0&&center.y<1,"Display outside viewport "+field+" "+center);
        var labels=glass.GetComponentsInChildren<TextMeshProUGUI>(false).Where(Lit).Select(t=>t.text).ToArray();
        Require(labels.Length>=5,"No rendered labels on "+field+" count="+labels.Length);
        return labels;
    }
    void InspectSeat(Sample sample)
    {
        Require(VcsVehicle.Direct&&VcsVehicle.Local==hull&&!VcsVehicle.Pending&&VcsVehicle.Seat==VehicleSeat.Driver,"Wrong local seat");
        var l=Lease;
        Require((Player)Get(l,"Player")==pilot&&(bool)Get(l,"Helm")&&!(bool)Get(l,"Weapons")&&
            VcsVehicle.Driving(hull),"Driver authority mismatch");
        Require(Get(l,"Operated")==null&&Registry("armed").Count==0&&Registry("reserved").Count==0,
            "Driver reserved weapons");
        var deck=Field<GameObject>("desk");
        var face=Field<Transform>("face");
        var shell=Field<Mesh>("shellMesh");
        Require(Field<bool>("inside")&&Field<bool>("seatVisible")&&deck&&deck.activeInHierarchy&&face&&
            face.parent==deck.transform&&shell&&shell.vertexCount>100&&
            face.GetComponent<MeshFilter>().sharedMesh==shell&&face.GetComponent<MeshRenderer>().sharedMaterial,
            "Missing physical cockpit");
        Require(Parts.Length==18&&Parts.All(t=>t&&t.gameObject.activeInHierarchy),"Cab controls incomplete");
        var hardware=Parts[0].parent.GetComponent<SkinnedMeshRenderer>();
        Require(hardware&&hardware.sharedMesh&&hardware.sharedMesh.vertexCount>100&&hardware.bones.Length==18,
            "Switch rig missing");
        var wheel=Field<Transform>("wheel");
        Require(wheel&&wheel.GetComponent<MeshFilter>().sharedMesh,"Driver yoke missing");
        var profile=Field<object>("systems");
        Require(Get(profile,"Series")?.ToString()==sample.Family,"Cockpit built with wrong family");
        var panel=Field<RectTransform>("workGlass");
        Require(panel==Field<RectTransform>("instruments"),"Multiple world-space glass planes");
        ReadGlass("instruments");
        var text=panel.GetComponentsInChildren<TextMeshProUGUI>(false).Where(Lit).ToArray();
        var badge=text.FirstOrDefault(t=>t.text.StartsWith("#")&&t.text.Contains(VcsVehicle.Title(VehicleSeat.Driver)));
        var speed=text.FirstOrDefault(t=>VehicleSeat.Driver==VehicleSeat.Driver?t.fontSizeMax>=80:
            t.text.EndsWith(" KM/H")&&float.TryParse(t.text.Split(' ')[0],out _));
        Require(badge&&!badge.isTextTruncated&&speed&&!speed.isTextTruncated&&
            float.TryParse(speed.text.Split(' ')[0],out _),"Unreadable station or speed");
        Logger.LogInfo($"SYSTEMS driver {key} {sample.Family} dashboard={shell.vertexCount} keys={hardware.sharedMesh.vertexCount} "+
            $"badge={badge.text} seats={Get(profile,"Seats")} speed={speed.text} monitor={Field<object>("monitor")!=null}");
    }
    void ReleaseSeat()
    {
        VcsVehicle.Release();
        Require(!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen&&!VcsVehicle.Driving(hull)&&
            Parts.All(t=>!t)&&!Field<GameObject>("desk")&&!Field<RectTransform>("workGlass")&&
            !Field<RectTransform>("instruments")&&Field<object>("monitor")==null&&!Field<bool>("inside")&&!Systems&&!Operator&&
            Registry("armed").Count==0&&Registry("reserved").Count==0&&Registry("drivers").Count==0&&
            ((IList)Field<object>("active")).Count==0,"Stale lease or cab after release");
        Require(hull.Networkowner==original&&parked&&pilot.Aircraft==plane,"Release changed pilot or ownership");
        released++;
    }
    // The IMGUI overlay is not used for these pages. Inspect only active text on
    // the in-world canvas. Bound each glyph by its advance and line metrics to
    // avoid mistaking transparent signed-distance-field padding for a collision.
    readonly struct Line
    {
        public readonly Rect Ink;
        public readonly string Text;
        public Line(TextMeshProUGUI label)
        {
            Text=label.text;
            var anchor=label.rectTransform.anchoredPosition;
            float left=float.MaxValue,top=left,right=float.MinValue,bottom=right;
            for(int i=0;i<label.textInfo.characterCount;i++)
            {
                var c=label.textInfo.characterInfo[i];
                if(!c.isVisible)continue;
                left=Mathf.Min(left,anchor.x+Mathf.Max(c.origin,c.bottomLeft.x));
                right=Mathf.Max(right,anchor.x+Mathf.Min(c.xAdvance,c.topRight.x));
                top=Mathf.Min(top,-anchor.y-Mathf.Min(c.ascender,c.topRight.y));
                bottom=Mathf.Max(bottom,-anchor.y-Mathf.Max(c.descender,c.bottomLeft.y));
            }
            Ink=Rect.MinMaxRect(left,top,right,bottom);
        }
    }
    void Issue(string problem)
    {
        issues++;
        Logger.LogWarning($"SYSTEMS issue {key} {stage} {problem}");
    }
    void Crowded(string problem)
    {
        // Keep soft font-boundary warnings separate from hard failures. They
        // need a real screenshot to adjudicate thin strokes and whitespace.
        crowding++;
        Logger.LogWarning($"SYSTEMS inspect {key} {stage} {problem}");
    }
    static string Legend(IReadOnlyList<Line> lines,int action)
    {
        var zone=Field<Rect[]>("switches")[action];
        return string.Join("/",lines.Where(l=>zone.Contains(l.Ink.center)).OrderBy(l=>l.Ink.y).Select(l=>l.Text));
    }
    static bool IsContent(Line row)=>row.Ink.center.x>122&&row.Ink.center.x<697&&row.Ink.center.y>36&&row.Ink.center.y<392;
    static List<Line> Lines(RectTransform glass)=>glass.GetComponentsInChildren<TextMeshProUGUI>(false)
        .Where(Lit).Select(t=>new Line(t)).ToList();
    void MissionLabels(string page,string[] caps,string[] data)
    {
        void Rows(params string[] labels)
        {
            foreach(string label in labels)
                if(string.IsNullOrEmpty(label)||!data.Contains(label))Issue(page+" missing field ["+label+"]");
        }
        if(page=="PICKUP")
        {
            Rows("TROOP BAY","REAR ACCESS","CALL SIGN","STRENGTH","BEARING","REQUEST");
            if(caps[6]!="MANIFEST/RETURN"||caps[7]!="NEXT/SQUAD"||!caps[9].StartsWith("BOARD/"))
                Issue("missing pickup legends");
            return;
        }
        if(page=="MANIFEST")
        {
            Rows("MANIFEST","SQUAD","DISMOUNT","TRAVEL LOCK","REAR ACCESS");
            bool loaded=Get(SystemsProfile,"Section") is Squad team&&team;
            if((loaded?!caps[6].StartsWith("EXIT MODE/"):caps[6]!="PICKUP/SQUADS")||!caps[7].StartsWith("RAMP/")||
                !caps[9].StartsWith("DEPLOY/"))Issue("missing rear access legends");
            return;
        }
        if(page=="STORES")
        {
            int count=Mounts.Length,slot=Roster;
            Require(slot>=0&&slot<count,"Invalid store preview position "+slot);
            if(caps[6]!="SELECT/GUNNER"||caps[7]!=(count>1?"STORE/BROWSE":"STORE/FIXED"))
                Issue("incorrect driver inventory controls");
            Rows("ARMAMENT     /     "+count.ToString("00")+" STATIONS","STATION   "+(slot+1),
                "INVENTORY   /   VIEW ONLY");
            int first=slot/5*5;
            for(int i=first;i<Math.Min(count,first+5);i++)
            {
                string text=(string)Call("Fit",Get(Mounts.GetValue(i),"Label"),18);
                Rows((i+1).ToString("00")+"    "+text);
                if(i==slot)Rows(text);
            }
            return;
        }
        if(page=="SERVICE")
        {
            string kind=(string)Get(SystemsProfile,"Service");
            string rig=kind=="SUPPLY STOCK"?"MUNITIONS":kind=="FUEL SERVICE"?"REFUEL":"ENGINEER";
            Rows(rig+"   /   TASKS",kind=="SUPPLY STOCK"?"SUPPLY STOCK":"EQUIPMENT",
                "SERVICE RADIUS","SELECTED","DRIVER","DESTINATION","DISPATCH");
            if(!caps[6].StartsWith("RANGE/")||caps[7]!="NEXT/REQUEST"||!caps[9].StartsWith("DISPATCH/"))
                Issue("incorrect service controls");
            if((uint)Get(SystemsProfile,"SelectedId")==0&&Available(8))
                Issue("dispatch enabled without a selected service request");
            return;
        }
        Rows("CONTACT","RANGE   /   BEARING","RELATIVE ALTITUDE");
        if(!caps[6].StartsWith("RANGE/")||caps[7]!=(page=="TRACKS"?"NEXT/TRACK":"NEXT/CONTACT"))
            Issue("incorrect contact controls on "+page);
        switch(page)
        {
            case "TRACKS":
                Rows("AIR CONTACTS","RADAR","DATALINK","SOURCE");
                break;
            case "CONDITION":
                Rows("FRIENDLY UNITS","PARTS   /   INTACT","ROLE",(string)Get(SystemsProfile,"Role"),
                    (bool)Get(SystemsProfile,"Strategic")?"PAYLOAD":"DESTINATION");
                if(data.Contains("SERVICE RADIUS")||data.Contains("AIR CONTACTS"))
                    Issue("stale service or air labels on condition page");
                break;
            default: Issue("unrecognized mission page "+page);break;
        }
    }
    string Audit(int tab,bool passive=true)
    {
        Require(Systems&&!Operator&&Tab==tab&&VcsVehicle.ConsoleOpen&&VcsVehicle.Seat==VehicleSeat.Driver&&
            Get(Lease,"Order")==null,"Wrong systems tab or control assignment");
        var glass=Field<RectTransform>("workGlass");
        Canvas.ForceUpdateCanvases();
        ReadGlass("workGlass");
        var lines=Lines(glass);
        foreach(var t in glass.GetComponentsInChildren<TextMeshProUGUI>(false))
        {
            if(!t.isActiveAndEnabled||string.IsNullOrWhiteSpace(t.text))continue;
            if(t.isTextTruncated||!Lit(t))Issue("missing or truncated field ["+t.text+"] in "+t.rectTransform.sizeDelta);
        }
        for(int i=0;i<lines.Count;i++)
        {
            var a=lines[i].Ink;
            string label=lines[i].Text;
            if(a.xMin< -1||a.xMax>821||a.yMin< -1||a.yMax>429)
                Issue($"label outside display [{label}] {a}");
            if(a.center.y>36&&a.center.y<392)
            {
                if(a.xMin<120&&a.xMax>124||a.xMin<695&&a.xMax>699)
                    Issue($"label crosses bezel divider [{label}] {a}");
            }
            for(int j=0;j<i;j++)
            {
                var b=lines[j].Ink;
                float dx=Mathf.Min(a.xMax,b.xMax)-Mathf.Max(a.xMin,b.xMin);
                float dy=Mathf.Min(a.yMax,b.yMax)-Mathf.Max(a.yMin,b.yMin);
                if(dx<3||dy<.35f*Mathf.Min(a.height,b.height))continue;
                Crowded($"possible overlap {dx:0.#}x{dy:0.#} [{label}] {a} [{lines[j].Text}] {b}");
            }
        }
        var caps=new string[12];
        int[] rows=Field<int[]>("keyRows");
        for(int i=0;i<12;i++)
        {
            caps[rows[i]]=Legend(lines,i);
            if(string.IsNullOrWhiteSpace(caps[rows[i]]))Issue("missing bezel legend at action "+i);
        }
        if(caps[0]!="HULL/OVERVIEW"||caps[1]!="MOBILITY/DRIVE"||
            !caps[8].StartsWith("RETURN"))Issue("unexpected systems legends "+string.Join("|",caps));
        if(tab==1)
        {
            string speed=Limit==0?"OFF":Field<int[]>("limits")[Limit]+" KM/H";
            if(caps[6]!="LIMIT/"+speed||caps[7]!=(hull.GetHoldOrderedByPlayer()?"RESUME":"HOLD")+"/AI ORDERS"||
                caps[9]!="REAR CAM/"+(Rear?"CLOSE":"VIEW"))Issue("stale mobility labels "+string.Join("|",caps));
        }
        var data=lines.Where(IsContent).Select(l=>l.Text).ToArray();
        if(!Rear&&data.Length<3)Issue("mostly empty central display");
        var pages=Pages;
        int index=PageIndex;
        Require(pages!=null&&pages.Length>0&&index>=0&&index<pages.Length,"Invalid selected mission page");
        var detail=pages[index];
        string following=pages[(index+1)%pages.Length];
        if(Detail!=detail||Following!=following)Issue("wrong current or following mission page");
        var title=tab==0?"SYSTEMS":tab==1?"MOBILITY":detail;
        if(!lines.Any(l=>l.Ink.center.y<36&&l.Text.StartsWith(title+"   /   ",StringComparison.Ordinal)))
            Issue("page header missing or stale, expected "+title);
        string third=tab==2&&pages.Length>1?"NEXT PAGE/"+following:"MISSION/"+detail;
        if(caps[2]!=third)Issue("expected L3 "+third+", found "+caps[2]);
        if(tab==0&&(!data.Contains("PLATFORM")||!data.Contains(Get(Field<object>("systems"),"Name") as string)))
            Issue("platform ID missing or stale");
        if(tab==1&&(!data.Contains("AI ORDERS")||!data.Contains("MANUAL LIMIT")||!data.Contains(Limit==0?"OFF":Field<int[]>("limits")[Limit]+" KM/H")))
            Issue("mobility telemetry or manual limit missing");
        if(tab==2)MissionLabels(detail,caps,data);
        string contents=string.Join("|",data);
        Logger.LogInfo($"SYSTEMS page {key} {stage} rows={lines.Count} caps={string.Join("|",caps)} data={contents}");
        if(passive)PassiveGlass(glass);
        return contents;
    }
    void PassiveGlass(RectTransform glass)
    {
        var lease=Lease;
        int tab=Tab,index=PageIndex,roster=Roster,range=Field<int>("rangeStep");
        bool rear=Rear,hold=hull.GetHoldOrderedByPlayer();
        byte limit=Limit;
        var intent=Intent;
        var before=Field<int>("cabPressed");
        void Check(Vector2 uv)
        {
            var local=new Vector3(uv.x-410,214-uv.y,0);
            var p=VcsView.Camera.WorldToScreenPoint(glass.TransformPoint(local));
            Require(p.z>0&&p.x>0&&p.x<Screen.width&&p.y>0&&p.y<Screen.height&&
                (int)Call("HardwareIndex",p)==-1,"Glass projects onto a control "+uv);
            Click(p);
            Require(lease==Lease&&Systems&&VcsVehicle.ConsoleOpen&&!VcsVehicle.Pending&&
                Tab==tab&&PageIndex==index&&Roster==roster&&Field<int>("rangeStep")==range&&
                Rear==rear&&Limit==limit&&hold==hull.GetHoldOrderedByPlayer()&&
                intent.Flags==Intent.Flags&&intent.Weapon==Intent.Weapon&&Field<int>("cabPressed")==before,
                "Passive glass click changed controls at "+uv);
        }
        foreach(var zone in Field<Rect[]>("switches"))Check(zone.center);
        Check(new Vector2(410,214));
        if(tab==2&&index>0)secondaryGlass++;else passiveGlass++;
    }
    // Take the capability snapshot before opening L3. Iterating the display's
    // own page list alone would silently miss an omitted equipment category.
    string[] ExpectedPages()
    {
        var profile=SystemsProfile;
        var titles=new List<string>();
        if((int)Get(profile,"Seats")>0)titles.Add("MANIFEST");
        if(Mounts.Length>0)titles.Add("STORES");
        if(Get(profile,"Sensor") is Radar sensor&&sensor||
            Get(profile,"Director") is FireControl director&&director||
            (string)Get(profile,"Role")=="RADAR"||Get(Lease,"Desk").ToString()=="Air")titles.Add("TRACKS");
        if(Get(profile,"Service")!=null)titles.Add("SERVICE");
        if((int)Get(profile,"Seats")>0)titles.Add("PICKUP");
        titles.Add("CONDITION");
        return titles.ToArray();
    }
    IEnumerator BrowseTracks()
    {
        var before=Intent;
        var count=(Radar)Get(SystemsProfile,"Sensor")?3:2;
        for(int i=1;i<=count;i++)
        {
            Press(4); // physical L5
            yield return Pause(.09f,3);
            int layer=i%count;
            string expected=layer==1?"MISSILE":layer==2?"SENSOR":"AIR";
            var lines=Lines(Field<RectTransform>("workGlass"));
            Require((int)Get(SystemsProfile,"Layer")==layer&&Legend(lines,4)=="FILTER/"+expected&&
                lines.Any(l=>l.Text==expected+" CONTACTS"),"Track filter failed on "+expected);
            Require(Intent.Weapon==before.Weapon&&Intent.AutoGun==before.AutoGun&&Registry("armed").Count==0&&
                Get(Lease,"Order")==null,"Passive sensor filtering acquired weapons");
        }
    }
    IEnumerator BrowseStores()
    {
        int count=Mounts.Length,initial=Roster;
        var l=Lease;
        var selected=Get(l,"Selected");
        var before=Intent;
        Require(count>0&&initial==before.Weapon&&!Available(11)&&Available(6)==(count>1),
            "Driver store controls or initial preview incorrect");
        if(count==1)yield break;
        // A complete lap exercises every highlight, including a return to the
        // current store. A driver may preview a gun but cannot select it.
        for(int step=1;step<=count;step++)
        {
            int target=(initial+step)%count;
            stage="Browse "+(target+1)+"/"+count;
            Press(6); // R2
            yield return Pause(.07f,3);
            Require(Lease==l&&Tab==2&&Detail=="STORES"&&Roster==target&&!Available(11),
                "Preview failed to advance or a gunner control became available");
            Require(Intent.Weapon==before.Weapon&&Intent.AutoGun==before.AutoGun&&
                ReferenceEquals(Get(l,"Selected"),selected)&&!(bool)Get(l,"Weapons")&&Get(l,"Operated")==null&&
                Registry("armed").Count==0&&Registry("reserved").Count==0,"Browsing selected a live weapon");
            Audit(2,false);
            storeSteps++;
        }
        storesBrowsed++;
    }
    IEnumerator Missions(Sample sample,string overviewText,string mobilityText)
    {
        var pages=ExpectedPages();
        int weapon=Intent.Weapon;
        var selected=Get(Lease,"Selected");
        Require(Pages!=null&&pages.SequenceEqual(Pages),
            "Wrong equipment pages, expected "+string.Join("|",pages)+", got "+string.Join("|",Pages??Array.Empty<string>()));
        for(int index=0;index<pages.Length;index++)
        {
            var title=pages[index];
            stage="Mission "+title;
            Press(2); // L3 enters Mission, then cycles installed equipment
            yield return Pause(.09f,3);
            Require(Tab==2&&PageIndex==index&&Detail==title&&Following==pages[(index+1)%pages.Length],
                "Incorrect L3 cycle at "+title);
            var payload=Audit(2);
            if(overviewText==mobilityText||mobilityText==payload||payload==overviewText)
                Issue("Two tabs show identical content");
            if(index==0)
            {
                mission++;
                yield return Capture(sample,'P',"Mission");
            }
            switch(title)
            {
                case "MANIFEST": manifests++;break;
                case "PICKUP": pickups++;break;
                case "STORES": stores++;yield return BrowseStores();break;
                case "TRACKS": tracks++;yield return BrowseTracks();break;
                case "SERVICE": service++;break;
                case "CONDITION": condition++;break;
            }
            missionPages++;
        }
        // A single-page vehicle should remain on CONDITION, even when L3
        // is pressed again. A multi-page vehicle should wrap to its first fit.
        stage="Mission wrap";
        Press(2);
        yield return Pause(.07f,3);
        Require(Tab==2&&PageIndex==0&&Detail==pages[0],"L3 failed to wrap");
        Audit(2,false);
        cycles++;
        if((int)Get(SystemsProfile,"Seats")==0)
        {
            stage="Condition shortcut";
            Press(0); // L1, no troop ramp on this chassis
            yield return Pause(.07f,3);
            Require(Tab==0&&PageIndex==0&&Legend(Lines(Field<RectTransform>("workGlass")),6)=="STATUS/CONDITION",
                "Missing R2 condition shortcut");
            Press(6);
            yield return Pause(.07f,3);
            Require(Tab==2&&PageIndex==pages.Length-1&&Detail=="CONDITION","R2 did not show condition");
            Audit(2,false);
            conditionShortcuts++;
        }
        Require(Intent.Weapon==weapon&&ReferenceEquals(Get(Lease,"Selected"),selected)&&
            Get(Lease,"Order")==null,"Mission pages changed station selection");
    }
    IEnumerator Seat(Sample sample)
    {
        stage="Take driver";
        VcsVehicle.Take(hull,VehicleSeat.Driver);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Driver&&VcsView.Camera,"driver");
        yield return Pause(.16f,4);
        InspectSeat(sample);
        drivers++;
        stage="Console";
        Call("ToggleConsole",true);
        yield return Until(()=>VcsVehicle.ConsoleOpen&&Field<float>("transition")>.995f,"physical console");
        yield return Pause(.05f);
        Require(!Systems&&!Operator&&DriverPage&&!Rear&&Limit==0,"Wrong initial page or inherited controls");
        ReadGlass("workGlass");
        byte weapon=Intent.Weapon;
        stage="Overview";
        Press(5); // R3, from the Drive page
        yield return Pause(.09f,3);
        string first=Audit(0);overview++;
        yield return Capture(sample,'O',"Overview");

        stage="Mobility";
        Press(1); // L2
        yield return Pause(.09f,3);
        string drive=Audit(1);mobility++;
        yield return Capture(sample,'M',"Mobility");
        yield return Missions(sample,first,drive);

        // Exercise the equipment after photographing the three default pages
        // so the transient confirmation message never obscures a normal hint.
        stage="Limit";
        Press(1);
        yield return Pause(.055f);
        Require(Tab==1&&PageIndex==0&&Limit==0&&Field<int[]>("limits").SequenceEqual(new[]{0,10,25,40}),
            "Stale mission page or wrong limiter presets");
        for(int i=1;i<=4;i++)
        {
            Press(11); // R1
            Require(Limit==i%4,"Wrong limiter position "+Limit+" after "+i+" clicks");
            if(i==1)
            {
                yield return Pause(.09f,3);
                Audit(1,false);
            }
        }
        limiter++;
        stage="Hold";
        bool initial=hull.GetHoldOrderedByPlayer();
        if(Available(6))
        {
            Press(6); // R2
            Require(hull.GetHoldOrderedByPlayer()!=initial,"AI hold unchanged");
            yield return Pause(.09f,3);
            Audit(1,false);
            Press(6);
            Require(hull.GetHoldOrderedByPlayer()==initial,"AI hold did not restore");
            holdTested++;
        }
        else
        {
            Require(!hull.UnitCommand||(bool)Call("Handling",hull),"Hold disabled despite native command authority");
            holdDisabled++;
        }
        stage="Rear";
        Require(!Rear,"Stale rear selection");
        if(Available(8))
        {
            Press(8); // R4, switch to video on Mobility
            yield return Pause(.14f,4);
            Require(Rear&&Tab==1,"R4 did not select rear camera");
            var glass=Field<RectTransform>("workGlass");
            var image=Field<UnityEngine.UI.RawImage>("reverseImage");
            // The camera is intentionally disabled between frames. The live
            // flag is set only by its endCameraRendering callback.
            yield return Until(()=>Field<bool>("reverseLive")&&image&&image.isActiveAndEnabled,
                "first completed rear frame",2);
            var lens=Field<Camera>("reverseCamera");
            var rt=Field<RenderTexture>("reverseTexture");
            Require(image.transform.parent==glass&&image.uvRect.width<0&&image.texture==rt&&
                rt&&rt.IsCreated()&&rt.width>1&&rt.height>1&&lens&&lens.targetTexture==rt&&
                Vector3.Dot(lens.transform.forward,hull.transform.forward)<-.85f,"Rear video routing or orientation");
            yield return Pause(.065f,3);
            Audit(1,false);
            yield return Capture(sample,'R',"Rear");
            Press(8);
            Require(!Rear&&Tab==1,"R4 did not deselect rear camera");
            yield return Pause(.055f);
            Require(!Field<bool>("reverseLive")&&(!image||!image.isActiveAndEnabled)&&
                (!lens||!lens.enabled),"Rear image bled into mobility page");
            rearTested++;
        }
        else
        {
            Require(!sample.Wants('R'),"Expected rear camera for photo");
            rearDisabled++;
        }
        stage="Return";
        Press(0); // L1
        yield return Pause(.065f,3);
        Require(Systems&&Tab==0&&!Rear&&Limit==0&&Intent.Weapon==weapon&&Get(Lease,"Order")==null,
            "Overview did not return or changed weapons");
        ReadGlass("workGlass");
        Press(5); // R3
        yield return Pause(.065f,3);
        Require(!Systems&&!Operator&&DriverPage&&!Rear&&Intent.Weapon==weapon&&
            ReadGlass("workGlass").Any(line=>line.StartsWith("DRIVE   /   ")),"R3 did not restore driver display");
        Press(10); // R6
        yield return Until(()=>!VcsVehicle.ConsoleOpen&&Field<float>("transition")<.005f,"exit display");
        yield return Pause(.05f);
        ReadGlass("instruments");
        stage="Release";
        ReleaseSeat();
        Require(!Rear&&Tab==0&&!Field<Camera>("reverseCamera")&&!Field<RenderTexture>("reverseTexture"),
            "Stale systems tab or reverse video at handback");
        yield return Pause(.04f);
    }
    IEnumerator Survey()
    {
        Catalog();
        foreach(var sample in candidates)
        {
            var d=sample.Definition;
            key=d.jsonKey;
            stage="Spawn";
            Require(Clean&&parked,"Apron not cleared");
            hull=Spawner.i.SpawnVehicle(d.unitPrefab,new GlobalPosition(27914f,139f,-19320f),
                Quaternion.Euler(0,90,0),Vector3.zero,pilot.HQ,"Systems_"+key,1f,true,null);
            Require(hull,"Native vehicle spawn failed");
            original=hull.Networkowner;
            hulls++;
            yield return Pause(.32f,5);
            yield return Until(()=>hull&&hull.IsServer&&hull.NetId!=0&&hull.HQ.Value==pilot.HQ&&
                hull.rb&&hull.rb.linearVelocity.sqrMagnitude<=4&&VcsVehicle.Eligible(hull),"parked eligible "+key,6);
            Require(hull.definition==d&&hull.GetHoldPosition(),"Native vehicle setup mismatch");
            yield return Seat(sample);
            stage="Handback";
            yield return Pause(.12f,4);
            Require(hull&&hull.Networkowner==original&&VcsVehicle.Eligible(hull)&&!VcsVehicle.Driving(hull)&&
                parked&&pilot.Aircraft==plane,"AI handback failed");
            Logger.LogInfo($"SYSTEMS release {key} {sample.Family} pass releases={released} frames={frames} elapsed={Time.unscaledTime-began:0.0}s");
            stage="Despawn";
            Spawner.i.ServerObjectManager.Destroy(hull.gameObject);
            yield return Until(()=>!hull,"native despawn");
            hull=null;original=null;removed++;
            yield return Pause(.04f);
        }
        stage="Verify";
        yield return Pause(.5f);
        Require(Clean&&parked&&unchanged&&noShots&&pilot.Aircraft==plane,"Final crew state");
    }
    void Finish()
    {
        done=true;running=false;
        if(profiler){profiler.SetActive(true);profiler=null;}
        Logger.LogInfo($"SYSTEMS complete={Complete} catalog={catalog} fixed={skipped} drivers={drivers} released={released} removed={removed} "+
            $"overview={overview} mobility={mobility} mission={mission} issues={issues} crowding={crowding} passiveGlass={passiveGlass} "+
            $"cycles={cycles} missionPages={missionPages} secondaryGlass={secondaryGlass} manifests={manifests} pickups={pickups} stores={stores} "+
            $"tracks={tracks} service={service} condition={condition} conditionShortcuts={conditionShortcuts} "+
            $"storesBrowsed={storesBrowsed} storeSteps={storeSteps} "+
            $"limiter={limiter} holdTested={holdTested} holdDisabled={holdDisabled} rearTested={rearTested} rearDisabled={rearDisabled} "+
            $"captured={captured} faults={faults} errors={errors} unchanged={unchanged} noShots={noShots} "+
            $"elapsed={Time.unscaledTime-began:0.0}s reason={reason}");
    }
    void LateUpdate()
    {
        if(mode==null||done||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            parked=GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&
                player.Aircraft&&!player.Aircraft.disabled&&!player.Aircraft.HasEjected()&&
                player.Aircraft.IsLanded()&&player.Aircraft.rb&&player.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
            if(!ready)
            {
                if(!parked||!NetworkManagerNuclearOption.i.Server.Active||!Encyclopedia.i||Encyclopedia.i.vehicles.Count<49)
                {settled=0;return;}
                if(settled==0)settled=Time.unscaledTime;
                if(Time.unscaledTime-settled<2)return;
                pilot=player;plane=player.Aircraft;ready=true;
            }
            if(!running)
            {
                if(mode.Value==0)return;
                modeId=mode.Value;
                Require(modeId==1||modeId==2,"Unsupported mode");
                if(modeId==1)CleanCapture();
                began=Time.unscaledTime;running=true;
                tasks.Push(Survey());
            }
            frames++;
            Require(parked&&pilot==player&&player.Aircraft==plane,"Lost parked aircraft");
            if(hull&&stage!="Despawn")unchanged&=hull.Networkowner==original;
            if(VcsVehicle.Active)
            {
                Require(hull&&VcsVehicle.Local==hull,"Another vehicle acquired");
                noShots&=VcsVehicle.ShotCount==0&&!Intent.Fire&&!(bool)Get(Lease,"Pulling");
            }
            Require(unchanged&&noShots,"Unexpected ownership or fire");
            while(tasks.Count!=0)
            {
                var job=tasks.Peek();
                if(!job.MoveNext()){tasks.Pop();continue;}
                if(job.Current is IEnumerator sub){tasks.Push(sub);continue;}
                return;
            }
            Finish();
        }
        catch(Exception ex)
        {
            errors++;running=false;
            reason=key+" "+stage+" "+ex.GetBaseException().Message;
            Logger.LogError(reason+"\n"+ex);
            if(hull&&VcsVehicle.Local==hull)VcsVehicle.Release();
            if(hull&&hull.IsServer)Spawner.i.ServerObjectManager.Destroy(hull.gameObject);
            Finish();
        }
    }
}
