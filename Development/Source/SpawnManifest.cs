using System;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class SpawnManifest
    {
        private static AircraftDefinition expected;
        private static string requested;
        private static int requestedSquads;
        private static int Count(Loadout value)
        {
            int n=0;
            if(value?.mounts!=null)
                foreach(var m in value.mounts)
                    if(Catalog.InfantryMount(m.WeaponMount))n++;
            return n;
        }
        private static float expiry;
        private static Aircraft previous;
        internal static string Describe(Loadout value)
        {
            if(value==null)return "<null>";
            return string.Join(" ",value.mounts.Select((m,i)=>m.WeaponMount==null?null:
                i+"="+m.WeaponMount.jsonKey+(m.CargoLoad?.CarriedUnits?.Count>0?
                "("+string.Join(",",m.CargoLoad.CarriedUnits)+")":"")).Where(x=>x!=null));
        }

        // Fly reads the dropdowns before disabling the editor. Flush staged edits first.
        internal static void CommitBeforeFly(AircraftSelectionMenu menu)
        {
            if(menu==null)return;
            var selector=F.Get<LoadoutSelector>(menu,"loadoutSelector");
            if(selector!=null)selector.GetComponent<InfantryCargoPanel>()?.CommitPendingForSpawn();
        }

        [HarmonyPatch(typeof(AircraftSelectionMenu),"FlyAircraftAsync")]
        private static class BeforeFly
        {
            static void Prefix(AircraftSelectionMenu __instance)=>CommitBeforeFly(__instance);
        }

        [HarmonyPatch(typeof(Spawner),"RequestSpawnAtAirbase")]
        private static class Outgoing
        {
            [HarmonyPriority(Priority.Last)]
            static void Prefix(AircraftDefinition __1,ref Loadout __3)
            {
                expected=null;
                if(__1==null||__3==null||!Transport.Supported(__1))return;
                __3=TransportSession.Complete(__1.unitPrefab?.GetComponent<Aircraft>()?.weaponManager?.hardpointSets,__3);
                GameManager.GetLocalAircraft(out previous);
                requested=Describe(__3);
                requestedSquads=Count(__3);
                Debug.Log("[NOInfantry MP1] request "+__1.jsonKey+" slots="+__3.mounts.Count+" "+requested);
                expiry=Time.unscaledTime+180f;
                expected=__1;
            }
        }

        [HarmonyPatch(typeof(Aircraft),"OnStartClient")]
        private static class Incoming
        {
            static void Prefix(Aircraft __instance)
            {
                if(expected!=null&&__instance.definition==expected)
                    Debug.Log("[NOInfantry MP1] incoming "+__instance.persistentID.Id+" "+Describe(__instance.loadout));
            }
        }

        internal static void Tick()
        {
            if(expected==null)return;
            if(Time.unscaledTime>expiry){expected=null;return;}
            if(!GameManager.GetLocalAircraft(out var current)||current==null||current==previous||
               current.definition!=expected||current.loadout==null||current.loadout.mounts.Count==0)return;
            expected=null;
            string received=Describe(current.loadout);
            Debug.Log("[NOInfantry MP1] assigned "+current.persistentID.Id+" "+received);
            if(received==requested)return;
            int loaded=Count(current.loadout);
            if(loaded<requestedSquads)
            {
                string reason="Check available seats and bay cargo.";
                if(!TransportSession.AwaitingHost)
                {
                    var bays=CargoBayOccupancy.ForLoadout(current);
                    int seats=CargoBayOccupancy.MaxInfantry(current,bays);
                    reason=seats==0?"No free infantry seats. Check bay cargo.":
                        seats+" infantry seats available. Check cargo before your next sortie.";
                }
                TransportUI.NoticeFor(current,"Loaded "+loaded+" of "+requestedSquads+" squads. "+reason);
            }
            else TransportUI.Notice("Spawn loadout differs from your selection. See Player.log [NOInfantry MP1].");
        }
    }
}
