using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;
using Bays = NOInfantry.Squads.CargoBayOccupancy.Bays;

namespace NOInfantry.Squads
{
    // Optional integrations are identified by their actual blueprint keys. No linked
    // dependency on the external aircraft, no modification of their native weapons.
    internal static class CompactAirTransport
    {
        internal static bool Vepr(AircraftDefinition d) => d != null && d.jsonKey == "SAH24_WildVepr";
        internal static bool Vandal(AircraftDefinition d) => d != null && d.jsonKey == "qs46";
        internal static bool Is(AircraftDefinition d) => Vepr(d) || Vandal(d);
        internal const int Seats = 8;
        private static float scanAt;
        private static readonly HashSet<AircraftDefinition> registered=new HashSet<AircraftDefinition>();
        internal static bool Available(AircraftDefinition d) => Is(d) && registered.Contains(d);

        internal static void Tick()
        {
            if (!Catalog.Ready || Encyclopedia.i == null || Time.realtimeSinceStartup < scanAt) return;
            scanAt = Time.realtimeSinceStartup + 1.5f;
            foreach (var d in Encyclopedia.i.aircraft)
            {
                if (!Is(d) || registered.Contains(d)) continue;
                var a=d.unitPrefab?.GetComponent<Aircraft>();
                var sets=a?.weaponManager?.hardpointSets;
                if (sets==null) continue;
                string seedName=Vepr(d) ? "Cabin Bay" : "Left Bay Cargo";
                var set = sets.FirstOrDefault(b=>b?.name==seedName);
                var seed = set?.hardpoints?.FirstOrDefault(h=>h?.part!=null && h.transform!=null);
                if (seed==null || set.weaponOptions==null ||
                    !set.weaponOptions.Any(m=>m!=null && (Vepr(d)?m.Troops:m.Cargo))) continue;
                if (Vandal(d) && !sets.Any(b=>b?.name=="Right Bay Cargo")) continue;
                var compatible=Catalog.InfantryMounts.Where(m=>
                {
                    var team=m?.prefab?.GetComponent<MountedUnit>()?.definition?.unitPrefab?.GetComponent<Squad>();
                    return team!=null && team.Members.Length<=Seats && !Motorbikes.Is(team.Spec);
                }).ToArray();
                if (compatible.Length==0 || !CargoConfiguration.Extend(d,seed,compatible,4)) continue;
                registered.Add(d);
                Plugin.Log.LogInfo(d.unitName+": enabled "+Seats+" infantry seats, "+(Vepr(d)?"port cabin hatch.":"two independent cargo doors."));
            }
        }

        // Measurements are in the airframe frame of reference, in metres. Only
        // four pairs will fit. The Vandal has a central keel. Neither airframe has a rear ramp.
        internal static Cabin.Layout Layout(Aircraft a) => Vepr(a.definition)
            ? new Cabin.Layout{Floor=-.875f,HalfWidth=.76f,Rear=-.49f,Front=1.99f,Pitch=.70f}
            : new Cabin.Layout{Floor=-1.055f,HalfWidth=.70f,Rear=-.045f,Front=2.63f,Pitch=.77f,Outboard=true};
        internal static bool Usable(Aircraft a,TeamSpec spec) => !Is(a.definition) ? HelicopterTransport.Allows(a.definition,spec) :
            (!Motorbikes.Is(spec) && spec.Members.Length<=Seats);
        // Both preview and host validation use this same classification. The Vepr
        // laser occupies its entire cabin even when the cabin dropdown is empty.
        internal static Bays Occupied(Aircraft a,HardpointSet set,WeaponMount weapon)
        {
            if (weapon==null || set==null || CargoConfiguration.Extra(set) || Catalog.InfantryMount(weapon)) return Bays.None;
            if (Vepr(a.definition))
                return set.name=="Cabin Bay" || weapon.jsonKey=="SAH24_LaserTurret" ? Bays.Unknown : Bays.None;
            switch(set.name)
            {
                case "Left Bay Cargo":return Bays.Port;
                case "Right Bay Cargo":return Bays.Starboard;
                case "Combined Bay":case "Inner Bay Racks":case "Outer Bay Racks":case "Heavy Bay Racks":return Bays.Unknown;
                default:return Bays.None;
            }
        }
        // Both point pairs are expressed in the same frame. Ignore vertical
        // differences between the sill and the floor and clamp to the opening.
        internal static Vector3 RowShift(Vector3 seat,Vector3 entry,Vector3 right)
        {
            Vector3 lengthwise=Vector3.Cross(right,Vector3.up).normalized;
            return lengthwise*Mathf.Clamp(Vector3.Dot(seat-entry,lengthwise),-1.19f,1.19f);
        }
        internal static void FlightAisle(Aircraft a,Vector3 seatLocal,ref Vector3 entry,ref Vector3 exit)
        {
            var shift=a.transform.forward*Mathf.Clamp(seatLocal.z-a.transform.InverseTransformPoint(entry).z,-1.19f,1.19f);
            entry+=shift;exit+=shift;
        }

        // Vepr seats face into a central aisle. The first port passenger
        // is already at the opening. The rest need to clear that bench
        // before turning along it. On the Vandal the opened lower leaf
        // is the aisle for a rope run, outside the occupied seat row.
        internal static Vector3 Passage(Aircraft a,Vector3 start,Vector3 entry,bool rope)
        {
            bool vepr=Vepr(a.definition);
            if(!vepr&&(!rope||!Vandal(a.definition)))return entry;
            var p=a.transform.InverseTransformPoint(entry);
            if(vepr)p.x=start.x<0&&Mathf.Abs(start.z-p.z)<.2f?-.605f:-.014f;
            else p.x=start.x<0?-1.14f:1.14f;
            return a.transform.TransformPoint(p);
        }

        internal static int Sides(Aircraft a,Bays busy)
        {
            if(!CargoBayOccupancy.Supported(busy))return 0;
            if(Vepr(a.definition))return 2;
            return busy==Bays.Port?4:busy==Bays.Starboard?2:6;
        }
        internal static int EffectiveChoice(Aircraft a,int input)
        {
            int mask=Sides(a,CargoBayOccupancy.NativeLoadout(a,a.loadout));
            if(mask==2)return 1;
            if(mask==4)return 2;
            return 3;
        }
    }
}
