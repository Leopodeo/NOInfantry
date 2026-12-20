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

        internal static (GlobalPosition[] Feet,byte[] Poses) Assign(Squad squad,Unit threat)
        {
            if(!(threat is GroundVehicle)||threat.disabled)return default;
            var feet=new GlobalPosition[squad.Members.Length];
            var poses=new byte[feet.Length];
            ushort used=0;
            for(int i=0;i<feet.Length;i++)
            {
                var member=squad.Members[i];
                var start=member.Part.transform.position;
                feet[i]=start.ToGlobalPosition();
                if(!CombatProne.Qualified(squad,member)||FieldOperators.Detached(member))continue;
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
                var face=ParaFlight.Horizontal(bounds.center-target);
                if(face.sqrMagnitude<1f)continue;
                face.Normalize();
                var side=Vector3.Cross(Vector3.up,-face);
                float depth=Extent(bounds,face);
                float width=Extent(bounds,side);
                if(width<.28f||depth>32f)continue;
                foreach(float factor in edgeOffsets)
                {
                    Vector3 trial=bounds.center+face*(depth+.83f)+side*(width*factor);
                    // A rotated shell can be metres inside its world bounding box.
                    // Project to the actual polygon before checking the walkable foot point.
                    trial.y=start.y+.87f;
                    if(!collider.Raycast(new Ray(trial,-face),out var surface,2f*depth+1f)||
                        Mathf.Abs(surface.normal.y)>.72f)continue;
                    trial=surface.point+face*.83f;
                    trial.y=start.y;
                    float score=(trial-start).sqrMagnitude;
                    if(score>SearchRadius*SearchRadius || score>best+16f||
                        Occupied(trial,occupied,used)||!WalkSurface.GroundNear(trial,squad.Vehicle,null,.04f,1.5f,1.5f,out var floor)||
                        !WalkSurface.Free(floor,squad.Vehicle,null))continue;
                    var low=floor+Vector3.up*.90f;
                    if(ShotPath.Segment(low,target,squad.Vehicle,threat))continue;
                    byte stance=1;
                    if(ShotPath.Segment(low+side*LeanDistance,target,squad.Vehicle,threat)&&
                       WalkSurface.Segment(floor,floor+side*.35f,squad.Vehicle,null))stance=3;
                    else if(ShotPath.Segment(low-side*LeanDistance,target,squad.Vehicle,threat)&&
                            WalkSurface.Segment(floor,floor-side*.35f,squad.Vehicle,null))stance=2;
                    if(stance>1)score-=12f;
                    if(score>=best||!WalkSurface.ConnectedGround(start,floor,squad.Vehicle,null,.04f))continue;
                    best=score;
                    feet=floor;
                    pose=stance;
                }
            }
            return pose!=0;
        }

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
