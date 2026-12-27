using System;

using System.Linq;

using UnityEngine;



namespace NOInfantry.Squads

{

    internal enum Insertion {Ground,Parachute,Rope,Auto}

    // One user-facing manifest. Native cargo owns unopened mission cargo;

    // existing Squad identities own returning survivors. Neither is recreated

    // merely to make the controls uniform.

    internal static class InfantryManifest

    {

        internal static string Describe(Aircraft a)

        {

            var rows=Transport.Fresh(a).Select(c=>{var s=c.definition.unitPrefab.GetComponent<Squad>();return s.Spec.Name+"  |  "+s.Members.Length+" aboard";})

                .Concat(Transport.Carried(a).Select(s=>s.Spec.Name+"  |  "+s.AliveCount+" aboard"))

                .Concat(CSAR.Passengers.Where(p=>p.Carrier==a&&p.Pilot!=null&&p.Phase!=4).Select(p=>"Rescued Pilot | "+(p.Phase==3?"aboard — return to friendly base":"boarding")));

            return rows.Any()?string.Join("\n",rows.ToArray()):"No infantry aboard.";

        }

        // A menu/network command already chose a mode. Native trigger presses
        // without such a command continue to use automatic insertion. Scope the
        // choice to this one rail (a second aircraft can fire in the same frame).
        private static MountedUnit requestedCargo;
        private static Insertion requestedMode;
        private static void FireSelected(Aircraft a, MountedUnit cargo,WeaponStation station,Insertion mode)
        {
            var previous=requestedCargo;
            var oldMode=requestedMode;
            requestedCargo=cargo;
            requestedMode=mode;
            try{cargo.Fire(a,null,a.rb.velocity,station,default(GlobalPosition));}
            finally{requestedCargo=previous;requestedMode=oldMode;}
        }

        internal static bool RailMode(Aircraft a,MountedUnit c,out Insertion mode,out string message)
        {
            if(c!=requestedCargo)return AutomaticInsertion.Choose(a,c,out mode,out message);
            mode=requestedMode;
            if(mode==Insertion.Parachute)
            {
                if(!ParachuteKit.Available(c)){message=ParachuteKit.Missing;return false;}
                if(a.IsLanded()){message="Take off before ordering a jump.";return false;}
                return AirDrop.Validate(a,out message,c.definition.unitPrefab.GetComponent<Squad>().Spec);
            }
            if(mode==Insertion.Rope)return FastRope.Validate(a,out message);
            if(mode==Insertion.Ground&&!Transport.GroundSafe(a))
            {message="Land and stop before unloading infantry.";return false;}
            // Retain native checks for ground-only units, ramps and motorbikes.
            return AutomaticInsertion.Choose(a,c,out mode,out message);
        }

        private static string Conflict(Aircraft a,Insertion mode)
        {
            if(Squad.Live.Any(s=>s!=null&&s.CarrierId==a.persistentID.Id&&s.Mode==SquadMode.Boarding))
                return "Finish boarding before beginning an insertion.";
            if(Squad.Live.Any(s=>s!=null&&s.CarrierId==a.persistentID.Id&&
               s.Mode==SquadMode.Paradropping&&s.Flight!=null&&(s.Flight.Waiting>0||s.Flight.Roping>0)&&s.Flight.RopeMode!=(mode==Insertion.Rope)))
                return "Finish the current insertion before changing deployment method.";
            if(mode==Insertion.Parachute&&a.IsLanded())return "Take off before ordering a jump.";
            return null;
        }
        internal static string ReleaseFresh(Aircraft a,MountedUnit cargo,Insertion mode)

        {

            if(a==null||!a.IsServer||a.disabled||!Transport.Fresh(a).Contains(cargo))return "That cargo is no longer aboard.";
            if(KarTransport.Is(a.definition)&&mode!=Insertion.Auto&&mode!=Insertion.Ground)return KarTransport.GroundOnlyMessage;

            if(CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))==0)return "Cargo is blocking the troop compartment.";

            string reason;

