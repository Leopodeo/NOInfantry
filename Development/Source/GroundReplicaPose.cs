using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Native vehicle pose interpolation is not an authoritative replica of the
    // custom, kinematic walking avatar. Send a separate, bounded game-presentation
    // frame: world-origin-stable root and individual feet, no orders or simulation.
    // Old peers ignore this optional packet; existing squad state encoding is unchanged.
    internal static class GroundReplicaPose
    {
        internal const byte Kind=48;
        private const int Batch=24,MaxCached=1024;
        private const float Interval=.25f,Heartbeat=2.5f,Blend=.25f;
        private static float next;
        internal static bool Due => Time.unscaledTime>=next;
        private sealed class Frame
        {
            internal uint Id;
            internal NetworkIdentity Identity;
            internal GlobalPosition Root;
            internal Quaternion Rotation;
            internal GlobalPosition[] Feet;
            internal float At;
        }
        private sealed class Display
        {
            internal Frame From,To;
            internal int LastAnimationFrame=-1;
            internal bool PendingCorners;
            internal Vector3[] Bends;
            internal GlobalPosition Position(int i,float t)
            {
                var point=Mix(From.Feet[i],To.Feet[i],t);
                if(Bends!=null&&t>0f&&t<1f)point+=Bends[i]*ReplicaStreetCorner.Weight(t);
                return point;
            }
            internal float Fraction => Mathf.Clamp01((Time.unscaledTime-To.At)/Blend);
        }
        private static readonly Dictionary<uint,Frame> sent=new Dictionary<uint,Frame>();
        private static readonly Dictionary<uint,Display> received=new Dictionary<uint,Display>();
        internal static void ResetServer(){sent.Clear();changes.Clear();visible.Clear();next=0f;}
        internal static void ResetClient(){received.Clear();}
        internal static void Forget(Squad s){if(s!=null&&s.Vehicle!=null)received.Remove(s.Vehicle.persistentID.Id);}
        private static bool Valid(Squad s)=>s!=null&&s.Initialized&&s.Server&&s.Mode==SquadMode.Ground&&s.Vehicle!=null&&!s.Vehicle.disabled&&s.Members!=null&&s.Members.Length>0&&s.Members.Length<=Catalog.MaxMembers;
        private static Frame Capture(Squad s)
        {
            var f=new Frame{Id=s.Vehicle.persistentID.Id,Identity=s.Vehicle.Identity,Root=s.HasGroundPose?s.GroundRoot:s.transform.position.ToGlobalPosition(),Rotation=s.HasGroundPose?s.GroundRootRotation:s.transform.rotation,Feet=new GlobalPosition[s.Members.Length],At=Time.unscaledTime};
            // Capture the displayed avatar feet, including those owned by a
            // distinct native shelter presentation. No receiver-side path guesses.
            for(int i=0;i<f.Feet.Length;i++)
            {
                var m=s.Members[i];
                f.Feet[i]=m!=null&&m.Part!=null?m.Part.transform.position.ToGlobalPosition():f.Root;
            }
            return f;
        }
        private static readonly HashSet<uint> live=new HashSet<uint>();
        private static readonly List<uint> expired=new List<uint>();
        private static readonly List<Frame> changes=new List<Frame>(), visible=new List<Frame>();
        private static bool Refresh(Squad squad,Frame previous)
        {
            // Compare in world-stable coordinates before allocating. A stationary
            // rifle section sends the same heartbeat with no intervening frame arrays.
            float now=Time.unscaledTime;
            var root=squad.HasGroundPose?squad.GroundRoot:squad.transform.position.ToGlobalPosition();
            var rotation=squad.HasGroundPose?squad.GroundRootRotation:squad.transform.rotation;
            bool changed=now-previous.At>=Heartbeat||(root-previous.Root).sqrMagnitude>.0064f||
                Quaternion.Angle(rotation,previous.Rotation)>2f;
            for(int i=0;i<previous.Feet.Length;i++)
            {
                var member=squad.Members[i];
                var position=member!=null&&member.Part!=null?member.Part.transform.position.ToGlobalPosition():root;
                // Keep subthreshold motion relative to the last actual transmission.
                if(!changed && (position-previous.Feet[i]).sqrMagnitude>.0064f)
                {
                    changed=true;
                    for(int j=0;j<i;j++)
                    {
                        var prior=squad.Members[j];
                        previous.Feet[j]=prior!=null&&prior.Part!=null?prior.Part.transform.position.ToGlobalPosition():root;
                    }
                }
                if(changed)previous.Feet[i]=position;
            }
            if(changed){previous.At=now;previous.Root=root;previous.Rotation=rotation;}
            return changed;
        }
        internal static void Publish(INetworkPlayer[] peers)
        {
            if(!Due)return;
            next=Time.unscaledTime+Interval;
            live.Clear();changes.Clear();expired.Clear();
            foreach(var s in Squad.Live)
            {
                if(!Valid(s))continue;
                uint id=s.Vehicle.persistentID.Id;
                live.Add(id);
                if(!sent.TryGetValue(id,out var frame)||frame.Feet.Length!=s.Members.Length||frame.Identity!=s.Vehicle.Identity)
                    sent[id]=frame=Capture(s);
                else if(!Refresh(s,frame))continue;
                changes.Add(frame);
            }
            foreach(var pair in sent)if(!live.Contains(pair.Key))expired.Add(pair.Key);
            foreach(uint id in expired)sent.Remove(id);
            if(changes.Count==0)return;
            // Do not introduce data for an avatar the native network has not made visible to this peer.
            foreach(var peer in peers)
            {
                visible.Clear();
                foreach(var frame in changes)if(Observed(frame,peer))visible.Add(frame);
                if(visible.Count>0)foreach(var bytes in Pack(visible))SquadNet.SendAuthenticated(peer,Kind,bytes);
            }
            visible.Clear();changes.Clear();
        }
        internal static void Share(INetworkPlayer peer)
        {
            foreach(var bytes in Pack(Squad.Live.Where(Valid).Select(Capture).Where(f=>Observed(f,peer)).ToList()))
                SquadNet.SendAuthenticated(peer,Kind,bytes);
        }
        private static bool Observed(Frame f,INetworkPlayer peer)=>f.Identity!=null&&peer!=null&&f.Identity.observers.Contains(peer);
        private static IEnumerable<byte[]> Pack(List<Frame> frames)
        {
            for(int offset=0;offset<frames.Count;offset+=Batch)
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
            {
                int count=Math.Min(Batch,frames.Count-offset);w.Write((byte)count);
                for(int j=0;j<count;j++)
                {
                    var f=frames[offset+j];w.Write(f.Id);Write(w,f.Root);
                    w.Write(f.Rotation.x);w.Write(f.Rotation.y);w.Write(f.Rotation.z);w.Write(f.Rotation.w);
                    w.Write((byte)f.Feet.Length);foreach(var foot in f.Feet)Write(w,foot);
                }
                yield return stream.ToArray();
            }
        }
        private static void Write(BinaryWriter w,GlobalPosition p){w.Write(p.x);w.Write(p.y);w.Write(p.z);}
        private static bool Finite(float x)=>!float.IsNaN(x)&&!float.IsInfinity(x);
        private static GlobalPosition Read(BinaryReader r)
        {
            float x=r.ReadSingle(),y=r.ReadSingle(),z=r.ReadSingle();
            if(!Finite(x)||!Finite(y)||!Finite(z)||Mathf.Abs(x)>10000000f||Mathf.Abs(y)>10000000f||Mathf.Abs(z)>10000000f)throw new InvalidDataException("Invalid ground avatar position");
            return new GlobalPosition(x,y,z);
        }
        internal static void Receive(byte[] data)
        {
            // Parse the whole packet before applying anything; reject incomplete or
            // nonfinite presentation frames without disturbing previous valid ones.
            if(data==null||data.Length<1||data.Length>24000)return;
            List<Frame> frames=new List<Frame>();
            try
            {
                using(var stream=new MemoryStream(data))using(var r=new BinaryReader(stream))
                {
                    int count=r.ReadByte();if(count>Batch)return;
                    for(int i=0;i<count;i++)
                    {
                        uint id=r.ReadUInt32();var root=Read(r);float x=r.ReadSingle(),y=r.ReadSingle(),z=r.ReadSingle(),w=r.ReadSingle();
                        float norm=x*x+y*y+z*z+w*w;
                        if(id==0||!Finite(norm)||norm<.9f||norm>1.1f)return;
                        int n=r.ReadByte();if(n<1||n>Catalog.MaxMembers)return;
                        var feet=new GlobalPosition[n];for(int j=0;j<n;j++)feet[j]=Read(r);
                        frames.Add(new Frame{Id=id,Root=root,Rotation=new Quaternion(x,y,z,w).normalized,Feet=feet,At=Time.unscaledTime});
                    }
                    if(stream.Position!=stream.Length)return;
                }
            }
            catch(InvalidDataException){return;}
            catch(IOException){return;}
            foreach(var f in frames)
            {
                if(received.TryGetValue(f.Id,out var d))
                {
                    if(d.To.Feet.Length!=f.Feet.Length){received[f.Id]=new Display{From=f,To=f};continue;}
                    float a=d.Fraction;var prior=d.To;
                    // Interpolate from what was actually displayed, not from the
                    // native proxy's conflicting transform, and snap large resets.
                    if((prior.Root-f.Root).sqrMagnitude>35f*35f){d.From=f;d.To=f;d.Bends=null;d.PendingCorners=false;continue;}
                    var from=new Frame{Id=f.Id,Root=Mix(d.From.Root,prior.Root,a),Rotation=Quaternion.Slerp(d.From.Rotation,prior.Rotation,a),Feet=new GlobalPosition[f.Feet.Length]};
                    // A packet may arrive mid-turn. Start at the foot that
                    // was actually displayed, including its corner offset.
                    for(int i=0;i<from.Feet.Length;i++)from.Feet[i]=d.Position(i,a);
                    if(d.Bends!=null)Array.Clear(d.Bends,0,d.Bends.Length);
                    d.From=from;d.To=f;d.PendingCorners=true;
                }
                else
                {
                    if(received.Count>=MaxCached)
                    {
                        float stamp=float.PositiveInfinity;uint oldest=0;
                        foreach(var p in received)if(p.Value.To.At<stamp){stamp=p.Value.To.At;oldest=p.Key;}
                        received.Remove(oldest);
                    }
                    received[f.Id]=new Display{From=f,To=f};
                }
            }
        }
        private static GlobalPosition Mix(GlobalPosition a,GlobalPosition b,float t)=>a+(b-a)*t;
        internal static bool Apply(Squad s)
        {
            if(s==null||s.Server||s.Mode!=SquadMode.Ground||s.Vehicle==null||s.Vehicle.disabled||s.Members==null||!received.TryGetValue(s.Vehicle.persistentID.Id,out var d)||d.To.Feet.Length!=s.Members.Length)return false;
            float a=d.Fraction;var root=Mix(d.From.Root,d.To.Root,a).ToLocalPosition();var rot=Quaternion.Slerp(d.From.Rotation,d.To.Rotation,a);
            var rb=s.Vehicle.rb;
            if(rb!=null){if(!rb.isKinematic){rb.velocity=Vector3.zero;rb.angularVelocity=Vector3.zero;rb.isKinematic=true;}rb.useGravity=false;rb.interpolation=RigidbodyInterpolation.None;rb.position=root;rb.rotation=rot;}
            s.transform.SetPositionAndRotation(root,rot);
            // Apply runs from more than one update. Resolve geometry once
            // when the receiving squad is known, never inside the packet parser.
            if(d.PendingCorners)
            {
                d.PendingCorners=false;
                if(a<1f&&s.Passage==null&&s.ShelterSlots==null&&!s.BikeRiding)
                {
                    for(int i=0;i<s.Members.Length;++i)
                    {
                        var member=s.Members[i];
                        if(member==null||!member.Part||member.Part.hitPoints<=0||FieldOperators.Detached(member))continue;
                        var offset=ReplicaStreetCorner.Find(d.From.Feet[i].ToLocalPosition(),
                            d.To.Feet[i].ToLocalPosition(),s,i,d.From.Feet,d.To.Feet,d.Bends);
                        if(offset.sqrMagnitude==0f)continue;
                        if(d.Bends==null)d.Bends=new Vector3[s.Members.Length];
                        d.Bends[i]=offset;
                    }
                }
            }
            bool advanceAnimation=d.LastAnimationFrame!=Time.frameCount;d.LastAnimationFrame=Time.frameCount;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];if(m==null||m.Part==null||m.Model==null||m.Model.Dead||m.Part.hitPoints<=0||FieldOperators.Detached(m))continue;
                var foot=d.Position(i,a);var local=foot.ToLocalPosition();
                m.Part.transform.position=local;
                if(s.MemberMotion!=null&&i<s.MemberMotion.Length&&s.MemberMotion[i]!=null)
                {
                    var state=s.MemberMotion[i];var delta=d.To.Feet[i]-d.From.Feet[i];delta.y=0;
                    state.GlobalWorld=foot;state.PreviousGlobalWorld=foot;state.World=local;
                    if(d.Bends!=null)delta+=d.Bends[i]*(4f-8f*a);
                    state.Speed=a<1f?Mathf.Clamp(delta.magnitude/Blend,0f,8f):0f;
                    if(advanceAnimation){state.PreviousPhase=state.Phase;state.Phase+=state.Speed*3.8f*Time.deltaTime;}
                }
            }
            return true;
        }
    }
}
