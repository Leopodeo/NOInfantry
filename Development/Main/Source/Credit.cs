using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One persistent unit represents an entire squad. Giving it a player would
    // also pay that player for the AI's shots. Bind just the operator's rounds
    // to the shooter at launch, even when they change soldier before impact.
    [HarmonyPatch]
    internal static class VcsCredit
    {
        sealed class Shot
        {
            internal PersistentID Source;
            internal Player Player;
        }

        internal static void Charge(Player player,PersistentID source,Missile round)
        {
            if(!round||!round.IsServer||!player)return;
            rounds.Remove(round);
            rounds.Add(round,new Shot{Source=source,Player=player});
        }
        internal static void Grenade(Player player,PersistentID source,Vector3 position)
        {
            var prior=current;
            try
            {
                current=new Shot{Source=source,Player=player};
                DamageEffects.BlastFrag(.34f,position,source,PersistentID.None);
            }
            finally{current=prior;}
        }

        sealed class Share
        {
            internal Shot Shot;
            internal float Damage;
        }

        [ThreadStatic] static Shot current;
        internal static Player SourcePlayer(PersistentID source)=>current!=null&&current.Source.Id==source.Id?current.Player:null;
        static readonly ConditionalWeakTable<object,Shot> rounds=new();
        static readonly ConditionalWeakTable<Unit,List<Share>> contributions=new();

        [HarmonyPatch]
        static class Launch
        {
            static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(Gun),"SpawnBullet");
                yield return AccessTools.Method(typeof(MissileLauncher),"Fire");
            }
            static void Prefix(Weapon __instance,out Shot __state)
            {
                __state=current;current=null;
                if(!(__instance.attachedUnit is GroundVehicle source)||!source.IsServer)return;
                if(VcsVehicle.Shooter(__instance) is Player operatorPlayer)
                {current=new Shot{Source=source.persistentID,Player=operatorPlayer};return;}
                if(!VcsLink.AnyLease)return;
                var m=InfantryTurretIndex.Shooter(__instance);
                var d=VcsMotor.Driver(m);
                if(d==null||!m.Owner||!m.Owner.Server||!VcsLink.Active(m.Owner,m.RuntimeIndex))return;
                // Gun.Fire only requests a trigger. The native physics tick can
                // emit a 40 mm or RPG round after the issuing scope has ended.
                bool direct=d.Pulling&&d.Gun==__instance;
                bool launcher=VcsLauncher.Permitted(m,__instance)||VcsLauncher.ManualEmission(m,d,__instance);
                bool mortar=d.Slot==2&&m.Weapon==__instance&&VcsIndirect.Active(m);
                if(!direct&&!launcher&&!mortar)return;
                var p=VcsLink.Controller(m.Owner);
                if(p&&p.HQ&&p.HQ==source.NetworkHQ)
                    current=new Shot{Source=source.persistentID,Player=p};
            }
            static void Finalizer(Shot __state)=>current=__state;
        }

        [HarmonyPostfix,HarmonyPatch(typeof(BulletSim.Bullet),MethodType.Constructor,
            new[]{typeof(Vector3),typeof(BulletSim.TracerView),typeof(float),typeof(bool),typeof(bool),typeof(Unit),typeof(PersistentID)})]
        static void Round(BulletSim.Bullet __instance)
        {
            if(current!=null)rounds.Add(__instance,current);
        }

        [HarmonyPostfix,HarmonyPatch(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),
            typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)})]
        static void MissileSpawn(Missile __result)
        {
            if(current==null||!__result)return;
            rounds.Remove(__result);
            rounds.Add(__result,current);
        }

        [HarmonyPatch]
        static class Impact
        {
            static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(BulletSim.Bullet),"TrajectoryTrace");
                yield return AccessTools.Method(typeof(Missile),"PenetrateObject");
                yield return AccessTools.Method(typeof(Missile),"Detonate");
            }
            static void Prefix(object __instance,out Shot __state)
            {
                __state=current;
                rounds.TryGetValue(__instance,out current);
            }
            static void Finalizer(Shot __state)=>current=__state;
        }

        // Missile.ExplosionForceOnPhysicsFrame yields before applying shrapnel.
        // BlastFrag receives the missile ID separately from the launcher's ID.
        [HarmonyPatch(typeof(DamageEffects),"BlastFrag")]
        static class Blast
        {
            static void Prefix(PersistentID __3,out Shot __state)
            {
                __state=current;
                if(__3.Id!=0&&__3.TryGetUnit(out var unit)&&unit is Missile)
                    rounds.TryGetValue(unit,out current);
            }
            static void Finalizer(Shot __state)=>current=__state;
        }

        [HarmonyPostfix,HarmonyPatch(typeof(Unit),"RecordDamage")]
        static void Record(Unit __instance,PersistentID __0,float __1)
        {
            var shot=current;
            if(shot==null||shot.Source.Id!=__0.Id||!__instance.IsServer||!(__1>0)||
                !shot.Player||!shot.Player.HQ||!__instance.NetworkHQ||shot.Player.HQ==__instance.NetworkHQ)return;
            VcsFeedback.Emit(shot.Player,VcsFeedback.Hit);
            var list=contributions.GetOrCreateValue(__instance);
            foreach(var share in list)
                if(share.Shot.Source.Id==__0.Id&&share.Shot.Player==shot.Player)
                {share.Damage+=__1;return;}
            list.Add(new Share{Shot=shot,Damage=__1});
        }

        [HarmonyPostfix,HarmonyPatch(typeof(Unit),"ReportKilled",new[]{typeof(KillCause)})]
        static void Reward(Unit __instance)
        {
            if(!contributions.TryGetValue(__instance,out var list))return;
            contributions.Remove(__instance);
            if(!__instance.IsServer||!__instance.NetworkHQ||!MessageManager.i||
                !UnitRegistry.TryGetPersistentUnit(__instance.persistentID,out _))return;
            var damage=F.Get<Dictionary<PersistentID,float>>(__instance,"damageCredit");
            if(damage==null)return;
            float total=0;
            foreach(float amount in damage.Values)total+=amount;
            if(!(total>0))return;
            // Native ReportKilled already handles faction funds, team score and
            // any persistent owner (including NOInfantry field emplacements).
            // Apply just the missing individual share with its native 1% cutoff.
            var rewards=new Dictionary<Player,float>();
            foreach(var share in list)
            {
                var shot=share.Shot;
                var p=shot.Player;
                if(!p||!p.HQ||p.HQ==__instance.NetworkHQ||
                    !damage.TryGetValue(shot.Source,out var recorded)||
                    !UnitRegistry.TryGetPersistentUnit(shot.Source,out var source)||
                    source.player!=null||source.GetHQ()!=p.HQ)continue;
                float fraction=Mathf.Min(recorded,share.Damage)/total;
                if(fraction<.01f)continue;
                rewards.TryGetValue(p,out float prior);
                rewards[p]=prior+fraction;
            }
            foreach(var reward in rewards)
                {
                    reward.Key.HQ.ReportKillAction(reward.Key,__instance,Mathf.Min(reward.Value,1f));
                    VcsFeedback.Emit(reward.Key,VcsFeedback.Kill);
                }
        }
    }

    internal static partial class VcsLauncher
    {
        internal static bool ManualEmission(Member m,VcsMotor.Drive d,Weapon w)=>
            d.Slot==1&&m.Secondary==w&&w is Gun gun&&gun.info&&
            (InfantryProjectiles.IsRocket(gun.info)||gun.info.shortName=="40mm")&&
            sights.TryGetValue(m,out var sight)&&sight.Weapon==gun&&sight.Driver==d;
    }
}