            if(mode==Insertion.Auto&&!AutomaticInsertion.Choose(a,cargo,out mode,out reason))return reason;
            var conflict=Conflict(a,mode);
            if(conflict!=null)return conflict;
            MenuFlightSafety.ArmFor(a);

            if(mode==Insertion.Rope){if(Motorbikes.Is(cargo.definition.unitPrefab.GetComponent<Squad>().Spec))return "Motorbike squads unload through a rear ramp on the ground.";if(!FastRope.Validate(a,out reason))return reason;}

            else if(mode==Insertion.Parachute)
            {
                if(!ParachuteKit.Available(cargo))return ParachuteKit.Missing;
                if(!AirDrop.Validate(a,out reason,cargo.definition.unitPrefab.GetComponent<Squad>().Spec))return reason;
            }

            else if(!Transport.GroundSafe(a))return "Land and stop before unloading.";
            if(mode==Insertion.Ground&&Motorbikes.Is(cargo.definition.unitPrefab.GetComponent<Squad>().Spec)&&!Motorbikes.RampAvailable(a))return "Motorbike squad needs a permitted, clear rear ramp.";

            var station=F.Get<WeaponStation>(cargo,"weaponStation");if(station==null)return "Cargo station unavailable.";

            FireSelected(a,cargo,station,mode);

