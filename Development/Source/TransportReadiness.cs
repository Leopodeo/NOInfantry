using System.Collections.Generic;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class TransportReadiness
    {
        private static readonly Dictionary<uint,float> starts=new Dictionary<uint,float>();
        internal static void Reset()=>starts.Clear();
        internal static void Mirror(Aircraft a,bool ordered,float progress,float elapsed)
        {
            if(!ordered){Set(a,false);return;}
            float duration=DeploymentTempo.Duration(.8f);
            float at=Time.time-Mathf.Min(duration,Mathf.Clamp01(progress)*duration+Mathf.Max(0,elapsed));
            // An unrelated hatch or formation update must not restart standing.
            if(!starts.TryGetValue(a.persistentID.Id,out var previous)||at<previous)
                starts[a.persistentID.Id]=at;
        }
        internal static bool Ordered(Aircraft a){return a!=null&&starts.ContainsKey(a.persistentID.Id);}
        internal static float Progress(Aircraft a){float at;return a!=null&&starts.TryGetValue(a.persistentID.Id,out at)?Mathf.Clamp01((Time.time-at)/DeploymentTempo.Duration(.8f)):0;}
        internal static bool Ready(Aircraft a){return Ordered(a)&&Progress(a)>=1f||CabinDefense.Standing(a);}
        internal static void Set(Aircraft a,bool value){if(a==null)return;if(value){if(!starts.ContainsKey(a.persistentID.Id))starts[a.persistentID.Id]=Time.time;}else starts.Remove(a.persistentID.Id);}
        internal static string Toggle(Aircraft a){bool value=!Ordered(a);Set(a,value);return value?"Infantry ready-up: standing in assigned seats. The next insertion skips completed stand-up time.":"Infantry ready-up cancelled; seated passengers return to sitting.";}
    }
}
