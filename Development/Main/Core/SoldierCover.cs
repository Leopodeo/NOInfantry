using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class SoldierCover
    {
        private const float SearchRadius=15f;
        private const float Separation=1.25f;
        private static readonly Collider[] nearby=new Collider[55];
        internal const float LeanDistance=.52f;
        private static readonly float[] edgeOffsets={-.96f,.96f,-.78f,.78f,-.5f,.5f,0f};
        internal static bool Eligible(Squad squad,Member m)=>
            m!=null&&m.Part&&m.Part.hitPoints>0&&!m.Model.Dead&&m.Weapon is Gun&&m.Turret&&m.Hitbox&&
            !FieldOperators.Detached(m)&&!Emplacements.CrewServed(squad,m)&&m.Role!=Role.Mortar&&
            !Demolition.Planting(squad,m);

        // Reserve destinations across squads, not just occupied bodies. Build
        // once per assignment, using only nearby friendly plans.
        private static readonly System.Collections.Generic.List<Vector3> reserved=new System.Collections.Generic.List<Vector3>(24);
        internal static void Claims(Squad own)
        {
            reserved.Clear();
            if(!own.Server)return;
            foreach(var group in Squad.Live)
            {
                if(!group||group==own||!group.Initialized||group.Mode!=SquadMode.Ground||
                    !group.Vehicle||group.Vehicle.disabled||group.Vehicle.HQ.Value!=own.Vehicle.HQ.Value||
                    (group.transform.position-own.transform.position).sqrMagnitude>75*75)continue;
                var feet=group.ShelterApproachFeet??group.Combat.CoverFeet;
                if(feet==null)continue;
                for(int i=0;i<feet.Length;i++)
                {
                    var m=group.Members[i];
                    if(m!=null&&m.Part&&m.Part.hitPoints>0&&!m.Model.Dead&&!FieldOperators.Detached(m))reserved.Add(feet[i].ToLocalPosition());
                }
            }
        }
        internal static bool Reserved(Vector3 point)
        {
            foreach(var p in reserved)if((p-point).sqrMagnitude<Separation*Separation)return true;
            return false;
        }

        // Long enough for a passing vehicle to clear. Retest one actual post
        // per turn and leave everyone with a working position undisturbed.
        internal struct Watch
        {
            private int cursor;
            private ushort suspect,reassigned;
            private float next;
            internal void Update(Squad squad,Unit threat,GlobalPosition[] feet,byte[] poses)
            {
                if(!squad.Server||Time.time<next||feet==null||poses==null||feet.Length==0||
                   feet.Length!=poses.Length||squad.ShelterSlots!=null||UrbanShelter.IsApproaching(squad)||
                   threat is not GroundVehicle||threat.disabled||threat.HQ.Value==squad.Vehicle.HQ.Value)return;
                next=Time.time+.17f;
                for(int trial=0;trial<poses.Length;trial++)
                {
                    int i=cursor++%poses.Length;
                    if(poses[i]==0)continue;
                    var m=squad.Members[i];
                    ushort bit=(ushort)(1<<i);
                    if(!Eligible(squad,m))
                    {
                        poses[i]=0;SquadNet.Dirty=true;
                        continue;
                    }
                    var foot=feet[i].ToLocalPosition();
                    bool intact=WalkSurface.GroundNear(foot,squad.Vehicle,null,.04f,.3f,.3f,out var floor)&&
                        WalkSurface.Free(floor,squad.Vehicle,null)&&
                        !ShotPath.Segment(floor+Vector3.up*.90f,threat.transform.position+Vector3.up,squad.Vehicle,threat);
                    if(intact){suspect&=(ushort)~bit;return;}
                    if((suspect&bit)==0){suspect|=bit;return;}
                    // The view opened up or the post is now occupied. Allow
                    // one change per reaction so debris cannot cause a loop.
                    suspect&=(ushort)~bit;
                    var start=m.Part.transform.position;
                    ushort others=0;
                    for(int j=0;j<poses.Length;j++)if(i!=j&&poses[j]!=0)others|=(ushort)(1<<j);
                    Claims(squad);
                    if((reassigned&bit)==0&&Find(squad,threat,start,feet,others,out var alternate,out byte pose)&&
                        (alternate-foot).sqrMagnitude>.30f*.30f)
                    {
                        feet[i]=alternate.ToGlobalPosition();poses[i]=pose;
                    }
                    else {feet[i]=start.ToGlobalPosition();poses[i]=0;}
                    reassigned|=bit;
                    IndividualCoverPose.Release(m);
                    MemberNavigation.RefreshMember(squad,i);
                    SquadNet.Dirty=true;
                    InfantryDiagnostics.Event("cover_invalidated",squad,$"member={i} replacement={poses[i]!=0}");
                    return;
                }
            }
        }

        internal static (GlobalPosition[] Feet,byte[] Poses) Assign(Squad squad,Unit threat)
        {
            if(!(threat is GroundVehicle)||threat.disabled)return default;
            var feet=new GlobalPosition[squad.Members.Length];
            var poses=new byte[feet.Length];
            Claims(squad);
            ushort used=0;
            // Do the closest flinch first. Everybody else retains a stable
            // roster ordering, including when a casualty opens a position.
            int first=0;
            for(int i=1;i<feet.Length;i++)
                if(squad.Members[i].Street.Priority(Time.time)>squad.Members[first].Street.Priority(Time.time))first=i;
            for(int k=0;k<feet.Length;k++)
            {
                int i=(first+k)%feet.Length;
                var member=squad.Members[i];
                var start=member.Part.transform.position;
                feet[i]=start.ToGlobalPosition();
                if(!Eligible(squad,member))continue;
                if(!Find(squad,threat,start,feet,used,out var cover,out byte pose))continue;
                feet[i]=cover.ToGlobalPosition();
                poses[i]=pose;
                used|=(ushort)(1<<i);
            }
            return used==0?default:(feet,poses);
        }

        internal static bool Find(Squad squad,Unit threat,Vector3 start,GlobalPosition[] occupied,ushort used,
            out Vector3 feet,out byte pose)
        {
            feet=start;
            pose=0;
            if(!(threat is GroundVehicle)||threat.disabled)return false;
            var target=threat.transform.position+Vector3.up;
            var toward=ParaFlight.Horizontal(target-start);
            if(toward.sqrMagnitude<10f*10f||toward.sqrMagnitude>360f*360f)return false;
            float best=SearchRadius*SearchRadius;
            int count=Physics.OverlapSphereNonAlloc(start+Vector3.up,SearchRadius,nearby,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            for(int j=0;j<count;j++)
            {
                var collider=nearby[j];
                if(collider==null||collider is TerrainCollider||WalkSurface.Ignore(collider,squad.Vehicle,null))continue;
                var unit=WalkSurface.Owner(collider);
                if(unit is Aircraft||unit is GroundVehicle&&!unit.disabled)continue;
                var bounds=collider.bounds;
                if(bounds.max.y<start.y+.70f||bounds.min.y>start.y+1.30f)continue;
                var face=ParaFlight.Horizontal(bounds.ClosestPoint(start)-target);
                if(face.sqrMagnitude<1f)continue;
                face.Normalize();
                var side=Vector3.Cross(Vector3.up,-face);
                float depth=Extent(bounds,face);
                float width=Extent(bounds,side);
                if(width<.28f||depth>118f||width>118f)continue;
                // The old fixed fractions could miss the entire useful section
                // of a long wall, particularly its near end on a diagonal.
                float nearest=Mathf.Clamp(Vector3.Dot(start-bounds.center,side),-width+.15f,width-.15f);
                for(int sample=-3;sample<edgeOffsets.Length;sample++)
                {
                    float x=sample>=0?width*edgeOffsets[sample]:nearest+(sample==-3?0:sample==-2?-1.42f:1.42f);
                    if(Mathf.Abs(x)>width||Mathf.Abs(x-Vector3.Dot(start-bounds.center,side))>SearchRadius+1)continue;
                    Vector3 trial=bounds.center+face*(depth+.83f)+side*x;
                    // A rotated shell can be metres inside its world bounding box.
                    // Project to the actual polygon before checking the walkable foot point.
                    trial.y=start.y+.87f;
                    if(!collider.Raycast(new Ray(trial,-face),out var surface,2f*depth+1f)||
                        Mathf.Abs(surface.normal.y)>.72f)continue;
                    var normal=ParaFlight.Horizontal(surface.normal).normalized;
                    if(Vector3.Dot(normal,face)<.18f)continue;
                    trial=surface.point+normal*.83f;
                    trial.y=start.y;
                    float score=(trial-start).sqrMagnitude;
                    if(score>SearchRadius*SearchRadius || score>best+16f||
                        Occupied(trial,occupied,used)||!WalkSurface.GroundNear(trial,squad.Vehicle,null,.04f,1.5f,1.5f,out var floor)||
                        !WalkSurface.Free(floor,squad.Vehicle,null)||Reserved(floor)||
                        !StreetSpacing.ClearOfGroups(squad,floor,floor,.82f))continue;
                    var low=floor+Vector3.up*.90f;
                    if(ShotPath.Segment(low,target,squad.Vehicle,threat))continue;
                    byte stance=1;
                    if(ShotPath.Segment(low+side*LeanDistance,target,squad.Vehicle,threat)&&
                       WalkSurface.Segment(floor,floor+side*.35f,squad.Vehicle,null))stance=3;
                    else if(ShotPath.Segment(low-side*LeanDistance,target,squad.Vehicle,threat)&&
                            WalkSurface.Segment(floor,floor-side*.35f,squad.Vehicle,null))stance=2;
                    if(stance>1)score-=12f;
                    if(score>=best)continue;
                    if(!WalkSurface.ConnectedGround(start,floor,squad.Vehicle,null,.04f))
                    {
                        // Test two short doglegs instead of rejecting an edge
                        // just because a bumper interrupts the straight line.
                        var elbow=floor+normal*1.52f;
                        if(!Via(squad,start,elbow,floor)&&!Via(squad,start,start+normal*1.52f,floor))continue;
                        score+=6f;
                        if(score>=best)continue;
                    }
                    best=score;
                    feet=floor;
                    pose=stance;
                }
            }
            return pose!=0;
        }

        private static bool Via(Squad s,Vector3 start,Vector3 turn,Vector3 foot)=>
            WalkSurface.Step(start,turn,s.Vehicle,null,.04f,out var knee)&&
            WalkSurface.ConnectedGround(knee,foot,s.Vehicle,null,.04f);

        private static float Extent(Bounds bounds,Vector3 direction) =>
            Mathf.Abs(direction.x)*bounds.extents.x+Mathf.Abs(direction.z)*bounds.extents.z;

        private static bool Occupied(Vector3 feet,GlobalPosition[] occupied,ushort used)
        {
            for(int i=0;i<occupied.Length;i++)
                if((used&(1<<i))!=0&&(occupied[i].ToLocalPosition()-feet).sqrMagnitude<Separation*Separation)return true;
            return false;
        }
    }
}
