using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace NOInfantry.Squads
{
    internal sealed partial class SquadCommandUI
    {
        private RectTransform aboardArea,aboardRows;
        private TMP_Text availableTitle,rosterTitle;
        private TMP_InputField rosterSearch;
        private string rosterQuery="";
        private readonly List<Button> aboardPool=new List<Button>();
        private int aboardUsed;
        private Button showAll,showInfantry,showEquipment,resetSearch,selectAvailable,selectAboard;
        private ScrollRect aboardScroll;
        private readonly List<uint> listedAvailable=new List<uint>(),listedOnboard=new List<uint>();
        private readonly List<int> listedCargo=new List<int>();
        private const float EntryHeight=48f;
        private void ScrollRosterHome()
        {
            aboardScroll.StopMovement();listScroll.StopMovement();
            aboardRows.anchoredPosition=Vector2.zero;
            rows.anchoredPosition=Vector2.zero;
        }
        private void SetFilter(int value)
        {
            rosterFilter=value;
            ScrollRosterHome();
            Refresh();
        }
        private void SelectListed(bool aboard)
        {
            var ids=aboard?listedOnboard:listedAvailable;
            int count=ids.Count+(aboard?listedCargo.Count:0);
            if(count==0)return;
            ClearMapTools();
            if(!CommandMapView.Additive){selected.Clear();freshSelected.Clear();}
            selected.UnionWith(ids);
            if(aboard)freshSelected.UnionWith(listedCargo);
            Refresh();
        }

        // Match a complete numeric ID when prefixed with #. Ordinary searches
        // still accept any part of a name or number.
        private bool Matches(string title,uint id)
        {
            if(rosterQuery.Length==0)return true;
            if(rosterQuery[0]=='#'&&rosterQuery.Length>1&&uint.TryParse(rosterQuery.Substring(1),out uint exact))
                return exact!=0&&id==exact;
            return title.IndexOf(rosterQuery,System.StringComparison.OrdinalIgnoreCase)>=0||
                id!=0&&id.ToString().Contains(rosterQuery);
        }
        private void FocusRosterResult()
        {
            int shown=listedAvailable.Count+listedOnboard.Count+listedCargo.Count;
            if(rosterQuery.Length==0||shown!=1||planningDrop||choosingMortarTarget||choosingDemolitionTarget)return;
            rosterSearch.DeactivateInputField();
            SelectListed(listedAvailable.Count==0);
            if(listedAvailable.Count==1)FrameMapSelection();
        }
        private void BuildSidebar(RectTransform panel)
        {
            aboardArea=NativeCargoView.Rect("On board squad list",panel);NativeCargoView.Place(aboardArea,1040,-185,-24,-395);
            var viewport=NativeCargoView.Rect("On board viewport",aboardArea);NativeCargoView.Stretch(viewport);viewport.offsetMax=new Vector2(-17,0);
            viewport.gameObject.AddComponent<Image>().color=Color.clear;viewport.gameObject.AddComponent<RectMask2D>();
            aboardRows=NativeCargoView.Rect("On board rows",viewport);aboardRows.anchorMin=new Vector2(0,1);aboardRows.anchorMax=Vector2.one;aboardRows.pivot=new Vector2(.5f,1);
            var scroll=aboardArea.gameObject.AddComponent<ScrollRect>();scroll.viewport=viewport;scroll.content=aboardRows;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=30;
            aboardScroll=scroll;Scrollbar(aboardArea,scroll);Scrollbar(listArea,listScroll);listScroll.viewport.offsetMax=new Vector2(-17,0);
            rosterTitle=Ink(panel,"Friendly units",20,InkTone);
            NativeCargoView.Place(rosterTitle.rectTransform,1026,-108,-145,-142);
            Button Mini(string title,System.Action action)
            {
                var b=factory.Button(panel,title,action);ButtonTheme(b);
                var t=b.GetComponentInChildren<TMP_Text>(true);t.fontSize=14;t.enableWordWrapping=false;
                return b;
            }
            showAll=Mini("ALL",()=>SetFilter(0));
            showInfantry=Mini("INFANTRY",()=>SetFilter(1));
            showEquipment=Mini("EQUIPMENT",()=>SetFilter(2));
            resetSearch=Mini("CLEAR",()=>{rosterSearch.text="";rosterSearch.DeactivateInputField();});
            selectAvailable=Mini("SELECT ALL",()=>SelectListed(false));
            selectAboard=Mini("SELECT ALL",()=>SelectListed(true));
            var search=NativeCargoView.Rect("Roster search",panel);
            NativeCargoView.Place(search,1026,-145,-38,-178);
            Surface(search,FlightStyle.Key);
            var entry=Ink(search,"",16,InkTone);
            var placeholder=Ink(search,"Search by name",16,MutedTone);
            foreach(var label in new[]{entry,placeholder})
            {
                NativeCargoView.Place(label.rectTransform,10,-1,-9,-32);
                label.alignment=TextAlignmentOptions.MidlineLeft;
                label.raycastTarget=false;
            }
            rosterSearch=search.gameObject.AddComponent<TMP_InputField>();
            rosterSearch.textViewport=search;
            rosterSearch.textComponent=entry;
            rosterSearch.placeholder=placeholder;
            FlightStyle.Search(rosterSearch);
            rosterSearch.lineType=TMP_InputField.LineType.SingleLine;
            rosterSearch.characterLimit=48;
            rosterSearch.onSubmit.AddListener(_=>FocusRosterResult());
            rosterSearch.onValueChanged.AddListener(value=>{
                rosterQuery=value.Trim();
                ScrollRosterHome();
                Refresh();
            });
            availableTitle=Ink(panel,"Available units",15,AccentTone);
            emptyRoster=Ink(panel,"",15,MutedTone);

        }
        private void Scrollbar(RectTransform area,ScrollRect scroll)
        {
            var track=NativeCargoView.Rect("Roster scrollbar",area);track.anchorMin=new Vector2(1,0);track.anchorMax=Vector2.one;track.offsetMin=new Vector2(-12,0);track.offsetMax=Vector2.zero;
            track.gameObject.AddComponent<Image>().color=LineTone;
            var grip=NativeCargoView.Rect("Roster scroll handle",track);NativeCargoView.Stretch(grip);var image=grip.gameObject.AddComponent<Image>();image.color=MutedTone;
            var bar=track.gameObject.AddComponent<UnityEngine.UI.Scrollbar>();bar.direction=UnityEngine.UI.Scrollbar.Direction.BottomToTop;bar.handleRect=grip;bar.targetGraphic=image;bar.value=1;
            scroll.verticalScrollbar=bar;scroll.verticalScrollbarVisibility=ScrollRect.ScrollbarVisibility.AutoHide;
        }
        private void LayoutSidebar(bool show,bool targetPicker)
        {
            bool roster=!targetPicker&&!planningDrop;
            aboardArea.gameObject.SetActive(!targetPicker&&hasOnboard);
            sidebarTitle.gameObject.SetActive(roster&&hasOnboard);
            rosterTitle.gameObject.SetActive(!targetPicker&&planningDrop);
            showAll.gameObject.SetActive(roster);
            showInfantry.gameObject.SetActive(roster);
            showEquipment.gameObject.SetActive(roster);
            bool query=rosterQuery.Length>0;
            resetSearch.gameObject.SetActive(roster&&query);
            selectAboard.gameObject.SetActive(roster&&hasOnboard&&listedOnboard.Count+listedCargo.Count>1);
            selectAvailable.gameObject.SetActive(roster&&listedAvailable.Count>1);
            rosterSearch.gameObject.SetActive(roster);
            availableTitle.gameObject.SetActive(roster);
            if(!roster)emptyRoster.gameObject.SetActive(false);
            int left=show?1026:24,right=show?-38:-402;
            NativeCargoView.Place(rosterTitle.rectTransform,left,-108,right-137,-142);
            if(roster)
            {
                // Three explicit filters avoid cycling blindly. They never hide map markers.
                ButtonTheme(showAll,rosterFilter==0);
                ButtonTheme(showInfantry,rosterFilter==1);
                ButtonTheme(showEquipment,rosterFilter==2);
                NativeCargoView.Place((RectTransform)showAll.transform,left,-108,left+66-1400,-140);
                NativeCargoView.Place((RectTransform)showInfantry.transform,left+71,-108,left+191-1400,-140);
                NativeCargoView.Place((RectTransform)showEquipment.transform,left+196,-108,left+336-1400,-140);
                NativeCargoView.Place((RectTransform)rosterSearch.transform,show?left:left+346,show?-145:-108,right-(query?68:0),show?-178:-140);
                NativeCargoView.Place((RectTransform)resetSearch.transform,1400+right-63,show?-145:-108,right,show?-178:-140);
                int maxAboard=show?(listedAvailable.Count>0?2:4):6;
                float top=show?182:146;
                float header=hasOnboard?top+33+Mathf.Min(aboardUsed,maxAboard)*EntryHeight:top;
                NativeCargoView.Place(sidebarTitle.rectTransform,left,-top,right-118,-top-25);
                NativeCargoView.Place((RectTransform)selectAboard.transform,1400+right-115,-top,right,-top-25);
                NativeCargoView.Place(aboardArea,left,-top-29,right,-header+4);
                NativeCargoView.Place(availableTitle.rectTransform,left,-header,right-118,-header-25);
                NativeCargoView.Place((RectTransform)selectAvailable.transform,1400+right-115,-header,right,-header-25);
                NativeCargoView.Place(emptyRoster.rectTransform,left,-header-28,right,-header-62);
                NativeCargoView.Place(listArea,left,-header-29,right,show?-460:-850);
            }
            else if(targetPicker)NativeCargoView.Place(listArea,24,-155,-24,-850);
        }
        private Button AboardRow(string label,System.Action click)
        {
            Button b;if(aboardUsed<aboardPool.Count){b=aboardPool[aboardUsed];b.onClick.RemoveAllListeners();b.onClick.AddListener(()=>click());b.GetComponentInChildren<TMP_Text>(true).text=label;}
            else{b=factory.Button(aboardRows,label,click);aboardPool.Add(b);}aboardUsed++;b.interactable=true;b.gameObject.SetActive(true);return b;
        }
        private void RenderRoster(FactionHQ hq,Squad[] squads,Aircraft aircraft,FieldWeapon[] emplacements,DroneFlight[] drones,MountedUnit[] manifest)
        {
            aboardUsed=0;
            if(planningDrop)
            {
                for(int i=0;i<dropEntries.Length;i++)
                {
                    var entry=dropEntries[i];
                    string title=entry.Slot+"  "+entry.Title;
                    var button=AboardRow(title,()=>ToggleDropEntry(entry));
                    Card(button,entry.Icon,title,DropDestination(entry),Chosen(entry));
                    NativeCargoView.Place((RectTransform)button.transform,0,-i*55,0,-i*55-50);
                }
                for(int i=aboardUsed;i<aboardPool.Count;i++)aboardPool[i].gameObject.SetActive(false);
                aboardRows.sizeDelta=new Vector2(0,aboardUsed*55);
                hasOnboard=aboardUsed>0;
                aboardArea.gameObject.SetActive(hasOnboard);
                return;
            }
            GameManager.GetLocalPlayer<NuclearOption.Networking.Player>(out var commander);
            int availableCount=0,boardIndex=0;
            listedAvailable.Clear();listedOnboard.Clear();listedCargo.Clear();
            const float rowHeight=EntryHeight-4;
            const float stride=EntryHeight;
            void Add(bool aboard,Sprite icon,string title,string detail,bool chosen,System.Action click,uint unit=0,int fresh=0)
            {
                if(!Matches(title,unit))return;
                if(!aboard)listedAvailable.Add(unit);
                else if(unit!=0)listedOnboard.Add(unit);
                else listedCargo.Add(fresh);
                var button=aboard?AboardRow(title,click):Row(title,click);
                Card(button,icon,title,detail,chosen);
                int row=aboard?boardIndex++:availableCount++;
                NativeCargoView.Place((RectTransform)button.transform,0,-row*stride,0,-row*stride-rowHeight);
            }
            foreach(var squad in squads)
            {
                uint id=squad.Vehicle.persistentID.Id;
                bool aboard=aircraft!=null&&squad.Mode==SquadMode.Carried&&squad.CarrierId==aircraft.persistentID.Id;
                if(!ShowGround||!aboard&&EmbarkedMapVisibility.Hidden(squad))continue;
                string detail=squad.AliveCount+"/"+squad.Members.Length+"  ·  "+
                    (squad.Mode==SquadMode.Ground?NavigationStatus(squad):ModeName(squad));
                if(aboard&&ParachutePlan.Capable(squad.Spec))
                    detail=TeamLandingZones.TryGet(squad,out var point)?CommandLandingZones.NameFor(point)+" · Assigned":detail;
                if(squad.Fpv!=null)detail+=(squad.Fpv.Wing?"  ·  Kestrel ":"  ·  FPV ")+
                    squad.Fpv.Left+"/"+squad.Fpv.Maximum+(squad.Fpv.InFlight?" flying":"");
                if(SFRescue.Capable(squad)&&squad.AutoRescue)detail+="  ·  Rescue";
                if(SquadOwnership.HasOwner(squad))detail+=SquadOwnership.CanCommand(squad,commander)?"  |  Yours":"  |  Teammate's squad";
                Add(aboard,ModelAssets.IconFor(squad.SpecIndex),squad.Spec.Name,detail,selected.Contains(id),
                    ()=>SelectUnit(id,CommandMapView.Additive),unit:id);
            }
            if(ShowGround&&aircraft!=null&&Transport.Supported(aircraft.definition))
            {
                foreach(var cargo in manifest)
                {
                    int id=cargo.GetInstanceID();
                    var name=cargo.info.weaponName;
                    string detail=TeamLandingZones.TryGet(cargo,out var point)?CommandLandingZones.NameFor(point)+" · Assigned":
                        "On board  ·  Uses aircraft plan";
                    Add(true,cargo.info.weaponIcon,name,detail,freshSelected.Contains(id),
                        ()=>SelectCargo(id,CommandMapView.Additive),fresh:id);
                }
            }
            foreach(var field in emplacements)
            {
                uint id=field.Vehicle.persistentID.Id, carrierId=FieldCabin.CarrierId(field);
                if(carrierId!=0&&(aircraft==null||aircraft.persistentID.Id!=carrierId))continue;
                bool aboard=carrierId!=0;
                if(!ShowSupport)continue;
                Add(aboard,field.Vehicle.definition.mapIcon,field.Vehicle.unitName,field.Status,selected.Contains(id),
                    ()=>SelectUnit(id,CommandMapView.Additive),unit:id);
            }
            if(ShowSupport&&hq!=null)
                foreach(var persistent in hq.factionUnits)
                {
                    var carrier=GroundTransport.Carrier(persistent.Id);
                    if(carrier==null||carrier.disabled||carrier.HQ.Value!=hq)continue;
                    uint id=persistent.Id;
                    Add(false,carrier.definition.mapIcon,carrier.unitName,GroundTransport.Status(carrier),selected.Contains(id),
                        ()=>SelectUnit(id,CommandMapView.Additive),unit:id);
                }
            if(ShowSupport)
                foreach(var drone in drones)
                    Add(false,DronePresentation.Icon,drone.Label,drone.State+"  ·  "+
                        drone.EnduranceLabel,selected.Contains(drone.Id),
                        ()=>SelectUnit(drone.Id,CommandMapView.Additive),unit:drone.Id);
            for(int i=aboardUsed;i<aboardPool.Count;i++)aboardPool[i].gameObject.SetActive(false);
            aboardRows.sizeDelta=new Vector2(0,boardIndex*stride);
            rows.sizeDelta=new Vector2(0,availableCount*stride);
            hasOnboard=boardIndex>0;
            sidebarTitle.text="On board  "+boardIndex;
            sidebarTitle.color=AccentTone;
            availableTitle.text="Available  "+availableCount;
            string selectText=rosterQuery.Length>0||rosterFilter!=0?"SELECT SHOWN":"SELECT ALL";
            selectAvailable.GetComponentInChildren<TMP_Text>(true).text=selectText;
            selectAboard.GetComponentInChildren<TMP_Text>(true).text=selectText;
            LayoutSidebar(mapMode,false);
            emptyRoster.text=rosterQuery.Length>0?"No deployed matches.":rosterFilter==0?"No deployed units.":"No deployed units in this category.";
            emptyRoster.gameObject.SetActive(availableCount==0);
        }
    }
}
