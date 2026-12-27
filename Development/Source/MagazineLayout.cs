using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Squad records already carry the chamber, spare magazines and time left.
    // These values are ambiguous unless both machines also agree on what one
    // magazine holds. This layout belongs to one spawned squad, not the global
    // catalogue. A later change to F1 must not resize existing units.
    internal static class MagazineLayout
    {
        internal const byte Kind = 52;
        private const int Header = 11;
        private const int Slot = 4;
        private const int Limit = 1024;
        private static readonly Dictionary<uint, byte[]> pending = new Dictionary<uint, byte[]>();
        internal static void Clear() => pending.Clear();

        // First byte per weapon is zero for a finite non-gun inventory. Gun
        // reload duration is sent in milliseconds, independent of the frame rate.
        private static void Write(Weapon w, BinaryWriter dst)
        {
            if (w is Gun gun)
            {
                dst.Write((byte)Mathf.Clamp(F.Get<int>(gun, "magazineCapacity"), 1, 200));
                dst.Write((byte)Mathf.Clamp(1 + F.Get<int>(gun, "maxMagazines"), 0, 101));
                dst.Write((ushort)Mathf.Clamp(Mathf.RoundToInt(F.Get<float>(gun, "reloadTime") * 1000f), 0, 65535));
            }
            else
            {
                dst.Write((byte)0);
                dst.Write((byte)(w is MissileLauncher || w is DemolitionWeapon ? Mathf.Clamp(w.GetFullAmmo(), 0, 200) : 0));
                dst.Write((ushort)0);
            }
        }

        private static byte[] Capture(Squad squad)
        {
            using (var stream = new MemoryStream(Header + Slot * 2 * squad.Members.Length))
            using (var dst = new BinaryWriter(stream))
            {
                dst.Write(squad.Vehicle.persistentID.Id);
                dst.Write(squad.Vehicle.NetId);
                dst.Write((byte)squad.SpecIndex);
                dst.Write(squad.OptionalParachutes);
                dst.Write((byte)squad.Members.Length);
                foreach (var m in squad.Members)
                {
                    Write(m.Weapon, dst);
                    Write(m.Secondary, dst);
                }
                return stream.ToArray();
            }
        }

        // Send only at spawn, on join or when the optional parachute kit
        // changes the capacity. No additional stream in a steady-state battle.
        internal static byte[] For(Squad squad, bool join)
        {
            var a = squad.PublishedLayout;
            var u = squad.Vehicle;
            if (u.NetId == 0) return null;
            if (a == null || BitConverter.ToUInt32(a, 4) != u.NetId ||
                (a[9] != 0) != squad.OptionalParachutes)
            {
                a = Capture(squad);
                // A unicast to a new client does not publish to existing players.
                if (!join) squad.PublishedLayout = a;
                return a;
            }
            return join ? a : null;
        }

        internal static void Receive(byte[] data)
        {
            if (data == null || data.Length < Header || data[9] > 1 || data[10] == 0 ||
                data[10] > Catalog.MaxMembers || data.Length != Header + 2 * Slot * data[10]) return;
            uint id = BitConverter.ToUInt32(data, 0);
            if (id == 0 || BitConverter.ToUInt32(data, 4) == 0 ||
                (pending.Count >= Limit && !pending.ContainsKey(id))) return;
            for (int i = Header; i < data.Length; i += Slot)
                if (data[i] > 200 || data[i+1] > (data[i] > 0 ? 101 : 200)) return;
            pending[id] = data;
        }

        private static void Restore(Weapon weapon, byte[] a, int offset)
        {
            int size = a[offset];
            int count = a[offset+1];
            if (weapon is Gun gun)
            {
                if (size == 0) return;
                F.Set(gun, "magazineCapacity", size);
                F.Set(gun, "maxMagazines", count - 1);
                F.Set(gun, "reloadTime", BitConverter.ToUInt16(a, offset+2) * .001f);
            }
            else if (size == 0 && weapon is MissileLauncher missile)
                F.Set(missile, "maxAmmo", count);
            else if (size == 0 && weapon is DemolitionWeapon charge)
                F.Set(charge, "capacity", count);
        }

        // Called after optional kit fitting but BEFORE restoring the count.
        // Never grant a magazine or overwrite the user's saved settings.
        internal static bool Apply(Squad squad)
        {
            if (squad.Server || pending.Count == 0) return false;
            uint id = squad.Vehicle.persistentID.Id;
            if (!pending.TryGetValue(id, out var a) || squad.Vehicle.NetId == 0) return false;
            pending.Remove(id);
            if (BitConverter.ToUInt32(a, 4) != squad.Vehicle.NetId || a[8] != squad.SpecIndex ||
                (a[9] != 0) != squad.OptionalParachutes || a[10] != squad.Members.Length) return false;
            int k = Header;
            foreach (var m in squad.Members)
            {
                Restore(m.Weapon, a, k);
                Restore(m.Secondary, a, k + Slot);
                k += Slot * 2;
            }
            return true;
        }
    }
}
