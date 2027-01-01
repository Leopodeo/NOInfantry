using System;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Use the host's resolved penetration, including the native hit-claim path.
    // Only the direct bullet branch is eligible. No blast or DOT multipliers.
    [HarmonyPatch(typeof(DamageEffects), "ArmorPenetrate")]
    internal static class InfantryBullet
    {
        internal struct Path
        {
            internal Ray Ray;
            internal bool Valid, SmallArm;
            internal PersistentID Source;
        }
        [ThreadStatic] static Path current;
        static void Prefix(Vector3 __0,Vector3 __1,float __3,float __4,PersistentID __5,out Path __state)
        {
            __state=current;
            current=default;
            if(__4>0||__3<=0||__1.sqrMagnitude<1||Squad.Live.Count==0)return;
            current=new Path{Ray=new Ray(__0,__1.normalized),Source=__5,Valid=true,
                SmallArm=__3<50&&__5.TryGetUnit(out var unit)&&unit&&Catalog.Is(unit.definition)};
        }
        static void Finalizer(Path __state)=>current=__state;

        internal static bool Head(Member m,Ray path)
        {
            // Pose changes update the capsule itself, including the forward
            // axis when prone. Check the cap hit, not the height above terrain.
            var c=m.Hitbox;
            if(!c||!c.enabled||!c.Raycast(path,out var hit,128f))return false;
            var p=c.transform.InverseTransformPoint(hit.point)-c.center;
            float axial=p[c.direction];
            return axial>=c.height*.5f-.30f;
        }
        [HarmonyPatch(typeof(UnitPart), "TakeDamage")]
        static class Direct
        {
            static void Prefix(UnitPart __instance,ref float __0,float __2,ref float __4,PersistentID __5)
            {
                if(!current.Valid||__0<=0||__2!=0||__5.Id!=current.Source.Id||__instance.hitPoints<=0)return;
                if(!(__instance.parentUnit is GroundVehicle u)||!u.IsServer||u.disabled||
                   !u.TryGetComponent<Squad>(out var s)||!s.Initialized)return;
                var m=s.Find(__instance);
                if(m==null||m.Model.Dead)return;
                if(Head(m,current.Ray))
                    __4=Mathf.Max(__4,__instance.hitPoints+100f);
                else if(current.SmallArm)__0*=1.70f;
            }
        }
    }
}
