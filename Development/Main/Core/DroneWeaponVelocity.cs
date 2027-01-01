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
        // Nuclear Option moved to the Unity 6 linearVelocity getter. Some
        // earlier binaries still call the alias, so recognize either IL call.
        private static readonly MethodInfo NativeVelocity=typeof(Rigidbody).GetProperty("linearVelocity")?.GetMethod;
        private static readonly MethodInfo LegacyVelocity=typeof(Rigidbody).GetProperty("velocity")?.GetMethod;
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
            => body==null?Vector3.zero:Frames.Count!=0&&Frames.TryGetValue(body,out var frame)?frame.WeaponVelocity:
                SupplyFlights.Count!=0&&SupplyFlights.TryGetValue(body,out var flight)?flight.Velocity:body.linearVelocity;

        // The native weapon code needs observed motion. Giving the drone a simulated
        // velocity would let physics fight the flight controller and the carrier.
        private static IEnumerable<MethodBase> TargetMethods()
        {
            var methods=new[]
            {
                // AimSolver already calls Read via InfantryAimPoints. Only patch
                // the separate detector, target selection and seeker paths here.
                AccessTools.Method(typeof(TargetDetector),"GetVelocity"),
                AccessTools.Method(typeof(CombatAI),"InterceptViability"),
                AccessTools.Method(typeof(TargetCalc),"TargetLeadTime"),
                AccessTools.Method(typeof(TargetCalc),"GetLeadFromMaxTargetSpeed"),
                AccessTools.Method(typeof(RadarParams),"GetSignalStrength"),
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

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod)
        {
            // DetectCollisions also reads the missile's own body 21 times.
            // Keep those calls native. Only a queried body can be a drone.
            bool missile=__originalMethod.DeclaringType==typeof(Missile);
            bool ownBody=false,loadSelf=false;
            var rigidbody=AccessTools.PropertyGetter(typeof(Unit),"rb");
            foreach(var instruction in instructions)
            {
                if(!ownBody&&(NativeVelocity!=null&&instruction.Calls(NativeVelocity)||
                               LegacyVelocity!=null&&instruction.Calls(LegacyVelocity)))
                {
                    instruction.opcode=OpCodes.Call;
                    instruction.operand=TrackedVelocity;
                }
                if(missile)
                {
                    ownBody=loadSelf&&instruction.Calls(rigidbody)||ownBody&&instruction.opcode==OpCodes.Dup;
                    loadSelf=instruction.opcode==OpCodes.Ldarg_0;
                }
                yield return instruction;
            }
        }
    }
}
