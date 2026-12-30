using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        struct HullPlacement
        {
            internal VehicleDefinition Definition;
            internal GlobalPosition Position;
            internal Quaternion Rotation;
        }

        // AirfieldFootprint returns bare ground. Spawner takes a pivot position
        // verbatim, so apply the chassis offset here, as VehicleDepot does.
        // Leave the formation's original surface point intact for infantry.
        static bool TryStageHull(VehicleDefinition definition,GlobalPosition ground,Quaternion heading,out HullPlacement result)
        {
            result=default;
            float offset=definition.spawnOffset.y;
            if(!(offset>=0f)||float.IsInfinity(offset))return false;
            var center=ground.ToLocalPosition();
            int mask=PhysicsLayers.StaticsMask|PhysicsLayers.DefaultMask|PhysicsLayers.ShipsMask|PhysicsLayers.WaterMask;
            if(!Physics.Raycast(center+Vector3.up*4f,Vector3.down,out var hit,8f,mask,QueryTriggerInteraction.Ignore)||
               hit.normal.y<.963f||Mathf.Abs(hit.point.y-center.y)>.05f)return false;

            // Match GroundVehicle.TryAttachToSurface on a slope. Probe both
            // tracks and the centreline before committing the formation.
            var up=hit.normal.normalized;
            var facing=Quaternion.LookRotation(Vector3.Cross(up,heading*Vector3.left),up);
            var side=facing*Vector3.right*Mathf.Max(.75f,definition.width*.5f);
            var step=facing*Vector3.forward*Mathf.Max(.75f,definition.length*.25f);
            float high=0f,low=0f;
            for(int i=-2;i<=2;i++)
            for(int j=-1;j<=1;j++)
            {
                if(i==0&&j==0)continue;
                var sample=hit.point+side*j+step*i;
                if(!Physics.Raycast(sample+Vector3.up*4f,Vector3.down,out var h,8f,mask,QueryTriggerInteraction.Ignore)||
                   h.collider!=hit.collider||h.normal.y<.957f||h.point.y<=Datum.LocalSeaY+.8f)return false;
                float above=Vector3.Dot(h.point-hit.point,up);
                high=Mathf.Max(high,above);low=Mathf.Min(low,above);
                // Reject crests and hollows instead of dropping a hull onto them.
                if(high-low>.35f)return false;
            }
            result=new HullPlacement{Definition=definition,Rotation=facing,
                Position=(hit.point+up*(offset+high+.075f)).ToGlobalPosition()};
            return true;
        }
    }
}
