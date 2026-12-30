using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsSquadTactics
    {
        // The native squad fixed step already pauses both its route and the
        // formation during a combat reaction. Leave the queue, objective and
        // revision untouched. A new move supersedes this pause immediately.
        [HarmonyPostfix,HarmonyPatch(typeof(InfantryCombat),nameof(InfantryCombat.Tick))]
        static void PauseForFire(InfantryCombat __instance,Squad __0,ref bool __result)
        {
            if(targets.Count==0||!__0||!__0.Server||!__0.Vehicle||!targets.TryGetValue(__0.Vehicle,out var t)||
               !t.Suppressing||__0.GroundOrderRevision!=t.Revision||__0.HoldFire||!Ground(__0)||
               t.FollowingWhenPaused!=VcsFollow.Active(__0)||
               __instance.WalkingToCover||__0.ChargeOrder!=null||__0.CombatShelter||Time.time<__0.SafeDropUntil)return;
            __instance.PausedAdvance=true;
            __result=true;
        }

        static bool SectorPoint(Member caller,GlobalPosition mark,out GlobalPosition center)
        {
            center=default;
            var d=VcsMotor.Driver(caller);
            if(d==null)return false;
            var s=caller.Owner;
            var eye=caller.Part.transform.position+Vector3.up*(1.62f-.48f*d.Low);
            eye+=VcsLean.Offset(eye,d.Input.Yaw,d.Input.Lean);
            var requested=mark.ToLocalPosition();
            var delta=requested-eye;
            var axis=Quaternion.Euler(d.Input.Pitch,d.Input.Yaw,0)*Vector3.forward;
            if(delta.sqrMagnitude>851f*851f||Vector3.Angle(axis,delta)>8f||
               !WalkSurface.GroundNear(requested,s.Vehicle,null,.04f,1.1f,1.1f,out var floor))return false;
            var point=floor+Vector3.up*.45f;
            if(VcsGrenades.Blocked(eye,point)||!ShotPath.Segment(eye,point,s.Vehicle,null))return false;
            center=floor.ToGlobalPosition();
            return true;
        }

        // Watching and shooting are separate. A rifleman changing stations
        // or a specialist observing armor can share the contact even while
        // his primary turret has no currentWeaponStation. Only the targeting
        // loop below may ask an armed, active turret to reassess its target.
        static bool Observer(Squad s,Member m,int index)=>
            m!=null&&m.Part&&m.Part.hitPoints>0&&!m.Model.Dead&&!VcsMedical.Down(m)&&
            !VcsMedical.Treating(m)&&!VcsMedical.Dragging(m)&&!FieldOperators.Detached(m)&&
            !VcsLink.Active(s,index);
        static bool AvailableGunner(Squad s,Member m,int index)=>
            Observer(s,m,index)&&m.Turret&&m.Turret.enabled&&m.Role!=Role.Mortar&&m.Weapon is Gun&&
            F.Get<WeaponStation>(m.Turret,"currentWeaponStation")!=null;

        static bool ObservedFromSquad(Squad s,Unit target)
        {
            var aim=RocketFireControl.TargetPoint(target);
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];
                if(!Observer(s,m,i))continue;
                var eye=m.Part.transform.position+Vector3.up*(m.CombatProne?.37f:1.45f);
                if(!VcsGrenades.Blocked(eye,aim)&&ShotPath.Segment(eye,aim,s.Vehicle,target))return true;
            }
            return false;
        }

        // A ground designation is a small zone of responsibility. Never turn
        // an empty patch of ground into a fake unit or fire a synthetic burst.
        // Pick reported surface contacts a real squad observer can see.
        static void ScanSector(Team t)
        {
            t.NextArea=Time.time+.48f;
            float best=float.MaxValue;
            Unit chosen=null;
            foreach(var u in NativeContacts.For(t.Side))
            {
                if(!u||u.disabled||u is Aircraft||u is Missile||u is Scenery||!NativeContacts.KnownEnemy(t.Side,u)||
                   !t.Side.TryGetKnownPosition(u,out var point))continue;
                var delta=point-t.Sector;
                if(!TacticalRules.InSector(delta.x,delta.y,delta.z))continue;
                float score=delta.sqrMagnitude*(u==t.Target?.7f:1f);
                if(score>=best||u.GetVisibility()<=0||!ObservedFromSquad(t.Squad,u))continue;
                best=score;chosen=u;
            }
            if(t.Target==chosen)return;
            t.Target=chosen;t.NextSearch=t.NextSync=0;
            if(chosen)CombatIdleBudget.WakeNow(t.Squad);
        }
    }
}
