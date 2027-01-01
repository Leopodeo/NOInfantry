using System;
using System.IO;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsRecon
    {
        internal static bool HasOffer=>SupportBrief.HasOffer;
        internal static bool PilotActive=>SupportBrief.PilotActive;
        internal static int PilotWeapon=>SupportBrief.PilotWeapon;
        internal static int PilotTargets=>SupportBrief.PilotTargets;
        internal static uint PilotTarget(int i)=>SupportBrief.PilotTarget(i);
        internal static bool PilotMark(out GlobalPosition mark)=>SupportBrief.PilotMark(out mark);
        static bool BusyPilot()=>VcsView.InMenu||VcsDeath.Blocked||VcsDeployment.Open||VcsTransport.Menu||
            VcsTransport.PilotOffer||VcsVehicle.Active||VcsLink.Local;
        internal static bool PilotInput()=>SupportBrief.Embedded&&SupportBrief.PilotInput();
        internal static bool Answer(bool accept)=>SupportBrief.Answer(accept);
        internal static void ReceivePilot(byte[] data)
        {
            if(VcsVehicle.Active||VcsLink.Local)return;
            SupportBrief.Read(data,b=>ToHost(ReplyFlight,b),BusyPilot,()=>VcsAudio.Cue(2));
        }
        static bool RefreshTracks(Request r)
        {
            if(r.AreaCall)return true;
            for(int i=r.Selections.Count-1;i>=0;i--)
            {
                var u=r.Selections[i];
                if(!Surface(r.Side,u)||!r.Side.TryGetKnownPosition(u,out _)||
                   r.Peer!=null&&!SquadNet.VisibleTo(r.Peer,u)||
                   !Here(r.Crew)&&!SquadNet.VisibleTo(r.Crew.Owner,u))r.Selections.RemoveAt(i);
            }
            r.Target=r.Selections.Count==0?null:r.Selections[0];
            return r.Target;
        }
        static string PilotEnd(Request r)
        {
            var a=r.Aircraft;
            if(!a||!r.Crew||!r.Side||r.Crew.HQ!=r.Side||a.NetworkHQ!=r.Side||!HumanPilot(a,r.Crew))
                return "Air support   /   Pilot unavailable";
            if(Time.time>=r.Expires)return r.Offered?"Air support   /   No reply":"Air support   /   Window ended";
            if(!StoreRemaining(r))return "Air support   /   Requested stores depleted";
            if(!RefreshTracks(r))return "Air support   /   No targets remain";
            return null;
        }
        static void PilotReply(Player p,byte[] b)
        {
            if(!p||b[12]>1||!p.Aircraft||!sorties.TryGetValue(p.Aircraft,out var r)||
               !r.Human||r.Crew!=p||r.Aircraft!=p.Aircraft||r.Ticket!=BitConverter.ToUInt32(b,0)||
               r.Aircraft.persistentID.Id!=BitConverter.ToUInt32(b,4)||r.Aircraft.NetId!=BitConverter.ToUInt32(b,8)||
               !Owned(r)||PilotEnd(r)!=null)return;
            if(b[12]==0)
            {
                sorties.Remove(r.Aircraft);
                HandBack(r);SendSupport(r,true);
                VcsSquadTactics.Report(r.Caller,NameOf(p)+(r.Offered?" declined":" left air support"));
                return;
            }
            if(!r.Offered)return;
            if(!SupportStores.Valid(r.Aircraft,r.WeaponIndex))
            {
                SendPilot(r,false);return;
            }
            r.Offered=false;r.Expires=Time.time+300;
            cooldowns[r.Caller]=Time.time+45;
            SendSupport(r);
            VcsSquadTactics.Report(r.Caller,NameOf(p)+" accepted   /   "+r.Aircraft.definition.unitName);
        }
        static void SendPilot(Request r,bool ended)
        {
            var p=r.Crew;
            if(!p||!Here(p)&&(p.Owner==null||!SquadNet.peers.Contains(p.Owner)||SquadNet.ResolvePlayer(p.Owner)!=p))return;
            using var stream=new MemoryStream(160);
            using var w=new BinaryWriter(stream);
            w.Write(p.NetId);w.Write(r.Ticket);w.Write((byte)(ended?0:r.Offered?1:2));
            if(!ended)
            {
                var a=r.Aircraft;
                if(!a||!r.Customer||p.HQ!=r.Side||!SquadNet.Controls(p,a))return;
                w.Write(a.persistentID.Id);w.Write(a.NetId);
                w.Write(Mathf.Max(0,r.Expires-Time.time));
                w.Write(NameOf(r.Customer));w.Write(r.WeaponIndex);w.Write(Short(SupportStores.Name(a,r.WeaponIndex),32));
                w.Write(r.AreaCall?"Search 1.5 km":Short(r.Target?r.Target.unitName:"Surface contact",30));
                int count=r.AreaCall?0:r.Selections.Count;
                w.Write((byte)count);
                for(int i=0;i<Math.Max(1,count);i++)
                {
                    if(count==0){w.Write(0u);w.Write(r.Area.x);w.Write(r.Area.y);w.Write(r.Area.z);break;}
                    var u=r.Selections[i];
                    if(!u||!r.Side.TryGetKnownPosition(u,out var point))return;
                    w.Write(u.persistentID.Id);w.Write(point.x);w.Write(point.y);w.Write(point.z);
                }
            }
            if(Here(p))ReceivePilot(stream.ToArray());
            else SquadNet.SendAuthenticated(p.Owner,PilotReport,stream.ToArray());
        }
    }
}
