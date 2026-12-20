using System;
using System.Collections.Generic;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Host-owned deployment footprints. Existing squad origins/positions carry the
    // chosen area to clients; no extra AI controller or new unit identity.
    internal static class AssemblyAreas
    {
        private sealed class Area{internal GlobalPosition Center;internal Vector3 Offset;internal float Radius;}
        private static readonly Dictionary<Squad,Area> areas=new Dictionary<Squad,Area>();
        internal static void Reset(){areas.Clear();}
        internal static void Remove(Squad s){areas.Remove(s);}
        private static float Radius(Squad s){float r=2;for(int i=0;i<s.Members.Length;i++)r=Mathf.Max(r,Catalog.Formation(i,s.Members.Length).magnitude);return r;}
        internal static void Remember(Squad s,Vector3 center){areas[s]=new Area{Center=center.ToGlobalPosition(),Radius=Radius(s)};}
        // Keep the first completed deployment/regroup location available for
        // CSAR return orders. The host's original squad identity owns this area.
        internal static bool TryGetCenter(Squad s,out Vector3 center)
        {
            Area area;if(areas.TryGetValue(s,out area)){center=area.Center.ToLocalPosition();return true;}
            center=Vector3.zero;return false;
        }
        private static bool Clear(Squad s,Vector3 p,float radius)
        {
            foreach(var pair in areas)
            {
                var other=pair.Key;if(other==null||other==s||other.Vehicle.disabled||other.AliveCount==0||other.Mode!=SquadMode.Ground&&other.Mode!=SquadMode.Paradropping)continue;
                var q=other.Mode==SquadMode.Ground?other.transform.position:pair.Value.Center.ToLocalPosition();
                if(Mathf.Abs(q.y-p.y)>4f)continue;
                if(new Vector2(q.x-p.x,q.z-p.z).magnitude<radius+pair.Value.Radius+2f)return false;
            }
            return true;
        }
        internal static Vector3 Claim(Squad s,Vector3 landingCenter)
        {
            Area area;bool existing=areas.TryGetValue(s,out area);float r=Radius(s);Vector3 preferred=landingCenter+(existing?area.Offset:Vector3.zero),ground;
            for(int i=-1;i<72;i++)
            {
                Vector3 candidate=preferred;
                if(i>=0){float angle=(i*137.5f+s.transform.eulerAngles.y)*Mathf.Deg2Rad,range=(2*r+2)*(1+i/12);candidate=landingCenter+new Vector3(Mathf.Cos(angle)*range,0,Mathf.Sin(angle)*range);}
                if(!Clear(s,candidate,r)||!WalkSurface.Ground(candidate,s.Vehicle,null,Plugin.GroundHeight.Value,out ground)||Mathf.Abs(ground.y-landingCenter.y)>2.5f||!WalkSurface.Free(ground,s.Vehicle,null))continue;
                if(!existing)areas[s]=area=new Area();area.Center=ground.ToGlobalPosition();area.Offset=ground-landingCenter;area.Offset.y=0;area.Radius=r;return ground;
            }
            // Preserve supported feet and prior area when the terrain offers no
            // free region; never materialise passengers at an invented safe point.
            return existing?area.Center.ToLocalPosition():landingCenter;
        }
    }
}
