using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class Economy
    {
        internal static float Dollars(float dollars){return dollars/1000000f;}
        internal static readonly int[] Prices={11000,15000,6500,13500,6000,28000,42000,48000,58000,18000,95000,32000,24000,68000,22000,650000,450000,350000,250000,850000,750000,650000,15000,56000,31000,22000,2100,4500,7000,12500,4300,21000,13500,16000,3700,5100,4800,28000,250000,3500000,24000,1800000,36000};
        internal static float SquadPrice(int index){return Dollars((CombatBalance.Enabled?(CombatBalance.Agreed?CombatBalance.Prices[index]:CombatBalance.Draft051Prices[index]):Prices[index])*(Plugin.SquadPriceMultiplier?.Value??1f));}
    }
    [HarmonyPatch(typeof(HUDOptions),"ApplySettings")]
    internal static class HudCategoryCompatibility
    {
        internal static void Expand(HUDOptions_Priorities settings,int vehicles,int buildings,int categories)
        {
            if(settings.listVehicles==null)settings.listVehicles=new List<HUDOptions_Priorities.Setting>();
            if(settings.listBuildings==null)settings.listBuildings=new List<HUDOptions_Priorities.Setting>();
            if(settings.listCategories==null)settings.listCategories=new List<HUDOptions_Priorities.Setting>();
            while(settings.listVehicles.Count<vehicles){int i=settings.listVehicles.Count;settings.listVehicles.Add(new HUDOptions_Priorities.Setting{typeName=i<Encyclopedia.i.vehicleTypes.Count?Encyclopedia.i.vehicleTypes[i].typeName:"Custom vehicle",typePriority=true});}
            while(settings.listBuildings.Count<buildings)settings.listBuildings.Add(new HUDOptions_Priorities.Setting{typeName="Custom building",typePriority=true});
            while(settings.listCategories.Count<categories)settings.listCategories.Add(new HUDOptions_Priorities.Setting{typeName="Custom category",typePriority=true});
        }
        private static void Prefix(HUDOptions __instance,HUDOptions_Priorities __0)
        {if(__0!=null&&Catalog.Category>=0)Expand(__0,__instance.listVehicleTypes.Count,__instance.listBuildingTypes.Count,__instance.listCategories.Count);}
    }
    [HarmonyPatch(typeof(AimSolver),"GetAimVector")]
    internal static class MortarBallistics
    {
        internal static float MaximumSpeed(bool heavy)
        {float range=Mathf.Max(heavy?3000f:200f,Plugin.MortarRange.Value);return Mathf.Max(heavy?230f:160f,Mathf.Sqrt(9.81f*range)*1.18f);}
        internal static bool Solution(WeaponInfo info,Vector3 displacement,Vector3 velocity,out float charge,out Vector3 aim)
        {return SolutionBranch(info,displacement,velocity,false,out charge,out aim)||SolutionBranch(info,displacement,velocity,true,out charge,out aim);}
        internal static bool SolutionBranch(WeaponInfo info,Vector3 displacement,Vector3 velocity,bool high,out float charge,out Vector3 aim)
        {
            charge=Mathf.Min(25f,info.muzzleVelocity);aim=Vector3.up;
            while(true)
            {
                if(SolveLeadBranch(displacement,velocity,charge,9.81f*info.gravMult,Plugin.MortarLeadStrength.Value,high,out aim))
                {
                    float angle=Mathf.Asin(aim.y)*Mathf.Rad2Deg;
                    if(angle>=(SupportTeams.Cannon(info)?2f:25f)&&angle<=85f)return true;
                }
                if(charge>=info.muzzleVelocity)return false;
                charge=Mathf.Min(info.muzzleVelocity,charge*1.10f);
            }
        }
        internal static float ShotSpeed(WeaponInfo info,Vector3 displacement)
        {float charge;Vector3 aim;return Solution(info,displacement,Vector3.zero,out charge,out aim)?charge:info.muzzleVelocity;}
        internal static bool Solve(Vector3 displacement,float speed,float gravity,out Vector3 vector)
        {return SolveBranch(displacement,speed,gravity,true,out vector);}
        internal static bool SolveBranch(Vector3 displacement,float speed,float gravity,bool high,out Vector3 vector)
        {
            vector=Vector3.up;var flat=new Vector3(displacement.x,0,displacement.z);float x=flat.magnitude;
            if(x<35||gravity<=0||speed<=0)return false;
            float v2=speed*speed,term=v2*v2-gravity*(gravity*x*x+2*displacement.y*v2);
            if(term<0)return false;
            float tangent=(v2+(high?1f:-1f)*Mathf.Sqrt(term))/(gravity*x);
            if(tangent>Mathf.Tan(89*Mathf.Deg2Rad))return false;
            vector=(flat/x+Vector3.up*tangent).normalized;return true;
        }
        internal static bool SolveLead(Vector3 displacement,Vector3 targetVelocity,float speed,float gravity,float leadStrength,out Vector3 vector)
        {return SolveLeadBranch(displacement,targetVelocity,speed,gravity,leadStrength,false,out vector);}
        internal static bool SolveLeadBranch(Vector3 displacement,Vector3 targetVelocity,float speed,float gravity,float leadStrength,bool high,out Vector3 vector)
        {
            if(!SolveBranch(displacement,speed,gravity,high,out vector))return false;
            if(leadStrength<=.001f||targetVelocity.sqrMagnitude<.0001f)return true;
            targetVelocity.y=0f;var predicted=displacement;
            for(int i=0;i<6;i++)
            {
                float seconds=Mathf.Clamp(new Vector2(predicted.x,predicted.z).magnitude/Mathf.Max(1,speed*new Vector2(vector.x,vector.z).magnitude),.05f,90f);
                var next=displacement+targetVelocity*(seconds*leadStrength);Vector3 direction;
                if(!SolveBranch(next,speed,gravity,high,out direction))return false;
                predicted=next;vector=direction;
            }
            return true;
        }
        private static bool Prefix(AimSolver __instance,ref float __0,ref Vector3 __result)
        {
            var unit=F.Get<Unit>(__instance,"attachedUnit");var squad=unit==null?null:unit.GetComponent<Squad>();
            if(squad==null)return true;
            // Orders and shelter transitions can clear a target a tick before the native
            // turret stops updating. Fail closed only on that invalid infantry state.
            var pendingTarget=F.Get<Unit>(__instance,"currentTarget");
            var pendingMuzzle=F.Get<Transform>(__instance,"firingTransform");
            var info=F.Get<WeaponInfo>(__instance,"weaponInfo");
            if(pendingTarget==null||pendingTarget.disabled||pendingMuzzle==null||info==null)
            {
                __0=float.PositiveInfinity;
                __result=pendingMuzzle==null?Vector3.forward:pendingMuzzle.forward;
                return false;
            }
            if(InfantryProjectiles.IsRocket(info))
            {
                var rocketTarget=F.Get<Unit>(__instance,"currentTarget");var rocketMuzzle=F.Get<Transform>(__instance,"firingTransform");
                if(rocketTarget==null||rocketMuzzle==null)return true;
                var deltaRocket=RocketFireControl.TargetPoint(rocketTarget)-rocketMuzzle.position;__0=deltaRocket.magnitude;Vector3 rocketAim;
                if(RocketFireControl.DirectLead(deltaRocket,MortarFireControl.EstimatedTargetVelocity(rocketTarget),info.muzzleVelocity,out rocketAim)){__result=rocketAim;return false;}
                return true;
            }
            if(!Array.Exists(squad.Members,m=>m.Role==Role.Mortar&&m.Weapon!=null&&m.Weapon.info==info))return true;
            var target=F.Get<Unit>(__instance,"currentTarget");var muzzle=F.Get<Transform>(__instance,"firingTransform");
            if(target==null||muzzle==null){__result=Vector3.up;__0=float.MaxValue;return false;}
            Vector3 delta=target.transform.position-muzzle.position;__0=delta.magnitude;
            Vector3 aim;
            float charge;var gun=Array.Find(squad.Members,m=>m.Role==Role.Mortar&&m.Weapon!=null&&m.Weapon.info==info).Weapon as Gun;__result=gun!=null&&MortarTrajectory.Try(gun,target,out charge,out aim)?aim:Vector3.up;
            return false;
        }
    }
}
