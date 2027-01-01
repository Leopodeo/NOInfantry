using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        internal static GroundVehicle ReinforcementLead(Player p,INetworkPlayer peer,out uint key)
        {
            var station=Owned(peer);
            key=station?.Token??0;
            return station!=null&&LeadPermit(p,peer,station.Ground,key)?station.Ground:null;
        }
    }

    internal static partial class VcsDeployment
    {
        enum Delivery:byte { Land, Rope, Straight, Halo, Haho }
        enum OnArrival:byte { Reinforce, Secure, Assault, Independent }
        static readonly string[] destinations={"Land","Fast rope","Airdrop","HALO","HAHO"};
        static readonly string[] instructions={"Follow me","Secure LZ","Assault","Independent"};
        struct Directive
        {
            internal bool Set;
            internal Delivery Method;
            internal OnArrival Post;
            internal GlobalPosition Site;
            internal bool Para=>(byte)Method>=(byte)Delivery.Straight;
            internal void Write(BinaryWriter w)
            {
                w.Write((byte)Method);w.Write((byte)Post);w.Write(Site.x);w.Write(Site.z);
            }
            internal static bool Read(byte[] data,int at,out Directive plan)
            {
                plan=default;
                if(at<0||at+10!=data.Length||data[at]>4||data[at+1]>3)return false;
                var point=new GlobalPosition(BitConverter.ToSingle(data,at+2),0,BitConverter.ToSingle(data,at+6));
                if(!(Mathf.Abs(point.x)<1e7f&&Mathf.Abs(point.z)<1e7f)||!SquadCommandUI.TryMapGround(point,out var ground))return false;
                plan=new Directive{Set=true,Site=ground,Method=(Delivery)data[at],Post=(OnArrival)data[at+1]};
                return true;
            }
        }
        static Directive directive;
        static string DirectiveLabel=>instructions[(int)directive.Post];
        static void CycleDirective()
        {
            if(!directive.Set&&!compact){PickOrders();return;}
            directive.Post=(OnArrival)(((int)directive.Post+1)%instructions.Length);
            status=null;
        }

        static bool DirectiveAllowed(List<Item> items,Directive d,out string reason)
        {
            reason=null;
            bool routed=false,air=false;
            foreach(var item in items)
            {
                if(item.Position||item.Fly)continue;
                routed=true;
                if(!item.Air)continue;
                air=true;
                if(!item.Type||!item.Type.unitPrefab||!item.Type.unitPrefab.TryGetComponent<Aircraft>(out var a))
                {reason="Choose an available aircraft";return false;}
                var spec=Catalog.Specs[item.Index];
                if(d.Para)
                {
                    if(!Plugin.IndividualAirdrop.Value||SupportTeams.GroundOnly(spec)||Motorbikes.Is(spec))
                    {reason="This team cannot parachute";return false;}
                    if(d.Method!=Delivery.Straight&&!ParachutePlan.Capable(spec))
                    {reason="Use a straight drop or select a guided parachute team";return false;}
                    if(!ParachutePlan.LandingZone(d.Site,out _))
                    {reason="Choose a clear parachute landing zone";return false;}
                }
                else if(AIAircraftPolicy.FixedWing(a)){reason="Choose a parachute drop for fixed-wing transports";return false;}
                else if(d.Method==Delivery.Rope&&(!TransportPolicy.FastRopeEnabled||Motorbikes.Is(spec)))
                {reason="Fast rope unavailable for this deployment";return false;}
            }
            if(!routed){reason="Static positions and personal aircraft have no AI route";return false;}
            if(!air&&d.Method!=Delivery.Land){reason="Select a ground destination for this group";return false;}
            return true;
        }

        // A task exists only while a purchased vehicle is carrying its own manifest.
        // This is a route grant, never a passenger or pilot lease.
        sealed class Reinforcement
        {
            internal GroundVehicle Unit,Ground;
            internal Squad Team;
            internal FlightBatch Lift;
            internal int Slot;
            internal bool Routed,Moving,Completed,Armour;
            internal Directive Order;
            internal uint Revision;
            internal float AwaitLead;
            internal Unit Transport=>Lift!=null?(Unit)Lift.Aircraft:Ground;
        }
        sealed class Sortie
        {
            internal uint Id;
            internal Player Customer;
            internal FactionHQ Side;
            internal INetworkPlayer Peer;
            internal List<Reinforcement> Elements;
            internal Directive Plan;
            internal DeploymentFormation Formation;
            internal Vector3 Axis;
            internal float Deadline,Next,Notify,Grace,RedirectAt;
            internal string Last;
            internal bool Joined;
            internal bool Valid=>Customer&&Side&&Customer.HQ==Side&&(Peer==null||
                SquadNet.peers.Contains(Peer)&&SquadNet.ResolvePlayer(Peer)==Customer);
        }
        static readonly List<Sortie> sorties=new();
        static Sortie dispatching;
        internal static Player LiftCommander(Squad team,Unit carrier)
        {
            if(dispatching==null||!dispatching.Valid||!team||!carrier||VcsLink.Assignment(team)!=0)return null;
            foreach(var e in dispatching.Elements)
                if(!e.Completed&&e.Team==team&&e.Transport==carrier&&team.Mode==SquadMode.Carried&&
                   team.CarrierId==carrier.persistentID.Id)return dispatching.Customer;
            return null;
        }
        internal static bool LiftPermit(Player p,Squad team,Unit carrier)=>p&&LiftCommander(team,carrier)==p;
        static void Commission(Player p,INetworkPlayer peer,uint id,List<Reinforcement> elements,Directive plan,bool joined,
            DeploymentFormation formation,GlobalPosition baseCenter)
        {
            if(elements.Count==0)return;
            var axis=ParaFlight.Horizontal(plan.Site-baseCenter);
            var mission=new Sortie{Id=id,Customer=p,Side=p.HQ,Peer=peer,Elements=elements,Plan=plan,
                Axis=axis.sqrMagnitude>1?axis.normalized:Vector3.forward,Formation=formation,
                Joined=joined,Deadline=Time.time+1800f,Next=Time.time+.5f,Grace=Time.time+5f};
            foreach(var e in elements)e.Order=plan;
            sorties.Add(mission);
        }
        internal static bool HasFlightPlan(Aircraft a)
        {
            if(!a)return false;
            foreach(var m in sorties)
                foreach(var e in m.Elements)
                    if(!e.Completed&&e.Lift?.Aircraft==a&&m.Valid)return true;
            return false;
        }
        static bool Reachable(Sortie m,Reinforcement e)
        {
            var v=e.Unit;
            return v&&v.IsServer&&!v.disabled&&v.NetworkHQ==m.Side&&
                (e.Armour?VcsVehicle.OwnsPurchase(v,m.Customer):
                e.Team&&e.Team.AliveCount>0&&SquadOwnership.CanCommand(e.Team,m.Customer));
        }
        static GlobalPosition Destination(Sortie m,Reinforcement e)
        {
            var to=e.Order.Site;
            bool aircraft=e.Lift!=null&&(!e.Routed||e.Team.Mode!=SquadMode.Ground);
            int slot=e.Slot;
            if(aircraft)
            {
                slot=0;
                foreach(var a in m.Elements)
                {
                    if(a.Lift==e.Lift)break;
                    if(a.Lift!=null&&a.Lift.Teams[0]==a.Team)slot++;
                }
            }
            if(slot==0)return to;
            var offset=Pattern(slot,m.Axis,m.Formation.Layout,m.Formation.Gap);
            // The core reserves a 100 m radius per live landing spot. Maintain
            // the selected geometry while keeping adjacent aircraft clear.
            if(aircraft)offset*=Mathf.Max(1f,115f/gaps[m.Formation.Gap]);
            var nearby=to+offset;
            return SquadCommandUI.TryMapGround(nearby,out var ground)?ground:to;
        }
        static bool AlreadyAboard(Sortie m,Reinforcement e,out Squad s)
        {
            s=null;
            foreach(var candidate in m.Elements)
            {
                if(candidate.Transport!=e.Transport||candidate.Completed||!candidate.Team)continue;
                var team=candidate.Team;
                if(!Reachable(m,candidate))continue;
                if(team.Mode!=SquadMode.Carried||team.CarrierId!=e.Transport.persistentID.Id)return false;
                if(VcsLink.Assignment(team)!=0)
                {
                    if(!VcsLink.Controls(m.Customer,team))return false;
                    s=team;
                }
                else if(!s)s=team;
            }
            return s;
        }
        static bool DispatchTransport(Sortie m,Reinforcement e,out string state)
        {
            state="Boarding";
            var a=e.Lift?.Aircraft;
            if(a&&VcsTransport.StartingLift(a)||!AlreadyAboard(m,e,out var s))return false;
            dispatching=m;
            bool ok;
            try
            {
                var point=Destination(m,e);
                if(a)
                {
                    if(e.Order.Para)
                        state=VcsAirMission.AssignJump(m.Customer,s,a,point,(byte)((byte)e.Order.Method-2),out ok);
                    else state=VcsAirMission.Assign(m.Customer,s,a,point,out ok,e.Order.Method==Delivery.Rope);
                }
                else state=VcsGroundTransport.PassengerLz(m.Customer,s,e.Ground,point,out ok);
            }
            finally{dispatching=null;}
            if(ok)foreach(var rider in m.Elements)
                if(!rider.Completed&&rider.Transport==e.Transport){rider.Routed=true;rider.Order=e.Order;}
            return ok;
        }
        static bool JoinArmour(Sortie m,GroundVehicle v)
        {
            var lead=VcsVehicle.ReinforcementLead(m.Customer,m.Peer,out uint key);
            if(!lead||!MayJoin(v,lead,m.Customer,m.Peer)||!v.UnitCommand)return false;
            Section active=null;
            foreach(var s in sections)
            {
                if(s.Player!=m.Customer)continue;
                if(s.Peer!=m.Peer||s.Lead!=lead||s.Token!=key||s.Staged)return false;
                active=s;break;
            }
            if(active!=null&&active.Wings.Count>=Limit||Escorting(v))return false;
            var plan=active??new Section{Player=m.Customer,Peer=m.Peer,Lead=lead,Token=key};
            plan.Wings.Add(JoinWing(v));
            if(active==null||m.Formation.Changed)
            {
                plan.Layout=m.Formation.Layout;plan.Gap=m.Formation.Gap;
                foreach(var wing in plan.Wings)wing.Next=0;
            }
            if(active==null)sections.Add(plan);
            nextSection=0;
            SendSection(plan);
            return true;
        }
        static bool JoinLead(Sortie m,Squad team)
        {
            var lead=VcsLink.Controlled(m.Peer);
            if(!FootPermit(m.Customer,m.Peer,lead)||lead==team)return false;
            FootGroup g=null;
            foreach(var group in patrols)if(group.Player==m.Customer&&group.Peer==m.Peer){g=group;break;}
            bool create=g==null;
            if(create)
            {
                var dir=ParaFlight.Horizontal(lead.transform.forward);
                g=new FootGroup{Player=m.Customer,Peer=m.Peer,Lead=lead,Token=VcsLink.Assignment(lead),Last=FootCenter(lead),
                    Axis=dir.sqrMagnitude>.01f?dir.normalized:Vector3.forward};
            }
            if(g.Lead!=lead)return false;
            foreach(var row in g.Slots)if(row.Squad==team)return true;
            if(!AddFollower(g,team))return false;
            if(create||m.Formation.Changed)
            {
                g.Layout=m.Formation.Layout;g.Gap=m.Formation.Gap;
                foreach(var slot in g.Slots)slot.Next=0;
            }
            if(create)patrols.Add(g);
            SendPatrol(g);return true;
        }
        static bool PostLanding(Sortie m,Reinforcement e,out string state)
        {
            var team=e.Team;
            var task=e.Order.Post;
            state="Deployed";
            if(VcsLink.Assignment(team)!=0||VcsLink.PassengerReserved(team)||VcsTransport.Assigned(team)||
                (e.Moving||e.AwaitLead>0)&&e.Revision!=team.GroundOrderRevision)return true;
            if(task==OnArrival.Reinforce)
            {
                if(JoinLead(m,team)){state="Following platoon";return true;}
                if(m.Joined&&Time.time<m.Grace){state="Awaiting platoon lead";return false;}
                // Different aircraft and groups of jumpers may unload at different
                // times. Give the lead time to land, without overwriting a new order.
                var lead=VcsLink.Controlled(m.Peer);
                if(lead&&lead!=team&&VcsLink.Controls(m.Customer,lead)&&lead.Mode!=SquadMode.Ground)
                {
                    if(e.AwaitLead==0){e.AwaitLead=Time.time+45;e.Revision=team.GroundOrderRevision;}
                    if(Time.time<e.AwaitLead){state="Awaiting platoon lead";return false;}
                }
            }
            var to=Destination(m,e);
            var delta=ParaFlight.Horizontal(to-team.Vehicle.GlobalPosition());
            if(delta.sqrMagnitude>600*600&&!e.Routed||delta.sqrMagnitude>820*820||
               task==OnArrival.Independent&&!e.Routed&&delta.sqrMagnitude>55*55)
            {
                state="Marching to destination";
                if(!e.Moving||!team.HasDestination)
                {
                    if(!GroundMovement.SetDestination(team,to,true,boardingApproach:true)){state="Route blocked";return false;}
                    e.Moving=true;e.Revision=team.GroundOrderRevision;
                }
                return false;
            }
            if(task==OnArrival.Independent){NavigationPolicy.SetSquad(team,true);state="Independent";return true;}
            int leader=VcsRules.Leader(team);
            if(leader<0)return false;
            bool assault=task==OnArrival.Assault;
            state=VcsSquadTactics.Order(m.Customer,team,team.Members[leader],assault?TacticalTask.Assault:TacticalTask.Defend,null,to,out bool ok);
            if(ok&&task==OnArrival.Reinforce)state="Securing LZ  /  No open platoon slot";
            return ok;
        }
        static bool Step(Sortie m,Reinforcement e,out string state)
        {
            state="Unavailable";
            if(!Reachable(m,e))return true;
            if(e.Armour)
            {
                if(!VcsVehicle.EscortFree(e.Unit)||ModCompatibility.PlayerDriving(e.Unit)){state="Player crew has control";return true;}
                if(!VcsVehicle.CanDirectGroup(e.Unit,m.Customer,m.Peer)){state="Awaiting driver";return false;}
                if(e.Order.Post==OnArrival.Reinforce)
                {
                    if(JoinArmour(m,e.Unit)){state="Following platoon";return true;}
                    if(m.Joined&&Time.time<m.Grace){state="Awaiting lead vehicle";return false;}
                }
                if(!DriveTo(e.Unit,Destination(m,e),m.Customer)){state="Route blocked";return false;}
                state="Armour dispatched";return true;
            }
            if(e.Lift!=null||!ReferenceEquals(e.Ground,null))
            {
                var carrier=e.Transport;
                if(e.Routed&&e.Team.Mode==SquadMode.Ground)return PostLanding(m,e,out state);
                if(e.Team.Mode==SquadMode.Deploying||e.Team.Mode==SquadMode.Paradropping){state="Deploying";return false;}
                if(!carrier||carrier.disabled||carrier.NetworkHQ!=m.Side){state="Transport lost";return true;}
                if(carrier is Aircraft pilot&&pilot.Player||carrier is GroundVehicle v&&(!VcsVehicle.EscortFree(v)||ModCompatibility.PlayerDriving(v)))
                {state="Player crew has control";return true;}
                if(carrier is Aircraft launch&&VcsTransport.StartingLift(launch)){state="Boarding";return false;}
                if(e.Team.Mode!=SquadMode.Carried||e.Team.CarrierId!=carrier.persistentID.Id)
                {state="Boarding interrupted";return true;}
                if(!e.Routed&&!DispatchTransport(m,e,out state))return false;
                state="En route";
                if(carrier is Aircraft a&&VcsAirMission.Plan(a,out _,out var detail))state=detail;
                else if(e.Ground&&VcsGroundTransport.PassengerPlan(e.Team,out _,out var motion))state=motion;
                return false;
            }
            return PostLanding(m,e,out state);
        }
        static void ReinforcementTick()
        {
            SupportTick();
            TicketTick();
            if(sorties.Count==0)return;
            for(int i=sorties.Count-1;i>=0;i--)
            {
                var m=sorties[i];
                if(Time.time<m.Next)continue;
                if(!m.Valid){sorties.RemoveAt(i);continue;}
                m.Next=Time.time+1.1f;
                try
                {
                    string state=m.Last??"Deploying";
                    bool done=true;
                    Reinforcement live=null;
                    foreach(var e in m.Elements)
                    {
                        if(e.Completed)continue;
                        e.Completed=Step(m,e,out var message);
                        if(!e.Completed){done=false;live??=e;}
                        if(live==null||live==e)state=message;
                    }
                    if(Time.time>=m.Deadline){state="Order timed out";done=true;}
                    if(done||m.Last!=state||Time.time>=m.Notify)
                    {
                        SendTicket(m,live,state,done);
                        m.Last=state;m.Notify=Time.time+2.5f;
                    }
                    if(done)sorties.RemoveAt(i);
                }
                catch(Exception ex)
                {
                    Plugin.Log.LogWarning("Reinforcement route ended: "+ex.Message);
                    sorties.RemoveAt(i);
                    if(m.Valid)
                    {
                        try{SendTicket(m,null,"Route interrupted. Check the tactical map",true);}
                        catch(Exception){/* Disconnected during cleanup. */}
                    }
                }
            }
        }
        static Result Reroute(Player p,INetworkPlayer peer,byte[] bytes,Result r)
        {
            r.Text="This delivery is no longer available";
            if(bytes.Length!=23||bytes[8]!=0||!Directive.Read(bytes,13,out var update))return r;
            uint id=BitConverter.ToUInt32(bytes,9);
            foreach(var m in sorties)
            {
                if(!m.Valid||m.Customer!=p||m.Peer!=peer||m.Id!=id)continue;
                if(update.Method!=m.Plan.Method)return r;
                if(Time.time<m.RedirectAt){r.Text="Wait for the pilot to confirm";return r;}
                m.RedirectAt=Time.time+.65f;
                foreach(var e in m.Elements)
                {
                    if(e.Completed||!e.Transport||!Reachable(m,e)||e.Team.Mode!=SquadMode.Carried)continue;
                    if(ParaFlight.Horizontal(update.Site-e.Transport.GlobalPosition()).sqrMagnitude>60000f*60000f)
                    {r.Text="Choose an LZ within 60 km";return r;}
                }
                int count=0;string issue=null;
                var routed=new HashSet<Unit>();
                foreach(var e in m.Elements)
                {
                    if(e.Completed||!e.Transport||!Reachable(m,e)||e.Team.Mode!=SquadMode.Carried)continue;
                    var carrier=e.Transport;
                    if(!routed.Add(carrier))continue;
                    if(carrier is Aircraft pilot&&pilot.Player||carrier is GroundVehicle v&&(!VcsVehicle.EscortFree(v)||ModCompatibility.PlayerDriving(v)))
                    {issue="Player crew has control";continue;}
                    var prior=e.Order;
                    e.Order=update;
                    if(DispatchTransport(m,e,out issue))count++;
                    else e.Order=prior;
                }
                if(count==0){r.Text=issue??"Wait for boarding or select another flight";return r;}
                m.Plan=update;
                m.Next=m.Notify=0;r.Requested=routed.Count;r.Accepted=count;
                r.Text=count<routed.Count?"LZ updated for "+count+" of "+routed.Count+" transports":"LZ updated";return r;
            }
            return r;
        }
    }
}
