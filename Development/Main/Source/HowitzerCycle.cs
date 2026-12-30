using System;
using System.IO;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsIndirect
    {
        // A 155 operator has the same one-round permission as the mortar.
        // Loading is advanced by the current gunner's sequenced controls.
        // This state never adds ammunition, sets a target or starts the gun.
        internal sealed class HowitzerCycle
        {
            static ushort next;
            static ushort Next()
            {
                if(++next==0)next=1;
                return next;
            }
            internal ushort Serial=Next();
            internal byte Stage,Progress;
            internal bool Spent;
            float position,unlock;
            internal byte Phase=>(byte)Mathf.Clamp(1+Mathf.RoundToInt((Stage+Progress/255f)*253f/6),1,254);

            internal void Begin()
            {
                Stage=Progress=0;
                position=unlock=0;
                Serial=Next();
            }
            internal bool Work(VcsInput input)
            {
                if(Stage==6)return true;
                if(input.Slot!=2||input.Handle!=Stage+1||input.Breech!=Serial||input.Fire||
                    input.Aim||input.X!=0||input.Y!=0||Time.time<unlock)return false;
                float seconds=Stage==1?.39f:Stage==2?.35f:Stage==3?.30f:.24f;
                position=Mathf.MoveTowards(position,input.Stroke/255f,Mathf.Min(.06f,Time.deltaTime)/seconds);
                Progress=(byte)Mathf.Min(254,Mathf.RoundToInt(255*position));
                if(position<.999f||input.Stroke!=255)return false;
                Stage++;
                // The small spent seal is ejected by the opener. It is never
                // a seventh drag and cannot stall a crew in an empty chamber.
                unlock=Time.time+(Stage==1&&Spent?.35f:.06f);
                Spent=false;
                Serial=Next();position=0;Progress=0;
                return Stage==6;
            }
            internal void Fired(){Begin();Spent=true;}

            internal void Write(BinaryWriter writer)
            {
                writer.Write(Serial);writer.Write(Stage);writer.Write(Progress);writer.Write(Spent);
            }
            internal void Read(byte[] data)
            {
                Serial=BitConverter.ToUInt16(data,70);
                Stage=data[72];Progress=data[73];Spent=data[74]!=0;
            }
        }

        internal static HowitzerCycle FieldCycle(Member m)
        {
            if(m==null)return null;
            if(seats.TryGetValue(m,out var b))return b.Mechanism;
            return replicas.TryGetValue(m,out var r)&&Time.unscaledTime-r.Received<2f?r.Mechanism:null;
        }
        internal static void SyncHowitzer(Member m,byte[] buf)
        {
            if(m==null||!m.Owner||m.Owner.Server||!replicas.TryGetValue(m,out var r))return;
            if(r.Mechanism==null)r.Mechanism=new HowitzerCycle();
            r.Mechanism.Read(buf);replicas[m]=r;
        }
    }
}
