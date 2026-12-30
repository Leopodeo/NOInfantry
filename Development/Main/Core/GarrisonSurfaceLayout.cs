using UnityEngine;

namespace NOInfantry.Squads
{
    // Geometry of an occupied *game scenery* prop. No weapon data is involved.
    // The closed visual shell is represented by its bounding rectangle. Each
    // resident gets a stable display point around whichever side is presented.
    internal static class GarrisonSurfaceLayout
    {
        internal const float Spacing=.35f;
        // A world bounding rectangle may include a large triangle of empty
        // street at a rotated corner. Only return a point on the live shell.
        internal static bool OnShell(Collider shell,Vector3 direction,int index,int count,float height,
            out Vector3 position,out Vector3 normal)
        {
            position=normal=default;
            var bounds=shell.bounds;
            if(shell is BoxCollider box&&Mathf.Abs(box.transform.up.y)>.999f)
            {
                var t=box.transform;
                var scale=t.lossyScale;
                var dimensions=Vector3.Scale(box.size,new Vector3(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z)));
                var center=t.TransformPoint(box.center);
                if(!TryPoint(new Bounds(Vector3.zero,dimensions),t.InverseTransformDirection(direction),index,count,
                    height-center.y,out var local,out var side))return false;
                normal=t.TransformDirection(side);
                position=center+t.TransformDirection(local);
                return true;
            }
            if(!TryPoint(bounds,direction,index,count,height,out var probe,out var axis))return false;
            if(!shell.Raycast(new Ray(probe+axis*.5f,-axis),out var hit,bounds.size.magnitude+.5f)||
               Mathf.Abs(hit.normal.y)>.15f||Vector3.Dot(hit.normal,axis)<.4f)return false;
            position=hit.point;
            normal=ParaFlight.Horizontal(hit.normal).normalized;
            return true;
        }

        internal static bool TryPoint(Bounds bounds,Vector3 direction,int memberIndex,int memberCount,
            float floorHeight,out Vector3 position,out Vector3 normal)
        {
            position=default; normal=default;
            if(memberIndex<0||memberIndex>=memberCount||memberCount<1||
               bounds.size.x<.4f||bounds.size.z<.4f||bounds.size.y<.5f)return false;
            if(Mathf.Abs(direction.x)>=Mathf.Abs(direction.z))
                normal=direction.x>=0f?Vector3.right:Vector3.left;
            else normal=direction.z>=0f?Vector3.forward:Vector3.back;
            var across=Vector3.Cross(normal,Vector3.up);
            float width=Mathf.Abs(across.x)*bounds.size.x+Mathf.Abs(across.z)*bounds.size.z;
            float depth=Mathf.Abs(normal.x)*bounds.extents.x+Mathf.Abs(normal.z)*bounds.extents.z;
            int columns=Mathf.Max(1,Mathf.Min(memberCount,Mathf.FloorToInt((width-.25f)/Spacing)+1));
            int rows=(memberCount+columns-1)/columns;
            float low=bounds.min.y+.12f;
            float high=bounds.max.y-.12f;
            float bottom=Mathf.Clamp(floorHeight-(rows-1)*Spacing*.5f,low,Mathf.Max(low,high-(rows-1)*Spacing));
            int row=memberIndex/columns;
            int inRow=Mathf.Min(columns,memberCount-row*columns);
            float lateral=(memberIndex%columns-(inRow-1)*.5f)*Spacing;
            position=bounds.center+normal*depth+across*lateral;
            position.y=bottom+row*Spacing;
            return position.y<=high;
        }
    }
}
