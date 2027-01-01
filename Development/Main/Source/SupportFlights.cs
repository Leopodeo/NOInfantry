using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsRecon
    {
        const byte InspectFlights=190,ReplyFlight=SupportBrief.Reply;
        internal const byte FlightReport=191,PilotReport=SupportBrief.Report;
        const int ListLimit=96,StoreLimit=64;
        static uint invitation;
        sealed class DeskRate { internal float ListAt,ReplyAt; }
        static ConditionalWeakTable<INetworkPlayer,DeskRate> deskRates=new();

        static bool Here(Player p)=>p&&GameManager.GetLocalPlayer<Player>(out var me)&&p==me;
        static string Short(string text,int limit)
        {
            if(string.IsNullOrEmpty(text))return "";
            text=text.Replace('\r',' ').Replace('\n',' ').Trim();
            if(text.Length<=limit)return text;
            int n=char.IsHighSurrogate(text[limit-2])?limit-2:limit-1;
            return text.Substring(0,n)+"…";
        }
        static string NameOf(Player p)=>p?Short(p.GetDisplayName(PlayerNameContext.Other),24):"AI";
        static bool HumanPilot(Aircraft a,Player crew)
        {
            if(!crew||!SquadNet.Controls(crew,a)||!a.weaponManager||a.weaponStations==null||
               a.HasEjected()||OtherTask(a))return false;
            bool local=Here(crew);
            var peer=local?null:crew.Owner;
            if(!local&&!SquadNet.Authenticated(peer,crew))return false;
            return !VcsLink.Controlled(peer)&&!VcsVehicle.Operating(peer);
        }
        // Only a pilot actually flying the advertised aircraft may answer.
        // Querying does not book an aircraft or alter its AI orders.
        [HarmonyPrefix,HarmonyPriority(Priority.Last),HarmonyPatch(typeof(SquadNet),"ServerMessage")]
        static bool SupportMessage(INetworkPlayer __0,InfantryPacket __1)
        {
            var kind=__1.Kind;
            if(kind!=InspectFlights&&kind!=ReplyFlight)return true;
            if(__0==null||!SquadNet.peers.Contains(__0)||!MissionManager.IsRunning||
               kind==InspectFlights&&!VcsEquipmentSync.Compatible(__0)||__1.Data==null||__1.Data.Length!=(kind==InspectFlights?28:13))return false;
            var rate=deskRates.GetValue(__0,_=>new DeskRate());
            float now=Time.unscaledTime;
            if(kind==InspectFlights)
            {
                if(now<rate.ListAt)return false;
                rate.ListAt=now+.65f;
            }
            else
            {
                if(now<rate.ReplyAt)return false;
                rate.ReplyAt=now+.25f;
            }
            var p=SquadNet.ResolvePlayer(__0);
            if(!p||!p.HQ)return false;
            if(kind==InspectFlights)SendFlights(p,__0,__1.Data);
            else PilotReply(p,__1.Data);
            return false;
        }
        static bool ToHost(byte kind,byte[] data)
        {
            if(!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||
               !GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ)return false;
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active)
            {
                if(kind==InspectFlights)SendFlights(p,null,data);
                else PilotReply(p,data);
            }
            else if(net.Client.Active)
            {
                try{net.Client.Send(new InfantryPacket{Kind=kind,Data=data},Channel.Reliable);}
                catch(InvalidOperationException){return false;}
            }
            else return false;
            return true;
        }

        static bool AvailableFlight(Aircraft a,Squad s,INetworkPlayer peer,Vector3 centre,out float dist,out bool dedicated)
        {
            dist=0;dedicated=false;
            if(!a||!a.IsServer||a.disabled||!a.definition||a.NetworkHQ!=s.Vehicle.NetworkHQ||
               a.NetId==0||a.persistentID.Id==0||Assigned(a)||ReconDroneAirframe.Is(a)||
               peer!=null&&!SquadNet.VisibleTo(peer,a))return false;
            dist=(a.transform.position-centre).sqrMagnitude;
            dedicated=!a.Player&&VcsDeployment.SupportPriority(s,a);
            if(!BetterFlight(a,dedicated,dedicated,dist,float.PositiveInfinity))return false;
            return a.Player?HumanPilot(a,a.Player):Eligible(a,null,out _,out _);
        }
        static void SendFlights(Player p,INetworkPlayer peer,byte[] b)
        {
            if(!new PersistentID{Id=BitConverter.ToUInt32(b,4)}.TryGetUnit(out var unit)||
                !unit||unit.disabled||unit.NetId!=BitConverter.ToUInt32(b,8)||unit.NetworkHQ!=p.HQ||
                !unit.TryGetComponent<Squad>(out var s)||!s.Server||!s.Initialized||s.Mode!=SquadMode.Ground||
                !VcsLink.Controls(p,s)||VcsLink.Assignment(s)!=BitConverter.ToUInt32(b,12)||
                peer!=null&&!SquadNet.VisibleTo(peer,unit))return;
            float x=BitConverter.ToSingle(b,16),y=BitConverter.ToSingle(b,20),z=BitConverter.ToSingle(b,24);
            if(!TacticalRules.Finite(x)||!TacticalRules.Finite(y)||!TacticalRules.Finite(z))return;
            var centre=new GlobalPosition(x,y,z).ToLocalPosition();
            if((centre-unit.transform.position).sqrMagnitude>6000*6000)centre=unit.transform.position;
            var ready=new List<(int rank,float distance,Aircraft plane)>();
            foreach(var id in p.HQ.factionUnits)
            {
                if(!id.TryGetUnit(out var u)||u is not Aircraft a||
                   !AvailableFlight(a,s,peer,centre,out var distance,out var dedicated)||a.Player==p)continue;
                ready.Add((a.Player?0:dedicated?1:2,distance,a));
            }
            ready.Sort((x,y)=>x.rank!=y.rank?x.rank-y.rank:x.distance.CompareTo(y.distance));
            var options=new List<SupportStores.Option>();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(b,0,16);w.Write((byte)0);
            byte count=0;
            foreach(var row in ready)
            {
                var a=row.plane;
                SupportStores.List(a,options);
                if(options.Count==0)continue;
                long start=stream.Position;
                w.Write(a.persistentID.Id);w.Write(a.NetId);w.Write(a.Player?a.Player.NetId:0u);
                w.Write(Mathf.Sqrt(row.distance));w.Write(row.rank==1);w.Write(NameOf(a.Player));
                int total=Math.Min(StoreLimit,options.Count);
                w.Write((byte)total);
                for(int i=0;i<total;i++)
                {
                    var item=options[i];
                    w.Write(item.Index);w.Write(item.Key);w.Write(item.Ammo);w.Write(Short(item.Name,32));
                }
                // Respect the mod channel's packet bound on large maps.
                if(stream.Length>23000){stream.SetLength(start);break;}
                if(++count==ListLimit)break;
            }
            stream.Position=16;w.Write(count);
            if(peer==null)ReceiveFlights(stream.ToArray());
            else SquadNet.SendAuthenticated(peer,FlightReport,stream.ToArray());
        }

        static bool StoreRemaining(Request r)=>r.Aircraft&&SupportStores.Available(r.Aircraft,r.WeaponIndex)&&
            SupportStores.Key(r.Aircraft,r.WeaponIndex)==r.WeaponKey;
        static string RouteFlights(Request root,List<Unit> tracks,byte[] b,int offset,out bool ok)
        {
            ok=false;
            var chosen=new List<Request>();
            int alerts=0,ai=0;
            int requested=b[b.Length-1];
            string issue="Flight changed or already assigned";
            for(int i=0;i<requested;i++,offset+=TacticalRules.FlightRecord)
            {
                if(!new PersistentID{Id=BitConverter.ToUInt32(b,offset)}.TryGetUnit(out var u)||u is not Aircraft a||!a||
                   a.NetId!=BitConverter.ToUInt32(b,offset+4)||(a.Player?a.Player.NetId:0u)!=BitConverter.ToUInt32(b,offset+8)||
                   a.Player==root.Customer)continue;
                var origin=root.Area;
                if(!root.AreaCall&&(tracks.Count==0||!root.Side.TryGetKnownPosition(tracks[0],out origin)))continue;
                if(!AvailableFlight(a,root.Caller,root.Peer,origin.ToLocalPosition(),out _,out _))continue;
                int station=BitConverter.ToInt32(b,offset+12);
                uint key=BitConverter.ToUInt32(b,offset+16);
                if(!SupportStores.Valid(a,station)||SupportStores.Key(a,station)!=key)
                {issue="Requested weapon no longer available";continue;}
                var r=new Request{Side=root.Side,Caller=root.Caller,Customer=root.Customer,Peer=root.Peer,
                    Lease=root.Lease,Order=root.Order,AreaCall=root.AreaCall,Area=root.Area,
                    Pinned=true,Bound=a,Human=a.Player,Crew=a.Player,WeaponIndex=station,WeaponKey=key};
                if(r.Human)
                {
                    if(++invitation==0)++invitation;
                    r.Ticket=invitation;r.Offered=true;r.Aircraft=a;r.Expires=Time.time+30f;
                    if(!r.AreaCall)
                    {
                        r.Selections=new List<Unit>(tracks);
                        if(!RefreshTracks(r)){issue="No reported target remains";continue;}
                    }
                    sorties.Add(a,r);alerts++;
                }
                else
                {
                    string result=Dispatch(r,new List<Unit>(tracks),out bool assigned);
                    if(!assigned&&r.AreaCall)result=Search(r,out assigned);
                    if(!assigned)
                    {
                        issue=result.StartsWith("No available AI",StringComparison.Ordinal)
                            ?"Aircraft cannot engage this contact":result;
                        continue;
                    }
                    ai++;
                }
                chosen.Add(r);
            }
            if(chosen.Count==0)return issue;
            ok=true;
            cooldowns[root.Caller]=Time.time+(ai>0?45f:5f);
            foreach(var r in chosen)SendSupport(r);
            string summary=ai>0?ai+" AI assigned":"";
            if(alerts>0)summary+=(ai>0?"   /   ":"")+alerts+(alerts==1?" pilot invited":" pilots invited");
            if(chosen.Count!=requested)summary+="   /   "+(requested-chosen.Count)+" unavailable";
            return summary;
        }
    }
}
