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
                FaceCheckedDirection(member,direction);
                result|=(ushort)(1<<i);
            }
            return result;
        }

        // The native turret is a child of the soldier. Turning the parent
        // without preserving the turret used to turn the weapon a second
        // time, and the rendered body could turn away from the capsule.
        // Re-align on each successful stance check, including target switches.
        internal static void FaceCheckedDirection(Member member,Vector3 direction)
        {
            var body=member.Part.transform;
            if(Vector3.Dot(body.forward,direction)>.99999f)return;
            var turret=member.Turret.transform;
            var heading=turret.rotation;
            body.rotation=Quaternion.LookRotation(direction);
            turret.rotation=heading;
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
                    // Keep the standing torso width. Lower and rotate the
                    // capsule so it spans boots to helmet along the floor.
                    box.direction=2;box.height=1.72f;box.radius=member.UprightRadius;box.center=new Vector3(0f,.29f,.81f);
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
