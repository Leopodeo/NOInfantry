using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Safety-gated low-hover rope insertion for both supported airframes.
    // Both airframes use measured native side-door geometry. Constrained
    // physical cables follow door-frame fairleads and retain ground slack.
    internal static class FastRope
    {
        private sealed class SurfaceCache
        {
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal float Until;
            internal bool Valid;internal int Mask;
            internal string Error;
        }
        private static readonly Dictionary<uint,SurfaceCache> surfaceChecks=new Dictionary<uint,SurfaceCache>();
        internal static void Reset(){surfaceChecks.Clear();PhysicalRopes.Reset();}
        private static uint warnedCarrier;private static string lastWarning;private static float nextWarning;
        internal static void Warn(Aircraft a)
        {
            if(a==null||!PhysicalRopes.Occupied(a)||Time.unscaledTime<nextWarning)return;nextWarning=Time.unscaledTime+.5f;
            string error;bool safe=Validate(a,out error);float speed=a.rb==null?0:new Vector2(a.rb.velocity.x,a.rb.velocity.z).magnitude,tilt=Vector3.Angle(a.transform.up,Vector3.up);
            string message=!safe?"Rope descent paused. "+error:speed>TransportPolicy.FastRopeHoverSpeed*.75f||tilt>TransportPolicy.FastRopeMaxTilt*.75f?"Hold a steadier hover for the ropes.":"";
            if(warnedCarrier!=a.persistentID.Id){warnedCarrier=a.persistentID.Id;lastWarning=null;}
            if(message==lastWarning)return;
            if(message.Length>0)TransportUI.NoticeFor(a,message);else if(!string.IsNullOrEmpty(lastWarning))TransportUI.NoticeFor(a,"Hover steady. Troops can resume descent.");lastWarning=message;
        }
        internal struct Lane
        {
            internal Vector3 Top,Foot,Inside;
            internal int Side;
        }
        private static Transform FindDoor(Aircraft aircraft,string name)
        {
            foreach(var part in aircraft.GetAllParts())
            {
                if(part==null)continue;
                foreach(var node in part.GetComponentsInChildren<Transform>(true))
                    if(node.name==name)return node;
            }
            foreach(var node in aircraft.GetComponentsInChildren<Transform>(true))
                if(node.name==name)return node;
            return null;
        }
        internal static int[] Portals(Aircraft a){var rig=PhysicalRopes.Current(a);return rig!=null?rig.Portals:DoorRouting.Options(a,DoorOperation.Rope);}
        internal static bool DoorsReady(Aircraft a){bool ready=true;foreach(int portal in Portals(a)){DoorRouting.Open(a,portal);ready&=DoorRouting.Ready(a,portal);}return ready;}
        internal static bool TryLane(Aircraft aircraft,int side,out Lane lane,out string error)
        {
            lane=default(Lane);error="";
            if(aircraft==null||aircraft.disabled){error="Aircraft unavailable.";return false;}
            Vector3 top,inside;
            Vector3 portal;
            if(!DoorRouting.Frame(aircraft,side,out portal)){error="Selected aircraft doorway unavailable.";return false;}
            if(side==0){inside=portal+aircraft.transform.forward*.35f;top=portal-aircraft.transform.forward*4f-aircraft.transform.up*.75f;}
            else {var local=aircraft.transform.InverseTransformPoint(portal);float innerX=local.x-side*.45f;local.x+=side*Mathf.Max(Transport.IsIbis(aircraft.definition)?1.05f:.75f,TransportPolicy.FastRopeDoorOffset);top=aircraft.transform.TransformPoint(local);inside=aircraft.transform.TransformPoint(new Vector3(innerX,local.y,local.z));}
            var hits=Physics.RaycastAll(top+Vector3.up*.12f,Vector3.down,PhysicalRopes.Length,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits)
            {
                if(hit.collider==null||WalkSurface.Ignore(hit.collider,null,aircraft))continue;
                if(WalkSurface.Owner(hit.collider) is Aircraft||WalkSurface.Owner(hit.collider) is GroundVehicle)continue;
                if(hit.point.y<Datum.LocalSeaY-.05f||hit.normal.y<Mathf.Cos(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad))continue;
                var foot=hit.point+Vector3.up*.05f;
                if(!WalkSurface.Free(foot,null,aircraft))continue;
                float height=top.y-foot.y;
                if(height<TransportPolicy.FastRopeMinHeight||height>TransportPolicy.FastRopeMaxHeight||height+1.55f>PhysicalRopes.Length)continue;
                // A clear straight cable corridor is mandatory. Aircraft is
                // intentionally excluded, but external terrain/units are not.
                var corridor=Physics.SphereCastAll(top+Vector3.down*.25f,.26f,Vector3.down,Mathf.Max(0,height-.8f),WalkSurface.Mask,QueryTriggerInteraction.Ignore);
                if(corridor.Any(h=>h.collider!=null&&!WalkSurface.Ignore(h.collider,null,aircraft)&&h.distance<height-1.3f))continue;
                lane=new Lane{Top=top,Foot=foot,Inside=inside,Side=side};return true;
            }
            error="No clear, walkable landing patch beneath the "+(side==0?"rear ramp":side<0?"left":"right")+" rope attachment.";
            return false;
        }
        // Wait for each rope to fall under gravity to the measured ground, then settle.
        internal static float DeploymentSeconds(Aircraft aircraft)
        {
            float height=0;string error;foreach(int portal in Portals(aircraft)){Lane lane;if(!TryLane(aircraft,portal,out lane,out error))return 3f;height=Mathf.Max(height,lane.Top.y-lane.Foot.y);}
            return Mathf.Clamp(Mathf.Sqrt(2f*Mathf.Max(0,height)/9.81f)+.4f,1.2f,3f);
        }
        internal static bool Validate(Aircraft aircraft,out string error)
        {
            error="";
            if(!TransportPolicy.FastRopeEnabled){error="Fast roping is disabled.";return false;}
            if(aircraft==null||!Transport.Supported(aircraft.definition)||KarTransport.Is(aircraft.definition)||(DoorRouting.RearRampOnly(aircraft.definition)||PrimroseCompatibility.Is(aircraft.definition))||aircraft.disabled||aircraft.rb==null)
            {error="Fast rope requires a compatible helicopter or VTOL transport.";return false;}
            if(Transport.OverWater(aircraft)){error="Move over land to lower the ropes.";return false;}
            if(new Vector2(aircraft.rb.velocity.x,aircraft.rb.velocity.z).magnitude>TransportPolicy.FastRopeHoverSpeed)
            {error="Keep drift below "+TransportPolicy.FastRopeHoverSpeed.ToString("F1")+" m/s for the ropes.";return false;}
            var upright=Vector3.Dot(aircraft.transform.up,Vector3.up);
            if(upright<Mathf.Cos(TransportPolicy.FastRopeMaxTilt*Mathf.Deg2Rad))
            {error="Level the aircraft for the ropes.";return false;}
            if(Stabo.Attached(aircraft)!=null){error="Set down the STABO team before starting a fast-rope deployment.";return false;}
            if(aircraft.IsLanded()){error="Lift into a low hover to lower the ropes.";return false;}
            // Keep the critical hover, tilt, and landing checks live above.
            // The expensive ground raycasts can be reused for a brief period
            // only while the airframe has barely moved. Multiple squads use
            // this same result instead of performing duplicate queries.
            SurfaceCache cache;
            var exits=Portals(aircraft);
            if(exits.Length==0){error="No unblocked door is available for fast rope.";return false;}
            int mask=0;foreach(int p in exits)mask|=DoorRouting.Bit(p);
            if(surfaceChecks.TryGetValue(aircraft.persistentID.Id,out cache)&&cache.Mask==mask&&
               Time.time<cache.Until&&
               Vector3.Distance(cache.Position,aircraft.transform.position)<.15f&&
               Quaternion.Angle(cache.Rotation,aircraft.transform.rotation)<1.5f)
            {error=cache.Error;return cache.Valid;}
            string reason="";bool valid=true;var feet=new List<Vector3>();
            foreach(int portal in exits){Lane lane;if(!TryLane(aircraft,portal,out lane,out reason)){valid=false;break;}if(feet.Any(p=>Vector3.Distance(p,lane.Foot)<1.4f)){valid=false;reason="Rope landing zones overlap.";break;}feet.Add(lane.Foot);}
            error=valid?"":reason;
            surfaceChecks[aircraft.persistentID.Id]=new SurfaceCache{
                Position=aircraft.transform.position,Rotation=aircraft.transform.rotation,
                Until=Time.time+.18f,Valid=valid,Error=error,Mask=mask};
            return valid;
        }
    }
}
