using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsCannonCrew
    {
        static readonly Vector3[] loaderPosts={
            new(1.09f,0,-.83f),new(1.13f,0,-1.02f),new(1.16f,0,-.63f),new(1.24f,0,-.88f)
        };
        static readonly Vector3[] assistPosts={
            new(-1.07f,0,-.52f),new(-1.09f,0,-.69f),new(-1.16f,0,-.39f),new(-1.20f,0,-.59f)
        };

        readonly struct Frame
        {
            internal readonly Vector3 At;
            internal readonly Quaternion Yaw;
            internal Frame(Detail t)
            {
                var part=t.Gunner.Part.transform;
                At=t.Carriage?t.Carriage.position:part.TransformPoint(0,0,.75f);
                var f=ParaFlight.Horizontal(t.Carriage?t.Carriage.forward:part.forward);
                Yaw=f.sqrMagnitude>.01f?Quaternion.LookRotation(f):part.rotation;
            }
            internal Vector3 World(Vector3 point)=>At+Yaw*point;
            internal Vector3 Local(Vector3 point)=>Quaternion.Inverse(Yaw)*(point-At);
            internal Vector3 Contact(int role)=>World(role==0?new Vector3(.69f,.59f,-.79f):new Vector3(-.57f,.82f,-.38f));
        }

        static Vector3 Feet(Squad s,Member m)=>s.MemberMotion[m.RuntimeIndex].GlobalWorld.ToLocalPosition();

        // Carriage meshes have no blocking colliders. Walk around the wheels
        // and the ends of the split trails before turning in to a station.
        // The native walker still owns avoidance, acceleration and pathfinding.
        static bool Approach(Squad s,Frame f,int role,Vector3 start,Vector3 post,out Vector3 goal)
        {
            goal=post;
            float side=role==0?1:-1;
            var p=f.Local(start);
            if(p.x*side>.96f)return true;
            // Separate passing lanes if a large traverse leaves both men
            // on the wrong side of the gun at once.
            float lane=role==0?-2.14f:-2.95f;
            Vector3 gate;
            if(p.z<lane+.28f)
                gate=new Vector3(side*1.23f,0,lane);
            else if(p.x*side<-.05f)
                gate=new Vector3(-side*1.30f,0,lane);
            else gate=new Vector3(side*1.25f,0,Mathf.Clamp(p.z,lane,1.10f));
            if(!WalkSurface.GroundNear(f.World(gate),s.Vehicle,null,0,.69f,.69f,out var floor)||
               !WalkSurface.Free(floor,s.Vehicle,null))return false;
            goal=floor;
            return true;
        }

        static bool ClearPost(Squad s,Frame f,int role,Vector3 offset,out Vector3 foot)
        {
            if(!WalkSurface.GroundNear(f.World(offset),s.Vehicle,null,0,.33f,.33f,out foot)||
               !WalkSurface.Free(foot,s.Vehicle,null))return false;
            // An independently controlled gunner may have left the squad
            // far behind. Do not recruit people onto a different floor or
            // beyond the team's configured emergency recovery boundary.
            var gap=foot-s.transform.position;
            float span=Mathf.Max(12f,Plugin.GroundStragglerDistance?.Value??20f)+4f;
            if(Mathf.Abs(gap.y)>3f||gap.x*gap.x+gap.z*gap.z>span*span)return false;
            return ShotPath.Segment(foot+Vector3.up*1.1f,f.Contact(role),s.Vehicle,null);
        }

        static bool Occupied(Squad s,Member self,Vector3 point)
        {
            foreach(var other in s.Members)
            {
                if(other==self||other==null||!other.Part||other.Part.hitPoints<=0||other.Model.Dead)continue;
                var d=point-other.Part.transform.position;
                if(Mathf.Abs(d.y)<1.55f&&d.x*d.x+d.z*d.z<.59f*.59f)return true;
            }
            return false;
        }

        static bool Choose(Squad s,Detail t,Frame f,int role,Vector3 post,out Member chosen,out Vector3 goal)
        {
            var h=t.Hands[role];
            chosen=null;goal=default;
            float best=float.MaxValue;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];
                bool promote=m!=null&&m==t.Hands[1-role].Soldier;
                if(m==null||promote&&role!=0||h.Soldier!=null&&h.Soldier!=m||
                   i>=t.Retry.Length||Time.time<t.Retry[i]||!Available(s,m))continue;
                var motion=s.MemberMotion[i];
                if(motion==null||motion.CatchingUp||h.Soldier==null&&motion.Route!=null)continue;
                var start=motion.GlobalWorld.ToLocalPosition();
                float dist=(start-post).sqrMagnitude;
                if(dist>18*18||Mathf.Abs(start.y-post.y)>3f)continue;
                // Prefer a rifleman already on the correct side. If the
                // loader is the only one available, he gets first choice.
                if(f.Local(start).x*(role==0?1:-1)<0)dist+=20;
                if(m.Role!=Role.Rifle)dist+=350;
                if(promote)dist+=700;
                if(dist>=best||Occupied(s,m,post)||!Approach(s,f,role,start,post,out var next))continue;
                best=dist;chosen=m;goal=next;
            }
            return chosen!=null;
        }

        static void Plan(Squad s,Detail t)
        {
            var f=new Frame(t);
            for(int role=0;role<2;role++)
            {
                var h=t.Hands[role];
                bool found=false;
                foreach(var offset in role==0?loaderPosts:assistPosts)
                {
                    if(!ClearPost(s,f,role,offset,out var foot)||!Choose(s,t,f,role,foot,out var m,out var next))continue;
                    var end=next.ToGlobalPosition();
                    var current=Feet(s,m);
                    float gap=(current-next).magnitude;
                    if(h.Soldier==null)
                    {
                        if(role==0&&t.Hands[1].Soldier==m)Dismiss(s,t.Hands[1]);
                        h.Soldier=m;h.LastGain=Time.time;h.Closest=gap;
                        CombatSafety.ReleaseTrigger(m.Weapon);
                        IdleMaintenance.Wake(s);CombatIdleBudget.WakeNow(s);
                    }
                    else if((h.Goal-end).sqrMagnitude>.25f||gap<.28f||gap<h.Closest-.18f)
                    {h.LastGain=Time.time;h.Closest=gap;}
                    else if(Time.time-h.LastGain>4f)
                    {
                        // A blocked aisle releases the walker. Retry another
                        // rifleman rather than relocating a stalled soldier.
                        t.Retry[m.RuntimeIndex]=Time.time+5;
                        break;
                    }
                    h.Station=foot.ToGlobalPosition();
                    h.Goal=end;found=true;break;
                }
                if(!found)Dismiss(s,h);
            }
        }

        static void Face(Squad s,Detail t,Hand h,int role)
        {
            var m=h.Soldier;
            var foot=Feet(s,m);
            var f=new Frame(t);
            var local=f.Local(foot);
            var offset=role==0?loaderPosts[0]:assistPosts[0];
            h.InPlace=MemberNavigation.Speed(s,m.RuntimeIndex)<.32f&&
                ParaFlight.Horizontal(foot-h.Station.ToLocalPosition()).sqrMagnitude<.29f*.29f&&
                ParaFlight.Horizontal(local-offset).sqrMagnitude<.42f*.42f&&Mathf.Abs(local.y)<.42f;
            if(!h.InPlace)return;
            var aim=ParaFlight.Horizontal(f.Contact(role)-foot);
            if(aim.sqrMagnitude<.01f){h.InPlace=false;return;}
            var turn=Quaternion.RotateTowards(m.Part.transform.rotation,Quaternion.LookRotation(aim),Time.deltaTime*320);
            CombatProne.FaceCheckedDirection(m,turn*Vector3.forward);
            h.InPlace=Vector3.Dot(turn*Vector3.forward,aim.normalized)>.9f;
        }

        // Only MemberNavigation consumes the substituted goal. Never write a
        // squad waypoint, change Detached, or interfere with a real charge.
        static bool WorkGoal(Squad s,Member m,out Vector3 target)
        {
            if(Demolition.PlanterGoal(s,m,out target))return true;
            if(staffed==0||!s.Server||TaskFor(m,out _) is not Hand h)return false;
            target=h.Goal.ToLocalPosition();
            return true;
        }

        [HarmonyTranspiler,HarmonyPatch(typeof(MemberNavigation),nameof(MemberNavigation.Tick))]
        static IEnumerable<CodeInstruction> Walk(IEnumerable<CodeInstruction> instructions)
        {
            var native=AccessTools.Method(typeof(Demolition),nameof(Demolition.PlanterGoal));
            var crew=AccessTools.Method(typeof(VcsCannonCrew),nameof(WorkGoal));
            foreach(var op in instructions)
            {
                if(op.Calls(native))op.operand=crew;
                yield return op;
            }
        }

        [HarmonyPostfix,HarmonyPatch(typeof(MemberNavigation),nameof(MemberNavigation.Tick))]
        static void RememberPaths(Squad __0)
        {
            if(staffed==0||!__0||!__0.Server||__0.MemberMotion==null||Get(__0) is not Detail t)return;
            foreach(var h in t.Hands)if(h.Soldier!=null)h.Detour=__0.MemberMotion[h.Soldier.RuntimeIndex]?.Route;
        }

        [HarmonyPrefix,HarmonyPatch(typeof(Squad),"CanFire")]
        static bool FreeHands(Squad __instance,Weapon __0,ref bool __result)
        {
            if(staffed==0||!__0||!__instance.Server||!crews.TryGetValue(__instance,out _)||
               TaskFor(InfantryTurretIndex.Shooter(__0),out _)==null)return true;
            __result=false;return false;
        }

        [HarmonyPostfix,HarmonyPatch(typeof(CombatProne),nameof(CombatProne.Qualified))]
        static void Standing(Member __1,ref bool __result)
        {
            if(__result&&TaskFor(__1,out _)!=null)__result=false;
        }

        // A helper cannot sling a rifle for the tray and simultaneously
        // volunteer for an AI grenade throw. Keep other members eligible.
        static bool HandsFull(Squad s,Member m)=>Demolition.Planting(s,m)||TaskFor(m,out _)!=null;

        [HarmonyTranspiler,HarmonyPatch(typeof(VcsGrenades),"TryAI")]
        static IEnumerable<CodeInstruction> Grenades(IEnumerable<CodeInstruction> instructions)
        {
            var native=AccessTools.Method(typeof(Demolition),nameof(Demolition.Planting));
            var crew=AccessTools.Method(typeof(VcsCannonCrew),nameof(HandsFull));
            foreach(var op in instructions)
            {
                if(op.Calls(native))op.operand=crew;
                yield return op;
            }
        }
    }
}
