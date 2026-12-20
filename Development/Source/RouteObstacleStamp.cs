using UnityEngine;
namespace NOInfantry.Squads {
internal static class RouteObstacleStamp {
static readonly Collider[] nearby=new Collider[64];
internal static int Read(Vector3 p,Unit owner){int n=Physics.OverlapSphereNonAlloc(p,5f,nearby,WalkSurface.Mask,QueryTriggerInteraction.Ignore),hash=17;unchecked{for(int i=0;i<n;i++){var c=nearby[i];if(c==null||WalkSurface.Ignore(c,owner,null))continue;var b=c.bounds;hash^=c.GetInstanceID()*397+Mathf.RoundToInt(b.center.x*2)*31+Mathf.RoundToInt(b.center.z*2)*17+Mathf.RoundToInt(b.center.y*2);}}return hash;}
}}
