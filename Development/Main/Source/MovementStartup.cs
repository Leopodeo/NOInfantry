using System;
using System.Reflection;

namespace NOInfantry.Squads
{
    // One-time preparation of the movement routines that otherwise compile
    // together on the first march. No scene objects or navigation state are
    // accessed. Do not retain native addresses, install detours or run a tick.
    internal static class VcsMovementStartup
    {
        internal static void Prepare()
        {
            if(Type.GetType("Mono.Runtime")==null)return;
            var assembly=typeof(Squad).Assembly;
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.Static|
                BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly;
            // Keep this optional across NOInfantry updates. A renamed type
            // simply uses the runtime's normal first-use compilation.
            try
            {
                foreach(string name in new[]{
                    "GroundMovement","MemberNavigation","MemberNavigation+Trail","StrideSteering",
                    "WalkSurface","WalkerClearance","StreetSpacing","GroundFormation",
                    "GroundAircraftClearance","StragglerRecovery","RegroupRecovery","MapRoutes",
                    "LocalPaths","LocalPaths+Query","RoadRoute","RouteObstacleStamp",
                    "EngagementLocomotion","NavigationPolicy","ThreatDetour","MortarFireControl","VehicleEngagement"})
                {
                    var type=assembly.GetType("NOInfantry.Squads."+name);
                    if(type==null)continue;
                    foreach(var method in type.GetMethods(flags))
                    {
                        if(method.IsAbstract||method.IsSpecialName||method.ContainsGenericParameters||
                            method.GetMethodBody()==null)continue;
                        _=method.MethodHandle.GetFunctionPointer();
                    }
                }
            }
            catch(Exception e)
            {
                UnityEngine.Debug.LogWarning("NOInfantry: BattleSpace | Skipping optional movement preparation. "+e.Message);
            }
        }
    }
}
