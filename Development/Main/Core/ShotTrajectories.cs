using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class ShotPath
    {
        private static readonly RaycastHit[] hits=new RaycastHit[64];
        // Clearance, concealment, editor and effects layers are used by
        // other systems. Only physical surfaces and hitboxes stop a shot.
        internal static int PhysicalMask=>PhysicsLayers.DefaultMask|PhysicsLayers.StaticsMask|
            PhysicsLayers.ShipsMask|PhysicsLayers.WaterMask|PhysicsLayers.CockpitAndExternalMask;

        internal static bool IsPhysicalLayer(int layer)=>(PhysicalMask&(1<<layer))!=0;

        internal static bool Linecast(Vector3 from,Vector3 to,out RaycastHit hit,int layers)
        {return Physics.Linecast(from,to,out hit,layers&PhysicalMask,QueryTriggerInteraction.Ignore);}

        // A point fire mission has no Unit target. Recognize the real physical
        // unit covering that point rather than assuming a 1.5m root-sized target.
        // Cache references only: bounds, enabled state and ownership remain live.
        private static readonly ConditionalWeakTable<Unit,Collider[]> impactShapes=new ConditionalWeakTable<Unit,Collider[]>();
        private static bool CoversPoint(Unit unit,Vector3 impact)
        {
            foreach(var shape in impactShapes.GetValue(unit,u=>u.GetComponentsInChildren<Collider>(true)))
            {
                if(shape==null||!shape.enabled||shape.isTrigger||!shape.gameObject.activeInHierarchy||
                    !IsPhysicalLayer(shape.gameObject.layer)||shape is TerrainCollider||WalkSurface.Owner(shape)!=unit)continue;
                var bounds=shape.bounds;
                if(impact.x<bounds.min.x-.1f||impact.x>bounds.max.x+.1f||impact.z<bounds.min.z-.1f||impact.z>bounds.max.z+.1f)continue;
                RaycastHit hit;
                if(shape.Raycast(new Ray(new Vector3(impact.x,bounds.max.y+1f,impact.z),Vector3.down),out hit,bounds.size.y+2f))return true;
            }
            return false;
        }
        private static bool FirstContact(Vector3 origin,Vector3 direction,float length,Unit owner,
            out RaycastHit closest,out Unit unit)
        {
            closest=default(RaycastHit);unit=null;
            int count=Physics.SphereCastNonAlloc(origin,.10f,direction,hits,length,PhysicalMask,QueryTriggerInteraction.Ignore);
            // NonAlloc does not guarantee that the results fit in distance order.
            var contacts=hits;
            if(count==hits.Length)
            {
                contacts=Physics.SphereCastAll(origin,.10f,direction,length,PhysicalMask,QueryTriggerInteraction.Ignore);
                count=contacts.Length;
            }
            float distance=float.MaxValue;
            for(int i=0;i<count;i++)
            {
                var contact=contacts[i];
                if(contact.distance>=distance)continue;
                var hitUnit=WalkSurface.Owner(contact.collider);
                if(hitUnit!=null&&(hitUnit==owner||hitUnit is Missile))continue;
                closest=contact;unit=hitUnit;distance=contact.distance;
            }
            return distance<float.MaxValue;
        }

        internal static bool Segment(Vector3 from,Vector3 to,Unit owner,Unit target)
        {
            var delta=to-from;
            float length=delta.magnitude;
            return length<.001f||!FirstContact(from,delta/length,length,owner,out _,out var unit)||
                target!=null&&unit==target;
        }

        internal static bool Ballistic(Vector3 start,Vector3 direction,float speed,float gravity,Unit owner,Unit target)
        {
            var delta=target.transform.position-start;float distance=new Vector2(delta.x,delta.z).magnitude;
            float flight=distance/Mathf.Max(1,speed*new Vector2(direction.x,direction.z).magnitude);
            int samples=Mathf.Clamp(Mathf.CeilToInt(distance/25f),12,240);var before=start;
            for(int i=1;i<=samples;i++)
            {
                float t=flight*i/samples;var next=start+direction*(speed*t)+Vector3.down*(.5f*gravity*t*t);
                if(!Segment(before,next,owner,target))return false;before=next;
            }
            return true;
        }
        internal static bool MortarArc(Vector3 start,Vector3 direction,float speed,float gravity,float flight,Vector3 impact,Unit owner,Unit target,out string problem)
        {
            problem=null;float distance=new Vector2(impact.x-start.x,impact.z-start.z).magnitude;
            int samples=Mathf.Clamp(Mathf.CeilToInt(distance/25f),16,480);var before=start;
            for(int i=1;i<=samples;i++)
            {
                float t=flight*i/samples;var next=start+direction*(speed*t)+Vector3.down*(.5f*gravity*t*t);
                var delta=next-before;float length=delta.magnitude;
                if(length>.00001f&&FirstContact(before,delta/length,length,owner,out var hit,out var unit))
                {
                    if(target!=null&&unit==target)return true;
                    // Settling onto the selected terrain or target's road
                    // surface is an impact. An earlier hill or another unit
                    // still blocks the arc.
                    float tolerance=target==null?1.5f:Mathf.Clamp(target.maxRadius*.5f,1.5f,5f);
                    var horizontal=hit.point-impact;horizontal.y=0;
                    bool hostileImpact=target==null&&owner!=null&&unit!=null&&unit.HQ.Value!=null&&unit.HQ.Value!=owner.HQ.Value;
                    float hitTime=flight*(i-1)/samples+(flight/samples)*Mathf.Clamp01(hit.distance/length);
                    bool descending=direction.y*speed-gravity*hitTime<0f;
                    if(hostileImpact&&descending&&CoversPoint(unit,impact))return true;
                    if((unit==null||hostileImpact)&&horizontal.sqrMagnitude<=tolerance*tolerance&&hitTime>=flight*.97f)return true;
                    string obstacle=unit==null?hit.collider.name:unit.unitName+" #"+unit.persistentID.Id;
                    problem="blocked by "+obstacle+" at "+Mathf.Max(0,flight-hitTime).ToString("F2")+"s before "+
                        (target==null?"marked point":"target #"+target.persistentID.Id)+" impact";
                    return false;
                }
                before=next;
            }
            return true;
        }
    }
    internal static class MortarTrajectory
    {
        private sealed class Cached{internal float Until,Speed;internal Vector3 Aim,Velocity;internal GlobalPosition Start,Target;internal Unit Unit;internal bool Clear,Direct,Observed;internal string Problem;}
        private static readonly Dictionary<Gun,Cached> cache=new Dictionary<Gun,Cached>();
        internal static void Reset(){cache.Clear();}
        internal static string Problem(Gun g){Cached c;return cache.TryGetValue(g,out c)?c.Problem:"not evaluated";}
        internal static bool Try(Gun gun,Unit target,out float speed,out Vector3 aim)
        {
            speed=0;aim=Vector3.up;if(target==null||target.disabled)return false;
            var point=RocketFireControl.TargetPoint(target);
            if(!CannonRules.IsGun(gun)||!(target is GroundVehicle))point.y=Mathf.Max(point.y,target.transform.position.y+.5f);
            return Try(gun,point.ToGlobalPosition(),MortarFireControl.EstimatedTargetVelocity(target),target,out speed,out aim);
        }
        internal static bool Try(Gun gun,GlobalPosition point,Vector3 velocity,Unit target,out float speed,out Vector3 aim)
        {
            speed=0;aim=Vector3.up;
            var muzzles=F.Get<Transform[]>(gun,"muzzles");if(muzzles==null||muzzles.Length==0||muzzles[0]==null)return false;
            var start=muzzles[0].position;Cached c;
            bool directCannon=CannonRules.IsGun(gun);
            var team=directCannon&&gun.attachedUnit?gun.attachedUnit.GetComponent<Squad>():null;
            bool direct=directCannon&&CannonRules.Direct(CannonRules.Crew(team),target);
            bool observed=!directCannon||CannonRules.Observed(team,target,point);
            if(cache.TryGetValue(gun,out c)&&c.Direct==direct&&c.Observed==observed&&c.Unit==target&&Time.time<c.Until&&
                (start-c.Start.ToLocalPosition()).sqrMagnitude<.09f&&
                (point.ToLocalPosition()-c.Target.ToLocalPosition()).sqrMagnitude<1f&&(velocity-c.Velocity).sqrMagnitude<.25f)
            {speed=c.Speed;aim=c.Aim;return c.Clear;}
            if(c==null)cache[gun]=c=new Cached();
            c.Direct=direct;c.Observed=observed;c.Unit=target;c.Velocity=velocity;c.Start=start.ToGlobalPosition();c.Target=point;c.Until=Time.time+.25f;c.Clear=false;
            var delta=point.ToLocalPosition()-start;
            float gravity=9.81f*gun.info.gravMult;
            float maximum=gun.info.muzzleVelocity;
            string blocked=null;int feasible=0;
            // A gun uses its full propelling charge for a clear low-angle shot.
            // Only switch to the shared elevation/charge search when cover
            // blocks that trajectory. Mortar behaviour is unchanged.
            if(direct&&MortarBallistics.SolveLeadBranch(delta,velocity,maximum,gravity,Plugin.MortarLeadStrength.Value,false,out aim))
            {
                float flight=new Vector2(delta.x,delta.z).magnitude/Mathf.Max(1,maximum*new Vector2(aim.x,aim.z).magnitude);
                var impact=point.ToLocalPosition()+new Vector3(velocity.x,0,velocity.z)*(flight*Plugin.MortarLeadStrength.Value);
                float angle=Mathf.Asin(aim.y)*Mathf.Rad2Deg;string obstruction;
                if(angle>=-5&&angle<=85&&ShotPath.MortarArc(start,aim,maximum,gravity,flight,impact,gun.attachedUnit,target,out obstruction))
                {speed=maximum;c.Speed=speed;c.Aim=aim;c.Clear=true;c.Problem="clear gun charge "+speed.ToString("F1")+"m/s at "+angle.ToString("F1")+"deg";return true;}
            }
            // Losing the observer invalidates cached indirect solutions too.
            if(!observed){c.Problem=direct?"Direct path blocked. "+CannonRules.NeedsObserver:CannonRules.NeedsObserver;return false;}
            // Solve charge FOR each elevation, rather than hoping that one of
            // eight charges happens to produce a clear low/high branch.
            for(int angle=directCannon?2:25;angle<=85;angle+=5)
            {
                float flight;Vector3 impact;float charge;
                if(!AtElevation(delta,velocity,gravity,angle,maximum,out charge,out aim,out flight,out impact))continue;
                feasible++;string obstruction;
                if(!ShotPath.MortarArc(start,aim,charge,gravity,flight,start+impact,gun.attachedUnit,target,out obstruction)){blocked=obstruction;continue;}
                speed=charge;c.Speed=speed;c.Aim=aim;c.Clear=true;c.Problem="clear at "+angle+"deg, charge "+speed.ToString("F1")+"m/s";return true;
            }
            c.Problem=feasible==0?"out of ballistic reach at current range/height":"all "+feasible+" feasible arcs obstructed; "+blocked;c.Until=Time.time+1f;return false;
        }
        internal static bool AtElevation(Vector3 delta,Vector3 velocity,float gravity,float angle,float maximum,out float speed,out Vector3 aim,out float flight,out Vector3 impact)
        {
            speed=0;aim=Vector3.up;flight=0;impact=delta;velocity.y=0;
            float radians=angle*Mathf.Deg2Rad,cos=Mathf.Cos(radians),tan=Mathf.Tan(radians);
            for(int i=0;i<10;i++)
            {
                float distance=new Vector2(impact.x,impact.z).magnitude;
                float denominator=2f*cos*cos*(distance*tan-impact.y);
                if(distance<35f||denominator<=0||gravity<=0)return false;
                speed=Mathf.Sqrt(gravity*distance*distance/denominator);flight=distance/(speed*cos);
                if(float.IsNaN(speed)||float.IsInfinity(speed)||flight>180f)return false;
                var next=delta+velocity*(flight*Plugin.MortarLeadStrength.Value);
                if((next-impact).sqrMagnitude<.01f){impact=next;break;}impact=next;
            }
            float range=new Vector2(impact.x,impact.z).magnitude;
            float divisor=2f*cos*cos*(range*tan-impact.y);if(divisor<=0)return false;
            speed=Mathf.Sqrt(gravity*range*range/divisor);flight=range/(speed*cos);
            aim=(new Vector3(impact.x,0,impact.z).normalized*cos+Vector3.up*Mathf.Sin(radians)).normalized;
            return speed>=10f&&speed<=maximum&&flight<=180f;
        }
    }
    internal static class RocketTrajectory
    {
        internal static void Reset(){}
        internal static bool Clear(Squad squad,Weapon weapon,Unit target,Vector3 start,Vector3 aim)
        {
            // All launchers require a clear view to the intended hull, even
            // when native/shared GSR supplies a target behind a hill.
            var impact=LightGuidedLauncher.Is(weapon)?LightAttackGuidance.HullPoint(target):RocketFireControl.TargetPoint(target);
            if(!ShotPath.Segment(start,impact,squad.Vehicle,target))return false;
            var gun=weapon as Gun;
            return gun==null?ShotPath.Segment(start,start+aim*Mathf.Min(18f,Vector3.Distance(start,target.transform.position)),squad.Vehicle,target):
                ShotPath.Ballistic(start,aim,gun.info.muzzleVelocity,9.81f,squad.Vehicle,target);
        }
    }
}
