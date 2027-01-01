using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Rendering;

[BepInPlugin("leo.vcs.seatmotion","BattleSpace seated passenger motion","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Mission="BattleSpace QA / Seated passenger motion in a player Ibis.";
    ConfigEntry<int> step;
    Aircraft a;
    MountedUnit mount;
    Player me, pilot;
    Squad team;
    int action,errors,held,frames;
    bool fast,aisle,reverse;
    bool Standing=>team&&VcsTransit.Cabin(team,activeIndex);
    readonly List<string> pilotCSV=new List<string>();
    int pilotFrames,lastPilot=-1;
    readonly Vector3[] basePositions=new Vector3[12];
    float pilotShift,pilotPlayerShift,pilotOtherShift;
    
    float startBank,goalYaw,coast;
    int fastLine,fastTurn,bothVisible;
    float maxBank;
    float peakBody,peakRest,peakEye,peakVisible;
    readonly List<Rider> fresh=new();
    readonly List<float> unclaimed=new();
    readonly List<float> shiftPx=new();
    GameObject[] preview;
    float TurningTime => action==4?Time.fixedTime-startBank:0;
    
    bool piloting,ready,seated,observing,done,passed;
    string note="";
    uint id;
    static VcsPeerTest probe;
    bool switched,stood,returned,requestSeat,paused;
    int firstIndex=-1,activeIndex=-1,returnFrames;
    float baseHeight,started,nextTry;
    Vector3 heading;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Private peer fixture");
        new Harmony("leo.vcs.seatmotion").Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Trim)));
    }
    static void Trim(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var sets)&&sets is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    void Fail(Exception ex){if(errors++==0){note=ex.GetBaseException().Message;Logger.LogError(ex);}}
    bool Prepare()
    {
        var description=MissionManager.CurrentMission?.missionSettings.description;
        reverse=description==Mission+" High speed. Aisle. Guest pilot.";
        aisle=reverse||description==Mission+" High speed. Aisle.";
        fast=aisle||description==Mission+" High speed.";
        if(Time.unscaledTime<nextTry||description!=Mission&&!fast)return false;
        nextTry=Time.unscaledTime+.25f;
        piloting=NetworkManagerNuclearOption.i.Server.Active!=reverse;
        note="Waiting for parked Ibis pair";
        if(!GameManager.GetLocalPlayer<Player>(out me)||!me||!me.Aircraft||!me.HQ||!me.Aircraft.IsLanded())return false;
        var peer=FindObjectsOfType<Aircraft>().FirstOrDefault(f=>f&&f.Player&&f.Player!=me&&
            f.Player.Aircraft==f&&f.NetworkHQ==me.HQ&&Transport.IsIbis(f.definition));
        if(!peer||!peer.IsLanded())return false;
        a=piloting?me.Aircraft:peer;pilot=a.Player;
        if(!pilot||pilot.Aircraft!=a||!a.rb||piloting!=a.LocalSim||piloting!=GameManager.IsLocalAircraft(a))
        {note="Waiting for simulation ownership";return false;}
        var stock=Transport.Fresh(a);
        if(stock.Length!=(fast?2:1)){note="Manifest count "+stock.Length;return false;}
        mount=stock.OrderBy(c=>Transport.RailSeat(a,c)).First();
        if(!mount||Transport.SeatsUsed(a)!=(fast?12:6)||!VcsCabin.Inspect(me,a,mount,out _,out note))return false;
        if(!piloting&&GameManager.IsHeadless)throw new InvalidOperationException("Passenger must render the cabin");
        note="";return true;
    }
    static void SeatInput(ref VcsInput __result)
    {
        if(!probe||!probe.requestSeat||probe.piloting||!probe.team||VcsLink.Local!=probe.team||
           VcsLink.Index!=probe.activeIndex||(!probe.switched&&!probe.aisle)||probe.team.Mode!=SquadMode.Carried)return;
        probe.requestSeat=false;
        __result.X=__result.Y=0;__result.Reload=true; // F through the normal owner input stream
    }
    void ResetCapture()
    {
        frames=0;lastFrame=-1;csv.Clear();riders.Clear();yawRange=0;
        foreach(var bucket in new[]{still,cruise,turn})
        {
            bucket.best=bucket.dual=bucket.count=0;
            bucket.root.Clear();bucket.eye.Clear();bucket.head.Clear();bucket.chest.Clear();
            bucket.bone.Clear();bucket.pixel.Clear();bucket.relative.Clear();
        }
    }
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        // Both lease checks and the motion capture have finished. The runner
        // disconnects the client before closing the host. Normal AI return
        // after that disconnect should not be diagnosed as mid-flight loss.
        if(piloting&&action==7||reverse&&!piloting&&done&&action==13)return;
        try
        {
            if(!ready){if(!Prepare())return;ready=true;}
            if(!a||a.disabled||a.Player!=pilot||pilot.Aircraft!=a||piloting!=a.LocalSim||
               piloting!=GameManager.IsLocalAircraft(a))throw new InvalidOperationException("Pilot or native aircraft simulation changed");
            if(!team)team=Transport.Carried(a).FirstOrDefault(s=>s&&s.Mode==SquadMode.Carried);
            if(team&&team.Vehicle&&team.Members!=null&&team.AliveCount==6&&team.CarrierId==a.persistentID.Id)
            {
                held=0;
                for(int i=0;i<team.Members.Length;i++)if(VcsLink.Active(team,i)){held++;activeIndex=i;}
                bool own=held==1&&(piloting?VcsLink.Local!=team:VcsLink.Local==team&&VcsLink.Index==activeIndex);
                if(!seated&&!piloting)own&=VcsView.Seated&&VcsView.Camera;
                if(own&&!seated)
                {
                    seated=true;id=team.Vehicle.persistentID.Id;firstIndex=activeIndex;
                    if(!piloting)
                    {
                        // Subscribe after the passenger eye has installed its own pre-render handlers.
                        RenderPipelineManager.beginCameraRendering+=Measure;observing=true;
                        if(fast) StartCoroutine(RecordView());
                    }
                    else if(fast)RenderPipelineManager.beginCameraRendering+=PilotMeasure;
                }
                if(seated&&(!own||id!=team.Vehicle.persistentID.Id))throw new InvalidOperationException("Passenger authority changed");
                if(seated&&activeIndex!=firstIndex)
                {
                    switched=true;
                    if(VcsTransit.Cabin(team,activeIndex))stood=true;
                    if( stood&&!returned&&!VcsTransit.Walking(team,activeIndex)&&
                        (piloting||action==10&&!requestSeat&&VcsView.Seated&&VcsView.Camera))
                    {
                        if(++returnFrames>=12)
                        {
                            returned=true;
                            if(!piloting){ResetCapture();paused=false;}
                        }
                    }
                    else returnFrames=0;
                }
            }
            else if(seated)throw new InvalidOperationException("Cabin manifest changed");
            if(action==step.Value)return;
            switch(action=step.Value)
            {
                case 1:if(!piloting)VcsManifest.Request(a,mount);break;
                case 2:if(piloting)VcsTransport.PilotReply(true);break;
                case 3:
                    if(!piloting||!seated||a.rb.isKinematic)throw new InvalidOperationException("Need live pilot physics and passenger");
                    baseHeight=a.GlobalPosition().y;
                    heading=Vector3.ProjectOnPlane(a.transform.forward,Vector3.up).normalized;
                    started=Time.fixedTime;break;
                case 4:startBank=Time.fixedTime;break;
                case 5:coast=Time.fixedTime;break;
                case 6:if(!piloting)Finish();break;
                case 7:
                    if(!piloting||!seated||held!=1)throw new InvalidOperationException("Bad witness at pilot stop");
                    if(fast)File.WriteAllLines(Path.Combine(Output(),"IbisPilot.csv"),new[]{"frame,speed,bank,seated_mm,other_mm,passenger_mm,standing"}.Concat(pilotCSV));
                    break;
                case 13:
                    if(!reverse||piloting||!done||!seated||held!=1)throw new InvalidOperationException("Bad witness at passenger stop");
                    break;
                case 11:
                    if(!aisle||piloting||!seated||Standing)throw new InvalidOperationException("Guest not ready for aisle");
                    paused=true;probe=this;
                    new Harmony("leo.vcs.seatmotion.input").Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),
                        postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(SeatInput)));
                    requestSeat=true;break;
                case 12:
                    if(!aisle||piloting||!Standing)throw new InvalidOperationException("Need standing passenger");
                    ResetCapture();paused=false;break;
                case 8:
                    if(piloting||!seated||VcsLink.Pending)throw new InvalidOperationException("Guest not ready for Ctrl+Tab");
                    paused=true;probe=this;
                    new Harmony("leo.vcs.seatmotion.input").Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),
                        postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(SeatInput)));
                    Vcs.SwitchMember();break;
                case 9:case 10:
                    if(piloting||!switched||requestSeat)throw new InvalidOperationException("Wrong passenger for stand/sit");
                    requestSeat=true;break;
            }
        }
        catch(Exception ex){Fail(ex);}
    }
    // Drive only the live pilot rigidbody, without changing either transform,
    // invoking a network update, forcing interpolation or moving client bones.
    // Unity integrates motion and Nuclear Option owns replication normally.
    void FixedUpdate()
    {
        if(!ready||!piloting||action<3||action>5||errors!=0||!a||!a.rb||!a.LocalSim||!seated||!MissionManager.IsRunning)return;
        float age=Time.fixedTime-started;
        if(age>95f){Fail(new InvalidOperationException("Host flight timeout"));return;}
        if(fast)
        {
            // Fly at 82 m/s in the horizontal plane. Bank and pitch are physical
            // rigidbody rotations. No transforms on the client are written here.
            float accel=Mathf.Clamp01((age-1f)/5f);
            // Preserve the pilot through braking. A one-tick 82 m/s stop can
            // trigger the game’s high-g damage/ejection before the hover check.
            float braking=action==5?Mathf.SmoothStep(1f,0f,Mathf.Clamp01((Time.fixedTime-coast)/9f)):1f;
            float forward=82f*accel*braking;
            float climbFast=Mathf.Clamp((baseHeight+132-a.GlobalPosition().y)*.8f,-8f,16f);
            Vector3 track=Vector3.ProjectOnPlane(a.transform.forward,Vector3.up).normalized;
            float bank=action==4?Mathf.SmoothStep(0f,1f,Mathf.Min(1,TurningTime*1.4f)):action==5?braking*braking:0;
            float pitch=11f*accel*braking;
            if(action==4)goalYaw=Mathf.Min(65f,TurningTime*16f);
            var target=Quaternion.LookRotation(heading)*Quaternion.Euler(0,goalYaw,0)*Quaternion.Euler(pitch,0,-31*bank);
            var error=target*Quaternion.Inverse(a.transform.rotation);
            if(error.w<0)error=new Quaternion(-error.x,-error.y,-error.z,-error.w);
            error.ToAngleAxis(out float theta,out var axis);
            a.rb.linearVelocity=track*forward+Vector3.up*climbFast;
            a.rb.angularVelocity=theta>.01f?axis*Mathf.Min(1.05f,theta*Mathf.Deg2Rad*5f):Vector3.zero;
            return;
        }
        float speed=action==5?0:Mathf.Clamp((age-1f)*7f,0f,22f);
        float climb=Mathf.Clamp((baseHeight+44-a.GlobalPosition().y)*.8f,-6f,9f);
        var body=a.rb;
        body.linearVelocity=heading*speed+Vector3.up*climb;
        var upright=Vector3.Cross(a.transform.up,Vector3.up)*3f;
        body.angularVelocity=upright+Vector3.up*(action==4?.37f:0f);
    }

    struct Pose
    {
        public Vector3 root,eye,head,spine,headEye,spineEye,headBone,spineBone;
        public Quaternion eyeRotation;
        public Vector2 pixel;
        public bool visible;
    }
    sealed class Rider
    {
        public int slot;
        public Transform root,head,spine;
        public Pose old;
    }
    readonly List<Rider> riders=new();
    sealed class Stats
    {
        public int count,best,dual;
        public readonly List<float> root=new(),eye=new(),head=new(),chest=new(),bone=new(),pixel=new(),relative=new();
        public static float P95(List<float> v)
        {
            if(v.Count==0)return -1;
            var copy=v.ToArray();Array.Sort(copy);return copy[(copy.Length-1)*95/100];
        }
        public string Read()=>FormattableString.Invariant($"frames={count} twoVisible={dual} best={best} p95(mm) seat={P95(root):F2} camera={P95(eye):F2} head={P95(head):F2} spine={P95(chest):F2} animation={P95(bone):F2} cameraRelative={P95(relative):F2} p95(px)={P95(pixel):F2}");
    }
    readonly Stats still=new(),cruise=new(),turn=new();
    readonly List<string> csv=new();
    int lastFrame=-1;
    float lastTime,lastYaw,yawRange,travel,speed,yawRate;
    GlobalPosition last,home;
    static float Mm(Vector3 a,Vector3 b)=>Vector3.Distance(a,b)*1000f;
    static bool InFrame(Vector3 v)=>v.z>.05f&&v.x>.02f&&v.y>.02f&&v.x<.98f&&v.y<.98f;
    bool Collect()
    {
        riders.Clear();
        for(int i=0;i<team.Members.Length;i++)
        {
            if(i==VcsLink.Index)continue;
            var m=team.Members[i];
            if(!m.Part||m.CabinStanding)continue;
            var root=m.Part.transform;
            var bodies=root.GetComponentsInChildren<Transform>(false);
            var head=bodies.FirstOrDefault(b=>b.name=="Head");
            var chest=bodies.FirstOrDefault(b=>b.name=="Spine");
            if(head&&chest)riders.Add(new Rider{slot=i,root=root,head=head,spine=chest});
        }
        return riders.Count==5;
    }
    bool FindFresh()
    {
        if(fresh.Count==6&&fresh.All(r=>r.root&&r.head&&r.spine&&r.head.gameObject.activeInHierarchy))return true;
        fresh.Clear();
        var cargo=Transport.Fresh(a).FirstOrDefault();
        var display=cargo?cargo.GetComponent<CabinPassengers>():null;
        if(!display)return false;
        preview=AccessTools.Field(typeof(CabinPassengers),"views").GetValue(display) as GameObject[];
        if(preview==null)return false;
        for(int i=0;i<preview.Length;i++)
        {
            var v=preview[i];if(!v||!v.activeInHierarchy)continue;
            var b=v.GetComponentsInChildren<Transform>();
            var h=b.FirstOrDefault(x=>x.name=="Head");var s=b.FirstOrDefault(x=>x.name=="Spine");
            if(h&&s)fresh.Add(new Rider{slot=i+6,root=v.transform,head=h,spine=s});
        }
        return fresh.Count==6;
    }
    static string Output()
    {
        var args=Environment.GetCommandLineArgs();
        int at=Array.FindIndex(args,s=>string.Equals(s,"-logFile",StringComparison.OrdinalIgnoreCase));
        if(at<0||at+1>=args.Length)throw new InvalidOperationException("No Agentic peer log path");
        string folder=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[at+1])),"outputs");
        Directory.CreateDirectory(folder);return folder;
    }
    System.Collections.IEnumerator RecordView()
    {
        // Save a short sequence of actual client game frames. The frame IDs
        // tie each unedited image to its passenger transform sample.
        string path=Output();
        var wait=new WaitForEndOfFrame();
        int stillShots=0,lineShots=0,turnShots=0;
        Texture2D view=null;
        while(!done&&errors==0)
        {
            yield return wait;
            if(paused||frames<30||done||lastFrame!=Time.frameCount)continue;
            bool rest=travel<1&&(!aisle||action==12)&&stillShots<2,straight=fastLine>30&&fastTurn==0&&lineShots<18,turning=fastTurn>25&&turnShots<26;
            if(!rest&&!straight&&!turning)continue;
            if(!view||view.width!=Screen.width||view.height!=Screen.height)
            {
                if(view)Destroy(view);
                view=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            }
            view.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0,false);
            var which=rest?"Park":straight?"Fast":"Bank";
            File.WriteAllBytes(Path.Combine(path,which+"-"+lastFrame.ToString("D6")+".jpg"),view.EncodeToJPG(93));
            if(rest)stillShots++;else if(straight)lineShots++;else turnShots++;
        }
        if(view)Destroy(view);
    }
    void PilotMeasure(ScriptableRenderContext context,Camera cam)
    {
        if(!a||!seated||!team||!cam||lastPilot==Time.frameCount||action<3||action>4||!piloting||errors!=0)return;
        try
        {
            if(!FindFresh()||(aisle&&!Standing))return;
            lastPilot=Time.frameCount;
            var aircraft=a.transform;
            float body=0,player=0,cargo=0;
            for(int i=0;i<12;i++)
            {
                var place=aircraft.InverseTransformPoint(i<6?team.Members[i].Part.transform.position:fresh[i-6].root.position);
                if(pilotFrames==0)basePositions[i]=place;
                float shift=Mm(basePositions[i],place);
                if(i==activeIndex)player=shift;
                else if(i<6)body=Mathf.Max(body,shift);
                else cargo=Mathf.Max(cargo,shift);
            }
            float kph=a.rb.linearVelocity.magnitude*3.6f;
            float bank=Mathf.DeltaAngle(0f,aircraft.eulerAngles.z);
            pilotFrames++;
            if(kph<220)return;
            pilotShift=Mathf.Max(pilotShift,body);pilotOtherShift=Mathf.Max(pilotOtherShift,cargo);
            pilotPlayerShift=Mathf.Max(pilotPlayerShift,player);
            pilotCSV.Add(FormattableString.Invariant($"{lastPilot},{kph:F1},{bank:F1},{body:F3},{cargo:F3},{player:F3},{Standing}"));
        }catch(Exception e){Fail(e);}
    }
    void Measure(ScriptableRenderContext context,Camera cam)
    {
        if(done||paused||errors!=0||!seated||!team||!a||!cam||cam!=VcsView.Camera||!VcsView.Seated||Time.frameCount==lastFrame)return;
        try{Frame(cam);}catch(Exception ex){Fail(ex);}
    }
    float parkedYaw;
    int seen,stationaryAfter;
    void Frame(Camera cam)
    {
        if(riders.Count!=5||riders.Any(r=>!r.head||!r.spine||!r.root||!r.head.gameObject.activeInHierarchy))
        {
            if(!Collect()){note="Finding all 5 active head and spine rigs, found "+riders.Count;return;}
            frames=0;note="";
        }
        if(fast&&!FindFresh()){note="Finding other six passengers, found "+fresh.Count;return;}
        var carrier=a.transform;
        var view=cam.transform;
        var now=a.GlobalPosition();
        float stamp=Time.unscaledTime,yaw=carrier.eulerAngles.y;
        frames++;
        if(frames==1){home=now;parkedYaw=yaw;}
        // Turn the guest's look input once, while parked. No forced camera
        // motion during any sample. Use the centermost pair on the far bench.
        if(frames==10)
        {
            var facing=team.Members[VcsLink.Index].Part.transform;
            var near=riders.Where(r=>facing.InverseTransformPoint(r.root.position).z>.4f).ToArray();
            if(near.Length>=2||aisle&&near.Length>=1)
            {
                Vector3 center=Vector3.zero;
                foreach(var r in near)center+=Vector3.Lerp(r.spine.position,r.head.position,.63f);
                center/=near.Length;
                if(aisle)
                {
                    var vantage=view.position;
                    var deck=a.transform;
                    float bench=deck.InverseTransformPoint(facing.position).x;
                    int sign=Vector3.Dot(view.forward,deck.right)>=0?1:-1;
                    float side=Mathf.Abs(bench)>.26f?-Mathf.Sign(bench):sign;
                    var edgeA=riders.Where(r=>deck.InverseTransformPoint(r.root.position).x*side>0)
                        .OrderBy(x=>(x.root.position-vantage).sqrMagnitude).First();
                    var edgeB=fresh.Where(r=>deck.InverseTransformPoint(r.root.position).x*side>0)
                        .OrderBy(x=>(x.root.position-vantage).sqrMagnitude).First();
                    center=Vector3.Lerp(Vector3.Lerp(edgeA.spine.position,edgeA.head.position,.63f),
                        Vector3.Lerp(edgeB.spine.position,edgeB.head.position,.63f),.5f);
                }
                else if(fast)
                {
                    var more=fresh.Where(r=>facing.InverseTransformPoint(r.root.position).z>.4f)
                        .OrderBy(r=>(r.root.position-facing.position).sqrMagnitude).ToArray();
                    if(more.Length>0)center=Vector3.Lerp(center,Vector3.Lerp(more[0].spine.position,more[0].head.position,.63f),.68f);
                }
                var dir=view.InverseTransformPoint(center);
                Vcs.Yaw+=Mathf.Clamp(Mathf.Atan2(dir.x,dir.z)*Mathf.Rad2Deg,aisle?-135:-60,aisle?135:60);
                Vcs.Pitch=Mathf.Clamp(Vcs.Pitch-Mathf.Atan2(dir.y,new Vector2(dir.x,dir.z).magnitude)*Mathf.Rad2Deg,-35,35);
            }
        }
        float dt=stamp-lastTime;
        bool sample=frames>25&&dt>.0001f;
        travel=ParaFlight.Horizontal(now-home).magnitude;
        yawRange=Mathf.Max(yawRange,Mathf.Abs(Mathf.DeltaAngle(parkedYaw,yaw)));
        if(dt>0)
        {
            speed=ParaFlight.Horizontal(now-last).magnitude/dt;
            yawRate=Mathf.DeltaAngle(lastYaw,yaw)/dt;
        }
        lastFrame=Time.frameCount;lastTime=stamp;lastYaw=yaw;last=now;
        if(!a.IsLanded()&&travel>60&&yawRange>12&&speed<1f&&Mathf.Abs(yawRate)<1f)stationaryAfter++;else stationaryAfter=0;
        Stats bucket=travel<1f&&a.IsLanded()?still:
            !a.IsLanded()&&travel>=60&&yawRange>5?turn:
            !a.IsLanded()&&travel>=60?cruise:null;
        string phase=bucket==still?"park":bucket==cruise?"cruise":bucket==turn?"yaw":"transition";
        Vector3 eye=carrier.InverseTransformPoint(view.position);
        Quaternion eyeRotation=Quaternion.Inverse(carrier.rotation)*view.rotation;
        seen=0;
        int unclaimedSeen=0;
        bool atSpeed=fast&&travel>280&&speed>65f&&!a.IsLanded();
        float roll=Mathf.Abs(Mathf.DeltaAngle(0f,carrier.eulerAngles.z));
        maxBank=Mathf.Max(maxBank,roll);
        if(atSpeed){if(yawRange<5)fastLine++;else fastTurn++;}
        foreach(var rider in fast?riders.Concat(fresh):riders.AsEnumerable())
        {
            var root=rider.root;
            Vector3 h=rider.head.position,s=rider.spine.position;
            var hv=cam.WorldToViewportPoint(h);var sv=cam.WorldToViewportPoint(s);
            var p=new Pose{eye=eye,eyeRotation=eyeRotation,root=carrier.InverseTransformPoint(root.position),
                head=carrier.InverseTransformPoint(h),spine=carrier.InverseTransformPoint(s),
                headEye=view.InverseTransformPoint(h),spineEye=view.InverseTransformPoint(s),
                headBone=root.InverseTransformPoint(h),spineBone=root.InverseTransformPoint(s),
                pixel=cam.WorldToScreenPoint(h),visible=InFrame(hv)&&InFrame(sv)};
            var b=rider.old;rider.old=p;
            if(p.visible){if(rider.slot>=6)unclaimedSeen++;else seen++;}
            if(!sample)continue;
            float body=Mm(p.root,b.root),camStep=Mm(p.eye,b.eye),headStep=Mm(p.head,b.head),spineStep=Mm(p.spine,b.spine);
            float bh=Mm(p.headBone,b.headBone),bt=Mm(p.spineBone,b.spineBone);
            float ch=Mm(p.headEye,b.headEye),ct=Mm(p.spineEye,b.spineEye);
            float px=Vector2.Distance(p.pixel,b.pixel),angle=Quaternion.Angle(p.eyeRotation,b.eyeRotation);
            // Rolling metrics use all five occupants, including frames where
            // an outlier moved a head off screen. Pixels only compare in-frame pairs.
            if(atSpeed)
            {
                if(rider.slot>=6)peakRest=Mathf.Max(peakRest,body);
                else peakBody=Mathf.Max(peakBody,body);
                peakEye=Mathf.Max(peakEye,camStep);
                if(p.visible&&b.visible)peakVisible=Mathf.Max(peakVisible,px);
            }
            if(atSpeed&&rider.slot>=6)unclaimed.Add(Mathf.Max(ch,ct));
            if(atSpeed&&p.visible&&b.visible)shiftPx.Add(px);
            if(bucket!=null&&rider.slot<6)
            {
                bucket.root.Add(body);bucket.eye.Add(camStep);bucket.head.Add(headStep);bucket.chest.Add(spineStep);
                bucket.bone.Add(bh);bucket.relative.Add(Mathf.Max(ch,ct));
                if(p.visible&&b.visible)bucket.pixel.Add(px);
            }
            if(csv.Count<48000)csv.Add(FormattableString.Invariant($"{lastFrame},{stamp:F4},{dt:F5},{phase},{rider.slot},{(p.visible?1:0)},{travel:F2},{yaw:F2},{speed:F2},{yawRate:F2},{body:F2},{camStep:F2},{angle:F3},{headStep:F2},{spineStep:F2},{bh:F2},{bt:F2},{ch:F2},{ct:F2},{px:F2},{p.root.x:F4},{p.root.y:F4},{p.root.z:F4},{p.eye.x:F4},{p.eye.y:F4},{p.eye.z:F4},{p.head.x:F4},{p.head.y:F4},{p.head.z:F4},{p.spine.x:F4},{p.spine.y:F4},{p.spine.z:F4},{p.headEye.x:F4},{p.headEye.y:F4},{p.headEye.z:F4},{p.spineEye.x:F4},{p.spineEye.y:F4},{p.spineEye.z:F4}"));
        }
        if(atSpeed&&yawRange>=5&&seen>0&&unclaimedSeen>0)bothVisible++;
        if(sample&&bucket!=null)
        {
            bucket.count++;
            bucket.best=Mathf.Max(bucket.best,seen);
            if(seen>=2)bucket.dual++;
        }
    }
    const string Columns="frame,t_s,dt_s,phase,member,in_view,distance_m,yaw_deg,velocity_mps,yaw_dps,seat_mm,eye_mm,eye_deg,head_mm,spine_mm,head_bone_mm,spine_bone_mm,head_eye_mm,spine_eye_mm,pixels,seat_x,seat_y,seat_z,cam_x,cam_y,cam_z,head_x,head_y,head_z,spine_x,spine_y,spine_z,head_cam_x,head_cam_y,head_cam_z,spine_cam_x,spine_cam_y,spine_cam_z";
    float maxRoot,maxEye,maxRelative;
    void Finish()
    {
        if(done||piloting)return;
        done=true;
        var args=Environment.GetCommandLineArgs();
        int at=Array.FindIndex(args,s=>string.Equals(s,"-logFile",StringComparison.OrdinalIgnoreCase));
        if(at<0||at+1>=args.Length)throw new InvalidOperationException("No Agentic peer log path");
        string folder=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[at+1])),"outputs");
        Directory.CreateDirectory(folder);
        File.WriteAllLines(Path.Combine(folder,"SeatMotion.csv"),new[]{Columns}.Concat(csv));
        string summary="Parked "+still.Read()+"\nStraight "+cruise.Read()+"\nTurning "+turn.Read();
        if(fast)summary+="\nHigh speed "+FormattableString.Invariant($"straight={fastLine} turning={fastTurn} both={bothVisible} max roll={maxBank:F1} other passenger p95 mm={Stats.P95(unclaimed):F2} head p95 pixels={Stats.P95(shiftPx):F2} peaks mm own={peakBody:F3} other={peakRest:F3} eye={peakEye:F3} max visible pixels={peakVisible:F3}");
        Logger.LogInfo(summary);
        File.WriteAllText(Path.Combine(folder,"SeatMotion.txt"),summary);
        maxRoot=Mathf.Max(Stats.P95(cruise.root),Stats.P95(turn.root));
        maxEye=Mathf.Max(Stats.P95(cruise.eye),Stats.P95(turn.eye));
        maxRelative=Mathf.Max(Stats.P95(cruise.relative),Stats.P95(turn.relative));
        passed=still.dual>=20&&cruise.dual>=36&&turn.dual>=36&&travel>=60&&yawRange>=18&&
            (!fast||peakBody<5&&peakRest<5&&peakEye<5&&peakVisible<2&&fastLine>=45&&fastTurn>=40&&bothVisible>=18&&Stats.P95(unclaimed)>=0&&Stats.P95(unclaimed)<5&&Stats.P95(shiftPx)>=0&&Stats.P95(shiftPx)<2)&&
            maxRoot<18&&maxEye<18&&maxRelative<Mathf.Max(28,Stats.P95(still.relative)+18);
    }
    void OnDestroy()
    {
        if(piloting&&fast)RenderPipelineManager.beginCameraRendering-=PilotMeasure;
        if(observing)RenderPipelineManager.beginCameraRendering-=Measure;
        if(piloting&&fast&&pilotCSV.Count>0&&action!=7)
            try{File.WriteAllLines(Path.Combine(Output(),"IbisPilot.csv"),new[]{"frame,speed,bank,seated_mm,other_mm,passenger_mm,standing"}.Concat(pilotCSV));}
            catch(Exception e){Logger.LogWarning(e.Message);}
        if(observing&&!done&&csv.Count>0)try{Finish();}catch(Exception e){Logger.LogWarning(e.Message);}
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>
    {
        {"standing",Standing},{"aisleReady",aisle&&Standing&&action==12&&still.dual>=20},
        {"pilotFrames",pilotCSV.Count},{"pilotPlayerMm",pilotPlayerShift},{"pilotSeatMm",pilotShift},{"pilotOtherMm",pilotOtherShift},
        {"pilotStable",pilotCSV.Count>40&&pilotPlayerShift<5f&&pilotShift<5f&&pilotOtherShift<5f},
        {"ready",ready},{"host",NetworkManagerNuclearOption.i.Server.Active},{"piloting",piloting},{"flightOwner",ready&&a&&a.Player==pilot&&a.LocalSim==piloting},
        {"pilot",VcsTransport.PilotStatus??""},{"offered",VcsTransport.PilotOffer},{"lease",held},
        {"first",firstIndex},{"member",activeIndex},{"switched",switched},{"stood",stood},{"returned",returned},
        {"standPending",requestSeat},{"seated",seated},{"riders",riders.Count},{"visible",seen},{"frames",frames},{"step",action},
        {"peakBody",peakBody},{"peakRest",peakRest},{"peakEye",peakEye},{"peakVisible",peakVisible},
        {"parked",still.dual>=20},{"moving",cruise.dual>=36&&travel>=60&&(!fast||fastLine>=78&&travel>470)},{"turned",turn.dual>=36&&yawRange>=18&&(!fast||fastTurn>=80&&yawRange>=28&&maxBank>=8)},
        {"fresh",fresh.Count},{"both",bothVisible>=18},{"bothFrames",bothVisible},{"fastTurn",fastTurn},{"fastLine",fastLine},{"roll",maxBank},
        {"settled",stationaryAfter>=12},{"travel",travel},{"yaw",yawRange},{"speed",speed},
        {"parkFrames",still.count},{"cruiseFrames",cruise.count},{"yawFrames",turn.count},
        {"parkVisible",still.dual},{"cruiseVisible",cruise.dual},{"yawVisible",turn.dual},
        {"done",done},{"passed",passed},{"rootP95",maxRoot},{"eyeP95",maxEye},{"relativeP95",maxRelative},
        {"note",note??""},{"errors",errors},{"notice",Vcs.Notice??""}
    };
}
