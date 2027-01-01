using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        const byte Join=110, StateInput=111, Leave=112, Grant=113, StatePose=114;
        const byte ServiceScan=123, ServiceList=124;
        static readonly Dictionary<uint,Station> observers=new();
        static readonly Dictionary<uint,float> retired=new();
        static readonly List<uint> expired=new();
        static VehicleIntent previous;
        static uint previousCard;
        static bool lastStopped;
        static byte localTrigger;
        static Unit Find(uint id,uint net)
        {
            if(id==0||net==0||!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||
                unit.NetId!=net||unit.disabled)return null;
            return unit;
        }
        static void Send(byte kind,byte[] data,Channel channel=Channel.Reliable)
        {
            if(!Ready||Host)return;
            var client=NetworkManagerNuclearOption.i.Client;
            if(!client.Active)return;
            try{client.Send(new InfantryPacket{Kind=kind,Data=data},channel);}
            catch(InvalidOperationException){ }
        }
        static void Request(uint request,Unit unit,uint link,VehicleSeat seat)
        {
            using var stream=new MemoryStream(17);using var w=new BinaryWriter(stream);
            w.Write(request);w.Write(unit.persistentID.Id);w.Write(unit.NetId);
            w.Write(link);w.Write((byte)seat);
            Send(Join,stream.ToArray());
        }
        static void SendLeave(uint token,uint request)
        {
            using var stream=new MemoryStream(8);using var w=new BinaryWriter(stream);
            w.Write(token);w.Write(request);
            Send(Leave,stream.ToArray());
        }
        static void Feedback(VehicleResult result)
        {
            if(result==VehicleResult.Granted)return;
            Vcs.Notify(result switch
            {
                VehicleResult.Occupied=>"This station is occupied. Choose another seat.",
                VehicleResult.Permission=>"Vehicle unavailable. Check faction and crew access.",
                VehicleResult.Reserved=>"Reserved vehicle. Its owner must be aboard to share seats.",
                VehicleResult.Airborne=>"Land and stop your aircraft before joining a crew.",
                VehicleResult.OutOfReach=>"Use a rifleman at a clear passenger door.",
                VehicleResult.Slow=>"Wait a moment before switching seats.",
                VehicleResult.Missing=>"No usable weapon in that station.",
                VehicleResult.Leave=>"Crew assignment ended.",
                _=>"Vehicle unavailable."
            });
        }
        static void Receipt(INetworkPlayer peer,uint request,VehicleResult result,Station l)
        {
            if(peer==null)
            {
                if(request!=0&&request==pending)pending=0;
                Feedback(result);return;
            }
            if(!SquadNet.peers.Contains(peer))return;
            Unit unit=result==VehicleResult.Granted?l?.Unit:null;
            using var stream=new MemoryStream(22);using var w=new BinaryWriter(stream);
            w.Write(request);w.Write((byte)result);w.Write(l?.Token??0);
            w.Write(unit?unit.persistentID.Id:0u);w.Write(unit?unit.NetId:0u);
            w.Write(l?.Assignment??0);w.Write((byte)(l?.Role??VehicleSeat.Passenger));
            SquadNet.SendAuthenticated(peer,Grant,stream.ToArray());
        }
        // A reliable, token-only release retires the old observer immediately.
        // Pose packets are unordered and may still arrive after the handoff.
        static void AnnounceDeparture(Station l)
        {
            if(!Host||!SquadNet.HasRemotePeers||!l.Unit)return;
            var data=new byte[22];
            data[4]=(byte)VehicleResult.Leave;
            Buffer.BlockCopy(BitConverter.GetBytes(l.Token),0,data,5,4);
            SquadNet.ForConnected((peer,p)=>
            {
                if(peer!=l.Peer&&SquadNet.VisibleTo(peer,l.Unit)&&
                    (!l.Door||l.Passenger&&SquadNet.VisibleTo(peer,l.Passenger.Vehicle)))
                    SquadNet.SendAuthenticated(peer,Grant,data);
            });
        }
        static void Confirm(byte[] data)
        {
            if(data.Length!=22)return;
            uint request=BitConverter.ToUInt32(data,0),token=BitConverter.ToUInt32(data,5);
            var result=(VehicleResult)data[4];
            if(result==VehicleResult.Leave)
            {
                if(token==0)return;
                retired[token]=Time.unscaledTime+VehicleRules.Timeout;
                DropObserver(token);
                if(mine?.Token==token){Remove(mine);Feedback(result);}
                return;
            }
            if(request==0||request!=pending)
            {
                if(result==VehicleResult.Granted&&token!=0&&token!=mine?.Token)SendLeave(token,0);
                return;
            }
            pending=0;
            if(result!=VehicleResult.Granted){Feedback(result);return;}
            Unit unit=Find(BitConverter.ToUInt32(data,9),BitConverter.ToUInt32(data,13));
            uint link=BitConverter.ToUInt32(data,17);
            var seat=(VehicleSeat)data[21];
            if(link==0&&token!=0)VcsLink.ReceivedVehicleGrant();
            Squad s=link==0?null:VcsLink.Local;
            if(token==0||!unit||seat<VehicleSeat.Commander||seat>VehicleSeat.Starboard||
                link!=0&&(!Riding(s,unit)||VcsLink.Assignment(s)!=link||(uint)VcsLink.Index>=s.Members.Length)||
                VehicleRules.Door(seat)&&(!s||!(unit is Aircraft))||!VehicleRules.Door(seat)&&!(unit is GroundVehicle))
            {
                SendLeave(token,0);Remove(mine);Feedback(VehicleResult.Invalid);return;
            }
            var prior=mine;
            Remove(mine);
            DropObserver(token);
            var l=new Station{Role=seat,Unit=unit,Player=Resolve(null),Passenger=s,Soldier=s?s.Members[VcsLink.Index]:null,
                Request=request,Token=token,Assignment=link,Last=Time.unscaledTime};
            l.Mounts=l.Door?PersonalWeapon(l.Soldier):WeaponsOn(l.Ground);
            Setup(l);
            if(CarryBrake(prior,l))l.Park();
            BeginLocal(l);
        }
        static void Transmit(Station l)
        {
            var input=l.Input;
            // Keep the original hull-space encoding until a new host has
            // advertised stabilized input in the owner's ground-seat pose.
            bool world=l.Stabilized&&l.WorldPeer;
            if(world){input.Pitch=l.GunPitch;input.Azimuth=l.GunYaw;}
            else if(l.Stabilized)Station.SetDirection(ref input,l.Unit.transform.InverseTransformDirection(l.Axis));
            if(input.Fire&&!previous.Fire)++localTrigger;
            uint card=l.Order?.Serial??0;
            bool stop=l.Stabilized&&world&&l.HoldBearing&&l.Order==null&&!input.AutoGun;
            bool firstStop=stop&&(!lastStopped||input.Weapon!=previous.Weapon);
            bool changed=stop!=lastStopped||input.Flags!=previous.Flags||input.Weapon!=previous.Weapon||
                previousCard!=card;
            previousCard=card;
            previous=input;
            if(!changed&&Time.unscaledTime<l.Next)return;
            l.Next=Time.unscaledTime+.04f;
            using var stream=new MemoryStream(card==0?27:44);using var w=new BinaryWriter(stream);
            if(firstStop)l.LastStop=l.Sequence+1;
            lastStopped=stop;
            w.Write(l.Token);w.Write(++l.Sequence);
            w.Write(input.Turn);w.Write(input.Throttle);w.Write(input.Azimuth);w.Write(input.Pitch);
            bool phase=world&&l.GridPeer&&l.Role==VehicleSeat.Commander&&l.GunPhase;
            w.Write((byte)(input.Flags|(world?32:0)|(stop?64:0)|(phase?128:0)));
            w.Write(input.Weapon);w.Write(localTrigger);
            if(card!=0)
            {
                w.Write(card);w.Write(l.Order.Contact);
                bool grid=world&&l.GridPeer&&l.Order.FixedGrid;
                var point=grid?l.Order.Grid:l.Order.Offset;
                // Bit zero keeps the established wire format for older hosts.
                // A mark never requests a shot. Only input.Fire does that.
                w.Write(point.x);w.Write(point.y);w.Write((byte)(1|(grid?2:0)));
            }
            // Deliver the release edge even when a motion packet was dropped.
            // Newer sequence numbers always supersede a delayed reliable edge.
            Send(StateInput,stream.ToArray(),firstStop?Channel.Reliable:Channel.Unreliable);
        }

        static void Receive(INetworkPlayer peer,InfantryPacket packet)
        {
            var b=packet.Data;
            if(!Host||peer==null||!SquadNet.peers.Contains(peer)||b==null)return;
            if(packet.Kind==Join&&b.Length==17)
            {
                uint id=BitConverter.ToUInt32(b,0);
                if(id==0)return;
                if(requests.TryGetValue(peer,out var until)&&Time.unscaledTime<until)
                {Receipt(peer,id,VehicleResult.Slow,null);return;}
                requests[peer]=Time.unscaledTime+.075f;
                Acquire(peer,id,Find(BitConverter.ToUInt32(b,4),BitConverter.ToUInt32(b,8)),
                    BitConverter.ToUInt32(b,12),(VehicleSeat)b[16]);
                return;
            }
            var l=Owned(peer);
            if(l==null)return;
            if(packet.Kind==ServiceScan)
            {
                if(b.Length>=4&&BitConverter.ToUInt32(b,0)==l.Token)ReceiveServiceScan(peer,l,b);
                return;
            }
            if(packet.Kind==CrewRequest){ReceiveCrew(peer,l,b);return;}
            if(packet.Kind==Leave&&b.Length==8)
            {
                if(BitConverter.ToUInt32(b,0)==l.Token||BitConverter.ToUInt32(b,4)==l.Request)Remove(l);
                return;
            }
            if(packet.Kind!=StateInput||b.Length!=27&&b.Length!=44||BitConverter.ToUInt32(b,0)!=l.Token)return;
            uint sequence=BitConverter.ToUInt32(b,4);
            var input=new VehicleIntent{Turn=BitConverter.ToSingle(b,8),Throttle=BitConverter.ToSingle(b,12),
                Azimuth=BitConverter.ToSingle(b,16),Pitch=BitConverter.ToSingle(b,20),Weapon=b[25]};
            bool world=l.Stabilized&&(b[24]&32)!=0;
            bool stopped=world&&(b[24]&64)!=0;
            bool phase=(b[24]&128)!=0;
            if(phase&&(!world||l.Role!=VehicleSeat.Commander))return;
            if(stopped&&(b.Length!=27||(b[24]&16)!=0))return;
            if(!VehicleRules.Newer(sequence,l.Sequence)||!input.Read(world?(byte)(b[24]&31):b[24])||
                !VehicleRules.ValidAim(l.Role,input.Azimuth,input.Pitch)||input.Weapon>=Math.Max(1,l.Mounts.Length))return;
            if(l.Stabilized&&!world)
                Station.SetDirection(ref input,l.Unit.transform.rotation*Quaternion.Euler(input.Pitch,input.Azimuth,0)*Vector3.forward);
            l.WorldPeer=world;
            if(l.Role==VehicleSeat.Commander)
            {
                if(phase)l.GridPeer=true;
                if(!l.Weapons||l.GridPeer&&phase!=l.GunPhase)
                {
                    // A real gunner pre-empts every commander weapon intent,
                    // including AUTO, trigger edges and queued target cards.
                    // Keep the commander's independent driver controls live.
                    l.Input.Turn=input.Turn;l.Input.Throttle=input.Throttle;
                    l.Input.Brake=input.Brake;l.Input.AutoDrive=input.AutoDrive;
                    l.Input.Fire=false;l.PressUntil=0;l.Rearm=true;
                    l.Trigger=b[26];l.Sequence=sequence;l.Last=Time.unscaledTime;
                    return;
                }
            }
            if(l.Role==VehicleSeat.Driver)input.Fire=false;
            bool retained=false;
            if(l.Role==VehicleSeat.Gunner)
            {
                // A solo gunner can also request a stop for a deployable store.
                // No gunner can supply acceleration or displace a human driver.
                retained=FreeDriver(l)&&input.Brake&&!input.AutoDrive;
                input.AutoDrive=!retained;input.Brake=retained;
                input.Turn=input.Throttle=0;
            }
            else if(l.Door)input.AutoDrive=true;
            if(!l.Stabilized)input.AutoGun=false;
            if(input.AutoGun)input.Fire=false;
            bool hadMark=l.Order!=null||l.Rejected!=0;
            if(b.Length==44)
            {
                if(input.AutoGun||b[43]>3||!FireDesk(l))return;
                uint serial=BitConverter.ToUInt32(b,27),id=BitConverter.ToUInt32(b,31);
                bool grid=(b[43]&2)!=0;
                if(serial==0||grid&&(!world||id!=0))return;
                l.Rejected=0;
                var address=new Vector2(BitConverter.ToSingle(b,35),BitConverter.ToSingle(b,39));
                var offset=address;
                bool same=l.Order!=null&&l.Order.Serial==serial;
                bool consistent=!same||l.Order.FixedGrid==grid&&(!grid||l.Order.Grid.Equals(address));
                if(grid)
                {
                    // Resolve a bounded horizontal request in the host world.
                    // Retransmission cannot drag a mark along with the hull.
                    var origin=l.Unit.transform.position.ToGlobalPosition();
                    offset=same?l.Order.Offset:address-new Vector2(origin.x,origin.z);
                }
                // Respect the inhibit bit from older clients, including
                // buffered trigger edges that might arrive out of order.
                if((b[43]&1)==0){input.Fire=false;l.PressUntil=0;l.Trigger=b[26];}
                if(consistent&&AcceptOrder(l,input.Weapon,serial,id,offset))
                {
                    if(grid&&!same){l.Order.FixedGrid=true;l.Order.Grid=address;}
                }
                else
                {
                    // A stale sight after packet loss must never turn into a
                    // manual shot or strand the driver's still-valid inputs.
                    CancelOrder(l);l.PressUntil=0;l.Rearm=true;l.Rejected=serial;
                    input.Fire=false;
                }
            }
            else if(hadMark)
            {
                CancelOrder(l);l.Rejected=0;l.Rearm=true;
            }
            // After a lost stream, do not interpret a delayed press as a
            // fresh shot. Require one released sample before rearming.
            if(l.Rearm)
            {
                l.Rearm=input.Fire||l.Rejected!=0;
                input.Fire=false;
                l.PressUntil=0;
            }
            else if(l.Input.Weapon!=input.Weapon)l.PressUntil=0;
            else if(l.Trigger!=b[26])l.PressUntil=Time.time+.085f;
            // End provisional protection only when an input for this seat
            // has actually been accepted. Normal driver braking uses input.Brake.
            if(stopped)
            {
                // Capture the server's actual mount once. Keep the captured
                // world bearing on subsequent heartbeat samples, even if an
                // owner saw a slightly different pose under packet loss.
                if(!l.HoldBearing||input.Weapon!=l.Input.Weapon)
                {
                    l.Input.Weapon=input.Weapon;
                    l.Input.AutoGun=false;l.FreezeBore();l.ReplyStop=true;
                }
                input.Azimuth=l.Input.Azimuth;input.Pitch=l.Input.Pitch;
            }
            l.HoldBearing=stopped;
            if(!stopped)l.ReplyStop=false;
            l.ParkBrake=retained;
            l.Trigger=b[26];l.Sequence=sequence;l.Last=Time.unscaledTime;l.Input=input;
        }

        static void Publish(Station l)
        {
            if(!SquadNet.HasRemotePeers||Time.unscaledTime<l.Next)return;
            l.Next=Time.unscaledTime+.07f;
            if(l.Peer!=null&&l.Desk==OperatorDesk.Artillery)
                VcsShellTracks.Send(l.Peer,l.Token,l.Frame+1,l.Unit);
            using var stream=new MemoryStream(53);using var w=new BinaryWriter(stream);
            w.Write(l.Token);w.Write(++l.Frame);w.Write(l.Unit.persistentID.Id);w.Write(l.Unit.NetId);
            var source=l.Door?l.Passenger.Vehicle:null;
            w.Write(source?source.persistentID.Id:0u);w.Write(source?source.NetId:0u);
            // A soldier index only applies to an aircraft door. Ground
            // observers need to distinguish a manual driver from AI.
            w.Write((byte)l.Role);w.Write((byte)(l.Door?l.Soldier?.RuntimeIndex??0:l.Manual?1:0));
            bool open=l.Ground&&gates.TryGetValue(l.Ground,out var held)&&(held.Owner!=null||held.Committed);
            int panel=l.Ground?((open?16:0)|(Transferring(l.Ground)?32:0)|(l.Limiter<<6)):0;
            w.Write((byte)((l.Helm?1:0)|(l.Weapons?2:0)|(l.Hatch?4:0)|(l.Operated!=null?8:0)|panel));
            // The observing clients already receive the commanded bore axis.
            var legacy=l.Input;
            if(l.Stabilized)Station.SetDirection(ref legacy,l.Unit.transform.InverseTransformDirection(l.Axis));
            w.Write(l.Input.Weapon);w.Write(legacy.Azimuth);w.Write(legacy.Pitch);
            var visible=new InfantryPacket{Kind=StatePose,Data=stream.ToArray()};
            // Byte 25 is a soldier index on doors and a drive flag for observers.
            // Only the owning ground crew sees capability/coordinate flags here.
            if(l.Stabilized)
            {
                // Only the authority knows when a dedicated driver has
                // claimed the hull. A stale brake echo is not a new order.
                bool crewDrive=l.Role==VehicleSeat.Gunner&&!FreeDriver(l);
                // With no track or hold token, the operator already has the desired
                // direction. Return the actual mount angle in those unused floats
                // so a faster client cannot run far ahead of the simulated drive.
                var pose=l.Input;
                var bore=l.Peer!=null&&l.WorldPeer&&l.Weapons&&!l.Input.AutoGun&&
                    l.Order==null&&l.Rejected==0&&!l.HoldBearing?l.PhysicalBore:Vector3.zero;
                bool measured=bore.sqrMagnitude>.5f;
                if(measured)Station.SetDirection(ref pose,bore);
                // The two unused owner-only bits advertise fixed ground
                // requests and the commander's current manual control phase.
                int phase=l.Role==VehicleSeat.Commander&&l.GunPhase?2:0;
                // Ground seats do not use bytes 16-23 (the aircraft door
                // passenger identity). Only the operator gets cycle timing.
                stream.Position=16;w.Write(l.CycleLength);w.Write(l.CycleLeft);
                stream.Position=25;w.Write((byte)(128|4|phase|(l.WorldPeer?64:0)|(l.Manual?1:0)|(l.HoldBearing?32:0)|(crewDrive?16:0)|(measured?8:0)));
                stream.Position=28;
                w.Write(measured?pose.Azimuth:l.WorldPeer?l.GunYaw:legacy.Azimuth);
                w.Write(measured?pose.Pitch:l.WorldPeer?l.GunPitch:legacy.Pitch);
            }
            // Only the operator gets ammunition totals and the selected contact.
            w.Write((byte)l.Signal);w.Write(l.Shots);w.Write(l.Loaded);w.Write(l.Reserve);
            w.Write(l.Target?l.Target.persistentID.Id:0u);
            if(l.Order!=null||l.Rejected!=0)w.Write(l.Order?.Serial??l.Rejected);
            else if(l.HoldBearing&&l.Stabilized)w.Write(l.Sequence);
            var own=new InfantryPacket{Kind=StatePose,Data=stream.ToArray()};
            bool ack=l.ReplyStop&&l.HoldBearing||l.PriorityUpdate;
            l.ReplyStop=l.PriorityUpdate=false;
            SquadNet.ForConnected((peer,p)=>
            {
                if(peer!=l.Peer&&(!SquadNet.VisibleTo(peer,l.Unit)||source&&!SquadNet.VisibleTo(peer,source)))return;
                try{peer.Send(peer==l.Peer?own:visible,ack&&peer==l.Peer?Channel.Reliable:Channel.Unreliable);}
                catch(InvalidOperationException){ }
            });
        }

        static void Pose(byte[] b)
        {
            if(b.Length!=36&&b.Length!=53&&b.Length!=57)return;
            uint token=BitConverter.ToUInt32(b,0),frame=BitConverter.ToUInt32(b,4);
            Unit unit=Find(BitConverter.ToUInt32(b,8),BitConverter.ToUInt32(b,12));
            var role=(VehicleSeat)b[24];
            if(!unit||token==0||role<VehicleSeat.Commander||role>VehicleSeat.Starboard)return;
            Station l;
            if(b.Length>=53)
            {
                if(mine==null||mine.Token!=token||mine.Role!=role||mine.Unit!=unit)return;
                l=mine;
            }
            else
            {
                if(retired.ContainsKey(token)||mine?.Token==token||
                    mine!=null&&mine.Unit==unit&&mine.Role==role)return;
                if(!observers.TryGetValue(token,out l))
                {
                    if(observers.Count>=128)return;
                    l=new Station{Role=role,Token=token,Unit=unit,Last=Time.unscaledTime};
                    if(l.Door)
                    {
                        var source=Find(BitConverter.ToUInt32(b,16),BitConverter.ToUInt32(b,20));
                        var s=source?source.GetComponent<Squad>():null;
                        if(!(unit is Aircraft)||!Riding(s,unit)||s.Members==null||b[25]>=s.Members.Length)return;
                        l.Passenger=s;l.Soldier=s.Members[b[25]];
                        l.Mounts=PersonalWeapon(l.Soldier);
                    }
                    else if(l.Ground)
                    {
                        // DriveRing uses the class of this mount. Give a
                        // watching crew member the same actuator rates as
                        // the gunner, including air defence and artillery.
                        l.Mounts=WeaponsOn(l.Ground);
                        IdentifyDesk(l);
                    }
                    else return;
                    observers.Add(token,l);
                }
            }
            if(l.Role!=role||unit!=l.Unit||!VehicleRules.Newer(frame,l.Frame))return;
            l.Frame=frame;l.Last=Time.unscaledTime;
            l.Helm=(b[26]&1)!=0;l.Hatch=(b[26]&4)!=0;
            bool granted=(b[26]&2)!=0;
            if(l==mine&&l.Stabilized)
            {
                l.WorldPeer=(b[25]&128)!=0;
                l.GridPeer=l.WorldPeer&&(b[25]&4)!=0;
                bool phase=(b[25]&2)!=0;
                // Even if a brief occupation and release skipped the view-only
                // frame, never revive the commander's preceding firing state.
                if(l.GridPeer&&l.Role==VehicleSeat.Commander&&phase!=l.GunPhase)
                {
                    l.GunPhase=phase;
                    if(granted&&l.Weapons)WeaponAuthority(l,false);
                }
                WeaponAuthority(l,granted);
            }
            else l.Weapons=granted;
            if(l.Ground)MirrorGate(l,b[26]);
            if(!l.Helm)
            {
                // Do not feed a delayed PARK echo back into the input stream.
                // A confirmed driver/commander always supersedes a solo hold.
                if(role!=VehicleSeat.Gunner)l.ParkBrake=false;
                else if(l!=mine)l.ParkBrake=(b[25]&1)!=0;
                else if((b[25]&16)!=0||Crewed(unit,VehicleSeat.Driver)||Crewed(unit,VehicleSeat.Commander))
                {
                    l.ParkBrake=l.Input.Brake=false;l.Input.AutoDrive=true;
                }
            }
            void ReadSight()
            {
                l.Input.Azimuth=BitConverter.ToSingle(b,28);l.Input.Pitch=BitConverter.ToSingle(b,32);
                if(l.Stabilized&&(l!=mine||(b[25]&64)==0))
                    Station.SetDirection(ref l.Input,unit.transform.rotation*Quaternion.Euler(l.Input.Pitch,l.Input.Azimuth,0)*Vector3.forward);
            }
            if(l!=mine)
            {
                if(!l.Door)l.Input.AutoDrive=b[25]==0;
                ReadSight();
                l.Input.Weapon=b[27];l.Input.AutoGun=(b[26]&8)==0;
            }
            else
            {
                if(l.Stabilized&&b.Length==53&&(b[25]&72)==72&&l.Input.Weapon==b[27])
                {
                    l.RemoteBore=Quaternion.Euler(BitConverter.ToSingle(b,32),BitConverter.ToSingle(b,28),0)*Vector3.forward;
                    l.RemoteWeapon=b[27];l.RemoteAt=Time.unscaledTime;
                }
                else l.RemoteBore=Vector3.zero;
                int shots=BitConverter.ToInt32(b,37);
                if(l.Stabilized)ReadCycle(l,b,shots);
                l.Signal=(VehicleSignal)b[36];l.Shots=shots;
                l.SupplySlot=b[27];
                l.Loaded=BitConverter.ToInt32(b,41);l.Reserve=BitConverter.ToInt32(b,45);
                uint id=BitConverter.ToUInt32(b,49);
                l.Target=id!=0&&new PersistentID{Id=id}.TryGetUnit(out var u)?u:null;
                if(l.Order!=null)
                {
                    if(b.Length==57&&(b[25]&32)==0&&BitConverter.ToUInt32(b,53)==l.Order.Serial)
                    {
                        ReadSight();
                        if(l.Signal==VehicleSignal.Lost)l.Order.Lost=true;
                    }
                    else
                    {
                        l.Signal=VehicleSignal.Waiting;
                        l.Target=l.Order.Track;
                    }
                }
                else if(b.Length==57&&l.Stabilized)
                {
                    if((b[25]&32)!=0&&l.HoldBearing&&l.Input.Weapon==b[27]&&
                        unchecked((int)(BitConverter.ToUInt32(b,53)-l.LastStop))>=0)ReadSight();
                    else if((b[25]&32)==0){l.Target=null;l.Signal=VehicleSignal.Waiting;}
                }
            }
        }
        static void DropObserver(uint token)
        {
            if(!observers.TryGetValue(token,out var l))return;
            Unarm(l);observers.Remove(token);
        }
        static void TickObservers()
        {
            expired.Clear();
            if(retired.Count!=0)
            {
                foreach(var pair in retired)if(Time.unscaledTime>=pair.Value)expired.Add(pair.Key);
                foreach(uint token in expired)retired.Remove(token);
                expired.Clear();
            }
            foreach(var pair in observers)
            {
                var l=pair.Value;
                if(!l.Unit||l.Unit.disabled||Time.unscaledTime-l.Last>.6f||l.Door&&!Riding(l.Passenger,l.Unit)||
                    mine!=null&&mine.Unit==l.Unit&&mine.Role==l.Role)
                    expired.Add(pair.Key);
                else Presentation(l);
            }
            foreach(uint token in expired)DropObserver(token);
        }
        static void ClearObservers()
        {
            foreach(var l in observers.Values)Unarm(l);
            observers.Clear();retired.Clear();expired.Clear();
        }
        [HarmonyPatch]
        static class NetworkHooks
        {
            [HarmonyPrefix,HarmonyPatch(typeof(SquadNet),"ServerMessage")]
            static bool Server(INetworkPlayer __0,InfantryPacket __1)
            {
                if(__1.Kind!=ServiceScan&&__1.Kind!=CrewRequest&&(__1.Kind<Join||__1.Kind>Leave))return true;
                Receive(__0,__1);return false;
            }
            [HarmonyPrefix,HarmonyPatch(typeof(SquadNet),"ClientMessage")]
            static bool Client(InfantryPacket __1)
            {
                if(__1.Kind!=ServiceList&&__1.Kind!=Grant&&__1.Kind!=StatePose&&__1.Kind!=CrewReport)return true;
                if(Ready&&!Host&&__1.Data!=null)
                {
                    if(__1.Kind==ServiceList)ReceiveServiceList(__1.Data);
                    else if(__1.Kind==CrewReport)CrewAck(__1.Data);
                    else if(__1.Kind==Grant)Confirm(__1.Data);else Pose(__1.Data);
                }
                return false;
            }
            [HarmonyPrefix,HarmonyPatch(typeof(NetworkManagerNuclearOption),"OnServerDisconnect")]
            static void Disconnect(INetworkPlayer __0)=>ForgetCrew(__0);
            [HarmonyPostfix,HarmonyPatch(typeof(VcsLink),"Clear")]
            static void Reset()=>Clear();
        }
    }
}
