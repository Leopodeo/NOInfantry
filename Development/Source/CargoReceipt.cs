using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Text;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Native RpcLaunchMissile identifies only a station, fires whichever mount
    // the observer has selected, and deliberately skips the locally simulated
    // aircraft. It runs before the rail can refuse a launch. An INF selection
    // can release any mount in that station, including on the owner's aircraft.
    // Wait for a successful host spawn and carry the exact consumed identity.
    internal static class CargoReceipt
    {
        internal const byte Kind=50;
        private sealed class Spent
        {
            internal Aircraft Aircraft;
            internal MountedUnit Cargo;
            internal byte[] Record;
        }
        private struct Delayed {internal byte[] Bytes;internal float Until;}
        private static readonly List<Spent> spent=new List<Spent>();
        private static readonly List<Delayed> pending=new List<Delayed>();
        private static float retryAt,cleanupAt;
        internal static void Reset(){spent.Clear();pending.Clear();cleanupAt=retryAt=0;}

        [HarmonyPatch(typeof(MountedUnit),"Fire")]
        private static class ExactRelease
        {
            // Patch only the single native notification in this weapon. Leave
            // missiles, drones, hooks and every non-infantry cargo on stock RPCs.
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> original)
            {
                var rpc=AccessTools.Method(typeof(Aircraft),"RpcLaunchMissile",new[]{typeof(byte),typeof(Unit),typeof(GlobalPosition)});
                foreach(var op in original)
                {
                    if(rpc==null||!op.Calls(rpc)){yield return op;continue;}
                    var addCargo=new CodeInstruction(OpCodes.Ldarg_0);
                    addCargo.labels.AddRange(op.labels);
                    yield return addCargo;
                    yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(CargoReceipt),nameof(NotifyNative)));
                }
            }
        }
        private static void NotifyNative(Aircraft a,byte station,Unit target,GlobalPosition point,MountedUnit cargo)
        {
            if(!Catalog.Is(cargo.definition))a.RpcLaunchMissile(station,target,point);
        }

        internal static void Commit(Aircraft aircraft,MountedUnit cargo)
        {
            if(!aircraft||!aircraft.IsServer||!cargo||!NetworkManagerNuclearOption.IsLoaded)return;
            var station=F.Get<WeaponStation>(cargo,"weaponStation");
            if(station==null)return;
            int index=station.Weapons.IndexOf(cargo);
            if(index<0||index>ushort.MaxValue)return;
            var key=Encoding.UTF8.GetBytes(cargo.definition.jsonKey);
            if(key.Length==0||key.Length>128)return;
            var data=new byte[11+key.Length];
            BitConverter.GetBytes(aircraft.persistentID.Id).CopyTo(data,0);
            BitConverter.GetBytes(aircraft.NetId).CopyTo(data,4);
            data[8]=station.Number;
            BitConverter.GetBytes((ushort)index).CopyTo(data,9);
            key.CopyTo(data,11);
            spent.Add(new Spent{Aircraft=aircraft,Cargo=cargo,Record=data});
            SquadNet.BroadcastAuthenticated(Kind,data);
        }

        private static void Prune()
        {
            for(int i=spent.Count-1;i>=0;i--)
            {
                var s=spent[i];
                if(!s.Aircraft||s.Aircraft.disabled||!s.Cargo||s.Cargo.ammo>0||
                   s.Aircraft.NetId!=BitConverter.ToUInt32(s.Record,4)||
                   Mount(s.Aircraft,s.Record)!=s.Cargo)spent.RemoveAt(i);
            }
        }
        internal static void Share(INetworkPlayer peer)
        {
            if(spent.Count==0)return;
            Prune();
            foreach(var s in spent)SquadNet.SendAuthenticated(peer,Kind,s.Record);
        }

        private static MountedUnit Mount(Aircraft a,byte[] data)
        {
            if(a.weaponStations==null)return null;
            int index=BitConverter.ToUInt16(data,9);
            foreach(var s in a.weaponStations)
                if(s!=null&&s.Number==data[8]&&s.Weapons!=null&&index<s.Weapons.Count)return s.Weapons[index] as MountedUnit;
            return null;
        }

        // A late join can receive the reliable receipt before the aircraft's
        // replicated weapons have initialized. Retry only missing objects, never
        // substitute a different definition, aircraft lifetime or next weapon.
        private static bool Apply(byte[] data)
        {
            if(!new PersistentID{Id=BitConverter.ToUInt32(data,0)}.TryGetUnit(out var unit)||!unit)return false;
            if(!(unit is Aircraft a)||a.IsServer||a.disabled)return true;
            if(a.NetId==0)return false;
            if(a.NetId!=BitConverter.ToUInt32(data,4))return true;
            var cargo=Mount(a,data);
            if(!cargo||!cargo.definition)return false;
            if(!Catalog.Is(cargo.definition)||cargo.definition.jsonKey!=Encoding.UTF8.GetString(data,11,data.Length-11))return true;
            if(cargo.ammo<=0||F.Get<bool>(cargo,"fired"))return true;
            F.Set(cargo,"fired",true);cargo.ammo=0;
            cargo.attachedUnit=a;
            SafeCargoRelease.Retire(a,cargo);
            return true;
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length<12||data.Length>139||Apply(data)||pending.Count>=512)return;
            pending.Add(new Delayed{Bytes=data,Until=Time.unscaledTime+25f});
        }
        internal static void Tick()
        {
            if(spent.Count!=0&&Time.unscaledTime>=cleanupAt){cleanupAt=Time.unscaledTime+12f;Prune();}
            if(pending.Count==0||Time.unscaledTime<retryAt)return;
            retryAt=Time.unscaledTime+.2f;
            for(int i=pending.Count-1;i>=0;i--)
                if(Time.unscaledTime>pending[i].Until||Apply(pending[i].Bytes))pending.RemoveAt(i);
        }
    }
}
