using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using TMPro;

namespace NOInfantry.Squads
{
    internal static class PassengerReadoutProbe0911
    {
        static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"passenger-readout0911.txt");
        static void Note(string message){File.AppendAllText(Report,message+"\n");Plugin.Log.LogInfo("PASSENGER READOUT "+message);}
        static void Check(bool yes,string message){if(!yes)throw new Exception(message);}
        internal static async UniTask Run(Mission mission)
        {
            File.WriteAllText(Report,"Native Inverno runway passenger pickup and HUD readout; stationary unarmed Ibis.\n");
            await UniTask.Delay(8000,ignoreTimeScale:true);
            Check(MissionManager.CurrentMission==mission&&MissionManager.IsRunning,"Native mission unavailable");
            var faction=UnityEngine.Object.FindObjectsOfType<FactionHQ>().FirstOrDefault(h=>h.IsServer&&h.faction!=null&&FactionUniform.Parse(h.faction.factionName)==InfantryFactionLook.BDF);
            Check(faction!=null,"Missing actual friendly HQ");
            Check(GameManager.GetLocalPlayer<Player>(out var player)&&player!=null,"No local player");
            AccessTools.Property(typeof(Player),"HQ").SetValue(player,faction,null);
            var runway=UnityEngine.Object.FindObjectsOfType<Airbase>().Where(a=>a.CurrentHQ==faction&&a.runways!=null).SelectMany(a=>a.runways).Where(r=>r!=null&&r.Start!=null&&r.End!=null&&r.Length>=1000&&r.GetWidth()>=35).OrderByDescending(r=>r.Length).FirstOrDefault();
            Check(runway!=null,"No real runway");
            var center=(runway.Start.position+runway.End.position)*.5f;
            var direction=Vector3.ProjectOnPlane(runway.End.position-runway.Start.position,Vector3.up).normalized;
            Check(Physics.Raycast(center+Vector3.up*100,Vector3.down,out var hit,400,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)&&hit.normal.y>.98f,"No real runway surface");
            var point=hit.point;var attitude=Quaternion.LookRotation(direction,Vector3.up);
            var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));
            var loadout=new Loadout();
            foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var a=Spawner.i.SpawnAircraft(player,definition.unitPrefab,loadout,1f,default,(point+Vector3.up*2.5f).ToGlobalPosition(),attitude,Vector3.zero,null,faction,"Stationary Ibis passenger reader",1f,1f);
            a.HQ.Value=faction;TransportOverhaulChecks.Register(a);DoorRouting.Set(a,DoorOperation.Pickup,1);
            if(a.rb!=null){a.rb.isKinematic=true;a.rb.useGravity=false;}
            AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,a,null);
            await UniTask.Delay(500,ignoreTimeScale:true);
            TransportOverhaulChecks.Landed(a);Check(Transport.GroundSafe(a),"Ibis not ground safe");
            var passengerDef=Catalog.Definitions[6];Vector3 near=a.transform.position-a.transform.forward*24f; Note("World origin after spawn: aircraft="+a.transform.position+" pickup="+near);
            Check(Physics.Raycast(near+Vector3.up*50,Vector3.down,out var nearHit,100,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore),"No pickup ground");
            var u=Spawner.i.SpawnVehicle(passengerDef.unitPrefab,(nearHit.point+Vector3.up*.2f).ToGlobalPosition(),attitude,Vector3.zero,faction,"Passenger pickup fixture",1,true,null);
            u.HQ.Value=faction;UnitRegistry.persistentUnitLookup[u.persistentID]=new PersistentUnit(u,u.persistentID);
            var team=u.GetComponent<Squad>();team.Initialize();NavigationPolicy.Hold(team);
            uint originalId=u.persistentID.Id;int alive=team.AliveCount;
            Note("Native runway "+runway.airbase.name+" faction "+faction.faction.factionName+" squad "+originalId+" alive="+alive);
            Check(Embark.Begin(team,a),"Physical pickup did not begin");
            float deadline=Time.realtimeSinceStartup+100f;
            while(team.Mode==SquadMode.Boarding&&Time.realtimeSinceStartup<deadline){TransportOverhaulChecks.Landed(a);await UniTask.Yield();}
            Check(team.Mode==SquadMode.Carried&&team.Vehicle.persistentID.Id==originalId&&team.AliveCount==alive,"Normal pickup incomplete: "+team.Mode);
            RecoveredCargo.Sync();await UniTask.Delay(300,ignoreTimeScale:true);
            var slot=a.GetComponentsInChildren<RecoveredCargo>(true).Single(c=>c.Squad==team);
            var station=slot.Station;Check(station!=null&&slot.Available&&station.Cargo&&station.GetAmmoTotal()==1,"Passenger selector not registered");
            bool originalThrows=false;try{station.GetNextCargo();}catch(InvalidCastException){originalThrows=true;}
            Check(originalThrows,"Native cast no longer reproduces reported condition");
            Check(RecoveredPassengerReadout0911.DisplayDefinition(station)==passengerDef,"Passenger readout definition is not original identity");
            Note("PASS original native cast reproduces, physical pickup complete; passenger readout resolves native squad definition without cast.");
            a.weaponManager.SetActiveStation(station.Number);
            Check(F.Get<WeaponStation>(a.weaponManager,"currentWeaponStation")==station,"Native passenger station did not become selected");
            var hud=UnityEngine.Object.FindObjectsOfType<WeaponStatus>(true).FirstOrDefault(x=>x!=null&&F.Get<TMP_Text>(x,"nameText")!=null);
            Check(hud!=null,"No real game HUD cargo status available");
            AccessTools.Method(typeof(WeaponStatus),"UpdateDisplay",new[]{typeof(WeaponStation)}).Invoke(hud,new object[]{station});
            var label=F.Get<TMP_Text>(hud,"nameText");
            Check(label.text==passengerDef.unitName,"Actual HUD cargo name incorrect: "+label.text);
            var physicalType=AccessTools.TypeByName("NuclearOption.PhysicalHUD.PhysicalWeaponIndicator");
            var physical=UnityEngine.Object.FindObjectsOfType(physicalType,true).FirstOrDefault(x=>x!=null&&F.Get<TMP_Text>(x,"weaponNameText")!=null);
            if(physical!=null){AccessTools.Method(physicalType,"RefreshStationVisuals").Invoke(physical,new object[]{station});Check(F.Get<TMP_Text>(physical,"weaponNameText").text==passengerDef.unitName,"Cockpit passenger label wrong");Note("PASS native cockpit cargo label");}else Note("Cockpit indicator instance unavailable; only native HUD label verified.");
            Note("PASS actual HUD cargo status: "+label.text+"; one selected passenger cargo, original squad identity preserved");
            // Ground unload via the existing recovered passenger routine; no
            // change to any gameplay or combat logic. Check the readout clears.
            TransportOverhaulChecks.Landed(a);
            SquadNet.RequestRecovered(a,originalId);
            Check(team.Mode!=SquadMode.Carried,"Passenger disembark request did not begin unloading");
            await UniTask.Delay(300,ignoreTimeScale:true);
            Check(RecoveredPassengerReadout0911.DisplayDefinition(station)==null,"Unloaded passenger still appeared in cargo display");
            AccessTools.Method(typeof(WeaponStatus),"UpdateDisplay",new[]{typeof(WeaponStation)}).Invoke(hud,new object[]{station});
            Check(label.text=="Cargo (empty)","Empty HUD cargo label wrong: "+label.text);
            Check(team.Vehicle.persistentID.Id==originalId&&team.AliveCount==alive,"Passenger identity or survivors changed on unload");
            Note("PASS unload clears native cargo readout; same passenger identity and count");
            await UniTask.Delay(500,ignoreTimeScale:true);
            Note("PASS COMPLETE");
        }
    }
}
