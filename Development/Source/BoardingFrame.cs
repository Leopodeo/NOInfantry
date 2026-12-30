using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class Embark
    {
        // Boarding positions are encoded in squad space. That root may lag
        // or have a completely different yaw on a replica of a driven truck.
        // Supply the missing frame relative to the particular vehicle, before
        // the reliable state. Old peers can ignore this optional companion.
        internal const byte FrameKind=58;
        struct Reference
        {
            internal uint Carrier;
            internal Vector3 Center;
            internal Quaternion Rotation;
        }
        static readonly Dictionary<uint,Reference> waiting=new Dictionary<uint,Reference>();
        Reference reference;
        Unit basis;
        internal static void ClearFrames()=>waiting.Clear();
        internal static bool Snapshot(Squad s,out InfantryPacket result)
        {
            result=default;
            if(!new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit)||!unit||unit.disabled)return false;
            var center=unit.transform.InverseTransformPoint(s.transform.position);
            var rot=Quaternion.Inverse(unit.transform.rotation)*s.transform.rotation;
            using(var stream=new MemoryStream(36))
            using(var w=new BinaryWriter(stream))
            {
                w.Write(s.Vehicle.persistentID.Id);w.Write(s.CarrierId);
                w.Write(center.x);w.Write(center.y);w.Write(center.z);
                w.Write(rot.x);w.Write(rot.y);w.Write(rot.z);w.Write(rot.w);
                result=new InfantryPacket{Kind=FrameKind,Data=stream.GetBuffer()};
            }
            return true;
        }
        internal static void ReadFrame(byte[] data)
        {
            if(data==null||data.Length!=36)return;
            uint id=BitConverter.ToUInt32(data,0),carrier=BitConverter.ToUInt32(data,4);
            var center=new Vector3(BitConverter.ToSingle(data,8),BitConverter.ToSingle(data,12),BitConverter.ToSingle(data,16));
            var rotation=new Quaternion(BitConverter.ToSingle(data,20),BitConverter.ToSingle(data,24),
                BitConverter.ToSingle(data,28),BitConverter.ToSingle(data,32));
            if(id==0||carrier==0||!(center.sqrMagnitude<1000f*1000f)||
                !(Mathf.Abs(Quaternion.Dot(rotation,rotation)-1f)<.01f)||waiting.Count>1024)return;
            waiting[id]=new Reference{Carrier=carrier,Center=center,Rotation=rotation.normalized};
        }
        internal static void Match(SquadState snapshot)
        {
            if(!waiting.TryGetValue(snapshot.Id,out var incoming))return;
            waiting.Remove(snapshot.Id);
            if(snapshot.Boarding!=null&&incoming.Carrier==snapshot.Carrier)snapshot.Boarding.reference=incoming;
        }
        bool Frame(out Vector3 origin,out Quaternion rotation)
        {
            origin=default;rotation=Quaternion.identity;
            if(reference.Carrier==0)return false;
            if(!basis&&!new PersistentID{Id=reference.Carrier}.TryGetUnit(out basis))return false;
            if(!basis||basis.disabled||basis.persistentID.Id!=reference.Carrier)return false;
            origin=basis.transform.TransformPoint(reference.Center);
            rotation=basis.transform.rotation*reference.Rotation;
            return true;
        }
    }
}
