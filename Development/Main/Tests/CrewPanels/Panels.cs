using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using NOInfantry.Squads;
using TMPro;
using UnityEngine;

// Independent private -agentic scenario. All controls are exercised via
// Fleet's scoped input substitution. It never writes mission, station,
// weapon, timer, camera or key states in either production assembly.
public sealed partial class VcsPeerTest
{
    static readonly string[] PanelVehicles={
        "MBT1","MBT","Linebreaker_APC","Linebreaker_IFV","HLT-MART","Truck2-MLRS",
        "Linebreaker_SAM","SPAAG1","Truck2-LADS"
    };
    static object Terminal=>Field<object>("terminal");
    static object PanelMethod(string name,params object[] input)=>
        AccessTools.Method(Terminal.GetType(),name).Invoke(Terminal,input);
    static string PageName=>AccessTools.Property(Terminal.GetType(),"Current").GetValue(Terminal).ToString();
    static string PanelKey(int index)=>((Array)Get(Terminal,"issued")).GetValue(index).ToString();
    static string Words(string panel)
    {
        var glass=Get(Terminal,panel);
        var r=Get(glass,"Screen") as RectTransform;
        if(!r||!r.gameObject.activeInHierarchy||!r.GetComponent<Canvas>().enabled)return "";
        return string.Join(" ",r.GetComponentsInChildren<TextMeshProUGUI>().Where(Lit).Select(t=>t.text));
    }
    static Vector3 PanelPixel(int i,int eyecup=0)
    {
        Vector3 p=i==11?Field<GameObject>("desk").transform.TransformPoint((Vector3)PanelMethod("OcularAt",eyecup)):
            Parts[i>=12?i+2:i>=9?28+i-9:18+i].position;
        var q=VcsView.Camera.WorldToScreenPoint(p);
        Require(q.z>0&&q.x>0&&q.x<Screen.width&&q.y>0&&q.y<Screen.height,"Offscreen cabin key "+i+" at "+q);
        int hit=(int)PanelMethod("Index",q);
        Require(hit==i,"Cabin key "+i+" at "+q+" mapped to "+hit);
        return q;
    }

    IEnumerator PanelClick(int i)
    {
        stage="Press "+key+" / "+i;
        pixel=PanelPixel(i);
        yield return Pause(.08f,3);
        Require((int)Get(Terminal,"hover")==i,"Missed hover "+i);
        var cap=Parts[i>=12?i+2:i>=9?28+i-9:18+i];
        Vector3 before=cap.localPosition;
        click=holdClick=true;
        yield return null;
        click=false;
        // Sample the inward stroke, even if a slow frame spans the key return.
        // Measuring only after two frames misses the press on a busy GPU.
        float moved=0,until=Time.unscaledTime+.060f;
        do
        {
            moved=Mathf.Max(moved,Vector3.Distance(cap.localPosition,before));
            Require(TriggerIdle,"Key press activated the trigger "+i);
            yield return null;
        } while(Time.unscaledTime<until);
        Require(moved>.00025f,"Key did not travel "+i);
        holdClick=false;pixel=new Vector3(-50,-50);
        yield return Pause(.22f,4);
        Require(TriggerIdle&&VcsVehicle.ConsoleOpen,"Command escaped to trigger "+i);
        controls++;
    }

    IEnumerator SightAccess(Sample sample)
    {
        stage="Sight entry "+key;
        int n=(int)Get(Terminal,"eyeCount");
        Require(n==(key=="SPAAG1"?2:1),"Wrong eyecup geometry");
        for(int i=0;i<n;i++)pixel=PanelPixel(11,i);
        yield return Until(()=>Words("ocularCue").Contains("ENTER SIGHT"),"hot eyecup legend");
        yield return Capture(sample,'C',"Ocular");
        yield return EnterCabSight(false);
    }

    IEnumerator GripAccess()
    {
        stage="Thumb switches "+key;
        var lens=Field<object>("lens");
        bool thermal=(bool)Get(lens,"Thermal");
        Require(Words("grips").Contains(thermal?"DAY":"IR")&&Words("grips").Contains("SIGHT"),
            "Missing physical grip legends");
        yield return PanelClick(12);
        Require((bool)Get(lens,"Thermal")!=thermal&&Words("grips").Contains(thermal?"IR":"DAY"),
            "Grip did not switch monitor and optic channels");
        yield return PanelClick(12);
        Require((bool)Get(lens,"Thermal")==thermal,"Channel did not restore");
        stage="Sight entry from grip "+key;
        pixel=PanelPixel(13);
        yield return Until(()=>(int)Get(Terminal,"hover")==13,"sight switch under cursor");
        yield return EnterCabSight(true);
    }

