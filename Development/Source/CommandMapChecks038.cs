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
    internal static class CommandMapChecks038
    {
        private static Player fixturePlayer;
        private static Aircraft localAircraft;
        private static void QuietCargoPrefix(){localAircraft=fixturePlayer.Aircraft;AccessTools.Property(typeof(Player),"Aircraft").SetValue(fixturePlayer,null,null);}
        private static void QuietCargoPostfix(){AccessTools.Property(typeof(Player),"Aircraft").SetValue(fixturePlayer,localAircraft,null);}
        internal static Harmony UseFixtureCargo(Player player)
        {
            fixturePlayer=player;
            var patch=new Harmony("NOInfantry.Map038Fixture");
            patch.Patch(AccessTools.Method(typeof(InfantryManifest),"ReleaseFresh"),
                prefix:new HarmonyMethod(typeof(CommandMapChecks038),nameof(QuietCargoPrefix)),
                finalizer:new HarmonyMethod(typeof(CommandMapChecks038),nameof(QuietCargoPostfix)));
            return patch;
        }
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"map038.txt"),text+"\n");Plugin.Log.LogInfo("MAP038 "+text);}
        private static void Refresh(SquadCommandUI f7)=>AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
        private static Squad SquadAt(Aircraft carrier,int offset,FactionHQ hq)
        {
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[10].unitPrefab,carrier.transform.position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Late-selected LZ squad",1,true,null);
            unit.HQ.Value=hq;UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);var s=unit.GetComponent<Squad>();s.Initialize();s.SetMode(SquadMode.Carried,carrier.persistentID.Id,offset);return s;
        }
        internal static async UniTask Run(SquadCommandUI f7,CommandMapView map,Player player,FactionHQ own,Squad first,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"map038.txt"),"Native world UI callbacks, selectable presets and actual fresh/recovered cargo release. Ordinary mouse/remote acceptance separate.\n");
            var patch=UseFixtureCargo(player);
            try
            {
                var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Tarantula"));var loadout=new Loadout();int mounts=0;
                foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets){var mount=mounts<2&&set.weaponOptions.Contains(Catalog.CargoMounts[10])?Catalog.CargoMounts[10]:null;loadout.WeaponSlots().Add(mount);if(mount!=null)mounts++;}
                Check(mounts==2,"No native pair of fresh cargo mounts");
                var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),new Vector3(500,y+2000,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Selectable LZ carrier",1,1);
                carrier.HQ.Value=own;UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);await UniTask.Delay(150);
                try{carrier.weaponManager.InitializeWeaponManager();}catch(NullReferenceException e){if(!e.StackTrace.Contains("OrganizeWeaponStations"))throw;}
                foreach(var part in carrier.GetAllParts().Where(p=>p!=null&&p.rb!=null))part.rb.isKinematic=true;
                AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,carrier,null);
                var recovered=SquadAt(carrier,20,own);var later=SquadAt(carrier,30,own);
                var selected=F.Get<HashSet<uint>>(f7,"selected");var freshSelected=F.Get<HashSet<int>>(f7,"freshSelected");selected.Clear();freshSelected.Clear();Refresh(f7);
                Check(F.Get<int>(f7,"aboardUsed")==4,"On board section missed fresh or recovered squads");
                var pool=F.Get<List<Button>>(f7,"rowPool");Check(pool.Any(b=>b.gameObject.activeSelf&&b.GetComponentInChildren<TMP_Text>().text.Contains("#"+first.Vehicle.persistentID.Id)),"Available list omitted an unselected deployed squad");
                Check(!pool.Any(b=>b.gameObject.activeSelf&&b.GetComponentInChildren<TMP_Text>().text.Contains("#"+recovered.Vehicle.persistentID.Id)),"On-board squad duplicated in Available list");
                Record("PASS independent On board and all Available roster sections; no selection needed to list deployed teams.");
                first.GroundRootRotation=Quaternion.Euler(0,95,0);first.transform.rotation=first.GroundRootRotation;first.Vehicle.rb.rotation=first.GroundRootRotation;map.UpdatePositions();
                var markers=F.Get<System.Collections.IDictionary>(map,"markers");var marker=markers[first.Vehicle.persistentID.Id];var glyph=F.Get<Image>(marker,"Icon");var label=F.Get<TMP_Text>(marker,"Label");
                Check(Mathf.Abs(Mathf.DeltaAngle(glyph.rectTransform.localEulerAngles.z,-95))<.1f,"Unit map symbol does not follow heading");Check(Quaternion.Angle(label.rectTransform.localRotation,Quaternion.identity)<.1f,"Heading rotated unit text");
                map.ChangeZoom(1f/map.Zoom);float small=label.fontSize;map.ChangeZoom(64);Check(label.fontSize>small*2f,"Unit text does not scale with zoom");
                Record("PASS live95-degree unit heading, upright independent labels and zoom-scaled text.");
                AccessTools.Method(typeof(SquadCommandUI),"MapClick");
                F.Get<Button>(f7,"zoneButton").onClick.Invoke();AccessTools.Method(typeof(SquadCommandUI),"MapClick").Invoke(f7,new object[]{new Vector3(-300,y+.04f,250).ToGlobalPosition(),0,0u});
                Check(selected.Count==0&&freshSelected.Count==0&&CommandLandingZones.Active!=null,"Marking an LZ required or changed squad selection");
                var one=CommandLandingZones.Active;CommandLandingZones.Add(new Vector3(300,y+.04f,-250).ToGlobalPosition());Refresh(f7);var two=CommandLandingZones.Active;
                var pins=F.Get<Dictionary<int,Button>>(map,"savedZones");Check(pins.Count==2,"Reusable LZ buttons missing");pins[one.Id].onClick.Invoke();Refresh(f7);
                Check(CommandLandingZones.Active.Id==one.Id&&pins[one.Id].GetComponentInChildren<TMP_Text>().text.Contains("ACTIVE"),"LZ button did not visibly activate destination");
                Check(ParachutePlan.For(carrier).Mode==1&&ParachutePlan.For(carrier).HasLZ,"LZ activation did not select HALO");
                bool batchAccepted;var freshTeams=Transport.Fresh(carrier);
                var commandCanvas=F.Get<GameObject>(f7,"canvas");
                bool wasOpen=commandCanvas.activeSelf;
                commandCanvas.SetActive(false);
                try{CargoRoutingChecks041.Run(carrier,freshTeams[0],first.Vehicle);}
                finally{commandCanvas.SetActive(wasOpen);}
                TeamLandingBatch.Apply(player,TeamLandingBatch.Encode(carrier,new Squad[0],new[]{freshTeams[0]},one.Point),out batchAccepted);Check(batchAccepted,"Fresh batch assignment rejected");
                TeamLandingBatch.Apply(player,TeamLandingBatch.Encode(carrier,new Squad[0],new[]{freshTeams[1]},two.Point),out batchAccepted);Check(batchAccepted,"Second fresh batch assignment rejected");
                var fresh=Transport.Fresh(carrier).First();selected.Add(recovered.Vehicle.persistentID.Id);freshSelected.Add(fresh.GetInstanceID());
                AccessTools.Method(typeof(SquadCommandUI),"Command").Invoke(f7,new object[]{(byte)4});await UniTask.Delay(200);
                Check(recovered.Flight!=null&&Vector3.Distance(recovered.Flight.LZ.ToLocalPosition(),one.Point.ToLocalPosition())<1f,"Late-selected recovered squad did not receive active LZ");
                Check(fresh.ammo==0&&Squad.Live.Any(s=>s!=null&&s!=recovered&&s.CarrierId==carrier.persistentID.Id&&s.Flight!=null&&Vector3.Distance(s.Flight.LZ.ToLocalPosition(),one.Point.ToLocalPosition())<1f),"F7 fresh cargo did not receive selected LZ");
                pins[two.Id].onClick.Invoke();ParachutePlan.Set(carrier,1,true,two.Point);selected.Clear();freshSelected.Clear();selected.Add(later.Vehicle.persistentID.Id);
                AccessTools.Method(typeof(SquadCommandUI),"Command").Invoke(f7,new object[]{(byte)4});await UniTask.Delay(100);
                Check(later.Flight!=null&&later.Flight.JumpMode==1&&Vector3.Distance(later.Flight.LZ.ToLocalPosition(),two.Point.ToLocalPosition())<1f,"Second LZ or explicit HALO override lost");
                Check(Vector3.Distance(recovered.Flight.LZ.ToLocalPosition(),one.Point.ToLocalPosition())<1f,"Changing selected LZ redirected a released squad");
                var native=Transport.Fresh(carrier).Single();AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,null,null);
                try{native.Fire(carrier,null,Vector3.zero,F.Get<WeaponStation>(native,"weaponStation"),default(GlobalPosition));}finally{AccessTools.Property(typeof(Player),"Aircraft").SetValue(player,carrier,null);}
                Check(native.ammo==0&&Squad.Live.Any(s=>s!=null&&s!=later&&s.CarrierId==carrier.persistentID.Id&&s.Flight!=null&&Vector3.Distance(s.Flight.LZ.ToLocalPosition(),two.Point.ToLocalPosition())<1f),"Normal cargo selector did not inherit active LZ");
                Record("PASS mark-before-selection, clickable reusable LZs, actual F7 mixed fresh/recovered airdrop, next-group LZ, explicit HALO override, native cargo rail and immutable released plans.");
                await WorkflowChecks040.Run(f7,map,player,carrier,one,two);
                F.Set(f7,"advancedMode",true);Refresh(f7);
                var canvas=F.Get<GameObject>(f7,"canvas");map.Fit();Canvas.ForceUpdateCanvases();await CargoStyleChecks.Capture(canvas.GetComponent<Canvas>(),"f7-sidebar038.png");
                bool lowSetting=Plugin.F6LowUI.Value;Plugin.F6LowUI.Value=true;
                canvas.SetActive(false);var f6Owner=new GameObject("Independent F6 fixture owner");var f6=NativeTransportView.Build(f6Owner.transform,()=>{},_=>{},()=>{});f6.Root.SetActive(true);f6.SetAircraftControls(true);f6.SetRopeControls(false);f6.SetPassengerContext(false,false);
                int lowCount=f6.AircraftControls.GetComponentsInChildren<Button>().Length;float lowHeight=F.Get<RectTransform>(f6,"actionContent").sizeDelta.y;
                Check(f6.DoorChoices.Where((b,i)=>i!=(int)DoorOperation.Rope).All(b=>b.gameObject.activeInHierarchy)&&!f6.DoorChoices[(int)DoorOperation.Rope].gameObject.activeInHierarchy&&!f6.Tempo.gameObject.activeInHierarchy&&!f6.Rope.gameObject.activeInHierarchy,"Low UI hid essential door controls or showed advanced/unsupported controls");
                await CargoStyleChecks.Capture(f6.CanvasObject.GetComponent<Canvas>(),"f6-low038.png");
                F.Get<Button>(f6,"modeButton").onClick.Invoke();int fullCount=f6.AircraftControls.GetComponentsInChildren<Button>().Length;
                Check(!Plugin.F6LowUI.Value&&fullCount>lowCount+5&&f6.Tempo.gameObject.activeInHierarchy&&F.Get<RectTransform>(f6,"actionContent").sizeDelta.y>lowHeight,"F6 advanced toggle does not change real controls/content");
                await CargoStyleChecks.Capture(f6.CanvasObject.GetComponent<Canvas>(),"f6-advanced038.png");
                f6.SetAircraftControls(false);Check(f6.Navigation.gameObject.activeInHierarchy&&!f6.AircraftControls.activeInHierarchy&&F.Get<Button>(f6,"modeButton").gameObject.activeInHierarchy,"F6 on-foot mode regressed");
                Plugin.F6LowUI.Value=lowSetting;f6.Destroy();UnityEngine.Object.Destroy(f6Owner);canvas.SetActive(true);Record("PASS actual F6 low/advanced reflow, supported doors and on-foot navigation. No F7 speed sliders.");
            }
            finally{patch.UnpatchSelf();}
        }
    }
}
