using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace NOInfantry.Squads
{
    // GetNextCargo is used by WeaponManager.ReturnWeapons during a pilot's
    // normal return to inventory as well as by the cockpit. In 0.35.4 its
    // foreach casts every Weapon to UnitCargo even on a mixed station. A
    // passenger record is a live unit, not an inventory item. A cast here
    // can interrupt EjectionSequence after the pilot has already left.
    [HarmonyPatch(typeof(WeaponStation),nameof(WeaponStation.GetNextCargo))]
    internal static class CargoInventoryLookup
    {
        [HarmonyPriority(Priority.Last)]
        private static bool Prefix(WeaponStation __instance,ref UnitCargo __result)
        {
            if(!__instance.Cargo)return true;
            var mounts=__instance.Weapons;
            if(mounts!=null)
            {
                for(int i=0;i<mounts.Count;i++)
                {
                    if(mounts[i] is UnitCargo native && native!=null)continue;
                    // Preserve native iteration order and its loaded/attached
                    // eligibility. Do not remove entries, renumber stations,
                    // refund virtual cargo or bypass any part of aircraft exit.
                    for(int j=0;j<mounts.Count;j++)
                        if(mounts[j] is UnitCargo real && real!=null &&
                            real.GetAmmoLoaded()>0 && real.IsAttached())
                        {
                            __result=real;
                            return false;
                        }
                    __result=null;
                    return false;
                }
                // A normal stock cargo station still uses the original getter.
                return true;
            }
            __result=null;
            return false;
        }
    }

    // Only the UI may resolve non-inventory passengers and equipment.
    // The native inventory getter above intentionally returns UnitCargo only.
    [HarmonyPatch]
    internal static class RecoveredPassengerReadout0911
    {
        internal static UnitDefinition DisplayDefinition(WeaponStation station)
        {
            if(station==null||!station.Cargo||station.Weapons==null)return null;
            foreach(var entry in station.Weapons)
            {
                if(entry==null)continue;
                if(entry is RecoveredCargo recovered && recovered.Available)
                    return recovered.Squad.Vehicle.definition;
                if(entry is RescuedPilotCargo rescued && rescued.DisplayDefinition!=null)
                    return rescued.DisplayDefinition;
                if(entry is FieldCargoWeapon hold && hold.DisplayDefinition!=null)
                    return hold.DisplayDefinition;
                if(entry is UnitCargo native && native.GetAmmoLoaded()>0 && native.IsAttached())
                    return native.shownDefinition;
            }
            return null;
        }
        static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(WeaponStatus),"UpdateDisplay",new[]{typeof(WeaponStation)});
            yield return AccessTools.Method(AccessTools.TypeByName("NuclearOption.PhysicalHUD.PhysicalWeaponIndicator"),"RefreshStationVisuals");
            yield return AccessTools.Method(typeof(RadialMenuAction),"RefreshCargo");
            yield return AccessTools.Method(typeof(WeaponCMStatus),"RefreshStation");
        }
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod)
        {
            var code=instructions.ToList();
            var getter=AccessTools.Method(typeof(WeaponStation),"GetNextCargo");
            var shown=AccessTools.Field(typeof(UnitCargo),"shownDefinition");
            for(int i=0;i+6<code.Count;i++)
            {
                // cargo?.shownDefinition is exactly call, dup, brtrue, pop,
                // ldnull, br, ldfld in the supported build. Preserve the
                // original stack type (UnitDefinition), without changing any
                // downstream rendering or native station selection.
                if(!code[i].Calls(getter)||code[i+1].opcode!=OpCodes.Dup||
                   (code[i+2].opcode!=OpCodes.Brtrue&&code[i+2].opcode!=OpCodes.Brtrue_S)||
                   code[i+3].opcode!=OpCodes.Pop||code[i+4].opcode!=OpCodes.Ldnull||
                   (code[i+5].opcode!=OpCodes.Br&&code[i+5].opcode!=OpCodes.Br_S)||
                   code[i+6].opcode!=OpCodes.Ldfld||!Equals(code[i+6].operand,shown))continue;
                // Refuse to remove any exception-block boundary or unexpected
                // external branch target. All removed labels belong to this
                // null-safe expression in the current native build.
                if(code.Skip(i+1).Take(6).Any(c=>c.blocks.Count!=0))break;
                var interior=new HashSet<Label>(code.Skip(i+1).Take(6).SelectMany(c=>c.labels));
                if(code.Where((c,j)=>j<i||j>i+6).Any(c=>c.operand is Label l&&interior.Contains(l)||c.operand is Label[] ls&&ls.Any(interior.Contains)))break;
                code[i].opcode=OpCodes.Call;
                code[i].operand=AccessTools.Method(typeof(RecoveredPassengerReadout0911),nameof(DisplayDefinition));
                code.RemoveRange(i+1,6);
                Plugin.Log.LogInfo("Passenger cargo display adapter: "+__originalMethod.DeclaringType.Name+"."+__originalMethod.Name);
                return code;
            }
            Plugin.Log.LogWarning("Passenger cargo display adapter: unsupported native expression in "+__originalMethod.Name);
            return code;
        }
    }
}
