using System.Linq;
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

        private static void OpenPicker()
        {
            var map=DynamicMap.i;
            if(selected==null||map==null)return;
            picker=map;
            picking=selected;
            map.Maximize();
            if(!DynamicMap.mapMaximized){ClosePicker();return;}
            map.SetMapTarget(Get(picking)?.Point??picking.Unit.GlobalPosition());
            AccessTools.Method(typeof(DynamicMap),"JumptoTarget").Invoke(map,null);
            DrawPicker();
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
                instruction.text="SET INFANTRY LZ   ·   MIDDLE-CLICK TO PLACE   ·   ESC TO CANCEL";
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
                if(instruction!=null)instruction.text="CHOOSE A WALKABLE SURFACE   ·   MIDDLE-CLICK TO PLACE   ·   ESC TO CANCEL";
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
            picker=null;picking=null;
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

        [HarmonyPatch(typeof(DynamicMap),"MapControls")]
        private static class PickPoint
        {
            [HarmonyPriority(Priority.First)]
            private static bool Prefix(DynamicMap __instance)
            {
                if(picker!=__instance||picking==null)return true;
                if(GameManager.gameState!=GameState.Editor){ClosePicker();return true;}
                if(Input.GetKeyDown(KeyCode.Escape))
                {ClosePicker();__instance.Minimize();return false;}
                if(!Input.GetMouseButtonDown(2))return true;
                if(__instance.TryGetCursorCoordinates(out var point))CommitPicker(point);
                return false;
            }
            private static void Postfix(DynamicMap __instance)
            {if(picker==__instance&&picking!=null)DrawPicker();}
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
