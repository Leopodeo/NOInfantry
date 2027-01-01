using System;
using System.Collections.Generic;
using System.IO;
using NuclearOption.Networking;
using HarmonyLib;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        internal const CursorFlags Flag=(CursorFlags)(1<<29);
        internal static bool Menu{get;private set;}
        enum Page { Home, Purchase, Review, Ride, Cancel, Crew, Medical, InsertionPlan }
        sealed class Row
        {
            internal bool Air,Buy,Player;
            internal int Seats;
            internal float Distance,Cost;
            internal string Name,Package,Origin,Family,Pilot;
        }
        sealed class Card
        {
            internal uint Id,Original,UnitId,Net,Team;
            internal bool Crew;
            internal Task Kind;
            internal Phase State;
            internal float Until,Deadline;
            internal string Name,Status,Sender,Detail,Vector,Package;
            internal float Price;
            internal bool Refundable=>Kind==Task.Pickup&&(State==Phase.Reserved||State==Phase.Starting);
            internal Track Track;
            internal float NextVector,NextDoor;
            internal GlobalPosition Point;
            internal bool Answer=>Crew&&State==Phase.Offered;
            internal int Count;
        }
        static readonly List<Row> choices=new();
        static Card card;
        // The highlighted card is the only one that accepts a crew key.
        // Heartbeats for other teams update their own cards without stealing
        // focus. Unanswered offers move forward when the current one ends.
        static readonly List<Card> inbox=new();
        static int IndexOf(uint id)
        {
            for(int i=0;i<inbox.Count;i++)if(inbox[i].Id==id)return i;
            return -1;
        }
        static void FocusOldest()
        {
            card=inbox.Count>0?inbox[0]:null;
            foreach(var next in inbox)if(next.Answer){card=next;break;}
        }
        static bool CycleCrew(int direction)
        {
            if(card==null||!card.Crew||inbox.Count<2||direction==0)return false;
            int start=IndexOf(card.Id);
            for(int i=1;i<inbox.Count;i++)
            {
                var other=inbox[(start+(direction>0?i:-i)+inbox.Count)%inbox.Count];
                if(!other.Crew||other.UnitId!=card.UnitId||other.Net!=card.Net)continue;
                card=other;
                if(!GameManager.IsHeadless)VcsAudio.Cue(2);
                return true;
            }
            return false;
        }
        static void StoreCard(Card value)
        {
            int index=IndexOf(value.Id);
            var prior=index<0?null:inbox[index];
            if(prior!=null)
            {
                inbox[index]=value;
                if(card==prior)
                {
                    card=value;
                    if(prior.Answer&&!value.Answer)
                        foreach(var next in inbox)if(next.Answer){card=next;break;}
                }
                return;
            }
            inbox.Add(value);
            if(card==null||value.Answer&&!card.Answer)card=value;
            if(!GameManager.IsHeadless)VcsAudio.Cue(value.Answer?5:2);
        }
        static void RemoveCard(int index)
        {
            var gone=inbox[index];inbox.RemoveAt(index);
            if(!gone.Crew&&gone.Kind==Task.Handoff)VcsManifest.Handoff(gone.Original,0,0);
            else if(!gone.Crew&&gone.Kind!=Task.Pickup&&gone.Kind!=Task.Medical)
                VcsJourney.PassengerRequestEnded(gone.Team,gone.UnitId,gone.Net,gone.Point);
            if(card!=gone)return;
            if(Menu&&!gone.Crew)Close();
            FocusOldest();
        }
        static uint pending,quote,query;
        static Op operation;
        static float expiration,actionAt,budget,closeNotice;
        static int declinedFrame=-1;
        static bool air;
        static int line,item;
        static string info,notice;
        static Page page;
        static Squad customer;
        static uint actor;

        static void StartRequest(uint number,Op kind,byte[] packet)
        {
            pending=number;operation=kind;expiration=Time.unscaledTime+8f;
            actionAt=Time.unscaledTime+.22f;
            if(kind==Op.Query)query=number;
            MapOrderReceipt.Send(packet);
        }
        static void Order(Op kind,uint ticket=0,int index=-1)
        {
            if(pending!=0)return;
            uint id=MapOrderReceipt.NextId();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(id);w.Write(Action);w.Write((byte)kind);
            if(kind==Op.Query||kind==Op.Purchase||kind==Op.Request)
            {
                if(!customer||!customer.Vehicle||customer!=VcsLink.Local||VcsLink.Assignment(customer)!=actor)
                {Close();return;}
                w.Write(actor);w.Write(customer.Vehicle.persistentID.Id);w.Write(customer.Vehicle.NetId);
                if(kind!=Op.Query)
                {
                    if(index<0||index>=choices.Count||quote==0)return;
                    w.Write(quote);w.Write((byte)index);
                }
            }
            else w.Write(ticket);
            StartRequest(id,kind,stream.ToArray());
        }
        internal static bool ApprovedRide(Unit a,Squad s)=>a&&s&&s.Vehicle&&card!=null&&!card.Crew&&
            card.Kind==Task.Pickup&&card.UnitId==a.persistentID.Id&&a.NetId==card.Net&&
            card.Team==s.Vehicle.persistentID.Id&&card.State!=Phase.Offered;
        internal static void WithdrawClaim(uint number)
        {
            if(number!=0&&card!=null&&card.Original==number&&card.Kind==Task.Handoff&&!card.Crew&&
               Time.unscaledTime>=actionAt)Order(Op.Cancel,card.Id);
        }
        static void Feedback(string message)
        {
            if(string.IsNullOrEmpty(message)||GameManager.IsHeadless)return;
            if(VcsVehicle.Active&&!VcsVehicle.Door){notice=message;closeNotice=Time.unscaledTime+3f;}
            else Vcs.Notify(message);
        }

        static bool Finite(float value)=>Mathf.Abs(value)<1e8f;
        internal static void Receive(byte[] bytes)
        {
            if(bytes==null||bytes.Length<2||bytes.Length>32000)return;
            try
            {
                using var stream=new MemoryStream(bytes);
                using var reader=new BinaryReader(stream);
                var kind=(Wire)reader.ReadByte();
                if(kind==Wire.Ping){ReadPing(reader);return;}
                if(kind==Wire.Driver){ReadDriver(reader);return;}
                if(kind==Wire.Supplies){ReadSupply(reader);return;}
                if(kind==Wire.PurchaseStatus){ReadReturn(reader);return;}
                if(kind==Wire.Options)
                {
                    uint id=reader.ReadUInt32(),tag=reader.ReadUInt32(),token=reader.ReadUInt32();
                    if(!Menu||query==0||id!=query||tag==0||token!=actor||!customer||customer!=VcsLink.Local)return;
                    float balance=reader.ReadSingle();
                    int count=reader.ReadByte();
                    if(count>96)return;
                    var rows=new List<Row>(count);
                    for(int i=0;i<count;i++)
                    {
                        var row=new Row{Air=reader.ReadBoolean(),Buy=reader.ReadBoolean(),Player=reader.ReadBoolean(),
                            Seats=reader.ReadUInt16(),Distance=reader.ReadSingle(),Name=reader.ReadString()};
                        if(row.Player)row.Pilot=reader.ReadString();
                        if(row.Buy)
                        {
                            row.Cost=reader.ReadSingle();row.Package=reader.ReadString();row.Origin=reader.ReadString();
                            row.Family=reader.ReadString();
                        }
                        if(row.Seats==0||!Finite(row.Distance)||row.Distance<0||!Finite(row.Cost)||row.Cost<0)return;
                        rows.Add(row);
                    }
                    if(stream.Position!=stream.Length)return;
                    budget=balance;quote=tag;choices.Clear();choices.AddRange(rows);
                    selectedFlight=0;flightChoices.Clear();
                    for(int i=0;i<rows.Count;i++)if(rows[i].Air&&!rows[i].Buy)flightChoices.Add(i);
                    query=0;line=FindNearest(false)>=0?0:FindNearest(true)>=0?1:2;
                    return;
                }
                if(kind==Wire.Mission)
                {
                    var c=new Card{Id=reader.ReadUInt32(),Original=reader.ReadUInt32(),Kind=(Task)reader.ReadByte(),
                        State=(Phase)reader.ReadByte(),UnitId=reader.ReadUInt32(),Net=reader.ReadUInt32(),
                        Team=reader.ReadUInt32(),Point=new GlobalPosition(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle()),
                        Count=reader.ReadUInt16(),Deadline=reader.ReadSingle(),Name=reader.ReadString(),
                        Status=reader.ReadString(),Sender=reader.ReadString(),Crew=reader.ReadBoolean(),Until=Time.unscaledTime+5f};
                    bool held=c.State==Phase.Reserved;
                    if(held)
                    {
                        if(c.Crew||c.Kind!=Task.Pickup||c.Team==0||c.UnitId!=0||c.Net!=0)return;
                        c.Price=reader.ReadSingle();c.Package=reader.ReadString();
                        if(!(c.Price>0f&&c.Price<1e6f))return;
                        c.Detail=CostLabel(c.Price);
                    }
                    else if(c.UnitId==0||c.Net==0)return;
                    if(stream.Position!=stream.Length||c.Id==0||c.Kind>Task.Straight||c.State>Phase.Reserved||
                        !Finite(c.Deadline)||!Finite(c.Point.x)||!Finite(c.Point.y)||!Finite(c.Point.z))return;
                    c.Deadline+=held?Time.unscaledTime:Time.time;
                    bool fresh=card==null||c.Id!=card.Id;
                    // Do not turn the second press of a refund into a paid
                    // cancellation as the host moves from staging to dispatch.
                    if(!fresh&&Menu&&page==Page.Cancel&&card.Refundable&&!c.Refundable)
                    {
                        page=Page.Ride;actionAt=Time.unscaledTime+.35f;
                        info="Dispatched   /   Confirm return to base for a refund";
                    }
                    if(!fresh&&card.UnitId==c.UnitId&&card.Net==c.Net&&c.Kind==Task.Pickup&&card.Count==c.Count&&card.Point==c.Point)
                        c.Track=card.Track;
                    StoreCard(c);
                    return;
                }
                if(kind==Wire.Joined)
                {
                    if(bytes.Length==13)VcsManifest.Handoff(reader.ReadUInt32(),reader.ReadUInt32(),reader.ReadUInt32());
                    return;
                }
                if(kind==Wire.Closed)
                {
                    uint id=reader.ReadUInt32(),original=reader.ReadUInt32();
                    string reason=reader.ReadString();
                    int index=IndexOf(id);
                    if(stream.Position!=stream.Length||index<0||inbox[index].Original!=original)return;
                    RemoveCard(index);
                    Feedback(reason);
                    return;
                }
                if(kind==Wire.Notice)Feedback(reader.ReadString());
            }
            catch(Exception e)when(e is IOException||e is ArgumentException||e is FormatException)
            { /* Ignore incomplete network snapshots. The next update is self-contained. */ }
        }

        internal static bool Receipt(Result r)
        {
            if(pending==0||r.Id!=pending)return false;
            pending=0;info=r.Text;
            if(operation==Op.SendHome)ReturnReceipt(r.Text);
            if(operation==Op.SupplyList||operation==Op.SupplyLoad){if(r.Accepted==0)SupplyFailure(r.Text);return true;}
            if(r.Accepted==0)
            {
                if(operation==Op.Claim)VcsManifest.Handoff(r.Id,0,0);
                if(operation==Op.Join&&card!=null)VcsManifest.Handoff(card.Original,0,0);
                if(operation==Op.Query)query=0;
                if((operation==Op.Refund||operation==Op.SendHome)&&Menu&&page==Page.Cancel)page=Page.Ride;
                if(operation==Op.Request||operation==Op.Purchase)
                {quote=0;choices.Clear();page=Page.Home;line=0;}
                if(!Menu)Feedback(info);
                if(!GameManager.IsHeadless)VcsAudio.Cue(3);
            }
            else if(operation==Op.Request||operation==Op.Purchase)
            {Close();Feedback(r.Text);}
            else if(operation!=Op.Query&&operation!=Op.Join&&operation!=Op.Cancel&&operation!=Op.Refund)Feedback(r.Text);
            return true;
        }

        static void PilotDoors(Card flight)
        {
            // The core animates each client-side Ibis rig independently.
            // The host checks real exit readiness, while an owning remote
            // pilot should see the same side doors as the onboard player.
            if(!flight.Crew||flight.State!=Phase.Opening&&flight.State!=Phase.Ready||
               Time.time<flight.NextDoor)return;
            flight.NextDoor=Time.time+.22f;
            if(!new PersistentID{Id=flight.UnitId}.TryGetUnit(out var unit)||
                !(unit is Aircraft a)||!a||a.IsServer||a.NetId!=flight.Net||
                !GameManager.IsLocalAircraft(a))return;
            bool jump=flight.Kind==Task.Halo||flight.Kind==Task.Haho||flight.Kind==Task.Straight;
            var mode=jump?DoorOperation.Air:flight.Kind==Task.Rope&&!a.IsLanded()?DoorOperation.Rope:DoorOperation.Ground;
            foreach(int portal in DoorRouting.Options(a,mode))DoorRouting.Open(a,portal);
        }

        // Medical offers are owned by the evacuation system. Reuse its
        // replicated site and aircraft without inventing a second request or
        // leaking a passenger response button into the pilot's prompt.
        static Card medical;
        static float medicalAt;
        static Squad observer;
        static Card MedicalFlight(Squad s)
        {
            if(!s||!s.Vehicle||s.Mode!=SquadMode.Ground||VcsVehicle.Active||card!=null)
            {medical=null;observer=null;return null;}
            if(observer==s&&Time.unscaledTime<medicalAt)return medical;
            medicalAt=Time.unscaledTime+.2f;observer=s;
            if(!VcsMedicalEvac.Mark(s,out var mark))
            {medical=null;return null;}
            uint id;
            if(s.Server)VcsMedicalEvac.Status(s,out _,out id);
            else id=VcsSquadTactics.Find(s)?.AircraftId??0u;
            var plane=new PersistentID{Id=id}.TryGetUnit(out var unit)&&unit&&!unit.disabled&&
                unit.NetworkHQ==s.Vehicle.NetworkHQ?unit as Aircraft:null;
            if(medical==null||medical.Team!=s.Vehicle.persistentID.Id||medical.UnitId!=id||
               plane&&medical.Net!=plane.NetId)
            {
                medical=new Card{Kind=Task.Medical,UnitId=id,Net=plane?plane.NetId:0,
                    Team=s.Vehicle.persistentID.Id,Name=plane&&plane.definition?plane.definition.unitName:"MEDICAL FLIGHT"};
            }
            medical.Point=mark;
            medical.Status=VcsMedicalEvac.Approach(s);
            medical.State=medical.Status=="PILOT REQUEST"?Phase.Offered:medical.Status=="STARTING"?Phase.Starting:Phase.Inbound;
            return medical;
        }

        static void InterfaceStep()
        {
            if(supplyQuery!=0&&Time.unscaledTime>supplyWait)SupplyFailure("No reply. Refresh to try again.");
            if(pending!=0&&Time.unscaledTime>expiration)
            {
                if(operation==Op.Claim)VcsManifest.Handoff(pending,0,0);
                if(operation==Op.SupplyList||operation==Op.SupplyLoad)SupplyFailure("No reply. Refresh to try again.");
                pending=query=0;
                info="No host confirmation   /   Refresh before trying again";
                if(!Menu)Feedback(info);
            }
            for(int i=inbox.Count-1;i>=0;i--)
            {
                var flight=inbox[i];
                if(Time.unscaledTime>=flight.Until)RemoveCard(i);
                else if(flight.Crew)PilotDoors(flight);
            }
            if(card!=null&&!card.Crew&&card.Kind==Task.Handoff&&pending==0&&Time.unscaledTime>=actionAt)
            {
                if(!VcsManifest.WaitingFor(card.Original)||VcsDeath.Blocked)Order(Op.Cancel,card.Id);
                else if(card.State==Phase.Accepted)Order(Op.Join,card.Id);
            }
            if(Menu&&(VcsView.Blocked||VcsDeath.Blocked||VcsDeployment.Open||VcsVehicle.Active||!customer||
               customer!=VcsLink.Local||actor!=VcsLink.Assignment(customer)||customer.Mode!=SquadMode.Ground&&
               customer.Mode!=SquadMode.Carried||(page==Page.Crew||page==Page.InsertionPlan)&&customer.Mode!=SquadMode.Carried||
               page==Page.Medical&&MedicalFlight(customer)==null||
                (page==Page.Home||page==Page.Purchase||page==Page.Review)&&customer.Mode!=SquadMode.Ground))Close();
        }
        internal static string CommandLabel(Squad s)=>CurrentRide(s)?"MY RIDE":MedicalFlight(s)!=null?"TRACK RIDE":"TRANSPORT";
        static bool CurrentRide(Squad s)=>s&&s.Vehicle&&card!=null&&!card.Crew&&card.Team==s.Vehicle.persistentID.Id;
        internal static void Open()=>RequestMenu(VcsLink.Local);
        internal static void RequestMenu(Squad s)
        {
            if(!s||s!=VcsLink.Local||VcsDeath.Blocked||VcsVehicle.Active||VcsView.Blocked||Menu||pending!=0||
               VcsLink.Pending||VcsManifest.Pending||VcsScout.Open||VcsMotorcycle.Active)return;
            bool ride=CurrentRide(s),evac=MedicalFlight(s)!=null;
            bool passenger=s.Mode==SquadMode.Carried&&VcsJourney.Aboard;
            if(!ride&&!passenger&&s.Mode!=SquadMode.Ground)
            {Feedback("Wait for the squad to finish boarding or deploying");return;}
            customer=s;actor=VcsLink.Assignment(s);
            Menu=true;page=ride?Page.Ride:evac?Page.Medical:passenger?Page.Crew:Page.Home;line=0;item=-1;quote=0;
            choices.Clear();info=null;budget=0;
            CursorManager.SetFlag(Flag,true);
            if(!VcsSoundPack.Play("ScreenOpen"))VcsAudio.Cue(2);
            if(!ride&&!passenger&&!evac)Order(Op.Query);
            else if(passenger&&page==Page.Crew&&VcsJourney.Direct)line=VcsJourney.Ready?1:2;
        }
        static void Close()
        {
            if(Menu){CursorManager.SetFlag(Flag,false);VcsSoundPack.Play("ScreenClose");}
            Menu=false;customer=null;actor=query=quote=0;
            choices.Clear();
        }
        static void ResetInterface()
        {
            Close();inbox.Clear();pending=0;info=notice=null;
            expiration=closeNotice=actionAt=medicalAt=0;card=medical=null;observer=null;declinedFrame=-1;
        }

        // Indices in the host's immutable quote. Clicking the row always books
        // the pilot shown there, even when two aircraft have identical names.
        static readonly List<int> flightChoices=new();
        static int selectedFlight;
        static bool CanPickPilot=>quote!=0&&flightChoices.Count>1;
        static int DisplayedFlight=>quote!=0&&selectedFlight<flightChoices.Count?flightChoices[selectedFlight]:-1;
        static void PickPilot(int delta)
        {
            if(!CanPickPilot)return;
            selectedFlight=(selectedFlight+flightChoices.Count+delta)%flightChoices.Count;
            line=1;info=null;
        }
        static int FindNearest(bool flight)
        {
            for(int i=0;i<choices.Count;i++)if(!choices[i].Buy&&choices[i].Air==flight)return i;
            return -1;
        }
        static int FirstPackage(bool flight)
        {
            for(int i=0;i<choices.Count;i++)if(choices[i].Buy&&choices[i].Air==flight)return i;
            return -1;
        }
        static bool Models(int delta,bool fit)
        {
            if(item<0||item>=choices.Count)return false;
            int n=choices.Count;
            for(int k=1;k<n;k++)
            {
                int next=(item+delta*k+n)%n;
                var row=choices[next];
                if(row.Air!=air||!row.Buy||(row.Family==choices[item].Family)!=fit)continue;
                item=next;
                return true;
            }
            return false;
        }
        static void Mode(bool flight)
        {
            int i=FirstPackage(flight);
            if(i<0){info="No eligible "+(flight?"air":"ground")+" transport at a friendly base";return;}
            item=i;air=flight;info=null;
        }
        static void Cycle(int row,int delta)
        {
            if(row==0)Mode(!air);
            else if(!Models(delta,row==2))info=row==2?"This vehicle has one available loadout":"No other vehicle available";
            else info=null;
        }
        static void Move(int delta)
        {
            int count=page==Page.Home?VisibleChoices:3;
            line=(line+delta+count)%count;
            if(page==Page.InsertionPlan)
            {
                for(int i=0;i<2&&!PlanOption(line);i++)line=(line+delta+3)%3;
                return;
            }
            if(page==Page.Crew)
            {
                for(int i=0;i<2&&!CabinAction(line);i++)line=(line+delta+3)%3;
                return;
            }
            if(page!=Page.Home)return;
            for(int i=1;i<count&&line!=3&&!(line==2?FirstPackage(false)>=0||FirstPackage(true)>=0:FindNearest(line==1)>=0);i++)
                line=(line+delta+count)%count;
        }
        static void Back()
        {
            info=null;
            if(page==Page.InsertionPlan){page=Page.Crew;line=0;}
            else if(page==Page.Purchase){page=Page.Home;line=2;}
            else if(page==Page.Review)page=Page.Purchase;
            else if(page==Page.Cancel)page=Page.Ride;
            else Close();
        }
        static byte PlanMode(int i)=>i==0?VcsJourney.Guided:i==1?VcsJourney.Halo:VcsJourney.Straight;
        static bool PlanOption(int i)=>DynamicMap.i&&VcsJourney.InsertionBlock(PlanMode(i))==null;
        static void SetPlan()
        {
            if(!customer||customer!=VcsLink.Local||!VcsJourney.Aboard||!PlanOption(line))
            {info="Check the aircraft, passenger kit and pending exit";return;}
            byte mode=PlanMode(line);
            Close();VcsJourney.OpenDropMap(mode);
        }
        static bool CabinAction(int i)
        {
            if(!VcsJourney.Aboard)return false;
            if(i==0)return !VcsJourney.Direct&&DynamicMap.i;
            if(i==2)return VcsJourney.Direct||VcsJourney.RopeOption;
            return VcsJourney.Direct?VcsJourney.Ready:!VcsJourney.OtherPilot||
                VcsJourney.AircraftSeat||VcsJourney.AtRest;
        }
        static void CabinCommand(int i)
        {
            if(!customer||customer!=VcsLink.Local||!CabinAction(i))
            {info="Wait for a safe stop or an available exit";return;}
            Close();
            if(i==0)
            {
                VcsJourney.OpenDropMap(0);
            }
            else if(i==2)VcsJourney.Door(rope:!VcsJourney.Direct,cancel:VcsJourney.Direct);
            else if(VcsJourney.OtherPilot&&!VcsJourney.AircraftSeat)VcsOrders.Use(VcsLink.Local);
            else VcsJourney.Door();
        }
        static void Choose()
        {
            if(pending!=0||Time.unscaledTime<actionAt)return;
            if(page==Page.InsertionPlan){SetPlan();return;}
            if(page==Page.Crew){CabinCommand(line);return;}
            if(page==Page.Medical)
            {
                Close();
                if(DynamicMap.i)DynamicMap.i.Maximize();
                return;
            }
            if(page==Page.Ride)
            {
                if(card==null||card.State==Phase.Boarding){Close();return;}
                page=Page.Cancel;actionAt=Time.unscaledTime+.25f;return;
            }
            if(page==Page.Cancel)
            {
                if(card!=null)Order(card.Refundable?Op.Refund:PurchasedRide(card)?Op.SendHome:Op.Cancel,card.Id);
                return;
            }
            if(page==Page.Home)
            {
                if(line==3)
                {
                    if(ReturnCount==0){line=0;info="No active purchases";return;}
                    Close();OpenReturns();return;
                }
                if(line<2)
                {
                    int chosen=line==1?DisplayedFlight:FindNearest(false);
                    if(chosen>=0)Order(Op.Request,index:chosen);
                    else info="No available "+(line==1?"air":"ground")+" transport";
                }
                else
                {
                    if(FirstPackage(false)<0&&FirstPackage(true)<0)
                    {info="No eligible transport at a friendly base";return;}
                    Mode(FirstPackage(false)<0);page=Page.Purchase;line=1;
                }
                return;
            }
            if(item<0||item>=choices.Count)return;
            if(budget<choices[item].Cost){info="Insufficient personal funds";return;}
            if(page==Page.Purchase){page=Page.Review;actionAt=Time.unscaledTime+.35f;}
            else if(page==Page.Review)Order(Op.Purchase,index:item);
        }

        internal static bool Commands()
        {
            bool drop=!Menu&&!DynamicMap.mapMaximized&&Input.GetKeyDown(KeyCode.P)&&VcsJourney.JumpOption;
            bool key=drop||Input.GetKeyDown(KeyCode.U);
            if(!Menu&&!key&&(card==null||!card.Crew))return false;
            if(VcsDeath.Blocked||VcsDeployment.Open||VcsView.InMenu||!Application.isFocused||Time.timeScale<=0f)
            {if(Menu)Close();return false;}
            if(!Menu)
            {
                if(card!=null&&card.Crew&&(Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt)))
                {
                    if(inbox.Count>1&&(Input.GetKeyDown(KeyCode.RightArrow)||Input.GetKeyDown(KeyCode.LeftArrow)))
                    {
                        return CycleCrew(Input.GetKeyDown(KeyCode.RightArrow)?1:-1);
                    }
                    bool yes=Input.GetKeyDown(KeyCode.Y)||Input.GetKeyDown(KeyCode.Z),no=Input.GetKeyDown(KeyCode.N);
                    if(yes&&card.Answer||no&&CanDecline(card))
                    {
                        if(no)declinedFrame=Time.frameCount;
                        PilotReply(yes&&!no);return true;
                    }
                }
                if(!key||!VcsLink.Local||VcsVehicle.Active||Vcs.Roster||VcsFirePanel.Open||DynamicMap.mapMaximized||
                   VcsCannonLoad.Active||VcsHowitzer.Active||VcsDirectLoad.Active||VcsTactical.Blocked||VcsTactical.Open||
                   VcsScout.Open||VcsMotorcycle.Active||VcsPad.Wheel||VcsTube.Locked)return false;
                Open();
                if(drop&&Menu&&page==Page.Crew)
                {page=Page.InsertionPlan;line=VcsJourney.GuidedOption?0:2;info=null;}
                return true;
            }
            if(key||DynamicMap.mapMaximized||Input.GetKeyDown(KeyCode.Escape)){Close();return true;}
            if(Input.GetMouseButtonDown(1)||Input.GetKeyDown(KeyCode.Backspace)||VcsPad.Back){Back();return true;}
            if(Input.GetMouseButtonDown(0)){Pointer();return true;}
            if(pending!=0)return true;
            if(Input.GetKeyDown(KeyCode.R)&&page==Page.Home&&Time.unscaledTime>=actionAt)
            {quote=0;choices.Clear();info=null;Order(Op.Query);return true;}
            if(page==Page.Home||page==Page.Purchase||page==Page.Crew||page==Page.InsertionPlan)
            {
                if(Input.GetKeyDown(KeyCode.UpArrow)||VcsPad.Up||Input.mouseScrollDelta.y>0)Move(-1);
                else if(Input.GetKeyDown(KeyCode.DownArrow)||VcsPad.Down||Input.mouseScrollDelta.y<0)Move(1);
            }
            if(page==Page.Home&&line==1&&CanPickPilot)
            {
                if(Input.GetKeyDown(KeyCode.LeftArrow)||VcsPad.Left)PickPilot(-1);
                else if(Input.GetKeyDown(KeyCode.RightArrow)||VcsPad.Right)PickPilot(1);
            }
            if(page==Page.Purchase)
            {
                if(Input.GetKeyDown(KeyCode.LeftArrow)||VcsPad.Left)Cycle(line,-1);
                else if(Input.GetKeyDown(KeyCode.RightArrow)||VcsPad.Right)Cycle(line,1);
            }
            if(Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter)||VcsPad.Confirm)Choose();
            return true;
        }

        [HarmonyPatch(typeof(NightVision),"BlockToggle")]
        static class ReplyKey
        {
            // NightVision.Update can precede or follow the mod this frame.
            // Suppress only the prompt's Alt+N, leaving normal goggles alone.
            static void Postfix(ref bool __result)
            {
                if(!__result&&(declinedFrame==Time.frameCount||card!=null&&card.Crew&&CanDecline(card)&&
                   !VcsDeath.Blocked&&!VcsView.InMenu&&Input.GetKeyDown(KeyCode.N)&&
                   (Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt))))__result=true;
            }
        }
        internal static bool PilotOffer=>card!=null&&card.Answer;
        internal static GlobalPosition PilotMarker=>card!=null&&card.Crew?card.Point:default;
        internal static string PilotStatus=>card!=null&&card.Crew?card.Status:null;
        internal static void PilotReply(bool yes)
        {
            if(card==null||!card.Crew||VcsDeath.Blocked||Time.unscaledTime<actionAt)return;
            if(yes?card.Answer:CanDecline(card))Order(yes?Op.Accept:Op.Decline,card.Id);
        }

        static bool CanDecline(Card c)=>c.Answer||c.Kind!=Task.Medical&&c.State!=Phase.Boarding&&
            !(c.Kind==Task.Handoff&&c.State==Phase.Accepted);
    }
}
