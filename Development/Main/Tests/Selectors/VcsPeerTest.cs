using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

// Local -agentic fixture. Probe the projected controls through real console input.
[BepInPlugin("leo.vcs.selectors","Private physical controls probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type V=typeof(VcsVehicle);
    static object Call(string method,params object[] args)=>AccessTools.Method(V,method).Invoke(null,args);
    static T Field<T>(string field)=> (T)AccessTools.Field(V,field).GetValue(null);
    static object Lease=>Field<object>("mine");
    static object Get(object obj,string key)=>obj==null?null:AccessTools.Field(obj.GetType(),key).GetValue(obj);
    static object Video=>Field<object>("monitor");
    static int Frames=>Video==null?0:(int)AccessTools.Property(Video.GetType(),"Frames").GetValue(Video);
    int waitFrame;
    bool monitorReady,rear,bore,stopped,restarted;
    static Vector3 pixel;
    static bool click;
    static float scroll;
    static Vector2 Wheel()=>new Vector2(0,scroll);
    bool reached,changed,lit,driveThrough,turn,number,moving,planar,brightAgain;
    static bool Down(int key)=>key==0&&click;
    static Vector3 Pointer()=>pixel;
    ConfigEntry<int> step;
    Harmony probes;

    GroundVehicle hull;
    Player original;
    bool ready,parked,screen,unchanged=true,stable,inert,latched,gated,travel,yoke,closed,release,gunFree;
    int prev,errors,glassCount,reachCount;
    bool reachTest;
    string reason="";
    float began,settled,pressDepth;
    static VehicleIntent Intent=>(VehicleIntent)Get(Lease,"Input");
    static bool Brake=>(bool?)Get(Lease,"ParkBrake")==true;
    static bool Turret=>Lease!=null&&Intent.AutoGun;
    static bool Drive=>Lease!=null&&Intent.AutoDrive;
    static Transform[] Parts=>Field<Transform[]>("cabParts");
    static bool Position(int index,bool on)
    {
        if(!Parts[index])return false;
        return Quaternion.Angle(Parts[index].localRotation,Quaternion.Euler(0,on?-28:28,0))<1.5f;
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"monitorReady",monitorReady},{"rear",rear},{"bore",bore},{"stopped",stopped},{"restarted",restarted},{"frames",Frames},
        {"reachCount",reachCount},{"reachTest",reachTest},{"reached",reached},{"changed",changed},{"lit",lit},{"driveThrough",driveThrough},
        {"turn",turn},{"number",number},{"moving",moving},{"planar",planar},{"brightAgain",brightAgain},
        {"ready",ready},{"step",prev},{"parked",parked},{"seat",VcsVehicle.Seat.ToString()},
        {"screen",screen},{"stable",stable},{"inert",inert},{"glassCount",glassCount},
        {"brake",Brake},{"turret",Turret},{"aiDrive",Drive},{"latched",latched},{"gated",gated},
        {"travel",travel},{"yoke",yoke},{"closed",closed},{"release",release},{"gunFree",gunFree},
        {"unchanged",unchanged},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Local operator test input sequence.");
        probes=new Harmony("leo.vcs.selectors");
        foreach(var method in new[]{"Commands","ReadControls","ConsoleInput","CursorPoint"})
            probes.Patch(AccessTools.Method(V,method),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        var optics=AccessTools.Inner(V,"CabMonitor");
        if(optics!=null)probes.Patch(AccessTools.Method(optics,"AcceptPointer"),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        probes.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    // Only this non-published fixture temporarily folds away the native
    // profiling graphs. No F3 input or player preferences are changed.
    GameObject profiler;
    void CleanCapture()
    {
        if(profiler)return;
        var ui=UnityEngine.Object.FindObjectOfType<DebugUI>();
        if(!ui)return;
        var graph=AccessTools.Field(typeof(DebugUI),"graphy")?.GetValue(ui) as GameObject;
        if(!graph||!graph.activeSelf)return;
        profiler=graph;profiler.SetActive(false);
    }
    void OnDestroy(){if(profiler)profiler.SetActive(true);probes?.UnpatchSelf();}
    // Keep the framework's optional hardpoint description small. Does not
    // modify any game loadout, weapon, turret or command acknowledgement.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    static IEnumerable<CodeInstruction> IsolatedInput(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        var pos=AccessTools.PropertyGetter(typeof(Input),"mousePosition");
        var wheel=AccessTools.PropertyGetter(typeof(Input),"mouseScrollDelta");
        var press=AccessTools.Method(typeof(Input),"GetMouseButtonDown");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(wheel))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Wheel));
            else if(op.Calls(pos))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Pointer));
            else if(op.Calls(press))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Down));
            yield return op;
        }
    }
    static void Require(bool good,string message){if(!good)throw new Exception(message);}
    static Vector3 KeyPixel(int hardware)
    {
        var local=(Vector3)Call("CabPivot",hardware);
        if(hardware==12||hardware==13)local.z-=.020f;
        return VcsView.Camera.WorldToScreenPoint(Field<Transform>("face").TransformPoint(local));
    }
    static void Click(Vector3 p)
    {
        Require(VcsVehicle.ConsoleOpen&&(Field<bool>("reaching")||Field<float>("transition")>.97f),"Click attempted outside controls");
        pixel=p;click=true;
        try{Call("ConsoleInput");}
        finally{click=false;pixel=new Vector3(-50,-50);}
    }
    static void Key(int index)=>Click(KeyPixel(index));

    static void Switch(int index)
    {
        var p=VcsView.Camera.WorldToScreenPoint(Parts[index].TransformPoint(Vector3.back*.020f));
        Require(p.z>0&&p.x>=0&&p.x<Screen.width&&p.y>=0&&p.y<Screen.height,"Selector cap outside view");
        Click(p);
    }
    static void Adjust(int index,float delta=0)
    {
        var p=KeyPixel(index);
        Require(p.z>0&&p.x>=0&&p.x<Screen.width&&p.y>=0&&p.y<Screen.height,"Dial outside view");
        Require((int)Call("HardwareIndex",p)==(index==16?-4:-5),"Dial misses physical projection");
        if(delta==0){Click(p);return;}
        scroll=delta;pixel=p;
        try{Call("ConsoleInput");}
        finally{scroll=0;pixel=new Vector3(-50,-50);}
    }
    void VideoPress(int index)
    {
        Require(Video!=null&&Field<bool>("reaching")&&Field<float>("transition")<.005f,"Reach view unavailable");
        var key=((Transform[])Get(Video,"keys"))[index];
        var p=VcsView.Camera.WorldToScreenPoint(key.position);
        Require(p.z>0&&p.x>0&&p.x<Screen.width&&p.y>0&&p.y<Screen.height,"Hidden video cap "+index);
        Click(p);
        Require(!Intent.Fire&&VcsVehicle.ConsoleOpen,"Video input escaped console");
        waitFrame=Frames;
    }
    void CheckReach()
    {
        Require(Field<bool>("reaching")&&Field<float>("transition")<.005f,"Reach view zoomed unexpectedly");
        var rows=Field<int[]>("keyRows");
        var frame=Field<Transform>("face");
        var c=VcsView.Camera;
        var page=Field<RectTransform>("workGlass");
        Require(page.GetComponent<Canvas>().worldCamera==c,"Working page is not bound to the camera");
        for(int i=0;i<18;i++)
        {
            if(i==14||i==15)continue;
            var p=i==12||i==13?c.WorldToScreenPoint(Parts[i].TransformPoint(Vector3.back*.020f)):KeyPixel(i);
            Require(p.z>0&&p.x>0&&p.x<Screen.width&&p.y>0&&p.y<Screen.height,"Hidden hardware "+i);
            int want=i<12?Array.IndexOf(rows,i):i<14?10-i:12-i;
            Require((int)Call("HardwareIndex",p)==want,"Seated control ray misses "+i);
            reachCount++;
        }
        Key(8);Require(Field<bool>("systemsPage"),"R3 reach did not open Systems");
        Key(8);Require(!Field<bool>("systemsPage"),"R3 reach did not return");
        Key(6);Require(!Field<bool>("drivePage"),"R1 reach did not open Nav");
        float oldSpan=Field<float>("span");
        Key(7);Require(Field<float>("span")!=oldSpan,"R2 reach did not set scale");
        Key(7);Key(7);
        Require(Field<float>("span")==oldSpan,"R2 failed to restore map scale");
        var area=Field<Rect>("chart");
        foreach(float u in new float[]{.05f,.5f,.95f})foreach(float v in new float[]{.05f,.5f,.95f})
        {
            var point=area.position+Vector2.Scale(area.size,new Vector2(u,v));
            pixel=c.WorldToScreenPoint(page.TransformPoint(new Vector3(point.x-410,214-point.y,0)));
            var hit=(Vector2)Call("CursorPoint",(Rect)Call("Face"));
            Require((hit-point).magnitude<.8f,"Drifting map ray "+(hit-point));
        }
        pixel=Vector3.zero;
        Key(6);Require(Field<bool>("drivePage"),"R1 reach did not return to Drive");
        Require(!Intent.Fire&&VcsVehicle.ConsoleOpen,"Reaching interfered with weapon safety");
        reachTest=true;
    }
    void Glass()
    {
        var rect=(Rect)Call("Face");
        var current=VcsVehicle.Seat;
        var station=Lease;
        var prevInput=Intent;
        var prevBrake=Brake;
        bool drivePage=Field<bool>("drivePage");
        float span=Field<float>("span");
        void Check(float x,float y)
        {
            Click(new Vector3(rect.x+x/820*rect.width,Screen.height-rect.y-y/428*rect.height,0));
            Require(Lease==station&&VcsVehicle.Seat==current&&VcsVehicle.ConsoleOpen&&prevBrake==Brake&&
                Intent.Flags==prevInput.Flags&&Intent.Weapon==prevInput.Weapon&&Field<bool>("drivePage")==drivePage&&
                Mathf.Approximately(Field<float>("span"),span)&&Field<int>("cabPressed")==-1,
                "Glass activated a control at "+x+","+y);
            glassCount++;
        }
        // All 12 projected legends, bottom selector captions and telemetry.
        for(int i=0;i<6;i++){Check(59,54+64*i);Check(758,54+64*i);}
        Check(116,411);Check(704,411);Check(566,155);Check(567,348);
        inert=true;
    }
    void Action(int n)
    {
        switch(n)
        {
            case 1:
                VcsVehicle.Take(hull,VehicleSeat.Commander);
                Require(VcsVehicle.Local==hull&&VcsVehicle.Seat==VehicleSeat.Commander,"No commander grant");
                Call("ToggleConsole",true);break;
            case 2:case 12:case 16:inert=false;Glass();break;
            case 3:Switch(12);break;
            case 4:Switch(13);break;
            case 5:Key(11);break;
            case 6:case 11:case 15:Call("ToggleConsole",true);break;
            case 7:Switch(12);break;
            case 8:Switch(13);break;
            case 9:Key(3);break;
            case 10:Key(1);break;
            case 13:
                Switch(13);gated=!Turret;
                Switch(12);Require(Brake,"Driver cannot set parking brake");break;
            case 14:Switch(12);Require(!Brake,"Driver cannot release parking brake");Key(2);break;
            case 17:
                gated=false;Switch(12);Switch(13);
                gated=!Brake&&!Turret&&!VcsVehicle.Driving(hull);
                break;
            case 18:Key(10);break;
            case 21:
                Require((int)Get(Video,"source")==1,"Commander default camera");
                VideoPress(0);
                Require((int)Get(Video,"source")==2,"Rear camera missed");
                break;
            case 22:
                VideoPress(0);VideoPress(1);VideoPress(2);
                Require((int)Get(Video,"source")==0&&(int)Get(Video,"zoom")==1&&!(bool)Get(Video,"symbols"),"Wrong sight page, magnification or markings");
                break;
            case 23:
                VideoPress(3);
                Require(!(bool)Get(Video,"power"),"Power button missed");
                break;
            case 24:
                Require(Frames==waitFrame,"Unpowered video continues to render");
                VideoPress(3);VideoPress(1);VideoPress(1);VideoPress(2);VideoPress(0);
                Require((int)Get(Video,"source")==1&&(int)Get(Video,"zoom")==0&&(bool)Get(Video,"symbols")&&(bool)Get(Video,"power"),"Video restore missed");
                break;
            case 19:
                CheckReach();
                Adjust(16,-1);Adjust(17);
                changed=Field<int>("brightness")==5&&Field<int>("illumination")==5&&
                    Mathf.Abs(Field<RectTransform>("workGlass").GetComponent<CanvasGroup>().alpha-.91f)<.005f;
                break;
            case 20:
                Adjust(16,1);Adjust(17,-1);
                brightAgain=Field<int>("brightness")==6&&Field<int>("illumination")==4&&
                    Field<RectTransform>("instruments").GetComponent<CanvasGroup>().alpha>.99f;
                break;
        }
    }
    void LateUpdate()
    {
        if(step==null||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||errors!=0)return;
        try{Observe();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Observe()
    {
        parked=GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null&&
            player.Aircraft&&!player.Aircraft.disabled&&!player.Aircraft.HasEjected()&&
            player.Aircraft.IsLanded()&&player.Aircraft.rb&&player.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
        if(!ready)
        {
            if(!parked){reason="waiting for parked slot";return;}
            if(!hull)hull=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>v&&v.definition?.jsonKey=="MBT1"&&v.HQ.Value==player.HQ);
            if(!hull||!hull.IsServer||!VcsVehicle.Eligible(hull)){reason="waiting for friendly MBT";return;}
            if(settled==0)settled=Time.unscaledTime;
            if(Time.unscaledTime-settled<2)return;
            original=hull.Networkowner;ready=true;reason="";
            CleanCapture();
        }
        if(prev!=step.Value)
        {
            prev=step.Value;began=Time.unscaledTime;Action(prev);
            Logger.LogInfo("step "+prev+" "+VcsVehicle.Seat+" brake="+Brake+" turretAuto="+Turret+" glass="+glassCount);
        }
        unchanged&=hull&&hull.Networkowner==original;
        bool active=VcsVehicle.Active&&VcsVehicle.Local==hull;
        bool after=Time.unscaledTime-began>.4f;
        screen=active&&after&&VcsVehicle.ConsoleOpen&&VcsView.Camera&&Field<float>("transition")>.995f;
        stable=screen&&Position(12,Brake)&&Position(13,Turret);
        closed=active&&after&&!VcsVehicle.ConsoleOpen&&Field<float>("transition")<.005f;
        if(active&&VcsVehicle.Seat==VehicleSeat.Commander&&Video!=null)
        {
            bool online=VcsVehicle.ConsoleOpen&&Field<bool>("reaching")&&Field<float>("transition")<.005f&&
                (bool)Get(Video,"live")&&((Canvas)Get(Video,"canvas")).worldCamera==VcsView.Camera&&
                Frames>waitFrame+3&&((Camera)Get(Video,"eye")).targetTexture;
            if(online&&after)
            {
                foreach(string id in new[]{"channel","azimuth","zoomText","condition","platform"})
                {
                    var value=(TMPro.TextMeshProUGUI)Get(Video,id);
                    Require(!value.isTextTruncated,"Cropped video field "+id+": "+value.text);
                }
            }
            if(prev==5)monitorReady=online;
            if(after&&prev==21)rear=online;
            if(after&&prev==22)bore=online;
            if(after&&prev==23)stopped=!(bool)Get(Video,"live")&&Frames==waitFrame;
            if(after&&prev==24)restarted=online;
        }
        if(prev==5&&closed)latched=Brake&&Turret&&VcsVehicle.Driving(hull);
        if(prev==6&&stable)latched&=Brake&&Turret;
        if(prev==4&&stable)gunFree=Get(Lease,"Operated")==null;
        if(prev==9&&Parts[3])
        {
            var delta=Parts[3].localPosition-(Vector3)Call("CabPivot",3);
            pressDepth=Mathf.Max(pressDepth,delta.z);
            travel=after&&pressDepth>.0015f&&Mathf.Abs(delta.z)<.00015f;
        }
        if(active&&VcsVehicle.Seat==VehicleSeat.Driver)
        {
            var plane=Field<Transform>("face");
            var work=Field<RectTransform>("workGlass");
            var repeater=Field<RectTransform>("instruments");
            bool Fit(RectTransform t)=>t&&t.parent==plane&&Quaternion.Angle(plane.rotation,t.rotation)<.05f&&
                Mathf.Abs(t.localPosition.z+.01615f)<.00001f&&t.GetComponent<Canvas>().renderMode==RenderMode.WorldSpace&&
                Mathf.Abs(t.sizeDelta.x*t.localScale.x-.410f)<.0001f&&Mathf.Abs(t.sizeDelta.y*t.localScale.y-.214f)<.0001f;
            planar=Fit(repeater)&&(!work||Fit(work));
            var d=work?work.GetComponentsInChildren<TMPro.TextMeshProUGUI>(false)
                .FirstOrDefault(t=>t&&t.isActiveAndEnabled&&t.fontSizeMax>=80):null;
            number=d&&d.isActiveAndEnabled&&d.textInfo.characterCount>=2&&d.textInfo.characterInfo[0].isVisible&&!d.isTextTruncated;
            reached=VcsVehicle.ConsoleOpen&&Field<bool>("reaching")&&Field<float>("transition")<.005f&&work&&work.gameObject.activeInHierarchy;
            if(reached&&Intent.Throttle>.9f&&!Intent.Fire&&hull.rb.linearVelocity.magnitude>1f)driveThrough=true;
            if(number&&float.TryParse(d.text,out var speed)&&speed>=4f&&hull.rb.linearVelocity.magnitude>1f)moving=true;
            if(prev==19&&reached&&after)
            {
                lit=Field<Light>("lamp").intensity>1.2f;
                turn=Quaternion.Angle(Parts[16].localRotation,Quaternion.Euler(0,0,-76))<1.2f&&
                    Quaternion.Angle(Parts[17].localRotation,Quaternion.Euler(0,0,-76))<1.2f;
            }
        }
        if(prev==11&&screen)
        {
            var t=Field<Transform>("wheel");
            yoke=t&&t.localPosition.y<-.265f;
        }
        release=prev==18&&after&&parked&&!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsVehicle.ConsoleOpen&&
            !VcsVehicle.Driving(hull)&&Parts.All(p=>!p)&&
            ((System.Collections.IDictionary)Field<object>("reserved")).Count==0&&
            ((System.Collections.IDictionary)Field<object>("armed")).Count==0;
    }
}
