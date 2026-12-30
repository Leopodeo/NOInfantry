using System;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class MercatorCompatibility
    {
        internal static bool Is(AircraftDefinition definition) =>
            definition!=null && definition.jsonKey=="CargoJet1";

        internal static bool MainBay(HardpointSet set) =>
            set?.name=="Cargo Bay" && set.hardpoints!=null && set.hardpoints.Count==1 &&
            set.hardpoints[0].transform!=null && set.hardpoints[0].transform.name=="cargoMount1" &&
            set.hardpoints[0].bayDoors.Any(door=>door is CargoRamp);

        // The native drop bays sit below the main cargo floor. Their missiles,
        // drones and capacitors do not compete for passenger space.
        internal static bool DropBay(HardpointSet set) =>
            (set?.name=="Forward Drop Bays" || set?.name=="Rear Drop Bays") && set.hardpoints!=null &&
            set.hardpoints.Count>0 && set.hardpoints.All(point=>point.transform!=null &&
                IsDropBayAnchor(point.transform.name));

        private static bool IsDropBayAnchor(string name) =>
            name=="weaponBay_FL" || name=="weaponBay_FR" || name=="weaponBay_RL" || name=="weaponBay_RR";

        internal static Cabin.Layout CabinLayout(Aircraft aircraft)
        {
            var bay=aircraft.weaponManager.hardpointSets.FirstOrDefault(MainBay);
            if(bay==null||bay.dimensions.x<=0f||bay.dimensions.z<=0f)
                throw new InvalidOperationException("The C-75 Mercator main cargo hold is unavailable.");

            // This hardpoint marks the native cargo floor, between the bulkheads.
            // Keep a clear vestibule ahead of the long hinged ramp and at the nose.
            var floor=aircraft.transform.InverseTransformPoint(bay.hardpoints[0].transform.position);
            return new Cabin.Layout
            {
                Floor=floor.y,
                Rear=floor.z-bay.dimensions.z*.5f+1.05f,
                Front=floor.z+bay.dimensions.z*.5f-.85f,
                HalfWidth=bay.dimensions.x*.5f,
                DoubleBenches=bay.dimensions.x>=5.6f,
                Pitch=.63f
            };
        }
    }
}
