using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Emit;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Keep stock rearmer costs, station allocation and RPCs. The field weapon
    // owns its chamber across changes of gunner. Carried squad guns retain
    // the core inventory rules except while controlled or finishing a short belt.
    internal static class VcsSupply
    {
        internal const byte Report=151;
        const byte Field=255;
        struct Snapshot
        {
            internal bool Valid;
            internal byte Index;
            internal int Loaded,Capacity,Total;
            internal float TimeLeft;
        }
        sealed class Tail
        {
            internal Gun Gun;
            internal int Missing;
            internal byte Index;
            internal HashSet<INetworkPlayer> Observers;
        }
        static readonly Dictionary<Gun,Tail> tails=new();
        static readonly List<Tail> pending=new();
        static float next;

        // A completed manual stroke replaces the automatic loader. Let the
        // next native physics step seat its already reserved magazine, trim
        // any short belt, and notify the station. Never grant ammo or change
        // lastFired, fireInterval, or the weapon's normal automatic reload.
        internal static bool FinishManualLoad(Gun gun)
        {
            if(!gun||!gun.attachedUnit||!gun.attachedUnit.IsServer)return false;
            float left=F.Get<float>(gun,"timeUntilReload");
            if(left<=0)return gun.GetAmmoLoaded()>0;
            if(gun.GetAmmoLoaded()>0||gun.ammo<=0||SquadSupply.GunAmmo(gun)<=0)return false;
            float step=Time.fixedDeltaTime;
            if(step>0&&left>step)F.Set(gun,"timeUntilReload",step);
            gun.enabled=true;
            return false;
        }
        // Seconds remaining at the actual firing rate. This is independent
        // of the chamber and expires even while the operator is off the gun.
        internal static float Recovery(Weapon weapon)=>Mathf.Max(0,F.Get<float>(weapon,"fireInterval")-
            (Time.timeSinceLevelLoad-F.Get<float>(weapon,"lastFired")));

        static bool ManagedGun(Gun g,out byte index)
        {
            index=Field;
            if(!g||!g.attachedUnit)return false;
            if(tails.TryGetValue(g,out var prior)){index=prior.Index;return true;}

            // A rearm between leases would otherwise include the chamber in
            // the reserve count. This also applies to the single-shot VR-96
            // and howitzer, whose last box can never be fractional.
            var owner=g.attachedUnit;
            if(owner is GroundVehicle||owner is Building)
            {
                var mount=FieldWeapon.ForStation(owner);
                if(mount)
                {
                    int port=VcsFortification.Number(mount,g);
                    if(port<0||port>2||mount.Vehicle!=owner||F.Get<int>(g,"maxMagazines")<=0)return false;
                    index=(byte)(Field-port);
                    return true;
                }
            }

            if(!VcsLink.AnyLease&&!VcsLink.Local)return false;
            var m=InfantryTurretIndex.Shooter(g);
            if(m==null||m.Weapon!=g||!Emplacements.CrewServed(m.Owner,m))return false;
            index=(byte)m.RuntimeIndex;
            return VcsLink.Active(m.Owner,index);
        }
        [HarmonyPatch(typeof(Gun),"Rearm")]
        static class Delivery
        {
            static void Prefix(Gun __instance,int __0,out Snapshot __state)
            {
                __state=default;
                if(!ManagedGun(__instance,out var index))return;
                int capacity=F.Get<int>(__instance,"magazineCapacity");
                if(capacity<=0)return;
                int full=__instance.GetFullAmmo();
                if(full<capacity)return;
                int total=Mathf.Clamp(SquadSupply.GunAmmo(__instance),0,full);
                int added=Mathf.Clamp(__0,0,full-total);
                __state=new Snapshot{Valid=true,Index=index,Capacity=capacity,Total=total+added,
                    Loaded=F.Get<int>(__instance,"bulletsLoaded"),TimeLeft=F.Get<float>(__instance,"timeUntilReload")};
            }

            // NOInfantry's MortarRearmInventory repacks all squad guns into
            // an initial partial magazine, then clears the timer. Run after it.
            [HarmonyPriority(Priority.Last),HarmonyAfter(Plugin.Id)]
            static void Postfix(Gun __instance,Snapshot __state)
            {
                if(!__state.Valid)return;
                var g=__instance;
                VcsFeedRules.Split(__state.Capacity,__state.Loaded,__state.Total,__state.TimeLeft>0,
                    out int spare,out int missing);
                F.Set(g,"bulletsLoaded",__state.Loaded);F.Set(g,"magazines",spare);
                F.Set(g,"timeUntilReload",__state.TimeLeft);
                g.ammo=__state.Total;
                Record(g,__state.Index,missing);
                if(!g.attachedUnit.IsServer)return;
                // A previously exhausted, sleeping gun still has to load the
                // newly delivered belt through its normal physics cycle.
                if(__state.Loaded==0&&__state.TimeLeft<=0&&spare>0)g.enabled=true;
                if(__state.Index!=Field&&g.attachedUnit.TryGetComponent<Squad>(out var s))
                    s.PushWeaponState=true;
                SquadNet.Dirty=true;
            }
        }

        // Rearm clears Reloading just before notifying station listeners.
        // Preserve the live cycle at that write. A postfix would first publish
        // a false "ready" event, then have to send a second correction.
        [HarmonyPatch(typeof(WeaponStation),"Rearm")]
        static class Station
        {
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var flag=AccessTools.Field(typeof(WeaponStation),nameof(WeaponStation.Reloading));
                var write=AccessTools.Method(typeof(Station),nameof(SetReloading));
                foreach(var op in instructions)
                {
                    if(op.opcode==OpCodes.Stfld&&Equals(op.operand,flag))
                    {op.opcode=OpCodes.Call;op.operand=write;}
                    yield return op;
                }
            }
            static void SetReloading(WeaponStation station,bool reloading)
            {
                if(!reloading&&station.Weapons!=null)
                    foreach(var w in station.Weapons)
                        if(w is Gun g&&g&&F.Get<float>(g,"timeUntilReload")>0&&ManagedGun(g,out _))
                        {reloading=true;break;}
                station.Reloading=reloading;
            }
        }

        [HarmonyPatch(typeof(SquadSupply),"GunAmmo")]
        static class Exact
        {
            static void Postfix(Gun __0,ref int __result)
            {
                if(tails.Count==0||!tails.TryGetValue(__0,out var t)||t.Missing==0)return;
                // A core roster snapshot may already show the last belt
                // loaded, before the next reliable VCS receipt reaches us.
                if(F.Get<int>(__0,"magazines")<=0&&F.Get<float>(__0,"timeUntilReload")<=0)
                {Record(__0,t.Index,0);return;}
                __result=Mathf.Max(0,__result-t.Missing);
            }
        }

        [HarmonyPatch(typeof(Weapon),"ReportReloading")]
        static class Finish
        {
            static void Prefix(Weapon __instance,bool __0)
            {
                // Gun.FixedUpdate has just filled the final magazine. Trim it
                // before the station, roster and shooting logic can observe it.
                if(__0||tails.Count==0||__instance is not Gun g||!tails.TryGetValue(g,out var t)||
                    t.Missing==0||F.Get<int>(g,"magazines")!=0||F.Get<float>(g,"timeUntilReload")>0)return;
                int capacity=F.Get<int>(g,"magazineCapacity");
                if(F.Get<int>(g,"bulletsLoaded")!=capacity||g.ammo!=capacity-t.Missing)return;
                F.Set(g,"bulletsLoaded",g.ammo);
                Record(g,t.Index,0);
            }
        }

        // Native snapshots contain a magazine count, not the size of the
        // last box. Send one reliable correction on a change and when a peer
        // first observes the unit. Do not edit the NOInfantry wire format.
        static void Record(Gun gun,byte index,int missing)
        {
            bool server=gun.attachedUnit&&gun.attachedUnit.IsServer;
            if(!server&&missing==0){tails.Remove(gun);return;}
            if(!tails.TryGetValue(gun,out var t))
            {
                if(missing==0&&(!server||!SquadNet.HasRemotePeers))return;
                t=new Tail{Gun=gun,Index=index};
                tails.Add(gun,t);pending.Add(t);
            }
            t.Missing=missing;t.Observers?.Clear();next=0;
        }
        // A medical split creates the same crew at the same member indices.
        // Its copied native magazine count cannot encode a part-filled last box.
        // Keep the original unchanged until the split successfully commits.
        internal static void CopyReserve(Gun source,Gun destination)
        {
            if(source&&destination&&source!=destination&&tails.TryGetValue(source,out var t)&&t.Missing>0)
                Record(destination,t.Index,t.Missing);
        }
        static byte[] Packet(Tail t)
        {
            var g=t.Gun;var unit=g.attachedUnit;
            using var stream=new MemoryStream(25);using var w=new BinaryWriter(stream);
            w.Write(unit.persistentID.Id);w.Write(unit.NetId);w.Write(t.Index);
            w.Write(F.Get<int>(g,"bulletsLoaded"));w.Write(F.Get<int>(g,"magazines"));
            w.Write(t.Missing);w.Write(F.Get<float>(g,"timeUntilReload"));
            return stream.ToArray();
        }
        internal static void Forget(INetworkPlayer peer)
        {
            foreach(var t in pending)t.Observers?.Remove(peer);
        }
        static void Share(INetworkPlayer peer,Player player)=>Share(peer,false);
        internal static void Refresh(INetworkPlayer peer)=>Share(peer,true);
        static void Share(INetworkPlayer peer,bool refresh)
        {
            if(!VcsEquipmentSync.Compatible(peer))return;
            foreach(var t in pending)
            {
                var g=t.Gun;
                if(!g||!g.attachedUnit||g.attachedUnit.disabled||!g.attachedUnit.IsServer)continue;
                if(!SquadNet.VisibleTo(peer,g.attachedUnit)){t.Observers?.Remove(peer);continue;}
                t.Observers??=new HashSet<INetworkPlayer>();
                if(t.Observers.Add(peer)||refresh)SquadNet.SendAuthenticated(peer,Report,Packet(t));
            }
        }
        static bool Gone(INetworkPlayer peer)=>!SquadNet.peers.Contains(peer);
        internal static void Tick()
        {
            if(pending.Count==0||Time.unscaledTime<next)return;
            next=Time.unscaledTime+.8f;
            if(SquadNet.HasRemotePeers)SquadNet.ForConnected(Share);
            for(int i=pending.Count-1;i>=0;--i)
            {
                var t=pending[i];var g=t.Gun;
                if(!g||!g.attachedUnit||g.attachedUnit.disabled||t.Missing==0||
                   !tails.TryGetValue(g,out var saved)||saved!=t)
                {
                    if(tails.TryGetValue(g,out var current)&&current==t)tails.Remove(g);
                    pending.RemoveAt(i);continue;
                }
                t.Observers?.RemoveWhere(Gone);
            }
        }
        static Gun Resolve(uint id,uint net,byte index)
        {
            if(!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.disabled||unit.IsServer||
               unit.NetId!=net||unit.persistentID.Id!=id)return null;
            Gun g;
            if(index>=Field-2)g=VcsFortification.At(FieldWeapon.ForStation(unit),Field-index);
            else
            {
                if(!unit.TryGetComponent<Squad>(out var s)||!s.Initialized||s.Members==null||index>=s.Members.Length||
                   s.Members[index]==null||!Emplacements.CrewServed(s,s.Members[index]))return null;
                g=s.Members[index].Weapon as Gun;
            }
            return g&&g.attachedUnit==unit?g:null;
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length!=25||!VcsEquipmentSync.Current(false))return;
            uint id=BitConverter.ToUInt32(data,0),net=BitConverter.ToUInt32(data,4);byte index=data[8];
            int loaded=BitConverter.ToInt32(data,9),spare=BitConverter.ToInt32(data,13),missing=BitConverter.ToInt32(data,17);
            float timer=BitConverter.ToSingle(data,21);
            // There can be maxMagazines + 1 spare boxes before an empty
            // weapon reserves its first newly delivered box on the next tick.
            if(id==0||net==0||loaded<0||spare<0||spare>101||missing<0||!(timer>=-1&&timer<=600))return;
            var g=Resolve(id,net,index);
            if(!g){VcsEquipmentSync.MissingGun();return;}
            int capacity=F.Get<int>(g,"magazineCapacity");
            if(loaded>capacity||missing>=capacity){VcsEquipmentSync.MissingGun();return;}
            int total=loaded+(spare+(timer>0?1:0))*capacity-missing;
            if(total<loaded)return;
            if(total>g.GetFullAmmo()){VcsEquipmentSync.MissingGun();return;}
            F.Set(g,"bulletsLoaded",loaded);F.Set(g,"magazines",spare);
            F.Set(g,"timeUntilReload",timer);g.ammo=total;
            Record(g,index,missing);
            var station=F.Get<WeaponStation>(g,"weaponStation");
            if(station!=null){station.Reloading=timer>0;station.AccountAmmo();station.Updated();}
        }
        internal static void Clear(){tails.Clear();pending.Clear();next=0;}
    }
}
