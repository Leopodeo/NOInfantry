using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Distance is measured from the controlled member, never the squad anchor
    // or a passenger inside a carrier. Pilot state and removal stay native.
    [HarmonyPatch(typeof(SquadNet),"Tick")]
    internal static class VcsCapture
    {
        static float next;
        static void Postfix()
        {
            if(!NetworkManagerNuclearOption.IsLoaded||!MissionManager.IsRunning||
                !NetworkManagerNuclearOption.i.Server.Active||!MessageManager.i||
                Time.unscaledTime<next)return;
            next=Time.unscaledTime+.25f;
            VcsLink.ForControllers(Observe);
        }

        static void Observe(INetworkPlayer peer,Player p,Squad s)
        {
            if(s.Mode!=SquadMode.Ground||!p.HQ||s.Vehicle.NetworkHQ!=p.HQ)return;
            for(int i=0;i<s.Members.Length;i++)
            {
                if(!VcsLink.Active(s,i))continue;
                var m=s.Members[i];
                if(VcsMotor.Driver(m)==null||!m.Part||m.Part.hitPoints<=0||m.Model.Dead)return;
                Capture(p,s.Vehicle,VcsLink.MemberFeet(s,i));
                return;
            }
        }

        static void Capture(Player player,GroundVehicle captor,Vector3 feet)
        {
            var units=UnitRegistry.allUnits;
            if(units==null)return;
            for(int i=units.Count-1;i>=0;i--)
            {
                if(i>=units.Count||!(units[i] is PilotDismounted pilot)||!pilot||
                    !pilot.IsServer||pilot.disabled||!pilot.NetworkHQ||pilot.NetworkHQ==player.HQ||
                    (pilot.transform.position-feet).sqrMagnitude>100f||
                    pilot.IsOnEjectionRail||pilot.IsSlung()||CSAR.Controlled(pilot)||SFRescue.Controlled(pilot)||
                    F.Get<bool>(pilot,"captured")||F.Get<float>(pilot,"hitPoints")<=0||
                    !CSAR.TryGround(pilot,null,out _,out _))continue;
                pilot.Capture(captor);
                // PilotDismounted.Capture awards team score for any unit but only
                // calls the individual reward path for aircraft.
                if(F.Get<bool>(pilot,"captured"))player.HQ.ReportCapturePilotsAction(player,pilot);
            }
        }
    }
}
