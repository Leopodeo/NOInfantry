using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class TeamLandingZones
    {
        private sealed class Budget{internal float Until;internal int Count;}
        private static readonly Dictionary<INetworkPlayer,Budget> budgets=new Dictionary<INetworkPlayer,Budget>();
        private static readonly Dictionary<uint,GlobalPosition> teams=new Dictionary<uint,GlobalPosition>();
        private static readonly Dictionary<MountedUnit,GlobalPosition> fresh=new Dictionary<MountedUnit,GlobalPosition>();
        internal static bool Has(Squad squad)=>squad!=null&&teams.ContainsKey(squad.Vehicle.persistentID.Id);
        internal static bool Has(MountedUnit cargo)=>cargo!=null&&fresh.ContainsKey(cargo);
        internal static void Assign(Squad squad,GlobalPosition? point){if(point.HasValue)teams[squad.Vehicle.persistentID.Id]=point.Value;else teams.Remove(squad.Vehicle.persistentID.Id);}
        internal static void Assign(MountedUnit cargo,GlobalPosition? point){if(point.HasValue)fresh[cargo]=point.Value;else fresh.Remove(cargo);}
        internal static void Complete(Squad squad){if(squad?.Vehicle!=null)teams.Remove(squad.Vehicle.persistentID.Id);}
        internal static void ClearPending(Aircraft aircraft)
        {foreach(var s in Squad.Live)if(s!=null&&s.Mode==SquadMode.Carried&&s.CarrierId==aircraft.persistentID.Id)teams.Remove(s.Vehicle.persistentID.Id);foreach(var cargo in Transport.Fresh(aircraft))fresh.Remove(cargo);}
        internal static void Reset(){teams.Clear();fresh.Clear();budgets.Clear();RecentDeployments.Reset();}
        internal static JumpPlan For(Squad squad,Aircraft aircraft)
        {
            var p=ParachutePlan.For(aircraft);GlobalPosition point;
            return teams.TryGetValue(squad.Vehicle.persistentID.Id,out point)
                ?new JumpPlan{Mode=p.Mode,HasLZ=true,LZ=point}:new JumpPlan{Mode=p.Mode,HasLZ=p.HasLZ,LZ=p.LZ};
        }
        internal static void Transfer(MountedUnit cargo,Squad squad)
        {
            GlobalPosition point;if(squad!=null&&fresh.TryGetValue(cargo,out point))
            {teams[squad.Vehicle.persistentID.Id]=point;fresh.Remove(cargo);}
        }
        internal static bool TryGet(Squad squad,out GlobalPosition point)=>teams.TryGetValue(squad.Vehicle.persistentID.Id,out point);
        internal static bool TryGet(MountedUnit cargo,out GlobalPosition point)=>fresh.TryGetValue(cargo,out point);
        private static byte[] Encode(bool isFresh,uint id,byte station,ushort index,GlobalPosition point)
        {
            using(var s=new MemoryStream())using(var w=new BinaryWriter(s))
            {w.Write(isFresh);w.Write(id);w.Write(station);w.Write(index);w.Write(point.x);w.Write(point.y);w.Write(point.z);return s.ToArray();}
        }
        private static bool Decode(byte[] data,out bool isFresh,out uint id,out byte station,out ushort index,out GlobalPosition point)
        {
            isFresh=false;id=0;station=0;index=0;point=default(GlobalPosition);
            if(data==null||data.Length!=20||data[0]>1)return false;
            using(var s=new MemoryStream(data))using(var r=new BinaryReader(s))
            {
                isFresh=r.ReadBoolean();id=r.ReadUInt32();station=r.ReadByte();index=r.ReadUInt16();float x=r.ReadSingle(),y=r.ReadSingle(),z=r.ReadSingle();
                if(!Finite(x)||!Finite(y)||!Finite(z)||id==0)return false;
                point=new GlobalPosition(x,y,z);return true;
            }
        }
        private static bool Finite(float n)=>!float.IsNaN(n)&&!float.IsInfinity(n)&&Mathf.Abs(n)<10000000f;
        internal static void SelectHalo(Aircraft aircraft)
        {var plan=ParachutePlan.For(aircraft);ParachutePlan.Set(aircraft,1,plan.HasLZ,plan.LZ,true);}
        private static string Apply(Player player,byte[] data,out byte[] accepted)
        {
            accepted=null;bool isFresh;uint id;byte station;ushort index;GlobalPosition point;
            if(!Decode(data,out isFresh,out id,out station,out index,out point)||player?.HQ==null||player.Aircraft==null)return "Choose your transport and friendly airborne cargo first.";
            if(!ParachutePlan.LandingZone(point,out point))return "Team LZ: choose clear, walkable land.";
            var aircraft=player.Aircraft;
            if(isFresh)
            {
                if(aircraft.persistentID.Id!=id)return "That cargo is not on your transport.";
                var native=aircraft.weaponStations.FirstOrDefault(s=>s.Number==station);
                var cargo=native!=null&&index<native.Weapons.Count?native.Weapons[index] as MountedUnit:null;
                if(cargo==null||!Transport.Fresh(aircraft).Contains(cargo)||!ParachutePlan.Capable(cargo.definition.unitPrefab.GetComponent<Squad>().Spec))return "Airborne cargo is no longer available.";
                fresh[cargo]=point;
            }
            else
            {
                var squad=Squad.Live.FirstOrDefault(s=>s!=null&&s.Vehicle.persistentID.Id==id);
                if(squad==null||squad.Vehicle.disabled||squad.Vehicle.HQ.Value!=player.HQ||squad.Mode!=SquadMode.Carried||squad.CarrierId!=aircraft.persistentID.Id||!ParachutePlan.Capable(squad.Spec))return "Select friendly airborne infantry aboard your transport.";
                teams[id]=point;
            }
            SelectHalo(aircraft);accepted=Encode(isFresh,id,station,index,point);
            return "Individual team LZ saved; HALO selected. Other teams keep their own landing zones.";
        }
        private static void Send(byte[] data)
        {
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active){Player player;GameManager.GetLocalPlayer<Player>(out player);byte[] accepted;TransportUI.Notice(Apply(player,data,out accepted));}
            else net.Client.Send(new InfantryPacket{Kind=18,Data=data},Channel.Reliable);
        }
        internal static void Request(Squad squad,Aircraft carrier,GlobalPosition point)=>Send(Encode(false,squad.Vehicle.persistentID.Id,0,0,point));
        internal static void Request(MountedUnit cargo,Aircraft carrier,GlobalPosition point)
        {
            var station=F.Get<WeaponStation>(cargo,"weaponStation");if(station==null)return;
            int index=station.Weapons.IndexOf(cargo);if(index<0||index>ushort.MaxValue)return;
            Send(Encode(true,carrier.persistentID.Id,station.Number,(ushort)index,point));
        }
        internal static void Server(INetworkPlayer sender,Player player,byte[] data)
        {
            Budget budget;if(!budgets.TryGetValue(sender,out budget))budgets[sender]=budget=new Budget();
            if(Time.unscaledTime>=budget.Until){budget.Count=0;budget.Until=Time.unscaledTime+1f;}
            if(++budget.Count>24)return;
            byte[] accepted;string message=Apply(player,data,out accepted);
            if(accepted!=null)sender.Send(new InfantryPacket{Kind=19,Data=accepted},Channel.Reliable);
            sender.Send(new InfantryPacket{Kind=3,Data=System.Text.Encoding.UTF8.GetBytes(message)},Channel.Reliable);
        }
        internal static void Mirror(byte[] data)
        {
            bool isFresh;uint id;byte station;ushort index;GlobalPosition point;
            if(!Decode(data,out isFresh,out id,out station,out index,out point))return;
            Aircraft carrier=null;
            if(isFresh)
            {
                Unit unit;if(!new PersistentID{Id=id}.TryGetUnit(out unit)||(carrier=unit as Aircraft)==null)return;
                var native=carrier.weaponStations.FirstOrDefault(s=>s.Number==station);
                var cargo=native!=null&&index<native.Weapons.Count?native.Weapons[index] as MountedUnit:null;
                if(cargo!=null)fresh[cargo]=point;
            }
            else
            {
                teams[id]=point;Unit unit,aircraft;
                if(new PersistentID{Id=id}.TryGetUnit(out unit)&&unit!=null&&unit.GetComponent<Squad>() is Squad squad&&new PersistentID{Id=squad.CarrierId}.TryGetUnit(out aircraft))carrier=aircraft as Aircraft;
            }
            if(carrier!=null)SelectHalo(carrier);
        }
    }
}
