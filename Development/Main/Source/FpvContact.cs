using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsFpv
    {
        static readonly List<Flight> airborne=new();
        // Reuse the core's clipped bullet segment. A local cosmetic tracer
        // cannot damage a drone, and a wall in front stops the test.
        [HarmonyPatch(typeof(InfantryNearImpacts),"TraceImpact")]
        static class Intercept
        {
            static void Postfix(Vector3 __0,Vector3 __1,ref RaycastHit __2,Unit __4,bool __5,bool __result)
            {
                if(airborne.Count==0||__5||!__4||!__4.IsServer)return;
                Vector3 v=(__result?__2.point:__1)-__0;
                float length=v.sqrMagnitude;
                if(length<.000001f)return;
                for(int i=airborne.Count-1;i>=0;i--)
                {
                    var f=airborne[i];
                    if(!f.Active||!f.Owner||!f.Owner.Server)continue;
                    var delta=f.Position.ToLocalPosition()-__0;
                    var closest=v*Mathf.Clamp01(Vector3.Dot(delta,v)/length);
                    if((delta-closest).sqrMagnitude<.21f*.21f){End(f,Event.Intercepted);break;}
                }
            }
        }
    }
}
