using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Passenger-owned components only. Never touch an aircraft UnitPart/RB,
    // MountedUnit mass accounting, or the carrier's collision hull.
    public sealed class CabinPhysics:MonoBehaviour
    {
        private sealed class Body{internal Rigidbody Value;internal bool Kinematic,Gravity,Collisions;}
        private sealed class Shape{internal Collider Value;internal bool Enabled;}
        private sealed class Link{internal Joint Value;internal Rigidbody Connected;}
        private readonly List<Body> bodies=new List<Body>();private readonly List<Shape> shapes=new List<Shape>();private readonly List<Link> links=new List<Link>();
        private readonly HashSet<int> known=new HashSet<int>();private float nextScan;private bool active,hard,scanned;
        private Squad squad;private Aircraft collisionCarrier;private readonly List<Collider> carrierShapes=new List<Collider>();private readonly List<Collider[]> ignored=new List<Collider[]>();private readonly HashSet<long> pairs=new HashSet<long>();
        internal static void Enter(Squad s){var p=s.GetComponent<CabinPhysics>()??s.gameObject.AddComponent<CabinPhysics>();p.squad=s;p.active=true;p.hard=true;p.Ensure(true);}
        internal static void Transition(Squad s){var p=s.GetComponent<CabinPhysics>()??s.gameObject.AddComponent<CabinPhysics>();p.squad=s;p.active=true;p.hard=false;p.Ensure(true);}
        internal static void Release(Squad s){var p=s.GetComponent<CabinPhysics>();if(p!=null)p.Restore();}
        internal static void Fresh(MountedUnit cargo)
        {
            if(cargo==null||!Catalog.Is(cargo.definition))return;
            Transport.TrackCarrier(cargo.attachedUnit as Aircraft);
            var p=cargo.GetComponent<CabinPhysics>()??cargo.gameObject.AddComponent<CabinPhysics>();p.active=true;p.hard=true;p.Ensure(false);
        }
        private void FixedUpdate(){if(active)Ensure(false);}
        private bool Owned(Component component)=>component!=null&&(component.transform==transform||component.transform.IsChildOf(transform));
        private void Ensure(bool force)
        {
            if(force||Time.unscaledTime>=nextScan)
            {
                // First refresh no later than the old half-second cadence.
                // Distribute recurring hierarchy allocations across frames instead of
                // scanning every cargo object on the same physics tick.
                nextScan=Time.unscaledTime+(scanned?.5f:.15f+.35f*((GetInstanceID()&31)/31f));scanned=true;
                foreach(var body in GetComponentsInChildren<Rigidbody>(true))if(Owned(body)&&known.Add(body.GetInstanceID()))
                    bodies.Add(new Body{Value=body,Kinematic=body.isKinematic,Gravity=body.useGravity,Collisions=body.detectCollisions});
                foreach(var shape in GetComponentsInChildren<Collider>(true))if(Owned(shape)&&known.Add(shape.GetInstanceID()))shapes.Add(new Shape{Value=shape,Enabled=shape.enabled});
                foreach(var link in GetComponentsInChildren<Joint>(true))if(Owned(link)&&known.Add(link.GetInstanceID()))links.Add(new Link{Value=link,Connected=link.connectedBody});
            }
            foreach(var link in links)if(link.Value!=null&&link.Value.connectedBody!=null)link.Value.connectedBody=null;
            foreach(var body in bodies)
            {
                var rb=body.Value;if(rb==null)continue;
                if(!rb.isKinematic){rb.velocity=Vector3.zero;rb.angularVelocity=Vector3.zero;rb.isKinematic=true;}
                if(rb.useGravity)rb.useGravity=false;bool collisions=hard?false:body.Collisions;if(rb.detectCollisions!=collisions)rb.detectCollisions=collisions;
            }
            foreach(var shape in shapes)if(shape.Value!=null)
            {
                bool hitbox=false;
                if(!hard&&squad!=null)foreach(var m in squad.Members)if(m.Hitbox==shape.Value){hitbox=true;break;}
                if(!hitbox&&shape.Value.enabled)shape.Value.enabled=false;
            }
            if(!hard&&squad!=null&&new PersistentID{Id=squad.CarrierId}.TryGetUnit(out var carrier)&&carrier is Aircraft plane)
            {
                // Scan the airframe only when passenger shapes are rescanned,
                // rather than allocate hierarchy arrays at every physics tick.
                if(collisionCarrier!=plane||force||Time.unscaledTime>=nextPairScan)
                {
                    collisionCarrier=plane;nextPairScan=Time.unscaledTime+.5f;carrierShapes.Clear();
                    foreach(var part in plane.GetAllParts())if(part!=null)
                    foreach(var outside in part.GetComponentsInChildren<Collider>(true))
                        if(outside!=null&&!Owned(outside)&&!carrierShapes.Contains(outside))carrierShapes.Add(outside);
                    foreach(var outside in carrierShapes)if(outside!=null&&outside.enabled)
                    foreach(var shape in shapes)if(shape.Value!=null&&outside!=shape.Value)
                    {
                        long key=((long)(uint)shape.Value.GetInstanceID()<<32)|(uint)outside.GetInstanceID();
                        if(pairs.Contains(key)||Physics.GetIgnoreCollision(shape.Value,outside))continue;
                        Physics.IgnoreCollision(shape.Value,outside,true);
                        pairs.Add(key);ignored.Add(new[]{shape.Value,outside});
                    }
                }
            }
        }
        private float nextPairScan;

        private void Restore()
        {
            active=false;
            foreach(var pair in ignored)if(pair[0]!=null&&pair[1]!=null)Physics.IgnoreCollision(pair[0],pair[1],false);ignored.Clear();pairs.Clear();
            foreach(var body in bodies)if(body.Value!=null)
            {body.Value.isKinematic=body.Kinematic;body.Value.useGravity=body.Gravity;body.Value.detectCollisions=body.Collisions;}
            foreach(var shape in shapes)if(shape.Value!=null)
            {var part=shape.Value.GetComponentInParent<UnitPart>();if(part==null||part.hitPoints>0)shape.Value.enabled=shape.Enabled;}
            // Restore internal native joints, never a stale link to the aircraft
            // that would pull an unloaded squad back into its former transport.
            foreach(var link in links)if(link.Value!=null&&link.Connected!=null)
            {if(Owned(link.Connected))link.Value.connectedBody=link.Connected;else Destroy(link.Value);}
            bodies.Clear();shapes.Clear();links.Clear();known.Clear();carrierShapes.Clear();collisionCarrier=null;scanned=false;
        }
        [HarmonyPatch(typeof(MountedUnit),"AttachToHardpoint")]
        private static class FreshAttachment
        {
            private static void Postfix(MountedUnit __instance) => Fresh(__instance);
        }
    }
}
