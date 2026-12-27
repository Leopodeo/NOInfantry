using System;
using System.Collections.Generic;
using HarmonyLib;
using Mirage;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Gun.Fire only requests a round. This hook runs at the actual native
    // emission, where a remote Gun may never advance its local lastFired.
    // These are transient display cues only, never projectile or ammo RPCs.
    internal static class ReplicaFire
    {
        internal const byte Kind = 53;
        private const int BytesPerSquad = 16, MaxBytes = 880;
        private static readonly byte[] scratch = new byte[MaxBytes];
        private static readonly List<Squad> emitting = new List<Squad>();
        private static float next;
        private static uint sequence;

        internal sealed class Display
        {
            internal float Primary = -10, Secondary = -10, ReloadUntil, ReloadDuration;
            internal float NativePrimary = -10, NativeSecondary = -10;
        }

        internal static void Clear()
        {
            foreach (var s in emitting) if (s != null) s.EmissionBits = 0;
            emitting.Clear();
            next = 0;
        }

        // ShotSound is called by Gun.SpawnBullet even on a headless server.
        // Leave the native report alone if this is a player or another mod.
        internal static bool Emission(Gun gun)
        {
            if (!(gun.attachedUnit is GroundVehicle)) return false;
            var m = InfantryTurretIndex.Shooter(gun);
            if (m == null || m.Owner == null) return false;
            var s = m.Owner;
            bool second = ReferenceEquals(m.Secondary, gun);
            if (s.Server)
            {
                // A just-fired weapon may have already dropped its target.
                // Wake the local view even in a solo game. The existing native
                // lastFired check still owns recoil and only runs once per shot.
                m.ReportFrame = Time.frameCount;
                if (!SquadNet.HasRemotePeers || !s.Initialized || (uint)m.RuntimeIndex >= Catalog.MaxMembers) return false;
                if (s.EmissionBits == 0) emitting.Add(s);
                s.EmissionBits |= 1u << (m.RuntimeIndex + (second ? 16 : 0));
                if (!second && gun.GetAmmoLoaded() <= 1) s.PushWeaponState = true;
                return false;
            }

            if (!SquadNet.RemoteClient) return false;
            // Some native single-fire stations also play the cue. Avoid a
            // second report in the same interval whichever message arrives first.
            var f = Get(m);
            float now = Time.time;
            bool echoed = now - (second ? f.Secondary : f.Primary) < .045f;
            if (second) { f.NativeSecondary = now; if (!echoed) f.Secondary = now; }
            else { f.NativePrimary = now; if (!echoed) f.Primary = now; }
            return echoed;
        }

        private static Display Get(Member m) => m.RemoteEffects ?? (m.RemoteEffects = new Display());

        private static void Put(int pos, uint n)
        {
            scratch[pos] = (byte)n;
            scratch[pos+1] = (byte)(n >> 8);
            scratch[pos+2] = (byte)(n >> 16);
            scratch[pos+3] = (byte)(n >> 24);
        }

        private static void Flush(INetworkPlayer peer, int size)
        {
            var data = new byte[size];
            Buffer.BlockCopy(scratch, 0, data, 0, size);
            // Lost visual frames must never hold up a boarding acknowledgement.
            try { peer.Send(new InfantryPacket { Kind = Kind, Data = data }, Channel.Unreliable); }
            catch (InvalidOperationException) { } // disappearing observer
        }

        internal static void Publish(HashSet<INetworkPlayer> peers)
        {
            if (emitting.Count == 0 || Time.unscaledTime < next) return;
            next = Time.unscaledTime + .045f;
            if (++sequence == 0) sequence++;
            foreach (var peer in peers)
            {
                if (peer == null) continue;
                int at = 0;
                foreach (var s in emitting)
                {
                    if (s == null || s.EmissionBits == 0 || s.Vehicle == null || s.Vehicle.disabled) continue;
                    var u = s.Vehicle;
                    if (u.Identity == null || !u.Identity.observers.Contains(peer) || u.NetId == 0) continue;
                    Put(at, u.persistentID.Id);
                    Put(at+4, u.NetId);
                    Put(at+8, sequence);
                    Put(at+12, s.EmissionBits);
                    at += BytesPerSquad;
                    if (at == MaxBytes) { Flush(peer, at); at = 0; }
                }
                if (at > 0) Flush(peer, at);
            }
            foreach (var s in emitting) if (s != null) s.EmissionBits = 0;
            emitting.Clear();
        }

        internal static void Receive(byte[] data)
        {
            if (data == null || data.Length > MaxBytes || data.Length % BytesPerSquad != 0) return;
            for (int p = 0; p < data.Length; p += BytesPerSquad)
            {
                var id = new PersistentID { Id = BitConverter.ToUInt32(data, p) };
                if (id.Id == 0 || !id.TryGetUnit(out var unit) || unit == null ||
                    unit.NetId != BitConverter.ToUInt32(data, p+4) || unit.disabled ||
                    !unit.TryGetComponent<Squad>(out var s) || !s.Initialized || s.Server ||
                    s.Members == null || s.Mode == SquadMode.Carried || s.Mode == SquadMode.ExternalLift) continue;
                uint serial = BitConverter.ToUInt32(data, p+8);
                if (serial == 0 || s.LastEmission != 0 && unchecked((int)(serial-s.LastEmission)) <= 0) continue;
                s.LastEmission = serial;
                uint mask = BitConverter.ToUInt32(data, p+12);
                for (int i = 0; i < s.Members.Length; i++)
                {
                    uint bit = 1u << i;
                    if ((mask & (bit | bit << 16)) == 0) continue;
                    var m = s.Members[i];
                    if (m == null || m.Part == null || m.Part.hitPoints <= 0) continue;
                    if ((mask & bit) != 0) Cue(m, false);
                    if ((mask & bit << 16) != 0) Cue(m, true);
                }
            }
        }

        private static void Cue(Member m, bool second)
        {
            var gun = (second ? m.Secondary : m.Weapon) as Gun;
            if (gun == null) return;
            var f = Get(m);
            float now = Time.time;
            if (now - (second ? f.NativeSecondary : f.NativePrimary) < .045f) return;
            if (second) f.Secondary = now;
            else f.Primary = now;
            FieldAudio.ReplaceReport(gun);
        }

        // Sparse authoritative snapshots give the remaining reload time.
        // Animate between them without advancing or enabling Gun.FixedUpdate.
        internal static void Reload(Member m, Gun gun, float seconds)
        {
            if (seconds <= 0f)
            {
                if (m.RemoteEffects != null) m.RemoteEffects.ReloadUntil = 0f;
                return;
            }
            var f = Get(m);
            float end = Time.time + seconds;
            f.ReloadDuration = F.Get<float>(gun, "reloadTime");
            if (f.ReloadUntil <= Time.time || Mathf.Abs(f.ReloadUntil - end) >= .35f)
                f.ReloadUntil = end;
        }

        internal static float Countdown(Member m, Gun gun)
        {
            if (gun == null || gun.GetAmmoLoaded() != 0) return 0f;
            var f = m.RemoteEffects;
            if (f == null || f.ReloadDuration <= 0f) return gun.GetReloadProgress();
            return Mathf.Clamp01((f.ReloadUntil - Time.time) / f.ReloadDuration);
        }
    }

    [HarmonyPatch(typeof(Weapon), "ReportReloading")]
    internal static class ReloadNotification
    {
        private static void Postfix(Weapon __instance)
        {
            if (!SquadNet.HasRemotePeers || !(__instance is Gun)) return;
            var m = InfantryTurretIndex.Shooter(__instance);
            if (m != null && m.Owner != null && m.Owner.Server && ReferenceEquals(m.Weapon, __instance))
                m.Owner.PushWeaponState = true;
        }
    }
}