    IEnumerator EnterCabSight(bool retry)
    {
        int before=VcsVehicle.ShotCount;
        click=holdClick=true;yield return null;click=false;
        yield return Until(()=>VcsVehicle.OpticActive&&!VcsVehicle.ConsoleOpen,"optical head");
        alt=false;
        if(retry)
        {
            // Simulate the short release between two physical clicks.
            holdClick=false;yield return null;
            Require(Time.unscaledTime-Field<float>("lastSeat")<.20f,"Double-click sample missed debounce window");
            click=holdClick=true;yield return null;click=false;
        }
        float start=Time.unscaledTime;
        do
        {
            Require(TriggerIdle&&Field<bool>("safe")&&VcsVehicle.ShotCount==before,"Entering the sight fired or unlatched LMB");
            yield return null;
        } while(Time.unscaledTime-start<.37f);
        holdClick=false;pixel=new Vector3(-50,-50);
        yield return Pause(.14f,3);
        Require(TriggerIdle&&VcsVehicle.ShotCount==before,"Release fired");
        // Hand the station back from the optic, covering cleanup there as well.
        controls++;
    }

    static bool TubeAngleMatches()
    {
        var muzzle=(Transform)Get(Get(Lease,"Selected"),"Muzzle");
        string angle=(string)Call("Pitch",muzzle.forward);
        var stores=ReadGlass("workGlass");
        var traverse=Words("mission");
        return stores.Contains("TUBE EL")&&stores.Contains(angle)&&
            traverse.Contains("TUBE EL")&&traverse.Contains(angle);
    }
    static bool RampInhibited()
    {
        var monitor=Field<object>("monitor");
        var mode=(TextMeshProUGUI)Get(monitor,"platform");
        var fault=(TextMeshProUGUI)Get(monitor,"condition");
        return Lit(mode)&&Lit(fault)&&fault.text.Contains("RAMP LOCK")&&
            !mode.text.Contains("SPACE")&&!mode.text.Contains("RB+RT");
    }
    void InspectRear()
    {
        // This fixture is parked on dry, flat, open desert in daylight.
        // Sample actual camera pixels once, never in the shipping plugin.
        var camera=Field<Camera>("reverseCamera");
        var image=camera.targetTexture;
        Require(image&&image.IsCreated(),"No rear image");
        var lens=hull.transform.InverseTransformPoint(camera.transform.position);
        if(hull.TryGetComponent<MeshCollider>(out var shell)&&shell.sharedMesh)
            Require(lens.z<shell.sharedMesh.bounds.min.z,"Recessed camera "+lens);
        var prior=RenderTexture.active;
        var probe=new Texture2D(image.width,image.height,TextureFormat.RGBA32,false);
        try
        {
            RenderTexture.active=image;
            probe.ReadPixels(new Rect(0,0,image.width,image.height),0,0,false);
            var pixels=probe.GetPixels32();
            int black=0,total=0;
            for(int y=3;y<image.height-3;y+=4)
                for(int x=3;x<image.width-3;x+=4)
                {
                    Color32 c=pixels[y*image.width+x];
                    total++;
                    if(c.r+c.g+c.b<50)black++;
                }
            Logger.LogInfo("PANELS MBT reverse lens="+lens+" dark="+black+" / "+total);
            Require(black<total*.06f,"Dark geometry in reverse camera "+black+" / "+total);
        }
        finally { RenderTexture.active=prior;UnityEngine.Object.Destroy(probe); }
    }

