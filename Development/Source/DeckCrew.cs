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
                __instance.GetComponent<DeckCrew>()||!__instance.GetComponentInChildren<Airbase>(true))return;
            __instance.gameObject.AddComponent<DeckCrew>();
        }
    }

    internal enum DeckJob { Director, Fuel, Ordnance, Watch }
    internal readonly struct DeckPost
    {
        internal readonly DeckJob Job;
        internal readonly Vector3 Local;
        internal readonly float Yaw;
        internal DeckPost(DeckJob job,float x,float y,float z,float yaw)
        { Job=job; Local=new Vector3(x,y,z); Yaw=yaw; }
        internal bool Cart=>Job==DeckJob.Fuel||Job==DeckJob.Ordnance;
        internal Vector3 Gear=>Local+Quaternion.Euler(0,Yaw,0)*Vector3.forward*.94f;
    }

    internal sealed class DeckCrew : MonoBehaviour
    {
        private Ship ship;
        private Transform group;
        private readonly List<DeckHand> hands=new List<DeckHand>();
        private float refresh,poseAt,stepAt;
        private static DeckPost Director(float x,float y,float z,float yaw)=>new DeckPost(DeckJob.Director,x,y,z,yaw);
        private static DeckPost Fuel(float x,float y,float z,float yaw)=>new DeckPost(DeckJob.Fuel,x,y,z,yaw);
        private static DeckPost Arms(float x,float y,float z,float yaw)=>new DeckPost(DeckJob.Ordnance,x,y,z,yaw);
        private static DeckPost Watch(float x,float y,float z,float yaw)=>new DeckPost(DeckJob.Watch,x,y,z,yaw);

        // Ship-local feet on the rendered decks and observation galleries.
        // Colliders alone miss the catwalks and often span elevators/railings.
        // Match the native hull mesh, never localised names or a ship's callsign.
        private static readonly DeckPost[] annex={
            Director(-3.1f,13.47f,-46,-112),Director(-3.1f,13.47f,27,-120),
            Fuel(-.9f,13.47f,-52,180),Arms(-.7f,13.47f,34,0),
            Arms(9.1f,13.46f,-84,180),Fuel(9.1f,13.46f,-94,0),
            Watch(-.1f,20.97f,-28,-90),Watch(-.1f,20.97f,-32,-115),
            Watch(10.3f,13.46f,-89,95),Watch(1,13.47f,88,20)};
        private static readonly DeckPost[] hyperion={
            Director(12.9f,10.01f,-39,-120),Director(14,10.01f,-47,-125),
            Fuel(25,10.01f,-33,0),Arms(25,10.01f,-39,180),
            Fuel(24,10.01f,12,0),Arms(27,10.01f,-92,180),
            Watch(14,15.85f,-13,-110),Watch(14,15.85f,-10,-75),
            Watch(20.5f,22.25f,-20,90),Watch(19,22.25f,-24,175)};
        private static readonly DeckPost[] cursor={
            Director(-6.9f,4.07f,27,120),Fuel(-7.3f,4.07f,31,0),Arms(-7.2f,4.07f,36,0),
            Watch(-11,6.85f,27,110),Watch(-13,7.5f,34,-10),Watch(-12,4.07f,17,-110)};
        private static readonly DeckPost[] dynamo={
            Director(7.5f,-.85f,-62,-152),Fuel(7.1f,-.85f,-58,180),Arms(-7.35f,-.85f,-59,180),
            Watch(-3,6.93f,-50,-145),Watch(3,6.93f,-50,145)};
        private static readonly DeckPost[] argus={
            Director(-5.1f,.75f,-38.5f,145),Fuel(-4.5f,.75f,-35.8f,180),Arms(4.5f,.75f,-36,180),
            Watch(5.9f,3.44f,-26,100),Watch(-5.9f,3.44f,-26,-95)};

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
                default:return Array.Empty<DeckPost>();
            }
        }

        // Verify against the actual prefab's markings as well as the authored
        // layout. A moved spawn or lengthened runway invalidates nearby posts.
        internal static bool Clear(Transform root,Airbase deck,DeckPost post)
        {
            bool ClearAt(Vector3 p,float radius)
            {
                if(deck.runways!=null)foreach(var strip in deck.runways)
                {
                    if(!strip.Start||!strip.End)continue;
                    var start=root.InverseTransformPoint(strip.Start.position);
                    var delta=root.InverseTransformPoint(strip.End.position)-start;
                    var at=start+delta*Mathf.Clamp01(Vector3.Dot(p-start,delta)/Mathf.Max(.01f,delta.sqrMagnitude));
                    var r=strip.GetWidth()*.5f+radius;
                    if((p-at).sqrMagnitude<r*r)return false;
                }
                if(deck.verticalLandingPoints!=null)foreach(var pad in deck.verticalLandingPoints)
                {
                    if(!pad.point)continue;
                    float r=pad.size*.5f+radius;
                    if((p-root.InverseTransformPoint(pad.point.position)).sqrMagnitude<r*r)return false;
                }
                return true;
            }
            if(!ClearAt(post.Local,.95f)||post.Cart&&!ClearAt(post.Gear,1.1f))return false;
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
                foreach(var pos in excluded)
                    if((pos-post.Local).sqrMagnitude<7*7||post.Cart&&(pos-post.Gear).sqrMagnitude<8*8)
                    {blocked=true;break;}
                if(!blocked)list.Add(new DeckHand(parent,post,list.Count));
            }
        }

        void OnEnable(){ship=GetComponent<Ship>();refresh=poseAt=0;}
        void OnDisable(){if(group)group.gameObject.SetActive(false);}
        void LateUpdate()
        {
            float now=Time.time;
            if(now>=refresh)
            {
                refresh=now+.24f;
                bool near=ship&&!ship.disabled&&GameManager.gameState!=GameState.Editor&&
                    InfantryViewCache.Visible(transform.position,1550f,325);
                var deck=near?ship.GetAirbase():null;
                if(!near||!deck||deck.disabled)
                {if(group&&group.gameObject.activeSelf)group.gameObject.SetActive(false);return;}
                if(!group)
                {
                    group=new GameObject("NO Infantry deck crew").transform;
                    group.SetParent(transform,false);
                    Populate(transform,deck,group,hands);
                    if(hands.Count==0){enabled=false;return;}
                }
                if(!group.gameObject.activeSelf)group.gameObject.SetActive(true);
                foreach(var hand in hands)hand.Scan(ship);
            }
            if(!group||!group.gameObject.activeSelf||now<poseAt)return;
            float dt=Mathf.Clamp(now-stepAt,0,.2f);stepAt=now;
            float sq=(InfantryViewCache.Position-transform.position).sqrMagnitude;
            poseAt=now+(sq<220*220?0:sq<600*600?.055f:.14f);
            foreach(var hand in hands)hand.Pose(now,dt);
        }
    }
}
