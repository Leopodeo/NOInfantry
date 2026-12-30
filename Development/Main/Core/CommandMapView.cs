using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace NOInfantry.Squads
{
    // A filled rectangle with Unity's Outline redraws its entire centre
    // four times. Draw only the edges so the unit and its heading stay clear.
    internal sealed class CommandSelectionFrame:MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r=rectTransform.rect;
            if(r.width<=0f||r.height<=0f)return;
            float w=Mathf.Clamp(r.width*.065f,1f,2f);
            void Edge(float left,float bottom,float right,float top)
            {
                int first=mesh.currentVertCount;
                mesh.AddVert(new Vector2(left,bottom),color,Vector2.zero);
                mesh.AddVert(new Vector2(left,top),color,Vector2.zero);
                mesh.AddVert(new Vector2(right,top),color,Vector2.zero);
                mesh.AddVert(new Vector2(right,bottom),color,Vector2.zero);
                mesh.AddTriangle(first,first+1,first+2);
                mesh.AddTriangle(first,first+2,first+3);
            }
            Edge(r.xMin,r.yMin,r.xMax,r.yMin+w);
            Edge(r.xMin,r.yMax-w,r.xMax,r.yMax);
            Edge(r.xMin,r.yMin+w,r.xMin+w,r.yMax-w);
            Edge(r.xMax-w,r.yMin+w,r.xMax,r.yMax-w);
        }
    }

    // Own UI and selection only. Never clone DynamicMap's controller/material,
    // select a native target, or borrow the aircraft's targeting-camera state.
    internal sealed partial class CommandMapView:MonoBehaviour,IPointerClickHandler,IPointerDownHandler,IBeginDragHandler,IDragHandler,IEndDragHandler,IScrollHandler,IPointerEnterHandler,IPointerExitHandler
    {
        private sealed class Marker
        {
            internal RectTransform Root;
            internal Image Icon;
            internal CommandSelectionFrame Ring;
            internal Image[] HeadingMarks;
            internal OccupiedMapBadge Shelter;
            internal TMP_Text Label;
            internal string TypeName;
            internal Vector2 World;
            internal bool Infantry,Friendly,Neutral;
            internal Unit Unit;
            internal DroneFlight Drone;
            internal bool Commandable => Infantry || Drone!=null || GroundTransport.Capacity(Unit?.definition)>0;
            internal int Seen;
            internal float Heading;
            internal bool HasHeading;
        }
        internal Action<uint,bool> Select;
        internal Action<HashSet<uint>,bool> SelectArea;
        internal Action<GlobalPosition,int,uint> Click;
        internal Func<uint,bool> Selected;
        internal Func<uint,bool> Recent;
        internal Func<bool> CapturePoint;
        internal Func<bool> CanChooseLandingZone;
        internal Func<Unit,bool> PreferredOrderTarget; internal Func<Unit,bool> PreferredBoardingTarget;
        internal RectTransform Viewport;
        internal Vector2 Center;
        internal float Zoom=1;
        internal bool HasTerrain;
        private Image terrain;
        private RectTransform surface,box;
        private NativeCargoView factory;
        private Vector2 mapSize=new Vector2(81920,81920),dragStart;
        private bool dragged;
        private RectTransform unitTooltip;
        private TMP_Text tooltipText;
        private bool pointerInside,mapDragging;
        private Camera hoverCamera;
        private Vector2 lastHoverScreen;
        private int generation;
        private readonly Dictionary<uint,Marker> markers=new Dictionary<uint,Marker>();
        private readonly List<uint> stale=new List<uint>();
        private sealed class ZonePin{internal RectTransform Rect;internal TMP_Text Text;internal GlobalPosition Point;}
        private readonly List<ZonePin> zones=new List<ZonePin>();
        private int zoneUsed;
        private float Scale=>Mathf.Max(1,Viewport.rect.width)*Zoom/Mathf.Max(1,mapSize.x);

        internal static CommandMapView Build(RectTransform parent,NativeCargoView factory)
        {
            var go=NativeCargoView.Rect("Independent infantry command map",parent);
            go.gameObject.AddComponent<Image>().color=FlightStyle.Panel;
            go.gameObject.AddComponent<RectMask2D>();
            var map=go.gameObject.AddComponent<CommandMapView>();map.Viewport=go;map.factory=factory;
            map.surface=NativeCargoView.Rect("Native terrain sprite",go);
            map.surface.anchorMin=map.surface.anchorMax=new Vector2(.5f,.5f);
            map.terrain=map.surface.gameObject.AddComponent<Image>();map.terrain.raycastTarget=false;map.terrain.enabled=false;
            map.BuildReference();
            map.box=NativeCargoView.Rect("Selection rectangle",go);
            map.box.gameObject.AddComponent<Image>().color=FlightStyle.WithAlpha(FlightStyle.Accent,.17f);
            var outline=map.box.gameObject.AddComponent<Outline>();outline.effectColor=FlightStyle.Accent;outline.useGraphicAlpha=false;
            map.box.GetComponent<Image>().raycastTarget=false;map.box.gameObject.SetActive(false);
            map.BuildUnitTooltip();
            return map;
        }
        internal Vector2 Project(GlobalPosition point)=>new Vector2(point.x-Center.x,point.z-Center.y)*Scale;
        internal GlobalPosition Unproject(Vector2 local)=>new GlobalPosition(Center.x+local.x/Scale,0,Center.y+local.y/Scale);
        internal int InfantryMarkers
        {get{int n=0;foreach(var m in markers.Values)if(m.Infantry&&m.Icon.gameObject.activeSelf)n++;return n;}}
        private void LoadTerrain()
        {
            MapSettings settings=null;
            if(LevelInfo.i!=null)settings=LevelInfo.i.LoadedMapSettings;
            Sprite sprite=settings==null?null:settings.MapImage;
            if(settings!=null&&settings.MapSize.x>0&&settings.MapSize.y>0)mapSize=settings.MapSize;
            if(sprite==null&&DynamicMap.i!=null)
            {
                var native=F.Get<GameObject>(DynamicMap.i,"mapImage");
                if(native!=null)sprite=native.GetComponent<Image>()?.sprite;
            }
            HasTerrain=sprite!=null&&sprite.texture!=null&&sprite.texture.width>4&&sprite.texture.height>4;
            terrain.sprite=HasTerrain?sprite:null;terrain.enabled=HasTerrain;
            terrain.color=new Color(.82f,.82f,.82f,1f);
        }
        private void PlaceTerrain()
        {
            surface.sizeDelta=mapSize*Scale;surface.anchoredPosition=-Center*Scale;
            foreach(var m in markers.Values)Place(m);
            for(int i=0;i<zoneUsed;i++)zones[i].Rect.anchoredPosition=Project(zones[i].Point);
            for(int i=0;i<routeUsed;i++)PlaceRoute(routeSegments[i]);
            SavedZones();
            PlaceReference();
        }
        private void Place(Marker marker)
        {
            var p=(marker.World-Center)*Scale;
            var rect=marker.Root;rect.anchoredPosition=p;
            // Icons represent formations at overview scale, not fixed-size UI
            // buttons covering whole airbases. Keep a small readable minimum.
            float size=(marker.Commandable?26f:18f)*IconScale;
            rect.sizeDelta=Vector2.one*size;
            if(marker.Shelter!=null&&marker.Shelter.isActiveAndEnabled)
                marker.Shelter.Place(rect,marker.Icon.color,upright:false);
            marker.Ring.rectTransform.offsetMin=Vector2.one*(-Mathf.Max(1f,3f*IconScale));
            marker.Ring.rectTransform.offsetMax=-marker.Ring.rectTransform.offsetMin;
            marker.Label.rectTransform.anchoredPosition=new Vector2(size*.5f+Mathf.Max(6f,7f*IconScale),size*.5f);
            marker.Label.enabled=Zoom>=8f;
            float textScale=Mathf.Clamp(IconScale,.45f,1.2f);
            marker.Label.fontSize=16f*textScale;marker.Label.rectTransform.sizeDelta=new Vector2(280,48)*textScale;
            marker.Icon.rectTransform.localRotation=Quaternion.Euler(0,0,-marker.Heading);
            for(int i=0;i<marker.HeadingMarks.Length;i++)
            {
                var mark=marker.HeadingMarks[i];mark.enabled=marker.HasHeading;
                mark.rectTransform.sizeDelta=new Vector2(Mathf.Max(.7f,IconScale),5f*IconScale);
                mark.rectTransform.anchoredPosition=new Vector2((i==0?-1.3f:1.3f)*IconScale,size*.5f+2f*IconScale);
                mark.color=marker.Icon.color;
            }
        }
        internal float IconScale=>Mathf.Clamp(Mathf.Sqrt(Zoom/16f),.32f,1.35f);
        private Marker Make(Unit unit)
        {
            var rect=NativeCargoView.Rect("Infantry-map unit",Viewport);rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);
            var glyph=NativeCargoView.Rect("Rotating unit symbol",rect);NativeCargoView.Stretch(glyph);
            var icon=glyph.gameObject.AddComponent<Image>();icon.raycastTarget=false;icon.preserveAspect=true;var contrast=glyph.gameObject.AddComponent<Outline>();contrast.effectColor=FlightStyle.Panel;contrast.effectDistance=new Vector2(1.4f,-1.4f);
            var headingMarks=new Image[2];
            for(int i=0;i<2;i++){var mark=NativeCargoView.Rect("Heading chevron",glyph);mark.anchorMin=mark.anchorMax=new Vector2(.5f,.5f);mark.localRotation=Quaternion.Euler(0,0,i==0?-35:35);headingMarks[i]=mark.gameObject.AddComponent<Image>();headingMarks[i].raycastTarget=false;}
            var ring=NativeCargoView.Rect("Independent selection",rect);NativeCargoView.Stretch(ring);
            ring.offsetMin=new Vector2(-4,-4);ring.offsetMax=new Vector2(4,4);
            var highlight=ring.gameObject.AddComponent<CommandSelectionFrame>();
            highlight.raycastTarget=false;
            ring.SetAsFirstSibling();
            var label=factory.Text(rect,"",16);label.raycastTarget=false;label.color=FlightStyle.Ink;
            label.alignment=TextAlignmentOptions.TopLeft;
            label.rectTransform.anchorMin=label.rectTransform.anchorMax=new Vector2(.5f,.5f);
            label.rectTransform.pivot=new Vector2(0,1);label.rectTransform.anchoredPosition=new Vector2(17,13);label.rectTransform.sizeDelta=new Vector2(280,48);
            return new Marker{Root=rect,Icon=icon,Ring=highlight,Label=label,Unit=unit,HeadingMarks=headingMarks};
        }
        internal static GlobalPosition Position(Unit unit)
        {
            var squad=unit.GetComponent<Squad>();
            if(squad!=null&&squad.Mode==SquadMode.Paradropping&&squad.Flight!=null)
            {
                Vector3 total=Vector3.zero;int count=0;
                for(int i=0;i<squad.Members.Length;i++)
                    if(squad.Members[i].Part.hitPoints>0&&!squad.Members[i].Model.Dead&&squad.Flight.Members[i].Phase!=FlightPhase.Waiting)
                    {total+=squad.Members[i].Part.transform.position;count++;}
                if(count>0)return (total/count).ToGlobalPosition();
            }
            return unit.transform.position.ToGlobalPosition();
        }
        private void Add(Unit unit,FactionHQ hq,TrackingInfo report=null)
        {
            if(unit==null||unit.disabled)return;
            var field=unit.GetComponent<FieldWeapon>();
            if(field!=null&&FieldCabin.CarrierId(field)!=0)return;
            var squad=unit.GetComponent<Squad>();
            if(squad!=null&&(EmbarkedMapVisibility.Hidden(squad)||squad.AliveCount==0))return;
            uint id=unit.persistentID.Id;Marker marker;
            if(!markers.TryGetValue(id,out marker))markers[id]=marker=Make(unit);
            marker.Unit=unit;marker.Drone=null;marker.Seen=generation;marker.Infantry=squad!=null||field!=null;
            marker.TypeName=squad?.Spec.Name??unit.definition?.unitName??unit.unitName;
            marker.Neutral=unit.HQ.Value==null;marker.Friendly=!marker.Neutral&&(hq==null||unit.HQ.Value==hq);
            Vector3 shelterCenter=default;
            bool sheltered=marker.Friendly&&squad?.ShelterSlots!=null&&UrbanShelter.Observe(unit,out shelterCenter,out _);
            if(sheltered&&marker.Shelter==null)marker.Shelter=OccupiedMapBadge.Create(marker.Root);
            if(marker.Shelter!=null)marker.Shelter.gameObject.SetActive(sheltered);
            var point=sheltered?shelterCenter.ToGlobalPosition():
                report!=null&&!report.Observed()?report.GetPosition():Position(unit);
            marker.World=new Vector2(point.x,point.z);
            if(unit.GetComponent<FieldStructure>()!=null){marker.Heading=0;marker.HasHeading=false;}
            else if(report==null||report.Observed()){marker.Heading=Heading(unit);marker.HasHeading=true;}
            marker.Icon.sprite=squad!=null?ModelAssets.IconFor(squad.SpecIndex):unit.definition?.mapIcon;
            marker.Icon.color=marker.Neutral?new Color(.82f,.85f,.87f,.9f):marker.Infantry?(marker.Friendly?new Color(.12f,.95f,1,1):new Color(1,.19f,.12f,1)):
                marker.Friendly?new Color(.3f,.8f,1,.85f):new Color(1,.24f,.15f,.9f);
            bool chosen=Selected!=null&&Selected(id),recent=Recent!=null&&Recent(id);
            marker.Ring.gameObject.SetActive(chosen||recent);
            marker.Ring.color=chosen?FlightStyle.Accent:FlightStyle.Muted;
            marker.Label.text=squad==null?"":chosen?SquadCommandUI.NavigationStatus(squad):recent?"LATEST SORTIE":"";
            marker.Icon.gameObject.SetActive(true);Place(marker);
            if(marker.Infantry)marker.Root.SetAsLastSibling();
        }
        private void Add(DroneFlight drone)
        {
            if(!markers.TryGetValue(drone.Id,out var marker))markers[drone.Id]=marker=Make(null);
            marker.Unit=null;marker.Drone=drone;marker.TypeName="Recon Drone";
            marker.Friendly=true;
            marker.Seen=generation;
            if(marker.Shelter!=null)marker.Shelter.gameObject.SetActive(false);
            marker.Icon.sprite=DronePresentation.Icon;
            marker.Icon.color=new Color(.98f,.88f,.36f,1f);
            bool chosen=Selected!=null&&Selected(drone.Id);
            marker.Ring.gameObject.SetActive(chosen);
            marker.Ring.color=FlightStyle.Accent;
            marker.Label.text=chosen?drone.State.ToString():"";
            PlaceDrone(marker);
            marker.Root.SetAsLastSibling();
        }

        private void PlaceDrone(Marker marker)
        {
            var drone=marker.Drone;
            marker.World=new Vector2(drone.Position.x,drone.Position.z);
            marker.Heading=drone.Heading;
            marker.HasHeading=true;
            Place(marker);
        }

        internal void Refresh(FactionHQ hq)
        {
            LoadTerrain();generation++;
            if(hq==null){foreach(var unit in UnitRegistry.allUnits)Add(unit,null);}
            else
            {
                foreach(var id in hq.factionUnits){Unit unit;if(id.TryGetUnit(out unit)&&unit!=null&&unit.HQ.Value==hq)Add(unit,hq);}
                // The native fixture/late host can briefly precede faction-unit registration.
                foreach(var squad in Squad.Live)if(squad!=null&&squad.Vehicle.HQ.Value==hq)Add(squad.Vehicle,hq);
                if(GameManager.GetLocalPlayer<NuclearOption.Networking.Player>(out var pilot)&&pilot?.Aircraft!=null&&pilot.Aircraft.HQ.Value==hq)Add(pilot.Aircraft,hq);
                foreach(var pair in hq.trackingDatabase)
                {Unit unit;if(pair.Value!=null&&pair.Value.TryGetUnit(out unit)&&unit!=null)Add(unit,hq,unit.HQ.Value==hq?null:pair.Value);}
            }
            foreach(var drone in ReconDrones.For(hq))Add(drone);
            stale.Clear();foreach(var pair in markers)if(pair.Value.Seen!=generation)stale.Add(pair.Key);
            foreach(uint id in stale){Destroy(markers[id].Root.gameObject);markers.Remove(id);}
            PlaceTerrain();
            if(pointerInside)ShowUnitTooltip(Local(Input.mousePosition,hoverCamera));
        }
        internal void UpdatePositions()
        {
            foreach(var m in markers.Values)
            {
                if(m.Drone!=null){PlaceDrone(m);continue;}
                if(m.Unit==null||m.Unit.disabled||!m.Friendly)continue;
                var p=m.Shelter!=null&&m.Shelter.isActiveAndEnabled&&UrbanShelter.Observe(m.Unit,out var center,out _)
                    ?center.ToGlobalPosition():Position(m.Unit);
                m.World=new Vector2(p.x,p.z);m.Heading=Heading(m.Unit);m.HasHeading=true;Place(m);
            }
            if(pointerInside)ShowUnitTooltip(Local(Input.mousePosition,hoverCamera));
        }
        internal static float Heading(Unit unit)
        {
            var squad=unit.GetComponent<Squad>();
            if(squad?.Mode==SquadMode.Paradropping&&squad.Flight!=null)
            {var velocity=Vector3.zero;for(int i=0;i<squad.Members.Length;i++)if(squad.Members[i].Part.hitPoints>0&&!squad.Members[i].Model.Dead&&squad.Flight.Members[i].Phase!=FlightPhase.Waiting)velocity+=squad.Flight.Members[i].Velocity;velocity.y=0;if(velocity.sqrMagnitude>.1f)return Quaternion.LookRotation(velocity).eulerAngles.y;}
            return unit.transform.eulerAngles.y;
        }
        internal void BeginZones(){zoneUsed=0;}
        internal void Zone(GlobalPosition point,string name,bool selected,string kind="LZ")
        {
            ZonePin pin;
            if(zoneUsed<zones.Count)pin=zones[zoneUsed];
            else
            {
                var rect=NativeCargoView.Rect("Team landing zone",Viewport);rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);rect.sizeDelta=new Vector2(12,12);
                var image=rect.gameObject.AddComponent<Image>();image.raycastTarget=false;
                var label=factory.Text(rect,"",16);label.raycastTarget=false;
                label.rectTransform.anchorMin=label.rectTransform.anchorMax=new Vector2(.5f,.5f);label.rectTransform.pivot=new Vector2(0,0);
                label.rectTransform.anchoredPosition=new Vector2(12,7);label.rectTransform.sizeDelta=new Vector2(260,38);
                pin=new ZonePin{Rect=rect,Text=label};zones.Add(pin);
            }
            zoneUsed++;pin.Point=point;pin.Rect.gameObject.SetActive(true);pin.Rect.anchoredPosition=Project(point);
            pin.Text.text=selected?kind+" / "+name:kind;pin.Rect.sizeDelta=Vector2.one*(12f*IconScale);
            pin.Text.fontSize=16f*Mathf.Clamp(IconScale,.45f,1.2f);pin.Text.rectTransform.sizeDelta=new Vector2(260,38)*Mathf.Clamp(IconScale,.45f,1.2f);
            bool fire=kind=="FIRE"||kind=="QUEUED";
            var symbol=pin.Rect.GetComponent<Image>();
            symbol.sprite=fire?ModelAssets.StrikeIcon:null;
            symbol.color=pin.Text.color=fire?FlightStyle.Signal:FlightStyle.Accent;
            pin.Rect.SetAsLastSibling();
        }
        internal void EndZones(){for(int i=zoneUsed;i<zones.Count;i++)zones[i].Rect.gameObject.SetActive(false);}
        internal void Fit()
        {
            bool any=false;Vector2 min=Vector2.zero,max=Vector2.zero;
            bool hasSelection=HasSelection();
            foreach(var pair in markers)
            {
                var m=pair.Value;
                if(m.Commandable&&m.Friendly&&(!hasSelection||Selected(pair.Key)))
                {if(!any){min=max=m.World;any=true;}else{min=Vector2.Min(min,m.World);max=Vector2.Max(max,m.World);}}
            }
            if(!any){Center=Vector2.zero;Zoom=1;}
            else{Center=(min+max)*.5f;float aspect=Mathf.Max(.1f,Viewport.rect.width/Mathf.Max(1,Viewport.rect.height));float span=Mathf.Max(650,Mathf.Max(max.x-min.x,(max.y-min.y)*aspect)*1.3f);Zoom=Mathf.Clamp(mapSize.x/span,1,128);}
            PlaceTerrain();
        }
        private bool HasSelection(){return Selected!=null&&System.Linq.Enumerable.Any(markers.Keys,Selected);}
        internal void ChangeZoom(float factor){Zoom=Mathf.Clamp(Zoom*factor,1,128);PlaceTerrain();}
        private Vector2 Local(Vector2 screen,Camera camera){Vector2 p;RectTransformUtility.ScreenPointToLocalPointInRectangle(Viewport,screen,camera,out p);return p;}
        private uint Near(Vector2 local,Func<Marker,bool> eligible)
        {
            float radius=Mathf.Clamp(18f*IconScale,7f,24f),best=radius*radius;uint chosen=0;
            foreach(var pair in markers){var m=pair.Value;if(!eligible(m))continue;float d=(((m.World-Center)*Scale)-local).sqrMagnitude;
                if(d<best){best=d;chosen=pair.Key;}}
            return chosen;
        }
        private void BuildUnitTooltip()
        {
            unitTooltip=NativeCargoView.Rect("Hovered unit type",Viewport);
            unitTooltip.anchorMin=unitTooltip.anchorMax=new Vector2(.5f,.5f);
            unitTooltip.pivot=new Vector2(0,1);
            var background=unitTooltip.gameObject.AddComponent<Image>();
            background.color=FlightStyle.Panel;
            background.raycastTarget=false;
            tooltipText=factory.Text(unitTooltip,"",16);
            tooltipText.color=FlightStyle.Ink;
            tooltipText.alignment=TextAlignmentOptions.MidlineLeft;
            NativeCargoView.Stretch(tooltipText.rectTransform);
            tooltipText.rectTransform.offsetMin=new Vector2(8,4);
            tooltipText.rectTransform.offsetMax=new Vector2(-8,-4);
            unitTooltip.gameObject.SetActive(false);
        }

        public void OnPointerEnter(PointerEventData e)
        {
            pointerInside=true;
            hoverCamera=e.enterEventCamera;
            lastHoverScreen=e.position;
            ShowUnitTooltip(Local(e.position,hoverCamera));
        }

        public void OnPointerExit(PointerEventData e)
        {
            pointerInside=false;
            unitTooltip.gameObject.SetActive(false);
        }

        private void OnDisable()
        {
            pointerInside=false;
            mapDragging=false;
            if(unitTooltip!=null)unitTooltip.gameObject.SetActive(false);
        }

        private void UpdateUnitHover()
        {
            if(!pointerInside)return;
            Vector2 screen=Input.mousePosition;
            if(screen==lastHoverScreen)return;
            lastHoverScreen=screen;
            ShowUnitTooltip(Local(screen,hoverCamera));
        }

        private void ShowUnitTooltip(Vector2 local)
        {
            uint hovered=0;
            if(!mapDragging&&Viewport.rect.Contains(local))
                hovered=Near(local,m=>m.Icon.gameObject.activeInHierarchy&&
                    (m.Drone!=null||m.Unit!=null&&!m.Unit.disabled)&&!string.IsNullOrEmpty(m.TypeName));
            if(!markers.TryGetValue(hovered,out var marker))
            {
                unitTooltip.gameObject.SetActive(false);
                return;
            }

            var bounds=Viewport.rect;
            if(tooltipText.text!=marker.TypeName||!unitTooltip.gameObject.activeSelf)
            {
                tooltipText.text=marker.TypeName;
                float width=Mathf.Max(40,Mathf.Min(280,bounds.width-24));
                var size=tooltipText.GetPreferredValues(marker.TypeName,width-16,0)+new Vector2(16,8);
                unitTooltip.sizeDelta=new Vector2(Mathf.Min(width,size.x),size.y);
            }
            var panel=unitTooltip.sizeDelta;
            float left=local.x+12;
            if(left+panel.x>bounds.xMax-4)left=local.x-12-panel.x;
            unitTooltip.anchoredPosition=new Vector2(
                Mathf.Clamp(left,bounds.xMin+4,bounds.xMax-panel.x-4),
                Mathf.Clamp(local.y-10,bounds.yMin+panel.y+4,bounds.yMax-4));
            unitTooltip.SetAsLastSibling();
            unitTooltip.gameObject.SetActive(true);
        }

        internal static bool Additive=>Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl);
        public void OnPointerDown(PointerEventData e){dragged=false;}
        public void OnPointerClick(PointerEventData e)
        {
            if(dragged){dragged=false;return;}
            var p=Local(e.position,e.pressEventCamera);
            if(e.button==PointerEventData.InputButton.Left)
            {
                var zone=CanChooseLandingZone?.Invoke()==true?LandingZoneAt(p):null;
                if(zone!=null){LandingZoneClick?.Invoke(zone);return;}
                if(CapturePoint?.Invoke()!=true)
                {
                    uint friendly=Near(p,m=>m.Commandable&&m.Friendly);
                    if(friendly!=0){Select?.Invoke(friendly,Additive);return;}
                }
            }
            uint near=e.button==PointerEventData.InputButton.Right&&PreferredBoardingTarget!=null&&
                !Input.GetKey(KeyCode.LeftShift)&&!Input.GetKey(KeyCode.RightShift)
                ? Near(p,m=>m.Unit!=null&&PreferredBoardingTarget(m.Unit)):0;
            if(near==0)near=PreferredOrderTarget==null?0:Near(p,m=>m.Unit!=null&&PreferredOrderTarget(m.Unit));
            if(near==0)near=Near(p,m=>true);
            Click?.Invoke(Unproject(p),(int)e.button,near);
        }
        public void OnScroll(PointerEventData e)
        {
            if(swarmRadius>0){ResizeSwarm?.Invoke(e.scrollDelta.y);return;}
            var p=Local(e.position,e.pressEventCamera);var before=Unproject(p);ChangeZoom(Mathf.Pow(1.23f,e.scrollDelta.y));
            Center+=new Vector2(before.x,before.z)-new Vector2(Unproject(p).x,Unproject(p).z);PlaceTerrain();
        }
        public void OnBeginDrag(PointerEventData e){dragStart=Local(e.pressPosition,e.pressEventCamera);dragged=true;mapDragging=true;unitTooltip.gameObject.SetActive(false);}
        public void OnDrag(PointerEventData e)
        {
            var p=Local(e.position,e.pressEventCamera);
            if(e.button==PointerEventData.InputButton.Right){Center-=e.delta/(Scale*Mathf.Max(.001f,Viewport.lossyScale.x));PlaceTerrain();return;}
            if(e.button!=PointerEventData.InputButton.Left||CapturePoint?.Invoke()==true)return;
            box.gameObject.SetActive(true);box.SetAsLastSibling();box.anchorMin=box.anchorMax=new Vector2(.5f,.5f);
            box.anchoredPosition=(dragStart+p)*.5f;box.sizeDelta=new Vector2(Mathf.Abs(p.x-dragStart.x),Mathf.Abs(p.y-dragStart.y));
        }
        public void OnEndDrag(PointerEventData e)
        {
            mapDragging=false;
            if(e.button==PointerEventData.InputButton.Left&&CapturePoint?.Invoke()!=true)
            {
                Vector2 p=Local(e.position,e.pressEventCamera),min=Vector2.Min(p,dragStart),max=Vector2.Max(p,dragStart);
                var ids=new HashSet<uint>();foreach(var pair in markers)
                {var m=pair.Value;var at=(m.World-Center)*Scale;if(m.Commandable&&m.Friendly&&at.x>=min.x&&at.x<=max.x&&at.y>=min.y&&at.y<=max.y)ids.Add(pair.Key);}
                SelectArea?.Invoke(ids,Additive);
            }
            box.gameObject.SetActive(false);
        }
    }
}
