using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static partial class AircraftLandingZones
    {
        private static AircraftOptions inspector;
        private static SavedAircraft selected, picking;
        private static DynamicMap picker;
        private static int pickerOpenedFrame=-1;
        private static RectTransform row;
        private static Button place, clear;
        private static TMP_Dropdown mode;
        private static TMP_Text placeLabel, instruction, marker;
        private static EditorInsertion[] choices;

        internal static void Refresh(AircraftOptions options,SavedAircraft aircraft)
        {
            if(options==null)return;
            if(inspector!=options)
            {
                if(row!=null)Object.Destroy(row.gameObject);
                row=null;
                inspector=options;
            }
            selected=aircraft;
            if(!Transport.Supported(Definition(selected))||KarTransport.Is(Definition(selected)))
            {
                if(row!=null)row.gameObject.SetActive(false);
                return;
            }
            if(row==null&&!BuildRow(options))return;
            row.gameObject.SetActive(true);
            var order=Get(selected);
            placeLabel.text=order==null?"SET LZ":"MOVE LZ";
            clear.gameObject.SetActive(order!=null);
            mode.gameObject.SetActive(order!=null);
            if(order!=null)
            {
                choices=Modes(Definition(selected));
                mode.ClearOptions();
                mode.AddOptions(choices.Select(Name).ToList());
                mode.SetValueWithoutNotify(Mathf.Max(0,System.Array.IndexOf(choices,order.Mode)));
                mode.RefreshShownValue();
            }
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)row.parent);
        }

        private static bool BuildRow(AircraftOptions options)
        {
            var slider=F.Get<Slider>(options,"skillSlider");
            var template=F.Get<TMP_Dropdown>(options,"liverySelection");
            var panel=options.GetComponentInParent<UnitPanel>();
            var button=panel==null?null:F.Get<Button>(panel,"inventoryButton");
            var text=button?.GetComponentInChildren<TMP_Text>(true);
            if(slider==null||template==null||text==null)return false;
            Transform sibling=slider.transform;
            while(sibling.parent!=null&&sibling.parent.IsChildOf(options.transform)&&
                sibling.parent.GetComponent<VerticalLayoutGroup>()==null)sibling=sibling.parent;
            var host=sibling.parent;
            if(host==null||host.GetComponent<VerticalLayoutGroup>()==null)return false;
            var container=new GameObject("Aircraft infantry landing zone",typeof(RectTransform),typeof(VerticalLayoutGroup));
            row=(RectTransform)container.transform;
            row.SetParent(host,false);
            row.SetSiblingIndex(sibling.GetSiblingIndex()+1);
            var stack=container.GetComponent<VerticalLayoutGroup>();
            stack.spacing=3;stack.childControlWidth=true;stack.childControlHeight=true;stack.childForceExpandHeight=false;
            var actions=new GameObject("Landing zone actions",typeof(RectTransform),typeof(HorizontalLayoutGroup));
            actions.transform.SetParent(row,false);
            var line=actions.GetComponent<HorizontalLayoutGroup>();
            line.spacing=4;line.childControlWidth=true;line.childControlHeight=true;line.childForceExpandHeight=true;
            Layout(actions,32f);
            var factory=new NativeCargoView {template=button,textTemplate=text};
            place=factory.Button(actions.transform,"SET LZ",OpenPicker);
            clear=factory.Button(actions.transform,"CLEAR",()=>{Clear(selected);Refresh(inspector,selected);});
            placeLabel=place.GetComponentInChildren<TMP_Text>(true);
            placeLabel.fontSize=17f;
            clear.GetComponentInChildren<TMP_Text>(true).fontSize=17f;
            mode=Object.Instantiate(template,row,false);
            mode.name="Infantry deployment mode";
            mode.onValueChanged=new TMP_Dropdown.DropdownEvent();
            mode.onValueChanged.AddListener(index=>{
                var order=Get(selected);
                if(order!=null&&choices!=null&&index>=0&&index<choices.Length)order.Mode=choices[index];
            });
            mode.interactable=true;
            Layout(mode.gameObject,33f);
            return true;
        }

        private static void Layout(GameObject go,float height)
        {
            var element=go.GetComponent<LayoutElement>()??go.AddComponent<LayoutElement>();
            element.minHeight=height;element.preferredHeight=height;
        }

        private static void ClearEditorDrag()
        {
            var selection=UnitSelection.i;
            if(selection!=null)AccessTools.Method(typeof(UnitSelection),"ClearDrag")?.Invoke(selection,null);
        }

        private static void OpenPicker()
        {
            var map=DynamicMap.i;
            if(selected==null||map==null||GameManager.gameState!=GameState.Editor)return;
            ClearEditorDrag(); // Cancel an unfinished world drag without changing the saved selection.
            picker=map;
            picking=selected;
            pickerOpenedFrame=Time.frameCount;
            map.Maximize();
            if(!DynamicMap.mapMaximized){ClosePicker();return;}
            var point=Get(picking)?.Point??(picking.Unit!=null?picking.Unit.GlobalPosition():picking.globalPosition);
            CenterPicker(map,point);
            DrawPicker();
        }

        internal static void CenterPicker(DynamicMap map,GlobalPosition point)
        {
            // DynamicMap.Update skips MapControls while its native pan is active.
            // JumptoTarget uses Time.deltaTime, which is zero in a paused editor.
            // Complete the native move immediately, then let its own clamp/position code run.
            map.SetMapTarget(point);
            var target=F.Get<Vector3>(map,"mapTarget");
            var offset=new Vector2(target.x,target.z)-F.Get<Vector2>(map,"stationaryOffset");
            F.Set(map,"positionOffset",offset);
            AccessTools.Method(typeof(DynamicMap),"JumptoTarget")?.Invoke(map,null);
            F.Set(map,"isJumping",false);
        }

        private static void DrawPicker()
        {
            if(picker==null||picking==null)return;
            var mapRect=F.Get<RectTransform>(picker,"mapRectTransform");
            if(mapRect!=null&&instruction==null)
            {
                instruction=MapLabel("Landing zone instructions",mapRect,20f);
                var rect=instruction.rectTransform;
                rect.anchorMin=new Vector2(0f,0f);rect.anchorMax=new Vector2(1f,0f);
                rect.pivot=new Vector2(.5f,0f);rect.sizeDelta=new Vector2(-20f,54f);
                rect.anchoredPosition=new Vector2(0f,10f);
                instruction.text="SET INFANTRY LZ | LEFT OR MIDDLE-CLICK TO PLACE | ESC TO CANCEL";
            }
            var order=Get(picking);
            var image=F.Get<GameObject>(picker,"mapImage");
            if(order==null||image==null)return;
            if(marker==null)marker=MapLabel("Mission editor landing zone",image.transform,18f);
            var point=order.Point;
            float scale=F.Get<float>(picker,"mapDisplayFactor");
            marker.transform.localPosition=new Vector3(point.x*scale,point.z*scale,0f);
            marker.transform.localScale=Vector3.one/Mathf.Max(.001f,Mathf.Abs(image.transform.localScale.x));
            marker.rectTransform.sizeDelta=new Vector2(100f,52f);
            marker.text="+\nLZ";
        }

        private static TMP_Text MapLabel(string name,Transform parent,float size)
        {
            var go=new GameObject(name,typeof(RectTransform));
            go.transform.SetParent(parent,false);
            var text=go.AddComponent<TextMeshProUGUI>();
            if(placeLabel!=null)text.font=placeLabel.font;
            text.fontSize=size;text.raycastTarget=false;text.alignment=TextAlignmentOptions.Center;
            text.color=new Color(.8f,1f,.75f);
            return text;
        }

        internal static bool CommitPicker(GlobalPosition point)
        {
            if(picking==null)return false;
            if(!Surface(point,out var supported)||!SetPoint(picking,supported))
            {
                if(instruction!=null)instruction.text="CHOOSE A WALKABLE SURFACE | LEFT OR MIDDLE-CLICK | ESC TO CANCEL";
                return false;
            }
            var map=picker;
            ClosePicker();
            if(map!=null)map.Minimize();
            Refresh(inspector,selected);
            return true;
        }

        private static void ClosePicker()
        {
            picker=null;picking=null;pickerOpenedFrame=-1;
            if(GameManager.gameState==GameState.Editor)ClearEditorDrag();
            if(instruction!=null)Object.Destroy(instruction.gameObject);
            if(marker!=null)Object.Destroy(marker.gameObject);
            instruction=null;marker=null;
        }

        [HarmonyPatch(typeof(AircraftOptions),"OnTargetsChanged")]
        private static class InspectorChanged
        {
            private static void Postfix(AircraftOptions __instance)
            {
                if(GameManager.gameState!=GameState.Editor||UnitSelection.i==null)return;
                var selection=UnitSelection.i.GetSelectedSavedUnits()?.Take(2).ToArray();
                Refresh(__instance,selection?.Length==1?selection[0] as SavedAircraft:null);
            }
        }

        // Run before other map tools. The opening button click is not an LZ selection.
        [HarmonyPatch(typeof(DynamicMap),"MapControls")]
        private static class PickPoint
        {
            [HarmonyPriority(Priority.First+100)]
            private static bool Prefix(DynamicMap __instance)
            {
                if(picker!=__instance||picking==null)return true;
                if(GameManager.gameState!=GameState.Editor||!DynamicMap.mapMaximized){ClosePicker();return true;}
                if(Input.GetKeyDown(KeyCode.Escape))
                {ClosePicker();__instance.Minimize();return false;}
                if(Time.frameCount==pickerOpenedFrame)return true;
                if(!Input.GetMouseButtonDown(0)&&!Input.GetMouseButtonDown(2))return true;
                if(__instance.TryGetCursorCoordinates(out var point))CommitPicker(point);
                return false;
            }
            private static void Postfix(DynamicMap __instance)
            {if(picker==__instance&&picking!=null)DrawPicker();}
        }

        // The native box-select loop only checks the SavedUnit wrapper, not its
        // Unity scene object. An uninstantiated/deleted unit leaves the editor
        // stuck retrying the same drag every frame after an exception.
        // Remove stale entries from the temporary selection cache ONLY, never
        // from the mission's saved-unit list.
        [HarmonyPatch(typeof(UnitSelection),"CollectUnitsInBox")]
        private static class PruneStaleSelectionCache
        {
            private static void Prefix(UnitSelection __instance)
            {
                var cache=F.Get<List<SavedUnit>>(__instance,"savedUnitCache");
                cache?.RemoveAll(unit=>unit==null||unit.Unit==null);
            }
        }

        [HarmonyPatch(typeof(UnitSelection),"EndBoxSelect")]
        private static class CancelBoxWithoutCamera
        {
            private static bool Prefix(UnitSelection __instance)
            {
                var manager=CameraStateManager.i;
                if(manager!=null&&F.Get<Camera>(manager,"mainCamera")!=null)return true;
                AccessTools.Method(typeof(UnitSelection),"ClearDrag")?.Invoke(__instance,null);
                return false;
            }
        }

        [HarmonyPatch(typeof(DynamicMap),"SelectFromMap")]
        private static class KeepAircraftSelected
        {
            private static bool Prefix(DynamicMap __instance)=>picker!=__instance||picking==null;
        }

        [HarmonyPatch(typeof(DynamicMap),nameof(DynamicMap.Minimize))]
        private static class CancelOnMapClose
        {
            private static void Postfix(DynamicMap __instance)
            {if(picker==__instance)ClosePicker();}
        }
    }
}
