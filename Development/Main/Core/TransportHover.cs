using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Intercept only the tilt request between Hover's velocity loop and
    // the airframe's own pitch/roll PIDs. Never patch the physics or controls.
    [HarmonyPatch(typeof(Autopilot),nameof(Autopilot.Hover),new Type[]{typeof(GlobalPosition),typeof(float),typeof(Vector3)})]
    internal static class TransportHover
    {
        [ThreadStatic] private static Autopilot active;
        [ThreadStatic] private static Vector3 request;
        internal static bool Available { get; private set; }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code=new List<CodeInstruction>(instructions);
            var clamp=AccessTools.Method(typeof(Vector3),nameof(Vector3.ClampMagnitude),new Type[]{typeof(Vector3),typeof(float)});
            int found=-1;
            for(int i=1;i<code.Count;i++)
            {
                if(!code[i].Calls(clamp)||code[i-1].opcode!=OpCodes.Ldc_R4||
                   !Equals(code[i-1].operand,.5f)||code[i].labels.Count!=0||code[i].blocks.Count!=0)continue;
                if(found>=0){found=-1;break;}
                found=i;
            }
            Available=found>=0;
            if(Available)
            {
                code[found].operand=AccessTools.Method(typeof(TransportHover),nameof(Tilt));
                code.Insert(found,new CodeInstruction(OpCodes.Ldarg_0));
            }
            else Plugin.Log.LogWarning("Unknown Hover controller. Retaining standard transport braking.");
            return code;
        }

        private static bool confirmed;
        private static Vector3 Tilt(Vector3 stock,float limit,Autopilot pilot)
        {
            if(!ReferenceEquals(active,pilot))return Vector3.ClampMagnitude(stock,limit);
            if(!confirmed)
            {
                confirmed=true;
                Plugin.Log.LogDebug("Transport brake engaged in native hover.");
            }
            return request;
        }

        internal static void Apply(Autopilot pilot,GlobalPosition point,float height,Vector3 heading,
            Vector3 desired,Vector3 actual,float distance,bool light,bool aggressive=false)
        {
            var previous=active;
            var prior=request;
            // Command planar velocity directly. A moving aim point introduces
            // a false velocity when the aircraft turns or crosses the stop.
            float capture=Mathf.InverseLerp(30f,6f,distance);
            float gain=Mathf.Lerp(.122f,.092f,capture);
            float tilt=Mathf.Lerp(light?(aggressive?.96f:.79f):.59f,.42f,capture);
            request=Vector3.ClampMagnitude((desired-actual)*gain,tilt);
            active=pilot;
            try { pilot.Hover(point,height,heading); }
            finally { active=previous;request=prior; }
        }
    }
}
