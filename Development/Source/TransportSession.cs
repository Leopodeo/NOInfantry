using NuclearOption.SavedMission;
using NuclearOption.Networking;
using HarmonyLib;

namespace NOInfantry.Squads
{
    // Host limits are per session. Never rewrite another player's saved config.
    internal static class TransportSession
    {
        internal const byte Kind=49;
        private static readonly int[] max={CargoSlotLayout.IbisMaximum,CargoSlotLayout.TarantulaMaximum,
            CargoSlotLayout.MercatorMaximum,CargoSlotLayout.ChimeraMaximum,CargoSlotLayout.PrimroseMaximum};
        private static readonly int[] min={6,6,8,8,2};
        private static byte[] remote;
        internal static void Clear(){remote=null;TransportPolicy.Clear();}
        internal static int DoorMode=>remote!=null && remote.Length>max.Length ? remote[max.Length]-1 :
            (Plugin.DefaultDoorMode!=null?Plugin.DefaultDoorMode.Value:-1);
        internal static bool Parallel=>remote!=null && remote.Length>max.Length ? remote[max.Length+1]!=0 :
            Plugin.DoubleFileAirdrop.Value;
        internal static bool Replica(Aircraft a)
        {
            if(a==null||!NetworkManagerNuclearOption.IsLoaded)return false;
            var net=NetworkManagerNuclearOption.i;
            return net!=null && net.Client.Active && !net.Server.Active &&
                !a.IsServer && (a.networked || a.NetId!=0);
        }

        internal static bool AwaitingHost
        {
            get
            {
                if(remote!=null||!NetworkManagerNuclearOption.IsLoaded)return false;
                var net=NetworkManagerNuclearOption.i;
                return net!=null && net.Client.Active && !net.Server.Active;
            }
        }
        private static int Local(int index)
        {
            switch(index)
            {
                case 0:return Plugin.IbisSeats.Value;
                case 1:return Plugin.TarantulaSeats.Value;
                case 2:return Plugin.MercatorSeats.Value;
                case 3:return Plugin.ChimeraSeats.Value;
                default:return Plugin.PrimroseSeats.Value;
            }
        }
        internal static int Capacity(Aircraft a)
        {
            if(CompactAirTransport.Is(a.definition))return CompactAirTransport.Seats;
            if(KarTransport.Is(a.definition))return KarTransport.Seats(a);
            int i=PrimroseCompatibility.Is(a.definition)?4:ChimeraCompatibility.Is(a.definition)?3:
                MercatorCompatibility.Is(a.definition)?2:PayloadStructure.Tarantula(a)?1:0;
            int seats=HelicopterTransport.Seats(a.definition);
            if(seats>0 && !Transport.IsIbis(a.definition))i=1;
            int limit=remote==null?Local(i):remote[i];
            return seats>0?System.Math.Min(limit,seats):limit;
        }
        internal static byte[] Limits()
        {
            var data=new byte[TransportPolicy.PacketBytes];
            Fill(data);
            return data;
        }
        private static readonly byte[] sample=new byte[TransportPolicy.PacketBytes];
        private static byte[] previous;
        private static float nextCheck;
        internal static void ResetPublisher(){previous=null;nextCheck=0f;}
        internal static byte[] Changed(float now)
        {
            if(now<nextCheck&&now>=nextCheck-.26f)return null;
            nextCheck=now+.25f;
            Fill(sample);
            if(previous!=null)
            {
                int i=0;
                while(i<sample.Length&&sample[i]==previous[i])i++;
                if(i==sample.Length)return null;
            }
            return previous=(byte[])sample.Clone();
        }
        private static void Fill(byte[] data)
        {
            for(int i=0;i<max.Length;i++)data[i]=(byte)Local(i);
            data[max.Length]=(byte)(Plugin.DefaultDoorMode.Value+1);
            data[max.Length+1]=(byte)(Plugin.DoubleFileAirdrop.Value?1:0);
            TransportPolicy.Write(data);
        }
        internal static bool Receive(byte[] data)
        {
            if(data==null||(data.Length!=max.Length&&data.Length!=max.Length+2&&data.Length!=TransportPolicy.PacketBytes))return false;
            if(data.Length>max.Length&&(data[max.Length]>5||data[max.Length+1]>1))return false;
            for(int i=0;i<max.Length;i++)if(data[i]<min[i]||data[i]>max[i])return false;
            if(!TransportPolicy.Receive(data))return false;
            remote=(byte[])data.Clone();
            return true;
        }

