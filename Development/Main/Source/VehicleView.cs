using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        internal const CursorFlags Flag=(CursorFlags)(1<<26);
        static bool console,safe,stickPointer,reaching;
        static int screenChoice,shownShots;
        static float sight,transition,kick,lastRange,rangeAt,lastSeat;
        static Vector3 hatch;
        static GameObject desk;
        static Transform face,wheel;
        static Mesh shellMesh,wheelMesh;
        static readonly Quaternion faceTilt=Quaternion.Euler(27f,0,0);
        static readonly Vector3 faceOrigin=new Vector3(0,-.297f,.583f);
        static readonly Vector2 faceSize=new Vector2(.410f,.214f);
        static bool Held(KeyCode k)=>Input.GetKey(k);
        static bool Down(KeyCode k)=>Input.GetKeyDown(k)&&TacticalInput.CrewKey(k);
        internal static bool ConsoleOpen=>console;
        internal static string Title(VehicleSeat seat)=>seat switch
        {
            VehicleSeat.Commander=>"COMMANDER",VehicleSeat.Gunner=>"GUNNER",VehicleSeat.Driver=>"DRIVER",
            VehicleSeat.Port=>"LEFT DOOR",VehicleSeat.Starboard=>"RIGHT DOOR",_=>"PASSENGER"
        };

        static void EnterControls(Station l)
        {
            ExitControls();
            safe=true;shownShots=l.Shots;lastSeat=Time.unscaledTime;
            flagUntil=0;lastRange=rangeAt=0;previous=default;localTrigger=0;lastStopped=false;
            // Setup already assigned crew authority before the camera opened.
            if(l.Door)
            {
                if(VcsKit.Slot!=0)VcsKit.SelectMember(l.Passenger,l.Soldier.RuntimeIndex);
                return;
            }
            // The console belongs to a seat. Initialize its working state
            // once on acquisition, never when the camera leans toward it.
            screenChoice=Mathf.Clamp((int)l.Role-1,0,2);
            chartCursor=chart.center;drivePage=l.Role==VehicleSeat.Driver;
            filterTracks=!AirDesk;surfaceFilter=0;
            missilePicture=localPicture=false;
            BeginOverlaySeat();
            if(GameManager.IsHeadless||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            CrewNightVision.Enter();
            SetLens(l);
            hatch=Viewpoint(l.Ground,l.Role);
            BuildDesk(l);
            PrepareCab(l);
            MountCameras(l);
        }
        static void ExitControls()
        {
            FollowHull();
            CrewNightVision.Exit();
            ResetOverlay();
            ToggleConsole(false);
            ResetRangefinder();ResetLens();CloseCab();ResetStationControls();
            operatorPage=triggerKey=drivePage=systemsPage=rearView=false;
            heldFireCard=0;airTracks.Clear();
            CabPark();
            if(desk){desk.SetActive(false);UnityEngine.Object.Destroy(desk);}
            desk=null;wheel=null;face=null;shellMesh=wheelMesh=null;
            sight=transition=kick=0;safe=true;
        }
        static void ToggleConsole(bool open)
        {
            CancelPan();
            if(!open)reaching=false;
            if(console==open)return;
            ResetTrigger();
            console=open;
            if(open)
            {
                ResetOverlay();
                stickPointer=VcsPad.Last;
            }
            else
            {
                // Leaving the glass ends a physical button hold, never a
                // mark, page, manual range or sensor setting.
                CabFocus(-1);
            }
            CursorManager.SetFlag(Flag,open);
            if(MissionManager.IsRunning&&!GameManager.IsHeadless)CabCue(open?"ScreenOpen":"ScreenClose");
        }

        // Derive the roof and the forward edge from the actual chassis rather
        // than using the same eye height for a UGV, truck, APC and battle tank.
        static Vector3 Viewpoint(GroundVehicle v,VehicleSeat role)
        {
            Bounds bounds;
            if(v.TryGetComponent<MeshCollider>(out var hull)&&hull.sharedMesh)bounds=hull.sharedMesh.bounds;
            else if(v.TryGetComponent<BoxCollider>(out var box))bounds=new Bounds(box.center,box.size);
            else bounds=new Bounds(Vector3.up*.62f,new Vector3(Mathf.Max(1f,v.definition.width),1.9f,
                Mathf.Max(2f,v.definition.length)));
            float roof=bounds.max.y;
            float longitudinal=role==VehicleSeat.Driver?.82f:.49f;
            float side=role==VehicleSeat.Driver?-.32f:.24f;
            float x=bounds.center.x+bounds.extents.x*side,z=Mathf.Lerp(bounds.min.z,bounds.max.z,longitudinal);
            if(hull&&hull.enabled)
            {
                var ray=new Ray(v.transform.TransformPoint(new Vector3(x,bounds.max.y+2,z)),-v.transform.up);
                if(hull.Raycast(ray,out var point,12))roof=v.transform.InverseTransformPoint(point.point).y;
            }
            float height=role==VehicleSeat.Driver?.47f:.65f;
            if(role!=VehicleSeat.Driver)
            {
                foreach(var t in v.GetComponentsInChildren<Turret>(true))
                {
                    float top=v.transform.InverseTransformPoint(t.transform.position).y;
                    if(top<bounds.max.y+1.6f)roof=Mathf.Max(roof,top+.2f);
                }
            }
            return new Vector3(x,roof+height,z);
        }

        internal static bool Commands(bool release)
        {
            if(release&&(Active||Pending))
            {
                bool full=mine?.Borrowed==true||Pending&&VcsLink.Local;
                Release();
                if(full)VcsLink.Release();
                return true;
            }
            if(GameManager.IsHeadless||!Application.isFocused||VcsView.InMenu||Time.timeScale<=0||
                NativeInfantryPage.TextEntryFocused||NuclearOption.MissionEditorScripts.InputFieldChecker.InsideInputField)
            {
                ResetOverlay();
                if(console)ToggleConsole(false);
                return Active;
            }
            if(DynamicMap.mapMaximized)
            {
                ResetOverlay();
                if(console)ToggleConsole(false);
                if(Down(KeyCode.J)||VcsPad.NextDown||VcsPad.Confirm&&VcsManifest.Current==null)
                    return TakeSelected();
                // The command tablet owns map clicks. A passenger or door gunner
                // keeps the team's own landing-zone request path.
                if(Active&&!Pending&&!Door&&mine.Ground&&(mine.Helm||mine.Role==VehicleSeat.Gunner)&&
                    VcsPad.PointDown)
                {
                    if(!DynamicMap.i||!DynamicMap.i.TryGetCursorCoordinates(out var at)||
                        !SquadCommandUI.TryMapGround(at,out var ground))
                        CrewFeedback(false,"Point at accessible ground on the map");
                    else Order(ground.ToLocalPosition());
                    return true;
                }
                return false;
            }
            if(!Active)
            {
                if(VcsDismount.InSeat&&!VcsDismount.Pointer)
                {
                    bool roster=Vcs.Roster;
                    if(!roster&&(Down(VcsSettings.SeatKey)||VcsPad.NextDown))
                    {
                        if(!Pending)Cycle(Held(KeyCode.LeftShift)||Held(KeyCode.RightShift)?-1:1);
                        return true;
                    }
                }
                return false;
            }
            // A roster opened from the map cannot retain keyboard focus in a cab.
            Vcs.Roster=false;
            if(Pending||VcsDeployment.Open)
            {
                ResetOverlay();
                if(console)ToggleConsole(false);
                return true;
            }
            // The vehicle owns these keys only in an authorised weapon seat.
            // Leave digits to the roster, passenger, map and deployment screens.
            if(!Door&&mine.Weapons&&mine.Mounts.Length>1&&!LaserStation(mine))
            {
                for(int slot=0;slot<mine.Mounts.Length&&slot<10;slot++)
                {
                    int digit=(slot+1)%10;
                    if(!Down(KeyCode.Alpha0+digit)&&!Down(KeyCode.Keypad0+digit))continue;
                    SwitchMount(slot);return true;
                }
            }
            if(!Door&&(Down(KeyCode.F)||VcsPad.InteractDown))
            {
                CancelPan();
                if(reaching)reaching=false;
                else ToggleConsole(!console);
                return true;
            }
            if(!Door&&CrewHotkeys())return true;
            if(!Door&&ManualStation&&!console&&!overlayPointer&&Down(KeyCode.R))
            {GroundMark();return true;}
            if(!Door&&ManualStation&&Down(KeyCode.G)){ToggleWeapons();return true;}
            if(!Door&&(!inside||peeking)&&!console&&transition<=.002f&&OverlayCommands())return true;
            // Alt reaches a physical control from the current seated eye.
            // Keep the stick for the cursor and WASD for the driver.
            if(!Door&&inside&&!peeking&&!console&&transition<.08f&&!Pending&&
                (Down(KeyCode.LeftAlt)||Down(KeyCode.RightAlt)))
            {
                ToggleConsole(true);reaching=true;stickPointer=false;
            }
            if(reaching&&!Held(KeyCode.LeftAlt)&&!Held(KeyCode.RightAlt))
            {ToggleConsole(false);return true;}
            if(console)
            {
                if(Down(KeyCode.Backspace)||Input.GetMouseButtonDown(1)||VcsPad.Back)ToggleConsole(false);
                else if(reaching||transition>.97f)ConsoleInput();
                return true;
            }
            if(!Door&&PerspectiveInput())return true;
            if(Down(VcsSettings.SeatKey)){CycleControl();return true;}
            if(VcsPad.NextDown){Cycle(Held(KeyCode.LeftShift)?-1:1);return true;}
            // Bare E must never give up a seat when weapon authority changes
            // under the player. A door gun retains its bench shortcut.
            if(mine.Borrowed&&(Down(KeyCode.E)&&(Door||Held(KeyCode.LeftShift)||Held(KeyCode.RightShift))||
                VcsPad.Back||Door&&VcsPad.InteractDown))
            {Release();return true;}
            if(Door&&(VcsPad.PointDown)&&DynamicMap.i)
            {
                VcsJourney.OpenDropMap(0);
                return true;
            }
            if(Down(KeyCode.Home)||VcsPad.SprintDown)
            {
                ResetView();
            }
            if(mine.Stabilized&&(VcsPad.PointDown))Point();
            else if(mine.Helm&&(Down(KeyCode.H)||VcsPad.HoldDown))ToggleDrive();
            if(mine.Weapons&&!mine.Door)
            {
                if(Down(KeyCode.LeftBracket)||VcsPad.Left)NextWeapon(-1);
                if(Down(KeyCode.RightBracket)||VcsPad.Right||VcsPad.ReloadDown)NextWeapon(1);
            }
            return true;
        }

        static void Point()
        {
            var c=VcsView.Camera;
            if(!c||!mine.Ground||!mine.Stabilized)return;
            if(!Physics.Raycast(c.transform.position,c.transform.forward,out var hit,3600f,ShotPath.PhysicalMask,
                QueryTriggerInteraction.Ignore)||hit.distance<Mathf.Max(8,mine.Ground.maxRadius+1))
            {Vcs.Notify("Point at the ground beyond the vehicle.");return;}
            Order(hit.point);
        }
        static void ToggleDrive()
        {
            if(!mine.Helm){Vcs.Notify("Another player has the wheel.");return;}
            if(Handling(mine.Ground)){Vcs.Notify("Close the ramp before switching drive.");return;}
            mine.ParkBrake=false;mine.Input.AutoDrive=!mine.Input.AutoDrive;
            mine.Input.Brake=false;mine.Input.Turn=mine.Input.Throttle=0;
            Vcs.Notify(mine.Input.AutoDrive?"AI driver   /   resume orders":"Manual drive   /   WASD or left stick");
            CabCue("VehicleLever");
        }
        static void ToggleWeapons()
        {
            if(!ManualStation)return;
            if(mine.Input.AutoGun)HandOver(mine);
            else
            {
                PreserveView(mine);
                if(volleyActive)HaltVolley("AUTO");
                CancelOrder(mine);
                mine.Input.AutoGun=true;
                mine.HoldBearing=mine.OngoingSlew=false;
                Unarm(mine);
            }
            ResetTrigger();mine.Next=nextPaint=0;
            Vcs.Notify(mine.Input.AutoGun?"Gunner   /   engage at will":"Weapon control   /   manual");
            CabCue("VehicleLever");
        }
        static void NextWeapon(int step)
        {
            if(!mine.Weapons||mine.Mounts.Length<2||LaserStation(mine))return;
            SwitchMount((mine.Input.Weapon+mine.Mounts.Length+step)%mine.Mounts.Length);
        }
        static void SwitchMount(int n)
        {
            if(!mine.Weapons||n<0||n>=mine.Mounts.Length||!mine.Mounts[n].Weapon||n==mine.Input.Weapon)return;
            bool dragging=mine.OngoingSlew&&SeatDrag&&!safe&&mine.Order==null&&!mine.Input.AutoGun;
            bool stop=!mine.Input.AutoGun&&(mine.OngoingSlew||mine.HoldBearing||mine.Order!=null);
            if(stop)PreserveView(mine);
            RememberCompatible(n);
            if(operatorPage&&!Suitable(mine,mine.Mounts[n]))SetOperatorPage(false);
            CancelOrder(mine);
            ResetTrigger();
            mine.Input.Weapon=(byte)n;
            // Browsing weapons does not take control away from AUTO. In
            // manual, release the old drive and hold the NEW physical bore
            // unless a compatible track can be transferred to that store.
            mine.Target=null;
            mine.HoldBearing=mine.OngoingSlew=false;
            RecallRangefinder();
            if(stop)mine.FreezeBore();
            mine.LockStart=mine.NextLock=0;mine.Signal=VehicleSignal.Waiting;
            missilePicture=false;
            if(systemsPage&&systemsTab==2&&DetailTitle=="STORES")rosterPage=n;
            nextPaint=rangeAt=0;
            RestoreMarks();
            // The held control is a slew, never a trigger in these views.
            if(dragging&&mine.Order==null)safe=false;
            weaponPulse=Time.unscaledTime+.42f;
        }

        static void ReadControls(Station l)
        {
            ref var x=ref l.Input;
            bool map=DynamicMap.mapMaximized;
            bool suspended=VcsCommand.Busy||VcsView.InMenu||!Application.isFocused||Time.timeScale<=0||VcsDeployment.Open||Vcs.Roster||Pending||
                NativeInfantryPage.TextEntryFocused||NuclearOption.MissionEditorScripts.InputFieldChecker.InsideInputField;
            bool locked=suspended||transition>.08f;
            bool blocked=locked||console||overlayPointer;
            bool fire=Input.GetMouseButton(0)||VcsPad.Fire&&
                (l.Door||!inside||peeking||!VcsPad.CrewModifier);
            bool aim=Input.GetMouseButton(1)||VcsPad.Aim;
            // A separate crew member can take the gun while this page
            // is open. Show the live crew readout on the navigation page.
            if(!l.Weapons&&operatorPage)SetOperatorPage(false);
            ReadLens(l,blocked||map,aim);
            bool looking=inside&&!peeking;
            // Trigger safety and a captured hand on the turret are independent.
            // R, Tab and digit keys can reset firing without freeing the head.
            if(!looking||!fire||blocked||map||!ManualStation)l.CabCapture=false;
            bool observing=!inside&&outside==TrackView&&!peeking;
            if(!l.Weapons||blocked||map||observing||Time.unscaledTime-lastSeat<.20f)safe=true;
            else if(!fire)safe=false;
            bool orbiting=ChaseLook;
            if(l.Door)
                x.Fire=l.Weapons&&!x.AutoGun&&!safe&&fire;
            else
            {
                bool held=!blocked&&!map&&!observing&&(!safe||l.CabCapture)&&fire&&ManualStation;
                // Space is also a direct sight trigger. A brake held while
                // opening the optic must stay inhibited until released.
                bool sightKey=x.AutoGun&&OpticActive&&!blocked&&!map&&!observing&&!safe&&
                    !spaceLatched&&Held(KeyCode.Space)&&ManualStation;
                if((held||sightKey)&&x.AutoGun)HandOver(l);
                if(!held||peeking)EndDrag(l);
                if(held&&peeking)AimAtSight(l);
                MaintainTracks(l);
                CrewTriggers(l,suspended||map,fire,orbiting,blocked,observing);
                if(looking&&!blocked&&!map&&transition<.002f&&!SeatDrag)
                {
                    var wheelStep=Input.mouseScrollDelta.y;
                    if(Mathf.Abs(wheelStep)>.01f)desiredFov=Mathf.Clamp(desiredFov-wheelStep*6f,26f,68f);
                }
                cabinFov=Mathf.Lerp(cabinFov,desiredFov,1-Mathf.Exp(-Time.unscaledDeltaTime*17f));
            }
            if(!l.Door)CrewNightVision.Sync(TurretActive&&!OutsideSensor);
            triggerKey=false;
            x.Aim=!locked&&!map&&!console&&(l.Door||l.Role==VehicleSeat.Driver?aim&&!overlayPointer:peeking);
            float dt=Mathf.Min(.08f,Time.unscaledDeltaTime);
            sight=Mathf.MoveTowards(sight,x.Aim?1:0,dt*6.6f);
            transition=Mathf.MoveTowards(transition,console&&!reaching?1:0,dt*4.8f);
            kick=Mathf.MoveTowards(kick,0,dt*6);
            if(l.Shots!=shownShots)
            {
                if(l.Shots>shownShots)
                {
                    kick=1;
                    if(l.Door){Vcs.Kick=1;x.Pitch=Mathf.Max(-12,x.Pitch-(x.Aim?.19f:.42f));}
                }
                shownShots=l.Shots;
            }
            if(!blocked&&!map&&!observing)
            {
                bool precision=l.Door&&l.Soldier?.Role==Role.Sniper;
                if(precision&&x.Aim)VcsKit.ZoomStep(true);
                float factor=precision?VcsKit.Sensitivity(Vcs.Aim):peeking||OutsideSensor?.84f/currentPower:
                    Mathf.Lerp(1,l.Door?.64f:.52f,sight);
                Vector2 look=(new Vector2(Input.GetAxisRaw("Mouse X"),Input.GetAxisRaw("Mouse Y"))*Vcs.LookScale+
                    VcsPad.Look*2.3f)*factor;
                float pitch=look.y*(Vcs.LookInverted?1:-1);
                if(looking)
                {
                    if(fire&&(!safe||l.CabCapture)&&HandFire&&monitor!=null&&monitor.SelectBore())
                    {
                        // A fresh drag takes a tracked gun back. A designation
                        // during an existing drag keeps its lock while the
                        // operator pans the independent sight with that hand.
                        if(!l.CabCapture&&l.Order!=null){PreserveView(l);CancelOrder(l);safe=false;}
                        l.CabCapture=true;
                        l.OngoingSlew=l.Order==null;
                        float scale=.73f/monitor.Power;
                        PanSight(l,look.x*scale,pitch*scale);
                        if(l.Order==null&&sightBrowsing)
                        {
                            l.HoldBearing=sightBrowsing=false;
                            x.Azimuth=gaze.Azimuth;x.Pitch=gaze.Pitch;
                        }
                    }
                    else
                    {
                        l.CabCapture=false;
                        head.x=Mathf.Clamp(head.x+look.x*cabinFov/68f,-155,155);
                        head.y=Mathf.Clamp(head.y+pitch*cabinFov/68f,-65,74);
                    }
                }
                else if(orbiting)
                {
                    orbit.Azimuth=Mathf.DeltaAngle(0,orbit.Azimuth+look.x);
                    orbit.Pitch=Mathf.Clamp(orbit.Pitch+pitch,-85,75);
                    if(fire&&!safe)SlewToView(l);
                }
                else
                {
                    if(l.Stabilized)PanSight(l,look.x,pitch);
                    else
                    {
                    x.Azimuth+=look.x;
                    x.Pitch+=pitch;
                    if(l.Door){x.Azimuth=Mathf.Clamp(x.Azimuth,-59,59);x.Pitch=Mathf.Clamp(x.Pitch,-12,62);}
                    else if(l.Role==VehicleSeat.Driver)
                    {x.Azimuth=Mathf.Clamp(x.Azimuth,-105,105);x.Pitch=Mathf.Clamp(x.Pitch,-32,58);}
                    else{x.Azimuth=Mathf.DeltaAngle(0,x.Azimuth);x.Pitch=Mathf.Clamp(x.Pitch,-85,75);}
                    }
                }
            }
            // PARK is a latch, independent of the view and of weapon input.
            // Neither cursor movement, stick drift nor WASD can take it off.
            if(l.ParkBrake){l.Park();return;}
            x.Turn=x.Throttle=0;x.Brake=false;
            if(l.Helm&&!suspended)
            {
                // Map confirm (pad A) and cursor movement must never take
                // the wheel away from the AI. WASD stays live through F zoom and focus.
                var stick=map||blocked?Vector2.zero:VcsPad.Move;
                x.Turn=Mathf.Clamp((Held(KeyCode.D)?1:0)-(Held(KeyCode.A)?1:0)+stick.x,-1,1);
                x.Throttle=Mathf.Clamp((Held(KeyCode.W)?1:0)-(Held(KeyCode.S)?1:0)+stick.y,-1,1);
                if(Handling(l.Ground))
                {
                    x.Turn=x.Throttle=0;x.Brake=true;
                    return;
                }
                x.Brake=!locked&&(!console||reaching)&&Held(KeyCode.Space)&&!SpaceFireMode||!map&&!console&&!locked&&VcsPad.Jump;
                if(x.Moving)x.AutoDrive=false;
            }
            else if(l.Manual)x.Brake=true;
        }

        internal static bool UpdateCamera(CameraStateManager manager)
        {
            if(!Active||!manager||!manager.mainCamera)return false;
            var l=mine;
            var frame=l.Unit.transform;
            var rot=l.ViewRotation;
            float zoom=Mathf.SmoothStep(0,1,sight),fov=68f;
            Vector3 position;
            if(l.Door)
            {
                if(!DoorPoint(l,out position))return false;
                position+=frame.up*-.025f*kick;
                fov=l.Soldier?.Role==Role.Sniper?VcsKit.Fov(Vcs.Aim):
                    Mathf.Lerp(68f,41f,Mathf.SmoothStep(0,1,Vcs.Aim));
            }
            else
            {
                Vector3 center=frame.TransformPoint(hatch);
                float vibration=l.Stabilized?0:Mathf.Clamp01(Mathf.Abs(l.Unit.speed)*.06f)*(.002f+.004f*(1-zoom));
                position=center+frame.up*(vibration*Mathf.Sin(Time.time*26f));
                bool gunner=l.Role==VehicleSeat.Gunner;
                fov=l.Role==VehicleSeat.Driver?Mathf.Lerp(68f,36f,zoom):gunner&&!AirDesk?55f:68f;
                if(peeking)
                {
                    position=SensorEye(l);
                    rot=SensorRotation(l);
                }
                VehiclePerspective(l,center,ref position,ref rot,ref fov);
                SeatView(l,manager,ref position,ref rot,ref fov,zoom);
            }
            manager.transform.SetPositionAndRotation(position,rot);
            manager.SetDesiredFoV(fov,fov);
            return true;
        }
    }
}
