using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirage;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        internal const byte GroupOrder=122;
        // Team IDs stay in the local formation. Send the observed carrier as
        // well so a delayed order cannot follow somebody onto a different ride.
        internal static bool SendFormation(Player p,byte command,GlobalPosition mark,bool append)=>
            SendElements(p,group,command,mark,append);
        static bool SendElements(Player p,IList<uint> ids,byte command,GlobalPosition mark,bool append)
        {
            if(command>2||!p||!p.HQ||ids.Count==0||ids.Count>Limit)return false;
            var targets=new List<(uint id,uint carrier)>(Limit);
            // Queuing is a native infantry operation. Never include a carrier
            // in the request, even if a squad boards while it is in flight.
            bool queue=command==2&&append;
            for(int i=0;i<ids.Count;i++)
            {
                var unit=ResolveId(ids[i],p);
                if(!unit)continue;
                if(unit.TryGetComponent<Squad>(out var team))
                {
                    if(!team.Initialized||team.AliveCount<1||!SquadOwnership.CanCommand(team,p))continue;
                    if(team.Mode==SquadMode.Ground)
                    {
                        targets.Add((ids[i],0));continue;
                    }
                    if(queue||team.Mode!=SquadMode.Carried||!(MapUnit(unit) is GroundVehicle ride)||ride==unit)continue;
                    targets.Add((ids[i],team.CarrierId));
                }
                else if(!queue&&unit is GroundVehicle)targets.Add((ids[i],ids[i]));
            }
            if(targets.Count==0)
            {Vcs.Notify(queue?"Only squads on foot queue waypoints":"No available ground elements");return false;}
            using var stream=new MemoryStream(51);
            using var w=new BinaryWriter(stream);
            w.Write(MapOrderReceipt.NextId());w.Write(GroupOrder);w.Write(queue?(byte)3:command);w.Write((byte)targets.Count);
            w.Write(mark.x);w.Write(mark.y);w.Write(mark.z);
            foreach(var pair in targets){w.Write(pair.id);w.Write(pair.carrier);}
            if(command==2&&(shape!=Shape.Wedge||interval!=0)){w.Write((byte)shape);w.Write(interval);}
            VcsOrders.Send(stream.ToArray(),"Formation   /   "+(queue?"Queue":command==2?"Move":command==0?"Hold":"Resume"));
            return true;
        }

        internal static Result ApplyGroup(Player p,INetworkPlayer peer,byte[] b,Result r)
        {
            r.Text="Formation order unavailable";
            if(!NetworkManagerNuclearOption.i.Server.Active||!p||!p.HQ||!LevelInfo.i||
                peer!=null&&(!SquadNet.peers.Contains(peer)||SquadNet.ResolvePlayer(peer)!=p)||
                b==null||b.Length<27||b[4]!=GroupOrder||b[5]>3||b[6]<1||b[6]>Limit)return r;
            int end=19+b[6]*8;
            if(b.Length!=end&&(b.Length!=end+2||b[5]<2||b[end]>4||b[end+1]>2))return r;
            Shape layout=b.Length>end?(Shape)b[end]:Shape.Wedge;
            byte spacing=b.Length>end?b[end+1]:(byte)0;
            byte op=b[5];
            var point=new GlobalPosition(BitConverter.ToSingle(b,7),BitConverter.ToSingle(b,11),BitConverter.ToSingle(b,15));
            if(!(Mathf.Abs(point.x)<1e7f&&Mathf.Abs(point.y)<1e7f&&Mathf.Abs(point.z)<1e7f))return r;
            if(op>=2)
            {
                if(!SquadCommandUI.TryMapGround(point,out var ground))
                {r.Text="Choose open ground for the formation";return r;}
                point=ground;
            }
            var unique=new HashSet<uint>();
            var foot=new List<Squad>();
            var hulls=new List<GroundVehicle>();
            r.Requested=b[6];
            for(int i=19;i<end;i+=8)
            {
                uint id=BitConverter.ToUInt32(b,i),expected=BitConverter.ToUInt32(b,i+4);
                if(op==3&&expected!=0)continue;
                if(id==0||!unique.Add(id)||!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.disabled||
                    !unit.IsServer||unit.HQ.Value!=p.HQ||peer!=null&&!SquadNet.VisibleTo(peer,unit))continue;
                if(unit.TryGetComponent<Squad>(out var s))
                {
                    if(!s.Initialized||s.AliveCount<1||!SquadOwnership.CanCommand(s,p)||
                        VcsLink.Assignment(s)!=0&&!VcsLink.Controls(p,s))continue;
                    if(expected==0)
                    {
                        // A group order changes the native route revision and
                        // can cancel an inbound pickup even before boarding.
                        if(s.Mode==SquadMode.Ground&&!s.GroundPickupCarrier&&!s.F7PickupAircraft&&
                            !s.AfterShelterPickup&&!VcsTransport.Assigned(s)&&!VcsMedicalEvac.Waiting(s))foot.Add(s);
                        continue;
                    }
                    if(s.Mode!=SquadMode.Carried||s.CarrierId!=expected||!new PersistentID{Id=expected}.TryGetUnit(out unit)||
                        !(unit is GroundVehicle carrier)||GroundTransport.Passenger(carrier)!=s)continue;
                }
                else if(expected!=id)continue;
                if(op==3||!(unit is GroundVehicle v)||VcsTransport.Assigned(v)||!VcsVehicle.CanDirectGroup(v,p,peer))continue;
                // A section can be waiting for terrain before the native
                // command cache contains a player. Keep that reservation too.
                var section=EscortSection(v);
                if(section!=null&&section.Player!=p)continue;
                if(hulls.Contains(v)){r.Requested--;continue;}
                hulls.Add(v);
            }
            var forward=Vector3.forward;
            if(op>=2&&(hulls.Count!=0||foot.Count!=0))
            {
                var origin=hulls.Count>0?hulls[0].transform.position:foot[0].transform.position;
                if(op==3)origin=VcsFollow.QueueOrigin(foot[0]).ToLocalPosition();
                var delta=point.ToLocalPosition()-origin;delta.y=0;
                if(delta.sqrMagnitude>1)forward=delta.normalized;
            }
            if(foot.Count!=0)
            {
                if(op<2)
                {
                    var request=MapOrderReceipt.Ground(r.Id,op,foot.Select(s=>s.Vehicle.persistentID.Id).ToArray());
                    r.Accepted=MapOrderReceipt.Apply(p,request).Accepted;
                }
                else
                {
                    // The native route dispatcher scatters a batch radially.
                    // Give each team one slot in roster order while retaining its
                    // normal pathfinding, queue limit and replicated route.
                    for(int i=0;i<foot.Count;i++)
                    {
                        var slot=point+Pattern(i,forward,layout,spacing);
                        if(op==3&&(!SquadCommandUI.TryMapGround(slot,out _)||!VcsFollow.ResumeForQueue(foot[i])))continue;
                        var request=MapOrderReceipt.Route(r.Id,new[]{foot[i]},slot,op==3);
                        r.Accepted+=MapOrderReceipt.Apply(p,request).Accepted;
                    }
                }
            }
            int ordered=0;
            for(int index=0;index<hulls.Count;index++)
            {
                var hull=hulls[index];
                bool accepted=false;
                if(op!=2)
                {
                    bool hold=op==0;
                    if(hull.GetHoldOrderedByPlayer()!=hold)hull.SetHoldPosition(hold,true);
                    accepted=hull.GetHoldOrderedByPlayer()==hold;
                }
                else if(GroupPoint(hull,point,forward,foot.Count,index,out var bay,layout,spacing))
                    accepted=DriveTo(hull,bay,p);
                // A failed terrain check leaves both the existing order and
                // the membership alone. Only an accepted order replaces them.
                if(accepted){ReplaceOrder(p,hull);ordered++;}
            }
            r.Accepted+=ordered;
            r.Text=r.Accepted==0&&op==3?"No waypoint queued. Check team, terrain or route limit":
                r.Accepted==0?"No available elements. Check crew, route and pickup status":
                (op==3?"Queued":op==2?"Moving":op==0?"Holding":"Resumed")+"   /   "+r.Accepted+" of "+r.Requested+" elements";
            return r;
        }
        static bool DriveTo(GroundVehicle v,GlobalPosition mark,Player player)
        {
            // The native handler ignores a bridge order after updating the
            // command cache. Leave the current route and hold intact until clear.
            var path=F.Get<PathfindingAgent>(v,"pathfinder");
            if(path==null||path.IsOnBridge()||!NativeDestinationApi.TrySend(v.UnitCommand,mark,player)||
                v.GetHoldOrderedByPlayer())return false;
            // GetDryPosition projects the squad map's elevated mark onto
            // terrain and writes the result back into the command by reference.
            var order=v.UnitCommand.GetCommandCached();
            return order.player==player&&!order.isUnitGroupCommand&&order.position==v.GetDestination();
        }

        // Leave the native infantry approach clear. In a long column keep
        // the first vehicle behind the last squad, even at the widest gap.
        static bool GroupPoint(GroundVehicle v,GlobalPosition center,Vector3 forward,int squads,int index,out GlobalPosition bay,Shape layout=Shape.Wedge,byte spacing=0)
        {
            float behind=squads==0?0:42f-Vector3.Dot(Pattern(squads-1,forward,layout,spacing),forward);
            var right=Vector3.Cross(Vector3.up,forward);
            var offset=Pattern(index,forward,layout,spacing)-forward*behind;
            // Keep the original cardinal preference. At corners a diagonal
            // approach may be the only clear point within the same radius.
            for(int i=0;i<9;i++)
            {
                var step=i switch
                {
                    0=>Vector3.zero,1=>right*7,2=>-right*7,3=>forward*7,4=>-forward*7,
                    5=>(right+forward)*5,6=>(-right+forward)*5,
                    7=>(right-forward)*5,_=>(-right-forward)*5
                };
                var spot=center+offset+step;
                if(!SquadCommandUI.TryMapGround(spot,out bay))continue;
                if(WalkSurface.GroundNear(bay.ToLocalPosition(),v,v,.04f,1f,1f,out var foot)&&WalkSurface.Free(foot,v,v))return true;
            }
            bay=default;return false;
        }
    }

    internal static partial class VcsVehicle
    {
        internal static bool CanDirectGroup(GroundVehicle v,Player p,INetworkPlayer peer)
        {
            if(!GroundEligible(v,p)||!v.IsServer||!v.UnitCommand||!v.isActiveAndEnabled||
                peer!=null&&!SquadNet.VisibleTo(peer,v)||Driving(v)||Handling(v))return false;
            foreach(var l in active)
                if(l.Ground==v&&(l.Player!=p||!l.Helm||l.Manual||l.ParkBrake))return false;
            if(owners.TryGetValue(v,out var owner)&&owner&&owner!=p)return false;
            var prev=v.UnitCommand.GetCommandCached();
            if(prev.isUnitGroupCommand||prev.player&&prev.player!=p&&prev.player.HQ==p.HQ||
                F.Get<List<VehicleWaypoint>>(v,"savedWaypoints")?.Count>0)return false;
            var path=F.Get<PathfindingAgent>(v,"pathfinder");
            if(path==null||F.Get<Transform>(path,"movingTarget"))return false;
            return VcsGroundTransport.GroupAvailable(v,p);
        }
    }

    internal static partial class VcsGroundTransport
    {
        internal static bool GroupAvailable(GroundVehicle v,Player p)
        {
            // An empty carrier can still be covering its dismounted squad.
            if(GroundTransport.escorts.ContainsKey(v))return false;
            var team=GroundTransport.Passenger(v);
            if(!team)return !GroundTransport.active.ContainsKey(v.persistentID.Id);
            if(!CurrentPassenger(team,out var transfer)||transfer.Vehicle!=v||!SquadOwnership.CanCommand(team,p)||
                VcsLink.Assignment(team)!=0&&!VcsLink.Controls(p,team))return false;
            var state=State(transfer);
            return state.Trip==null&&state.ExitRequest==null&&!transfer.Unloading&&!transfer.PostureOwned&&
                !transfer.LocalMoveActive&&!transfer.Holding&&!transfer.Assault&&!transfer.Recovery;
        }
    }
}
