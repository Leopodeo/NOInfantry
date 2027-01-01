using UnityEngine;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    internal static partial class VcsFpv
    {
        static void ClearTrack(Flight f)
        {
            f.Track=0;f.TrackNet=0;f.Surface=null;f.TrackFix=default;
            f.TrackTime=0;f.NextFix=0;
        }
        // The client may name only the visible contact. No steering coordinates
        // or impact events are accepted. Both sides use the existing wing model.
        static void SelectTrack(Flight f,uint seq,Controls choice)
        {
            if(!f.Wing||!f.Active||f.TrackSeq!=0&&unchecked((int)(seq-f.TrackSeq))<=0)return;
            f.TrackSeq=seq;
            if(choice.Track==0)ClearTrack(f);
            else
            {
                var hq=f.Owner.Vehicle.NetworkHQ;
                var u=DroneStrike.ReportedTarget(hq,choice.Track);
                if(u&&u.NetId==choice.TrackNet&&u!=f.Owner.Vehicle&&u.NetworkHQ&&u.NetworkHQ!=hq&&
                   !(u is Missile)&&!ReconDroneAirframe.IsFpv(u))
                {
                    var eye=f.Position.ToLocalPosition();
                    var direction=u.transform.position-eye;
                    // Allow for camera shake and one round trip of pilot input.
                    if(direction.sqrMagnitude<=LinkRange*LinkRange&&
                       Vector3.Dot(f.Lens*Vector3.forward,direction.normalized)>.84f)
                    {
                        var shape=DroneStrike.FindContact(u);
                        if(shape)
                        {
                            f.Track=choice.Track;f.TrackNet=choice.TrackNet;f.Surface=shape;
                            f.TrackFix=shape.bounds.center.ToGlobalPosition();
                            f.TrackTime=Time.time;f.NextFix=0;
                        }
                    }
                }
            }
            Publish(f,true);
        }
        static void MaintainTrack(Flight f)
        {
            if(f.Track==0||Time.time<f.NextFix)return;
            f.NextFix=Time.time+.05f;
            var hq=f.Owner.Vehicle.NetworkHQ;
            var u=DroneStrike.ReportedTarget(hq,f.Track);
            if(!u)
            {
                // Coast on the last report through a very brief sensor dropout.
                if(Time.time-f.TrackTime<.55f&&new PersistentID{Id=f.Track}.TryGetUnit(out var coast)&&
                    coast&&!coast.disabled&&coast.NetId==f.TrackNet&&coast.NetworkHQ&&coast.NetworkHQ!=hq)return;
            }
            else if(u.NetId==f.TrackNet&&u.NetworkHQ&&u.NetworkHQ!=hq)
            {
                if(!f.Surface||!f.Surface.enabled||!f.Surface.gameObject.activeInHierarchy)
                    f.Surface=DroneStrike.FindContact(u);
                if(f.Surface)
                {
                    f.TrackFix=f.Surface.bounds.center.ToGlobalPosition();
                    f.TrackTime=Time.time;
                    return;
                }
            }
            ClearTrack(f);Publish(f,true);
        }
        static void FollowTrack(Flight f,float dt)
        {
            var to=f.TrackFix-f.Position;
            var dir=to.normalized;
            var desired=dir*62f;
            var aim=desired+(desired-f.Velocity)*.72f;
            var pose=aim.sqrMagnitude>.01f?Quaternion.LookRotation(aim):f.Rotation;
            var prior=f.Velocity;
            FpvFlight.StepWing(ref f.Rotation,ref f.AngularVelocity,ref f.Velocity,ref f.Motor,pose,1f,dt);
            // Share the final approach behaviour of the game's AI Kestrel.
            float near=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(32f,115f,to.magnitude));
            if(near>0f)f.Velocity=Vector3.Lerp(f.Velocity,Vector3.MoveTowards(prior,desired,92f*dt),near);
        }
    }
}
