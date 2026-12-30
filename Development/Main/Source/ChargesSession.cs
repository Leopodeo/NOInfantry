using System;
using System.Runtime.CompilerServices;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Core's reliable hello can precede the client's mission and gun replicas.
    // Ask once when ready. Never queue a stale chamber, timer or blast for replay.
    internal static class VcsEquipmentSync
    {
        internal const byte Request=158;
        static readonly float[] retryAfter={1.5f,3,6,10};
        sealed class Limit { internal float Next,Until; internal int Count; internal uint Token; }
        static ConditionalWeakTable<INetworkPlayer,Limit> limits=new();
        static object mission,handler;
        static bool server,ready,retry;
        static int attempts,starts;
        static uint sequence,token;
        static float due,until;

        // A live network manager can survive a mission switch, and a client
        // can reconnect without creating a new Mission object.
        internal static bool Current(bool authority)
        {
            if(!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return false;
            var net=NetworkManagerNuclearOption.i;
            if(authority!=net.Server.Active||!authority&&!net.Client.Active)return false;
            var active=authority?net.Server.MessageHandler:net.Client.MessageHandler;
            var scene=MissionManager.CurrentMission;
            if(active==null||scene==null)return false;
            if(!ReferenceEquals(mission,scene)||!ReferenceEquals(handler,active)||server!=authority)
            {
                if(handler!=null)Clear();
                mission=scene;handler=active;server=authority;
                if(!server){if(++sequence==0)++sequence;token=sequence;}
            }
            return true;
        }

        // Coalesce all currently unresolved guns into a bounded refresh.
        // Replies contain live state from the host, never the old input packet.
        internal static void MissingGun()
        {
            if(!ready||server||retry)return;
            float now=Time.unscaledTime;
            if(now>=until){attempts=0;until=now+30;}
            if(attempts>=retryAfter.Length)return;
            due=now+retryAfter[attempts++];retry=true;
        }
        static bool Send(bool supplyOnly)
        {
            if(!ReferenceEquals(handler,SquadNet.clientHandler)||!SquadNet.helloAcknowledged||
               !GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ||p.NetId==0)return false;
            var data=new byte[9];BitConverter.GetBytes(p.NetId).CopyTo(data,0);data[4]=(byte)(supplyOnly?1:0);
            BitConverter.GetBytes(token).CopyTo(data,5);
            try
            {
                NetworkManagerNuclearOption.i.Client.Send(new InfantryPacket{Kind=Request,Data=data},Channel.Reliable);
                return true;
            }
            catch(InvalidOperationException){return false;}
        }
        // A ready reply must correspond to this exact player and setup
        // attempt. An acknowledgement delayed across a map change is stale.
        internal static void Confirm(byte[] data)
        {
            if(data==null||data.Length!=9||data[4]!=0||!Current(false)||ready||starts==0||
               BitConverter.ToUInt32(data,5)!=token||!GameManager.GetLocalPlayer<Player>(out var p)||!p||
               p.NetId!=BitConverter.ToUInt32(data,0))return;
            ready=true;
        }
        internal static bool Confirmed(uint session)=>Current(false)&&ready&&session==token;
        internal static void Tick()
        {
            if(!NetworkManagerNuclearOption.IsLoaded||!Current(NetworkManagerNuclearOption.i.Server.Active))
            {
                if(handler!=null)Clear();
                return;
            }
            if(!server&&(retry||!ready&&starts<=retryAfter.Length)&&Time.unscaledTime>=due)
            {
                float now=Time.unscaledTime;
                if(retry&&now>=until)retry=false;
                else if(!Send(ready))due=now+.5f;
                else if(ready)retry=false;
                else
                {
                    if(starts<retryAfter.Length)due=now+retryAfter[starts];
                    starts++;
                }
            }
            VcsCharges.Tick();VcsSupply.Tick();
        }

        // A core-only player never sends this VCS handshake. They must not
        // receive VCS case, grenade or belt packets as part of their core hello.
        internal static uint Session(INetworkPlayer peer)=>peer!=null&&limits.TryGetValue(peer,out var l)?l.Token:0;
        internal static bool Compatible(INetworkPlayer peer)=>Session(peer)!=0;
        internal static void Refresh(INetworkPlayer peer,byte[] data)
        {
            if(peer==null||data==null||data.Length!=9||data[4]>1||!SquadNet.peers.Contains(peer)||!Current(true)||
               !ReferenceEquals(handler,SquadNet.serverHandler))return;
            uint request=BitConverter.ToUInt32(data,5);if(request==0)return;
            var p=SquadNet.ResolvePlayer(peer);
            if(!p||!p.IsServer||!p.HQ||p.NetId==0||p.NetId!=BitConverter.ToUInt32(data,0))return;
            if(data[4]!=0&&(!limits.TryGetValue(peer,out var existing)||existing.Token!=request))return;
            var limit=limits.GetOrCreateValue(peer);
            float now=Time.unscaledTime;
            if(now<limit.Next)return;
            if(now>=limit.Until){limit.Count=0;limit.Until=now+30;}
            if(limit.Count>=10)return;
            limit.Next=now+1;limit.Count++;
            if(data[4]==0)
            {
                limit.Token=request;
                // Reliable order lets the client request a fresh gun correction
                // even if this first set of equipment beats the replica spawn.
                SquadNet.SendAuthenticated(peer,Request,data);
                VcsCharges.Refresh(peer,p);
                VcsGrenades.RefreshSmoke(peer,request);
            }
            VcsSupply.Refresh(peer);
        }
        internal static void Forget(INetworkPlayer peer)
        {
            if(peer==null)return;
            limits.Remove(peer);VcsCharges.Forget(peer);VcsSupply.Forget(peer);
        }
        internal static void Clear()
        {
            mission=handler=null;server=ready=retry=false;attempts=starts=0;token=0;due=until=0;
            limits=new ConditionalWeakTable<INetworkPlayer,Limit>();
            VcsCharges.Clear();VcsSupply.Clear();VcsGrenades.ClearReports();
        }
    }
}
