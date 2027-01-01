using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // CombatAI.AnalyzeTarget computes an AGL floor at the current slant
        // range. The value in the stock store definition is the far-edge floor.
        internal static float MinimumHeight(TargetRequirements limits,float range)
            =>limits.maxRange>0?limits.minAltitude*Mathf.Clamp01(range/limits.maxRange):limits.minAltitude;

        // Stock surface stores use height and speed to choose AI targets.
        // Copy the value type for manual fire, leaving shared stores and
        // air-defence altitude limits intact. Actual speeds still drive lead.
        static TargetRequirements TrackLimits(Station l,Mount m,Unit target)
        {
            var limits=m.Weapon.info.targetRequirements;
            if(target is Aircraft&&SurfaceDirect(l,m))
            {
                limits.minAltitude=0;
                limits.maxAltitude=0;
            }
            return limits;
        }
        static VehicleSignal TrackEnvelope(TargetRequirements limits,Unit target,float distance)
        {
            if(target.radarAlt<MinimumHeight(limits,distance))return VehicleSignal.Below;
            if(limits.maxAltitude>0&&target.radarAlt>limits.maxAltitude)return VehicleSignal.Above;
            if(limits.minIR>0&&!target.HasIRSignature())return VehicleSignal.Cold;
            if(limits.minRadar>0&&!target.HasRadarEmission())return VehicleSignal.Silent;
            return VehicleSignal.Ready;
        }

        // MissileLauncher.Fire selects the next actual cell. The first tube
        // on a multi-cell launcher can sit several metres from this one.
        static Transform FiringPort(Mount m)
        {
            if(!(m.Weapon is MissileLauncher launcher))return m.Muzzle;
            var cells=F.Get<Transform[]>(launcher,"launchTransforms");
            if(cells==null||cells.Length==0)
            {
                var cell=F.Get<Transform>(launcher,"launchTransform");
                return cell?cell:m.Muzzle;
            }
            int index=F.Get<int>(launcher,"currentCell");
            return (uint)index<cells.Length?cells[index]:null;
        }
        // Some launchers have a single movable port. Native Fire updates
        // its local position immediately before spawning the round. Predict
        // the next cell for the safety cast without moving the real model.
        static Vector3 FiringOrigin(Mount m,Transform port)
        {
            if(m.Weapon is MissileLauncher launcher&&port.parent)
            {
                var cells=F.Get<Transform[]>(launcher,"launchTransforms");
                if(cells==null||cells.Length==0)
                {
                    int columns=F.Get<int>(launcher,"cellColumns"),rows=F.Get<int>(launcher,"cellRows");
                    if(columns>0&&rows>0)
                    {
                        int n=F.Get<int>(launcher,"currentCell");
                        float step=F.Get<float>(launcher,"cellSeperation");
                        return port.parent.TransformPoint(new Vector3((n%columns)*step,(n/columns%rows)*step,0));
                    }
                }
            }
            return port.position;
        }

        static bool CanLoft(Mount m)=>m.Missile&&
            (!m.Weapon.info.boresight||F.Get<bool>(m.Turret,"firesWithoutAiming")||
             F.Get<float>(m.Turret,"minElevation")==F.Get<float>(m.Turret,"maxElevation"));

        // The vector overload drives the native actuators. The station overload
        // tests yaw separately from elevation for non-boresight and fixed-
        // elevation missiles. A vertical launcher never points at the aircraft.
        static VehicleSignal Alignment(Mount m,Vector3 direction,float threshold)
        {
            var t=m.Turret;
            if(m.Missile&&F.Get<bool>(t,"firesWithoutAiming"))return VehicleSignal.Ready;
            var cones=F.Get<FiringCone[]>(t,"firingCones");
            if(cones!=null&&cones.Length>0&&!FiringConeChecker.VectorWithinFiringCones(cones,direction,out _))
                return VehicleSignal.Masked;
            bool yawOnly=CanLoft(m);
            if(!yawOnly&&Vector3.Dot(m.Muzzle.forward,direction)>=threshold)return VehicleSignal.Ready;

            var pivot=t.transform;
            var local=pivot.InverseTransformDirection(direction);
            float yaw=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
            float stop=t.GetTraverseRange();
            if(stop<180f&&Mathf.Abs(Mathf.DeltaAngle(0,F.Get<float>(t,"traverseAngle")+yaw))>stop+.1f)
                return VehicleSignal.AzLimit;
            if(yawOnly)return Mathf.Abs(yaw)<1f?VehicleSignal.Ready:VehicleSignal.Aligning;

            float elevation=Mathf.Asin(Mathf.Clamp(local.y,-1,1))*Mathf.Rad2Deg;
            if(elevation<F.Get<float>(t,"minElevation")-.05f||elevation>F.Get<float>(t,"maxElevation")+.05f)
                return VehicleSignal.ElLimit;
            return VehicleSignal.Aligning;
        }
    }
}
