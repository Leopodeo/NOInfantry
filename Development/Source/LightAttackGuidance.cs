using System;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Guidance shapes only the native seeker's commanded aim direction.
    // Native Rigidbody forces, motor, optics, collision/fuse/damage and network
    // state remain authoritative; no position/velocity writes or scripted hits.
    internal static class LightAttackGuidance
    {
        internal static bool Trace;internal static bool NativeTrial; // Controlled A/B fixture only, false in normal play.
        private sealed class LauncherBinding{internal bool Light;}
        private static readonly ConditionalWeakTable<AimSolver,LauncherBinding> launchers=new ConditionalWeakTable<AimSolver,LauncherBinding>();
        [HarmonyPatch(typeof(AimSolver),"SetTarget")]
        private static class BindLauncher
        {private static void Postfix(AimSolver __instance,WeaponInfo __3){launchers.GetValue(__instance,_=>new LauncherBinding()).Light=__3?.shortName=="L-ATGM";}}
        internal static bool LaunchAim(Unit target,AimSolver solver,out GlobalPosition point)
        {
            point=default(GlobalPosition);
            if(target is GroundVehicle&&target.GetComponent<Squad>()==null&&launchers.TryGetValue(solver,out var binding)&&binding.Light)
            {point=HullPoint(target).ToGlobalPosition();return true;}
            return false;
        }
        private sealed class Plan
        {
            internal Missile Missile;internal float Range,StartY,Height,LiftSlope;
            internal bool Top;internal float PreviousSpeed,HorizontalAcceleration,Progress;internal bool HasSpeed;internal string Debug;
        }
        private static readonly AccessTools.FieldRef<Missile,float> liveThrust=AccessTools.FieldRefAccess<Missile,float>("engineCurrentThrust");
        private static readonly AccessTools.FieldRef<Missile,float> liveFinArea=AccessTools.FieldRefAccess<Missile,float>("currentFinArea");
        private static readonly ConditionalWeakTable<OpticalSeeker,Plan> plans=new ConditionalWeakTable<OpticalSeeker,Plan>();
        private static readonly ConditionalWeakTable<Unit,Transform> hulls=new ConditionalWeakTable<Unit,Transform>();
        internal static Vector3 HullPoint(Unit target)
        {
            var p=hulls.GetValue(target,unit=>{
                var point=new GameObject("Infantry light missile hull aim").transform;point.SetParent(unit.transform,false);
                var shapes=new System.Collections.Generic.List<Collider>();float footprint=0;
                foreach(var part in unit.GetAllParts())if(part!=null&&!part.IsDetached())
                foreach(var shape in part.GetComponentsInChildren<Collider>(true))if(shape.enabled&&!shape.isTrigger&&!(shape is WheelCollider)&&!shapes.Contains(shape))
                {shapes.Add(shape);var b=shape.bounds;footprint=Mathf.Max(footprint,b.size.x*b.size.z);}
                bool found=false;Vector3 roof=unit.transform.position+Vector3.up*.65f;float highest=float.MinValue;
                foreach(var shape in shapes)
                {
                    var b=shape.bounds;if(b.size.x*b.size.z<Mathf.Max(.6f,footprint*.10f))continue;
                    RaycastHit hit;var from=b.center+Vector3.up*(b.extents.y+.5f);
                    if(shape.Raycast(new Ray(from,Vector3.down),out hit,b.size.y+1f)&&hit.normal.y>.55f&&hit.point.y>highest)
                    {highest=hit.point.y;roof=hit.point-hit.normal*.12f;found=true;}
                }
                if(!found&&shapes.Count>0){var b=shapes.OrderByDescending(c=>c.bounds.size.x*c.bounds.size.z).First().bounds;roof=b.center+Vector3.up*b.extents.y*.8f;}
                point.position=roof;
                return point;
            });
            return p.position;
        }
        internal static void Initialize(OpticalSeeker seeker,Unit target)
        {
            plans.Remove(seeker);var missile=seeker.GetComponent<Missile>();if(missile==null||target==null)return;
            missile.SetTorque(16f,30f);
            // Native visibility/report gates still decide when this point may
            // update knownPos. Its origin is inside a real native hull collider.
            HullPoint(target);F.Set(seeker,"targetTransform",hulls.GetValue(target,_=>null));
            var delta=F.Get<GlobalPosition>(seeker,"knownPos")-missile.transform.position.ToGlobalPosition();delta.y=0;
            float range=delta.magnitude;var curve=F.Get<AnimationCurve>(missile,"liftCurve");
            var plan=new Plan{Missile=missile,Range=Mathf.Max(1,range),StartY=missile.transform.position.ToGlobalPosition().y,
                Top=range>=120,Height=Mathf.Min(range*.18f,120f)*Mathf.Clamp((range-80f)/220f,.2f,1f),
                LiftSlope=Mathf.Max(.1f,Mathf.Abs(curve.Evaluate(.10f)-curve.Evaluate(0))/.10f)};
            plans.Remove(seeker);plans.Add(seeker,plan);F.Set(F.Get<TopAttack>(seeker,"topAttack"),"Active",plan.Top);
        }
        private static float Intercept(Vector3 delta,Vector3 velocity,float speed)
        {
            delta.y=velocity.y=0;float a=velocity.sqrMagnitude-speed*speed,b=2*Vector3.Dot(delta,velocity),c=delta.sqrMagnitude;
            if(Mathf.Abs(a)<.01f)return Mathf.Clamp(c/Mathf.Max(1,-b),0,12);
            float discriminant=b*b-4*a*c;if(discriminant<0)return delta.magnitude/speed;
            float root=Mathf.Sqrt(discriminant),t1=(-b-root)/(2*a),t2=(-b+root)/(2*a);
            float t=t1>0&&t2>0?Mathf.Min(t1,t2):Mathf.Max(t1,t2);return Mathf.Clamp(t,0,12);
        }
        internal static string Debug(OpticalSeeker seeker)=>plans.TryGetValue(seeker,out var p)?p.Debug:"native";
        [HarmonyPatch(typeof(OpticalSeeker),"SendTargetInfo")]
        private static class ShapeNativeCommand
        {
            private static bool Prefix(OpticalSeeker __instance,bool ___guidance,GlobalPosition ___knownPos,Vector3 ___knownVel,Vector3 ___measuredWind)
            {
                if(NativeTrial||!plans.TryGetValue(__instance,out var p))return true;
                var missile=p.Missile;if(missile==null||!___guidance)return false;
                var position=missile.transform.position;var velocity=missile.rb.velocity;
                var target=___knownPos.ToLocalPosition();var horizontal=target-position;horizontal.y=0;
                float speed=Mathf.Max(25,new Vector2(velocity.x,velocity.z).magnitude);
                float eta=Intercept(horizontal,___knownVel,speed);var intercept=target+___knownVel*eta;
                horizontal=intercept-position;horizontal.y=0;float range=Mathf.Max(.1f,horizontal.magnitude);var forward=horizontal/range;
                float progress=Mathf.Max(p.Progress,Mathf.Clamp01(1-range/p.Range));p.Progress=progress;
                if(p.HasSpeed){float a=Mathf.Clamp((speed-p.PreviousSpeed)/Mathf.Max(.005f,Time.fixedDeltaTime),-200f,200f);p.HorizontalAcceleration=Mathf.Lerp(p.HorizontalAcceleration,a,1-Mathf.Exp(-Time.fixedDeltaTime/.06f));}p.HasSpeed=true;p.PreviousSpeed=speed;
                float startLocalY=p.StartY+Datum.originPosition.y;
                float reference=Mathf.Lerp(startLocalY,intercept.y,progress);
                float slope=(intercept.y-startLocalY)/p.Range;
                if(p.Top){reference+=p.Height*4*progress*(1-progress);slope+=4*p.Height*(1-2*progress)/p.Range;}
                float vertical=Mathf.Clamp(slope*speed+(reference-position.y)*2f,-speed*.95f,speed*.95f);
                if(!p.Top)vertical=(intercept.y-position.y)/Mathf.Max(.12f,eta);
                var desired=forward*speed+Vector3.up*vertical;
                var air=velocity-___measuredWind;var airDirection=air.sqrMagnitude>25?air.normalized:missile.transform.forward;
                float feed=slope*p.HorizontalAcceleration;
                if(p.Top)feed-=8*p.Height*speed*speed/(p.Range*p.Range);
                var acceleration=Vector3.ProjectOnPlane((desired-velocity)/.25f+Vector3.up*feed-Physics.gravity,airDirection);
                float authority=(Mathf.Max(0,liveThrust(missile))+.5f*Mathf.Max(.1f,missile.airDensity)*air.sqrMagnitude*Mathf.Max(0,liveFinArea(missile))*p.LiftSlope)/Mathf.Max(.5f,missile.rb.mass);
                float tilt=Mathf.Clamp(acceleration.magnitude/Mathf.Max(10f,authority),0,.70f);
                var command=(airDirection+(acceleration.sqrMagnitude>.01f?acceleration.normalized*tilt:Vector3.zero)).normalized;
                F.Set(missile,"reachedOnTarget",false);
                missile.SetAimpoint((position+command*Mathf.Clamp(speed*.5f,20f,100f)).ToGlobalPosition(),___knownVel);
                if(Trace)p.Debug="top="+p.Top+" range="+range.ToString("F1")+" ref="+reference.ToString("F2")+" vY="+vertical.ToString("F1")+" authority="+authority.ToString("F1")+" cmd="+command;
                return false;
            }
        }
    }
}
