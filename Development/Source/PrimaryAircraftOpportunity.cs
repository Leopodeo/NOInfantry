using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // The generic value/armor opportunity can discard parked light aircraft
    // even when a soldier has a clear, penetrable shot. Supply an opportunity
    // only; the native turret, aim solver and Gun/BulletSim do the firing.
    internal static class PrimaryAircraftOpportunity
    {
        private sealed class Sight{internal Aircraft Target;internal float Until;internal Vector3 From,At;internal bool Clear;}
        private static readonly ConditionalWeakTable<Gun,Sight> sights=new ConditionalWeakTable<Gun,Sight>();
        internal static bool Clear(Gun gun,Aircraft target)
        {
            var muzzles=F.Get<Transform[]>(gun,"muzzles");if(muzzles==null||muzzles.Length==0||muzzles[0]==null)return false;
            var from=muzzles[0].position;var sight=sights.GetOrCreateValue(gun);
            if(sight.Target==target&&Time.time<sight.Until&&(from-sight.From).sqrMagnitude<1f&&(target.transform.position-sight.At).sqrMagnitude<4f)return sight.Clear;
            sight.Target=target;sight.From=from;sight.At=target.transform.position;sight.Until=Time.time+.6f;sight.Clear=false;
            int probes=0;
            foreach(var part in target.GetAllParts())
            {
                if(part==null||part.hitPoints<=0)continue;
                foreach(var shape in part.GetComponents<Collider>())
                {
                    if(!shape.enabled||shape.isTrigger||!shape.gameObject.activeInHierarchy)continue;
                    var delta=shape.bounds.center-from;float range=delta.magnitude;
                    if(range<.5f)continue;if(++probes>16)return false;
                    if(!Physics.Raycast(from,delta/range,out var hit,range+.25f,~PhysicsLayers.ExclusionZonesMask.value,QueryTriggerInteraction.Ignore))continue;
                    var impact=hit.collider.GetComponent<IDamageable>();
                    if(impact==null||impact.GetUnit()!=target)continue;
                    float incidence=Mathf.Max(.1f,Vector3.Dot(delta/range,-hit.normal));
                    float penetration=gun.info.pierceDamage*incidence*Mathf.Exp(-gun.info.dragCoef*range/Mathf.Max(1,gun.info.muzzleVelocity));
                    if(penetration<=impact.GetArmorProperties().pierceArmor)continue;
                    sight.Clear=true;return true;
                }
            }
            return false;
        }
        [HarmonyPatch(typeof(CombatAI),"AnalyzeTarget")]
        private static class Opportunity
        {
            private static void Postfix(WeaponStation __0,Unit __1,TrackingInfo __2,float __4,ref OpportunityThreat __result)
            {
                var squad=__1==null?null:__1.GetComponent<Squad>();Unit target;
                if(squad==null||!squad.Initialized||squad.Mode!=SquadMode.Ground||squad.HoldFire||__2==null||!__2.TryGetUnit(out target)||!(target is Aircraft aircraft)||
                   !NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value,target))return;
                var info=__0?.WeaponInfo;if(info==null||!info.gun||info.muzzleVelocity<100||__0.Ammo<=0)return;
                var requirements=info.targetRequirements;if(__4<requirements.minRange||__4>requirements.maxRange)return;
                foreach(var member in squad.Members)
                {
                    if(member.Model.Dead||member.Part.hitPoints<=0||member.Role==Role.Mortar||member.Weapon.info!=info||!(member.Weapon is Gun gun)||gun.GetAmmoTotal()<=0)continue;
                    if(Clear(gun,aircraft))__result=new OpportunityThreat(Mathf.Max(__result.opportunity,.35f),__result.threat);return;
                }
            }
        }
    }
}
