using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Keep the stock appearance, animation controller, hitbox and weapon rig.
    // Only the directly controlled ground soldier needs presentation overrides.
    [HarmonyPatch]
    internal static class VcsPoseHooks
    {
        // Both CombatProne.Choose and IndividualCoverPose.Update consult this
        // predicate before rotating the soldier or lowering its hitbox.
        [HarmonyPostfix, HarmonyPatch(typeof(CombatProne),"Qualified")]
        static void ExcludeControlled(Member __1, ref bool __result)
        {
            if(__result && VcsMotor.Driver(__1)!=null)__result=false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(SoldierAppearance),"CanWatch")]
        static void PreventLookout(SoldierAppearance __instance,ref bool __result)
        {
            if(__result && VcsMotor.Driver(__instance.member)!=null)__result=false;
        }

        // Unity runs soldier animation on the main thread. Limit the weapon
        // adjustment to the matching rig while its own LateUpdate runs.
        static SoldierAppearance active;
        static bool priorProne;
        static VcsMotor.Drive drive;
        static bool Aiming => drive.Input.Aim || drive.Input.Fire || Time.time-active.lastShotAt<.23f;

        [HarmonyPrefix, HarmonyPatch(typeof(SoldierAppearance),"LateUpdate")]
        static void Begin(SoldierAppearance __instance)
        {
            active=null;
            drive=VcsMotor.Driver(__instance.member);
            if(drive==null || !VcsTransit.OnFoot(__instance.squad,__instance.member.RuntimeIndex) ||
                __instance.member.Model.Dead)return;
            active=__instance;
            priorProne=active.member.CombatProne;
            if(drive.Input.Prone)active.member.CombatProne=true;
            __instance.nextQuietPose=0;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(SoldierAppearance),"SelectBaseClip")]
        static void Stance(SoldierAppearance __instance, ref string __0)
        {
            if(active!=__instance || drive.Input.Prone || __instance.reloadCue>=0f)return;
            // Leave all stride, reload, transition and transport clips intact.
            if(__0=="Shoulder" || __0=="Aim" || __0=="LowReady" || __0=="CombatCrouch")
                __0=drive.Input.Crouch?"CombatCrouch":Aiming?"Aim":"LowReady";
        }

        [HarmonyPrefix, HarmonyPatch(typeof(WeaponAimPose),"Apply")]
        static void PrimaryGun(WeaponAimPose __instance,ref bool __0,ref bool __1,ref bool __4,ref bool __6)
        {
            if(active==null || active.weaponPose!=__instance)return;
            __0=Aiming;
            // A holstered secondary cannot override the player's primary gun.
            __1=__4=__6=false;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(SoldierAppearance),"LateUpdate")]
        static void End(SoldierAppearance __instance)
        {
            if(active==__instance)active.member.CombatProne=priorProne;
            if(active==__instance && !drive.Input.Prone && __instance.visual && !__instance.member.Model.Dead)
                __instance.visual.transform.localRotation=Quaternion.identity;
            active=null;
            drive=null;
        }
    }
}
