using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Own labels under the native map image, using its real world-to-map
    // conversion. Never clone or change the map controller/material.
    internal static class NativeLandingZoneMarkers
    {
        private static readonly List<TMP_Text> pins=new List<TMP_Text>();
        private static readonly List<int> zoneIds=new List<int>();
        internal static void Reset(){foreach(var p in pins)if(p!=null)Object.Destroy(p.gameObject);pins.Clear();zoneIds.Clear();}
        internal static bool Hovered(DynamicMap map,Vector2 screenPoint,out int zoneId)
        {
            zoneId=0;Refresh(map);
            for(int i=zoneIds.Count-1;i>=0;i--)
            {
                var pin=pins[i];if(pin==null||!pin.gameObject.activeInHierarchy)continue;
                var canvas=pin.GetComponentInParent<Canvas>();
                var camera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
                if(RectTransformUtility.RectangleContainsScreenPoint(pin.rectTransform,screenPoint,camera))
                {zoneId=zoneIds[i];return true;}
            }
            return false;
        }
        internal static void Refresh(DynamicMap map)
        {
            zoneIds.Clear();if(pins.Count==0&&!CommandLandingZones.HasZones)return;
            var image=F.Get<GameObject>(map,"mapImage");if(image==null)return;
            float factor=F.Get<float>(map,"mapDisplayFactor"),scale=Mathf.Max(.0001f,Mathf.Abs(image.transform.localScale.x));
            int used=0;
            foreach(var zone in CommandLandingZones.All)
            {
                TMP_Text pin;
                if(used>=pins.Count||pins[used]==null||pins[used].transform.parent!=image.transform)
                {
                    if(used<pins.Count&&pins[used]!=null)Object.Destroy(pins[used].gameObject);
                    var go=new GameObject("Infantry native-map landing zone",typeof(RectTransform));go.transform.SetParent(image.transform,false);
                    pin=go.AddComponent<TextMeshProUGUI>();var font=map.GetComponentInChildren<TMP_Text>(true);if(font!=null)pin.font=font.font;
                    pin.fontSize=14;pin.alignment=TextAlignmentOptions.Center;pin.raycastTarget=false;pin.rectTransform.sizeDelta=new Vector2(110,52);
                    if(used<pins.Count)pins[used]=pin;else pins.Add(pin);
                }
                else pin=pins[used];
                var p=zone.Point;pin.transform.localPosition=new Vector3(p.x*factor,p.z*factor,0);pin.transform.localScale=Vector3.one/scale;
                pin.transform.rotation=Quaternion.identity;
                bool active=CommandLandingZones.Active==zone;
                pin.color=active?new Color(.5f,1f,.35f,1):new Color(.3f,.85f,1f,1);pin.text="+\n"+zone.Name+(active?" ACTIVE":"");pin.gameObject.SetActive(true);zoneIds.Add(zone.Id);used++;
            }
            for(int i=used;i<pins.Count;i++)if(pins[i]!=null)pins[i].gameObject.SetActive(false);
        }
        [HarmonyPatch(typeof(DynamicMap),"UpdateMap")]
        private static class Draw{private static void Postfix(DynamicMap __instance)=>Refresh(__instance);}
    }
}
