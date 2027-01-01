using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin("leo.vcs.wingcheck","Lancet pilot check","1.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Id="leo.vcs.wingcheck";
    static VcsPeerTest self;
    ConfigEntry<int> action;
    Harmony hooks;
    Squad team;
    VcsFpv.Flight F=>VcsFpv.Find(team);
    bool Own=>team&&VcsLink.Local==team&&VcsLink.Index>=0;
    int step,errors,blasts,views,heat,pilotFrame=-1;
    KeyCode edge;
    float stable,at,retry,logAt;
    string reason="";
    bool bank,power,glide,turned,neutral=true,camera,live,denied,staleDenied;
    bool duplicate,leak,observed,linked,secondSeen,secondSteered;
    bool hiddenHands;
    static bool Inspecting=>self&&self.step==8&&self.Own&&!VcsScout.Open&&self.F?.Active==true&&self.F.Airframe;
    uint first,last,firstLease;
    bool Retired=>last!=0&&(!new PersistentID{Id=last}.TryGetUnit(out var unit)||!unit||unit.disabled);
    bool Ready=>team&&team.Fpv!=null&&team.Fpv.Wing&&team.Fpv.Maximum==2&&VcsFpv.Maximum(team)==2&&
        VcsFpv.Payload&&team.AliveCount==3&&team.Members.Length==3&&team.Members[2].Role==Role.Manpads&&
        team.Members[2].Secondary is MissileLauncher;

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        action=Config.Bind("Probe","Step",0,"Scenario action.");
        hooks=new Harmony(Id);
        // Replace only the receiver's device reads. Calls below go through the
        // normal pilot, Mirage request, server validation and flight stepping.
        foreach(var method in typeof(VcsFpv).GetMethods(AccessTools.all)
            .Where(m=>m.Name=="Pilot"||m.Name.Contains("<Pilot>"))
            .Concat(new[]{AccessTools.Method(typeof(VcsScout),"Commands"),AccessTools.Method(typeof(KitNumbers),"Pressed"),
                AccessTools.PropertyGetter(typeof(TacticalInput),"DroneThermalPressed")}))
            hooks.Patch(method,transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(Missile),"Detonate"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Blast)));
        hooks.Patch(AccessTools.Method(typeof(VcsFpv),"Receive"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Report)));
        hooks.Patch(AccessTools.Method(typeof(VcsFpv),"Pilot"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Polled)));
        hooks.Patch(AccessTools.Method(typeof(VcsScout),"Camera"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Photograph)));
        hooks.Patch(AccessTools.Method(typeof(VcsHands),"Tick",new[]{typeof(Member),typeof(Camera),typeof(bool)}),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Hands)));
        hooks.Patch(AccessTools.Method(typeof(Vcs),"OnGUI"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Overlay)));
    }
    void OnDestroy(){hooks?.UnpatchSelf();self=null;}
    static void Polled(){if(self)self.pilotFrame=Time.frameCount;}
    static void Report(byte[] __0)
    {
        if(!self||!self.team||self.team.Server||__0==null||__0.Length!=VcsFpv.FlyingReportSize)return;
        if(self.step==0)self.leak=true;
        if(self.Own&&self.F?.Active==true&&self.F.FlightId==2)
            self.linked|=BitConverter.ToUInt32(__0,__0.Length-4)==VcsLink.Assignment(self.team)&&self.F.Lease==VcsLink.Assignment(self.team);
    }
    // The single-player capture briefly closes goggles so the real native model
    // is visible. This inspection camera exists only in the probe, not the mod.
    static void Hands(ref bool __2)
    {
        if(!Inspecting)return;
        // Use the ordinary hidden-hands path. This also stows the rifle glass.
        __2=false;
        self.hiddenHands=true;
    }
    static bool Overlay()=>!Inspecting;
    static void Photograph(CameraStateManager __0,ref bool __result)
    {
        if(!Inspecting)return;
        var aircraft=self.F.Airframe.transform;
        var at=aircraft.position;
        // Looking down a diagonal of the X hides two of the wings. Stay close
        // to the port side, forward of the nose, with a longer lens so the
        // propeller and rear panels stay legible. Roll with the airframe.
        var eye=at-aircraft.right*4.5f+aircraft.forward*2.88f+aircraft.up*.27f;
        var view=Quaternion.LookRotation(at-eye,aircraft.up)*Quaternion.Euler(0,0,-9);
        __0.transform.SetPositionAndRotation(eye,view);
        float aspect=__0.mainCamera?__0.mainCamera.aspect:16f/9f;
        float field=14.6f*Mathf.Max(1f,1.3f/Mathf.Max(.5f,aspect));
        __0.SetDesiredFoV(field,field);
        __result=true;self.views++;
    }
    static void Blast(Missile __instance)
    {
        if(self&&self.team&&self.team.Server&&__instance&&__instance.owner==self.team.Vehicle&&
           __instance.definition?.jsonKey=="AGM1")self.blasts++;
    }
    static bool Down(KeyCode k)=>self&&self.edge!=0&&k==self.edge;
    static bool Held(KeyCode k)
    {
        if(!self||!self.Own)return false;
        return k switch{
            KeyCode.W=>self.step==3||self.step==5||self.step==9||self.step==10||
                (self.step==41||self.step==42)&&self.F?.Active==true&&(self.F.Age<4||self.F.ForwardSpeed<35),
            KeyCode.S=>self.step==4,
            KeyCode.X=>self.step==5,
            _=>false};
    }
    static float Axis(string name)
    {
        if(self&&self.Own&&self.step>=40&&self.step<=42)return self.SightAxis(name);
        if(!self||!self.Own||self.step!=3||name!="Mouse X"||self.F?.Active!=true)return 0;
        float age=self.F.Age;
        if(age<.24f||age>=.47f)return 0;
        return 95f*Mathf.Min(Time.deltaTime,.06f)/Mathf.Max(.01f,Vcs.LookScale);
    }
    static IEnumerable<CodeInstruction> Device(IEnumerable<CodeInstruction> codes)
    {
        var down=AccessTools.Method(typeof(Input),"GetKeyDown",new[]{typeof(KeyCode)});
        var held=AccessTools.Method(typeof(Input),"GetKey",new[]{typeof(KeyCode)});
        var axis=AccessTools.Method(typeof(Input),"GetAxisRaw",new[]{typeof(string)});
        foreach(var op in codes)
        {
            if(op.Calls(down))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Down));
            if(op.Calls(held))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Held));
            if(op.Calls(axis))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Axis));
            yield return op;
        }
    }
    void Key(KeyCode k)
    {
        edge=k;
        try{if(!VcsScout.Commands(team))throw new Exception("Receiver rejected "+k);}
        finally{edge=0;}
    }
    void PressLaunch()
    {
        retry=Time.unscaledTime+1.25f;
        Vcs.Yaw=90;
        Key(KeyCode.Return);
    }
    void ReceiverKey()
    {
        int number=VcsKit.KeyNumber(team.Members[VcsLink.Index],VcsKit.Count);
        if(number<1||number>9)throw new Exception("No receiver in the pilot's issued loadout");
        Key(KeyCode.Alpha0+number);
    }
    // KestrelSight only. Set up after taking the team so neither the stock AI
    // nor an idle operator spends a drone while the mission is loading.
    GroundVehicle truck;
    GlobalPosition site;
    int channelFrame=-1,gateFrame=-1,dayFrames,hotFrames;
    float approach,gateRange,gateOffset;
    bool lockSeen,released,defence,manualImpact;
    float closest=10000;
    uint selectedId;
    void InspectLock(VcsFpv.Flight f)
    {
        if(f==null||!team)return;
        if(truck)closest=Mathf.Min(closest,(f.Position-truck.GlobalPosition()).magnitude);
        if(f.Active&&f.Track!=0&&(f.Track==dayId||team.Server&&truck&&f.Track==truck.persistentID.Id)){lockSeen=true;selectedId=f.Track;}
        if(f.Active&&lockSeen&&f.Track==0&&step==44)released=true;
        if(f.Status==VcsFpv.Event.Impact&&lockSeen&&closest<10)manualImpact=true;
        if(!defence&&f.AirframeId!=0&&new PersistentID{Id=f.AirframeId}.TryGetUnit(out var unit)&&unit is Aircraft a)
        {
            var man=team.Members.First(x=>x.Role==Role.Manpads);
            var station=man.Secondary;
            defence=FpvDefence.Blocked(station,a)&&!LauncherLoadout.Appropriate(man,a)&&
                !FpvDefence.Blocked(team.Members[0].Weapon,a)&&a.RCS<=.00049f&&
                a.definition.visibleRange<=540f&&!a.HasIRSignature();
        }
    }
    uint dayId,hotId;
    string gateLabel="";
    void SetUpSight(Player player)
    {
        if(!team.Server)
        {
            truck=FindObjectsOfType<GroundVehicle>().FirstOrDefault(t=>t&&t.definition&&t.definition.jsonKey=="Truck2-R"&&
                t.NetworkHQ&&t.NetworkHQ!=team.Vehicle.NetworkHQ&&(t.GlobalPosition()-team.Vehicle.GlobalPosition()).sqrMagnitude<1000*1000);
            if(!truck)throw new Exception("Sight fixture has no replicated truck");
            site=truck.GlobalPosition();site.y+=1.2f;
            Vector3 bearing=site-team.Vehicle.GlobalPosition();
            approach=Mathf.Atan2(bearing.x,bearing.z)*Mathf.Rad2Deg;
            hooks.Patch(AccessTools.Method(typeof(VcsHud),"Osd"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(SightLabel)));
            return;
        }
        if(step!=50&&(!Own||!VcsScout.Open||truck))throw new Exception("Sight requires a fresh local receiver");
        // Keep the other two operators from firing at the truck during the
        // flight or spending the second drone when this pilot releases.
        SquadCommands.Execute(player,team.Vehicle.persistentID.Id,15,0);
        if(!team.HoldFire)throw new Exception("Squad could not hold fire for sight verification");
        var faction=team.Vehicle.NetworkHQ;
        var enemy=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase)
            .Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=faction);
        // Use the unarmed radar carrier, not a loaded ammunition truck. The
        // sight scenario opts out of airfield defenders at mission start to
        // avoid a crossfire during the capture. Contacts remain fully native.
        var model=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="Truck2-R");
        var here=team.Vehicle.transform.position;
        for(int i=0;i<32;i++)
        {
            float angle=-.02f*(i%8);
            float distance=(step==50?680:540)+42*(i/8);
            var point=here+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*distance;
            if(!SquadCommandUI.TryMapGround(point.ToGlobalPosition(),out var ground))continue;
            if(!ShotPath.Segment(here+Vector3.up*9,ground.ToLocalPosition()+Vector3.up*2,team.Vehicle,null))continue;
            ground.y+=.16f;
            truck=Spawner.i.SpawnVehicle(model.unitPrefab,ground,Quaternion.identity,Vector3.zero,enemy,"Sight truck",1,true,null);
            if(!truck)throw new Exception("No opposing truck");
            site=ground;site.y+=1.2f;
            approach=90-angle*Mathf.Rad2Deg;
            // Read only the live OSD calls. No camera override, tracking
            // injection, visibility change, or pose / rigidbody edits.
            hooks.Patch(AccessTools.Method(typeof(VcsHud),"Osd"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(SightLabel)));
            Logger.LogInfo($"Kestrel sight setup #{truck.persistentID.Id} {distance} m at {approach:F1} degrees");
            return;
        }
        throw new Exception("No clear approach for sight check");
    }
    float SightAxis(string name)
    {
        float scale=Mathf.Max(.01f,Vcs.LookScale);
        if(step==40)return name=="Mouse X"?Mathf.Clamp(Mathf.DeltaAngle(Vcs.Yaw,approach),-8,8)/scale:0;
        var f=F;
        if(f?.Active!=true||f.Age<1.15f||!truck)return 0;
        // Fly towards the mission site, refining the aim only with a real
        // observed report. All corrections are receiver mouse deltas.
        var point=site;
        var reports=team.Vehicle.NetworkHQ.trackingDatabase;
        if(reports!=null&&reports.TryGetValue(truck.persistentID,out var info)&&info!=null&&info.Observed()&&
           info.TryGetUnit(out var unit)&&unit==truck)point=info.GetPosition();
        var local=Quaternion.Inverse(f.Lens)*(point.ToLocalPosition()-f.Position.ToLocalPosition());
        float dt=Mathf.Clamp(Time.deltaTime,.001f,.10f);
        if(name=="Mouse Y")
        {
            float pitch=-Mathf.Atan2(local.y,Mathf.Max(.1f,local.z))*Mathf.Rad2Deg;
            float rate=Mathf.Clamp(4.2f*pitch-.18f*f.AngularVelocity.x,-40,40);
            return (Vcs.LookInverted?1:-1)*rate*dt/scale;
        }
        if(name!="Mouse X")return 0;
        float heading=Mathf.Atan2(local.x,Mathf.Max(.1f,local.z))*Mathf.Rad2Deg;
        float bank=Mathf.Clamp(-heading*3,-12,12);
        return -Mathf.Clamp(4.5f*(bank-f.Roll)-.18f*f.AngularVelocity.z,-32,32)*dt/scale;
    }
    static void SightLabel(string __2)
    {
        if(!self||!self.truck||!self.Own||self.step<41||self.step>42||Event.current?.type!=EventType.Repaint)return;
        bool ir=self.step==42;
        if(__2==(ir?"IR   WHOT":"EO   DAY"))self.channelFrame=Time.frameCount;
        if(self.channelFrame!=Time.frameCount||self.gateFrame==Time.frameCount||string.IsNullOrEmpty(__2)||
           !__2.Contains("   /   ")||VcsScout.Infrared!=ir||ir&&VcsThermal.Frames<=self.heat+2)return;
        // A match requires the native report under the current optical axis
        // (no hysteresis), a name-only caption and the same hull.
        if(!VcsDatalink.KestrelReport(self.team.Vehicle,0,out var report,out var pixel,out var metres)||
           report!=self.truck||report.disabled||report.NetworkHQ==self.team.Vehicle.NetworkHQ||
           !report.persistentID.IsValid||!__2.StartsWith(report.definition.unitName.Trim().ToUpperInvariant()+"   /   ",StringComparison.Ordinal))return;
        float offset=Vector2.Distance(pixel,new Vector2(Screen.width*.5f,Screen.height*.5f))/Mathf.Min(Screen.width,Screen.height);
        self.gateOffset=offset;self.gateLabel=__2;self.gateRange=metres;
        if(offset>.045f||metres>(ir?175:245)||metres<65)return;
        if(Time.frameCount!=self.gateFrame+1){if(ir)self.hotFrames=0;else self.dayFrames=0;}
        self.gateFrame=Time.frameCount;
        if(ir){self.hotId=report.persistentID.Id;self.hotFrames++;}
        else{self.dayId=report.persistentID.Id;self.dayFrames++;}
        if((ir?self.hotFrames:self.dayFrames)==5)self.Logger.LogInfo($"Kestrel gate {(ir?"IR":"EO")} {__2}, offset {offset:P1}");
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",Ready},{"step",step},{"own",Own},{"assigned",team&&VcsLink.Assignment(team)!=0},{"desk",VcsScout.Open},
        {"id",(int)(F?.FlightId??0)},{"alive",F?.Active==true},{"stock",VcsFpv.Stock(team)},
        {"observed",observed},{"duplicate",duplicate},{"leak",leak},{"native",live},{"retired",Retired},
        {"linked",linked},{"secondSeen",secondSeen},{"secondSteered",secondSteered},
        {"track",F?.Track??0},{"lock",lockSeen},{"release",released},{"defence",defence},
        {"trackedImpact",manualImpact},{"closest",closest},{"status",F?.Status.ToString()??"none"},
        {"created",truck&&truck.persistentID.IsValid},{"sightReady",step==40&&truck&&truck.persistentID.IsValid&&Mathf.Abs(Mathf.DeltaAngle(Vcs.Yaw,approach))<.5f},
        {"dayGate",step==41&&dayFrames>=5&&Time.frameCount-gateFrame<=2},
        {"hotGate",step==42&&hotFrames>=5&&Time.frameCount-gateFrame<=2},
        {"sameGate",dayId!=0&&dayId==hotId},{"gateLabel",gateLabel},{"gateMetres",gateRange},{"gateOffset",gateOffset},
        {"exterior",views>7&&hiddenHands},{"thermal",VcsScout.Infrared&&VcsThermal.Frames>heat+2},
        {"bank",bank},{"power",power},{"turned",turned},{"glide",glide},{"safe",neutral},{"cam",camera},
        {"discarded",F?.Status==VcsFpv.Event.Discarded},{"out",F?.Status==VcsFpv.Event.Out},
        {"denied",denied},{"staleDenied",staleDenied},{"errors",errors},{"reason",reason},{"blasts",blasts}
    };
    void LateUpdate()
    {
        if(!self||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Frame();}catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }
    void Observe()
    {
        if(!team.Server&&!Own)leak|=F?.Active==true;
        int visible=0;
        foreach(var a in UnitRegistry.allAircraft)
        {
            if(!a||a.disabled||a.NetworkHQ!=team.Vehicle.NetworkHQ||!ReconDroneAirframe.IsWing(a))continue;
            visible++;
            if(!a.Player&&a.rb&&a.rb.isKinematic&&a.persistentID.IsValid&&a.speed>6f)
            {
                if(first==0)first=a.persistentID.Id;
                last=a.persistentID.Id;observed=true;
            }
        }
        duplicate|=visible>1;
    }
    void Inspect(VcsFpv.Flight f)
    {
        if(f.FlightId==1&&team.Server)firstLease=f.Lease;
        if(f.AirframeId!=0&&new PersistentID{Id=f.AirframeId}.TryGetUnit(out var unit)&&unit is Aircraft a&&a&&!a.disabled&&
            ReconDroneAirframe.IsFpv(a)&&ReconDroneAirframe.IsWing(a)&&!a.Player&&a.rb&&a.rb.isKinematic&&
            a.NetworkHQ==team.Vehicle.NetworkHQ&&a.TryGetComponent<ReconDroneAirframe>(out var hull)&&hull.FpvOperational)
        {
            last=f.AirframeId;
            if(first==0)first=last;
            if((f.FlightId==1)==(last==first))live=true;
            secondSeen|=f.FlightId==2&&last!=first;
        }
        if(!f.Wing||f.Motor<-.01f)throw new Exception("Incorrect airframe or negative wing motor");
        power|=f.Age>.68f&&f.Motor>24&&f.ForwardSpeed>30;
        bank|=Mathf.Abs(f.Roll)>8;
        turned|=bank&&Mathf.Abs(Mathf.DeltaAngle(90,f.Yaw))>4;
        secondSteered|=f.FlightId==2&&f.Lease!=firstLease&&f.Motor>24&&Mathf.Abs(f.Roll)>8&&
            Mathf.Abs(Mathf.DeltaAngle(90,f.Yaw))>4&&f.ForwardSpeed>30;
        glide|=step==4&&Time.unscaledTime-at>.34f&&f.Motor<1.6f&&f.ForwardSpeed>12;
        if(VcsLink.TryInput(team,VcsLink.ControlledMember(team),out var intent))
            neutral&=!intent.Fire&&!intent.Reload&&!intent.Aim&&intent.X==0&&intent.Y==0;
        if(Own&&VcsView.Camera&&VcsScout.Open&&f.Altitude>3&&
           Vector3.Distance(f.Position.ToLocalPosition(),VcsView.Camera.transform.position)<5)camera=true;
        if(team.Server&&!Own&&!denied)
        {
            VcsFpv.Submit(team,VcsFpv.Command.Cut,default);denied=f.Active;
        }
        if(team.Server&&f.FlightId==2&&!staleDenied&&firstLease!=0&&firstLease!=f.Lease)
        {
            // A late discard must match both the current lease and the hull.
            var accept=AccessTools.Method(typeof(VcsFpv),"Accept");
            accept.Invoke(null,new object[]{team,firstLease,1u,f.FlightId,VcsFpv.Command.Cut,default(VcsFpv.Controls)});
            accept.Invoke(null,new object[]{team,f.Lease,1u,1u,VcsFpv.Command.Cut,default(VcsFpv.Controls)});
            staleDenied=f.Active;
        }
    }
    void Frame()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player?.Aircraft)return;
        if(!team)
        {
            if(player.AircraftSpawnPending||!player.Aircraft.rb||!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4f)return;
            if(stable==0)stable=Time.unscaledTime;
            if(Time.unscaledTime-stable<1.6f)return;
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&VcsFpv.WingTeam(x)&&x.Mode==SquadMode.Ground&&
                SquadOwnership.CanCommand(x,player)&&VcsRules.Leader(x)>=0);
            if(!team)return;
            if(team.Server)NavigationPolicy.Hold(team);
        }
        if(step!=action.Value)
        {
            step=action.Value;at=Time.unscaledTime;
            switch(step)
            {
                case 1:
                    power=bank=glide=turned=live=camera=false;
                    VcsLink.Take(team,VcsRules.Leader(team));break;
                case 2:ReceiverKey();break;
                case 3:case 7:PressLaunch();break;
                case 6:
                    if(VcsScout.Open)ReceiverKey();
                    VcsLink.Release();break;
                case 8:views=0;hiddenHands=false;ReceiverKey();break;
                case 9:camera=false;ReceiverKey();break;
                case 10:heat=VcsThermal.Frames;Key(KeyCode.N);break;
                case 40:case 50:SetUpSight(player);break;
                case 41:Key(KeyCode.Return);break;
                case 43:case 44:case 45:Key(KeyCode.E);break;
                case 42:heat=VcsThermal.Frames;Key(KeyCode.N);break;
            }
        }
        // An unfocused or headless peer may skip normal input polling. Never
        // apply a second mouse delta if it did run this frame.
        if(Own&&VcsScout.Open&&pilotFrame!=Time.frameCount)Key(0);
        if(Own&&!VcsFpv.Live(team)&&Time.unscaledTime>=retry&&Time.unscaledTime-at<4&&
            (step==3&&VcsFpv.Stock(team)>0||step==7&&F?.Status!=VcsFpv.Event.Out))PressLaunch();
        Observe();
        if(F?.Active==true)Inspect(F);
        if(step>=41)InspectLock(F);
        if(Time.unscaledTime>=logAt)
        {
            logAt=Time.unscaledTime+1.5f;
            Logger.LogInfo($"Lancet {step} server={team.Server} #{F?.FlightId} {F?.Status} {F?.Left} native={live} forward={F?.ForwardSpeed} m={F?.Motor} roll={F?.Roll} yaw={F?.Yaw} camera={camera} msg={Vcs.Notice}");
        }
    }
}
