using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using PageView = NOInfantry.Squads.NativeInfantryPage;
using Tool = NOInfantry.Squads.NativeInfantryPage.MapTool;

namespace NOInfantry.Squads
{
    // Keep expansion state out of the stock assembly. A page may be rebuilt
    // during a mission or replaced entirely when the player changes aircraft.
    [HarmonyPatch]
    internal static class VcsMapHooks
    {
        // Native tools are non-negative. Using a private sentinel lets the
        // panel retain its ordinary cursor capture and right-click cancellation.
        const Tool Passenger = (Tool)(-1);
        static readonly ConditionalWeakTable<PageView,Actions> panels = new ConditionalWeakTable<PageView,Actions>();
        static bool returning;
        static TMP_Text marker;
        static float retryFont;

        sealed class Actions
        {
            internal readonly Button lead,regroup,zone,next;
            internal Actions(PageView page)
            {
                var list = page.support;
                lead = list.Button("TAKE LEAD  [E]", Vcs.TakeSelected);
                regroup = list.Button("REGROUP", Vcs.RegroupSelected);
                zone = list.Button("SET DROP-OFF", () => page.Begin(Passenger));
                next = list.Button("NEXT SQUAD  →", () => { VcsManifest.Cycle(1); page.Refresh(); });
                list.Row(lead,regroup);
                list.Row(zone,next);
                PageView.Skin(lead,true);
                PageView.Skin(zone,true);
                int first = page.selectionHint.transform.GetSiblingIndex()+1;
                lead.transform.parent.SetSiblingIndex(first);
                zone.transform.parent.SetSiblingIndex(first+1);
            }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PageView),"BuildOrderDesk")]
        static void Build(PageView __instance)
        {
            panels.Remove(__instance);
            panels.Add(__instance,new Actions(__instance));
        }

        [HarmonyPrefix, HarmonyPatch(typeof(PageView),"RefreshDesk")]
        static void CheckSeat(PageView __instance)
        {
            if(__instance.tool==Passenger && !VcsJourney.Aboard) __instance.tool=Tool.None;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(PageView),"RefreshActions")]
        static void ShowActions(PageView __instance, Squad[] squads, FieldWeapon[] fields, Unit[] crews,
            int droneCount, int vehicles, ref string help)
        {
            var p=__instance;
            if(!panels.TryGetValue(p,out var a))return;
            bool orders=p.page==PageView.Page.Orders;
            bool free=p.tool==Tool.None;
            bool infantry=orders && free && squads.Length==1 && squads[0] && droneCount==0 && fields.Length==0;
            var row=VcsManifest.Current;
            bool passenger=orders && free && row!=null;
            bool riding=orders && VcsJourney.Aboard;
            bool join=passenger && (!row.Live || row.Live!=VcsLink.Local);
            PageView.Show(a.lead,infantry || join);
            PageView.Show(a.regroup,infantry);
            PageView.Text(a.lead,join?row.State==VcsManifest.Access.Ask?"ASK PILOT  [E]":"JOIN SQUAD  [E]":"TAKE LEAD  [E]");
            a.lead.interactable=!VcsManifest.Pending && !VcsLink.Pending &&
                (join ? row.Takeable : infantry && VcsRules.Leader(squads[0])>=0);
            PageView.Show(a.next,passenger && VcsManifest.Count>1);
            PageView.Show(a.zone,riding && (free || p.tool==Passenger));
            p.SetToolLabel(a.zone,Passenger,VcsJourney.OtherPilot?"REQUEST LZ":VcsJourney.Tracking?"CHANGE LZ":"SET DROP-OFF");
            if(!passenger && !riding)return;
            PageView.Show(p.openPlan,false);
            PageView.Show(p.accessAircraft,false);
            PageView.Show(p.dropQuick,false);
            p.selectionHint.gameObject.SetActive(false);
            if(passenger)
            {
                p.summary.text=VcsManifest.Carrier.definition.unitName+"   /   "+VcsManifest.Number+" of "+VcsManifest.Count+
                    "\n"+row.Name+"   /   "+row.Count+" aboard";
                help=row.Takeable?"Select a squad aboard, then click "+row.Status+" or press E.":row.Status;
            }
            if(p.tool==Passenger)help="Click clear ground for the transport to drop your squad.";
            if(riding && free)
            {
                if(!passenger && squads.Length==0 && fields.Length==0 && vehicles==0 && droneCount==0 && crews.Length==0)
                    p.summary.text=VcsLink.Local.Spec.Name+"\n"+(VcsJourney.Tracking?VcsJourney.Phase:"Aboard transport");
                help=VcsJourney.OtherPilot?"Choose REQUEST LZ, then click a destination.":"Choose SET DROP-OFF and click clear ground.";
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(PageView),"Commit")]
        static bool Commit(PageView __instance, GlobalPosition __0, ref bool __result)
        {
            if(__instance.tool!=Passenger)return true;
            if(VcsCommand.Busy){__result=false;return false;}
            __instance.tool=Tool.None;
            VcsJourney.Order(__0);
            __result=true;
            return false;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(ParachutePlan),"MapInput")]
        static bool MapInput(DynamicMap __0,ref bool __result)
        {
            if(VcsCommand.Busy){__result=false;return false;}
            if(!VcsJourney.Aboard || !__0 || !MissionManager.IsRunning || PageView.HasActiveTool ||
                IndirectMapInput.ConsumedFrame==Time.frameCount || Time.unscaledTime<ParachutePlan.suppressUntil ||
                Plugin.MarkLZShortcut==null || !Plugin.MarkLZShortcut.Value.IsDown() ||
                PageView.BlocksScreenPoint(Input.mousePosition) || !__0.TryGetCursorCoordinates(out var at))return true;
            ParachutePlan.marking=null;
            ParachutePlan.suppressUntil=Time.unscaledTime+.25f;
            VcsJourney.Order(at);
            __result=false;
            return false;
        }

        // Read-only route pin. Never add it to the saved landing zone collection
        // or to the native marker hit-test list.
        [HarmonyPostfix, HarmonyPatch(typeof(NativeLandingZoneMarkers),"Reset")]
        static void ResetPin()
        {
            if(marker){marker.gameObject.SetActive(false); Object.Destroy(marker.gameObject);}
            marker=null;
            retryFont=0f;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(NativeLandingZoneMarkers),"Refresh")]
        static void RefreshPin(DynamicMap __0)
        {
            var image=__0 && DynamicMap.mapMaximized && (VcsCommand.ChoosingInsertion||VcsJourney.Tracking) ? F.Get<GameObject>(__0,"mapImage") : null;
            if(!image)
            {
                if(marker && marker.gameObject.activeSelf)marker.gameObject.SetActive(false);
                return;
            }
            float factor=F.Get<float>(__0,"mapDisplayFactor"), scale=Mathf.Abs(image.transform.localScale.x);
            var point=VcsCommand.ChoosingInsertion?VcsCommand.InsertionPoint:VcsJourney.Point;
            var pos=new Vector3(point.x*factor,point.z*factor,0f);
            if(!NativeLandingZoneMarkers.ValidMapProjection(factor,scale) ||
                float.IsNaN(pos.sqrMagnitude) || float.IsInfinity(pos.sqrMagnitude))
            {
                if(marker)marker.gameObject.SetActive(false);
                return;
            }
            if(marker && (marker.transform.parent!=image.transform || !NativeLandingZoneMarkers.ValidFont(marker)))ResetPin();
            if(!marker)
            {
                if(Time.unscaledTime<retryFont)return;
                var donor=__0.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(NativeLandingZoneMarkers.ValidFont);
                var font=donor?donor.font:TMP_Settings.defaultFontAsset;
                if(!donor && !NativeLandingZoneMarkers.ValidAsset(font))
                    font=Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(NativeLandingZoneMarkers.ValidAsset);
                if(!font){retryFont=Time.unscaledTime+1f;return;}
                var go=new GameObject("VCS passenger destination",typeof(RectTransform));
                go.SetActive(false);
                go.transform.SetParent(image.transform,false);
                marker=go.AddComponent<TextMeshProUGUI>();
                marker.font=font;
                marker.fontSharedMaterial=donor?donor.fontSharedMaterial:font.material;
                marker.fontSize=14;
                marker.alignment=TextAlignmentOptions.Center;
                marker.raycastTarget=false;
                marker.rectTransform.sizeDelta=new Vector2(110,52);
                marker.color=new Color(1f,.78f,.36f,1f);
            }
            var t=marker.transform;
            if(t.localPosition!=pos)t.localPosition=pos;
            if(t.localScale!=Vector3.one/scale)t.localScale=Vector3.one/scale;
            if(t.rotation!=Quaternion.identity)t.rotation=Quaternion.identity;
            const string prefix="\n<mark=#071A1ED6><b>[ + ]</b></mark>\n<mark=#071A1ED6><b> ";
            const string suffix=" </b></mark>";
            string label=VcsCommand.ChoosingInsertion?prefix+"PENDING"+suffix:VcsJourney.Transit?prefix+"ROUTE"+suffix:prefix+"YOUR LZ"+suffix;
            if(marker.text!=label)marker.text=label;
            if(!marker.gameObject.activeSelf)marker.gameObject.SetActive(true);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(TransportUI),"Request")]
        static bool FlightShortcuts(int __0) =>
            !VcsView.Active || (__0!=37 && __0!=0) || TransportUI.IsOpen;

        [HarmonyPostfix, HarmonyPatch(typeof(MenuFlightSafety),"Blocked",MethodType.Getter)]
        static void FlightGate(ref bool __result) => __result|=VcsView.Active || VcsDeath.Blocked;

        internal static void ReturnToAircraft()
        {
            MenuFlightSafety.ArmFireRelease();
            returning=GameManager.playerInput!=null && GameManager.playerInput.GetButton("Fire");
        }

        [HarmonyPostfix, HarmonyPatch(typeof(MenuFlightSafety),"StationFire")]
        static void PreventHeldFire(Unit __1,ref bool __result)
        {
            if((returning || VcsView.Active) && MenuFlightSafety.Local(__1))__result=false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(MenuFlightSafety),"ObserveFire")]
        static void Release(PilotPlayerState __0,bool __1)
        {
            if(!returning || __1 || MenuFlightSafety.Blocked || __0==null)return;
            var pilot=F.Get<Pilot>(__0,"pilot");
            if(pilot && MenuFlightSafety.Local(pilot.aircraft))returning=false;
        }
    }
}
