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
                if(!savedZones.TryGetValue(zone.Id,out var button)||button==null||!button.gameObject.activeInHierarchy)continue;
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
        private float retryZoneOverlay,nextZoneOverlayError;
        internal void SavedZones()
        {
            if(Time.unscaledTime<retryZoneOverlay)return;
            try{SavedZonesCore();}
            catch(Exception e)
            {
                foreach(var button in savedZones.Values)if(button!=null)button.gameObject.SetActive(false);
                retryZoneOverlay=Time.unscaledTime+1f;
                if(Time.unscaledTime>=nextZoneOverlayError){nextZoneOverlayError=Time.unscaledTime+10f;Plugin.Log.LogError("F7 LZ overlay refresh failed (retrying; landing plans retained): "+e);}
            }
        }
        private void SavedZonesCore()
        {
            if(Viewport==null||factory==null)return;
            var active=CommandLandingZones.Active;var live=new HashSet<int>();
            var zones=CommandLandingZones.All.ToArray();
            var points=new List<GlobalPosition>();
            if(zones.Length>0&&GameManager.GetLocalAircraft(out var carrier)&&carrier!=null&&!carrier.disabled&&Transport.Supported(carrier.definition)&&carrier.weaponStations!=null)
            {
                foreach(var squad in Squad.Live)
                    if(squad!=null&&squad.Vehicle!=null&&!squad.Vehicle.disabled&&squad.Mode==SquadMode.Carried&&squad.CarrierId==carrier.persistentID.Id&&TeamLandingZones.TryGet(squad,out var p))points.Add(p);
                foreach(var station in carrier.weaponStations)
                    if(station!=null&&station.Weapons!=null)
                        foreach(var cargo in station.Weapons.OfType<MountedUnit>())
                            if(cargo!=null&&cargo.ammo>0&&TeamLandingZones.TryGet(cargo,out var p))points.Add(p);
            }
            foreach(var zone in zones)
            {
                live.Add(zone.Id);Button button;
                if(!savedZones.TryGetValue(zone.Id,out button)||button==null||button.GetComponentInChildren<TMP_Text>(true)==null)
                {
                    if(button!=null){button.gameObject.SetActive(false);Destroy(button.gameObject);}
                    if(factory.template==null||factory.textTemplate==null||factory.textTemplate.font==null||factory.textTemplate.fontSharedMaterial==null||factory.textTemplate.fontSharedMaterial.mainTexture==null){savedZones.Remove(zone.Id);continue;}
                    button=factory.Button(Viewport,zone.Name,()=>{
                        if(LandingZoneClick!=null)LandingZoneClick(zone);
                        else CommandLandingZones.Select(zone.Id);
                    });
                    savedZones[zone.Id]=button;
                    button.image.color=Color.white;
                    button.name="Clickable saved "+zone.Name;
                    // Let all mouse buttons and dragging reach the map handler.
                    foreach(var graphic in button.GetComponentsInChildren<Graphic>(true))graphic.raycastTarget=false;
                }
                if(!button.gameObject.activeSelf)button.gameObject.SetActive(true);
                bool chosen=active?.Id==zone.Id;
                var text=button.GetComponentInChildren<TMP_Text>(true);
                string slots=LandingZoneAssignments?.Invoke(zone.Point);
                int assigned=slots==null?points.Count(p=>CommandLandingZones.SamePoint(p,zone.Point)):0;
                string action=AssignLandingZoneMode?.Invoke()==true?"ASSIGN ":chosen?"ACTIVE ":"SELECT ";
                text.text=action+zone.Name+
                    (slots!=null?"\n"+slots:assigned>0?"\n"+assigned+" ASSIGNED":"");
                text.fontSize=16f*Mathf.Clamp(IconScale,.45f,1.2f);
                text.color=chosen?FlightStyle.Accent:FlightStyle.Ink;
                FlightStyle.Tint(button,chosen?FlightStyle.Active:FlightStyle.Key);
                var rect=(RectTransform)button.transform;rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);rect.pivot=new Vector2(.5f,.5f);
                rect.anchoredPosition=Project(zone.Point);rect.sizeDelta=new Vector2(145f,46f)*Mathf.Clamp(IconScale,.45f,1.2f);rect.SetAsLastSibling();
            }
            stale.Clear();foreach(int id in savedZones.Keys)if(!live.Contains(id))stale.Add((uint)id);
            foreach(uint id in stale){var button=savedZones[(int)id];if(button!=null){button.gameObject.SetActive(false);Destroy(button.gameObject);}savedZones.Remove((int)id);}
        }
    }
}


