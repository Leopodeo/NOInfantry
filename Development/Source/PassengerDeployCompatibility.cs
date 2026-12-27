using System;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Optional adapter to PlayableVehicles' existing deploy/gear UI gesture.
    // No new key polling, transport controller or changes to its native actions.
    internal static class PassengerDeployCompatibility
    {
        private static PropertyInfo sessionActive,sessionVehicle,sessionDriver,driverStatic,aiDriverActive;
        private static Type aiDriverType;
        private static Func<GroundVehicle,bool>[] reservedActions;
        private static MethodInfo radialAdd;
        private static int submittedFrame=-1;
        private static uint submittedCarrier;
        private static bool warned;

        internal static bool IsPassengerTransportKey(string key)
        {
            switch(key)
            {
                case "6x6_1_APC":case "AFV8_APC":case "Linebreaker_APC":
                case "6x6_1_IFV":case "AFV8_IFV":case "Linebreaker_IFV":return true;
                default:return false;
            }
        }

        internal static void Install(Harmony patches,Assembly assembly)
        {
            try
            {
                aiDriverType=assembly.GetType("PlayableVehicles.GroundAiDriver");
                aiDriverActive=aiDriverType?.GetProperty("Active");
                var session=assembly.GetType("PlayableVehicles.VehicleSession");
                var driver=assembly.GetType("PlayableVehicles.VehicleDriver");
                sessionActive=session?.GetProperty("IsActive");sessionVehicle=session?.GetProperty("Vehicle");sessionDriver=session?.GetProperty("Driver");
                driverStatic=driver?.GetProperty("Static");
                var action=driver==null?null:AccessTools.Method(driver,"DeployAction",Type.EmptyTypes);
                reservedActions=new[]{Predicate(assembly,"VehicleDeploy","CanDeploy"),Predicate(assembly,"Towing","IsTractor"),
                    Predicate(assembly,"Cargo","IsFlatbed"),Predicate(assembly,"FobSystem","IsFobTruck")};
                if(sessionActive?.PropertyType!=typeof(bool)||sessionVehicle?.PropertyType!=typeof(GroundVehicle)||
                   sessionDriver?.PropertyType!=driver||driverStatic?.PropertyType!=typeof(bool)||
                   action==null||action.ReturnType!=typeof(void)||action.IsStatic||Array.Exists(reservedActions,p=>p==null))
                { Warn("Compatible passenger deploy action unavailable; map dismount remains available.");return; }
                patches.Patch(action,prefix:new HarmonyMethod(typeof(PassengerDeployCompatibility),nameof(DeployPrefix)));
                Plugin.Log.LogInfo("Playable Vehicles passenger deploy key available for occupied IFV/APCs.");
                // The optional radial entry uses the third-party menu's own template
                // and item builder. Missing menu APIs never disable the key bridge.
                try
                {
                    var radial=assembly.GetType("PlayableVehicles.VehicleRadialMenu");
                    var build=radial==null?null:AccessTools.Method(radial,"BuildMain",new[]{typeof(RadialMenuMain),typeof(GroundVehicle)});
                    radialAdd=radial==null?null:AccessTools.Method(radial,"AddMain",new[]{typeof(RadialMenuAction[]),typeof(RadialMenuAction.ActionType),typeof(Func<string>),typeof(Action)});
                    if(build==null||radialAdd==null||!build.IsStatic||!radialAdd.IsStatic)return;
                    patches.Patch(build,postfix:new HarmonyMethod(typeof(PassengerDeployCompatibility),nameof(RadialPostfix)));
                }
                catch(Exception e){Warn("Optional passenger radial entry unavailable: "+e.Message);}
            }
            catch(Exception e){Warn("Optional passenger deploy key unavailable: "+e.Message);}
        }

        internal static bool NativeDriveReplaced(GroundVehicle vehicle)
        {
            // PV owns the movement behaviour both before the player takes over
            // (its attached active AI driver) and during its registered player session.
            // Do not infer this from GroundVehicle.enabled alone.
            if(vehicle==null)return false;
            if(ModCompatibility.PlayerDriving(vehicle))return true;
            if(aiDriverType==null||aiDriverActive?.PropertyType!=typeof(bool))return false;
            try
            {
                var replacement=vehicle.GetComponent(aiDriverType) as MonoBehaviour;
                return replacement!=null&&replacement.isActiveAndEnabled&&(bool)aiDriverActive.GetValue(replacement);
            }
            catch{return false;}
        }

        private static Func<GroundVehicle,bool> Predicate(Assembly asm,string type,string method)
        {
            var owner=asm.GetType("PlayableVehicles."+type);
            var info=owner==null?null:AccessTools.Method(owner,method,new[]{typeof(GroundVehicle)});
            return info!=null&&info.IsStatic&&info.ReturnType==typeof(bool)?(Func<GroundVehicle,bool>)info.CreateDelegate(typeof(Func<GroundVehicle,bool>)):null;
        }

        private static bool TryCarrier(object driver,out GroundVehicle carrier)
        {
            carrier=null;
            if(driver==null||sessionActive==null||!(bool)sessionActive.GetValue(null)||
               !ReferenceEquals(driver,sessionDriver.GetValue(null))||(bool)driverStatic.GetValue(driver))return false;
            var unit=sessionVehicle.GetValue(null) as GroundVehicle;
            if(unit==null||unit.disabled||unit.IsSlung()||!IsPassengerTransportKey(unit.definition?.jsonKey)||
               GroundTransport.Capacity(unit.definition)<=0)return false;
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||unit.HQ.Value!=player.HQ||NetworkManagerNuclearOption.i==null)return false;
            var squad=GroundTransport.Passenger(unit);
            if(squad==null||squad.Mode!=SquadMode.Carried||!SquadOwnership.CanCommand(squad,player))return false;
            foreach(var predicate in reservedActions)if(predicate(unit))return false;
            carrier=unit;return true;
        }

        static bool DeployPrefix(object __instance)
        {
            GroundVehicle carrier;
            try{if(!TryCarrier(__instance,out carrier))return true;}
            catch(Exception e){Warn("Passenger deploy eligibility unavailable: "+e.Message);return true;}
            Submit(carrier);return false;
        }

        static void RadialPostfix(RadialMenuMain __0,GroundVehicle __1)
        {
            try
            {
                var driver=sessionDriver?.GetValue(null);
                if(__0==null||!TryCarrier(driver,out var carrier)||carrier!=__1||radialAdd==null)return;
                var templates=F.Get<RadialMenuAction[]>(__0,"actionsMain");if(templates==null)return;
                Func<string> label=()=>"Deploy infantry";
                Action run=()=>
                {
                    try{if(TryCarrier(driver,out var current)&&current==carrier)Submit(current);}
                    catch(Exception e){Warn("Passenger radial action unavailable: "+e.Message);}
                };
                radialAdd.Invoke(null,new object[]{templates,RadialMenuAction.ActionType.Gear,label,run});
            }
            catch(Exception e){Warn("Passenger radial entry unavailable: "+e.Message);}
        }

        private static void Submit(GroundVehicle carrier)
        {
            uint id=carrier.persistentID.Id;
            if(id==0||submittedFrame==Time.frameCount&&submittedCarrier==id)return;
            submittedFrame=Time.frameCount;submittedCarrier=id;
            try{NativeInfantryPage.SubmitGroundTransport(MapOrderReceipt.DismountTransport,new[]{id});}
            catch(Exception e){Warn("Passenger dismount request failed: "+e.Message);TransportUI.Notice("Use the map dismount action to unload infantry.");}
        }

        private static void Warn(string message)
        {
            if(warned)return;warned=true;Plugin.Log.LogWarning(message);
        }
    }
}
