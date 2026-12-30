using System;
using System.Collections;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.MapCrewOrders {
internal static class CrewOrders {
    const string AddonId="leo.no.infantry.mapcreworders";
    const string InfantryId="leo.no.infantry";
    const byte AssignCrew=1;
    const string Ns="NOInfantry.Squads.";
    static MethodInfo f7Crew, nativeSelection, iconAt, request, nativeTool, blocks, f7Open, aliveCount;
    static FieldInfo squadVehicle, squadMode, initialized, selectedIcons;
    static Type fieldType;
    static object onGround;
    static BepInEx.Logging.ManualLogSource log;
    static Harmony harmony;
    static bool failed;

    internal static void Install(BepInEx.Logging.ManualLogSource logger) {
        log=logger; failed=false;
        try {
            var a=typeof(CrewOrders).Assembly;
            var squad=a.GetType(Ns+"Squad",true);
            var menu=a.GetType(Ns+"SquadCommandUI",true);
            var native=a.GetType(Ns+"NativeInfantryPage",true);
            fieldType=a.GetType(Ns+"FieldWeapon",true);
            f7Crew=Method(menu,"SelectedCrew",Type.EmptyTypes);
            f7Open=Method(menu,"get_IsOpen",Type.EmptyTypes);
            nativeSelection=Method(native,"Selection",new[]{typeof(DynamicMap)});
            nativeTool=Method(native,"get_HasActiveTool",Type.EmptyTypes);
            blocks=Method(native,"BlocksScreenPoint",new[]{typeof(Vector2)});
            iconAt=Method(a.GetType(Ns+"IndirectMapInput",true),"IconAt",new[]{typeof(DynamicMap),typeof(Vector2),typeof(Func<Unit,bool>)});
            request=Method(a.GetType(Ns+"FieldEmplacements",true),"Request",new[]{typeof(byte),squad,typeof(uint),typeof(GlobalPosition),typeof(byte)});
            aliveCount=Method(squad,"get_AliveCount",Type.EmptyTypes);
            squadVehicle=Field(squad,"Vehicle");
            squadMode=Field(squad,"Mode");
            initialized=Field(squad,"Initialized");
            selectedIcons=Field(typeof(DynamicMap),"selectedIcons");
            onGround=Enum.Parse(squadMode.FieldType,"Ground");
            var f7=Method(menu,"RightClickOrder",new[]{typeof(FactionHQ),typeof(GlobalPosition),typeof(uint),typeof(bool)});
            var map=Method(typeof(DynamicMap),"MapControls",Type.EmptyTypes);
            harmony=new Harmony(AddonId);
            harmony.Patch(f7,prefix:new HarmonyMethod(typeof(CrewOrders),nameof(BeforeF7)));
            harmony.Patch(map,prefix:new HarmonyMethod(typeof(CrewOrders),nameof(BeforeNative)) {
                priority=Priority.First+50,before=new[]{InfantryId}
            });
            log.LogInfo("Right-click crew orders available on the native and F7 maps.");
        } catch(Exception e) {
            harmony?.UnpatchSelf();
            log.LogError("Crew orders disabled: "+e.Message);
        }
    }

    internal static void Uninstall() {harmony?.UnpatchSelf();harmony=null;}
    static MethodInfo Method(Type t,string n,Type[] sig) {
        return AccessTools.DeclaredMethod(t,n,sig)??throw new MissingMethodException(t.FullName,n);
    }
    static FieldInfo Field(Type t,string n) {
        return AccessTools.Field(t,n)??throw new MissingFieldException(t.FullName,n);
    }

    static bool FriendlyField(Unit unit,FactionHQ faction) {
        return unit!=null && !unit.disabled && unit.HQ.Value==faction &&
            unit.persistentID.IsValid && unit.GetComponent(fieldType)!=null;
    }

    static bool Dispatch(Component squad,uint id,FactionHQ faction) {
        if(squad==null||id==0||faction==null||
           !new PersistentID{Id=id}.TryGetUnit(out var unit)||!FriendlyField(unit,faction)) return false;
        var vehicle=squadVehicle.GetValue(squad) as Unit;
        if(vehicle==null||vehicle.disabled||vehicle.HQ.Value!=faction||!(bool)initialized.GetValue(squad)||
           !Equals(onGround,squadMode.GetValue(squad))||(int)aliveCount.Invoke(squad,null)==0)
            return false;
        // Reuse the stock infantry request and its existing authoritative validation.
        // The normal host path decides crew count, availability and whether the order is possible.
        request.Invoke(null,new object[]{AssignCrew,squad,id,default(GlobalPosition),(byte)0});
        return true;
    }

    static bool Fail(Exception e) {
        failed=true;
        log?.LogWarning("Crew shortcut disabled, normal map controls unchanged: "+(e.InnerException??e).Message);
        return true;
    }

    static bool BeforeF7(object __instance,FactionHQ __0,uint __2,bool __3) {
        if(failed||__3||__2==0||!MissionManager.IsRunning||GameManager.gameState==GameState.Editor)return true;
        try {
            return !Dispatch(f7Crew.Invoke(__instance,null) as Component,__2,__0);
        } catch(Exception e){return Fail(e);}
    }

    static bool BeforeNative(DynamicMap __instance) {
        if(failed||__instance==null||!DynamicMap.mapMaximized||!MissionManager.IsRunning||
           GameManager.gameState==GameState.Editor||!Input.GetMouseButtonDown(1)||
           Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift))return true;
        try {
            if((bool)f7Open.Invoke(null,null)||(bool)nativeTool.Invoke(null,null)||
               (bool)blocks.Invoke(null,new object[]{(Vector2)Input.mousePosition})||
               !__instance.TryGetCursorCoordinates(out _)||
               !GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return true;
            if(!(selectedIcons.GetValue(__instance) is IList selection)||selection.Count!=1)return true;
            var squads=nativeSelection.Invoke(null,new object[]{__instance}) as Array;
            if(squads==null||squads.Length!=1)return true;
            Func<Unit,bool> eligible=unit=>FriendlyField(unit,player.HQ);
            uint target=(uint)iconAt.Invoke(null,new object[]{__instance,(Vector2)Input.mousePosition,eligible});
            return !Dispatch(squads.GetValue(0) as Component,target,player.HQ);
        } catch(Exception e){return Fail(e);}
    }
}
}
