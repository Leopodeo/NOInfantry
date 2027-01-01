using UnityEngine;

namespace NOInfantry.Squads
{
    // Equipment IDs are part of the network protocol. Number keys are local,
    // contiguous positions in the issued loadout. Keep the primary/crew weapon
    // first, then its secondary, optics, tools, grenades and the team receiver.
    internal readonly struct KitNumbers
    {
        internal const byte Missing=255;
        static readonly byte[] order={0,2,1,3,4,5,6,7,VcsKit.Count};
        static readonly string[] labels={"","1","2","3","4","5","6","7","8","9"};
        readonly int bits;
        internal readonly int Count;
        internal KitNumbers(int issued)
        {
            bits=issued;
            int n=0;
            foreach(byte slot in order)if((bits&(1<<slot))!=0)n++;
            Count=n;
        }
        internal int Number(int slot)
        {
            if((uint)slot>VcsKit.Count||(bits&(1<<slot))==0)return 0;
            int n=0;
            foreach(byte candidate in order)
            {
                if((bits&(1<<candidate))==0)continue;
                n++;
                if(candidate==slot)return n;
            }
            return 0;
        }
        internal byte SlotAt(int number)
        {
            if(number<=0||number>Count)return Missing;
            foreach(byte slot in order)if((bits&(1<<slot))!=0&&--number==0)return slot;
            return Missing;
        }
        internal string Label(int slot)=>labels[Number(slot)];
        internal static bool Matches(KeyCode key,int number)=>number>0&&number<=9&&
            (key==KeyCode.Alpha0+number||key==KeyCode.Keypad0+number);
        internal static bool Pressed(int number)=>number>0&&number<=9&&
            (Input.GetKeyDown(KeyCode.Alpha0+number)||Input.GetKeyDown(KeyCode.Keypad0+number));
        internal byte Selection()
        {
            for(int number=1;number<=Count;number++)if(Pressed(number))return SlotAt(number);
            return Missing;
        }
    }

    internal static partial class VcsKit
    {
        static int lookupFrame=-1;
        static Member lookupMember;
        static KitNumbers lookup;
        // The menu, hints and receiver all use the same assignment for a
        // frame. Keep empty pouches numbered so resupply never moves another key.
        internal static KitNumbers Numbers(Member m)
        {
            if(m==null||!m.Owner)return default;
            if(lookupFrame==Time.frameCount&&ReferenceEquals(m,lookupMember))return lookup;
            int issued=0;
            for(byte slot=0;slot<Count;slot++)if(Available(m,slot))issued|=1<<slot;
            // This virtual entry opens the existing receiver. Never send its
            // number as an equipment slot in a multiplayer input packet.
            if(!FieldOperators.Detached(m)&&VcsScout.Enabled(m.Owner))issued|=1<<Count;
            lookupFrame=Time.frameCount;lookupMember=m;
            return lookup=new KitNumbers(issued);
        }
        static KitNumbers CurrentNumbers
        {
            get
            {
                var s=VcsLink.Local;int i=VcsLink.Index;
                return s&&s.Members!=null&&(uint)i<s.Members.Length?Numbers(s.Members[i]):default;
            }
        }
        internal static int KeyNumber(Member m,byte slot)=>Numbers(m).Number(slot);
        internal static string KeyLabel(Member m,byte slot)=>Numbers(m).Label(slot);
        internal static string DroneKey=>CurrentNumbers.Label(Count);
        internal static bool DronePressed=>KitNumbers.Pressed(CurrentNumbers.Number(Count));
        internal static bool DroneBinding(KeyCode key)=>KitNumbers.Matches(key,CurrentNumbers.Number(Count));
        internal static string KeyRange
        {
            get
            {
                int count=CurrentNumbers.Count;
                return count==0?"Digits":count==1?"1":"1 to "+count;
            }
        }
    }
}
