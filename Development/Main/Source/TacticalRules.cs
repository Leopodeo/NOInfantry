using System;

namespace NOInfantry.Squads
{
    // Clockwise from twelve o'clock. Keep wire IDs independent of captions.
    internal enum TacticalTask:byte
    {
        Suppress=0,Assault,Defend,Spread,Cover,Evacuate,Strike,Laser,
        Designate,StopLaser,Aid,StopAid,Drag,Drop,CancelEvac,
        // UI only. Both use their own authenticated receipt handlers.
        HoldFire,Transport,
        // A cancellation names the prior request. It cannot be read as a fire order.
        CancelStrike=31,
        // A purchase names one server-issued offer, never a caller-supplied price.
        BuyEvac=32, Ping=33, RequestStrike=34
    }

    internal static class TacticalRules
    {
        internal const int OrderSize=39,MaxStrikeTracks=12;
        // A flight carries stable unit, network, pilot, station and weapon IDs.
        // Count bytes are last, after any optical marks and flight records.
        internal const int FlightRecord=20,MaxFlights=6;
        static bool ValidSize(byte[] b)
        {
            if(b[18]!=(byte)TacticalTask.RequestStrike)
                return b.Length==OrderSize||b[18]==(byte)TacticalTask.Strike&&
                    b.Length<=OrderSize+8*MaxStrikeTracks&&(b.Length-OrderSize)%8==0;
            if(b.Length<OrderSize+2)return false;
            int tracks=b[b.Length-2],flights=b[b.Length-1];
            if(tracks>MaxStrikeTracks||flights>MaxFlights||
               b.Length!=OrderSize+2+8*tracks+FlightRecord*flights)return false;
            uint contact=BitConverter.ToUInt32(b,19);
            if((contact==0)!=(BitConverter.ToUInt32(b,23)==0)||tracks>0&&contact!=0)return false;
            for(int i=0,offset=OrderSize+8*tracks;i<flights;i++,offset+=FlightRecord)
            {
                uint id=BitConverter.ToUInt32(b,offset);
                int station=BitConverter.ToInt32(b,offset+12);
                if(id==0||BitConverter.ToUInt32(b,offset+4)==0||station< -1||
                    (station==-1)!=(BitConverter.ToUInt32(b,offset+16)==0))return false;
                for(int j=0;j<i;j++)
                    if(BitConverter.ToUInt32(b,offset-(i-j)*FlightRecord)==id)return false;
            }
            return true;
        }
        internal const float OpenAfter=.20f;
        internal const float SuppressSeconds=16f, SectorRadius=32f;
        internal static bool InSector(float x,float y,float z)=>
            Math.Abs(y)<=25f&&x*x+z*z<=SectorRadius*SectorRadius;
        internal const float BleedSeconds=105f;
        internal const float MaxEvacPause=530f;
        internal const float ReviveSeconds=3.3f;
        internal const float DownHealth=8f;
        internal const float AidRange=2.8f;
        internal const float LaserRange=5000f;
        internal const int WheelSize=8;

        // Screen space, positive Y down. A neutral release always cancels.
        internal static int Sector(float x,float y)
        {
            if(!(x*x+y*y>=.21f*.21f))return -1;
            return ((int)Math.Floor(Math.Atan2(x,-y)*WheelSize/(2*Math.PI)+.5)+WheelSize)%WheelSize;
        }
        internal static bool Finite(float x)=>Math.Abs(x)<10000000f;
        internal static bool ValidOrder(byte[] b)
        {
            return b!=null&&b.Length>=OrderSize&&ValidSize(b)&&b[4]==100&&
                (b[18]<=(byte)TacticalTask.CancelEvac||b[18]==(byte)TacticalTask.RequestStrike||b[18]==(byte)TacticalTask.Ping&&
                    (BitConverter.ToUInt32(b,19)==0)==(BitConverter.ToUInt32(b,23)==0)||
                    (b[18]==(byte)TacticalTask.CancelStrike||b[18]==(byte)TacticalTask.BuyEvac)&&
                    BitConverter.ToUInt32(b,19)!=0&&BitConverter.ToUInt32(b,23)==0)&&
                (b[18]!=(byte)TacticalTask.BuyEvac||
                    BitConverter.ToUInt64(b,27)==0&&BitConverter.ToUInt32(b,35)==0)&&
                BitConverter.ToUInt32(b,0)!=0&&BitConverter.ToUInt32(b,5)!=0&&
                Finite(BitConverter.ToSingle(b,27))&&Finite(BitConverter.ToSingle(b,31))&&
                Finite(BitConverter.ToSingle(b,35));
        }
        internal static bool Recoverable(float hp,float loss,float heat,bool previouslyDown,bool canRescue)=>
            !previouslyDown&&canRescue&&hp>DownHealth&&loss>=hp&&loss-hp<92f&&heat<16f;
        internal static bool MayTreat(float separationSquared,bool lineOfSight,bool moving,bool firing)=>
            separationSquared<=AidRange*AidRange&&lineOfSight&&!moving&&!firing;
        // Preserve the remaining time on an accepted inbound flight. The
        // budget belongs to the injury, not the current aircraft, so repeated
        // recall and reorder cycles cannot stop the clock indefinitely.
        internal static float EvacGrace(bool inbound,float elapsed,float spent)=>
            inbound&&elapsed>0&&spent>=0?Math.Min(elapsed,Math.Max(0,MaxEvacPause-spent)):0;
        internal static bool Expired(float now,float lastPulse)=>now-lastPulse>1.10f;
        internal static int Bearing(float degrees)=>
            ((int)Math.Round(degrees)+360)%360;
    }
}
