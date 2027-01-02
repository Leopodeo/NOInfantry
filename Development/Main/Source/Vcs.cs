using System;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using NuclearOption.Networking;
[assembly: InternalsVisibleTo("VcsPeerTest")]

namespace NOInfantry.Squads
{
    internal struct VcsInput
    {
        internal float X,Y,Yaw,Pitch,Lean;
        internal byte Slot;
        internal ushort Breech;
        internal byte Handle,Stroke;
        internal bool Aim,Fire,Crouch,Prone,Sprint,Reload;
    }

    internal static class VcsRules
    {
        internal static bool Eligible(Squad s,int i)
        {
            if(!VcsMotor.Eligible(s,i))return false;
            if(s.Mode==SquadMode.Ejected)
            {
                // Preserve observation during the native crash response. Only
                // succession from the lost operator can change the survivor.
                int holder=VcsLink.ControlledMember(s);
                return holder==i||s.Server&&holder>=0&&!VcsMotor.Eligible(s,holder);
            }
            if(s.Mode==SquadMode.Ground)
                return s.Passage==null && s.ShelterSlots==null && !UrbanShelter.IsApproaching(s)
                    && !Demolition.Planting(s,s.Members[i]);
            return s.Mode==SquadMode.Carried||s.Mode==SquadMode.Deploying||
                s.Mode==SquadMode.Boarding||s.Mode==SquadMode.Paradropping;
        }

        // Deployment order is the chain of succession. Changing seats never changes seniority.
        internal static int Leader(Squad s)
        {
            if(s!=null && s.Members!=null)
                for(int i=0;i<s.Members.Length;i++)if(Eligible(s,i))return i;
            return -1;
        }

        internal static int Cycle(Squad s,int from,int step)
        {
            for(int i=1;i<=s.Members.Length;i++)
            {
                int next=(from+i*step+s.Members.Length)%s.Members.Length;
                if(Eligible(s,next))return next;
            }
            return -1;
        }
    }

