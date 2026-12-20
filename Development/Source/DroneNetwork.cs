using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirage;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    internal static class DroneNetwork
    {
        internal const byte LaunchKind = 37, OrderKind = 38, StateKind = 39, RackKind = 40;
        private const int MaxOrders=ReconDrones.PerFaction;
        private const byte SettingCommand=254, WaypointCommand=253, GroupStrikeCommand=252, SwarmCommand=251;
        private const int StateRowBytes=85;

        internal static void Request(FactionHQ hq,IEnumerable<uint> selected,GlobalPosition point,bool waypoint=false)
        {
            var ids=SelectedIds(selected);
            if(ids.Length==0)return;
            Send(hq,PointCommand(ids,point,waypoint));
        }

        internal static void RequestStrike(FactionHQ hq,uint drone,uint target) =>
            RequestStrike(hq,new[]{drone},target);

        internal static void RequestStrike(FactionHQ hq,IEnumerable<uint> selected,uint target)
        {
            var ids=SelectedIds(selected);
            if(ids.Length==0)return;
            Send(hq,ids.Length==1?StrikeCommand(ids[0],target):GroupStrike(ids,target));
        }

        internal static void RequestSetting(FactionHQ hq,IEnumerable<uint> selected,byte control,ushort value)
        {
            var ids=SelectedIds(selected);
            if(ids.Length==0)return;
            Send(hq,Setting(ids,control,value));
        }

        internal static void RequestSwarm(FactionHQ hq,IEnumerable<uint> drones,GlobalPosition center,float radius)
        {
            var ids=SelectedIds(drones);
            if(ids.Length<2)return;
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write(SwarmCommand);
                WriteIds(writer,ids);
                WritePoint(writer,center);
                writer.Write(radius);
                Send(hq,stream.ToArray());
            }
        }

        private static uint[] SelectedIds(IEnumerable<uint> selected) =>
            selected.Where(id=>id!=0).Distinct().Take(MaxOrders).ToArray();

        private static void Send(FactionHQ hq,byte[] order)
        {
            if(hq==null||!NetworkManagerNuclearOption.IsLoaded)return;
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active)
                TransportUI.Notice(Apply(hq,order));
            else if(net.Client.Active)
                net.Client.Send(new InfantryPacket{Kind=OrderKind,Data=order},Channel.Reliable);
        }

        private static byte[] PointCommand(uint[] ids,GlobalPosition point,bool waypoint)
        {
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                if(waypoint)writer.Write(WaypointCommand);
                WriteIds(writer,ids);
                WritePoint(writer,point);
                return stream.ToArray();
            }
        }

        internal static byte[] Setting(uint[] ids,byte control,ushort value)
        {
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write(SettingCommand);
                WriteIds(writer,ids);
                writer.Write(control);
                writer.Write(value);
                return stream.ToArray();
            }
        }

        private static byte[] GroupStrike(uint[] ids,uint target)
        {
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write(GroupStrikeCommand);
                WriteIds(writer,ids);
                writer.Write(target);
                return stream.ToArray();
            }
        }

        private static void WriteIds(BinaryWriter writer,uint[] ids)
        {
            writer.Write((byte)ids.Length);
            foreach(uint id in ids)writer.Write(id);
        }

        internal static byte[] StrikeCommand(uint drone,uint target)
        {
            using(var stream=new MemoryStream(9))
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write((byte)0);
                writer.Write(drone);
                writer.Write(target);
                return stream.ToArray();
            }
        }

        internal static string Command(Player player,byte[] data)=>Apply(player?.HQ,data);

        private static string Apply(FactionHQ hq,byte[] data)
        {
            const string unavailable="Recon drone order unavailable.";
            if(hq==null||data==null||data.Length==0)return unavailable;
            byte kind=data[0];
            if(kind==0)
                return data.Length==9?DroneStrike.Assign(hq,BitConverter.ToUInt32(data,1),BitConverter.ToUInt32(data,5)):unavailable;
            bool extended=kind==WaypointCommand||kind==SettingCommand||kind==GroupStrikeCommand||kind==SwarmCommand;
            int header=extended?2:1;
            if(data.Length<header)return unavailable;
            int count=data[header-1];
            int payload=kind==SettingCommand?3:kind==GroupStrikeCommand?4:kind==SwarmCommand?16:12;
            if(count==0||count>MaxOrders||data.Length!=header+count*4+payload)return unavailable;
            using(var stream=new MemoryStream(data))
            using(var reader=new BinaryReader(stream))
            {
                stream.Position=header;
                var ids=new uint[count];
                for(int i=0;i<count;i++)ids[i]=reader.ReadUInt32();
                if(kind==SettingCommand)return DroneFlightProfile.Set(hq,ids,reader.ReadByte(),reader.ReadUInt16());
                if(kind==GroupStrikeCommand)return DroneStrike.Assign(hq,ids,reader.ReadUInt32());
                if(kind==SwarmCommand)return DroneSwarm.Start(hq,ids,ReadPoint(reader),reader.ReadSingle());
                return ReconDrones.Order(hq,ids,ReadPoint(reader),kind==WaypointCommand);
            }
        }

        internal static byte[] Snapshot(FactionHQ hq)
        {
            var drones = ReconDrones.For(hq).Take(MaxOrders).ToArray();
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(hq.NetId);
                writer.Write((byte)drones.Length);
                foreach (var drone in drones)
                {
                    writer.Write(drone.Id);
                    WritePoint(writer, drone.Position);
                    WritePoint(writer, drone.Patrol);
                    writer.Write(drone.Waypoint.HasValue);
                    WritePoint(writer,drone.Waypoint.GetValueOrDefault());
                    writer.Write(drone.Age);
                    writer.Write(drone.Heading);
                    writer.Write(drone.Pitch);
                    writer.Write(drone.Roll);
                    writer.Write(drone.Loiter);
                    writer.Write(drone.Health);
                    writer.Write(drone.StrikeTargetId);
                    WritePoint(writer, drone.StrikePoint);
                    writer.Write(drone.Committing);
                    writer.Write(drone.CruiseHeight);
                    writer.Write(drone.CruiseSpeed);
                    writer.Write((byte)drone.AttackMode);
                    writer.Write(drone.Terminal);
                    writer.Write(drone.StrikeSearch);
                    writer.Write(drone.StrikeReposition);
                    writer.Write((byte)drone.ReleaseStyle);
                    writer.Write((byte)UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(drone.Speed),0,180));
                }
                return stream.ToArray();
            }
        }

        private static readonly HashSet<Aircraft> usedCarriers = new HashSet<Aircraft>();

        internal static void SyncRack(Aircraft aircraft, WeaponStation station)
        {
            if (aircraft.HQ.Value is not FactionHQ hq) return;
            usedCarriers.Add(aircraft);
            SquadNet.BroadcastFaction(hq, RackKind, EncodeRack(aircraft, station));
        }

        private static byte[] EncodeRack(Aircraft aircraft, WeaponStation station)
        {
            var racks = station.Weapons.OfType<ReconDroneRack>().Where(r => r != null).ToArray();
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(aircraft.persistentID.Id);
                writer.Write(station.Number);
                writer.Write((byte)racks.Length);
                foreach (var rack in racks) writer.Write((byte)rack.ammo);
                return stream.ToArray();
            }
        }

        internal static void ShareUsedRacks(INetworkPlayer receiver, FactionHQ faction)
        {
            usedCarriers.RemoveWhere(carrier => carrier == null || carrier.disabled);
            foreach (var carrier in usedCarriers)
            {
                if (carrier.HQ.Value != faction) continue;
                foreach (var station in carrier.weaponStations)
                    if (ReconDroneRack.IsStore(station.WeaponInfo))
                        receiver.Send(new InfantryPacket { Kind = RackKind, Data = EncodeRack(carrier, station) }, Channel.Reliable);
            }
        }

        internal static void Reset() => usedCarriers.Clear();

        internal static void ReceiveRack(byte[] data)
        {
            if (data.Length < 7 || data[5] == 0 || data[5] > 4 || data.Length != 6 + data[5] ||
                !GameManager.GetLocalPlayer<Player>(out var player) || player?.HQ == null ||
                !new PersistentID { Id = BitConverter.ToUInt32(data, 0) }.TryGetUnit(out var unit) ||
                unit is not Aircraft aircraft || aircraft.HQ.Value != player.HQ || data[4] >= aircraft.weaponStations.Count)
                return;
            var station = aircraft.weaponStations[data[4]];
            if (!ReconDroneRack.IsStore(station.WeaponInfo)) return;
            var racks = station.Weapons.OfType<ReconDroneRack>().Where(r => r != null).ToArray();
            if (racks.Length != data[5]) return;
            for (int i = 0; i < racks.Length; i++) if (data[6 + i] > racks[i].GetFullAmmo()) return;
            for (int i = 0; i < racks.Length; i++) racks[i].ammo = data[6 + i];
            station.AccountAmmo();
            station.Updated();
        }

        internal static bool Decode(byte[] data, FactionHQ hq, out DroneFlight[] drones)
        {
            drones = Array.Empty<DroneFlight>();
            if (hq == null || data.Length < 5 || data[4] > MaxOrders || data.Length != 5 + data[4] * StateRowBytes) return false;
            using (var stream = new MemoryStream(data))
            using (var reader = new BinaryReader(stream))
            {
                if (reader.ReadUInt32() != hq.NetId) return false;
                var parsed = new DroneFlight[reader.ReadByte()];
                var ids = new HashSet<uint>();
                for (int i = 0; i < parsed.Length; i++)
                {
                    var drone = new DroneFlight {
                        Id=reader.ReadUInt32(),Position=ReadPoint(reader),Patrol=ReadPoint(reader)
                    };
                    bool navigating=reader.ReadBoolean();
                    var waypoint=ReadPoint(reader);
                    if(navigating)drone.Waypoint=waypoint;
                    drone.Age=reader.ReadSingle();
                    drone.Heading=reader.ReadSingle();
                    drone.Pitch=reader.ReadSingle();
                    drone.Roll=reader.ReadSingle();
                    drone.Loiter=reader.ReadBoolean();
                    drone.Health=reader.ReadByte();
                    drone.StrikeTargetId = reader.ReadUInt32();
                    drone.StrikePoint = ReadPoint(reader);
                    drone.StrikeAge = reader.ReadBoolean() ? 1f : 0f;
                    drone.CruiseHeight=reader.ReadUInt16();
                    drone.CruiseSpeed=reader.ReadByte();
                    drone.AttackMode=(DroneAttackMode)reader.ReadByte();
                    drone.Terminal=reader.ReadBoolean();
                    drone.StrikeSearch=reader.ReadBoolean();
                    drone.StrikeReposition=reader.ReadBoolean();
                    drone.ReleaseStyle=(DroneReleaseStyle)reader.ReadByte();
                    drone.Speed=reader.ReadByte();
                    if (!DroneFlightProfile.ValidHeight(drone.CruiseHeight)||!DroneFlightProfile.ValidSpeed(drone.CruiseSpeed)||
                        !DroneFlightProfile.ValidMode((byte)drone.AttackMode)||drone.Speed>180||drone.ReleaseStyle>DroneReleaseStyle.Pallet||
                        ((drone.Committing||drone.Terminal||drone.StrikeSearch||drone.StrikeReposition) && drone.StrikeTargetId == 0) || !FinitePoint(drone.StrikePoint) ||
                        drone.Id == 0 || drone.Health>100 || !ids.Add(drone.Id) ||
                        !(drone.Age >= 0 && drone.Age <= DroneFlight.Duration + 1f) ||
                        !(drone.Heading >= 0 && drone.Heading <= 360f) ||
                        !(drone.Pitch >= -90f && drone.Pitch <= 90f) ||
                        !(drone.Roll >= -90f && drone.Roll <= 90f) ||
                        !FinitePoint(drone.Position) || !FinitePoint(drone.Patrol) || !FinitePoint(waypoint) ||
                        (drone.StrikeReposition&&(drone.Committing||drone.StrikeSearch))||
                        navigating&&(drone.StrikeTargetId!=0||drone.Loiter))
                        return false;
                    parsed[i] = drone;
                }
                drones = parsed;
                return true;
            }
        }

        internal static void Receive(byte[] data)
        {
            if (GameManager.GetLocalPlayer<Player>(out var player) && Decode(data, player.HQ, out var drones))
                ReconDrones.Mirror(drones, player.HQ);
        }

        private static bool FinitePoint(GlobalPosition point) =>
            Math.Abs(point.x) < 140000 && Math.Abs(point.y) < 25000 && Math.Abs(point.z) < 140000;
        private static void WritePoint(BinaryWriter writer, GlobalPosition point)
        { writer.Write(point.x); writer.Write(point.y); writer.Write(point.z); }
        private static GlobalPosition ReadPoint(BinaryReader reader) =>
            new GlobalPosition(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }
}
