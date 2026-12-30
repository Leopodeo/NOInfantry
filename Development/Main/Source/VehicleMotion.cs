using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static readonly AccessTools.FieldRef<Turret,float> ringSpeed=AccessTools.FieldRefAccess<Turret,float>("traverseRate");
        static readonly AccessTools.FieldRef<Turret,float> liftSpeed=AccessTools.FieldRefAccess<Turret,float>("elevationRate");
        static void DriveRing(Turret t,Station l)
        {
            // A folded mount cannot slew. If released before deployment,
            // keep its first usable physical bearing, not the folded angle
            // or an old request that should no longer have any effect.
            if(l.WaitingForRise)
            {
                bool capture=l.WaitingForRise==t&&l.HoldBearing&&l.Order==null&&!l.Input.AutoGun;
                l.WaitingForRise=null;
                if(capture)
                {
                    l.FreezeBore();
                    if(l.Peer!=null)l.ReplyStop=true;
                }
            }
            // Keep the native fixed-step actuator, firing cones, elevation
            // stops, stabilization and interlocks. Only scale a powered drive
            // during this one manual update. No change survives AI handback.
            ref float yaw=ref ringSpeed(t);
            ref float el=ref liftSpeed(t);
            float nativeYaw=yaw,nativeEl=el;
            try
            {
                if(l.Stabilized)
                {
                    bool heavy=l.Desk==OperatorDesk.Artillery;
                    bool air=l.Desk==OperatorDesk.Air;
                    bool tank=l.Unit.definition is VehicleDefinition hull&&hull.vehicleType==VehicleType.MBT;
                    float cap=heavy?38f:air?82f:tank?52f:65f;
                    if(yaw>0&&yaw<cap)yaw=Mathf.Min(cap,yaw*1.72f);
                    if(el>0&&el<14f)el=Mathf.Min(tank?15f:21f,el*3.6f);
                    else if(el>0&&el<36&&air)el=Mathf.Min(42,el*1.35f);
                }
                var direction=l.Axis;
                if(l==mine&&l.OngoingSlew&&l.Order==null&&!l.HoldBearing&&l.RemoteWeapon==l.Input.Weapon&&
                   l.RemoteBore.sqrMagnitude>.5f&&l.Operated?.Remote==true)
                {
                    // Prediction is local and visual only. Keep at most a short
                    // network lead over the last measured bore. Never accelerate
                    // the drive to catch up and never wind it backwards because
                    // of a delayed measurement during a drag.
                    float age=Time.unscaledTime-l.RemoteAt;
                    if(age>=0&&age<.28f)
                    {
                        float lead=Mathf.Max(yaw,el)*(.115f+age);
                        if(Vector3.Angle(l.RemoteBore,direction)>lead)
                        {
                            var here=l.PhysicalBore;
                            var predicted=Vector3.RotateTowards(l.RemoteBore,direction,lead*Mathf.Deg2Rad,0);
                            if(here.sqrMagnitude>.5f&&Vector3.Dot(predicted-here,direction-here)<0)predicted=here;
                            direction=predicted;
                        }
                    }
                }
                aimTurret(t,direction*1000f);
            }
            finally{yaw=nativeYaw;el=nativeEl;}
        }
        // Separate the observer's gimbal from the commanded line of fire.
        // Lock, track handover and lock loss must never turn the eye.
        static void PreserveView(Station l)
        {
            if(l!=mine||!l.Stabilized||sightBrowsing)return;
            gaze=l.Input;
            sightBrowsing=true;
        }
        static void CenterBore(Station l)
        {
            if(l==null||!l.Stabilized)return;
            if(l.Order==null&&!l.Input.AutoGun){sightBrowsing=false;return;}
            gaze=l.Input;
            if(l.Input.AutoGun&&CurrentMount?.Muzzle)Station.SetDirection(ref gaze,CurrentMount.Muzzle.forward);
            sightBrowsing=true;
        }
        static void HandOver(Station l)
        {
            if(!l.Weapons||!l.Stabilized)return;
            if(l.Input.AutoGun)
            {
                PreserveView(l);
                l.Input.AutoGun=false;
                l.HoldBearing=false;
                l.Target=l.Order?.Track;l.LockStart=l.NextLock=0;
                l.PressUntil=0;l.Input.Fire=l.Pressed=false;
                l.Next=nextPaint=0;
                l.Signal=VehicleSignal.Waiting;
                if(l.Order==null)l.FreezeBore();
                if(l==mine)Vcs.Notify("Manual turret control");
            }
        }
        static bool ManualStation=>mine!=null&&mine.Weapons&&mine.Stabilized&&CurrentMount?.Weapon;
        static bool SeatDrag=>ManualStation&&!peeking&&(inside||ChaseLook)&&!console&&
            !overlayPointer&&transition<.002f&&(Input.GetMouseButton(0)||VcsPad.Fire&&(!inside||!VcsPad.CrewModifier));
        static void EndDrag(Station l)
        {
            if(!l.OngoingSlew)return;
            l.OngoingSlew=false;
            if(l.Weapons&&!l.Input.AutoGun&&l.Order==null)
            {
                if(inside&&!peeking)PreserveView(l);
                l.FreezeBore();
            }
        }
        // A stopped mount can be well away from its independent sight. An
        // explicit sight press or a successful zero asks it to converge again.
        static void AimAtSight(Station l)
        {
            if(l!=mine||!l.Weapons||!l.Stabilized||l.Order!=null||l.Input.AutoGun)return;
            if(sightBrowsing)
            {
                l.Input.Azimuth=gaze.Azimuth;l.Input.Pitch=gaze.Pitch;
                sightBrowsing=false;
            }
            if(l.HoldBearing){l.HoldBearing=false;l.Next=0;}
        }
        static void CycleControl()
        {
            int delta=Held(KeyCode.LeftShift)||Held(KeyCode.RightShift)?-1:1;
            // Do not change seats just because a mounted weapon is empty,
            // reloading, tracking, in AUTO or the only available store.
            if(mine!=null&&!mine.Door&&mine.Stabilized&&
                (peeking||SeatDrag||ChaseLook&&mine.Order!=null))
            {
                if(!mine.Weapons){Vcs.Notify("Gunner station occupied");CabCue(denied:true);}
                else if(mine.Mounts.Length<2||LaserStation(mine))
                {Vcs.Notify("No alternate weapon");CabCue(denied:true);}
                else NextWeapon(delta);
                return;
            }
            Cycle(delta);
        }
    }
}
