using System;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal enum DroneAttackMode : byte { Normal, SeaSkimPopup, SeaSkim }

    internal static class DroneFlightProfile
    {
        internal const ushort DefaultHeight=190;
        internal const byte DefaultCruise=43;
        internal const float TerminalDistance=5000f;
        private static readonly ushort[] heights={25,50,100,150,190,250,400,650,1000};
        private static readonly byte[] speeds={25,32,43,55,68,82};
        internal static ushort MaximumHeight=>heights[heights.Length-1];
        internal static byte MaximumCruise=>speeds[speeds.Length-1];
        private static readonly float[] attackSpeeds={135,119,103,86,71,56,43};

        internal static string Name(DroneAttackMode mode) =>
            mode==DroneAttackMode.SeaSkimPopup?"SEA + POP-UP":mode==DroneAttackMode.SeaSkim?"SEA SKIM":"NORMAL";

        internal static ushort StepHeight(ushort value,int step) =>
            heights[Mathf.Clamp(Array.IndexOf(heights,value)+step,0,heights.Length-1)];

        internal static byte StepSpeed(byte value,int step) =>
            speeds[Mathf.Clamp(Array.IndexOf(speeds,value)+step,0,speeds.Length-1)];

        internal static bool ValidHeight(ushort value)=>Array.IndexOf(heights,value)>=0;
        internal static bool ValidSpeed(byte value)=>Array.IndexOf(speeds,value)>=0;
        internal static bool ValidMode(ushort value)=>value<3;

        internal static float FuelRate(float speed)
        {
            float throttle=Mathf.Clamp(speed/DefaultCruise,0f,3.6f);
            return .46f+.54f*throttle*throttle;
        }

        private static float FuelFor(float distance,float speed)=>Mathf.Max(0,distance)/speed*FuelRate(speed);

        internal static float MinimumStrikeFuel(float distance)=>FuelFor(distance,DefaultCruise)+12f;

        // In-game endurance points. Preserve a boost allowance as the drone nears
        // the target and pick the fastest affordable throttle preset.
        internal static float StrikePower(float distance,float fuel)
        {
            float terminal=Mathf.Min(distance,TerminalDistance);
            bool inTerminal=distance<=TerminalDistance;
            foreach(float speed in attackSpeeds)
            {
                float required=inTerminal?FuelFor(distance*1.12f,speed):
                    FuelFor(distance-terminal,speed)+FuelFor(terminal*1.12f,103f);
                if(required+12f<=fuel)return speed;
            }
            return DefaultCruise;
        }

        internal static float Clearance(DroneFlight drone,float distance)
        {
            if(drone.StrikeTargetId==0||drone.AttackMode==DroneAttackMode.Normal)return drone.CruiseHeight;
            if(drone.AttackMode==DroneAttackMode.SeaSkimPopup)
            {
                float rise=Mathf.InverseLerp(1600f,620f,distance);
                return Mathf.Lerp(25f,210f,rise);
            }
            return 25f;
        }

        internal static float ApproachHeight(DroneFlight drone,float terrain,float targetHeight,float distance)
        {
            float nominal=terrain+Clearance(drone,distance);
            if(drone.StrikeReposition)return Mathf.Max(terrain+35f,targetHeight+55f);
            if(drone.StrikeSearch)return Mathf.Max(terrain+38f,Mathf.Min(nominal,terrain+85f));
            if(drone.StrikeTargetId==0||drone.AttackMode==DroneAttackMode.SeaSkim)return nominal;
            // The pop-up has finished before the drone enters the final approach.
            float gradient=drone.AttackMode==DroneAttackMode.SeaSkimPopup?.18f:.15f;
            float approach=targetHeight+12f+distance*gradient;
            return Mathf.Max(terrain+14f,Mathf.Min(nominal,approach));
        }

        internal static float ApproachSpeed(DroneFlight drone,float distance)
        {
            if(drone.StrikeReposition)return Mathf.Min(drone.AttackSpeed,55f);
            if(drone.StrikeSearch)return Mathf.Min(drone.AttackSpeed,68f);
            return Mathf.Min(drone.AttackSpeed,Mathf.Lerp(56f,drone.AttackSpeed,Mathf.InverseLerp(330f,1250f,distance)));
        }

        internal static Vector3 Weave(DroneFlight drone,Vector3 course,float distance)
        {
            if(!drone.Terminal||distance<470f||course.sqrMagnitude<.01f)return course;
            float t=drone.AttackTime;
            float phase=drone.Id*.193f;
            float turn=Mathf.Sin(t*1.92f+phase)*.59f+Mathf.Sin(t*3.33f+phase)*.18f;
            float scale=Mathf.InverseLerp(470f,1150f,distance);
            return course.normalized+Vector3.Cross(Vector3.up,course.normalized)*turn*scale;
        }

        internal static string Set(FactionHQ hq,uint id,byte control,ushort value) =>
            Set(hq,new[]{id},control,value);

        internal static string Set(FactionHQ hq,uint[] ids,byte control,ushort value)
        {
            bool valid=control switch
            {
                0=>ValidHeight(value),
                1=>value<=byte.MaxValue&&ValidSpeed((byte)value),
                2=>ValidMode(value),
                _=>false
            };
            if(!valid)return "Invalid drone flight setting.";
            if(!MissionManager.IsRunning)return "Select an active friendly drone.";

            int updated=0;
            foreach(uint id in ids.Distinct())
            {
                if(!ReconDrones.TryGet(id,hq,out var drone)||drone.Airframe==null||
                    drone.Airframe.Aircraft==null||drone.Airframe.Aircraft.disabled)continue;
                if(control<2&&drone.Scouting)drone.Automatic?.Release();
                switch(control)
                {
                    case 0: drone.CruiseHeight=value;break;
                    case 1: drone.CruiseSpeed=(byte)value;break;
                    case 2:
                        if(drone.AttackMode!=(DroneAttackMode)value)
                        {
                            drone.StrikeAge=0;
                            drone.StrikeReposition=false;
                        }
                        drone.AttackMode=(DroneAttackMode)value;
                        break;
                }
                drone.NextTerrain=drone.NextPower=0;
                updated++;
            }
            if(updated==0)return "Select an active friendly drone.";
            SquadCommandUI.InvalidateMap();
            string setting=control==0?$"Cruise height: {value} m above terrain":
                control==1?$"Cruise speed: {Mathf.RoundToInt(value*3.6f)} km/h":
                "Attack mode: "+Name((DroneAttackMode)value);
            return updated==1?setting+".":setting+$" for {updated} drones.";
        }
    }
}
