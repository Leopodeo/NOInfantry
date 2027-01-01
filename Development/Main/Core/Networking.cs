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
        internal uint CommandPlayerId;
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
        internal static SquadState Capture(Squad s)=>Fill(s,null);

        // A writer owns these five scratch arrays, one set per squad size.
        // Never reuse a reader's state or a retained gameplay record.
        internal static SquadState Fill(Squad s,SquadState state)
        {
            int n=s.Members.Length;
            if(state==null||state.Health.Length!=n)
                state=new SquadState{Health=new ushort[n],Loaded=new int[n],Reserve=new int[n],Reload=new float[n],Secondary=new int[n]};
            state.Id=s.Vehicle.persistentID.Id;state.Carrier=s.CarrierId;state.Seat=s.SeatOffset;
            state.Mode=s.Mode;state.CommandOwner=s.CommandOwner;state.CommandPlayerId=s.CommandPlayerId;state.DugIn=s.DugIn;
            for(int i=0;i<n;i++)
            {
                var member=s.Members[i];state.Health[i]=(ushort)Mathf.Clamp(Mathf.RoundToInt(member.Model.Dead?0:member.Part.hitPoints*100),0,10000);
                var gun=member.Weapon as Gun;
                if(gun!=null){state.Loaded[i]=F.Get<int>(gun,"bulletsLoaded");state.Reserve[i]=F.Get<int>(gun,"magazines");state.Reload[i]=F.Get<float>(gun,"timeUntilReload");}
                else {state.Loaded[i]=member.Weapon.ammo;state.Reserve[i]=0;state.Reload[i]=0f;}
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
            s.CommandOwner=CommandOwner;s.CommandPlayerId=CommandPlayerId;
            if(OptionalParachutes)ParachuteKit.Equip(s);
            bool layoutChanged=MagazineLayout.Apply(s);
            for(int i=0;i<Health.Length;i++)
            {
                var member=s.Members[i];
                if(Health[i]>0&&member.Model.Dead)SupplyCare.Return(member,Health[i]/100f);
                member.Part.hitPoints=Health[i]/100f;
                var gun=member.Weapon as Gun;
                if(gun!=null){F.Set(gun,"bulletsLoaded",Loaded[i]);F.Set(gun,"magazines",Reserve[i]);F.Set(gun,"timeUntilReload",Reload[i]);ReplicaFire.Reload(member,gun,Reload[i]);gun.ammo=SquadSupply.GunAmmo(gun);}
                else member.Weapon.ammo=Loaded[i];
                if(member.Secondary!=null&&Secondary!=null)ShortAT.Restore(member.Secondary,Secondary[i]);
            }
            if(layoutChanged&&s.Vehicle.weaponStations!=null)
                foreach(var station in s.Vehicle.weaponStations)
                    if(station!=null){station.AssessAmmo();station.AccountAmmo();}
            s.RefreshCasualties(false);
            if(s.Mode==SquadMode.Deploying&&Mode==SquadMode.Deploying&&s.CarrierId==Carrier&&Deployment!=null)
                Deployment.AdoptRemotePresentation(s.Deployment);
            else if(s.Deployment!=null)s.Deployment.CancelPresentation();
            if(Mode==SquadMode.Boarding&&Boarding!=null)
                Boarding.AdoptBoardingPose(s,s.Mode==SquadMode.Boarding&&s.CarrierId==Carrier?s.Boarding:null);
            else if(s.Boarding!=null)s.Boarding.Clean();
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
        internal const ushort Protocol=77;
        private const byte AircraftNoticeKind=46;
        internal const int RecordsPerPacket=24;
        internal static bool Dirty;
        internal static bool HasRemotePeers => peers.Count != 0;
        internal static bool RemoteClient => clientHandler != null && serverHandler == null;
        private static MessageHandler serverHandler,clientHandler;
        private static readonly HashSet<INetworkPlayer> peers=new HashSet<INetworkPlayer>();
        private static readonly HashSet<INetworkPlayer> cockpitNoticePeers=new HashSet<INetworkPlayer>();
        private static readonly Dictionary<INetworkPlayer,float> requestTimes=new Dictionary<INetworkPlayer,float>();
        private static readonly Dictionary<uint,SquadState> pending=new Dictionary<uint,SquadState>();
        private static float nextHello,nextState,nextRopeState,nextCSAR,nextTransit,nextDirty;
        private static bool helloAcknowledged;
        private static bool massUpdate;
        internal static void PendingMassRefresh()=>massUpdate=true;
        private static float lastPilotSnapshot;
        private static bool hadPilots;

        // Native callback runs for both listen and dedicated servers. Do not wait
        // for the next failed send to discard the disconnected session.
        [HarmonyLib.HarmonyPatch(typeof(NetworkManagerNuclearOption),"OnServerDisconnect")]
        private static class DisconnectPatch
        {
            private static void Postfix(INetworkPlayer __0)
            {
                peers.Remove(__0);
                cockpitNoticePeers.Remove(__0);
                requestTimes.Remove(__0);TransportControls.Forget(__0);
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
            if(!NetworkManagerNuclearOption.IsLoaded){SquadHandoff.Reset();ReplicaFire.Clear();CargoReceipt.Reset();StoreInventory.Clear();TransportControls.Clear();TransportSession.Clear();MagazineLayout.Clear();clientHandler=null;serverHandler=null;massUpdate=false;return;}
            CargoReceipt.Tick();StoreInventory.Tick();TransportControls.Tick();
            // Twenty-four squads per packet may mean several full rosters in
            // this frame. Recompute aircraft masses once after all have arrived.
            if(massUpdate){massUpdate=false;Transport.UpdateMasses();}
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active&&net.Server.MessageHandler!=serverHandler)
            {
                CargoReceipt.Reset();StoreInventory.Clear();TransportControls.Clear();TransportSession.Clear();MagazineLayout.Clear();hadPilots=false;lastPilotSnapshot=nextCSAR=0f;
                SquadHandoff.Reset();TransportSession.ResetPublisher();ReplicaFire.Clear();serverHandler=net.Server.MessageHandler;nextState=nextDirty=nextTransit=0;peers.Clear();cockpitNoticePeers.Clear();requestTimes.Clear();GroundReplicaPose.ResetServer();
                serverHandler.RegisterHandler<InfantryPacket>(ServerMessage,true);
                net.SetModdedServer(true);
                if(GameManager.IsHeadless)
                    Plugin.Log.LogInfo("NO Infantry: dedicated server packet handler ready (protocol "+Protocol+").");
            }
            if(net.Client.Active&&net.Client.MessageHandler!=clientHandler)
            {
                if(!net.Server.Active){SquadHandoff.Reset();CargoReceipt.Reset();StoreInventory.Clear();TransportControls.Clear();}
                TransportSession.Clear();MagazineLayout.Clear();pending.Clear();Embark.ClearFrames();clientHandler=net.Client.MessageHandler;helloAcknowledged=false;nextHello=0;GroundReplicaPose.ResetClient();
                clientHandler.RegisterHandler<InfantryPacket>(ClientMessage,true);
            }
            if(!net.Server.Active){serverHandler=null;peers.Clear();cockpitNoticePeers.Clear();requestTimes.Clear();GroundReplicaPose.ResetServer();}
            if(!net.Client.Active){TransportSession.Clear();MagazineLayout.Clear();clientHandler=null;helloAcknowledged=false;pending.Clear();Embark.ClearFrames();GroundReplicaPose.ResetClient();}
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
            SquadHandoff.Tick(net.Server.Active);
            if(net.Server.Active && MissionManager.IsRunning && peers.Count!=0)
            {
                var settings=TransportSession.Changed(Time.unscaledTime);
                if(settings!=null)
                {
                    var update=new InfantryPacket{Kind=TransportSession.Kind,Data=settings};
                    foreach(var peer in peers.ToArray())
                        try{peer.Send(update,Channel.Reliable);}catch(Exception){peers.Remove(peer);}
                }
                ReplicaFire.Publish(peers);
                CabinDefense.Publish(peers);
                float now=Time.unscaledTime;
                // Keep the 3 s full refresh, and fast updates for physically changing
                // passengers. A single boarding squad no longer serializes an army
                // and every emplacement to every player ten times a second.
                bool heartbeat=now>=nextState;
                bool full=heartbeat||Dirty&&now>=nextDirty;
                if(full||now>=nextTransit)
                {
                    if(heartbeat)nextState=now+3f;
                    if(full){nextDirty=now+.06f;Dirty=false;}
                    nextTransit=now+.1f;
                    var recipients=peers.ToArray();
                    foreach(var packet in Snapshot(!full,full&&!heartbeat,true))
                        foreach(var peer in recipients)try{peer.Send(packet,Channel.Reliable);}catch(Exception){peers.Remove(peer);}
                }
            }
            else ReplicaFire.Clear();
            if(net.Server.Active&&peers.Count>0&&Time.unscaledTime>=nextRopeState){nextRopeState=Time.unscaledTime+.2f;foreach(var packet in PhysicalRopes.Packets())foreach(var peer in peers.ToArray())try{peer.Send(packet,Channel.Reliable);}catch(Exception){peers.Remove(peer);}}
            if(net.Server.Active&&peers.Count>0&&Time.unscaledTime>=nextCSAR)
            {
                nextCSAR=Time.unscaledTime+.2f;
                bool pilots=CSAR.PassengerCount!=0;
                // Always send an explicit empty record on the transition to zero.
                if(pilots||hadPilots||Time.unscaledTime>=lastPilotSnapshot+3f)
                {
                    BroadcastAuthenticated(9,CSAR.Snapshot());lastPilotSnapshot=Time.unscaledTime;
                }
                hadPilots=pilots;
            }
            if(net.Server.Active&&MissionManager.IsRunning&&peers.Count>0&&GroundReplicaPose.Due)GroundReplicaPose.Publish(peers.ToArray());
            if(!MissionManager.IsRunning&&Squad.Live.Count==0){pending.Clear();Embark.ClearFrames();GroundReplicaPose.ResetServer();GroundReplicaPose.ResetClient();}
        }
        private static bool Transiting(Squad s)
        {
            switch(s.Mode)
            {
                case SquadMode.Paradropping:case SquadMode.Boarding:case SquadMode.Deploying:
                case SquadMode.Ejected:case SquadMode.ExternalLift:return true;
                default:return false;
            }
        }
        // Dirty notifications can arrive in bursts during large battles. A
        // change to one vehicle must not force a full reliable broadcast of
        // every idle company. Compare the exact wire data, no lossy hash or
        // field list. The guaranteed refresh and new-player sends are complete.
        private static bool SameRecord(Squad squad,byte[] buffer,int start,int length)
        {
            var old=squad.LastReliableRecord;
            if(old!=null&&old.Length==length)
            {
                int i=0;
                while(i<length&&old[i]==buffer[start+i])i++;
                if(i==length)return true;
            }
            else old=squad.LastReliableRecord=new byte[length];
            Buffer.BlockCopy(buffer,start,old,0,length);
            return false;
        }
        private static IEnumerable<InfantryPacket> Snapshot(bool transitOnly=false,bool changesOnly=false,bool remember=false)
        {
            if(!transitOnly)
            {
                yield return new InfantryPacket{Kind=14,Data=DoorRouting.Snapshot()};
                yield return new InfantryPacket{Kind=33,Data=FieldEmplacements.Snapshot()};
                yield return new InfantryPacket{Kind=36,Data=FieldCabin.Snapshot()};
            }
            // Never rely on the average soldier count. A ten-member parachute
            // record can include more data than an entire small ground squad.
            // Protocol 77 also carries the commanding player's session ID.
            MemoryStream stream=null;
            BinaryWriter writer=null;
            SquadState[] scratch=null;
            int count=0;
            try
            {
                foreach(var squad in Squad.Live)
                {
                    if(squad==null||!squad.Initialized||squad.Vehicle==null||squad.Vehicle.disabled||
                        transitOnly&&!squad.PushWeaponState&&!Transiting(squad))continue;
                    if(squad.Mode==SquadMode.Boarding&&squad.Boarding!=null&&Embark.Snapshot(squad,out var frame))
                        yield return frame;
                    var layout=MagazineLayout.For(squad,!remember);
                    if(layout!=null)yield return new InfantryPacket{Kind=MagazineLayout.Kind,Data=layout};
                    if(stream==null)
                    {
                        stream=new MemoryStream(2048);
                        writer=new BinaryWriter(stream);
                        writer.Write((ushort)0);
                    }
                    int start=(int)stream.Position;
                    if(scratch==null)scratch=new SquadState[Catalog.MaxMembers+1];
                    int members=squad.Members.Length;
                    WriteState(writer,scratch[members]=SquadState.Fill(squad,scratch[members]));
                    if(remember)
                    {
                        squad.PushWeaponState=false;
                        // Transitions into and out of a transfer must be sent,
                        // even if the final ground state equals the pre-flight one.
                        if(Transiting(squad))squad.LastReliableRecord=null;
                        else if(SameRecord(squad,stream.GetBuffer(),start,(int)stream.Position-start)&&changesOnly)
                        {
                            stream.SetLength(start);stream.Position=start;continue;
                        }
                    }
                    if(stream.Length>24000||count>=RecordsPerPacket)
                    {
                        int extra=(int)stream.Position-start;
                        if(extra>23998)throw new InvalidDataException("Single infantry state exceeds the network payload limit.");
                        var packet=Batch(stream,start,count);
                        Buffer.BlockCopy(stream.GetBuffer(),start,stream.GetBuffer(),2,extra);
                        stream.SetLength(2+extra);
                        stream.Position=2+extra;
                        count=0;
                        yield return packet;
                    }
                    count++;
                }
                if(count>0)yield return Batch(stream,(int)stream.Length,count);
                else if(!transitOnly&&!changesOnly)yield return new InfantryPacket{Kind=2,Data=new byte[2]};
            }
            finally{writer?.Dispose();}
        }
        private static InfantryPacket Batch(MemoryStream stream,int length,int count)
        {
            var bytes=new byte[length];
            Buffer.BlockCopy(stream.GetBuffer(),0,bytes,0,length);
            bytes[0]=(byte)count;
            bytes[1]=(byte)(count>>8);
            return new InfantryPacket{Kind=2,Data=bytes};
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
            writer.Write(s.Id);writer.Write(s.CommandOwner);writer.Write(s.CommandPlayerId);writer.Write((byte)s.Mode);writer.Write(s.Carrier);writer.Write(s.Seat);writer.Write(s.DugIn);writer.Write(s.HoldFire);writer.Write(s.BikeRiding);writer.Write(s.MortarAutomatic);writer.Write(s.AutoRescue);writer.Write(s.FieldRescueCredit);writer.Write(s.AutonomousObjectives);writer.Write(s.ManualDestination);writer.Write(s.HasDestination);writer.Write(s.EditorHold);writer.Write(s.OptionalParachutes);writer.Write(s.AdaptiveGroundFormation);writer.Write(Mathf.Clamp(s.AdaptiveFormationScale,.3f,1f));writer.Write((byte)s.Health.Length);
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
            foreach(var m in f.Members){w.Write((byte)m.Phase);WriteVector(w,m.Position);WriteVector(w,m.Velocity);w.Write(m.Age);w.Write(m.CabinStand);
                // At the maximum walking multiplier a subtraction of two
                // accumulated distances can yield 8.00001 on an 8 m/s step.
                w.Write(Mathf.Clamp(m.CabinSpeed,0f,8f));w.Write(m.CabinYaw);WriteVector(w,m.CarrierLocal);w.Write((sbyte)m.ExitLane);}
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
            var s=new SquadState{Id=reader.ReadUInt32(),CommandOwner=reader.ReadUInt64(),CommandPlayerId=reader.ReadUInt32(),Mode=(SquadMode)reader.ReadByte(),Carrier=reader.ReadUInt32(),Seat=reader.ReadInt32(),DugIn=reader.ReadBoolean(),HoldFire=reader.ReadBoolean(),BikeRiding=reader.ReadBoolean(),MortarAutomatic=reader.ReadBoolean(),AutoRescue=reader.ReadBoolean(),FieldRescueCredit=reader.ReadBoolean(),AutonomousObjectives=reader.ReadBoolean(),ManualDestination=reader.ReadBoolean(),HasDestination=reader.ReadBoolean(),EditorHold=reader.ReadBoolean(),OptionalParachutes=reader.ReadBoolean(),AdaptiveGroundFormation=reader.ReadBoolean(),AdaptiveFormationScale=reader.ReadSingle()};
            if(!Finite(s.AdaptiveFormationScale)||s.AdaptiveFormationScale<.29f||s.AdaptiveFormationScale>1.01f)throw new InvalidDataException("Invalid adaptive formation scale.");
            int count=reader.ReadByte();if(count<1||count>Catalog.MaxMembers||s.Mode>SquadMode.ExternalLift||s.Seat<0||s.Seat>=CargoSlotLayout.MercatorMaximum)throw new InvalidDataException("Malformed squad state.");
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
                // This is an authoritative per-member inventory metadata value, not a squad-size limit.
                // The same bounded integer range as other carried item counts avoids rejecting valid passenger states.
                s.Secondary[i]=reader.ReadInt32();if(s.Secondary[i]<0||s.Secondary[i]>200)throw new InvalidDataException("Invalid secondary equipment supply.");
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
            if(packet.Kind==SupportBrief.Report){SupportBrief.Receive(packet.Data);return;}
            if(packet.Kind==SquadHandoff.Kind){SquadHandoff.Receive(packet.Data);return;}
            if(packet.Kind==EngineeringWork.ProgressKind){EngineeringWork.ReceiveProgress(packet.Data);return;}
            if(packet.Kind==FieldSpotter.Kind){FieldSpotter.Receive(packet.Data);return;}
            if(packet.Kind==CabinDefense.Kind){CabinDefense.Receive(packet.Data);return;}
            if(packet.Kind==ReplicaFire.Kind){ReplicaFire.Receive(packet.Data);return;}
            if(packet.Kind==MagazineLayout.Kind){MagazineLayout.Receive(packet.Data);return;}
            if(packet.Kind==TransportControls.Kind){TransportControls.Receive(packet.Data);return;}
            if(packet.Kind==CargoReceipt.Kind){CargoReceipt.Receive(packet.Data);return;}
            if(packet.Kind==TransportSession.Kind)
            {
                // Successful receipt is an acknowledgement even on a map with
                // zero squads. Never leave a new peer polling the whole scene.
                if(TransportSession.Receive(packet.Data))helloAcknowledged=true;
                return;
            }
            if(packet.Kind==Embark.FrameKind){Embark.ReadFrame(packet.Data);return;}
            if(packet.Kind==Dismount.ExitPoseKind){Dismount.ReceiveExit(packet.Data);return;}
            if(packet.Kind==GroundReplicaPose.Kind){GroundReplicaPose.Receive(packet.Data);return;}
            if(packet.Kind==MoraleCloud.PacketKind){MoraleCloud.Receive(packet.Data);return;}
            if(packet.Kind==MapOrderReceipt.ReceiptKind)
            {
                if(MapOrderReceipt.Decode(packet.Data,out var receipt))MapOrderReceipt.Deliver(receipt);
                return;
            }
            if(packet.Kind==SupplyGlideDelivery.StateKind){SupplyGlideDelivery.Receive(packet.Data);return;}
            if(packet.Kind==DroneNetwork.RackKind){StoreInventory.Receive(packet.Data,false);return;}
            if(packet.Kind==FpvSquad.StateKind){FpvSquad.Receive(packet.Data);return;}
            if(packet.Kind==GroundDroneLauncher.StateKind){GroundDroneLauncher.Receive(packet.Data);return;}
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
                    var state=ReadState(reader);Embark.Match(state);Unit unit;
                    var squad=new PersistentID{Id=state.Id}.TryGetUnit(out unit)&&unit!=null?unit.GetComponent<Squad>():null;
                    if(squad!=null&&squad.Initialized)
                    {
                        pending.Remove(state.Id);
                        bool mass=state.Carrier!=0||squad.CarrierId!=0;
                        state.Apply(squad);
                        massUpdate|=mass;
                    }
                    else if(pending.Count<1024||pending.ContainsKey(state.Id))pending[state.Id]=state;
                }
            }
        }
        internal static void BroadcastMortarPoint(FactionHQ hq,byte[] data)
        {BroadcastFaction(hq,21,data);}
        internal static void BroadcastFaction(FactionHQ hq,byte kind,byte[] data)
        {
            var net=NetworkManagerNuclearOption.i;if(hq==null||net==null||!net.Server.Active)return;
            // The lobby list can already be empty after launching a mission.
            // Resolve the live connected player exactly as we do for incoming
            // orders, including the identity and current faction checks.
            foreach(var peer in peers.ToArray())
                if (ResolvePlayer(peer)?.HQ == hq) SendAuthenticated(peer,kind,data);
        }
        internal static void BroadcastAuthenticated(byte kind,byte[] data)
        {
            var net=NetworkManagerNuclearOption.i;
            if(net==null||!net.Server.Active)return;
            foreach(var peer in peers.ToArray())
                try{peer.Send(new InfantryPacket{Kind=kind,Data=data},Channel.Reliable);}
                catch(Exception){peers.Remove(peer);}
        }
        internal static void SendAuthenticated(INetworkPlayer peer,byte kind,byte[] data)
        {
            if(peer==null||!peers.Contains(peer))return;
            try{peer.Send(new InfantryPacket{Kind=kind,Data=data},Channel.Reliable);}
            catch(Exception){peers.Remove(peer);cockpitNoticePeers.Remove(peer);requestTimes.Remove(peer);TransportControls.Forget(peer);}
        }
        internal static void ApplyPending(Squad squad)
        {SquadState state;if(!squad.Server&&pending.TryGetValue(squad.Vehicle.persistentID.Id,out state)){pending.Remove(state.Id);state.Apply(squad);massUpdate|=state.Carrier!=0;}}
        internal static bool VisibleTo(INetworkPlayer peer,Unit unit) =>
            peer!=null && peers.Contains(peer) && unit!=null && unit.IsServer &&
            unit.NetId!=0 && unit.Identity!=null && unit.Identity.observers.Contains(peer);

        internal static void ForConnected(Action<INetworkPlayer,Player> visitor)
        {
            if(visitor==null||peers.Count==0||!NetworkManagerNuclearOption.IsLoaded||
                !NetworkManagerNuclearOption.i.Server.Active)return;
            // A failed send can discard a connection. Visit a consistent snapshot.
            foreach(var peer in peers.ToArray())
            {
                var player=ResolvePlayer(peer);
                if(player!=null&&peers.Contains(peer))visitor(peer,player);
            }
        }

        // A pilot can leave the aircraft or switch team while an order is in
        // flight. Check both ownership links on the server at execution time.
        internal static bool Controls(Player pilot,Aircraft aircraft) =>
            pilot!=null && pilot.HQ!=null && aircraft!=null && aircraft.IsServer &&
            !aircraft.disabled && aircraft.Player==pilot && pilot.Aircraft==aircraft &&
            aircraft.HQ.Value==pilot.HQ;

        private static Player ResolvePlayer(INetworkPlayer sender)
        {
            // Use the same authoritative connection identity as the native map RPC.
            if(sender!=null && PlayerHelper.TryGetPlayer<Player>(sender,out var player) && player!=null && player.Owner==sender)
                return player;
            return null;
        }
        internal static bool Authenticated(INetworkPlayer peer,Player player)
            => peer!=null&&peers.Contains(peer)&&player!=null&&ResolvePlayer(peer)==player;
        private static bool TakeOrderSlot(INetworkPlayer sender,float interval)
        {
            float now=Time.unscaledTime;
            if(requestTimes.TryGetValue(sender,out var deadline)&&now<deadline)return false;
            requestTimes[sender]=now+interval;
            return true;
        }
        private static void ServerMessage(INetworkPlayer sender,InfantryPacket packet)
        {
            if(packet.Kind==SquadHandoff.Kind)
            {
                if(peers.Contains(sender))SquadHandoff.Handle(sender,ResolvePlayer(sender),packet.Data);
                return;
            }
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
                if(!Controls(pilot,pilot?.Aircraft)||!TakeOrderSlot(sender,.15f))return;
                Reply(sender,SupplyGlideStore.Launch(pilot.Aircraft,packet.Data[0]));
                return;
            }
            if(packet.Kind==DroneNetwork.LaunchKind||packet.Kind==DroneNetwork.OrderKind)
            {
                if(!peers.Contains(sender))return;
                var controller=ResolvePlayer(sender);
                if(controller==null||packet.Kind==DroneNetwork.LaunchKind&&!Controls(controller,controller.Aircraft))return;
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
                bool joined=peers.Add(sender);
                // Late joins can precede the aircraft's own network spawn by
                // more than one load screen. The exact receipt is idempotent.
                CargoReceipt.Share(sender);
                sender.Send(new InfantryPacket{Kind=TransportSession.Kind,Data=TransportSession.Limits()},Channel.Reliable);
                var player=ResolvePlayer(sender);
                if(player?.HQ!=null)
                {
                    StoreInventory.Share(sender,player.HQ);
                    SupplyGlideDelivery.ShareFlights(sender);
                }
                IndirectFire.SendSnapshot(sender,player);
                // The repeated hello refreshes session settings and the flight
                // overlays. Existing peers receive full manifests every 3 s and
                // live pose/rope packets. Avoid streaming a whole battle again
                // when a client refreshes its settings during a deployment.
                if(joined)
                {
                    foreach(var packetPart in Snapshot())sender.Send(packetPart,Channel.Reliable);
                    GroundReplicaPose.Share(sender);
                    TransportControls.Share(sender);
                    foreach(var ropePacket in PhysicalRopes.Packets(true))sender.Send(ropePacket,Channel.Reliable);
                }
                return;
            }
            if(packet.Kind==12&&peers.Contains(sender)&&packet.Data.Length==8)
            {
                var player=ResolvePlayer(sender);
                if(!Controls(player,player?.Aircraft)||player.Aircraft.persistentID.Id!=BitConverter.ToUInt32(packet.Data,0)||packet.Data[7]>3||player.Aircraft.weaponStations==null)return;
                var station=player.Aircraft.weaponStations.FirstOrDefault(s=>s!=null&&s.Number==packet.Data[4]);int index=BitConverter.ToUInt16(packet.Data,5);
                if(station?.Weapons==null||index>=station.Weapons.Count||!(station.Weapons[index] is MountedUnit mount)||mount==null||mount.attachedUnit!=player.Aircraft||!Catalog.Is(mount.definition))return;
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
            // Controls have their own bounded allowance. Keep the existing
            // checks on actual releases, pickup, combat and movement requests.
            if(TransportControls.IsChoice(packet.Data[0]))
            {
                if(packet.Data.Length!=5||!TransportControls.Accept(sender))return;
            }
            else if(!TakeOrderSlot(sender,.5f))return;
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
                if(!Controls(player,player?.Aircraft)||player.Aircraft.persistentID.Id!=carrierId){Reply(sender,"You must be flying the transport issuing this order.");return;}
                if(action==9)
                {
                    if(stream.Length-stream.Position!=4)return;
                    ReplyAircraft(sender,player.Aircraft,RecoveredCargo.Release(player.Aircraft,reader.ReadUInt32()));return;
                }
                // The obsolete F8 hold/resume command protocol is gone. Network
                // requests now only apply to the F6 transport system.
                if(action>4&&action!=7&&action!=10&&action!=11&&action!=12&&action!=13&&action!=14&&action!=15&&action!=16&&action!=17&&action!=18&&action!=19&&action!=20&&action!=21&&action!=37&&action!=FieldCabin.UnloadAction&&action!=FieldCabin.UnloadOneAction&&action!=Stabo.Action&&(action<30||action>33))return;
                ReplyAircraft(sender,player.Aircraft,Transport.Execute(player.Aircraft,action));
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
