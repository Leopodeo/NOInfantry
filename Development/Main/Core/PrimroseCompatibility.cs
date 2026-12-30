using System;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Optional installed airliner adapter: native internal bay airborne payloads.
    // No dependence on, copying of, or edits to the third-party mod's assets.
    internal static class PrimroseCompatibility
    {
        internal static bool Available(AircraftDefinition d)=>d!=null&&registered==d;
        internal static bool Is(AircraftDefinition d)=>d!=null&&d.jsonKey=="P220Primrose";
        private static float next;private static AircraftDefinition registered;
        internal static bool Bay(HardpointSet set)=>set.hardpoints!=null&&set.hardpoints.Any(h=>h.bayDoors!=null&&h.bayDoors.Any(d=>d!=null&&d.name.StartsWith("weapon_door_hinge_",StringComparison.Ordinal)));
        internal static BayDoor[] Doors(Aircraft a)=>a.weaponManager.hardpointSets.Where(Bay).SelectMany(s=>s.hardpoints).SelectMany(h=>h.bayDoors).Where(d=>d!=null).Distinct().ToArray();
        internal static bool Anchors(Aircraft a,out Vector3 inside,out Vector3 outside)
        {
            inside=outside=Vector3.zero;var sets=a.weaponManager.hardpointSets.Where(Bay).ToArray();
            var points=sets.SelectMany(s=>s.hardpoints).Where(h=>h.transform!=null).ToArray();if(points.Length==0)return false;
            Vector3 center=Vector3.zero;foreach(var point in points)center+=a.transform.InverseTransformPoint(point.transform.position);center/=points.Length;
            // Native belly-door hinge and cargo hardpoint positions, measured in
            // this installed variant. Exit below both clamshells, never a fake ramp.
            float bottom=Doors(a).Min(d=>a.transform.InverseTransformPoint(d.transform.position).y);
            inside=a.transform.TransformPoint(new Vector3(center.x,bottom+.35f,center.z));
            outside=a.transform.TransformPoint(new Vector3(center.x,bottom-1.25f,center.z));return true;
        }
        internal static Cabin.Layout PayloadLayout(Aircraft a)
        {
            Vector3 i,o;if(!Anchors(a,out i,out o))throw new InvalidOperationException("P220 internal payload anchors unavailable.");
            var p=a.transform.InverseTransformPoint(i);
            // These are hidden container occupancy slots, not passenger-cabin
            // seats. No soldier is rendered marching through the airliner hull.
            return new Cabin.Layout{Floor=p.y,Rear=p.z-1.8f,Front=p.z+1.8f,HalfWidth=1.1f,Pitch=.4f};
        }
        internal static void Tick()
        {
            if(registered!=null||!Catalog.Ready||Encyclopedia.i==null||Time.realtimeSinceStartup<next)return;next=Time.realtimeSinceStartup+2;
            var d=Encyclopedia.i.aircraft.FirstOrDefault(Is);if(d==null)return;
            var a=d.unitPrefab?.GetComponent<Aircraft>();if(a==null)return;
            var sets=a.weaponManager.hardpointSets.Where(Bay).ToArray();if(sets.Length!=2||Doors(a).Length!=2)return;
            foreach(var set in sets)foreach(var mount in Catalog.InfantryMounts)if(!set.weaponOptions.Contains(mount))set.weaponOptions.Add(mount);
            CargoConfiguration.Extend(d);registered=d;
            Plugin.Log.LogInfo("Optional P220 Primrose airborne infantry payloads registered in its two real internal bays. Ground unload, pickup and fast-rope are intentionally unavailable.");
        }
        internal static void PayloadView(MountedUnit cargo)
        {
            if(cargo.transform.Find("Airborne infantry payload capsule")!=null)return;
            var body=ModelAssets.MeshObject("Airborne infantry payload capsule",cargo.transform,Vector3.zero,ModelAssets.Get("infantry payload capsule",b=>{
                b.Box(new Vector3(0,0,0),new Vector3(.8f,.72f,1.6f),2);
                b.Box(new Vector3(0,.37f,0),new Vector3(.82f,.025f,1.2f),0);
                b.Box(new Vector3(0,.39f,-.4f),new Vector3(.6f,.025f,.12f),8);
                b.Box(new Vector3(0,.39f,.4f),new Vector3(.6f,.025f,.12f),8);
            }));
            body.transform.localRotation=Quaternion.identity;
        }
    }
}
