using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Assign now, release later through the existing authoritative manifest.
    // One reliable request avoids per-member request limits for dense loads.
    internal static class TeamLandingBatch
    {
        private sealed class Entry{internal bool Fresh;internal uint Id;internal byte Station;internal ushort Index;internal Squad Squad;internal MountedUnit Cargo;}
        internal static byte[] Encode(Aircraft carrier,IEnumerable<Squad> squads,IEnumerable<MountedUnit> cargo,GlobalPosition? point)
        {
            var entries=squads.Select(s=>new Entry{Id=s.Vehicle.persistentID.Id}).ToList();
            foreach(var c in cargo){var station=F.Get<WeaponStation>(c,"weaponStation");int index=station==null?-1:station.Weapons.IndexOf(c);if(index>=0&&index<=ushort.MaxValue)entries.Add(new Entry{Fresh=true,Id=carrier.persistentID.Id,Station=station.Number,Index=(ushort)index});}
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
            {w.Write(!point.HasValue);w.Write(carrier.persistentID.Id);w.Write((ushort)entries.Count);var p=point??default(GlobalPosition);w.Write(p.x);w.Write(p.y);w.Write(p.z);foreach(var e in entries){w.Write(e.Fresh);w.Write(e.Id);w.Write(e.Station);w.Write(e.Index);}return stream.ToArray();}
        }
        private static bool Decode(Player player,byte[] data,out bool clear,out GlobalPosition point,out List<Entry> entries)
        {
            clear=false;point=default(GlobalPosition);entries=new List<Entry>();
            if(player?.HQ==null||player.Aircraft==null||player.Aircraft.disabled||player.Aircraft.HQ.Value!=player.HQ||data==null||data.Length<27||data[0]>1)return false;
            using(var stream=new MemoryStream(data))using(var r=new BinaryReader(stream))
            {
                clear=r.ReadBoolean();if(r.ReadUInt32()!=player.Aircraft.persistentID.Id)return false;
                int count=r.ReadUInt16();if(count<1||count>128||data.Length!=19+8*count)return false;
                float x=r.ReadSingle(),y=r.ReadSingle(),z=r.ReadSingle();if(!Finite(x)||!Finite(y)||!Finite(z))return false;point=new GlobalPosition(x,y,z);
                var fresh=Transport.Fresh(player.Aircraft);var seen=new HashSet<string>();
                for(int i=0;i<count;i++)
                {
                    if(data[19+i*8]>1)return false;
                    var e=new Entry{Fresh=r.ReadBoolean(),Id=r.ReadUInt32(),Station=r.ReadByte(),Index=r.ReadUInt16()};
                    if(!seen.Add(e.Fresh?"F"+e.Station+":"+e.Index:"S"+e.Id))return false;
                    if(e.Fresh)
                    {
                        if(e.Id!=player.Aircraft.persistentID.Id)return false;
                        var station=player.Aircraft.weaponStations.FirstOrDefault(s=>s.Number==e.Station);
                        e.Cargo=station!=null&&e.Index<station.Weapons.Count?station.Weapons[e.Index] as MountedUnit:null;
                        if(e.Cargo==null||!fresh.Contains(e.Cargo)||!ParachutePlan.Capable(e.Cargo.definition.unitPrefab.GetComponent<Squad>()?.Spec))return false;
                    }
                    else
                    {
                        e.Squad=Squad.Live.FirstOrDefault(s=>s!=null&&s.Vehicle.persistentID.Id==e.Id);
                        if(e.Squad==null||e.Squad.Vehicle.disabled||e.Squad.AliveCount==0||e.Squad.Mode!=SquadMode.Carried||e.Squad.CarrierId!=player.Aircraft.persistentID.Id||e.Squad.Vehicle.HQ.Value!=player.HQ||!ParachutePlan.Capable(e.Squad.Spec))return false;
                    }
                    entries.Add(e);
                }
            }
            return true;
        }
        private static bool Finite(float n)=>!float.IsNaN(n)&&!float.IsInfinity(n)&&Mathf.Abs(n)<10000000;
        internal static string Apply(Player player,byte[] data,out bool accepted)
        {
            accepted=false;bool clear;GlobalPosition point;List<Entry> entries;
            if(!Decode(player,data,out clear,out point,out entries))return "LZ assignment rejected: select available airborne teams on your current transport.";
            if(!clear&&!ParachutePlan.LandingZone(point,out point))return "LZ assignment rejected: destination is no longer clear land.";
            foreach(var e in entries){if(e.Fresh)TeamLandingZones.Assign(e.Cargo,clear?(GlobalPosition?)null:point);else TeamLandingZones.Assign(e.Squad,clear?(GlobalPosition?)null:point);}
            if(!clear&&ParachutePlan.For(player.Aircraft).Mode==0)TeamLandingZones.SelectHalo(player.Aircraft);
            accepted=true;SquadCommandUI.InvalidateMap();
            return clear?(entries.Count==1?"One team now uses the aircraft LZ.":entries.Count+" teams now use the aircraft LZ."):
                entries.Count+(entries.Count==1?" team assigned.":" teams assigned.")+" Pick another team or drop the assigned group.";
        }
        internal static void Request(Aircraft a,IEnumerable<Squad> squads,IEnumerable<MountedUnit> cargo,GlobalPosition? point)
        {
            var bytes=Encode(a,squads,cargo,point);var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active){Player player;GameManager.GetLocalPlayer<Player>(out player);bool ok;TransportUI.Notice(Apply(player,bytes,out ok));}
            else net.Client.Send(new InfantryPacket{Kind=25,Data=bytes},Channel.Reliable);
        }
        internal static void Server(INetworkPlayer sender,Player player,byte[] bytes)
        {bool ok;var message=Apply(player,bytes,out ok);if(ok)sender.Send(new InfantryPacket{Kind=26,Data=bytes},Channel.Reliable);sender.Send(new InfantryPacket{Kind=3,Data=System.Text.Encoding.UTF8.GetBytes(message)},Channel.Reliable);}
        internal static void Mirror(byte[] bytes)
        {
            Player player;GameManager.GetLocalPlayer<Player>(out player);bool clear;GlobalPosition point;List<Entry> entries;
            if(!Decode(player,bytes,out clear,out point,out entries))return;
            foreach(var e in entries){if(e.Fresh)TeamLandingZones.Assign(e.Cargo,clear?(GlobalPosition?)null:point);else TeamLandingZones.Assign(e.Squad,clear?(GlobalPosition?)null:point);}
            if(!clear&&ParachutePlan.For(player.Aircraft).Mode==0)TeamLandingZones.SelectHalo(player.Aircraft);
            SquadCommandUI.InvalidateMap();
        }
    }
    internal sealed partial class SquadCommandUI
    {
        private void AirbornePlanningAction(byte action)
        {
            Aircraft aircraft;if(!GameManager.GetLocalAircraft(out aircraft)||aircraft==null)return;
            if(action==14)
            {
                selected.Clear();freshSelected.Clear();
                foreach(var s in Transport.Carried(aircraft))selected.Add(s.Vehicle.persistentID.Id);
                foreach(var c in Transport.Fresh(aircraft))freshSelected.Add(c.GetInstanceID());return;
            }
            var squads=Transport.Carried(aircraft).Where(s=>selected.Contains(s.Vehicle.persistentID.Id)&&ParachutePlan.Capable(s.Spec)).ToArray();
            var cargo=Transport.Fresh(aircraft).Where(c=>freshSelected.Contains(c.GetInstanceID())&&ParachutePlan.Capable(c.definition.unitPrefab.GetComponent<Squad>().Spec)).ToArray();
            if(squads.Length+cargo.Length==0){TransportUI.Notice("Select airborne-capable cargo aboard your transport first.");return;}
            var zone=CommandLandingZones.Active;if(action==12&&zone==null)return;
            TeamLandingBatch.Request(aircraft,squads,cargo,action==13?(GlobalPosition?)null:zone.Point);
        }
    }
}
