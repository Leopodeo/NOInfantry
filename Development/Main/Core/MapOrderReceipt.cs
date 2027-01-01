using System;
using System.IO;
using System.Linq;
using Mirage;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    // The request ID ties the result to the action that opened the feedback
    // slot. Generic HUD notices cannot acknowledge a command in this panel.
    internal static class MapOrderReceipt
    {
        internal const byte RequestKind=41, ReceiptKind=42;
        internal const byte ClearFire=21;
        private const byte SupplyPoint=26, ClearSupplyPoint=27, ReleaseSupply=28, ReleaseSupplyAtContact=29;
        internal const byte EmbarkTransport=22,DismountTransport=23,AutoDismountOn=24,AutoDismountOff=25,EmbarkAircraft=30;

        internal static byte[] BoardTransport(uint id,uint carrier,uint[] squads)
        {
            var payload=Ground(id,EmbarkTransport,squads);
            return payload.Concat(BitConverter.GetBytes(carrier)).ToArray();
        }
        internal static byte[] BoardAircraft(uint id,uint carrier,uint[] squads)
        {
            return Ground(id,EmbarkAircraft,squads).Concat(BitConverter.GetBytes(carrier)).ToArray();
        }
        private const int MaxCrews=128;
        private static uint sequence;
        internal static uint NextId()
        {
            if(++sequence==0)++sequence;
            return sequence;
        }
        internal enum State { Pending, Applied, Partial, Rejected, Unconfirmed, Cancelled }
        internal struct Result
        {
            internal uint Id;
            internal int Accepted, Requested;
            internal string Text;
            internal State Status => Accepted==0?State.Rejected:Accepted<Requested?State.Partial:State.Applied;
        }

        internal static Result Cooldown(byte[] request) => new Result
        {
            Id=BitConverter.ToUInt32(request,0),
            Text="Order sent too quickly after the previous command. Try again."
        };

        internal static byte[] Ground(uint id,byte action,uint[] units)
        {
            units=units.Distinct().Take(MaxCrews).ToArray();
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write(id);writer.Write(action);writer.Write((byte)units.Length);
                foreach(var unit in units)writer.Write(unit);
                return stream.ToArray();
            }
        }

        internal static byte[] Fire(uint id,byte[] mission)=>MapPoint(id,2,mission);
        internal static byte[] Route(uint id,Squad[] squads,GlobalPosition point,bool append)=>
            MapPoint(id,3,MapRoutes.Encode(squads.Select(s=>s.Vehicle.persistentID.Id).Take(MaxCrews),point,append));

        internal static byte[] Supply(uint id,GlobalPosition? point)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write(id);
            writer.Write(point.HasValue?SupplyPoint:ClearSupplyPoint);
            if(point.HasValue)SupplyGlideDelivery.WritePoint(writer,point.Value);
            return stream.ToArray();
        }
        internal static byte[] SupplyRelease(uint id,uint aircraft,byte station,GlobalPosition point,bool fromContact=false)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write(id);
            writer.Write(fromContact?ReleaseSupplyAtContact:ReleaseSupply);
            writer.Write(aircraft);
            writer.Write(station);
            SupplyGlideDelivery.WritePoint(writer,point);
            return stream.ToArray();
        }

        private static byte[] MapPoint(uint id,byte action,byte[] mission)
        {
            var bytes=new byte[5+mission.Length];
            Array.Copy(BitConverter.GetBytes(id),bytes,4);
            bytes[4]=action;
            Array.Copy(mission,0,bytes,5,mission.Length);
            return bytes;
        }

        internal static Result Apply(Player player,byte[] bytes)
        {
            var result=new Result{Text="Order unavailable."};
            if(bytes==null||bytes.Length<5)return result;
            result.Id=BitConverter.ToUInt32(bytes,0);
            if(result.Id==0||player?.HQ==null||!MissionManager.IsRunning)return result;
            byte action=bytes[4];
            if(action==ReleaseSupply||action==ReleaseSupplyAtContact)
            {
                if(bytes.Length!=22||!SquadNet.Controls(player,player.Aircraft)||
                    player.Aircraft.persistentID.Id!=BitConverter.ToUInt32(bytes,5))return result;
                using var reader=new BinaryReader(new MemoryStream(bytes,10,12));
                result.Requested=1;
                result.Text=SupplyGlideStore.QueueLaunch(player.Aircraft,bytes[9],SupplyGlideDelivery.ReadPoint(reader),out bool queued,action==ReleaseSupplyAtContact);
                result.Accepted=queued?1:0;
                return result;
            }
            if(action==SupplyPoint||action==ClearSupplyPoint)
            {
                if(bytes.Length!=(action==SupplyPoint?17:5)||!SquadNet.Controls(player,player.Aircraft))return result;
                using var reader=new BinaryReader(new MemoryStream(bytes,5,bytes.Length-5));
                GlobalPosition? mark=action==SupplyPoint?SupplyGlideDelivery.ReadPoint(reader):null;
                result.Requested=1;
                result.Text=SupplyGlideDelivery.SetPoint(player.Aircraft,mark,out bool applied);
                result.Accepted=applied?1:0;
                return result;
            }
            if(action==2)
            {
                if(bytes.Length<27||bytes[5]==0||bytes[5]>MaxCrews||bytes.Length!=23+4*bytes[5])return result;
                result.Requested=bytes[5];
                result.Text=IndirectFire.Apply(player,bytes.Skip(5).ToArray(),out result.Accepted);
                return result;
            }
            if(action==3)
            {
                if(bytes.Length<24)return result;
                int count=BitConverter.ToUInt16(bytes,18);
                if(count<1||count>MaxCrews||bytes.Length!=20+4*count)return result;
                result.Requested=count;
                result.Text=MapRoutes.Apply(player,bytes.Skip(5).ToArray(),out result.Accepted);
                return result;
            }
            if(action==EmbarkAircraft)
            {
                if(bytes.Length<14||bytes[5]==0||bytes[5]>MaxCrews||bytes.Length!=10+4*bytes[5])return result;
                var squads=new System.Collections.Generic.HashSet<uint>();
                for(int offset=6;offset<bytes.Length-4;offset+=4)squads.Add(BitConverter.ToUInt32(bytes,offset));
                result.Requested=squads.Count;
                result.Text=AircraftBoardingOrder.Apply(player,BitConverter.ToUInt32(bytes,bytes.Length-4),squads,out result.Accepted);
                return result;
            }
            if(action>=EmbarkTransport&&action<=AutoDismountOff)
            {
                int size=action==EmbarkTransport?4:0;
                if(bytes.Length<10+size||bytes[5]==0||bytes[5]>MaxCrews||bytes.Length!=6+4*bytes[5]+size)return result;
                var transports=new System.Collections.Generic.HashSet<uint>();
                for(int offset=6;offset<bytes.Length-size;offset+=4)transports.Add(BitConverter.ToUInt32(bytes,offset));
                result.Requested=transports.Count;
                result.Text=GroundTransport.ApplyOrder(player,action,transports,
                    size==0?0:BitConverter.ToUInt32(bytes,bytes.Length-4),out result.Accepted);
                return result;
            }
            if(action!=0&&action!=1&&action!=6&&action!=7&&action!=15&&action!=16&&action!=ClearFire||bytes.Length<10||bytes[5]==0||
                bytes[5]>MaxCrews||bytes.Length!=6+4*bytes[5])return result;
            var ids=new System.Collections.Generic.HashSet<uint>();
            for(int offset=6;offset<bytes.Length;offset+=4)ids.Add(BitConverter.ToUInt32(bytes,offset));
            result.Requested=ids.Count;
            bool engagement=action==15||action==16;
            foreach(var squad in Squad.Live)
            {
                // A reliable fire order can cross the same tick as boarding or
                // dismount. Only stance updates travel with a moving squad.
                if(squad==null||!squad.Initialized||!squad.Server||!engagement&&squad.Mode!=SquadMode.Ground||
                    squad.Vehicle.disabled||!SquadOwnership.CanCommand(squad,player)||squad.AliveCount==0||
                    !ids.Contains(squad.Vehicle.persistentID.Id))continue;
                if((action==6||action==7||action==ClearFire)&&!IndirectFire.Eligible(squad))continue;
                if(action==ClearFire)
                {
                    if(!IndirectFire.Owns(squad)&&!MortarOrders.HasMission(squad))continue;
                    MortarOrders.Clear(squad);
                    CombatSafety.ReleaseTriggers(squad);
                    MortarFireControl.OnDesignated(squad);
                }
                else
                {
                    var reply=SquadCommands.Execute(player,squad.Vehicle.persistentID.Id,action,0);
                    // A second player can request an already-active stance.
                    // Matching flags alone cannot prove the command was authorized.
                    if(engagement&&(reply==SquadCommands.Unavailable||squad.HoldFire!=(action==15)))continue;
                }
                result.Accepted++;
            }
            foreach(var field in FieldEmplacements.Live)
            {
                if(field==null||field.Vehicle==null||!field.Vehicle.IsServer||field.Vehicle.disabled||
                    field.Vehicle.HQ.Value!=player.HQ||field.Vehicle.IsSlung()||FieldCabin.CarrierId(field)!=0||
                    !ids.Contains(field.Vehicle.persistentID.Id))continue;
                if(field.ApplyMapOrder(action))
                {
                    if(action==7)field.ClaimKillCredit(player);
                    result.Accepted++;
                }
            }
            string command=action switch
            {
                0=>"Hold position",1=>"Follow objectives",6=>"Manual fire missions",7=>"Automatic engagement",
                15=>"Hold fire",16=>"Weapons free",_=>"Fire orders cleared"
            };
            result.Text=result.Accepted==0?(action==ClearFire?"No selected unit has a fire order to clear.":"No selected unit can take this order."):
                command+" applied to "+result.Accepted+" of "+result.Requested+" units.";
            return result;
        }

        internal static void Send(byte[] bytes)
        {
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active)
            {
                GameManager.GetLocalPlayer<Player>(out var player);
                Deliver(Apply(player,bytes));
            }
            else if(net.Client.Active)
                net.Client.Send(new InfantryPacket{Kind=RequestKind,Data=bytes},Channel.Reliable);
        }

        internal static void Deliver(Result result)
        {
            SupplyGlidePicker.Accept(result);
            if(NativeInfantryPage.GroundTransportNotice==result.Id)
            {
                NativeInfantryPage.GroundTransportNotice=0;
                TransportUI.Notice(result.Text);
            }
            NativeInfantryPage.AcceptReceipt(result);
            SquadCommandUI.AcceptOrderReceipt(result);
        }

        internal static byte[] Snapshot(Result result)
        {
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write(result.Id);
                writer.Write((byte)result.Accepted);
                writer.Write((byte)result.Requested);
                writer.Write(result.Text);
                return stream.ToArray();
            }
        }

        internal static bool Decode(byte[] bytes,out Result result)
        {
            result=default(Result);
            if(bytes==null||bytes.Length<7||bytes.Length>1024)return false;
            try
            {
                using(var stream=new MemoryStream(bytes))
                using(var reader=new BinaryReader(stream))
                {
                    result.Id=reader.ReadUInt32();
                    result.Accepted=reader.ReadByte();
                    result.Requested=reader.ReadByte();
                    result.Text=reader.ReadString();
                    return result.Id!=0&&result.Requested<=MaxCrews&&result.Accepted<=result.Requested&&
                        stream.Position==stream.Length;
                }
            }
            catch(IOException){return false;}
            catch(FormatException){return false;}
        }
    }
}
