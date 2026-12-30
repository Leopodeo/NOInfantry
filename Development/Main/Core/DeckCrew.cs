using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Local presentation only. Nothing here participates in targeting, cargo,
    // damage, network spawning, ship collision or aircraft deck operations.
    [HarmonyPatch(typeof(Ship),"OnEnable")]
    internal static class DeckCrewAttach
    {
        static void Postfix(Ship __instance)
        {
            if(!__instance||GameManager.IsHeadless||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null||
                __instance.GetComponent<DeckCrew>()||DeckCrew.Profile(__instance.transform).Length==0)return;
            __instance.gameObject.AddComponent<DeckCrew>();
        }
    }

    internal enum DeckJob { Director, Fuel, Ordnance, Watch, Handler, Mechanic, Safety, Tractor, Rescue }
    internal readonly struct DeckPost
    {
        internal readonly DeckJob Job;
        internal readonly Vector3 Local,End;
        internal readonly float Yaw;
        internal DeckPost(DeckJob job,float x,float y,float z,float yaw)
        { Job=job; Local=End=new Vector3(x,y,z); Yaw=yaw; }
        internal DeckPost(DeckJob job,float x,float y,float z,float endX,float endZ,float yaw)
        { Job=job; Local=new Vector3(x,y,z); End=new Vector3(endX,y,endZ); Yaw=yaw; }
        internal bool Mobile=>Local!=End;
        internal bool Driving=>Job==DeckJob.Tractor;
        internal bool Cart=>Job==DeckJob.Fuel||Job==DeckJob.Ordnance;
        internal Vector3 Gear=>Local+Quaternion.Euler(0,Yaw,0)*Vector3.forward*.94f;
    }

    internal sealed class DeckCrew : MonoBehaviour
    {
        private Ship ship;
        private Transform group;
        private readonly List<DeckHand> hands=new List<DeckHand>();
        private float refresh,poseAt;
        private DeckTraffic traffic;
        private CrewOperations service;
        void Incoming(Missile m){if(m)service?.Alert(Time.time);}
        void OnEnable()
        {
            ship=GetComponent<Ship>();refresh=poseAt=0;
            if(ship)ship.onRegisterMissile+=Incoming;
        }
        void OnDisable()
        {
            if(ship)ship.onRegisterMissile-=Incoming;
            traffic?.Reset(Time.time);service?.Reset();if(group)group.gameObject.SetActive(false);
        }
        // Floor-level corridors sampled against the native hulls. No upper
        // superstructure, weapons, elevators or catwalk roofs are used.
        private static readonly DeckPost[] annex={
            new DeckPost(DeckJob.Tractor,3f,13.47f,-104f,3f,-73f,0f),
            new DeckPost(DeckJob.Director,-3f,13.47f,-47f,-92f),
            new DeckPost(DeckJob.Director,-3f,13.47f,27f,-105f),
            new DeckPost(DeckJob.Director,-3f,13.47f,76f,-95f),
            new DeckPost(DeckJob.Rescue,-3f,13.47f,-103f,-3f,-81f,0f),
            new DeckPost(DeckJob.Handler,-3f,13.47f,-76f,-3f,-52f,0f),
            new DeckPost(DeckJob.Mechanic,6f,13.47f,-97f,6f,-79f,0f),
            new DeckPost(DeckJob.Safety,-3f,13.47f,-40f,-3f,-20f,0f),
            new DeckPost(DeckJob.Handler,-3.5f,13.47f,31f,-3.5f,55f,0f),
            new DeckPost(DeckJob.Mechanic,-1.5f,13.47f,11f,-1.5f,23f,0f),
            new DeckPost(DeckJob.Rescue,-3.5f,13.47f,80f,-3.5f,93f,0f),
            new DeckPost(DeckJob.Safety,9f,13.47f,-55f,9f,-33f,0f),
            new DeckPost(DeckJob.Fuel,-1f,13.47f,-91f,-1f,-97f,0f),
            new DeckPost(DeckJob.Ordnance,-1f,13.47f,-87f,0f),
            new DeckPost(DeckJob.Fuel,-1f,13.47f,-66f,-1f,-72f,0f),
            new DeckPost(DeckJob.Ordnance,-1f,13.47f,-62f,3.5f,-62f,0f),
            new DeckPost(DeckJob.Fuel,-1f,13.47f,-44f,-1f,-50f,0f),
            new DeckPost(DeckJob.Ordnance,-1f,13.47f,-40f,0f),
            new DeckPost(DeckJob.Fuel,-1f,13.47f,27f,-1f,24.5f,0f),
            new DeckPost(DeckJob.Ordnance,-1f,13.47f,31f,0f),
            new DeckPost(DeckJob.Fuel,-1f,13.47f,48f,-1f,42f,0f),
            new DeckPost(DeckJob.Ordnance,-1f,13.47f,52f,0f),
            new DeckPost(DeckJob.Fuel,-1f,13.47f,88f,-1f,82f,0f),
            new DeckPost(DeckJob.Ordnance,-1f,13.47f,92f,5f,92f,0f),
            new DeckPost(DeckJob.Watch,10f,13.47f,-104f,65f),
            new DeckPost(DeckJob.Watch,10f,13.47f,-75f,65f),
            new DeckPost(DeckJob.Watch,4f,13.47f,-37f,65f),
            new DeckPost(DeckJob.Watch,4f,13.47f,90f,65f),
            // Tower galleries, measured in native ship coordinates. Keep
            // watch on this level instead of walking towards aircraft below.
            new DeckPost(DeckJob.Watch,1.75f,15.98f,47.5f,-79f),
            new DeckPost(DeckJob.Watch,2.75f,15.98f,52.25f,-25f)};
        private static readonly DeckPost[] shard={
            new DeckPost(DeckJob.Director,-4f,-1.95f,-24f,149f),
            new DeckPost(DeckJob.Rescue,-4f,-1.95f,-22f,4f,-22f,0f),
            new DeckPost(DeckJob.Handler,-4f,-1.95f,-20f,1f,-20f,0f),
            new DeckPost(DeckJob.Watch,4f,-1.95f,-24f,180f),
            new DeckPost(DeckJob.Safety,3f,-1.95f,-20f,5f,-20f,0f),
            new DeckPost(DeckJob.Watch,0f,-1.95f,-24f,180f)};
        private static readonly DeckPost[] dynamo={
            new DeckPost(DeckJob.Director,7f,-0.85f,-64f,190f),
            new DeckPost(DeckJob.Rescue,-7f,-0.85f,-65f,4f,-65f,0f),
            new DeckPost(DeckJob.Safety,-5f,-0.85f,-82f,5f,-82f,0f),
            new DeckPost(DeckJob.Mechanic,-7f,-0.85f,-61f,6f,-61f,0f),
            new DeckPost(DeckJob.Handler,-5f,-0.85f,-57f,5f,-57f,0f),
            new DeckPost(DeckJob.Fuel,-7f,-0.85f,-59f,-7f,-56.5f,90f),
            new DeckPost(DeckJob.Ordnance,7f,-0.85f,-59f,7f,-56.5f,-90f),
            new DeckPost(DeckJob.Watch,7f,-0.85f,-84f,180f),
            new DeckPost(DeckJob.Watch,-7f,-0.85f,-84f,180f),
            new DeckPost(DeckJob.Watch,8f,-0.85f,-62f,180f),
            new DeckPost(DeckJob.Watch,-8f,-0.85f,-63f,180f)};
        private static readonly DeckPost[] hyperion={
            new DeckPost(DeckJob.Tractor,16f,10f,-106f,16f,-79f,0f),
            new DeckPost(DeckJob.Director,12.5f,10f,-39f,-112f),
            new DeckPost(DeckJob.Director,12f,10f,-49f,-110f),
            new DeckPost(DeckJob.Director,21f,10f,43f,0f),
            new DeckPost(DeckJob.Rescue,12.5f,10f,-105f,12.5f,-81f,0f),
            new DeckPost(DeckJob.Handler,12.5f,10f,-64f,12.5f,-52f,0f),
            new DeckPost(DeckJob.Mechanic,19.5f,10f,-105f,19.5f,-80f,0f),
            new DeckPost(DeckJob.Safety,14.5f,10f,-61f,14.5f,-43f,0f),
            new DeckPost(DeckJob.Handler,12.5f,10f,-34f,12.5f,-5f,0f),
            new DeckPost(DeckJob.Rescue,12.5f,10f,-2f,12.5f,18f,0f),
            new DeckPost(DeckJob.Mechanic,21f,10f,16f,21f,36f,0f),
            new DeckPost(DeckJob.Safety,13f,10f,22f,13f,39f,0f),
            new DeckPost(DeckJob.Fuel,23f,10f,-105f,23f,-110.5f,0f),
            new DeckPost(DeckJob.Ordnance,23f,10f,-101f,25.5f,-101f,0f),
            new DeckPost(DeckJob.Fuel,23f,10f,-85f,23f,-91f,0f),
            new DeckPost(DeckJob.Ordnance,23f,10f,-81f,21f,-81f,0f),
            new DeckPost(DeckJob.Fuel,17f,10f,-53f,17f,-59f,0f),
            new DeckPost(DeckJob.Ordnance,17f,10f,-49f,23f,-49f,0f),
            new DeckPost(DeckJob.Fuel,20f,10f,-47f,24f,-47f,0f),
            new DeckPost(DeckJob.Ordnance,20f,10f,-43f,16f,-43f,0f),
            new DeckPost(DeckJob.Fuel,16f,10f,19f,16f,14.5f,0f),
            new DeckPost(DeckJob.Ordnance,16f,10f,23f,19.5f,23f,0f),
            new DeckPost(DeckJob.Fuel,16f,10f,36f,16f,30f,0f),
            new DeckPost(DeckJob.Ordnance,16f,10f,40f,22f,40f,0f),
            new DeckPost(DeckJob.Watch,23f,10f,-93f,90f),
            new DeckPost(DeckJob.Watch,20f,10f,-55f,90f),
            new DeckPost(DeckJob.Watch,23f,10f,33f,90f),
            new DeckPost(DeckJob.Watch,19f,10f,29f,90f),
            new DeckPost(DeckJob.Watch,14f,15.85f,-12.75f,-105f),
            new DeckPost(DeckJob.Watch,14f,15.85f,-10.25f,-74f)};
        private static readonly DeckPost[] argus={
            new DeckPost(DeckJob.Director,-4f,0.75f,-38f,150f),
            new DeckPost(DeckJob.Rescue,-2f,0.75f,-37.5f,3f,-37.5f,0f),
            new DeckPost(DeckJob.Handler,-3f,0.75f,-34.5f,3f,-34.5f,0f),
            new DeckPost(DeckJob.Fuel,-4f,0.75f,-36f,90f),
            new DeckPost(DeckJob.Ordnance,4f,0.75f,-36f,-90f),
            new DeckPost(DeckJob.Watch,-2f,0.75f,-33f,180f),
            new DeckPost(DeckJob.Watch,2f,0.75f,-33f,180f),
            new DeckPost(DeckJob.Safety,-1f,0.75f,-36f,1f,-36f,0f),
            new DeckPost(DeckJob.Watch,-5.25f,5.07f,15.25f,-85f),
            new DeckPost(DeckJob.Watch,5.25f,5.07f,15.75f,84f)};
        private static readonly DeckPost[] surf={
            new DeckPost(DeckJob.Watch,-2.5f,-.45f,-11.75f,-114f),
            new DeckPost(DeckJob.Watch,2.5f,-.45f,-11.25f,119f)};
        private static readonly DeckPost[] cursor={
            new DeckPost(DeckJob.Director,-9f,4.07f,24f,125f),
            new DeckPost(DeckJob.Director,-5.5f,4.07f,-27.1f,62f),
            new DeckPost(DeckJob.Rescue,-9f,4.07f,12.5f,-9f,21f,0f),
            new DeckPost(DeckJob.Handler,-11.5f,4.07f,11f,-11.5f,18f,0f),
            // The port strip belongs to the hull, not the moving lift.
            // Keep the wider service gear on the apron just ahead of it.
            new DeckPost(DeckJob.Mechanic,-13f,4.07f,-41f,-13f,-39f,85f),
            new DeckPost(DeckJob.Safety,-13f,4.07f,-31f,-13f,-28.5f,87f),
            new DeckPost(DeckJob.Fuel,-11.9f,4.07f,-25.5f,-11.9f,-24.5f,180f),
            new DeckPost(DeckJob.Ordnance,-9.35f,4.07f,-26.15f,-9.35f,-25.45f,180f),
            new DeckPost(DeckJob.Watch,-8f,4.07f,28f,115f),
            new DeckPost(DeckJob.Watch,-7f,4.07f,15f,-90f),
            new DeckPost(DeckJob.Watch,-13f,4.07f,-32.75f,-90f),
            new DeckPost(DeckJob.Watch,-10.5f,4.07f,21.5f,-90f)};

        internal static DeckPost[] Profile(Transform root)
        {
            var hull=root.GetComponent<MeshFilter>();
            string key=hull&&hull.sharedMesh?hull.sharedMesh.name:"";
            switch(key)
            {
                case "AssaultCarrier1_hull_R":return annex;
                case "fleetCarrier1_hull":return hyperion;
                case "smallCarrier1_hull":return cursor;
                case "destroyer1_hull":return dynamo;
                case "frigate1_hull":return argus;
                case "corvette1_bridge":return shard;
                case "patrolBoat1_main":return surf;
                default:return Array.Empty<DeckPost>();
            }
        }

        // Verify against the actual prefab's markings as well as the authored
        // layout. A moved spawn or lengthened runway invalidates nearby posts.
        internal static bool Clear(Transform root,Airbase deck,DeckPost post)
        {
            bool stern=Profile(root)==shard;
            if(!deck&&!stern&&Profile(root)!=surf)return false;
            bool ClearAt(Vector3 p,float radius)
            {
                if(stern&&(p-new Vector3(0,-1.95f,-32f)).sqrMagnitude<(6.8f+radius)*(6.8f+radius))return false;
                if(!deck)return true;
                if(deck.runways!=null)foreach(var strip in deck.runways)
                {
                    if(strip==null||!strip.Start||!strip.End)continue;
                    var start=root.InverseTransformPoint(strip.Start.position);
                    var delta=root.InverseTransformPoint(strip.End.position)-start;
                    var at=start+delta*Mathf.Clamp01(Vector3.Dot(p-start,delta)/Mathf.Max(.01f,delta.sqrMagnitude));
                    var r=strip.GetWidth()*.5f+radius;
                    if((p-at).sqrMagnitude<r*r)return false;
                }
                if(deck.verticalLandingPoints!=null)foreach(var pad in deck.verticalLandingPoints)
                {
                    if(pad==null||!pad.point)continue;
                    float r=pad.size*.5f+radius;
                    if((p-root.InverseTransformPoint(pad.point.position)).sqrMagnitude<r*r)return false;
                }
                return true;
            }
            if(post.Cart&&!ClearAt(post.Gear,1.1f))return false;
            var from=post.Local;
            var to=post.End;
            if(post.Driving){var forward=(to-from).normalized;from-=forward*3.1f;to+=forward*1.35f;}
            int segments=Mathf.CeilToInt((to-from).magnitude);
            for(int i=0;i<=segments;i++)
                if(!ClearAt(Vector3.Lerp(from,to,i/(float)Math.Max(1,segments)),post.Driving?1.4f:.95f))return false;
            return true;
        }

        internal static void Populate(Transform root,Airbase deck,Transform parent,List<DeckHand> list)
        {
            var layout=Profile(root);
            if(layout.Length==0)return;
            var excluded=new List<Vector3>();
            foreach(var t in root.GetComponentsInChildren<Transform>(true))
                if(t.name.IndexOf("spawnTransform",StringComparison.OrdinalIgnoreCase)>=0||
                    t.name.IndexOf("servicePoint",StringComparison.OrdinalIgnoreCase)>=0)
                    excluded.Add(root.InverseTransformPoint(t.position));
            foreach(var post in layout)
            {
                if(!Clear(root,deck,post))continue;
                bool blocked=false;
                var span=post.End-post.Local;
                var radius=post.Driving?10.5f:7f;
                foreach(var pos in excluded)
                {
                    var nearest=post.Local+span*Mathf.Clamp01(Vector3.Dot(pos-post.Local,span)/Mathf.Max(.001f,span.sqrMagnitude));
                    if((pos-nearest).sqrMagnitude<radius*radius||post.Cart&&(pos-post.Gear).sqrMagnitude<8*8)
                    {blocked=true;break;}
                }
                if(!blocked)list.Add(new DeckHand(parent,post,list.Count));
            }
        }

        void LateUpdate()
        {
            float now=Time.time;
            if(now>=refresh)
            {
                refresh=now+.24f;
                bool near=ship&&!ship.disabled&&GameManager.gameState!=GameState.Editor&&
                    (InfantryViewCache.Near(transform.position,180f)||InfantryViewCache.Visible(transform.position,1550f,325));
                var deck=near?ship.GetAirbase():null;
                if(!near||(!deck&&Profile(transform)!=shard&&Profile(transform)!=surf)||(deck&&deck.disabled))
                {if(group&&group.gameObject.activeSelf){traffic?.Reset(now);service?.Reset();group.gameObject.SetActive(false);}return;}
                if(!group)
                {
                    group=new GameObject("NO Infantry deck crew").transform;
                    group.SetParent(transform,false);
                    Populate(transform,deck,group,hands);
                    if(Profile(transform)!=surf)traffic=new DeckTraffic(ship,deck,hands);
                    service=new CrewOperations(transform,hands,ship,deck);
                    if(hands.Count==0){enabled=false;return;}
                }
                if(!group.gameObject.activeSelf)group.gameObject.SetActive(true);
                service.Update(now);
                traffic?.Update(now,service.Danger(now));
            }
            if(!group||!group.gameObject.activeSelf||now<poseAt)return;
            float sq=(InfantryViewCache.Position-transform.position).sqrMagnitude;
            poseAt=now+(sq<220*220?0:sq<600*600?.055f:.14f);
            foreach(var hand in hands)hand.Pose(now);
        }
    }
}

