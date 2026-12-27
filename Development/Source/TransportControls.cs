using System;
using System.Collections.Generic;
using Mirage;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One authority path for cockpit actions, including a pilot on the host.
    // Send the resulting state instead of asking the listener to toggle its own
    // controls. Keep the aircraft generation with the ID across respawns.
    internal static class TransportControls
    {
        internal const byte Kind = 51;
        const int Bytes = 15;
        private sealed class Delayed
        {
            internal byte[] Record;
            internal float Received;
        }
        private static readonly List<Aircraft> touched = new List<Aircraft>();
        private static readonly List<Delayed> pending = new List<Delayed>();
        private static float retryAt;

        // Native reliable delivery can present several distinct clicks on the
        // same frame. The old half-second cargo cooldown lost all but the first
        // switch and could also block the deployment immediately after it.
        internal static bool IsChoice(byte action) =>
            action == 10 || action == 17 || action == 19 || action == 20 ||
            (action >= 30 && action <= 33);

        private sealed class Switches
        {
            internal float At, Remaining = 12f;
        }
        private static readonly Dictionary<INetworkPlayer, Switches> switches =
            new Dictionary<INetworkPlayer, Switches>();

        internal static bool Accept(INetworkPlayer peer)
        {
            if (!switches.TryGetValue(peer, out var input))
                switches[peer] = input = new Switches();
            float now = Time.unscaledTime;
            input.Remaining = Mathf.Min(12f, input.Remaining + 8f * Mathf.Max(0, now - input.At));
            input.At = now;
            if (input.Remaining < 1f) return false;
            input.Remaining -= 1f;
            return true;
        }

        internal static void Forget(INetworkPlayer peer) => switches.Remove(peer);
        internal static void Clear()
        {
            switches.Clear();
            touched.Clear();
            pending.Clear();
            retryAt = 0;
        }

        internal static void Changed(Aircraft a)
        {
            if (!a || a.disabled || !a.IsServer || a.NetId == 0) return;
            Prune();
            if (!touched.Contains(a)) touched.Add(a);
            SquadNet.BroadcastAuthenticated(Kind, Pack(a));
        }

        private static void Prune()
        {
            for (int i = touched.Count - 1; i >= 0; --i)
                if (!touched[i] || touched[i].disabled || touched[i].NetId == 0) touched.RemoveAt(i);
        }

        internal static void Share(INetworkPlayer peer)
        {
            Prune();
            foreach (var a in touched) SquadNet.SendAuthenticated(peer, Kind, Pack(a));
        }

        private static byte[] Pack(Aircraft a)
        {
            var data = new byte[Bytes];
            BitConverter.GetBytes(a.persistentID.Id).CopyTo(data, 0);
            BitConverter.GetBytes(a.NetId).CopyTo(data, 4);
            data[8] = (byte)((IbisDoors.Manual(a) ? 1 : 0) | (TransportReadiness.Ordered(a) ? 2 : 0) |
                             (Transport.HotDrop(a) ? 4 : 0));
            data[9] = Transport.airdropPatterns.TryGetValue(a.persistentID.Id, out var pattern) ? pattern : byte.MaxValue;
            for (int op = 0; op < 4; ++op)
                data[10 + op] = DoorRouting.Stored(a, (DoorOperation)op);
            data[14] = (byte)Mathf.RoundToInt(255f * TransportReadiness.Progress(a));
            return data;
        }

        // A reliable late-join packet can arrive before Mirage spawns the
        // aircraft. Reconcile only the newest record for the same aircraft.
        private static bool Apply(byte[] data, float elapsed)
        {
            if (!new PersistentID { Id = BitConverter.ToUInt32(data, 0) }.TryGetUnit(out var unit) || !unit) return false;
            if (!(unit is Aircraft a) || a.IsServer || a.disabled) return true;
            if (a.NetId == 0 || !a.definition) return false;
            if (a.NetId != BitConverter.ToUInt32(data, 4) || !Transport.Supported(a.definition)) return true;
            IbisDoors.SetManual(a, (data[8] & 1) != 0);
            TransportReadiness.Mirror(a, (data[8] & 2) != 0, data[14] / 255f, elapsed);
            Transport.SetHotDrop(a.persistentID.Id, (data[8] & 4) != 0);
            if (data[9] != byte.MaxValue) Transport.SetAirdropMode(a.persistentID.Id, data[9]);
            for (int op = 0; op < 4; ++op)
                if (data[10 + op] != byte.MaxValue) DoorRouting.Set(a, (DoorOperation)op, data[10 + op]);
            return true;
        }

        internal static void Receive(byte[] data)
        {
            if (data == null || data.Length != Bytes || data[8] > 7 ||
                (data[9] != byte.MaxValue && data[9] > 2)) return;
            for (int i = 10; i < 14; ++i)
                if (data[i] != byte.MaxValue && data[i] > 4) return;
            for (int i = pending.Count - 1; i >= 0; --i)
                if (BitConverter.ToUInt32(data, 0) == BitConverter.ToUInt32(pending[i].Record, 0))
                    pending.RemoveAt(i);
            if (!Apply(data, 0) && pending.Count < 256)
                pending.Add(new Delayed { Record = data, Received = Time.unscaledTime });
        }

        internal static void Tick()
        {
            if (pending.Count == 0 || Time.unscaledTime < retryAt) return;
            retryAt = Time.unscaledTime + .2f;
            for (int i = pending.Count - 1; i >= 0; --i)
            {
                float age = Time.unscaledTime - pending[i].Received;
                if (age > 30f || Apply(pending[i].Record, age)) pending.RemoveAt(i);
            }
        }
    }
}
