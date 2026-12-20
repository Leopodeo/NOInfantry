using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class AirbornePlannerChecks074
    {
        private static void Check(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException("Airborne planner: "+message);
        }

        internal static async UniTask Run(Player player,FactionHQ faction,float ground)
        {
            int type=Array.FindIndex(Catalog.Specs,spec=>spec.Key=="MORTAR");
            var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Tarantula"));
            var loadout=new Loadout();
            int loaded=0;
            foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
            {
                var mount=loaded<3&&set.weaponOptions.Contains(Catalog.CargoMounts[type])?Catalog.CargoMounts[type]:null;
                loadout.WeaponSlots().Add(mount);
                if(mount!=null)loaded++;
            }
            Check(loaded==3,"the Tarantula did not have three fresh airborne cargo mounts.");
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),
                new Vector3(0,ground+2300,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,
                "Airborne planner Tarantula",1,1);
            carrier.HQ.Value=faction;
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            await UniTask.Delay(180);
            try{carrier.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException error){if(!error.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            var freshPassengers=Transport.Fresh(carrier).SelectMany(cargo=>{
                var cabin=cargo.GetComponent<CabinPassengers>();
                cabin.Ensure();
                return F.Get<GameObject[]>(cabin,"views");
            }).ToArray();
            Check(freshPassengers.Length==15&&freshPassengers.Distinct().Count()==15&&
                freshPassengers.All(view=>view!=null&&view.activeInHierarchy),
                "Missing fresh passenger rigs before the coordinated drop.");
            var rampBodies=Dismount.RampDoors(carrier).OfType<CargoRamp>()
                .Select(ramp=>F.Get<AeroPart>(ramp,"rampPart").rb).ToArray();
            foreach(var part in carrier.GetAllParts())
                if(part?.rb!=null)part.rb.isKinematic=!rampBodies.Contains(part.rb);
            AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,carrier,null);
            for(int i=0;i<3;i++)
            {
                var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[type].unitPrefab,carrier.GlobalPosition(),
                    Quaternion.identity,Vector3.zero,faction,"Recovered airborne planner team",1,true,null);
                UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
                var squad=unit.GetComponent<Squad>();
                squad.Initialize();
                squad.SetMode(SquadMode.Carried,carrier.persistentID.Id,15+i*5);
            }
            if(Environment.GetCommandLineArgs().Contains("--infantry-cabin035"))
                await CabinChecks035.Run(carrier);
            var zones=new[]
            {
                new Vector3(-480,ground,280),new Vector3(0,ground,-300),new Vector3(480,ground,280)
            }.Select(position=>{
                string result=CommandLandingZones.Add(position.ToGlobalPosition());
                Check(result.Contains("saved"),result);
                return CommandLandingZones.Active;
            }).ToArray();
            ParachutePlan.Set(carrier,2,true,zones[2].Point);
            var f7=new GameObject("Airborne planner fixture").AddComponent<SquadCommandUI>();
            SquadCommandUI.Toggle();
            F.Get<Button>(f7,"planToggle").onClick.Invoke();
            Check(F.Get<bool>(f7,"planningDrop"),"the Plan Airdrop button did not open its workspace.");
            Check(F.Get<int>(f7,"aboardUsed")==6,"the planner did not list all six fresh and recovered teams.");
            var map=F.Get<CommandMapView>(f7,"commandMap");
            var pins=F.Get<Dictionary<int,Button>>(map,"savedZones");
            var rows=F.Get<List<Button>>(f7,"aboardPool");
            F.Get<Button>(f7,"planFit").onClick.Invoke();

            void ClickZone(CommandLandingZones.Zone zone)
            {
                var data=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current)
                {
                    position=RectTransformUtility.WorldToScreenPoint(null,pins[zone.Id].transform.position),
                    button=UnityEngine.EventSystems.PointerEventData.InputButton.Left
                };
                map.OnPointerDown(data);map.OnPointerClick(data);
            }

            void Select(params int[] indices)
            {
                F.Get<Button>(f7,"deselectAll").onClick.Invoke();
                rows[indices[0]].onClick.Invoke();
                var entries=F.Get<System.Collections.IList>(f7,"dropEntries");
                foreach(int i in indices.Skip(1))
                {
                    var entry=entries[i];
                    var unit=F.Get<Squad>(entry,"Squad");
                    if(unit!=null)
                        AccessTools.Method(typeof(SquadCommandUI),"SelectUnit").Invoke(f7,new object[]{unit.Vehicle.persistentID.Id,true});
                    else
                        AccessTools.Method(typeof(SquadCommandUI),"SelectCargo").Invoke(f7,new object[]{F.Get<MountedUnit>(entry,"Cargo").GetInstanceID(),true});
                }
            }
            for(int i=0;i<zones.Length;i++)
            {
                Select(i,i+3);
                ClickZone(zones[i]);
                int slot=i+1;
                Check(Label(pins[zones[i].Id]).Contains(slot+", "+(slot+3)),
                    $"LZ {slot} did not show its two assigned roster slots: {Label(pins[zones[i].Id])}.");
            }
            Check(CommandLandingZones.Active==zones[2],"assigning a squad changed the default LZ.");
            Check(ParachutePlan.For(carrier).Mode==2,"assigning a squad changed the selected HAHO mode.");
            Select(0);
            ClickZone(zones[1]);
            Check(!Label(pins[zones[0].Id]).Contains("1, 4")&&Label(pins[zones[1].Id]).Contains("1, 2, 5"),
                "the source and destination pins did not update after reassignment.");
            ClickZone(zones[0]);
            F.Get<Button>(f7,"planFit").onClick.Invoke();
            var canvas=F.Get<GameObject>(f7,"canvas").GetComponent<Canvas>();
            await CargoStyleChecks.Capture(canvas,"airborne074.png",1920,1080);
            Check(F.Get<Button>(f7,"planDrop").interactable&&Label(F.Get<Button>(f7,"planDrop"))=="DROP PLAN (6)",
                "the batch release button did not report all six assigned squads.");
            F.Get<Button>(f7,"deselectAll").onClick.Invoke();
            var cargoFixture=CommandMapChecks038.UseFixtureCargo(player);
            try{F.Get<Button>(f7,"planDrop").onClick.Invoke();}
            finally{cargoFixture.UnpatchSelf();}
            // The synthetic player owns the UI order only. A native ramp update
            // must not expect that player to have a cockpit HUD or pilot seat.
            AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,null,null);
            await UniTask.Delay(500);
            var airborne=Squad.Live.Where(s=>s!=null&&s.CarrierId==carrier.persistentID.Id&&s.Flight!=null).ToArray();
            Check(airborne.Length==6,$"one click released {airborne.Length} of six squads. {TransportUI.RecentNotice}");
            foreach(var zone in zones)
                Check(airborne.Count(s=>s.Flight.HasLZ&&s.Flight.JumpMode==2&&CommandLandingZones.SamePoint(s.Flight.LZ,zone.Point))==2,
                    zone.Name+" did not receive two separate HAHO flights.");
            Check(Transport.Fresh(carrier).Length==0,"fresh cargo remained available after the drop.");
            var released=airborne.SelectMany(s=>s.Members).ToArray();
            Check(freshPassengers.All(view=>view!=null&&released.Count(m=>view.transform.IsChildOf(m.Part.transform))==1),
                "A seated passenger rig was lost or replaced on release.");
            Plugin.Log.LogInfo("CABIN PASS: all 15 fresh passenger rigs transferred to their deployed members.");
            float timeout=Time.time+40f;
            while(airborne.Any(s=>s.Flight.Waiting>0)&&Time.time<timeout)await UniTask.Yield();
            Check(airborne.All(s=>s.Flight.Members.All(member=>member.ExitTime>0f)),
                "the cabin queue did not release every assigned jumper. Waiting per squad: "+
                string.Join(", ",airborne.Select(s=>s.Flight.Waiting))+".");
            if(Environment.GetCommandLineArgs().Contains("--infantry-cabin035"))
            {
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                Check(released.All(m=>m.Model.LOD.GetLODs().Length==2&&
                    m.Model.LOD.GetLODs().Last().renderers.All(r=>!r.forceRenderingOff)),
                    "Ground distance models were not restored after release.");
                Plugin.Log.LogInfo("CABIN PASS: distant LOD restored for all 30 jumpers.");
            }
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"airborne074.txt"),
                "PASS: Tarantula planner showed six teams and three clickable LZs. Reassigning a team updated both pins and preserved HAHO. " +
                "One click released 30 jumpers across three fresh and three recovered teams, with two HAHO plans at each of three destinations.\n");
        }

        private static string Label(Button button)=>button.GetComponentInChildren<TMP_Text>(true).text;
    }
}
