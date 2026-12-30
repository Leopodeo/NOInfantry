using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Jobs;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The vehicle job owns the wheel contacts, suspension, gravity, steering torque,
        // slope handling, damage, dust and replication. Feed it controls on its normal
        // main-thread input pass. Never take a job pointer outside that pass.
        static readonly HashSet<GroundVehicle> resetting=new();
        static bool Handling(GroundVehicle v)
        {
            if(Transferring(v)||gates.ContainsKey(v)||!v.IsServer&&mine?.Ground==v&&(mine.RearHeld||mine.Transferring))return true;
            return v.TryGetComponent<GroundTransportHatch>(out var hatch)&&hatch.Fraction>.03f;
        }
        static void StartDrive(Station l)
        {
            var v=l.Ground;
            if(!v)return;
            if(drivers.TryGetValue(v,out var other)&&other==l)return;
            resetting.Remove(v);
            drivers[v]=l;
            l.Motor=l.Turn=0;
        }
        static void StopDrive(Station l)
        {
            var v=l.Ground;
            if(ReferenceEquals(v,null)||!drivers.TryGetValue(v,out var current)||current!=l)return;
            drivers.Remove(v);
            if(v)resetting.Add(v);
        }
        static void ClearDrive()=>resetting.Clear();

        [HarmonyPatch]
        static class DriveHooks
        {
            // Extend the native compatibility signal only while a human
            // owns the pedals. A commander riding with AI retains its route.
            [HarmonyPostfix,HarmonyPatch(typeof(ModCompatibility),"PlayerDriving")]
            static void Human(GroundVehicle __0,ref bool __result)
            {
                if(!__result&&Driving(__0))__result=true;
            }

            [HarmonyPostfix,HarmonyPatch(typeof(GroundVehicle),"UpdateJobFields")]
            static void Prepare(GroundVehicle __instance,ref PtrAllocation<GroundVehicleFields> ___JobFields,ref bool ___anchored)
            {
                if(drivers.Count==0&&resetting.Count==0&&gates.Count==0||!___JobFields.IsCreated)return;
                bool reset=resetting.Remove(__instance);
                drivers.TryGetValue(__instance,out var l);
                if(!reset&&l==null&&!gates.ContainsKey(__instance))return;
                ref var f=ref ___JobFields.Ref();
                if(!f.mobile||!f.monoBehaviourEnabled||f.unitDisabled)return;
                f.stuckTimer=f.reverseTimer=f.bulldozeTimer=0;
                f.steeringInfoNullable=null;
                // The native job waits five idle seconds before a vehicle can
                // unfold. An intentional PARK is already an order to set up.
                // Shorten only the idle dwell once ground contact and handling
                // have settled. The native job must still qualify the stop and
                // own the stationary flag, replication and deployment animation.
                if(l!=null&&!f.stationary&&f.stationaryTime>=.65f&&f.stationaryTime<5f&&
                   (l.ParkBrake||l.Peer!=null&&l.Input.Brake&&!l.Input.AutoDrive&&
                    Mathf.Abs(l.Input.Turn)<.07f&&Mathf.Abs(l.Input.Throttle)<.07f&&Time.unscaledTime-l.Last<=VehicleRules.Grace)&&
                   f.sampleGroundResult.didHit&&!f.sampleGroundResult.hasHitRB&&
                   f.velocity.sqrMagnitude<.04f&&f.angularVelocity.sqrMagnitude<.0144f&&
                   NeedsStationary(l)&&!__instance.IsSlung()&&!Handling(__instance))
                    f.stationaryTime=5f;
                if(l==null||l.ParkBrake||l.Role==VehicleSeat.Gunner)
                {
                    if(l!=null)l.Motor=l.Turn=0;
                    f.inputs=default;
                    f.inputs.brake=1;
                    return;
                }
                bool secured=Handling(__instance)||__instance.IsSlung()||
                    l.Peer!=null&&Time.unscaledTime-l.Last>VehicleRules.Grace;
                var intent=l.Input;
                bool brake=intent.Brake||secured;
                float dt=Time.fixedDeltaTime;
                bool tracks=__instance.definition is VehicleDefinition def&&(def.vehicleType==VehicleType.MBT||
                    def.jsonKey.StartsWith("Linebreaker")||def.vehicleType==VehicleType.UGV);
                float limit=(f.sampleGroundResult.onPaved?f.topSpeedOnroad:f.topSpeedOffroad)/3.6f;
                if(l.Limiter!=0)limit=Mathf.Min(limit,limits[l.Limiter]/3.6f);
                VehicleRules.Pedals(f.speed,Mathf.Max(1f,limit),intent.Turn,intent.Throttle,brake,tracks,
                    out float throttle,out float steer,out float stop);
                l.Motor=brake||stop>=1?0:Mathf.MoveTowards(l.Motor,throttle,dt*4f);
                l.Turn=brake?0:Mathf.MoveTowards(l.Turn,steer,dt*2.7f);
                f.inputs.throttle=l.Motor;
                f.inputs.steering=brake?0:Mathf.Clamp(l.Turn-f.angularVelocity.y*.2f,-.6f,.6f);
                f.inputs.brake=stop;
                if(secured||!intent.Moving||brake)return;
                // Unseat a held vehicle exactly as a native destination order would,
                // without clearing its route or taking over the group's commands.
                ___anchored=false;
                f.stationary=false;
                f.stationaryTime=0;
                // On the native 12th-tick obstacle assessment let its avoidance work
                // against the driver's requested heading instead of an old waypoint.
                if(Mathf.Abs(l.Motor)>.06f&&stop<1)
                {
                    var vector=__instance.transform.rotation*Quaternion.Euler(0,l.Turn*20,0)*Vector3.forward;
                    f.steeringInfoNullable=new SteeringInfo(vector*30f,0);
                    if(l.Motor<0)f.reverseTimer=.35f;
                }
            }

            // Manual driving must not consume route nodes the AI will need back.
            [HarmonyPrefix,HarmonyPatch(typeof(GroundVehicle),"UpdateJobFields_Pathfinder")]
            static bool Steer(GroundVehicle __instance)=>!drivers.ContainsKey(__instance)&&!gates.ContainsKey(__instance);

            [HarmonyPrefix,HarmonyPatch(typeof(GroundVehicle),"OnDestroy")]
            static void Forget(GroundVehicle __instance)
            {
                resetting.Remove(__instance);gates.Remove(__instance);
                drivers.Remove(__instance);
                owners.Remove(__instance);
            }
        }
    }
}
