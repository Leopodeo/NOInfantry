using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Retain the native joint and rope break limits. The carriage hangs from
    // a bridle above its centre of mass and retains the swing it had at release.
    [HarmonyPatch(typeof(SlingloadHook),"ApplyState")]
    internal static class FieldSling
    {
        private static void Postfix(SlingloadHook __instance,Unit __0,SlingloadHook.DeployState __1)
        {
            if((int)__1!=2||__0==null||__0.GetComponent<FieldWeapon>()==null)return;
            var body=__0.rb;
            var joint=F.Get<ConfigurableJoint>(__instance,"joint");
            var winch=F.Get<Transform>(__instance,"winch");
            if(body==null||joint==null||winch==null)return;
            var anchor=body.centerOfMass+Vector3.up*Mathf.Max(.48f,__0.definition.height*.32f);
            joint.connectedAnchor=anchor;
            float distance=Vector3.Distance(winch.position,body.transform.TransformPoint(anchor));
            F.Set(__instance,"lineLength",Mathf.Clamp(distance,.3f,__instance.GetLineMaxLength()));
            var limit=joint.linearLimit;
            limit.limit=Mathf.Clamp(distance,.3f,__instance.GetLineMaxLength());
            limit.bounciness=0;
            joint.linearLimit=limit;
            var spring=joint.linearLimitSpring;
            spring.damper=Mathf.Clamp(body.mass*3.5f,1000f,6500f);
            joint.linearLimitSpring=spring;
        }

        [HarmonyPatch(typeof(Aircraft),"SetSlingLoadAttachment")]
        private static class RejectInternalCargo
        {
            private static bool Prefix(Unit __0,SlingloadHook.DeployState __1)
            {
                if((int)__1!=2 || __0==null)return true;
                var field=__0.GetComponent<FieldWeapon>();
                return field==null||FieldCabin.CarrierId(field)==0;
            }
        }
    }
}
