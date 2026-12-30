using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

// Private, rendered NO Agentic probe. Uses a Unity virtual device and a new
// directory under this run's isolated profile only. No desktop input.
[BepInPlugin("leo.vcs.devices","VCS local input and audio probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static string scratch;
    string copy,wav,reason="";
    bool wavLoaded;
    int pcmFrames;
    Harmony h;
    bool fresh,enabledProbe,loaded,restored,removed,granted,looked,sprinted,crouched,prone,rose,stood,aimed,wheel,released;
    int stage,errors,samples,shots;
    float began,settled,walk,heading;
    AudioClip stock;
    Gamepad pad;
    Squad team;
    GlobalPosition start;
    static readonly Type Pack=typeof(VcsSoundPack);
    static bool Reading=>(bool)AccessTools.Field(Pack,"reading").GetValue(null);
    static Dictionary<string,AudioClip> Bank=>(Dictionary<string,AudioClip>)AccessTools.Field(Pack,"bank").GetValue(null);
    static bool Isolated(ref string __result){__result=scratch;return false;}
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        try
        {
            var profile=new DirectoryInfo(Path.GetDirectoryName(typeof(VcsPeerTest).Assembly.Location)).Parent?.Parent?.Parent;
            // profile/BepInEx/plugins/VcsPeerTest/VcsPeerTest.dll
            if(profile==null||!profile.Name.Equals("profile",StringComparison.OrdinalIgnoreCase)||
                profile.Parent?.Parent?.Name!="runs"||profile.Parent?.Parent?.Parent?.Name!=".agentic")
                throw new Exception("Test requires a clean .agentic/runs/<run>/profile directory.");
            var config=Path.GetFullPath(Paths.ConfigPath);
            if(!config.StartsWith(profile.FullName+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                throw new Exception("BepInEx config is outside the isolated profile.");
            scratch=Path.Combine(profile.FullName,"Devices-"+Guid.NewGuid().ToString("N"));
            if(Directory.Exists(scratch)||File.Exists(scratch))throw new Exception("Unexpected scratch path collision.");
            h=new Harmony("leo.vcs.devices");
            var getter=AccessTools.PropertyGetter(Pack,"DirectoryPath");
            h.Patch(getter,prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Isolated)));
            if((string)getter.Invoke(null,null)!=scratch)throw new Exception("Sound folder override failed.");
            var focus=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowBackground));
            h.Patch(AccessTools.Method(typeof(VcsPad),"Tick"),transpiler:focus);
            h.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:focus);
            h.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:focus);
            enabledProbe=true;
        }
        catch(Exception ex){Fail(ex);}
    }
    // Preserve all game/menu checks. Only waive OS focus for --no-activate.
    static IEnumerable<CodeInstruction> AllowBackground(IEnumerable<CodeInstruction> instructions)
    {
        var focused=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focused)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    // Round trip a short portion of a shipped recording as PCM16. No
    // external files, desktop devices or player sound overrides are used.
    void PrepareWave(AudioClip clip)
    {
        pcmFrames=Math.Min(clip.samples/2,4096);
        int channels=clip.channels,rate=clip.frequency;
        var samples=new float[pcmFrames*channels];
        if(pcmFrames<100||channels<1||!clip.GetData(samples,0))throw new Exception("Could not read the OGG test clip.");
        wav=Path.Combine(scratch,"MagIn.wav");
        using var stream=new FileStream(wav,FileMode.CreateNew);
        using var w=new BinaryWriter(stream);
        w.Write(0x46464952);w.Write(36+samples.Length*2);w.Write(0x45564157);
        w.Write(0x20746d66);w.Write(16);w.Write((short)1);w.Write((short)channels);
        w.Write(rate);w.Write(rate*channels*2);w.Write((short)(2*channels));w.Write((short)16);
        w.Write(0x61746164);w.Write(samples.Length*2);
        foreach(float sample in samples)w.Write((short)Mathf.RoundToInt(Mathf.Clamp(sample,-1,1)*32767));
    }
    void RemoveCopy()
    {
        if(wav!=null&&File.Exists(wav))File.Delete(wav);
        if(!fresh)return;
        File.Delete(copy);fresh=false;
    }
    void RemovePad()
    {
        if(pad!=null&&pad.added)InputSystem.RemoveDevice(pad);
        removed=pad!=null&&!pad.added;pad=null;
    }
    void Fail(Exception ex)
    {
        errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);
        RemovePad();RemoveCopy();
    }
    void OnDestroy()
    {
        RemovePad();RemoveCopy();h?.UnpatchSelf();
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"stage",stage},{"reason",reason},{"errors",errors},{"isolated",enabledProbe},
        {"wav",wavLoaded},{"pcmFrames",pcmFrames},{"stock",stock!=null},{"loaded",loaded},{"samples",samples},{"restored",restored},
        {"granted",granted},{"look",looked},{"sprint",sprinted},{"walk",walk},{"crouch",crouched},
        {"prone",prone},{"rise",rose},{"stand",stood},{"ads",aimed},{"shots",shots},{"wheel",wheel},
        {"released",released},{"removed",removed},{"done",stage==12||errors!=0}
    };
    void Next(){stage++;began=Time.unscaledTime;}
    void LateUpdate()
    {
        if(!enabledProbe||errors!=0||stage>=12||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Run();}catch(Exception ex){Fail(ex);}
    }
    void Run()
    {
        float age=Time.unscaledTime-began;
        if(stage>0&&age>9)throw new Exception("Device stage "+stage+" timed out. "+reason);
        if(stage==0)
        {
            if(GameManager.IsHeadless||Application.isBatchMode)throw new Exception("Run this scenario with a rendered client.");
            if(!RecordingBank.Finished||Reading){reason="Waiting for built-in audio";return;}
            stock=RecordingBank.Pick(Recording.MagIn);
            if(!stock||stock.samples<=0)throw new Exception("Stock MagIn clip is missing.");
            var source=Path.Combine(Path.GetDirectoryName(typeof(RecordingBank).Assembly.Location),"Audio","Hard-2.ogg");
            Directory.CreateDirectory(scratch);
            copy=Path.Combine(scratch,"MagIn.ogg");
            File.Copy(source,copy,false);fresh=true;
            VcsSoundPack.Reload();reason="Decoding temporary MagIn.ogg";Next();return;
        }
        if(stage==1)
        {
            if(Reading)return;
            if(!Bank.TryGetValue("MagIn",out var clip)||!clip||clip.samples==0||
                clip==stock||RecordingBank.Pick(Recording.MagIn)!=clip)
                throw new Exception("Temporary override did not reach the live sound picker.");
            if(!loaded)
            {
                samples=clip.samples;loaded=true;PrepareWave(clip);
                VcsSoundPack.Reload();reason="Testing WAV precedence with both files present";return;
            }
            if(clip.samples!=pcmFrames)throw new Exception("PCM WAV did not override the existing OGG.");
            wavLoaded=true;RemoveCopy();VcsSoundPack.Reload();
            reason="Restoring the same stock MagIn object";Next();return;
        }
        if(stage==2)
        {
            if(Reading)return;
            if(Bank.ContainsKey("MagIn")||File.Exists(copy)||RecordingBank.Pick(Recording.MagIn)!=stock)
                throw new Exception("Stock sound was not restored after removal.");
            restored=true;
            if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ||!VcsLink.CanEnter(p))
            {reason="Waiting for parked slot";began=Time.unscaledTime;return;}
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Mode==SquadMode.Ground&&
                x.Spec.Key=="RIFLE_SQUAD"&&SquadOwnership.CanCommand(x,p)&&VcsRules.Leader(x)>=0);
            if(!team){reason="Waiting for local rifle team";return;}
            if(settled==0)settled=Time.unscaledTime;
            if(Time.unscaledTime-settled<.65f)return;
            if(!VcsSettings.Pad)throw new Exception("Gamepad controls disabled in test profile.");
            VcsLink.Take(team,VcsRules.Leader(team));
            reason="Waiting for on-foot control";Next();return;
        }
        if(stage==3)
        {
            if(VcsLink.Local!=team||!VcsView.Active||age<.55f)return;
            start=VcsLink.Feet.ToGlobalPosition();heading=Vcs.Yaw;
            pad=InputSystem.AddDevice<Gamepad>();
            if(!pad.enabled)InputSystem.EnableDevice(pad);
            pad.MakeCurrent();
            granted=true;reason="Waiting for virtual controller movement";Next();return;
        }
        if(stage<11&&VcsLink.Local!=team)throw new Exception("Unexpected soldier release at stage "+stage);
        var state=new GamepadState();
        // Submit neutral frames between edges. The next normal Unity input
        // update consumes each state. No forced update or global input reset.
        if(age>.18f)
        {
            switch(stage)
            {
                case 4:
                    state.leftStick=Vector2.up;state.rightStick=new Vector2(.46f,-.5f);
                    state=state.WithButton(GamepadButton.LeftStick);
                    var d=VcsLink.Feet.ToGlobalPosition()-start;
                    walk=Mathf.Max(walk,new Vector2(d.x,d.z).magnitude);
                    looked|=Mathf.Abs(Mathf.DeltaAngle(Vcs.Yaw,heading))>1;
                    sprinted|=Vcs.Current.Sprint&&Vcs.Current.Y>.5f;
                    if(walk>.8f&&looked&&sprinted){Next();reason="Waiting for B crouch";}
                    break;
                case 5:case 6:
                    state=state.WithButton(GamepadButton.East);
                    if(stage==5&&Vcs.Current.Crouch&&!Vcs.Current.Prone){crouched=true;Next();reason="Waiting for B prone";}
                    else if(stage==6&&Vcs.Current.Prone){prone=true;Next();reason="Waiting for A rise";}
                    break;
                case 7:case 8:
                    state=state.WithButton(GamepadButton.South);
                    if(stage==7&&Vcs.Current.Crouch&&!Vcs.Current.Prone){rose=true;Next();reason="Waiting for A stand";}
                    else if(stage==8&&!Vcs.Current.Crouch&&!Vcs.Current.Prone){stood=true;Next();reason="Waiting for LT and RT";}
                    break;
                case 9:
                    state.leftTrigger=1;aimed|=Vcs.Current.Aim;
                    if(aimed&&age>.55f&&age<1.6f)state.rightTrigger=1;
                    shots=Math.Max(shots,VcsLink.Shots);
                    if(aimed&&shots>0){Next();reason="Waiting for RB equipment wheel";}
                    break;
                case 10:
                    state=state.WithButton(GamepadButton.RightShoulder);state.rightStick=Vector2.up;
                    if(VcsPad.Wheel){wheel=true;Next();reason="Waiting for RB + View release";}
                    break;
                case 11:
                    state=state.WithButton(GamepadButton.RightShoulder).WithButton(GamepadButton.Select);
                    if(!VcsLink.Local&&!VcsView.Active)
                    {
                        released=true;RemovePad();Next();reason="";return;
                    }
                    break;
            }
        }
        InputSystem.QueueStateEvent(pad,state);
    }
}
