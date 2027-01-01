using System;
using UnityEngine;
using UnityEngine.InputSystem;
using BepInEx.Configuration;
namespace NOInfantry.Squads
{
    internal static class VcsSettings
    {
        static ConfigEntry<bool> irons,pad,ff,compact,inset,prism;
        static ConfigEntry<KeyCode> seat;
        internal static KeyCode SeatKey
        {
            get
            {
                var key=seat?.Value??KeyCode.Tab;
                return key!=KeyCode.None&&(TacticalInput.Reserved(key)||key==VcsInterface.Key)?KeyCode.Tab:key;
            }
        }
        static KeyCode cachedSeat;
        static string seatLabel;
        internal static string SeatLabel
        {
            get
            {
                if(seatLabel==null||SeatKey!=cachedSeat)
                {cachedSeat=SeatKey;seatLabel=cachedSeat.ToString().ToUpperInvariant();}
                return seatLabel;
            }
        }
        static ConfigEntry<int> span;
        static ConfigEntry<bool> headingUp;
        static readonly int[] scales={250,500,1000,2000,5000};
        internal static bool MapInset=>inset?.Value!=false&&!Compact&&VcsInterface.KeepPlot;
        internal static int MapSpan=>span?.Value??5000;
        internal static bool HeadingUp=>headingUp?.Value==true;
        internal static void ToggleDetail()=>compact.Value=!compact.Value;
        internal static bool Prism=>prism?.Value!=false;
        internal static string SightLabel=>Irons?"Iron":Prism?"4–8× + dot":"Holographic";
        internal static void CycleSight()
        {
            if(Irons){prism.Value=true;irons.Value=false;}
            else if(Prism)prism.Value=false;
            else irons.Value=true;
        }
        internal static void ChartSettings()
        {
            VcsCommand.Add("Squad map",MapInset?"Visible":"Hidden","Show or hide the map on foot.",()=>
            {
                bool on=!MapInset;if(on)
                {
                    compact.Value=false;
                    if(!VcsInterface.KeepPlot)VcsInterface.TogglePlot();
                }
                inset.Value=on;
            },MapInset,true);
            VcsCommand.Add("Orientation",HeadingUp?"Heading up":"North up","Change map orientation.",()=>headingUp.Value=!HeadingUp,false,true);
            foreach(var value in scales)
            {
                int width=value;
                VcsCommand.Add(width>=1000?(width/1000)+" km":width+" m",MapSpan==value?"Active":"","Set infantry map width.",()=>span.Value=width,MapSpan==value,true);
            }
        }
        internal static void MapKeys()
        {
            if(!MapInset||span==null||headingUp==null||VcsKit.Zoomed||VcsThermal.Active||VcsView.Blocked||
               VcsTactical.Open||VcsPad.Wheel||Vcs.Roster||DynamicMap.mapMaximized)return;
            int delta=Input.GetKeyDown(KeyCode.Comma)?-1:Input.GetKeyDown(KeyCode.Period)?1:0;
            if(delta!=0)span.Value=scales[Mathf.Clamp(Array.IndexOf(scales,span.Value)+delta,0,scales.Length-1)];
            if(Input.GetKeyDown(KeyCode.Home))headingUp.Value=!headingUp.Value;
        }
        static ConfigEntry<float> scale,dead,effects;
        internal static bool Irons=>irons?.Value==true;
        internal static bool FriendlyFire=>ff?.Value!=false;
        internal static bool Pad=>pad?.Value!=false;
        internal static bool Compact=>compact?.Value==true;
        internal static float Speed=>scale?.Value??185;
        internal static float Dead=>dead?.Value??.17f;
        internal static float Effects=>effects?.Value??.7f;
        internal static void Bind(ConfigFile config)
        {
            VcsInterface.Bind(config);
            seat=config.Bind("Controls","Vehicle station or weapon",KeyCode.Tab,
                "Cycle available seats. In an optic or while slewing a turret, cycle weapons instead. Hold Shift to step back. On board, use Commands and Squad to view your squad.");
            prism=config.Bind("View","Prismatic sight",true,"Fit a variable 4-8x prism with a top red dot to rifles and carbines. Disable for a holographic sight. Iron sights override this option.");
            irons=config.Bind("View","Iron sights",false,"Align to physical rifle and machine-gun sights when aiming. Precision scopes retain magnification.");
            ff=config.Bind("Host rules","Friendly fire",true,"Allow direct player rounds to damage friendly units. The host sets this for everyone. AI safety remains active.");
            pad=config.Bind("Controller","Enable gamepad",true,"Left bumper commands, right bumper equipment. View opens the squad roster, LT + View switches soldiers, RB + View releases control.");
            scale=config.Bind("Controller","Turn speed",185f,new ConfigDescription("Maximum degrees per second at the hip.",new AcceptableValueRange<float>(45,420)));
            dead=config.Bind("Controller","Stick deadzone",.17f,new ConfigDescription("Radial deadzone.",new AcceptableValueRange<float>(.04f,.4f)));
            effects=config.Bind("View","Suppression intensity",.7f,new ConfigDescription("Near-miss vignette and camera response. Zero keeps audio.",new AcceptableValueRange<float>(0,1)));
            compact=config.Bind("View","Minimal interface",false,"Compress equipment and hide the local map and extra squad hints.");
            inset=config.Bind("View","Squad map",true,"Show the local tactical plot on foot. It folds away while using magnified optics.");
            span=config.Bind("View","Squad map range",5000,new ConfigDescription("Full width in metres. Comma zooms in, period zooms out. This does not limit HUD contacts.",new AcceptableValueList<int>(scales)));
            headingUp=config.Bind("View","Squad map heading up",false,"Home toggles between north up and heading up on foot.");
        }
    }

