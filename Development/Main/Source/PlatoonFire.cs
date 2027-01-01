using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        // The squad's own HoldFire flag is authoritative, even without an
        // active player. Remember which holds a group release may lift. A
        // pre-existing or later individual order takes priority.
        static readonly HashSet<Squad> platoonHolds=new();
        sealed class FireOrder
        {
            internal Player Caller;
            internal INetworkPlayer Peer;
            internal FactionHQ Side;
            internal uint Net;
            internal Squad Mounted;
            internal bool Individual;
        }
        static readonly Dictionary<GroundVehicle,FireOrder> fireOrders=new();
        static readonly List<GroundVehicle> retireFire=new();
        static float fireCheck;

        // GroupOrder operations 4/5 target the formation. 6/7 target a single
        // roster entry. Include NetId as well as persistent ID on every row.
        static bool SendFireOrder(Player p,uint selected,bool hold)
        {
            var rows=new int[OrderLimit];
            int count=selected==0?PlatoonRows(p,rows):1;
            using var stream=new MemoryStream(7+8*count);
            using var writer=new BinaryWriter(stream);
            writer.Write(MapOrderReceipt.NextId());writer.Write(GroupOrder);
            writer.Write((byte)((selected==0?4:6)+(hold?0:1)));writer.Write((byte)0);
            // Address each original roster entity. Replacing a passenger
            // with its hull here would lose that squad's order at dismount.
            var addressed=new HashSet<uint>();
            byte sent=0;
            for(int i=0;i<count;i++)
            {
                var id=selected==0?PlatoonId(rows[i]):selected;
                var entry=RosterUnit(p,id);
                if(!entry||ElementBlock(p,entry,hold?PlatoonHoldFire:PlatoonWeaponsFree,selected!=0)!=null)continue;
                if(!addressed.Add(id))continue;
                writer.Write(id);writer.Write(entry.NetId);sent++;
            }
            if(sent==0){Vcs.Notify("No available ground units");return false;}
            var packet=stream.ToArray();packet[6]=sent;
            VcsOrders.Send(packet,hold?"Hold fire":"Weapons free");
            return true;
        }

        static bool FirePermit(GroundVehicle v,Squad team,Player p,INetworkPlayer peer)
        {
            if(!v||v.disabled||!v.IsServer||v.NetworkHQ!=p.HQ||v.IsSlung()||
                peer!=null&&!SquadNet.VisibleTo(peer,v))return false;
            if(team)
            {
                if(!team.Server||!team.Initialized||team.AliveCount<1||!SquadOwnership.CanCommand(team,p)||
                    !VcsTransport.CanOrderPassengers(team,p))return false;
                foreach(var g in patrols)
                    if(g.Player!=p)foreach(var slot in g.Slots)if(slot.Squad==team)return false;
                return true;
            }
            var section=EscortSection(v);
            return (section==null||section.Player==p)&&VcsVehicle.MaySetFire(v,p,peer);
        }
        static Result ApplyFireOrder(Player p,INetworkPlayer peer,byte[] b,Result r)
        {
            r.Text="Fire command unavailable";
            if(!p||!p.HQ||!NetworkManagerNuclearOption.i.Server.Active||!MissionManager.IsRunning||
                peer!=null&&(!SquadNet.peers.Contains(peer)||SquadNet.ResolvePlayer(peer)!=p)||
                b.Length<15||b[4]!=GroupOrder||b[5]<4||b[5]>7||b[6]<1||b[6]>OrderLimit||
                b.Length!=7+b[6]*8||b[5]>=6&&b[6]!=1||r.Id==0||r.Id!=BitConverter.ToUInt32(b,0))return r;
            if(!ExtendedOrder(p,peer,b,7))return r;
            bool individual=b[5]>=6,hold=(b[5]&1)==0;
            var seen=new HashSet<uint>();
            r.Requested=b[6];
            int preserved=0;
            for(int at=7;at<b.Length;at+=8)
            {
                uint id=BitConverter.ToUInt32(b,at);
                if(id==0||!seen.Add(id)||!new PersistentID{Id=id}.TryGetUnit(out var unit)||
                    !(unit is GroundVehicle v)||!v||v.NetId!=BitConverter.ToUInt32(b,at+4))continue;
                var team=v.GetComponent<Squad>();
                if(!FirePermit(v,team,p,peer))continue;
                if(team)
                {
                    bool personal=team.HoldFire&&!platoonHolds.Contains(team);
                    if(!hold&&!individual&&personal)preserved++;
                    else
                    {
                        // Use the ordinary host path to cancel prepared launches,
                        // clear triggers and replicate the stance. The native
                        // override removes the previous marker before we re-tag.
                        SquadCommands.Execute(p,id,hold?(byte)15:(byte)16,0);
                        if(team.HoldFire!=hold)continue;
                        if(hold&&!individual&&!personal)platoonHolds.Add(team);
                        else platoonHolds.Remove(team);
                    }
                    // A mounted mechanized element may control its own purchased
                    // AI carrier as well. A ride in another player's transport
                    // conveys no such rights. Never address a pilot or driver.
                    if(team.Mode==SquadMode.Carried&&MapUnit(v) is GroundVehicle hull&&hull!=v&&
                        VcsVehicle.OwnsPurchase(hull,p)&&VcsVehicle.EscortFree(hull)&&
                        FirePermit(hull,null,p,peer))
                        HullOrder(hull,p,peer,hold,individual,team,ref preserved);
                }
                else if(!HullOrder(v,p,peer,hold,individual,null,ref preserved))continue;
                r.Accepted++;
            }
            r.Text=r.Accepted==0?"No available units. Check ownership and crew":
                (hold?"Hold fire":"Weapons free")+"   /   "+r.Accepted+" of "+r.Requested+
                (preserved>0?"   /   "+preserved+" individual holds kept":"");
            return r;
        }

        static bool HullOrder(GroundVehicle v,Player p,INetworkPlayer peer,bool hold,bool individual,Squad mounted,ref int preserved)
        {
            if(fireOrders.TryGetValue(v,out var current))
            {
                if(current.Caller!=p||current.Side!=v.NetworkHQ||current.Net!=v.NetId)return false;
                // The rider cannot release a direct hold on the vehicle.
                if(mounted&&current.Mounted!=mounted)return false;
            }
            if(hold)
            {
                if(current==null)
                {
                    current=new FireOrder{Caller=p,Side=v.NetworkHQ,Peer=peer,Net=v.NetId};
                    fireOrders.Add(v,current);
                }
                current.Mounted=mounted;
                current.Individual|=individual;
                VcsVehicle.CeaseAuto(v);
            }
            else if(!individual&&current?.Individual==true)preserved++;
            else fireOrders.Remove(v);
            return true;
        }

        static void ClearFireOrders()
        {
            platoonHolds.Clear();fireOrders.Clear();retireFire.Clear();fireCheck=0;
        }
        static bool StaleHold(Squad team)=>!team||!team.HoldFire||!team.Vehicle||team.Vehicle.disabled;
        static void FireOrderTick()
        {
            if(platoonHolds.Count==0&&fireOrders.Count==0||Time.time<fireCheck)return;
            fireCheck=Time.time+.75f;
            // Commanders may disconnect or relinquish control. Never write
            // Weapons Free from cleanup or bind a standing order to a lease.
            if(platoonHolds.Count>0)platoonHolds.RemoveWhere(StaleHold);
            retireFire.Clear();
            foreach(var pair in fireOrders)
            {
                var v=pair.Key;var o=pair.Value;
                if(!v||v.disabled||v.NetId!=o.Net||!o.Caller||o.Caller.HQ!=o.Side||v.NetworkHQ!=o.Side||
                   o.Peer!=null&&(!SquadNet.peers.Contains(o.Peer)||SquadNet.ResolvePlayer(o.Peer)!=o.Caller)||
                   !ReferenceEquals(o.Mounted,null)&&(!o.Mounted||!o.Mounted.HoldFire||
                       o.Mounted.Mode!=SquadMode.Carried||o.Mounted.CarrierId!=v.persistentID.Id)||
                   VcsVehicle.OtherCommander(v,o.Caller))retireFire.Add(v);
            }
            foreach(var v in retireFire)fireOrders.Remove(v);
            retireFire.Clear();
        }
        // A later explicit F7/INF fire order wins, even if it repeats the
        // current state while the platoon order is still in effect.
        [HarmonyPostfix,HarmonyPatch(typeof(SquadCommands),nameof(SquadCommands.Execute))]
        static void NativeFireOverride(Player __0,uint __1,byte __2,string __result)
        {
            // Postfixes run on denied and short-circuited commands too. The
            // requested stance can already match a standing group order.
            if(platoonHolds.Count==0||(__2!=15&&__2!=16)||!__0||
                string.IsNullOrEmpty(__result)||__result==SquadCommands.Unavailable||
                !new PersistentID{Id=__1}.TryGetUnit(out var unit)||!unit||
                !unit.TryGetComponent<Squad>(out var team)||team.HoldFire!=(__2==15)||
                !SquadOwnership.CanCommand(team,__0)||!VcsTransport.CanOrderPassengers(team,__0))return;
            platoonHolds.Remove(team);
        }
        [HarmonyPrefix,HarmonyPatch(typeof(WeaponStation),"Fire")]
        static bool SectionTrigger(WeaponStation __instance)
        {
            if(fireOrders.Count==0||!(__instance.OwnerUnit is GroundVehicle v)||!v||!v.IsServer||
               !fireOrders.TryGetValue(v,out var order)||v.NetId!=order.Net||v.NetworkHQ!=order.Side)return true;
            return VcsVehicle.HumanTrigger(__instance);
        }
    }

    internal static partial class VcsVehicle
    {
        internal static bool OtherCommander(GroundVehicle v,Player p)
        {
            if(owners.TryGetValue(v,out var owner)&&owner&&owner!=p)return true;
            foreach(var seat in active)
                if(seat.Ground==v&&seat.Player!=p&&seat.Role==VehicleSeat.Commander)return true;
            return false;
        }
        internal static bool MaySetFire(GroundVehicle v,Player p,INetworkPlayer peer)
        {
            if(!GroundEligible(v,p)||OtherCommander(v,p)||VcsTransport.Assigned(v))return false;
            foreach(var seat in active)
                if(seat.Ground==v&&seat.Player==p&&seat.Peer==peer&&!seat.Door&&
                   (seat.Role==VehicleSeat.Commander||seat.Helm||seat.Weapons))return true;
            foreach(var seat in active)if(seat.Ground==v)return false;
            return CanDirectGroup(v,p,peer);
        }
        // A player gunner keeps the trigger. This policy limits the native AI
        // gunner, including secondary mounts and queued station fire.
        internal static bool HumanTrigger(WeaponStation station)
        {
            foreach(var seat in active)
                if(seat.Operated?.Rack==station&&seat.Pulling&&seat.Weapons&&!seat.Input.AutoGun)return true;
            return false;
        }
        internal static void CeaseAuto(GroundVehicle v)
        {
            if(v.weaponStations==null)return;
            foreach(var station in v.weaponStations)
            {
                if(station?.Weapons==null||HumanTrigger(station))continue;
                foreach(var w in station.Weapons)if(w)CombatSafety.ReleaseTrigger(w);
            }
        }
    }
}
