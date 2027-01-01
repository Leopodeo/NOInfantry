using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class PrecisionWeapons
    {
        internal static bool Twenty(string key)=>key=="SNIPER_TEAM"||key=="SOLO_SNIPER";
        internal static bool Heavy(Member m)=>m!=null&&m.Role==Role.Sniper&&
            Twenty(m.Owner.Spec.Key);
        internal static bool Embedded(Member m)=>m!=null&&m.Role==Role.Sniper&&!Heavy(m);
        internal static void Configure(TeamSpec spec,Role role,Gun gun)
        {
            if(role!=Role.Sniper)return;
            if(Twenty(spec.Key))
            {
                var heavy=gun.info;
                heavy.name=heavy.weaponName="Infantry 20 mm precision rifle";heavy.shortName="20 mm AMR";
                heavy.pierceDamage=122f;heavy.blastDamage=0;heavy.armorTierEffectiveness=2;
                heavy.massPerRound=.31f;heavy.muzzleVelocity=920f;heavy.fireInterval=3.75f;
                heavy.costPerRound=Economy.Dollars(70);
                var envelope=heavy.targetRequirements;envelope.maxRange=3100f;heavy.targetRequirements=envelope;
                F.Set(gun,"magazineCapacity",3);F.Set(gun,"magazines",5);F.Set(gun,"fireRate",16f);
                F.Set(gun,"reloadTime",4.8f);F.Set(gun,"bulletSpread",.00058f);
                return;
            }
            var info=gun.info;info.name=info.weaponName="Squad 7.62 marksman rifle";info.shortName="7.62 DMR";info.dragCoef=.067f;F.Set(gun,"bulletSelfDestruct",7f);
            info.pierceDamage=26f;info.blastDamage=0;info.massPerRound=.024f;info.muzzleVelocity=840f;info.fireInterval=.65f;
            info.costPerRound=Economy.Dollars(2);var req=info.targetRequirements;req.maxRange=2500f;info.targetRequirements=req;
            F.Set(gun,"magazineCapacity",20);F.Set(gun,"magazines",4);F.Set(gun,"fireRate",92f);F.Set(gun,"reloadTime",3.1f);F.Set(gun,"bulletSpread",.00030f);
        }
        internal static bool ClearShot(Member member)
        {
            var target=member.Turret.GetTarget();if(target==null||target.GetComponent<Squad>()==null)return true;
            var solver=F.Get<AimSolver>(member.Turret,"aimSolver");var muzzles=F.Get<Transform[]>(member.Weapon,"muzzles");
            if(solver==null||muzzles==null||muzzles.Length==0)return false;
            var point=InfantryAimPoints.TargetPosition(target,solver).ToLocalPosition();
            return ShotPath.Segment(muzzles[0].position,point,member.Owner.Vehicle,target);
        }
        private sealed class Profiles{internal Member Member;internal WeaponInfo Infantry;internal BulletSim InfantrySim,OrdinarySim;}
        private static readonly ConditionalWeakTable<Gun,Profiles> profiles=new ConditionalWeakTable<Gun,Profiles>();
        private static Profiles Bind(Gun gun)
        {var s=gun.attachedUnit?.GetComponent<Squad>();return new Profiles{Member=s?.Members.FirstOrDefault(m=>m.Weapon==gun)};}
        [HarmonyPatch(typeof(Gun),"SpawnBullet")]
        private static class NativePrecisionRound
        {
            private static void Prefix(Gun __instance)
            {
                if(__instance.attachedUnit==null||!Catalog.Is(__instance.attachedUnit.definition))return;
                var p=profiles.GetValue(__instance,Bind);if(!Heavy(p.Member))return;
                var target=p.Member.Turret.GetTarget();bool infantry=target!=null&&target.GetComponent<Squad>()!=null;
                var existing=F.Get<BulletSim>(__instance,"bulletSim");
                if(existing!=null&&existing!=p.InfantrySim)p.OrdinarySim=existing;
                var selected=infantry?p.InfantrySim:p.OrdinarySim;
                if(selected==null)
                {
                    var original=__instance.info;
                    if(infantry)
                    {
                        if(p.Infantry==null){p.Infantry=Object.Instantiate(original);p.Infantry.pierceDamage=Mathf.Max(300f,original.pierceDamage);}
                        __instance.info=p.Infantry;
                    }
                    try{selected=BulletSim.Create(__instance.attachedUnit,__instance,p.Member.Turret);}
                    finally{__instance.info=original;}
                    if(infantry)p.InfantrySim=selected;else p.OrdinarySim=selected;
                }
                // Each immutable native simulator retains its own damage info;
                // changing targets cannot alter rounds already in flight.
                F.Set(__instance,"bulletSim",selected);
            }
        }
    }
}
