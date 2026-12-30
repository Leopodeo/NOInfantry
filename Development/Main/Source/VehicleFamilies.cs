using System;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The hull determines the room. Variant-specific instrumentation is
        // derived independently from the living unit and its installed systems.
        internal enum CabSeries
        {
            Spearhead, Type12, Linebreaker, AFV8, SixWheel, MRAP, Truck, HeavyTruck,
            Patrol, AirDefense, Remote, Armor, Utility, Boltstrike
        }

        internal static CabSeries Series(VehicleDefinition def)
        {
            if(!def)return CabSeries.Utility;
            string key=def.jsonKey??"";
            bool Starts(string id)=>key.StartsWith(id,StringComparison.OrdinalIgnoreCase);
            if(key=="MBT1")return CabSeries.Spearhead;
            if(key=="MBT")return CabSeries.Type12;
            if(Starts("Linebreaker"))return CabSeries.Linebreaker;
            if(Starts("AFV8"))return CabSeries.AFV8;
            if(Starts("6x6_1"))return CabSeries.SixWheel;
            if(Starts("Truck2-MRAP"))return CabSeries.MRAP;
            if(Starts("Truck2-"))return CabSeries.Truck;
            if(Starts("HLT-"))return CabSeries.HeavyTruck;
            if(Starts("LCV45")||Starts("LightTruck1"))return CabSeries.Patrol;
            if(Starts("SPAAG"))return CabSeries.AirDefense;
            if(Starts("RadarSAM1"))return CabSeries.Boltstrike;
            if(Starts("UGV")||def.vehicleType==VehicleType.UGV)return CabSeries.Remote;
            return def.vehicleType==VehicleType.MBT||def.vehicleType==VehicleType.AFV||Starts("APC")?
                CabSeries.Armor:CabSeries.Utility;
        }
    }
}
