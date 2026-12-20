using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class PrimroseChecks043
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"primrose043.txt"),text+"\n");Plugin.Log.LogInfo("PRIMROSE043 "+text);}
        internal static async UniTask Run(Player player,FactionHQ own,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"primrose043.txt"),"Optional installed P2201.0.2 native payload integration; ordinary player/remote acceptance separate.\n");
            var definition=Encyclopedia.i.aircraft.FirstOrDefault(PrimroseCompatibility.Is);Check(definition!=null,"Installed P220 blueprint did not load");
            AccessTools.Field(typeof(PrimroseCompatibility),"next").SetValue(null,0f);PrimroseCompatibility.Tick();
            Check(Transport.Supported(definition),"P220 payload adapter did not register");
            var prefab=definition.unitPrefab.GetComponent<Aircraft>();Check(prefab.weaponManager.hardpointSets.Length<=TransportLoadoutBounds.Limit,"P220 loadout exceeds native serializer");
            Check(prefab.weaponManager.hardpointSets.Count(PrimroseCompatibility.Bay)==2&&PrimroseCompatibility.Doors(prefab).Length==2,"Adapter did not find both real native bays/doors");
            var loadout=new Loadout();int mounted=0;
            foreach(var set in prefab.weaponManager.hardpointSets)
            {var mount=mounted<2&&PrimroseCompatibility.Bay(set)?Catalog.CargoMounts[13]:null;loadout.WeaponSlots().Add(mount);if(mount!=null)mounted++;}
            Check(mounted==2,"Both P220 payload bays not selectable");
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),new Vector3(0,y+700,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"P220 airborne payloads",1,1);
            carrier.HQ.Value=own;UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            await UniTask.Delay(180);
            try{carrier.weaponManager.InitializeWeaponManager();}catch(NullReferenceException ex){if(!ex.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            foreach(var part in carrier.GetAllParts())if(part?.rb!=null)part.rb.isKinematic=true;
            AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,carrier,null);
            Check(Transport.Fresh(carrier).Length==2&&Transport.SeatsUsed(carrier)==12,"Native P220 manifest/capacity mismatch");
            Check(!Transport.GroundSafe(carrier)&&!Dismount.Enabled(carrier)&&!FastRope.Validate(carrier,out _),"Fixed-wing P220 exposes ground/ramp/fast-rope behavior");
            Check(DoorRouting.Mask(carrier,DoorOperation.Air)==1&&DoorRouting.Mask(carrier,DoorOperation.Pickup)==0,"P220 exits/pickup policy incorrect");
            Check(PrimroseCompatibility.Anchors(carrier,out var inside,out var outside)&&carrier.transform.InverseTransformPoint(outside).y<carrier.transform.InverseTransformPoint(inside).y-1,"P220 release is not below its real native belly doors");
            Record("PASS installed P220 definition/bundle, two native payload choices, twelve troops, bounded loadout entries, actual bay-door release anchors and no fixed-wing rope/ground/pickup.");
            var fresh=Transport.Fresh(carrier);var before=Squad.Live.ToArray();
            string released=InfantryManifest.Release(carrier,Insertion.Parachute);Record("Native release: "+released);
            float until=Time.time+25;Squad[] teams;
            do{teams=Squad.Live.Where(s=>!before.Contains(s)&&s.SpecIndex==13).ToArray();if(teams.Length==2&&teams.All(s=>s.Flight!=null&&s.Flight.Waiting==0))break;await UniTask.Yield();}while(Time.time<until);
            foreach(var s in teams)Record("Team="+s.Vehicle.persistentID.Id+" mode="+s.Mode+" waiting="+s.Flight?.Waiting+" doors="+string.Join(",",PrimroseCompatibility.Doors(carrier).Select(d=>F.Get<float>(d,"openAmount"))));
            Check(teams.Length==2&&teams.All(s=>s.Flight!=null&&s.Flight.Waiting==0),"P220 did not release both six-person payloads through native doors");
            Check(Transport.Fresh(carrier).Length==0&&teams.All(s=>s.AliveCount==6),"P220 payload duplicated/lost cargo or soldiers");
            Record("PASS two actual native MountedUnit payload releases, twelve separately simulated airborne soldiers and consumed native manifest entries.");
        }
    }
}
