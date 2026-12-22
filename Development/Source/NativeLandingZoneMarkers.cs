using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Do not retain native UI objects across scene/map replacement. Each marker
    // uses a complete native TMP font/material pair; incomplete fonts can emit
    // recurring canvas errors every frame even after the map is closed.
    internal static class NativeLandingZoneMarkers
    {
        private static readonly List<TMP_Text> pins=new List<TMP_Text>();
        private static readonly List<int> zoneIds=new List<int>();
        private static DynamicMap owner;
        private static GameObject ownerImage;
        private static bool missingFontLogged;
        private static float retryAfter,nextError;
        internal static void Reset()
        {
            foreach(var p in pins)if(p!=null){p.gameObject.SetActive(false);Object.Destroy(p.gameObject);}
            pins.Clear();zoneIds.Clear();owner=null;ownerImage=null;missingFontLogged=false;retryAfter=nextError=0;
        }
        private static void Hide()
        {zoneIds.Clear();foreach(var pin in pins)if(pin!=null&&pin.gameObject.activeSelf)pin.gameObject.SetActive(false);}
        internal static bool ValidMapProjection(float factor,float scale)=>
            !float.IsNaN(factor)&&!float.IsInfinity(factor)&&factor>0&&
            !float.IsNaN(scale)&&!float.IsInfinity(scale)&&Mathf.Abs(scale)>=.0001f;
        private static bool ValidFont(TMP_Text t)=>t!=null&&t.font!=null&&t.fontSharedMaterial!=null&&
            t.fontSharedMaterial.mainTexture!=null;
        private static bool ValidAsset(TMP_FontAsset font)=>font!=null&&font.material!=null&&
            font.material.mainTexture!=null;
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
            if(map==null){Hide();return;}
            if(map!=owner)retryAfter=0;
            if(Time.unscaledTime<retryAfter)return;
            try{RefreshCore(map);}
            catch(System.Exception e)
            {
                // Recover a failed optional overlay without consuming the native
                // map or replaying the same UI failure on every UpdateMap call.
                Hide();owner=map;retryAfter=Time.unscaledTime+1f;
                if(Time.unscaledTime>=nextError){nextError=Time.unscaledTime+10f;Plugin.Log.LogError("Native LZ overlay refresh failed (retrying; landing plans retained): "+e);}
            }
        }
        private static void RefreshCore(DynamicMap map)
        {
            zoneIds.Clear();
            if(map==null){Hide();return;}
            if(pins.Count==0&&!CommandLandingZones.HasZones)return;
            var image=F.Get<GameObject>(map,"mapImage");
            if(image==null){Hide();return;}
            if(owner!=map||ownerImage!=image){Reset();owner=map;ownerImage=image;}
            float factor=F.Get<float>(map,"mapDisplayFactor"),scale=image.transform.localScale.x;
            if(!ValidMapProjection(factor,scale)){Hide();return;}
            scale=Mathf.Abs(scale);
            var zones=CommandLandingZones.All;var activeZone=CommandLandingZones.Active;
            int used=0;
            TMP_Text donor=null;
            foreach(var zone in zones)
            {
                TMP_Text pin=used<pins.Count?pins[used]:null;
                if(!ValidFont(pin)||pin.transform.parent!=image.transform)
                {
                    if(pin!=null){pin.gameObject.SetActive(false);Object.Destroy(pin.gameObject);}
                    // Pick the donor before making the label, and never pick a
                    // partially created or pending-destroy infantry marker.
                    if(!ValidFont(donor))donor=map.GetComponentsInChildren<TMP_Text>(true)
                        .FirstOrDefault(t=>ValidFont(t)&&t.name!="Infantry native-map landing zone");
                    TMP_FontAsset font=ValidFont(donor)?donor.font:null;
                    Material material=ValidFont(donor)?donor.fontSharedMaterial:null;
                    if(font==null||material==null)
                    {
                        // Some native map instances do not contain a TMP label
                        // at all. Reuse an already loaded, complete font asset.
                        var fallback=TMP_Settings.defaultFontAsset;
                        if(!ValidAsset(fallback))
                            fallback=Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(ValidAsset);
                        if(ValidAsset(fallback)){font=fallback;material=fallback.material;}
                    }
                    if(font==null||material==null)
                    {
                        if(!missingFontLogged){missingFontLogged=true;Plugin.Log.LogWarning("Native LZ labels waiting for a valid map font; stored landing zones are unchanged.");}
                        retryAfter=Time.unscaledTime+1f;
                        break;
                    }
                    missingFontLogged=false;
                    var go=new GameObject("Infantry native-map landing zone",typeof(RectTransform));
                    go.SetActive(false);go.transform.SetParent(image.transform,false);
                    try
                    {
                        pin=go.AddComponent<TextMeshProUGUI>();
                        pin.font=font;pin.fontSharedMaterial=material;
                        pin.fontSize=14;pin.alignment=TextAlignmentOptions.Center;pin.raycastTarget=false;pin.rectTransform.sizeDelta=new Vector2(110,52);
                    }
                    catch{Object.Destroy(go);throw;}
                    if(used<pins.Count)pins[used]=pin;else pins.Add(pin);
                }
                var p=zone.Point;var position=new Vector3(p.x*factor,p.z*factor,0);
                if(float.IsNaN(position.x)||float.IsNaN(position.y)||float.IsInfinity(position.x)||float.IsInfinity(position.y))break;
                if(pin.transform.localPosition!=position)pin.transform.localPosition=position;
                var desiredScale=Vector3.one/scale;
                if(pin.transform.localScale!=desiredScale)pin.transform.localScale=desiredScale;
                if(pin.transform.rotation!=Quaternion.identity)pin.transform.rotation=Quaternion.identity;
                bool active=activeZone==zone;
                var color=active?new Color(.5f,1f,.35f,1):new Color(.3f,.85f,1f,1);
                string label="+\n"+zone.Name+(active?" ACTIVE":"");
                if(pin.color!=color)pin.color=color;
                if(pin.text!=label)pin.text=label;
                if(!pin.gameObject.activeSelf)pin.gameObject.SetActive(true);
                zoneIds.Add(zone.Id);used++;
            }
            for(int i=used;i<pins.Count;i++)if(pins[i]!=null&&pins[i].gameObject.activeSelf)pins[i].gameObject.SetActive(false);
        }
        [HarmonyPatch(typeof(DynamicMap),"UpdateMap")]
        private static class Draw{private static void Postfix(DynamicMap __instance)=>Refresh(__instance);}
    }
}



