using UnityEngine;
namespace NOInfantry.Squads {
internal static class MortarSettings {
static float applied=-1;
static void Apply(Squad s){if(s==null||s.Members==null)return;foreach(var m in s.Members){if(m==null||m.Role!=Role.Mortar||m.Weapon==null)continue;var g=m.Weapon as Gun;if(g==null)continue;bool heavy=g.info.shortName=="120mm"||SupportTeams.Cannon(g.info);var req=g.info.targetRequirements;req.maxRange=SupportTeams.Cannon(g.info)?SupportTeams.CannonRange:Mathf.Max(heavy?3000:200,Plugin.MortarRange.Value);g.info.targetRequirements=req;g.info.muzzleVelocity=SupportTeams.Cannon(g.info)?SupportTeams.CannonSpeed:MortarBallistics.MaximumSpeed(heavy);g.info.maxSpeed=g.info.muzzleVelocity;}MortarFireControl.OnDesignated(s);}
internal static void Tick(){if(Plugin.MortarRange==null||Mathf.Approximately(applied,Plugin.MortarRange.Value)||Catalog.Definitions.Count==0)return;applied=Plugin.MortarRange.Value;foreach(var d in Catalog.Definitions)Apply(d.unitPrefab.GetComponent<Squad>());foreach(var s in Squad.Live)Apply(s);foreach(var d in new[]{InfantryProjectiles.Mortar,InfantryProjectiles.HeavyMortar})if(d!=null){var info=d.unitPrefab.GetComponent<Missile>().GetWeaponInfo();if(info!=null){info.muzzleVelocity=MortarBallistics.MaximumSpeed(d==InfantryProjectiles.HeavyMortar);info.maxSpeed=info.muzzleVelocity;}}MortarTrajectory.Reset();}
}}
