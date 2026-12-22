using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Mirage;
using Mirage.Serialization;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal struct InfantryPacket { internal byte Kind; internal byte[] Data; }
    internal sealed class SquadState
    {
        internal uint Id,Carrier;
        internal ulong CommandOwner;
        internal int Seat;
        internal SquadMode Mode;
        internal bool AutonomousObjectives,ManualDestination,HasDestination,EditorHold;
        internal bool MortarAutomatic,AutoRescue,FieldRescueCredit,OptionalParachutes,HoldFire;
        internal bool BikeRiding;
        internal bool GroundAutoDismount;
        internal bool DugIn; // synchronized automatic dig-in state; not a manual order
        internal bool AdaptiveGroundFormation;
        internal bool UnderFire;
        internal Vector3 CombatCover;
        internal ushort Flanking,Prone;
        internal bool CombatReturning;
        internal Vector3[] ShelterSlots;
        internal ushort ShelterInsideMask;
        internal byte[] ShelterCoverPoses, SoldierCoverPoses;
        internal GlobalPosition[] SoldierCoverFeet;
        internal GlobalPosition[] ShelterApproachFeet;
        internal bool TakingDetour;
        internal UrbanWindowLine ShelterWindows;
        internal float AdaptiveFormationScale;
        internal ushort[] Health;
        internal int[] Loaded,Reserve;
        internal int[] Secondary;
        internal float[] Reload;
        internal Dismount Deployment;
        internal AirDrop Flight;
        internal Embark Boarding;
        internal StaboFlight External;
        internal static SquadState Capture(Squad s)
        {
            int n=s.Members.Length;
            var state=new SquadState{Id=s.Vehicle.persistentID.Id,Carrier=s.CarrierId,Seat=s.SeatOffset,Mode=s.Mode,CommandOwner=s.CommandOwner,DugIn=s.DugIn,Health=new ushort[n],Loaded=new int[n],Reserve=new int[n],Reload=new float[n],Secondary=new int[n]};
            for(int i=0;i<n;i++)
            {
                var member=s.Members[i];state.Health[i]=(ushort)Mathf.Clamp(Mathf.RoundToInt(member.Model.Dead?0:member.Part.hitPoints*100),0,10000);
                var gun=member.Weapon as Gun;
                if(gun!=null){state.Loaded[i]=F.Get<int>(gun,"bulletsLoaded");state.Reserve[i]=F.Get<int>(gun,"magazines");state.Reload[i]=F.Get<float>(gun,"timeUntilReload");}
                else state.Loaded[i]=member.Weapon.ammo;
                state.Secondary[i]=ShortAT.Remaining(member.Secondary);
            }
            state.BikeRiding=s.BikeRiding;state.HoldFire=s.HoldFire;state.OptionalParachutes=s.OptionalParachutes;state.EditorHold=s.EditorHold;state.AutoRescue=s.AutoRescue;state.MortarAutomatic=s.MortarAutomatic;state.AutonomousObjectives=s.AutonomousObjectives;state.ManualDestination=s.ManualDestination;state.HasDestination=s.HasDestination;
            state.FieldRescueCredit=s.FieldRescueCredit;state.AdaptiveGroundFormation=s.AdaptiveGroundFormation;state.AdaptiveFormationScale=s.AdaptiveFormationScale;
            state.UnderFire=s.Combat.UnderFire;state.CombatCover=s.Combat.CoverOffset;
            state.Flanking=s.Combat.FlankMask;state.Prone=s.Combat.ProneMask;state.CombatReturning=s.Combat.Returning;
            state.ShelterSlots=s.ShelterSlots;
            state.ShelterInsideMask=s.ShelterInsideMask;
            state.ShelterCoverPoses=s.ShelterCoverPoses;
            state.SoldierCoverFeet=s.Combat.CoverFeet;
            state.SoldierCoverPoses=s.Combat.CoverPoses;
            state.ShelterApproachFeet=s.ShelterApproachFeet;state.TakingDetour=s.ThreatDetour.Active;
            state.ShelterWindows=s.ShelterWindows?.Line??default;
            UrbanShelter.CaptureCrossing(s,state);
            state.GroundAutoDismount=s.GroundAutoDismount;
            state.Deployment=s.Deployment;state.Flight=s.Flight;state.Boarding=s.Boarding;state.External=s.External;
            return state;
        }
        internal void Apply(Squad s)
        {
            if(s.Server||Health.Length!=s.Members.Length)return;
            s.CommandOwner=CommandOwner;
            if(OptionalParachutes)ParachuteKit.Equip(s);
            for(int i=0;i<Health.Length;i++)
            {
                var member=s.Members[i];member.Part.hitPoints=Health[i]/100f;
                var gun=member.Weapon as Gun;
                if(gun!=null){F.Set(gun,"bulletsLoaded",Loaded[i]);F.Set(gun,"magazines",Reserve[i]);F.Set(gun,"timeUntilReload",Reload[i]);gun.ammo=SquadSupply.GunAmmo(gun);}
                else member.Weapon.ammo=Loaded[i];
                if(member.Secondary!=null&&Secondary!=null)ShortAT.Restore(member.Secondary,Secondary[i]);
            }
            s.RefreshCasualties(false);
            if(s.Mode==SquadMode.Deploying&&Mode==SquadMode.Deploying&&s.CarrierId==Carrier&&Deployment!=null)
                Deployment.AdoptRemotePresentation(s.Deployment);
            else if(s.Deployment!=null)s.Deployment.CancelPresentation();
            s.Deployment=Deployment;s.Boarding=Boarding;
            if(Mode==SquadMode.Paradropping&&Flight!=null)
            {if(s.Flight==null)s.Flight=Flight;else s.Flight.CopyFrom(Flight);}
            if(Mode==SquadMode.ExternalLift&&External!=null)
            {
                if(s.External==null)s.External=External;
                else s.External.UpdateFrom(External);
            }
            s.SetMode(Mode,Carrier,Seat);s.DugIn=DugIn;s.AutoRescue=AutoRescue;s.MortarAutomatic=MortarAutomatic;s.AutonomousObjectives=AutonomousObjectives;s.ManualDestination=ManualDestination;s.RemoteHasDestination=HasDestination;
            s.GroundAutoDismount=GroundAutoDismount;
            s.BikeRiding=BikeRiding;s.FieldRescueCredit=FieldRescueCredit;s.HoldFire=HoldFire;s.EditorHold=EditorHold;s.AdaptiveGroundFormation=AdaptiveGroundFormation;s.AdaptiveFormationScale=AdaptiveFormationScale;
            s.Combat.ApplyRemote(UnderFire,CombatCover,Flanking,Prone,CombatReturning,SoldierCoverFeet,SoldierCoverPoses);
            CombatProne.Apply(s,Prone);
            s.ShelterApproachFeet=ShelterApproachFeet;s.ThreatDetour.Active=TakingDetour;
            UrbanShelter.Remote(s,ShelterSlots,ShelterWindows,ShelterInsideMask,ShelterCoverPoses);
        }
    }
    internal static class SquadNet
    {
        internal const ushort Protocol=76;
        private const byte AircraftNoticeKind=46;
        internal const int RecordsPerPacket=24;
        internal static bool Dirty;
        private static MessageHandler serverHandler,clientHandler;
        private static readonly HashSet<INetworkPlayer> peers=new HashSet<INetworkPlayer>();
        private static readonly HashSet<INetworkPlayer> cockpitNoticePeers=new HashSet<INetworkPlayer>();
        private static readonly Dictionary<INetworkPlayer,float> requestTimes=new Dictionary<INetworkPlayer,float>();
        private static readonly Dictionary<uint,SquadState> pending=new Dictionary<uint,SquadState>();
        private static float nextHello,nextState,nextRopeState,nextCSAR;
        private static bool helloAcknowledged;

        // Native callback runs for both listen and dedicated servers. Do not wait
        // for the next failed send to discard the disconnected session.
        [HarmonyLib.HarmonyPatch(typeof(NetworkManagerNuclearOption),"OnServerDisconnect")]
        private static class DisconnectPatch
        {
            private static void Postfix(INetworkPlayer __0)
            {
                peers.Remove(__0);
                cockpitNoticePeers.Remove(__0);
                requestTimes.Remove(__0);
            }
        }
        internal static void InstallSerializers()
        {
            Writer<InfantryPacket>.Write=(writer,packet)=>{
                if(packet.Data==null||packet.Data.Length>24000)throw new InvalidDataException("Invalid infantry packet length.");
                writer.WriteUInt16(Protocol);writer.WriteByte(packet.Kind);writer.WriteUInt16((ushort)packet.Data.Length);writer.WriteBytes(packet.Data,0,packet.Data.Length);
            };
            Reader<InfantryPacket>.Read=reader=>{
                ushort protocol=reader.ReadUInt16();byte kind=reader.ReadByte();int count=reader.ReadUInt16();
                if(protocol!=Protocol||count>24000||!reader.CanReadBytes(count))throw new InvalidDataException("Incompatible infantry message.");
                var bytes=new byte[count];reader.ReadBytes(bytes,0,count);return new InfantryPacket{Kind=kind,Data=bytes};
            };
        }
        internal static void Tick()
        {
            if(!NetworkManagerNuclearOption.IsLoaded)return;
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active&&net.Server.MessageHandler!=serverHandler)
            {
                serverHandler=net.Server.MessageHandler;peers.Clear();cockpitNoticePeers.Clear();requestTimes.Clear();
                serverHandler.RegisterHandler<InfantryPacket>(ServerMessage,true);
                net.SetModdedServer(true);
                if(GameManager.IsHeadless)
                    Plugin.Log.LogInfo("NO Infantry: dedicated server packet handler ready (protocol "+Protocol+").");
            }
            if(net.Client.Active&&net.Client.MessageHandler!=clientHandler)
            {
                clientHandler=net.Client.MessageHandler;helloAcknowledged=false;nextHello=0;
                clientHandler.RegisterHandler<InfantryPacket>(ClientMessage,true);
            }
            if(!net.Server.Active){serverHandler=null;peers.Clear();cockpitNoticePeers.Clear();requestTimes.Clear();}
            if(!net.Client.Active){clientHandler=null;helloAcknowledged=false;pending.Clear();}
            if(net.Client.Active&&!net.Server.Active&&Time.unscaledTime>=nextHello)
            {
                nextHello=Time.unscaledTime+(helloAcknowledged?15f:2f);
                try
                {
                    net.Client.Send(new InfantryPacket{Kind=0,Data=Encoding.UTF8.GetBytes(Plugin.Version)},Channel.Reliable);
                    net.Client.Send(new InfantryPacket{Kind=AircraftNoticeKind,Data=Array.Empty<byte>()},Channel.Reliable);
                }
                catch(InvalidOperationException){}
            }
            if(net.Server.Active&&MissionManager.IsRunning&&(Dirty||Time.unscaledTime>=nextState))
            {
                nextState=Time.unscaledTime+(Squad.Live.Any(s=>s!=null&&(s.Mode==SquadMode.Paradropping||s.Mode==SquadMode.Boarding||s.Mode==SquadMode.Deploying||s.Mode==SquadMode.Ejected||s.Mode==SquadMode.ExternalLift))?.1f:3f);Dirty=false;
                if(peers.Count>0)foreach(var packet in Snapshot())foreach(var peer in peers.ToArray())try{peer.Send(packet,Channel.Reliable);}catch(Exception){peers.Remove(peer);}
            }
            if(net.Server.Active&&peers.Count>0&&Time.unscaledTime>=nextRopeState){nextRopeState=Time.unscaledTime+.2f;foreach(var packet in PhysicalRopes.Packets())foreach(var peer in peers.ToArray())try{peer.Send(packet,Channel.Reliable);}catch(Exception){peers.Remove(peer);}}
            if(net.Server.Active&&peers.Count>0&&Time.unscaledTime>=nextCSAR){nextCSAR=Time.unscaledTime+.2f;var packet=new InfantryPacket{Kind=9,Data=CSAR.Snapshot()};foreach(var peer in peers.ToArray())try{peer.Send(packet,Channel.Reliable);}catch(Exception){peers.Remove(peer);}}
            if(!MissionManager.IsRunning&&Squad.Live.Count==0)pending.Clear();
        }
        private static IEnumerable<InfantryPacket> Snapshot()
        {
            yield return new InfantryPacket{Kind=14,Data=DoorRouting.Snapshot()};
            yield return new InfantryPacket{Kind=33,Data=FieldEmplacements.Snapshot()};
            yield return new InfantryPacket{Kind=36,Data=FieldCabin.Snapshot()};
            var squads=Squad.Live.Where(s=>s!=null&&s.Initialized&&s.Vehicle!=null&&!s.Vehicle.disabled).ToArray();
            // Eight-member deployment records are larger. Batch without silently dropping squads.
            for(int offset=0;offset<Math.Max(1,squads.Length);offset+=RecordsPerPacket)
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {
                int count=Math.Min(RecordsPerPacket,squads.Length-offset);writer.Write((ushort)count);
                for(int i=0;i<count;i++)WriteState(writer,SquadState.Capture(squads[offset+i]));
                yield return new InfantryPacket{Kind=2,Data=stream.ToArray()};
            }
        }
        private static void WriteCoverPoses(BinaryWriter writer,byte[] poses)
        {foreach(byte pose in poses)writer.Write(pose);}

        private static byte[] ReadCoverPoses(BinaryReader reader,int count)
        {
            var poses=new byte[count];
            for(int i=0;i<count;i++)
            {
                poses[i]=reader.ReadByte();
                if(poses[i]>3)throw new InvalidDataException("Invalid infantry cover pose.");
            }
            return poses;
        }

        internal static void WriteState(BinaryWriter writer,SquadState s)
        {
            writer.Write(s.Id);writer.Write(s.CommandOwner);writer.Write((byte)s.Mode);writer.Write(s.Carrier);writer.Write(s.Seat);writer.Write(s.DugIn);writer.Write(s.HoldFire);writer.Write(s.BikeRiding);writer.Write(s.MortarAutomatic);writer.Write(s.AutoRescue);writer.Write(s.FieldRescueCredit);writer.Write(s.AutonomousObjectives);writer.Write(s.ManualDestination);writer.Write(s.HasDestination);writer.Write(s.EditorHold);writer.Write(s.OptionalParachutes);writer.Write(s.AdaptiveGroundFormation);writer.Write(Mathf.Clamp(s.AdaptiveFormationScale,.3f,1f));writer.Write((byte)s.Health.Length);
            writer.Write(s.UnderFire);
            if(s.UnderFire)
            {WriteVector(writer,s.CombatCover);writer.Write(s.Flanking);writer.Write(s.Prone);writer.Write(s.CombatReturning);}
            writer.Write(s.SoldierCoverFeet!=null);
            if(s.SoldierCoverFeet!=null)
            {
                foreach(var foot in s.SoldierCoverFeet)WriteVector(writer,foot.AsVector3());
                WriteCoverPoses(writer,s.SoldierCoverPoses);
            }
            writer.Write(s.TakingDetour);
            writer.Write(s.ShelterApproachFeet!=null);
            if(s.ShelterApproachFeet!=null)
                foreach(var point in s.ShelterApproachFeet)WriteVector(writer,point.AsVector3());
            writer.Write(s.ShelterSlots!=null);
            if(s.ShelterSlots!=null)
            {
                foreach(var slot in s.ShelterSlots)WriteVector(writer,slot);
                writer.Write(s.ShelterInsideMask);
                writer.Write(s.ShelterCoverPoses!=null);
                if(s.ShelterCoverPoses!=null)WriteCoverPoses(writer,s.ShelterCoverPoses);
                writer.Write(s.ShelterWindows.Mask);
                if(s.ShelterWindows.Mask!=0)
                {
                    WriteVector(writer,s.ShelterWindows.Center);
                    WriteVector(writer,s.ShelterWindows.Outward);
                }
            }
            for(int i=0;i<s.Health.Length;i++){writer.Write(s.Health[i]);writer.Write(s.Loaded[i]);writer.Write(s.Reserve[i]);writer.Write(s.Reload[i]);writer.Write(s.Secondary==null?0:s.Secondary[i]);}
            if(s.Mode==SquadMode.Carried)writer.Write(s.GroundAutoDismount);
            if(s.Mode==SquadMode.ExternalLift)s.External.Write(writer,s.Health.Length);
            if(s.Mode==SquadMode.Deploying)
            {
                var d=s.Deployment;if(d==null)throw new InvalidDataException("Missing deployment state.");
                writer.Write(d.GroundCarrier);writer.Write(d.Ready);writer.Write(d.AirframeClear);writer.Write(Time.time-d.Started);writer.Write(d.Interval);writer.Write(d.Speed);writer.Write(d.DoorDelay);
                foreach(var v in new[]{d.Entry,d.Exit,d.StepOff}){writer.Write(v.x);writer.Write(v.y);writer.Write(v.z);}
                writer.Write(d.CoverSector);writer.Write(d.RegroupAt>=0);if(d.RegroupAt>=0)writer.Write(Time.time-d.RegroupAt);
                writer.Write((sbyte)d.Portal);writer.Write(d.HotDrop);writer.Write(d.BatchId);writer.Write(d.RampClearance);WriteVector(writer,d.PathRight);
                for(int i=0;i<s.Health.Length;i++)
                {
                    WriteVector(writer,d.CabinStarts==null?d.Entry:d.CabinStarts[i]);
                    writer.Write(d.Standing!=null&&d.Standing[i]);
                    writer.Write(d.TurnDuration(i));
                    bool assigned=d.ReleaseTimes!=null&&d.ReleaseTimes[i]>=0;writer.Write(assigned);
                    if(assigned){writer.Write(Time.time-d.ReleaseTimes[i]);writer.Write((sbyte)d.GuardSides[i]);}
                }
            }
            if(s.Mode==SquadMode.Paradropping){if(s.Flight==null)throw new InvalidDataException("Missing flight state.");WriteFlight(writer,s.Flight);}
            if(s.Mode==SquadMode.Boarding)
            {
                var b=s.Boarding;if(b==null||b.Positions.Length!=s.Health.Length)throw new InvalidDataException("Missing boarding state.");
                writer.Write(b.GroundCarrier);
                for(int i=0;i<s.Health.Length;i++){WriteVector(writer,b.Positions[i]);writer.Write(b.Yaws[i]);writer.Write(b.Phases[i]);writer.Write((sbyte)(b.Portals==null?0:b.Portals[i]));}
            }
        }
        private static void WriteFlight(BinaryWriter w,AirDrop f)
        {
            WriteVector(w,new Vector3(f.Origin.x,f.Origin.y,f.Origin.z));w.Write(f.Yaw);w.Write(Time.time-f.Started);w.Write(f.Interval);w.Write(f.Gathering);w.Write(f.RopeMode);w.Write((sbyte)f.Portal);w.Write(f.JumpMode);w.Write(f.HasLZ);WriteVector(w,new Vector3(f.LZ.x,f.LZ.y,f.LZ.z));w.Write((byte)f.Members.Length);
            foreach(var m in f.Members){w.Write((byte)m.Phase);WriteVector(w,m.Position);WriteVector(w,m.Velocity);w.Write(m.Age);w.Write(m.CabinStand);w.Write(m.CabinSpeed);w.Write(m.CabinYaw);WriteVector(w,m.CarrierLocal);w.Write((sbyte)m.ExitLane);}
        }
        private static AirDrop ReadFlight(BinaryReader r,int members)
        {
            var origin=ReadVector(r,10000000);float yaw=r.ReadSingle(),age=r.ReadSingle(),interval=r.ReadSingle();bool gathering=r.ReadBoolean(),rope=r.ReadBoolean();int portal=r.ReadSByte();if(portal< -1||portal>1)throw new InvalidDataException("Invalid flight portal");byte mode=r.ReadByte();bool hasLZ=r.ReadBoolean();var lz=ReadVector(r,10000000);if(mode>2||rope&&mode!=0)throw new InvalidDataException("Invalid jump mode");int count=r.ReadByte();
            if(count!=members||count<1||count>Catalog.MaxMembers||!Finite(yaw)||Mathf.Abs(yaw)>3600||!Finite(age)||age< -120||age>7200||!Finite(interval)||interval<.12f||interval>6)throw new InvalidDataException("Invalid individual flight manifest.");
            var f=new AirDrop{Origin=new GlobalPosition(origin.x,origin.y,origin.z),Yaw=yaw,Started=Time.time-age,Interval=interval,Gathering=gathering,RopeMode=rope,Portal=portal,JumpMode=mode,HasLZ=hasLZ,LZ=new GlobalPosition(lz.x,lz.y,lz.z),ReceivedAt=Time.time,Members=new FlightMember[count]};
            for(int i=0;i<count;i++)
            {
                var phase=(FlightPhase)r.ReadByte();var pos=ReadVector(r,100000);var velocity=ReadVector(r,3000);float phaseAge=r.ReadSingle();
                if(phase>FlightPhase.Roping||!Finite(phaseAge)||phaseAge<0||phaseAge>7200)throw new InvalidDataException("Invalid individual flight phase.");
                float stand=r.ReadSingle(),speed=r.ReadSingle(),facing=r.ReadSingle();
                if(!Finite(stand)||stand<0||stand>1||!Finite(speed)||speed<0||speed>8||!Finite(facing)||Mathf.Abs(facing)>3600)throw new InvalidDataException("Invalid cabin walk pose.");
                var cabinLocal=ReadVector(r,1000);int lane=r.ReadSByte();if(lane< -1||lane>1)throw new InvalidDataException("Invalid fast-rope / airdrop lane.");
                f.Members[i]=new FlightMember{Phase=phase,Position=pos,Velocity=velocity,Age=phaseAge,CabinStand=stand,CabinSpeed=speed,CabinYaw=facing,CarrierLocal=cabinLocal,ExitLane=lane};
            }
            return f;
        }
        private static void WriteVector(BinaryWriter w,Vector3 v){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
        private static Vector3 ReadVector(BinaryReader r,float limit)
        {var v=new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());if(!Finite(v.x)||!Finite(v.y)||!Finite(v.z)||Mathf.Abs(v.x)>limit||Mathf.Abs(v.y)>limit||Mathf.Abs(v.z)>limit)throw new InvalidDataException("Invalid flight vector.");return v;}
        internal static SquadState ReadState(BinaryReader reader)
        {
            var s=new SquadState{Id=reader.ReadUInt32(),CommandOwner=reader.ReadUInt64(),Mode=(SquadMode)reader.ReadByte(),Carrier=reader.ReadUInt32(),Seat=reader.ReadInt32(),DugIn=reader.ReadBoolean(),HoldFire=reader.ReadBoolean(),BikeRiding=reader.ReadBoolean(),MortarAutomatic=reader.ReadBoolean(),AutoRescue=reader.ReadBoolean(),FieldRescueCredit=reader.ReadBoolean(),AutonomousObjectives=reader.ReadBoolean(),ManualDestination=reader.ReadBoolean(),HasDestination=reader.ReadBoolean(),EditorHold=reader.ReadBoolean(),OptionalParachutes=reader.ReadBoolean(),AdaptiveGroundFormation=reader.ReadBoolean(),AdaptiveFormationScale=reader.ReadSingle()};
            if(!Finite(s.AdaptiveFormationScale)||s.AdaptiveFormationScale<.29f||s.AdaptiveFormationScale>1.01f)throw new InvalidDataException("Invalid adaptive formation scale.");
            int count=reader.ReadByte();if(count<1||count>Catalog.MaxMembers||s.Mode>SquadMode.ExternalLift||s.Seat<0||s.Seat>100)throw new InvalidDataException("Malformed squad state.");
            s.UnderFire=reader.ReadBoolean();
            if(s.UnderFire)
            {s.CombatCover=ReadVector(reader,20f);s.Flanking=reader.ReadUInt16();s.Prone=reader.ReadUInt16();s.CombatReturning=reader.ReadBoolean();}
            if(reader.ReadBoolean())
            {
                s.SoldierCoverFeet=new GlobalPosition[count];
                for(int i=0;i<count;i++)
                {
                    var foot=ReadVector(reader,10000000f);
                    s.SoldierCoverFeet[i]=new GlobalPosition(foot.x,foot.y,foot.z);
                }
                s.SoldierCoverPoses=ReadCoverPoses(reader,count);
            }
            s.TakingDetour=reader.ReadBoolean();
            if(reader.ReadBoolean())
            {
                s.ShelterApproachFeet=new GlobalPosition[count];
                for(int i=0;i<count;i++)
                {
                    var point=ReadVector(reader,10000000f);
                    s.ShelterApproachFeet[i]=new GlobalPosition(point.x,point.y,point.z);
                }
            }
            if(reader.ReadBoolean())
            {
                if(s.Mode!=SquadMode.Ground)throw new InvalidDataException("Invalid city shelter state.");
                s.ShelterSlots=new Vector3[count];
                for(int i=0;i<count;i++)s.ShelterSlots[i]=ReadVector(reader,24f);
                s.ShelterInsideMask=reader.ReadUInt16();
                if(reader.ReadBoolean())s.ShelterCoverPoses=ReadCoverPoses(reader,count);
                s.ShelterWindows.Mask=reader.ReadByte();
                if(s.ShelterWindows.Mask>=(1<<Mathf.Min(count,3)))throw new InvalidDataException("Invalid window mask.");
                if(s.ShelterWindows.Mask!=0)
                {
                    s.ShelterWindows.Center=ReadVector(reader,24f);
                    s.ShelterWindows.Outward=ReadVector(reader,1.01f);
                    if(Mathf.Abs(s.ShelterWindows.Outward.sqrMagnitude-1f)>.02f)throw new InvalidDataException("Invalid window direction.");
                }
            }
            s.Health=new ushort[count];s.Loaded=new int[count];s.Reserve=new int[count];s.Reload=new float[count];s.Secondary=new int[count];
            for(int i=0;i<count;i++)
            {
                s.Health[i]=reader.ReadUInt16();s.Loaded[i]=reader.ReadInt32();s.Reserve[i]=reader.ReadInt32();s.Reload[i]=reader.ReadSingle();
                s.Secondary[i]=reader.ReadInt32();if(s.Secondary[i]<0||s.Secondary[i]>(count==12?40:20))throw new InvalidDataException("Invalid secondary equipment supply.");
                if(s.Health[i]>10000||s.Loaded[i]<0||s.Loaded[i]>200||s.Reserve[i]<0||s.Reserve[i]>100||float.IsNaN(s.Reload[i])||float.IsInfinity(s.Reload[i]))throw new InvalidDataException("Invalid soldier state.");
            }
            if(s.Mode==SquadMode.Carried)s.GroundAutoDismount=reader.ReadBoolean();
            if(s.Mode==SquadMode.ExternalLift)
            {
                if(s.Carrier==0||s.Seat!=0)throw new InvalidDataException("Invalid external carrier.");
                s.External=StaboFlight.Read(reader,count);
            }
            if(s.Mode==SquadMode.Deploying)
            {
                bool groundCarrier=reader.ReadBoolean(),ready=reader.ReadBoolean(),clear=reader.ReadBoolean();float age=reader.ReadSingle(),interval=reader.ReadSingle(),speed=reader.ReadSingle(),delay=reader.ReadSingle();
                var entry=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                var exit=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                var stepOff=ReadVector(reader,1000);
                if(!Finite(age)||age< -120||age>3600||!Finite(interval)||interval<.12f||interval>6||!Finite(speed)||speed<.5f||speed>8||!Finite(delay)||delay<0||delay>10||!Finite(entry.x)||!Finite(entry.y)||!Finite(entry.z)||!Finite(exit.x)||!Finite(exit.y)||!Finite(exit.z)||entry.sqrMagnitude>1000000||exit.sqrMagnitude>1000000)throw new InvalidDataException("Malformed dismount path.");
                int sector=reader.ReadInt32();bool regrouping=reader.ReadBoolean();float regroupAge=regrouping?reader.ReadSingle():0;
                if(sector<0||sector>100||!Finite(regroupAge)||regroupAge< -60||regroupAge>3600)throw new InvalidDataException("Invalid covering deployment phase.");
                if(clear&&!ready)throw new InvalidDataException("Unready dismount cannot clear its aircraft.");
                s.Deployment=new Dismount{GroundCarrier=groundCarrier,Ready=ready,AirframeClear=clear,Started=Time.time-age,Interval=interval,Speed=speed,DoorDelay=delay,Entry=entry,Exit=exit,StepOff=stepOff,CoverSector=sector,RegroupAt=regrouping?Time.time-regroupAge:-1};
                var d=s.Deployment;d.Portal=reader.ReadSByte();if(d.Portal< -1||d.Portal>1)throw new InvalidDataException("Invalid exit portal");d.HotDrop=reader.ReadBoolean();d.BatchId=reader.ReadUInt32();d.RampClearance=reader.ReadSingle();d.CabinRight=ReadVector(reader,1.2f);
                if(!Finite(d.RampClearance)||d.RampClearance<0||d.RampClearance>50)throw new InvalidDataException("Invalid shared ramp clearance.");
                d.ReleaseTimes=new float[count];d.GuardSides=new int[count];d.CabinStarts=new Vector3[count];d.Standing=new bool[count];d.TurnSeconds=new float[count];
                for(int i=0;i<count;i++)
                {
                    d.CabinStarts[i]=ReadVector(reader,1000);
                    d.Standing[i]=reader.ReadBoolean();
                    d.TurnSeconds[i]=reader.ReadSingle();if(!Finite(d.TurnSeconds[i])||d.TurnSeconds[i]<0||d.TurnSeconds[i]>3)throw new InvalidDataException("Invalid cabin turn duration.");
                    d.ReleaseTimes[i]=-1;if(!reader.ReadBoolean())continue;
                    float releaseAge=reader.ReadSingle();int side=reader.ReadSByte();
                    if(!Finite(releaseAge)||releaseAge< -600||releaseAge>3600||side< -1||side>1)throw new InvalidDataException("Invalid unload manifest.");
                    d.ReleaseTimes[i]=Time.time-releaseAge;d.GuardSides[i]=side;
                }
            }
            if(s.Mode==SquadMode.Paradropping)s.Flight=ReadFlight(reader,count);
            if(s.Mode==SquadMode.Boarding)
            {
                var b=new Embark{GroundCarrier=reader.ReadBoolean(),Positions=new Vector3[count],Yaws=new float[count],Phases=new byte[count],Portals=new int[count],ReceivedAt=Time.time};
                for(int i=0;i<count;i++)
                {b.Positions[i]=ReadVector(reader,1000);b.Yaws[i]=reader.ReadSingle();b.Phases[i]=reader.ReadByte();b.Portals[i]=reader.ReadSByte();if(b.Portals[i]< -1||b.Portals[i]>1)throw new InvalidDataException("Invalid boarding portal");if(!Finite(b.Yaws[i])||Mathf.Abs(b.Yaws[i])>3600||b.Phases[i]>8)throw new InvalidDataException("Invalid boarding pose.");}
                s.Boarding=b;
            }
            return s;
        }
        private static bool Finite(float value){return !float.IsNaN(value)&&!float.IsInfinity(value);}
        private static void ClientMessage(INetworkPlayer sender,InfantryPacket packet)
        {
            if(NetworkManagerNuclearOption.i.Server.Active)return;
            if(packet.Kind==MoraleCloud.PacketKind){MoraleCloud.Receive(packet.Data);return;}
            if(packet.Kind==MapOrderReceipt.ReceiptKind)
            {
                if(MapOrderReceipt.Decode(packet.Data,out var receipt))MapOrderReceipt.Deliver(receipt);
                return;
            }
            if(packet.Kind==SupplyGlideDelivery.StateKind){SupplyGlideDelivery.Receive(packet.Data);return;}
            if(packet.Kind==DroneNetwork.RackKind){DroneNetwork.ReceiveRack(packet.Data);return;}
            if(packet.Kind==DroneNetwork.StateKind){DroneNetwork.Receive(packet.Data);return;}
            if(packet.Kind==FieldLoadout.ConsumedKind){FieldLoadout.ConfirmConsumed(packet.Data);return;}
            if(packet.Kind==36){FieldCabin.Mirror(packet.Data);return;}
            if(packet.Kind==33){FieldEmplacements.Mirror(packet.Data);return;}
            if(packet.Kind==30){IndirectFire.Mirror(packet.Data);return;}
            if(packet.Kind==26){TeamLandingBatch.Mirror(packet.Data);return;}
            if(packet.Kind==23){MapRoutes.Mirror(packet.Data);return;}
            if(packet.Kind==21){MortarPointFire.Mirror(packet.Data);return;}
            if(packet.Kind==19){TeamLandingZones.Mirror(packet.Data);return;}
            if(packet.Kind==17){ParachutePlan.Mirror(packet.Data);return;}
            if(packet.Kind==15){RegroupRelocation.Receive(packet.Data);return;}
            if(packet.Kind==14){DoorRouting.Receive(packet.Data);return;}
            if(packet.Kind==7){PhysicalRopes.Receive(packet.Data);return;}
            if(packet.Kind==9){CSAR.Receive(packet.Data);return;}
            if(packet.Kind==11&&packet.Data.Length==5&&packet.Data[4]<=3){Unit unit;if(new PersistentID{Id=BitConverter.ToUInt32(packet.Data,0)}.TryGetUnit(out unit)&&unit is Aircraft){IbisDoors.SetManual((Aircraft)unit,(packet.Data[4]&1)!=0);TransportReadiness.Set((Aircraft)unit,(packet.Data[4]&2)!=0);}return;}
            if(packet.Kind==3){TransportUI.Notice(Encoding.UTF8.GetString(packet.Data));return;}
            if(packet.Kind==AircraftNoticeKind)
            {
                if(packet.Data.Length>4&&GameManager.GetLocalAircraft(out var aircraft)&&aircraft!=null&&
                    aircraft.persistentID.Id==BitConverter.ToUInt32(packet.Data,0))
                    TransportUI.NoticeFor(aircraft,Encoding.UTF8.GetString(packet.Data,4,packet.Data.Length-4));
                return;
            }
            if(packet.Kind==4&&packet.Data.Length==1&&packet.Data[0]<=1){NavigationPolicy.RememberLocal(packet.Data[0]==1);return;}
            if(packet.Kind==6&&packet.Data.Length==5&&packet.Data[4]<=1){Transport.SetHotDrop(BitConverter.ToUInt32(packet.Data,0),packet.Data[4]==1);return;}
            if(packet.Kind==5&&packet.Data.Length==5)
            {
                uint id=BitConverter.ToUInt32(packet.Data,0);
                if(packet.Data[4]>2)return;
                Transport.SetAirdropMode(id,packet.Data[4]);return;
            }
            if(packet.Kind!=2)return;
            helloAcknowledged=true;
            using(var stream=new MemoryStream(packet.Data))using(var reader=new BinaryReader(stream))
            {
                int count=reader.ReadUInt16();if(count>200)throw new InvalidDataException("Too many infantry records.");
                for(int i=0;i<count;i++)
                {
                    var state=ReadState(reader);Unit unit;
                    var squad=new PersistentID{Id=state.Id}.TryGetUnit(out unit)&&unit!=null?unit.GetComponent<Squad>():null;
                    if(squad!=null&&squad.Initialized)state.Apply(squad);else if(pending.Count<250)pending[state.Id]=state;
                }
            }
            Transport.UpdateMasses();
        }
        internal static void BroadcastMortarPoint(FactionHQ hq,byte[] data)
        {BroadcastFaction(hq,21,data);}
        internal static void BroadcastFaction(FactionHQ hq,byte kind,byte[] data)
        {
            var net=NetworkManagerNuclearOption.i;if(hq==null||net==null||!net.Server.Active)return;
            foreach(var peer in peers.ToArray())
            {var player=net.GamePlayers.FirstOrDefault(p=>p!=null&&p.Owner==peer);if(player?.HQ==hq)try{peer.Send(new InfantryPacket{Kind=kind,Data=data},Channel.Reliable);}catch(Exception){peers.Remove(peer);}}
        }
        internal static void BroadcastAuthenticated(byte kind,byte[] data)
        {
            var net=NetworkManagerNuclearOption.i;
            if(net==null||!net.Server.Active)return;
            foreach(var peer in peers.ToArray())
                try{peer.Send(new InfantryPacket{Kind=kind,Data=data},Channel.Reliable);}
                catch(Exception){peers.Remove(peer);}
        }
        internal static void ApplyPending(Squad squad)
        {SquadState state;if(!squad.Server&&pending.TryGetValue(squad.Vehicle.persistentID.Id,out state)){pending.Remove(state.Id);state.Apply(squad);}}
        private static Player ResolvePlayer(INetworkPlayer sender)
        {
            // Use the same authoritative connection identity as the native map RPC.
            if(sender!=null && PlayerHelper.TryGetPlayer<Player>(sender,out var player) && player!=null && player.Owner==sender)
                return player;
            return null;
        }
        private static bool TakeOrderSlot(INetworkPlayer sender,float interval)
        {
            float now=Time.unscaledTime;
            if(requestTimes.TryGetValue(sender,out var deadline)&&now<deadline)return false;
            requestTimes[sender]=now+interval;
            return true;
        }
        private static void ServerMessage(INetworkPlayer sender,InfantryPacket packet)
        {
            if(packet.Kind==AircraftNoticeKind)
            {
                if(packet.Data.Length==0&&peers.Contains(sender))cockpitNoticePeers.Add(sender);
                return;
            }
            if(packet.Kind==MapOrderReceipt.RequestKind)
            {
                if(!peers.Contains(sender)||packet.Data.Length<5||packet.Data.Length>535)return;
                var result=TakeOrderSlot(sender,.15f)
                    ? MapOrderReceipt.Apply(ResolvePlayer(sender),packet.Data)
                    : MapOrderReceipt.Cooldown(packet.Data);
                if(result.Id!=0)
                    sender.Send(new InfantryPacket{Kind=MapOrderReceipt.ReceiptKind,Data=MapOrderReceipt.Snapshot(result)},Channel.Reliable);
                return;
            }
            if(packet.Kind==SupplyGlideDelivery.LaunchKind)
            {
                if(!peers.Contains(sender)||packet.Data.Length!=1)return;
                var pilot=ResolvePlayer(sender);
                if(pilot?.HQ==null||pilot.Aircraft==null||pilot.Aircraft.HQ.Value!=pilot.HQ||!TakeOrderSlot(sender,.15f))return;
                Reply(sender,SupplyGlideStore.Launch(pilot.Aircraft,packet.Data[0]));
                return;
            }
            if(packet.Kind==DroneNetwork.LaunchKind||packet.Kind==DroneNetwork.OrderKind)
            {
                if(!peers.Contains(sender))return;
                var controller=ResolvePlayer(sender);
                if(controller==null)return;
                if(!TakeOrderSlot(sender,.12f))return;
                if(packet.Kind==DroneNetwork.OrderKind)Reply(sender,DroneNetwork.Command(controller,packet.Data));
                else if(packet.Data.Length==1)Reply(sender,ReconDroneRack.Launch(controller.Aircraft,packet.Data[0],controller));
                return;
            }
            if(packet.Kind==34){if(peers.Contains(sender))FieldLoadout.Apply(ResolvePlayer(sender),packet.Data);return;}
            if(packet.Kind==32){if(peers.Contains(sender)){var player=ResolvePlayer(sender);Reply(sender,FieldEmplacements.Apply(player,packet.Data));}return;}
            if(packet.Kind==29){if(peers.Contains(sender))IndirectFire.Server(sender,ResolvePlayer(sender),packet.Data);return;}
            if(packet.Kind==31){if(peers.Contains(sender)&&packet.Data.Length==0)IndirectFire.SendSnapshot(sender,ResolvePlayer(sender));return;}
            if(packet.Kind==28){if(peers.Contains(sender)){var player=ResolvePlayer(sender);Reply(sender,EngineeringWork.Apply(player,packet.Data));}return;}
            if(packet.Kind==25){if(peers.Contains(sender))TeamLandingBatch.Server(sender,ResolvePlayer(sender),packet.Data);return;}
            if(packet.Kind==22){if(peers.Contains(sender)){var player=ResolvePlayer(sender);Reply(sender,MapRoutes.Apply(player,packet.Data));}return;}
            if(packet.Kind==24){if(peers.Contains(sender)&&packet.Data.Length==0)MapRoutes.Snapshot(sender,ResolvePlayer(sender));return;}
            if(packet.Kind==20){if(peers.Contains(sender))MortarPointFire.Server(sender,ResolvePlayer(sender),packet.Data);return;}
            if(packet.Kind==18){if(peers.Contains(sender))TeamLandingZones.Server(sender,ResolvePlayer(sender),packet.Data);return;}
            if(packet.Kind==16){if(peers.Contains(sender))ParachutePlan.Server(sender,ResolvePlayer(sender),packet.Data);return;}
            if(packet.Kind==0)
            {
                if(Encoding.UTF8.GetString(packet.Data)!=Plugin.Version){Reply(sender,"All players need NO Infantry "+Plugin.Version+".");return;}
                peers.Add(sender);
                var player=ResolvePlayer(sender);
                if(player?.HQ!=null)
                {
                    DroneNetwork.ShareUsedRacks(sender,player.HQ);
                    SupplyGlideDelivery.ShareFlights(sender);
                }
                IndirectFire.SendSnapshot(sender,player);
                // Snapshot already includes the current door assignments.
                foreach(var packetPart in Snapshot())sender.Send(packetPart,Channel.Reliable);
                foreach(var ropePacket in PhysicalRopes.Packets(true))sender.Send(ropePacket,Channel.Reliable);
                return;
            }
            if(packet.Kind==12&&peers.Contains(sender)&&packet.Data.Length==8)
            {
                var player=ResolvePlayer(sender);
                if(player==null||player.Aircraft==null||player.Aircraft.persistentID.Id!=BitConverter.ToUInt32(packet.Data,0)||packet.Data[7]>3)return;
                var station=player.Aircraft.weaponStations.FirstOrDefault(s=>s.Number==packet.Data[4]);int index=BitConverter.ToUInt16(packet.Data,5);
                if(station==null||index>=station.Weapons.Count||!(station.Weapons[index] is MountedUnit))return;
                ReplyAircraft(sender,player.Aircraft,InfantryManifest.ReleaseFresh(player.Aircraft,(MountedUnit)station.Weapons[index],(Insertion)packet.Data[7]));return;
            }
            if(packet.Kind==8&&peers.Contains(sender)&&packet.Data.Length==9)
            {
                
                var player=ResolvePlayer(sender);
                byte action=packet.Data[4];
                string text=SquadCommands.Execute(player,BitConverter.ToUInt32(packet.Data,0),action,BitConverter.ToUInt32(packet.Data,5));
                if(player?.Aircraft!=null&&IsAircraftSquadOrder(action))ReplyAircraft(sender,player.Aircraft,text);
                else Reply(sender,text);
                return;
            }
            if(packet.Kind!=1||!peers.Contains(sender)||(packet.Data.Length!=5&&packet.Data.Length!=9))return;
            if(!TakeOrderSlot(sender,.5f))return;
            using(var stream=new MemoryStream(packet.Data))using(var reader=new BinaryReader(stream))
            {
                byte action=reader.ReadByte();uint carrierId=reader.ReadUInt32();
                if(packet.Data.Length!=(action==9?9:5))return;
                var player=ResolvePlayer(sender);
                if(action==8)
                {
                    if(carrierId>1||player==null)return;
                    Reply(sender,NavigationPolicy.Apply(player,carrierId==1));
                    if(player.HQ!=null)sender.Send(new InfantryPacket{Kind=4,Data=new byte[]{(byte)carrierId}},Channel.Reliable);
                    return;
                }
                if(player==null||player.Aircraft==null||player.Aircraft.persistentID.Id!=carrierId){Reply(sender,"You must be flying the transport issuing this order.");return;}
                if(action==9)
                {
                    if(stream.Length-stream.Position!=4)return;
                    ReplyAircraft(sender,player.Aircraft,RecoveredCargo.Release(player.Aircraft,reader.ReadUInt32()));return;
                }
                // The obsolete F8 hold/resume command protocol is gone. Network
                // requests now only apply to the F6 transport system.
                if(action>4&&action!=7&&action!=10&&action!=11&&action!=12&&action!=13&&action!=14&&action!=15&&action!=16&&action!=17&&action!=18&&action!=19&&action!=20&&action!=21&&action!=37&&action!=FieldCabin.UnloadAction&&action!=FieldCabin.UnloadOneAction&&action!=Stabo.Action&&(action<30||action>33))return;
                ReplyAircraft(sender,player.Aircraft,Transport.Execute(player.Aircraft,action));
                if(action>=30&&action<=33)foreach(var peer in peers)peer.Send(new InfantryPacket{Kind=14,Data=DoorRouting.Snapshot()},Channel.Reliable);
                if(action==19||action==20){var bytes=new byte[5];Array.Copy(BitConverter.GetBytes(player.Aircraft.persistentID.Id),bytes,4);bytes[4]=(byte)((IbisDoors.Manual(player.Aircraft)?1:0)|(TransportReadiness.Ordered(player.Aircraft)?2:0));foreach(var peer in peers)peer.Send(new InfantryPacket{Kind=11,Data=bytes},Channel.Reliable);}
                if(action==10||action==17)
                {
                    var aircraft=player.Aircraft;
                    var bytes=new byte[5];Array.Copy(BitConverter.GetBytes(aircraft.persistentID.Id),0,bytes,0,4);
                    bytes[4]=action==10?Transport.AirdropPattern(aircraft):(byte)(Transport.HotDrop(aircraft)?1:0);
                    sender.Send(new InfantryPacket{Kind=(byte)(action==10?5:6),Data=bytes},Channel.Reliable);
                }
            }
        }
        private static void Reply(INetworkPlayer peer,string text)
        {peer.Send(new InfantryPacket{Kind=3,Data=Encoding.UTF8.GetBytes(text)},Channel.Reliable);}
        internal static void ReplyAircraft(INetworkPlayer peer,Aircraft carrier,string text)
        {
            if(!cockpitNoticePeers.Contains(peer)){Reply(peer,text);return;}
            var message=Encoding.UTF8.GetBytes(text);
            var data=new byte[4+message.Length];
            Array.Copy(BitConverter.GetBytes(carrier.persistentID.Id),data,4);
            Array.Copy(message,0,data,4,message.Length);
            peer.Send(new InfantryPacket{Kind=AircraftNoticeKind,Data=data},Channel.Reliable);
        }
        internal static void SendAircraftNotice(Aircraft carrier,string text)
        {
            if(!carrier.IsServer)return;
            var pilot=carrier.Player;
            var peer=pilot?.Owner;
            if(peer==null||pilot.Aircraft!=carrier||!peers.Contains(peer)||!cockpitNoticePeers.Contains(peer))return;
            try{ReplyAircraft(peer,carrier,text);}
            catch(InvalidOperationException){peers.Remove(peer);}
        }
        internal static void Relocate(byte[] data)
        {
            // An operation event, never client authority over member positions.
            if(!NetworkManagerNuclearOption.IsLoaded||!NetworkManagerNuclearOption.i.Server.Active)return;
            foreach(var peer in peers.ToArray())try{peer.Send(new InfantryPacket{Kind=15,Data=data},Channel.Reliable);}catch(Exception){peers.Remove(peer);}
        }
        internal static void RequestFresh(Aircraft a,MountedUnit cargo,Insertion mode)
        {
            var net=NetworkManagerNuclearOption.i;if(net.Server.Active){TransportUI.NoticeFor(a,InfantryManifest.ReleaseFresh(a,cargo,mode));return;}
            var station=F.Get<WeaponStation>(cargo,"weaponStation");if(station==null)return;int index=station.Weapons.IndexOf(cargo);if(index<0)return;
            var data=new byte[8];Array.Copy(BitConverter.GetBytes(a.persistentID.Id),data,4);data[4]=station.Number;Array.Copy(BitConverter.GetBytes((ushort)index),0,data,5,2);data[7]=(byte)mode;
            net.Client.Send(new InfantryPacket{Kind=12,Data=data},Channel.Reliable);
        }
        internal static void RequestSquad(uint id,byte action,uint target)
        {
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active)
            {
                GameManager.GetLocalPlayer<Player>(out var player);
                string text=SquadCommands.Execute(player,id,action,target);
                if(player?.Aircraft!=null&&IsAircraftSquadOrder(action))TransportUI.NoticeFor(player.Aircraft,text);
                else TransportUI.Notice(text);
                return;
            }
            var data=new byte[9];Array.Copy(BitConverter.GetBytes(id),data,4);data[4]=action;Array.Copy(BitConverter.GetBytes(target),0,data,5,4);
            net.Client.Send(new InfantryPacket{Kind=8,Data=data},Channel.Reliable);
        }
        private static bool IsAircraftSquadOrder(byte action)=>action>=3&&action<=5||action==20;
        internal static void RequestNavigation(bool autonomous)
        {
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active){Player player;GameManager.GetLocalPlayer<Player>(out player);TransportUI.Notice(NavigationPolicy.Apply(player,autonomous));return;}
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {writer.Write((byte)8);writer.Write(autonomous?1u:0u);net.Client.Send(new InfantryPacket{Kind=1,Data=stream.ToArray()},Channel.Reliable);}
        }
        internal static void Request(Aircraft carrier,byte action)
        {
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active){TransportUI.NoticeFor(carrier,Transport.Execute(carrier,action));return;}
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {writer.Write(action);writer.Write(carrier.persistentID.Id);net.Client.Send(new InfantryPacket{Kind=1,Data=stream.ToArray()},Channel.Reliable);}
        }
        internal static void RequestRecovered(Aircraft carrier,uint squadId)
        {
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active){TransportUI.NoticeFor(carrier,RecoveredCargo.Release(carrier,squadId));return;}
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {writer.Write((byte)9);writer.Write(carrier.persistentID.Id);writer.Write(squadId);net.Client.Send(new InfantryPacket{Kind=1,Data=stream.ToArray()},Channel.Reliable);}
        }
    }
}
