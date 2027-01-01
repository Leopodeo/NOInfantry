using System;
using System.Collections.Generic;
using System.IO;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        // Each sender has one cabin mark and one independent faction mark. The flight plan, seat,
        // request ticket and current squad leader do not own this marker.
        sealed class CabinPing
        {
            internal uint Unit,Net,Team,Owner,Target,TargetNet;
            internal bool Universal=>Unit==0;
            internal GlobalPosition Point;
            internal string Name;
            internal bool Mine;
        }
        sealed class FlightPing
        {
            internal Player From;
            internal FactionHQ Side;
            internal Unit Carrier;
            internal CabinPing Mark;
            internal float Next;
            internal byte[] Set,Clear;
            internal readonly List<Player> Sent=new();
        }
        static readonly List<FlightPing> flightPings=new();
        static readonly List<CabinPing> pings=new();
        static readonly List<Player> pingCrew=new();
        static float nextPingSweep;
        internal static int PingCount=>pings.Count;
        internal static GlobalPosition PingPoint(int index)=>pings[index].Point;
        static CabinPing MyPing(bool universal=false)
        {
            foreach(var m in pings)if(m.Mine&&m.Universal==universal)return m;
            return null;
        }
        internal static bool HasTeamPing=>MyPing(true)!=null;
        internal static bool HasMyPing=>MyPing()!=null;
        static void ClearPings(){flightPings.Clear();pings.Clear();pingCrew.Clear();nextPingSweep=0;}
        static byte[] PingMessage(CabinPing m,bool remove)
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Ping);w.Write(m.Unit);w.Write(m.Net);w.Write(m.Team);
            w.Write(m.Point.x);w.Write(m.Point.y);w.Write(m.Point.z);w.Write(m.Name);
            w.Write(m.Owner);w.Write(remove);w.Write(m.Target);w.Write(m.TargetNet);
            return stream.ToArray();
        }
        static void RetirePing(int index)
        {
            var f=flightPings[index];flightPings.RemoveAt(index);
            foreach(var p in f.Sent)if(Reachable(p))SendTo(p,f.Clear);
        }
        static void Passenger(FlightPing f,Player p)
        {
            if(!p||p.HQ!=f.Side||p==f.From)return;
            if(f.Mark.Universal){pingCrew.Add(p);return;}
            var rider=VcsLink.Controlled(Local(p)?null:p.Owner);
            if(rider&&rider.Mode==SquadMode.Carried&&rider.CarrierId==f.Mark.Unit&&
                VcsLink.Controls(p,rider)&&Visible(p,f.Carrier))pingCrew.Add(p);
        }
        static void SharePing(FlightPing f,bool moved)
        {
            // Players joining in flight get each existing mark once. A seat
            // change doesn't broadcast any markers to the rest of the faction.
            pingCrew.Clear();pingCrew.Add(f.From);
            var crew=f.Mark.Universal?null:Operator(f.Carrier);
            if(crew&&crew!=f.From)pingCrew.Add(crew);
            if(f.Carrier is GroundVehicle v)VcsVehicle.RecordCrew(v,pingCrew);
            if(GameManager.GetLocalPlayer<Player>(out var me))Passenger(f,me);
            foreach(var peer in SquadNet.peers)
            {
                var player=SquadNet.ResolvePlayer(peer);
                if(player&&!Local(player))Passenger(f,player);
            }
            for(int i=f.Sent.Count-1;i>=0;i--)
            {
                var old=f.Sent[i];
                if(old&&old.HQ==f.From.HQ&&pingCrew.Contains(old))continue;
                f.Sent.RemoveAt(i);
                if(Reachable(old))SendTo(old,f.Clear);
            }
            foreach(var user in pingCrew)
            {
                if(!user||user.HQ!=f.From.HQ||!Reachable(user))continue;
                if(f.Sent.Contains(user)){if(!moved)continue;}
                else
                {
                    if(f.Mark.Target!=0&&!moved)f.Set=PingMessage(f.Mark,false);
                    f.Sent.Add(user);
                }
                SendTo(user,f.Set);
            }
            pingCrew.Clear();
        }
        static void SweepPings()
        {
            if(Time.unscaledTime<nextPingSweep)return;
            nextPingSweep=Time.unscaledTime+.6f;
            for(int i=flightPings.Count-1;i>=0;i--)
            {
                var f=flightPings[i];var u=f.Carrier;
                if(!Reachable(f.From)||f.From.HQ!=f.Side||f.From.NetId!=f.Mark.Owner||
                   !f.Mark.Universal&&(!u||u.disabled||u.NetId!=f.Mark.Net||u.persistentID.Id!=f.Mark.Unit||u.HQ.Value!=f.Side))
                {RetirePing(i);continue;}
                if(f.Mark.Target!=0)
                {
                    if(!Resolve(f.Mark.Target,f.Mark.TargetNet,out var contact)||contact.NetworkHQ==f.Side)
                    {RetirePing(i);continue;}
                    // Bring late joiners up to date from their own side's report.
                    // Never transmit ground truth after the original observation.
                    if(f.Side.trackingDatabase!=null&&f.Side.trackingDatabase.TryGetValue(contact.persistentID,out var known)&&
                       known!=null&&known.TryGetUnit(out var unit)&&unit==contact)f.Mark.Point=known.GetPosition();
                }
                SharePing(f,false);
            }
        }
        // A shared focus names a reported contact. Each display follows the
        // latest position its own HQ actually knows, even on a remote pilot.
        static void UpdateTeamMarks()
        {
            if(pings.Count==0||!GameManager.GetLocalPlayer<Player>(out var me)||!me||!me.HQ)return;
            foreach(var m in pings)
            {
                if(m.Target==0||me.HQ.trackingDatabase==null||
                    !me.HQ.trackingDatabase.TryGetValue(new PersistentID{Id=m.Target},out var report)||
                    report==null||!report.TryGetUnit(out var unit)||!unit||unit.NetId!=m.TargetNet)continue;
                m.Point=report.GetPosition();
            }
        }
        internal static string ShareFocus(Player p,Squad s,Member caller,Unit target,GlobalPosition mark,out bool ok)
        {
            ok=false;
            if(!Server||!Reachable(p)||!VcsLink.Controls(p,s))return "No squad control";
            FlightPing f=null;
            foreach(var active in flightPings)if(active.From==p&&active.Mark.Universal){f=active;break;}
            if(f!=null&&f.Next>Time.unscaledTime)return "Wait a moment before marking again";
            string message="Point shared with friendlies";
            if(target)
            {
                if(target.NetworkHQ==p.HQ||target.disabled)return "Contact lost";
                message=VcsSquadTactics.Order(p,s,caller,TacticalTask.Designate,target,mark,out ok);
                if(!ok)return message;
                message=s.HoldFire?"Focus shared   /   Holding fire":"Focus shared with friendlies";
            }
            if(f==null){f=new FlightPing{From=p,Side=p.HQ};flightPings.Add(f);}
            f.Mark=new CabinPing{Team=s.Vehicle.persistentID.Id,Point=mark,Name=Callsign(p),Owner=p.NetId,
                Target=target?target.persistentID.Id:0,TargetNet=target?target.NetId:0};
            f.Set=PingMessage(f.Mark,false);f.Clear=PingMessage(f.Mark,true);f.Next=Time.unscaledTime+.2f;
            SharePing(f,true);ok=true;return message;
        }
        internal static Result PingPilot(Player p,Squad s,Unit carrier,byte[] b,Result r)
        {
            if(!Server||!p||!s||!carrier||!s.Vehicle||b.Length!=38||!Reachable(p)||
               s.Mode!=SquadMode.Carried||s.CarrierId!=carrier.persistentID.Id||!VcsLink.Controls(p,s))return r;
            var operatorAt=Operator(carrier);
            if(!operatorAt||operatorAt==p||operatorAt.HQ!=p.HQ||!Reachable(operatorAt)||!Visible(operatorAt,carrier))
                return Reject(r,"No player crew available");
            var point=new GlobalPosition(BitConverter.ToSingle(b,25),BitConverter.ToSingle(b,29),BitConverter.ToSingle(b,33));
            if(!Finite(point.x)||!Finite(point.y)||!Finite(point.z)||!((point-carrier.GlobalPosition()).sqrMagnitude<=60000f*60000f))
                return Reject(r,"Choose a point within 60 km");
            int existing=-1;
            for(int i=0;i<flightPings.Count;i++)if(flightPings[i].From==p&&!flightPings[i].Mark.Universal){existing=i;break;}
            if(existing>=0&&flightPings[existing].Next>Time.unscaledTime)return Reject(r,"Wait a moment before pinging again");
            if(SquadCommandUI.TryMapGround(point,out var ground))point=ground;
            else if(Physics.Raycast(new Vector3(point.ToLocalPosition().x,Datum.LocalSeaY+30000,point.ToLocalPosition().z),
                      Vector3.down,out var hit,60000,PhysicsLayers.WaterMask|PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                point=hit.point.ToGlobalPosition();
            else return Reject(r,"Choose terrain or water");
            if(existing>=0&&flightPings[existing].Carrier!=carrier){RetirePing(existing);existing=-1;}
            var f=existing<0?new FlightPing{From=p,Carrier=carrier,Side=p.HQ}:flightPings[existing];
            f.Mark=new CabinPing{Unit=carrier.persistentID.Id,Net=carrier.NetId,Team=s.Vehicle.persistentID.Id,
                Point=point,Name=Callsign(p),Owner=p.NetId};
            f.Set=PingMessage(f.Mark,false);f.Clear=PingMessage(f.Mark,true);f.Next=Time.unscaledTime+.20f;
            if(existing<0)flightPings.Add(f);
            SharePing(f,true);
            return OK(r,"Shared with cabin   /   MMB on pin to clear");
        }
        internal static Result ClearPilotMark(Player p,INetworkPlayer peer,byte[] b,Result r)
        {
            if(!Server||!Reachable(p)||(peer==null?!Local(p):SquadNet.ResolvePlayer(peer)!=p))return r;
            for(int i=0;i<flightPings.Count;i++)
            {
                var f=flightPings[i];var m=f.Mark;
                if(f.From!=p||m.Owner!=p.NetId||m.Team!=BitConverter.ToUInt32(b,9)||
                    m.Unit!=BitConverter.ToUInt32(b,17)||m.Net!=BitConverter.ToUInt32(b,21))continue;
                RetirePing(i);return OK(r,m.Universal?"Team mark cleared":"Cabin ping cleared");
            }
            return Reject(r,"No matching ping of your own");
        }
        static void ReadPing(BinaryReader reader)
        {
            var ping=new CabinPing{Unit=reader.ReadUInt32(),Net=reader.ReadUInt32(),Team=reader.ReadUInt32(),
                Point=new GlobalPosition(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle()),
                Name=reader.ReadString(),Owner=reader.ReadUInt32()};
            bool remove=reader.ReadBoolean();ping.Target=reader.ReadUInt32();ping.TargetNet=reader.ReadUInt32();
            if(reader.BaseStream.Position!=reader.BaseStream.Length||ping.Team==0||ping.Owner==0||
               !Finite(ping.Point.x)||!Finite(ping.Point.y)||!Finite(ping.Point.z)||
               !GameManager.GetLocalPlayer<Player>(out var me)||!me)return;
            ping.Mine=ping.Owner==me.NetId;
            for(int i=pings.Count-1;i>=0;i--)
            {
                var old=pings[i];
                if(old.Owner==ping.Owner&&old.Universal==ping.Universal&&(!remove||old.Unit==ping.Unit&&old.Net==ping.Net))pings.RemoveAt(i);
            }
            if(remove)return;
            pings.Add(ping);
            if(!ping.Mine&&!GameManager.IsHeadless)
            {
                string detail=!ping.Universal&&new PersistentID{Id=ping.Unit}.TryGetUnit(out var unit)&&unit&&unit.NetId==ping.Net?
                    "   /   "+VectorLabel(ping.Point,unit.transform.position):"";
                if(!ping.Universal)Feedback(ping.Name+"   /   Ping"+detail);
                VcsAudio.Cue(2);
            }
        }
        internal static void RemoveMyPing()=>RemovePin(MyPing());
        internal static void RemoveTeamPing()=>RemovePin(MyPing(true));
        static void RemovePin(CabinPing m)
        {
            if(m==null)return;
            var b=new byte[38];
            BitConverter.GetBytes(MapOrderReceipt.NextId()).CopyTo(b,0);b[4]=VcsJourney.Destination;
            BitConverter.GetBytes(m.Team).CopyTo(b,9);BitConverter.GetBytes(m.Unit).CopyTo(b,17);
            BitConverter.GetBytes(m.Net).CopyTo(b,21);b[37]=VcsJourney.ClearPilotPing;
            VcsOrders.Send(b,m.Universal?"Clear team mark":"Clear cabin ping");
        }
        static bool OverOwnPin(CabinPing m)
        {
            if(!m.Mine||!DynamicMap.mapMaximized||!Project(m.Point,out var anchor))return false;
            var mouse=Input.mousePosition;
            var cursor=new Vector2(mouse.x,Screen.height-mouse.y)/Scale;
            if(m.Target!=0)return (cursor-anchor).sqrMagnitude<400f||
                new Rect(Mathf.Clamp(anchor.x-28.5f,4,Screen.width/Scale-61),anchor.y-34,57,17).Contains(cursor);
            return (cursor-anchor).sqrMagnitude<196f||
                new Rect(Mathf.Clamp(anchor.x-48,4,Screen.width/Scale-100),anchor.y+17,96,19).Contains(cursor);
        }
        internal static bool RemovePingAtCursor()
        {
            if(pings.Count==0||!Input.GetMouseButtonDown(2)||NativeInfantryPage.HasActiveTool||
                NativeInfantryPage.BlocksScreenPoint(Input.mousePosition))return false;
            foreach(var m in pings)
                if(OverOwnPin(m)){RemovePin(m);return true;}
            return false;
        }
        // Eight short corners keep the silhouette open. Use the same focus
        // symbol in the pilot view, infantry optics and on the tactical map.
        static void FocusMark(GlobalPosition mark,bool clear)
        {
            if(Project(mark,out var q))DrawFocusSymbol(q,clear);
        }
        static void DrawFocusSymbol(Vector2 q,bool clear)
        {
            float radius=DynamicMap.mapMaximized?13:20;
            var shade=new Color(0,0,0,.8f);
            for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2)
            {
                var edge=q+new Vector2(x*radius,y*radius);
                float left=edge.x-(x>0?7:0),top=edge.y-(y>0?7:0);
                Fill(new Rect(left-1,edge.y-1,9,4),shade);
                Fill(new Rect(edge.x-1,top-1,4,9),shade);
                Fill(new Rect(left,edge.y,7,2),Gold);
                Fill(new Rect(edge.x,top,2,7),Gold);
            }
            float w=clear?89:57;
            var label=new Rect(Mathf.Clamp(q.x-w*.5f,4,Screen.width/Scale-w-4),q.y-radius-21,w,17);
            Backing(label);Text(label,clear?"MMB CLEAR":"FOCUS",Gold,11,true,TextAnchor.MiddleCenter);
        }
        static void DrawPings()
        {
            foreach(var ping in pings)
            {
                if(ping.Universal)
                {
                    // Avoid drawing over the existing local focus brackets or optical mark.
                    if(!DynamicMap.mapMaximized&&ping.Mine&&ping.Target!=0&&VcsLink.Local)
                    {
                        var team=VcsSquadTactics.Find(VcsLink.Local);
                        if(team!=null&&team.Active&&team.Target&&team.Target.NetId==ping.TargetNet)continue;
                    }
                    if(ping.Target!=0){FocusMark(ping.Point,OverOwnPin(ping));continue;}
                    var label=ping.Mine?(OverOwnPin(ping)?"MMB CLEAR":"YOUR MARK"):Short(ping.Name,13);
                    Marker(ping.Point,label,new Color(.77f,.96f,.53f));
                }
                else Marker(ping.Point,ping.Mine?(OverOwnPin(ping)?"MMB CLEAR":"YOUR PING"):Short(ping.Name,15),Gold);
            }
        }
    }
}
