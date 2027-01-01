using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Resolve ownership on first use, even when native Update precedes Vcs.Update.
    // The chosen owner stays fixed through the rest of the frame. Menu changes
    // caused by this press can't deliver a second action to a different context.
    [HarmonyPatch]
    internal static class TacticalInput
    {
        enum Context { None, Menu, Crew, Map, Scout, Passenger, Foot, Optical, Riding, Specialist, Airborne }
        static Context context;
        static int stamp=-1,crewThermalFrame=-1;
        static bool cycleHeld,reverseHeld,cycle,cycleAttempt,ads;
        static ConfigEntry<KeyCode> follow;
        static KeyCode last;
        static string label="";
        internal static bool Alt=>Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt);
        internal static bool Reverse=>Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
        internal static bool Control=>Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl);
        // A saved shortcut should not turn one press into both a kit change
        // and a second action. Do not rewrite the player's configuration.
        internal static bool Reserved(KeyCode key)=>key is KeyCode.None or KeyCode.T or KeyCode.Tab
            or KeyCode.G or KeyCode.N or KeyCode.E or KeyCode.Q or KeyCode.LeftControl or KeyCode.RightControl;
        internal static void Bind(ConfigFile cfg)
        {
            follow=cfg.Bind("Controls","Follow shortcut",KeyCode.None,"Optional follow/resume shortcut. Also available in Movement on the command wheel. G is reserved for grenades.");
        }
        static KeyCode FollowKey
        {
            get
            {
                var k=follow?.Value??KeyCode.None;
                return Reserved(k)||Digit(k)||k==Vcs.ReleaseKey||k==VcsInterface.Key||k==VcsInterface.SightKey||k==KeyCode.H||
                    k==KeyCode.L||k==KeyCode.U||k==KeyCode.B||k==KeyCode.V?KeyCode.None:k;
            }
        }
        internal static string FollowLabel
        {
            get
            {
                var k=FollowKey;
                if(last!=k){last=k;label=k==KeyCode.None?"":k.ToString().ToUpperInvariant();}
                return label;
            }
        }
        internal static bool FollowPressed=>FollowKey!=KeyCode.None&&Input.GetKeyDown(FollowKey)&&
            (Here is Context.Foot or Context.Optical or Context.Riding||Vcs.Roster);
        internal static void Clear(){stamp=crewThermalFrame=-1;context=Context.None;cycleHeld=reverseHeld=cycle=cycleAttempt=ads=false;}
        static bool Modal=>VcsRecon.DeskOpen||VcsRecon.DeskClosedThisFrame||VcsCommand.Busy||VcsDeployment.Open||VcsTransport.Menu||VcsFirePanel.Open||
            VcsCannonLoad.Active||VcsHowitzer.Active||VcsDirectLoad.Active||VcsPad.Wheel||VcsTactical.Open;
        internal static void Sample()
        {
            if(stamp==Time.frameCount)return;
            stamp=Time.frameCount;context=Context.None;cycle=cycleAttempt=ads=false;
            if(!Control)cycleHeld=false;
            if(reverseHeld&&!Reverse)reverseHeld=false;
            if(!MissionManager.IsRunning||GameManager.IsHeadless||!Application.isFocused||Time.timeScale<=0||
               VcsDeath.Blocked||VcsView.InMenu)return;
            // Remember a chord even if a pending lease or a modal prevents
            // switching. It must not fall through to seat, roster or crouch.
            if(Control&&Input.GetKeyDown(KeyCode.Tab)&&(VcsLink.Local||VcsVehicle.Active||Modal))
            {
                cycleHeld=cycleAttempt=true;
                reverseHeld=Reverse;
            }
            if(Modal){context=Context.Menu;return;}
            if(VcsScout.Open){context=Context.Scout;return;}
            if(VcsVehicle.Active){context=DynamicMap.mapMaximized?Context.Map:Context.Crew;return;}
            var s=VcsLink.Local;
            if(!s||s.Members==null||(uint)VcsLink.Index>=s.Members.Length)
            {
                if(DynamicMap.mapMaximized&&VcsManifest.Current!=null)context=Context.Map;
                return;
            }
            if(VcsPad.SwitchChord&&!Vcs.Roster&&!DynamicMap.mapMaximized)cycleAttempt=true;
            if(cycleAttempt&&!VcsLink.Pending&&!VcsManifest.Pending&&!VcsMotorcycle.Active&&
               !VcsGrenades.Charging&&!VcsTube.Locked&&!VcsMedical.Assisting(s.Members[VcsLink.Index]))
            {cycle=true;context=Context.Menu;return;}
            if(DynamicMap.mapMaximized){context=Context.Map;return;}
            if(Vcs.Roster){context=Context.Menu;return;}
            if(VcsJourney.Aboard){context=Context.Passenger;return;}
            if(s.Mode==SquadMode.Paradropping){context=Context.Airborne;return;}
            if(!VcsTransit.OnFoot(s,VcsLink.Index))return;
            if(VcsMotorcycle.Active){context=Context.Riding;return;}
            if(FieldOperators.Detached(s.Members[VcsLink.Index])){context=Context.Specialist;return;}
            context=VcsKit.Optical?Context.Optical:Context.Foot;
            ads=context==Context.Foot&&VcsLean.AdsQ;
        }
        static Context Here{get{Sample();return context;}}
        internal static bool SwitchMember{get{Sample();return cycle;}}
        internal static bool CycleAttempt{get{Sample();return cycleAttempt;}}
        internal static bool Cycling=>cycleHeld;
        internal static bool Reversing=>reverseHeld;
        // Back/confirm can close an overlay before ReadInput. Do not also
        // crouch, rise, fire or consume a loadout shortcut on that frame.
        internal static bool LeavingOverlay=>Here==Context.Scout||Here==Context.Menu&&!cycle;
        internal static bool SetLz=>Here==Context.Passenger&&!VcsJourney.Direct&&Input.GetKeyDown(KeyCode.L);
        internal static bool PilotPing=>(Here==Context.Passenger||Here==Context.Map)&&VcsJourney.OtherPilot&&
            VcsJourney.Aboard&&Input.GetMouseButtonDown(2)&&(!DynamicMap.mapMaximized||
                !NativeInfantryPage.HasActiveTool&&!NativeInfantryPage.BlocksScreenPoint(Input.mousePosition));
        internal static bool InteractPressed=>(Here==Context.Passenger||Here==Context.Foot&&!ads)&&Input.GetKeyDown(KeyCode.E);
        internal static bool BikePressed=>(Here==Context.Riding||Here==Context.Foot&&!ads)&&Input.GetKeyDown(KeyCode.E);
        internal static bool ToggleStrikeTarget=>Here==Context.Optical&&Input.GetKeyDown(KeyCode.E);
        internal static bool StrikePressed=>Here==Context.Optical&&Input.GetKeyDown(KeyCode.N)&&!Alt;
        internal static bool DroneThermalPressed=>Here==Context.Scout&&Input.GetKeyDown(KeyCode.N)&&!Alt;
        internal static bool GrenadePressed=>(Here==Context.Foot||Here==Context.Optical)&&Input.GetKeyDown(KeyCode.G);
        internal static bool LeanLeft=>Here==Context.Foot&&ads&&Input.GetKey(KeyCode.Q);
        internal static bool LeanRight=>Here==Context.Foot&&ads&&Input.GetKey(KeyCode.E);
        internal static bool AdsOwnsMenu=>Here==Context.Foot&&ads&&VcsInterface.Key==KeyCode.Q;
        internal static bool PlainTab(bool down)=>down&&!Control;
        // Use the sampled owner for both the shortcut and native input guard.
        // An open roster owns its close key even when opened from a passenger menu.
        internal static bool FootRoster=>Here is Context.Foot or Context.Optical;
        internal static bool RosterTab(bool down)=>PlainTab(down)&&(FootRoster||Here==Context.Menu&&Vcs.Roster&&!Modal);
        internal static bool CrewKey(KeyCode key)
        {
            if(key==KeyCode.Tab&&Control||key==KeyCode.N&&Alt)return false;
            return key is not (KeyCode.E or KeyCode.N or KeyCode.G or KeyCode.Tab)||!Modal;
        }
        // Capture at the point where a sensor actually consumes N. Looking
        // out of the hatch uses goggles only when no lens claimed this edge.
        internal static bool CrewThermal(bool pressed)
        {
            if(!pressed||Alt)return false;
            crewThermalFrame=Time.frameCount;
            return true;
        }
        internal static bool CrewGoggles=>crewThermalFrame!=Time.frameCount&&!Alt&&!Modal&&!VcsVehicle.ConsoleOpen;
        static bool Claim(KeyCode key)
        {
            var c=Here;
            if(c==Context.None||key==KeyCode.None||key==KeyCode.T)return false;
            if(key==KeyCode.N)return c is Context.Optical or Context.Scout or Context.Menu||
                c==Context.Crew&&!VcsVehicle.Door&&VcsVehicle.Seat!=VehicleSeat.Passenger;
            if(key==KeyCode.Tab)return cycleAttempt||cycleHeld||FootRoster||c is Context.Scout or Context.Menu||
                c is Context.Passenger or Context.Crew&&VcsSettings.SeatKey==key;
            if(key==Vcs.ReleaseKey||key==VcsInterface.Key&&c!=Context.Scout||key==KeyCode.Q&&ads)return true;
            if(c==Context.Menu)return key is KeyCode.E or KeyCode.G or KeyCode.Q or KeyCode.Return or KeyCode.Backspace
                or KeyCode.LeftArrow or KeyCode.RightArrow or KeyCode.UpArrow or KeyCode.DownArrow;
            if(c==Context.Map)
                return key is KeyCode.E or KeyCode.J||VcsManifest.Count>1&&!Alt&&key is KeyCode.LeftArrow or KeyCode.RightArrow;
            if(c==Context.Scout)
                return VcsKit.DroneBinding(key)||key is KeyCode.Return or KeyCode.KeypadEnter or KeyCode.Backspace or
                    KeyCode.R or KeyCode.X or KeyCode.W or KeyCode.A or KeyCode.S or KeyCode.D or KeyCode.E||
                    VcsScout.Video&&key is KeyCode.E or KeyCode.C or KeyCode.Home or KeyCode.UpArrow or KeyCode.DownArrow;
            if(c==Context.Crew||c==Context.Passenger)
            {
                if(key==VcsSettings.SeatKey||key is KeyCode.E or KeyCode.F or KeyCode.L or KeyCode.P)return true;
                if(c==Context.Passenger)return key==KeyCode.U;
                return key is KeyCode.G or KeyCode.C or KeyCode.V or KeyCode.R or KeyCode.H or KeyCode.X or KeyCode.Space
                    or KeyCode.W or KeyCode.A or KeyCode.S or KeyCode.D or KeyCode.Home or KeyCode.LeftBracket
                    or KeyCode.RightBracket or KeyCode.Backspace||Digit(key);
            }
            if(c==Context.Airborne)return false;
            if(c==Context.Riding)return key==FollowKey||key is KeyCode.E or KeyCode.H or KeyCode.R or
                KeyCode.W or KeyCode.A or KeyCode.S or KeyCode.D or KeyCode.Space;
            if(c==Context.Specialist)return key is KeyCode.F or KeyCode.R or KeyCode.X||Digit(key);
            return key==FollowKey||key==VcsInterface.SightKey||Digit(key)||key is
                KeyCode.G or KeyCode.E or KeyCode.U or KeyCode.L or KeyCode.H or KeyCode.J or KeyCode.K or KeyCode.X or
                KeyCode.F or KeyCode.B or KeyCode.V or KeyCode.R or KeyCode.C or KeyCode.Y or KeyCode.Z or
                KeyCode.W or KeyCode.A or KeyCode.S or KeyCode.D or KeyCode.LeftArrow or KeyCode.RightArrow;
        }
        static bool Digit(KeyCode key)=>key>=KeyCode.Alpha0&&key<=KeyCode.Alpha9||key>=KeyCode.Keypad0&&key<=KeyCode.Keypad9;
        [HarmonyPostfix,HarmonyPatch(typeof(NightVision),"BlockToggle")]
        static void NightVisionGuard(ref bool __result)
        {
            if(!__result&&Input.GetKeyDown(KeyCode.N)&&Claim(KeyCode.N))__result=true;
        }
        // The game reads camera switches on release, and opens its radial menus
        // after a timed hold. Protect those phases too, without patching axes,
        // consuming ordinary map gestures or disabling a whole controller map.
        internal enum Edge { Down, Up, Hold }
        static bool Match(KeyCode key,Edge edge)=>edge==Edge.Hold?Input.GetKey(key):
            edge==Edge.Up?Input.GetKeyUp(key):Input.GetKeyDown(key);
        static bool MouseOwns(Rewired.ActionElementMap map,Edge edge)
        {
            if(map==null||!map.enabled||map.elementType!=Rewired.ControllerElementType.Button||
               Here==Context.Map||DynamicMap.mapMaximized&&(Here!=Context.Scout||VcsScout.ChartPointer))return false;
            int button=map.elementIndex;
            if((uint)button>6)return false;
            var key=KeyCode.Mouse0+button;
            return (button<3||Claim(key))&&Match(key,edge);
        }
        static bool Consumed(Rewired.Player player,string action,Edge edge)
        {
            if(!ReferenceEquals(player,GameManager.playerInput)||player==null||string.IsNullOrEmpty(action)||
                action is "Pause" or "Submit Chat" or "Cancel Chat"||Here==Context.None)return false;
            var sources=player.GetCurrentInputSources(action);
            int count=sources?.Count??0;
            for(int i=0;i<count;i++)
            {
                var source=sources[i];
                switch(source.controllerType)
                {
                    case Rewired.ControllerType.Keyboard:
                        var key=source.actionElementMap?.keyCode??KeyCode.None;
                        if(Claim(key)&&Match(key,edge))return true;
                        break;
                    case Rewired.ControllerType.Mouse:
                        if(MouseOwns(source.actionElementMap,edge))return true;
                        break;
                    case Rewired.ControllerType.Joystick:
                        if(VcsPad.Uses(edge))return true;
                        break;
                }
            }
            // Rewired can have retired the source by the time GetButtonUp is
            // queried. Consult enabled maps only for a matching physical edge.
            if(count==0)
            {
                foreach(var map in player.controllers.maps.ButtonMapsWithAction(Rewired.ControllerType.Keyboard,action,true))
                    if(map.enabled&&Claim(map.keyCode)&&Match(map.keyCode,edge))return true;
                if(edge==Edge.Up)
                {
                    var last=player.controllers.GetLastActiveController();
                    if(last?.type==Rewired.ControllerType.Mouse)
                        foreach(var map in player.controllers.maps.ButtonMapsWithAction(Rewired.ControllerType.Mouse,action,true))
                            if(MouseOwns(map,edge))return true;
                    if(last?.type==Rewired.ControllerType.Joystick)return VcsPad.Uses(edge);
                }
            }
            return false;
        }
        [HarmonyPostfix,HarmonyPatch(typeof(Rewired.Player),"GetButtonDown",new[]{typeof(string)})]
        static void NativeButton(Rewired.Player __instance,string __0,ref bool __result)
        {
            if(__result&&Consumed(__instance,__0,Edge.Down))__result=false;
        }
        [HarmonyPostfix,HarmonyPatch(typeof(Rewired.Player),"GetButtonUp",new[]{typeof(string)})]
        static void NativeRelease(Rewired.Player __instance,string __0,ref bool __result)
        {
            if(__result&&Consumed(__instance,__0,Edge.Up))__result=false;
        }
        [HarmonyPostfix,HarmonyPatch(typeof(Rewired.Player),"GetButtonTimedPressDown",new[]{typeof(string),typeof(float)})]
        static void NativeHold(Rewired.Player __instance,string __0,ref bool __result)
        {
            if(__result&&Consumed(__instance,__0,Edge.Hold))__result=false;
        }
    }

    // Mirror DynamicMap's ten-pixel drag threshold. A drag remains a drag
    // even if the pointer later comes back to the original point.
    internal struct MapTap
    {
        bool tracking;
        Vector2 start;
        internal bool Released()
        {
            Vector2 point=Input.mousePosition;
            if(Input.GetMouseButtonDown(0))
            {
                tracking=!NativeInfantryPage.BlocksScreenPoint(point)&&DynamicMap.i&&
                    DynamicMap.i.TryGetCursorCoordinates(out _);
                start=point;
            }
            if(!tracking)return false;
            if((point-start).sqrMagnitude>=100||!Application.isFocused||!DynamicMap.mapMaximized)
            {tracking=false;return false;}
            if(!Input.GetMouseButtonUp(0)){if(!Input.GetMouseButton(0))tracking=false;return false;}
            tracking=false;
            return !NativeInfantryPage.BlocksScreenPoint(point);
        }
    }
}
