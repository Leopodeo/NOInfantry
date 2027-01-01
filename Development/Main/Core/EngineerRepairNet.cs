using System;
using System.Text;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class EngineeringWork
    {
        private static Unit ResolveRepairUnit(uint id,uint net)
        {
            if(id==0||net==0||!new PersistentID{Id=id}.TryGetUnit(out var unit)||
                !unit||unit.NetId!=net||unit.persistentID.Id!=id)return null;
            return unit;
        }

        internal static void RequestRepair(Squad s,Unit target)
        {
            if(target)SendRepairOrder(s,1,target.persistentID.Id,target.NetId);
        }

        internal static void CancelRepair(Squad s)
        {
            if(s&&s.TryGetComponent<EngineeringWork>(out var work)&&work.TryProgress(out var current)&&
                current.Recipe==RepairIndex)SendRepairOrder(s,2,work.repairId,work.repairNet);
        }

        // Kind 28 is the authenticated engineer command channel. Its original
        // 16-byte FOB order remains unchanged. No client supplies a part or HP.
        private static void SendRepairOrder(Squad s,byte action,uint id,uint net)
        {
            if(!s||!s.Vehicle||!NetworkManagerNuclearOption.IsLoaded)return;
            var data=new byte[17];
            data[0]=action;
            BitConverter.GetBytes(s.Vehicle.persistentID.Id).CopyTo(data,1);
            BitConverter.GetBytes(s.Vehicle.NetId).CopyTo(data,5);
            BitConverter.GetBytes(id).CopyTo(data,9);
            BitConverter.GetBytes(net).CopyTo(data,13);
            var network=NetworkManagerNuclearOption.i;
            if(network.Server.Active)
            {
                GameManager.GetLocalPlayer<Player>(out var player);
                TransportUI.Notice(Apply(player,data));
            }
            else network.Client.Send(new InfantryPacket{Kind=28,Data=data},Channel.Reliable);
        }

        private static string ApplyRepair(Player player,byte[] data)
        {
            var unit=ResolveRepairUnit(BitConverter.ToUInt32(data,1),BitConverter.ToUInt32(data,5));
            if(!unit||!unit.IsServer||unit.disabled||!unit.TryGetComponent<Squad>(out var s)||
                !SquadOwnership.CanCommand(s,player)||!SupportTeams.Engineer(s.Spec)||
                !s.TryGetComponent<EngineeringWork>(out var work))return "Select engineers you can command.";
            uint id=BitConverter.ToUInt32(data,9),net=BitConverter.ToUInt32(data,13);
            if(data[0]==2)
            {
                if(!work.ordered||work.recipe!=RepairIndex||work.repairId!=id||work.repairNet!=net)
                    return "That repair is no longer active.";
                work.FinishRepair(null);
                return "Repairs cancelled.";
            }
            if(data[0]!=1)return "Invalid repair order.";
            var target=ResolveRepairUnit(id,net);
            if(!target||!target.IsServer)return "Repair target unavailable.";
            StartRepair(s,target,player,out var message);
            return message;
        }

        private static void RepairNotice(Player player,string text)
        {
            if(GameManager.GetLocalPlayer<Player>(out var local)&&local==player)
                TransportUI.Notice(text);
            else if(SquadNet.HasRemotePeers)
                SquadNet.ForConnected((peer,p)=>{
                    if(p==player)SquadNet.SendAuthenticated(peer,3,Encoding.UTF8.GetBytes(text));
                });
        }

        // UnitPart.Repair is a local native operation. Mirror its completion on
        // the reliable channel to observers of this exact network instance.
        // Like native damage, this never transmits the engineer's identity.
        private static void SendRepair(Unit target,UnitPart part,bool complete)
        {
            if(!SquadNet.HasRemotePeers)return;
            var data=new byte[10];
            BitConverter.GetBytes(target.persistentID.Id).CopyTo(data,0);
            BitConverter.GetBytes(target.NetId).CopyTo(data,4);
            data[8]=part.id.RawValue;
            data[9]=(byte)(complete?1:0);
            SquadNet.ForConnected((peer,player)=>{
                if(SquadNet.VisibleTo(peer,target))SquadNet.SendAuthenticated(peer,ProgressKind,data);
            });
        }
        // Received only by SquadNet's client-side server-message handler.
        private static void ReceiveRepair(byte[] data)
        {
            var target=ResolveRepairUnit(BitConverter.ToUInt32(data,0),BitConverter.ToUInt32(data,4));
            if(!target||target.IsServer||target.disabled||target.TryGetComponent<Squad>(out _)||
                !(target is GroundVehicle||target is Aircraft||target is Building)||
                data[8]==0||data[9]>1||target.damageables==null)return;
            int index=data[8]-1;
            if(index>=target.damageables.Count||!(target.damageables[index].Damageable is UnitPart part)||
                part.id.RawValue!=data[8]||!LivePart(target,part))return;
            if(part.hitPoints<100)part.Repair();
            if(data[9]==1&&target is Building building)
            {
                building.needsRepair=false;
                if(building.NetworkHQ)building.NetworkHQ.NotifyRepaired(building);
            }
        }
    }
}
