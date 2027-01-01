using System;

namespace NOInfantry.Squads
{
    internal enum VehicleSeat:byte { Passenger, Commander, Driver, Gunner, Port, Starboard }
    internal enum VehicleSignal:byte { Ready, Waiting, Aligning, Empty, Reload, Limit, Buffer, Opening, Friendly, Driver, Looking, Tracking, Auto, Blocked, Crew, Parked,
        Lost, TooNear, TooFar, Outside, NoSolution, Release, Halt, Sensor, Deploying,
        Below, Above, Cold=28, Silent, RadarJam, RadarOff, RadarLost, AzLimit, ElLimit, Masked } // 27 was the retired speed veto.
    internal enum VehicleResult:byte { Granted, OutOfReach, Occupied, Permission, Invalid, Slow, Missing, Leave, Reserved, Airborne }

    // Clients request controls and bounded chart positions. The host resolves
    // terrain height, weapon eligibility, seat authority, ammunition and hits.
    internal struct VehicleIntent
    {
        internal float Turn,Throttle,Azimuth,Pitch;
        internal byte Weapon;
        internal bool Aim,Fire,Brake,AutoDrive,AutoGun;
        internal bool Moving=>Math.Abs(Throttle)>.07f||Math.Abs(Turn)>.07f||Brake;
        internal byte Flags=>(byte)((Aim?1:0)|(Fire?2:0)|(Brake?4:0)|(AutoDrive?8:0)|(AutoGun?16:0));
        internal bool Read(byte bits)
        {
            if(bits>=32||!(Math.Abs(Turn)<=1&&Math.Abs(Throttle)<=1&&Math.Abs(Azimuth)<=180&&
                Math.Abs(Pitch)<=85))return false;
            Aim=(bits&1)!=0;Fire=(bits&2)!=0;Brake=(bits&4)!=0;
            AutoDrive=(bits&8)!=0;AutoGun=(bits&16)!=0;
            return true;
        }
    }

    internal static class VehicleRules
    {
        internal const float Grace=.32f,Timeout=3.5f;
        internal static bool Newer(uint next,uint held)=>next!=0&&(held==0||unchecked((int)(next-held))>0);
        internal static bool Door(VehicleSeat seat)=>seat==VehicleSeat.Port||seat==VehicleSeat.Starboard;
        internal static int Side(VehicleSeat seat)=>seat==VehicleSeat.Port?-1:seat==VehicleSeat.Starboard?1:0;
        internal static bool CanDrive(VehicleSeat role,bool driverOccupied)=>
            role==VehicleSeat.Driver||role==VehicleSeat.Commander&&!driverOccupied;
        internal static bool CanShoot(VehicleSeat role,bool gunnerOccupied)=>
            Door(role)||role==VehicleSeat.Gunner||role==VehicleSeat.Commander&&!gunnerOccupied;
        internal static bool ValidAim(VehicleSeat role,float yaw,float pitch)=>
            Door(role)?Math.Abs(yaw)<=59f&&pitch>=-12f&&pitch<=62f:
            role==VehicleSeat.Driver?Math.Abs(yaw)<=105f&&pitch>=-32f&&pitch<=58f:
            Math.Abs(yaw)<=180f&&pitch>=-85f&&pitch<=75f;
        internal static bool Live(bool sameTeam,bool owns,bool visible,bool seatValid,bool alive)=>
            sameTeam&&owns&&visible&&seatValid&&alive;

        internal static void Pedals(float speed,float limit,float turn,float demand,bool brake,bool tracks,
            out float throttle,out float steer,out float stop)
        {
            // Brake first when changing direction. The native contact job is still
            // responsible for acceleration, slope, adhesion, impact and suspension.
            float cap=demand<0?Math.Min(8,limit*.42f):limit;
            bool opposing=demand>.07f&&speed<-.8f||demand<-.07f&&speed>.8f;
            float margin=cap-Math.Abs(speed);
            throttle=brake||opposing||margin<=0?0:demand*Math.Min(1,margin*.66f);
            stop=brake||opposing||margin<-.6f?1:Math.Abs(demand)<.07f?(Math.Abs(speed)<.65f?.9f:.15f):0;
            float steerSpeed=tracks?1:Math.Min(1,Math.Abs(speed)*.48f);
            float gain=.49f/(1+.055f*Math.Abs(speed));
            steer=turn*gain*steerSpeed*(!tracks&&speed<-.2f?-1:1);
        }
    }
}
