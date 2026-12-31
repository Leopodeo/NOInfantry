using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class JumpPlan
    {
        internal byte Mode; // 0 standard, 1 HALO, 2 HAHO
        internal bool HasLZ;
        internal GlobalPosition LZ;
    }
    internal static class ParachutePlan
    {
        private static readonly Dictionary<uint,JumpPlan> plans=new Dictionary<uint,JumpPlan>();
        internal const byte MarkLandingZone=3;
        private static Aircraft marking;
        private static float suppressUntil;
        internal static bool Capable(TeamSpec s){return s!=null&&(s.Key=="GREEN_LIGHT"||s.Key=="PARATROOPER"||s.Key=="MORTAR"||s.Key=="PARA_AA"||s.Key=="PARA_AT"||s.Key=="PARA_SUPPLY"||s.Key=="PARA_CANNON120");}
        internal static JumpPlan For(Aircraft a)
        {JumpPlan p;return a!=null&&plans.TryGetValue(a.persistentID.Id,out p)?p:new JumpPlan();}
        internal static string Name(byte mode){return mode==1?"HALO":mode==2?"HAHO":"STANDARD";}
        internal static void Reset(){plans.Clear();marking=null;suppressUntil=0;TeamLandingZones.Reset();CommandLandingZones.Reset();NativeLandingZoneMarkers.Reset();}
        internal static bool LandingZone(GlobalPosition requested,out GlobalPosition result)
        {
            result=default(GlobalPosition);if(!Finite(requested.x)||!Finite(requested.y)||!Finite(requested.z)||Plugin.InfantrySlopeLimit==null)return false;var p=requested.ToLocalPosition();
            if(float.IsNaN(p.x)||float.IsNaN(p.y)||float.IsNaN(p.z)||float.IsInfinity(p.x)||float.IsInfinity(p.y)||float.IsInfinity(p.z))return false;
            RaycastHit hit;
            if(!Physics.Raycast(new Vector3(p.x,Datum.LocalSeaY+30000,p.z),Vector3.down,out hit,60000,WalkSurface.Mask,QueryTriggerInteraction.Ignore)||
               hit.point.y<Datum.LocalSeaY||WalkSurface.Owner(hit.collider) is Building||hit.normal.y<Mathf.Cos(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad))return false;
            var feet=hit.point+Vector3.up*.04f;if(!WalkSurface.Free(feet,null,null))return false;result=feet.ToGlobalPosition();return true;
        }
        internal static string Set(Aircraft a,byte mode,bool hasLZ,GlobalPosition lz,bool preserveTeamPlans=false)
        {
            if (mode==MarkLandingZone && hasLZ) mode=1;
            if (a==null || a.disabled || !Transport.Supported(a.definition) || mode>2)
                return "Paratrooper jump plan unavailable.";
            GlobalPosition supported=default(GlobalPosition);
            if(hasLZ&&!LandingZone(lz,out supported))return "Choose clear, walkable land for the paratrooper LZ.";
            // Explicit team assignments persist across active-LZ changes; unassigned cargo uses this plan.
            plans[a.persistentID.Id]=new JumpPlan{Mode=mode,HasLZ=hasLZ,LZ=supported};
            return "Next jump: "+Name(mode)+(hasLZ?" to the marked landing zone.":". No landing zone marked.");
        }
        private static byte[] Bytes(Aircraft a,byte mode,bool hasLZ,GlobalPosition lz)
        {using(var s=new MemoryStream())using(var w=new BinaryWriter(s)){w.Write(a.persistentID.Id);w.Write(mode);w.Write(hasLZ);w.Write(lz.x);w.Write(lz.y);w.Write(lz.z);return s.ToArray();}}
        private static bool Decode(byte[] data,out uint id,out byte mode,out bool hasLZ,out GlobalPosition lz)
        {
            id=0;mode=0;hasLZ=false;lz=default(GlobalPosition);if(data==null||data.Length!=18)return false;
            using(var s=new MemoryStream(data))using(var r=new BinaryReader(s))
            {id=r.ReadUInt32();mode=r.ReadByte();hasLZ=r.ReadBoolean();var x=r.ReadSingle();var y=r.ReadSingle();var z=r.ReadSingle();if(mode>MarkLandingZone||!Finite(x)||!Finite(y)||!Finite(z))return false;lz=new GlobalPosition(x,y,z);return true;}
        }
        private static bool Finite(float f){return !float.IsNaN(f)&&!float.IsInfinity(f)&&Mathf.Abs(f)<10000000;}
        internal static bool Request(Aircraft a,byte mode,bool hasLZ,GlobalPosition lz)
        {
            if(a==null||a.disabled||!a.persistentID.IsValid||!Transport.Supported(a.definition)||!NetworkManagerNuclearOption.IsLoaded)return false;
            var net=NetworkManagerNuclearOption.i;
            if(net==null)return false;
            if(net.Server!=null&&net.Server.Active){TransportUI.NoticeFor(a,Set(a,mode,hasLZ,lz));return true;}
            if(net.Client==null||!net.Client.Active)return false;
            net.Client.Send(new InfantryPacket{Kind=16,Data=Bytes(a,mode,hasLZ,lz)},Channel.Reliable);return true;
        }
        internal static void Server(INetworkPlayer sender,Player player,byte[] data)
        {
            uint id;byte mode;bool has;GlobalPosition lz;
            if(!Decode(data,out id,out mode,out has,out lz)||player==null||player.Aircraft==null||player.Aircraft.persistentID.Id!=id)return;
            var a=player.Aircraft;var message=Set(a,mode,has,lz);var p=For(a);
            sender.Send(new InfantryPacket{Kind=17,Data=Bytes(a,p.Mode,p.HasLZ,p.LZ)},Channel.Reliable);
            SquadNet.ReplyAircraft(sender,a,message);
        }
        internal static void Mirror(byte[] data)
        {uint id;byte mode;bool has;GlobalPosition lz;if(Decode(data,out id,out mode,out has,out lz)&&mode<=2){plans[id]=new JumpPlan{Mode=mode,HasLZ=has,LZ=lz};}}
        internal static void Cycle(Aircraft a){var p=For(a);Request(a,(byte)((p.Mode+1)%3),p.HasLZ,p.LZ);}
        internal static void Mark(Aircraft a)
        {
            if(!MissionManager.IsRunning||a==null||a.disabled||!Transport.Supported(a.definition)||DynamicMap.i==null){TransportUI.Notice("Open the tactical map in a running mission first.");return;}
            marking=a;DynamicMap.i.Maximize();TransportUI.Notice("PARATROOPER LZ: Ctrl + left-click clear land to replace the native-map LZ. Press the LZ shortcut over its marker to delete it. Esc cancels.");
        }
        internal static void Tick(){if(!MissionManager.IsRunning||marking!=null&&(marking.disabled||Input.GetKeyDown(KeyCode.Escape)||!DynamicMap.mapMaximized))marking=null;}
        internal static string NativeMapMark(DynamicMap map,GlobalPosition point,Vector2 screenPoint)
        {
            int zoneId;
            if(NativeLandingZoneMarkers.Hovered(map,screenPoint,out zoneId))
            {CommandLandingZones.Remove(zoneId);NativeLandingZoneMarkers.Refresh(map);return "LZ removed. Troops already in flight keep their landing plan.";}
            var result=CommandLandingZones.MarkNative(point);NativeLandingZoneMarkers.Refresh(map);return result;
        }
        internal static bool MapInput(DynamicMap map)
        {
            if(map==null||!MissionManager.IsRunning)return true;
            if(IndirectMapInput.ConsumedFrame==Time.frameCount||NativeInfantryPage.BlocksScreenPoint(Input.mousePosition))return false;
            if(Time.unscaledTime<suppressUntil)return false;
            if(Plugin.MarkLZShortcut!=null&&Plugin.MarkLZShortcut.Value.IsDown())
            {
                Aircraft aircraft;GlobalPosition cursor;
                if(GameManager.GetLocalAircraft(out aircraft)&&aircraft!=null&&Transport.Supported(aircraft.definition)&&map.TryGetCursorCoordinates(out cursor))
                {marking=null;suppressUntil=Time.unscaledTime+.25f;TransportUI.Notice(NativeMapMark(map,cursor,Input.mousePosition));return false;}
            }
            if(marking==null||!Input.GetMouseButtonDown(0)||!(Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl)))return true;
            GlobalPosition point;if(!map.TryGetCursorCoordinates(out point))return true;
            marking=null;suppressUntil=Time.unscaledTime+.25f;TransportUI.Notice(CommandLandingZones.MarkNative(point));NativeLandingZoneMarkers.Refresh(map);return false;
        }
    }
    [HarmonyPatch(typeof(DynamicMap),"MapControls")]
    internal static class ParatrooperMapMark
    {private static bool Prefix(DynamicMap __instance){return ParachutePlan.MapInput(__instance);}}
}

