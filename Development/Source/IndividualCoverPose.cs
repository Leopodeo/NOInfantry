using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class IndividualCoverPose
    {
        private Vector3 restTurret,restCenter;
        private float restHeight,nextCheck;
        private float leanTarget, crouch;
        internal float Lean { get; private set; }

        internal static void Update(Squad squad)
        {
            var poses=squad.ShelterSlots==null?squad.Combat.CoverPoses:squad.ShelterCoverPoses;
            if(poses==null&&!squad.ActiveCoverStances)return;
            squad.ActiveCoverStances=false;
            for(int i=0;i<squad.Members.Length;i++)
            {
                var member=squad.Members[i];
                byte stance=poses==null?(byte)0:poses[i];
                if(stance==0||!CombatProne.Qualified(squad,member)||member.CombatProne||FieldOperators.Detached(member)||
                    LauncherLoadout.SecondaryActive(member)||MemberNavigation.Speed(squad,i)>.16f||
                    squad.ShelterSlots==null&&(squad.Combat.CoverFeet[i].ToLocalPosition()-member.Part.transform.position).sqrMagnitude>.36f)
                {
                    Release(member);
                    continue;
                }
                if(member.CoverPose==null)member.CoverPose=new IndividualCoverPose
                {
                    restTurret=member.Turret.transform.localPosition,
                    restCenter=member.Hitbox.center,
                    restHeight=member.Hitbox.height
                };
                squad.ActiveCoverStances=true;
                member.CoverPose.Apply(squad,member,stance);
            }
        }

        private void Apply(Squad squad,Member member,byte stance)
        {
            var turret=member.Turret.transform;
            var target=member.Turret.GetTarget()??squad.Combat.Attacker;
            var muzzle=member.Weapon is Gun gun?F.Get<Transform[]>(gun,"muzzles")?[0]:null;
            var flat=target!=null?ParaFlight.Horizontal(target.transform.position-member.Part.transform.position).normalized:
                ParaFlight.Horizontal(turret.forward).normalized;
            var side=Vector3.Cross(Vector3.up,flat);
            var localSide=turret.parent.InverseTransformDirection(side);
            crouch=Mathf.MoveTowards(crouch,1f,Time.deltaTime*6f);
            var low=Vector3.down*(.24f*crouch);
            if(Time.time>=nextCheck)
            {
                nextCheck=Time.time+.24f;
                leanTarget=0f;
                if(muzzle!=null&&target!=null&&!target.disabled)
                {
                    float sign=stance==2?-1f:1f;
                    var origin=muzzle.position+(turret.parent.TransformPoint(restTurret+low)-turret.position);
                    var shoulder=member.Part.transform.position+Vector3.up*(1.15f-.23f*crouch);
                    var point=target.transform.position+Vector3.up*.92f;
                    if(!Clear(squad,target,shoulder,origin,point))
                    {
                        if(Peek(squad,member,target,shoulder,origin,point,side*sign))leanTarget=sign;
                        else if(Peek(squad,member,target,shoulder,origin,point,-side*sign))leanTarget=-sign;
                    }
                }
            }
            Lean=Mathf.MoveTowards(Lean,leanTarget,Time.deltaTime*5f);
            turret.localPosition=restTurret+low+localSide*(Lean*SoldierCover.LeanDistance);
            member.Hitbox.center=restCenter+Vector3.down*(.20f*crouch)+
                member.Part.transform.InverseTransformDirection(side)*(Lean*.24f);
            member.Hitbox.height=Mathf.Max(.73f,restHeight-.39f*crouch);
        }

        private static bool Peek(Squad squad,Member member,Unit target,Vector3 shoulder,Vector3 muzzle,Vector3 point,Vector3 side)
        {
            var shift=side*SoldierCover.LeanDistance;
            var foot=member.Part.transform.position;
            return WalkSurface.Segment(foot,foot+side*.32f,squad.Vehicle,null)&&
                Clear(squad,target,shoulder+shift,muzzle+shift,point);
        }

        private static bool Clear(Squad squad,Unit target,Vector3 shoulder,Vector3 muzzle,Vector3 point) =>
            ShotPath.Segment(shoulder,muzzle,squad.Vehicle,null)&&
            ShotPath.Segment(shoulder,point,squad.Vehicle,target)&&ShotPath.Segment(muzzle,point,squad.Vehicle,target);

        internal bool AllowsShot(Squad squad,Member member,Unit target)
        {
            if(!(member.Weapon is Gun gun)||target==null)return false;
            var muzzle=F.Get<Transform[]>(gun,"muzzles")?[0];
            if(muzzle==null)return false;
            var heading=ParaFlight.Horizontal(target.transform.position-member.Part.transform.position).normalized;
            var shoulder=member.Part.transform.position+Vector3.up*(1.15f-.23f*crouch)+
                Vector3.Cross(Vector3.up,heading)*(Lean*SoldierCover.LeanDistance);
            return Clear(squad,target,shoulder,muzzle.position,target.transform.position+Vector3.up*.92f);
        }

        internal static void Release(Member member)
        {
            var pose=member.CoverPose;
            if(pose==null)return;
            member.Turret.transform.localPosition=pose.restTurret;
            member.Hitbox.center=pose.restCenter;
            member.Hitbox.height=pose.restHeight;
            member.CoverPose=null;
        }
    }
}
