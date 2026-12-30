using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin("leo.vcs.stride","VCS | Rifle alignment and movement probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    Harmony patch;
    BepInEx.Configuration.ConfigEntry<int> handling;
    static HandlingObserver observer;
    void Awake()
    {
        VcsCaptureFrame.Attach(gameObject);
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        handling=Config.Bind("Probe","Handling",0,"1 enables passive first-person audio and reload inspection.");
        patch=new Harmony("leo.vcs.stride");
        patch.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        patch.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        patch.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
    }
    void OnDestroy(){observer=null;patch?.UnpatchSelf();}
    // Trim only the framework's hardpoint listing. Keep the saved loadout.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var value)&&value is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    // A minimized test instance accepts ordinary keyboard and mouse events.
    static IEnumerable<CodeInstruction> AllowFrameworkKeys(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }

    sealed class Sweep
    {
        int count;
        float start,low=360,high=-360;
        GlobalPosition origin;
        internal float Distance;
        internal float Range=>count==0?0:high-low;
        internal bool Covers(float degrees)=>count>=5&&Time.time-start>.78f&&Distance>.8f&&Range>degrees;
        internal void Add(float yaw,GlobalPosition here)
        {
            if(count++==0){start=Time.time;origin=here;}
            Distance=Mathf.Max(Distance,ParaFlight.Horizontal(here-origin).magnitude);
            low=Mathf.Min(low,yaw);high=Mathf.Max(high,yaw);
        }
    }
    readonly Sweep walk=new Sweep(),run=new Sweep();
    Squad team;
    Member gunner;
    ulong owner;
    float parkedSince,start,stable,idleError,adsError,finalError,peakDegrees;
    int stage,errors,enterSprint,enterAim,exitAim;
    bool aligned,walking,sprinting,aimMoving,aimStopped,centered,restored;
    string sample="",reason="";
    Quaternion prior;
    bool hasPrior;
    float nextReport;
    void Inspect(string text)
    {
        sample=text;
        if(Time.unscaledTime<nextReport)return;
        nextReport=Time.unscaledTime+1;
        Logger.LogInfo("Stride / "+sample);
    }
    bool Control=>team&&VcsLink.Local==team&&VcsView.Active&&VcsLink.Index==0&&team.Mode==SquadMode.Ground&&
        team.Members[0]==gunner&&VcsMotor.Driver(gunner)!=null;
    public Dictionary<string,object> AgenticState()
    {
      var state=new Dictionary<string,object>
      {
        {"selected",stage==3},{"observing",observer!=null},{"control",Control},{"aligned",aligned},{"walking",walking},{"sprinting",sprinting},
        {"aimMoving",aimMoving},{"aimStopped",aimStopped},{"centered",centered},{"restored",restored},
        {"sample",sample},{"idleError",idleError},{"adsError",adsError},{"finalError",finalError},
        {"walkRange",walk.Range},{"sprintRange",run.Range},{"walkMetres",walk.Distance},{"runMetres",run.Distance},
        {"enterSprint",enterSprint},{"enterAim",enterAim},{"exitAim",exitAim},{"peakDegrees",peakDegrees},
        {"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""}
      };
      observer?.Report(state);
      return state;
    }

    // Only Handling.scenario.jsonc opts in. These postfixes observe completed
    // calls. All sound, game focus and weapon guards stay in production code.
    sealed class HandlingObserver
    {
        static readonly string[] cues={"AimIn","Shoulder","AimOut","Sling","MagOut","MagIn","Action"};
        readonly VcsPeerTest test;
        readonly Gun gun;
        readonly System.Reflection.FieldInfo next=AccessTools.Field(typeof(VcsSoundPack),"next");
        readonly AudioSource[] channels=(AudioSource[])AccessTools.Field(typeof(VcsSoundPack),"channels").GetValue(null);
        readonly Transform[] parts=(Transform[])AccessTools.Field(typeof(VcsHands),"parts").GetValue(null);
        readonly double dspStart=AudioSettings.dspTime;
        readonly AudioSource[] targets=new AudioSource[cues.Length];
        readonly AudioClip[] clips=new AudioClip[cues.Length];
        readonly float[] waitUntil=new float[cues.Length];
        readonly int capacity;
        readonly List<string> sequence=new();
        int accepted,valid,playing,declined,duplicates,poses,samples,raised,lowered,loaded,spares,startShots,shots;
        int signal;
        readonly float[] signalBuffer=new float[1024];
        readonly float[] measured=new float[cues.Length];
        int initialSpares;
        bool aiming,lowering,spent,reloading,done,initialized,original=true;
        float maxFeed,maxHand,maxBolt,lastT,high;
        Vector3 hand;
        public HandlingObserver(VcsPeerTest owner)
        {
            test=owner;gun=owner.gunner.Weapon as Gun;
            capacity=F.Get<int>(gun,"magazineCapacity");
            owner.patch.Patch(AccessTools.Method(typeof(VcsSoundPack),"Play"),
                postfix:new HarmonyMethod(typeof(HandlingObserver),nameof(Played)));
            owner.patch.Patch(AccessTools.Method(typeof(VcsHands),"Manipulate"),
                postfix:new HarmonyMethod(typeof(HandlingObserver),nameof(Pose)));
        }
        static void Played(string __0,bool __result)
        {
            var o=observer;
            if(o==null||o.test.stage!=4||o.test.errors!=0||!o.initialized)return;
            int i=Array.IndexOf(cues,__0);if(i<0)return;
            try
            {
                int bit=1<<i;
                if(!__result){o.declined|=bit;return;}
                if((o.accepted&bit)!=0)o.duplicates|=bit;
                o.sequence.Add(__0);o.accepted|=bit;
                int slot=((int)o.next.GetValue(null)-1)%o.channels.Length;
                var src=o.channels[slot];
                if(!src||!src.enabled||src.mute||src.volume<=0||!src.clip||src.clip.samples<=0)return;
                o.valid|=bit;
                o.targets[i]=src;o.clips[i]=src.clip;o.waitUntil[i]=Time.unscaledTime+.25f;
                if(src.isPlaying)o.playing|=bit;
                o.test.Logger.LogInfo($"Handling / {__0} / {src.clip.name} / {src.clip.samples} samples / pitch {src.pitch:0.00} / ADS {Vcs.Aim:0.00} / reload {o.lastT:0.00}");
            }
            catch(Exception e){o.Fault(e);}
        }
        static void Pose(float __0)
        {
            var o=observer;
            if(o==null||o.test.stage!=4||o.test.errors!=0||!o.initialized||VcsKit.Slot!=0)return;
            try
            {
                o.lastT=__0;
                if(!VcsHands.Reloading||__0<=0||__0>=1)return;
                var feed=o.parts[1];var bolt=o.parts[2];var left=o.parts[3];
                if(!feed||!bolt||!left||!left.gameObject.activeInHierarchy)return;
                o.samples++;o.high=Mathf.Max(o.high,__0);
                o.maxFeed=Mathf.Max(o.maxFeed,feed.localPosition.magnitude);
                o.maxHand=Mathf.Max(o.maxHand,Vector3.Distance(left.localPosition,o.hand));
                if(__0<.41f&&feed.gameObject.activeInHierarchy&&feed.localPosition.magnitude>.04f)o.poses|=1;
                if(__0>.3f&&__0<.65f&&!feed.gameObject.activeSelf)o.poses|=2;
                if(__0>.52f&&__0<.78f&&feed.gameObject.activeInHierarchy&&feed.localPosition.magnitude>.025f)o.poses|=4;
                if(__0>.77f)
                {
                    o.maxBolt=Mathf.Max(o.maxBolt,Mathf.Abs(bolt.localPosition.z));
                    if(o.maxBolt>.008f)o.poses|=8;
                }
                if(o.maxHand>.04f)o.poses|=16;
            }
            catch(Exception e){o.Fault(e);}
        }
        void Fault(Exception e)
        {
            test.errors++;test.reason=e.GetBaseException().Message;test.Logger.LogError(e);
        }
        public void Tick()
        {
            if(!test.aligned||!parts[3])return;
            loaded=F.Get<int>(gun,"bulletsLoaded");spares=F.Get<int>(gun,"magazines");
            if(!initialized)
            {initialSpares=spares;startShots=VcsLink.Shots;hand=parts[3].localPosition;initialized=true;}
            // Some output drivers start on the next audio buffer. Credit only
            // the same clip on the same channel within a short observation.
            for(int i=0;i<targets.Length;i++)
                if(targets[i]&&Time.unscaledTime<=waitUntil[i]&&targets[i].clip==clips[i]&&targets[i].isPlaying)
                {
                    playing|=1<<i;
                    // Sample only this mod's isolated source, never the room,
                    // microphone, desktop mix, listener or another game channel.
                    targets[i].GetOutputData(signalBuffer,0);
                    foreach(float value in signalBuffer)measured[i]=Mathf.Max(measured[i],Mathf.Abs(value));
                    if(measured[i]>.0001f)signal|=1<<i;
                }
            original&=test.gunner.Weapon==gun&&VcsKit.Slot==0;
            shots=VcsLink.Shots-startShots;
            if(Vcs.Current.Aim&&Vcs.Aim>.01f&&Vcs.Aim<.99f)raised++;
            if(raised>0&&Vcs.Current.Aim&&Vcs.Aim>.99f)aiming=true;
            if(aiming&&!Vcs.Current.Aim&&Vcs.Aim>.01f&&Vcs.Aim<.99f)lowered++;
            if(lowered>0&&!Vcs.Current.Aim&&Vcs.Aim<.01f)lowering=true;
            spent|=shots>0&&loaded>0&&loaded<capacity&&spares==initialSpares;
            reloading|=spent&&VcsLink.Reloading&&gun.GetReloadProgress()>0;
            done|=reloading&&!VcsLink.Reloading&&gun.GetReloadProgress()<=0&&
                loaded==capacity&&spares==initialSpares-1&&original;
        }
        public bool Done=>done;
        public void Report(Dictionary<string,object> state)
        {
            state["focus"]=Application.isFocused;
            state["dsp"]=AudioSettings.dspTime-dspStart;
            state["audio"]=accepted;state["clips"]=valid;state["playing"]=playing;state["signal"]=signal;
            state["minimumPeak"]=measured.Min();
            state["declined"]=declined;state["duplicates"]=duplicates;
            state["sequence"]=string.Join("/",sequence);
            state["ordered"]=sequence.SequenceEqual(cues);
            state["aimIn"]=aiming;state["aimOut"]=lowering;state["upFrames"]=raised;state["downFrames"]=lowered;
            state["rounds"]=loaded;state["spares"]=spares;state["shots"]=shots;state["partial"]=spent;
            state["reload"]=reloading;state["phase"]=lastT;state["done"]=done;state["poses"]=poses;
            state["feedTravel"]=maxFeed;state["handTravel"]=maxHand;state["boltTravel"]=maxBolt;
            state["frames"]=samples;state["lastPhase"]=high;
        }
    }

    // Use the transform actually rendered, independent of the production
    // pose calculation. Values in pixels use a 900-pixel high reference frame.
    static Vector2 ScreenOffset(Camera cam,Vector3 position)
    {
        var p=cam.WorldToViewportPoint(position);
        return new Vector2((p.x-.5f)*cam.aspect,p.y-.5f)*900;
    }
    void Measure()
    {
        var cam=VcsView.Camera;
        if(!cam||VcsKit.Slot!=0||VcsKit.DrawTime>.001f||VcsLink.Reloading)
        {Inspect("Waiting for primary, slot "+VcsKit.Slot+" draw "+VcsKit.DrawTime);return;}
        // This is a literal object name. Transform.Find parses its slash as
        // a child path separator, so compare direct children like the optics test.
        Transform rig=null;
        for(int i=0;i<cam.transform.childCount;i++)
        {
            var part=cam.transform.GetChild(i);
            if(part.name=="VCS / shoulder"&&part.gameObject.activeInHierarchy){rig=part;break;}
        }
        if(!rig){Inspect("Waiting for active shoulder rig");return;}
        if(!rig.Find("Receiver")||!rig.Find("Support hand")||!rig.Find("Trigger hand"))
        {Inspect("Waiting for receiver or hands");return;}
        var direction=rig.localRotation*Vector3.forward;
        var lateral=new Vector2(direction.x,direction.y);
        var origin=new Vector2(rig.localPosition.x,rig.localPosition.y);
        float crossing=-Vector2.Dot(origin,lateral)/Mathf.Max(.000001f,lateral.sqrMagnitude);
        var muzzle=ScreenOffset(cam,VcsHands.Muzzle);
        float error=crossing>0?ScreenOffset(cam,rig.TransformPoint(Vector3.forward*crossing)).magnitude:999;
        var line=VcsFieldWeapons.SightLine(gunner,0,VcsVisualMotion.Iron(gunner));
        float sight=ScreenOffset(cam,rig.TransformPoint(line+Vector3.forward*.197f)).magnitude;
        float yaw=Mathf.DeltaAngle(0,rig.localEulerAngles.y);
        float pitch=Mathf.DeltaAngle(0,rig.localEulerAngles.x);
        float roll=Mathf.DeltaAngle(0,rig.localEulerAngles.z);
        if(hasPrior&&Time.deltaTime<.085f)peakDegrees=Mathf.Max(peakDegrees,Quaternion.Angle(prior,rig.localRotation));
        prior=rig.localRotation;hasPrior=true;
        Inspect(FormattableString.Invariant($"pitch {pitch:F2} yaw {yaw:F2} roll {roll:F2} muzzle ({muzzle.x:F1}, {muzzle.y:F1}) px, bore {error:F2}px at {crossing:F2}m, sight {sight:F2}px, travel {Vcs.Travel:F2} ADS {Vcs.Aim:F2}"));

        bool settled=Vcs.Travel<.01f&&Vcs.Sway.sqrMagnitude<.01f;
        bool point=settled&&Vcs.Aim<=.001f&&crossing>VcsFieldWeapons.Barrel(gunner,0)&&
            crossing<10&&muzzle.y< -26&&muzzle.y> -180&&error<3;
        float dt=Time.deltaTime;
        var here=VcsLink.Feet.ToGlobalPosition();
        if(!aligned)
        {
            stable=point?stable+dt:0;
            if(stable>.36f){idleError=error;aligned=true;stable=0;}
            return;
        }
        if(!walking)
        {
            if(!Vcs.Current.Sprint&&Vcs.Travel>.99f&&Vcs.Aim<.01f&&yaw< -12&&yaw> -31&&muzzle.x<0&&muzzle.y< -50)
                walk.Add(yaw,here);
            walking=walk.Covers(1.7f);
            return;
        }
        if(!sprinting)
        {
            if(Vcs.Current.Sprint&&yaw< -23&&yaw> -38)enterSprint++;
            if(Vcs.Current.Sprint&&Vcs.Travel>1.41f&&Vcs.Aim<.01f&&yaw< -37&&muzzle.x< -140&&muzzle.y< -85)
                run.Add(yaw,here);
            sprinting=run.Covers(3.2f);
            return;
        }
        if(!aimMoving)
        {
            if(Vcs.Aim>.01f&&Vcs.Aim<.99f)enterAim++;
            bool aimed=Vcs.Current.Aim&&Vcs.Current.Sprint&&Vcs.Travel>1.4f&&Vcs.Aim>.999f&&sight<21;
            stable=aimed?stable+dt:0;
            if(aimed)adsError=Mathf.Max(adsError,sight);
            if(stable>.44f){aimMoving=true;stable=0;}
            return;
        }
        if(!aimStopped)
        {
            stable=settled&&Vcs.Current.Aim&&Vcs.Aim>.999f&&sight<4?stable+dt:0;
            if(stable>.32f){aimStopped=true;stable=0;}
            return;
        }
        if(Vcs.Aim>.01f&&Vcs.Aim<.99f)exitAim++;
        stable=point?stable+dt:0;
        if(stable>.4f){centered=true;finalError=error;}
    }
    void LateUpdate()
    {
        if(patch==null||errors!=0||restored||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||!player.Aircraft)return;
            if(stage==0)
            {
                if(!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>.8f)
                {parkedSince=0;return;}
                if(parkedSince==0)parkedSince=Time.time;
                if(Time.time-parkedSince<1.6f||!DynamicMap.i)return;
                team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Spec.Key=="RIFLE_SQUAD"&&SquadOwnership.CanCommand(x,player));
                if(!team||VcsRules.Leader(team)!=0)return;
                gunner=team.Members[0];owner=team.CommandOwner;
                if(!(gunner.Weapon is Gun))throw new InvalidOperationException("No native rifle");
                NavigationPolicy.Hold(team);
                DynamicMap.i.Maximize();start=Time.time;stage=1;
            }
            if(stage==1&&Time.time-start>.56f)
            {
                DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(team.Vehicle);
                if(NativeInfantryPage.Selection(DynamicMap.i).Contains(team))stage=3;
            }
            if(stage==3&&handling.Value==1&&observer==null)observer=new HandlingObserver(this);
            if(stage==3&&Control)
            {
                // Initial framing faces the empty runway, away from the Ibis.
                Vcs.Yaw=180;Vcs.Pitch=2;stage=4;
            }
            if(stage!=4)return;
            if(Control){Measure();observer?.Tick();return;}
            if(VcsLink.Local||VcsView.Active||!(observer?.Done??centered))return;
            var camera=CameraStateManager.i;
            restored=team.CommandOwner==owner&&team.Members.All(m=>VcsMotor.Driver(m)==null)&&
                camera.followingUnit==player.Aircraft&&(camera.currentState==camera.cockpitState||camera.currentState==camera.chaseState);
        }
        catch(Exception ex){errors++;reason=ex.Message;Logger.LogError(ex);}
    }
}