    IEnumerator ProbePanels(Sample sample)
    {
        if(hulls==1)
        {
            Require(PanelVehicles.Length==SeatKeys.Length,"Keep Fleet's original release-count invariant");
            var terminal=AccessTools.Inner(V,"CabTerminal");
            foreach(string method in new[]{"AcceptPointer","ScopePointer"})
                probes.Patch(AccessTools.Method(terminal,method),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        }
        synthetic=true;pixel=new Vector3(-50,-50);
        bool driver=key=="MBT"||key=="Linebreaker_APC";
        var role=driver?VehicleSeat.Driver:VehicleSeat.Commander;
        stage="Seat "+key;
        VcsVehicle.Take(hull,role);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==role&&VcsView.Camera&&Terminal!=null,"panel seat "+key,8);
        if(driver)drivers++;else{commanders++;armedHulls++;}
        yield return Until(()=>Words("pod").Contains("KM/H")&&
            (driver?Words("route").Length>3&&Words("task").Length>3:Words("mission").Length>8),"physical displays",6);
        yield return Pause(.25f,5);
        Require(Parts.Length==30&&Parts.All(p=>p&&p.gameObject.activeInHierarchy),"Incomplete switch rig");
        Require(!VcsVehicle.ConsoleOpen&&Field<bool>("seatVisible"),"Seated camera unavailable");
        if(!driver)for(int i=0;i<4;i++)PanelPixel(i);
        PanelPixel(4);PanelPixel(5);
        if(Get(Terminal,"bank")!=null)
        {
            Require(Words("bank").Length>8,"Dark channel windows");
            for(int i=6;i<=8;i++)PanelPixel(i);
        }
        Logger.LogInfo("PANELS "+key+" pod="+Words("pod")+" mission="+Words("mission")+" bank="+Words("bank")+
            " driver="+Words("route")+" / "+Words("task"));
        alt=true;yield return Pulse(KeyCode.LeftAlt);
        yield return Until(()=>VcsVehicle.ConsoleOpen&&Field<bool>("reaching"),"Alt reach");
        if(driver)
        {
            PanelPixel(9);PanelPixel(10);
            yield return PanelClick(9);
            Require(!DriverPage&&!Systems&&!Operator,"Driver NAV did not open map");
            yield return PanelClick(10);
            Require(Systems&&Field<int>("systemsTab")==2,"Driver task key did not open role page");
            if(key=="Linebreaker_APC")
                Require((string)AccessTools.Property(V,"DetailTitle").GetValue(null)=="MANIFEST","APC bay not selected");
            yield return Capture(sample,'D',"Road");
            if(key=="MBT")
            {
                yield return PanelClick(4);
                yield return Until(()=>Field<bool>("rearView")&&Field<bool>("reverseLive"),"drive repeater reverse camera",6);
                InspectRear();
                yield return Capture(sample,'D',"Reverse");
                yield return PanelClick(4);
                Require(!Field<bool>("rearView"),"Reverse key did not return");
                byte before=(byte)Get(Lease,"Limiter");
                yield return PanelClick(5);
                Require((byte)Get(Lease,"Limiter")!=before,"Limiter did not change");
            }
        }
        else if(key=="MBT1")
        {
            Require(PageName=="Armour","Expected traverse repeater");
            int count=((Array)Get(Lease,"Mounts")).Length;
            Require(count>=2,"Need at least two Spearhead stores");
            int item=Intent.Weapon==0?1:0;
            yield return PanelClick(6+item);
            Require(Intent.Weapon==item,"Direct mounted channel did not select");
            yield return PanelClick(6+item);
            Require(Systems&&(string)AccessTools.Property(V,"DetailTitle").GetValue(null)=="STORES"&&
                Field<int>("rosterPage")==item,"Active store did not open detail");
            yield return Until(TubeAngleMatches,"STORES and TRAVERSE selected-tube angles");
            yield return Capture(sample,'C',"Select");
            bool auto=Intent.AutoGun;
            yield return PanelClick(3);Require(Intent.AutoGun!=auto,"Mode switch ignored");
            yield return PanelClick(3);Require(Intent.AutoGun==auto,"Mode switch did not restore");
            yield return GripAccess();
        }
        else if(key=="Linebreaker_IFV")
        {
            Require(PageName=="Bay"&&Words("mission").Contains("ABOARD"),"Crew manifest not fitted");
            yield return PanelClick(1);
            Require(Systems&&(string)AccessTools.Property(V,"DetailTitle").GetValue(null)=="MANIFEST","Manifest key");
            yield return Until(()=>PanelKey(2)=="Lower","Open ramp available");
            yield return PanelClick(2);
            yield return Until(()=>PanelKey(2)=="Raise"&&(float)Get(Field<object>("systems"),"Ramp")>.95f,"Ramp open",8);
            yield return Until(RampInhibited,"Ramp lock without a live trigger prompt");
            yield return Capture(sample,'C',"Bay");
            yield return PanelClick(2);
            yield return Until(()=>PanelKey(2)=="Lower"&&(float)Get(Field<object>("systems"),"Ramp")<.05f,"Ramp closed",8);
        }
        else if(key=="HLT-MART"||key=="Truck2-MLRS")
        {
            Require(PageName=="Artillery","Missing lay repeater");
            Require((bool)Get(Terminal,"quadrant")== (key=="HLT-MART"),"Wrong mechanical quadrant");
            yield return PanelClick(1);
            Require(Operator,"Fire director did not open");
            Require(ReadGlass("workGlass").Contains("INHIBIT")&&
                Field<RectTransform>("workGlass").GetComponentsInChildren<TextMeshProUGUI>()
                    .Any(t=>Lit(t)&&t.text=="INHIBIT"&&t.fontSize>=17),"Director inhibit not readable");
            yield return Capture(sample,'C',"Director");
            yield return PanelClick(0);
            Require(PageName=="March"&&Operator,"Independent page disturbed director");
        }
        else
        {
            Require(PageName=="Defence","Missing air picture");
            yield return PanelClick(1);
            yield return PanelClick(2);
            Require((int)Get(Terminal,"range")==1&&(int)Get(Terminal,"filter")==1&&
                Words("mission").Contains("MISSILE"),"Air picture filters did not update");
            if(key=="Truck2-LADS")
            {
                yield return PanelClick(0);
                Require(PageName=="Identification"&&Words("mission").Contains("BEAM"),"Laser tracking display");
                yield return Capture(sample,'C',"Identification");
            }
            else yield return SightAccess(sample);
        }
        alt=click=holdClick=aim=false;pixel=new Vector3(-50,-50);
        yield return Pause(.12f,4);
        Require(TriggerIdle&&VcsVehicle.ShotCount==0,"Panel triggered gun");
        ReleaseSeat();
        Require(Terminal==null,"Stale terminal object");
        verified++;
        yield return Pause(.08f,3);
    }
}
