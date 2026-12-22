using System;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine.UI;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class NativeLzChecks053
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception("Native LZ053: "+text);}
        internal static async UniTask Run(Aircraft aircraft,Squad released,float y)
        {
            Check(!NativeLandingZoneMarkers.ValidMapProjection(float.NaN,1)&&!NativeLandingZoneMarkers.ValidMapProjection(0,1)&&!NativeLandingZoneMarkers.ValidMapProjection(1,float.PositiveInfinity)&&!NativeLandingZoneMarkers.ValidMapProjection(1,0)&&NativeLandingZoneMarkers.ValidMapProjection(1,1),"Invalid projection not rejected");
            Check(!ParachutePlan.Request(null,2,true,new GlobalPosition(0,0,0)),"Missing aircraft request was accepted");
            var original=CommandLandingZones.Active;
            Check(original!=null&&original.Native,"Native mark not established");
            var flight=released.Flight;var destination=flight.LZ;byte mode=flight.JumpMode;
            var next=new Vector3(420,y+.04f,430).ToGlobalPosition();
            CommandLandingZones.Add(new Vector3(-420,y+.04f,430).ToGlobalPosition());
            var saved=CommandLandingZones.Active;Check(saved!=null&&!saved.Native,"Reusable F7 preset missing");
            var map=DynamicMap.i;var image=F.Get<GameObject>(map,"mapImage");
            map.Maximize();await UniTask.Yield();
            var outside=new Vector2(-99999,-99999);
            ParachutePlan.NativeMapMark(map,next,outside);
            var replacement=CommandLandingZones.Active;
            Check(replacement!=null&&replacement.Native&&replacement.Id!=original.Id&&CommandLandingZones.All.Count(z=>z.Native)==1&&!CommandLandingZones.All.Contains(original),"Old native marker retained");
            Check(CommandLandingZones.All.Contains(saved),"Replacement deleted an F7 preset");
            Check(ParachutePlan.For(aircraft).HasLZ&&ParachutePlan.For(aircraft).Mode==2&&Vector3.Distance(ParachutePlan.For(aircraft).LZ.ToLocalPosition(),next.ToLocalPosition())<1f,"Replacement not applied to next aircraft release");
            ParachutePlan.NativeMapMark(map,new GlobalPosition(float.NaN,0,0),outside);
            Check(CommandLandingZones.Active==replacement,"Invalid new LZ erased old valid mark");
            var oldScale=image.transform.localScale;
            NativeLandingZoneMarkers.Refresh(null);
            Check(!image.GetComponentsInChildren<TMPro.TMP_Text>(true).Any(p=>p.name=="Infantry native-map landing zone"&&p.gameObject.activeSelf),"Missing map left active stale native markers");
            NativeLandingZoneMarkers.Refresh(map);
            var stalePin=image.GetComponentsInChildren<TMPro.TMP_Text>(true).First(p=>p.name=="Infantry native-map landing zone"&&p.gameObject.activeSelf);
            UnityEngine.Object.Destroy(stalePin.gameObject);await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);await UniTask.Yield();
            NativeLandingZoneMarkers.Refresh(map);
            Check(image.GetComponentsInChildren<TMPro.TMP_Text>(true).Any(p=>p.name=="Infantry native-map landing zone"&&p.gameObject.activeSelf&&p.font!=null&&p.fontSharedMaterial!=null&&p.fontSharedMaterial.mainTexture!=null),"Native marker not rebuilt with complete font/material after destruction");
            try
            {
                foreach(float zoom in new[]{.35f,1f,3f})
                {
                    image.transform.localScale=oldScale*zoom;NativeLandingZoneMarkers.Refresh(map);Canvas.ForceUpdateCanvases();
                    var pin=image.GetComponentsInChildren<TMPro.TMP_Text>(true).Single(p=>p.name=="Infantry native-map landing zone"&&p.gameObject.activeSelf&&p.text.Contains(replacement.Name+" ACTIVE"));
                    var canvas=pin.GetComponentInParent<Canvas>();var camera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
                    var screen=RectTransformUtility.WorldToScreenPoint(camera,pin.rectTransform.TransformPoint(Vector3.zero));
                    Check(NativeLandingZoneMarkers.Hovered(map,screen,out var hovered)&&hovered==replacement.Id,"Visible marker not hit at zoom "+zoom);
                    Check(!NativeLandingZoneMarkers.Hovered(map,outside,out _),"Off-map pointer hit a marker");
                    if(zoom==3f)ParachutePlan.NativeMapMark(map,next,screen);
                }
            }
            finally{image.transform.localScale=oldScale;}
            Check(!CommandLandingZones.All.Contains(replacement)&&CommandLandingZones.Active==null&&!ParachutePlan.For(aircraft).HasLZ,"Hovered shortcut did not delete marker and pending plan");
            NativeLandingZoneMarkers.Refresh(map);
            Check(!image.GetComponentsInChildren<TMPro.TMP_Text>(true).Any(p=>p.name=="Infantry native-map landing zone"&&p.gameObject.activeSelf&&p.text.Contains(replacement.Name)),"Deleted marker remained drawn");
            Check(CommandLandingZones.All.Contains(saved),"Deleting hovered marker removed unrelated F7 preset");
            Check(flight==released.Flight&&flight.HasLZ&&flight.JumpMode==mode&&Vector3.Distance(flight.LZ.ToLocalPosition(),destination.ToLocalPosition())<.01f,"Replacement/deletion changed a released flight");
            CommandLandingZones.Remove(saved.Id);CommandLandingZones.MarkNative(destination);NativeLandingZoneMarkers.Refresh(map);
            var ui=(SquadCommandUI)AccessTools.Field(typeof(SquadCommandUI),"instance").GetValue(null);
            Check(ui!=null&&F.Get<bool>(ui,"advancedMode"),"F7 did not start advanced");
            SquadCommandUI.Toggle();Canvas.ForceUpdateCanvases();
            var button=F.Get<Button>(ui,"advancedButton");
            Check(button.GetComponentInChildren<TMPro.TMP_Text>(true).text=="SIMPLE UI"&&F.Get<Button>(ui,"frameSelection").gameObject.activeInHierarchy,"First F7 open did not render advanced controls");
            button.onClick.Invoke();Check(!F.Get<bool>(ui,"advancedMode")&&!F.Get<Button>(ui,"frameSelection").gameObject.activeInHierarchy,"F7 simple toggle broken");
            button.onClick.Invoke();Check(F.Get<bool>(ui,"advancedMode")&&F.Get<Button>(ui,"frameSelection").gameObject.activeInHierarchy,"F7 advanced toggle broken");
            var f7Map=F.Get<CommandMapView>(ui,"commandMap");
            var f7Pins=F.Get<System.Collections.Generic.Dictionary<int,Button>>(f7Map,"savedZones");
            var current=CommandLandingZones.Active;Check(current!=null&&f7Pins.TryGetValue(current.Id,out var f7Pin)&&f7Pin!=null,"F7 saved marker absent");
            UnityEngine.Object.Destroy(f7Pins[current.Id].gameObject);await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);await UniTask.Yield();
            f7Map.SavedZones();Check(f7Pins[current.Id]!=null&&f7Pins[current.Id].gameObject.activeSelf,"F7 stale saved marker was not replaced");
            SquadCommandUI.CloseMenu();
            Plugin.Log.LogInfo("PASS Native defaults054: native LZ selects HAHO; F7 first open advanced and both toggle directions render correctly.");
            Plugin.Log.LogInfo("PASS Native LZ053: replacement, invalid point retention, zoom-independent marker deletion, F7 preset preservation and immutable released-flight destination.");
        }
    }
}

