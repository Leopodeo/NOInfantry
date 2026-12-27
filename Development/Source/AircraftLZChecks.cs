using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.MissionEditorScripts.Buttons;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class AircraftLZChecks
    {
        private static void Check(bool ok,string message)
        {if(!ok)throw new InvalidOperationException(message);}

        private static Mission Parse(string json)
        {
            var args=new object[]{new MissionKey("Aircraft LZ fixture",MissionGroup.User),json,null,null};
            Check((bool)AccessTools.Method(typeof(MissionSaveLoad),"TryReadJson").Invoke(null,args),"Native mission parse failed.");
            return (Mission)args[2];
        }

        internal static async UniTask Run(NetworkManagerNuclearOption net)
        {
            MissionGroup.Init();
            var mission=Parse(File.ReadAllText(Environment.GetEnvironmentVariable("NOINF_MAP_FIXTURE_JSON")));
            var ibis=Encyclopedia.i.aircraft.First(Transport.IsIbis);
            var fighter=Encyclopedia.i.aircraft.First(d=>!Transport.Supported(d));
            SavedAircraft Add(string name,AircraftDefinition definition,float offset)
            {
                var ready=new SavedAircraft(name){type=definition.jsonKey,faction="Primeva",fuel=1f,skill=1f,
                    bravery=.5f,globalPosition=new GlobalPosition(42250f+offset,100f,70f),rotation=Quaternion.identity};
                mission.aircraft.Add(ready);
                return ready;
            }
            var transport=Add("LZ test transport",ibis,0f);
            var combat=Add("LZ test combat",fighter,100f);
            await net.StartHostAsync(new HostOptions(SocketType.Offline,GameState.Editor,mission.MapKey));
            Check(MissionEditor.i!=null&&UnitSelection.i!=null,"Native editor scene did not load.");
            await MissionEditor.LoadEditor(mission);
            await UniTask.Delay(500,ignoreTimeScale:true);
            Check(transport.Unit!=null&&combat.Unit!=null&&DynamicMap.i!=null,"Native editor units or map are missing.");
            await CheckFieldStructures(mission,transport.Unit.HQ.Value as FactionHQ);
            UnitSelection.i.SetSelection(transport.Unit);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            var controls=UnityEngine.Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None)
                .FirstOrDefault(t=>t.name=="Aircraft infantry landing zone");
            Check(controls!=null,"Transport inspector did not show an LZ control.");
            var buttons=controls.GetComponentsInChildren<Button>(true);
            var dropdown=controls.GetComponentInChildren<TMP_Dropdown>(true);
            Check(buttons.Length==2&&dropdown!=null&&!dropdown.gameObject.activeSelf,"Wrong initial LZ controls.");
            buttons[0].onClick.Invoke();
            Check(DynamicMap.mapMaximized,"Set LZ did not open the native tactical map.");
            Check(TryFindLandingSite(transport.Unit.transform.position,out var point),
                "No supported landing surface near any active airbase or test aircraft.");
            Check(AircraftLandingZones.CommitPicker(point),"Editor rejected a validated LZ at "+point);
            Check(!DynamicMap.mapMaximized&&dropdown.gameObject.activeInHierarchy&&dropdown.options.Count==7,
                "The map did not close or the deployment dropdown did not appear.");
            dropdown.value=3;
            var order=AircraftLandingZones.Get(transport);
            Check(order!=null&&order.Mode==EditorInsertion.FastRope&&Mathf.Abs(order.Point.x-point.x)<.1f&&
                Mathf.Abs(order.Point.z-point.z)<.1f,"Selecting Fast rope lost the LZ or mode.");
            var loaded=Parse(NewtonsoftHelper.ToJson(mission,false));
            var stored=AircraftLandingZones.Get(loaded.aircraft.First(a=>a.UniqueName==transport.UniqueName));
            Check(stored!=null&&stored.Mode==EditorInsertion.FastRope&&stored.Point==order.Point,
                "Native mission JSON did not restore the authored transport plan.");
            UnitSelection.i.SetSelection(combat.Unit);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            Check(controls==null||!controls.gameObject.activeInHierarchy,"A combat aircraft displayed transport LZ controls.");
            UnitSelection.i.SetSelection(transport.Unit);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            var restored=UnityEngine.Object.FindObjectsByType<RectTransform>(FindObjectsSortMode.None)
                .FirstOrDefault(t=>t.name=="Aircraft infantry landing zone");
            Check(restored!=null,"Reselecting transport lost the LZ inspector.");
            restored.GetComponentsInChildren<Button>(true)[1].onClick.Invoke();
            dropdown=restored.GetComponentInChildren<TMP_Dropdown>(true);
            Check(AircraftLandingZones.Get(transport)==null&&!dropdown.gameObject.activeSelf,
                "Clearing the LZ left its dropdown or order active.");
        }

        private static bool TryFindLandingSite(Vector3 origin,out GlobalPosition point)
        {
            // Fixture maps do not share coastlines. Sample their actual airfield
            // surroundings, using the same acceptance test as the player's cursor.
            Physics.SyncTransforms();
            var centers=UnityEngine.Object.FindObjectsByType<Airbase>(FindObjectsSortMode.None)
                .Where(b=>!b.AttachedAirbase).Select(b=>b.transform.position).Concat(new[]{origin});
            foreach(var center in centers)
                for(int ring=1;ring<=12;ring++)
                    for(int i=0;i<8;i++)
                    {
                        var offset=Quaternion.Euler(0,45f*i,0)*Vector3.forward*(50f*ring);
                        if(AircraftLandingZones.Surface((center+offset).ToGlobalPosition(),out point))return true;
                    }
            point=default;
            return false;
        }

        private static async UniTask CheckFieldStructures(Mission mission,FactionHQ faction)
        {
            foreach(var definition in FieldStructures.Definitions)
            {
                // This panel is instantiated on demand and is destroyed again
                // when the inspector opens for a selected unit.
                var panel=UnityEngine.Object.FindFirstObjectByType<NewUnitPanel>();
                if(panel==null)
                {
                    var button=UnityEngine.Object.FindObjectsByType<SpawnPrefabTabButton>(
                        FindObjectsInactive.Include,FindObjectsSortMode.None).FirstOrDefault(b=>
                        F.Get<GameObject>(b,"tabPrefab")?.GetComponentInChildren<NewUnitPanel>(true)!=null);
                    Check(button!=null,"Missing native Add Unit tab.");
                    button.ToggleTab(true);
                    await UniTask.DelayFrame(2);
                    panel=UnityEngine.Object.FindFirstObjectByType<NewUnitPanel>(FindObjectsInactive.Include);
                }
                Check(panel!=null,"Missing native unit placement panel.");
                var name="Editor check "+definition.jsonKey;
                var before=mission.vehicles.Count;
                AccessTools.Method(typeof(NewUnitPanel),"SpawnUnit").Invoke(panel,new object[]{definition});
                var preview=F.Get<GameObject>(panel,"placingObject");
                Check(preview!=null&&preview.GetComponent<FieldStructure>()!=null,"Missing preview "+name);
                // Allow the runtime structure's old 0.5 s maintenance tick to run.
                await UniTask.Delay(650,ignoreTimeScale:true);
                Check(preview.GetComponentsInChildren<Collider>(true).All(c=>!c.enabled),
                    "Editor cursor can hit its own preview "+name);
                panel.CancelPlace();
                await UniTask.DelayFrame(2);
                Check(preview==null&&mission.vehicles.Count==before,"Cancel kept a preview or a save record "+name);

                var unit=Spawner.i.SpawnFromUnitDefinitionInEditor(definition,new GlobalPosition(42400f,100f,70f),
                    Quaternion.identity,faction,name);
                var saved=MissionEditor.i.RegisterNewUnit(unit,name) as SavedVehicle;
                await UniTask.DelayFrame(2);
                var state=unit.GetComponent<FieldStructure>();
                Check(saved!=null&&mission.vehicles.Contains(saved)&&state.Shape.enabled,"Missing placed object "+name);
                Physics.SyncTransforms();
                var ray=new Ray(state.Shape.bounds.center+Vector3.up*3f,Vector3.down);
                Check(state.Shape.Raycast(ray,out var hit,5f),"No editor hit "+name);
                var args=new object[]{hit,null};
                Check((bool)AccessTools.Method(typeof(UnitSelection),"TryGetSelectable").Invoke(UnitSelection.i,args)
                      &&ReferenceEquals(args[1],unit),"Could not select the placed unit "+name);
                UnitSelection.i.SetSelection(unit);
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                MissionEditor.i.RemoveUnit(unit);
                await UniTask.DelayFrame(2);
                Check(unit==null&&mission.vehicles.Count==before&&!mission.vehicles.Contains(saved),
                    "Delete kept object or save record "+name);
                var result="PASS preview, cancel, place, select and remove "+name;
                File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"squad-lifecycle.txt"),result+"\n");
                Plugin.Log.LogInfo(result);
            }
        }
    }
}
