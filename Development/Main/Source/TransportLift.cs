using System;
using System.Collections.Generic;
using Mirage;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        sealed class Lift
        {
            internal Aircraft Airframe;
            internal uint Net;
            internal Pilot Pilot;
            internal Player Customer;
            internal List<Squad> Teams;
            internal List<int> Blocks;
            internal float Deadline,Opened;
            internal Squad Admitting;
        }
        static readonly List<Lift> startingLifts=new();
        internal static bool WaitingForRamp(Squad team)
        {
            foreach(var lift in startingLifts)if(lift.Teams.Contains(team))return true;
            return false;
        }
        internal static bool StartingLift(Aircraft a)
        {
            foreach(var lift in startingLifts)if(lift.Airframe==a)return true;
            return false;
        }
        static bool LiftReserved(Unit carrier,Squad s)
        {
            foreach(var lift in startingLifts)
                if(carrier==lift.Airframe||lift.Teams.Contains(s))
                    return carrier!=lift.Airframe||lift.Admitting!=s;
            return false;
        }
        internal static int LiftSeats(AircraftDefinition def)
        {
            if(!def||!def.unitPrefab||!def.unitPrefab.TryGetComponent<Aircraft>(out var a))return 0;
            return CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.Bays.None);
        }
        static bool LiftCompatible(Aircraft a,TeamSpec spec)
        {
            if(spec==null||!CompactAirTransport.Usable(a,spec)||
               Motorbikes.Is(spec)&&!Motorbikes.RampAvailable(a))return false;
            if(AIAircraftPolicy.FixedWing(a)&&(!Plugin.IndividualAirdrop.Value||
               SupportTeams.GroundOnly(spec)||Motorbikes.Is(spec)))return false;
            return spec.Members.Length*Motorbikes.Stride(spec)<=LiftSeats(a.definition);
        }
        internal static List<AircraftDefinition> DeploymentLifts(Player p,SavedAirbase site,TeamSpec spec)
        {
            var choices=new List<AircraftDefinition>();
            if(!p||!p.HQ||!Airfield(site,p)||!Plugin.AllowAIAircraftInfantry.Value||!Encyclopedia.i)return choices;
            foreach(var def in Encyclopedia.i.aircraft)
            {
                if(!def||string.IsNullOrEmpty(def.jsonKey)||!def.unitPrefab||!Transport.Supported(def)||!def.IsAllowed(MissionManager.AllowEventContent)||
                   KarTransport.Is(def)||PrimroseCompatibility.Is(def)||p.HQ.restrictedAircraft?.Contains(def.jsonKey)==true||
                   !def.unitPrefab.TryGetComponent<Aircraft>(out var a)||!a.definition||!a.weaponManager||
                   a.weaponManager.hardpointSets==null||!LiftCompatible(a,spec)||!Bay(site.Airbase,def))continue;
                choices.Add(def);
            }
            choices.Sort((x,y)=>string.CompareOrdinal(x.jsonKey,y.jsonKey));
            return choices;
        }
        internal static bool LaunchLift(Player p,INetworkPlayer peer,SavedAirbase site,AircraftDefinition def,
            List<Squad> teams,out Aircraft lift,out string error,List<int> blocks=null)
        {
            lift=null;error="Air transport unavailable";
            if(!Server||!p||!p.HQ||!def||!Airfield(site,p)||teams==null||teams.Count==0||
               (peer==null?!Local(p):SquadNet.ResolvePlayer(peer)!=p))return false;
            if(blocks!=null&&(blocks.Count!=teams.Count||blocks.Exists(n=>n<0)))return false;
            int seats=LiftSeats(def);
            foreach(var s in teams)
            {
                if(!s||!s.Server||!s.Vehicle||s.Vehicle.NetworkHQ!=p.HQ||s.Mode!=SquadMode.Ground||
                   !DeploymentLifts(p,site,s.Spec).Contains(def)||Assigned(s))return false;
                seats-=s.AliveCount*Motorbikes.Stride(s.Spec);
            }
            if(seats<0){error="Insufficient aircraft seats";return false;}
            var bay=Bay(site.Airbase,def);
            if(!bay){error="No open hangar for this aircraft";return false;}
            var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            var slots=new List<Loadout.Mount>(sets.Length);
            foreach(var set in sets)slots.Add(Loadout.Mount.Empty);
            var previous=F.Get<GameObject>(bay,"spawnedObject");
            int before=p.HQ.GetUnitSupply(def);
            try
            {
                var result=bay.TrySpawnAircraft(null,def,default(LiveryKey),new Loadout(slots),null,1f);
                if(!result.Allowed){error="Hangar could not release this aircraft";return false;}
                // Deployment points already cover the lift. Do not spend AI reserves twice.
                if(p.HQ.GetUnitSupply(def)==before-1)p.HQ.ModifyUnitSupply(def,1);
                var go=F.Get<GameObject>(bay,"spawnedObject");
                if(!go||go==previous||!go.TryGetComponent<Aircraft>(out lift)||!lift.IsServer||
                   lift.disabled||lift.Player||lift.NetId==0||lift.definition!=def||lift.HQ.Value!=p.HQ||
                   Transport.SeatsUsed(lift)>0)throw new InvalidOperationException("Aircraft did not spawn empty");
                bool plane=AIAircraftPolicy.FixedWing(lift);
                foreach(var team in teams)if(plane)ParachuteKit.Equip(team);
                if(!VcsDeployment.StageRiders(lift,teams))
                {
                    // This is the only direct-load path. Never bypass a
                    // slow door or a failed embark by teleporting walkers.
                    foreach(var team in teams)
                    {
                        int seat=blocks==null?Transport.ReturnSeat(lift,team):CheckedBlock(lift,team,blocks[teams.IndexOf(team)]);
                        if(seat<0)throw new InvalidOperationException("Cargo bay full");
                        team.RememberHold();
                        team.SetMode(SquadMode.Carried,lift.persistentID.Id,seat);
                        WatchBoarding(team,lift,p);
                    }
                    RecoveredCargo.Sync();
                }
                startingLifts.Add(new Lift{Airframe=lift,Net=lift.NetId,Customer=p,Teams=new List<Squad>(teams),Blocks=blocks,
                    Deadline=Time.time+100f});
                error=null;return true;
            }
            catch(Exception e)
            {
                RollbackLift(p,lift,teams);lift=null;
                error="Aircraft staging failed";Plugin.Log.LogWarning("Deployment lift: "+e.Message);return false;
            }
        }
        internal static void RollbackLift(Player p,Aircraft lift,List<Squad> teams)
        {
            if(!lift)return;
            startingLifts.RemoveAll(x=>x.Airframe==lift);
            if(lift.IsServer&&!lift.Player&&Spawner.i&&p&&lift.HQ.Value==p.HQ)
                Spawner.i.ServerObjectManager.Destroy(lift.gameObject);
        }
        static void AdvanceLifts()
        {
            for(int i=startingLifts.Count-1;i>=0;i--)
            {
                var flight=startingLifts[i];
                try
                {
                    if(!LoadLift(flight))continue;
                }
                catch(Exception e)
                {
                    Plugin.Log.LogWarning("Deployment boarding: "+e.Message);
                    Message(flight.Customer,"Boarding interrupted. Check the aircraft.");
                }
                startingLifts.RemoveAt(i);
            }
        }
        static bool LoadLift(Lift f)
        {
            var a=f.Airframe;
            if(!a||a.NetId!=f.Net||a.disabled||a.Player||a.HasEjected())return true;
            bool expired=Time.time>f.Deadline;
            if(!f.Pilot&&a.pilots!=null)
                foreach(var pilot in a.pilots)
                {
                    if(!pilot||pilot.aircraft!=a||!(pilot.currentState is AIPilotTaxiState||
                       pilot.currentState is AIHeloTakeoffState||pilot.currentState is PilotParkedState))continue;
                    if(!(pilot.currentState is PilotParkedState))
                        pilot.SwitchState(F.Get<PilotParkedState>(pilot,"parkedState")??new PilotParkedState());
                    f.Pilot=pilot;break;
                }
            if(!f.Pilot)
            {
                if(expired&&Reachable(f.Customer))Message(f.Customer,"Pilot unavailable. Check your squad.");
                return expired;
            }
            if(!(f.Pilot.currentState is PilotParkedState))return true;
            if(!a.NetworkIgnition)a.NetworkIgnition=true;
            var control=a.GetInputs();
            if(control!=null){control.brake=1;control.throttle=0;}
            bool waiting=false;
            Squad rider=null;
            foreach(var team in f.Teams)
            {
                if(!team||!team.Vehicle||team.Vehicle.disabled||team.AliveCount==0||team.Vehicle.NetworkHQ!=a.NetworkHQ)continue;
                if(team.Mode==SquadMode.Carried&&team.CarrierId==a.persistentID.Id)
                {if(!rider||VcsLink.Assignment(team)!=0)rider=team;continue;}
                if(team.Mode==SquadMode.Ground||team.Mode==SquadMode.Boarding&&team.CarrierId==a.persistentID.Id)waiting=true;
            }
            if(!waiting||expired||!Reachable(f.Customer)||f.Customer.HQ!=a.NetworkHQ)
            {
                waitingFlights.Add(new WaitingFlight{Aircraft=a,Pilot=f.Pilot,Net=f.Net,Team=rider,Side=a.NetworkHQ,
                    After=Time.time+(rider?120f:16f)});
                if(Reachable(f.Customer))Message(f.Customer,waiting?"Boarding incomplete. Check the ramp.":
                    !rider?"No passengers available":VcsDeployment.HasFlightPlan(a)?
                    "Squad aboard   /   Assigned LZ":"Squad aboard   /   Q   Choose destination");
                return true;
            }
            if(!Transport.GroundSafe(a))return false;
            if(f.Opened==0f){f.Opened=Time.time;Message(f.Customer,"Opening troop doors   /   Boarding automatically");}
            bool open=true;
            var portals=DoorRouting.Options(a,DoorOperation.Pickup);
            foreach(int portal in portals)
            {
                DoorRouting.Open(a,portal);
                if(!DoorRouting.Ready(a,portal))open=false;
            }
            if(!open||portals.Length==0)return false;
            foreach(var team in f.Teams)
            {
                if(!team||!team.Vehicle||team.Vehicle.disabled||team.Mode!=SquadMode.Ground||
                   team.Vehicle.NetworkHQ!=a.NetworkHQ||team.AliveCount==0||
                   !SquadOwnership.CanCommand(team,f.Customer)||
                   VcsLink.Assignment(team)!=0&&!VcsLink.Controls(f.Customer,team))continue;
                f.Admitting=team;
                try{Embark.Begin(team,a);}
                finally{f.Admitting=null;}
            }
            return false;
        }
    }
}
