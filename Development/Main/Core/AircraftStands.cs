using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // A placed aircraft in the editor does not need a Hangar or even an
    // Airbase. Observe its initial parked location once, never landing or taxi.
    [HarmonyPatch(typeof(Aircraft),"SpawnedInPosition")]
    internal static class GroundAircraftSpawn
    {
        static void Postfix(Aircraft __instance)
        {
            var a=__instance;
            if(!a||!a.definition||GameManager.IsHeadless||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null||
                GameManager.gameState==GameState.Editor||GameManager.gameState==GameState.Encyclopedia||
                MissionManager.CurrentMission==null||!Datum.origin||a.NetworkstartingVelocity.sqrMagnitude>4f)return;
            if(a.NetworkspawningHangar&&a.NetworkspawningHangar.parentAirbase)
            {
                AirfieldCrew.For(a.NetworkspawningHangar.parentAirbase);
                return;
            }
            var p=a.transform.position;
            int mask=PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask|PhysicsLayers.WaterMask;
            if(!Physics.Raycast(p+Vector3.up*.25f,Vector3.down,out var hit,Mathf.Max(1f,a.definition.spawnOffset.y+1.6f),
                mask,QueryTriggerInteraction.Ignore)||hit.point.y<=Datum.LocalSeaY+.12f||hit.normal.y<.92f||
                hit.collider.GetComponentInParent<Ship>()||Mathf.Abs(p.y-hit.point.y-a.definition.spawnOffset.y)>1.25f)return;
            AirfieldCrew.RegisterStand(hit.point,a.transform.forward);
        }
    }

    internal sealed partial class AirfieldCrew
    {
        static readonly List<AirfieldCrew> sites=new List<AirfieldCrew>();
        readonly List<Transform> custom=new List<Transform>();
        Mission mission;
        bool detached;
        static bool Land(Airbase b)=>b&&(!b.TryGetAttachedUnit(out var unit)||unit is Building);
        internal static AirfieldCrew For(Airbase b)
        {
            if(!Land(b))return null;
            var site=b.GetComponent<AirfieldCrew>();
            return site?site:b.gameObject.AddComponent<AirfieldCrew>();
        }
        void Awake(){field=GetComponent<Airbase>();detached=!field;}
        void OnEnable(){mission=MissionManager.CurrentMission;sites.Add(this);}
        void OnDisable(){sites.Remove(this);Remove();}
        void ClearCustom()
        {
            foreach(var t in custom)if(t&&t!=transform)Destroy(t.gameObject);
            custom.Clear();
        }
        void OnDestroy(){ClearCustom();}
        static bool SameStand(Transform a,Vector3 p)=>a&&(a.position-p).sqrMagnitude<7*7;
        static bool Existing(Airbase b,Vector3 p)
        {
            if(b.hangars!=null)foreach(var h in b.hangars)if(h&&SameStand(h.GetSpawnTransform(),p))return true;
            if(b.verticalLandingPoints!=null)foreach(var v in b.verticalLandingPoints)
                if(v!=null&&SameStand(v.point,p))return true;
            var service=F.Get<Transform[]>(b,"servicePoints");
            if(service!=null)foreach(var t in service)if(SameStand(t,p))return true;
            return false;
        }
        internal static AirfieldCrew RegisterStand(Vector3 foot,Vector3 forward)
        {
            var flat=Vector3.ProjectOnPlane(forward,Vector3.up);
            if(flat.sqrMagnitude<.01f)return null;
            var fields=MissionManager.CurrentMission?.airbases;
            float best=1800*1800;
            Airbase nearest=null;
            if(fields!=null)foreach(var record in fields)
            {
                var b=record?.Airbase;
                if(!Land(b))continue;
                if(Existing(b,foot))return For(b);
                float d=((b.center?b.center:b.transform).position-foot).sqrMagnitude;
                if(!b.disabled&&d<best){nearest=b;best=d;}
            }
            AirfieldCrew other=null;
            float next=650*650;
            foreach(var site in sites)
            {
                if(!site||site.mission!=MissionManager.CurrentMission)continue;
                foreach(var t in site.custom)if(SameStand(t,foot))return site;
                if(!site.detached)continue;
                float d=(site.transform.position-foot).sqrMagnitude;
                if(d<next){other=site;next=d;}
            }
            var owner=nearest?For(nearest):other;
            var anchor=new GameObject("NO Infantry ground aircraft start").transform;
            anchor.SetParent(Datum.origin,false);
            anchor.SetPositionAndRotation(foot,Quaternion.LookRotation(flat));
            if(!owner)owner=anchor.gameObject.AddComponent<AirfieldCrew>();
            owner.custom.Add(anchor);
            owner.refresh=0;
            if(owner.group)owner.Collect();
            return owner;
        }
        static bool InRange(Airbase b,float radius)
        {
            if(InfantryViewCache.Near((b.center?b.center:b.transform).position,radius))return true;
            if(b.hangars!=null)foreach(var h in b.hangars)
                if(h&&h.GetSpawnTransform()&&InfantryViewCache.Near(h.GetSpawnTransform().position,1400))return true;
            if(b.verticalLandingPoints!=null)foreach(var v in b.verticalLandingPoints)
                if(v!=null&&v.point&&InfantryViewCache.Near(v.point.position,1400))return true;
            var service=F.Get<Transform[]>(b,"servicePoints");
            if(service!=null)foreach(var t in service)if(t&&InfantryViewCache.Near(t.position,1400))return true;
            return false;
        }
        internal static void Discover()
        {
            float now=Time.time;
            if(GameManager.IsHeadless||GameManager.gameState==GameState.Editor||
               now<next&&next-now<=1.5f)return;
            next=now+1.25f;
            var fields=MissionManager.CurrentMission?.airbases;
            if(fields==null)return;
            foreach(var entry in fields)
            {
                var b=entry?.Airbase;
                if(!Land(b)||b.disabled||!InRange(b,3600f))continue;
                var site=For(b);
                if(site&&site.group)site.Collect();
            }
        }

        // Test the whole occupied lane (including the parked end of a
        // trolley) against crews even if registered under a different base.
        static void WorkingStrip(DeckPost post,out Vector3 from,out Vector3 to)
        {
            from=post.Local;to=post.End;
            if(!post.Driving)return;
            // The tractor reverses without turning. Its rear pallet extends
            // well beyond the driver at the start of the assigned route.
            var axis=(to-from).normalized;
            from-=axis*3f;
            to+=axis*1.35f;
        }
        static float DistanceToStrip(DeckPost post,Vector3 p)
        {
            WorkingStrip(post,out var from,out var to);
            var d=to-from;
            var near=from+d*Mathf.Clamp01(Vector3.Dot(p-from,d)/Mathf.Max(.001f,d.sqrMagnitude));
            return (near-p).sqrMagnitude;
        }
        bool FreeOfTeams(Vector3 p,float radius)
        {
            foreach(var site in sites)
            {
                if(!site||!site.group||site.hands.Count==0)continue;
                var local=site.group.InverseTransformPoint(p);
                foreach(var h in site.hands)
                {
                    var post=h.Post;
                    float gap=radius+(post.Driving?1.95f:post.Cart?1.12f:.86f);
                    if(DistanceToStrip(post,local)<gap*gap)return false;
                    if(post.Cart&&(post.Gear-local).sqrMagnitude<(radius+1.33f)*(radius+1.33f))return false;
                }
            }
            return true;
        }
    }
}
