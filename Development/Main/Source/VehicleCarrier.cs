using System;
using System.Collections.Generic;
using System.IO;
using Mirage;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        const byte CrewRequest=115,CrewReport=116;
        const byte OpenRear=1,CloseRear=2,DeployRear=3,AllowExit=4,ManualExit=5,
            RouteHold=6,RouteFree=7,SetLimit=8,BoardTeam=12,DispatchService=13;
        const float Stopped=.6f;
        static readonly int[] limits={0,10,25,40};

        // Manual access is separate from loading a squad. It uses the same
        // physical hatch and hands it to the native exit sequence on commit.
        sealed class RearGate
        {
            internal Station Owner;
            internal GroundTransportHatch Hatch;
            internal uint Manifest;
            internal Squad Committed;
            internal float Next;
        }
        static readonly Dictionary<GroundVehicle,RearGate> gates=new();
        static readonly List<GroundVehicle> closed=new();
        static uint Manifest(Squad team)=>team&&team.Vehicle?team.Vehicle.persistentID.Id:0u;
        static bool StoppedAt(GroundVehicle v)=>v&&v.rb&&v.rb.linearVelocity.sqrMagnitude<=Stopped*Stopped&&
            v.rb.angularVelocity.sqrMagnitude<.25f;
        static bool HeldRear(GroundVehicle v)=>v&&gates.TryGetValue(v,out var gate)&&gate.Owner!=null;
        static bool Transferring(GroundVehicle v)
        {
            if(!v||!GroundTransport.active.TryGetValue(v.persistentID.Id,out var transfer)||transfer.Vehicle!=v)
                return false;
            var squad=transfer.Squad;
            // "Unloading" lasts through regrouping. Mobility is released
            // once everyone clears the ramp and the panel has really shut.
            if(squad&&squad.Mode==SquadMode.Deploying&&squad.Deployment?.GroundCarrier==true&&
                squad.Deployment.AirframeClear)return false;
            return transfer.Boarding||transfer.Unloading||transfer.Holding&&squad&&squad.Mode!=SquadMode.Carried;
        }
        static void DropGate(Station l)
        {
            if(l.Ground&&gates.TryGetValue(l.Ground,out var gate)&&gate.Owner==l)gate.Owner=null;
        }
        // Transport consent gives a driver the doors, never the passengers'
        // order permissions. Revalidate the actual ticket throughout the hold.
        static bool CanOperateRamp(Station l,GroundVehicle v,Squad team)=>
            team.Server&&(VcsTransport.CanOrderPassengers(team,l.Player)||VcsTransport.Transporting(v,team,l.Player));
        static void TickGates()
        {
            if(gates.Count==0)return;
            foreach(var pair in gates)
            {
                var v=pair.Key;var gate=pair.Value;var l=gate.Owner;
                if(!v||v.disabled||!gate.Hatch||v.IsSlung()){closed.Add(v);continue;}
                if(gate.Committed)
                {
                    var team=gate.Committed;
                    bool scheduled=GroundTransport.active.TryGetValue(v.persistentID.Id,out var transfer)&&
                        transfer.Vehicle==v&&transfer.Squad==team&&transfer.Unloading&&team.Mode==SquadMode.Carried&&
                        team.Vehicle&&!team.Vehicle.disabled&&team.Vehicle.HQ.Value==v.HQ.Value;
                    if(!scheduled)gate.Committed=null;
                    else if(Time.time>=gate.Next)
                    {
                        GroundTransportHatch.Hold(v.persistentID.Id,boarding:team);
                        gate.Next=Time.time+.08f;
                    }
                }
                if(l!=null)
                {
                    if(!active.Contains(l)||!l.Helm||l.Peer!=null&&Time.unscaledTime-l.Last>VehicleRules.Grace||
                        Transferring(v))gate.Owner=null;
                    else if(Time.time>=gate.Next)
                    {
                        var team=GroundTransport.Passenger(v);
                        if(Manifest(team)!=gate.Manifest||team&&(team.Mode!=SquadMode.Carried||
                            !CanOperateRamp(l,v,team)))gate.Owner=null;
                        else
                        {
                            GroundTransportHatch.Hold(v.persistentID.Id,boarding:team);
                            gate.Next=Time.time+.08f;
                        }
                    }
                }
                // Keep both manual drivers and native autopilot stationary
                // until the panel has actually folded back into the hull.
                if(gate.Owner==null&&!gate.Committed&&!Transferring(v)&&gate.Hatch.Fraction<=0f&&Time.time>=gate.Next+.30f)
                    closed.Add(v);
            }
            foreach(var v in closed)gates.Remove(v);
            closed.Clear();
        }
        static void MirrorGate(Station l,byte flags)
        {
            l.RearHeld=(flags&16)!=0;
            l.Transferring=(flags&32)!=0;
            if(l==mine)l.Limiter=(byte)(flags>>6);
            if(l.RearHeld&&l.Ground&&!l.Ground.IsServer)
                GroundTransportHatch.Hold(l.Unit.persistentID.Id,boarding:GroundTransport.Passenger(l.Ground));
        }

        // All remote instructions identify the current lease and the actual
        // passenger squad. A delayed command cannot unload a replacement.
        static string CrewCommand(Station l,byte action,uint squad,out bool accepted)
        {
            accepted=false;
            if(!Host||l==null||!active.Contains(l)||l.Door||!l.Helm||
                !VehicleRules.CanDrive(l.Role,Occupied(l.Unit,VehicleSeat.Driver,l))||
                l.Peer!=null&&Time.unscaledTime-l.Last>VehicleRules.Grace||!Usable(l))
                return "Driver authority required";
            var v=l.Ground;
            if(!v||!v.IsServer||v.IsSlung())return "Vehicle unavailable";
            if(action>=SetLimit&&action<SetLimit+limits.Length)
            {
                l.Limiter=(byte)(action-SetLimit);
                accepted=true;
                return l.Limiter==0?"Speed limit off":"Manual limit   /   "+limits[l.Limiter]+" km/h";
            }
            if(action==RouteHold||action==RouteFree)
            {
                if(!v.UnitCommand||Handling(v))return "Complete the transfer first";
                if(v.GetHoldOrderedByPlayer()!=(action==RouteHold))
                    v.SetHoldPosition(action==RouteHold,true);
                accepted=v.GetHoldOrderedByPlayer()==(action==RouteHold);
                return !accepted?"Command not acknowledged":action==RouteHold?"AI orders   /   hold position":"AI orders   /   hold cleared";
            }
            if(action==DispatchService)
            {
                if(Handling(v))return "Complete the transfer first";
                string dispatch=DispatchToService(l,squad,out accepted);
                if(accepted)ServiceDriver(l);
                return dispatch;
            }
            if(action==BoardTeam)return PickupOrder(l,squad,out accepted);
            if(action<OpenRear||action>ManualExit||GroundTransport.Capacity(v.definition)==0)
                return "No rear ramp";
            var team=GroundTransport.Passenger(v);
            bool access=action==OpenRear||action==CloseRear;
            if(Manifest(team)!=squad||team&&(access?!CanOperateRamp(l,v,team):
                !VcsTransport.CanOrderPassengers(team,l.Player)))
                return "Check squad and command authority";
            if(Transferring(v)||team&&team.Mode!=SquadMode.Carried)return "Transfer in progress";
            if(action==CloseRear)
            {
                if(!HeldRear(v))return "Rear access under automatic control";
                gates[v].Owner=null;accepted=true;return "Closing rear access";
            }
            if(action==OpenRear||action==DeployRear)
            {
                if(!StoppedAt(v))return "Stop the vehicle first";
                if(action==OpenRear)
                {
                    if(Handling(v))return "Wait for ramp to close";
                    GroundTransportHatch.Hold(v.persistentID.Id,boarding:team);
                    if(!v.TryGetComponent<GroundTransportHatch>(out var hatch))return "No usable rear access";
                    gates[v]=new RearGate{Owner=l,Hatch=hatch,Manifest=squad,Next=Time.time+.08f};
                    accepted=true;return "Opening rear access   /   drive locked";
                }
                if(!HeldRear(v)||gates[v].Manifest!=squad||!gates[v].Hatch||gates[v].Hatch.Fraction<.96f)
                    return "Fully open the ramp first";
            }
            if(!team)return "No squad aboard";
            byte order=action==DeployRear?MapOrderReceipt.DismountTransport:
                action==AllowExit?MapOrderReceipt.AutoDismountOn:MapOrderReceipt.AutoDismountOff;
            string result=GroundTransport.ApplyOrder(l.Player,order,new HashSet<uint>{v.persistentID.Id},0,out int count);
            accepted=count==1;
            if(!accepted)return result;
            if(action!=DeployRear)return action==AllowExit?"Automatic dismount enabled":"Manual dismount only";
            gates[v].Committed=team;
            gates[v].Owner=null;
            return "Squad deploying   /   keep rear clear";
        }
        static void ServiceDriver(Station l)
        {
            if(l==null||!l.Helm||!l.Ground)return;
            l.ParkBrake=false;l.Input.AutoDrive=true;l.Input.Brake=false;
            l.Input.Turn=l.Input.Throttle=0;
        }
        static void CrewFeedback(bool accepted,string text)
        {
            if(systems!=null)systems.Next=0;
            Vcs.Notify(text);CabCue("VehicleOrder",!accepted);nextPaint=0;
        }
        static void CrewAction(byte action)
        {
            var l=mine;
            if(l==null||!l.Ground)return;
            // Route hold can be sent from the platoon menu without a cab display.
            uint squad=action==BoardTeam?systems.PickupId:action==DispatchService?systems.SelectedId:Manifest(systems?.Section);
            if(Host)
            {
                var text=CrewCommand(l,action,squad,out var ok);
                CrewFeedback(ok,text);
                return;
            }
            if(l.Waiting!=0&&Time.unscaledTime<l.ReplyBy)return;
            l.Waiting=Next();l.WaitingAction=action;l.ReplyBy=Time.unscaledTime+2.5f;
            using var stream=new MemoryStream(13);using var w=new BinaryWriter(stream);
            w.Write(l.Token);w.Write(l.Waiting);w.Write(action);w.Write(squad);
            Send(CrewRequest,stream.ToArray());
        }
        static void ReceiveCrew(INetworkPlayer peer,Station l,byte[] b)
        {
            bool drive=b.Length==17&&b[8]==DriveMark;
            if((!drive&&b.Length!=13)||BitConverter.ToUInt32(b,0)!=l.Token)return;
            uint serial=BitConverter.ToUInt32(b,4);
            if(!VehicleRules.Newer(serial,l.LastCrew))return;
            l.LastCrew=serial;
            bool ok=false;
            string text=Time.unscaledTime<l.CrewAt?"Wait for selected action":
                drive?DriverOrder(l,new Vector2(BitConverter.ToSingle(b,9),BitConverter.ToSingle(b,13)),out ok):
                CrewCommand(l,b[8],BitConverter.ToUInt32(b,9),out ok);
            l.CrewAt=Time.unscaledTime+.08f;
            using var stream=new MemoryStream(88);using var w=new BinaryWriter(stream);
            w.Write(l.Token);w.Write(serial);w.Write(ok);w.Write(Fit(text,62));
            SquadNet.SendAuthenticated(peer,CrewReport,stream.ToArray());
        }
        static void CrewAck(byte[] b)
        {
            if(mine==null||mine.Waiting==0||b.Length<10||b.Length>256||
                BitConverter.ToUInt32(b,0)!=mine.Token||BitConverter.ToUInt32(b,4)!=mine.Waiting||
                b[8]>1||b[9]>=128||b.Length!=10+b[9])return;
            if(b[8]!=0&&mine.WaitingAction==DispatchService)ServiceDriver(mine);
            if(b[8]!=0&&mine.WaitingAction==DriveMark)
            {
                // A late acknowledgement never releases a hand-set brake.
                if(!mine.ParkBrake&&(!mine.Input.Moving||ConsoleRouteBrake))ServiceDriver(mine);
                driverFlag=sentPoint;flagUntil=Time.unscaledTime+120;
            }
            mine.Waiting=0;mine.WaitingAction=0;
            CrewFeedback(b[8]!=0,System.Text.Encoding.UTF8.GetString(b,10,b[9]));
        }
    }
}
