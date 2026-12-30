using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    internal static partial class VcsFollow
    {
        // Pickup consent lets the carrier crew operate the ramp. It does
        // not let them break another player's rally with a manual move.
        static bool ReservedPickup(Squad s,Player p)=>p&&s&&s.Server&&s.GroundPickupCarrier&&
            !VcsTransport.CanOrderPassengers(s,p);

        [HarmonyPatch(typeof(NavigationPolicy),nameof(NavigationPolicy.Allow))]
        internal static class NativeDestination
        {
            // The core checks Allow before changing the cached UnitCommand
            // and again before committing the actual ground movement.
            internal static void Postfix(Squad __0,Player __1,ref bool __result)
            {
                if(__result&&ReservedPickup(__0,__1))__result=false;
            }
        }

        // Global Hold and Objective Navigation bypass the individual move
        // handlers. Filter the core's authorized selection before its loop
        // so protected passengers are neither changed nor counted.
        [HarmonyPatch(typeof(NavigationPolicy),nameof(NavigationPolicy.Apply))]
        internal static class NativePolicy
        {
            static IEnumerable<Squad> ForCaller(IEnumerable<Squad> selected,Player caller)
            {
                foreach(var s in selected)
                    if(!ReservedPickup(s,caller))yield return s;
            }

            internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                foreach(var op in instructions)
                {
                    yield return op;
                    if(op.opcode!=OpCodes.Call||!(op.operand is MethodInfo m)||m.DeclaringType!=typeof(Enumerable)||
                       m.Name!=nameof(Enumerable.Where)||m.ReturnType!=typeof(IEnumerable<Squad>))continue;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(NativePolicy),nameof(ForCaller)));
                }
            }
        }

        // Both the native waypoint tool and the legacy F7 request reach this
        // overload. A temporary chase point must never become the first leg
        // of a queued route. Authorized replacements use the native behavior.
        [HarmonyPatch]
        internal static class NativeWaypoints
        {
            static MethodBase TargetMethod()=>AccessTools.DeclaredMethod(typeof(MapRoutes),nameof(MapRoutes.Apply),
                new[]{typeof(Player),typeof(byte[]),typeof(int).MakeByRefType()});

            internal static bool Prefix(Player __0,ref byte[] __1,ref int __2,ref string __result)
            {
                var data=__1;
                if(!__0||!__0.HQ||data==null||data.Length<19||data[0]>1)return true;
                int count=BitConverter.ToUInt16(data,13);
                if(count<1||count>256||data.Length!=15+4*count)return true;
                bool checkedGround=false,full=false;
                int skipped=0;
                byte[] filtered=null;
                for(int at=15;at<data.Length;at+=4)
                {
                    uint id=BitConverter.ToUInt32(data,at);
                    if(id==0||!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.disabled||
                        !unit.TryGetComponent<Squad>(out var s)||!s.Server||!Squad.Live.Contains(s)||
                        !s.GroundPickupCarrier&&(data[0]==0||orders.Count==0||!Active(s))||
                        !SquadOwnership.CanCommand(s,__0))continue;
                    if(s.GroundPickupCarrier)
                    {
                        if(!ReservedPickup(s,__0))continue;
                    }
                    else if(VcsLink.Controls(__0,s))
                    {
                        // Reject a bad point before touching any saved route.
                        // Only the first matching append needs a terrain probe.
                        if(!checkedGround)
                        {
                            var mark=new GlobalPosition(BitConverter.ToSingle(data,1),BitConverter.ToSingle(data,5),
                                BitConverter.ToSingle(data,9));
                            if(!MapRoutes.Finite(mark.x)||!MapRoutes.Finite(mark.y)||!MapRoutes.Finite(mark.z)||
                                !SquadCommandUI.TryMapGround(mark,out _))return true;
                            checkedGround=true;
                        }
                        if(ResumeForQueue(s))continue;
                        full=true;
                    }
                    // Keep the original request and receipt count. Zero is
                    // never a live unit ID, so the core can process the rest
                    // of a mixed selection with its usual spacing and limits.
                    filtered??=(byte[])data.Clone();
                    Array.Clear(filtered,at,4);skipped++;
                }
                if(skipped==0)return true;
                if(skipped<count){__1=filtered;return true;}
                __2=0;
                __result=full?"Route already has 16 points.":"Squad reserved for another player.";
                return false;
            }
        }
    }
}
