using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Cache hierarchy references, never world positions: the real ramp hinge
    // and moving aircraft remain authoritative while the door is opening.
    internal static class DeploymentGeometry
    {
        internal sealed class Entry
        {
            internal Transform Normal,Ramp;internal BoxCollider Toe;internal Mesh Mesh;
            internal BayDoor[] Doors=new BayDoor[0];
            internal readonly Vector3[] Corners=new Vector3[4],LocalCorners=new Vector3[4];
            internal float Refresh;internal bool HadAnchors;
        }
        static readonly Dictionary<Aircraft,Entry> entries=new Dictionary<Aircraft,Entry>();
        internal static long HierarchyScans;
        internal static void Reset(){entries.Clear();HierarchyScans=0;}
        internal static Entry For(Aircraft a)
        {
            if(a==null)return null;Entry e;
            if(!entries.TryGetValue(a,out e))entries[a]=e=new Entry();
            bool destroyed=e.HadAnchors&&(e.Normal==null||e.Ramp==null||e.Mesh==null)||e.Doors.Any(d=>d==null);
            if(Time.unscaledTime<e.Refresh&&!destroyed)return e;
            e.Refresh=Time.unscaledTime+2;HierarchyScans++;
            var parts=(a.GetAllParts()??new List<UnitPart>()).Where(p=>p!=null).ToArray();
            var all=a.GetComponentsInChildren<Transform>(true).Concat(parts.SelectMany(p=>p.GetComponentsInChildren<Transform>(true))).Distinct().ToArray();
            e.Normal=Array.Find(all,t=>t.name=="rampSurfaceNormal");
            e.Ramp=Array.Find(all,t=>ChimeraCompatibility.RampMesh(t.GetComponent<MeshFilter>()));
            e.Mesh=e.Ramp==null?null:e.Ramp.GetComponent<MeshFilter>().sharedMesh;
            if(HelicopterTransport.Behemoth(a.definition))
            {
                // Both clamshell doors must clear the folding ramp and toe.
                e.Normal=Array.Find(all,t=>t.name=="ramp");
                e.Ramp=Array.Find(all,t=>t.name=="Big_in_ramp");
                e.Mesh=e.Ramp?.GetComponent<MeshFilter>()?.sharedMesh;
                // rampPlate is a sibling of the animated toe under its axis.
                e.Toe=all.Where(t=>t.name=="rampPlate").Select(t=>t.GetComponent<BoxCollider>())
                    .FirstOrDefault(c=>c!=null&&c.size.z<1f);
                e.Doors=all.Where(t=>t.name=="ramp"||t.name=="rampToe"||t.name=="tailDoor_L"||t.name=="tailDoor_R")
                    .Select(t=>t.GetComponent<BayDoor>()).Where(d=>d!=null).ToArray();
            }
            else
            {
                // AL-62 skins the door separately. Its physical collider follows the native hinge.
                if(e.Mesh==null && a.definition?.jsonKey=="AL62"){
                    e.Ramp=Array.Find(all,t=>t.name=="ramp"&&t.GetComponent<CargoRamp>()!=null);
                    e.Mesh=e.Ramp?.GetComponent<MeshCollider>()?.sharedMesh;
                }
                e.Doors=all.Where(t=>t.name.IndexOf("ramp",StringComparison.OrdinalIgnoreCase)>=0)
                    .Select(t=>t.GetComponent<BayDoor>()).Where(d=>d!=null).ToArray();
            }
            e.HadAnchors=e.Normal!=null&&e.Ramp!=null&&e.Mesh!=null;
            if(e.Mesh!=null){var b=e.Mesh.bounds;int i=0;for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2)e.Corners[i++]=b.center+Vector3.Scale(b.extents,new Vector3(x,1,z));}
            return e;
        }
    }
}
