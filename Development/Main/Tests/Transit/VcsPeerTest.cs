using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using Newtonsoft.Json;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Item=NOInfantry.Squads.VcsDeployment.Item;

// Private two-player fixture. The host owns the AFV8. A single handoff of
// the dismounted AI team sets up a private client squad. Both subsequent
// rides require the two players' normal transport request and consent.
[BepInPlugin(Guid,"Private AFV8 passenger transit","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.transitproof";
    const int Rider=0;
    const int Ride=1,Aisle=2,Exit=4;
    static VcsPeerTest self;
    static readonly Type V=typeof(VcsVehicle),D=typeof(VcsDeployment),T=typeof(VcsTransport);
    static FieldInfo pedal;
    Harmony hooks;
    ConfigEntry<int> step;
    Player player,guest;
    SavedAirbase friendly;
    GroundVehicle bus;
    GroundTransportHatch hatch;
    GroundTransportHatch.Mount gate;
    Squad team;
    Member[] original;
    uint teamId,vehicleId,link,station;
    int action,errors,accepts,requests,rides,inside,allSeated,shots,pending,walkSamples,outSamples,inSamples,pulses;
    float parkedSince,stoppedSince,lastLog,actionAt,nextAction,rollingAt,trackingAt,lastSample,clumpSince,settled,measuredSpeed;
    float furthest,walkSpan,exitSpan,entrySpan,maxGap,maxEyeGap,worstStep,minSpacing=99,finalGap,eyeHeight,eyeGap;
    bool host,ready,live,opened,deployed,assigned,retained=true,finished,tracked;
    bool boarding,firstRide,road,manual,aisle,stand,leaving,early,outside,orderedExit;
    bool returning,entering,entered,sit,seatedAgain,pass,aligned;
    bool requested,moveOnEntry;
    string reason="",status="",photoPath,phases="";
    Vector3 here,previous,walkStart,exitStart,entryStart;
    GlobalPosition previousHull,driveOrigin;
    int previousLeg;
    bool Driver=>bus&&VcsVehicle.Local==bus&&VcsVehicle.Seat==VehicleSeat.Driver&&VcsVehicle.Direct;
    bool Controlled=>team&&VcsLink.Active(team,Rider)&&(host?
        guest&&VcsLink.Controller(team)==guest&&VcsLink.Controls(guest,team):
        VcsLink.Local==team&&VcsLink.Index==Rider);
    bool Loaded=>team&&team.Mode==SquadMode.Carried&&team.CarrierId==vehicleId&&GroundTransport.Passenger(bus)==team;
    bool Ground=>team&&team.Mode==SquadMode.Ground&&team.CarrierId==0&&!GroundTransport.Passenger(bus);
    bool Closed=>hatch&&hatch.Fraction<.02f&&!hatch.Passage(out _,out _);
    bool Stopped=>stoppedSince!=0&&Time.time-stoppedSince>.65f;
    bool Cabin=>VcsTransit.Cabin(team,Rider);
    bool Walking=>VcsTransit.Walking(team,Rider);
    bool Feet=>VcsTransit.OnFoot(team,Rider);
    bool PictureReady=>VcsView.Active&&VcsView.Camera&&VcsView.Camera.enabled&&
        VcsView.Camera.nearClipPlane<.14f&&!VcsTransport.Menu&&!DynamicMap.mapMaximized;
    static float Horizontal(Vector3 v)=>Mathf.Sqrt(v.x*v.x+v.z*v.z);
    static TVal Field<TVal>(Type type,string key)=>(TVal)AccessTools.Field(type,key).GetValue(null);
    static TVal Data<TVal>(object value,string key)=>(TVal)AccessTools.Field(value.GetType(),key).GetValue(value);
    static void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        step=Config.Bind("Probe","Step",0,"Private transit action");
        hooks=new Harmony(Guid);
        var read=AccessTools.Method(V,"ReadControls");
        pedal=AccessTools.Field(read.GetParameters()[0].ParameterType,"Input");
        hooks.Patch(AccessTools.Method(AccessTools.Inner(typeof(VcsView),"Bay"),"Mask"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CheckPassengerBodies)));
        hooks.Patch(read,postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Drive)));
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Soldier)));
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var allow=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:allow);
        hooks.Patch(AccessTools.Method(T,"Commands"),transpiler:allow);
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    int benchFrames,aisleFrames,skinErrors;float fastest;
    readonly List<Renderer> skinParts=new List<Renderer>(64);
    // Inspect the rendering state *after* passenger masks apply. On a
    // normal six-person ride the camera can see all five squadmates.
    static void CheckPassengerBodies(Transform[] ___passengers)
    {
        var q=self;
        if(!q||!q.live||q.host||q.errors!=0||!q.firstRide||!q.Loaded||!q.Closed||
            !VcsView.Seated||q.action!=2&&q.action!=3)return;
        bool aisle=q.action==3&&q.Cabin&&q.Walking;
        if(!aisle&&(q.action!=2||q.measuredSpeed<1f))return;
        if(aisle&&q.aisleFrames>=12||!aisle&&q.benchFrames>=8&&q.measuredSpeed<=q.fastest)return;
        int equipped=0;
        foreach(var rider in ___passengers)
        {
            if(!rider||!rider.gameObject.activeInHierarchy)continue;
            rider.GetComponentsInChildren(false,q.skinParts);
            bool body=false,gear=false;
            foreach(var r in q.skinParts)
            {
                if(!r||!r.enabled||r.forceRenderingOff)continue;
                if(r.name=="Ibis animated native body")body=true;
                if(r.name=="Ibis fitted equipment"||r.name=="Ibis soldier head")gear=true;
            }
            if(body!=gear)q.skinErrors++;
            if(body&&gear)equipped++;
        }
        if(equipped==5)
        {
            if(aisle)q.aisleFrames++;
            else {q.benchFrames++;q.fastest=Mathf.Max(q.fastest,q.measuredSpeed);}
        }
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    // The minimized runner has no OS focus. Retain pause, map and menu gates.
    static IEnumerable<CodeInstruction> AllowFrameworkKeys(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    void Fail(Exception ex)
    {
        if(errors++!=0)return;
        reason=ex.GetBaseException().Message;
        Logger.LogError(reason+" "+Trace()+"\n"+ex);
    }
    bool StartHere()
    {
        if(!Catalog.Ready||!GameManager.GetLocalPlayer<Player>(out player)||!player||!player.HQ||
           !player.Aircraft||player.Aircraft.disabled||player.AircraftSpawnPending||!player.Aircraft.IsLanded()||
           !player.Aircraft.rb||player.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return false;
        host=NetworkManagerNuclearOption.i.Server.Active;
        if(parkedSince==0)parkedSince=Time.unscaledTime;
        if(Time.unscaledTime-parkedSince<2f)return false;
        if(!host)return true;
        guest=FindObjectsOfType<Player>().FirstOrDefault(p=>p&&p!=player&&p.HQ==player.HQ&&p.Aircraft);
        friendly=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&!b.Disabled&&b.Airbase&&!b.Airbase.disabled&&
            !b.Airbase.AttachedAirbase&&b.CaptureRange>=60f&&b.Airbase.CurrentHQ==player.HQ)
            .OrderBy(b=>(b.Center.ToLocalPosition()-player.Aircraft.transform.position).sqrMagnitude).FirstOrDefault();
        return guest&&friendly!=null;
    }
    void Order()
    {
        Check(host&&Field<uint>(D,"pending")==0,"Deployment writer busy");
        var cart=Field<List<Item>>(D,"cart");
        cart.Clear();
        var item=new Item{Team=0,Carrier=3};
        Check(item.Valid()&&VcsDeployment.Chassis(item.Hull).jsonKey=="AFV8_IFV","Expected loaded AFV8 IFV");
        cart.Add(item);
        AccessTools.Field(D,"site").SetValue(null,friendly);
        AccessTools.Field(D,"join").SetValue(null,false);
        AccessTools.Method(D,"Send").Invoke(null,null);
    }
    bool Resolve()
    {
        if(host)
        {
            if(action==0)return false;
            var ids=Field<List<uint>>(D,"group");
            status=Field<string>(D,"status")??"";
            if(ids.Count!=1)return false;
            teamId=ids[0];
        }
        foreach(var s in Squad.Live)
        {
            if(!s||!s.Initialized||!s.Vehicle||s.Vehicle.HQ.Value!=player.HQ||s.Mode!=SquadMode.Carried||
                s.AliveCount!=6||s.Spec.Key!="RIFLE_SQUAD"||host&&s.Vehicle.persistentID.Id!=teamId)continue;
            var carrier=GroundTransport.Carrier(s.CarrierId);
            if(!carrier||!carrier.rb||carrier.definition.jsonKey!="AFV8_IFV"||GroundTransport.Passenger(carrier)!=s||
                !carrier.TryGetComponent<GroundTransportHatch>(out hatch)||!carrier.TryGetComponent<MeshCollider>(out var hull)||!hull.sharedMesh)continue;
            team=s;bus=carrier;original=s.Members.ToArray();
            teamId=team.Vehicle.persistentID.Id;vehicleId=bus.persistentID.Id;
            gate=GroundTransportHatch.Placement(bus,hull);
            Logger.LogInfo($"AFV8 {vehicleId}, six riflemen {teamId}, hatch {gate.Sill:F2}, {gate.Width:F2} x {gate.Height:F2}");
            return true;
        }
        return false;
    }
    void Crew(string name)
    {
        var args=new object[]{Field<object>(V,"mine"),(byte)AccessTools.Field(V,name).GetRawConstantValue(),teamId,false};
        status=(string)AccessTools.Method(V,"CrewCommand").Invoke(null,args);
        Check((bool)args[3],name+" refused: "+status);
    }
    static void Drive(object __0)
    {
        var q=self;
        if(!q||!q.host||!q.live||VcsVehicle.Local!=q.bus||VcsVehicle.Seat!=VehicleSeat.Driver)return;
        var i=(VehicleIntent)pedal.GetValue(__0);
        bool go=q.action==5&&q.errors==0&&Time.time-q.actionAt<6f&&q.furthest<18f&&q.Loaded&&q.Closed;
        i.AutoDrive=false;i.Turn=0;i.Throttle=go?.70f:0f;i.Brake=!go;
        pedal.SetValue(__0,i);
    }
    void SetupHost()
    {
        if(action==2&&!deployed)
        {
            if(!Driver)return;
            if(!opened&&Stopped&&Closed){Crew("OpenRear");opened=true;return;}
            if(opened&&Stopped&&hatch.Fraction>.98f){Crew("DeployRear");deployed=true;}
        }
        if(action==3&&!assigned)
        {
            Check(Driver&&Ground&&Closed&&guest&&deployed,"Initial unload incomplete");
            VcsDeployment.AssignPassenger(team,guest);
            assigned=VcsDeployment.PassengerOwner(team,guest)&&SquadOwnership.CanCommand(team,guest);
            Check(assigned,"Could not assign the initial dismounted squad to the guest");
        }
        if(Driver)
        {
            var id=Data<uint>(Field<object>(V,"mine"),"Token");
            if(station==0)station=id;
            Check(id!=0&&station==id,"Driver token changed");
        }
        else Check(station==0,"Host lost the driver station");
    }
    void CallDriver()
    {
        if(requested||!Ground||!Stopped||!Closed||Time.unscaledTime<nextAction)return;
        if(!VcsTransport.Menu)
        {
            if(VcsTransport.CommandLabel(team)=="MY RIDE")return;
            VcsTransport.RequestMenu(team);nextAction=Time.unscaledTime+.26f;return;
        }
        if(Field<uint>(T,"pending")!=0||Field<uint>(T,"quote")==0||Time.unscaledTime<Field<float>(T,"actionAt"))return;
        int choice=(int)AccessTools.Method(T,"FindNearest").Invoke(null,new object[]{false});
        var list=Field<IList>(T,"choices");
        Check(choice>=0&&choice<list.Count&&Data<bool>(list[choice],"Player"),"No player driver in transport catalogue");
        AccessTools.Field(T,"line").SetValue(null,0);
        AccessTools.Method(T,"Choose").Invoke(null,null);
        requested=true;requests++;
    }

    // Exercise the real VcsLink client writer. A single frame's Reload edge
    // becomes the reliable edge counter carried by subsequent input samples.
    static bool Soldier(ref VcsInput __result)
    {
        var q=self;
        if(!q||q.host||!q.live||VcsLink.Local!=q.team||VcsLink.Index!=Rider)return true;
        var x=new VcsInput{Yaw=Vcs.Yaw,Pitch=0,Slot=VcsKit.Slot};
        try
        {
            if(q.errors==0&&!q.finished&&!VcsTransport.Menu)q.Axes(ref x);
            // The camera stores mouse yaw relative to the bench. Input yaw is
            // the world bearing, so apply only the missing look delta.
            if(VcsView.Seated&&VcsView.Camera)
            {
                float look=VcsView.Camera.transform.eulerAngles.y;
                if(q.action==2&&q.Loaded)
                    x.Yaw=Mathf.MoveTowardsAngle(look,Heading(q.bus.transform.forward)+39f,90f*Time.deltaTime);
                else if(!q.Walking||q.sit)x.Yaw=look;
                Vcs.Yaw=Mathf.Repeat(Vcs.Yaw+Mathf.DeltaAngle(look,x.Yaw),360);
            }
            else Vcs.Yaw=x.Yaw;
            Vcs.Pitch=x.Pitch;
        }
        catch(Exception ex){q.Fail(ex);}
        __result=x;
        return false;
    }
    void Axes(ref VcsInput x)
    {
        var forward=bus.transform.forward;
        if(action==3&&Loaded)
        {
            if(!Walking&&!stand){stand=true;x.Reload=true;pulses++;return;}
            if(!Walking)return;
            x.Yaw=Heading(forward);x.Pitch=7f;
            // Do not fast-forward the aisle. Turn back only after travelling
            // under the user's movement input and receiving the authoritative pose.
            if(here.z<1.38f||walkSpan<.33f)x.Y=1;
        }
        else if(action==4)
        {
            x.Yaw=Heading(-forward);x.Pitch=13f;
            if(team.Mode==SquadMode.Deploying||Ground)
            {
                if(Feet&&here.z< -1.35f)
                {
                    // Clear the shared landing at the foot of the ramp.
                    var lane=bus.transform.TransformDirection(new Vector3(-1.6f-here.x,0,-3.4f-here.z));
                    if(Horizontal(lane)>.44f&&here.z> -3.72f)
                    {x.Yaw=Heading(lane);x.Y=1;}
                }
                else x.Y=1;
            }
        }
        else if(action==5&&team.Mode==SquadMode.Boarding&&!sit)
        {
            // Approach remains under native squad control until near the sill.
            if(!moveOnEntry&&Horizontal(here)<=3.25f)moveOnEntry=true;
            if(!moveOnEntry)return;
            var target=bus.transform.TransformDirection(new Vector3(-here.x,0,.22f-here.z));
            x.Yaw=Heading(here.z<-.30f?target:forward);x.Pitch=6;
            if(Cabin&&here.z>.39f&&entrySpan>.32f)
            {x.Reload=true;sit=true;pulses++;}
            else x.Y=1;
        }
    }
    static float Heading(Vector3 axis)=>Mathf.Repeat(Mathf.Atan2(axis.x,axis.z)*Mathf.Rad2Deg,360f);
    void BeginStep()
    {
        action=step.Value;actionAt=Time.time;nextAction=0;
        Logger.LogInfo("Transit step "+Trace());
        if(action==90)
        {
            Check(pass,"Final checks had not settled");
            finished=true;return;
        }
        if(host)
        {
            switch(action)
            {
                case 1: Order();break;
                case 2: VcsVehicle.Take(bus,VehicleSeat.Driver);break;
                case 3: break;
                case 4: case 7:
                    Check(Driver&&Controlled&&VcsTransport.PilotOffer,"Missing authorized rider offer");
                    VcsTransport.PilotReply(true);accepts++;break;
                case 5:
                    Check(Driver&&Controlled&&Loaded&&Closed&&firstRide,"Drive before first ride");
                    driveOrigin=bus.transform.position.ToGlobalPosition();tracked=true;break;
                case 6:break;
                default:throw new InvalidOperationException("Unknown driver step");
            }
        }
        else switch(action)
        {
            case 1:break;
            case 2: case 5:
                Check(Controlled&&Ground,"Customer needs individual control on foot");
                requested=false;break;
            case 3:Check(Controlled&&Loaded&&Closed&&road,"Stand before the moving cabin sample");break;
            case 4:Check(Controlled&&Loaded&&Cabin&&aisle,"Passenger not standing in the aisle");break;
            default:throw new InvalidOperationException("Unknown passenger step");
        }
    }
    void Client()
    {
        if(action==1&&!Controlled&&!VcsLink.Pending&&Time.unscaledTime>=nextAction)
        {
            VcsLink.Take(team,Rider);nextAction=Time.unscaledTime+1f;
        }
        if(action==2||action==5)CallDriver();
        if(action==4&&!orderedExit&&Time.time-actionAt>.42f&&Loaded&&Stopped&&VcsJourney.AtRest)
        {
            VcsOrders.Use(team);
            orderedExit=true;
        }
        if(photoPath!=null&&File.Exists(photoPath+".png")&&File.Exists(photoPath+".json"))
        {shots|=pending;pending=0;photoPath=null;}
    }
    void Motion()
    {
        var world=bus.transform.position.ToGlobalPosition();
        if(trackingAt==0){previousHull=world;trackingAt=Time.time;}
        float dt=Time.time-trackingAt;
        if(dt>=.18f)
        {
            measuredSpeed=Mathf.Sqrt((world-previousHull).sqrMagnitude)/dt;
            previousHull=world;trackingAt=Time.time;
        }
        if(tracked)furthest=Mathf.Max(furthest,Mathf.Sqrt((world-driveOrigin).sqrMagnitude));
        if(measuredSpeed>=.35f||bus.rb.linearVelocity.sqrMagnitude>.36f)stoppedSince=0;
        else if(stoppedSince==0)stoppedSince=Time.time;
        if(!firstRide||!Loaded||Walking||!Closed||measuredSpeed<1f){rollingAt=0;return;}
        if(rollingAt==0)rollingAt=Time.time;
        if(Time.time-rollingAt<.25f)return;
        if(host){road|=Driver&&tracked&&furthest>1.2f;return;}
        if(!PictureReady||!VcsView.Seated)return;
        var eye=bus.transform.InverseTransformPoint(VcsView.Camera.transform.position)-gate.Sill;
        if(Mathf.Abs(eye.x)>.95f||eye.y<.35f||eye.y>1.92f||eye.z<-.15f||eye.z>2.65f)return;
        // Capture at road speed on the way out, with a fallback for
        // different chassis acceleration and network frame spacing.
        if(measuredSpeed<6f&&Time.time-rollingAt<1.6f)return;
        road=true;
        Picture(Ride,"Transit-01-Moving");
    }
    void Passenger()
    {
        if(link==0)
        {
            if(!Controlled)return;
            link=VcsLink.Assignment(team);
            Check(link!=0,"Empty passenger assignment");
        }
        retained&=Controlled&&VcsLink.Assignment(team)==link&&
            VcsLink.ControlledMember(team)==Rider&&(!host||Driver&&VcsDeployment.PassengerOwner(team,guest));
        Check(retained,$"Control lost driver={Driver} controlled={Controlled} passenger={VcsLink.Assignment(team)}/{link} index={VcsLink.ControlledMember(team)} owner={VcsDeployment.PassengerOwner(team,guest)}");
        if(team.Mode==SquadMode.Boarding)
        {
            boarding=true;
            var p=team.Boarding?.Phases;
            if(p!=null)
            {
                phases=string.Join(",",p);
                inside=p.Count(n=>n==4);
                if(host&&inside==6)allSeated|=outside?2:1;
            }
            if(outside)returning=true;
        }
        if(Loaded&&boarding&&Closed)
        {
            if(host)Check(VcsTransport.Transporting(bus,team,player),"Driver lost this transfer's consent");
            boarding=false;rides++;
            if(rides==1)
            {
                firstRide=true;
                walkStart=here;
                if(!host){driveOrigin=bus.transform.position.ToGlobalPosition();tracked=true;}
            }
            else if(rides==2)seatedAgain=true;
        }
        if(!firstRide)return;
        if(Loaded&&!outside&&Walking&&Cabin)
        {
            if(!manual){manual=true;walkStart=here;}
            walkSamples++;
            walkSpan=Mathf.Max(walkSpan,here.z-walkStart.z);
            if(walkSamples>=3&&walkSpan>.31f&&Mathf.Abs(here.x)<.45f)
            {
                if(host)aisle=true;
                else if(PictureReady&&VcsView.Seated&&eyeGap<.70f&&
                    Vector3.Dot(VcsView.Camera.transform.forward,bus.transform.forward)>.70f)
                {aisle=true;Picture(Aisle,"Transit-02-Aisle");}
            }
        }
        if(team.Mode==SquadMode.Deploying)
        {
            if(!leaving){leaving=true;exitStart=here;}
            if(Walking||Feet)
            {
                outSamples++;
                exitSpan=Mathf.Max(exitSpan,exitStart.z-here.z);
                if(!host&&PictureReady&&exitSpan>.32f&&here.z<.64f&&here.z> -1.70f&&hatch.Fraction>.85f&&
                    Vector3.Dot(VcsView.Camera.transform.forward,-bus.transform.forward)>.65f)
                    Picture(Exit,"Transit-03-Ramp");
            }
            if(Feet&&team.Deployment!=null&&Enumerable.Range(1,5).Any(i=>!team.Deployment.Outside(i)))early=true;
        }
        if(leaving&&Ground&&Closed&&Feet&&team.Members.All(m=>m.Hitbox.enabled)&&finalGap>.30f)outside=true;
        if(returning&&team.Mode==SquadMode.Boarding&&Walking)
        {
            if(!entering){entering=true;entryStart=here;}
            entrySpan=Mathf.Max(entrySpan,here.z-entryStart.z);
            inSamples++;
            if(Cabin&&here.z>.26f&&team.Boarding?.Phases!=null&&
                Enumerable.Range(1,5).Any(i=>team.Boarding.Phases[i]!=4))entered=true;
        }
        if(seatedAgain&&Loaded&&Closed&&!Walking&&(!host?VcsView.Seated:Driver))
        {
            if(settled==0)settled=Time.time;
            if(Time.time-settled>1.15f)
                pass=retained&&rides==2&&road&&manual&&aisle&&leaving&&outside&&entering&&entered&&
                    aligned&&legMask==7&&walkSamples>=3&&outSamples>=3&&inSamples>=3&&exitSpan>1f&&entrySpan>.32f&&
                    (host?accepts==2&&allSeated==3&&early:requests==2&&stand&&sit&&pulses==2&&shots==7&&benchFrames>=3&&aisleFrames>=2&&skinErrors==0);
        }
        else settled=0;
    }

    int partials,legMask,alignmentMask;
    float sampleGap;
    void Inspect()
    {
        var feet=VcsLink.MemberFeet(team,Rider);
        here=bus.transform.InverseTransformPoint(feet)-gate.Sill;
        int leg=Walking&&Loaded&&!outside?1:Walking&&team.Mode==SquadMode.Deploying?2:
            Walking&&team.Mode==SquadMode.Boarding&&outside?4:0;
        if(!host&&PictureReady)
        {
            var offset=VcsView.Camera.transform.position-feet;
            eyeHeight=offset.y;eyeGap=Horizontal(offset);
        }
        if(leg!=0)
        {
            sampleGap=Vector3.Distance(feet,team.Members[Rider].Part.transform.position);
            maxGap=Mathf.Max(maxGap,sampleGap);
            if(!host)maxEyeGap=Mathf.Max(maxEyeGap,eyeGap);
            // Require agreement with both the authoritative model and the real
            // first-person view on each leg. Allow interpolation to settle.
            if(sampleGap<.65f&&(host||PictureReady&&eyeGap<.72f&&eyeHeight>.32f&&eyeHeight<2.1f))
                alignmentMask|=leg;
            aligned=alignmentMask==7;
            if(leg==previousLeg)
            {
                var advance=(here.z-previous.z)*(leg==2?-1:1);
                float diff=Vector3.Distance(here,previous);
                float dt=Time.time-lastSample;
                worstStep=Mathf.Max(worstStep,diff);
                if(host)Check(diff<1.17f+4f*dt,"Instant passenger relocation in the aisle or ramp");
                if(advance>.008f&&advance<.70f+dt*2&&++partials>=2)legMask|=leg;
            }
        }
        if(leg!=previousLeg)partials=0;
        previousLeg=leg;previous=here;lastSample=Time.time;
        finalGap=99;
        if(link==0||Loaded)return;
        // The native bay intentionally hides already seated passengers at
        // a common origin. Only compare actual walkers in the queue or lane.
        var members=team.Members;
        for(int i=0;i<6;i++)for(int j=i+1;j<6;j++)
        {
            if(!Ground&&(!members[i].Model.LOD.enabled||!members[j].Model.LOD.enabled))continue;
            var a=members[i].Part.transform.position;var b=members[j].Part.transform.position;
            if(!Ground&&((bus.transform.InverseTransformPoint(a)-gate.Sill).z>0||
                (bus.transform.InverseTransformPoint(b)-gate.Sill).z>0))continue;
            finalGap=Mathf.Min(finalGap,Vector3.Distance(a,b));
        }
        minSpacing=Mathf.Min(minSpacing,finalGap);
        if(finalGap>=.22f)clumpSince=0;
        else if(clumpSince==0)clumpSince=Time.time;
        else Check(Time.time-clumpSince<(host?1.5f:2.2f),"Soldiers overlapped outside the ramp");
    }
    void LateUpdate()
    {
        if(!self||errors>0||finished||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!ready){ready=StartHere();return;}
            if(step.Value!=action)BeginStep();
            if(finished)return;
            if(!live){live=Resolve();return;}
            Check(bus&&team&&hatch&&bus.rb&&!bus.disabled&&team.Vehicle&&!team.Vehicle.disabled&&
                team.Vehicle.persistentID.Id==teamId&&bus.persistentID.Id==vehicleId&&
                team.AliveCount==6&&team.Members.SequenceEqual(original),"Assigned IFV or one of its original members lost");
            Motion();
            if(host)SetupHost();else Client();
            Inspect();Passenger();
            if(Time.unscaledTime>=lastLog)
            {
                lastLog=Time.unscaledTime+3f;
                Logger.LogInfo("Transit "+Trace());
            }
        }
        catch(Exception ex){Fail(ex);}
    }
    string Trace()=>$"{(host?"driver":"rider")} action={action} mode={team?.Mode} vehicle={vehicleId} team={teamId} lease={link}"+
        $" speed={measuredSpeed:F2} gate={(hatch?hatch.Fraction:0):F2} feet={here:F2} eyes={eyeHeight:F2}/{eyeGap:F2}"+
        $" body={benchFrames}/{aisleFrames}/{skinErrors} legs={legMask}/{alignmentMask} boarding=[{phases}] shots={shots} rides={rides} status={status} notice={Vcs.Notice}";
    public Dictionary<string,object> AgenticState()=>new(){
        {"ready",ready},{"live",live},{"host",host},{"action",action},{"teamId",teamId},{"vehicleId",vehicleId},
        {"driver",Driver},{"controlled",Controlled},{"retained",retained},{"link",link},{"station",station},
        {"offer",host&&VcsTransport.PilotOffer&&Field<uint>(T,"pending")==0&&Time.unscaledTime>=Field<float>(T,"actionAt")},{"requests",requests},{"accepts",accepts},{"assigned",assigned},
        {"mode",team?team.Mode.ToString():""},{"hatch",hatch?hatch.Fraction:0},{"closed",Closed},
        {"stopped",Stopped},{"ground",Ground&&Closed&&Stopped},{"speed",measuredSpeed},{"distance",furthest},
        {"firstRide",firstRide},{"rides",rides},{"moving",road},{"walk",live&&Walking},{"cabin",live&&Cabin},
        {"manual",manual},{"aisle",aisle},{"walkSpan",walkSpan},{"walkSamples",walkSamples},
        {"leaving",leaving},{"early",early},{"outside",outside},{"exitSpan",exitSpan},{"outSamples",outSamples},
        {"returning",returning},{"entering",entering},{"entered",entered},{"entrySpan",entrySpan},{"inSamples",inSamples},
        {"phases",phases},{"inside",inside},{"allSeated",allSeated},{"seatedAgain",seatedAgain},
        {"pulses",pulses},{"shots",shots},{"eyeHeight",eyeHeight},{"maxEyeGap",maxEyeGap},
        {"benchFrames",benchFrames},{"aisleFrames",aisleFrames},{"skinErrors",skinErrors},{"fastest",fastest},
        {"maxModelGap",maxGap},{"alignment",alignmentMask},{"steps",legMask},{"worstStep",worstStep},
        {"near",finalGap},{"minSpacing",minSpacing},{"x",here.x},{"y",here.y},{"z",here.z},
        {"pass",pass},{"finished",finished},{"errors",errors},{"reason",reason},{"trace",Trace()}
    };

    // Use the ordinary local camera and the framework's screenshot writer.
    // The trigger is tied to live movement rather than a later scenario poll.
    void Picture(int bit,string name)
    {
        if(host||photoPath!=null||(shots&bit)!=0)return;
        var runner=Chainloader.PluginInfos["com.baanish.nuclearoption.agenticframework"].Instance;
        var t=runner.GetType();
        var run=(string)AccessTools.Field(t,"runDir").GetValue(runner);
        var trace=AccessTools.Field(t,"trace").GetValue(runner);
        var write=(Action<JsonTextWriter,Dictionary<string,string>>)AccessTools.Field(t,"writeSample").GetValue(runner);
        Action<JsonTextWriter> read=w=>write(w,null);
        var args=new Dictionary<string,string>{{"name",name},{"hide_chat","true"}};
        var reply=(Dictionary<string,object>)AccessTools.Method("NoAgenticFramework.Act:Screenshot")
            .Invoke(null,new object[]{args,runner,run,trace,read});
        Check(reply.TryGetValue("accepted",out var ok)&&true.Equals(ok),"Screenshot rejected "+name);
        pending=bit;photoPath=Path.Combine(run,"shots",name);
        Logger.LogInfo(name+" "+Trace());
    }
}
