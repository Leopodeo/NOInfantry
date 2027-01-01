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
[BepInPlugin("leo.vcs.fleet","Private fleet workstation survey","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed partial class VcsPeerTest:BaseUnityPlugin
{
    // Build.ps1 embeds Stock.tsv and generates the framework screenshot steps from it.
    const string Stock=@"__STOCK__";
    // The optional Seats scenario never opens the console. Keep these keys
    // independent of the full Fleet survey's existing shot sequence.
    static readonly string[] SeatKeys={"HLT-MART","Truck2-MLRS","SPAAG1","SPAAG2","RadarSAM1","Linebreaker_SAM","AFV8_SAM","Truck2-LADS","MBT1"};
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
    ConfigEntry<int> mode,ack,density;
    Harmony probes;
    GameObject profiler;
    bool ready,parked,running,done,unchanged=true,noShots=true;
    int catalog,skipped,drivers,commanders,gunners,armedHulls,released,systems,operatorPages,hulls,removed;
    int errors,faults,captured,working,frames,modeId;
    float settled,began;
    string key="",stage="Parking",capture="",reason="";
    static Vector3 pixel=new Vector3(-50,-50);
    static bool click;
    static Vector3 Pointer()=>pixel;
    static bool Down(int key)=>key==0&&click;
    bool Clean=>!hull&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen;
    int Seats=>drivers+commanders+gunners;
    bool Complete=>modeId==17?done&&verified==2&&removed==2&&errors==0&&faults==0&&Clean&&parked&&unchanged&&noShots:(modeId==19||modeId==18||modeId==16||modeId==11||modeId==12||modeId==13||modeId==14)?done&&verified==1&&removed==1&&released==1&&errors==0&&faults==0&&Clean&&parked&&unchanged&&noShots:modeId==9?done&&verified==4&&removed==1&&released==1&&errors==0&&faults==0&&Clean&&parked&&unchanged&&noShots:(modeId==10||modeId==15)?done&&verified==2&&released==1&&Clean&&errors==0&&faults==0&&parked&&unchanged&&noShots:modeId>=7?
        done&&hulls==(modeId==7?AirKeys.Length:44)&&removed==hulls&&released>=hulls&&verified==hulls&&errors==0&&faults==0&&Clean&&parked&&unchanged&&noShots:modeId==6?done&&hulls==44&&removed==hulls&&Clean&&errors==0&&faults==0&&parked&&unchanged&&noShots:modeId==5?
        done&&hulls==2&&removed==2&&released==2&&captured==3&&errors==0&&faults==0&&Clean&&parked&&unchanged&&noShots:
        modeId==4?
        done&&hulls==LensKeys.Length&&removed==hulls&&gunners==hulls&&released==hulls&&
        handoffs==2&&controls==3&&channels==hulls&&observed==hulls&&errors==0&&faults==0&&Clean&&parked&&unchanged&&noShots:
        modeId==3?
        done&&catalog==49&&skipped==5&&candidates.Count==44&&hulls==SeatKeys.Length&&
        removed==hulls&&released==hulls&&captured==hulls+1&&Seats==hulls&&commanders>0&&
        commanders==armedHulls&&gunners==0&&errors==0&&faults==0&&Clean&&parked&&unchanged&&noShots:
        done&&catalog==49&&skipped==5&&candidates.Count==44&&
        drivers==candidates.Count&&hulls==drivers&&removed==hulls&&commanders==armedHulls&&gunners==armedHulls&&
        systems==Seats&&working==Seats&&released==Seats&&errors==0&&faults==0;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"verified",verified},{"handoffs",handoffs},{"controls",controls},{"channels",channels},{"observed",observed},
        {"fired",fired},{"hullAngle",hullAngle},{"drift",drift},{"travel",travel},{"ready",ready},{"parked",parked},{"done",done},{"complete",Complete},{"clean",Clean},
        {"catalog",catalog},{"mobile",candidates.Count},{"skipped",skipped},{"hulls",hulls},{"removed",removed},
        {"drivers",drivers},{"commanders",commanders},{"gunners",gunners},{"systems",systems},
        {"armed",armedHulls},{"released",released},{"operatorPages",operatorPages},{"working",working},
        {"capture",capture},{"captured",captured},{"key",key},{"stage",stage},{"seat",VcsVehicle.Seat.ToString()},
        {"unchanged",unchanged},{"noShots",noShots},{"errors",errors},{"faults",faults},{"reason",reason}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        dynamics=Config.Bind("Probe","Dynamics",false,"IFV live fire on the private proving ground.");
        density=Config.Bind("Probe","Density",72,"Number of live vehicles for the frame cost probe.");
        mode=Config.Bind("Probe","Mode",0,"1 Survey with Agentic captures. 2 Survey without captures. 3 Wide seated views. 4 Lens and controls. 5 Map pan. 6 Geometry. 7 Tracks and ripple. 8 Vehicle camera check. 9 Frame budget. 10 Skyguard. 11 Surface tracks. 12 Laser workstation. 13 Virtual crew controller. 14 Vanished tracks and trigger safety. 15 Overwatch. 16 Gunner takeover and handoff. 17 Sensor clearance. 18 Live cabin video. 19 MBT aircraft locks.");
        ack=Config.Bind("Probe","Ack",0,"Last completed screenshot.");
        probes=new Harmony("leo.vcs.fleet");
        probes.Patch(AccessTools.Method(V,"RefreshWorkingPage"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(PageStart)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(PageEnd)));
        probes.Patch(AccessTools.DeclaredMethod(typeof(VehicleGlassInk),"OnPopulateMesh",new[]{typeof(UnityEngine.UI.VertexHelper)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(InkEnd)));
        foreach(var method in new[]{"CycleControl","Commands","ReadControls","ConsoleInput","CursorPoint","OverlayCommands","HudPointer","PerspectiveInput","MapInput","CrewHotkeys","CrewTriggers"})
            probes.Patch(AccessTools.Method(V,method),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        foreach(var binding in new[]{
            AccessTools.Method(AccessTools.Inner(V,"CabMonitor"),"AcceptPointer"),
            AccessTools.Method(AccessTools.Inner(V,"CabMonitor"),"VideoInput"),
            AccessTools.PropertyGetter(V,"SeatDrag"),AccessTools.PropertyGetter(V,"RouteModifier"),
            AccessTools.PropertyGetter(V,"PointModifier"),
            AccessTools.Method(typeof(CrewNightVision),"Sync"),AccessTools.PropertyGetter(typeof(VcsView),"Blocked")})
            probes.Patch(binding,transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        probes.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        probes.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),
            typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(SurveyMissile)));
        probes.Patch(AccessTools.Method(V,"OperatorClick"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(RecordMapPress)));
        Application.logMessageReceived+=WatchLogs;
    }
    static int builds,pageCalls;
    static long pageTicks;
    static void InkEnd(){builds++;}
    static void PageStart(out long __state)=>__state=System.Diagnostics.Stopwatch.GetTimestamp();
    static void PageEnd(long __state)
    {
        pageTicks+=System.Diagnostics.Stopwatch.GetTimestamp()-__state;
        pageCalls++;
    }
    IEnumerator MeasurePage(string label)
    {
        pageCalls=builds=0;pageTicks=0;
        int first=Time.frameCount;
        yield return Pause(3f,100);
        int n=Math.Max(1,Time.frameCount-first);
        Logger.LogInfo($"PAGE_COST {key} {label} frames={n} calls={pageCalls} rebuilds={builds} usPerFrame={pageTicks*1e6/System.Diagnostics.Stopwatch.Frequency/n:F2}");
    }
    void OnDestroy()
    {
        DropController();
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
        var motion=AccessTools.Method(typeof(Input),"GetAxisRaw");
        var pos=AccessTools.PropertyGetter(typeof(Input),"mousePosition");
        var press=AccessTools.Method(typeof(Input),"GetMouseButtonDown");
        var mouse=AccessTools.Method(typeof(Input),"GetMouseButton");
        var scrollGetter=AccessTools.PropertyGetter(typeof(Input),"mouseScrollDelta");
        var held=AccessTools.Method(V,"Held");
        var edge=AccessTools.Method(V,"Down");
        var rawHeld=AccessTools.Method(typeof(Input),"GetKey",new[]{typeof(KeyCode)});
        var rawEdge=AccessTools.Method(typeof(Input),"GetKeyDown",new[]{typeof(KeyCode)});
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(motion))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Motion));
            else if(op.Calls(pos))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Pointer));
            else if(op.Calls(press))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Down));
            else if(op.Calls(mouse))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Button));
            else if(op.Calls(scrollGetter))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Wheel));
            else if(op.Calls(held)||op.Calls(rawHeld))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(KeyHeld));
            else if(op.Calls(edge)||op.Calls(rawEdge))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(KeyEdge));
            yield return op;
        }
    }
    static void Key(int index)
    {
        var camera=VcsView.Camera;
        var cap=Parts[index];
        Require(VcsVehicle.ConsoleOpen&&Field<float>("transition")>.98f&&cap&&camera,"Unfocused console");
        Vector3 p=camera.WorldToScreenPoint(cap.position);
        Require(p.z>0&&p.x>=0&&p.x<Screen.width&&p.y>=0&&p.y<Screen.height,"Offscreen key "+index);
        int hit=(int)Call("HardwareIndex",p);
        Require(hit>=0&&Field<int[]>("keyRows")[hit]==index,"Cap did not project to key "+index);
        pixel=p;click=true;
        try{Call("ConsoleInput");}
        finally{click=false;pixel=new Vector3(-50,-50);}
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
            int Count<T>() where T:Component=>d.unitPrefab.GetComponentsInChildren<T>(true).Length;
            Logger.LogInfo($"CATALOG {key} | {d.unitName} | {d.vehicleType} | {family} | mobile={mobile} max={top:0.##} "+
                $"LWH={d.length:0.##}/{d.width:0.##}/{d.height:0.##} mass={d.mass} armor={d.armorTier} people={d.manpower} "+
                $"value={d.value} capture={d.captureCapacity} sling={d.CanSlingLoad} turrets={Count<Turret>()} "+
                $"guns={Count<Gun>()} launchers={Count<MissileLauncher>()} lasers={Count<Laser>()} radar={Count<Radar>()} director={Count<FireControl>()} "+
                $"repair={Count<Repairer>()} refuel={Count<Refueler>()} rearm={Count<Rearmer>()}");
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
        Logger.LogInfo($"FLEET catalogue {catalog} mobile={candidates.Count} fixed={skipped} extra={definitions.Count-catalog} "+
            $"beamAdapter={AccessTools.Method(V,"LaserStation")!=null}");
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
        if(modeId<7&&modeId!=5&&modeId!=3&&modeId!=4&&(modeId!=1||!sample.Wants(code)))yield break;
        yield return Pause(.1f,3);
        capture=key+"-"+suffix;
        yield return Until(()=>ack.Value==captured+1,"screenshot "+capture,25);
        captured++;capture="";
    }
    static bool Lit(TextMeshProUGUI t)=>t&&t.isActiveAndEnabled&&t.textInfo!=null&&
        t.textInfo.characterCount>0&&t.textInfo.characterInfo.Any(c=>c.isVisible);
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
    void InspectSeat(Sample sample,VehicleSeat role)
    {
        bool driver=role==VehicleSeat.Driver;
        Require(VcsVehicle.Direct&&VcsVehicle.Local==hull&&!VcsVehicle.Pending&&VcsVehicle.Seat==role,"Wrong local seat");
        var l=Lease;
        Require((Player)Get(l,"Player")==pilot&&(bool)Get(l,"Helm")== (role!=VehicleSeat.Gunner)&&
            (bool)Get(l,"Weapons")==!driver&&VcsVehicle.Driving(hull)==driver,"Authority mismatch");
        var choices=((Array)Get(l,"Mounts")).Cast<object>().ToArray();
        bool beam=choices.Any(m=>Get(m,"Weapon") is Laser);
        bool lads=key=="Truck2-LADS"&&AccessTools.Method(V,"LaserStation")!=null;
        Require(beam==lads&&(!lads||choices.Length==1),"Unexpected manual laser station on "+key);
        bool automatic=lads&&role==VehicleSeat.Commander;
        bool holding=!driver&&!automatic;
        Require(!automatic||Intent.AutoGun,"Point defence must stay automatic on commander entry");
        var mount=Get(l,"Operated");
        Require((mount!=null)==holding&&Registry("armed").Count==(holding?1:0)&&Registry("reserved").Count==(holding?1:0),
            "Native weapon reservation mismatch");
        if(mount!=null)
            Require(Registry("armed")[Get(mount,"Weapon")]==l&&Registry("reserved")[Get(mount,"Turret")]==l,
                "Gun belongs to another station");
        var deck=Field<GameObject>("desk");
        var face=Field<Transform>("face");
        var shell=Field<Mesh>("shellMesh");
        Require(Field<bool>("inside")&&Field<bool>("seatVisible")&&deck&&deck.activeInHierarchy&&face&&
            face.parent==deck.transform&&shell&&shell.vertexCount>100&&
            face.GetComponent<MeshFilter>().sharedMesh==shell&&face.GetComponent<MeshRenderer>().sharedMaterial,
            "Missing physical cockpit");
        Require(Parts.Length==30&&Parts.All(t=>t&&t.gameObject.activeInHierarchy),"Cab controls incomplete");
        var hardware=Parts[0].parent.GetComponent<SkinnedMeshRenderer>();
        Require(hardware&&hardware.sharedMesh&&hardware.sharedMesh.vertexCount>100&&hardware.bones.Length==30,
            "Switch rig missing");
        var wheel=Field<Transform>("wheel");
        Require(driver?wheel&&wheel.GetComponent<MeshFilter>().sharedMesh:!wheel,"Yoke does not match seat");
        var video=Field<object>("monitor");
        Require(driver?video==null:video!=null,"Auxiliary video does not match seat");
        if(!driver)
        {
            var upper=(RectTransform)Get(video,"screen");
            var canvas=(Canvas)Get(video,"canvas");
            var keys=(Transform[])Get(video,"keys");
            var feed=(Camera)Get(video,"eye");
            int frames=(int)AccessTools.Property(video.GetType(),"Frames").GetValue(video);
            Require(upper&&upper.gameObject.activeInHierarchy&&canvas.worldCamera==VcsView.Camera&&
                canvas.renderMode==RenderMode.WorldSpace&&keys.Length==6&&keys.All(k=>k&&k.gameObject.activeInHierarchy),
                "Upper display or controls absent");
            Require((int)Get(video,"source")==0,"Cabin did not start on the bore channel");
            Require(feed&&feed.targetTexture&&feed.targetTexture.IsCreated()&&frames>0&&(bool)Get(video,"live"),
                "No rendered image on the operator screen");
        }
        var profile=Field<object>("systems");
        Require(Get(profile,"Series")?.ToString()==sample.Family,"Cockpit built with wrong family");
        var panel=Field<RectTransform>("workGlass");
        Require(panel==Field<RectTransform>("instruments"),"Multiple world-space glass planes");
        ReadGlass("instruments");
        var text=panel.GetComponentsInChildren<TextMeshProUGUI>(false).Where(Lit).ToArray();
        var badge=text.FirstOrDefault(t=>t.text==VcsVehicle.Title(role));
        var speed=text.FirstOrDefault(t=>role==VehicleSeat.Driver?t.fontSizeMax>=80:
            t.text.EndsWith(" KM/H")&&float.TryParse(t.text.Split(' ')[0],out _));
        Require(badge&&!badge.isTextTruncated&&speed&&!speed.isTextTruncated&&
            float.TryParse(speed.text.Split(' ')[0],out _),"Unreadable station or speed");
        var mounts=choices.Select(m=>Get(m,"Label")?.ToString()).ToArray();
        Logger.LogInfo($"FLEET {key} {role} {sample.Family} dashboard={shell.vertexCount} keys={hardware.sharedMesh.vertexCount} "+
            $"badge={badge.text} desk={Get(l,"Desk")} seats={Get(profile,"Seats")} mounts={string.Join("|",mounts)} "+
            $"speed={speed.text} helm={Get(l,"Helm")} weapons={Get(l,"Weapons")} beam={beam} auto={Intent.AutoGun} owner={original}");
        string[] menu=(string[])Get(profile,"Pages");
        Require(menu!=null&&menu.Contains("PLATOON")&&menu.Contains("CONDITION"),"Incomplete station menu");
        Logger.LogInfo($"CATALOG {key} {role} seats={Get(profile,"Seats")} pages={string.Join("|",menu)} mounts={string.Join("|",mounts)}");
    }
    void InspectStore(VehicleSeat role,int index)
    {
        var video=Field<object>("monitor");
        var name=(TextMeshProUGUI)Get(video,"storeName");
        var chip=(TextMeshProUGUI)Get(video,"slotBadge");
        var stock=(TextMeshProUGUI)Get(video,"stock");
        var options=(Array)Get(Lease,"Mounts");
        var beam=Get(options.GetValue(index),"Weapon") is Laser;
        var expected=(index+1)+" / "+options.Length;
        var label=(string)Call("Armament",Lease);
        var amount=(string)Call("StoreState");
        Require(Get(video,"feedSeat")==Lease&&Lit(name)&&Lit(chip)&&Lit(stock)&&
            name.text==label&&label!="UNARMED"&&!string.IsNullOrWhiteSpace(label)&&
            chip.text==expected&&(beam?!string.IsNullOrWhiteSpace(stock.text)&&!stock.text.Contains("/"):stock.text==amount)&&
            !name.isTextTruncated&&!chip.isTextTruncated&&!stock.isTextTruncated,
            "Unreadable store "+key+" "+role+" expected "+expected+" "+label+" "+amount+
            " rendered "+chip.text+" "+name.text+" "+stock.text);
        Logger.LogInfo($"WPN_CHECK {key} {role} {index+1}/{options.Length} {name.text} | {stock.text}");
    }

    IEnumerator CycleStores(int mounts)
    {
        if(mounts<2)yield break;
        // Real next-weapon input through the test's isolated input reader.
        // Return to the original mount before examining the console pages.
        bool old=synthetic;
        synthetic=true;
        try
        {
            int original=Intent.Weapon;
            for(int i=1;i<=mounts;i++)
            {
                int next=(i+original)%mounts;
                yield return Pulse(KeyCode.RightBracket);
                yield return Until(()=>Intent.Weapon==next&&Get(Lease,"Selected")==((Array)Get(Lease,"Mounts")).GetValue(next),
                    "cycle to store "+(next+1),1.5f);
                yield return Pause(.14f,3);
                if(next!=original)InspectStore(VehicleSeat.Gunner,next);
            }
        }
        finally{synthetic=old;}
    }

    void ReleaseSeat()
    {
        var l=Lease;
        var mount=Get(l,"Operated");
        var turret=Get(mount,"Turret") as Turret;
        var weapon=Get(mount,"Weapon") as Weapon;
        // A detector may update a reserved turret between entry and F9.
        // Snapshot the actual native target before release, independently of
        // the VCS target and of the value subsequently assigned to enabled.
        var detector=turret?turret.GetTarget():null;
        bool activeTask=detector&&!detector.disabled&&detector.gameObject.activeInHierarchy;
        VcsVehicle.Release();
        Require(!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen&&!VcsVehicle.Driving(hull)&&
            Parts.All(t=>!t)&&!Field<GameObject>("desk")&&!Field<RectTransform>("workGlass")&&
            !Field<RectTransform>("instruments")&&Field<object>("monitor")==null&&!Field<bool>("inside")&&!Systems&&!Operator&&
            Registry("armed").Count==0&&Registry("reserved").Count==0&&Registry("drivers").Count==0&&
            ((IList)Field<object>("active")).Count==0,"Stale lease or cab after release");
        if(mount!=null)
        {
            // Turret.SetStowed changes the enabled bit when a truck deploys.
            // Check the state expected for the current deployment, including
            // guns that started folded and now need to return to AI unfolded.
            Require(turret&&weapon,"Mount lost on handback");
            bool before=(bool)Get(l,"BeforeTurret"),folded=(bool)Get(l,"WasStowed"),stowed=(bool)Get(turret,"stowed");
            bool expected=folded==stowed?before:!stowed;
            if(activeTask&&!stowed)
            {
                Require(turret.GetTarget()==detector,"Release replaced the AI detector's current target");
                expected=true;
            }
            Logger.LogInfo($"HANDOVER {key} enabled={before}->{turret.enabled} stowed={folded}->{stowed} safety={Get(l,"BeforeSafety")}->{weapon.Safety} nativeTarget={(activeTask?detector.persistentID.Id:0)}");
            Require(turret.enabled==expected&&weapon.Safety==(bool)Get(l,"BeforeSafety"),
                "Native turret deployment or weapon safety not restored");
        }
        Require(hull.Networkowner==original&&parked&&pilot.Aircraft==plane,"Release changed pilot or ownership");
        released++;
    }
    IEnumerator Seat(Sample sample,VehicleSeat role)
    {
        bool driver=role==VehicleSeat.Driver;
        stage="Take "+role;
        VcsVehicle.Take(hull,role);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==role&&VcsView.Camera,"seat "+role);
        yield return Pause(.16f,4);
        InspectSeat(sample,role);
        int mounts=((Array)Get(Lease,"Mounts")).Length;
        if(!driver)
        {
            InspectStore(role,Intent.Weapon);
            if(role==VehicleSeat.Gunner)yield return CycleStores(mounts);
        }
        if(driver){drivers++;if(mounts!=0)armedHulls++;}
        else if(role==VehicleSeat.Commander)commanders++;
        else gunners++;
        if(driver)yield return Capture(sample,'D',"Driver");
        if(role==VehicleSeat.Commander)yield return Capture(sample,'C',"Commander");
        stage="Console "+role;
        Call("ToggleConsole",true);
        yield return Until(()=>VcsVehicle.ConsoleOpen&&Field<float>("transition")>.995f,"physical console");
        yield return Pause(.05f);
        Require(!Systems&&!Operator&&DriverPage==driver,"Wrong initial page");
        ReadGlass("workGlass");working++;
        stage="Systems "+role;
        byte weapon=Intent.Weapon;
        Key(8); // physical R3 from Drive or Nav, never a click on the screen
        yield return Pause(.085f,3);
        Require(Systems&&!Operator&&Intent.Weapon==weapon&&Get(Lease,"Order")==null,"R3 did not open passive systems");
        var labels=ReadGlass("workGlass");
        Require(labels.Contains("PLATFORM")&&labels.Contains((string)Get(Field<object>("systems"),"Name")),
            "No visible PLATFORM row for "+key+" "+string.Join("|",labels.Take(24)));
        if(driver)yield return Capture(sample,'S',"Systems");
        Key(8);
        yield return Pause(.075f,3);
        Require(!Systems&&!Operator&&DriverPage==driver&&Intent.Weapon==weapon&&
            !ReadGlass("workGlass").Contains("PLATFORM"),"R3 did not restore previous display");
        systems++;
        stage="Mission "+role;
        bool specialist=!driver&&(bool)Call("FireDesk",Lease);
        if(specialist||driver)
        {
            Key(6); // R1 opens the linked mission page or navigation
            yield return Pause(.08f,3);
            Require(!Systems&&!DriverPage&&Operator==specialist,"Wrong mission page");
            ReadGlass("workGlass");
            if(specialist)operatorPages++;
        }
        if(role==VehicleSeat.Commander||driver&&mounts==0)
            yield return Capture(sample,'M',"Mission");
        if(specialist)Key(0);
        else if(driver)Key(6);
        yield return Pause(.055f);
        Require(!Systems&&!Operator&&DriverPage==driver&&Get(Lease,"Order")==null,"Mission page did not return");
        Key(11); // R6 physical return
        yield return Until(()=>!VcsVehicle.ConsoleOpen&&Field<float>("transition")<.005f,"exit display");
        yield return Pause(.05f);
        ReadGlass("instruments");
        stage="Release "+role;
        ReleaseSeat();
        yield return Pause(.04f);
    }
    IEnumerator WideSeat(Sample sample)
    {
        // Use the mod's actual station eligibility. A variant without a
        // usable weapon can be entered only from the driver position.
        bool armed=((Array)Call("WeaponsOn",hull)).Length!=0;
        var role=armed?VehicleSeat.Commander:VehicleSeat.Driver;
        stage="Wide "+role;
        VcsVehicle.Take(hull,role);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==role&&VcsView.Camera,"seat "+role);
        yield return Pause(.34f,6);
        if(armed)
        {
            yield return Until(()=>Field<object>("monitor")!=null&&
                (bool)Get(Field<object>("monitor"),"live"),"seated bore optic");
            commanders++;armedHulls++;
        }
        else
        {
            Logger.LogWarning("SEATS "+key+" has no commander station. Capturing the driver instead.");
            drivers++;
        }
        InspectSeat(sample,role);
        // Let the entry notification clear so the normal repeater and
        // control hints are visible without editing any HUD state.
        float until=Time.unscaledTime+4f;
        while(Time.unscaledTime<Vcs.Until&&Time.unscaledTime<until)yield return null;
        yield return Pause(.15f,3);
        var cam=VcsView.Camera;
        Require(cam&&!VcsVehicle.ConsoleOpen&&Field<float>("transition")<.005f&&
            Field<bool>("seatVisible")&&!Field<bool>("peeking")&&!Field<bool>("reaching"),
            "Expected normal seated view");
        Logger.LogInfo($"SEATS {key} {role} fov={cam.fieldOfView:0.0} viewport={cam.pixelWidth}x{cam.pixelHeight}");
        yield return Capture(sample,'C',"Seat");
        if(key=="RadarSAM1")
        {
            // Simulate Alt reach, then click the physical source key. The feed
            // and its camera pose are taken straight from the active station.
            var vid=Field<object>("monitor");
            for(int channel=1;channel<=2;channel++)
            {
                var cap=((Transform[])Get(vid,"keys"))[0];
                var p=VcsView.Camera.WorldToScreenPoint(cap.position);
                Require(p.z>0&&p.x>=0&&p.x<=Screen.width&&p.y>=0&&p.y<=Screen.height,"Hidden video key");
                Call("ToggleConsole",true);AccessTools.Field(V,"reaching").SetValue(null,true);
                pixel=p;click=true;
                try{Call("ConsoleInput");}
                finally{click=false;pixel=new Vector3(-50,-50);Call("ToggleConsole",false);}
                Require((int)Get(vid,"source")==channel,"Physical CAM key failed on channel "+channel);
                yield return Until(()=>(bool)Get(vid,"live"),channel==1?"seated front optic":"seated rear optic");
                yield return Pause(.14f,3);
            }
            yield return Pause(.25f,5);
            yield return Capture(sample,'C',"Rear");
        }
        stage="Release "+role;
        ReleaseSeat();
        yield return Pause(.04f);
    }
    IEnumerator Survey()
    {
        Catalog();
        IEnumerable<Sample> selected=candidates;
        if(modeId==17)selected=candidates.Where(x=>x.Definition.jsonKey=="RadarSAM1"||x.Definition.jsonKey=="Truck2-LADS");
        else if(modeId==14)selected=candidates.Where(x=>x.Definition.jsonKey=="Linebreaker_SAM");
        else if(modeId==13)selected=candidates.Where(x=>x.Definition.jsonKey=="SPAAG1");
        else if(modeId==12)selected=candidates.Where(x=>x.Definition.jsonKey=="Truck2-LADS");
        else if(modeId==9||modeId==11||modeId==16||modeId==18||modeId==19)selected=candidates.Where(x=>x.Definition.jsonKey=="MBT1");
        else if(modeId==7)selected=AirKeys.Select(k=>candidates.Single(x=>x.Definition.jsonKey==k));
        else if(modeId==5)selected=new[]{"MBT1","HLT-MART"}.Select(k=>candidates.Single(x=>x.Definition.jsonKey==k));
        else if(modeId==4)selected=LensKeys.Select(k=>candidates.Single(x=>x.Definition.jsonKey==k));
        else if(modeId==3)selected=SeatKeys.Select(k=>candidates.Single(x=>x.Definition.jsonKey==k));
        foreach(var sample in selected)
        {
            var d=sample.Definition;
            key=d.jsonKey;
            stage="Spawn";
            Require(Clean&&parked,"Apron not cleared");
            hull=Spawner.i.SpawnVehicle(d.unitPrefab,new GlobalPosition(27914f,139f,-19320f),
                Quaternion.Euler(0,90,0),Vector3.zero,pilot.HQ,"Fleet_"+key,1f,true,null);
            Require(hull,"Native vehicle spawn failed");
            original=hull.Networkowner;
            hulls++;
            yield return Pause(.32f,5);
            yield return Until(()=>hull&&hull.IsServer&&hull.NetId!=0&&hull.HQ.Value==pilot.HQ&&
                hull.rb&&hull.rb.linearVelocity.sqrMagnitude<=4&&VcsVehicle.Eligible(hull),"parked eligible "+key,6);
            Require(hull.definition==d&&hull.GetHoldPosition(),"Native vehicle setup mismatch");
            if(modeId==19)yield return AirLock();
            else if(modeId==14)yield return BrokenTracks(sample);
            else if(modeId==13)yield return PadSeat(sample);
            else if(modeId==11||modeId==16||modeId==18)yield return SurfaceRange(sample);
            else if(modeId==9)yield return Budget(sample);
            else if(modeId==8||modeId==17)yield return Cameras(sample);
            else if(modeId==7||modeId==12)yield return CrewViews(sample);
            else if(modeId==6)ProfileHull();
            else if(modeId==5)yield return MapViews(sample);
            else if(modeId==4)yield return LensViews(sample);
            else if(modeId==3)yield return WideSeat(sample);
            else
            {
                int before=armedHulls;
                yield return Seat(sample,VehicleSeat.Driver);
                if(armedHulls>before)
                {
                    yield return Seat(sample,VehicleSeat.Commander);
                    yield return Seat(sample,VehicleSeat.Gunner);
                }
                else Require(!sample.Wants('C'),"Expected a mounted commander");
            }
            stage="Handback";
            yield return Pause(.12f,4);
            Require(hull&&hull.Networkowner==original&&VcsVehicle.Eligible(hull)&&!VcsVehicle.Driving(hull)&&
                parked&&pilot.Aircraft==plane,"AI handback failed");
            Logger.LogInfo($"FLEET release {key} {sample.Family} pass releases={released} frames={frames} elapsed={Time.unscaledTime-began:0.0}s");
            if(modeId==13)
            {
                // BulletSim can use the firing Unit's transform throughout a flight.
                // Keep the original vehicle under AI while its final rounds expire.
                stage="Observe live handback";
                float until=Time.time+6.6f;
                while(Time.time<until)
                {
                    Require(hull&&hull.Networkowner==original&&!VcsVehicle.Active&&!VcsVehicle.Driving(hull)&&
                        parked&&pilot.Aircraft==plane&&faults==0,"SPAAG or live round lost during handback");
                    yield return null;
                }
                Logger.LogInfo("PAD live handback observed through projectile lifetime");
            }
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
        DropController();
        done=true;running=false;
        if(profiler){profiler.SetActive(true);profiler=null;}
        Logger.LogInfo($"FLEET complete={Complete} catalog={catalog} fixed={skipped} drivers={drivers} commanders={commanders} "+
            $"gunners={gunners} released={released} removed={removed} working={working} systems={systems} operator={operatorPages} "+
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
                Require(modeId>=1&&modeId<=19,"Unsupported mode");
                if(modeId!=2)CleanCapture();
                began=Time.unscaledTime;running=true;
                tasks.Push(modeId==15?Overwatch():modeId==10?Skyguard():Survey());
            }
            frames++;
            if(modeId==7||modeId==12||modeId==13||modeId==14||modeId==19)RefreshContacts();
            if(modeId==9||modeId==11||modeId==16||modeId==18)RefreshBudget();
            Require(parked&&pilot==player&&player.Aircraft==plane,"Lost parked aircraft");
            if(hull&&stage!="Despawn")unchanged&=hull.Networkowner==original;
            if(VcsVehicle.Active)
            {
                Require(hull&&VcsVehicle.Local==hull,"Another vehicle acquired");
                if(!liveWindow)noShots&=VcsVehicle.ShotCount==0&&!Intent.Fire&&!(bool)Get(Lease,"Pulling");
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

