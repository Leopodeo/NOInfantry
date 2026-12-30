using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Private NO Agentic fixture. Use real leases, normal weapon selection and
// real network poses. Read the world-space video and its live text meshes.
[BepInPlugin("leo.vcs.sharedcab","VCS shared cab repeater","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static readonly Type Vehicle=typeof(VcsVehicle);
    static T Field<T>(string name)=>(T)AccessTools.Field(Vehicle,name).GetValue(null);
    static object Get(object obj,string name)=>AccessTools.Field(obj.GetType(),name).GetValue(obj);
    static VehicleIntent Intent(object seat)=>(VehicleIntent)Get(seat,"Input");
    static bool ArmedSeat(object seat)=>(bool)Get(seat,"Weapons");
    static int Supply(object seat)=>(byte)Get(seat,"SupplySlot");
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}

    Harmony hooks;
    ConfigEntry<int> step;
    int command,progress,gunnerSlot,frames,firstFrame=-1,errors,faults;
    float settled,requested,confirmed,lastPaint;
    int matchingPages;
    string navigation="";
    readonly List<TextMeshProUGUI> pageText=new(72);
    bool ready,parked,unchanged=true,waitingSeen,marked,blocked,returned,phaseAtMark;
    string status="Waiting for pilot",slot="",weapon="",ammo="",footer="";
    GroundVehicle tank;
    Aircraft plane;
    Player owner;
    object commander;
    uint commanderToken,gunnerToken;
    bool Own=>tank&&VcsVehicle.Active&&VcsVehicle.Local==tank;
    static bool Rendered=>!GameManager.IsHeadless&&SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;
    bool Released=>(command==5||command==7)&&!VcsVehicle.Active&&!VcsVehicle.Pending&&parked&&
        Field<object>("monitor")==null&&Time.unscaledTime-requested>.4f;

    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"rendered",Rendered},{"parked",parked},{"unchanged",unchanged},{"step",command},
        {"seat",VcsVehicle.Seat.ToString()},{"gunnerSlot",gunnerSlot},{"progress",progress},{"frames",frames},
        {"slot",slot},{"weapon",weapon},{"navigation",navigation},{"ammo",ammo},{"footer",footer},{"status",status},
        {"marked",marked},{"blocked",blocked},{"returned",returned},{"waitingSeen",waitingSeen},{"released",Released},{"errors",errors},{"faults",faults}
    };

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Private shared monitor sequence.");
        hooks=new Harmony("leo.vcs.sharedcab");
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        Application.logMessageReceived+=WatchLogs;
    }
    void OnDestroy(){Application.logMessageReceived-=WatchLogs;hooks?.UnpatchSelf();}
    // Keep the optional framework description small on both loopback peers.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    void WatchLogs(string text,string stack,LogType kind)
    {
        if(ready&&(kind==LogType.Exception||kind==LogType.Error||kind==LogType.Assert))faults++;
    }
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}
        catch(Exception e)
        {
            errors++;status=e.GetBaseException().Message;
            Logger.LogError($"REPEATER step={command} stage={progress} slot={slot} weapon={weapon} navigation={navigation} stock={ammo} footer={footer} {e}");
            if(Own)VcsVehicle.Release();
        }
    }
    void Observe()
    {
        parked=GameManager.GetLocalPlayer<Player>(out var pilot)&&pilot?.HQ!=null&&pilot.Aircraft&&
            !pilot.Aircraft.disabled&&!pilot.Aircraft.HasEjected()&&pilot.Aircraft.IsLanded()&&
            pilot.Aircraft.rb&&pilot.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
        if(!ready)
        {
            if(!parked)return;
            if(!tank)tank=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>
                v&&v.definition&&v.definition.jsonKey=="MBT1"&&v.HQ.Value==pilot.HQ);
            if(!tank||tank.NetId==0||tank.persistentID.Id==0||!VcsVehicle.Eligible(tank))return;
            if(settled==0)settled=Time.unscaledTime;
            if(Time.unscaledTime-settled<2)return;
            owner=tank.Networkowner;plane=pilot.Aircraft;ready=true;status="Ready";
            Logger.LogInfo($"REPEATER ready host={tank.IsServer} rendered={Rendered} tank={tank.persistentID.Id}");
        }
        unchanged&=tank&&!tank.disabled&&tank.Networkowner==owner&&parked&&pilot.Aircraft==plane;
        Require(unchanged,"Pilot, aircraft or native tank owner changed");
        if(command!=step.Value)Begin(step.Value);
        if(command==0||command==5||command==7)return;
        if(!Own)
        {
            Require(VcsVehicle.Pending||Time.unscaledTime-requested<1,"Station lost or refused");
            return;
        }
        var seat=Field<object>("mine");
        Require(seat!=null&&VcsVehicle.ShotCount==0&&!Intent(seat).Fire,"Missing seat or unexpected fire");
        if(command==1||command==6||command==8)ObserveCommander(seat);
        else ObserveGunner(seat);
    }

    void Begin(int n)
    {
        command=n;requested=Time.unscaledTime;firstFrame=-1;
        switch(n)
        {
            case 1:
                Require(Rendered&&!Own,"Commander must be rendered and free");
                VcsVehicle.Take(tank,VehicleSeat.Commander);break;
            case 2:
                Require(!Own,"Gunner already in a seat");
                VcsVehicle.Take(tank,VehicleSeat.Gunner);break;
            case 3:case 4:
                Require(Own&&VcsVehicle.Seat==VehicleSeat.Gunner&&gunnerSlot==n-2,"Gunner lost previous selection");
                gunnerSlot=0;NextStore();break;
            case 5:
                Require(Own&&VcsVehicle.Seat==VehicleSeat.Gunner&&gunnerSlot==3,"Gunner left before third store");
                VcsVehicle.Release();break;
            case 6:
                Require(Own&&VcsVehicle.Seat==VehicleSeat.Commander&&progress==5&&ArmedSeat(commander),
                    "Commander did not recover weapon authority");
                NextStore();break;
            case 7:
                Require(Own&&VcsVehicle.Seat==VehicleSeat.Commander&&progress==6,"Local store not confirmed");
                VcsVehicle.Release();break;
            case 8:
                Require(Own&&commander!=null&&progress==1&&ArmedSeat(commander)&&!Intent(commander).Fire,
                    "No idle commander authority");
                Require(tank.IsServer||(bool)Get(commander,"GridPeer"),"Host has not negotiated world points");
                phaseAtMark=(bool)Get(commander,"GunPhase");
                AccessTools.Method(Vehicle,"SelectMark").Invoke(null,new object[]{null,new Vector2(640f,0f)});
                status="Awaiting fixed point acknowledgement";break;
            default:throw new InvalidOperationException("Unexpected step "+n);
        }
    }
    // Same action as the upper WPN key. Never edit a station, pose or UI field.
    static void NextStore()=>AccessTools.Method(Vehicle,"NextWeapon").Invoke(null,new object[]{1});
    static bool HasRing(object station)
    {
        var mount=Get(station,"Operated");
        return mount!=null&&mount==Get(station,"Selected")&&
            Field<System.Collections.IDictionary>("reserved")[Get(mount,"Turret")]==station;
    }
    void ObserveGunner(object seat)
    {
        Require(VcsVehicle.Seat==VehicleSeat.Gunner&&ArmedSeat(seat),"Gunner lost authority");
        int index=Intent(seat).Weapon;
        Require(index==command-2,"Wrong gunner store");
        if(gunnerSlot!=0||Supply(seat)!=index)return;
        var mounts=(Array)Get(seat,"Mounts");
        if(mounts.Length!=3||Get(seat,"Selected")!=mounts.GetValue(index))return;
        if((int)Get(seat,"Loaded")+(int)Get(seat,"Reserve")<=0||!HasRing(seat))return;
        gunnerSlot=index+1;status="Gunner confirmed "+gunnerSlot;
        Logger.LogInfo($"REPEATER owner slot={gunnerSlot} weapon={Get(mounts.GetValue(index),"Label")} ammo confirmed");
    }

    static bool Visible(TextMeshProUGUI field)
    {
        if(!field||!field.isActiveAndEnabled||field.isTextTruncated||string.IsNullOrEmpty(field.text)||
            field.textInfo==null||field.textInfo.characterCount==0)return false;
        var rect=field.rectTransform;
        var p=VcsView.Camera.WorldToViewportPoint(rect.TransformPoint(rect.rect.center));
        return p.z>0&&p.x>0&&p.x<1&&p.y>0&&p.y<1;
    }
    string NavigationWeapon(bool shared,int target)
    {
        var glass=Field<RectTransform>("workGlass");
        if(!glass||!glass.gameObject.activeInHierarchy)return "<hidden page>";
        var canvas=glass.GetComponent<Canvas>();
        if(!canvas||!canvas.isActiveAndEnabled||canvas.renderMode!=RenderMode.WorldSpace)return "<no cab canvas>";
        glass.GetComponentsInChildren(false,pageText);
        bool nav=false;
        string supplyTitle=shared?"CREW STORE   /   "+(target+1)+" OF 3":"LOADED   /   RESERVE";
        TextMeshProUGUI sight=null,supply=null;
        foreach(var line in pageText)
        {
            if(line.text.StartsWith("NAVIGATION",StringComparison.Ordinal)&&Visible(line))nav=true;
            if(line.text.StartsWith("SIGHT",StringComparison.Ordinal)&&Visible(line))sight=line;
            if(line.text==supplyTitle&&Visible(line))supply=line;
        }
        if(!nav||!sight)return "<missing navigation sight row>";
        if(!supply)return "<missing "+supplyTitle+">";
        // The labels are pooled. Read each value immediately below its
        // own heading so a duplicate elsewhere cannot satisfy the check.
        Vector2 Center(TextMeshProUGUI t)=>t.rectTransform.anchoredPosition+t.rectTransform.rect.center;
        string Below(TextMeshProUGUI heading)
        {
            var origin=Center(heading);
            foreach(var line in pageText)
            {
                var delta=origin-Center(line);
                if(Mathf.Abs(delta.x)<3&&delta.y>12&&delta.y<35&&Visible(line))return line.text;
            }
            return "<missing value>";
        }
        string stock=Below(supply);
        if(stock!=ammo)return "<supply "+stock+" instead of "+ammo+">";
        return Below(sight);
    }
    void ObserveCommander(object seat)
    {
        Require(VcsVehicle.Seat==VehicleSeat.Commander,"Commander displaced");
        if(commander==null)
        {
            commander=seat;commanderToken=(uint)Get(seat,"Token");
            Require(commanderToken!=0&&((Array)Get(seat,"Mounts")).Length==3,"Expected MBT1 and three mounts");
            VcsVehicle.ChooseView(4);
        }
        Require(seat==commander&&(uint)Get(seat,"Token")==commanderToken&&Intent(seat).Weapon==(command==6?1:0),
            "Shared display changed local seat, token or selection");
        if(command==8&&!marked)
        {
            var card=Get(seat,"Order");
            Require(card!=null&&!Intent(seat).Fire&&!(bool)Get(seat,"Pulling")&&
                Convert.ToUInt32(Get(card,"Contact"))==0&&!(bool)Get(card,"Lost")&&
                (tank.IsServer||(bool)Get(card,"FixedGrid")),"Failed to hold a fixed location without firing");
            // Client signal remains Waiting until the serial is echoed by the host.
            if(Time.unscaledTime-requested<.5f||Get(seat,"Signal").ToString()=="Waiting"||!HasRing(seat))return;
            marked=true;
            status=$"Fixed mark held without firing, phase {phaseAtMark}, signal {Get(seat,"Signal")}";
            Logger.LogInfo("REPEATER "+status);
        }
        var vid=Field<object>("monitor");
        if(vid==null||!VcsView.Camera||!Field<bool>("seatVisible")){firstFrame=-1;return;}
        var camera=(Camera)Get(vid,"eye");
        var image=(RawImage)Get(vid,"image");
        var canvas=(Canvas)Get(vid,"canvas");
        if(!camera||!camera.targetTexture||!camera.targetTexture.IsCreated()||!image||!image.isActiveAndEnabled||
            image.texture!=camera.targetTexture||!canvas||!canvas.isActiveAndEnabled||canvas.renderMode!=RenderMode.WorldSpace||
            !(bool)Get(vid,"live")||(int)Get(vid,"source")!=0){firstFrame=-1;return;}
        frames=(int)AccessTools.Property(vid.GetType(),"Frames").GetValue(vid);
        var badge=(TextMeshProUGUI)Get(vid,"slotBadge");
        var model=(TextMeshProUGUI)Get(vid,"storeName");
        var stock=(TextMeshProUGUI)Get(vid,"stock");
        var condition=(TextMeshProUGUI)Get(vid,"condition");
        var platform=(TextMeshProUGUI)Get(vid,"platform");
        slot=badge.text;weapon=model.text;ammo=stock.text;footer=condition.text;
        if(footer.StartsWith("GUNNER",StringComparison.Ordinal))
            Require(ammo=="GUNNER"&&platform.text=="VIEW ONLY","Shared monitor exposed gunner ammunition or local controls");
        if(!ArmedSeat(seat)&&(slot=="2 / 3"||slot=="3 / 3"))
            Require(ammo=="GUNNER","Private supply displayed for a remote selection");
        if(command==6&&slot=="2 / 3"&&Supply(seat)!=1)
        {
            Require(ammo=="--  /  --","Old local ammunition followed a new selection");
            waitingSeen=true;
        }
        if(progress==6||progress==5&&command!=6)return;
        if(!Visible(badge)||!Visible(model)||!Visible(stock)||!Visible(condition)||!Visible(platform))
        {firstFrame=-1;return;}
        // Require independent frames of the expected, visible rendered state.
        // On the observer, derive the expected model from our own MBT's rack.
        bool shared=progress>=1&&progress<=3;
        int target=shared?progress-1:progress==5?1:0;
        var source=Get(vid,"feedSeat");
        var rack=((Array)Get(seat,"Mounts")).GetValue(target);
        bool match=source!=null&&slot==(target+1)+" / 3"&&weapon==(string)Get(rack,"Label")&&
            (Unit)Get(source,"Unit")==tank&&Intent(source).Weapon==target&&ArmedSeat(source);
        if(shared&&match)
        {
            match=source!=seat&&!ArmedSeat(seat)&&(VehicleSeat)Get(source,"Role")==VehicleSeat.Gunner&&
                ammo=="GUNNER"&&footer=="GUNNER   /   MANUAL"&&platform.text=="VIEW ONLY";
            if(match)
            {
                uint token=(uint)Get(source,"Token");
                if(gunnerToken==0)gunnerToken=token;
                Require(token!=0&&token!=commanderToken&&token==gunnerToken,"Unexpected gunner identity");
                if(!tank.IsServer)Require(Supply(source)==byte.MaxValue&&(int)Get(source,"Loaded")==0&&
                    (int)Get(source,"Reserve")==0,"Observer received private inventory");
            }
        }
        else if(!shared&&match)
        {
            int rounds=(int)Get(seat,"Loaded"),reserve=(int)Get(seat,"Reserve");
            match=source==seat&&ArmedSeat(seat)&&Supply(seat)==target&&rounds+reserve>0&&
                ammo==rounds.ToString("00")+"  /  "+reserve.ToString("00")&&
                footer.StartsWith("DIRECT",StringComparison.Ordinal)&&platform.text.StartsWith("MANUAL",StringComparison.Ordinal);
        }
        if(!match){firstFrame=-1;return;}
        if(firstFrame<0)
        {
            firstFrame=frames;confirmed=Time.unscaledTime;
            lastPaint=Field<float>("nextPaint");matchingPages=0;navigation="<awaiting refresh>";
            return;
        }
        // The lower display repaints independently. Wait for two matching
        // natural repaints while the upper monitor still shows this store.
        float paint=Field<float>("nextPaint");
        if(paint>lastPaint)
        {
            lastPaint=paint;
            navigation=NavigationWeapon(shared,target);
            matchingPages=navigation==weapon?matchingPages+1:0;
        }
        if(matchingPages<2)
        {
            Require(Time.unscaledTime-confirmed<6f,
                $"Navigation sight failed to follow upper monitor at stage {progress+1}: upper={weapon}, lower={navigation}");
            return;
        }
        if(frames-firstFrame<3||Time.unscaledTime-confirmed<.25f)return;
        // The commander's local index stays on the cannon during both
        // gunner changes. Check the displayed channel's range independently.
        var expected=((Weapon)Get(rack,"Weapon")).info.targetRequirements.maxRange;
        float range=(float)AccessTools.Property(Vehicle,"Envelope").GetValue(null);
        Require(Mathf.Approximately(range,expected),$"{weapon} range {range} does not match mount range {expected}");
        if(shared)
        {
            if(!HasRing(source))return;
            Require(marked&&!Intent(seat).Fire&&Get(seat,"Order")==null&&
                Get(seat,"Operated")==null&&!(bool)Get(seat,"CabCapture")&&!(bool)Get(seat,"Pulling"),
                "Gunner took the ring but commander retained trigger, lock or control");
            if(!blocked)
            {
                NextStore();
                Require(Intent(seat).Weapon==0&&HasRing(source),"View-only commander displaced dedicated gunner");
                blocked=true;
            }
        }
        else if(progress==4)
        {
            if(!HasRing(seat))return;
            Require(blocked&&(bool)Get(seat,"HoldBearing")&&Get(seat,"Order")==null&&
                !Intent(seat).Fire&&!Intent(seat).AutoGun&&!(bool)Get(seat,"Pulling"),
                "Handback failed to hold the physical bore in idle manual control");
            Require(tank.IsServer||phaseAtMark!=(bool)Get(seat,"GunPhase"),"No new owner phase on handback");
            returned=true;
        }
        progress++;firstFrame=-1;
        status=$"{progress} | {slot} | {weapon} | NAV {navigation} | {range:0} m | {ammo} | {footer}";
        Logger.LogInfo($"REPEATER commander host={tank.IsServer} frames={frames} {status}");
    }
}
