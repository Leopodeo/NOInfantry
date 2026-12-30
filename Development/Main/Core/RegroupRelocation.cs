using System;
using System.Collections.Generic;
using System.IO;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Reliable, bounded authoritative recovery event. Coordinates are global so
    // peers may have different floating origins. No new AI units or survivors.
    internal static class RegroupRelocation
    {
        internal static byte[] Encode(Squad s,List<int> members)
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
            {
                w.Write(s.Vehicle.persistentID.Id);w.Write((byte)members.Count);
                foreach(int i in members){w.Write((byte)i);var p=s.Members[i].Part.transform.position.ToGlobalPosition();w.Write(p.x);w.Write(p.y);w.Write(p.z);}
                return stream.ToArray();
            }
        }
        internal static void Decode(byte[] data,out uint id,out int[] members,out GlobalPosition[] positions)
        {
            if(data==null||data.Length<5)throw new InvalidDataException("Truncated regroup recovery.");
            using(var stream=new MemoryStream(data))using(var r=new BinaryReader(stream))
            {
                id=r.ReadUInt32();int count=r.ReadByte();
                if(count<1||count>Catalog.MaxMembers||data.Length!=5+13*count)throw new InvalidDataException("Invalid regroup recovery count.");
                members=new int[count];positions=new GlobalPosition[count];var seen=new HashSet<int>();
                for(int j=0;j<count;j++)
                {
                    int i=r.ReadByte();float x=r.ReadSingle(),y=r.ReadSingle(),z=r.ReadSingle();
                    if(i>7||!seen.Add(i)||!Finite(x)||!Finite(y)||!Finite(z))throw new InvalidDataException("Invalid regroup recovery member.");
                    members[j]=i;positions[j]=new GlobalPosition(x,y,z);
                }
            }
        }
        static bool Finite(float v){return !float.IsNaN(v)&&!float.IsInfinity(v)&&Mathf.Abs(v)<=10000000;}
        internal static void Receive(byte[] data)
        {
            uint id;int[] members;GlobalPosition[] positions;Decode(data,out id,out members,out positions);
            Unit u;if(!new PersistentID{Id=id}.TryGetUnit(out u)||u==null)return;
            var s=u.GetComponent<Squad>();if(s==null||s.Server||!s.Initialized||s.Mode!=SquadMode.Ground)return;
            for(int j=0;j<members.Length;j++){int i=members[j];if(i>=s.Members.Length||s.Members[i].Model.Dead||s.Members[i].Part.hitPoints<=0)continue;var p=positions[j].ToLocalPosition();MemberNavigation.Reseed(s,i,p);s.Members[i].Part.transform.position=p;}
        }
    }
}
