using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // All positions use the local cabin floor as the reference. Keep the rear
    // lane empty wherever a stowed gun must subsequently roll through it.
    internal static class FieldCargoFit
    {
        internal readonly struct Slot
        {
            internal readonly int Kind;
            internal readonly float Z;
            internal Slot(int kind, float z) { Kind = kind; Z = z; }
        }

        internal readonly struct Footprint
        {
            internal readonly float HalfWidth, Back, Front, Height;
            internal Footprint(float halfWidth, float back, float front, float height)
            { HalfWidth = halfWidth; Back = back; Front = front; Height = height; }
        }

        private static readonly Dictionary<int,Footprint> footprints = new Dictionary<int,Footprint>();

        internal static bool Supported(Aircraft aircraft)
        {
            var definition=aircraft?.definition;
            if(definition==null)return false;
            if(MercatorCompatibility.Is(definition))
                return aircraft.weaponManager?.hardpointSets.Any(MercatorCompatibility.MainBay)==true;
            return (Transport.IsIbis(definition) && !HelicopterTransport.Super(definition)) || PayloadStructure.Tarantula(aircraft);
        }

        internal static Footprint Shape(int kind)
        {
            if (footprints.TryGetValue(kind, out var shape)) return shape;
            // Bench and ramp clearance must include the barrel and trails, not
            // just the much smaller ground contact colliders.
            var definition = FieldVariants.Get(kind);
            var root = definition.unitPrefab.transform;
            var bounds = new Bounds(Vector3.zero, Vector3.zero);
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (filter.sharedMesh == null || renderer == null || !renderer.enabled) continue;
                var local = filter.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var sign = new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);
                    bounds.Encapsulate(root.InverseTransformPoint(filter.transform.TransformPoint(
                        local.center + Vector3.Scale(local.extents, sign))));
                }
            }
            // The howitzer's declared length includes its forward barrel.
            // Its stowed carriage trails are shorter on the back side.
            float rear=kind==3&&bounds.min.z<-.5f?bounds.min.z-.14f:
                Mathf.Min(bounds.min.z,-definition.length*.5f);
            shape = new Footprint(
                Mathf.Max(definition.width*.5f, Mathf.Abs(bounds.min.x), Mathf.Abs(bounds.max.x)),
                rear,
                Mathf.Max(bounds.max.z, definition.length*.5f),
                Mathf.Max(bounds.max.y, definition.height));
            return footprints[kind] = shape;
        }

        internal static FieldPassengerLayout PassengerLayout(Aircraft aircraft,CargoBayOccupancy.Bays native,Slot[] guns)
        {
            if(guns.Length==0)return null;
            float nose=guns.Max(slot=>slot.Z+Shape(slot.Kind).Front);
            var front=Cabin.For(aircraft).Front;
            if(native!=CargoBayOccupancy.Bays.None)return new FieldPassengerLayout(aircraft,front);
            // The Mercator has a single passenger route. Guns travel aft while
            // the troops wait forward of the stowed cargo, clear of the lane.
            if(MercatorCompatibility.Is(aircraft.definition))
                return new FieldPassengerLayout(aircraft,nose+.64f);
            foreach(string door in new[]{"door_L","door_R"})
            {
                var panel=aircraft.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(mesh=>mesh.name==door);
                if(panel==null)
                    panel=aircraft.GetAllParts()?.Where(part=>part!=null)
                        .SelectMany(part=>part.GetComponentsInChildren<MeshFilter>(true)).FirstOrDefault(mesh=>mesh.name==door);
                if(panel==null||panel.sharedMesh==null)return new FieldPassengerLayout(aircraft,front);
                float doorZ=aircraft.transform.InverseTransformPoint(panel.transform.TransformPoint(panel.sharedMesh.bounds.center)).z;
                // Both side doors must have a clear crossover across the
                // cabin. Squad routing can choose either door.
                if(doorZ<nose+.48f)return new FieldPassengerLayout(aircraft,front);
            }
            return new FieldPassengerLayout(aircraft,nose+.64f);
        }

        internal static int PassengerCapacity(Aircraft aircraft,CargoBayOccupancy.Bays native,Slot[] guns)
        {
            var arranged=PassengerLayout(aircraft,native,guns);
            return arranged==null?CargoBayOccupancy.MaxInfantry(aircraft,native):
                Mathf.Min(CargoConfiguration.Limit(aircraft),arranged.Count);
        }

        // Returns a complete layout or leaves the selection unchanged. A mixed
        // loadout can use the rear half and pass occupants through side doors.
        internal static bool Plan(Aircraft aircraft, CargoBayOccupancy.Bays native, int seats,
            int[] counts, int internalMask, out Slot[] slots, out CargoBayOccupancy.Bays reserve, out string reason)
        {
            slots = Array.Empty<Slot>();
            reserve = CargoBayOccupancy.Bays.None;
            reason = "";
            if(counts==null||(counts.Length!=4&&counts.Length!=FieldVariants.CargoRows)||counts.Any(n=>n<0||n>4))
            {reason="Invalid field weapon manifest.";return false;}
            var kinds = Enumerable.Range(0, counts.Length).Where(kind => (internalMask & 1 << kind) != 0)
                .SelectMany(kind => Enumerable.Repeat(FieldVariants.CargoKind(kind), counts[kind])).ToArray();
            if (kinds.Length == 0) return true;
            if (SharedCargo.Shared(native))
            {reason="Internal emplacements need a clear cargo hold. Use sling load or remove the vehicle.";return false;}
            if (!Supported(aircraft)) { reason = "This aircraft has no supported internal gun ramp."; return false; }
            if ((native & (CargoBayOccupancy.Bays.Rear | CargoBayOccupancy.Bays.Unknown)) != 0)
            { reason = "Clear the native rear cargo bay before carrying a gun."; return false; }
            var cabin = Cabin.For(aircraft);
            float boundary = CargoBayOccupancy.Boundary(aircraft);
            float limit = native == CargoBayOccupancy.Bays.Front ? boundary - .23f : cabin.Front - .18f;
            float width = Mathf.Min(cabin.HalfWidth - .20f, Dismount.SafeRampLane(aircraft) + .15f);
            float height=Transport.IsIbis(aircraft.definition)?1.78f:2.3f;
            if(MercatorCompatibility.Is(aircraft.definition))
                height=Mathf.Min(height,aircraft.weaponManager.hardpointSets.First(MercatorCompatibility.MainBay).dimensions.y);
            float next = cabin.Rear - .38f;
            var result = new List<Slot>(kinds.Length);
            foreach (int kind in kinds)
            {
                var shape = Shape(kind);
                if (shape.HalfWidth > width || shape.Height > height)
                { reason = FieldVariants.Name(kind) + " is too wide or tall for this ramp."; return false; }
                float center = next - shape.Back;
                if (center + shape.Front > limit)
                { reason = FieldVariants.Name(kind) + " needs more clear cabin length."; return false; }
                result.Add(new Slot(kind, center));
                next = center + shape.Front + .40f;
            }
            reserve = CargoBayOccupancy.Bays.Rear;
            if (next - .4f > boundary - .15f) reserve |= CargoBayOccupancy.Bays.Front;
            var planned=result.ToArray();
            if (seats > PassengerCapacity(aircraft,native,planned))
            { reason = "Reduce the infantry manifest to fit beside the internal guns."; return false; }
            slots = planned;
            return true;
        }
    }
}
