using HarmonyLib;
using UnityEngine;
using System.Runtime.CompilerServices;

namespace NOInfantry.Squads
{
    internal static class RotaryMagazine
    {
        internal const int Size=6;
        // A primary or a vehicle gun can also use 40 mm ammo. Only register
        // the cloned infantry secondary that belongs to a grenadier template.
        sealed class Budget { internal int Total; }
        static readonly ConditionalWeakTable<WeaponInfo,Budget> limits=new();
        static int Limit(Gun gun)=>gun.info!=null&&gun.info.shortName=="40mm"&&
            limits.TryGetValue(gun.info,out var limit)?limit.Total:0;

        internal static void Split(int total,bool loading,out int chamber,out int spare)
        {
            // Reserve magazines must be whole. A nonstandard supply therefore
            // starts with its partial drum, with no free rounds on restore.
            chamber=total<=0||loading&&total%Size==0?0:1+(total-1)%Size;
            spare=total<=0?0:(total-1)/Size;
        }
        static void Set(Gun gun,int total,bool loading)
        {
            Split(total,loading,out int chamber,out int spare);
            if(!loading||chamber>0||total==0)F.Set(gun,"timeUntilReload",0f);
            F.Set(gun,"bulletsLoaded",chamber);
            F.Set(gun,"magazines",spare);
            gun.ammo=total;
        }
        [HarmonyPatch(typeof(CombatBalance),"Apply")]
        static class Configure
        {
            static void Postfix(Squad __0)
            {
                foreach(var m in __0.Members)
                {
                    if(m.Role!=Role.Grenadier||m.Secondary is not Gun g||!g||!g.info||g.info.shortName!="40mm")continue;
                    int total=CombatBalance.Enabled&&!ParachutePlan.Capable(__0.Spec)?
                        Plugin.GroundGrenades.Value:Plugin.ParaGrenades.Value;
                    limits.GetOrCreateValue(g.info).Total=total;
                    g.info.weaponName="M32A1 40 mm HEDP";
                    g.info.fireInterval=.4f;
                    F.Set(g,"fireRate",150f);F.Set(g,"fireInterval",.4f);
                    F.Set(g,"reloadTime",4.8f);
                    F.Set(g,"magazineCapacity",Size);
                    F.Set(g,"maxMagazines",(total-1)/Size);
                    Set(g,total,false);
                }
            }
        }
        [HarmonyPatch(typeof(Gun),"Awake")]
        static class FirstLoad
        {
            static void Postfix(Gun __instance)
            {
                int limit=Limit(__instance);
                if(limit>0&&limit%Size!=0)Set(__instance,limit,false);
            }
        }
        [HarmonyPatch(typeof(Gun),"GetFullAmmo")]
        static class Capacity
        {
            static void Postfix(Gun __instance,ref int __result)
            {
                int limit=Limit(__instance);
                if(limit>0)__result=limit;
            }
        }
        [HarmonyPatch(typeof(Gun),"Rearm")]
        static class Supply
        {
            static void Postfix(Gun __instance)
            {
                int limit=Limit(__instance);
                if(limit>0)Set(__instance,Mathf.Clamp(__instance.ammo,0,limit),false);
            }
        }
        [HarmonyPatch(typeof(ShortAT),"Restore")]
        static class Snapshot
        {
            static bool Prefix(Weapon __0,int __1)
            {
                if(__0 is not Gun gun||!gun||Limit(gun)==0)return true;
                Set(gun,Mathf.Clamp(__1,0,100),F.Get<float>(gun,"timeUntilReload")>0);
                return false;
            }
        }
    }
}
