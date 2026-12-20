using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class CombatProne
    {
        internal static bool Qualified(Squad squad,Member member) =>
            !member.Model.Dead&&member.Part.hitPoints>0&&member.Weapon is Gun&&
            !Emplacements.CrewServed(squad,member)&&member.Role!=Role.Mortar&&
            member.Role!=Role.Demolition&&member.Role!=Role.Grenadier&&member.Role!=Role.Manpads&&
            member.Role!=Role.AntiTank&&member.Role!=Role.GuidedAntiTank;

        internal static ushort Choose(Squad squad)
        {
            if(squad.ShelterSlots!=null||UrbanShelter.IsApproaching(squad)||squad.HasDestination&&!squad.Combat.PausedAdvance&&squad.Combat.FlankMask==0&&
                squad.Combat.CoverOffset.sqrMagnitude<.01f||
                squad.ManualDestination&&!squad.Combat.ManualCoverActive(squad)||squad.HasPendingManualOrder||
                Motorbikes.Riding(squad)||squad.ChargeOrder!=null||Time.time<squad.SafeDropUntil)return 0;
            ushort result=0;
            for(int i=0;i<squad.Members.Length;i++)
            {
                var member=squad.Members[i];
                if(!Qualified(squad,member)||FieldOperators.Detached(member)||
                    squad.Combat.CoverPoses!=null&&squad.Combat.CoverPoses[i]!=0||LauncherLoadout.SecondaryActive(member)||
                    MemberNavigation.Speed(squad,i)>.20f||(squad.Combat.FlankMask&(1<<i))!=0)continue;
                var origin=member.Part.transform.position;
                var direction=member.Turret.GetTarget()!=null?member.Turret.transform.forward:member.Part.transform.forward;
                direction.y=0f;
                if(direction.sqrMagnitude<.3f)continue;
                direction.Normalize();
                // Require room for the whole body and space under the bore.
                if(!CityPosture.Room(squad,i,origin,direction,result)||
                    !WalkSurface.Step(origin,origin+direction*.83f,squad.Vehicle,null,.04f,out var middle)||
                    Mathf.Abs(middle.y-origin.y)>.16f||
                    !WalkSurface.Step(origin,origin+direction*1.7f,squad.Vehicle,null,.04f,out var head)||
                    Mathf.Abs(head.y-origin.y)>.19f||
                    !ShotPath.Segment(origin+Vector3.up*.29f,head+Vector3.up*.29f,squad.Vehicle,null))continue;
                if(!member.CombatProne)member.Part.transform.rotation=Quaternion.LookRotation(direction);
                result|=(ushort)(1<<i);
            }
            return result;
        }

        internal static void Apply(Squad squad,ushort mask)
        {
            for(int i=0;i<squad.Members.Length;i++)
            {
                var member=squad.Members[i];
                bool prone=(mask&(1<<i))!=0;
                if(member.CombatProne==prone||member.Hitbox==null||member.Turret==null)continue;
                var box=member.Hitbox;
                var turret=member.Turret.transform;
                member.CombatProne=prone;
                if(prone)
                {
                    IndividualCoverPose.Release(member);
                    member.UprightTurret=turret.localPosition;
                    member.UprightCenter=box.center;
                    member.UprightHeight=box.height;
                    member.UprightRadius=box.radius;
                    member.UprightDirection=box.direction;
                    box.direction=2;box.height=1.65f;box.radius=.19f;box.center=new Vector3(0f,.26f,.77f);
                    turret.localPosition=new Vector3(member.UprightTurret.x,.34f,.78f);
                }
                else
                {
                    box.direction=member.UprightDirection;
                    box.center=member.UprightCenter;box.height=member.UprightHeight;box.radius=member.UprightRadius;
                    turret.localPosition=member.UprightTurret;
                }
            }
        }
    }
}
