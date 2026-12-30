using UnityEngine;

namespace NOInfantry.Squads
{
    // Client presentation only. Two valid street samples can straddle the
    // corner of a building. The chord between them cuts off part of the walk.
    // Preserve both endpoints, the packet cadence and the host's route.
    internal static class ReplicaStreetCorner
    {
        private const float Body=.208f;
        private const int Pieces=6;
        private static readonly RaycastHit[] sweep=new RaycastHit[16];
        private static readonly Collider[] overlaps=new Collider[16];
        private static readonly float[] offsets={.065f,.12f,.20f,.32f,.48f,.68f,.9f};

        // An offset is world-relative, so rebasing between two rendered
        // samples cannot pull the character back to an old origin.
        internal static float Weight(float t)=>4f*t*(1f-t);

        private static bool Inside(Vector3 foot)
        {
            int n=Physics.OverlapCapsuleNonAlloc(foot+Vector3.up*.83f,foot+Vector3.up*1.35f,
                Body,overlaps,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
            if(n>=overlaps.Length)return true;
            for(int i=0;i<n;++i)
                if(overlaps[i]&&overlaps[i].GetComponentInParent<MapBuilding>())return true;
            return false;
        }

        private static bool Blocked(Vector3 a,Vector3 b,float radius)
        {
            Vector3 step=b-a;
            float length=step.magnitude;
            if(length<.0001f)return false;
            int n=Physics.CapsuleCastNonAlloc(a+Vector3.up*.83f,a+Vector3.up*1.35f,
                radius,step/length,sweep,length,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
            if(n>=sweep.Length)return true;
            for(int i=0;i<n;++i)
            {
                var c=sweep[i].collider;
                if(c&&c.GetComponentInParent<MapBuilding>())return true;
            }
            return false;
        }

        private static bool Clear(Vector3 a,Vector3 b,Vector3 bow,float amount)
        {
            // The curve departs from a sub-chord by at most amount / N^2.
            // Include that margin in the six sweeps, only for a clipped chord.
            float radius=.199f+amount/(Pieces*Pieces);
            Vector3 previous=a;
            for(int k=1;k<=Pieces;k++)
            {
                float t=(float)k/Pieces;
                Vector3 p=Vector3.Lerp(a,b,t)+bow*Weight(t);
                if(Blocked(previous,p,radius))return false;
                previous=p;
            }
            return true;
        }

        // If a correction would cut through another visible soldier, try
        // the next option. The two paths are tested at matching fractions.
        private static bool Crowded(Squad squad,int slot,GlobalPosition[] from,GlobalPosition[] to,Vector3[] bows,Vector3 bow)
        {
            if(squad==null||slot<0)return false;
            for(int j=0;j<from.Length;j++)
            {
                if(j==slot)continue;
                var m=squad.Members[j];
                if(m==null||!m.Part||m.Part.hitPoints<=0||FieldOperators.Detached(m))continue;
                var start=from[j]-from[slot];
                var end=to[j]-to[slot];
                var shift=(bows==null?Vector3.zero:bows[j])-bow;
                float clearance=.31f+shift.magnitude/(Pieces*Pieces);
                var prev=start;
                for(int k=1;k<=Pieces;k++)
                {
                    float t=(float)k/Pieces;
                    var point=Vector3.Lerp(start,end,t)+shift*Weight(t);
                    var span=point-prev;
                    var closest=prev+span*Mathf.Clamp01(-Vector3.Dot(prev,span)/Mathf.Max(span.sqrMagnitude,.000001f));
                    if(closest.sqrMagnitude<clearance*clearance)return true;
                    prev=point;
                }
            }
            return false;
        }

        // Run at most once per new pair of received samples for a moving
        // walker. Normal straight motion costs one non-allocating cast.
        internal static Vector3 Find(Vector3 a,Vector3 b,Squad squad,int slot,
            GlobalPosition[] from,GlobalPosition[] to,Vector3[] bows)
        {
            var step=b-a;
            if(Mathf.Abs(step.y)>1f)return Vector3.zero;
            step.y=0;
            float sq=step.sqrMagnitude;
            if(sq<.01f||sq>36f||!Blocked(a,b,Body))return Vector3.zero;
            // Do not bend real wall crossings, spawn resets or room positions.
            if(Inside(a)||Inside(b))return Vector3.zero;
            float length=Mathf.Sqrt(sq);
            Vector3 side=Vector3.Cross(Vector3.up,step)/length;
            var middle=(a+b)*.5f;
            var unit=squad==null?null:squad.Vehicle;
            foreach(float amount in offsets)
            {
                if(amount>length*.58f)break;
                for(int sign=1;sign>=-1;sign-=2)
                {
                    var bow=side*(sign*amount);
                    var pivot=middle+bow;
                    if(Inside(pivot)||!Clear(a,b,bow,amount))continue;
                    if(!WalkSurface.GroundNear(pivot,unit,null,0f,.45f,.45f,out _))continue;
                    if(Crowded(squad,slot,from,to,bows,bow))continue;
                    return bow;
                }
            }
            return Vector3.zero;
        }
    }
}
