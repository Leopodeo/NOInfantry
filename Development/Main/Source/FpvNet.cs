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
        internal const int FlyingReportSize=114;
        // The latest four slices fit in 134 bytes. This also covers two drops
        // immediately followed by two packets arriving in reverse order.
        const int SliceSize=28,Redundancy=4;
        const float SendStep=1f/30,MaxSlice=.20f,MaxQueue=.24f,MaxRate=460f;
        internal enum Command:byte { Launch,Fly,Cut,Select }
        static uint counter;
        static float nextRefresh;
        static uint NextSequence()
        {
            if(++counter==0)++counter;
            return counter;
        }
        internal struct RateSlice
        {
            internal uint Sequence;
            internal float End,Duration;
            internal Controls Input;
        }
        // The sender stores short input history for packet loss and replay.
        // The authority uses the same ring as a bounded playout buffer. Neither
        // buffer stores client-supplied positions, attitudes or velocities.
        internal sealed class PilotLink
        {
            const int Capacity=32;
            readonly RateSlice[] samples=new RateSlice[Capacity];
            internal int Count;
            int head,localFrame=-1;
            float clock,weight,thrust,queued,lastThrottle;
            Vector3 degrees;
            internal float Timeline,Played;
            internal Quaternion Correction=Quaternion.identity;
            internal RateSlice this[int i]=>samples[(head+i)%Capacity];
            internal void Reset()
            {
                Count=head=0;localFrame=-1;
                Timeline=Played=clock=weight=thrust=queued=lastThrottle=0;
                degrees=Vector3.zero;Correction=Quaternion.identity;
            }
            void Pop(){head=(head+1)%Capacity;Count--;}
            void Push(RateSlice sample)
            {
                if(Count==Capacity)Pop();
                samples[(head+Count++)%Capacity]=sample;
            }
            internal void Local(Controls input,float dt,int frame)
            {
                // A 240 Hz render frame may be shorter than a 90 Hz physics
                // tick. Feed it directly to the next tick without waiting for
                // a radio period, retaining its exact angular contribution.
                if(localFrame==frame)
                {
                    if(Count>0)samples[(head+Count-1)%Capacity].Input=input;
                    return;
                }
                localFrame=frame;
                if(dt<=0)return;
                dt=Mathf.Min(dt,MaxSlice);
                Enqueue(new RateSlice{End=Timeline+dt,Duration=dt,Input=input});
            }
            void Flush()
            {
                if(weight<=0)return;
                Timeline+=weight;
                Push(new RateSlice{Sequence=NextSequence(),End=Timeline,Duration=weight,
                    Input=new Controls{Rates=Limited(degrees/weight),Throttle=Mathf.Clamp(thrust/weight,-1,1)}});
                degrees=Vector3.zero;weight=thrust=0;
            }
            internal bool Collect(Controls input,float dt,float elapsed)
            {
                if(dt<=0)return false;
                // Preserve short mouse flicks, including those entirely
                // between two sends. Do not mix the last powered interval
                // with a throttle release and leave a residual thrust demand.
                bool edge=Mathf.Abs(input.Throttle-lastThrottle)>.45f||
                    Mathf.Abs(input.Throttle)<.005f&&Mathf.Abs(lastThrottle)>=.005f;
                dt=Mathf.Min(dt,MaxSlice);
                if(edge||weight+dt>MaxSlice)Flush();
                weight+=dt;degrees+=input.Rates*dt;thrust+=input.Throttle*dt;
                clock+=elapsed;lastThrottle=input.Throttle;
                if(clock<SendStep&&!edge&&weight<MaxSlice)return false;
                clock=clock>=SendStep?clock%SendStep:0;
                Flush();
                return true;
            }
            internal void DropPending()
            {
                degrees=Vector3.zero;weight=thrust=clock=lastThrottle=0;
            }
            internal void Enqueue(RateSlice sample)
            {
                if(sample.End<=Timeline)return;
                Timeline=sample.End;
                while(Count>0&&(Count==Capacity||queued+sample.Duration>MaxQueue))
                {queued-=samples[head].Duration;Played=samples[head].End;Pop();}
                Push(sample);queued+=sample.Duration;
            }
            internal void Expire()
            {
                Count=head=0;queued=0;Played=Timeline;
            }
            internal Controls Play(float dt,float power)
            {
                if(Count==0||dt<=0)return new Controls{Throttle=power};
                var area=Vector3.zero;
                float throttle=0,left=dt;
                while(Count>0&&left>0)
                {
                    ref var front=ref samples[head];
                    float used=Mathf.Min(front.Duration,left);
                    area+=front.Input.Rates*used;
                    throttle+=front.Input.Throttle*used;
                    front.Duration-=used;left-=used;queued-=used;
                    Played=front.End-front.Duration;
                    if(front.Duration<.000001f)Pop();
                }
                if(Count==0)queued=0;
                // Missing stick time is neutral. Holding a rate past its
                // measured interval would turn a one-frame flick into a spin.
                return new Controls{Rates=Limited(area/dt),Throttle=Mathf.Clamp((throttle+power*left)/dt,-1,1)};
            }
            internal void Replay(Flight f,float acknowledged)
            {
                // Recreate the current pilot view, not the view from one
                // round trip ago. Skip already consumed fractions of a slice.
                float cutoff=Mathf.Max(acknowledged,Timeline+weight-.42f);
                for(int i=0;i<Count;i++)
                {
                    var sample=this[i];
                    if(sample.End>cutoff)
                        Predict(f,sample.Input,Mathf.Min(sample.Duration,sample.End-cutoff));
                }
                if(weight>0)Predict(f,new Controls{Rates=Limited(degrees/weight),Throttle=thrust/weight},weight);
            }
        }
        static Vector3 Limited(Vector3 v)=>new Vector3(Mathf.Clamp(v.x,-MaxRate,MaxRate),
            Mathf.Clamp(v.y,-MaxRate,MaxRate),Mathf.Clamp(v.z,-MaxRate,MaxRate));
        static bool ValidInput(Controls c)=>Mathf.Abs(c.Rates.x)<=MaxRate&&Mathf.Abs(c.Rates.y)<=MaxRate&&
            Mathf.Abs(c.Rates.z)<=MaxRate&&Mathf.Abs(c.Throttle)<=1;
        static Controls NextInput(Flight f,float dt,bool idle)
        {
            if(f.Owner&&f.Owner.Server)
            {
                if(idle){f.Radio.Expire();return default;}
                return f.Radio.Play(dt,f.Input.Throttle);
            }
            return idle?default:f.Input;
        }
        internal static void Submit(Squad s,Command cmd,Controls input)
        {
            if(!Ready(s)||VcsLink.Local!=s||!VcsScout.Open)return;
            var f=Get(s);
            uint token=VcsLink.Assignment(s);
            if(token==0)return;
            bool edge=cmd!=Command.Fly;
            if(!edge&&(!f.Active||f.Lease!=token||!ValidInput(input)))return;
            if(s.Server)
            {
                Accept(s,token,NextSequence(),f.FlightId,cmd,input);
                return;
            }
            if(edge&&Time.unscaledTime<f.Pending)return;
            var link=f.Radio;
            if(!edge)
            {
                f.Input=input;f.LastInput=Time.unscaledTime;
                if(!link.Collect(input,Time.deltaTime,Time.unscaledDeltaTime))return;
            }
            if(cmd==Command.Cut)input.Aim=Quaternion.identity;
            int n=edge?0:Math.Min(Redundancy,link.Count);
            using var ms=new MemoryStream(edge?41:22+SliceSize*n);using var w=new BinaryWriter(ms);
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            w.Write(token);w.Write(edge?NextSequence():link[link.Count-1].Sequence);w.Write(f.FlightId);w.Write((byte)cmd);
            if(cmd==Command.Select){w.Write(input.Track);w.Write(input.TrackNet);}
            else if(edge){Write(w,input.Aim);w.Write(input.Throttle);}
            else
            {
                w.Write((byte)n);
                for(int i=link.Count-n;i<link.Count;i++)
                {
                    var sample=link[i];
                    w.Write(sample.Sequence);w.Write(sample.End);w.Write(sample.Duration);
                    Write(w,sample.Input.Rates);w.Write(sample.Input.Throttle);
                }
            }
            try
            {
                NetworkManagerNuclearOption.i.Client.Send(new InfantryPacket{Kind=Control,Data=ms.ToArray()},
                    edge?Channel.Reliable:Channel.Unreliable);
                if(edge&&cmd!=Command.Select)f.Pending=Time.unscaledTime+2;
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
            if(b==null||b.Length<22||b[20]>(byte)Command.Select||!MissionManager.IsRunning)return;
            bool fly=b[20]==(byte)Command.Fly,select=b[20]==(byte)Command.Select;
            if(fly?(b[21]<1||b[21]>Redundancy||b.Length!=22+SliceSize*b[21]):b.Length!=(select?29:41))return;
            var s=Resolve(b);
            if(!Ready(s)||!s.Server||!SquadNet.VisibleTo(peer,s.Vehicle)||
                !VcsLink.Controls(SquadNet.ResolvePlayer(peer),s))return;
            if(fly){HandleRates(s,b);return;}
            if(select)
            {
                Accept(s,BitConverter.ToUInt32(b,8),BitConverter.ToUInt32(b,12),BitConverter.ToUInt32(b,16),
                    Command.Select,new Controls{Track=BitConverter.ToUInt32(b,21),TrackNet=BitConverter.ToUInt32(b,25)});
                return;
            }
            var aim=new Quaternion(BitConverter.ToSingle(b,21),BitConverter.ToSingle(b,25),
                BitConverter.ToSingle(b,29),BitConverter.ToSingle(b,33));
            float power=BitConverter.ToSingle(b,37);
            if(!(Mathf.Abs(Quaternion.Dot(aim,aim)-1)<.001f&&Mathf.Abs(power)<=1))return;
            var c=new Controls{Aim=aim.normalized,Throttle=power};
            Accept(s,BitConverter.ToUInt32(b,8),BitConverter.ToUInt32(b,12),BitConverter.ToUInt32(b,16),(Command)b[20],c);
        }
        static RateSlice Slice(byte[] b,int offset)=>new RateSlice{
            Sequence=BitConverter.ToUInt32(b,offset),End=BitConverter.ToSingle(b,offset+4),
            Duration=BitConverter.ToSingle(b,offset+8),
            Input=new Controls{Rates=new Vector3(BitConverter.ToSingle(b,offset+12),
                BitConverter.ToSingle(b,offset+16),BitConverter.ToSingle(b,offset+20)),Throttle=BitConverter.ToSingle(b,offset+24)}};
        static void HandleRates(Squad s,byte[] b)
        {
            var f=Find(s);
            uint token=BitConverter.ToUInt32(b,8),seq=BitConverter.ToUInt32(b,12);
            if(f==null||!f.Active||token==0||token!=VcsLink.Assignment(s)||token!=f.Lease||
               f.FlightId!=BitConverter.ToUInt32(b,16)||seq==0||unchecked((int)(seq-f.Sequence))<=0||
               !PilotValid(s)||!VcsLink.Controller(s))return;
            // Validate the entire packet before applying any recovered sample.
            RateSlice previous=default;
            for(int offset=22;offset<b.Length;offset+=SliceSize)
            {
                var sample=Slice(b,offset);
                if(sample.Sequence==0||!ValidInput(sample.Input)||
                   !(sample.Duration>0&&sample.Duration<=MaxSlice&&sample.End>=sample.Duration&&
                     sample.End<=FpvSquad.Endurance+1)||
                   offset>22&&(unchecked((int)(sample.Sequence-previous.Sequence))<=0||
                      Mathf.Abs(sample.End-sample.Duration-previous.End)>.001f))return;
                previous=sample;
            }
            if(previous.Sequence!=seq||previous.End<=f.Radio.Timeline)return;
            for(int offset=22;offset<b.Length;offset+=SliceSize)
            {
                var sample=Slice(b,offset);
                if(unchecked((int)(sample.Sequence-f.Sequence))<=0)continue;
                f.Radio.Enqueue(sample);f.Sequence=sample.Sequence;f.Input=sample.Input;
            }
            f.LastInput=Time.unscaledTime;
        }
        static void Accept(Squad s,uint token,uint seq,uint id,Command cmd,Controls c)
        {
            if(token==0||seq==0||token!=VcsLink.Assignment(s)||!PilotValid(s)||!VcsLink.Controller(s))return;
            var f=Get(s);
            // A reliable discard can arrive after newer unreliable stick
            // packets. The lease + flight pair, not packet timing, identifies
            // the one airframe the sender is allowed to discard.
            if(cmd==Command.Select)
            {
                if(f.Active&&f.Lease==token&&f.FlightId==id)SelectTrack(f,seq,c);
                return;
            }
            if(cmd==Command.Cut)
            {
                if(f.Active&&f.Lease==token&&f.FlightId==id)End(f,Event.Discarded);
                return;
            }
            if(f.Lease==token&&f.Sequence!=0&&unchecked((int)(seq-f.Sequence))<=0)return;
            // A fresh controller can launch before their first stock snapshot.
            // Never permit a stale command to control a previous operator's flight.
            bool handover=cmd==Command.Launch&&!f.Active&&token!=f.Lease;
            if(f.FlightId!=id&&!handover||f.Active&&f.Lease!=token)return;
            f.Sequence=seq;f.Lease=token;
            if(cmd==Command.Launch)
            {
                if(f.Active)return;
                if(Time.unscaledTime<f.NextAction){Publish(f,true);return;}
                f.NextAction=Time.unscaledTime+.55f;
                f.Change(Launch(f,c.Aim.eulerAngles.y));
                if(f.Active)f.Radio.Reset();
                Publish(f,true);
                return;
            }
            if(!f.Active)return;
            f.Radio.Local(c,Time.deltaTime,Time.frameCount);
            f.Input=c;
            f.LastInput=Time.unscaledTime;
        }
        static void Write(BinaryWriter w,Quaternion q){w.Write(q.x);w.Write(q.y);w.Write(q.z);w.Write(q.w);}
        static void Write(BinaryWriter w,Vector3 v){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
        static Vector3 Read(BinaryReader r)=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static void Publish(Flight f,bool edge)
        {
            f.NextPacket=Time.unscaledTime+(f.Active?.05f:1.6f);
            if(!SquadNet.HasRemotePeers||f.Owner==VcsLink.Local)return;
            // Only the lease holder needs cockpit telemetry. Other players see
            // the native aircraft according to their normal faction visibility.
            var s=f.Owner;
            var operatorPlayer=VcsLink.Controller(s);
            if(!operatorPlayer||operatorPlayer.HQ!=s.Vehicle.NetworkHQ)return;
            var peer=operatorPlayer.Owner;
            if(peer==null||!SquadNet.VisibleTo(peer,s.Vehicle))return;
            uint lease=VcsLink.Assignment(s);
            if(f.Active&&f.Lease!=lease)return;
            using var ms=new MemoryStream(f.Active?FlyingReportSize:22);using var w=new BinaryWriter(ms);
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);w.Write(++f.Frame);
            w.Write(f.FlightId);w.Write((byte)f.Left);w.Write((byte)(f.Lease==lease?f.Status:Event.Idle));
            if(f.Active)
            {
                w.Write(f.Position.x);w.Write(f.Position.y);w.Write(f.Position.z);
                Write(w,f.Velocity);Write(w,f.Rotation);
                w.Write(f.Battery);w.Write(f.Age);w.Write(f.Motor);w.Write(f.AirframeId);
                Write(w,f.AngularVelocity);w.Write(f.Radio.Played);
                w.Write(f.Track);w.Write(f.TrackNet);
                w.Write(f.TrackFix.x);w.Write(f.TrackFix.y);w.Write(f.TrackFix.z);
            }
            w.Write(lease);
            var packet=new InfantryPacket{Kind=Report,Data=ms.ToArray()};
            try
            {
                peer.Send(packet,edge||f.ReportedLease!=lease?Channel.Reliable:Channel.Unreliable);
                f.ReportedLease=lease;
            }
            catch(InvalidOperationException){}
        }
        static void Refresh(INetworkPlayer peer,Player player,Squad s)
        {
            if(peer==null||!Ready(s))return;
            var f=Get(s);
            if(!f.Active&&(f.ReportedLease!=VcsLink.Assignment(s)||Time.unscaledTime>=f.NextPacket))Publish(f,false);
        }
        internal static void Receive(byte[] b)
        {
            if(b==null||b.Length<22||b[17]>(byte)Event.Intercepted||!MissionManager.IsRunning)return;
            bool flying=b[17]==(byte)Event.Flying;
            if(b.Length!=(flying?FlyingReportSize:22))return;
            var s=Resolve(b);if(!s||s.Server||s!=VcsLink.Local||b[16]>Maximum(s))return;
            uint lease=BitConverter.ToUInt32(b,b.Length-4);
            if(lease==0||lease!=VcsLink.Assignment(s))return;
            var f=Get(s);
            uint frame=BitConverter.ToUInt32(b,8);
            if(f.Lease==lease&&f.Frame!=0&&unchecked((int)(frame-f.Frame))<=0)return;
            uint id=BitConverter.ToUInt32(b,12);
            bool start=flying&&(f.Lease!=lease||!f.Active||f.FlightId!=id);
            // Flight and magazine packets have independent sequence spaces. The core
            // publishes stock on both manual launches and resupply, including
            // full refills. Never overwrite it with an older flight sample.
            f.Lease=lease;f.Frame=frame;f.FlightId=id;
            f.LastPacket=Time.unscaledTime;
            if(f.Status!=(Event)b[17]||start||!flying&&f.Pending>0)f.Change((Event)b[17]);
            f.Active=flying;
            if(!flying)
            {
                ClearTrack(f);f.AirframeId=0;f.Radio.Reset();
                return;
            }
            using var ms=new MemoryStream(b);using var r=new BinaryReader(ms);
            ms.Position=18;
            var oldPosition=f.Position;
            var oldRotation=f.Rotation;
            var oldRate=f.AngularVelocity;
            var oldVelocity=f.Velocity;
            f.Position=new GlobalPosition(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            f.Velocity=Read(r);
            f.Received=new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()).normalized;
            f.Rotation=f.Received;
            f.Battery=r.ReadSingle();f.Age=r.ReadSingle();f.Motor=r.ReadSingle();f.AirframeId=r.ReadUInt32();
            f.AngularVelocity=Read(r);
            float played=r.ReadSingle();
            f.Track=r.ReadUInt32();f.TrackNet=r.ReadUInt32();
            f.TrackFix=new GlobalPosition(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            if(start)
            {
                f.CameraFov=f.Wing?70:76;f.Correction=Vector3.zero;
                f.Input=default;f.LastInput=0;f.Radio.Reset();
                f.Radio.Timeline=played;
                return;
            }
            if(VcsScout.Open&&Time.unscaledTime-f.LastInput<.28f)
            {
                f.Radio.Replay(f,played);
                // Smooth small differences between rate-bucket averages and
                // render-rate inputs. Do not jolt the camera every 50 ms.
                f.AngularVelocity=Vector3.Lerp(oldRate,f.AngularVelocity,.32f);
                f.Velocity=Vector3.Lerp(oldVelocity,f.Velocity,.48f);
            }
            // Retain the current lens pose. Integrate the residual in world
            // space, allowing the pilot's next command to remain body-local.
            f.Radio.Correction=(f.Rotation*Quaternion.Inverse(oldRotation)).normalized;
            f.Rotation=oldRotation;
            f.Correction=f.Position-oldPosition;
            if(f.Correction.sqrMagnitude>4096)f.Correction=Vector3.zero;
            else f.Position=oldPosition;
        }
        static void Predict(Flight f,Controls input,float time)
        {
            while(time>0)
            {
                float dt=Mathf.Min(time,Step);
                StepBody(f,input.Rates,input.Throttle,dt);
                f.Position+=f.Velocity*dt;f.Age+=dt;time-=dt;
            }
            f.Battery=Mathf.Clamp01(1-f.Age/FpvSquad.Endurance);
        }
        static void Interpolate(Flight f)
        {
            float lag=Time.unscaledTime-f.LastPacket;
            if(lag>3f)
            {
                f.Active=false;f.Change(Event.Lost);f.AirframeId=0;
                return;
            }
            if(lag>.42f)return;
            // Prediction never performs collision sweeps, spawns or damage.
            bool pilot=VcsScout.Open&&Time.unscaledTime-f.LastInput<.15f;
            if(!pilot)f.Radio.DropPending();
            float dt=Mathf.Min(MaxSlice,Time.deltaTime);
            Predict(f,pilot?f.Input:default,dt);
            var correction=f.Correction*(1-Mathf.Exp(-dt*14));
            f.Position+=correction;f.Correction-=correction;
            var turn=Quaternion.Slerp(Quaternion.identity,f.Radio.Correction,1-Mathf.Exp(-dt*(pilot?9f:18f)));
            f.Rotation=(turn*f.Rotation).normalized;
            f.Radio.Correction=(f.Radio.Correction*Quaternion.Inverse(turn)).normalized;
        }
    }
}
