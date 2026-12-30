using System;
using System.Collections.Generic;
using Mirage;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal sealed partial class CabinDefense
    {
        // Observer-only presentation. No player command, squad record or
        // projectile goes through this channel. Lost snapshots expire locally.
        internal const byte Kind=56;
        private uint sequence;
        private static uint nextSequence;
        private float publishAt;
        internal static void Publish(HashSet<INetworkPlayer> peers)
        {
            foreach(var pair in watches)
            {
                var a=pair.Key;var w=pair.Value;
                if(!a||!a.IsServer||!w.active||!a.Identity||a.NetId==0||Time.time<w.publishAt)continue;
                w.publishAt=Time.time+.14f;
                var data=new byte[33];
                BitConverter.GetBytes(a.persistentID.Id).CopyTo(data,0);
                BitConverter.GetBytes(a.NetId).CopyTo(data,4);
                BitConverter.GetBytes(++nextSequence).CopyTo(data,8);
                data[12]=(byte)(w.Rise*255f);
                int pos=13;
                foreach(var p in w.posts)
                {
                    data[pos++]=(byte)(p.Seat+1);
                    data[pos++]=(byte)(p.Move*255f);
                    data[pos++]=(byte)(Mathf.Clamp(p.Axis.x,-1,1)*126f+127);
                    data[pos++]=(byte)(Mathf.Clamp(p.Axis.z,-1,1)*126f+127);
                    data[pos++]=Time.time-p.Flash<.14f?(byte)(1+(int)p.Sound):(byte)0;
                }
                foreach(var peer in peers)
                    if(peer!=null&&a.Identity.observers.Contains(peer))
                        try{peer.Send(new InfantryPacket{Kind=Kind,Data=data},Channel.Unreliable);}
                        catch(InvalidOperationException){}
            }
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length!=33||!MissionManager.IsRunning)return;
            var id=new PersistentID{Id=BitConverter.ToUInt32(data,0)};
            if(!id.TryGetUnit(out var unit)||!(unit is Aircraft a)||!a||a.IsServer||a.disabled||
               a.NetId!=BitConverter.ToUInt32(data,4)||!Supported(a))return;
            var w=Get(a);uint seq=BitConverter.ToUInt32(data,8);
            if(seq<=w.sequence||w.Busy())return;
            w.sequence=seq;w.active=true;w.receivedUntil=Time.time+.55f;
            w.began=Time.time-DeploymentTempo.Duration(.8f)*data[12]/255f;
            int pos=13;
            foreach(var p in w.posts)
            {
                p.Seat=data[pos++]-1;p.Move=data[pos++]/255f;
                p.Axis=new Vector3((data[pos++]-127)/126f,0,(data[pos++]-127)/126f);
                int cue=data[pos++]-1;
                if(cue<0||p.Seat<0)continue;
                p.Flash=Time.time; p.Sound=(Recording)cue;
                var sound=p.Sound;
                if(sound==Recording.Rifle||sound==Recording.Launcher||sound==Recording.MachineGun||sound==Recording.Marksman)
                    FieldAudio.Report(sound,w.Eye(p),true);
            }
        }
    }
}