        // Older saved presets can be a valid native prefix followed by fewer
        // synthetic seats. Clone the list and append only empty infantry slots.
        // Never change a stock hardpoint, a cargo payload or a shared preset.
        internal static Loadout Complete(HardpointSet[] sets, Loadout value)
        {
            var slots=value?.mounts;
            if(sets==null||slots==null||slots.Count==0||slots.Count>=sets.Length||
                sets.Length>TransportLoadoutBounds.Limit)return value;
            for(int i=slots.Count;i<sets.Length;i++)
                if(sets[i]==null||!CargoConfiguration.Extra(sets[i]))return value;
            var completed=new Loadout();
            completed.mounts.AddRange(slots);
            while(completed.mounts.Count<sets.Length)completed.mounts.Add(Loadout.Mount.Empty);
            return completed;
        }

        // Spawner writes Networkloadout before Mirage sends the spawn, but
        // WeaponManager.SpawnWeapons runs later. A late peer has no capacity
        // handshake at that point. Give everybody the already-accepted slots.
        [HarmonyPatch(typeof(Aircraft),"set_Networkloadout")]
        private static class BeforeFirstReplication
        {
            static void Prefix(Aircraft __instance,ref Loadout __0,out bool __state)
            {
                __state=false;
                if(__0?.mounts==null||__0.mounts.Count==0||!NetworkManagerNuclearOption.IsLoaded||
                   !NetworkManagerNuclearOption.i.Server.Active||!__instance||__instance.NetId!=0||
                   !Transport.Supported(__instance.definition)||__instance.weaponManager==null)return;
                try
                {
                    var sets=__instance.weaponManager.hardpointSets;
                    if(sets==null||sets.Length==0)return;
                    var fit=Complete(sets,__0);
                    if(fit.mounts.Count!=sets.Length)return;
                    bool contains=false;
                    foreach(var slot in fit.mounts)
                        if(Catalog.InfantryMount(slot.WeaponMount)){contains=true;break;}
                    if(!contains&&ReferenceEquals(fit,__0))return;
                    // Do not trim the preset shared by the editor, respawn or AI.
                    if(ReferenceEquals(fit,__0))
                    {
                        fit=new Loadout();
                        fit.mounts.AddRange(__0.mounts);
                    }
                    __0=fit;
                    __state=contains;
                }
                catch(System.Exception ex)
                {
                    Plugin.Log.LogWarning("Transport preset initialization deferred to the weapon manager. "+ex.Message);
                }
            }

            static void Postfix(Aircraft __instance,Loadout __0,bool __state)
            {
                // Now the normal bay, turret, motorcycle and passenger checks
                // see this instance's assigned loadout. Network spawning follows.
                if(!__state||__instance==null||!ReferenceEquals(__instance.loadout,__0))return;
                try { CargoConfiguration.Validate(__instance); }
                catch(System.Exception ex)
                {
                    Plugin.Log.LogWarning("Transport capacity check deferred to the weapon manager. "+ex.Message);
                }
            }
        }

        // The native manager unconditionally substitutes the entire default
        // loadout on a length mismatch, before SpawnWeapons can validate seats.
        [HarmonyPatch(typeof(WeaponManager),"InitializeWeaponManager")]
        private static class BeforeNativeFallback
        {
            static void Prefix(WeaponManager __instance,Aircraft ___aircraft)
            {
                if(___aircraft==null||!Transport.Supported(___aircraft.definition))return;
                var loadout=___aircraft.loadout;
                var completed=Complete(__instance.hardpointSets,loadout);
                if(!ReferenceEquals(loadout,completed))___aircraft.loadout=completed;
            }
        }
    }
}
