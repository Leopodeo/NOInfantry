using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
namespace NOInfantry.Squads
{
    internal static class IndirectMapInput
    {
        internal static int ConsumedFrame=-1;
        internal static Unit[] Selection(DynamicMap map)
        {
            Player p;if(map==null||!GameManager.GetLocalPlayer<Player>(out p)||p?.HQ==null)return new Unit[0];
            var icons=F.Get<List<MapIcon>>(map,"selectedIcons");
            if(icons==null)return Array.Empty<Unit>();
            var units=icons.OfType<UnitMapIcon>().Select(icon=>icon.unit).Where(u=>u!=null&&u.HQ.Value==p.HQ).ToArray();
            var squads=units.Select(u=>u.GetComponent<Squad>()).Where(s=>SquadOwnership.CanCommand(s,p)).ToArray();
            // A teammate's squad should not consume a map click or nominate a shared gun on the player's behalf.
            return units.Where(u=>u.GetComponent<FieldHowitzer>()!=null&&!u.disabled)
                .Concat(squads.Where(IndirectFire.Eligible).Select(s=>(Unit)s.Vehicle))
                .Concat(squads.SelectMany(IndirectFire.GunsForCrew)).Distinct().ToArray();
        }
        internal static bool Dispatch(DynamicMap map,GlobalPosition point,uint target)
        {
            var teams=Selection(map);
            if(teams.Length==0)return false;
            Send(teams,point,target,false);
            return true;
        }
        private static void Send(Unit[] teams,GlobalPosition point,uint target,bool cancelPoint)
        {
            ConsumedFrame=Time.frameCount;
            if(!NativeInfantryPage.RequestMapFire(teams,point,target,cancelPoint))
                IndirectFire.RequestUnits(teams,point,target,cancelPoint);
        }
        internal static bool TryPoint(DynamicMap map,Vector2 screen,out GlobalPosition point)
        {
            point=default(GlobalPosition);var image=map==null?null:F.Get<GameObject>(map,"mapImage");if(image==null)return false;
            var rect=image.GetComponent<RectTransform>();var canvas=image.GetComponentInParent<Canvas>();var camera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
            Vector2 local;float factor=F.Get<float>(map,"mapDisplayFactor");
            if(Mathf.Abs(factor)<.000001f)return false;
            if(rect==null){var raw=image.transform.InverseTransformPoint(new Vector3(screen.x,screen.y,image.transform.position.z));local=new Vector2(raw.x,raw.y);}
            else if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect,screen,camera,out local))return false;
            point=new GlobalPosition(local.x/factor,0,local.y/factor);return true;
        }
        internal static uint EnemyAt(DynamicMap map,Vector2 screen)
        {
            Player p;if(!GameManager.GetLocalPlayer<Player>(out p)||p?.HQ==null)return 0;
            return IconAt(map,screen,unit=>IndirectFire.IsTarget(p.HQ,unit));
        }
        internal static uint IconAt(DynamicMap map,Vector2 screen,Func<Unit,bool> eligible)
        {
            var lookup=F.Get<Dictionary<Unit,UnitMapIcon>>(map,"iconLookup");uint best=0;float closest=13f*(map.GetComponentInParent<Canvas>()?.scaleFactor??1f);
            foreach(var pair in lookup)
            {
                if(pair.Key==null||pair.Value==null||!pair.Value.gameObject.activeInHierarchy||!eligible(pair.Key))continue;
                var canvas=pair.Value.GetComponentInParent<Canvas>();var camera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;
                float distance=Vector2.Distance(screen,RectTransformUtility.WorldToScreenPoint(camera,pair.Value.transform.position));
                if(distance<closest){closest=distance;best=pair.Key.persistentID.Id;}
            }
            return best;
        }
        internal static bool Pointer(DynamicMap map,Vector2 screen)
        {
            if(ConsumedFrame==Time.frameCount)return true;
            if(!DynamicMap.mapMaximized||SquadCommandUI.IsOpen||NativeInfantryPage.HasActiveTool||
                NativeInfantryPage.BlocksScreenPoint(screen)||map==null)return false;
            var teams=Selection(map);
            if(teams.Length==0)return false;
            if(!TryPoint(map,screen,out var point))
            {
                TransportUI.Notice("Map position unavailable. Click the terrain again.");
                ConsumedFrame=Time.frameCount;
                return true;
            }
            uint enemy=EnemyAt(map,screen);var marker=enemy==0?IndirectMapMarkers.Hovered(screen):null;
            bool cancel=marker!=null&&marker.TargetId==0&&teams.Any(s=>marker.Crews.Contains(s.persistentID.Id));
            Send(teams,cancel?marker.Point:point,enemy,cancel);
            return true;
        }
        internal static bool RightClickTarget(DynamicMap map,GlobalPosition point,Vector2 screen)
        {
            if(!DynamicMap.mapMaximized||SquadCommandUI.IsOpen||NativeInfantryPage.HasActiveTool||
                NativeInfantryPage.BlocksScreenPoint(screen))return false;
            var crews=Selection(map);
            if(crews.Length==0)return false;
            uint enemy=EnemyAt(map,screen);
            if(enemy==0)return false;
            if(GameManager.GetLocalPlayer<Player>(out var player)&&player?.HQ!=null)
            {
                var drones=NativeDroneOrders.Selection(map,player.HQ);
                if(drones.Length>0)NativeDroneOrders.Issue(player.HQ,drones.Select(drone=>drone.Id).ToArray(),point,enemy,false);
            }
            Send(crews,point,enemy,false);
            return true;
        }
        [HarmonyPatch(typeof(DynamicMap),"MapControls")]
        private static class Controls
        {
            [HarmonyPriority(Priority.First)]private static bool Prefix(DynamicMap __instance)
            {
                if(SquadCommandUI.IsOpen)return true;
                bool middle=Input.GetMouseButtonDown(2);
                bool right=Input.GetMouseButtonDown(1);
                if(middle)return !Pointer(__instance,Input.mousePosition);
                if(!right||!__instance.TryGetCursorCoordinates(out var point))return true;
                bool append=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
                return append?!NativeInfantryPage.QueueMapWaypoint(__instance,point,Input.mousePosition):
                    !AircraftBoardingOrder.NativeBoardClick(__instance,Input.mousePosition)&&
                    !GroundTransport.NativeBoardClick(__instance,Input.mousePosition)&&!RightClickTarget(__instance,point,Input.mousePosition)&&
                    !NativeInfantryPage.IssueMapRoute(__instance,point,Input.mousePosition,false);
            }
        }
        [HarmonyPatch]
        private static class KeepSelection
        {
            private static MethodBase TargetMethod()=>typeof(MapIcon).GetMethods(BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).First(m=>m.Name.EndsWith("IPointerClickHandler.OnPointerClick"));
            private static bool Prefix(PointerEventData __0)=>__0.button!=PointerEventData.InputButton.Middle||Selection(DynamicMap.i).Length==0;
        }
    }
    internal sealed class IndirectMapPointer:MonoBehaviour,IPointerDownHandler
    {internal DynamicMap Map;public void OnPointerDown(PointerEventData e){if(e.button==PointerEventData.InputButton.Middle)IndirectMapInput.Pointer(Map,e.position);}}
    internal static class IndirectMapMarkers
    {
        private sealed class Pin{internal RectTransform Root;internal TMP_Text Text;internal uint Id;}
        private static readonly List<Pin> pins=new List<Pin>();private static float nextRequest;
        internal static void Reset(){foreach(var p in pins)if(p.Root!=null)UnityEngine.Object.Destroy(p.Root.gameObject);pins.Clear();nextRequest=0;}
        internal static IndirectFire.Mission Hovered(Vector2 screen)
        {
            Player player;if(!GameManager.GetLocalPlayer<Player>(out player)||player?.HQ==null)return null;
            foreach(var pin in pins.Where(p=>p.Root!=null&&p.Root.gameObject.activeInHierarchy))
            {var canvas=pin.Root.GetComponentInParent<Canvas>();var camera=canvas!=null&&canvas.renderMode!=RenderMode.ScreenSpaceOverlay?canvas.worldCamera:null;if(Vector2.Distance(screen,RectTransformUtility.WorldToScreenPoint(camera,pin.Root.position))<10)return IndirectFire.Visible(player.HQ).FirstOrDefault(m=>m.Id==pin.Id);}
            return null;
        }
        internal static void Refresh(DynamicMap map)
        {
            Player p;if(map==null||!GameManager.GetLocalPlayer<Player>(out p)||p?.HQ==null){foreach(var pin in pins)if(pin.Root!=null)pin.Root.gameObject.SetActive(false);return;}
            var net=NetworkManagerNuclearOption.i;
            if(!net.Server.Active&&net.Client.Active&&Time.unscaledTime>=nextRequest){nextRequest=Time.unscaledTime+2;net.Client.Send(new InfantryPacket{Kind=31,Data=new byte[0]},Channel.Reliable);}
            var image=F.Get<GameObject>(map,"mapImage");if(image==null)return;
            var input=image.GetComponent<IndirectMapPointer>()??image.AddComponent<IndirectMapPointer>();input.Map=map;
            float factor=F.Get<float>(map,"mapDisplayFactor");var parentCanvas=image.GetComponentInParent<Canvas>();float scale=Mathf.Max(.0001f,Mathf.Abs(image.transform.lossyScale.x)/(parentCanvas==null?1:Mathf.Max(.0001f,Mathf.Abs(parentCanvas.transform.lossyScale.x))));int used=0;
            foreach(var m in IndirectFire.Visible(p.HQ))
            {
                Pin pin;
                if(used>=pins.Count||pins[used].Root==null||pins[used].Root.parent!=image.transform)
                {
                    if(used<pins.Count&&pins[used].Root!=null)UnityEngine.Object.Destroy(pins[used].Root.gameObject);
                    var root=NativeCargoView.Rect("Infantry strike cross",image.transform);root.anchorMin=root.anchorMax=root.pivot=new Vector2(.5f,.5f);root.sizeDelta=Vector2.one*18;
                    foreach(float angle in new[]{45f,-45f}){var line=NativeCargoView.Rect("Aim point",root);line.anchorMin=line.anchorMax=new Vector2(.5f,.5f);line.sizeDelta=new Vector2(18,2);line.localRotation=Quaternion.Euler(0,0,angle);var graphic=line.gameObject.AddComponent<UnityEngine.UI.Image>();graphic.color=new Color(1,.7f,.18f,1);graphic.raycastTarget=false;}
                    var go=new GameObject("Infantry strike indicator",typeof(RectTransform));go.transform.SetParent(root,false);var text=go.AddComponent<TextMeshProUGUI>();var font=map.GetComponentInChildren<TMP_Text>(true);if(font!=null)text.font=font.font;
                    text.alignment=TextAlignmentOptions.TopLeft;text.raycastTarget=false;text.color=new Color(1,.7f,.18f,1);text.rectTransform.anchorMin=text.rectTransform.anchorMax=new Vector2(.5f,.5f);text.rectTransform.pivot=new Vector2(0,1);text.rectTransform.anchoredPosition=new Vector2(11,-9);text.rectTransform.sizeDelta=new Vector2(240,32);
                    pin=new Pin{Root=root,Text=text};if(used<pins.Count)pins[used]=pin;else pins.Add(pin);
                }else pin=pins[used];
                pin.Id=m.Id;pin.Text.rectTransform.sizeDelta=new Vector2(330,48);pin.Text.text=(m.TargetId==0?"FIRE ":"QUEUE ")+IndirectFire.Label(m);pin.Text.fontSize=12*Mathf.Clamp(.65f+Mathf.Log(Mathf.Max(1,scale),2)*.1f,.65f,1.2f);
                pin.Root.localPosition=new Vector3(m.Point.x*factor,m.Point.z*factor,0);pin.Root.localScale=Vector3.one/scale;pin.Root.rotation=Quaternion.identity;pin.Root.gameObject.SetActive(true);used++;
            }
            for(int i=used;i<pins.Count;i++)if(pins[i].Root!=null)pins[i].Root.gameObject.SetActive(false);
        }
        [HarmonyPatch(typeof(DynamicMap),"UpdateMap")]
        private static class Draw{private static void Postfix(DynamicMap __instance)=>Refresh(__instance);}
    }
}
