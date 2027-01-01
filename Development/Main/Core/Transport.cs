using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class Transport
    {
        private static readonly Dictionary<Aircraft,float> payloadMass=new Dictionary<Aircraft,float>();
        private static float nextMass;
        private static readonly HashSet<Aircraft> massCarriers=new HashSet<Aircraft>();
        private static readonly Dictionary<Aircraft,float> desiredMass=new Dictionary<Aircraft,float>();
        private static readonly List<Aircraft> massKeys=new List<Aircraft>(),carrierKeys=new List<Aircraft>();
        internal static int TrackedCarrierCount=>massCarriers.Count;
        internal static void TrackCarrier(Aircraft a)
        {if(a!=null&&!a.disabled&&Supported(a.definition)&&a.persistentID.IsValid&&MissionManager.IsRunning)massCarriers.Add(a);}

        // Manual door requests must not be confused with automatic opening for
        // boarding/dismount. v0.5.18 stored BOTH in doorOpen and held the ramp
        // open forever after the last passenger was safely aboard.
        private static readonly Dictionary<uint,bool> doorOpen=new Dictionary<uint,bool>();
        private static readonly Dictionary<uint,float> automaticDoors=new Dictionary<uint,float>();
        // A native CloseDoor() may restart its hinge animation when called.
        // Do not spam it every 0.35s; retry after it has time to finish.
        private static readonly Dictionary<uint,float> nextForcedCloseRetry=new Dictionary<uint,float>();
        private const float DoorIdleGraceSeconds=.75f;
        private static float nextDoorHold;
        private static bool missionWasRunning;
        private static readonly HashSet<int> warnedDoorFallbacks=new HashSet<int>();
        // 0 = single-file, 1 = delayed double-file, 2 = single jumper alternating left/right.
        private static readonly Dictionary<uint,bool> hotDrops=new Dictionary<uint,bool>();
        internal static bool HotDrop(Aircraft a){bool value;return a!=null&&hotDrops.TryGetValue(a.persistentID.Id,out value)&&value;}
        internal static void SetHotDrop(uint id,bool enabled){hotDrops[id]=enabled;}
        internal static readonly Dictionary<uint,byte> airdropPatterns=new Dictionary<uint,byte>();
        internal static byte AirdropPattern(Aircraft a)
        {byte selected;return a!=null&&airdropPatterns.TryGetValue(a.persistentID.Id,out selected)?selected:(byte)(TransportSession.Parallel?1:0);}
        internal static bool DoubleFile(Aircraft a){return AirdropPattern(a)==1;}
        internal static void SetAirdropMode(uint id,byte mode){if(mode<=2)airdropPatterns[id]=mode;}
        internal static string PatternName(byte pattern)
        {return pattern==2?"STAGGERED LEFT / RIGHT":pattern==1?"DOUBLE FILE":"SINGLE FILE";}
        internal static string PatternName(Aircraft aircraft)
        {
            var pattern=AirdropPattern(aircraft);
            if(pattern!=1||aircraft==null||!DoorRouting.RearRampOnly(aircraft.definition))
                return PatternName(pattern);
            if(!Dismount.TryAnchors(aircraft,out _,out _)||!Cabin.TryLayout(aircraft,out var deck))return PatternName(pattern);
            return AirDrop.RampWidth(aircraft,deck,Dismount.SafeRampLane(aircraft))==4?
                "FOUR FILES":PatternName(pattern);
        }
        internal static string ToggleAirdropMode(Aircraft a)
        {
            if(a==null||!a.IsServer)return "Only the aircraft host can change airdrop formation.";
            byte next=(byte)((AirdropPattern(a)+1)%3);SetAirdropMode(a.persistentID.Id,next);
            return "Next drop: "+PatternName(a).ToLowerInvariant()+".";
        }
        private static readonly Dictionary<uint,int> dropCounters=new Dictionary<uint,int>();
        private static readonly Dictionary<uint,float> dropExpires=new Dictionary<uint,float>();
        internal static int NextDropSlot(Aircraft carrier)
        {
            int count;
            uint key=carrier.persistentID.Id;
            float until;
            if(!dropExpires.TryGetValue(key,out until)||Time.time>until)count=0;
            else dropCounters.TryGetValue(key,out count);
            dropCounters[key]=count+1;dropExpires[key]=Time.time+8f;
            return count;
        }
        internal static bool Supported(AircraftDefinition definition)
        {
            if(HelicopterTransport.Seats(definition)>0)return HelicopterTransport.Available(definition);
            return definition!=null&&(CompactAirTransport.Available(definition)||KarTransport.Available(definition)||PrimroseCompatibility.Available(definition)||ChimeraCompatibility.Is(definition)||MercatorCompatibility.Is(definition)||(definition.unitName??"").IndexOf("Tarantula",StringComparison.OrdinalIgnoreCase)>=0
                ||(definition.unitName??"").IndexOf("Ibis",StringComparison.OrdinalIgnoreCase)>=0);
        }
        internal static bool IsIbis(AircraftDefinition definition)
        {return definition!=null&&(definition.jsonKey=="AH90"||(definition.unitName??"").IndexOf("Ibis",StringComparison.OrdinalIgnoreCase)>=0);}
        internal static bool LoadoutInjectionEnabled(AircraftDefinition definition)
        {return Supported(definition);}
        internal static int Capacity(Aircraft a) => TransportSession.Capacity(a);
        internal static Squad[] Carried(Aircraft a){return Squad.Live.Where(s=>s!=null&&s.Mode==SquadMode.Carried&&s.CarrierId==a.persistentID.Id&&!s.Vehicle.disabled).OrderBy(s=>s.SeatOffset).ToArray();}
        // A station still owns a spent mount until the aircraft is rearmed.
        // Include spent predecessors when mapping seats, even on a late join.
        private static IEnumerable<MountedUnit> InfantryRails(Aircraft a)
        {
            if(!a||a.weaponStations==null)return Enumerable.Empty<MountedUnit>();
            return a.weaponStations.Where(s=>s!=null&&s.Weapons!=null)
                .SelectMany(s=>s.Weapons).OfType<MountedUnit>()
                .Where(c=>c&&c.definition&&Catalog.Is(c.definition)).Distinct();
        }
        internal static MountedUnit[] Fresh(Aircraft a)
        {return InfantryRails(a).Where(c=>c.ammo>0&&!F.Get<bool>(c,"fired")).ToArray();}

        // Physical seats belong to a mount, not to its changing index in Fresh.
        // Handing off a squad leaves a hole for pickup. Do not slide the remaining
        // passengers over survivors, rescued pilots or another boarding party.
        internal static int RailSeat(Aircraft a,MountedUnit c)
        {
            if(!a||!c)return -1;
            var preview=c.GetComponent<CabinPassengers>();
            if(preview&&preview.SeatBase>=0)return preview.SeatBase;
            int next=CargoBayOccupancy.FirstSeat(a,CargoBayOccupancy.ForLoadout(a));
            foreach(var rail in InfantryRails(a))
            {
                if(rail==c)
                {
                    if(preview)preview.SeatBase=next;
                    return next;
                }
                var preset=rail.definition.unitPrefab?.GetComponent<Squad>();
                if(!preset||preset.Spec==null)return -1;
                next+=Motorbikes.Spaces(preset.Spec);
            }
            return -1;
        }
        internal static int SeatsUsed(Aircraft a)
        {return CSAR.Count(a)+Squad.Live.Where(s=>s!=null&&!s.Vehicle.disabled&&s.CarrierId==a.persistentID.Id).Sum(s=>(s.Mode==SquadMode.Boarding?s.AliveCount:Inside(s))*Motorbikes.Stride(s.Spec))+Fresh(a).Sum(c=>Motorbikes.Spaces(c.definition.unitPrefab.GetComponent<Squad>().Spec));}
        internal static int ReturnSeat(Aircraft a,Squad returning){int seat=FindFreeSeats(a,returning.AliveCount*Motorbikes.Stride(returning.Spec),returning);return seat>=0&&Motorbikes.Is(returning.Spec)&&!Motorbikes.Fits(a,seat,returning.AliveCount)?-1:seat;}
        internal static int FindFreeSeats(Aircraft a,int count,Squad omit)
        {
            if(!a||count<=0)return -1;
            var bays=CargoBayOccupancy.ForLoadout(a);
            int start=CargoBayOccupancy.FirstSeat(a,bays);
            int end=CargoBayOccupancy.MaxInfantry(a,bays);
            if(end-start<count)return -1;
            // Allocate only on a pickup request. The list includes in-progress
            // reservations, even if the first passenger has not reached a door.
            var occupied=new List<Vector2Int>();
            foreach(var c in Fresh(a))
            {
                int seat=RailSeat(a,c);
                var body=c.definition.unitPrefab?.GetComponent<Squad>();
                if(seat<0||!body||body.Spec==null)return -1;
                occupied.Add(new Vector2Int(seat,seat+Motorbikes.Spaces(body.Spec)));
            }
            foreach(var squad in Squad.Live)
            {
                if(!squad||squad==omit||!squad.Vehicle||squad.Vehicle.disabled||
                    squad.CarrierId!=a.persistentID.Id||squad.AliveCount<=0)continue;
                if(squad.Mode!=SquadMode.Carried&&squad.Mode!=SquadMode.Boarding&&Inside(squad)<=0)continue;
                occupied.Add(new Vector2Int(squad.SeatOffset,squad.SeatOffset+squad.AliveCount*Motorbikes.Stride(squad.Spec)));
            }
            foreach(var p in CSAR.Passengers)
                if(p.Carrier==a&&p.Pilot!=null)occupied.Add(new Vector2Int(p.Seat,p.Seat+1));
            occupied.Sort((x,y)=>x.x.CompareTo(y.x));
            foreach(var range in occupied)
            {
                if(start+count<=range.x)break;
                start=Mathf.Max(start,range.y);
            }
            return start+count<=end?start:-1;
        }
        private static int Inside(Squad s)
        {return s.Mode==SquadMode.Carried?s.AliveCount:s.Mode==SquadMode.Boarding&&s.Boarding!=null?s.Boarding.InsideCount(s):s.Mode==SquadMode.Paradropping&&s.Flight!=null?s.Flight.Waiting+(s.Flight.RopeMode?s.Flight.Roping:0):s.Mode==SquadMode.Deploying&&s.Deployment!=null?s.Deployment.Inside(s):0;}
        internal static Squad[] Nearby(Aircraft a)
        {return Squad.Live.Where(s=>s!=null&&s.Server&&s.Mode==SquadMode.Ground&&!s.Vehicle.disabled&&s.Vehicle.HQ.Value==a.HQ.Value&&SquadOwnership.CanCollect(s,a.Player)&&(s.transform.position-a.transform.position).sqrMagnitude<TransportPolicy.PickupRadius*TransportPolicy.PickupRadius).OrderBy(s=>(s.transform.position-a.transform.position).sqrMagnitude).ToArray();}
        internal static bool GroundSafe(Aircraft a)
        {return a!=null&&!PrimroseCompatibility.Is(a.definition)&&!a.disabled&&a.rb!=null&&a.rb.velocity.sqrMagnitude<TransportPolicy.GroundSpeed*TransportPolicy.GroundSpeed&&
            (KarTransport.Is(a.definition)?a.IsLanded()&&KarTransport.SolidGround(a):a.IsLanded());}
        internal static bool OverWater(Aircraft a)
        {
            if(a==null)return false;
            RaycastHit hit;
            return !Physics.Raycast(a.transform.position,Vector3.down,out hit,20000,
                PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore)
                ||hit.point.y<Datum.LocalSeaY-.05f;
        }
        internal const float JumpFloor=50f;
        internal static float MinimumJumpHeight(byte mode)
            => mode==1?Mathf.Max(JumpFloor,Plugin.HaloAltitude.Value):
               mode==2?Mathf.Max(JumpFloor,Plugin.HahoAltitude.Value):JumpFloor;
        internal static byte DropMode(Aircraft a,TeamSpec spec)
            => a!=null&&TransportPolicy.IndividualAirdrop&&ParachutePlan.Capable(spec)?ParachutePlan.For(a).Mode:(byte)0;
        // Check the aircraft's height over its current ground/water surface.
        // The planned LZ may be much lower and must not unlock an early exit.
        internal static bool JumpHeightSafe(Aircraft a,byte mode,out string reason)
        {
            if(a==null||a.disabled||a.rb==null){reason="Transport unavailable.";return false;}
            if(KarTransport.Is(a.definition)){reason=KarTransport.StopMessage;return false;}
            float minimum=MinimumJumpHeight(mode);
            if(!(a.radarAlt>=minimum)||float.IsInfinity(a.radarAlt))
            {
                reason=(mode==0?"Airdrop":ParachutePlan.Name(mode))+" requires "+Mathf.CeilToInt(minimum)+" m AGL.";
                return false;
            }
            reason="";return true;
        }
        internal static bool DropSafe(Aircraft a,TeamSpec spec=null)
            => JumpHeightSafe(a,DropMode(a,spec),out _);
        internal static void DropLimits(Aircraft a,TeamSpec spec,out float altitude,out float speed)
        {
            altitude=MinimumJumpHeight(DropMode(a,spec));
            speed=float.PositiveInfinity;
        }
        internal static string DropEnvelope(Aircraft a,TeamSpec spec)
        {
            return a!=null&&KarTransport.Is(a.definition)?KarTransport.StopMessage:
                "Minimum jump height "+Mathf.CeilToInt(MinimumJumpHeight(DropMode(a,spec)))+" m AGL. No speed limit.";
        }
        internal static string Execute(Aircraft carrier,byte action)
        {
            string result=ExecuteCore(carrier,action);
            if(carrier!=null&&carrier.IsServer&&MissionManager.IsRunning&&Supported(carrier.definition)&&
                TransportControls.IsChoice(action))
                TransportControls.Changed(carrier);
            return result;
        }
        private static string ExecuteCore(Aircraft carrier,byte action)
        {
            if(carrier==null||!carrier.IsServer||!Supported(carrier.definition)||carrier.disabled||!MissionManager.IsRunning)return "Infantry transport requires a supported carrier in an active mission.";
            if(KarTransport.Is(carrier.definition)&&(action==2||action==4||action==10||action==12||action==13||action==15||
                action==16||action==18||action==19||action==Stabo.Action||action>=30&&action<=33))
                return KarTransport.GroundOnlyMessage;
            if(PrimroseCompatibility.Is(carrier.definition)&&(action==0||action==1||action==3||action==14||action==12||action==13||action==16||action==18||action==19||action==20||action==21||action>=30&&action<=33))return "P220 supports airborne internal-bay payload release only; no ground unload, pickup or ropes.";
            if(action==Stabo.Action)return Stabo.Request(carrier);
            if(action==FieldCabin.UnloadAction)return FieldCabin.Request(carrier);
            if(action==FieldCabin.UnloadOneAction)return FieldCabin.Request(carrier,false);
            if(action==10)return ToggleAirdropMode(carrier);
            if(action==37)return InfantryManifest.Release(carrier,Insertion.Auto);
            if(action==20)return TransportReadiness.Toggle(carrier);
            if(action>=30&&action<=33)return DoorRouting.Cycle(carrier,(DoorOperation)(action-30));
            if(action==21)return CSAR.Dropoff(carrier);
            if(action==19){if(HelicopterTransport.Super(carrier.definition)&&(CargoBayOccupancy.Doors(carrier)&6)==0)return "Clear the Super Ibis missile bay to open side doors.";if(DoorRouting.RearRampOnly(carrier.definition))return "Manual side doors unavailable for this rear-ramp transport.";bool open=!IbisDoors.Manual(carrier);if(!open&&PhysicalRopes.Deployed(carrier))return "Release the occupied insertion operation before closing side doors.";IbisDoors.SetManual(carrier,open);return "Side doors "+(open?"held open.":"manual hold released.");}
            if(action==18)return PhysicalRopes.Release(carrier);
            if(action==17){bool hot=!HotDrop(carrier);hotDrops[carrier.persistentID.Id]=hot;return hot?"Hot drop enabled for the next unload.":"Hot drop disabled.";}
            if(action==12||action==13||action==16)return InfantryManifest.Release(carrier,Insertion.Rope);
            if(action==1||action==3||action==14)return InfantryManifest.Release(carrier,Insertion.Ground);
            if(action==2||action==4||action==15)return InfantryManifest.Release(carrier,Insertion.Parachute);
            if(action==7)
            {
                doorOpen[carrier.persistentID.Id]=true;
                nextForcedCloseRetry.Remove(carrier.persistentID.Id);
                OpenDoors(carrier);
                return "Cargo doors held open.";
            }
            if(action==11)
            {
                bool busy=Squad.Live.Any(s=>s!=null&&s.CarrierId==carrier.persistentID.Id&&
                    (s.Mode==SquadMode.Deploying||s.Mode==SquadMode.Boarding||
                     s.Mode==SquadMode.Paradropping&&s.Flight!=null&&s.Flight.Waiting>0));
                if(busy||FieldCabin.RampBusy(carrier))return "Cannot close cargo bay while it is in use.";
                doorOpen[carrier.persistentID.Id]=false;
                automaticDoors.Remove(carrier.persistentID.Id);
                nextForcedCloseRetry[carrier.persistentID.Id]=Time.unscaledTime+3f;
                bool found=CloseDoors(carrier);
                return found?"Closing cargo doors.":"No cargo doors can be closed on this aircraft.";
            }
            if(action==0)
            {
                if(FieldCabin.BlocksTroopRamp(carrier))return FieldCabin.BlockedTroopRampMessage;
                if(!GroundSafe(carrier))
                {
                    if(Stabo.Supported(carrier)&&carrier.rb!=null&&!carrier.IsLanded())
                        return Stabo.Request(carrier,allowSetDown:false);
                    return "Land and stay below "+TransportPolicy.GroundSpeed+" m/s within "+TransportPolicy.PickupRadius+" metres of a friendly squad.";
                }
                if(Squad.Live.Any(s=>s.Mode==SquadMode.Deploying&&s.CarrierId==carrier.persistentID.Id&&!s.Deployment.AirframeClear))return "Wait until unloading clears the aircraft before picking up infantry.";
                int rescued=CSAR.Begin(carrier);int started=0,nearby=0,full=0,entrance=0;
                foreach(var team in Nearby(carrier))
                {
                    nearby++;
                    if(SeatsUsed(carrier)+team.AliveCount*Motorbikes.Stride(team.Spec)>CargoBayOccupancy.MaxInfantry(carrier,CargoBayOccupancy.ForLoadout(carrier))){full++;continue;}
                    if(!Embark.Begin(team,carrier)){entrance++;continue;}
                    started++;
                    if(!Plugin.PickupAllNearby.Value)break;
                }
                if(rescued>0)return "Rescued pilots boarding. Return them to a friendly base.";
                if(started==0)
                {
                    if(nearby==0)return "No friendly troops within "+TransportPolicy.PickupRadius+" m.";
                    if(full==nearby)return "Too few seats for the troops waiting to board.";
                    if(entrance>0)return "Troops can't reach the door. Reposition for pickup.";
                    return "Troops unable to board. Check your position and available seats.";
                }
                return (started==1?"Squad boarding.":$"{started} squads boarding.")+" Stay on the ground.";
            }
            return "Unknown infantry order.";
        }
        private static bool DoorsInUse(Aircraft carrier)
        {
            if(FieldCabin.RampBusy(carrier))return true;
            // A completed pickup becomes SquadMode.Carried, and no longer needs
            // an open door. Ground unload may close once ALL members have left
            // the airframe; guards can continue covering outside the aircraft.
            uint id=carrier.persistentID.Id;
            if(CSAR.Passengers.Any(p=>p.Carrier==carrier&&p.Phase!=3&&p.Phase!=4))return true;
            foreach(var s in Squad.Live)
            {
                if(s==null||s.Vehicle==null||s.Vehicle.disabled||s.CarrierId!=id)continue;
                if(s.Mode==SquadMode.Boarding&&s.Boarding!=null&&(s.Boarding.Portals==null||s.Boarding.Portals.Contains(0)))return true;
                if(s.Mode==SquadMode.Deploying&&s.Deployment!=null&&s.Deployment.Portal==0&&!s.Deployment.AirframeClear)return true;
                if(s.Mode==SquadMode.Paradropping&&s.Flight!=null&&
                    (s.Flight.RopeMode?PhysicalRopes.UsesRamp(carrier)&&(s.Flight.Waiting>0||s.Flight.Roping>0):s.Flight.Portal==0&&s.Flight.Waiting>0))return true;
            }
            return false;
        }
        internal static void Tick()
        {
            if(!MissionManager.IsRunning)
            {
                if(missionWasRunning)
                {
                    // Aircraft IDs, airdrop slots and pending batches belong to
                    // the OLD mission. Clear them only on the scene boundary.
                    doorOpen.Clear();automaticDoors.Clear();nextForcedCloseRetry.Clear();airdropPatterns.Clear();hotDrops.Clear();CabinDefense.Reset();IbisDoors.Reset();FastRope.Reset();
                    dropCounters.Clear();dropExpires.Clear();payloadMass.Clear();
                    nextDoorHold=0f;nextMass=0f;warnedDoorFallbacks.Clear();massCarriers.Clear();desiredMass.Clear();massKeys.Clear();carrierKeys.Clear();
                    UnloadBatches.Reset();AirDrop.ResetSessions();DoorRouting.Reset();TransportReadiness.Reset();TransportControls.Clear();DeploymentGeometry.Reset();
                    NavigationPolicy.Reset();CombatSafety.Reset();NativeContacts.Reset();ReconGSR.Reset();LocalPaths.Reset();NavigationProfiling.Reset();MortarFireControl.Reset();MortarSupply.Reset();SquadSupply.Reset();RegroupRecovery.Reset();PayloadBalance.Reset();CargoSelectionRefresh.Reset();CSAR.ResetHandover();CSAR.ClearExternal();RocketFireControl.Reset();NearbyGroundThreats.Reset();Embark.ResetTraffic();NativeCargoRetry.Reset();CargoReceipt.Reset();
                    CrashEjection.Reset();CombatIdleBudget.Reset();IdleMaintenance.ResetCounters();InfantryDiagnostics.Reset();TargetReservations.Reset();
                }
                missionWasRunning=false;return;
            }
            missionWasRunning=true;
            CabinDefense.Tick();
            NativeCargoRetry.Tick();
            if(NetworkManagerNuclearOption.i.Server.Active)IndirectFire.Tick();
            // Critical-damage passenger checks share a cooldown per aircraft.
            // Never scan the whole scene: only inspect carriers holding squads.
            foreach(var squad in Squad.Live)
            {
                if(squad==null||!squad.Server||squad.Vehicle.disabled||squad.Mode!=SquadMode.Carried)continue;
                Unit carrierUnit;
                if(new PersistentID{Id=squad.CarrierId}.TryGetUnit(out carrierUnit))
                    CrashEjection.Check(carrierUnit as Aircraft);
            }
            if(Time.unscaledTime>=nextMass){nextMass=Time.unscaledTime+1;UpdateMasses();RecoveredCargo.Sync();FieldCargoWeapon.SyncLocal();}
            if((doorOpen.Count==0&&automaticDoors.Count==0)||Time.unscaledTime<nextDoorHold)return;
            nextDoorHold=Time.unscaledTime+.35f;
            // Touch only aircraft with an active session or a deliberate manual
            // command. Do not search all aircraft every render frame.
            var ids=new HashSet<uint>(doorOpen.Keys);
            ids.UnionWith(automaticDoors.Keys);
            foreach(uint id in ids)
            {
                Unit unit;
                if(!new PersistentID{Id=id}.TryGetUnit(out unit))
                {doorOpen.Remove(id);automaticDoors.Remove(id);nextForcedCloseRetry.Remove(id);continue;}
                var aircraft=unit as Aircraft;
                if(aircraft==null||aircraft.disabled)
                {doorOpen.Remove(id);automaticDoors.Remove(id);nextForcedCloseRetry.Remove(id);continue;}
                if(!Supported(aircraft.definition)||!aircraft.IsServer)continue;

                bool forced;
                bool manual=doorOpen.TryGetValue(id,out forced);
                bool busy=DoorsInUse(aircraft);
                if(busy)automaticDoors[id]=Time.unscaledTime;
                if(manual&&forced)
                {HoldDeploymentDoors(Dismount.RampDoors(aircraft));continue;}
                if(busy)
                {HoldDeploymentDoors(Dismount.RampDoors(aircraft));continue;}

                float lastActive;
                if(!manual&&automaticDoors.TryGetValue(id,out lastActive)&&
                   Time.unscaledTime-lastActive<DoorIdleGraceSeconds)
                {HoldDeploymentDoors(Dismount.RampDoors(aircraft));continue;}

                // Idle automatic session: request native close once and remove
                // it. An explicit FORCE CLOSE is retried at a low frequency;
                // repeated CloseDoor calls can restart the native animation.
                if(!manual)automaticDoors.Remove(id);
                else
                {
                    float retry;
                    if(nextForcedCloseRetry.TryGetValue(id,out retry)&&Time.unscaledTime<retry)continue;
                    nextForcedCloseRetry[id]=Time.unscaledTime+3f;
                }
                bool found=CloseDoors(aircraft);
                if(!manual)
                    Plugin.Log.LogInfo("Automatic infantry cargo-door release after boarding/deployment: carrier="+id+
                        (found?", native close requested.":", no native door found."));
            }
        }
        internal static Vector3 BayPosition(Aircraft a)
        {
            foreach(var set in a.weaponManager.hardpointSets)
                if(set.hardpoints.Count>0&&set.weaponOptions.Any(m=>m!=null&&(m.Cargo||m.Troops)))return set.hardpoints[0].transform.position;
            return a.transform.TransformPoint(new Vector3(0,-.5f,-2));
        }
        internal static Vector3 DropPosition(Aircraft a,bool airborne,int slot)
        {
            if(FieldCabin.BlocksTroopRamp(a))throw new InvalidOperationException(FieldCabin.BlockedTroopRampMessage);
            // Rear-only placement, independent of cargo animation/push forces.
            // Ibis needs extra rear and lateral clearance; Tarantula keeps its spacious bay.
            bool ibis=IsIbis(a.definition);
            float rear=KarTransport.Is(a.definition)?a.definition.length*.5f+8f:Mathf.Max(a.definition.length*.75f+(ibis?9f:7f),ibis?16f:21f);
            Vector3 pos=a.transform.position-a.transform.forward*(rear+(slot/2)*4.2f);
            pos+=a.transform.right*((slot%2==0?-1:1)*(ibis?4.8f:5.5f));
            if(airborne)return pos-Vector3.up*3;
            // Avoid deploying inside a parked structure or steep slope. Try a few rearward staging areas.
            for(int attempt=0;attempt<6;attempt++)
            {
                Vector3 candidate=pos-a.transform.forward*(attempt*3.5f);
                RaycastHit hit;
                if(!Physics.Raycast(candidate+Vector3.up*10,Vector3.down,out hit,50,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore))continue;
                if(hit.normal.y<.7f||hit.point.y<Datum.LocalSeaY-.05f)continue;
                candidate.y=hit.point.y+Plugin.GroundHeight.Value;
                if(Physics.CheckSphere(candidate+Vector3.up*1.25f,.7f,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore))continue;
                // Reserve staging space occupied by deployed/assembling squads as well as scenery.
                // Mixed survivor/fresh releases have independent slot counters.
                if(Squad.Live.Any(s=>s!=null&&!s.Vehicle.disabled&&(s.Mode==SquadMode.Ground||s.Mode==SquadMode.Deploying)&&Mathf.Abs(s.transform.position.y-candidate.y)<3f&&new Vector2(s.transform.position.x-candidate.x,s.transform.position.z-candidate.z).sqrMagnitude<42.25f))continue;
                if(Dismount.Enabled(a)&&!Dismount.ClearAssemblyPaths(a,candidate,8))continue;
                return candidate;
            }
            throw new InvalidOperationException("No clear, level unloading location behind "+a.definition.unitName+". Reposition the aircraft.");
        }
        // The AI's inbound ramp uses the same idle timeout as a normal unload.
        // On a go-around or a handoff, the pilot simply stops refreshing it.
        internal static bool RampDenied(Aircraft a)=>doorOpen.TryGetValue(a.persistentID.Id,out var open)&&!open;
        internal static void PrepareDropRamp(Aircraft a)
        {
            uint id=a.persistentID.Id;
            if(doorOpen.ContainsKey(id))return;
            if(!automaticDoors.ContainsKey(id))OpenDoors(a);
            else automaticDoors[id]=Time.unscaledTime;
        }

        internal static void OpenDoors(Aircraft a)
        {
            if(a==null||a.disabled||a.weaponManager==null)return;
            uint id=a.persistentID.Id;
            // A fresh legitimate embark/deploy request supersedes a previous
            // manual FORCE CLOSE, but must NOT create a permanent FORCE OPEN.
            bool forced;
            if(doorOpen.TryGetValue(id,out forced)&&!forced)
            {doorOpen.Remove(id);nextForcedCloseRetry.Remove(id);}
            automaticDoors[id]=Time.unscaledTime;
            foreach(var set in a.weaponManager.hardpointSets)
                if(set!=null&&set.weaponOptions!=null&&set.hardpoints!=null&&
                   set.weaponOptions.Any(m=>m!=null&&(m.Cargo||m.Troops)))
                    foreach(var h in set.hardpoints)
                    {
                        if(h==null)continue;
                        try{h.SpringOpenBayDoors();}
                        catch(Exception ex)
                        {
                            // Damaged/native hardpoints must not prevent the
                            // actual aircraft ramp from opening for infantry.
                            if(warnedDoorFallbacks.Add(h.GetHashCode()))
                                Plugin.Log.LogWarning("Cargo hardpoint door open failed: "+ex.Message);
                        }
                    }
            // Some cargo hardpoints have a zero hold duration. Keep the actual ramp's
            // native BayDoor animation open independently of weapon mounting.
            if(Dismount.Supported(a))foreach(var door in Dismount.RampDoors(a))
            {
                if(door==null)continue;
                try{door.OpenDoor(3f);}
                catch(Exception ex)
                {
                    if(warnedDoorFallbacks.Add(door.GetInstanceID()))
                        Plugin.Log.LogWarning("Aircraft ramp open failed: "+ex.Message);
                }
            }
        }
        internal static void HoldDeploymentDoors(BayDoor[] doors)
        {
            // CargoRamp decrements fixedDeltaTime from Update; refresh every render tick.
            // Keep its current opening/open state instead of repeatedly restarting the physical hinge.
            foreach(var door in doors)
            {
                if(door==null)continue;
                var ramp=door as CargoRamp;
                if(ramp!=null)
                {
                    // Preserve the native ramp's opening/closing state machine.
                    // A missing private field must not abort the plugin's Update.
                    try
                    {
                        if(!ramp.enabled||Convert.ToInt32(F.Get<object>(ramp,"rampState"))==2)ramp.OpenDoor(3f);
                        else F.Set(ramp,"openTimer",3f);
                    }
                    catch(Exception ex)
                    {
                        if(warnedDoorFallbacks.Add(ramp.GetInstanceID()))
                            Plugin.Log.LogWarning("Ramp hold unavailable (falling back to native OpenDoor): "+ex.Message);
                        try{ramp.OpenDoor(3f);}catch(Exception){}
                    }
                }
                else
                {
                    try{door.OpenDoor(3f);}catch(Exception ex)
                    {if(warnedDoorFallbacks.Add(door.GetInstanceID()))Plugin.Log.LogWarning("Native door hold failed: "+ex.Message);}
                }
            }
        }
        private static bool CloseDoors(Aircraft a)
        {
            // The physical cargo ramp is not guaranteed to be listed on a
            // weapon hardpoint. Include both native ramp and hardpoint doors.
            var doors=new HashSet<BayDoor>();
            foreach(var door in Dismount.RampDoors(a))if(door!=null)doors.Add(door);
            foreach(var set in a.weaponManager.hardpointSets)
                if(set.weaponOptions.Any(m=>m!=null&&(m.Cargo||m.Troops)))
                    foreach(var h in set.hardpoints)if(h!=null&&h.bayDoors!=null)
                        foreach(var door in h.bayDoors)if(door!=null)doors.Add(door);
            foreach(var door in doors)
            {
                // A native close method, if provided, must own the state
                // machine. Only use timer expiry as a fallback.
                var method=door.GetType().GetMethod("CloseDoor",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic,null,Type.EmptyTypes,null);
                if(method!=null)
                {
                    try{method.Invoke(door,null);continue;}
                    catch(Exception error)
                    {
                        if(warnedDoorFallbacks.Add(door.GetInstanceID()))
                            Plugin.Log.LogWarning("Cargo bay native close call failed: "+error.Message);
                    }
                }
                try{F.Set(door,"openTimer",0f);}
                catch(Exception error)
                {
                    if(warnedDoorFallbacks.Add(door.GetInstanceID()))
                        Plugin.Log.LogWarning("Cargo bay close timer unavailable: "+error.Message);
                }
            }
            return doors.Count>0;
        }
        internal static void UpdateMasses()
        {
            if(Squad.Live.Count==0&&CSAR.PassengerCount==0&&payloadMass.Count==0&&massCarriers.Count==0)return;
            var desired=desiredMass;desired.Clear();
            foreach(var s in Squad.Live)
            {
                if(s==null||s.Vehicle.disabled)continue;
                int inside=Inside(s);if(s.Mode==SquadMode.Carried)inside=Mathf.Max(0,inside-FieldOperators.Count(s));
                if(s.Mode==SquadMode.ExternalLift)inside=s.AliveCount;
                if(inside==0||!new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit))continue;
                var a=unit as Aircraft;if(a==null||a.disabled)continue;TrackCarrier(a);
                float mass;desired.TryGetValue(a,out mass);desired[a]=mass+inside*SupportTeams.CarriedMemberMass(s);
            }
            if(CSAR.PassengerCount>0)foreach(var p in CSAR.Passengers)if(p.Pilot!=null&&!p.Pilot.disabled&&p.Carrier!=null&&!p.Carrier.disabled&&(p.Phase==3||p.Phase==4)){TrackCarrier(p.Carrier);float mass;desired.TryGetValue(p.Carrier,out mass);desired[p.Carrier]=mass+95f;}
            foreach(var load in FieldCabin.Payload())
            {
                TrackCarrier(load.Carrier);
                desired.TryGetValue(load.Carrier,out float priorMass);
                desired[load.Carrier]=priorMass+load.Mass;
            }
            massKeys.Clear();foreach(var a in payloadMass.Keys)massKeys.Add(a);
            foreach(var a in desired.Keys)if(!payloadMass.ContainsKey(a))massKeys.Add(a);
            foreach(var a in massKeys)
            {
                if(a==null){payloadMass.Remove(a);continue;}
                float oldMass,newMass;payloadMass.TryGetValue(a,out oldMass);desired.TryGetValue(a,out newMass);
                var payloadPart=PayloadStructure.For(a);
                if(payloadPart!=null&&payloadPart.rb!=null&&Mathf.Abs(oldMass-newMass)>.1f)
                    payloadPart.ModifyMass(newMass-oldMass);
                if(newMass==0)payloadMass.Remove(a);else payloadMass[a]=newMass;
            }
            // Cargo attachment and active passengers register just the carriers
            // needing COM updates. A final empty pass restores the native COM.
            carrierKeys.Clear();foreach(var a in massCarriers)carrierKeys.Add(a);
            foreach(var carrier in carrierKeys)
            {
                if(carrier==null||carrier.disabled){massCarriers.Remove(carrier);continue;}
                var fresh=Fresh(carrier);bool occupied=desired.ContainsKey(carrier);
                PayloadBalance.Apply(carrier,fresh,occupied);
                if(fresh.Length==0&&!occupied)massCarriers.Remove(carrier);
            }
        }
    }
    internal sealed class TransportUI : MonoBehaviour
    {
        private static TransportUI instance;
        private void Awake(){instance=this;}
        internal static bool IsOpen=>instance!=null&&instance.open&&instance.view!=null&&instance.view.Root.activeInHierarchy;
        internal static void CloseMenu(){if(instance!=null)instance.Close();}
        private bool open;
        private NativeTransportView view;
        private float nextRefresh;
        private static string notice="";
        private static float until;
        private static Aircraft noticeCarrier;
        private static bool cockpitNotice, cockpitNoticePending;
        private static readonly CursorFlags ownCursor=(CursorFlags)(1<<20);
        internal static int NoticeRevision{get;private set;}
        internal static string RecentNotice=>Time.unscaledTime<until&&(!cockpitNotice||MenuFlightSafety.Local(noticeCarrier))?notice:null;
        internal static void Notice(string text)=>SetNotice(text,null,false);
        private static void SetNotice(string text,Aircraft carrier,bool cockpit)
        {
            NoticeRevision++;
            notice=text;
            noticeCarrier=carrier;
            cockpitNotice=cockpitNoticePending=cockpit;
            until=Time.unscaledTime+(cockpit?6f:9f);
            Plugin.Log.LogInfo(text);
        }
        internal static void NoticeFor(Aircraft carrier,string message)
        {
            if(carrier==null||string.IsNullOrWhiteSpace(message))return;
            if(!MenuFlightSafety.Local(carrier)){SquadNet.SendAircraftNotice(carrier,message);return;}
            if(cockpitNotice&&noticeCarrier==carrier&&notice==message&&Time.unscaledTime<until)return;
            SetNotice(message,carrier,true);
        }
        private static void ShowCockpitNotice()
        {
            if(!cockpitNoticePending)return;
            if(Time.unscaledTime>=until||!MenuFlightSafety.Local(noticeCarrier))
            {
                cockpitNoticePending=false;
                return;
            }
            if(MenuFlightSafety.Blocked||DynamicMap.mapMaximized||CameraStateManager.cameraMode!=CameraMode.cockpit)return;
            var report=AircraftActionsReport.i;
            if(report==null||!report.isActiveAndEnabled||F.Get<Aircraft>(report,"aircraft")!=noticeCarrier)return;
            report.ReportText(notice,4f);
            cockpitNoticePending=false;
        }
        internal static void CloseCursor(){CursorManager.SetFlag(ownCursor,false);}
        private void Close(){MenuFlightSafety.ArmFireRelease();open=false;if(view!=null)view.Root.SetActive(false);CloseCursor();}
        private void OnDestroy(){Close();if(view!=null)view.Destroy();}
        private void Request(int action)
        {
            if(!GameManager.GetLocalAircraft(out var aircraft)||aircraft==null)return;
            if(!Transport.Supported(aircraft.definition)){NoticeFor(aircraft,"This aircraft has no troop transport controls.");return;}
            nextRefresh=0;
            if(action==34)ParachutePlan.Cycle(aircraft);
            else if(action==35){Close();ParachutePlan.Mark(aircraft);}
            else if(action==36){var p=ParachutePlan.For(aircraft);ParachutePlan.Request(aircraft,p.Mode,false,default(GlobalPosition));}
            else SquadNet.Request(aircraft,(byte)action);
        }
        internal static bool Policy(out Player player,out bool current)
        {
            current=false;if(!GameManager.GetLocalPlayer<Player>(out player)||player==null||player.HQ==null)return false;
            bool any=false,all=true;
            foreach(var squad in Squad.Live)if(squad!=null&&squad.Initialized&&!squad.Vehicle.disabled&&SquadOwnership.CanCommand(squad,player)){any=true;all&=squad.AutonomousObjectives;}
            current=any?all:NavigationPolicy.For(player.HQ);return true;
        }
        internal static bool OffersHold(Player player,bool current)
        {
            if(current)return true;
            // Map-only policy can still have live manual moves. In that state
            // this existing control must stop them, rather than enable AI.
            foreach(var s in Squad.Live)
                if(s!=null&&s.Initialized&&!s.Vehicle.disabled&&SquadOwnership.CanCommand(s,player)&&
                   (s.HasDestination||s.HasPendingManualOrder||s.BlockedRetryAt>0))return true;
            return false;
        }
        internal static void ToggleNavigationPolicy()
        {
            if(Policy(out var player,out bool current))SquadNet.RequestNavigation(!OffersHold(player,current));
        }
        private void ToggleNavigation(){ToggleNavigationPolicy();nextRefresh=0;}
        private void Update()
        {
            if(!MissionManager.IsRunning){if(cockpitNotice){until=0;cockpitNoticePending=false;noticeCarrier=null;}Close();if(view!=null)view.Toast.SetActive(false);return;}
            Aircraft ropeCarrier;if(GameManager.GetLocalAircraft(out ropeCarrier)&&ropeCarrier!=null)FastRope.Warn(ropeCarrier);
            bool acceptsKeys=!InfantryCargoPanel.IsOpen&&!NuclearOption.MissionEditorScripts.InputFieldChecker.InsideInputField&&!NativeInfantryPage.TextEntryFocused;
            if(acceptsKeys&&Plugin.AutoDeployShortcut.Value.IsDown()){Request(37);return;}
            if(acceptsKeys&&Plugin.PickupShortcut.Value.IsDown()){Request(0);return;}
            if(acceptsKeys&&Input.GetKeyDown(Plugin.TransportKey.Value))
            {
                if(open){Close();return;}
                open=true;SquadCommandUI.CloseMenu();CursorManager.SetFlag(ownCursor,true);nextRefresh=0;
            }
            if(open&&Input.GetKeyDown(KeyCode.Escape)){Close();return;}
            ShowCockpitNotice();
            bool showToast=!open&&!cockpitNotice&&Time.unscaledTime<until;
            if(!open&&!showToast){if(view!=null){view.Root.SetActive(false);view.Toast.SetActive(false);}return;}
            if(view==null||view.CanvasObject==null)
            {
                try{view=NativeTransportView.Build(transform,ToggleNavigation,Request,Close);}
                catch(Exception error){Plugin.Log.LogWarning("Infantry menu unavailable: "+error.Message);Close();until=0;return;}
            }
            view.Root.SetActive(open);view.Toast.SetActive(showToast);view.ToastText.text=showToast?notice:"";
            if(!open||Time.unscaledTime<nextRefresh)return;
            nextRefresh=Time.unscaledTime+.25f;
            bool allowed=Policy(out var player,out bool current);
            view.RefreshPolicy(allowed,current,allowed&&OffersHold(player,current));
            string hint=view.RefreshTransport(GameManager.GetLocalAircraft(out var aircraft)?aircraft:null);
            view.Message.text=RecentNotice??hint;
        }
    }
}