    [BepInPlugin("leo.vcs.infantry","NOInfantry: BattleSpace","0.18.2")]
    [BepInProcess("NuclearOption.exe")]
    [BepInDependency("leo.no.infantry","0.9.43")]
    public sealed class Vcs : BaseUnityPlugin
    {
        static ConfigEntry<float> sensitivity,volume;
        static ConfigEntry<KeyCode> returnKey;
        static ConfigEntry<bool> inverted;
        internal static float Gain=>VcsFoley.Radio?volume.Value:0;
        internal static float LookScale=>Mathf.Clamp(sensitivity.Value,.05f,15f);
        internal static bool LookInverted=>inverted.Value;
        internal static KeyCode ReleaseKey
        {
            get
            {
                var key=returnKey?.Value??KeyCode.F9;
                if(key==KeyCode.None)return key;
                if(TacticalInput.Reserved(key)||key==VcsInterface.Key||key==VcsSettings.SeatKey||
                    key==VcsInterface.SightKey)return KeyCode.F9;
                return key;
            }
        }
        internal static string ReturnKey=>ReleaseKey.ToString().ToUpperInvariant();
        internal static float Yaw,Pitch,Aim,Stride,Kick,Travel,Restore;
        internal static Vector2 Sway;
        internal static VcsInput Current;
        internal static bool Roster;
        internal static int CursorIndex;
        internal static string Notice;
        internal static bool RoleNotice;
        internal static float Until,StartTime;
        static Squad selected,previous;
        static int member=-1,shots;
        static bool safe,wasRunning;
        static float nextMap,damage,lastHealth;
        internal static float Hurt=>damage;
        internal static Squad Selected()
        {
            VcsManifest.Scan();
            if(VcsManifest.Current!=null)return VcsManifest.Current.Live;
            var a=NativeInfantryPage.Selection(DynamicMap.i);
            return a.Length==1?a[0]:null;
        }
        HarmonyLib.Harmony hooks;
        bool ready;
        // A disabled component remains discoverable by the main menu without registering any gameplay hooks.
        public ConfigEntry<bool> BattleSpaceActivation { get; private set; }
        public bool BattleSpaceReady => ready;
        void Awake()
        {
            // Legacy cores have no activation UI. Keep standalone installs working there.
            bool bundled=typeof(Plugin).Assembly.GetType("NOInfantry.Squads.BattleSpaceMenu")!=null;
            if(bundled)
            {
                BattleSpaceActivation=Config.Bind("General","BattleSpaceEnabled",false,
                    "Enable NOInfantry: BattleSpace on the next launch. Can also be changed above Singleplayer.");
                if(!BattleSpaceActivation.Value)
                {
                    Logger.LogInfo("BattleSpace is installed and inactive.");
                    enabled=false;
                    return;
                }
            }
            VcsSettings.Bind(Config);
            VcsVehicle.BindMap(Config);
            VcsSoundPack.Init(this,Config);
            sensitivity=Config.Bind("View","Mouse scale",2.3f,"Degrees per mouse axis unit at the hip.");
            inverted=Config.Bind("View","Invert vertical",false,"Reverse vertical aim.");
            volume=Config.Bind("Sound","Radio gain",.34f,"Interface cues (0 to 1).");
            returnKey=Config.Bind("Controls","Return",KeyCode.F9,"Release your soldier and return to the previous view.");
            hooks=new HarmonyLib.Harmony("leo.vcs.infantry");
            try
            {
                var core=BepInEx.Bootstrap.Chainloader.PluginInfos["leo.no.infantry"];
                var checkedMembers=VcsCompatibility.Check(Info.Location,core.Location);
                if(core.Instance.GetType().Assembly!=typeof(Plugin).Assembly)throw new NotSupportedException("Remove the integrated preview and restore stock NOInfantry.");
                Logger.LogInfo("Matched "+checkedMembers+" NOInfantry member references.");
                VcsRecoilless.PrepareTeam();
                hooks.PatchAll(typeof(Vcs).Assembly);
                VcsFoley.Bind(hooks);
                VcsTransport.BindPassengerOrders();
                VcsMovementStartup.Prepare();
                SquadHandoff.Busy=VcsTransport.HandoffBlock;
                SquadHandoff.Transferred=VcsTransport.GroundHandoff;
                ready=true;
                if(!Application.isBatchMode && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
                    VcsAtlasPixels.Warm();
                Logger.LogInfo("NOInfantry: BattleSpace 0.18.2 attached to NO Infantry "+core.Metadata.Version+" from "+core.Location);
            }
            catch(Exception e)
            {
                enabled=false;
                VcsRecoilless.Rollback();
                hooks.UnpatchSelf();
                Logger.LogError("NOInfantry: BattleSpace disabled. Could not attach to this NOInfantry build. "+e);
                return;
            }
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"-agentic")<0)
                VcsTraining.InstallVcs(Application.persistentDataPath,message=>Logger.LogWarning(message));
        }
        internal static void Notify(string message)
        {
            RoleNotice=false;
            Notice=message;
            Until=Time.unscaledTime+3f;
        }
        internal static void TakeSelected()
        {
            if(VcsVehicle.Pending){Notify("Waiting for crew station");return;}
            if(VcsManifest.Pending||VcsLink.Pending)return;
            Squad s=Selected();
            if(GameManager.GetLocalAircraft(out var a)&&a&&!a.disabled&&!a.HasEjected()&&
                (!a.IsLanded()||a.rb!=null&&a.rb.linearVelocity.sqrMagnitude>4f))
            {Notify("Park your aircraft or enter spectator view first.");VcsAudio.Cue(3);return;}
            if(VcsManifest.Current!=null)VcsManifest.Take();
            else
            {
                int i=VcsRules.Leader(s);
                if(i<0){Notify("Select a friendly squad or a transport with infantry.");return;}
                VcsLink.Take(s,i);
            }
            if(s&&VcsLink.Local==s&&DynamicMap.mapMaximized)DynamicMap.i.Minimize();
        }
        internal static void RegroupSelected()=>VcsOrders.Regroup(Selected());
        static void SetMember()
        {
            var s=VcsLink.Local;var i=VcsLink.Index;
            if(previous==s&&member==i)return;
            VcsInfantryMusic.Clear();
            Roster=false;safe=true;Aim=Stride=Kick=Travel=Restore=damage=0;Sway=Vector2.zero;
            stance=0;ResetSprint();VcsLean.Clear();VcsTube.Clear();VcsLanyard.Clear();VcsCannonLoad.Clear();VcsDirectLoad.Clear();VcsHandling.Reset();VcsPad.Reset();VcsFirePanel.Close();VcsKit.SelectMember(s,i);
            VcsShotFX.Clear();
            if(s!=null&&s.Members!=null&&(uint)i<s.Members.Length)
            {
                var m=s.Members[i];
                lastHealth=m.Part.hitPoints;
                StartTime=Time.unscaledTime;
                if(s!=previous)
                {Yaw=m.Part.transform.eulerAngles.y;Pitch=0;}
                shots=VcsLink.Shots;
                VcsAudio.Cue(0);
                if(DynamicMap.mapMaximized&&DynamicMap.i)DynamicMap.i.Minimize();
                string role=VcsHud.RoleName(m)+(i==VcsRules.Leader(s)?"   ·   Lead":"");
                Notify(VcsInterface.Tips&&previous!=s&&!VcsPad.Last&&!(s.Mode==SquadMode.Carried&&VcsInterface.LiveControls)?role+"      "+VcsInterface.KeyText+"  Orders    Ctrl+Tab  Switch":role);
                RoleNotice=true;
            }
            else if(member>=0)
            {
                VcsAudio.Cue(1);
                Notify("Soldier released   /   AI in control");
            }
            previous=s;member=i;
            VcsOrders.Nearby=null;
        }
        static int stance;
        static bool latched,pressing,modified;
        static float shiftStart;
        static void ResetSprint(){latched=pressing=modified=false;}
        static bool SprintKey(bool map)
        {
            bool held=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
            if(held&&!pressing){pressing=true;shiftStart=Time.unscaledTime;modified=false;}
            if(pressing&&(TacticalInput.CycleAttempt||TacticalInput.Reversing||Input.GetMouseButtonDown(0)||map&&Input.GetMouseButtonDown(1)||
                Down(KeyCode.E)))modified=true;
            if(pressing&&!held)
            {
                if(!modified)latched=Time.unscaledTime-shiftStart<=.23f?!latched:false;
                pressing=modified=false;
            }
            return held||latched;
        }
        static bool Down(KeyCode k)=>Input.GetKeyDown(k);
        static void Choose(Squad s,int index)
        {
            if(!VcsRules.Eligible(s,index)){VcsAudio.Cue(3);Vcs.Notify("That soldier is unavailable.");return;}
            if(member!=index)VcsLink.Take(s,index);
            Roster=false; safe=true;
        }
        internal static void SwitchMember()
        {
            var squad=VcsLink.Local;
            if(!squad||VcsLink.Pending||VcsVehicle.Active||VcsMotorcycle.Active)return;
            int next=VcsRules.Cycle(squad,VcsLink.Index,TacticalInput.Reverse?-1:1);
            if(next>=0&&next!=VcsLink.Index)Choose(squad,next);
            else Notify("No other available squad member");
            safe=true;
        }
        static void Commands()
        {
            if(VcsRecon.DeskOpen){VcsRecon.DeskInput();safe=true;return;}
            if(VcsRecon.PilotInput()){safe=true;return;}
            if(TacticalInput.CycleAttempt)
            {
                if(TacticalInput.SwitchMember)SwitchMember();
                safe=true;modified=true;return;
            }
            if(VcsCommand.Handle()){safe=true;return;}
            var returnButton=ReleaseKey;
            bool release=returnButton!=KeyCode.None&&Down(returnButton)||VcsPad.ReleaseDown;
            // A drone on the chart owns A/Y and both sticks. A vehicle or
            // airbase under the cursor cannot intercept a receiver command.
            if(!release&&VcsScout.Open&&VcsScout.MapCommands(VcsLink.Local)){safe=true;return;}
            if(!release&&VcsTransport.Commands()){safe=true;return;}
            if(VcsDeployment.Commands())return;
            if(VcsVehicle.Commands(release))return;
            var s=VcsLink.Local;
            if((s||VcsLink.Pending||VcsManifest.Pending)&&release)
            {VcsManifest.Cancel();VcsLink.Release();return;}
            if(VcsView.InMenu||NativeInfantryPage.TextEntryFocused||NuclearOption.MissionEditorScripts.InputFieldChecker.InsideInputField)return;
            if(DynamicMap.mapMaximized)
            {
                if(VcsTransport.RemovePingAtCursor())return;
                if(TacticalInput.PilotPing){VcsJourney.Ping(true);return;}
                if(Time.unscaledTime>=nextMap||Down(KeyCode.E)||Down(KeyCode.Tab)||VcsPad.RosterDown){selected=Selected();nextMap=Time.unscaledTime+.15f;}
                if(!selected&&VcsManifest.Current==null&&(Down(KeyCode.E)||VcsPad.Confirm))
                {
                    var requested=SquadHandoff.Selected();
                    if(requested)
                    {
                        if(SquadHandoff.Waiting(requested))SquadHandoff.Cancel();
                        else SquadHandoff.Request(requested);
                        return;
                    }
                }
                if(VcsDeployment.GroupInput(selected,true))return;
                if(VcsManifest.Count>1)
                {
                    if(!TacticalInput.Alt&&Down(KeyCode.LeftArrow))VcsManifest.Cycle(-1);
                    if(!TacticalInput.Alt&&Down(KeyCode.RightArrow))VcsManifest.Cycle(1);
                    selected=VcsManifest.Current?.Live;
                }
                if(VcsPad.PointDown&&VcsJourney.Aboard){VcsJourney.MarkAtCursor();return;}
                if((Down(KeyCode.E)||VcsPad.Confirm)&&(selected||VcsManifest.Current!=null))TakeSelected();
                if(Roster&&Down(KeyCode.Tab)||VcsPad.RosterDown){Roster=!Roster;CursorIndex=VcsRules.Leader(selected?selected:s);}
                return;
            }
            selected=null;VcsManifest.ClearSelection();
            if(!s||VcsView.Blocked)return;
            if(VcsCannonLoad.Active||VcsHowitzer.Active||VcsDirectLoad.Active){safe=true;return;}
            if(VcsFirePanel.Open){VcsFirePanel.Inputs(s);safe=true;return;}
            if(!Roster&&s.Mode==SquadMode.Ground&&VcsScout.Commands(s)){safe=true;return;}
            if(TacticalInput.RosterTab(Down(KeyCode.Tab))||VcsPad.RosterDown)
            {
                Roster=!Roster;CursorIndex=member;safe=true;VcsAudio.Cue(2);return;
            }
            if(Roster)
            {
                if(VcsCommand.RosterClick(s,out int slot)){if(slot>=0)Choose(s,slot);safe=true;return;}
                if(VcsDeployment.GroupInput(null,false))return;
                // Keep the roster shortcuts live without feeding D-pad
                // navigation, MMB or number keys to the weapon handler.
                if(s.Mode==SquadMode.Ground)
                {
                    if(TacticalInput.FollowPressed){VcsFollow.Toggle(s);return;}
                    if(Down(KeyCode.H)){VcsOrders.Hold(s);return;}
                }
                if(Down(KeyCode.DownArrow)||VcsPad.Down||Input.mouseScrollDelta.y<0)CursorIndex=VcsRules.Cycle(s,CursorIndex,1);
                if(Down(KeyCode.UpArrow)||VcsPad.Up||Input.mouseScrollDelta.y>0)CursorIndex=VcsRules.Cycle(s,CursorIndex,-1);
                if(Down(KeyCode.Return)||VcsPad.Confirm||Input.GetMouseButtonDown(2))Choose(s,CursorIndex);
                for(int j=0;j<Mathf.Min(s.Members.Length,10);j++)
                    if(Down(j==9?KeyCode.Alpha0:KeyCode.Alpha1+j))Choose(s,j);
                return;
            }
            if(GlideOrders.Active&&(Input.GetMouseButtonDown(2)||VcsPad.PointDown))
            {GlideOrders.Look();return;}
            if(TacticalInput.PilotPing){VcsJourney.Ping(false);return;}
            if(TacticalInput.SetLz){VcsJourney.OpenDropMap(0);safe=true;return;}
            if(VcsTransit.OnFoot(s,member))
            {
                if(VcsMotorcycle.Commands(s)){safe=true;return;}
                if(!Roster&&VcsTactical.Inputs(s)){safe=true;return;}
                if(VcsMedical.Assisting(s.Members[member])){safe=true;return;}
                if(!Roster&&VcsPad.Loadout(s)){safe=true;return;}
                if(!Roster&&VcsKit.Commands(s))safe=true;
                if(!Roster&&(TacticalInput.FollowPressed||VcsPad.FollowDown))VcsFollow.Toggle(s);
                else if(Down(KeyCode.H)||VcsPad.HoldDown)VcsOrders.Hold(s);
                else if(VcsPad.PointDown)VcsOrders.Point(s);
            }
            else if(s.Mode==SquadMode.Carried&&(VcsPad.PointDown)&&DynamicMap.i)
            {
                Roster=false;safe=true;VcsJourney.OpenDropMap(0);
                if(VcsPad.Last)Notify("Point at clear ground and press D-pad up to set the LZ.");
                return;
            }
            if(!Roster&&s.Mode==SquadMode.Carried&&VcsView.Active)
            {
                VcsDismount.Inputs();
                return;
            }
            if((TacticalInput.InteractPressed&&VcsOrders.Nearby||VcsPad.InteractDown&&!VcsKit.Nearby)&&!Roster&&s.Mode==SquadMode.Ground)VcsOrders.Use(s);
        }
        static void ReadMoveAxes(ref VcsInput x)
        {
            float Key(KeyCode k)=>Input.GetKey(k)?1:0;
            x.X=Key(KeyCode.D)-Key(KeyCode.A);x.Y=Key(KeyCode.W)-Key(KeyCode.S);
            if(VcsPad.Move.sqrMagnitude>.001f){x.X=VcsPad.Move.x;x.Y=VcsPad.Move.y;}
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static VcsInput ReadInput()
        {
            if(VcsDeath.Blocked)return VcsDeath.Neutral();
            var team=VcsLink.Local;
            if(!team||!VcsTransit.OnFoot(team,VcsLink.Index)||VcsLink.Index<0||FieldOperators.Detached(team.Members[VcsLink.Index]))stance=0;
            var x=new VcsInput{Yaw=Yaw,Pitch=Pitch,Slot=VcsKit.Slot,Crouch=stance>0,Prone=stance==2};
            bool map=DynamicMap.mapMaximized;
            if(VcsCommand.Busy||VcsRecon.DeskOpen||VcsRecon.DeskClosedThisFrame){safe=true;pressing=false;if(VcsMotorcycle.Active)x.Sprint=true;return x;}
            if(VcsScout.Open)
            {
                safe=true;ResetSprint();
                if(VcsFpvHands.CanWalk(team))
                {
                    ReadMoveAxes(ref x);
                    x.Crouch|=Input.GetKey(KeyCode.LeftControl)&&!TacticalInput.Cycling;
                }
                return x;
            }
            if(team&&VcsCannonLoad.Active)
            {
                VcsCannonLoad.Filter(ref x);safe=true;pressing=false;return x;
            }
            if(team&&VcsDirectLoad.Active)
            {
                VcsDirectLoad.Filter(ref x);safe=true;pressing=false;return x;
            }
            if(team&&VcsHowitzer.Active)
            {
                VcsHowitzer.Filter(ref x);safe=true;pressing=false;return x;
            }
            if(!team||GameManager.IsHeadless||!Application.isFocused||VcsView.InMenu||VcsDismount.Pointer||TacticalInput.LeavingOverlay||
                VcsFirePanel.Open||VcsTransport.Menu||Roster||Time.timeScale<=0||VcsVehicle.Active||VcsPad.Wheel||VcsTactical.Blocked||VcsDeployment.Open||VcsTube.Locked)
            {safe=true;pressing=false;if(VcsMotorcycle.Active)x.Sprint=true;return x;}
            if(VcsMotorcycle.Active){stance=0;safe=true;ResetSprint();return VcsMotorcycle.ReadInput(map);}
            if(map)safe=true;else if(!Input.GetMouseButton(0)&&!VcsPad.Fire)safe=false;
            bool foot=VcsTransit.OnFoot(team,VcsLink.Index);
            x.Aim=foot&&!map&&x.Slot<6&&(Input.GetMouseButton(1)||VcsPad.Aim);
            if(VcsThermal.Pointer){safe=true;pressing=false;return x;}
            float scale=Mathf.Clamp(sensitivity.Value,.05f,15f)*VcsKit.Sensitivity(Aim);
            var delta=map?Vector2.zero:new Vector2(Input.GetAxisRaw("Mouse X"),Input.GetAxisRaw("Mouse Y"))*scale+VcsPad.Look*2.3f*VcsKit.Sensitivity(Aim);
            Sway=Vector2.Lerp(Sway,Vector2.ClampMagnitude(delta,4),1-Mathf.Exp(-16*Time.deltaTime));
            x.Yaw=Yaw=Mathf.Repeat(Yaw+delta.x,360);
            x.Pitch=Pitch=Mathf.Clamp(Pitch+(inverted.Value?1:-1)*delta.y,-84,84);
            ReadMoveAxes(ref x);
            if(!foot)
            {
                ResetSprint();
                if(team.Mode==SquadMode.Paradropping)
                {
                    if(map)x.X=x.Y=0;
                }
                else VcsTransit.Read(team,ref x,map);
                return x;
            }
            // Legacy Unity may report the German Y key by its physical US position.
            if(!map&&!FieldOperators.Detached(team.Members[VcsLink.Index]))
            {
                if(Down(KeyCode.C)||VcsPad.LowerDown)stance=Mathf.Min(2,stance+1);
                else if(Down(KeyCode.Y)||Down(KeyCode.Z)||VcsPad.RiseDown)stance=Mathf.Max(0,stance-1);
            }
            x.Prone=stance==2;
            x.Crouch=stance>0||Input.GetKey(KeyCode.LeftControl)&&!TacticalInput.Cycling;
            if(VcsPad.SprintDown)latched=!latched;
            bool run=SprintKey(map);
            if(x.Crouch)latched=false;
            x.Sprint=run&&!x.Crouch&&x.Y>0;
            x.Lean=VcsLean.Tick(team.Members[VcsLink.Index],x,map);
            x.Fire=!safe&&!x.Sprint&&(Input.GetMouseButton(0)||VcsPad.Fire);
            x.Reload=!map&&(Down(KeyCode.R)||VcsPad.ReloadDown);
            VcsKit.Filter(ref x);
            VcsTube.Filter(team,ref x);
            return x;
        }
        void Update()
        {
            if(!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)
            {if(wasRunning)ResetAll();return;}
            wasRunning=true;
            if(GameManager.IsHeadless||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
            {VcsDeath.Tick();VcsManifest.Tick();VcsLink.Tick(VcsLink.Local?ReadInput():default);VcsVehicle.Tick();VcsScout.Tick();VcsTactical.Tick();VcsDeployment.Tick();VcsIndirect.Tick();VcsGrenades.Tick();VcsFeedback.Tick();VcsFollow.Tick();VcsJourney.Tick();return;}
            try
            {
                VcsDeath.Tick();
                SetMember();
                if(VcsView.LostAircraftContext)VcsLink.Release();
                VcsPad.Tick();TacticalInput.Sample();VcsCommand.BeforeInput();VcsTube.Tick();VcsCannonLoad.Tick();VcsDirectLoad.Tick();
                VcsDismount.UpdatePointer();VcsThermal.Cursor();
                VcsFirePanel.Validate();
                if(!VcsDeath.Blocked)Commands();
                VcsCommand.SyncRoster();
                VcsManifest.Tick();
                SetMember();
                Current=ReadInput();
                VcsLink.Tick(Current);VcsVehicle.Tick();VcsScout.Tick();VcsTactical.Tick();VcsDeployment.Tick();VcsIndirect.Tick();VcsGrenades.Tick();VcsFeedback.Tick();
                VcsFollow.Tick();
                VcsJourney.Tick();
                SetMember();
                var s=VcsLink.Local;
                if(!s){VcsView.Tick(null,-1,Vector3.zero,0,0,false,0,0);VcsHands.Clear();return;}
                float dt=Time.deltaTime;
                float hp=s.Members[member].Part.hitPoints;
                bool hurt=hp<lastHealth;
                damage=hurt?1:Mathf.MoveTowards(damage,0,dt*1.65f);lastHealth=hp;
                Kick=Mathf.MoveTowards(Kick,0,dt*7);
                int fired=Mathf.Max(0,VcsLink.Shots-shots);
                VcsInfantryMusic.Tick(s,fired,hurt);
                if(VcsLink.Shots>shots)
                {
                    Kick=1;
                    VcsVisualMotion.Shot(s.Members[member],fired,ref Pitch,ref Yaw);
                    if(VcsVisualMotion.Heavy(s.Members[member]))VcsSoundPack.Play("Precision20",Recording.LowTail,.65f,0,.84f);
                }
                shots=VcsLink.Shots;
                Aim=Mathf.MoveTowards(Aim,(VcsVehicle.Active?VcsVehicle.Aiming:Current.Aim)&&!VcsHands.Reloading?1:0,Mathf.Min(dt,.05f)*6.6f);
                Restore=Mathf.MoveTowards(Restore,VcsHands.Reloading?1:0,dt*4);
                Travel=Mathf.MoveTowards(Travel,Current.X!=0||Current.Y!=0?Current.Sprint?1.45f:Current.Prone?.23f:Current.Crouch?.46f:1f:0,dt*6);
                Stride+=dt*(Current.Sprint?13:Current.Crouch?6:9);
                VcsView.Tick(s,member,VcsLink.Feet,Yaw,Pitch,Current.Crouch,Aim,
                    Mathf.Sin(Stride*2)*.012f*Travel*(1-.82f*Aim));
                if(VcsScout.Open){VcsRifleGlass.Stow();return;}
                if(VcsMotorcycle.Active){VcsRifleGlass.Stow();VcsMotorcycle.HideWeapons();return;}
                VcsOrders.Scan(s);
                VcsHandling.Tick(s.Members[member],fired);
                VcsHands.Tick(s.Members[member],VcsView.Camera,(VcsTransit.OnFoot(s,member)||VcsVehicle.Door)&&!VcsView.Blocked&&!VcsCannonLoad.Station&&!VcsDirectLoad.Station);
                VcsKit.Tick(s,member);
                VcsTools.Preview(s);
                if(VcsTransit.OnFoot(s,member))
                    VcsShotFX.Tick(s,member,!VcsView.Blocked?fired:0,VcsView.Camera);
                else VcsShotFX.Clear();
            }
            catch(Exception e)
            {
                Logger.LogError(e);
                VcsLink.Release(); ResetAll();
                Notify("Infantry control released. See BepInEx log.");
            }
        }
        void OnGUI()
        {
            if(VcsDeath.Draw())return;
            if(!wasRunning||Application.isBatchMode||Event.current.type!=EventType.Repaint)return;
            if(!VcsRecon.DeskOpen&&!VcsCommand.Open&&!VcsDeployment.Open&&!VcsTransport.Menu){VcsHud.Draw(DynamicMap.mapMaximized?selected:null);VcsVehicle.Draw();VcsControlStrip.Draw();}
            VcsDeployment.Draw();
            if(!VcsCommand.Open)VcsTransport.Draw();
            VcsCommand.Draw();
            VcsRecon.DrawDesk();
        }
        static void ResetAll()
        {
            MissionStrip.Clear();TacticalInput.Clear();VcsCommand.Clear();VcsInterface.Clear();VcsDeath.Clear();VcsMotorcycle.Clear();
            VcsDeployment.Clear();VcsVehicle.Clear();VcsTactical.Clear();VcsPad.Reset();VcsTube.Clear();VcsLanyard.Clear();VcsCannonLoad.Clear();VcsDirectLoad.Clear();VcsLean.Clear();VcsFeedback.Clear();VcsInfantryMusic.Clear();
            VcsFirePanel.Close();VcsIndirect.Clear();VcsGrenades.Clear();ResetSprint();VcsDismount.Close();VcsScout.Clear();VcsFollow.Clear();VcsLink.Clear();VcsJourney.Clear();VcsManifest.ClearSelection();VcsManifest.Cancel();
            VcsTools.ClearPreview();VcsKit.Clear();VcsDatalink.Clear();VcsShotFX.Clear();
            VcsHands.Clear();VcsView.Clear();VcsOrders.Clear();
            wasRunning=Roster=false;member=-1;selected=previous=null;Notice=null;
        }
        void OnDestroy(){if(!ready)return;SquadHandoff.Busy=null;SquadHandoff.Transferred=null;try{ResetAll();VcsAudio.Clear();VcsSoundPack.Clear();}finally{hooks.UnpatchSelf();}}
    }
}
