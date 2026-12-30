using static NOInfantry.Squads.AIAircraftPolicy;
using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // A native mount owns its team until an explicit, authenticated claim.
    // The pilot and sortie remain untouched. Only the passenger representation changes.
    internal static class VcsCabin
    {
        private static bool claiming;

        // The owner may cancel possession while the host is converting their
        // mount. Its acknowledged LZ still belongs to the new team. Replication
        // can arrive before or after either the station or activation receipt.
        sealed class PendingZone
        {
            internal MountedUnit Mount;
            internal Aircraft Carrier;
            internal uint Request, Team, Net;
            internal float Until;
        }
        static readonly List<PendingZone> zones = new List<PendingZone>();
        internal static void TrackLandingZone(Aircraft a,MountedUnit c,uint request)
        {
            if(a.IsServer)return; // The authoritative transfer happens in Activate.
            zones.Add(new PendingZone{Mount=c,Carrier=a,Request=request,Until=Time.unscaledTime+25f});
        }
        internal static void LandingZoneReceipt(MapOrderReceipt.Result result)
        {
            foreach(var zone in zones)
            {
                if(zone.Request!=result.Id)continue;
                if(result.Accepted==0||VcsReceipt.Passenger(result)==0||VcsReceipt.PassengerNet(result)==0)zone.Until=0;
                else {zone.Team=VcsReceipt.Passenger(result);zone.Net=VcsReceipt.PassengerNet(result);}
                return;
            }
        }
        internal static void UpdateLandingZones()
        {
            for(int i=zones.Count-1;i>=0;i--)
            {
                var zone=zones[i];
                if(zone.Carrier&&!zone.Carrier.disabled&&zone.Mount&&Time.unscaledTime<zone.Until)
                {
                    if(zone.Team==0||!new PersistentID{Id=zone.Team}.TryGetUnit(out var unit)||!unit||
                        unit.NetId==0)continue;
                    if(unit.NetId==zone.Net&&unit.TryGetComponent<Squad>(out var team))
                    {
                        if(!team.Initialized||team.CarrierId==0)continue;
                        if(team.CarrierId==zone.Carrier.persistentID.Id&&team.Mode==SquadMode.Carried)
                            TeamLandingZones.Transfer(zone.Mount,team);
                    }
                }
                zones.RemoveAt(i);
            }
        }

        // Validate the same rail bounds the stock receipt writer uses before
        // changing ownership. The stock core publishes and replays its own receipt.
        private static bool ReceiptReady(Aircraft a,MountedUnit cargo)
        {
            if(!a||!a.IsServer||!cargo||!NetworkManagerNuclearOption.IsLoaded)return false;
            var station=F.Get<WeaponStation>(cargo,"weaponStation");
            int index=station?.Weapons?.IndexOf(cargo)??-1;
            return index>=0&&index<=ushort.MaxValue&&
                System.Text.Encoding.UTF8.GetByteCount(cargo.definition.jsonKey) is >0 and <=128;
        }

        internal static bool Converted(Squad squad) =>
            squad && squad.Mode==SquadMode.Carried && squad.TryGetComponent<VcsCabinOrigin>(out var origin)
            && origin.Carrier==squad.CarrierId;

        internal static bool Eligible(Aircraft a,MountedUnit c) =>
            GameManager.GetLocalPlayer<Player>(out var player) && Inspect(player,a,c,out _,out _);

        internal static bool Inspect(Player player,Aircraft a,MountedUnit c,out int seat,out string reason)
        {
            seat=-1;
            reason="Select a friendly transport with an available squad.";
            if(!MissionManager.IsRunning || !NetworkManagerNuclearOption.IsLoaded || player?.HQ==null ||
                !a || a.disabled || !a.rb || a.HasEjected() || !a.persistentID.IsValid || a.NetId==0 ||
                !a.weaponManager || a.weaponStations==null || a.HQ.Value!=player.HQ || a.NetworkHQ!=player.HQ ||
                !Transport.Supported(a.definition) || PrimroseCompatibility.Is(a.definition) ||
                KarTransport.Is(a.definition)) return false;
            if(a.Player==player?player.Aircraft!=a:player.Aircraft==a||
               a.Player!=null&&!VcsTransport.PilotAvailable(a,player))
            {reason="The aircraft's pilot is unavailable.";return false;}
            if(a.IsServer && !VcsAirPolicy.CanChangeCabin(a))
            {reason="Wait until the transport finishes its current operation.";return false;}

            reason="The selected mount is no longer aboard.";
            if(!c || c.attachedUnit!=a || !c.gameObject.activeInHierarchy || c.ammo!=1 ||
                !Catalog.Is(c.definition) || F.Get<bool>(c,"fired") || !c.definition.unitPrefab ||
                !c.definition.unitPrefab.TryGetComponent<Squad>(out var prefab)) return false;
            var station=F.Get<WeaponStation>(c,"weaponStation");
            var hp=F.Get<Hardpoint>(c,"hardpoint");
            if(station?.Weapons==null || station.SalvoInProgress ||
                a.weaponStations.FirstOrDefault(x=>x!=null && x.Number==station.Number)!=station ||
                station.Weapons.IndexOf(c)<0 || hp==null || !hp.part || hp.part.parentUnit!=a ||
                hp.part.IsDetached() || F.Get<UnitPart>(c,"attachedPart")!=hp.part ||
                F.Get<WeaponMount>(c,"mount")==null) return false;

            // Prefab hit points and runtime AI assignments are initialized on spawn.
            // Check the actual soldier again with VcsRules before consuming anything.
            reason="No controllable soldier is assigned to this team.";
            if(prefab.Members==null || !prefab.Members.Any(m=>m?.Weapon is Gun &&
                m.Turret && m.Hitbox && !Emplacements.CrewServed(prefab,m))) return false;
            reason="The passenger compartment is unavailable.";
            if(a.weaponStations.Count>=250 || !Cabin.TryLayout(a,out _) ||
                !CompactAirTransport.Usable(a,prefab.Spec)) return false;
            seat=Transport.RailSeat(a,c);
            int end=seat+Motorbikes.Spaces(prefab.Spec);
            if(seat<0 || end>CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a)))return false;
            foreach(var s in Squad.Live)
            {
                if(!s || !s.Vehicle || s.Vehicle.disabled || s.CarrierId!=a.persistentID.Id) continue;
                if(s.Mode==SquadMode.Boarding || s.Mode==SquadMode.Deploying ||
                    s.Mode==SquadMode.Paradropping && s.Flight!=null &&
                    (s.Flight.Waiting>0 || s.Flight.Roping>0))
                {reason="Wait for boarding or unloading to finish.";return false;}
                if(s.Mode==SquadMode.Carried && s.SeatOffset<end &&
                    s.SeatOffset+s.AliveCount*Motorbikes.Stride(s.Spec)>seat) return false;
            }
            foreach(var p in CSAR.Passengers)
                if(p.Carrier==a && p.Pilot!=null && p.Seat>=seat && p.Seat<end) return false;
            reason=null;
            return true;
        }

        internal static Squad Activate(Player player,Aircraft a,MountedUnit cargo,out string reason)
        {
            reason="Transport is not ready.";
            if(claiming || !a || !a.IsServer || !Spawner.i || !Inspect(player,a,cargo,out int seat,out reason))
                return null;
            // A guest may receive this squad later, only after the invite
            // is checked at acquisition. Initially the pilot retains it.
            if(a.Player!=null&&!SquadNet.Controls(player,a))
            {reason="Ask the pilot before joining this squad.";return null;}
            if(!ReceiptReady(a,cargo)){reason="The infantry station is not ready.";return null;}

            claiming=true;
            Unit created=null;
            Squad team=null;
            bool committed=false;
            try
            {
                var pilot=a.Player;
                var cabin=cargo.GetComponent<CabinPassengers>();
                created=Spawner.i.SpawnUnit(cargo.definition,Transport.BayPosition(a),a.transform.rotation,
                    Vector3.zero,a,pilot);
                if(!created || !created.TryGetComponent(out team))
                    throw new InvalidOperationException("The selected team could not be created.");
                team.Initialize();
                if(!team.Initialized || !team.Server || created.disabled || !created.persistentID.IsValid ||
                    created.NetId==0 || created.HQ.Value!=player.HQ || team.AliveCount!=team.Members.Length)
                    throw new InvalidOperationException("The team is not ready.");
                SquadOwnership.RecordDeployment(team,pilot);
                team.ProtectFrom(a);
                if(ParachuteKit.Equipped(cargo))ParachuteKit.Equip(team);
                team.SetMode(SquadMode.Carried,a.persistentID.Id,seat);
                if(!SquadOwnership.CanCommand(team,player) || VcsRules.Leader(team)<0 ||
                    !a || a.disabled || a.Player!=pilot || !cargo || cargo.ammo!=1 || F.Get<bool>(cargo,"fired"))
                    throw new InvalidOperationException("The selected seat is unavailable.");
                var tag=team.gameObject.AddComponent<VcsCabinOrigin>();
                tag.Carrier=a.persistentID.Id;
                tag.Team=team; tag.Mount=cargo;
                if(cabin)cabin.Transfer(team);
                TeamLandingZones.Transfer(cargo,team);

                // Native Fire would also open the ramp and invoke an insertion.
                // Retire this exact mount like an observer of a successful release.
                // Never ask the pilot to change state or record a delivery here.
                F.Set(cargo,"fired",true);cargo.ammo=0;cargo.attachedUnit=a;
                committed=true;
                SquadNet.Dirty=true;
                // Commit the exact rail before the hardpoint is detached.
                // The core replays it to late joiners, including the pilot.
                try { CargoReceipt.Commit(a,cargo); }
                finally
                {
                    try { SafeCargoRelease.Retire(a,cargo); }
                    finally
                    {
                        if(cargo && cargo.gameObject.activeSelf)cargo.gameObject.SetActive(false);
                    }
                }
                Transport.UpdateMasses();
                RecoveredCargo.Sync();
                VcsTransport.WatchBoarding(team,a,player);
                CargoSelectionRefresh.Request(a);
                reason=null;
                return team;
            }
            catch(Exception ex)
            {
                Plugin.Log.LogWarning("NOInfantry: BattleSpace cabin transfer: "+ex);
                if(committed){reason=null;return team;}
                reason="The selected squad could not be activated. Cargo retained.";
                return null;
            }
            finally
            {
                try
                {
                    if(!committed && created)
                    {
                        if(team)Squad.Live.Remove(team);
                        NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(created.gameObject);
                        Transport.UpdateMasses();
                    }
                }
                finally { claiming=false; }
            }
        }
    }

    // Only the first journey counts as the original mission load. A subsequent
    // pickup of survivors must never create a second automatic delivery plan.
    internal sealed class VcsCabinOrigin : MonoBehaviour
    {
        internal uint Carrier;
        internal Squad Team; internal MountedUnit Mount;
        private void LateUpdate()
        {
            if(!Team || Team.CarrierId!=Carrier || Team.Mode==SquadMode.Ground) Destroy(this);
        }
    }

    internal static partial class VcsAirPolicy
    {
        internal static bool CanChangeCabin(Aircraft a)
        {
            if(ActiveRelease==a || !AllowsRelease(a))return false;
            if(a.Player!=null)return true;
            if(a.NetworkHQ==null || !a.LocalSim || a.pilots==null ||
                assignments.TryGetValue(a,out var job) && (job.Paused || job.ReturnAfterWarning || job.ReturnAfterTakeoff))
                return false;
            bool found=false;
            foreach(var pilot in a.pilots)
            {
                if(!pilot)continue;
                var state=F.Get<PilotBaseState>(pilot,"currentState");
                if(state is PilotPlayerState || state is InfantryTransportPilotState trip &&
                    (trip.ReleaseStarted || !trip.KeepAssignedTask)) return false;
                found=true;
            }
            return found;
        }
    }
}
