using System;
using System.IO;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsFpv
    {
        internal const byte Control=159,Report=160;
        internal enum Command:byte { Launch,Fly,Cut }
        static uint counter;
        static float nextRefresh;
        internal static void Submit(Squad s,Command cmd,Controls input)
        {
            if(!Ready(s)||VcsLink.Local!=s||!VcsScout.Open)return;
            var f=Get(s);
            uint token=VcsLink.Assignment(s);
            if(token==0)return;
            if(++counter==0)++counter;
            if(s.Server)
            {
                Accept(s,token,counter,f.FlightId,cmd,input);
                return;
            }
            if(cmd==Command.Launch&&Time.unscaledTime<f.Pending)return;
            if(cmd==Command.Cut)input.Aim=Quaternion.identity;
            using var ms=new MemoryStream(41);using var w=new BinaryWriter(ms);
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            w.Write(token);w.Write(counter);w.Write(f.FlightId);w.Write((byte)cmd);
            Write(w,input.Aim);w.Write(input.Throttle);
            bool edge=cmd==Command.Launch||cmd==Command.Cut;
            try
            {
                NetworkManagerNuclearOption.i.Client.Send(new InfantryPacket{Kind=Control,Data=ms.ToArray()},
                    edge?Channel.Reliable:Channel.Unreliable);
                if(cmd==Command.Launch)f.Pending=Time.unscaledTime+2;
            }
            catch(InvalidOperationException){ }
        }
        static Squad Resolve(byte[] b)
        {
            if(!new PersistentID{Id=BitConverter.ToUInt32(b,0)}.TryGetUnit(out var unit)||!unit||
                unit.NetId!=BitConverter.ToUInt32(b,4)||!unit.TryGetComponent<Squad>(out var s)||!Team(s))return null;
            return s;
        }
        internal static void Handle(INetworkPlayer peer,byte[] b)
        {
            if(b==null||b.Length!=41||b[20]>(byte)Command.Cut||!MissionManager.IsRunning)return;
            var s=Resolve(b);
            if(!Ready(s)||!s.Server||!SquadNet.VisibleTo(peer,s.Vehicle)||
                !VcsLink.Controls(SquadNet.ResolvePlayer(peer),s))return;
            var aim=new Quaternion(BitConverter.ToSingle(b,21),BitConverter.ToSingle(b,25),
                BitConverter.ToSingle(b,29),BitConverter.ToSingle(b,33));
            float power=BitConverter.ToSingle(b,37);
            if(!(Mathf.Abs(Quaternion.Dot(aim,aim)-1)<.001f&&Mathf.Abs(power)<=1))return;
            var c=new Controls{Aim=aim.normalized,Throttle=power};
            Accept(s,BitConverter.ToUInt32(b,8),BitConverter.ToUInt32(b,12),BitConverter.ToUInt32(b,16),(Command)b[20],c);
        }
        static void Accept(Squad s,uint token,uint seq,uint id,Command cmd,Controls c)
        {
            if(token==0||seq==0||token!=VcsLink.Assignment(s)||!PilotValid(s)||!VcsLink.Controller(s))return;
            var f=Get(s);
            if(f.Lease==token&&f.Sequence!=0&&unchecked((int)(seq-f.Sequence))<=0)return;
            if(f.FlightId!=id||f.Active&&f.Lease!=token)return;
            f.Sequence=seq;f.Lease=token;
            if(cmd==Command.Launch)
            {
                if(f.Active||Time.unscaledTime<f.NextAction)return;
                f.NextAction=Time.unscaledTime+.55f;
                f.Change(Launch(f,c.Aim.eulerAngles.y));
                Publish(f,true);
                return;
            }
            if(!f.Active)return;
            if(cmd==Command.Cut){End(f,Event.Discarded);return;}
            f.Input=c;
            f.LastInput=Time.unscaledTime;
        }
        static void Write(BinaryWriter w,Quaternion q){w.Write(q.x);w.Write(q.y);w.Write(q.z);w.Write(q.w);}
        static void Write(BinaryWriter w,Vector3 v){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
        static Vector3 Read(BinaryReader r)=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static void Publish(Flight f,bool edge)
        {
            f.NextPacket=Time.unscaledTime+(f.Active?.05f:1.6f);
            if(!SquadNet.HasRemotePeers)return;
            var s=f.Owner;
            using var ms=new MemoryStream(70);using var w=new BinaryWriter(ms);
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);w.Write(++f.Frame);
            w.Write(f.FlightId);w.Write((byte)f.Left);w.Write((byte)f.Status);
            if(f.Active)
            {
                w.Write(f.Position.x);w.Write(f.Position.y);w.Write(f.Position.z);
                Write(w,f.Velocity);Write(w,f.Rotation);
                w.Write(f.Battery);w.Write(f.Age);w.Write(f.Motor);
            }
            var packet=new InfantryPacket{Kind=Report,Data=ms.ToArray()};
            SquadNet.ForConnected((peer,p)=>{
                if(!SquadNet.VisibleTo(peer,s.Vehicle)||!f.Active&&!edge&&p!=VcsLink.Controller(s))return;
                try{peer.Send(packet,edge?Channel.Reliable:Channel.Unreliable);}
                catch(InvalidOperationException){}
            });
        }
        static void Refresh(INetworkPlayer peer,Player player,Squad s)
        {
            if(peer==null||!Ready(s))return;
            var f=Get(s);
            if(!f.Active&&Time.unscaledTime>=f.NextPacket)Publish(f,false);
        }
        internal static void Receive(byte[] b)
        {
            if(b==null||b.Length<18||b[16]>Capacity||b[17]>(byte)Event.Intercepted||!MissionManager.IsRunning)return;
            bool flying=b[17]==(byte)Event.Flying;
            if(b.Length!=(flying?70:18))return;
            var s=Resolve(b);if(!s||s.Server)return;
            var f=Get(s);
            uint frame=BitConverter.ToUInt32(b,8);
            if(f.Frame!=0&&unchecked((int)(frame-f.Frame))<=0)return;
            uint id=BitConverter.ToUInt32(b,12);
            bool start=flying&&(!f.Active||f.FlightId!=id);
            f.Frame=frame;f.Left=b[16];f.FlightId=id;
            f.LastPacket=Time.unscaledTime;
            if(f.Status!=(Event)b[17]||start)f.Change((Event)b[17]);
            f.Active=flying;
            if(!flying)
            {
                f.Model?.Dispose();f.Model=null;
                return;
            }
            using var ms=new MemoryStream(b);using var r=new BinaryReader(ms);
            ms.Position=18;
            var position=new GlobalPosition(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            f.Velocity=Read(r);
            f.Received=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()).normalized;
            if(start)f.Rotation=f.Received;
            f.Battery=r.ReadSingle();f.Age=r.ReadSingle();f.Motor=r.ReadSingle();
            f.Correction=position-f.Position;
            if(start||f.Correction.sqrMagnitude>64)
            {f.Position=position;f.Correction=Vector3.zero;}
        }
        static void Interpolate(Flight f)
        {
            float lag=Time.unscaledTime-f.LastPacket;
            if(lag>3f)
            {
                f.Active=false;f.Change(Event.Lost);f.Model?.Dispose();f.Model=null;
                return;
            }
            if(lag>.16f)return;
            // Predict the operator's rotation only. Server snapshots own the
            // swept path, velocity, motor load, stock, battery and impacts.
            if(VcsLink.Local==f.Owner&&VcsScout.Open&&Time.unscaledTime-f.LastInput<.15f)
            {
                float remaining=Mathf.Min(.08f,Time.deltaTime);
                while(remaining>0)
                {
                    float dt=Mathf.Min(remaining,Step);
                    Attitude(f,f.Input.Aim,dt);remaining-=dt;
                }
            }
            else
            {
                f.AngularVelocity=Vector3.zero;
                f.Rotation=Quaternion.Slerp(f.Rotation,f.Received,1-Mathf.Exp(-38*Time.deltaTime));
            }
            var correction=f.Correction*(1-Mathf.Exp(-Time.deltaTime*14));
            f.Position+=f.Velocity*Time.deltaTime+correction;f.Correction-=correction;
        }
    }
}
