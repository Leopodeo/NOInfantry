using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        internal static void DeliveryPin(GlobalPosition location,string name)
        {
            if(!DynamicMap.mapMaximized)return;
            var old=GUI.matrix;var tint=GUI.color;
            try
            {
                GUI.matrix=Matrix4x4.Scale(new Vector3(Scale,Scale,1));
                Marker(location,name,Gold);
            }
            finally{GUI.matrix=old;GUI.color=tint;}
        }
    }

    internal static partial class VcsDeployment
    {
        static bool compact,flightTab,placing,restore,utility;
        static MapTap orderTap;
        static int blockUntil;
        static uint redirect;
        static Directive scratch;
        static readonly string[] quickTabs={"All","Infantry","Fire","Support","Recon","Armour","Air support"};
        static readonly List<Ticket> tickets=new();
        static int ticketIndex;
        sealed class Ticket
        {
            internal uint Id;
            internal uint Customer;
            internal bool Movable,Support,Joined,Airborne;
            internal string Title=>Support?"Air support":Joined?(Airborne?"Airborne deployment":"Ground Forces"):"Reinforcements";
            internal Directive Plan;
            internal string Summary,Detail,State;
            internal float Last;
        }
        internal static int ReinforcementCount=>tickets.Count;
        internal static string ReinforcementSummary=>CurrentTicket?.Summary??"No active reinforcements";
        internal static void OpenReinforcements()
        {
            if(Open||pending!=0||!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ)return;
            if(tickets.Count==0){Vcs.Notify("No active reinforcements");return;}
            // The tracker remains readable after an airfield is lost, even if a
            // fresh deployment cannot be bought.
            Vcs.Roster=false;VcsFirePanel.Close();VcsPad.Reset();Open=true;compact=true;
            trackerOnly=true;CursorManager.SetFlag(Flag,true);ShieldDeployment();
            SetEditor(Editor.Active);
        }
        static void ChangeTicket(int d)
        {
            if(tickets.Count==0)return;
            ticketIndex=(ticketIndex+d+tickets.Count)%tickets.Count;
            RefreshTicket();
        }
        static void RefreshTicket()
        {
            if(editor==Editor.Active)editVersion++;
            var current=CurrentTicket;
            if(current==null){MissionStrip.Remove("reinforce");return;}
            string title=current.Title+(tickets.Count>1?" · "+tickets.Count:"");
            string guidance=current.Support?"Binoculars   /   N for priority support":
                (current.Airborne?destinations[(int)current.Plan.Method]+"   /   ":"")+instructions[(int)current.Plan.Post];
            // Personal insertions already have the passenger HUD and YOUR LZ marker.
            // Keep the order under Missions for reroutes without a second HUD strip.
            MissionStrip.Report("reinforce",title,current.State,current.Detail,6f,guidance,current.Id,deskOnly:current.Joined);
        }
        static void SendTicket(Sortie m,Reinforcement live,string state,bool done)
        {
            using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
            byte flags=(byte)((m.Joined?2:0)|(m.Elements.Any(e=>e.Lift!=null)?4:0));
            w.Write(m.Id);w.Write(flags);w.Write((byte)0);w.Write(done);
            w.Write(!done&&m.Elements.Any(e=>!e.Completed&&e.Transport&&e.Team&&e.Team.Mode==SquadMode.Carried));
            var u=live?.Transport;if(!u)u=live?.Unit;
            var active=live?.Order??m.Plan;
            float km=u?ParaFlight.Horizontal(u.GlobalPosition()-active.Site).magnitude*.001f:0;
            string detail=u?u.unitName+"   "+km.ToString("0.0")+" km":m.Elements.Count+" elements";
            if(u&&u.rb&&live.Transport)detail+="   "+Mathf.RoundToInt(u.rb.linearVelocity.magnitude*3.6f)+" km/h";
            w.Write(state.Length>85?state.Substring(0,85):state);
            w.Write(detail.Length>76?detail.Substring(0,76):detail);
            w.Write(m.Customer.NetId);
            active.Write(w);
            if(m.Peer==null)MissionUpdate(stream.ToArray());else SquadNet.SendAuthenticated(m.Peer,Report,stream.ToArray());
        }
        static void MissionUpdate(byte[] b)
        {
            // Order IDs are local to each buyer, not globally unique. Verify the
            // recipient even for terminal messages and host-local delivery.
            if(b.Length<24||b.Length>800||b[4]>6||(b[4]&1)!=0&&b[4]!=1)return;
            uint customer=BitConverter.ToUInt32(b,b.Length-14);
            if(!GameManager.GetLocalPlayer<Player>(out var buyer)||!buyer||buyer.NetId!=customer||
                customer==0&&!NetworkManagerNuclearOption.i.Server.Active)return;
            using var r=new BinaryReader(new MemoryStream(b));
            uint id=r.ReadUInt32();r.ReadUInt16();
            bool done=r.ReadBoolean(),movable=r.ReadBoolean();
            string state=r.ReadString(),detail=r.ReadString();
            if(r.BaseStream.Position!=b.Length-14)return;
            int k=b.Length-10;
            if(b[k]>4||b[k+1]>3)return;
            var plan=new Directive{Set=true,Method=(Delivery)b[k],Post=(OnArrival)b[k+1],
                Site=new GlobalPosition(BitConverter.ToSingle(b,k+2),0,BitConverter.ToSingle(b,k+6))};
            var card=tickets.Find(t=>t.Id==id&&t.Customer==customer);
            if(done)
            {
                if(card!=null)tickets.Remove(card);
                string origin=card?.Title??(b[4]==1?"Air support":(b[4]&2)!=0?"Ground Forces":"Reinforcements");
                Vcs.Notify(origin+"   /   "+state);
                RefreshTicket();
                return;
            }
            bool added=card==null;
            if(added){card=new Ticket{Id=id,Customer=customer};tickets.Add(card);}
            card.Joined=(b[4]&2)!=0;card.Airborne=(b[4]&4)!=0;
            card.Support=b[4]==1;card.Detail=detail;card.State=state;card.Movable=!card.Support&&movable;
            card.Plan=plan;card.Summary=detail+"   /   "+state;card.Last=Time.time;
            if(added||card==CurrentTicket)RefreshTicket();
            else if(editor==Editor.Active)editVersion++;
        }
        static Ticket CurrentTicket=>tickets.Count==0?null:tickets[ticketIndex=Mathf.Clamp(ticketIndex,0,tickets.Count-1)];
        static void TicketTick()
        {
            if(tickets.Count==0)return;
            bool valid=GameManager.GetLocalPlayer<Player>(out var buyer)&&buyer;
            int was=tickets.Count;
            for(int i=tickets.Count-1;i>=0;i--)
                if(!valid||buyer.NetId!=tickets[i].Customer||Time.time-tickets[i].Last>18)tickets.RemoveAt(i);
            if(was!=tickets.Count)RefreshTicket();
        }
        static void ReinforcementClear()
        {
            supportFlights.Clear();sorties.Clear();tickets.Clear();aircraftList.Clear();stations.Clear();
            departures.Clear();filter=FlightFilter.All;ResetBays();cargoPick=false;
            ticketIndex=blockUntil=0;dispatching=null;directive=scratch=default;
            draft=default;editRow=fitSlot=planSlot=0;trackerOnly=false;SetEditor(Editor.None);
            arms=null;nextSupport=0;utility=placing=flightTab=compact=false;redirect=0;
            MissionStrip.Remove("reinforce");
        }
        static void UtilitySend(byte[] bytes)
        {
            utility=true;expiration=Time.unscaledTime+8;status="Waiting for command";MapOrderReceipt.Send(bytes);
        }
        static bool UtilityReceipt(Result r)
        {
            if(!utility||!pending.Equals(r.Id)||pending==0)return false;
            pending=0;utility=false;status=r.Text;Vcs.Notify(status);
            if(r.Accepted>0){Close();VcsAudio.Cue(2);}else VcsAudio.Cue(3);
            return true;
        }

        internal static void Reinforce()
        {
            if(Open||pending!=0||VcsLink.Pending||enterId!=0||AtHangar||!GameManager.GetLocalPlayer<Player>(out var p))return;
            Show(p);
            if(!Open)return;
            compact=true;join=false;flightTab=false;blockUntil=Time.frameCount+2;
            if(VcsLink.Local&&VcsLink.Local.Vehicle)site=bases.OrderBy(b=>(b.Center-VcsLink.Local.Vehicle.GlobalPosition()).sqrMagnitude).First();
            else if(VcsVehicle.Local)site=bases.OrderBy(b=>(b.Center-VcsVehicle.Local.GlobalPosition()).sqrMagnitude).First();
            if(types.Count==0)CompactTab(p,6);
        }
        static void PickCargoZone()
        {
            cargoPick=true;PickOrders(null);
            if(!placing)cargoPick=false;
        }
        static void PickOrders()=>PickOrders(null);
        static void PickOrders(Ticket reroute)
        {
            if(!DynamicMap.i||NativeInfantryPage.HasActiveTool){status="Close other map tools first";return;}
            if(!cargoPick&&reroute==null&&cart.Count>0&&cart.All(e=>e.Position||e.Fly)&&!directive.Set)
            {status="Only mobile AI units can receive LZ orders";return;}
            if(Embedded)
            {
                // Leaving the aircraft preview restores the real map camera.
                // Keep the entire draft, including the selected lift and base.
                menu.ReturnToMap();
                Open=true;CursorManager.SetFlag(Flag,true);ShieldDeployment();
            }
            redirect=reroute?.Id??0;
            scratch=reroute?.Plan??directive;
            if(redirect==0&&cart.Count>0&&!cart.Any(v=>v.Air))scratch.Method=Delivery.Land;
            if(!scratch.Set&&scratch.Method==Delivery.Land&&cart.Any(v=>v.Air&&v.Type&&AIAircraftPolicy.FixedWing(v.Type.unitPrefab.GetComponent<Aircraft>())))
                scratch.Method=Delivery.Straight;
            placing=true;restore=!DynamicMap.mapMaximized;
            if(shield)shield.SetActive(false);
            if(restore)DynamicMap.i.Maximize();
            orderTap=default;blockUntil=Time.frameCount+2;status=null;
        }
        static void EndPlacement()
        {
            if(restore&&DynamicMap.i&&DynamicMap.mapMaximized)DynamicMap.i.Minimize();
            if(shield)shield.SetActive(true);
            placing=cargoPick=false;blockUntil=Time.frameCount+2;
        }
        static Rect PlanBar=>new Rect(Screen.width/VcsDismount.Scale*.5f-346,60,692,79);
        static void PlacementOverlay()
        {
            var bar=PlanBar;float x=bar.x,y=bar.y;
            Fill(bar,Wash(Glass,.96f));
            if(cargoPick)
            {
                Caption(new Rect(x+14,y+3,660,29),status??"Select cargo zone    /    Click ground     Drag to pan     Wheel to zoom     RMB to cancel",status==null?Heading:Mark,14);
                Caption(new Rect(x+14,y+36,490,30),(bayMethod??"Cargo delivery")+"    /    The crew selects a clear approach.",Sea,14);
                Button(new Rect(x+521,y+36,158,32),"Cancel",false,false);return;
            }
            Caption(new Rect(x+14,y+3,660,29),status??"Select a landing zone    /    Click ground     Drag to pan     Wheel to zoom     RMB to cancel",status==null?Heading:Mark,14);
            bool chooseMethod=redirect==0&&(cart.Count==0||cart.Any(i=>i.Air));
            Button(new Rect(x+12,y+36,170,32),chooseMethod?destinations[(int)scratch.Method]+"    ›":
                redirect!=0?destinations[(int)scratch.Method]:"Ground move",chooseMethod,false,chooseMethod);
            Button(new Rect(x+189,y+36,166,32),instructions[(int)scratch.Post]+"    ›",true,false);
            Button(new Rect(x+362,y+36,152,32),redirect==0?"Clear LZ":"Keep route",false,false);
            Button(new Rect(x+521,y+36,158,32),"Cancel",false,false);
        }
        static void PlacementInput()
        {
            if(Time.frameCount<blockUntil)return;
            if(!OnMap||Input.GetKeyDown(KeyCode.Backspace)||Input.GetKeyDown(KeyCode.Escape)||
               Input.GetMouseButtonDown(1)||VcsPad.Back){EndPlacement();return;}
            var at=VcsDismount.Cursor;
            if(PlanBar.Contains(at))
            {
                orderTap=default;
                if(Input.GetMouseButtonDown(0)&&at.y>=PlanBar.y+36)
                {
                    float x=at.x-PlanBar.x;
                    if(cargoPick){if(x>=521)EndPlacement();return;}
                    status=null;
                    if(x<189)
                    {
                        if(redirect==0&&(cart.Count==0||cart.Any(i=>i.Air)))
                            scratch.Method=(Delivery)(((int)scratch.Method+1)%destinations.Length);
                    }
                    else if(x<362)scratch.Post=(OnArrival)(((int)scratch.Post+1)%instructions.Length);
                    else{if(x<520&&redirect==0)directive=default;EndPlacement();}
                }
                return;
            }
            if(!orderTap.Released()&&!VcsPad.Confirm&&!VcsPad.PointDown)return;
            if(NativeInfantryPage.BlocksScreenPoint(Input.mousePosition)||!DynamicMap.i.TryGetCursorCoordinates(out var pos)||
                !SquadCommandUI.TryMapGround(pos,out var ground))
            {status="Choose clear ground on the map";return;}
            if(cargoPick)
            {
                if(LaunchField==null||ParaFlight.Horizontal(ground-LaunchField.Center).sqrMagnitude>60000f*60000f)
                {status="Choose a cargo zone within 60 km";return;}
                cargoZone=new Directive{Set=true,Site=ground};EndPlacement();status=null;return;
            }
            scratch.Set=true;scratch.Site=ground;
            if(redirect==0)
            {
                if(cart.Count>0&&!DirectiveAllowed(cart,scratch,out status))return;
                directive=scratch;EndPlacement();status="LZ set   /   "+destinations[(int)directive.Method]+"   /   "+DirectiveLabel;return;
            }
            EndPlacement();
            RedirectLz(redirect,scratch);
        }
        static void RedirectLz(uint id,Directive target)
        {
            if(pending!=0||id==0||!target.Set)return;
            using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
            pending=MapOrderReceipt.NextId();
            w.Write(pending);w.Write(Action);w.Write((ushort)0);w.Write((byte)2);w.Write((byte)0);w.Write(id);
            target.Write(w);UtilitySend(stream.ToArray());
        }
        [HarmonyPrefix,HarmonyPriority(Priority.First+201),HarmonyPatch(typeof(DynamicMap),"SelectFromMap")]
        static bool DeploymentClick()=>!Open;
        [HarmonyPrefix,HarmonyPriority(Priority.First+201),HarmonyPatch(typeof(DynamicMap),"MapControls")]
        static bool DeploymentMap()=>!Open||placing&&!Input.GetMouseButtonDown(1)&&!PlanBar.Contains(VcsDismount.Cursor);

        static void CompactInput(Player p)
        {
            if(Time.frameCount<blockUntil)return;
            bool next=Input.GetKeyDown(KeyCode.Tab)||VcsPad.NextDown;
            if(next){CompactTab(p,flightTab?0:tab+1);return;}
            int scroll=Input.mouseScrollDelta.y>0||Input.GetKeyDown(KeyCode.UpArrow)||VcsPad.Up?-1:
                Input.mouseScrollDelta.y<0||Input.GetKeyDown(KeyCode.DownArrow)||VcsPad.Down?1:0;
            if(flightTab)
            {
                if(scroll!=0)
                {
                    if(bayTab==BayTab.Stores)storeRow=Mathf.Clamp(storeRow+scroll,0,Math.Max(0,stations.Count-VisibleStores));
                    else bayOffset=Mathf.Clamp(bayOffset+scroll,0,Math.Max(0,BayLineCount()-VisibleBayRows));
                }
                if(Input.GetKeyDown(KeyCode.Return)||VcsPad.FireDown)
                {
                    if(bayTab==BayTab.Cargo)PurchaseCargo();
                    else if(bayTab==BayTab.Troops){if(HasBayTeam)Send();}
                    else PurchaseFlight(p);
                    return;
                }
            }
            else if(types.Count>0)
            {
                if(scroll!=0)Select(selected+scroll);
                if(Input.GetKeyDown(KeyCode.R)||VcsPad.Right)Transport(1);
                if(VcsPad.Left)Transport(-1);
                if(Input.GetKeyDown(KeyCode.Space)||VcsPad.Confirm)Add();
                if(Input.GetKeyDown(KeyCode.Return)||VcsPad.FireDown){Send();return;}
            }
            if(Input.GetMouseButtonDown(0))CompactLayout(p,true);
        }
        static void CompactTab(Player p,int n)
        {
            status=null;flightTab=n==6;
            if(flightTab){filter=FlightFilter.All;ListFlights(p);}else{ResetBays();SetTab(n);}
        }
        static void CompactLayout(Player p,bool input)
        {
            float w=Screen.width/VcsDismount.Scale,h=Screen.height/VcsDismount.Scale;
            float x=(w-685)*.5f,y=(h-541)*.48f;
            Rect R(float a,float b,float c,float d)=>new Rect(x+a,y+b,c,d);
            bool B(float a,float b,float c,float d,string label,bool active=false,bool enable=true)=>Button(R(a,b,c,d),label,active,input,enable);
            void T(float a,float b,float c,string t,Color col,int size=14,bool bold=false)
            {if(!input)Caption(R(a,b,c,25),t,col,size,bold);}
            if(!input)
            {
                Fill(R(0,0,685,541),Wash(Glass,.975f));Fill(R(0,0,3,44),Sea);
                Fill(R(12,46,661,1),Border);Fill(R(12,413,661,1),Border);
            }
            T(14,10,208,"Reinforcements",Heading,19,true);
            T(222,11,143,flightTab&&bayTab!=BayTab.Troops?VcsTransport.CostLabel(p.Allocation):points+" / "+Capacity+" DP",Sea,14,true);
            if(B(649,9,25,26,"×")){Close();return;}
            if(B(370,9,26,26,"‹")||B(610,9,26,26,"›"))
            {
                CycleBase(VcsDismount.Cursor.x<x+450?-1:1);if(flightTab)ListFlights(p);return;
            }
            T(407,10,197,site.DisplayName??site.UniqueName,Heading);
            for(int i=0;i<quickTabs.Length;i++)
                if(B(12+i*95,54,92,27,quickTabs[i],flightTab?i==6:tab==i)){CompactTab(p,i);return;}
            if(flightTab&&bayTab==BayTab.Cargo)
            {
                if(B(12,497,174,31,"Clear manifest",false,bayManifest.Count>0))
                {bayManifest.Clear();bayTotal=0;bayMethod=status=null;return;}
            }
            else if(B(12,497,174,31,flightTab&&bayTab==BayTab.Stores?"Saved loadouts":"Planner & presets"))
            {SetEditor(flightTab&&bayTab==BayTab.Stores?Editor.Stores:Editor.Formation);return;}
            if(B(523,497,149,31,"Active   "+tickets.Count,tickets.Count>0,tickets.Count>0))
            {SetEditor(Editor.Active);return;}
            if(!flightTab)
            {
                if(B(193,497,158,31,"Mechanized")){QuickDraft(p,false);return;}
                if(B(357,497,159,31,"Airborne")){QuickDraft(p,true);return;}
            }
            if(flightTab)
            {
                FlightLayout(p,input,x,y);
                return;
            }
            if(types.Count==0)
            {
                T(15,107,651,"No eligible ground units. Select Air support to request an aircraft.",Faint);
                return;
            }
            for(int i=first;i<Math.Min(first+Visible,types.Count);i++)
            {
                if(B(12,95+(i-first)*30,308,28,types[i].RowName,i==selected)){Select(i);return;}
            }
            T(14,365,301,"Wheel   Browse   /   "+(selected+1)+" of "+types.Count,Faint,12);
            var pick=Choice;
            T(336,91,330,pick.Name,Heading,15,true);
            if(B(336,124,30,29,"‹")||B(641,124,30,29,"›")){Transport(VcsDismount.Cursor.x<x+510?-1:1);return;}
            T(375,125,258,pick.Armor?pick.Group.Station:CarrierName(p),Sea,14,true);
            if(B(336,161,335,29,"+ Add element     "+pick.Cost(p.PlayerRank)+" DP",true,cart.Count<Limit&&pick.Valid())){Add();return;}
            for(int i=0;i<cart.Count;i++)
            {
                var e=cart[i];float sy=199+i*35;
                T(338,sy,143,e.RowName,Heading,13);
                T(484,sy,152,RideLabel(e),e.Air?Sea:Faint,13);
                if(B(641,sy,30,26,"×")){RemoveAt(i);return;}
            }
            if(B(336,345,163,32,directive.Set?"Edit LZ   /   "+destinations[(int)directive.Method]:"Set LZ",directive.Set)){PickOrders();return;}
            if(B(507,345,164,32,DirectiveLabel+"   ›",directive.Set)){CycleDirective();return;}
            var card=CurrentTicket;
            if(card!=null)
            {
                if(B(12,386,56,24,(ticketIndex+1)+" / "+tickets.Count,false,tickets.Count>1)){ChangeTicket(1);return;}
                T(78,385,438,card.Summary,Sea,13);
                if(card.Support)T(526,385,145,"Priority support",Sea,13);
                else if(B(526,385,145,24,"Redirect LZ",false,card.Movable)){PickOrders(card);return;}
            }
            int cost=cart.Sum(z=>z.Cost(p.PlayerRank));
            var feedback=DeployHint(p,cost);
            string guide=directive.Set?"LZ set    /    "+destinations[(int)directive.Method]+"    /    "+DirectiveLabel:
                "AI deployment   /   Choose an LZ or send ground troops to your position";
            if(card==null)T(14,384,653,shapeNames[(int)draft.Layout]+"   "+gaps[draft.Gap]+" m     /     Quick picks replace the draft and never spend points",Faint,12);
            if(feedback==null&&pick.Air)
            {
                int count=Catalog.Specs[pick.Index].Members.Length*Motorbikes.Stride(Catalog.Specs[pick.Index]);
                foreach(var e in cart)if(e.Air&&e.Flight==pick.Flight)
                    count+=Catalog.Specs[e.Index].Members.Length*Motorbikes.Stride(Catalog.Specs[e.Index]);
                guide="Flight "+(char)('A'+pick.Flight)+"   /   "+count+" of "+pick.Seats+" seats with this team   /   "+
                    (pick.Fare==0?"Shares the existing aircraft":"Includes a new aircraft");
            }
            T(14,419,653,feedback??guide,feedback==null?Faint:Mark,13);
            T(14,456,390,"Space   Add      R   Transport      Enter   Dispatch",Faint,13);
            if(B(430,451,241,34,pending!=0?"Requested":"Deploy     "+cost+" DP",true,
               pending==0&&cost<=points&&cart.Count!=0&&Available(site,p)))Send();
        }
    }
}
