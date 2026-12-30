using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace NOInfantry.Squads
{
    internal sealed partial class CommandMapView
    {
        private sealed class RouteSegment{internal RectTransform Line,Pin;internal Image LineImage,PinImage;internal TMP_Text Label;internal GlobalPosition From,To;}
        private readonly List<RouteSegment> routeSegments=new List<RouteSegment>();
        private int routeUsed;
        internal void BeginRoutes(){routeUsed=0;}
        private void PlaceRoute(RouteSegment segment)
        {
            var a=Project(segment.From);var b=Project(segment.To);var delta=b-a;
            segment.Line.anchoredPosition=(a+b)*.5f;segment.Line.sizeDelta=new Vector2(delta.magnitude,Mathf.Max(.65f,IconScale));segment.Line.localRotation=Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
            segment.Pin.anchoredPosition=b;segment.Pin.sizeDelta=Vector2.one*Mathf.Max(3f,6f*IconScale);
            segment.Label.fontSize=14f*Mathf.Clamp(IconScale,.45f,1.2f);segment.Label.rectTransform.sizeDelta=new Vector2(90,22)*Mathf.Clamp(IconScale,.45f,1.2f);segment.Label.enabled=Zoom>=8;
        }
        internal void Route(Squad squad)
        {
            var from=Position(squad.Vehicle);var points=MapRoutes.Pending(squad);
            for(int i=0;i<points.Length&&routeUsed<128;i++)
            {
                Route(from,points[i],"MOVE "+(i+1));
                from=points[i];
            }
        }
        internal void Route(GlobalPosition from,GlobalPosition to,string title,bool strike=false)
        {
            if(routeUsed>=128)return;
            RouteSegment segment;
            if(routeUsed<routeSegments.Count)segment=routeSegments[routeUsed];
            else
            {
                var line=NativeCargoView.Rect("Ordered waypoint line",Viewport);line.anchorMin=line.anchorMax=new Vector2(.5f,.5f);var lineImage=line.gameObject.AddComponent<Image>();lineImage.raycastTarget=false;
                var pin=NativeCargoView.Rect("Queued move point",Viewport);pin.anchorMin=pin.anchorMax=new Vector2(.5f,.5f);var pinImage=pin.gameObject.AddComponent<Image>();pinImage.raycastTarget=false;
                var label=factory.Text(pin,"",14);label.raycastTarget=false;label.rectTransform.anchorMin=label.rectTransform.anchorMax=new Vector2(.5f,.5f);label.rectTransform.pivot=new Vector2(0,0);label.rectTransform.anchoredPosition=new Vector2(5,4);
                segment=new RouteSegment{Line=line,Pin=pin,LineImage=lineImage,PinImage=pinImage,Label=label};routeSegments.Add(segment);
            }
            Color tone=strike?FlightStyle.Signal:FlightStyle.Accent;
            segment.LineImage.color=FlightStyle.WithAlpha(tone,.62f);
            segment.PinImage.color=tone;
            segment.Label.color=strike?FlightStyle.Signal:FlightStyle.Ink;
            routeUsed++;segment.From=from;segment.To=to;segment.Label.text=title;segment.Line.gameObject.SetActive(true);segment.Pin.gameObject.SetActive(true);PlaceRoute(segment);
        }
        internal void EndRoutes(){for(int i=routeUsed;i<routeSegments.Count;i++){routeSegments[i].Line.gameObject.SetActive(false);routeSegments[i].Pin.gameObject.SetActive(false);}}
    }
}
