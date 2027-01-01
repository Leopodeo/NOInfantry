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
using UnityEngine;

// A private, graphics-on test. Only input and the stationary range target's
// report are supplied. Seat, platoon, lock, visuals and firing are production.
[BepInPlugin("leo.vcs.fieldviews","Private vehicle HUD views","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static T Field<T>(string name)=>(T)AccessTools.Field(V,name).GetValue(null);
    static object Attr(object obj,string name)=>obj==null?null:AccessTools.Field(obj.GetType(),name).GetValue(obj);
    static object Seat=>Field<object>("mine");
    static Unit Lock=>Attr(Attr(Seat,"Order"),"Track") as Unit;
    static VehicleIntent Intent=>(VehicleIntent)Attr(Seat,"Input");
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException(why);}
    static bool simulated,aim,alt,trigger;
    static Vector2 look;
    static KeyCode pulse;
    static bool KeyEdge(KeyCode key)=>simulated?pulse==key:Input.GetKeyDown(key);
    static bool KeyHeld(KeyCode key)=>simulated?key==KeyCode.LeftAlt&&alt||key==KeyCode.Space&&trigger:Input.GetKey(key);
    static bool Button(int k)=>simulated?k==1&&aim:Input.GetMouseButton(k);
    static bool Click(int k)=>!simulated&&Input.GetMouseButtonDown(k);
    static Vector3 Position()=>simulated?new Vector3(-50,-50,0):Input.mousePosition;
    static Vector2 Wheel()=>simulated?Vector2.zero:Input.mouseScrollDelta;
    static float Motion(string input)=>simulated?input=="Mouse X"?look.x:input=="Mouse Y"?look.y:0:Input.GetAxisRaw(input);

    // Mirror Fleet's private input adapter, scoped to this add-on. The Alt
    // pointer sits clear of every key, without touching the actual cursor.
    static IEnumerable<CodeInstruction> InputAdapter(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var motion=AccessTools.Method(typeof(Input),"GetAxisRaw");
        var pos=AccessTools.PropertyGetter(typeof(Input),"mousePosition");
        var click=AccessTools.Method(typeof(Input),"GetMouseButtonDown");
        var mouse=AccessTools.Method(typeof(Input),"GetMouseButton");
        var wheel=AccessTools.PropertyGetter(typeof(Input),"mouseScrollDelta");
        var held=AccessTools.Method(V,"Held");
        var edge=AccessTools.Method(V,"Down");
        var rawHeld=AccessTools.Method(typeof(Input),"GetKey",new[]{typeof(KeyCode)});
        var rawEdge=AccessTools.Method(typeof(Input),"GetKeyDown",new[]{typeof(KeyCode)});
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(motion))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Motion));
            else if(op.Calls(pos))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Position));
            else if(op.Calls(click))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Click));
            else if(op.Calls(mouse))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Button));
            else if(op.Calls(wheel))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Wheel));
            else if(op.Calls(held)||op.Calls(rawHeld))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(KeyHeld));
            else if(op.Calls(edge)||op.Calls(rawEdge))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(KeyEdge));
            yield return op;
        }
    }

    // Measure the actual paint pass in reference units. The vehicle glass is
    // fixed even when the infantry layout, palette or inset preference changes.
    static int drawFrame,chartFrame,keyFrame,reticleFrame,instrumentFrame;
    static Rect chart;
    static float width,height;
    static bool painting,hasRange,hasReading,hasZero,hasReload,hasSpeed,hasWings,hasLockName,hasStore;
    static bool hasHeading,hasZoom,hasPitch,hasTitle,hasBand,hasHull,hasBar,hasHealth;
    static string zeroValue;
    static int divisions;
    static string contactName;
    static string storeTitle;
    static bool Near(float a,float b)=>Mathf.Abs(a-b)<.12f;
    static void DrawBegin(float __0,float __1)
    {
        width=__0;height=__1;painting=true;
        drawFrame=Time.frameCount;
        divisions=0;zeroValue=null;
        hasRange=hasReading=hasZero=hasReload=hasSpeed=hasWings=hasLockName=hasStore=false;
        hasHeading=hasZoom=hasPitch=hasTitle=hasBand=hasHull=hasBar=hasHealth=false;
    }
    static void Chart(Rect __0){chartFrame=Time.frameCount;chart=__0;}
    static void Keys(){keyFrame=Time.frameCount;}
    static void Crosshairs(){reticleFrame=Time.frameCount;}
    static void DrawEnd(){painting=false;instrumentFrame=Time.frameCount;}
    static void Hull(float __0,Rect __1)
    {
        hasHull=Near(__0,width)&&Near(__1.yMax,height*.951f-5);
    }
    static void Bar(float __0,float __1,float __2,float __3,Color __4)
    {
        if(!painting||__3!=3||!hasReload||__2<=0||__2>252)return;
        var c=(Color32)__4;
        if(c.r==255&&c.g==191&&c.b==67&&Near(__0,width-chart.x-252)&&Near(__1,chart.yMax-30))hasBar=true;
    }
    static void TextSeen(float __0,float __1,float __2,string __3,Color __4,int __5)
    {
        if(!painting||string.IsNullOrEmpty(__3))return;
        if(__3.EndsWith("KM/H",StringComparison.Ordinal))hasSpeed=true;
        if(__3=="RELOAD")hasReload=true;
        if(__3=="INTACT"||__3=="HULL OK"||__3.Contains(" LOST")||__3=="HULL  --")hasHealth=true;
        if(__3.StartsWith(VcsDeployment.ShapeName+"   ",StringComparison.Ordinal))hasWings=true;
        if(__3==contactName)hasLockName=true;
        if(storeTitle!=null&&__3==storeTitle)hasStore=true;
        if(reticleFrame!=drawFrame&&!VcsVehicle.OpticActive)return;
        float cx=width*.5f,cy=height*.5f,x=__0+__2*.5f,y=__1;
        float left=width*.025f+2,top=height*.044f+11;
        if(__3=="1x"&&__5==23&&Near(x,left+66)&&Near(y,cy+Mathf.Min(height*.16f,150)))hasZoom=true;
        if(__3=="EL"&&__5==16&&Near(x,width-left-95)&&Near(y,cy))hasPitch=true;
        var c=(Color32)__4;
        bool thermal=VcsVehicle.OpticThermal;
        if(c.g!=255||c.r!=(thermal?235:228)||c.b!=(thermal?212:194))return;
        if(__5==23&&__3.Length==3&&Near(x,cx)&&Near(y,top+4.5f))hasHeading=true;
        if(__5==21&&__3.StartsWith("GNR / ",StringComparison.Ordinal)&&Near(__0,width*.027f+24)&&Near(y,top))hasTitle=true;
        if(__5==20&&__3.StartsWith(thermal?"WHOT   1x":"DAY   1x",StringComparison.Ordinal)&&Near(y,top+28))hasBand=true;
        if(__5==16&&Near(y,cy-24)&&(__3=="2"||__3=="4"))
        {
            int mark=__3=="2"?2:4;
            if(Near(Mathf.Abs(x-cx),170f*mark/5.5f))divisions|=1<<((mark-2)+(x>cx?1:0));
        }
        if(Near(x,cx-237))
        {
            if(__5==16&&Near(y,cy-20)&&__3=="RANGE")hasRange=true;
            if(__5==22&&Near(y,cy+1))
            {
                float metres=Field<float>("lastRange");
                hasReading=__3==(metres>0?$"{metres:0} M":"-- M");
            }
        }
        if(Near(x,cx+237))
        {
            if(__5==16&&Near(y,cy-20)&&__3=="ZERO")hasZero=true;
            if(__5==22&&Near(y,cy+1))zeroValue=__3;
        }
    }
    readonly Stack<IEnumerator> tasks=new();
    ConfigEntry<int> run,ack;
    Harmony hooks;
    Player pilot,owner;
    Aircraft plane;
    GroundVehicle hull,wing,target;
    TrackingInfo picture;
    GameObject profiler;
    float began,settled,nextReport;
    int captured,errors,faults,oldStyle,oldTone,shown,hidden,locked,fired,cycles,zero;
    bool ready,running,done,restore,oldPlot,released,wingSeen,plotOption,altSeen,roundAllowed;
    bool retiring,retired,thermalSeen,chaseSeen;
    int fixedScope,oldGlass;
    static void Tone(int target)
    {
        for(int i=0;i<3&&VcsInterface.Tone!=target;i++)VcsInterface.CycleTone();
    }
    string capture="",stage="Parking",reason="";
    public Dictionary<string,object> AgenticState()=>new(){
        {"ready",ready},{"capture",capture},{"captured",captured},{"stage",stage},{"reason",reason},
        {"layout",VcsInterface.Index},{"shown",shown},{"hidden",hidden},{"section",wingSeen},
        {"alt",altSeen},{"option",plotOption},{"lock",locked},{"zero",zero},{"fired",fired},{"cycles",cycles},
        {"errors",errors},{"faults",faults},{"clean",released&&!VcsVehicle.Active&&!VcsVehicle.Pending},
        {"scope",fixedScope},{"thermal",thermalSeen},{"chase",chaseSeen},
        {"retired",retired},{"done",done},{"complete",done&&released&&retired&&errors==0&&faults==0&&captured==11&&fixedScope==6&&thermalSeen&&chaseSeen&&locked==1&&
            fired==1&&cycles==1&&wingSeen&&plotOption&&altSeen&&zero>0}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        run=Config.Bind("Probe","Run",0);
        ack=Config.Bind("Probe","Ack",0);
        hooks=new Harmony("leo.vcs.fieldviews");
        var adapter=new HarmonyMethod(typeof(VcsPeerTest),nameof(InputAdapter));
        foreach(var method in new[]{"CycleControl","Commands","ReadControls","ConsoleInput","CursorPoint",
            "OverlayCommands","HudPointer","PerspectiveInput","MapInput","CrewHotkeys","CrewTriggers"})
            hooks.Patch(AccessTools.Method(V,method),transpiler:adapter);
        foreach(var method in new[]{AccessTools.PropertyGetter(V,"SeatDrag"),AccessTools.PropertyGetter(V,"RouteModifier"),
            AccessTools.PropertyGetter(V,"PointModifier"),AccessTools.PropertyGetter(typeof(VcsView),"Blocked")})
            hooks.Patch(method,transpiler:adapter);
        void Watch(string method,string handler)=>hooks.Patch(AccessTools.Method(V,method),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),handler));
        Watch("DrawFieldHud",nameof(DrawBegin));
        Watch("FieldChart",nameof(Chart));
        Watch("SightMarks",nameof(Crosshairs));
        Watch("DrawKeys",nameof(Keys));
        Watch("TypeAt",nameof(TextSeen));
        Watch("OptHull",nameof(Hull));
        Watch("Tile",nameof(Bar));
        hooks.Patch(AccessTools.Method(V,"DrawFieldHud"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(DrawEnd)));
        Application.logMessageReceived+=WatchLogs;
    }
    void WatchLogs(string text,string stack,LogType kind)
    {
        if(!running||kind==LogType.Warning||kind==LogType.Log)return;
        if(++faults==1)reason=stage+"  "+text.Substring(0,Math.Min(120,text.Length));
    }
    void OnDestroy()
    {
        Application.logMessageReceived-=WatchLogs;
        Restore();
        hooks?.UnpatchSelf();
    }
    void Restore()
    {
        simulated=aim=alt=trigger=false;look=default;pulse=KeyCode.None;
        if(profiler){profiler.SetActive(true);profiler=null;}
        if(!restore)return;
        restore=false;
        VcsInterface.Select(1);
        if(VcsInterface.KeepPlot!=oldPlot)VcsInterface.TogglePlot();
        VcsInterface.Select(oldStyle);Tone(oldTone);
    }
    IEnumerator Pause(float seconds,int frames=2)
    {
        float until=Time.unscaledTime+seconds;
        while(frames-->0||Time.unscaledTime<until)yield return null;
    }
    IEnumerator Until(Func<bool> test,string note,float limit=7)
    {
        float end=Time.unscaledTime+limit;
        while(!test())
        {
            Check(Time.unscaledTime<end,"Timeout "+note+" / "+Vcs.Notice+" signal="+VcsVehicle.ReticleState);
            yield return null;
        }
    }
    IEnumerator Tap(KeyCode key)
    {
        pulse=key;yield return null;pulse=KeyCode.None;
        yield return Pause(.08f);
    }
    static bool PlotFits(bool optic,bool keys)
    {
        float side=optic?Mathf.Clamp(Mathf.Min(width*.148f,height*.247f),145,253):
            keys?Mathf.Min(310,height*.39f):Mathf.Clamp(Mathf.Min(height*.279f,width*.176f),166,244);
        return chartFrame==drawFrame&&Near(chart.width,side)&&Near(chart.height,side)&&
            Near(chart.x,optic?width*.027f+9:22)&&Near(chart.yMax,optic?height*.951f-5:height-22);
    }
    IEnumerator Frame(string name,int layout,bool optic,bool keys=false,bool reload=false)
    {
        stage=name;
        int previousTone=VcsInterface.Tone;
        VcsInterface.Select(layout);
        Check(VcsInterface.Tone==previousTone,"Layout changed palette");
        int tone=(oldTone+layout)%3;
        Tone(tone);
        if(!reload&&!keys)
            yield return Until(()=>Time.unscaledTime>Vcs.Until&&Time.unscaledTime>Field<float>("hintUntil"),
                "unobscured view",9);
        yield return Pause(.05f,3);
        bool chase=name=="Chase",thermal=name=="Thermal";
        Check(drawFrame>=Time.frameCount-2&&instrumentFrame==drawFrame&&hasSpeed&&hasHealth,"No fresh vehicle instrument pass");
        Check(plane==pilot.Aircraft&&VcsVehicle.Local==hull&&VcsVehicle.Seat==VehicleSeat.Gunner,"Wrong operator");
        Check(VcsInterface.Index==layout&&VcsInterface.Tone==tone,"Infantry settings changed");
        Check(VcsVehicle.OpticActive==optic&&VcsVehicle.TurretActive==(!optic&&!chase)&&
            VcsVehicle.ExteriorActive==chase,"Wrong vehicle view");
        Check(hasRange==optic&&hasReading==optic&&(reticleFrame==drawFrame)==optic,"Reticle or live range leaked between views");
        Check((keyFrame==drawFrame)==keys,"Unexpected virtual keys");
        if(chartFrame==drawFrame)shown++;else hidden++;
        float scale=VcsDismount.Scale;
        Check(Near(width,Screen.width/scale)&&Near(height,Screen.height/scale)&&PlotFits(optic,keys),
            $"Vehicle map moved or resized: {chart} reference={width}x{height}");
        Check(hasStore&&!hasWings,"The vehicle panel lost its store or picked up the infantry roster");
        if(layout==2&&!reload)
        {
            Check(wing&&VcsDeployment.WingNumber(wing)>0,"Wingman absent during Section check");
            wingSeen=true;
        }
        if(keys)altSeen=true;
        if(chase)chaseSeen=true;
        if(optic)
        {
            Check(hasHeading&&hasPitch&&hasZoom&&hasTitle&&hasBand&&hasHull&&divisions==15,
                $"Original optic missing: heading={hasHeading} EL={hasPitch} 1x={hasZoom} title={hasTitle} mode={hasBand} hull={hasHull} graduations={divisions}");
            Check(VcsVehicle.OpticThermal==thermal&&VcsOpticalGlass.Frames==oldGlass,"Wrong sensor or infantry glass active");
            Check(zero>0?hasZero&&zeroValue==zero+" M":!hasZero&&zeroValue==null,"Saved zero does not match the operator pulse");
            if(thermal)thermalSeen=true;
            fixedScope++;
        }
        else Check(!hasZero&&!hasTitle&&!hasHull,"Sight frame leaked into exterior HUD");
        if(name=="Lock"){Check(hasLockName&&Lock==target&&target,"Incorrect lock or contact label");locked++;}
        if(reload){Check(hasReload&&hasBar,"Bar missing during real reload");cycles++;}
        Check(!Intent.Fire&&VcsVehicle.ShotCount==(reload?1:fired),"Unexpected gun trigger");
        capture=name;
        Logger.LogInfo($"FIELD VIEWS {name} mode={layout} tone={tone} optic={optic} span={chart.width} divisions={divisions} targetName={hasLockName} reload={hasReload} bar={hasBar}");
        yield return Until(()=>ack.Value==captured+1,"screenshot "+capture,25);
        captured++;capture="";
    }
    IEnumerator AimAt(Vector3 direction)
    {
        var eye=VcsView.Camera.transform;
        var a=eye.eulerAngles;var b=Quaternion.LookRotation(direction).eulerAngles;
        float gain=.84f/Field<float>("currentPower");
        look=new Vector2(Mathf.DeltaAngle(a.y,b.y),Mathf.DeltaAngle(a.x,b.x)*(Vcs.LookInverted?1:-1))/(gain*Vcs.LookScale*4);
        for(int i=0;i<4;i++)yield return null;
        look=default;yield return Pause(.18f,4);
        Check(Vector3.Angle(eye.forward,direction)<.8f,"Aim missed the firing lane");
    }
    void PlaceTarget()
    {
        var opfor=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=pilot.HQ);
        var model=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="Truck2-M");
        var here=hull.transform.position+Vector3.up*1.65f;
        // Re-use Fleet's open-lane search, leaving every native clearance,
        // firing, rangefinder and target eligibility check intact.
        for(int n=0;n<128;n++)
        {
            float a=-.14f-.0225f*(n%16),r=1540f-145f*(n/16);
            var site=new GlobalPosition(27914f+r*Mathf.Cos(a),139f,-19320f+r*Mathf.Sin(a));
            if(!SquadCommandUI.TryMapGround(site,out var ground))continue;
            ground.y+=1.35f;
            if(!ShotPath.Segment(here,ground.ToLocalPosition()-Vector3.up*.44f,hull,null))continue;
            target=Spawner.i.SpawnVehicle(model.unitPrefab,ground,Quaternion.identity,Vector3.zero,opfor,"HUD range",1f,true,null);
            Check(target&&target.rb,"No range truck");
            target.rb.constraints=RigidbodyConstraints.FreezeAll;
            picture=new TrackingInfo(target);contactName=target.definition.unitName.ToUpperInvariant();
            return;
        }
        throw new Exception("No open range");
    }
    void Report()
    {
        if(!target||target.disabled||picture==null||Time.time<nextReport)return;
        nextReport=Time.time+.11f;
        picture.UpdateInfo(target.transform.position.ToGlobalPosition());
        picture.lastSpottedTime=Time.timeSinceLevelLoad;
        pilot.HQ.trackingDatabase[target.persistentID]=picture;
    }
    IEnumerator Survey()
    {
        stage="Spawn";
        simulated=true;
        var ui=UnityEngine.Object.FindFirstObjectByType<DebugUI>();
        if(ui&&AccessTools.Field(typeof(DebugUI),"graphy")?.GetValue(ui) is GameObject graph&&graph&&graph.activeSelf)
        {profiler=graph;profiler.SetActive(false);}
        oldStyle=VcsInterface.Index;oldTone=VcsInterface.Tone;oldGlass=VcsOpticalGlass.Frames;
        VcsInterface.Select(1);oldPlot=VcsInterface.KeepPlot;restore=true;
        if(oldPlot)VcsInterface.TogglePlot();
        VcsInterface.Select(0);
        var model=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="MBT1");
        hull=Spawner.i.SpawnVehicle(model.unitPrefab,new GlobalPosition(27914f,139f,-19320f),
            Quaternion.Euler(0,90,0),Vector3.zero,pilot.HQ,"HUD lead",1f,true,null);
        Check(hull,"Native vehicle spawn failed");
        owner=hull.Networkowner;
        yield return Pause(.42f,5);
        yield return Until(()=>hull&&hull.IsServer&&hull.NetId!=0&&hull.HQ.Value==pilot.HQ&&
            hull.rb&&hull.rb.linearVelocity.sqrMagnitude<=4&&VcsVehicle.Eligible(hull),"vehicle parked");
        VcsVehicle.Take(hull,VehicleSeat.Gunner);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Gunner&&VcsView.Camera,"vehicle occupied");
        yield return Pause(.72f,6);
        if(Intent.AutoGun)yield return Tap(KeyCode.G);
        Check(!Intent.AutoGun&&Intent.Weapon==0,"Manual gunner unavailable");
        storeTitle=(string)Attr(Attr(Seat,"Selected"),"Label");
        Check(!string.IsNullOrEmpty(storeTitle),"Selected gun has no name");
        yield return Tap(KeyCode.V);
        yield return Until(()=>VcsVehicle.TurretActive,"roof view");
        yield return Frame("Field-V",0,false);
        yield return Frame("Minimal-V",1,false);
        VcsInterface.TogglePlot();yield return Pause(.1f,4);
        Check(VcsInterface.KeepPlot&&PlotFits(false,false),"Enabling the infantry map altered the crew map");
        VcsInterface.TogglePlot();yield return Pause(.1f,4);
        Check(!VcsInterface.KeepPlot&&PlotFits(false,false),"Hiding the infantry map altered the crew map");plotOption=true;
        alt=true;
        yield return Until(()=>Field<bool>("overlayPointer"),"Alt reach");
        yield return Frame("Minimal-Alt",1,false,true);
        alt=false;
        yield return Until(()=>!Field<bool>("overlayPointer"),"Alt released");
        yield return Pause(.2f);
        Check(PlotFits(false,false)&&keyFrame!=drawFrame,"Controls left open on release");
        stage="Wingman";
        var support=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="Truck2-M");
        Check(SquadCommandUI.TryMapGround(new GlobalPosition(27874f,139f,-19284f),out var apron),"Wingman apron");
        apron.y+=1.2f;
        wing=Spawner.i.SpawnVehicle(support.unitPrefab,apron,Quaternion.Euler(0,90,0),Vector3.zero,pilot.HQ,"HUD wing",1f,true,null);
        yield return Until(()=>wing&&wing.IsServer&&wing.NetId!=0&&wing.persistentID.Id>0&&VcsVehicle.CanDirectGroup(wing,pilot,null),"AI wingman");
        var add=AccessTools.Method(typeof(VcsDeployment),"AddElement");
        Check((bool)add.Invoke(null,new object[]{wing.persistentID.Id,pilot,true}),"Local roster full");
        Check(VcsDeployment.PlatoonCommand(pilot,0,VcsDeployment.PlatoonForm),"Form up request rejected");
        yield return Until(()=>VcsDeployment.WingNumber(wing)>0&&!VcsDeployment.PlatoonPending,"confirmed AI wingman");
        yield return Frame("Section-V",2,false);
        stage="Optic";
        aim=true;yield return null;aim=false;yield return Pause(.44f,6);
        yield return Until(()=>VcsVehicle.OpticActive,"station optic");
        yield return Until(()=>Time.unscaledTime>Field<float>("hintUntil"),"optic hints finished",9);
        PlaceTarget();yield return Pause(.88f,6);
        var eye=VcsView.Camera.transform;
        yield return AimAt(target.transform.position-eye.position);
        yield return Frame("Section-Optic",2,true);
        stage="Laser";
        // Try the target, then progressively closer terrain on the same
        // bearing when the first sight ray passed over an exposed chassis.
        for(int i=0;i<5&&zero<=0;i++)
        {
            if(i>0)yield return AimAt(Quaternion.Euler(.5f+i*.55f,eye.eulerAngles.y,0)*Vector3.forward);
            yield return Tap(KeyCode.V);
            zero=(int)AccessTools.Method(V,"SavedZeroMetres").Invoke(null,new object[]{Seat});
        }
        Check(zero>0&&VcsVehicle.OpticActive,"V did not retain a zero");
        yield return AimAt(target.transform.position-eye.position);
        yield return Frame("Minimal-Optic",1,true);
        yield return Frame("Field-Optic",0,true);
        stage="E lock";
        yield return AimAt(target.transform.position-eye.position);
        var gaze=eye.forward;
        yield return Tap(KeyCode.E);
        yield return Until(()=>target&&Lock==target&&VcsVehicle.ReticleState==VehicleSignal.Ready,"locked and aligned",14);
        Check(Vector3.Angle(eye.forward,gaze)<.6f,"Lock slewed the camera");
        yield return Frame("Lock",0,true);
        stage="Controlled fire";
        roundAllowed=true;trigger=true;
        yield return Until(()=>VcsVehicle.ShotCount>0,"single gun shot",5);
        trigger=false;
        float shotTime=Time.time;
        yield return Until(()=>hasReload&&!Intent.Fire,"reload readout",3);
        yield return Frame("Reload",2,true,false,true);
        yield return Until(()=>Time.time-shotTime>6.8f&&!hasReload,"reload complete and round clear",24);
        fired=VcsVehicle.ShotCount;
        Check(fired==1&&hull.Networkowner==owner&&plane==pilot.Aircraft,"Shot count or ownership changed");
        stage="Thermal lens";
        int sensorBefore=VcsThermal.Frames;
        yield return Tap(KeyCode.N);
        yield return Until(()=>VcsVehicle.OpticThermal&&VcsThermal.Frames-sensorBefore>=4,"native thermal frames");
        yield return Frame("Thermal",0,true);
        yield return Tap(KeyCode.N);
        yield return Until(()=>!VcsVehicle.OpticThermal,"day restored");
        yield return Tap(KeyCode.C);
        yield return Until(()=>VcsVehicle.ExteriorActive,"chase");
        yield return Frame("Chase",1,false);
        stage="Release";
        if(VcsDeployment.Linked)VcsDeployment.EscortRequest(false);
        yield return Until(()=>!VcsDeployment.PlatoonPending&&!VcsDeployment.Linked,"wing handback");
        if(wing)VcsDeployment.RemoveElement(pilot,wing.persistentID.Id);
        VcsVehicle.Release();
        yield return Pause(.34f,5);
        Check(!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.Driving(hull)&&plane==pilot.Aircraft&&
            hull.Networkowner==owner,"Seat handback");
        released=true;
        stage="Range cleanup";
        yield return Teardown();
        Check(VcsInterface.Index==oldStyle&&VcsInterface.Tone==oldTone,"Display settings not restored");
        stage="Verified";
    }
    IEnumerator Teardown()
    {
        retiring=true;
        Restore();
        if(hull&&VcsVehicle.Local==hull)VcsVehicle.Release();
        picture=null;
        if(target&&pilot&&pilot.HQ)pilot.HQ.trackingDatabase.Remove(target.persistentID);
        // A surviving truck notifies tracking turrets in Unit.OnDestroy.
        // Mirage drops server authority immediately, but Unity defers that
        // callback. Keep the shooters networked until the truck is gone.
        Logger.LogInfo($"FIELD VIEWS cleanup liveTarget={target&&!target.disabled}");
        foreach(var u in new[]{target,wing,hull})
        {
            if(!u)continue;
            string label=u==target?"range truck":u==wing?"wing":"lead";
            if(u.IsServer)Spawner.i.ServerObjectManager.Destroy(u.gameObject);
            yield return Until(()=>!u,label+" despawn",3);
        }
        yield return Pause(.25f,3);
        retired=!target&&!wing&&!hull;
    }
    void LateUpdate()
    {
        if(run==null||done||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            bool parked=GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&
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
                if(run.Value!=1)return;
                began=Time.unscaledTime;running=true;tasks.Push(Survey());
            }
            if(errors==0)
            {
                Check(parked&&pilot==player&&player.Aircraft==plane,"Original aircraft lost");
                if(VcsVehicle.Active)
                {
                    Check(hull&&VcsVehicle.Local==hull&&hull.Networkowner==owner,"Other owner or station");
                    Check(roundAllowed?VcsVehicle.ShotCount<=1:VcsVehicle.ShotCount==0&&!Intent.Fire,"Uncommanded fire");
                }
                Report();
            }
            while(tasks.Count!=0)
            {
                var job=tasks.Peek();
                if(!job.MoveNext()){tasks.Pop();continue;}
                if(job.Current is IEnumerator sub){tasks.Push(sub);continue;}
                return;
            }
            running=false;done=true;
            Logger.LogInfo($"FIELD VIEWS captures={captured} wing={wingSeen} zero={zero} lock={locked} shot={fired} reload={cycles} handback={released} errors={errors} faults={faults} time={Time.unscaledTime-began:0.0}s");
        }
        catch(Exception ex)
        {
            errors++;
            reason=stage+" / "+ex.GetBaseException().Message;
            Logger.LogError(reason+"\n"+ex);
            if(!running||retiring||errors>1){done=true;running=false;return;}
            // An assertion failure still needs ordered cleanup under WatchLogs.
            Restore();
            tasks.Clear();
            tasks.Push(Teardown());
        }
    }
}
