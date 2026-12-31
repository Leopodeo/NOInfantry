using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class MortarOrders
    {
        private static readonly Dictionary<Squad,Unit> targets=new Dictionary<Squad,Unit>();
        private sealed class PointMission{internal GlobalPosition Point;internal int Remaining;}
        private static readonly Dictionary<Squad,PointMission> points=new Dictionary<Squad,PointMission>();
        internal static void Reset(){IndirectFire.Reset();targets.Clear();points.Clear();MortarSalvos.Reset();MortarPointFire.Reset();}
        internal static void Clear(Squad s){IndirectFire.CancelCrew(s);ClearActive(s);}
        internal static void ClearActive(Squad s){targets.Remove(s);PointMission mission;if(points.TryGetValue(s,out mission)){points.Remove(s);MortarPointFire.Publish(s,mission.Point,0);}}
        internal static void MirrorPoint(Squad squad,GlobalPosition point,byte remaining)
        {if(remaining==0)points.Remove(squad);else{points[squad]=new PointMission{Point=point,Remaining=remaining};squad.MortarAutomatic=false;}}
        internal static bool HasMission(Squad squad)=>Target(squad)!=null||points.ContainsKey(squad);
        internal static bool TryPoint(Squad squad,out GlobalPosition point)
        {PointMission mission;if(points.TryGetValue(squad,out mission)&&mission.Remaining>0){point=mission.Point;return true;}point=default(GlobalPosition);return false;}
        internal static int PointRounds(Squad squad){PointMission mission;return points.TryGetValue(squad,out mission)?mission.Remaining:0;}
        internal static void PointFired(Squad squad)
        {
            PointMission mission;if(!points.TryGetValue(squad,out mission))return;
            mission.Remaining--;
            InfantryDiagnostics.Event("mortar_point_round",squad,"remaining="+mission.Remaining);
            if(mission.Remaining<=0){points.Remove(squad);CombatSafety.ReleaseTriggers(squad);MortarFireControl.OnDesignated(squad);SquadNet.Dirty=true;}
        }
        internal static Unit Target(Squad squad)
        {Unit target;return targets.TryGetValue(squad,out target)&&target!=null&&!target.disabled?target:null;}
        internal static bool MayFire(Squad squad,Unit target)
        {return (squad.MortarAutomatic||target!=null&&Target(squad)==target)&&CannonRules.Problem(squad,target,default)==null;}
        // A target in the F7 contact list is not automatically within the
        // ballistic range of any selected mortar. Explain this before the
        // network request, and enforce the same check on the host.
        internal static string RangeProblem(Squad squad,Unit target)
        {
            if(squad==null||squad.Vehicle==null||squad.Vehicle.disabled)return "mortar squad unavailable";
            if(Crockett.Is(squad)&&!Crockett.Allowed)return Crockett.Locked;
            if(target==null||target.disabled)return "target unavailable";
            if(target is Aircraft||target is Missile)return "target must be a ground unit";
            if(squad.Members==null)return "mortar crew not ready";
            var member=squad.Members.FirstOrDefault(m=>m!=null&&m.Role==Role.Mortar&&m.Part!=null&&m.Part.hitPoints>0&&m.Model!=null&&!m.Model.Dead);
            if(member==null)return "no living mortar operator";
            var gun=member.Weapon as Gun;
            if(gun==null)return "mortar gun not initialized";
            if(!BuildingDamage.CanDamage(gun,target))return "weapon cannot damage this building";
            var muzzles=F.Get<Transform[]>(gun,"muzzles");
            if(muzzles==null||muzzles.Length==0||muzzles[0]==null)return "mortar muzzle missing";
            Vector3 delta=target.transform.position-muzzles[0].position;
            float flat=new Vector2(delta.x,delta.z).magnitude;
            if(flat<35f)return "too close (minimum 35 m)";
            float maximum=gun.info.targetRequirements.maxRange;
            if(flat>maximum)return "out of range ("+(flat/1000f).ToString("F1")+" km; maximum "+(maximum/1000f).ToString("F1")+" km)";
            var restriction=CannonRules.Problem(squad,target,default);if(restriction!=null)return restriction;
            Vector3 aim;float charge;
            if(!MortarBallistics.Solution(gun.info,delta,Vector3.zero,out charge,out aim))
                return "no valid ballistic solution at this altitude/distance";
            return null;
        }
        internal static string Designate(Squad squad,Unit target)
        {
            if(target==null||target.disabled||target is Aircraft||target is Missile||!NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value,target))
                return "Mortar: select a currently reported hostile ground target first.";
            string problem=RangeProblem(squad,target);
            if(problem!=null)
            {
                InfantryDiagnostics.Event("mortar_order_rejected",squad,problem+" for "+target.unitName);
                return "Mortar: cannot target "+target.unitName+": "+problem+".";
            }
            if(squad.HasDestination&&squad.ManualDestination)return "Mortar: finish the explicit movement order or select HOLD before assigning fire.";
            squad.RememberHold();squad.SetDugIn(true);squad.MortarAutomatic=false;squad.AutonomousObjectives=false;
            points.Remove(squad);targets[squad]=target;
            MortarFireControl.OnDesignated(squad);
            CombatIdleBudget.WakeNow(squad);
            InfantryDiagnostics.Event("mortar_order_accepted",squad,"target="+target.unitName+" #"+target.persistentID.Id);
            return "Mortar target accepted: "+target.unitName+". Firing when stationary, supplied and trajectory clear.";
        }
        internal static string DesignatePoint(Squad squad,GlobalPosition point)
        {
            if(squad==null||!squad.Server||squad.Mode!=SquadMode.Ground||squad.Vehicle.disabled)return "Mortar: select a deployed friendly mortar team.";
            var member=squad.Members.FirstOrDefault(m=>m.Role==Role.Mortar&&m.Part.hitPoints>0&&!m.Model.Dead);
            if(Crockett.Is(squad)&&!Crockett.Allowed)return Crockett.Locked;
            if(member==null||!(member.Weapon is Gun))return "Mortar: no living mortar operator.";
            if(squad.HasDestination&&squad.ManualDestination)return "Mortar: select HOLD or finish the movement order first.";
            GlobalPosition supported;if(!SquadCommandUI.TryMapGround(point,out supported))return "Mortar: choose a supported land surface.";
            supported.y-=Plugin.GroundHeight.Value;
            var gun=(Gun)member.Weapon;var muzzles=F.Get<Transform[]>(gun,"muzzles");
            if(muzzles==null||muzzles.Length==0||muzzles[0]==null)return "Mortar: muzzle is not initialized.";
            int rounds=Mathf.Min(3,SquadSupply.GunAmmo(gun));if(rounds==0)return "Mortar: no shells available; rearm the team first.";
            float distance=Vector3.Distance(muzzles[0].position,supported.ToLocalPosition());
            if(distance<35f||distance>gun.info.targetRequirements.maxRange)return "Mortar: point outside the team's firing range.";
            var restriction=CannonRules.Problem(squad,null,supported);if(restriction!=null)return "120 mm: "+restriction+".";
            if(!CombatSafety.FriendlyImpactClear(squad,supported))return "Mortar: friendly units are too close to that point.";
            squad.RememberHold();squad.SetDugIn(true);squad.MortarAutomatic=false;squad.AutonomousObjectives=false;
            targets.Remove(squad);points[squad]=new PointMission{Point=supported,Remaining=rounds};
            MortarFireControl.OnDesignated(squad);CombatIdleBudget.WakeNow(squad);SquadNet.Dirty=true;
            InfantryDiagnostics.Event("mortar_point_accepted",squad,rounds+" shells at global="+supported);
            return squad.Spec.Name+": "+rounds+"-shell point mission accepted.";
        }
    }
}
