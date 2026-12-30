using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal readonly struct DroneFlightSelection
    {
        private readonly ushort? height;
        private readonly byte? speed;
        private readonly DroneAttackMode? mode;

        internal DroneFlightSelection(IReadOnlyList<DroneFlight> drones)
        {
            height=null;
            speed=null;
            mode=null;
            if(drones.Count==0)return;
            var first=drones[0];
            height=first.CruiseHeight;
            speed=first.CruiseSpeed;
            mode=first.AttackMode;
            for(int i=1;i<drones.Count;i++)
            {
                var drone=drones[i];
                if(drone.CruiseHeight!=height)height=null;
                if(drone.CruiseSpeed!=speed)speed=null;
                if(drone.AttackMode!=mode)mode=null;
            }
        }

        internal string HeightLabel=>height.HasValue?height+" m":"MIXED";
        internal string SpeedLabel=>speed.HasValue?Mathf.RoundToInt(speed.Value*3.6f)+" km/h":"MIXED";
        internal string ModeLabel=>mode.HasValue?DroneFlightProfile.Name(mode.Value):"MIXED";

        internal bool CanAdjust(byte control,int direction) =>
            control==0?FlightValue(control,direction)!=height:
            control==1?FlightValue(control,direction)!=speed:true;

        private ushort FlightValue(byte control,int direction)
        {
            if(control==0)return DroneFlightProfile.StepHeight(height??DroneFlightProfile.DefaultHeight,direction);
            if(control==1)return DroneFlightProfile.StepSpeed(speed??DroneFlightProfile.DefaultCruise,direction);
            return mode.HasValue?(ushort)(((int)mode.Value+1)%3):(ushort)DroneAttackMode.Normal;
        }

        internal static void Apply(FactionHQ faction,DroneFlight[] drones,byte control,int direction)
        {
            if(drones.Length==0)return;
            var selection=new DroneFlightSelection(drones);
            if(selection.CanAdjust(control,direction))
                DroneNetwork.RequestSetting(faction,drones.Select(drone=>drone.Id),control,selection.FlightValue(control,direction));
        }
    }
}
