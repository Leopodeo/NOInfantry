using System;using System.Linq;using HarmonyLib;using UnityEngine;
namespace NOInfantry.Squads
{
    // Physics stays dynamic. Only propulsion is supplied here: no native UGV
    // suspension/drive job can fight the unpowered carriage or the sling joint.
    internal sealed class FieldMobility:MonoBehaviour
    {
        private FieldWeapon field;private GroundVehicle vehicle;private Rigidbody body;private bool ordered;private GlobalPosition destination;private float speed;private Transform[] wheels;private LocalPaths.Query route;private int routeIndex;private float blocked, lastProgress, bestDistance;
        private Collider[] runningGear;
        private PhysicsMaterial parkedMaterial;
        private static PhysicsMaterial rollingMaterial;
        private bool rolling;
        internal bool Moving=>ordered;
        internal bool Carried => this.field!=null && FieldCabin.CarrierId(this.field)!=0;
        internal static void Configure(GameObject prefab,float mass)
        {
            foreach(var old in prefab.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Rolling wheel").ToArray())UnityEngine.Object.DestroyImmediate(old.gameObject);
            var root=prefab.GetComponentsInChildren<UnitPart>(true).First(p=>p.rb!=null);
            foreach(var c in prefab.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(c);
            var rubber=new PhysicsMaterial("Field carriage contact")
            {
                bounciness=0,staticFriction=.38f,dynamicFriction=.26f,
                bounceCombine=PhysicsMaterialCombine.Minimum,frictionCombine=PhysicsMaterialCombine.Minimum
            };
            var collision=new GameObject("Carriage compound collision");collision.layer=root.gameObject.layer;collision.transform.SetParent(root.transform,false);
            var chassis=collision.AddComponent<BoxCollider>();chassis.center=new Vector3(0,.48f,-.1f);chassis.size=new Vector3(1.6f,.34f,1.7f);chassis.sharedMaterial=rubber;
            foreach(float x in new[]{-.95f,.95f}){var go=new GameObject("Wheel ground contact");go.layer=root.gameObject.layer;go.transform.SetParent(root.transform,false);var c=go.AddComponent<CapsuleCollider>();c.direction=0;c.center=new Vector3(x,.36f,0);c.radius=.34f;c.height=.70f;c.sharedMaterial=rubber;}
            foreach(float x in new[]{-.8f,.8f}){var go=new GameObject("Trail skid");go.layer=root.gameObject.layer;go.transform.SetParent(root.transform,false);var c=go.AddComponent<BoxCollider>();c.center=new Vector3(x,.12f,-1.15f);c.size=new Vector3(.22f,.2f,.48f);c.sharedMaterial=rubber;}
            root.rb.mass=mass;root.rb.centerOfMass=new Vector3(0,.30f,-.25f);root.rb.constraints=RigidbodyConstraints.None;root.rb.drag=.08f;root.rb.angularDrag=2.4f;root.rb.maxAngularVelocity=4;root.rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;root.rb.interpolation=RigidbodyInterpolation.Interpolate;root.rb.ResetInertiaTensor();
            // Wheels have separate pivots; the carriage body is not spun.
            foreach(float x in new[]{-.9f,.9f})
            {
                var pivot=new GameObject("Rolling wheel").transform;
                pivot.SetParent(prefab.transform,false);
                pivot.localPosition=new Vector3(x,.36f,0);
                ModelAssets.MeshObject("Wheel tyre",pivot,Vector3.zero,
                    ModelAssets.Get("Detailed field wheel",b=>EquipmentGeometry.Wheel(b,Vector3.zero,.34f,.09f,false)));
            }
        }
        private void Start()
        {
            field=GetComponent<FieldWeapon>();
            vehicle=GetComponent<GroundVehicle>();
            body=vehicle.rb;
            vehicle.enabled=false;
            wheels=GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Rolling wheel").ToArray();
            runningGear=GetComponentsInChildren<Collider>(true).Where(c=>c.name=="Wheel ground contact"||c.name=="Trail skid").ToArray();
            parkedMaterial=runningGear.FirstOrDefault()?.sharedMaterial;
            if(rollingMaterial==null)
                rollingMaterial=new PhysicsMaterial("Moving field carriage"){staticFriction=.06f,dynamicFriction=.04f,
                    bounciness=0,frictionCombine=PhysicsMaterialCombine.Minimum,bounceCombine=PhysicsMaterialCombine.Minimum};
        }

        private void SetRolling(bool value)
        {
            if(rolling==value||runningGear==null)return;
            rolling=value;
            foreach(var contact in runningGear)if(contact!=null)
                contact.sharedMaterial=value?rollingMaterial:parkedMaterial;
        }
        internal bool Order(GlobalPosition point)
        {
            if(vehicle==null||!vehicle.IsServer||vehicle.disabled||vehicle.IsSlung()||Carried)return false;
            Vector3 p=point.ToLocalPosition();if(float.IsNaN(p.x)||float.IsInfinity(p.x)||float.IsNaN(p.z)||float.IsInfinity(p.z))return false;
            if(!SquadCommandUI.TryMapGround(point,out var ground))return false;
            destination=ground;ordered=true;if(route!=null)route.Cancelled=true;route=null;
            blocked=0;bestDistance=float.MaxValue;lastProgress=Time.time;SquadNet.Dirty=true;return true;
        }
        internal void Stop(){if(ordered)SquadNet.Dirty=true;ordered=false;speed=0;SetRolling(false);if(route!=null)route.Cancelled=true;route=null;}
        internal void Roll(float distance){if(wheels==null)wheels=GetComponentsInChildren<Transform>(true).Where(t=>t.name=="Rolling wheel").ToArray();foreach(var w in wheels)w.Rotate(Vector3.right,distance/.34f*Mathf.Rad2Deg,Space.Self);}
        private void FixedUpdate()
        {
            if(vehicle==null)return;vehicle.enabled=false;
            if(!vehicle.IsServer||body==null||body.isKinematic||vehicle.disabled)return;
            if(vehicle.IsSlung()||Carried){Stop();return;}
            var start=body.position;RaycastHit support;
            if(!Physics.Raycast(start+Vector3.up*.3f,Vector3.down,out support,1.2f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))return;
            float dt=Time.fixedDeltaTime;var delta=destination.ToLocalPosition()-start;delta.y=0;
            if(ordered)
            {
                float distance=delta.magnitude;
                if(distance<.65f)Stop();
                else if(distance<bestDistance-.15f){bestDistance=distance;lastProgress=Time.time;}
                else if(Time.time-lastProgress>12f)Stop();
            }
            var direction=delta.normalized;
            if(route!=null&&route.Done){while(routeIndex<route.Points.Count&&Vector3.Distance(start,route.Points[routeIndex].ToLocalPosition())<1)routeIndex++;if(routeIndex<route.Points.Count){direction=route.Points[routeIndex].ToLocalPosition()-start;direction.y=0;direction.Normalize();}else route=null;}
            float slope=Vector3.Angle(support.normal,Vector3.up);bool road=support.collider.name.IndexOf("road",StringComparison.OrdinalIgnoreCase)>=0||support.collider.name.IndexOf("pavement",StringComparison.OrdinalIgnoreCase)>=0;
            float maximum=(road?1.11f:.82f)*Mathf.Lerp(1,.35f,Mathf.Clamp01(slope/24));if(slope>25)maximum=0;
            bool free=true;if(ordered)foreach(var hit in Physics.SphereCastAll(support.point+Vector3.up*.90f,.62f,Vector3.ProjectOnPlane(direction,support.normal),1.5f,Physics.AllLayers,QueryTriggerInteraction.Ignore)){var owner=WalkSurface.Owner(hit.collider);if(hit.collider!=support.collider&&owner!=vehicle&&owner?.GetComponent<Squad>()==null&&hit.normal.y<.65f){free=false;break;}}
            if(ordered&&!free){blocked+=dt;if(blocked>2&&route==null){route=LocalPaths.Request(vehicle,start,destination.ToLocalPosition(),80,.05f);routeIndex=0;blocked=0;}}
            else blocked=0;
            float target=ordered&&free?maximum:0;
            speed=Mathf.MoveTowards(speed,target,(target<speed?.65f:.24f)*dt);
            var forward=Vector3.ProjectOnPlane(transform.forward,support.normal).normalized;
            var horizontal=Vector3.ProjectOnPlane(body.velocity,support.normal);
            bool pushing=ordered&&free&&speed>.01f;
            SetRolling(pushing);
            if(pushing)
            {
                float turn=Vector3.SignedAngle(forward,Vector3.ProjectOnPlane(direction,support.normal),support.normal);
                float yaw=Mathf.Clamp(turn,-36f*dt,36f*dt);
                body.MoveRotation(Quaternion.AngleAxis(yaw,support.normal)*body.rotation);
                float alignment=Mathf.Clamp01(1-Mathf.Abs(turn)/65);
                var requested=forward*(speed*alignment);
                // Drive effort has to overcome wheel contact friction even
                // from rest. Only the motion tangent to the ground is driven.
                var correction=(requested-horizontal)*9f;
                if(requested.sqrMagnitude>.002f)
                    correction+=forward*.4f-Vector3.ProjectOnPlane(Physics.gravity,support.normal);
                body.AddForce(Vector3.ClampMagnitude(correction,8f),ForceMode.Acceleration);
            }
            else body.AddForce(Vector3.ClampMagnitude(-horizontal*5f,3.5f),ForceMode.Acceleration);

            float roll=Vector3.Dot(horizontal,forward)*dt;
            if(Mathf.Abs(roll)>.0005f)Roll(roll);
        }
        [HarmonyPatch(typeof(GroundVehicle),"UnitCommand_ProcessSetDestination")]
        private static class Command{private static bool Prefix(GroundVehicle __instance,ref UnitCommand.Command __0){var motion=__instance.GetComponent<FieldMobility>();if(motion==null)return true;if(__0.FromPlayer)motion.Order(__0.position);return false;}}
        [HarmonyPatch(typeof(GroundVehicle),"AttachOrDetachSlingHook")]
        private static class Hook
        {
            private static void Postfix(GroundVehicle __instance,bool __1)
            {
                var movement=__instance.GetComponent<FieldMobility>();
                if(movement==null)return;
                movement.Stop();
                __instance.enabled=false;
                var rb=__instance.rb;
                if(rb==null)return;
                rb.drag=__1?.04f:.08f;
                rb.angularDrag=__1?1.2f:2.4f;
                rb.maxAngularVelocity=4;
            }
        }
    }
}
