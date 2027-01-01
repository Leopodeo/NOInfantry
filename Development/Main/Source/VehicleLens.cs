using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // View choice and sensor settings are local. Only the existing turret intent
        // is sent to the server. Easing the lens never moves the weapon.
        sealed class Lens
        {
            internal bool Thermal,White=true,Filtered=true;
            internal int Power=1,Generation,Max;
            internal float Gain=1f;
        }
        static readonly Dictionary<ulong,Lens> seatLenses=new();
        static Lens lens;
        static Unit pinned;
        const int Roof=0,Sensor=1,Chase=2,TrackView=3,SeatViewMode=4;
        static int outside,returnView,preChase;
        static bool aimHeld,temporary;
        // Kept local: a spectator orbit is never an aiming command.
        static VehicleIntent orbit;
        static bool ChaseLook=>(outside==Chase||outside==Roof)&&!inside&&!peeking&&mine!=null&&mine.Stabilized;
        static void StartOrbit()
        {
            if(mine==null||!mine.Stabilized)return;
            orbit=sightBrowsing?gaze:mine.Input;
            if(mine.Order?.Salvo?.Running==true)EndSalvo(mine,"CEASED");
            ResetTrigger();
        }
        static void SlewToView(Station l)
        {
            if(!l.Weapons||l.Input.AutoGun||l.Selected==null||!l.Selected.Muzzle)return;
            if(l.Order!=null){CancelOrder(l);safe=false;}
            l.OngoingSlew=true;
            sightBrowsing=l.HoldBearing=false;
            var position=l.Unit.transform.TransformPoint(hatch);
            var rot=Quaternion.Euler(orbit.Pitch,orbit.Azimuth,0);
            float fov=68;
            VehiclePerspective(l,l.Unit.transform.TransformPoint(hatch),ref position,ref rot,ref fov);
            // Correct camera-to-bore parallax on near terrain. Ignore our carrier.
            var ray=rot*Vector3.forward;
            float distance=80000;
            int n=Physics.RaycastNonAlloc(position,ray,rangeHits,distance,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
            {
                var h=rangeHits[i];
                if(h.distance>1&&h.distance<distance&&h.collider&&!h.collider.transform.IsChildOf(l.Unit.transform))
                    distance=h.distance;
            }
            var direction=position+ray*distance-l.Selected.Muzzle.position;
            if(Vector3.Dot(direction,ray)>0)Station.SetDirection(ref l.Input,direction);
        }
        static float holdStarted,currentPower=1;
        // Outside magnification belongs to this drag, never to the saved sight.
        static int outsidePower=1;
        static bool wasOutsideDrag;
        static bool ClearView=>Active&&!Door&&!console&&transition<=.002f&&!DynamicMap.mapMaximized;
        internal static bool OpticActive=>ClearView&&peeking;
        internal static bool OutsideSensor=>ClearView&&ChaseLook&&SeatDrag;
        internal static bool SensorThermal=>(OpticActive||OutsideSensor)&&OpticThermal;
        internal static bool ExteriorActive=>ClearView&&!inside&&!peeking&&outside==Chase;
        internal static bool TargetActive=>ClearView&&!inside&&!peeking&&outside==TrackView;
        internal static bool TurretActive=>ClearView&&!inside&&!peeking&&outside==Roof;
        internal static Unit ViewTarget=>TargetActive?pinned:null;
        internal static bool OpticThermal=>lens?.Thermal==true;
        internal static bool OpticWhite=>lens?.White!=false;
        internal static bool OpticFilter=>lens?.Filtered==true;
        internal static float OpticGain=>lens?.Gain??1f;
        internal static int OpticGeneration=>lens?.Generation??1;
        internal static int OpticMax=>lens?.Max??4;
        internal static float OpticZoom=>OutsideSensor?outsidePower:(lens?.Power??1);
        // The older AT-145 channel uses 1.32. Even the oldest vehicle
        // detector is cleaner, and the low-noise position retains faint lines.
        internal static float OpticNoise=>(OpticGeneration==3?.155f:OpticGeneration==2?.32f:.53f)*
            (OpticFilter?1f:.27f);

        static void SetLens(Station l)
        {
            ulong key=((ulong)l.Unit.persistentID.Id<<8)|(byte)l.Role;
            if(!seatLenses.TryGetValue(key,out lens))
            {
                var family=Series(l.Unit.definition as VehicleDefinition);
                int gen=family switch
                {
                    CabSeries.Spearhead or CabSeries.Linebreaker or CabSeries.Boltstrike or CabSeries.Remote=>3,
                    CabSeries.SixWheel or CabSeries.Patrol or CabSeries.Utility=>1,
                    _=>2
                };
                if(l.Desk==OperatorDesk.Air)
                    gen=l.Unit.definition.jsonKey=="SPAAG1"||LaserStation(l)?3:Mathf.Max(2,gen);
                int max=gen==1?4:gen==2?8:l.Desk==OperatorDesk.Air||family==CabSeries.Spearhead?16:12;
                lens=new Lens{Generation=gen,Max=max};
                seatLenses[key]=lens;
            }
        }
        static void ResetLens()
        {
            lens=null;pinned=null;
            outside=returnView=preChase=Roof;
            aimHeld=temporary=peeking=wasOutsideDrag=false;currentPower=outsidePower=1;
        }

        // Same right-hand control order as the portable sight, plus DAY / IR.
        internal static void SensorKey(int k)
        {
            if(lens==null||!OpticActive&&!SeatDrag&&!inside)return;
            switch(k)
            {
                case 0:
                case 1:
                    bool exterior=OutsideSensor;
                    int power=exterior?outsidePower:lens.Power;
                    int next=k==0?Mathf.Min(lens.Max,power switch {1=>2,2=>4,4=>8,8=>12,_=>16}):
                        (power switch {16=>12,12=>8,8=>4,4=>2,_=>1});
                    if(exterior)outsidePower=next;else lens.Power=next;
                    break;
                case 2:lens.White=!lens.White;lens.Thermal=true;break;
                case 3:lens.Gain=Mathf.Min(1.7f,lens.Gain+.10f);break;
                case 4:lens.Gain=Mathf.Max(.60f,lens.Gain-.10f);break;
                case 5:lens.Filtered=!lens.Filtered;break;
                case 6:lens.Thermal=!lens.Thermal;break;
                default:return;
            }
            VcsSoundPack.Play("OpticStep",Recording.Buckle,.41f,k<3?-.15f:.15f,.96f);
        }

        static bool TrackedPoint(Unit unit,out Vector3 point)
        {
            point=default;
            if(!Active||!unit||unit==mine.Unit||unit.disabled)return false;
            if(unit is Missile)return Report(mine,unit,out point);
            return Contact(unit,out point);
        }
        static void ResetTrigger()
        {
            safe=true;padTrigger=false;spaceLatched=true;
            heldFireCard=0;triggerKey=false;
            if(mine!=null){mine.Input.Fire=false;mine.PressUntil=0;}
        }
        static void SetPerspective(int k)
        {
            if(k!=TrackView)pinned=null;
            inside=k==SeatViewMode;
            outside=inside?Roof:k;
            peeking=temporary=false;
            if(ChaseLook)StartOrbit();
            if(inside)ResetOverlay();
            ResetTrigger();
        }
        internal static void ChooseView(int k)
        {
            if(!Active||Door||Pending||k<Roof||k>SeatViewMode)return;
            if(k==Sensor)
            {
                if(mine.Role==VehicleSeat.Driver||lens==null)return;
                peeking=true;temporary=false;
                if(mine.Weapons)EnsureStationary(mine);
                ResetTrigger();
            }
            else
            {
                if(k==TrackView)
                {
                    Unit next=OverlayTarget();
                    if(!TrackedPoint(next,out _)){Vcs.Notify("No reported target in view.");CabCue(denied:true);return;}
                    if(outside!=TrackView)returnView=inside?SeatViewMode:outside;
                    pinned=next;
                }
                else if(k==Chase&&outside!=Chase)
                    preChase=outside==TrackView?returnView:inside?SeatViewMode:outside;
                SetPerspective(k);
                if(inside)CenterHead(mine);
            }
            if(console)ToggleConsole(false);
            CabCue();
        }
        static void CloseLens()
        {
            peeking=temporary=false;ResetTrigger();
            if(ChaseLook)StartOrbit();
            if(inside)ResetOverlay();
        }
        static bool PerspectiveInput()
        {
            bool v=Down(KeyCode.V);
            if(v&&inside&&!peeking&&SeatDrag)
            {
                PulseRangefinder();return true;
            }
            if(peeking&&(v||VcsPad.CabDown))
            {
                if(VcsPad.CabDown&&mine.Order!=null)CenterBore(mine);
                else PulseRangefinder();
                return true;
            }
            if(v||VcsPad.CabDown)
            {
                ChooseView(inside&&!peeking?Roof:SeatViewMode);return true;
            }
            if(Down(KeyCode.C)||VcsPad.RosterDown)
            {
                ChooseView(ExteriorActive?preChase:Chase);return true;
            }
            if(Down(KeyCode.L))
            {
                ChooseView(TargetActive?returnView:TrackView);return true;
            }
            if((VcsPad.Back||Down(KeyCode.Backspace))&&(peeking||TargetActive))
            {
                if(peeking)CloseLens();else ChooseView(returnView);
                return true;
            }
            if(!OpticActive&&!SeatDrag)
            {
                if(inside&&ManualStation&&TacticalInput.CrewThermal(Down(KeyCode.N)))
                {SensorKey(6);monitor?.SelectBore();return true;}
                return false;
            }
            if(TacticalInput.CrewThermal(Down(KeyCode.N))||VcsPad.SprintDown)SensorKey(6); // wheel zoom stays local to the active lens
            else if(Down(KeyCode.P))SensorKey(2);
            else if(Down(KeyCode.Equals))SensorKey(3);
            else if(Down(KeyCode.Minus))SensorKey(4);
            else if(Down(KeyCode.Backslash))SensorKey(5);
            else if(VcsPad.Up||Input.mouseScrollDelta.y>0)SensorKey(0);
            else if(VcsPad.Down||Input.mouseScrollDelta.y<0)SensorKey(1);
            else return false;
            return true;
        }

        // Hold to peek from any station, or tap to latch. A second press on
        // a latched sight leaves immediately, even while zoomed. F suspends
        // this view without consuming an extra press or changing the lens.
        static void ReadLens(Station l,bool blocked,bool aim)
        {
            bool pressed=aim&&!aimHeld;
            bool lifted=!aim&&aimHeld;
            aimHeld=aim;
            if(l.Door||l.Role==VehicleSeat.Driver||lens==null)return;
            if(!blocked&&pressed)
            {
                if(peeking){CloseLens();return;}
                peeking=true;temporary=outside!=Chase;holdStarted=Time.unscaledTime;ResetTrigger();
                if(l.Weapons)EnsureStationary(l);
            }
            if(lifted&&temporary)
            {
                temporary=false;
                if(Time.unscaledTime-holdStarted>=.25f)CloseLens();
            }
            bool drag=OutsideSensor;
            if(!drag)outsidePower=1;
            if(drag!=wasOutsideDrag)currentPower=1f;
            wasOutsideDrag=drag;
            float target=peeking?lens.Power:drag?outsidePower:1f;
            currentPower=Mathf.Lerp(currentPower,target,1-Mathf.Exp(-Time.unscaledDeltaTime*23f));
            if(!peeking&&!drag||Mathf.Abs(target-currentPower)<.001f)currentPower=target;
        }

        static void VehiclePerspective(Station l,Vector3 center,ref Vector3 position,
            ref Quaternion rot,ref float fov)
        {
            if(peeking)
            {
                fov=2*Mathf.Atan(Mathf.Tan(fov*.5f*Mathf.Deg2Rad)/currentPower)*Mathf.Rad2Deg;
                return;
            }
            if(inside)return;
            if(outside==Roof&&l.Stabilized)
            {
                rot=Quaternion.Euler(orbit.Pitch,orbit.Azimuth,0);
                if(OutsideSensor)fov=2*Mathf.Atan(Mathf.Tan(fov*.5f*Mathf.Deg2Rad)/currentPower)*Mathf.Rad2Deg;
                return;
            }
            if(outside==TrackView)
            {
                if(!TrackedPoint(pinned,out var point))
                {
                    SetPerspective(returnView);
                    Vcs.Notify("Target camera   /   report lost");
                    return;
                }
                var delta=point-center;
                position=center;
                if(delta.sqrMagnitude>.01f)rot=Quaternion.LookRotation(delta,Vector3.up);
                fov=30f;
            }
            else if(outside==Chase)
            {
                // Keep the hull below the sight line. A sphere cast
                // shortens the boom near buildings and when aiming into terrain.
                float length=Mathf.Clamp(l.Unit.definition.length*1.32f,7f,23f);
                if(l.Stabilized)rot=Quaternion.Euler(orbit.Pitch,orbit.Azimuth,0);
                var axis=rot*Vector3.forward;
                var start=center+Vector3.up*.45f;
                var desired=start-axis*length+Vector3.up*Mathf.Max(length*.19f,axis.y*length+1.15f);
                var arm=desired-start;
                float reach=arm.magnitude;
                if(Physics.SphereCast(start,.22f,arm.normalized,out var wall,reach,
                    PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                    reach=Mathf.Clamp(wall.distance-.08f,.05f,reach);
                position=start+arm.normalized*reach;
                var sightLine=center+axis*180f-position;
                rot=Quaternion.LookRotation(sightLine,Vector3.up);
                fov=OutsideSensor?2*Mathf.Atan(Mathf.Tan(34f*Mathf.Deg2Rad)/currentPower)*Mathf.Rad2Deg:68;
            }
        }
    }
}