            if(cargo.ammo!=0)return "Squad still aboard. Wait for a clear exit.";
            return mode==Insertion.Rope?"Squad on the ropes. Hold your hover.":
                mode==Insertion.Parachute?"Squad starting its jump.":"Squad unloading. Stay on the ground.";

        }

        internal static string Release(Aircraft a,Insertion mode,Func<TeamSpec,bool> squadFilter=null)

        {

            if(KarTransport.Is(a.definition))
            {
                if(mode!=Insertion.Auto&&mode!=Insertion.Ground)return KarTransport.GroundOnlyMessage;
                if(!Transport.GroundSafe(a))return KarTransport.StopMessage;
            }
            var allFresh=Transport.Fresh(a);var fresh=allFresh;var existing=Transport.Carried(a);
            // The AI passes its jump capability filter for a steerable run.
            // Retain original passenger offsets even for those staying on board.
            if(squadFilter!=null)
            {
                fresh=allFresh.Where(c=>squadFilter(c.definition.unitPrefab.GetComponent<Squad>().Spec)).ToArray();
                existing=existing.Where(s=>squadFilter(s.Spec)).ToArray();
            }
            int withoutChutes=0;

            if(fresh.Length+existing.Length==0)return "No infantry aboard.";
            if(FieldCabin.BlocksTroopRamp(a))return FieldCabin.BlockedTroopRampMessage;

            if(mode==Insertion.Auto)
            {
                // Resolve on the authoritative host. Keep one batch for the
                // usual homogeneous cabin. In mixed cabins, unequipped squads
                // stay aboard until a separate ground/rope insertion.
                if(Transport.GroundSafe(a))return Release(a,Insertion.Ground,squadFilter);
                if(FastRope.Validate(a,out var ropeReason))return Release(a,Insertion.Rope,squadFilter);
                bool anyChutes=fresh.Any(ParachuteKit.Available)||existing.Any(ParachuteKit.Available);
                return Release(a,anyChutes?Insertion.Parachute:Insertion.Rope,squadFilter);
            }
            var conflict=Conflict(a,mode);
            if(conflict!=null)return conflict;
            MenuFlightSafety.ArmFor(a);

            if(CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))==0)return "Cargo is blocking the troop compartment.";

            string reason;

            if(mode==Insertion.Rope){fresh=fresh.Where(c=>!Motorbikes.Is(c.definition.unitPrefab.GetComponent<Squad>().Spec)).ToArray();existing=existing.Where(s=>!Motorbikes.Is(s.Spec)).ToArray();if(fresh.Length+existing.Length==0)return "Motorbike squads unload through a rear ramp on the ground.";if(!FastRope.Validate(a,out reason))return reason;}

            else if(mode==Insertion.Parachute)
            {
                int total=fresh.Length+existing.Length;
                fresh=fresh.Where(ParachuteKit.Available).ToArray();
                existing=existing.Where(ParachuteKit.Available).ToArray();
                withoutChutes=total-fresh.Length-existing.Length;
                if(fresh.Length+existing.Length==0)return "No parachute-equipped squads aboard.";
                foreach(var spec in fresh.Select(c=>c.definition.unitPrefab.GetComponent<Squad>().Spec).Concat(existing.Select(s=>s.Spec)).Distinct())
                    if(!AirDrop.Validate(a,out reason,spec))return spec.Name+": "+reason;
            }

            else if(!Transport.GroundSafe(a))return "Land and stop before unloading infantry.";
            if(mode==Insertion.Ground&&!Motorbikes.RampAvailable(a)){fresh=fresh.Where(c=>!Motorbikes.Is(c.definition.unitPrefab.GetComponent<Squad>().Spec)).ToArray();existing=existing.Where(s=>!Motorbikes.Is(s.Spec)).ToArray();if(fresh.Length+existing.Length==0)return "Motorbike squad needs a permitted, clear rear ramp.";}

            // Preflight every rally before spending a native cargo. A cargo with

            // a missing station remains aboard; do not invent a replacement.

            try
            {
                foreach(var c in fresh)
                    if(Transport.RailSeat(a,c)<0)return "The aircraft is still preparing its infantry stations.";
                if(mode==Insertion.Ground)
                {
                    int slot=0;
                    foreach(var c in fresh)
                    {
                        var body=c.definition.unitPrefab.GetComponent<Squad>();
                        PassengerExit.Position(a,slot++,Transport.RailSeat(a,c),body.Members.Length,Motorbikes.Is(body.Spec),null,out _);
                    }
                    foreach(var s in existing)
                        PassengerExit.Position(a,slot++,s.SeatOffset,s.Members.Length,Motorbikes.Is(s.Spec),s,out _);
                }
            }

            catch(InvalidOperationException ex){return ex.Message;}

            if(mode!=Insertion.Rope)
            {
                var plan=new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<int,int>>();
                foreach(var c in fresh)plan.Add(new System.Collections.Generic.KeyValuePair<int,int>(
                    Transport.RailSeat(a,c),c.definition.unitPrefab.GetComponent<Squad>().Members.Length));
                foreach(var team in existing)plan.Add(new System.Collections.Generic.KeyValuePair<int,int>(team.SeatOffset,team.AliveCount));
                DoorAssignments.Plan(a,mode==Insertion.Parachute?DoorOperation.Air:DoorOperation.Ground,plan);
            }
            int started=0;

            try

            {

                foreach(var cargo in fresh)

                {

                    var station=F.Get<WeaponStation>(cargo,"weaponStation");if(station==null)continue;

                    FireSelected(a,cargo,station,mode);

                    if(cargo.ammo==0)started++;

                }

                foreach(var squad in existing)

                {

                    try
                    {
                        if(mode==Insertion.Rope)squad.BeginFastRope(a);
                        else squad.Deploy(a,mode==Insertion.Parachute,Transport.NextDropSlot(a));
                        AIAircraftPolicy.RecordDelivery(a,squad);
                        started++;
                    }

                    catch(InvalidOperationException ex){Plugin.Log.LogWarning("Infantry insertion retained squad "+squad.Vehicle.persistentID.Id+": "+ex.Message);}

                }

            }

            finally{DoorAssignments.Clear(a);CargoSelectionRefresh.Request(a);}

            if(started==0)return "Troops still aboard. Wait for a clear exit.";
            string squads=started==1?"Squad":$"{started} squads";
            string action=mode==Insertion.Rope?" moving to the ropes. Hold your hover.":
                mode==Insertion.Parachute?" starting the jump.":" unloading. Stay on the ground.";
            string remaining=withoutChutes==0?"":withoutChutes==1?" One squad is staying aboard without chutes.":
                $" {withoutChutes} squads are staying aboard without chutes.";
            return squads+action+remaining;

        }

    }

}

