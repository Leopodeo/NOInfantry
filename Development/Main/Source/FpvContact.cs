using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsFpv
    {
        // Remote BattleSpace control is a lease. Its turret may still report
        // native manual=false even while an infantry or vehicle player fires.
        static bool PlayerGun(Gun gun)=>gun&&(VcsVehicle.Shooter(gun)||
            VcsMotor.Driver(InfantryTurretIndex.Shooter(gun))!=null);

        // The native airframe owns targeting and all damage, including bullets.
        // Consume a round only after Mirage registers the aircraft successfully.
        static bool Attach(Flight f,Vector3 position)
        {
            f.Airframe=ReconDroneAirframe.LaunchFpv(position,f.Rotation,f.Owner.Vehicle.NetworkHQ,f.Wing);
            if(!f.Airframe)return false;
            f.AirframeId=f.Airframe.Aircraft.persistentID.Id;
            return true;
        }

        static void Retire(Flight f)
        {
            f.AirframeId=0;
            ReconDroneAirframe.RetireFpv(ref f.Airframe);
        }
    }
}
