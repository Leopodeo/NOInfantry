using System;
using System.Collections.Generic;
using System.IO;
using Mirage;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static partial class VcsGrenades
    {
        const float ScreenLifetime=26;
        sealed class ScreenCloud
        {
            internal uint Id;
            internal GlobalPosition Ground;
            internal float Start,Radius,Opacity;
            internal GameObject View;
        }
        static readonly List<ScreenCloud> smoke=new();
        internal static bool HasSmoke=>smoke.Count!=0;

        static ScreenCloud FindCloud(uint id)
        {
            foreach(var c in smoke)if(c.Id==id)return c;
            return null;
        }
        static void Sample(ScreenCloud c,float age)
        {
            c.Radius=VcsGrenadeRules.Radius(age);
            c.Opacity=VcsGrenadeRules.Opacity(age);
            if(c.View)VcsGrenadeEffects.UpdateCloud(c.View,c.Ground.ToLocalPosition(),c.Radius,c.Opacity,age);
        }
        // An ordinary end report and a reliable refresh can describe the same
        // cloud. Adopt a more advanced phase without ever restarting its life.
        static void Screen(uint id,GlobalPosition ground,float age)
        {
            var c=FindCloud(id);
            if(c==null)
            {
                c=new ScreenCloud{Id=id,Ground=ground};
                smoke.Add(c);
                if(Render)c.View=VcsGrenadeEffects.Cloud(ground.ToLocalPosition(),VcsGrenadeRules.ReportTint(id));
            }
            else if(age<=Time.time-c.Start)return;
            c.Start=Time.time-age;
            Sample(c,age);
        }
        static void TickSmoke()
        {
            for(int i=smoke.Count-1;i>=0;i--)
            {
                var c=smoke[i];float age=Time.time-c.Start;
                if(age>=ScreenLifetime)
                {
                    if(c.View)Object.Destroy(c.View);
                    smoke.RemoveAt(i);continue;
                }
                Sample(c,age);
            }
        }
        static void ClearSmoke()
        {
            foreach(var c in smoke)if(c.View)Object.Destroy(c.View);
            smoke.Clear();
        }
        internal static bool Blocked(Vector3 from,Vector3 to)
        {
            if(smoke.Count==0)return false;
            var segment=to-from;
            float length=segment.magnitude;
            if(length<.25f)return false;
            Vector3 direction=segment/length;
            foreach(var cloud in smoke)
            {
                if(cloud.Opacity<.18f)continue;
                Vector3 center=cloud.Ground.ToLocalPosition()+Vector3.up*2;
                float projection=Vector3.Dot(center-from,direction);
                if(VcsGrenadeRules.Occludes(length,projection,(center-from-direction*projection).sqrMagnitude,
                    cloud.Radius,cloud.Opacity))return true;
            }
            return false;
        }

        // Snapshot only the shared screen. Never include a thrower's identity,
        // source, trajectory or pouch. The 4 + 20*n byte layout is disjoint
        // from the existing 30-byte launch and end reports on this channel.
        const int ScreenBytes=20,ScreensPerPacket=24;
        internal static void RefreshSmoke(INetworkPlayer peer,uint session)
        {
            if(smoke.Count==0||!MissionManager.i)return;
            float clock=MissionManager.i.MissionTime;
            using var stream=new MemoryStream(4+ScreenBytes*Math.Min(ScreensPerPacket,smoke.Count));
            using var w=new BinaryWriter(stream);
            foreach(var c in smoke)
            {
                float age=Time.time-c.Start;
                if(!(age>=0&&age<ScreenLifetime))continue;
                if(stream.Length==0)w.Write(session);
                w.Write(c.Id);w.Write(c.Ground.x);w.Write(c.Ground.y);w.Write(c.Ground.z);
                // Translate scaled simulation age to the shared mission clock
                // only at transmission. Network transit is part of the age.
                w.Write(clock-age);
                if(stream.Length<4+ScreenBytes*ScreensPerPacket)continue;
                SquadNet.SendAuthenticated(peer,Report,stream.ToArray());
                stream.SetLength(0);
            }
            if(stream.Length>0)SquadNet.SendAuthenticated(peer,Report,stream.ToArray());
        }
        // Eight bytes only. No trajectory, sound, smoke or damage event.
        static void Withdraw(INetworkPlayer peer,uint id)
        {
            uint session=VcsEquipmentSync.Session(peer);
            if(session==0||id==0)return;
            var data=new byte[8];
            BitConverter.GetBytes(session).CopyTo(data,0);
            BitConverter.GetBytes(id).CopyTo(data,4);
            SquadNet.SendAuthenticated(peer,Report,data);
        }
        static void ReceiveSupplement(byte[] data)
        {
            if(data.Length==8)
            {
                uint id=BitConverter.ToUInt32(data,4);
                if(id!=0&&VcsEquipmentSync.Confirmed(BitConverter.ToUInt32(data,0)))DropRemote(id);
                return;
            }
            if(data.Length<4+ScreenBytes||data.Length>4+ScreenBytes*ScreensPerPacket||(data.Length-4)%ScreenBytes!=0||
               !VcsEquipmentSync.Confirmed(BitConverter.ToUInt32(data,0))||!MissionManager.i)return;
            float clock=MissionManager.i.MissionTime;
            for(int i=4;i<data.Length;i+=ScreenBytes)
            {
                uint id=BitConverter.ToUInt32(data,i);
                float age=clock-BitConverter.ToSingle(data,i+16);
                if(id==0||!(age>=-.5f&&age<ScreenLifetime))continue;
                var point=new GlobalPosition(BitConverter.ToSingle(data,i+4),BitConverter.ToSingle(data,i+8),BitConverter.ToSingle(data,i+12));
                if(!(point.ToLocalPosition().sqrMagnitude<1e14f))continue;
                DropRemote(id);
                Screen(id,point,Math.Max(0,age));
            }
        }
    }
}
