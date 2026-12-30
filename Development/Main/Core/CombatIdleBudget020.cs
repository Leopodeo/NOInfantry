using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class CombatIdleBudget
    {
        sealed class State
        {
            internal float NextCheck,ForcedUntil;
            internal bool Sleeping;
            internal readonly List<Turret> Turrets=new List<Turret>();
            internal readonly List<Gun> Guns=new List<Gun>();
        }
        static readonly Dictionary<Squad,State> states=new Dictionary<Squad,State>();
        static readonly HashSet<Weapon> suspended=new HashSet<Weapon>();
        internal static bool Suspended(Weapon w){return w!=null&&suspended.Contains(w);}
        internal static void Reset(){foreach(var s in new List<Squad>(states.Keys))Clear(s);suspended.Clear();}
        internal static void Clear(Squad s){State state;if(states.TryGetValue(s,out state)){Restore(s,state);states.Remove(s);}}
        static void Restore(Squad s,State state)
        {
            if(s!=null&&s.Members!=null)foreach(var m in s.Members)
            {
                if(m==null||m.Model.Dead||m.Part.hitPoints<=0)continue;
                if(s.Mode==SquadMode.Ground){if(m.Turret!=null)m.Turret.enabled=true;if(m.SecondaryTurret!=null)m.SecondaryTurret.enabled=true;}
                if(s.Mode==SquadMode.Ground){var g=m.Weapon as Gun;if(g!=null&&state.Guns.Contains(g))g.enabled=true;g=m.Secondary as Gun;if(g!=null&&state.Guns.Contains(g))g.enabled=true;}
            }
            foreach(var g in state.Guns)suspended.Remove(g);
            state.Guns.Clear();state.Turrets.Clear();state.Sleeping=false;
        }
        static bool WeaponReaches(Weapon weapon,float square,float radius)
        {
            if(weapon==null||weapon.info==null||weapon.GetAmmoTotal()<=0)return false;
            float reach=weapon.info.targetRequirements.maxRange+100f+Mathf.Max(0,radius);
            return square<=reach*reach;
        }
        internal static bool NearEnemy(Squad s)
        {
            var hq=s.Vehicle.HQ.Value;if(hq==null)return true;
            var contacts=NativeContacts.For(hq);
            if(contacts.Length==0)return false;
            var at=s.transform.position;
            float outerRange=0f;
            bool mortarEnabled=s.MortarAutomatic||MortarOrders.HasMission(s);
            foreach(var m in s.Members)
            {
                if(m.Model.Dead||m.Part.hitPoints<=0)continue;
                if((m.Role!=Role.Mortar||mortarEnabled)&&m.Weapon!=null&&m.Weapon.info!=null)
                    outerRange=Mathf.Max(outerRange,m.Weapon.info.targetRequirements.maxRange);
                if(m.Secondary!=null&&m.Secondary.info!=null)
                    outerRange=Mathf.Max(outerRange,m.Secondary.info.targetRequirements.maxRange);
            }
            foreach(var target in contacts)
            {
                if(target==null||target.disabled||target==s.Vehicle||target.HQ.Value==null||target.HQ.Value==hq)continue;
                float square=(target.transform.position-at).sqrMagnitude;
                float outer=outerRange+100f+Mathf.Max(0f,target.maxRadius);
                if(square>outer*outer)continue;
                foreach(var m in s.Members)
                {
                    if(m.Model.Dead||m.Part.hitPoints<=0)continue;
                    if(m.Role!=Role.Mortar||mortarEnabled)
                        if(!(target is Missile)&&WeaponReaches(m.Weapon,square,target.maxRadius))return true;
                    if(m.Secondary!=null&&LauncherLoadout.Appropriate(m,target)&&WeaponReaches(m.Secondary,square,target.maxRadius))return true;
                }
            }
            return false;
        }
        internal static void WakeNow(Squad s)
        {
            if(s==null)return;State state;
            if(!states.TryGetValue(s,out state))states[s]=state=new State();
            if(state.Sleeping)Restore(s,state);
            state.ForcedUntil=Time.time+4f;state.NextCheck=0;IdleMaintenance.Wake(s);
        }
        internal static bool Sleeping(Squad s){State state;return s!=null&&states.TryGetValue(s,out state)&&state.Sleeping;}
        static void StopTurret(Turret t,State state){if(t!=null&&t.enabled){state.Turrets.Add(t);t.enabled=false;}}
        static void StopGun(Weapon weapon,State state)
        {
            var g=weapon as Gun;if(g==null||suspended.Contains(g))return;
            // Keep native reload countdowns and post-shot sound settling running.
            if(g.GetAmmoLoaded()<=0||F.Get<float>(g,"timeUntilReload")>0||Time.timeSinceLevelLoad-F.Get<float>(g,"lastFired")<1.5f)return;
            CombatSafety.ReleaseTrigger(g);state.Guns.Add(g);suspended.Add(g);g.enabled=false;
        }
        internal static void Tick(Squad s)
        {
            if(s==null||!s.Server||s.Vehicle.disabled)return;
            if(Plugin.IdleCombatBudget==null||!Plugin.IdleCombatBudget.Value){Clear(s);return;}
            State state;if(!states.TryGetValue(s,out state))states[s]=state=new State();
            if(s.Mode!=SquadMode.Ground){if(state.Sleeping)Restore(s,state);return;}
            if(s.Combat.UnderFire||s.HasDestination||s.WalkingSpeed>.05f||Time.time<state.ForcedUntil||MortarOrders.HasMission(s)||IndirectFire.Owns(s))
            {if(state.Sleeping)Restore(s,state);state.NextCheck=0;return;}
            if(Time.time<state.NextCheck)return;
            bool sleep=!NearEnemy(s);
            if(sleep!=state.Sleeping)
            {
                if(!sleep)Restore(s,state);
                else{state.Sleeping=true;foreach(var m in s.Members){if(m.Model.Dead||m.Part.hitPoints<=0)continue;StopTurret(m.Turret,state);StopTurret(m.SecondaryTurret,state);}}
                InfantryDiagnostics.Event(sleep?"combat_idle":"combat_awake",s,"actual squad weapons/contact type determine sensor wake range");
            }
            if(sleep&&Plugin.IdleMaintenanceBudget.Value)
                foreach(var m in s.Members){if(m.Model.Dead||m.Part.hitPoints<=0)continue;StopGun(m.Weapon,state);StopGun(m.Secondary,state);}
            else if(state.Guns.Count>0)
            {foreach(var g in state.Guns){suspended.Remove(g);if(g!=null)g.enabled=true;}state.Guns.Clear();}
            state.NextCheck=Time.time+.45f+(s.Vehicle.persistentID.Id%59)*.0016f;
        }
    }
    [HarmonyPatch(typeof(UnitPart),"TakeDamage")]
    internal static class IdleSquadDamageWake
    {
        private static void Prefix(UnitPart __instance,out float __state)=>__state=__instance.hitPoints;
        private static void Postfix(UnitPart __instance,PersistentID __5,float __state)
        {
            var unit=__instance.parentUnit;
            if(unit is Aircraft aircraft && aircraft.IsServer && __instance.hitPoints<__state && __5.TryGetUnit(out var attacker))
                CabinDefense.Alert(aircraft,attacker);
            if(unit==null||!Catalog.Is(unit.definition)||__instance.hitPoints>=__state)return;
            var squad=unit.GetComponent<Squad>();
            var victim=squad?.Find(__instance);
            if(victim==null||!squad.Server||FieldOperators.Detached(victim))return;
            CombatIdleBudget.WakeNow(squad);
            if(__5.TryGetUnit(out var source))squad.Combat.Hit(squad,victim,source);
        }
    }
}
