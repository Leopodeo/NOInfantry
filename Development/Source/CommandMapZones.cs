using System.Collections.Generic;
using System.Linq;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace NOInfantry.Squads
{
    internal sealed partial class CommandMapView
    {
        private readonly Dictionary<int,Button> savedZones=new Dictionary<int,Button>();
        internal Action<CommandLandingZones.Zone> LandingZoneClick;
        internal Func<GlobalPosition,string> LandingZoneAssignments;
        internal Func<bool> AssignLandingZoneMode;

        private CommandLandingZones.Zone LandingZoneAt(Vector2 position)
        {
            CommandLandingZones.Zone hit=null;float distance=float.MaxValue;
            foreach(var zone in CommandLandingZones.All)
            {
                if(!savedZones.TryGetValue(zone.Id,out var button))continue;
                var rect=(RectTransform)button.transform;
                var offset=position-rect.anchoredPosition;
                if(!rect.rect.Contains(offset)||offset.sqrMagnitude>=distance)continue;
                hit=zone;distance=offset.sqrMagnitude;
            }
            return hit;
        }

        internal void FitLandingZones()
        {
            var zones=CommandLandingZones.All.ToArray();
            if(zones.Length==0)return;
            float left=zones.Min(z=>z.Point.x),right=zones.Max(z=>z.Point.x);
            float top=zones.Max(z=>z.Point.z),bottom=zones.Min(z=>z.Point.z);
            Center=new Vector2((left+right)*.5f,(top+bottom)*.5f);
            float aspect=Viewport.rect.width/Mathf.Max(1f,Viewport.rect.height);
            float span=Mathf.Max(1000f,Mathf.Max(right-left,(top-bottom)*aspect)*1.55f);
            Zoom=Mathf.Clamp(mapSize.x/span,1f,128f);
            PlaceTerrain();
        }
        internal void SavedZones()
        {
            var active=CommandLandingZones.Active;var live=new HashSet<int>();
            Aircraft carrier;GameManager.GetLocalAircraft(out carrier);var points=new List<GlobalPosition>();if(carrier!=null){foreach(var s in Transport.Carried(carrier))if(TeamLandingZones.TryGet(s,out var p))points.Add(p);foreach(var c in Transport.Fresh(carrier))if(TeamLandingZones.TryGet(c,out var p))points.Add(p);}
            foreach(var zone in CommandLandingZones.All)
            {
                live.Add(zone.Id);Button button;
                if(!savedZones.TryGetValue(zone.Id,out button))
                {
                    button=factory.Button(Viewport,zone.Name,()=>{
                        if(LandingZoneClick!=null)LandingZoneClick(zone);
                        else CommandLandingZones.Select(zone.Id);
                    });
                    savedZones[zone.Id]=button;
                    button.name="Clickable saved "+zone.Name;
                    // Let all mouse buttons and dragging reach the map handler.
                    foreach(var graphic in button.GetComponentsInChildren<Graphic>(true))graphic.raycastTarget=false;
                }
                bool chosen=active?.Id==zone.Id;
                var text=button.GetComponentInChildren<TMP_Text>(true);
                string slots=LandingZoneAssignments?.Invoke(zone.Point);
                int assigned=slots==null?points.Count(p=>CommandLandingZones.SamePoint(p,zone.Point)):0;
                string action=AssignLandingZoneMode?.Invoke()==true?"ASSIGN ":chosen?"ACTIVE ":"SELECT ";
                text.text=action+zone.Name+
                    (slots!=null?"\n"+slots:assigned>0?"\n"+assigned+" ASSIGNED":"");
                text.fontSize=16f*Mathf.Clamp(IconScale,.45f,1.2f);
                var colors=button.colors;colors.normalColor=chosen?new Color(.24f,.75f,.34f,1):new Color(.12f,.42f,.47f,1);colors.highlightedColor=new Color(.45f,.95f,.68f,1);button.colors=colors;
                var rect=(RectTransform)button.transform;rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);rect.pivot=new Vector2(.5f,.5f);
                rect.anchoredPosition=Project(zone.Point);rect.sizeDelta=new Vector2(145f,46f)*Mathf.Clamp(IconScale,.45f,1.2f);rect.SetAsLastSibling();
            }
            stale.Clear();foreach(int id in savedZones.Keys)if(!live.Contains(id))stale.Add((uint)id);
            foreach(uint id in stale){Destroy(savedZones[(int)id].gameObject);savedZones.Remove((int)id);}
        }
    }
}
