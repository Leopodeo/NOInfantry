using System.Runtime.CompilerServices;
using System.Collections.Generic;
namespace NOInfantry.Squads
{
    // Conservative upper bound from native part armor. Never mutate armor or
    // invent damage. Cache part references, but read live HP/armor on each check.
    internal static class BuildingDamage
    {
        private static readonly ConditionalWeakTable<Unit,List<UnitPart>> parts=new ConditionalWeakTable<Unit,List<UnitPart>>();
        internal static bool CanDamage(Weapon weapon,Unit target)
        {
            var building=target is Building||target is GroundVehicle&&target.GetComponent<Squad>()==null?target:null;
            if(building==null)return true;
            if(weapon==null||weapon.info==null||building.disabled)return false;
            var info=weapon.info;float pierce=info.pierceDamage,blast=info.blastDamage;
            var missile=weapon is MissileLauncher launcher?launcher.missile:
                weapon is Gun gun?F.Get<MissileDefinition>(gun,"guidedProjectile"):
                weapon is DemolitionWeapon?InfantryProjectiles.Charge:null;
            if(missile?.unitPrefab!=null)
            {
                var projectile=missile.unitPrefab.GetComponent<Missile>();
                if(projectile!=null){pierce=projectile.GetPierce();blast=projectile.GetYield();}
            }
            foreach(var part in parts.GetValue(building,b=>b.GetAllParts()))
            {
                if(part==null||part.hitPoints<=0||part.IsDetached())continue;
                var armor=part.GetArmorProperties();
                if(armor==null)return pierce>0||blast>0;
                // Compare before CalcNetDamage to avoid 0/0 on invulnerable parts.
                if(pierce>armor.pierceArmor&&armor.pierceTolerance>0||
                   blast>armor.blastArmor&&armor.blastTolerance>0)return true;
            }
            return false;
        }
        internal static bool TurretCanDamage(Squad squad,Turret turret,Unit target)
        {
            if(!(target is Building)&&!(target is GroundVehicle)||target.GetComponent<Squad>()!=null)return true;
            foreach(var member in squad.Members)
            {
                if(member.Turret==turret)return CanDamage(member.Weapon,target);
                if(member.SecondaryTurret==turret)return CanDamage(member.Secondary,target);
            }
            return true;
        }
    }
}
