using System;
using System.Collections.Generic;
using System.Threading;

namespace NOInfantry.Squads
{
    // Runtime identity and prefab visual housekeeping only. The host chooses each
    // name before native SpawnVehicle publishes it to connected clients.
    internal static class StructureVisualLifecycle
    {
        private static long next;
        internal static string NextName(int kind, Func<string,bool> exists)
        {
            string prefix=kind==0?"Field Ammunition Cache":"Field Barricade";
            string candidate;
            do {candidate=prefix+" #"+Interlocked.Increment(ref next).ToString(System.Globalization.CultureInfo.InvariantCulture);}
            while(exists(candidate));
            return candidate;
        }
        internal static List<T> Retain<T>(IEnumerable<T> items, Func<T,bool> isValid)
        {
            var retained=new List<T>();
            if(items!=null)foreach(var item in items)if(isValid(item))retained.Add(item);
            return retained;
        }
    }
}