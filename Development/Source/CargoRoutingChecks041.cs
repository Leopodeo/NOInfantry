using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class CargoRoutingChecks041
    {
        private static WeaponStation watched;private static int launches;
        private static bool Launch(WeaponStation __instance){if(__instance!=watched)return true;launches++;return false;}
        internal static void Run(Aircraft aircraft,MountedUnit cargo,Unit target)
        {
            var manager=aircraft.weaponManager;watched=F.Get<WeaponStation>(cargo,"weaponStation");
            var oldStation=F.Get<WeaponStation>(manager,"currentWeaponStation");var oldTargets=F.Get<List<Unit>>(manager,"targetList");var oldInfo=watched.WeaponInfo;
            var info=UnityEngine.Object.Instantiate(oldInfo);info.fireInterval=.4f;info.gun=false;info.sling=false;watched.WeaponInfo=info;
            var targets=new List<Unit>{target,target};F.Set(manager,"targetList",targets);F.Set(manager,"currentWeaponStation",watched);watched.SalvoInProgress=false;launches=0;
            var patch=new Harmony("NOInfantry.CargoRouting041Fixture");patch.Patch(AccessTools.Method(typeof(WeaponStation),"LaunchMount"),prefix:new HarmonyMethod(typeof(CargoRoutingChecks041),nameof(Launch)));
            try
            {
                MenuFlightSafety.ArmFireRelease();
                if(!MenuFlightSafety.AllowFire(false,true,true))throw new Exception("Held trigger still blocks cargo");
                manager.Fire();manager.Fire();
                if(launches!=2||watched.SalvoInProgress||F.Get<List<Unit>>(manager,"targetList")!=targets||targets.Count!=2)throw new Exception("Native cargo path started a target salvo, blocked repeated release, or changed player targets. launches="+launches+" ready="+watched.Ready()+" safety="+watched.SafetyIsOn(aircraft));
                if(MenuFlightSafety.AllowFire(false,true,false)||!MenuFlightSafety.AllowFire(false,true,true))throw new Exception("Cargo/combat spillover isolation failed");
                if(!MenuFlightSafety.AllowFire(false,false,false)||!MenuFlightSafety.AllowFire(false,true,false))throw new Exception("Intentional combat fire did not recover on next press");
                System.IO.File.AppendAllText(System.IO.Path.Combine(BepInEx.Paths.GameRootPath,"map038.txt"),"PASS041 native WeaponManager.Fire invoked twice with two locked targets: one cargo LaunchMount per invocation, no salvo, exact target-list restoration. Fixture intercepted terminal LaunchMount only; cargo hold allowed, combat spillover blocked.\n");
            }
            finally{patch.UnpatchSelf();watched.WeaponInfo=oldInfo;F.Set(manager,"targetList",oldTargets);F.Set(manager,"currentWeaponStation",oldStation);UnityEngine.Object.Destroy(info);watched=null;}
        }
    }
}
