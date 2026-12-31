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
            internal SupplyFit Fit;
            internal GlobalPosition Point;
            internal WeaponStation Store;
            internal int Loaded;
            internal float Start,NextProfile,NextLaunch,Altitude,Cruise;
            internal bool Hover,Approach,Releasing,Airborne,Return,Failed;
            internal Vector3 Run;
            internal PilotBaseState State;
        }
        static readonly Dictionary<Aircraft,SupplyFlight> supplyJobs=new();
        static readonly List<Aircraft> supplyTick=new();
        static void ClearSupplies()
        {
            supplyOffers.Clear();supplyJobs.Clear();supplyTick.Clear();SupplyRows.Clear();
            supplyQuery=supplyQuote=0;SupplyStatus=null;
        }
        static void AdvanceSupplies()
        {
            if(supplyJobs.Count==0)return;
            supplyTick.Clear();supplyTick.AddRange(supplyJobs.Keys);
            foreach(var a in supplyTick)
            {
                if(!supplyJobs.TryGetValue(a,out var job))continue;
                try
                {
                    if(!a||a.disabled||a.HasEjected()||a.Player||job.Failed||Time.time>job.Start+1200f)
                    {
                        supplyJobs.Remove(a);
                        if(Reachable(job.Customer))Message(job.Customer,"Supply flight interrupted");
                        continue;
                    }
                    if(job.Store==null&&a.weaponStations!=null)
                        foreach(var station in a.weaponStations)
                        {
                            if(station==null||station.WeaponInfo!=job.Fit.Mount.info||station.GetAmmoTotal()<=0)continue;
                            job.Store=station;job.Loaded=station.GetAmmoTotal();break;
                        }
                    if(job.Store==null)
                    {
                        if(Time.time-job.Start>20)job.Failed=true;
                        continue;
                    }
                    job.Return=job.Releasing&&job.Store.GetAmmoTotal()<job.Loaded;
                    if(!job.Return&&a.NetworkHQ!=job.Side){job.Failed=true;continue;}
                    if(a.pilots==null)continue;
                    foreach(var pilot in a.pilots)
                    {
                        if(!pilot||pilot.aircraft!=a)continue;
                        var state=pilot.currentState;
                        bool plane=AIAircraftPolicy.FixedWing(a);
                        if(job.Return)
                        {
                            supplyJobs.Remove(a);
                            if(Reachable(job.Customer))Message(job.Customer,job.Fit.Label+" released");
                            var home=plane?(PilotBaseState)F.Get<AIPilotLandingState>(pilot,"AILandingState"):
                                F.Get<AIHeloLandingState>(pilot,"AIHeloLandingState");
                            if(home!=null)pilot.SwitchState(home);
                            break;
                        }
                        if(state is PilotParkedState&&!job.Airborne)
                        {
                            var launch=plane?(PilotBaseState)F.Get<AIPilotTaxiState>(pilot,"AITaxiState"):
                                F.Get<AIHeloTakeoffState>(pilot,"AIHeloTakeoffState");
                            if(launch!=null){a.NetworkIgnition=true;pilot.SwitchState(launch);}
                            break;
                        }
                        if(a.IsLanded()||a.radarAlt<25||a.GetMissileWarningSystem()?.IsWarning()==true)break;
                        job.Airborne=true;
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
                catch(Exception e){job.Failed=true;Plugin.Log.LogWarning("Supply dispatch / "+e.Message);}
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
                    yield return AccessTools.Method(type,"RunTransportMode");
                }
            }
            [HarmonyPriority(Priority.First)]
            static bool Prefix(PilotBaseState __instance,MethodBase __originalMethod)
            {
                if(supplyJobs.Count==0)return true;
                var a=F.Get<Aircraft>(__instance,"aircraft");
                if(!a||a.Player||!supplyJobs.TryGetValue(a,out var job)||job.Failed||!a.IsServer)return true;
                try
                {
                    if(job.State!=__instance||__originalMethod.Name=="ChooseMission")
                    {
                        job.State=__instance;
                        var field=AccessTools.Field(__instance.GetType(),"transportMode");
                        field.SetValue(__instance,Enum.Parse(field.FieldType,__instance is AIHeloTransportState?"LandSupply":"AirdropCargo"));
                        F.Set(__instance,"stateDisplayName","Delivering "+job.Fit.Label);
                    }
                    FlySupply(__instance,a,job);
                    return false;
                }
                catch(Exception e){job.Failed=true;Plugin.Log.LogWarning("Supply route / "+e.Message);return true;}
            }
        }
        static readonly MethodInfo SupplyLand=AccessTools.Method(typeof(AIHeloTransportState),"ManageLanding");
        static void FlySupply(PilotBaseState state,Aircraft a,SupplyFlight job)
        {
            var station=job.Store;
            var point=job.Point;
            bool plane=state is AIPilotTransportState;
            var delta=point-a.GlobalPosition();delta.y=0;
            float distance=delta.magnitude;
            F.Set(state,"transportPosition",point);
            F.Set(state,"destination",point);
            if(station==null||station.GetAmmoTotal()<job.Loaded)return;
            F.Set(state,"cargoWeaponStation",station);
            if(!plane)F.Set(state,"targetDist",distance);
            bool glider=job.Fit.Glider;
            if(glider&&Time.time>=job.NextProfile)
            {
                job.NextProfile=Time.time+5;
                bool ok=SupplyGlideDelivery.TryAIApproachProfile(a,point,plane,out var alt,out var speed);
                if(ok){job.Altitude=alt;job.Cruise=speed;}
            }
            F.Set(state,"targetAlt",job.Altitude>0?job.Altitude:plane?200f:100f);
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
            if(glider)
            {
                if(a.radarAlt<45||a.IsLanded()||Time.time<job.NextLaunch)return;
                SupplyGlideStore.QueueLaunch(a,station.Number,point,out bool queued,true);
                job.Releasing|=queued;job.NextLaunch=Time.time+(queued?18:2);
                return;
            }
            if(!plane&&job.Hover)
            {
                // A blocked landing zone still allows an overhead cargo pass.
                if(distance>55||a.speed>12||a.radarAlt<60)return;
            }
            else if(!plane)
            {
                F.Set(state,"committedToLanding",true);F.Set(state,"airdrop",false);
                SupplyLand.Invoke(state,new object[]{distance});
                if(distance>55||a.speed>4||!a.IsLanded()&&a.radarAlt>2)return;
            }
            else if(!job.Approach||a.radarAlt<60||distance>Mathf.Clamp(a.speed*3.5f,200,600))return;
            var pilot=F.Get<Pilot>(state,"pilot");
            if(pilot==null||!a.weaponManager)return;
            F.Set(a.weaponManager,"currentWeaponStation",station);
            job.Releasing=true;pilot.Fire();
        }
    }
}
