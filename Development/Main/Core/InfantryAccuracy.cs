using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    [HarmonyPatch(typeof(Gun),"Fire")]
    internal static class InfantryAccuracy
    {
        private sealed class Binding { internal Member Member;internal float Base; }
        private static readonly ConditionalWeakTable<Gun,Binding> bindings=new ConditionalWeakTable<Gun,Binding>();
        private static Binding Bind(Gun gun)
        {
            var squad=gun.attachedUnit.GetComponent<Squad>();
            if(squad!=null)foreach(var m in squad.Members)if(m.Weapon==gun)return new Binding{Member=m,Base=F.Get<float>(gun,"bulletSpread")};
            return new Binding();
        }
        internal static float Spread(Member m,Unit target,float original)
        {
            if(m==null||target==null||m.Role==Role.Mortar||AirDefense.HasCannon(m.Owner.Spec,m.Role))return original;
            if(PrecisionWeapons.Heavy(m))return target.GetComponent<Squad>()!=null?0f:.0006f;
            float distance=Vector3.Distance(m.Part.transform.position,target.transform.position);
            float falloff=Mathf.Clamp01((distance-250f)/850f);
            float pressure=m.Owner.Combat.UnderFire?1.2f:1f;
            return original*Mathf.Lerp(.65f,2.2f,falloff*falloff)*pressure;
        }
        private static void Prefix(Gun __instance,Unit __1)
        {
            if(__instance.attachedUnit==null||!Catalog.Is(__instance.attachedUnit.definition))return;
            var binding=bindings.GetValue(__instance,Bind);
            if(binding.Member!=null)F.Set(__instance,"bulletSpread",Spread(binding.Member,__1,binding.Base));
        }
    }
}
