using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        sealed class SupplyFlight
        {
            internal Player Customer;
            internal FactionHQ Side;
            internal Squad Team;
            internal Freight Fit;
            internal GlobalPosition Point;
            internal uint ID;
            internal WeaponStation Store;
            internal bool Landing,VehicleDrop;
            // A multi-canopy vehicle needs significantly longer to slow down
            // than a small supply container. Keep release above the full
            // deployment envelope, including the roll out along the ramp.
            internal float DropHeight=>VehicleDrop?330f:Fit.Plane?200f:100f;
            internal InfantryTransportPilotState Arrival;
            internal UnitCargo Bay;
            internal CarriedUnit RampItem;
            internal Vector3 DropAxis,HoldOffset,LoadOffset,ExitLocal;
            internal float RollTime,CanopyDrift;
            internal int RampDrops;
            internal float FollowAt;
            internal bool Frozen;
            internal readonly List<WeaponStation> Stations=new();
            internal readonly List<Unit> Falling=new();
            internal readonly HashSet<uint> Gliders=new();
            internal int Loaded,Remaining,Delivered,Lost;
            internal int Pallets,PalletDrones;
            internal float Start,NextProfile,NextLaunch,Altitude,Cruise,ReportAt,ClearTime,Dispatched;
            internal float LastProgress,BestRange=float.PositiveInfinity;
            internal bool Approach,Releasing,Airborne,Return,Failed,Reposition,HoverDrop;
            internal GlobalPosition RunIn;
            internal string LastState,ReleaseReport;
            internal Vector3 Run;
            internal PilotBaseState State;
        }
        static readonly Dictionary<Aircraft,SupplyFlight> supplyJobs=new();
        static readonly List<Aircraft> supplyTick=new();
        static float nextFreightSweep;
        static void ClearSupplies()
        {
            supplyOffers.Clear();supplyJobs.Clear();supplyTick.Clear();SupplyRows.Clear();
            supplyQuery=supplyQuote=0;SupplyStatus=null;nextFreightSweep=0;
            ClearCargoState();VcsCommand.ResetCargoMenu();
        }
        // Preserve the player's recon cargo until its requested release point.
        [HarmonyPatch(typeof(AIReconStore),nameof(AIReconStore.Consider))]
        static class AssignedRecon
        {
            static bool Prefix(Aircraft __0)=>!__0||!supplyJobs.ContainsKey(__0);
        }
        // A pallet leaving the ramp is only the first step. Credit each
        // pallet after its last native drone has actually launched.
        [HarmonyPatch(typeof(ReconDrones),nameof(ReconDrones.Launch))]
        static class ReconReleased
        {
            static void Postfix(Aircraft __0,DroneReleaseStyle __4,bool __result)
            {
                if(!__result||!__0||supplyJobs.Count==0||!supplyJobs.TryGetValue(__0,out var job))return;
                if(__4!=DroneReleaseStyle.Pallet)job.Delivered++;
                else if(++job.PalletDrones%DronePallet.Capacity==0)job.Delivered++;
            }
        }
        // Observe native cargo. Never spawn the released object a second time.
        [HarmonyPatch(typeof(Spawner),"SpawnUnit",new[]{typeof(UnitDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Player)})]
        static class CargoSeparation
        {
            static void Postfix(Unit __4,Unit __result)
            {
                if(supplyJobs.Count==0||!__result||!(__4 is Aircraft a)||!a||
                    !supplyJobs.TryGetValue(a,out var job)||!job.Releasing||job.Return)return;
                if(!job.Falling.Contains(__result))job.Falling.Add(__result);
            }
        }
        [HarmonyPatch(typeof(SupplyGlideFlight),nameof(SupplyGlideFlight.Initialize))]
        static class GlideOffRail
        {
            static void Postfix(SupplyGlideFlight __instance)
            {
                if(supplyJobs.Count!=0&&__instance.Round&&__instance.Round.IsServer&&__instance.Carrier&&
                   supplyJobs.TryGetValue(__instance.Carrier,out var job))job.Gliders.Add(__instance.Id);
            }
        }
        [HarmonyPatch(typeof(SupplyGlideDelivery),"FollowDeliveredCache")]
        static class GlideConfirmed
        {
            static void Postfix(uint __0)
            {
                if(supplyJobs.Count==0)return;
                foreach(var job in supplyJobs.Values)
                    if(job.Gliders.Remove(__0)){job.Delivered++;break;}
            }
        }
        [HarmonyPatch(typeof(SupplyGlideDelivery),nameof(SupplyGlideDelivery.Complete))]
        static class GlideFinished
        {
            static void Prefix(SupplyGlideFlight __0,out uint __state)=>__state=__0&&__0.Round?__0.Id:0;
            static void Postfix(uint __state)
            {
                if(__state==0||supplyJobs.Count==0)return;
                foreach(var job in supplyJobs.Values)
                    if(job.Gliders.Remove(__state)){job.Lost++;break;}
            }
        }
        static void CargoTouchdown(SupplyFlight job)
        {
            for(int i=job.Falling.Count-1;i>=0;i--)
            {
                var item=job.Falling[i];
                if(!item||item.disabled)job.Lost++;
                else if(item.rb&&Mathf.Abs(item.rb.linearVelocity.y)>2)continue;
                else if(!Physics.Raycast(item.transform.position+Vector3.up,Vector3.down,8,
                    PhysicsLayers.StaticsMask|PhysicsLayers.WaterMask,QueryTriggerInteraction.Ignore))continue;
                else job.Delivered++;
                job.Falling.RemoveAt(i);
            }
        }
        static void RecallCargoAircraft(Aircraft a,bool unloaded=false)
        {
            if(!a||!a.IsServer||a.Player||a.disabled||a.HasEjected()||a.pilots==null)return;
            foreach(var pilot in a.pilots)
            {
                if(!pilot||pilot.aircraft!=a)continue;
                var home=AIAircraftPolicy.FixedWing(a)?(PilotBaseState)F.Get<AIPilotLandingState>(pilot,"AILandingState"):
                    F.Get<AIHeloLandingState>(pilot,"AIHeloLandingState");
                if(!a.IsLanded())
                {
                    if(home!=null)pilot.SwitchState(home);
                }
                else if(unloaded&&!AIAircraftPolicy.FixedWing(a)&&Transport.SeatsUsed(a)==0&&
                        F.Get<AIHeloTakeoffState>(pilot,"AIHeloTakeoffState") is AIHeloTakeoffState takeoff)
                {
                    // A helicopter that unloaded on the ground needs a takeoff
                    // transition. The supply landing state can otherwise keep
                    // calling DeployCargo on an empty ramp.
                    a.NetworkIgnition=true;
                    pilot.SwitchState(takeoff);
                }
                break;
            }
        }
        static void CloseCargo(Aircraft a,SupplyFlight job,string reason)
        {
            supplyJobs.Remove(a);
            if(Reachable(job.Customer))SendCargoState(a,job,reason,true);
            if(!job.Return){EndCargoHover(a,job);RecallCargoAircraft(a);}
        }
        static bool BindCargo(Aircraft a,SupplyFlight job)
        {
            if(job.Loaded>0)return true;
            if(a.weaponStations==null)return false;
            job.Stations.Clear();
            foreach(var item in job.Fit.Lines)
            {
                bool found=false;
                foreach(var station in a.weaponStations)
                {
                    if(station==null||station.WeaponInfo!=item.Mount.info||station.GetAmmoTotal()<=0)continue;
                    found=true;
                    if(!job.Stations.Contains(station))job.Stations.Add(station);
                }
                if(!found)return false;
            }
            // Native stations can merge several pylons or expose separate
            // stations for matches. Only the complete manifest ends a sortie.
            foreach(var station in job.Stations)
            {
                int count=station.GetAmmoTotal();
                job.Loaded+=count;
                if(station.WeaponInfo==ReconDroneRack.PalletMount?.info)job.Pallets+=count;
            }
            job.Remaining=job.Loaded;
            return job.Loaded>0;
        }
        delegate bool FindExit(UnitCargo bay,out CarriedUnit load);
        static readonly FindExit NextAtRamp=AccessTools.MethodDelegate<FindExit>(
            AccessTools.Method(typeof(UnitCargo),"TryGetNextCarriedUnit"));
        // The game releases the item nearest the ramp, which may differ from
        // the manifest order. Never bypass it or respawn cargo on the client.
        static bool FrontBlocked(Aircraft a,SupplyFlight job,UnitCargo bay,bool transit)
        {
            // UnitCargo can span a single native station or separate stations
            // sharing WeaponInfo. Only the rear unit can leave on this ramp.
            if(!Transport.IsIbis(a.definition)&&a.definition.jsonKey!="QuadVTOL1")return false;
            static string Anchor(UnitCargo hold)=>F.Get<Hardpoint>(hold,"hardpoint")?.transform?.name;
            string name=Anchor(bay);
            if(name!="cargoBayMount_F"&&name!="cargoBayFrontMount")return false;
            foreach(var station in job.Stations)
            {
                if(!station.Cargo)continue;
                foreach(var mounted in station.Weapons)
                {
                    if(!(mounted is UnitCargo other)||!other||other==bay||!other.IsAttached())continue;
                    var rear=Anchor(other);
                    if((rear=="cargoBayMount_R"||rear=="cargoBayRearMount")&&
                        (other.GetAmmoLoaded()>0||transit&&IsUnloading(other)))return true;
                }
            }
            return false;
        }
        static int DeliveryOrder(Aircraft a,SupplyFlight job,WeaponStation station,out UnitCargo bay)
        {
            bay=null;
            if(SupplyGlideStore.IsStore(station.WeaponInfo))return 0;
            if(ReconDroneRack.IsStore(station.WeaponInfo))return 1;
            if(station.Cargo)
            {
                foreach(var mounted in station.Weapons)
                {
                    if(!(mounted is UnitCargo candidate)||!candidate||candidate.GetAmmoLoaded()<=0||
                       !candidate.IsAttached()||!NextAtRamp(candidate,out var item)||!item||FrontBlocked(a,job,candidate,false))continue;
                    if(!bay)bay=candidate;
                    if(!job.Landing&&HasCargoChute(item.GetDefinition())){bay=candidate;return 2;}
                }
                return bay?3:4;
            }
            foreach(var fit in job.Fit.Lines)
                if(fit.Mount.info==station.WeaponInfo&&fit.RequiresLanding)return 3;
            return 2;
        }
        static void SelectCargo(Aircraft a,SupplyFlight job)
        {
            int left=0;
            foreach(var station in job.Stations)left+=station.GetAmmoTotal();
            if(left==job.Remaining&&job.Store!=null&&job.Store.GetAmmoTotal()>0)return;
            if(left<job.Remaining)
            {
                job.NextLaunch=Time.time+.35f;job.LastProgress=Time.time;
                job.BestRange=float.PositiveInfinity;
            }
            WeaponStation next=null;int priority=4;
            job.Bay=null;
            foreach(var station in job.Stations)
            {
                if(station.GetAmmoTotal()<=0)continue;
                int order=DeliveryOrder(a,job,station,out var bay);
                if(order<priority){priority=order;next=station;job.Bay=bay;}
            }
            if(next!=job.Store){job.NextProfile=job.Altitude=job.Cruise=0;job.Reposition=false;job.Store=next;}
            job.Remaining=left;
            // Keep the last hover target through roll-out. The game removes
            // the item from the station before it actually clears the ramp.
            if(left==0)return;
            job.VehicleDrop=false;
            if(priority==2&&!job.Landing)
            {
                if(job.Bay&&NextAtRamp(job.Bay,out var exit)&&exit&&exit.GetDefinition() is UnitDefinition def&&def.unitPrefab)
                    job.VehicleDrop=def.unitPrefab.TryGetComponent<GroundVehicle>(out _);
                else if(next!=null)
                    foreach(var weapon in next.Weapons)
                        if(weapon is MountedUnit fixedLoad&&fixedLoad&&fixedLoad.definition&&fixedLoad.definition.unitPrefab&&
                           fixedLoad.definition.unitPrefab.TryGetComponent<GroundVehicle>(out _)){job.VehicleDrop=true;break;}
            }
            if(priority!=3||job.Landing)return;
            // Each bay whose rear unit has no chute must now be emptied on
            // the ground. A ground-only item can never inherit a hover order.
            if(!job.Fit.Land||job.Fit.Plane)
            {job.Failed=true;job.Store=null;return;}
            EndCargoHover(a,job);
            job.Landing=true;job.Point=job.Fit.Landing;job.Approach=false;
            job.BestRange=float.PositiveInfinity;job.LastProgress=Time.time;
        }
        static void FollowCargoMark(Aircraft a,SupplyFlight job)
        {
            if(job.Frozen||job.Fit.Marked||job.Fit.Land||Time.time<job.FollowAt)return;
            job.FollowAt=Time.time+1;
            // 'On me' follows the customer up to the final leg. A marked
            // zone and any surveyed landing pad stay fixed for the sortie.
            if(job.Approach||job.Releasing||job.HoverDrop||job.Reposition||
               job.Airborne&&ParaFlight.Horizontal(job.Point-a.GlobalPosition()).sqrMagnitude<900*900)
            {job.Frozen=true;return;}
            var s=job.Team;
            if(!s||!s.Vehicle||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||
               VcsLink.Controller(s)!=job.Customer)return;
            var here=CargoRequester(s,job.Customer);
            if(ParaFlight.Horizontal(here-job.Point).sqrMagnitude>36&&SquadCommandUI.TryMapGround(here,out var ground))
                job.Point=ground;
        }
        static readonly Func<UnitCargo,bool> IsUnloading=AccessTools.MethodDelegate<Func<UnitCargo,bool>>(
            AccessTools.Method(typeof(UnitCargo),"IsDeploying"));
        static void AdvanceSupplies()
        {
            if(Time.unscaledTime>=nextFreightSweep)
            {
                nextFreightSweep=Time.unscaledTime+8;expired.Clear();
                foreach(var pair in supplyOffers)
                    if(!pair.Key||pair.Value.Expiry<Time.unscaledTime||!pair.Value.Team)expired.Add(pair.Key);
                foreach(var p in expired)supplyOffers.Remove(p);
            }
            if(supplyJobs.Count==0)return;
            supplyTick.Clear();supplyTick.AddRange(supplyJobs.Keys);
            foreach(var a in supplyTick)
            {
                if(!supplyJobs.TryGetValue(a,out var job))continue;
                try
                {
                    if(!Reachable(job.Customer)||job.Customer.HQ!=job.Side)
                    {CloseCargo(a,job,"Cargo flight recalled");continue;}
                    CargoTouchdown(job);
                    if(job.Return)
                    {
                        if(job.Falling.Count+job.Gliders.Count==0||Time.time>job.Dispatched+180)
                            CloseCargo(a,job,job.Lost>0?"Cargo loss reported":job.Delivered>=job.Loaded?"Cargo delivered":"All cargo released");
                        else SendCargoState(a,job,"DESCENDING",false);
                        continue;
                    }
                    if(!a||a.disabled||a.HasEjected()||a.Player||a.NetworkHQ!=job.Side||job.Failed||Time.time>job.Start+1200f)
                    {CloseCargo(a,job,"Cargo flight interrupted");continue;}
                    if(!BindCargo(a,job))
                    {
                        if(Time.time-job.Start>20)CloseCargo(a,job,"Aircraft could not load its cargo");
                        continue;
                    }
                    SelectCargo(a,job);
                    FollowCargoMark(a,job);
                    if(job.Remaining==0)
                    {
                        if(!job.Releasing){CloseCargo(a,job,"Cargo lost in flight");continue;}
                        if(job.ClearTime==0)job.ClearTime=Time.time+3;
                        int expected=job.Pallets*DronePallet.Capacity;
                        if(job.PalletDrones<expected)
                        {
                            // The core rolls out the pallet and deploys its
                            // drones in sequence, with a 24-second deadline.
                            if(Time.time<job.ClearTime+24)
                            {SendCargoState(a,job,$"DRONES {job.PalletDrones}/{expected}",false);continue;}
                            job.Lost+=job.Pallets-job.PalletDrones/DronePallet.Capacity;
                            job.Pallets=0;
                        }
                        // CarriedUnit removes itself from the station at the
                        // start of the exit animation. Wait for the ramp.
                        bool blocking=false;
                        foreach(var station in job.Stations)
                            foreach(var weapon in station.Weapons)
                                if(weapon is UnitCargo cargo&&cargo&&IsUnloading(cargo))blocking=true;
                        if(Time.time<job.ClearTime||blocking&&Time.time<job.ClearTime+30)
                        {SendCargoState(a,job,"UNLOADING",false);continue;}
                        job.Return=true;job.Dispatched=Time.time;
                        EndCargoHover(a,job);RecallCargoAircraft(a,true);continue;
                    }
                    // A hangar issue, unreachable zone or obstructed door must
                    // not hold the requester and the aircraft indefinitely.
                    float toZone=ParaFlight.Horizontal(job.Point-a.GlobalPosition()).magnitude;
                    if(!job.Airborne)
                    {
                        if(Time.time-job.Start>(job.Fit.Plane?240f:105f))
                        {CloseCargo(a,job,"Aircraft could not depart");continue;}
                    }
                    else if(job.BestRange-toZone>20f)
                    {
                        job.LastProgress=Time.time;
                        job.BestRange=toZone;
                    }
                    else if(Time.time-job.LastProgress>(job.Fit.Plane?180f:job.VehicleDrop?145f:100f))
                    {
                        CloseCargo(a,job,job.Remaining<job.Loaded?"Partial delivery • remaining cargo recalled":
                            job.Approach||job.Releasing?"Unable to release cargo":"Unable to reach drop zone");
                        continue;
                    }
                    string status=!job.Airborne?"DEPARTING":job.Reposition?"REPOSITIONING":
                        job.Landing?(a.IsLanded()?"UNLOADING":toZone<800f?"LANDING":"INBOUND"):
                        job.HoverDrop?"AIRDROP":job.Releasing?"RELEASING":
                        job.Approach?"ON FINAL":"INBOUND";
                    SendCargoState(a,job,status,false);
                    if(a.pilots==null)continue;
                    foreach(var pilot in a.pilots)
                    {
                        if(!pilot||pilot.aircraft!=a)continue;
                        var state=pilot.currentState;
                        bool plane=job.Fit.Plane;
                        if(state is PilotParkedState&&!job.Airborne)
                        {
                            var launch=plane?(PilotBaseState)F.Get<AIPilotTaxiState>(pilot,"AITaxiState"):
                                F.Get<AIHeloTakeoffState>(pilot,"AIHeloTakeoffState");
                            if(launch!=null){a.NetworkIgnition=true;pilot.SwitchState(launch);}
                            break;
                        }
                        if(a.IsLanded()||a.radarAlt<(job.Airborne&&!plane?4:25)||a.GetMissileWarningSystem()?.IsWarning()==true)break;
                        if(!job.Airborne){job.Airborne=true;job.LastProgress=Time.time;}
                        if(state is AIHeloCombatState||state is AIPilotCombatModes||state is AIPilotLandingState||state is AIHeloLandingState)
                        {
                            if(plane)
                            {
                                var next=F.Get<AIPilotTransportState>(pilot,"AITransportState")??new AIPilotTransportState(a);
                                F.Set(pilot,"AITransportState",next);pilot.SwitchState(next);
                            }
                            else
                            {
                                var next=F.Get<AIHeloTransportState>(pilot,"AIHeloTransportState")??new AIHeloTransportState(a);
                                F.Set(pilot,"AIHeloTransportState",next);pilot.SwitchState(next);
                            }
                        }
                        break;
                    }
                }
                catch(Exception e){job.Failed=true;Plugin.Log.LogWarning("Cargo dispatch / "+e.Message);}
            }
            supplyTick.Clear();
        }
        [HarmonyPatch]
        static class SupplyRouting
        {
            static IEnumerable<MethodBase> TargetMethods()
            {
                foreach(var type in new[]{typeof(AIPilotTransportState),typeof(AIHeloTransportState)})
                {
                    yield return AccessTools.Method(type,"ChooseMission");
                    yield return AccessTools.Method(type,"ChooseTransportMode");
                    yield return AccessTools.Method(type,"RunTransportMode");
                }
            }
            static readonly MethodInfo React=AccessTools.Method(typeof(AIPilotTransportState),"ReactIncoming");
            [HarmonyPriority(Priority.First)]
            static bool Prefix(PilotBaseState __instance,MethodBase __originalMethod)
            {
                if(supplyJobs.Count==0)return true;
                var a=F.Get<Aircraft>(__instance,"aircraft");
                if(!a||a.disabled||a.Player||!supplyJobs.TryGetValue(a,out var job)||job.Failed||job.Return||!a.IsServer)return true;
                try
                {
                    // EnterState registers a separate once-per-second decision.
                    // Running its stock rearm search would send this flight home
                    // if no other unit had requested ammunition. It also checks
                    // only one station and fails between successive bay releases.
                    if(__originalMethod.Name=="ChooseTransportMode")
                    {
                        if(__instance is AIPilotTransportState)React?.Invoke(__instance,null);
                        return false;
                    }
                    if(job.State!=__instance||__originalMethod.Name=="ChooseMission")
                    {
                        job.State=__instance;
                        var field=AccessTools.Field(__instance.GetType(),"transportMode");
                        field.SetValue(__instance,Enum.Parse(field.FieldType,__instance is AIHeloTransportState?"LandSupply":"AirdropCargo"));
                        F.Set(__instance,"stateDisplayName","Delivering cargo");
                    }
                    FlySupply(__instance,a,job);
                    return false;
                }
                catch(Exception e){job.Failed=true;Plugin.Log.LogWarning("Cargo route / "+e.Message);return true;}
            }
        }
        // AIHeloTransportState invokes Hover(destination, -100, forward)
        // whenever it is braking for a landing. A hover drop needs the same
        // pusher/nacelle braking and position hold at positive clearance.
        [HarmonyPatch(typeof(Autopilot),nameof(Autopilot.Hover))]
        static class CargoHoldAltitude
        {
            static void Prefix(Aircraft ___aircraft,ref GlobalPosition __0,ref float __1,ref Vector3 __2)
            {
                if(__1!=-100f||supplyJobs.Count==0||!___aircraft||___aircraft.Player||
                   !supplyJobs.TryGetValue(___aircraft,out var flight)||!flight.HoverDrop||
                   flight.Return||flight.Failed)return;
                __1=flight.DropHeight;
                if(flight.DropAxis.sqrMagnitude<.5f)return;
                // Stock Hover faces the waypoint whenever the 3D range is
                // over 200 m. At a vehicle drop altitude it would spin above
                // the mark. Preserve its exact terrain-relative height error,
                // using a horizontal waypoint and a stable final heading.
                var here=___aircraft.GlobalPosition();
                __1+=Mathf.Max(__0.y-here.y,-___aircraft.radarAlt);
                __0=new GlobalPosition(__0.x+flight.HoldOffset.x,here.y,__0.z+flight.HoldOffset.z);
                __2=flight.DropAxis;
            }
        }
        static void PrepareRampDrop(Aircraft a,SupplyFlight job,Vector3 delta)
        {
            if(!job.Bay||!NextAtRamp(job.Bay,out var item)||!item||job.RampItem==item)return;
            var def=item.GetDefinition();
            if(!def)return;
            job.RampItem=item;
            var body=ParaFlight.Horizontal(a.transform.forward).normalized;
            if(job.DropAxis.sqrMagnitude<.5f)
                job.DropAxis=delta.sqrMagnitude>900?delta.normalized:body;

            // Native CarriedUnit.Deploy starts half a load length inside the
            // bay, accelerates at 9.81 m/s² and spawns 5 m beyond the lip.
            // Measured horizontal drift after separation, in seconds of the
            // initial velocity, includes the chute braking and pendulum swing.
            job.RollTime=Mathf.Sqrt((10f+Mathf.Max(0,def.length))/9.81f);
            job.CanopyDrift=job.VehicleDrop?2.65f:2.35f;
            job.ExitLocal=new Vector3(0,item.transform.localPosition.y,-.5f*job.Bay.CargoLimits.dimensions.z-5f);

            // Never aim an on-me load at the requesting soldier's feet.
            // Stagger successive bay loads to avoid stacking them.
            float clearance=job.VehicleDrop?10f:3f;
            int n=job.RampDrops;
            float lateral=job.Fit.Marked&&n==0?0:clearance*(1+n/2)*(n%2==0?1:-1);
            job.LoadOffset=Vector3.Cross(Vector3.up,job.DropAxis)*lateral;
            var rack=job.Bay.transform;
            var swing=Quaternion.FromToRotation(body,job.DropAxis);
            var exit=ParaFlight.Horizontal(rack.TransformPoint(job.ExitLocal)-a.transform.position);
            var backwards=ParaFlight.Horizontal(rack.forward)*(9.81f*job.RollTime*job.CanopyDrift);
            job.HoldOffset=job.LoadOffset+swing*(backwards-exit);
        }
        static bool RampOnMark(Aircraft a,SupplyFlight job,Vector3 delta,Vector3 velocity)
        {
            if(!job.RampItem||job.DropAxis.sqrMagnitude<.5f||velocity.sqrMagnitude>4f||
               Vector3.Dot(job.DropAxis,ParaFlight.Horizontal(a.transform.forward).normalized)<.995f)return false;
            var rack=job.Bay.transform;
            var exit=rack.TransformPoint(job.ExitLocal);
            var atLip=ParaFlight.Horizontal(a.rb.GetPointVelocity(exit)-rack.forward*(9.81f*job.RollTime));
            var drift=ParaFlight.Horizontal(exit-a.transform.position)+velocity*job.RollTime+atLip*job.CanopyDrift;
            float limit=job.VehicleDrop?5f:3.75f;
            return (delta+job.LoadOffset-drift).sqrMagnitude<=limit*limit;
        }
        static void EndCargoHover(Aircraft a,SupplyFlight job)
        {
            if(!job.HoverDrop&&job.Arrival==null)return;
            job.HoverDrop=false;job.Arrival=null;
            job.DropAxis=Vector3.zero;job.RampItem=null;
            if(a&&!a.disabled&&!a.Player&&a.IsAutoHoverEnabled())a.GetControlsFilter()?.SetAutoHover(false);
        }
        // Reuse the infantry approach on compatible aircraft. Calling it
        // from RunTransportMode would let the native hover loop overwrite
        // its brake and collective inputs later in this same physics tick.
        [HarmonyPatch(typeof(AIHeloTransportState),nameof(AIHeloTransportState.FixedUpdateState))]
        static class CargoArrival
        {
            static bool Prefix(AIHeloTransportState __instance,Pilot __0)
            {
                if(supplyJobs.Count==0||!__0)return true;
                var a=__0.aircraft;
                if(!a||!a.IsServer||a.Player||a.disabled||!supplyJobs.TryGetValue(a,out var job)||
                   !job.Airborne||!job.Landing||job.Return||job.Failed||!a.rb||
                   !(a.autopilot is AutopilotHelo||a.autopilot is AutopilotTiltwing)||
                   a.GetMissileWarningSystem()?.IsWarning()==true)return true;
                try
                {
                    if(job.Arrival==null)
                    {
                        var plan=new InfantrySortiePlan{Method=Insertion.Ground,Goal=job.Point,Site=job.Point,Authored=true};
                        job.Arrival=new InfantryTransportPilotState(plan);
                        job.Arrival.EnterState(__0);
                        F.Set(__instance,"stateDisplayName","Landing cargo");
                    }
                    var here=a.GlobalPosition();
                    var delta=ParaFlight.Horizontal(job.Point-here);
                    job.Arrival.Fly(here,delta,delta.magnitude);
                    FlySupply(__instance,a,job);
                    return false;
                }
                catch(Exception error)
                {
                    job.Failed=true;
                    Plugin.Log.LogWarning("Cargo arrival / "+error.Message);
                    return true;
                }
            }
        }
        static readonly MethodInfo SupplyLand=AccessTools.Method(typeof(AIHeloTransportState),"ManageLanding");
        static void FlySupply(PilotBaseState state,Aircraft a,SupplyFlight job)
        {
            var station=job.Store;
            var point=job.Point;
            bool plane=job.Fit.Plane;
            var delta=point-a.GlobalPosition();delta.y=0;
            float distance=delta.magnitude;
            F.Set(state,"transportPosition",point);
            F.Set(state,"destination",point);
            if(station==null||station.GetAmmoTotal()<=0)return;
            F.Set(state,"cargoWeaponStation",station);
            bool glider=SupplyGlideStore.IsStore(station.WeaponInfo);
            if(!plane)
            {
                F.Set(state,"targetDist",distance);
                if(!job.Landing)
                {
                    float speed=ParaFlight.Horizontal(a.rb.linearVelocity).magnitude;
                    float brakeAt=Mathf.Clamp(360f+.12f*speed*speed,650f,1150f);
                    job.HoverDrop=!glider&&distance<=(job.HoverDrop?1400f:brakeAt);
                    if(job.HoverDrop&&job.Bay)PrepareRampDrop(a,job,delta);
                    if(a.IsAutoHoverEnabled()!=job.HoverDrop)a.GetControlsFilter()?.SetAutoHover(job.HoverDrop);
                }
            }
            if(glider&&Time.time>=job.NextProfile)
            {
                job.NextProfile=Time.time+5;
                bool ok=SupplyGlideDelivery.TryAIApproachProfile(a,point,plane,out var alt,out var speed);
                // The preview tests a position at the fuselage centre.
                // Give the lower pylon clearance above the 45 m cutoff.
                if(ok){job.Altitude=Mathf.Max(alt,plane?170f:115f);job.Cruise=speed;}
            }
            F.Set(state,"targetAlt",job.Altitude>0?job.Altitude:job.DropHeight);
            if(plane)
            {
                var controls=F.Get<ControlInputs>(state,"controlInputs");
                if(controls!=null)
                {
                    float cruise=job.Cruise>0?job.Cruise:Mathf.Clamp(a.GetAircraftParameters().takeoffSpeed*1.5f,65f,115f);
                    controls.throttle=Mathf.Clamp01(.5f-(a.speed-cruise)*.1f);controls.customAxis1=1f;
                }
                if(distance<1300&&!job.Approach&&Vector3.Dot(a.transform.forward,delta.normalized)>.92f)
                {job.Approach=true;job.Run=delta.normalized;}
                if(job.Approach)
                {
                    F.Set(state,"destination",point+job.Run*3500f);
                    if(distance>1800)job.Approach=false;
                }
            }
            else job.Approach=job.HoverDrop||distance<220;
            if(glider)
            {
                // A hovering carrier over the mark is inside the minimum glide
                // distance. Fly a run-in rather than circling directly above it.
                if(!plane)
                {
                    if(!job.Reposition&&distance<420&&Time.time>=job.NextLaunch&&a.radarAlt>=25)
                    {
                        var heading=ParaFlight.Horizontal(a.transform.forward).normalized;
                        if(heading.sqrMagnitude<.5f)heading=Vector3.forward;
                        job.RunIn=point+heading*2100f;
                        job.Reposition=true;
                    }
                    if(job.Reposition)
                    {
                        if(distance>=1750){job.Reposition=false;job.NextProfile=0;}
                        else
                        {
                            F.Set(state,"destination",job.RunIn);
                            F.Set(state,"targetDist",ParaFlight.Horizontal(job.RunIn-a.GlobalPosition()).magnitude);
                            F.Set(state,"targetAlt",Mathf.Max(125f,job.Altitude));
                            return;
                        }
                    }
                }
                if(a.radarAlt<45||a.IsLanded()||Time.time<job.NextLaunch)return;
                // QueueLaunch performs bay clearance, trajectory and safety
                // checks. If another glider is rolling out, it declines the
                // request until that single native release is finished.
                var offset=Vector3.zero;
                int ordinal=job.Loaded-job.Remaining;
                if(ordinal>0)offset=Quaternion.AngleAxis(ordinal*137.5f,Vector3.up)*Vector3.forward*(12+ordinal*3);
                job.ReleaseReport=SupplyGlideStore.QueueLaunch(a,station.Number,point+offset,out bool queued,true);
                job.Releasing|=queued;job.NextLaunch=Time.time+(queued?1.2f:1.75f);
                return;
            }
            if(!plane&&!job.Landing)
            {
                Vector3 v=ParaFlight.Horizontal(a.rb.linearVelocity);
                if(!job.HoverDrop||v.sqrMagnitude>144)return;
                if(job.VehicleDrop&&(a.radarAlt<275f||a.rb.linearVelocity.y< -4f||v.sqrMagnitude>25f))return;
                if(a.radarAlt<60)return;
                if(job.Bay)
                {
                    if(!RampOnMark(a,job,delta,v))return;
                }
                else if(distance>70||(job.VehicleDrop?(delta-v*4f).sqrMagnitude>28f*28f:
                    (delta-v*3f).sqrMagnitude>45f*45f))return;
            }
            else if(!plane)
            {
                F.Set(state,"committedToLanding",true);F.Set(state,"airdrop",false);
                if(job.Arrival==null)SupplyLand.Invoke(state,new object[]{distance});
                if(!job.Airborne||distance>45||a.radarAlt>4.5f||a.speed>3f||!a.IsLanded())return;
            }
            else if(!job.Approach||a.radarAlt<(job.VehicleDrop?275f:60f)||
                distance>Mathf.Clamp(a.speed*(job.VehicleDrop?5.5f:3.5f),200,760))return;
            if(ReconDroneRack.IsStore(station.WeaponInfo))
            {
                if(Time.time<job.NextLaunch||a.IsLanded()||a.radarAlt<60)return;
                // WeaponManager.Fire for a recon store is local-controller
                // input only. Use its host launch path so the pallet unfolds
                // and releases the complete drone complement on every peer.
                int index=a.weaponStations.IndexOf(station);
                if(index<0){job.Failed=true;return;}
                job.ReleaseReport=ReconDroneRack.Launch(a,index);
                job.Releasing=true;job.NextLaunch=Time.time+1.15f;
                return;
            }
            if(Time.time<job.NextLaunch)return;
            if(station.Cargo&&!job.Bay)return;
            if(job.Bay)
            {
                // Commit only this bay to the native host deployment. Repeat
                // the physical check after the approach in case of damage.
                var bay=job.Bay;
                if(IsUnloading(bay)||FrontBlocked(a,job,bay,true))return;
                if(!NextAtRamp(bay,out var unit)||!unit||!bay.IsAttached()||
                   !job.Landing&&!HasCargoChute(unit.GetDefinition()))
                {job.Failed=true;job.Store=null;return;}
                job.Releasing=true;job.NextLaunch=Time.time+.35f;
                if(!plane&&!job.Landing)job.RampDrops++;
                bay.ServerCargoDrop();
                return;
            }
            var pilot=F.Get<Pilot>(state,"pilot");
            if(pilot==null||!a.weaponManager)return;
            F.Set(a.weaponManager,"currentWeaponStation",station);
            // Custom Cargo runs UnitCargo.DeployNext. Other fixed racks
            // retain their own payload and release behaviour.
            job.Releasing=true;pilot.Fire();job.NextLaunch=Time.time+.12f;
        }
    }
}
