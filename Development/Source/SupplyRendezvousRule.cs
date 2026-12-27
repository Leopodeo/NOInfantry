using System;
using System.Collections.Generic;

namespace NOInfantry.Squads
{
    // Game logistics assignment policy only: a nearby existing route point,
    // never an extrapolated position or a movement prediction.
    internal static class SupplyRendezvousRule
    {
        internal const float MinimumDistance = 25f;
        internal const float MaximumDistance = 500f;
        internal static bool Nearby(float squaredHorizontalDistance) =>
            !float.IsNaN(squaredHorizontalDistance) && !float.IsInfinity(squaredHorizontalDistance) &&
            squaredHorizontalDistance >= MinimumDistance * MinimumDistance &&
            squaredHorizontalDistance <= MaximumDistance * MaximumDistance;
    }

    internal sealed class FixedSupplyRendezvous<T>
    {
        internal delegate bool SiteResolver(T routePoint, out T staticPoint);
        internal bool HasPoint { get; private set; }
        private bool decided, lastActive, fromNode;
        private T point, source, lastDestination;
        private List<T> lastPrefix=new List<T>();
        private static readonly EqualityComparer<T> same=EqualityComparer<T>.Default;

        internal void Choose(bool activeRoute, IEnumerable<T> upcoming, T destination, SiteResolver site)
        {
            var prefix=new List<T>();
            if(activeRoute&&upcoming!=null)
                foreach(var candidate in upcoming)
                {
                    if(prefix.Count>=24)break;
                    prefix.Add(candidate);
                }
            // A selected fixed point does not follow position or route cursor.
            // Re-evaluate only when that original node has actually left the
            // current native plan (or the active destination changed/stopped).
            if(HasPoint&&activeRoute&&
                (fromNode?prefix.Contains(source):same.Equals(destination,source)))return;
            if(decided&&!HasPoint&&lastActive==activeRoute&&same.Equals(lastDestination,destination)&&SamePlan(prefix,lastPrefix))return;
            decided=true;lastActive=activeRoute;lastDestination=destination;lastPrefix=prefix;
            HasPoint=fromNode=false;
            if(!activeRoute||site==null)return;
            // Prefer a farther-along existing node in a bounded ordered prefix.
            for(int i=prefix.Count-1;i>=0;i--)
                if(site(prefix[i],out point)){source=prefix[i];HasPoint=fromNode=true;return;}
            if(site(destination,out point)){source=destination;HasPoint=true;}
        }

        private static bool SamePlan(List<T> a,List<T> b)
        {
            if(a.Count!=b.Count)return false;
            for(int i=0;i<a.Count;i++)if(!same.Equals(a[i],b[i]))return false;
            return true;
        }
        internal T PointOr(T current) => HasPoint ? point : current;
        internal void Clear(){decided=lastActive=HasPoint=fromNode=false;point=source=lastDestination=default(T);lastPrefix.Clear();}
    }
}
