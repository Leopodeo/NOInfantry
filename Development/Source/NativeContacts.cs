using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Native faction reports define known hostile contacts. A global scene
    // search must not give infantry knowledge of hidden or unreported units.
    internal static class NativeContacts
    {
        private sealed class Snapshot { internal float Until; internal Unit[] Units; }
        private static readonly Dictionary<FactionHQ,Snapshot> cache=new Dictionary<FactionHQ,Snapshot>();
        private static readonly Unit[] empty=new Unit[0];
        internal static void Reset(){cache.Clear();}
        internal static bool KnownEnemy(Mirage.NetworkBehaviour affiliation,Unit unit)
        {
            var own=affiliation as FactionHQ;
            if(own==null||unit==null||unit.disabled||unit.HQ.Value==null||unit.HQ.Value==own)return false;
            TrackingInfo report;
            return own.trackingDatabase.TryGetValue(unit.persistentID,out report)&&report!=null&&(report.Observed()||unit is Building);
        }
        internal static Unit[] For(Mirage.NetworkBehaviour affiliation)
        {
            var own=affiliation as FactionHQ;
            if(own==null)return empty;
            Snapshot snapshot;
            if(cache.TryGetValue(own,out snapshot)&&Time.time<snapshot.Until)return snapshot.Units;
            var units=new List<Unit>();
            foreach(var report in own.trackingDatabase.Values)
            {
                Unit unit;if(report!=null&&report.TryGetUnit(out unit)&&(report.Observed()||unit is Building)&&
                    unit!=null&&!unit.disabled&&unit.HQ.Value!=null&&unit.HQ.Value!=own)units.Add(unit);
            }
            var result=units.Count==0?empty:units.ToArray();
            cache[own]=new Snapshot{Until=Time.time+.5f,Units=result};return result;
        }
    }
}
