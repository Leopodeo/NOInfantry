using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class NearbyGroundThreats
    {
        private sealed class Probe
        {
            internal float Next,Deadline,AvoidUntil;
            internal bool Active;
            internal int Cursor;
            internal Unit Target,Avoid;
            internal GlobalPosition Goal;
            internal LocalPaths.Query Path;
            internal readonly List<Unit> Candidates=new List<Unit>();
        }
        internal const float MaxRange=5000f; private static readonly Dictionary<uint,Probe> probes=new Dictionary<uint,Probe>();
        internal static void Reset(){foreach(var p in probes.Values)StopProbe(p);probes.Clear();}
        private static void StopProbe(Probe p)
        {if(p.Path!=null)p.Path.Cancelled=true;p.Path=null;p.Candidates.Clear();p.Cursor=0;}
        internal static void Cancel(Squad s)
        {if(s?.Vehicle!=null&&probes.TryGetValue(s.Vehicle.persistentID.Id,out var p)){StopProbe(p);p.Active=false;}}
        internal static bool RouteBlocked(Squad s)
        {
            if(!probes.TryGetValue(s.Vehicle.persistentID.Id,out var p)||!p.Active||s.Destination!=p.Goal)return false;
            p.Active=false;p.Avoid=p.Target;p.AvoidUntil=Time.time+35f;p.Next=Time.time+1f;
            return true;
        }
        private static float DistanceSquared(Vector3 a,Vector3 b)
        {float x=a.x-b.x,z=a.z-b.z;return x*x+z*z;}
        private static bool Valid(Squad s,Unit u)
        {
            if(!(u is GroundVehicle)||u==s.Vehicle||!NativeContacts.KnownEnemy(s.Vehicle.HQ.Value,u))return false;
            float square=DistanceSquared(s.transform.position,u.transform.position);
            return square>=110f*110f&&square<=MaxRange*MaxRange;
        }
        private static bool Start(Squad s,Probe p,GlobalPosition goal,LocalPaths.Query path,RoadRoute road=null)
        {
            var target=p.Target;StopProbe(p);p.Next=Time.time+7f;
            if(!GroundMovement.SetDestination(s,goal,false,true))return false;
            if(road!=null)s.Route=road; if(path!=null){path.Cancelled=false;s.LocalPath=path;s.LocalPathIndex=0;s.LocalPathAttempts=1;}
            p.Active=true;p.Goal=goal;
            InfantryDiagnostics.Event("nearby_ground_threat",s,"reachable reported ground unit id="+target.persistentID.Id);
            return true;
        }
        internal static bool TryStart(Squad s)
        {
            if(s==null||s.Vehicle==null||s.Vehicle.disabled||s.EditorHold||s.EditorRoutePaused||
               s.HasDestination||s.ManualDestination||s.Mode!=SquadMode.Ground||
               s.Spec.HasMortar||s.Spec.Key=="MG_TEAM"||s.Spec.Key=="MANPADS"||
               s.Spec.Key=="SAR_TEAM"||s.Spec.Key=="ENGINEER"||s.Spec.Key=="SUPPLY_TEAM"||s.Spec.Key=="CREWMEN"||s.Vehicle.HQ.Value==null)return false;
            uint id=s.Vehicle.persistentID.Id;
            if(!probes.TryGetValue(id,out var p))
            {
                if(probes.Count>=2048)Reset();
                probes[id]=p=new Probe();
            }
            p.Active=false;
            if(p.Path!=null)
            {
                if(!p.Path.Done&&!p.Path.Cancelled&&Time.realtimeSinceStartup<p.Deadline)return false;
                var path=p.Path;p.Path=null;
                if(path.Done&&path.ReachedGoal&&Valid(s,p.Target)&&
                   DistanceSquared(path.Points[0].ToLocalPosition(),s.transform.position)<9f)
                    return Start(s,p,p.Goal,path);
                path.Cancelled=true;
            }
            if(p.Candidates.Count==0)
            {
                if(Time.time<p.Next)return false;
                p.Next=Time.time+7f+(id%7)*.15f;
                Vector3 origin=s.transform.position;
                foreach(var unit in NativeContacts.For(s.Vehicle.HQ.Value))
                    if(Valid(s,unit)&&(unit!=p.Avoid||Time.time>=p.AvoidUntil))p.Candidates.Add(unit);
                p.Candidates.Sort((a,b)=>{int order=DistanceSquared(origin,a.transform.position).CompareTo(DistanceSquared(origin,b.transform.position));
                    return order!=0?order:a.persistentID.Id.CompareTo(b.persistentID.Id);});
                p.Cursor=0;
            }
            int checkedNow=0;
            while(p.Cursor<p.Candidates.Count&&checkedNow++<2)
            {
                var unit=p.Candidates[p.Cursor++];if(!Valid(s,unit))continue;
                Vector3 here=s.transform.position,enemy=unit.transform.position;
                var delta=here-enemy;delta.y=0;
                var standOff=enemy+delta.normalized*105f;
                float offset=Plugin.GroundHeight.Value;
                if(!WalkSurface.GroundNear(standOff,s.Vehicle,null,offset,10f,15f,out var floor)||
                   !WalkSurface.Free(floor,s.Vehicle,null))continue;
                var goal=floor.ToGlobalPosition();p.Target=unit;p.Goal=goal;
                if(RoadRoute.DirectClear(s,here.ToGlobalPosition(),goal))return Start(s,p,goal,null);
                var road=RoadRoute.ProbeReachable(s,goal);
                if(road!=null)return Start(s,p,goal,null,road);
                p.Path=LocalPaths.Request(s.Vehicle,here,floor,30f,offset);
                p.Deadline=Time.realtimeSinceStartup+8f;
                return false;
            }
            if(p.Cursor>=p.Candidates.Count)StopProbe(p);
            return false;
        }
    }
}