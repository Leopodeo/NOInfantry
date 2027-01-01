using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal sealed partial class NativeInfantryPage
    {
        private TMP_InputField unitSearch;
        private Button clearUnitSearch,selectMatches;
        private Button[] rosterCategories;
        private TMP_Text rosterPlaceholder;
        private Unit[] rosterMatches=Array.Empty<Unit>();
        private bool browsingContacts;
        private string savedFriendlySearch="";
        private const int UnitsPerPage=20;

        private void BuildFriendlyRoster(NativeCargoView factory)
        {
            roster=new ListPage(panel,factory,"INF friendly roster");
            // Keep search reachable even at the bottom of a long native roster.
            var viewport=roster.Scroll.viewport;
            viewport.offsetMax=new Vector2(viewport.offsetMax.x,-39);
            var track=(RectTransform)roster.Scroll.verticalScrollbar.transform;
            track.offsetMax=new Vector2(track.offsetMax.x,-39);
            var search=NativeCargoView.Rect("Search friendly units",roster.Area);
            NativeCargoView.Place(search,0,0,0,-34);
            var background=search.gameObject.AddComponent<Image>();
            background.color=FlightStyle.Key;
            var searchText=factory.Text(search,"",15);
            rosterPlaceholder=factory.Text(search,"Find unit by name",15);
            searchText.color=FlightStyle.Ink;
            rosterPlaceholder.color=FlightStyle.Muted;
            foreach(var text in new[]{searchText,rosterPlaceholder})
            {
                NativeCargoView.Stretch(text.rectTransform);
                text.margin=new Vector4(8,0,6,0);
                text.alignment=TextAlignmentOptions.MidlineLeft;
                text.enableWordWrapping=false;
            }
            unitSearch=search.gameObject.AddComponent<TMP_InputField>();
            unitSearch.targetGraphic=background;
            unitSearch.textViewport=search;
            unitSearch.textComponent=searchText;
            unitSearch.placeholder=rosterPlaceholder;
            FlightStyle.Search(unitSearch);
            unitSearch.lineType=TMP_InputField.LineType.SingleLine;
            unitSearch.characterLimit=48;
            unitSearch.onValueChanged.AddListener(value=>{
                rosterQuery=value.Trim();
                RosterHome();
                Refresh();
            });
            unitSearch.onSubmit.AddListener(_=>FocusRosterMatch());
            clearUnitSearch=factory.Button(roster.Area,"Clear",()=>{
                unitSearch.text="";
                unitSearch.DeactivateInputField();
            });
            Skin(clearUnitSearch);
            var clearRect=(RectTransform)clearUnitSearch.transform;
            clearRect.anchorMin=clearRect.anchorMax=Vector2.one;
            clearRect.pivot=Vector2.one;
            clearRect.anchoredPosition=Vector2.zero;
            clearRect.sizeDelta=new Vector2(68,34);
            clearUnitSearch.GetComponentInChildren<TMP_Text>(true).fontSize=15;

            string[] labels={"All","Troops","Guns","Carriers","Drones"};
            rosterCategories=new Button[labels.Length];
            for(int i=0;i<labels.Length;i++)
            {
                int type=i;
                var button=roster.Button(labels[i],()=>{rosterFilter=type;RosterHome();Refresh();},31);
                var label=button.GetComponentInChildren<TMP_Text>(true);
                label.enableAutoSizing=true;
                label.fontSizeMin=11;
                label.fontSizeMax=15;
                rosterCategories[i]=button;
            }
            rosterType=rosterCategories[0];
            roster.Row(rosterCategories);
            selectMatches=roster.Button("Select all",SelectRosterMatches);
            rosterFrame=roster.Button("Locate",FrameSelection);
            rosterDeselect=roster.Button("Deselect",()=>{DynamicMap.i?.UnselectAll();Refresh();});
            roster.Row(selectMatches,rosterFrame,rosterDeselect);
            closeContacts=roster.Button("Back to support",()=>SwitchPage(Page.Support));
            clearFireTarget=roster.Button("Forget target",()=>{LastFireTarget=0;Refresh();});
            roster.Row(closeContacts,clearFireTarget);
            rosterPrev=roster.Button("Previous",()=>TurnRosterPage(-1));
            rosterNext=roster.Button("Next",()=>TurnRosterPage(1));
            roster.Row(rosterPrev,rosterNext);
            legacyF7=roster.Button("OPEN F7 COMMAND MAP",OpenF7);
        }

        private void RosterHome()
        {
            rosterPage=0;
            roster.Scroll.StopMovement();
            roster.Content.anchoredPosition=new Vector2(roster.Content.anchoredPosition.x,0f);
        }

        private void TurnRosterPage(int direction)
        {
            int target=rosterPage+direction;
            RosterHome();
            rosterPage=target;
            Refresh();
        }

        private bool RosterMatch(Unit unit)
        {
            if(rosterQuery.Length==0)return true;
            if(rosterQuery[0]=='#')
            {
                if(rosterQuery.Length==1)return true;
                return uint.TryParse(rosterQuery.Substring(1),out uint exact)&&unit.persistentID.Id==exact;
            }
            return (unit.unitName??"").IndexOf(rosterQuery,StringComparison.OrdinalIgnoreCase)>=0||
                unit.persistentID.Id.ToString().Contains(rosterQuery);
        }

        // Category and permission checks are shared by rendering and click-time
        // validation. A carried squad remains hidden behind its transport.
        private static int UnitCategory(Unit unit,Player player)
        {
            if(unit==null||unit.disabled||player?.HQ==null||unit.HQ.Value!=player.HQ)return -1;
            if(unit.GetComponent<Squad>() is Squad squad)
                return squad.Initialized&&squad.AliveCount>0&&!EmbarkedMapVisibility.Hidden(squad)&&SquadOwnership.CanCommand(squad,player)?1:-1;
            if(unit.GetComponent<FieldWeapon>() is FieldWeapon field)
                return FieldCabin.CarrierId(field)==0?2:-1;
            if(unit is GroundVehicle carrier&&GroundTransport.Capacity(carrier.definition)>0)return 3;
            return ReconDroneAirframe.Is(unit)?4:-1;
        }

        private void FocusRosterMatch()
        {
            // Enter is strictly for locating friendlies. It must never commit a
            // fire mission or demolition when using this same list for targets.
            if(browsingContacts||rosterQuery.Length==0||rosterMatches.Length!=1)return;
            unitSearch.DeactivateInputField();
            SelectRosterMatches();
        }

        private void SelectRosterMatches()
        {
            var map=DynamicMap.i;
            if(browsingContacts||page!=Page.Roster||map==null||
                !GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)return;
            var icons=F.Get<Dictionary<Unit,UnitMapIcon>>(map,"iconLookup");
            if(icons==null)return;
            // Keep large operations within the native 128-unit order limit.
            // If over that limit, explicitly offer the visible page only.
            var targets=rosterMatches.Length>128
                ?rosterMatches.Skip(rosterPage*UnitsPerPage).Take(UnitsPerPage)
                :rosterMatches.AsEnumerable();
            var valid=targets.Where(unit=>UnitCategory(unit,player)>0&&icons.TryGetValue(unit,out var icon)&&icon!=null).ToArray();
            if(valid.Length==0)return;
            map.UnselectAll();
            foreach(var unit in valid)map.SelectIcon(unit);
            FrameSelection();
            Refresh();
        }

        private void RefreshRoster()
        {
            bool contacts=contactCrews!=null||demolitionCrew!=null;
            if(contacts!=browsingContacts)
            {
                if(contacts)savedFriendlySearch=rosterQuery;
                rosterQuery=contacts?"":savedFriendlySearch;
                unitSearch.SetTextWithoutNotify(rosterQuery);
                browsingContacts=contacts;
                RosterHome();
            }
            rosterPlaceholder.text=contacts?"Find reported target by name":"Find unit by name";
            bool searching=unitSearch.text.Length!=0;
            Show(clearUnitSearch,searching);
            NativeCargoView.Place((RectTransform)unitSearch.transform,0,0,searching?-73:0,-34);
            foreach(var tab in rosterCategories)Show(tab,!contacts);
            Show(closeContacts,contacts);
            Show(clearFireTarget,contacts&&demolitionCrew==null&&LastFireTarget!=0);
            Show(legacyF7,!contacts);
            var map=DynamicMap.i;
            var selected=map!=null?F.Get<List<MapIcon>>(map,"selectedIcons"):null;
            var icons=map!=null?F.Get<Dictionary<Unit,UnitMapIcon>>(map,"iconLookup"):null;
            Show(rosterDeselect,!contacts&&selected!=null&&selected.Count>0);
            Show(rosterFrame,!contacts&&selected!=null&&selected.OfType<UnitMapIcon>().Any(icon=>icon!=null&&icon.unit!=null));
            if(icons==null||selected==null||!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null)
            {
                rosterMatches=Array.Empty<Unit>();
                HideRows(rosterRows,0);
                Show(selectMatches,false);Show(rosterNext,false);Show(rosterPrev,false);
                return;
            }
            if(contacts){RefreshContacts(player);return;}

            for(int i=0;i<rosterCategories.Length;i++)
            {
                var tab=rosterCategories[i];
                tab.interactable=i!=rosterFilter;
                tab.GetComponentInChildren<TMP_Text>(true).color=i==rosterFilter?
                    FlightStyle.Accent:FlightStyle.Ink;
            }
            var units=icons.Where(pair=>pair.Value!=null).Select(pair=>pair.Key).Where(unit=>{
                int type=UnitCategory(unit,player);
                return type>0&&(rosterFilter==0||type==rosterFilter);
            }).OrderBy(u=>u.unitName).ThenBy(u=>u.persistentID.Id);
            DrawRoster(units,unit=>unit.unitName+
                (RecentDeployments.Contains(unit.persistentID.Id)?" · recent":""),
                unit=>{
                    if(UnitCategory(unit,player)<0||!icons.TryGetValue(unit,out var icon)||icon==null)return;
                    if(selected.Contains(icon))map.DeselectIcon(unit);else map.SelectIcon(unit);
                    Refresh();
                },"No matching units. Try All or clear the search.",unit=>selected.Contains(icons[unit]));
            int count=rosterMatches.Length;
            if(count>0)
                summary.text=count+(count==1?" match":" matches")+"  ·  "+selected.Count+" selected\n"+
                    (count==1&&rosterQuery.Length>0?"Press Enter to locate this unit.":"Click rows to add or remove units.");
        }

        private void DrawRoster(IEnumerable<Unit> candidates,Func<Unit,string> label,Action<Unit> choose,string empty,
            Func<Unit,bool> selected=null)
        {
            var units=candidates.Where(RosterMatch).ToArray();
            rosterMatches=units;
            int pages=Math.Max(1,(units.Length+UnitsPerPage-1)/UnitsPerPage);
            rosterPage=Mathf.Clamp(rosterPage,0,pages-1);
            Show(rosterPrev,rosterPage>0);
            Show(rosterNext,rosterPage+1<pages);
            Text(rosterPrev,"Previous "+rosterPage+"/"+pages);
            Text(rosterNext,"Next "+(rosterPage+2)+"/"+pages);
            Show(selectMatches,selected!=null&&units.Length>0);
            Text(selectMatches,units.Length>128?"Select page":units.Length==1?"Find unit":"Select "+units.Length);
            int row=0;
            foreach(var unit in units.Skip(rosterPage*UnitsPerPage).Take(UnitsPerPage))
            {
                bool active=selected!=null&&selected(unit);
                SetRow(rosterRows,row,roster.Content,(active?"[+] ":"")+label(unit),()=>choose(unit));
                var button=rosterRows[row++];
                Color tone=active?FlightStyle.Active:FlightStyle.Key;
                if(button.colors.normalColor!=tone)FlightStyle.Tint(button,tone);
                var text=button.GetComponentInChildren<TMP_Text>(true);
                text.color=active?FlightStyle.Accent:FlightStyle.Ink;
                text.margin=new Vector4(7,0,6,0);
                text.alignment=TextAlignmentOptions.MidlineLeft;
                text.enableAutoSizing=true;
                text.fontSizeMin=12;
                text.fontSizeMax=15;
            }
            HideRows(rosterRows,row);
            if(legacyF7.transform.GetSiblingIndex()!=roster.Content.childCount-1)legacyF7.transform.SetAsLastSibling();
            if(units.Length==0)summary.text=empty;
        }

        private void ShowContacts(bool demolition)
        {
            var operators=demolition?Selection(DynamicMap.i):Array.Empty<Squad>();
            if(demolition&&operators.Length!=1)
            {
                SetFeedback(MapOrderReceipt.State.Rejected,"Select one deployed demolition squad.");
                return;
            }
            SwitchPage(Page.Roster);
            if(demolition)demolitionCrew=operators[0];
            else contactCrews=IndirectMapInput.Selection(DynamicMap.i);
            Refresh();
            roster.Scroll.verticalNormalizedPosition=1f;
        }
        private void RefreshContacts(Player player)
        {
            var crews=contactCrews?.Where(unit=>unit!=null&&!unit.disabled).ToArray()??Array.Empty<Unit>();
            bool demolition=demolitionCrew!=null;
            var contacts=NativeContacts.For(player.HQ).Where(u=>u!=null&&!u.disabled&&
                (demolition?u is Building:IndirectFire.IsTarget(player.HQ,u)));
            summary.text=demolition?"Choose a building to demolish":"Choose a reported fire target";
            // Distinguish identical reports by range from the nearest selected crew.
            string ContactLabel(Unit unit)
            {
                if((!demolition&&crews.Length==0)||!player.HQ.TryGetKnownPosition(unit,out var known))return unit.unitName;
                var point=known.ToLocalPosition();
                float metres=demolition?Vector3.Distance(point,demolitionCrew.transform.position):
                    Mathf.Sqrt(crews.Min(crew=>(point-crew.transform.position).sqrMagnitude));
                return unit.unitName+"  ·  "+(metres<1000?metres.ToString("0")+" m":(metres*.001f).ToString("0.0")+" km");
            }
            DrawRoster(contacts.OrderBy(unit=>demolition?
                    (unit.transform.position-demolitionCrew.transform.position).sqrMagnitude:
                    crews.Length==0?0:crews.Min(crew=>(unit.transform.position-crew.transform.position).sqrMagnitude)),
                ContactLabel,unit=>{
                    if(!NativeContacts.KnownEnemy(player.HQ,unit))
                    {
                        SetFeedback(MapOrderReceipt.State.Rejected,"That contact is no longer available.");
                        Refresh();
                        return;
                    }
                    if(demolition)
                    {
                        if(demolitionCrew==null||demolitionCrew.Vehicle==null||demolitionCrew.Vehicle.disabled)
                        {
                            SetFeedback(MapOrderReceipt.State.Rejected,"The demolition squad is no longer available.");
                            Refresh();
                            return;
                        }
                        SquadNet.RequestSquad(demolitionCrew.Vehicle.persistentID.Id,10,unit.persistentID.Id);
                    }
                    else if(crews.Length>0)
                    {
                        LastFireTarget=unit.persistentID.Id;
                        MapOrderReceipt.Send(MapOrderReceipt.Fire(AwaitHost(),IndirectFire.EncodeUnits(crews,unit.GlobalPosition(),LastFireTarget)));
                    }
                },"No matching contacts have been reported.");
        }
    }
}
