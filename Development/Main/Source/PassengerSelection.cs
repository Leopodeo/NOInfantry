using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Hidden passenger icons stay hidden. A single selected carrier opens a
    // passenger manifest. Only the explicit takeover action opens a fresh mount.
    internal static partial class VcsManifest
    {
        internal const byte Activation=34;
        internal sealed class Row
        {
            public Squad Live;
            public MountedUnit Cargo;
            public string Name;
            public int Seat,Count;
            internal Access State;
            internal string Holder;
            internal bool Takeable=>State==Access.Join||State==Access.Ask;
            internal bool Matches(Row other)=>other!=null&&
                (Live&&Live==other.Live||Cargo&&Cargo==other.Cargo);
            internal string Status=>Pending&&Carrier==source&&Matches(requested)?
                (waiting!=0?"Joining":shared?"Awaiting pilot":"Joining"):State switch
                {
                    Access.Join=>"Join",Access.Ask=>"Ask pilot",Access.Own=>"You",
                    Access.Occupied=>string.IsNullOrEmpty(Holder)?"Occupied":Holder,
                    Access.Reserved=>"Reserved",Access.Requested=>"Requested",Access.NoLeader=>"No survivor",
                    Access.Park=>"Park first",Access.Medical=>"MEDEVAC",Access.Private=>"Assigned",
                    _=>"Unavailable"
                };
        }
        static readonly List<Row> rows=new List<Row>();
        static int selected;
        static uint request,waiting,net;
        static float expires;
        static Aircraft source;
        static Row requested;
        static bool shared;
        internal static Unit Carrier {get; private set;}
        internal static Row Current=>Carrier&&selected<rows.Count?rows[selected]:null;
        internal static int Number=>selected+1;
        internal static int Count=>rows.Count;
        internal static bool Pending=>request!=0;
        internal static bool WaitingFor(uint number)=>number!=0&&request==number&&waiting==0;
        internal static void BeginPeer(Aircraft a,uint number)
        {
            requested=Current;
            source=a;request=number;shared=true;expires=Time.unscaledTime+39f;
            Vcs.Notify("Requesting squad control from pilot");
        }
        internal static void Handoff(uint number,uint team,uint identity)
        {
            if(!WaitingFor(number))return;
            if(team==0||identity==0){ResetRequest();return;}
            waiting=team;net=identity;expires=Time.unscaledTime+VcsLink.BoardingWindow;
        }

        internal static void ClearSelection(){rows.Clear();selected=0;Carrier=null;ClearInspection();}
        static void ResetRequest(){source=null;requested=null;shared=false;request=waiting=net=0;}
        internal static void Cancel()
        {
            if(waiting==0)VcsTransport.WithdrawClaim(request);
            VcsLink.CancelPassenger(request);
            ResetRequest();
        }
        internal static void Cycle(int direction)
        {
            if(rows.Count<2)return;
            selected=(selected+rows.Count+direction)%rows.Count;
            VcsAudio.Cue(2);
        }
        internal static void Scan()
        {
            var icons=DynamicMap.i?F.Get<List<MapIcon>>(DynamicMap.i,"selectedIcons"):null;
            if(icons==null||icons.Count!=1||!(icons[0] is UnitMapIcon icon)||!icon||!icon.unit||
                icon.unit.disabled||!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||
                icon.unit.HQ.Value!=player.HQ){ClearSelection();return;}
            var unit=icon.unit;
            if(!unit.definition||!unit.persistentID.IsValid){ClearSelection();return;}
            if(unit!=Carrier)ClearSelection();
            Carrier=unit;
            var old=Current;
            Collect(rows,unit,player,null);
            if(rows.Count==0){ClearSelection();return;}
            RefreshInspection();
            int same=old==null?-1:rows.FindIndex(row=>row.Matches(old));
            selected=same>=0?same:Mathf.Max(0,rows.FindIndex(row=>row.Takeable));
        }
        internal static void Take()
        {
            if(Pending||VcsLink.Pending||VcsVehicle.Pending||Current==null)return;
            if(!Current.Takeable)
            {
                if(Current.State==Access.Own){if(DynamicMap.mapMaximized)DynamicMap.i.Minimize();return;}
                Vcs.Notify(Current.State==Access.Park?"Park your aircraft or enter spectator view first.":Current.Name+"   /   "+Current.Status);
                VcsAudio.Cue(3);return;
            }
            if(Current.Live)
            {
                if(Carrier is Aircraft flight&&GameManager.GetLocalPlayer<Player>(out var p)&&
                   VcsTransport.RequestLiveApproval(flight,Current.Live,p))return;
                VcsLink.Take(Current.Live,VcsRules.Leader(Current.Live));return;
            }
            if(!(Carrier is Aircraft a)||!a||!Current.Cargo)return;
            Request(a,Current.Cargo);
        }
        internal static void Request(Aircraft a,MountedUnit c)
        {
            if(!a||!c||Pending||VcsLink.Pending||VcsVehicle.Pending||VcsTransport.RequestClaim(a,c,null))return;
            var station=F.Get<WeaponStation>(c,"weaponStation");
            int index=station?.Weapons?.IndexOf(c)??-1;
            if(index<0||index>ushort.MaxValue||!VcsCabin.Eligible(a,c))
            {Vcs.Notify("The selected squad is no longer aboard.");return;}
            var key=Encoding.UTF8.GetBytes(c.definition.jsonKey);
            if(key.Length<1||key.Length>128)return;
            requested=Current;source=a;request=MapOrderReceipt.NextId();expires=Time.unscaledTime+VcsLink.BoardingWindow;
            VcsCabin.TrackLandingZone(a,c,request);
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write(request);writer.Write(Activation);
            writer.Write(a.persistentID.Id);writer.Write(a.NetId);
            writer.Write(station.Number);writer.Write((ushort)index);writer.Write(key);
            Vcs.Notify("Joining "+c.definition.unitPrefab.GetComponent<Squad>().Spec.Name);
            MapOrderReceipt.Send(stream.ToArray());
        }
        internal static MapOrderReceipt.Result Apply(Player p,INetworkPlayer peer,byte[] b,MapOrderReceipt.Result r)
        {
            r.Requested=1;
            r.Text="The selected team is unavailable.";
            if(b.Length<17||b.Length>144||p?.HQ==null||
                !new PersistentID{Id=BitConverter.ToUInt32(b,5)}.TryGetUnit(out var unit)||
                !(unit is Aircraft a)||!a||a.disabled||!a.IsServer||a.NetId!=BitConverter.ToUInt32(b,9)||
                a.HQ.Value!=p.HQ||a.weaponStations==null||peer!=null&&!SquadNet.VisibleTo(peer,a))return r;
            if(!VcsLink.CanEnter(p))
            {r.Text="Park your aircraft before joining.";return r;}
            int index=BitConverter.ToUInt16(b,14);
            foreach(var station in a.weaponStations)
            {
                if(station==null||station.Number!=b[13]||station.Weapons==null||index>=station.Weapons.Count)continue;
                if(!(station.Weapons[index] is MountedUnit c)||!c||!c.definition||
                    c.definition.jsonKey!=Encoding.UTF8.GetString(b,16,b.Length-16))return r;
                var squad=VcsCabin.Activate(p,a,c,out string reason);
                if(!squad){r.Text=reason??r.Text;return r;}
                VcsLink.ReservePassenger(p,peer,squad,r.Id);
                VcsReceipt.Passenger(r)=squad.Vehicle.persistentID.Id;
                VcsReceipt.PassengerNet(r)=squad.Vehicle.NetId;
                r.Text="Team ready.";r.Accepted=1;return r;
            }
            return r;
        }
        internal static bool Receipt(MapOrderReceipt.Result r)
        {
            VcsCabin.LandingZoneReceipt(r);
            if(request==0||r.Id!=request)return false;
            if(r.Accepted==0||VcsReceipt.Passenger(r)==0||VcsReceipt.PassengerNet(r)==0)
            {ResetRequest();Vcs.Notify(r.Text);VcsAudio.Cue(3);return true;}
            waiting=VcsReceipt.Passenger(r);net=VcsReceipt.PassengerNet(r);
            return true;
        }
        internal static void Tick()
        {
            VcsCabin.UpdateLandingZones();
            if(!Pending)return;
            if((!shared||waiting==0)&&(!source||source.disabled)||Time.unscaledTime>expires)
            {Cancel();Vcs.Notify("Passenger unavailable. Reselect the carrier.");return;}
            if(waiting==0||!new PersistentID{Id=waiting}.TryGetUnit(out var unit)||!unit||
                unit.NetId!=net||!unit.TryGetComponent<Squad>(out var team)||!team.Initialized)return;
            // Either an AI pilot or a human can deploy during the receipt
            // round trip. The grant is bound to the exact persistent/network
            // pair and expires with the host's reservation. Taking the soldier
            // still requires a new authoritative eligibility check.
            if(team.Mode==SquadMode.Carried)
            {if(!source||team.CarrierId!=source.persistentID.Id)return;}
            else if(team.Mode!=SquadMode.Ground&&team.Mode!=SquadMode.Deploying&&
                    team.Mode!=SquadMode.Paradropping)return;
            int leader=VcsRules.Leader(team);
            if(leader<0||VcsLink.Pending)return;
            ResetRequest();VcsLink.Take(team,leader);
        }
    }
}
