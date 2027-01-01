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
    internal static partial class VcsDeployment
    {
        // A foot order uses the existing platoon channel and a distinct lease
        // domain. Vehicle and soldier tokens can have the same numeric value.
        const byte FootFlag=64;
        static bool trackedFoot;
        static bool FootMode=>!StagedLead&&!VcsVehicle.Active&&VcsLink.Local&&
            VcsLink.Local.Mode==SquadMode.Ground&&VcsLink.Assignment(VcsLink.Local)!=0;
        static uint LocalKey=>FootMode?VcsLink.Assignment(VcsLink.Local):VcsVehicle.PlatoonKey;
        sealed class FootSlot
        {
            internal Squad Squad;
            internal uint Revision;
            internal byte State;
            internal GlobalPosition Station,Point;
            internal bool Found;
            internal float Next;
        }
        sealed class FootGroup
        {
            internal Player Player;
            internal INetworkPlayer Peer;
            internal Squad Lead;
            internal uint Token;
            internal Shape Layout;
            internal byte Gap;
            internal GlobalPosition Last;
            internal Vector3 Axis;
            internal float Heartbeat;
            internal readonly List<FootSlot> Slots=new(Limit);
        }
        static readonly List<FootGroup> patrols=new();
        static float nextPatrol;
        static uint joiningInfantry;
        static bool joiningLift,joinedFlight;
        static float airRosterUntil;
        static int airSlotMask;
        static bool FootAvailable(Squad s,Player p,INetworkPlayer peer)=>
            FreeOnFoot(s)&&SquadOwnership.CanCommand(s,p)&&(peer==null||SquadNet.VisibleTo(peer,s.Vehicle));
        static bool FreeOnFoot(Squad s)=>
            s&&s.Initialized&&s.Server&&s.Mode==SquadMode.Ground&&s.AliveCount>0&&
            s.Vehicle&&!s.Vehicle.disabled&&!s.GroundPickupCarrier&&!s.F7PickupAircraft&&
            !s.AfterShelterPickup&&!VcsTransport.Assigned(s)&&!VcsMedicalEvac.Waiting(s);
        static bool EligibleFollower(FootGroup g,Squad s)=>
            s!=g.Lead&&FootAvailable(s,g.Player,g.Peer)&&AvailableForFormation(s);
        static bool AvailableForFormation(Squad s)
        {
            if(VcsLink.Assignment(s)!=0||
                !VcsFollow.TaskAvailable(s)||s.Vehicle.IsSlung()||s.ChargeOrder!=null||
                MortarOrders.HasMission(s)||UrbanShelter.IsApproaching(s)||s.ShelterApproachFeet!=null||
                s.TryGetComponent<EngineeringWork>(out var work)&&(work.ordered||EngineeringWork.Backing(s)))return false;
            foreach(var m in s.Members)
                if(m!=null&&(FieldOperators.Detached(m)||VcsMedical.Treating(m)||VcsMedical.Dragging(m)))return false;
            return true;
        }
        static bool StillFollowing(FootGroup g,FootSlot w)=>EligibleFollower(g,w.Squad)&&UnchangedOrder(w);
        static bool UnchangedOrder(FootSlot w)=>
            w.Squad.GroundOrderRevision==w.Revision&&!w.Squad.AutonomousObjectives&&
            !w.Squad.HasPendingManualOrder&&MapRoutes.Count(w.Squad)==0;
        static bool AddFollower(FootGroup g,Squad s,int insert=-1,bool native=false)
        {
            if(g.Slots.Count>=(native?WingLimit:Limit)||!EligibleFollower(g,s))return false;
            foreach(var other in patrols)foreach(var old in other.Slots)if(old.Squad==s)return false;
            NavigationPolicy.Hold(s);
            var slot=new FootSlot{Squad=s,Revision=s.GroundOrderRevision};
            if(insert<0)g.Slots.Add(slot);else g.Slots.Insert(insert,slot);
            return true;
        }
        static void SendPatrol(FootGroup g)
        {
            if(g.Peer!=null&&(!SquadNet.peers.Contains(g.Peer)||SquadNet.ResolvePlayer(g.Peer)!=g.Player))return;
            using var stream=new MemoryStream(26);
            using var w=new BinaryWriter(stream);
            w.Write(g.Token);w.Write((byte)(FootFlag|(byte)g.Layout));w.Write(g.Gap);
            foreach(var slot in g.Slots)
            {
                var s=slot.Squad;
                w.Write(s&&s.Vehicle?s.Vehicle.persistentID.Id:0u);w.Write(slot.State);
            }
            if(g.Peer==null)SectionUpdate(stream.ToArray());
            else SquadNet.SendAuthenticated(g.Peer,PlatoonReport,stream.ToArray());
            g.Heartbeat=Time.time+3;
        }
        static void ReleaseSlot(FootGroup g,int i)
        {
            var slot=g.Slots[i];
            if(StillFollowing(g,slot)&&slot.Squad.HasDestination)NavigationPolicy.Hold(slot.Squad,false);
            VcsFollow.StopPace(slot.Squad);
            g.Slots.RemoveAt(i);
        }
        // Called only after the server transfers command. The old player
        // has already lost authority, so release just the matching formation
        // order. A newer waypoint, fire mission or engineering job survives.
        internal static void DetachTransferredWing(Squad s)
        {
            for(int j=patrols.Count-1;j>=0;j--)
            {
                var g=patrols[j];
                for(int i=0;i<g.Slots.Count;i++)
                {
                    var slot=g.Slots[i];
                    if(slot.Squad!=s)continue;
                    if(s.HasDestination&&FreeOnFoot(s)&&UnchangedOrder(slot)&&AvailableForFormation(s))
                        NavigationPolicy.Hold(s,false);
                    VcsFollow.StopPace(s);
                    g.Slots.RemoveAt(i);
                    if(g.Slots.Count==0)patrols.Remove(g);
                    SendPatrol(g);
                    return;
                }
            }
        }
        static void EndPatrol(FootGroup g)
        {
            for(int i=g.Slots.Count-1;i>=0;i--)ReleaseSlot(g,i);
            patrols.Remove(g);SendPatrol(g);
        }
        static GlobalPosition FootCenter(Squad s)=>VcsLink.MemberFeet(s,VcsLink.ControlledMember(s)).ToGlobalPosition();
        static bool FootPermit(Player p,INetworkPlayer peer,Squad lead)=>p&&p.HQ&&
            (peer==null||SquadNet.peers.Contains(peer)&&SquadNet.ResolvePlayer(peer)==p)&&
            FootAvailable(lead,p,peer)&&VcsLink.Controlled(peer)==lead&&VcsLink.Controls(p,lead)&&
            VcsRules.Eligible(lead,VcsLink.ControlledMember(lead));
        static void PatrolTick()
        {
            // Deploy-and-join only. Don't attach AI reinforcements, vehicles
            // or a squad from a previous purchase after changing control.
            if(joiningInfantry!=0)
            {
                var local=VcsLink.Local;
                bool riding=local&&local.Vehicle&&local.Vehicle.persistentID.Id==joiningInfantry;
                if(joiningLift&&riding&&local.Mode==SquadMode.Carried)joinedFlight=true;
                if(joiningLift&&joinedFlight&&riding&&FootMode&&airRosterUntil==0)airRosterUntil=Time.unscaledTime+60;
                if(Linked||PlatoonPending||VcsVehicle.Active||
                    (joiningLift?(!riding&&Time.unscaledTime>expiration||airRosterUntil>0&&Time.unscaledTime>airRosterUntil):
                        Time.unscaledTime>expiration))joiningInfantry=0;
                else if((!joiningLift||joinedFlight)&&FootMode&&VcsLink.Local.Vehicle&&VcsLink.Local.Vehicle.persistentID.Id==joiningInfantry&&
                    GameManager.GetLocalPlayer<Player>(out var p)&&p&&p.HQ)
                {
                    bool ready=true;int count=0;
                    for(int i=1;i<group.Count;i++)
                    {
                        if(joiningLift&&(airSlotMask&(1<<i))==0)continue;
                        var unit=ResolveAt(i,p);
                        if(!unit){ready=false;break;}
                        if(unit.TryGetComponent<Squad>(out var s))
                        {
                            if(!s.Initialized){ready=false;break;}
                            if(s.Mode==SquadMode.Ground)count++;
                            else if(joiningLift){ready=false;break;}
                        }
                    }
                    if(ready){joiningInfantry=0;if(count>0)SendPlatoon(PlatoonOp.Form,subset:joiningLift?airSlotMask:-1);}
                }
            }
            if(patrols.Count==0||Time.time<nextPatrol)return;
            nextPatrol=Time.time+.22f;
            for(int i=patrols.Count-1;i>=0;i--)
            {
                var g=patrols[i];
                var next=VcsLink.Controlled(g.Peer);
                if(!FootPermit(g.Player,g.Peer,next)){EndPatrol(g);continue;}
                if(g.Lead!=next)
                {
                    int slot=-1;
                    for(int j=0;j<g.Slots.Count;j++)if(g.Slots[j].Squad==next){slot=j;break;}
                    if(slot<0){EndPatrol(g);continue;}
                    var prior=g.Lead;
                    VcsFollow.StopPace(next);
                    g.Slots.RemoveAt(slot);g.Lead=next;g.Last=FootCenter(next);
                    if(prior&&!prior.HasDestination&&MapRoutes.Count(prior)==0)AddFollower(g,prior,slot,native:g.Slots.Count>=Limit);
                    g.Heartbeat=0;
                }
                if(g.Token!=VcsLink.Assignment(next)){g.Token=VcsLink.Assignment(next);g.Heartbeat=0;}
                var center=FootCenter(next);
                // Face the march, not the camera. Looking around while stopped
                // should not send three squads running through the player.
                var travel=ParaFlight.Horizontal(center.ToLocalPosition()-g.Last.ToLocalPosition());
                if(travel.sqrMagnitude>=16){g.Axis=travel.normalized;g.Last=center;}
                for(int j=0;j<g.Slots.Count;j++)
                {
                    var w=g.Slots[j];var s=w.Squad;
                    if(!StillFollowing(g,w)){VcsFollow.StopPace(s);g.Slots.RemoveAt(j--);g.Heartbeat=0;continue;}
                    if(Time.time<w.Next)continue;
                    w.Next=Time.time+.56f+.04f*j;
                    var old=w.State;
                    Vector3 offset=Pattern(j+1,g.Axis,g.Layout,g.Gap);
                    var desired=center+offset;
                    if(!w.Found||ParaFlight.Horizontal(desired.ToLocalPosition()-w.Station.ToLocalPosition()).sqrMagnitude>=9f)
                    {
                        w.Station=desired;
                        w.Found=SquadCommandUI.TryMapGround(desired,out w.Point)||
                            SquadCommandUI.TryMapGround(center+offset*.72f,out w.Point)||
                            SquadCommandUI.TryMapGround(center+offset*.45f,out w.Point);
                        if(w.Found)w.Point=UrbanShelter.StreetOrder(s,w.Point);
                    }
                    var mark=w.Point;
                    if(w.Found)VcsFollow.SetPace(s,g.Lead,VcsLink.ControlledMember(g.Lead),ParaFlight.Horizontal(mark.ToLocalPosition()-s.transform.position).magnitude);
                    if(!w.Found){w.State=3;w.Next+=1;}
                    else if(ParaFlight.Horizontal(mark.ToLocalPosition()-s.transform.position).sqrMagnitude<16f)
                    {
                        if(s.HasDestination)NavigationPolicy.Hold(s,false);
                        w.State=2;
                    }
                    else if((s.HasDestination||s.BlockedRetryAt>0)&&
                        ParaFlight.Horizontal(mark.ToLocalPosition()-s.Destination.ToLocalPosition()).sqrMagnitude<25f)
                        w.State=s.HasDestination?(byte)1:(byte)3;
                    else w.State=VcsFollow.Approach(s,mark)?(byte)1:(byte)3;
                    if(w.State!=old)g.Heartbeat=0;
                }
                if(g.Slots.Count==0){EndPatrol(g);continue;}
                if(Time.time>=g.Heartbeat)SendPatrol(g);
            }
        }
        static Result ApplyFoot(Player p,INetworkPlayer peer,GroundVehicle v,uint key,PlatoonOp op,byte[] b,Result r)
        {
            r.Text="Infantry leader unavailable";
            if(!v.TryGetComponent<Squad>(out var lead)||!FootPermit(p,peer,lead)||key!=VcsLink.Assignment(lead))return r;
            FootGroup g=null;
            foreach(var existing in patrols)if(existing.Player==p&&existing.Peer==peer){g=existing;break;}
            if(g!=null&&(g.Lead!=lead||g.Token!=key)){r.Text="Leadership changed. Reopen Platoon.";return r;}
            if(g==null&&(op!=PlatoonOp.Form||b.Length==20)){r.Text="Form up on a squad first";return r;}
            if(op==PlatoonOp.Halt)
            {
                r.Accepted=r.Requested=g.Slots.Count;EndPatrol(g);r.Text="Squads holding position";return r;
            }
            if(op==PlatoonOp.Detach)
            {
                r.Requested=1;
                for(int i=0;i<g.Slots.Count;i++)
                {
                    var s=g.Slots[i].Squad;
                    if(!s||!s.Vehicle||s.Vehicle.persistentID.Id!=BitConverter.ToUInt32(b,20)||
                        s.Vehicle.NetId!=BitConverter.ToUInt32(b,24))continue;
                    ReleaseSlot(g,i);r.Accepted=1;r.Text="Squad detached";break;
                }
                if(g.Slots.Count==0)patrols.Remove(g);
                SendPatrol(g);return r;
            }
            if(g==null)
            {
                Vector3 forward=ParaFlight.Horizontal(lead.transform.forward);
                g=new FootGroup{Player=p,Peer=peer,Lead=lead,Token=key,Last=FootCenter(lead),
                    Axis=forward.sqrMagnitude>.01f?forward.normalized:Vector3.forward};
                patrols.Add(g);
            }
            if(op!=PlatoonOp.Attach)
            {
                g.Layout=(Shape)b[18];g.Gap=b[19];
                foreach(var w in g.Slots)w.Next=0;
                r.Requested=r.Accepted=g.Slots.Count;
            }
            for(int i=20;i<b.Length;i+=8)
            {
                r.Requested++;
                var u=ResolveId(BitConverter.ToUInt32(b,i),p);
                if(u&&u.NetId==BitConverter.ToUInt32(b,i+4)&&u.TryGetComponent<Squad>(out var s)&&AddFollower(g,s))
                    r.Accepted++;
            }
            if(g.Slots.Count==0)patrols.Remove(g);
            SendPatrol(g);nextPatrol=0;
            r.Text=r.Accepted==0?"No free infantry. Check orders, crews and transport":
                shapeNames[(int)g.Layout]+"   /   "+gaps[g.Gap]+" m   /   "+g.Slots.Count+" following";
            return r;
        }
    }
}
