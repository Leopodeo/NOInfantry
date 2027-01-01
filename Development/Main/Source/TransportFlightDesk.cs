using System;
using System.Collections.Generic;
using System.IO;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        static string JumpName(Task kind)=>kind==Task.Halo?"HALO":kind==Task.Haho?"HAHO":"STRAIGHT DROP";

        static byte JumpMode(Job j)=>j.Kind==Task.Halo?(byte)1:j.Kind==Task.Haho?(byte)2:(byte)0;

        static string JumpEligibility(Aircraft a,Squad s,Task kind)
        {
            if(!Transport.Supported(a.definition)||!AirDrop.Eligible(s)||!a.rb||!a.isActiveAndEnabled||
                KarTransport.Is(a.definition)||!AIAircraftPolicy.AllowsRelease(a))
                return "This flight cannot perform a parachute insertion";
            if(!ParachuteKit.Available(s))return ParachuteKit.Missing;
            if(kind!=Task.Straight&&!ParachutePlan.Capable(s.Spec))return "Straight chute only";
            if(Stabo.Attached(a)!=null||FieldCabin.BlocksTroopRamp(a)||DoorRouting.Mask(a,DoorOperation.Air)==0)
                return "No airborne exit available";
            return null;
        }
        // A passenger asks for this team only. Pilot consent never writes to
        // the carrier's release mode or spends someone else's cargo station.
        static string JumpCheck(Job j,Aircraft a,out bool opening)
        {
            opening=false;
            var s=j.Team;
            var problem=JumpEligibility(a,s,j.Kind);
            if(problem!=null)return problem;
            if(a.IsLanded())return "Await takeoff";
            if(!AirDrop.Validate(a,out var reason,s.Spec,JumpMode(j)))return reason;
            var busy=InfantryManifest.Conflict(a,Insertion.Parachute);
            if(busy!=null)return busy;
            foreach(var other in Squad.Live)
                if(other&&other!=s&&other.CarrierId==s.CarrierId&&
                    (other.Mode==SquadMode.Boarding||other.Mode==SquadMode.Deploying))return "Exit in use";
            foreach(int portal in DoorRouting.Options(a,DoorOperation.Air))
            {
                DoorRouting.Open(a,portal);
                opening|=!DoorRouting.Ready(a,portal);
            }
            return opening?"OPENING RAMP":null;
        }
        static void AdvanceJump(Job j,Aircraft a)
        {
            if(Time.time<j.CheckAt)return;
            j.CheckAt=Time.time+.35f;
            var problem=JumpCheck(j,a,out bool opening);
            if(problem==null)Status(j,Phase.Ready,"READY TO JUMP");
            else if(opening)Status(j,Phase.Opening,"OPENING RAMP");
            else Status(j,Phase.Inbound,JumpName(j.Kind)+"   /   "+Short(problem,66));
        }
        static string ConfirmJump(Job j,Aircraft a,out bool accepted)
        {
            accepted=false;
            var blocked=JumpCheck(j,a,out _);
            if(blocked!=null)return blocked;
            try
            {
                j.Team.DeployJump(a,Transport.NextDropSlot(a),JumpMode(j));
            }
            catch(InvalidOperationException failure){return failure.Message;}
            accepted=j.Team.Mode==SquadMode.Paradropping||j.Team.Mode==SquadMode.Airborne;
            if(!accepted)return "Jump could not start";
            // NativeCargo.Deployed completes the original job, whether the
            // pilot used the cargo controls or the guest pressed E first.
            CargoSelectionRefresh.Request(a);
            return JumpName(j.Kind)+"   /   Squad deploying";
        }

        static Unit PilotUnit(uint id,uint net)
        {
            if(!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.disabled||unit.NetId!=net)return null;
            return unit==VcsVehicle.Local||unit is Aircraft a&&GameManager.IsLocalAircraft(a)?unit:null;
        }
        static Player namedPilot;
        static string captain;
        static float nameTime;
        internal static string PilotName(Unit carrier)
        {
            if(!carrier)return "";
            Player crew=carrier is Aircraft a?a.Player:carrier is GroundVehicle v?VcsVehicle.TransportCrew(v):null;
            if(crew)
            {
                if(namedPilot!=crew||Time.unscaledTime>=nameTime)
                {namedPilot=crew;nameTime=Time.unscaledTime+2f;captain=Callsign(namedPilot);}
                return captain;
            }
            if(carrier is GroundVehicle ground&&HasDriverName(ground))return driverName;
            if(card!=null&&!card.Crew&&card.UnitId==carrier.persistentID.Id&&card.Net==carrier.NetId)
                return card.Sender??"";
            return "";
        }
    }
}
