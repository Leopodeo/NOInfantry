using UnityEngine;

namespace NOInfantry.Squads
{
    // One decision for fresh cargo, recovered squads and the explicit AUTO
    // control. Ground and rope exits retain their own independent envelopes.
    internal static class AutomaticInsertion
    {
        internal static bool Choose(Aircraft aircraft, TeamSpec spec, bool parachutes, out Insertion method, out string reason)
        {
            reason="";method=Insertion.Ground;
            if(FieldCabin.BlocksTroopRamp(aircraft)){reason=FieldCabin.BlockedTroopRampMessage;return false;}
            if(aircraft!=null&&KarTransport.Is(aircraft.definition))
            {
                if(Transport.GroundSafe(aircraft))return true;
                reason=KarTransport.StopMessage;
                return false;
            }
            if(Motorbikes.Is(spec)){if(Transport.GroundSafe(aircraft)&&Motorbikes.RampAvailable(aircraft))return true;reason="Motorbike squads require a landed transport with an unobstructed, permitted rear ramp.";return false;}
            if(Transport.GroundSafe(aircraft))return true;
            if(FastRope.Validate(aircraft,out reason)){method=Insertion.Rope;return true;}
            if(parachutes)
            {method=Insertion.Parachute;return AirDrop.Validate(aircraft,out reason,spec);}
            method=Insertion.Rope;
            if(FastRope.Validate(aircraft,out reason))return true;
            reason="No parachutes aboard this squad. "+reason;return false;
        }
        internal static bool Choose(Aircraft aircraft, MountedUnit cargo, out Insertion method, out string reason)
            =>Choose(aircraft,cargo.definition.unitPrefab.GetComponent<Squad>().Spec,ParachuteKit.Available(cargo),out method,out reason);
        internal static bool Choose(Aircraft aircraft, Squad squad, out Insertion method, out string reason)
            =>Choose(aircraft,squad.Spec,ParachuteKit.Available(squad),out method,out reason);
    }
}
