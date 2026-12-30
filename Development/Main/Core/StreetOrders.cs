using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class UrbanShelter
    {
        private static readonly RaycastHit[] floors=new RaycastHit[32];

        // Both maps project downwards. A click on a tower often supplies its
        // roof as the goal, while the walking layer is on the pavement below.
        // Resolve only actual player move requests. Collection rallies, work,
        // rescues, road nodes and editor waypoints retain their exact targets.
        internal static GlobalPosition StreetOrder(Squad squad,GlobalPosition mark)
        {
            if(!squad||!squad.Server||!squad.Vehicle||squad.Mode!=SquadMode.Ground)return mark;
            var at=mark.ToLocalPosition();
            if(float.IsNaN(at.x)||float.IsNaN(at.z)||float.IsInfinity(at.x)||float.IsInfinity(at.z))return mark;
            var top=new Vector3(at.x,Datum.LocalSeaY+30000f,at.z);
            if(!Physics.Raycast(top,Vector3.down,out var roof,60000f,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,
                QueryTriggerInteraction.Ignore))return mark;
            var shell=roof.collider;
            var building=shell.GetComponentInParent<MapBuilding>();
            if(!IsCityBuilding(building)||!shell.enabled||F.Get<float>(building,"hitPoints")<=0)return mark;
            // Do not redirect a walker already on a reachable raised surface.
            if(squad.transform.position.y>=roof.point.y-.5f&&
                ParaFlight.Horizontal(at-squad.transform.position).sqrMagnitude<24f*24f&&
                WalkSurface.Step(squad.transform.position,at,squad.Vehicle,null,Plugin.GroundHeight.Value,out var original)&&
                Mathf.Abs(original.y-roof.point.y)<.5f)return mark;
            var bounds=shell.bounds;
            var span=ParaFlight.Horizontal(bounds.size).magnitude+4f;
            float y=bounds.min.y;
            // A tower's authored pivot or foundation can be far below grade.
            int n=Physics.RaycastNonAlloc(roof.point+Vector3.up*.25f,Vector3.down,floors,
                bounds.size.y+40f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
            {
                var h=floors[i];
                if(h.point.y>=roof.point.y-1.6f||h.normal.y<.55f||h.collider.GetComponentInParent<MapBuilding>())continue;
                y=Mathf.Max(y,h.point.y);
            }
            at.y=Mathf.Min(y+1.12f,roof.point.y-.25f);
            var toward=ParaFlight.Horizontal(squad.transform.position-at).normalized;
            var axis=ParaFlight.Horizontal(shell.transform.forward).normalized;
            if(axis.sqrMagnitude<.5f)axis=Vector3.forward;
            var best=float.PositiveInfinity;
            var picked=mark;
            for(int i=-1;i<4;i++)
            {
                var side=i<0?toward:Quaternion.AngleAxis(i*90f,Vector3.up)*axis;
                if(side.sqrMagnitude<.5f||!shell.Raycast(new Ray(at+side*span,-side),out var face,span+.2f)||
                    Mathf.Abs(face.normal.y)>.35f)continue;
                var normal=ParaFlight.Horizontal(face.normal).normalized;
                var tangent=Vector3.Cross(Vector3.up,-normal);
                for(int j=0;j<facadeShifts.Length;j++)
                {
                    var test=face.point+tangent*facadeShifts[j];
                    if(!shell.Raycast(new Ray(test+normal,-normal),out var panel,1.3f)||
                        Vector3.Dot(panel.normal,normal)<.94f)continue;
                    var edge=panel.point+normal*.77f;edge.y=y;
                    if(!WalkSurface.GroundNear(edge,squad.Vehicle,null,Plugin.GroundHeight.Value,5f,5f,out var curb)||
                        !WalkSurface.Free(curb,squad.Vehicle,null)||
                        !WalkSurface.Step(curb,curb+normal*3.1f,squad.Vehicle,null,Plugin.GroundHeight.Value,out var path)||
                        !WalkSurface.Free(path,squad.Vehicle,null))continue;
                    float score=ParaFlight.Horizontal(path-squad.transform.position).magnitude+
                        ParaFlight.Horizontal(path-at).magnitude*.48f;
                    if(score>=best)continue;
                    if(!TryShelterSlots(panel,normal,tangent,path.y,squad.Members.Length,out _,out _))score+=8;
                    if(score>=best)continue;
                    best=score;picked=path.ToGlobalPosition();
                }
            }
            if(picked!=mark)InfantryDiagnostics.Event("city_pavement",squad,building.name+" street="+picked);
            return picked;
        }
    }
}
