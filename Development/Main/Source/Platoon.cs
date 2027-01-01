using System;
using System.Collections.Generic;
using System.IO;
using Mirage;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        internal static uint PlatoonKey=>Active&&!Door&&mine.Ground?mine.Token:0;
        internal static bool LeadPermit(Player p,INetworkPlayer peer,GroundVehicle v,uint key)
        {
            var l=Owned(peer);
            if(l==null||key==0||l.Token!=key||l.Player!=p||!v||l.Ground!=v||!Usable(l))return false;
            return l.Role==VehicleSeat.Commander||!Occupied(v,VehicleSeat.Commander,l)&&
                (l.Role==VehicleSeat.Driver||l.Role==VehicleSeat.Gunner&&!Occupied(v,VehicleSeat.Driver,l));
        }
        internal static bool OwnsPurchase(GroundVehicle v,Player player)=>
            v&&player&&owners.TryGetValue(v,out var owner)&&owner==player&&v.HQ.Value==player.HQ;
        internal static bool EscortFree(GroundVehicle v)
        {
            foreach(var l in active)if(l.Ground==v)return false;
            return true;
        }
    }

    internal static partial class VcsDeployment
    {
        internal const byte PlatoonAction=156,PlatoonReport=157;
        enum PlatoonOp:byte {Halt,Form,Attach,Detach,Rally}
        const byte PurchaseFlag=128;
        enum Shape:byte {Wedge,Column,Line,Left,Right}
        static readonly string[] shapeNames={"WEDGE","COLUMN","LINE","LEFT ECHELON","RIGHT ECHELON"};
        static readonly int[] gaps={24,42,70};
        static Shape shape;
        static byte interval;
        internal static string ShapeName=>shapeNames[(int)shape];
        internal static int Spacing=>gaps[interval];
        internal static int TeamCount=>group.Count;
        internal static string TeamName(int i)=>i<0?"WING "+(-i):i<labels.Length?labels[i]:"";
        internal static Unit GroupUnit(int i,Player p)=>MapUnit(ResolveAt(i,p));

        // Preserve the usual row order, but always show every host-confirmed
        // driver. A late reply or a dismount can leave a driver without a
        // local row. Use a negative wing number for that display-only entry.
        internal static int PlatoonRows(Player p,int[] rows)
        {
            int n=group.Count;ulong listed=0,reserved=0;
            for(int i=0;i<n;i++)
            {
                rows[i]=i;
                int wing=WingIndex(group[i]);
                if(wing==0)wing=WingNumber(GroupUnit(i,p));
                if(wing==0||(listed&(1UL<<wing))!=0)continue;
                listed|=1UL<<wing;reserved|=1UL<<i;
            }
            for(int wing=1;wing<=WingCount;wing++)
            {
                if((listed&(1UL<<wing))!=0)continue;
                int row=n<rows.Length?n++:rows.Length-1;
                while(row>=0&&(reserved&(1UL<<row))!=0)row--;
                if(row<0)break;
                rows[row]=-wing;reserved|=1UL<<row;
            }
            return n;
        }
        internal static Unit PlatoonUnit(int row,Player p)=>row>=0?GroupUnit(row,p):
            -row<=WingCount?ResolveId(trackedIds[-row-1],p):null;

        internal static Vector3 StationOffset(int index,Vector3 forward)=>Pattern(index,forward,shape,interval);
        static Vector3 Pattern(int index,Vector3 forward,Shape form,byte gap)
        {
            if(index<=0)return Vector3.zero;
            int side=index%2==1?-1:1;
            var right=Vector3.Cross(Vector3.up,forward);
            float space=gaps[gap];
            float wide=space-1;
            int row=(index+1)/2;
            switch(form)
            {
                case Shape.Column:return -forward*(space*index);
                case Shape.Line:return right*(side*space*row);
                case Shape.Left:return (-right*wide-forward*space)*index;
                case Shape.Right:return (right*wide-forward*space)*index;
                default:return (right*(side*wide)-forward*space)*row;
            }
        }

        // Soft assignment only. A wing is still a native AI vehicle with its
        // regular command, replication, collision handling and weapon logic.
        sealed class Wing
        {
            internal GroundVehicle Vehicle;
            // The geometric station and the driver's accepted terrain point
            // can differ. Leader motion is measured against the former.
            internal GlobalPosition LastStation,LastPoint,LastPosition;
            internal float Next,LastMotion,NextRecovery,TurnAt,LastOrderTime;
            internal int Turns;
            internal bool Issued,InitialHold;
            internal float ReadyUntil;
            internal byte State;
        }
        sealed class Section
        {
            internal readonly List<Wing> Wings=new(Limit);
            internal Player Player;
            internal INetworkPlayer Peer;
            internal GroundVehicle Lead;
            internal uint Token;
            internal Shape Layout;
            internal byte Gap;
            internal float Heartbeat;
            internal bool Staged;
            internal Wing Promoted;
        }
        static readonly List<Section> sections=new();
        static Section EscortSection(GroundVehicle v)
        {
            if(v)foreach(var s in sections)foreach(var w in s.Wings)if(w.Vehicle==v)return s;
            return null;
        }
        internal static bool Escorting(GroundVehicle v)=>EscortSection(v)!=null;
        // Until the buyer enters a station the server owns the initial link.
        // Its authority is limited to this purchase and this connection. The
        // first eligible seat grant replaces it with the normal crew lease.
        static bool PurchaseLive(Section s)=>
            s.Player&&s.Player.HQ&&s.Lead&&!s.Lead.disabled&&s.Lead.IsServer&&!s.Lead.IsSlung()&&
            VcsVehicle.OwnsPurchase(s.Lead,s.Player)&&VcsVehicle.EscortFree(s.Lead)&&
            !VcsTransport.Assigned(s.Lead)&&(s.Peer==null||
                SquadNet.peers.Contains(s.Peer)&&SquadNet.ResolvePlayer(s.Peer)==s.Player);

        static void StartAirbasePlatoon(Player p,INetworkPlayer peer,uint request,List<GroundVehicle> hulls,
            Shape initial=Shape.Wedge,byte initialGap=0)
        {
            for(int i=sections.Count-1;i>=0;i--)
            {
                var prior=sections[i];
                if(prior.Player!=p)continue;
                // An AI reinforcement purchase cannot replace a live crew order.
                if(!prior.Staged&&VcsVehicle.LeadPermit(p,prior.Peer,prior.Lead,prior.Token))return;
                StandDown(prior);
            }
            if(hulls.Count<2||request==0)return;
            var section=new Section{Player=p,Peer=peer,Lead=hulls[0],Staged=true,Token=request,Layout=initial,Gap=initialGap};
            if(!PurchaseLive(section))return;
            for(int i=1;i<hulls.Count;i++)
            {
                var v=hulls[i];
                if(!VcsVehicle.OwnsPurchase(v,p)||v==section.Lead||v.disabled)continue;
                // A native vehicle and its pathfinder, observer list and map
                // icon need not become ready in the same frame.
                var wing=new Wing{Vehicle=v,InitialHold=v.GetHoldOrderedByPlayer(),
                    LastPosition=v.transform.position.ToGlobalPosition(),LastMotion=Time.time,
                    ReadyUntil=Time.unscaledTime+10f};
                if(v.UnitCommand)RememberCommand(wing);
                section.Wings.Add(wing);
            }
            if(section.Wings.Count==0)return;
            sections.Add(section);
            SendSection(section);
            nextSection=0;
        }

        static void Promote(Section s,GroundVehicle lead,uint to)
        {
            int index=s.Wings.FindIndex(w=>w.Vehicle==lead);
            if(index<0)return;
            var wing=s.Wings[index];
            var prior=s.Lead;
            s.Wings.RemoveAt(index);
            // Do not steal a replacement route, a parked vehicle or another
            // crew. Only a previous follower's own last order can be reused.
            if(MayJoin(prior,lead,s.Player,s.Peer)&&!prior.GetHoldOrderedByPlayer()&&
                (!prior.UnitCommand.GetCommandCached().player||
                    s.Promoted!=null&&s.Promoted.Issued&&OurCommand(s.Promoted,s.Player)))
                s.Wings.Insert(index,JoinWing(prior));
            s.Promoted=wing;s.Staged=false;s.Lead=lead;s.Token=to;
            foreach(var w in s.Wings)w.Next=0;
            if(s.Wings.Count==0)StandDown(s);else SendSection(s);
        }

        // A direct handoff may change the lead. A release followed by a new
        // acquisition must never re-enlist a crew that already stood down.
        internal static void ChangeSeat(Player p,INetworkPlayer peer,GroundVehicle lead,uint from,uint to,
            GroundVehicle previous=null)
        {
            if(from==0||previous&&previous!=lead)
            {
                var old=EscortSection(lead);
                if(old!=null&&!VcsVehicle.EscortFree(lead))
                {
                    if(old.Player==p&&old.Peer==peer&&(old.Staged||old.Token==from&&old.Lead==previous)&&
                        VcsVehicle.LeadPermit(p,peer,lead,to)){Promote(old,lead,to);return;}
                    ReplaceOrder(old.Player,lead);
                }
            }
            for(int i=sections.Count-1;i>=0;i--)
            {
                var s=sections[i];
                if(s.Player!=p||s.Peer!=peer||s.Lead!=lead)continue;
                if(!s.Staged&&(from==0||s.Token!=from||previous&&previous!=lead))continue;
                if(!VcsVehicle.LeadPermit(p,peer,lead,to)){StandDown(s);return;}
                s.Staged=false;s.Token=to;
                if(s.Wings.Count==0)StandDown(s);else SendSection(s);
                return;
            }
        }
        static void RememberCommand(Wing w)
        {
            var order=w.Vehicle.UnitCommand.GetCommandCached();
            w.LastPoint=order.position;w.LastOrderTime=order.time;
        }
        static Wing JoinWing(GroundVehicle v)
        {
            var w=new Wing{Vehicle=v,InitialHold=v.GetHoldOrderedByPlayer(),
                LastPosition=v.transform.position.ToGlobalPosition(),LastMotion=Time.time};
            RememberCommand(w);
            return w;
        }
        static bool OurCommand(Wing w,Player p)
        {
            var last=w.Vehicle.UnitCommand.GetCommandCached();
            // Even a wing still waiting for a viable approach must respect a
            // fresh manual command. The first dispatch may release a prior halt.
            return (!w.Vehicle.GetHoldOrderedByPlayer()||!w.Issued&&w.InitialHold)&&
                (!last.player||last.player==p&&last.time==w.LastOrderTime&&last.position==w.LastPoint);
        }
        static bool MayJoin(GroundVehicle v,GroundVehicle lead,Player p,INetworkPlayer peer)
        {
            return v&&v!=lead&&VcsVehicle.EscortFree(v)&&!VcsTransport.Assigned(v)&&
                VcsVehicle.CanDirectGroup(v,p,peer)&&!v.TryGetComponent<Squad>(out _);
        }
        static void SendSection(Section s,bool retire=false)
        {
            if(s.Peer!=null&&!SquadNet.peers.Contains(s.Peer))return;
            using var stream=new MemoryStream(28);
            using var writer=new BinaryWriter(stream);
            writer.Write(s.Token);writer.Write((byte)s.Layout);writer.Write(s.Gap);
            foreach(var w in s.Wings){writer.Write(w.Vehicle?w.Vehicle.persistentID.Id:0u);writer.Write(w.State);}
            // The four-byte trailer is unique to purchase-bound sections.
            // A station report keeps the original six-byte header and stride.
            if(s.Staged)writer.Write(!retire&&s.Lead?s.Lead.persistentID.Id:0u);
            if(s.Peer==null)SectionUpdate(stream.ToArray());
            else SquadNet.SendAuthenticated(s.Peer,PlatoonReport,stream.ToArray());
            s.Heartbeat=Time.time+3;
        }
        static bool HaltWing(Section s,Wing w)
        {
            var v=w.Vehicle;
            if(!MayJoin(v,s.Lead,s.Player,s.Peer)||!OurCommand(w,s.Player))return false;
            if(w.Issued)v.SetHoldPosition(true,true);
            return v.GetHoldOrderedByPlayer();
        }
        static void StandDown(Section s)
        {
            s.Wings.Clear();
            sections.Remove(s);
            SendSection(s,true);
        }
        static void ReplaceOrder(Player p,GroundVehicle v)
        {
            for(int i=sections.Count-1;i>=0;i--)
            {
                var s=sections[i];
                if(s.Player!=p)continue;
                for(int j=0;j<s.Wings.Count;j++)
                {
                    if(s.Wings[j].Vehicle!=v)continue;
                    s.Wings.RemoveAt(j);
                    if(s.Wings.Count==0&&!s.Staged)sections.RemoveAt(i);
                    SendSection(s);
                    return;
                }
            }
        }
        static void CheckProgress(Wing w,Player p)
        {
            var v=w.Vehicle;
            var at=v.transform.position;
            if(w.State==2||ParaFlight.Horizontal(at-w.LastPosition.ToLocalPosition()).sqrMagnitude>4f)
            {
                w.LastPosition=at.ToGlobalPosition();w.LastMotion=Time.time;
                return;
            }
            if(w.State!=1||Time.time-w.LastMotion<1.5f)return;
            if(Time.time-w.LastMotion>8f)w.State=3;
            if(Time.time<w.NextRecovery||v.rb.linearVelocity.sqrMagnitude>1f)return;
            // A valid destination can lack a first steering point. Use the
            // same checked local approach as a dispatched AI driver, and
            // never touch a new manual route or a held vehicle.
            w.NextRecovery=Time.time+1.6f;
            if(v.UnitCommand.GetCommandCached().player==p&&v.GetDestination()==w.LastPoint)
                VcsTransport.RecoverRoute(v,w.LastPoint,ref w.TurnAt,ref w.Turns,w.LastMotion);
        }
        static void TickSection(Section s)
        {
            if(s.Staged?!PurchaseLive(s):!VcsVehicle.LeadPermit(s.Player,s.Peer,s.Lead,s.Token))
            {StandDown(s);return;}
            // Retain the purchase authority after a deliberate stop, never
            // the followers. Form up can then be requested explicitly.
            if(s.Staged&&s.Wings.Count==0)return;
            Vector3 axis=s.Lead.transform.forward;
            axis.y=0;axis=axis.sqrMagnitude>.01f?axis.normalized:Vector3.forward;
            var center=s.Lead.transform.position.ToGlobalPosition();
            bool report=Time.time>=s.Heartbeat;
            for(int i=0;i<s.Wings.Count;i++)
            {
                var w=s.Wings[i];
                if(Time.time<w.Next)continue;
                var v=w.Vehicle;
                if(w.ReadyUntil>0)
                {
                    if(!VcsVehicle.OwnsPurchase(v,s.Player)||v.disabled||!VcsVehicle.EscortFree(v)||
                        VcsTransport.Assigned(v)||v.GetHoldOrderedByPlayer()&&!w.InitialHold||
                        v.UnitCommand&&!OurCommand(w,s.Player))
                    {s.Wings.RemoveAt(i--);report=true;continue;}
                    if(Time.unscaledTime<w.ReadyUntil&&(!v.isActiveAndEnabled||!v.rb||!v.UnitCommand||
                        F.Get<PathfindingAgent>(v,"pathfinder")==null||s.Peer!=null&&!SquadNet.VisibleTo(s.Peer,v)))
                    {w.Next=Time.time+.2f;continue;}
                    w.ReadyUntil=0;w.LastMotion=Time.time;
                    if(v.UnitCommand)RememberCommand(w);
                }
                // The next human order, takeover, transport request or
                // reassignment wins. Do not recall a vehicle afterwards.
                if(!MayJoin(v,s.Lead,s.Player,s.Peer)||!OurCommand(w,s.Player))
                {s.Wings.RemoveAt(i--);report=true;continue;}
                byte status=w.State;
                w.Next=Time.time+.72f+.06f*i;
                var desired=center+Pattern(i+1,axis,s.Layout,s.Gap);
                var pos=v.transform.position;
                var change=ParaFlight.Horizontal(desired.ToLocalPosition()-w.LastStation.ToLocalPosition());
                float tolerance=Mathf.Max(7,gaps[s.Gap]*.22f);
                bool OnStation()=>ParaFlight.Horizontal(w.LastPoint.ToLocalPosition()-pos).sqrMagnitude<=tolerance*tolerance;
                if(w.Issued&&change.sqrMagnitude<100&&OnStation())w.State=2;
                else if(w.Issued&&change.sqrMagnitude<100&&v.UnitCommand.GetCommandCached().player==s.Player)w.State=1;
                else if(GroupPoint(v,center,axis,0,i+1,out var point,s.Layout,s.Gap)&&
                        DriveTo(v,point,s.Player))
                {
                    if(!w.Issued)w.LastMotion=Time.time;
                    w.Issued=true;w.LastStation=desired;RememberCommand(w);
                    w.State=OnStation()?(byte)2:(byte)1;
                }
                else{w.State=3;w.Next+=1.3f;}
                CheckProgress(w,s.Player);
                report|=w.State!=status;
            }
            if(s.Wings.Count==0&&!s.Staged)sections.Remove(s);
            if(report)SendSection(s);
        }
        static float nextSection;
        static void PlatoonTick()
        {
            if(!MissionManager.IsRunning)return;
            FireOrderTick();
            CabinTick();
            PatrolTick();
            if(trackedToken!=0&&!StagedLead&&(trackedToken!=LocalKey||trackedFoot!=FootMode)){trackedToken=0;trackedCount=0;}
            if(platoonOrder!=null&&(!PlatoonPending||Time.unscaledTime>platoonOrder.Deadline))
            {
                if(PlatoonPending)Vcs.Notify("Platoon order unconfirmed");
                VcsOrders.Forget(platoonOrder.Request);platoonOrder=null;
            }
            if(sections.Count==0||Time.time<nextSection)return;
            nextSection=Time.time+.22f;
            for(int i=sections.Count-1;i>=0;i--)TickSection(sections[i]);
        }
        static void PlatoonClear()
        {
            trackedCount=0;trackedToken=deploymentKey=deploymentLead=0;sections.Clear();nextSection=0;
            ClearFireOrders();
            sticks.Clear();onboard=null;onboardKey=0;nextStick=0;
            patrols.Clear();nextPatrol=0;trackedFoot=false;joiningInfantry=0;platoonOrder=null;
            shape=Shape.Wedge;interval=0;
        }

        // The local list is presentation only. The server independently checks
        // leader, network identity, permissions and reservations on every order.
        static uint trackedToken,deploymentKey,deploymentLead;
        static bool StagedLead=>deploymentLead!=0&&deploymentKey!=0&&trackedToken==deploymentKey;
        static uint CommandKey=>StagedLead?deploymentKey:LocalKey;
        internal static GroundVehicle PlatoonLead
        {
            get
            {
                if(FootMode)return VcsLink.Local.Vehicle;
                if(!StagedLead)return VcsVehicle.Active?VcsVehicle.Local as GroundVehicle:null;
                return GameManager.GetLocalPlayer<Player>(out var p)?ResolveId(deploymentLead,p) as GroundVehicle:null;
            }
        }
        static void BeginRoster(uint request)
        {
            if(StagedLead){trackedToken=0;trackedCount=0;}
            deploymentKey=request;deploymentLead=0;
        }
        static int trackedCount;
        static readonly uint[] trackedIds=new uint[WingLimit];
        static readonly byte[] trackedState=new byte[WingLimit];
        internal static bool Linked=>trackedToken!=0&&trackedToken==CommandKey&&trackedCount>0&&trackedFoot==FootMode;
        internal static int WingCount=>Linked?trackedCount:0;
        internal static int WingNumber(Unit v)=>v?WingIndex(v.persistentID.Id):0;
        static int WingIndex(uint id)
        {
            if(Linked&&id!=0)for(int i=0;i<trackedCount;i++)if(id==trackedIds[i])return i+1;
            return 0;
        }

        // A reliable section report carries the seat token and live wings.
        // The separate order receipt carries the request ID and can reject a
        // rapid command before the platoon handler even sees it.
        sealed class PlatoonOrder
        {
            internal uint Request,Token,Entry,Wing;
            internal PlatoonOp Op;
            internal float Deadline;
            internal bool Accepted,Reported,Staged,Foot;
        }
        static PlatoonOrder platoonOrder;
        internal static bool PlatoonPending=>platoonOrder!=null&&platoonOrder.Token==CommandKey&&platoonOrder.Staged==StagedLead&&platoonOrder.Foot==FootMode;
        static bool AwaitingPlatoon()
        {
            if(!PlatoonPending)return false;
            Vcs.Notify("Waiting for platoon confirmation");return true;
        }
        internal static void PlatoonReceipt(Result result)
        {
            if(platoonOrder==null||platoonOrder.Request!=result.Id)return;
            if(!PlatoonPending){VcsOrders.Forget(result.Id);platoonOrder=null;return;}
            if(result.Accepted<=0){platoonOrder=null;return;}
            platoonOrder.Accepted=true;
            SettlePlatoon();
        }
        static void SettlePlatoon()
        {
            var order=platoonOrder;
            if(!PlatoonPending||!order.Accepted||!order.Reported)return;
            if(order.Op==PlatoonOp.Attach||order.Op==PlatoonOp.Detach)
            {
                if((WingIndex(order.Wing)>0)!=(order.Op==PlatoonOp.Attach))return;
                if(order.Op==PlatoonOp.Detach)
                {
                    if(group.Remove(order.Entry))focus=-1;
                }
                else if(GameManager.GetLocalPlayer<Player>(out var p)&&p&&p.HQ)
                {
                    // A passenger may dismount in transit. In that case the
                    // driver the host actually linked still needs a roster row.
                    uint entry=order.Wing;
                    if(MapUnit(ResolveId(order.Entry,p)) is GroundVehicle hull&&hull&&
                        hull.persistentID.Id==order.Wing)entry=order.Entry;
                    AddElement(entry,p,true);
                }
            }
            platoonOrder=null;
        }
        internal static string WingLabel(Unit v)
        {
            int n=WingNumber(v);
            switch(n>0?trackedState[n-1]:0)
            {
                case 1:return "MOVE";
                case 2:return "SET";
                case 3:return "PATH";
                default:return n>0?"JOIN":"";
            }
        }
        internal static void SectionUpdate(byte[] b)
        {
            if(b==null||b.Length<6)return;
            if(b[4]==CabinFlag){CabinUpdate(b);return;}
            if((b[4]&~FootFlag)>4||b[5]>2)return;
            bool staged=b.Length%5==0,foot=(b[4]&FootFlag)!=0;
            if(staged?foot:foot!=FootMode)return;
            int end=staged?b.Length-4:b.Length;
            if(end<6||end>6+5*(foot?WingLimit:Limit)||(end-6)%5!=0)return;
            uint key=BitConverter.ToUInt32(b,0);
            if(key==0||key!=(staged?deploymentKey:LocalKey))return;
            if(staged)
            {
                uint lead=BitConverter.ToUInt32(b,end);
                if(lead==0)
                {
                    if(end!=6)return;
                    trackedToken=deploymentLead=deploymentKey=0;trackedCount=0;return;
                }
                if(deploymentLead!=0&&lead!=deploymentLead)return;
                deploymentLead=lead;
            }
            else deploymentLead=deploymentKey=0;
            trackedToken=key;trackedFoot=foot;
            trackedCount=(end-6)/5;
            shape=(Shape)(b[4]&~FootFlag);interval=b[5];
            for(int i=0;i<trackedCount;i++)
            {trackedIds[i]=BitConverter.ToUInt32(b,6+i*5);trackedState[i]=b[10+i*5];}
            if(foot&&trackedCount>0&&onboardKey==key&&VcsLink.Local&&VcsLink.Local.Vehicle&&
                GameManager.GetLocalPlayer<Player>(out var player)&&player)
            {
                uint lead=VcsLink.Local.Vehicle.persistentID.Id;
                if(group.Count==0||group.Contains(lead))
                {
                    AddElement(lead,player,true);
                    for(int i=0;i<trackedCount&&group.Count<Limit;i++)AddElement(trackedIds[i],player,true);
                }
            }
            if(PlatoonPending){platoonOrder.Reported=true;SettlePlatoon();}
        }
        internal static void Respace(int direction,bool distance)
        {
            if(AwaitingPlatoon())return;
            byte nextGap=distance?(byte)((interval+direction+3)%3):interval;
            var nextShape=distance?shape:(Shape)(((int)shape+direction+5)%5);
            if(Linked){SendPlatoon(PlatoonOp.Form,layout:nextShape,gap:nextGap);return;}
            interval=nextGap;shape=nextShape;
            Vcs.Notify(ShapeName+"   /   "+Spacing+" m");
        }
        internal static void EscortRequest(bool enable)=>SendPlatoon(enable?PlatoonOp.Form:PlatoonOp.Halt);
        static bool SendPlatoon(PlatoonOp op,GroundVehicle edit=null,uint entry=0,Shape? layout=null,byte? gap=null,int subset=-1)
        {
            if(AwaitingPlatoon())return false;
            var leader=PlatoonLead;
            if(!leader||CommandKey==0||!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ)
            {Vcs.Notify(StagedLead?"Waiting for lead vehicle":"Occupy the lead vehicle first");return false;}
            using var stream=new MemoryStream(52);
            using var writer=new BinaryWriter(stream);
            uint request=MapOrderReceipt.NextId(),token=CommandKey;
            writer.Write(request);writer.Write(PlatoonAction);
            writer.Write(token);writer.Write(leader.persistentID.Id);writer.Write(leader.NetId);
            writer.Write((byte)((byte)op|(StagedLead?PurchaseFlag:FootMode?FootFlag:0)));
            writer.Write((byte)(layout??shape));writer.Write(gap??interval);
            if(op==PlatoonOp.Attach||op==PlatoonOp.Detach||op==PlatoonOp.Form&&edit)
            {
                if(!edit||edit==leader||op!=PlatoonOp.Form&&!Linked||edit.TryGetComponent<Squad>(out _)!=FootMode)return false;
                writer.Write(edit.persistentID.Id);writer.Write(edit.NetId);
            }
            else if(op==PlatoonOp.Form&&!Linked||op==PlatoonOp.Rally)
            {
                var sent=new HashSet<uint>();
                for(int i=0;i<group.Count;i++)
                {
                    if((subset&(1<<i))==0||!(GroupUnit(i,p) is GroundVehicle v)||v==leader||v.TryGetComponent<Squad>(out _)!=FootMode||
                       op==PlatoonOp.Rally&&WingNumber(v)>0||!sent.Add(v.persistentID.Id))continue;
                    writer.Write(v.persistentID.Id);writer.Write(v.NetId);
                }
                if(stream.Length==20&&op!=PlatoonOp.Rally)
                {Vcs.Notify(FootMode?"Add another squad on foot":"Add a friendly vehicle to the platoon");return false;}
            }
            // A local host delivers both responses synchronously inside Send.
            platoonOrder=new PlatoonOrder{Request=request,Token=token,Op=op,Entry=entry,
                Wing=edit?edit.persistentID.Id:0,Deadline=Time.unscaledTime+4,Staged=StagedLead,Foot=FootMode};
            VcsOrders.Send(stream.ToArray(),"Platoon   /   "+(op==PlatoonOp.Form||op==PlatoonOp.Rally?"Form up":op.ToString()));
            return true;
        }
        internal static Result ApplyPlatoon(Player p,INetworkPlayer peer,byte[] b,Result r)
        {
            r.Text="Platoon unavailable";
            if(b==null||b.Length<20||b.Length>20+8*Limit||(b.Length-20)%8!=0||b[4]!=PlatoonAction||
                b[18]>4||b[19]>2||
                !NetworkManagerNuclearOption.i.Server.Active||!p||!p.HQ||!LevelInfo.i||
                peer!=null&&(!SquadNet.peers.Contains(peer)||SquadNet.ResolvePlayer(peer)!=p))return r;
            var op=(PlatoonOp)(b[17]&~(PurchaseFlag|FootFlag));
            bool staged=(b[17]&PurchaseFlag)!=0;
            if(op>PlatoonOp.Rally||op==PlatoonOp.Halt&&b.Length!=20||
                (op==PlatoonOp.Attach||op==PlatoonOp.Detach)&&b.Length!=28)return r;
            uint key=BitConverter.ToUInt32(b,5);
            if(key==0||!new PersistentID{Id=BitConverter.ToUInt32(b,9)}.TryGetUnit(out var unit)||
                !(unit is GroundVehicle lead)||!lead||lead.NetId!=BitConverter.ToUInt32(b,13))return r;
            if((b[17]&FootFlag)!=0)return staged?r:ApplyFoot(p,peer,lead,key,op,b,r);
            Section previous=null;
            foreach(var s in sections)if(s.Player==p&&s.Peer==peer){previous=s;break;}
            if(staged)
            {
                if(previous==null||!previous.Staged||previous.Token!=key||previous.Lead!=lead||!PurchaseLive(previous)||
                    peer!=null&&!SquadNet.VisibleTo(peer,lead))
                {r.Text="Deployment changed. Check the lead vehicle";return r;}
            }
            else
            {
                if(!VcsVehicle.LeadPermit(p,peer,lead,key))
                {r.Text="Only the lead commander or senior crew member can form up";return r;}
                if(previous!=null&&(previous.Staged||previous.Token!=key||previous.Lead!=lead))
                {StandDown(previous);previous=null;}
            }
            // A reformation has no roster payload. Keep only the host's live
            // wings, including in the gap before an override reaches the UI.
            bool starting=op==PlatoonOp.Form&&b.Length>20;
            if(!starting&&previous==null)return r;
            if(starting&&previous!=null&&previous.Wings.Count!=0)
            {SendSection(previous);r.Text="Platoon already formed";return r;}
            if(op==PlatoonOp.Halt)
            {
                r.Requested=previous.Wings.Count;
                foreach(var w in previous.Wings)if(HaltWing(previous,w))r.Accepted++;
                if(previous.Staged){previous.Wings.Clear();SendSection(previous);}
                else StandDown(previous);
                r.Text="Halted   /   "+r.Accepted+" of "+r.Requested+" vehicles";return r;
            }
            if(op==PlatoonOp.Detach)
            {
                r.Requested=1;
                uint id=BitConverter.ToUInt32(b,20),net=BitConverter.ToUInt32(b,24);
                foreach(var w in previous.Wings)
                {
                    var v=w.Vehicle;
                    if(!v||v.persistentID.Id!=id||v.NetId!=net)continue;
                    HaltWing(previous,w);
                    ReplaceOrder(p,v);
                    r.Accepted=1;r.Text="Vehicle detached";return r;
                }
                SendSection(previous);return r;
            }
            var plan=previous??new Section{Player=p,Peer=peer,Lead=lead,Token=key};
            if(b.Length>20)
            {
                var seen=new HashSet<uint>();
                r.Requested=(b.Length-20)/8;
                if(op==PlatoonOp.Rally)
                {
                    r.Accepted=plan.Wings.Count;
                    r.Requested+=r.Accepted;
                }
                for(int i=20;i<b.Length&&plan.Wings.Count<Limit;i+=8)
                {
                    uint id=BitConverter.ToUInt32(b,i);
                    if(id==0||!seen.Add(id)||!new PersistentID{Id=id}.TryGetUnit(out var u)||!(u is GroundVehicle v)||
                        !v||v.NetId!=BitConverter.ToUInt32(b,i+4)||!MayJoin(v,lead,p,peer)||Escorting(v))continue;
                    plan.Wings.Add(JoinWing(v));
                    r.Accepted++;
                }
                if(r.Accepted==0)
                {
                    r.Text="No available AI drivers. Check crews, routes and pickups";
                    if(previous!=null)SendSection(previous);
                    return r;
                }
            }
            else r.Requested=plan.Wings.Count;
            if(starting&&previous==null)sections.Add(plan);
            if(op==PlatoonOp.Form||op==PlatoonOp.Rally)
            {
                plan.Layout=(Shape)b[18];plan.Gap=b[19];
                foreach(var w in plan.Wings)w.Next=0;
            }
            plan.Heartbeat=0;
            TickSection(plan);
            if(op==PlatoonOp.Attach){r.Text="Vehicle attached";return r;}
            r.Accepted=plan.Wings.Count;
            r.Text=shapeNames[(int)plan.Layout]+"   /   "+gaps[plan.Gap]+" m   /   "+r.Accepted+" of "+r.Requested+" vehicles";
            return r;
        }
    }
}
