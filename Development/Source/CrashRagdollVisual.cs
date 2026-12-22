using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Render-only ragdolls are made from cloned passenger skins, with a flat
    // set of actual Unity physics handles and articulated joints. No native
    // UnitPart, aircraft rigidbody, network state or casualty is altered.
    internal sealed class CrashRagdollVisual : MonoBehaviour
    {
        private struct Segment
        {
            internal Transform Bone;
            internal Rigidbody Body;
            internal Collider Shape;
        }
        private readonly List<Segment> segments=new List<Segment>();
        private GameObject skin;
        private Transform source;
        private Rigidbody guide;
        private ConfigurableJoint tether;
        private Vector3 guideLocalOffset;
        private float started,expires;
        private bool free,initialized;
        internal Rigidbody Pelvis=>segments.Count==0?null:segments[0].Body;
        internal int ArticulatedBodies=>segments.Count;
        internal bool Attached=>guide!=null;
        internal static bool Available=>MissionManager.IsRunning&&GameManager.gameState!=GameState.Editor&&SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null;

        // Only called by the native aircraft DisableUnit transition, never a
        // damage or severe-damage inspection. On host and remote clients it
        // uses the current locally rendered cargo and squad manifests.
        internal static void AircraftDestroyed(Aircraft a,bool remoteTransition=false)
        {
            if(!Available||a==null||a.disabled&&!remoteTransition||a.definition==null||!Transport.Supported(a.definition))return;
            foreach(var cargo in Transport.Fresh(a))
            {
                if(cargo==null)continue;
                try{cargo.GetComponent<CabinPassengers>()?.CrashVisuals(a);}
                catch(Exception ex){Plugin.Log.LogWarning("Infantry crash cargo visual skipped: "+ex.Message);}
            }
            uint id=a.persistentID.Id;
            foreach(var squad in Squad.Live.ToArray())
            {
                if(squad==null||!squad.Initialized||squad.Vehicle==null||squad.Vehicle.disabled||squad.CarrierId!=id)continue;
                for(int i=0;i<squad.Members.Length;i++)
                {
                    var m=squad.Members[i];
                    bool aboard=squad.Mode==SquadMode.Carried||
                        squad.Mode==SquadMode.Deploying&&squad.Deployment!=null&&!squad.Deployment.Outside(i)||
                        squad.Mode==SquadMode.Paradropping&&squad.Flight!=null&&squad.Flight.Members[i].Phase==FlightPhase.Waiting||
                        squad.Mode==SquadMode.Boarding&&squad.Boarding!=null&&squad.Boarding.Phases[i]>=2&&squad.Boarding.Phases[i]<=5;
                    if(!aboard||m.Model.Dead||m.Part==null||m.Part.hitPoints<=0||FieldOperators.Detached(m))continue;
                    try{m.Part.GetComponent<SoldierAppearance>()?.BeginCrashRagdoll(a,squad.SeatOffset+i);}
                    catch(Exception ex){Plugin.Log.LogWarning("Infantry crash member visual skipped: "+ex.Message);}
                }
            }
        }

        internal static CrashRagdollVisual Spawn(GameObject original,Aircraft carrier,Transform track,int seat)
        {
            if(!Available||original==null||carrier==null)return null;
            var holder=new GameObject("NO Infantry crash ragdoll "+seat);
            try
            {
                holder.transform.position=original.transform.position;
                var clone=UnityEngine.Object.Instantiate(original,holder.transform,true);
                clone.name="Articulated passenger skin";clone.SetActive(true);
                foreach(var clip in clone.GetComponentsInChildren<Animation>(true)){clip.Stop();clip.enabled=false;}
                foreach(var animator in clone.GetComponentsInChildren<Animator>(true))animator.enabled=false;
                foreach(var behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true))if(behaviour!=null)behaviour.enabled=false;
                // The prefab may include optional render-only bike or weapon
                // visuals, but no clone collider/body is allowed to be active.
                foreach(var collider in clone.GetComponentsInChildren<Collider>(true))collider.enabled=false;
                foreach(var body in clone.GetComponentsInChildren<Rigidbody>(true)){body.detectCollisions=false;body.isKinematic=true;}
                foreach(var lod in clone.GetComponentsInChildren<LODGroup>(true))lod.enabled=false;
                var skins=clone.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                // Ibis fitted body uses a separate main skin; the first
                // authored skin is otherwise the actual body. Preserve any
                // disabled equipment/launcher renderer when the native fitted
                // body is present, but force the main body and head to render.
                var main=Array.Find(skins,r=>r.name=="Ibis animated native body")??skins.FirstOrDefault();
                foreach(var renderer in skins)
                {
                    renderer.updateWhenOffscreen=true;
                    if(renderer==main)
                    {
                        renderer.gameObject.SetActive(true);renderer.enabled=true;renderer.forceRenderingOff=false;
                    }
                }
                foreach(var renderer in clone.GetComponentsInChildren<MeshRenderer>(true))
                    if(renderer.name=="Ibis soldier head"){renderer.enabled=true;renderer.forceRenderingOff=false;}
                var rag=holder.AddComponent<CrashRagdollVisual>();
                rag.skin=clone;
                if(!rag.Build(carrier,track,seat)){UnityEngine.Object.Destroy(holder);return null;}
                return rag;
            }
            catch(Exception){UnityEngine.Object.Destroy(holder);throw;}
        }

        private Transform Find(Transform[] bones,params string[] names)
        {
            foreach(var name in names){var b=Array.Find(bones,t=>t!=null&&t.name==name);if(b!=null)return b;}
            return null;
        }

        private bool Build(Aircraft carrier,Transform track,int seat)
        {
            var bones=skin.GetComponentsInChildren<Transform>(true);
            Transform pelvis=Find(bones,"Pelvis","Hips"),spine=Find(bones,"Spine","Chest"),head=Find(bones,"Head");
            if(pelvis==null||spine==null||head==null)return false;
            // Shift the whole visual out of its seat first, put its inherited
            // momentum on every independent limb handle. This does not move
            // the passenger's gameplay part or the carrier.
            Vector3 outward=Vector3.ProjectOnPlane(skin.transform.position-carrier.transform.position,Vector3.up);
            if(outward.sqrMagnitude<.02f)outward=carrier.transform.right*(seat%2==0?-1f:1f);
            outward.Normalize();
            Vector3 initial=track==null?outward*.55f+Vector3.up*.12f:Vector3.zero;
            skin.transform.position+=initial;
            Vector3 air=carrier.rb==null?Vector3.zero:carrier.rb.velocity;
            float variant=Mathf.Sin(seat*1.713f+carrier.persistentID.Id*.013f);
            Vector3 velocity=air+outward*(5f+variant*1.7f)+Vector3.up*(3f+variant);
            Vector3 spin=new Vector3(3.5f+variant*1.2f,variant*4f,(seat%2==0?-1f:1f)*3.2f);
            int torso=Add(pelvis,spine,.16f,8f,-1,velocity,spin);
            int chest=Add(spine,head,.18f,9f,torso,velocity,spin);
            Add(head,null,.12f,2f,chest,velocity,spin);
            foreach(string side in new[]{"L","R"})
            {
                Transform arm=Find(bones,"Arm_"+side,"UpperArm_"+side),forearm=Find(bones,"Forearm_"+side,"LowerArm_"+side);
                Transform hand=Find(bones,"Hand_"+side,"Palm_"+side);
                if(arm!=null&&forearm!=null)
                {
                    int upper=Add(arm,forearm,.075f,2f,chest,velocity,spin);
                    Add(forearm,hand,.063f,1.3f,upper,velocity,spin);
                }
                Transform thigh=Find(bones,"Thigh_"+side,"UpperLeg_"+side),shin=Find(bones,"Shin_"+side,"LowerLeg_"+side);
                Transform foot=Find(bones,"Foot_"+side);
                if(thigh!=null&&shin!=null)
                {
                    int upper=Add(thigh,shin,.10f,4f,torso,velocity,spin);
                    Add(shin,foot,.081f,2.5f,upper,velocity,spin);
                }
            }
            // The authored rig has both arm and leg chains. A partial rig must
            // not silently claim to be an articulated ragdoll.
            if(segments.Count<9)return false;
            for(int i=0;i<segments.Count;i++)for(int j=0;j<i;j++)
                Physics.IgnoreCollision(segments[i].Shape,segments[j].Shape,true);
            if(track!=null)
            {
                // A separate kinematic guide only follows the EXISTING passenger
                // position. Its joint cannot exert forces on the true aircraft
                // or native ejected handle, which aren't connected here.
                source=track;
                guideLocalOffset=track.InverseTransformPoint(Pelvis.position);
                var anchor=new GameObject("Crash visual guide");
                anchor.transform.SetParent(transform,false);
                anchor.transform.position=Pelvis.position;
                guide=anchor.AddComponent<Rigidbody>();guide.isKinematic=true;guide.useGravity=false;guide.detectCollisions=false;
                tether=Pelvis.gameObject.AddComponent<ConfigurableJoint>();tether.connectedBody=guide;
                tether.autoConfigureConnectedAnchor=false;tether.anchor=Vector3.zero;tether.connectedAnchor=Vector3.zero;
                tether.xMotion=tether.yMotion=tether.zMotion=ConfigurableJointMotion.Locked;
                tether.angularXMotion=tether.angularYMotion=tether.angularZMotion=ConfigurableJointMotion.Free;
                tether.enableCollision=false;
            }
            else free=true;
            started=Time.time;expires=Time.time+Lifetime();
            initialized=true;
            return true;
        }

        private static float Lifetime()
        {
            return Plugin.LeaveBodies!=null&&Plugin.LeaveBodies.Value&&Plugin.CorpseSeconds!=null
                ?Mathf.Max(6f,Plugin.CorpseSeconds.Value):6f;
        }

        private int Add(Transform bone,Transform child,float radius,float mass,int parent,Vector3 velocity,Vector3 spin)
        {
            var handle=new GameObject("Crash limb "+bone.name);
            handle.transform.SetParent(transform,false);
            handle.transform.SetPositionAndRotation(bone.position,bone.rotation);
            var shapeGo=new GameObject("Crash display collider");shapeGo.transform.SetParent(handle.transform,false);
            Vector3 end=child==null?Vector3.up*radius*1.2f:handle.transform.InverseTransformPoint(child.position);
            float length=Mathf.Clamp(end.magnitude,radius*.8f,.75f);
            if(end.sqrMagnitude>.0001f)shapeGo.transform.localRotation=Quaternion.FromToRotation(Vector3.up,end.normalized);
            shapeGo.transform.localPosition=end.sqrMagnitude>.0001f?end.normalized*length*.5f:Vector3.zero;
            var shape=shapeGo.AddComponent<CapsuleCollider>();
            shape.radius=radius;shape.height=Mathf.Max(radius*2f,length+radius);
            // Ragdoll display bodies touch only static scenery/terrain.
            // No physical coupling to living units, aircraft, weapons, or ships.
            shape.includeLayers=PhysicsLayers.StaticsMask;
            shape.excludeLayers=~(int)PhysicsLayers.StaticsMask;
            shape.layerOverridePriority=100;
            var rb=handle.AddComponent<Rigidbody>();rb.mass=mass;rb.useGravity=true;
            rb.drag=.12f;rb.angularDrag=.24f;rb.interpolation=RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode=CollisionDetectionMode.Discrete;
            rb.maxAngularVelocity=12f;rb.sleepThreshold=.025f;
            rb.velocity=velocity;rb.angularVelocity=spin;
            if(parent>=0)
            {
                var joint=handle.AddComponent<CharacterJoint>();joint.connectedBody=segments[parent].Body;
                joint.autoConfigureConnectedAnchor=false;joint.anchor=Vector3.zero;
                joint.connectedAnchor=joint.connectedBody.transform.InverseTransformPoint(handle.transform.position);
                joint.axis=Vector3.right;joint.swingAxis=Vector3.forward;
                var limit=new SoftJointLimit();limit.limit=-35f;joint.lowTwistLimit=limit;
                limit.limit=35f;joint.highTwistLimit=limit;limit.limit=65f;joint.swing1Limit=limit;joint.swing2Limit=limit;
                joint.enableCollision=false;joint.enablePreprocessing=false;
            }
            int index=segments.Count;
            segments.Add(new Segment{Bone=bone,Body=rb,Shape=shape});
            return index;
        }

        internal void Detach(bool retain=true)
        {
            if(free)return;free=true;source=null;
            if(tether!=null){Destroy(tether);tether=null;}
            if(guide!=null){Destroy(guide.gameObject);guide=null;}
            expires=Time.time+(retain?Lifetime():6f);
        }

        private void FixedUpdate()
        {
            if(!initialized)return;
            if(source==null&&!free)Detach();
            if(guide!=null&&source!=null)guide.MovePosition(source.TransformPoint(guideLocalOffset));
        }

        private void LateUpdate()
        {
            if(!initialized)return;
            if(!MissionManager.IsRunning||free&&Time.time>=expires){Destroy(gameObject);return;}
            if(free&&Pelvis!=null&&Pelvis.position.y<Datum.LocalSeaY-15f){Destroy(gameObject);return;}
            // Root/limb handles are siblings, so no nested rigidbody transform
            // hierarchy imposes extra rotation: apply world poses root-first.
            foreach(var s in segments)if(s.Bone!=null&&s.Body!=null)s.Bone.SetPositionAndRotation(s.Body.transform.position,s.Body.transform.rotation);
            if(!free&&Time.time-started>50f)Detach();
        }
    }
}
