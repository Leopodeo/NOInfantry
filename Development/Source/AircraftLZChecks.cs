using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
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
            UnitSelection.i.SetSelection(transport.Unit);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            var controls=UnityEngine.Object.FindObjectsOfType<RectTransform>()
                .FirstOrDefault(t=>t.name=="Aircraft infantry landing zone");
            Check(controls!=null,"Transport inspector did not show an LZ control.");
            var buttons=controls.GetComponentsInChildren<Button>(true);
            var dropdown=controls.GetComponentInChildren<TMP_Dropdown>(true);
            Check(buttons.Length==2&&dropdown!=null&&!dropdown.gameObject.activeSelf,"Wrong initial LZ controls.");
            buttons[0].onClick.Invoke();
            Check(DynamicMap.mapMaximized,"Set LZ did not open the native tactical map.");
            var baseCenter=new GlobalPosition(42250f,0f,70f);
            GlobalPosition point=default;
            bool found=false;
            for(int offset=0;offset<=400&&!found;offset+=25)
                for(int z=-100;z<=100&&!found;z+=25)
                {
                    point=baseCenter+new Vector3(offset,0f,z);
                    found=AircraftLandingZones.Surface(point,out _);
                }
            Check(found&&AircraftLandingZones.CommitPicker(point),"Map placement failed.");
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
            Check(!controls.gameObject.activeInHierarchy,"A combat aircraft displayed transport LZ controls.");
            UnitSelection.i.SetSelection(transport.Unit);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            buttons[1].onClick.Invoke();
            Check(AircraftLandingZones.Get(transport)==null&&!dropdown.gameObject.activeSelf,
                "Clearing the LZ left its dropdown or order active.");
        }
    }
}
