using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class CombatSafety
    {
        internal static void Reset(){MortarTrajectory.Reset();RocketTrajectory.Reset();}
        internal static bool MortarClear(Squad squad,Member member,Unit target)
        {
            if(squad.Mode!=SquadMode.Ground||!squad.DugIn||squad.HasDestination||squad.WalkingSpeed>.02f||target==null||target.disabled||target is Aircraft||target is Missile||target==squad.Vehicle)return false;
            // Briefly measure new contacts before an irreversible launch. A
            // transform-driven target can have zero native Rigidbody velocity.
            if(!MortarFireControl.MotionReady(target))return false;
            var own=squad.Vehicle.HQ.Value;if(own!=null&&target.HQ.Value==own)return false;
            var gun=member.Weapon as Gun;if(gun==null)return false;var muzzles=F.Get<Transform[]>(gun,"muzzles");if(muzzles==null||muzzles.Length==0||muzzles[0]==null)return false;var start=muzzles[0].position;
            if(squad.LastTransport!=null&&(PhysicalRopes.Deployed(squad.LastTransport)||Vector3.Distance(start,squad.LastTransport.transform.position)<18f))return false;
            float speed;Vector3 aim;return MortarTrajectory.Try(gun,target,out speed,out aim);
        }
        internal static bool FriendlyImpactClear(Squad squad,GlobalPosition point)
        {
            return FriendlyImpactClear(squad.Vehicle,point);
        }
        internal static bool FriendlyImpactClear(Unit owner,GlobalPosition point)
        {
            var hq=owner.HQ.Value as FactionHQ;if(hq==null)return false;
            var at=point.ToLocalPosition();
            foreach(var id in hq.factionUnits)
            {
                Unit unit;if(!id.TryGetUnit(out unit)||unit==null||unit.disabled||unit.HQ.Value!=hq)continue;
                if(unit is Scenery&&!ShotPath.IsPhysicalLayer(unit.gameObject.layer))continue;
                var team=unit.GetComponent<Squad>();
                if(team!=null){foreach(var m in team.Members)if(m.Part.hitPoints>0&&!m.Model.Dead&&Vector3.Distance(m.Part.transform.position,at)<15f)return false;}
                else if(Vector3.Distance(unit.transform.position,at)<15f+Mathf.Min(unit.maxRadius,30f))return false;
            }
            return true;
        }
        internal static bool MortarPointClear(Squad squad,Member member,GlobalPosition point)
        {
            if(squad.Mode!=SquadMode.Ground||!squad.DugIn||squad.HasDestination||squad.WalkingSpeed>.02f)return false;
            var gun=member.Weapon as Gun;if(gun==null)return false;
            var muzzles=F.Get<Transform[]>(gun,"muzzles");if(muzzles==null||muzzles.Length==0)return false;
            if(squad.LastTransport!=null&&(PhysicalRopes.Deployed(squad.LastTransport)||Vector3.Distance(muzzles[0].position,squad.LastTransport.transform.position)<18f))return false;
            float speed;Vector3 aim;
            return FriendlyImpactClear(squad,point)&&MortarTrajectory.Try(gun,point,Vector3.zero,null,out speed,out aim);
        }

        internal static void ReleaseTrigger(Weapon weapon)
        {
            var gun=weapon as Gun;if(gun==null)return;
            // A disabled Gun does not run Update, so its held-trigger counter can
            // remain at zero throughout transport. Enabling it must not fire that
            // old pull. Native targeting can issue a new Fire call normally.
            F.Set(gun,"ticksSinceTriggerPull",2);F.Set(gun,"queuedBullets",0f);
        }
        internal static void ReleaseTriggers(Squad squad)
        {foreach(var member in squad.Members){ReleaseTrigger(member.Weapon);ReleaseTrigger(member.Secondary);}}
    }
}

