using System;
using System.Collections.Generic;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Supply gliders and drone racks use custom Weapon subclasses. The native
    // loadout only tells an arriving player which mounts exist. Keep the two
    // existing wire layouts, but replay the actual counts for friendly peers
    // and tolerate the aircraft spawning after its reliable update.
    internal static class StoreInventory
    {
        private struct Delayed
        {
            internal uint Carrier, NetId;
            internal bool Supply;
            internal byte Station, Index;
            internal byte[] Payload;
            internal float Until;
        }

        private static readonly HashSet<Aircraft> used = new HashSet<Aircraft>();
        private static readonly List<Delayed> pending = new List<Delayed>();
        private static float retryAt, pruneAt;

        internal static void Clear()
        {
            used.Clear();
            pending.Clear();
            retryAt = pruneAt = 0;
        }

        internal static void Remember(Aircraft a)
        {
            if (a && a.IsServer && !a.disabled) used.Add(a);
        }

        internal static void Share(INetworkPlayer peer, FactionHQ faction)
        {
            if (faction == null || used.Count == 0) return;
            Prune();
            foreach (var a in used)
            {
                if (a.HQ.Value != faction || a.weaponStations == null) continue;
                foreach (var s in a.weaponStations)
                {
                    if (s == null || s.Weapons == null) continue;
                    bool sentRack = false;
                    for (int i = 0; i < s.Weapons.Count && i <= byte.MaxValue; i++)
                    {
                        if (!s.Weapons[i]) continue;
                        if (s.Weapons[i] is SupplyGlideStore store)
                            SquadNet.SendAuthenticated(peer, SupplyGlideDelivery.StateKind,
                                SupplyGlideDelivery.AmmoPacket(a, s, store, i));
                        else if (!sentRack && s.Weapons[i] is ReconDroneRack)
                        {
                            SquadNet.SendAuthenticated(peer, DroneNetwork.RackKind, DroneNetwork.EncodeRack(a,s));
                            sentRack = true;
                        }
                    }
                }
            }
        }

        internal static void Receive(byte[] data, bool supply)
        {
            // Validate lengths and ammo before accessing a station or queuing.
            if (data == null) return;
            if (supply)
            {
                if (data.Length != 8 || data[7] > 1) return;
            }
            else if (data.Length < 7 || data[5] == 0 || data.Length != 6 + data[5]) return;
            var update = new Delayed {
                Carrier = BitConverter.ToUInt32(data, supply ? 1 : 0),
                Station = data[supply ? 5 : 4], Index = supply ? data[6] : (byte)0,
                Supply = supply, Payload = data, Until = Time.unscaledTime + 25f
            };
            if (update.Carrier == 0) return;
            // A rearm or a later launch must supersede a record still waiting
            // for the loadout. Keep independent gliders on one station separate.
            for (int i = pending.Count - 1; i >= 0; --i)
            {
                var old = pending[i];
                if (old.Supply == supply && old.Carrier == update.Carrier &&
                    old.Station == update.Station && old.Index == update.Index)
                    pending.RemoveAt(i);
            }
            if (!Apply(ref update) && pending.Count < 512) pending.Add(update);
        }

        private static bool Apply(ref Delayed item)
        {
            if (!new PersistentID { Id = item.Carrier }.TryGetUnit(out var unit) || !unit) return false;
            if (!(unit is Aircraft a) || a.IsServer || a.disabled) return true;
            if (a.NetId == 0) return false;
            if (item.NetId != 0 && item.NetId != a.NetId) return true;
            item.NetId = a.NetId;
            if (!GameManager.GetLocalPlayer<Player>(out var player) || player?.HQ == null ||
                a.HQ.Value == null || a.weaponStations == null) return false;
            if (a.HQ.Value != player.HQ) return true;
            foreach (var station in a.weaponStations)
            {
                if (station == null || station.Number != item.Station) continue;
                var mounts = station.Weapons;
                if (mounts == null || mounts.Count == 0) return false;
                var data = item.Payload;
                if (item.Supply)
                {
                    if (item.Index >= mounts.Count || !mounts[item.Index]) return false;
                    if (!(mounts[item.Index] is SupplyGlideStore supply)) return true;
                    if (supply.ammo != data[7])
                    {
                        supply.ammo = data[7];
                        if (supply.ammo > 0) supply.MirrorRoll(0);
                        supply.UpdateStation(station);
                    }
                    return true;
                }

                // Atomically validate the full rack list before setting any
                // count. A host with more than four racks is valid as long as
                // each actual mount matches and each value fits its own rack.
                int count = 0;
                bool changed = false;
                foreach (var w in mounts)
                {
                    if (!w || !(w is ReconDroneRack rack)) continue;
                    if (count >= data[5] || data[6 + count] > rack.GetFullAmmo()) return true;
                    changed |= data[6 + count] != rack.ammo;
                    count++;
                }
                if (count != data[5]) return false;
                if (!changed) return true;
                count = 0;
                foreach (var w in mounts)
                    if (w && w is ReconDroneRack rack) rack.ammo = data[6 + count++];
                station.AccountAmmo();
                station.Updated();
                return true;
            }
            return false;
        }

        private static void Prune() => used.RemoveWhere(a => !a || a.disabled || !a.IsServer);
        internal static void Tick()
        {
            float now = Time.unscaledTime;
            if (used.Count != 0 && now >= pruneAt)
            {
                pruneAt = now + 15f;
                Prune();
            }
            if (pending.Count == 0 || now < retryAt) return;
            retryAt = now + .15f;
            for (int i = pending.Count - 1; i >= 0; --i)
            {
                var v = pending[i];
                if (now >= v.Until || Apply(ref v)) pending.RemoveAt(i);
                else pending[i] = v;
            }
        }
    }
}
