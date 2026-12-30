using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Squad colliders are deliberately soft for the game controller. Use foot
    // positions, not map icons, to negotiate space between separate squads.
    internal static class StreetSpacing
    {
        private struct Walker
        {
            internal Squad Owner;
            internal MemberNavigation.State Motion;
            internal int Next;
        }
        private const float Cell=2.65f;
        private static readonly Dictionary<long,int> buckets=new Dictionary<long,int>(256);
        private static Walker[] walkers=new Walker[128];
        private static int used;
        private static float stamp=-1;
        private static int frame=-1;
        private static Vector3 origin;
        private static long Key(int x,int z)=>((long)x<<32)|(uint)z;
        private static int Bin(float v)=>Mathf.FloorToInt(v/Cell);
        internal static void Reset()
        {
            buckets.Clear();
            if(used>0)System.Array.Clear(walkers,0,used);
            used=0;stamp=-1;frame=-1;
        }

        // Several mission spawns can finish in one physics tick. If a
        // neighbouring team already asked for a grid, publish each newly
        // initialized roster immediately. Avoid rebuilding all squads per spawn.
        internal static void Seeded(Squad group)
        {
            if(stamp==Time.fixedTime&&frame==Time.frameCount)Index(group);
        }

        private static void Grid()
        {
            if(stamp==Time.fixedTime&&frame==Time.frameCount)return;
            Reset();
            stamp=Time.fixedTime;frame=Time.frameCount;
            origin=Vector3.zero.ToGlobalPosition().AsVector3();
            foreach(var group in Squad.Live)Index(group);
        }

        private static void Index(Squad group)
        {
            if(group==null||!group.Initialized||group.Mode!=SquadMode.Ground||group.Vehicle==null||
                group.Vehicle.disabled||group.MemberMotion==null||group.BikeRiding)return;
            for(int i=0;i<group.MemberMotion.Length;i++)
            {
                var m=group.MemberMotion[i];
                if(m==null||!m.Ready||UrbanShelter.Inside(group,i))continue;
                var soldier=group.Members[i];
                if(soldier==null||soldier.Part==null||soldier.Part.hitPoints<=0||
                    soldier.Model.Dead||FieldOperators.Detached(soldier))continue;
                var at=m.GlobalWorld.AsVector3()-origin;
                long key=Key(Bin(at.x),Bin(at.z));
                buckets.TryGetValue(key,out int head);
                if(used==walkers.Length)System.Array.Resize(ref walkers,used*2);
                walkers[used++]=new Walker{Owner=group,Motion=m,Next=head};
                buckets[key]=used;
            }
        }

        // Fill a reusable per-walker list once, then use it for all trial steps.
        internal static void Neighbors(Squad squad,MemberNavigation.State motion,Vector3 foot)
        {
            motion.OtherCount=0;
            if(!squad.Server||squad.BikeRiding||Squad.Live.Count<2)return;
            Grid();
            int x=Bin(foot.x),z=Bin(foot.z);
            for(int dz=-1;dz<=1;dz++)for(int dx=-1;dx<=1;dx++)
            {
                buckets.TryGetValue(Key(x+dx,z+dz),out int entry);
                while(entry>0)
                {
                    ref var w=ref walkers[entry-1];entry=w.Next;
                    if(w.Owner==squad)continue;
                    var peer=w.Motion.GlobalWorld.ToLocalPosition();
                    var d=peer-foot;
                    if(Mathf.Abs(d.y)>.96f||d.x*d.x+d.z*d.z>2.25f*2.25f)continue;
                    if(motion.OtherFeet==null)motion.OtherFeet=new Vector3[8];
                    if(motion.OtherCount==motion.OtherFeet.Length)System.Array.Resize(ref motion.OtherFeet,motion.OtherFeet.Length*2);
                    motion.OtherFeet[motion.OtherCount++]=peer;
                }
            }
        }

        // A short body or doorway sweep also needs the neighbours from other
        // squads. Reuse the foot grid without running collider queries or allocating.
        internal static bool ClearOfGroups(Squad own,Vector3 start,Vector3 end,float radius)
        {
            if(!own.Server||Squad.Live.Count<2)return true;
            Grid();
            var span=ParaFlight.Horizontal(end-start);
            float length=Mathf.Max(.001f,span.sqrMagnitude);
            int minX=Bin(Mathf.Min(start.x,end.x)-radius-.15f),maxX=Bin(Mathf.Max(start.x,end.x)+radius+.15f);
            int minZ=Bin(Mathf.Min(start.z,end.z)-radius-.15f),maxZ=Bin(Mathf.Max(start.z,end.z)+radius+.15f);
            for(int z=minZ;z<=maxZ;z++)for(int x=minX;x<=maxX;x++)
            {
                buckets.TryGetValue(Key(x,z),out int entry);
                while(entry>0)
                {
                    ref var other=ref walkers[entry-1];entry=other.Next;
                    if(other.Owner==own)continue;
                    var d=other.Motion.GlobalWorld.ToLocalPosition()-start;
                    if(Mathf.Abs(d.y)>.9f)continue;
                    d.y=0f;
                    var t=Mathf.Clamp01(Vector3.Dot(span,d)/length);
                    if((d-span*t).sqrMagnitude<radius*radius)return false;
                }
            }
            return true;
        }

        internal static bool Blocks(MemberNavigation.State state,Vector3 start,Vector3 end,float radius=.55f)
        {
            for(int i=0;i<state.OtherCount;i++)
            {
                var other=state.OtherFeet[i];
                float after=ParaFlight.Horizontal(other-end).sqrMagnitude;
                if(after<radius*radius&&after<ParaFlight.Horizontal(other-start).sqrMagnitude)return true;
            }
            return false;
        }

        // Meet on opposite sides in a shared street. Check the actual ground
        // before biasing the next step so this never steers through a wall.
        internal static Vector3 Pass(Squad squad,MemberNavigation.State motion,Vector3 start,Vector3 diff)
        {
            bool staging=squad.ShelterApproachFeet!=null;
            if((motion.OtherCount==0&&!staging)||diff.sqrMagnitude<.19f)return diff;
            float length=diff.magnitude;
            var forward=diff/length;
            var right=Vector3.Cross(Vector3.up,forward);
            float best=2.2f,dodge=0f;
            float closest=.56f*.56f;
            Vector3 shoulder=default;
            for(int j=0;j<motion.OtherCount;j++)
            {
                var d=motion.OtherFeet[j]-start;
                float z=Vector3.Dot(d,forward);
                if(z<.02f||z>best||z>length+.36f)continue;
                float x=Vector3.Dot(d,right);
                if(Mathf.Abs(x)>.80f)continue;
                best=z;
                dodge=x>.22f?-.84f+x:.84f+x;
            }
            if(staging)
            {
                for(int j=0;j<squad.MemberMotion.Length;j++)
                {
                    var peer=squad.MemberMotion[j];
                    if(peer==null||peer==motion||squad.Members[j].Part.hitPoints<=0||
                        FieldOperators.Detached(squad.Members[j]))continue;
                    var d=peer.GlobalWorld.ToLocalPosition()-start;
                    if(Mathf.Abs(d.y)>.80f)continue;
                    d.y=0f;
                    if(d.sqrMagnitude<closest){closest=d.sqrMagnitude;shoulder=d;}
                    float z=Vector3.Dot(d,forward);
                    if(z<.02f||z>best||z>length+.16f)continue;
                    float x=Vector3.Dot(d,right);
                    if(Mathf.Abs(x)>.60f)continue;
                    best=z;dodge=x>.10f?-.63f+x:.63f+x;
                }
            }
            if(dodge==0f&&shoulder.sqrMagnitude<.001f)return diff;
            var arc=dodge==0f?forward:(forward*Mathf.Max(.20f,best*.63f)+right*dodge).normalized;
            // At a building entrance the dodge around the next row may
            // turn back into a neighbour's shoulder. Slide along that
            // shoulder rather than taking repeated blocked start/stop steps.
            // A head-on encounter still needs the ordinary passing arc.
            if(shoulder.sqrMagnitude>.001f)
            {
                float press=Vector3.Dot(arc,shoulder);
                if(press>0f&&press*press<closest*.84f)
                    arc=(arc-shoulder*(press/closest)).normalized;
            }
            var step=start+arc*Mathf.Min(.65f,length);
            if(!WalkSurface.Step(start,step,squad.Vehicle,null,0f,out _))return diff;
            return arc*length;
        }
    }
}