using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static Mount zeroMount;
        static float zeroElevation,zeroAzimuth,zeroFailedUntil;
        // A stopped barrel already holds its physical, compensated angle.
        // Never stack the saved correction on top of a freeze or an FCS solve.
        static bool HasZero=>zeroMount!=null&&mine!=null&&mine.Weapons&&!mine.Input.AutoGun&&
            !mine.HoldBearing&&mine.Order==null&&zeroMount==CurrentMount;
        static int SavedZeroMetres(Station channel)=>channel!=null&&channel==mine&&channel.Weapons&&
            CurrentMount?.Weapon is Gun?CurrentMount.ZeroMetres:0;
        static void RecallRangefinder()
        {
            ResetRangefinder();
            if(SavedZeroMetres(mine)<=0)return;
            zeroMount=CurrentMount;
            zeroAzimuth=zeroMount.ZeroAzimuth;
            zeroElevation=zeroMount.ZeroElevation;
        }
        static void ResetRangefinder()
        {
            zeroMount=null;
            zeroElevation=zeroAzimuth=zeroFailedUntil=0;
        }

        // RaycastNonAlloc does not sort hits. A full buffer can omit the closest
        // obstacle, so retry a manual pulse with a larger buffer in dense scenes.
        static RaycastHit[] pulseHits=new RaycastHit[96];
        static float SurfaceRange(Vector3 eye,Vector3 direction,float near,bool manual=false)
        {
            var hits=manual?pulseHits:rangeHits;
            int count;
            while(true)
            {
                count=Physics.RaycastNonAlloc(eye,direction,hits,80000f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
                if(!manual||count<hits.Length)break;
                if(hits.Length>=1536)return 0;
                hits=pulseHits=new RaycastHit[hits.Length*2];
            }
            var owner=mine.Unit.transform;
            int best=-1;
            for(int i=0;i<count;i++)
            {
                var h=hits[i];
                if(h.distance<=near||best>=0&&h.distance>=hits[best].distance||
                    !h.collider||h.collider.transform.IsChildOf(owner))continue;
                best=i;
            }
            if(best<0||VcsGrenades.Blocked(eye,hits[best].point))return 0;
            return hits[best].distance;
        }

        static void PulseRangefinder()
        {
            // Failed observations keep the previous calibration. A miss or
            // a weapon with automatic guidance does not silently unzero a gun.
            if(TryZero())
            {
                zeroFailedUntil=0;CabCue();return;
            }
            zeroFailedUntil=Time.time+1.6f;
            CabCue(denied:true);
        }

        static bool TryZero()
        {
            if(mine==null||!mine.Ground||!mine.Weapons||mine.Input.AutoGun||mine.Order!=null)return false;
            var channel=OpticActive?VcsView.Camera:
                inside&&!peeking&&SeatDrag&&monitor?.Source==0?monitor.LensEye:null;
            if(!channel)return false;
            var m=CurrentMount;
            if(m==null||!(m.Weapon is Gun gun)||!gun||!gun.info||!m.Muzzle)return false;
            var eye=channel.transform;
            float metres=SurfaceRange(eye.position,eye.forward,.05f,true);
            if(!(metres>1))return false;
            Vector3 point=eye.position+eye.forward*metres;
            // Solve once from the actual muzzle to the surface under the reticle.
            // A side-mounted sight also needs convergence across the hull.
            // Keep a measured range and its angular correction, never a track.
            if(!SolvePoint(mine,point.ToGlobalPosition(),m,true,out var aim)||!(aim.sqrMagnitude>1))return false;
            float pitch=-Mathf.Asin(Mathf.Clamp(aim.normalized.y,-1,1))*Mathf.Rad2Deg;
            if(!(pitch>=-85&&pitch<=75))return false;
            float yaw=Mathf.Atan2(aim.x,aim.z)*Mathf.Rad2Deg;
            // The cabin image is sampled at its own rate. Measure against
            // the actual video frame instead of the next gimbal update.
            var sightAim=default(VehicleIntent);
            Station.SetDirection(ref sightAim,eye.forward);
            float bearing=Mathf.DeltaAngle(sightAim.Azimuth,yaw);
            if(!(Mathf.Abs(bearing)<35))return false;
            AimAtSight(mine);
            m.ZeroMetres=Mathf.RoundToInt(metres);
            m.ZeroAzimuth=zeroAzimuth=bearing;
            m.ZeroElevation=zeroElevation=sightAim.Pitch-pitch;
            zeroMount=m;
            mine.Next=0;
            return true;
        }
    }
}
