using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class NativeDroneOrders
    {
        internal static DroneFlight[] Selection(DynamicMap map,FactionHQ faction)
        {
            if(map==null||faction==null)return Array.Empty<DroneFlight>();
            var icons=F.Get<List<MapIcon>>(map,"selectedIcons");
            if(icons==null||icons.Count==0)return Array.Empty<DroneFlight>();
            var drones=new List<DroneFlight>();
            foreach(var icon in icons)
            {
                if(icon is UnitMapIcon marker&&marker.unit is Unit unit&&!unit.disabled&&
                    ReconDroneAirframe.Is(unit)&&ReconDrones.TryGet(unit.persistentID.Id,faction,out var drone))
                    drones.Add(drone);
            }
            return drones.ToArray();
        }

        internal static bool Dispatch(DynamicMap map,GlobalPosition at,Vector2 screen,bool waypoint)
        {
            if(!DynamicMap.mapMaximized||SquadCommandUI.IsOpen||NativeInfantryPage.HasActiveTool||NativeInfantryPage.BlocksScreenPoint(screen)||
                !GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return false;
            var selected=Selection(map,player.HQ);
            if(selected.Length==0)return false;
            var ids=selected.Select(drone=>drone.Id).ToArray();
            uint target=waypoint?0:IndirectMapInput.IconAt(map,screen,unit=>
                !ids.Contains(unit.persistentID.Id)&&DroneStrike.ReportedTarget(player.HQ,unit.persistentID.Id)!=null);
            Issue(player.HQ,ids,at,target,waypoint);
            return true;
        }

        internal static void Issue(FactionHQ faction,uint[] ids,GlobalPosition at,uint target,bool waypoint)
        {
            if(!waypoint&&target!=0)
                DroneNetwork.RequestStrike(faction,ids,target);
            else
                DroneNetwork.Request(faction,ids,at,waypoint);
        }

        [HarmonyPatch(typeof(DynamicMap),"MapControls")]
        private static class MapControls
        {
            [HarmonyPriority(Priority.High)]
            private static bool Prefix(DynamicMap __instance)
            {
                if(!Input.GetMouseButtonDown(1)||!__instance.TryGetCursorCoordinates(out var point))return true;
                bool waypoint=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
                return !Dispatch(__instance,point,Input.mousePosition,waypoint);
            }
        }
    }
}
