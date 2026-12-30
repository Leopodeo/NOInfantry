using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class MenuFlightSafety
    {
        private static bool awaitRelease;
        internal static bool Blocked=>SquadCommandUI.IsOpen||TransportUI.IsOpen||InfantryCargoPanel.IsOpen;
        internal static void ArmFireRelease()=>awaitRelease=true;
        internal static void ArmFor(Unit owner)
        {
            if(!Local(owner))return;ArmFireRelease();
            foreach(var station in owner.weaponStations)
            {
                if(CargoStation(station))continue;station.SalvoInProgress=false;
                foreach(var weapon in station.Weapons)CombatSafety.ReleaseTrigger(weapon);
            }
        }
        internal static bool CargoStation(WeaponStation station)
        {
            if(station==null||HookStation(station))return false;
            // Native cargo advances its index past the final mount. The empty
            // station is still cargo, including when its mount was removed.
            if(station.Cargo||station.WeaponInfo!=null&&(station.WeaponInfo.cargo||station.WeaponInfo.troops))return true;
            foreach(var weapon in station.Weapons)
                if(weapon is MountedUnit||weapon is RecoveredCargo||weapon is RescuedPilotCargo||weapon is FieldCargoWeapon||weapon is SupplyGlideStore)return true;
            return false;
        }
        private static bool HookStation(WeaponStation station)
        {
            if(station==null)return false;
            if(station.WeaponInfo!=null&&station.WeaponInfo.sling)return true;
            return station.Weapons.Exists(weapon=>weapon is SlingloadHook);
        }
        internal static bool Local(Unit owner){Aircraft a;return GameManager.GetLocalAircraft(out a)&&a!=null&&a==owner;}
        internal static bool StationFire(WeaponStation station,Unit owner)
        {
            if(!Local(owner))return true;
            bool cargo=CargoStation(station);
            if(cargo||CargoStation(F.Get<WeaponStation>(((Aircraft)owner).weaponManager,"currentWeaponStation")))ArmFor(owner);
            return !Blocked&&(cargo||!awaitRelease);
        }
        internal static bool AllowFire(bool menu,bool pressed,bool cargo=false)
        {if(menu){awaitRelease=true;return false;}if(!pressed)awaitRelease=false;return cargo||!awaitRelease;}
        internal static void ObserveFire(PilotPlayerState state,bool pressed)
        {
            var pilot=state==null?null:F.Get<Pilot>(state,"pilot");
            if(pilot==null||!Local(pilot.aircraft))return;
            if(Blocked){ArmFireRelease();return;}
            if(!pressed){awaitRelease=false;ReconDroneRack.ReleaseTrigger(pilot.aircraft);SupplyGlideStore.ReleaseTrigger(pilot.aircraft);return;}
            // Capture the gesture before native controls can change stations.
            if(CargoStation(F.Get<WeaponStation>(pilot.aircraft.weaponManager,"currentWeaponStation")))ArmFor(pilot.aircraft);
        }
        internal static bool Axes(PilotPlayerState state)
        {
            if(!Blocked)return true;
            var inputs=F.Get<ControlInputs>(state,"controlInputs");if(inputs!=null){inputs.pitch=inputs.roll=inputs.yaw=0;}
            if(FlightHud.i!=null)FlightHud.i.SetVirtualJoystick(Vector3.zero);
            F.Set(state,"pitchInput",0f);F.Set(state,"rollInput",0f);F.Set(state,"yawInput",0f);ArmFireRelease();return false;
        }
        [HarmonyPatch(typeof(PilotPlayerState),"PlayerAxisControls")]
        private static class GateAxes{private static bool Prefix(PilotPlayerState __instance)=>Axes(__instance);}
        [HarmonyPatch(typeof(PilotPlayerState),"PlayerControls")]
        private static class GateActions
        {
            private static bool Prefix(PilotPlayerState __instance)
            {
                var input=F.Get<Rewired.Player>(__instance,"player");
                if(input!=null)ObserveFire(__instance,input.GetButton("Fire"));
                if(!Blocked)return true;ArmFireRelease();return false;
            }
        }
        [HarmonyPatch(typeof(Pilot),"Fire")]
        private static class GateFire
        {
            private static bool Prefix(Pilot __instance)
            {
                Aircraft local;if(!GameManager.GetLocalAircraft(out local)||local==null||__instance.aircraft!=local)return true;
                return StationFire(F.Get<WeaponStation>(local.weaponManager,"currentWeaponStation"),local);
            }
        }
        // Gate actual manager/station dispatch too. Native salvos can resume
        // after a delay using a newly selected station, without Pilot.Fire.
        [HarmonyPatch(typeof(WeaponManager),"Fire")]
        private static class ManagerFire
        {private static bool Prefix(WeaponManager __instance)=>StationFire(F.Get<WeaponStation>(__instance,"currentWeaponStation"),F.Get<Aircraft>(__instance,"aircraft"));}
        [HarmonyPatch(typeof(WeaponStation),"LaunchMount")]
        private static class StationLaunch
        {private static bool Prefix(WeaponStation __instance,Unit __0)=>StationFire(__instance,__0);}
        [HarmonyPatch(typeof(WeaponStation),"Fire")]
        private static class StationGuns
        {private static bool Prefix(WeaponStation __instance,Unit __0)=>StationFire(__instance,__0);}
        [HarmonyPatch(typeof(WeaponManager),"FireGuns")]
        private static class LinkedGuns
        {private static bool Prefix(WeaponManager __instance)=>!Local(F.Get<Aircraft>(__instance,"aircraft"))||!Blocked&&!awaitRelease&&!CargoStation(F.Get<WeaponStation>(__instance,"currentWeaponStation"));}
        [HarmonyPatch(typeof(SlingloadHook),nameof(SlingloadHook.Fire))]
        private static class HookTrigger
        {private static bool Prefix(Unit __0,WeaponStation __3)=>StationFire(__3,__0);}
        [HarmonyPatch(typeof(MountedUnit),"Fire")]
        private static class CargoTrigger
        {
            private static void Prefix(MountedUnit __instance,Unit __0)
            {if(__instance?.definition!=null)ArmFor(__0);}
        }
    }
}
