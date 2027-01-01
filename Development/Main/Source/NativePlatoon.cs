using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        // This is reached only for a native rail released by the pilot. The
        // regular disconnect watcher returns a deployed orphan to faction AI.
        internal static void HandOffWing(Squad s,Player p,Aircraft a)=>RememberHandoff(s,p,a);
    }

    internal static partial class VcsDeployment
    {
        // 60 two-person teams on the largest stock manifest, plus up to
        // four regular tactical-map entries. The purchase limit stays four.
        internal const int WingLimit=60,OrderLimit=WingLimit+Limit;
        const byte CabinFlag=128;
        sealed class Rail
        {
            internal MountedUnit Mount;
            internal Squad Live;
            internal int Seat,Spec;
            internal uint Revision,OwnerSession;
            internal ulong Owner;
            internal bool Converted,Joined,Settled;
            internal Player Player;
            internal INetworkPlayer Peer;
            internal int Arrival;
        }
        sealed class AirStick
        {
            internal Aircraft Aircraft;
            internal uint Carrier,Net;
            internal Player Captain;
            internal readonly List<Rail> Rows=new();
            internal int Sequence;
            internal float NextReport,Orphaned,Expires;
            
        }
        // An extended list may exceed four entries only by the number of
        // actual wings in this sender's current server-side foot formation.
        static bool ExtendedOrder(Player p,INetworkPlayer peer,byte[] b,int at)
        {
            if(b[6]<=Limit)return true;
            foreach(var g in patrols)
            {
                if(g.Player!=p||g.Peer!=peer||!FootPermit(p,peer,g.Lead))continue;
                int extras=0;
                var seen=new HashSet<uint>();
                for(int i=0;i<b[6];i++)
                {
                    uint id=BitConverter.ToUInt32(b,at+i*8);
                    if(!seen.Add(id))return false;
                    bool following=false;
                    foreach(var slot in g.Slots)if(slot.Squad&&slot.Squad.Vehicle&&slot.Squad.Vehicle.persistentID.Id==id)
                    {following=true;break;}
                    if(!following&&++extras>Limit)return false;
                }
                return true;
            }
            return false;
        }
        static readonly List<AirStick> sticks=new();
        static float nextStick;
        static uint onboardKey;
        static byte[] onboard;
        static bool Aboard(AirStick c,Squad s)=>s&&s.Mode==SquadMode.Carried&&s.CarrierId==c.Carrier;
        static void RememberRail(Rail row,Squad s)
        {
            row.Live=s;row.Revision=s.GroundOrderRevision;row.Owner=s.CommandOwner;row.OwnerSession=s.CommandPlayerId;row.Converted=true;
        }
        // Both normal cargo release and an approved player handoff use this
        // transfer. Never force-activate a rail to make the roster visible.
        [HarmonyPostfix,HarmonyPatch(typeof(TeamLandingZones),nameof(TeamLandingZones.Transfer))]
        static void NativeTransfer(MountedUnit __0,Squad __1)
        {
            if(sticks.Count==0||!__0||!__1||!__1.Server)return;
            foreach(var c in sticks)foreach(var row in c.Rows)
            {
                if(!ReferenceEquals(row.Mount,__0)||row.Converted&&row.Live)continue;
                RememberRail(row,__1);c.NextReport=0;return;
            }
        }
        static bool Alive(Squad s)=>s&&s.Server&&s.Initialized&&s.Vehicle&&!s.Vehicle.disabled&&s.AliveCount>0;
        // The core AI holds its specialist teams automatically on touchdown.
        // Accept *only* this revision delta, preserving any actual player order.
        [HarmonyPrefix,HarmonyPatch(typeof(AIDeliveredInfantry),nameof(AIDeliveredInfantry.GroundReady))]
        static void DeliveryBefore(Squad __0,out uint __state)=>__state=sticks.Count==0?0:__0.GroundOrderRevision;
        [HarmonyPostfix,HarmonyPatch(typeof(AIDeliveredInfantry),nameof(AIDeliveredInfantry.GroundReady))]
        static void DeliveryAfter(Squad __0,uint __state)
        {
            if(sticks.Count==0||__state==__0.GroundOrderRevision)return;
            foreach(var c in sticks)foreach(var row in c.Rows)
                if(!row.Settled&&row.Live==__0&&row.Revision==__state)row.Revision=__0.GroundOrderRevision;
        }
        // Capture mounts before a client round trip can race the pilot's drop.
        // An offer alone never grants leadership or moves a squad.
        internal static void NativeOffer(Squad s)
        {
            if(!Alive(s)||s.Mode!=SquadMode.Carried||!VcsCabin.Converted(s)||
                !new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit)||!(unit is Aircraft a)||!a||!a.IsServer)return;
            AirStick c=null;
            foreach(var flight in sticks)if(flight.Aircraft==a&&flight.Net==a.NetId){c=flight;break;}
            if(c==null)
            {
                c=new AirStick{Aircraft=a,Carrier=a.persistentID.Id,Net=a.NetId,Captain=a.Player};
                // Snapshot only original, loaded hardpoints. A recovered squad,
                // MEDEVAC, reinforcement or a later rearm is never adopted.
                foreach(var team in NOInfantry.Squads.Transport.Carried(a))
                {
                    if(!VcsCabin.Converted(team)||!Alive(team))continue;
                    var row=new Rail{Seat=team.SeatOffset,Spec=team.SpecIndex};
                    RememberRail(row,team);c.Rows.Add(row);
                }
                foreach(var mount in NOInfantry.Squads.Transport.Fresh(a))
                {
                    if(!mount||!mount.definition||!mount.definition.unitPrefab||
                        !mount.definition.unitPrefab.TryGetComponent<Squad>(out var prefab)||!prefab)continue;
                    int seat=NOInfantry.Squads.Transport.RailSeat(a,mount);
                    if(seat>=0)c.Rows.Add(new Rail{Seat=seat,Mount=mount,Spec=prefab.SpecIndex});
                }
                if(c.Rows.Count<2)return;
                c.Rows.Sort((l,r)=>l.Seat.CompareTo(r.Seat));
                sticks.Add(c);
            }
            if(c.Sequence==0)c.Orphaned=Time.time+VcsLink.BoardingWindow+2;
        }
        internal static void NativePassenger(Player p,INetworkPlayer peer,Squad s)
        {
            if(!Alive(s))return;
            if(s.Mode==SquadMode.Carried)NativeOffer(s);
            foreach(var c in sticks)foreach(var row in c.Rows)
            {
                if(row.Live!=s||row.Settled||s.Mode==SquadMode.Carried&&!Aboard(c,s))continue;
                if(row.Player!=p||!row.Joined||row.Arrival==0)row.Arrival=++c.Sequence;
                row.Joined=true;row.Player=p;row.Peer=peer;
                c.NextReport=nextStick=0;
                break;
            }
        }
        static bool MemberPresent(Rail row)=>row.Joined&&row.Player&&Alive(row.Live)&&
            VcsLink.Controlled(row.Peer)==row.Live&&VcsLink.Controls(row.Player,row.Live);
        static void CabinReport(AirStick c,Rail first)
        {
            // Fixed-size manifest entries only. Names come from local catalogue.
            foreach(var who in c.Rows)
            {
                if(!MemberPresent(who)||!Aboard(c,who.Live))continue;
                using var buffer=new MemoryStream();
                using var w=new BinaryWriter(buffer);
                w.Write(VcsLink.Assignment(who.Live));w.Write(CabinFlag);
                w.Write((byte)c.Rows.Count);
                foreach(var row in c.Rows)
                {
                    byte state=(byte)(row==first?1:MemberPresent(row)?2:row.Joined?3:
                        row.Converted?(!Alive(row.Live)?5:Aboard(c,row.Live)?0:4):row.Mount?0:5);
                    w.Write((ushort)row.Spec);w.Write((byte)(state|(row==who?128:0)));
                }
                w.Write(c.Carrier);
                if(who.Peer==null)SectionUpdate(buffer.ToArray());
                else SquadNet.SendAuthenticated(who.Peer,PlatoonReport,buffer.ToArray());
            }
            c.NextReport=Time.time+3;
        }
        static void CabinUpdate(byte[] bytes)
        {
            if(bytes.Length<6||bytes.Length!=10+3*bytes[5]||bytes[5]<2||
                !VcsLink.Local||VcsLink.Assignment(VcsLink.Local)!=BitConverter.ToUInt32(bytes,0))return;
            onboardKey=BitConverter.ToUInt32(bytes,0);onboard=bytes;
        }
        internal static int AboardRows=>onboard!=null&&onboardKey!=0&&VcsLink.Local&&
            VcsLink.Local.Mode==SquadMode.Carried&&VcsLink.Local.CarrierId==BitConverter.ToUInt32(onboard,onboard.Length-4)&&
            VcsLink.Assignment(VcsLink.Local)==onboardKey?onboard[5]:0;
        internal static int AboardRole(int i)=>onboard[8+3*i];
        internal static string AboardTeam(int i)
        {
            int type=BitConverter.ToUInt16(onboard,6+3*i);
            return type<Catalog.Specs.Length?Catalog.Specs[type].Name.Replace("Infantry ",""):"Infantry";
        }
        static bool AttachReleased(AirStick c,Rail leader,Rail row)
        {
            var s=row.Live;var p=leader.Player;var peer=leader.Peer;
            if(!Alive(s)||s.Vehicle.NetworkHQ!=p.HQ||row.Joined||VcsLink.Assignment(s)!=0||
                VcsTransport.Assigned(s)||VcsMedicalEvac.Assigned(s)||s.GroundOrderRevision!=row.Revision||
                s.CommandOwner!=row.Owner||s.CommandPlayerId!=row.OwnerSession||
                SquadOwnership.HasOwner(s)&&!SquadOwnership.CanCommand(s,c.Captain)||
                deployed.ContainsKey(s)||s.Mode==SquadMode.Boarding||s.Mode==SquadMode.Ejected||
                s.Mode==SquadMode.Carried&&!Aboard(c,s))return true;
            if(s.Mode!=SquadMode.Ground||VcsLink.PassengerReserved(s)||VcsTransport.PendingHandoff(s,null)||
                !FootPermit(p,peer,leader.Live)||peer!=null&&!SquadNet.VisibleTo(peer,s.Vehicle))return false;
            if(s.HasPendingManualOrder||s.ManualDestination||s.GroundPickupCarrier||s.F7PickupAircraft||
                MapRoutes.Count(s)!=0||s.ChargeOrder!=null||MortarOrders.HasMission(s))return true;
            FootGroup g=null;
            foreach(var other in patrols)
            {
                foreach(var w in other.Slots)if(w.Squad==s)return true;
                if(other.Player==p&&other.Peer==peer)g=other;
            }
            bool create=g==null;
            if(create)
            {
                var axis=ParaFlight.Horizontal(leader.Live.transform.forward);
                g=new FootGroup{Player=p,Peer=peer,Lead=leader.Live,Token=VcsLink.Assignment(leader.Live),
                    Last=FootCenter(leader.Live),Axis=axis.sqrMagnitude>.01f?axis.normalized:Vector3.forward};
            }
            if(g.Lead!=leader.Live||g.Slots.Count>=WingLimit)return true;
            // Pilot retains every cargo action before release. Only now, on
            // foot, transfer this unclaimed original rail to the first player.
            ulong old=s.CommandOwner;uint oldSession=s.CommandPlayerId;
            SquadOwnership.SetOwner(s,p);
            if(!AddFollower(g,s,native:true)){s.CommandOwner=old;s.CommandPlayerId=oldSession;return true;}
            VcsTransport.HandOffWing(s,p,c.Aircraft);
            if(create)patrols.Add(g);
            g.Heartbeat=0;nextPatrol=0;
            return true;
        }
        static void CabinTick()
        {
            if(sticks.Count==0||Time.time<nextStick)return;
            nextStick=Time.time+.3f;
            for(int i=sticks.Count-1;i>=0;i--)
            {
                var c=sticks[i];Rail leader=null;
                foreach(var row in c.Rows)
                {
                    if(!row.Joined)continue;
                    if(MemberPresent(row))
                    {
                        if(row.Arrival==0)row.Arrival=++c.Sequence;
                        if(leader==null||row.Arrival<leader.Arrival)leader=row;
                        continue;
                    }
                    // Changing soldier in the same team is atomic. Leaving a
                    // lease is different: rejoining goes behind the next lead.
                    if(row.Arrival!=0){row.Arrival=0;c.NextReport=0;}
                    // Only a genuinely public team on its original aircraft can
                    // return to the manifest. Private handoffs stay private.
                    if(Aboard(c,row.Live)&&VcsCabin.Converted(row.Live)&&!SquadOwnership.HasOwner(row.Live)&&
                       !deployed.ContainsKey(row.Live)&&VcsLink.Assignment(row.Live)==0&&
                       !VcsLink.PassengerReserved(row.Live))
                    {
                        row.Joined=false;row.Player=null;row.Peer=null;row.Owner=0;c.NextReport=0;
                    }
                }
                if(leader==null)
                {
                    if(c.Orphaned==0)c.Orphaned=Time.time+4;
                    if(Time.time>=c.Orphaned)sticks.RemoveAt(i);
                    continue;
                }
                c.Orphaned=0;
                bool carrier=c.Aircraft&&c.Aircraft.NetId==c.Net&&!c.Aircraft.disabled&&
                    c.Aircraft.NetworkHQ==leader.Player.HQ&&c.Aircraft.Player==c.Captain;
                bool pending=false,loaded=false;
                foreach(var row in c.Rows)
                {
                    if(row.Settled)continue;
                    if(!row.Converted)
                    {
                        if(carrier&&row.Mount&&row.Mount.attachedUnit==c.Aircraft&&row.Mount.ammo>0)pending=loaded=true;
                        else row.Settled=true;
                        continue;
                    }
                    if(carrier&&Aboard(c,row.Live))loaded=true;
                    if(row.Joined)
                    {
                        if(Aboard(c,row.Live)&&carrier)pending=true;
                        continue;
                    }
                    if(Aboard(c,row.Live)&&!carrier){row.Settled=true;continue;}
                    row.Settled=AttachReleased(c,leader,row);
                    pending|=!row.Settled;
                }
                if(loaded)c.Expires=0;
                else if(c.Expires==0)c.Expires=Time.time+600f;
                if(!pending||c.Expires>0&&Time.time>=c.Expires){sticks.RemoveAt(i);continue;}
                if(Time.time>=c.NextReport)CabinReport(c,leader);
            }
        }
    }

    internal static partial class VcsCommand
    {
        static void CabinPage()
        {
            rosterCount=0;goal=0;
            Group("Flight manifest",VcsDeployment.AboardRows+" squads","Passenger assignments for this flight.");
            title="Airborne platoon";
            subtitle="Pilot controls release";
            advice="The first player leads the unclaimed squads after landing. Other players keep their own squad.";
            for(int i=0;i<VcsDeployment.AboardRows;i++)
            {
                int flags=VcsDeployment.AboardRole(i);
                string role=(flags&127) switch {1=>"Lead",2=>"Player",3=>"Private",4=>"Deployed",5=>"Lost",_=>"AI"};
                Key((flags&128)!=0?"You · "+role:role,VcsDeployment.AboardTeam(i),advice);
            }
            Add("Passenger orders","","Open the usual transport controls.",()=>Change(Sheet.Actions),false,true);
        }
    }
}
