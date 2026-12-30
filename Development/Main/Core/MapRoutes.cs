using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Ordered movement through the existing ground mover/native road planner.
    // This is not a second locomotion AI or a mission-file format.
    internal static class MapRoutes
    {
        private sealed class Plan{internal readonly List<GlobalPosition> Points=new List<GlobalPosition>();internal int Index;}
        private static readonly Dictionary<Squad,Plan> plans=new Dictionary<Squad,Plan>();
        private static readonly Dictionary<uint,GlobalPosition[]> mirrored=new Dictionary<uint,GlobalPosition[]>();
        private static readonly Dictionary<INetworkPlayer,float> snapshots=new Dictionary<INetworkPlayer,float>();
        private static Squad issuing;
        private static float nextPrune;
        internal static void Reset(){plans.Clear();mirrored.Clear();snapshots.Clear();issuing=null;nextPrune=0;}
        internal static void Maintenance()
        {
            if(plans.Count==0||Time.time<nextPrune)return;nextPrune=Time.time+2f;
            foreach(var s in plans.Keys.ToArray())if(s==null||s.Vehicle==null)plans.Remove(s);else if(s.Vehicle.disabled)Clear(s);
        }
        internal static GlobalPosition[] Pending(Squad s)
        {Plan p;GlobalPosition[] result;return s.Server?(plans.TryGetValue(s,out p)?p.Points.Skip(p.Index).ToArray():new GlobalPosition[0]):mirrored.TryGetValue(s.Vehicle.persistentID.Id,out result)?result:new GlobalPosition[0];}
        internal static int Count(Squad s){Plan p;GlobalPosition[] result;return s.Server?(plans.TryGetValue(s,out p)?p.Points.Count-p.Index:0):mirrored.TryGetValue(s.Vehicle.persistentID.Id,out result)?result.Length:0;}
        internal static void Clear(Squad s)
        {if(s==null)return;bool removed=plans.Remove(s);mirrored.Remove(s.Vehicle.persistentID.Id);if(removed&&s.Server)Publish(s);}
        internal static void ManualOrder(Squad s){if(issuing!=s)Clear(s);}
        private static bool Issue(Squad s,Plan p)
        {
            issuing=s;
            try
            {
                // Commit the same pavement to the map queue and the movement
                // controller. A route cannot advance if the pin stays on a roof.
                var goal=UrbanShelter.StreetOrder(s,p.Points[p.Index]);
                if(!GroundMovement.SetDestination(s,goal,true))return false;
                p.Points[p.Index]=goal;
                return true;
            }
            finally{issuing=null;}
        }
        internal static void Restore(Squad s,GlobalPosition[] points)
        {
            if(points==null||points.Length==0)return;
            var plan=new Plan();plan.Points.AddRange(points);
            if(!Issue(s,plan))return;
            plans[s]=plan;Publish(s);
        }
        internal static void Tick(Squad s)
        {
            Plan p;if(!plans.TryGetValue(s,out p))return;
            if(s.Vehicle.disabled||s.Mode!=SquadMode.Ground){Clear(s);return;}
            // Board saved this route for dismount. Reaching a rally next to an
            // old waypoint must not advance the old plan and cancel the pickup.
            if(s.GroundPickupCarrier!=null||s.HasDestination||s.BlockedRetryAt>0)return;
            var delta=p.Points[p.Index].ToLocalPosition()-s.transform.position;delta.y=0;if(delta.magnitude>1.2f)return;
            if(++p.Index>=p.Points.Count){Clear(s);return;}
            if(!Issue(s,p)){Clear(s);return;}Publish(s);
        }
        internal static byte[] Encode(IEnumerable<uint> ids,GlobalPosition point,bool append)
        {var list=ids.Distinct().Take(256).ToArray();using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream)){writer.Write(append);writer.Write(point.x);writer.Write(point.y);writer.Write(point.z);writer.Write((ushort)list.Length);foreach(uint id in list)writer.Write(id);return stream.ToArray();}}
        private static bool Finite(float f)=>!float.IsNaN(f)&&!float.IsInfinity(f)&&Mathf.Abs(f)<10000000f;
        internal static string Apply(Player player,byte[] data)
            =>Apply(player,data,out _);
        internal static string Apply(Player player,byte[] data,out int accepted)
        {
            accepted=0;
            if(player?.HQ==null||data==null||data.Length<19||data[0]>1)return "Map route request invalid.";
            bool append=data[0]!=0;var requested=new GlobalPosition(BitConverter.ToSingle(data,1),BitConverter.ToSingle(data,5),BitConverter.ToSingle(data,9));int count=BitConverter.ToUInt16(data,13);
            if(count<1||count>256||data.Length!=15+count*4||!Finite(requested.x)||!Finite(requested.y)||!Finite(requested.z))return "Map route request invalid.";
            GlobalPosition ground;if(!SquadCommandUI.TryMapGround(requested,out ground))return "Choose supported land for a waypoint.";
            var ids=new HashSet<uint>();for(int i=0;i<count;i++)ids.Add(BitConverter.ToUInt32(data,15+i*4));
            var units=Squad.Live.Where(s=>s!=null&&ids.Contains(s.Vehicle.persistentID.Id)&&s.Server&&s.Mode==SquadMode.Ground&&!s.Vehicle.disabled&&SquadOwnership.CanCommand(s,player)&&s.AliveCount>0).OrderBy(s=>s.Vehicle.persistentID.Id).ToArray();
            int full=0;
            for(int i=0;i<units.Length;i++)
            {
                var s=units[i];var point=ground;
                if(units.Length>1){float angle=i*2.399963f,radius=28f*Mathf.Sqrt(i);GlobalPosition separated;if(SquadCommandUI.TryMapGround(ground+new Vector3(Mathf.Cos(angle)*radius,0,Mathf.Sin(angle)*radius),out separated))point=separated;}
                // A new player order supersedes a temporary pickup. Never queue
                // behind a rally that disappears as soon as boarding starts.
                bool extend=append&&s.GroundPickupCarrier==null;
                Plan p;bool existing=extend&&plans.TryGetValue(s,out p);if(!existing)p=new Plan();else p=plans[s];
                if(p.Points.Count-p.Index>=16){full++;continue;}
                bool start=!existing;
                if(start&&extend&&s.HasDestination){p.Points.Add(s.Destination);start=false;}
                if(p.Index>0){p.Points.RemoveRange(0,p.Index);p.Index=0;}
                p.Points.Add(point);plans[s]=p;
                if(start&&!Issue(s,p)){Clear(s);continue;}
                s.AutonomousObjectives=false;accepted++;Publish(s);
            }
            if(accepted==0&&full==0)return "No selected squad can take that route. Check squad ownership and status.";
            return (append?"Waypoint queued for ":"Move ordered for ")+accepted+(accepted==1?" squad.":" squads.")+
                (full==0?"":full==1?" One route already has 16 points.":" "+full+" routes already have 16 points.");
        }
        internal static void Request(IEnumerable<Squad> squads,GlobalPosition point,bool append)
        {
            var data=Encode(squads.Select(s=>s.Vehicle.persistentID.Id),point,append);var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active){Player player;GameManager.GetLocalPlayer<Player>(out player);TransportUI.Notice(Apply(player,data));}
            else net.Client.Send(new InfantryPacket{Kind=22,Data=data},Channel.Reliable);
        }
        private static byte[] State(Squad s)
        {var points=Pending(s);using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream)){writer.Write(s.Vehicle.persistentID.Id);writer.Write((byte)points.Length);foreach(var p in points){writer.Write(p.x);writer.Write(p.y);writer.Write(p.z);}return stream.ToArray();}}
        private static void Publish(Squad s){SquadNet.BroadcastFaction(s.Vehicle.HQ.Value as FactionHQ,23,State(s));}
        internal static void Mirror(byte[] data)
        {
            if(data==null||data.Length<5||data[4]>16||data.Length!=5+data[4]*12)return;
            uint id=BitConverter.ToUInt32(data,0);var points=new GlobalPosition[data[4]];
            for(int i=0;i<points.Length;i++){int at=5+i*12;var p=new GlobalPosition(BitConverter.ToSingle(data,at),BitConverter.ToSingle(data,at+4),BitConverter.ToSingle(data,at+8));if(!Finite(p.x)||!Finite(p.y)||!Finite(p.z))return;points[i]=p;}
            Unit unit;Player player;if(!new PersistentID{Id=id}.TryGetUnit(out unit)||unit==null||!GameManager.GetLocalPlayer<Player>(out player)||player?.HQ==null||unit.HQ.Value!=player.HQ)return;
            if(points.Length==0)mirrored.Remove(id);else mirrored[id]=points;
        }
        internal static void RequestSnapshot()
        {var net=NetworkManagerNuclearOption.i;if(net==null||net.Server==null||net.Server.Active||net.Client==null||!net.Client.Active)return;net.Client.Send(new InfantryPacket{Kind=24,Data=new byte[0]},Channel.Reliable);}
        internal static void Snapshot(INetworkPlayer peer,Player player)
        {
            if(player?.HQ==null)return;float until;if(snapshots.TryGetValue(peer,out until)&&Time.unscaledTime<until)return;snapshots[peer]=Time.unscaledTime+1f;
            foreach(var s in plans.Keys.ToArray())if(s!=null&&s.Vehicle.HQ.Value==player.HQ)peer.Send(new InfantryPacket{Kind=23,Data=State(s)},Channel.Reliable);
        }
    }
}
