using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    [HarmonyPatch]
    internal static class VcsMemberHooks
    {
        [HarmonyPrefix,HarmonyPatch(typeof(Squad),"CanFire")]
        static bool Trigger(Squad __instance,Weapon __0,ref bool __result)
        {
            if(!__0)return true;
            var shooter=InfantryTurretIndex.Shooter(__0);
            var d=VcsMotor.Driver(shooter);
            if(d==null||shooter.Owner!=__instance)return true;
            if(!VcsTransit.OnFoot(__instance,shooter.RuntimeIndex))
            {__result=false;return false;}
            // The core remains responsible for indirect-fire safety, arc and salvo rules.
            if(shooter.Role==Role.Mortar&&shooter.Weapon==__0)
            {
                if(VcsCannon.Direct(shooter)){__result=true;return false;}
                return true;
            }
            __result=__instance.Server&&!__instance.Vehicle.disabled&&
                (d.Pulling&&shooter.Weapon==__0||VcsLauncher.Permitted(shooter,__0))&&
                shooter.Part.hitPoints>0&&!shooter.Model.Dead;
            return false;
        }
        [HarmonyPrefix,HarmonyPatch(typeof(RocketFireControl),"Attempt")]
        static bool Secondary(Member __1)=>VcsMotor.Driver(__1)==null;

        [HarmonyPrefix,HarmonyPatch(typeof(Squad),"SetMode")]
        static void Leaving(Squad __instance,SquadMode __0)
        {
            if(__instance.Mode!=__0&&__0!=SquadMode.Ground&&__instance.Members!=null&&
               (__instance.Mode==SquadMode.Ground||__instance.Mode==SquadMode.Deploying||__instance.Mode==SquadMode.Paradropping))
                VcsMotor.LeaveGround(__instance);
        }
        [HarmonyPostfix,HarmonyPatch(typeof(Squad),"LateUpdate")]
        static void Render(Squad __instance)
        {
            if(!__instance.Initialized||!__instance.Vehicle||__instance.Vehicle.disabled)return;
            if(__instance.Mode==SquadMode.Ground||
               (__instance.Mode==SquadMode.Deploying||__instance.Mode==SquadMode.Paradropping)&&
               (VcsLink.Assignment(__instance)!=0||VcsMotor.Driven(__instance)))
                VcsMotor.Present(__instance);
        }

        // Older cores retain their own transfer walker until the ground
        // handoff. Bind the independent walker only where it exists.
        [HarmonyPatch]
        static class ExitFeet
        {
            static MethodBase TargetMethod()=>typeof(Dismount).GetMethod("OwnsFeet",
                BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static);
            static bool Prepare()=>TargetMethod()!=null;
            static void Postfix(Squad __0,int __1,ref bool __result)
            {
                if(__result)return;
                var m=__0.Members[__1];
                __result=VcsMotor.Driver(m)!=null||VcsLink.Active(__0,__1)||VcsMedical.Down(m);
            }
        }

        [HarmonyPatch]
        static class ExitGoal
        {
            static MethodBase TargetMethod()=>typeof(Dismount).GetMethod("WalkingOrder",
                BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static);
            static bool Prepare()=>TargetMethod()!=null;
            static void Postfix(Squad __0,int __1,ref Vector3 __2,ref bool __result)
            {
                if(!__0.Server||!VcsFollow.Active(__0))return;
                int lead=VcsLink.ControlledMember(__0);
                if(lead<0||lead==__1)return;
                var caller=VcsLink.MemberFeet(__0,lead);
                var from=__0.Members[__1].Part.transform.position;
                var delta=ParaFlight.Horizontal(from-caller);
                __2=delta.sqrMagnitude<=6.25f?from:caller+delta.normalized*2.15f;
                __result=true;
            }
        }

        [HarmonyPatch]
        static class ExitComplete
        {
            static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(Dismount),"Finish");
                yield return AccessTools.Method(typeof(AirDrop),"Finish");
            }
            static void Prefix(Squad __0)=>VcsFollow.BeforeHandoff(__0);
            static void Postfix(Squad __0)=>VcsFollow.Landed(__0);
        }

        // Do not change FieldOperators.Detached globally. Only the stock walker and
        // recovery loops must skip a player. All other systems still see the member.
        [HarmonyPatch]
        static class Walk
        {
            static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(MemberNavigation),"Tick");
                yield return AccessTools.Method(typeof(MemberNavigation),"NeedsGroupWait");
                yield return AccessTools.Method(typeof(MemberNavigation),"Present");
                yield return AccessTools.Method(typeof(StragglerRecovery),"Tick");
                yield return AccessTools.Method(typeof(StragglerRecovery),"RealignDisplacedController");
                yield return AccessTools.Method(typeof(RegroupRecovery),"Tick");
            }
            static bool Excluded(Member m)=>VcsMotor.Driver(m)!=null||VcsMedical.Down(m)||FieldOperators.Detached(m);
            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,MethodBase __originalMethod)
            {
                var old=AccessTools.Method(typeof(FieldOperators),"Detached");
                var hook=AccessTools.Method(typeof(Walk),nameof(Excluded));
                bool found=false;
                foreach(var op in instructions)
                {
                    if(op.Calls(old)){op.operand=hook;found=true;}
                    yield return op;
                }
                if(!found)throw new NotSupportedException("Walker hook changed in "+__originalMethod.Name);
            }
        }
        [HarmonyPrefix,HarmonyPatch(typeof(UrbanShelter),"Busy")]
        static bool Busy(Squad __0,ref bool __result)
        {
            if(!VcsMotor.Driven(__0))return true;
            __result=true;return false;
        }
        [HarmonyPrefix,HarmonyPatch(typeof(UrbanShelter),"TryNearby")]
        static bool Nearby(Squad __0)=>!VcsMotor.Driven(__0);
        [HarmonyPrefix,HarmonyPatch(typeof(UrbanShelter),"TryTakeCombatCover")]
        static bool Cover(Squad __0)=>!VcsMotor.Driven(__0);

        // Inspect the accepted order after the core has committed its new priority.
        [HarmonyPostfix,HarmonyPatch(typeof(GroundMovement),"SetDestination")]
        static void Approach(Squad __0,bool __result)
        {
            if(!__result||!__0||!__0.ManualDestination||!__0.HasDestination||
                __0.Route?.FollowingRoads!=true)return;
            var route=__0.Route;
            var from=__0.transform.position.ToGlobalPosition();
            var goal=__0.Destination;
            float walk=RoadRoute.HorizontalDistance(from,goal);
            if(walk>96f||!RoadRoute.NearestPolylinePoint(route.Network,from,out var entry)||
                !RoadRoute.NearestPolylinePoint(route.Network,goal,out var exit)||
                RoadRoute.HorizontalDistance(from,entry)+RoadRoute.HorizontalDistance(exit,goal)<=walk)return;
            route.Agent.ClearDestination();
            route.FollowingRoads=false;
            route.Outcome="Local infantry approach";
        }
    }
}
