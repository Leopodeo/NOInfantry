using System;

// Authority and UI use the same transport parameters. All fields are
// transient, so going back to offline flight restores the user's F1 values.
namespace NOInfantry.Squads
{
    internal static class TransportPolicy
    {
        private const byte Revision=1;
        private const int Base=7;
        private const int Offset=Base+2;
        private static readonly float[] Minimum={0.5f,1f,10f,0.1f,3f,7f,0.3f,2f,1.2f,10f,0.35f,0.65f,2f,0.25f,0f,0.25f,0.8f,0.08f,0f,0f};
        private static readonly float[] Maximum={2f,4f,300f,10f,8f,40f,3f,12f,4f,40f,1.3f,3f,9f,2f,0.8f,2f,1.6f,0.25f,0.08f,0.2f};
        internal static readonly int PacketBytes=Offset+Minimum.Length*4;
        private static readonly float[] values=new float[Minimum.Length];
        private static int flags=-1;
        internal static bool Received=>flags>=0;
        internal static void Clear()=>flags=-1;
        internal static float DeploymentTempo=>Received?values[0]:Plugin.DeploymentTempo.Value;
        internal static float DismountSpeed=>Received?values[1]:Plugin.DismountSpeed.Value;
        internal static float PickupRadius=>Received?values[2]:Plugin.PickupRadius.Value;
        internal static float GroundSpeed=>Received?values[3]:Plugin.GroundSpeed.Value;
        internal static float FastRopeMinHeight=>Received?values[4]:Plugin.FastRopeMinHeight.Value;
        internal static float FastRopeMaxHeight=>Received?values[5]:Plugin.FastRopeMaxHeight.Value;
        internal static float FastRopeHoverSpeed=>Received?values[6]:Plugin.FastRopeHoverSpeed.Value;
        internal static float FastRopeMaxTilt=>Received?values[7]:Plugin.FastRopeMaxTilt.Value;
        internal static float FastRopeDescentSpeed=>Received?values[8]:Plugin.FastRopeDescentSpeed.Value;
        internal static float PhysicalRopeLength=>Received?values[9]:Plugin.PhysicalRopeLength.Value;
        internal static float FastRopeDoorOffset=>Received?values[10]:Plugin.FastRopeDoorOffset.Value;
        internal static float RopeReleaseInterval=>Received?values[11]:Plugin.RopeReleaseInterval.Value;
        internal static float ChuteSpeed=>Received?values[12]:Plugin.ChuteSpeed.Value;
        internal static float DismountInterval=>Received?values[13]:Plugin.DismountInterval.Value;
        internal static float GroundExitSpread=>Received?values[14]:Plugin.GroundExitSpread.Value;
        internal static float AirdropPairInterval=>Received?values[15]:Plugin.AirdropPairInterval.Value;
        internal static float AirdropPairSpacing=>Received?values[16]:Plugin.AirdropPairSpacing.Value;
        internal static float AirdropPartnerDelay=>Received?values[17]:Plugin.AirdropPartnerDelay.Value;
        internal static float AirdropWaveJitter=>Received?values[18]:Plugin.AirdropWaveJitter.Value;
        internal static float AirdropLateralVariation=>Received?values[19]:Plugin.AirdropLateralVariation.Value;
        internal static bool FastRopeEnabled=>Received?(flags&1)!=0:Plugin.FastRopeEnabled.Value;
        internal static bool IndividualAirdrop=>Received?(flags&2)!=0:Plugin.IndividualAirdrop.Value;
        internal static bool AnimatedIbisDismount=>Received?(flags&4)!=0:Plugin.AnimatedIbisDismount.Value;
        internal static bool AnimatedDismount=>Received?(flags&8)!=0:Plugin.AnimatedDismount.Value;
        // Explicit little-endian wire representation. No temporary arrays in
        // the change check, no conversion of gameplay timings to whole units.
        private static void Put(byte[] data,int field,float value)
        {
            int p=Offset+field*4,bits=BitConverter.SingleToInt32Bits(value);
            data[p]=unchecked((byte)bits);data[p+1]=unchecked((byte)(bits>>8));
            data[p+2]=unchecked((byte)(bits>>16));data[p+3]=unchecked((byte)(bits>>24));
        }
        private static float Read(byte[] data,int field)
        {
            int p=Offset+field*4;
            return BitConverter.Int32BitsToSingle(data[p]|data[p+1]<<8|data[p+2]<<16|data[p+3]<<24);
        }
        internal static void Write(byte[] data)
        {
            data[Base]=Revision;
            data[Base+1]=(byte)((Plugin.FastRopeEnabled.Value?1:0)|
                (Plugin.IndividualAirdrop.Value?2:0)|
                (Plugin.AnimatedIbisDismount.Value?4:0)|
                (Plugin.AnimatedDismount.Value?8:0));
            Put(data,0,Plugin.DeploymentTempo.Value);
            Put(data,1,Plugin.DismountSpeed.Value);
            Put(data,2,Plugin.PickupRadius.Value);
            Put(data,3,Plugin.GroundSpeed.Value);
            Put(data,4,Plugin.FastRopeMinHeight.Value);
            Put(data,5,Plugin.FastRopeMaxHeight.Value);
            Put(data,6,Plugin.FastRopeHoverSpeed.Value);
            Put(data,7,Plugin.FastRopeMaxTilt.Value);
            Put(data,8,Plugin.FastRopeDescentSpeed.Value);
            Put(data,9,Plugin.PhysicalRopeLength.Value);
            Put(data,10,Plugin.FastRopeDoorOffset.Value);
            Put(data,11,Plugin.RopeReleaseInterval.Value);
            Put(data,12,Plugin.ChuteSpeed.Value);
            Put(data,13,Plugin.DismountInterval.Value);
            Put(data,14,Plugin.GroundExitSpread.Value);
            Put(data,15,Plugin.AirdropPairInterval.Value);
            Put(data,16,Plugin.AirdropPairSpacing.Value);
            Put(data,17,Plugin.AirdropPartnerDelay.Value);
            Put(data,18,Plugin.AirdropWaveJitter.Value);
            Put(data,19,Plugin.AirdropLateralVariation.Value);
        }
        internal static bool Receive(byte[] data)
        {
            if(data.Length==5||data.Length==Base){Clear();return true;}
            if(data.Length!=PacketBytes||data[Base]!=Revision||data[Base+1]>15)return false;
            // Validate every field before committing any change. An invalid
            // packet leaves both the previous limits and effective values alone.
            for(int i=0;i<Minimum.Length;i++)
            {
                float value=Read(data,i);
                if(!(value>=Minimum[i]&&value<=Maximum[i]))return false;
            }
            for(int i=0;i<values.Length;i++)values[i]=Read(data,i);
            flags=data[Base+1];
            return true;
        }
    }
}
