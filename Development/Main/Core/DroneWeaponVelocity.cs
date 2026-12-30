using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    [HarmonyPatch]
    internal static class DroneWeaponVelocity
    {
        private static readonly Dictionary<Rigidbody,ReconDroneAirframe> Frames=new Dictionary<Rigidbody,ReconDroneAirframe>();
        private static readonly Dictionary<Rigidbody,SupplyGlideFlight> SupplyFlights=new();
        private static readonly MethodInfo NativeVelocity=AccessTools.PropertyGetter(typeof(Rigidbody),nameof(Rigidbody.velocity));
        private static readonly MethodInfo TrackedVelocity=AccessTools.Method(typeof(DroneWeaponVelocity),nameof(Read));

        internal static void Register(Rigidbody body,ReconDroneAirframe frame)
        {
            if(body!=null)Frames[body]=frame;
        }

        internal static void Unregister(Rigidbody body)
        {
            if(!ReferenceEquals(body,null))Frames.Remove(body);
        }

        internal static void RegisterSupply(Rigidbody body,SupplyGlideFlight flight)=>SupplyFlights[body]=flight;
        internal static void UnregisterSupply(Rigidbody body)
        {
            if(!ReferenceEquals(body,null))SupplyFlights.Remove(body);
        }

        internal static Vector3 Read(Rigidbody body)
            => body==null?Vector3.zero:Frames.TryGetValue(body,out var frame)?frame.WeaponVelocity:
                SupplyFlights.TryGetValue(body,out var flight)?flight.Velocity:body.velocity;

        // The native weapon code needs observed motion. Giving the drone a simulated
        // velocity would let physics fight the flight controller and the carrier.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var methods=new[]
            {
                AccessTools.Method(typeof(Missile),"DetectCollisions"),
                AccessTools.Method(AccessTools.Inner(typeof(Missile),"ProxyFuse"),"ConditionsMet"),
                AccessTools.Method(typeof(IRSeeker),"SlowChecks"),
                AccessTools.Method(typeof(IRSeeker),"Seek"),
                AccessTools.Method(typeof(ARHSeeker),"SlowChecks"),
                AccessTools.Method(typeof(ARHSeeker),"Seek"),
                AccessTools.Method(typeof(ARHSeeker),"DatalinkMode"),
                AccessTools.Method(typeof(ARHSeeker),"TerminalMode"),
                AccessTools.Method(typeof(SARHSeeker),"SlowChecks"),
                AccessTools.Method(typeof(SARHSeeker),"LockedMode"),
                AccessTools.Method(typeof(SARHSeeker),"SendTargetInfo"),
                AccessTools.Method(typeof(SARHSeeker),"Seek")
            };
            foreach(var method in methods)
                if(method!=null)yield return method;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach(var instruction in instructions)
            {
                if(instruction.Calls(NativeVelocity))
                {
                    instruction.opcode=OpCodes.Call;
                    instruction.operand=TrackedVelocity;
                }
                yield return instruction;
            }
        }
    }
}