    internal static class VcsLean
    {
        internal static bool AdsQ=>!VcsVehicle.Active&&!Vcs.Roster&&!DynamicMap.mapMaximized&&!VcsScout.Open&&
            VcsLink.Local&&VcsTransit.OnFoot(VcsLink.Local,VcsLink.Index)&&VcsKit.Slot<6&&!VcsKit.Optical&&
            (Input.GetMouseButton(1)||VcsPad.Aim);
        internal static float Amount{get;private set;}
        internal static void Clear()=>Amount=0;
        internal static float Tick(Member m,VcsInput i,bool map)
        {
            bool allowed=!map&&!i.Sprint&&!i.Prone&&!VcsKit.Crew(m)&&!VcsPad.Wheel&&!VcsTactical.Blocked;
            float target=TacticalInput.LeanLeft||VcsInterface.LeanLeft||Input.GetKey(KeyCode.LeftArrow)?-1:
                TacticalInput.LeanRight||VcsInterface.LeanRight||Input.GetKey(KeyCode.RightArrow)?1:VcsPad.Lean;
            if(Mathf.Abs(Amount)<.01f&&allowed&&Mathf.Abs(target)>.5f)VcsSoundPack.Play("Lean",Recording.Cloth,.19f,target*.27f);
            Amount=Mathf.MoveTowards(Amount,allowed?target:0,Time.deltaTime*6);
            return Amount;
        }
        // The view and the host's shot origin use the same obstruction sweep.
        internal static Vector3 Offset(Vector3 origin,float yaw,float amount)
        {
            if(Mathf.Abs(amount)<.001f)return Vector3.zero;
            var direction=Quaternion.Euler(0,yaw,0)*new Vector3(Mathf.Sign(amount),-.16f,0).normalized;
            float span=Mathf.Min(1,Mathf.Abs(amount))*.42f;
            if(Physics.SphereCast(origin,.088f,direction,out var hit,span,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
                span=Mathf.Max(0,hit.distance-.025f);
            return direction*span;
        }
        internal static void Camera(Transform t)
        {
            if(Mathf.Abs(Amount)<.001f)return;
            var delta=Offset(t.position,Vcs.Yaw,Amount);
            t.position+=delta;
            t.rotation*=Quaternion.Euler(0,0,-12*Mathf.Sign(Amount)*delta.magnitude/.42f);
        }
    }

    internal static class VcsPad
    {
        static Gamepad pad;
        static float timeX,timeRB,lastPad=-100f;
        static bool holdX,doneX,loadoutPressed;
        static int selected=-1;
        internal static bool Wheel{get;private set;}
        internal static Vector2 Move,Look,Stick;
        internal static bool Last=>Time.unscaledTime-lastPad<5;
        internal static float FpvPower=>pad==null?0:pad.rightTrigger.ReadValue()-pad.leftTrigger.ReadValue();
        internal static bool Fire=>pad!=null&&pad.rightTrigger.isPressed;
        internal static bool FireDown=>pad!=null&&pad.rightTrigger.wasPressedThisFrame;
        internal static bool FireUp=>pad!=null&&pad.rightTrigger.wasReleasedThisFrame;
        internal static bool Aim=>pad!=null&&pad.leftTrigger.isPressed;
        internal static bool AimDown=>pad!=null&&pad.leftTrigger.wasPressedThisFrame;
        internal static bool Up=>pad!=null&&pad.dpad.up.wasPressedThisFrame;
        internal static bool Down=>pad!=null&&pad.dpad.down.wasPressedThisFrame;
        internal static bool Left=>pad!=null&&pad.dpad.left.wasPressedThisFrame;
        internal static bool Right=>pad!=null&&pad.dpad.right.wasPressedThisFrame;
        internal static bool InteractDown,ReloadDown;
        internal static bool CrewModifier=>pad!=null&&pad.rightShoulder.isPressed;
        internal static bool TrackDown=>pad!=null&&pad.leftShoulder.wasPressedThisFrame;
        internal static bool ConfirmHeld=>pad!=null&&pad.buttonSouth.isPressed;
        internal static bool Confirm=>pad!=null&&pad.buttonSouth.wasPressedThisFrame;
        internal static bool Back=>pad!=null&&pad.buttonEast.wasPressedThisFrame;
        internal static bool RiseDown=>Confirm&&!VcsFirePanel.Open;
        internal static bool LowerDown=>Back&&!VcsFirePanel.Open;
        internal static bool NextDown=>pad!=null&&pad.buttonNorth.wasPressedThisFrame;
        internal static bool Jump=>pad!=null&&pad.buttonSouth.isPressed;
        internal static bool CabDown=>pad!=null&&pad.rightStickButton.wasPressedThisFrame;
        internal static bool SprintDown=>pad!=null&&pad.leftStickButton.wasPressedThisFrame;
        internal static bool RosterDown=>pad!=null&&pad.selectButton.wasPressedThisFrame&&!pad.rightShoulder.isPressed;
        // Rewired can ask for button ownership before our Update runs.
        // Read this one physical chord directly, without advancing pad state.
        internal static bool SwitchChord
        {
            get
            {
                var p=VcsSettings.Pad?Gamepad.current:null;
                return p!=null&&p.added&&p.selectButton.wasPressedThisFrame&&
                    p.leftTrigger.isPressed&&!p.rightShoulder.isPressed;
            }
        }
        // A Rewired joystick may be a flight stick rather than a gamepad.
        // Require an actual pad edge and leave Start and all stick axes alone.
        internal static bool Uses(TacticalInput.Edge edge)
        {
            var p=VcsSettings.Pad?Gamepad.current:null;
            if(p==null||!p.added)return false;
            bool Active(UnityEngine.InputSystem.Controls.ButtonControl button)=>edge switch
            {
                TacticalInput.Edge.Down=>button.wasPressedThisFrame,
                TacticalInput.Edge.Up=>button.wasReleasedThisFrame,
                _=>button.isPressed
            };
            return Active(p.leftShoulder)||Active(p.rightShoulder)||Active(p.buttonEast)||Active(p.buttonWest)||
                Active(p.buttonSouth)||Active(p.buttonNorth)||Active(p.selectButton)||Active(p.leftStickButton)||
                Active(p.rightStickButton)||Active(p.leftTrigger)||Active(p.rightTrigger)||
                Active(p.dpad.up)||Active(p.dpad.down)||Active(p.dpad.left)||Active(p.dpad.right);
        }
        internal static bool ReleaseDown=>pad!=null&&pad.selectButton.wasPressedThisFrame&&pad.rightShoulder.isPressed;
        internal static bool FollowDown=>!Aim&&Left;
        internal static bool HoldDown=>!Aim&&Down;
        internal static bool PointDown=>!Aim&&Up;
        internal static int Zoom=>Aim?Up?-1:Down?1:0:0;
        internal static float Lean=>!Aim||pad==null?0:pad.dpad.x.ReadValue();
        static Vector2 Radial(Vector2 stick)
        {
            float magnitude=stick.magnitude;
            return magnitude<VcsSettings.Dead?Vector2.zero:stick.normalized*Mathf.InverseLerp(VcsSettings.Dead,1,magnitude);
        }
        internal static void Reset()
        {
            Wheel=loadoutPressed=holdX=doneX=InteractDown=ReloadDown=false;selected=-1;
            Move=Stick=Look=Vector2.zero;
        }
        internal static void Tick()
        {
            pad=VcsSettings.Pad&&Application.isFocused&&!VcsView.InMenu&&!NativeInfantryPage.TextEntryFocused?Gamepad.current:null;
            if(pad==null||!pad.added)
            {
                pad=null;Reset();VcsTactical.Pad(false,Vector2.zero,false,false,false,false);return;
            }
            Move=Radial(pad.leftStick.ReadValue());
            Stick=Radial(pad.rightStick.ReadValue());
            Look=Stick*(.24f+.76f*Stick.sqrMagnitude)*VcsSettings.Speed*Mathf.Min(Time.unscaledDeltaTime,.05f)/2.3f;
            if(Move!=Vector2.zero||Stick!=Vector2.zero||Fire||Aim||Confirm||Back||NextDown||RosterDown||
                Up||Down||Left||Right||SprintDown||pad.rightStickButton.isPressed||pad.buttonWest.isPressed||pad.leftShoulder.isPressed||pad.rightShoulder.isPressed)lastPad=Time.unscaledTime;
            if(pad.buttonWest.wasPressedThisFrame){timeX=Time.unscaledTime;holdX=true;doneX=false;}
            InteractDown=holdX&&!doneX&&pad.buttonWest.isPressed&&Time.unscaledTime-timeX>=.32f;
            if(InteractDown)doneX=true;
            ReloadDown=holdX&&!doneX&&pad.buttonWest.wasReleasedThisFrame;
            if(!pad.buttonWest.isPressed)holdX=false;
            bool available=VcsLink.Local&&VcsLink.Local.Mode==SquadMode.Ground&&!Vcs.Roster&&!DynamicMap.mapMaximized&&
                !VcsFirePanel.Open&&!VcsTransport.Menu&&!VcsCommand.Busy&&!VcsDeath.Blocked&&!VcsVehicle.Active&&
                !VcsDeployment.Open&&!VcsScout.Open&&!VcsMotorcycle.Active&&!VcsCannonLoad.Active&&
                !VcsDirectLoad.Active&&!VcsHowitzer.Active;
            if(!available){Wheel=loadoutPressed=false;selected=-1;}
            VcsTactical.Pad(available&&pad.leftShoulder.isPressed,Stick,available&&pad.rightStickButton.isPressed,
                available&&pad.dpad.right.wasPressedThisFrame&&!VcsKit.Optical&&!Aim,
                available&&VcsKit.Optical&&Right,available&&VcsKit.Optical&&NextDown);
        }
        internal static bool Loadout(Squad s)
        {
            if(pad==null)return false;
            var m=s.Members[VcsLink.Index];
            if(VcsFortification.Is(FieldOperators.For(m)?.Field))
            {
                Wheel=loadoutPressed=false;selected=-1;
                return false; // Y cycles the physical guns in VcsKit.Commands.
            }
            // A shoulder button released after leaving a vehicle did
            // not start a soldier loadout gesture.
            if(pad.rightShoulder.wasPressedThisFrame){loadoutPressed=true;timeRB=Time.unscaledTime;selected=-1;}
            if(loadoutPressed&&pad.rightShoulder.isPressed)
            {
                if(Time.unscaledTime-timeRB>.15f)Wheel=true;
                if(Wheel&&Stick.sqrMagnitude>.25f)selected=(Mathf.RoundToInt(Mathf.Atan2(Stick.x,Stick.y)*4/Mathf.PI)+8)%8;
                return true;
            }
            if(loadoutPressed&&pad.rightShoulder.wasReleasedThisFrame)
            {
                bool tap=!Wheel;
                Wheel=loadoutPressed=false;
                int pick=selected;
                selected=-1;
                if(tap){VcsKit.QuickGrenade();return true;}
                if(pick<0)return true;
                return VcsKit.Equip((byte)(pick==0?VcsKit.Default(m):pick));
            }
            if(NextDown&&!VcsKit.Optical)
            {
                if(VcsKit.PanelCapable(m)&&VcsKit.Slot==2){VcsTube.Open(s,m);return true;}
                return VcsKit.Equip(VcsKit.Slot==VcsKit.Default(m)&&VcsKit.Available(m,1)?(byte)1:VcsKit.Default(m));
            }
            return false;
        }
        internal static void Draw()
        {
            if(Wheel)VcsHud.EquipmentWheel(selected);
        }
    }
    internal static partial class VcsHud
    {
        internal static void EquipmentWheel(int selected)
        {
            var s=VcsLink.Local;
            if(!s||(uint)VcsLink.Index>=s.Members.Length)return;
            var m=s.Members[VcsLink.Index];
            float radius=Mathf.Min(224,Mathf.Min(w,h)*.38f);
            string title="Equipment";
            // A neutral release uses the same grenade shortcut as a tap.
            byte quick=(byte)(VcsKit.Slot==6?7:6);
            string detail=VcsKit.Available(m,quick)?quick==6?"Release for frag":"Release for smoke":"Select equipment";
            var accent=Bright;
            for(int i=0;i<8;i++)
            {
                byte slot=(byte)(i==0?VcsKit.Default(m):i);
                bool issued=VcsKit.Available(m,slot),on=selected==i;
                var color=WheelSector(8,i,radius,on,issued,out var center);
                if(!issued)
                {
                    Box(center.x-6,center.y-1,12,2,on?Amber:Line);
                    if(on){detail="Not issued";accent=Amber;}
                    continue;
                }
                string name=VcsKit.Name(m,slot);
                int count=slot>=6?VcsGrenades.Count(m,slot):-1;
                string label=slot==6?"Frag   ×"+count:slot==7?"Smoke   ×"+count:
                    slot==3?"Binoculars":slot==4?"Spotting scope":slot==5?"Engineer kit":name;
                var ink=count==0?Amber:color;
                Symbol(m,slot,center.x-20,center.y-10,ink);
                Text(center.x-54,center.y+12,108,label,ink,label.Length>=13?11:12,TextAnchor.MiddleCenter,on);
                if(slot==VcsKit.Slot)Box(center.x-8,center.y+23,16,2,Mint);
                if(!on)continue;
                title=name;accent=ink;
                detail=count==0?"Pouch empty":slot==VcsKit.Slot?"Equipped":"Release to equip";
            }
            WheelHub(radius,title,detail,accent,Vector2.zero,"Right stick   Select       Release RB   Equip");
        }
    }
}
