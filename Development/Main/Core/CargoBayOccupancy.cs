using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Conservative classification of the stock FRONT / REAR cargo-bay selectors.
    // Synthetic infantry hardpoints do not represent physical cargo bays.
    // Unknown native cargo remains incompatible rather than guessing its location.
    internal static class CargoBayOccupancy
    {
        [Flags] internal enum Bays { None=0, Front=1, Rear=2, Unknown=4, Port=8, Starboard=16,
            Shared=32, SharedFront=Shared|Front, SharedRear=Shared|Rear }
        internal static bool Native(HardpointSet set,WeaponMount mount)
        {
            if(set==null||mount==null||Catalog.InfantryMount(mount)||CargoConfiguration.Extra(set)||MercatorCompatibility.DropBay(set))return false;
            // A stock cargo-bay mount may be ammunition or a missile option,
            // not necessarily a MountedUnit. Its physical BAY is what matters.
            string label=(set.name??"").ToLowerInvariant();
            return label.Contains("cargo")||label.Contains("bay")||mount.Cargo||mount.Troops;
        }
        internal static bool Native(HardpointSet set,Loadout.Mount mount) =>
            (mount.MountType!=MountType.Cargo || mount.CargoLoad?.CarriedUnits?.Count>0) &&
            Native(set,mount.WeaponMount);

        internal static bool Native(WeaponSelector row)
        {
            var set=F.Get<HardpointSet>(row,"hardpointSet");
            var mount=row.GetValue();
            if(!Native(set,mount))return false;
            if(!mount.Cargo)return true;
            return row.TryGetUnitCargo(out var container)&&container!=null&&container.GetCargoDefinitions()?.Count>0;
        }

        internal static Bays ForRows(Aircraft a,IEnumerable<WeaponSelector> rows)
        {
            Bays bays=Bays.None;
            foreach(var row in rows)
            {
                if(!Native(row))continue;
                var set=F.Get<HardpointSet>(row,"hardpointSet");
                bays|=row.GetValue().Cargo&&row.TryGetUnitCargo(out var cargo)
                    ?SharedCargo.Resolve(a,set,null,cargo.GetCargoDefinitions()):Bay(set);
            }
            return bays;
        }

        internal static Bays Bay(HardpointSet set)
        {
            if(CargoConfiguration.Extra(set)||MercatorCompatibility.DropBay(set))return Bays.None;
            if(MercatorCompatibility.MainBay(set))return Bays.Front|Bays.Rear;
            // Verified installed Ibis/Tarantula native anchors. Whole-bay
            // selectors reserve BOTH halves, including non-MountedUnit weapons.
            if(set.hardpoints!=null)foreach(var h in set.hardpoints){if(h.transform==null)continue;
                string anchor=h.transform.name;
                if(anchor=="cargoBayMount_F"||anchor=="cargoBayFrontMount")return Bays.Front;
                if(anchor=="cargoBayMount_R"||anchor=="cargoBayRearMount")return Bays.Rear;
                if(anchor=="cargoBayMount")return Bays.Front|Bays.Rear;
            }
            // A real but unrecognized anchor is not made safe by a plausible
            // label. Name-only test descriptors have no physical hardpoints.
            if(set.hardpoints!=null&&set.hardpoints.Count>0)return Bays.Unknown;
            string name=(set.name??"").ToLowerInvariant();
            if(name.IndexOf("cargo",StringComparison.Ordinal)<0&&name.IndexOf("bay",StringComparison.Ordinal)<0)return Bays.Unknown;
            bool front=name.IndexOf("front",StringComparison.Ordinal)>=0;
            bool rear=name.IndexOf("rear",StringComparison.Ordinal)>=0;
            if(front==rear)return Bays.Unknown;
            return front?Bays.Front:Bays.Rear;
        }
        internal static Bays ForSelection(IEnumerable<KeyValuePair<HardpointSet,WeaponMount>> rows)
        {
            Bays bays=Bays.None;
            if(rows==null)return bays;
            foreach(var row in rows)if(Native(row.Key,row.Value))bays|=Bay(row.Key);
            return bays;
        }
        internal static Bays ForLoadout(Aircraft a){return ForLoadout(a,a==null?null:a.loadout);}
        internal static Bays ForLoadout(Aircraft a,Loadout selected)
        {return NativeLoadout(a,selected)|FieldCabin.Reserved(a);}
        internal static Bays NativeLoadout(Aircraft a,Loadout selected)
        {
            if(a==null||selected==null||a.weaponManager==null)return Bays.None;
            var sets=a.weaponManager.hardpointSets;
            if(sets==null)return Bays.None;
            Bays bays=Bays.None;
            for(int i=0;i<Math.Min(sets.Length,selected.mounts.Count);i++)
                {
                var slot=selected.mounts[i];
                if(CompactAirTransport.Is(a.definition)){
                    if(slot.MountType!=MountType.Cargo||slot.CargoLoad?.CarriedUnits?.Count>0)
                        bays|=CompactAirTransport.Occupied(a,sets[i],slot.WeaponMount);
                }
                else if(slot.MountType==MountType.Cargo&&selected==a.loadout&&SharedCargo.Emptied(sets[i]))continue;
                else if(Native(sets[i],slot))bays|=slot.MountType==MountType.Cargo
                    ?SharedCargo.Resolve(a,sets[i],slot.CargoLoad.CarriedUnits):Bay(sets[i]);
            }
            return bays;
        }
        internal static bool Supported(Bays bays)
        {return bays==Bays.None||bays==Bays.Front||bays==Bays.Rear||bays==Bays.Port||bays==Bays.Starboard||
            bays==Bays.SharedFront||bays==Bays.SharedRear;}
        internal static int MaxInfantry(Aircraft a,Bays bays)
        {
            int full=CargoConfiguration.Limit(a);
            var arranged=FieldCabin.Passengers(a);
            if(arranged!=null)return Mathf.Min(full,arranged.Count);
            if(bays==Bays.None)return full;
            if(SharedCargo.Shared(bays))return Mathf.Min(full,SharedCargo.Seats(a,bays).Length);
            // The Super Ibis only uses its eight rear seats, even with no missile launcher.
            if(HelicopterTransport.Super(a.definition))return bays==Bays.Front?full:0;
            if(CompactAirTransport.Is(a.definition))return bays==Bays.Port||bays==Bays.Starboard?full/2:0;
            return Supported(bays)&&!(bays==Bays.Rear&&DoorRouting.RearRampOnly(a.definition))?Mathf.Min(full/2,SeatMap(a,bays).Length):0;
        }
        // Seat index 0 begins at the back of the cabin; using the upper half
        // for front-only infantry avoids visually placing them in rear cargo.
        internal static int FirstSeat(Aircraft a,Bays bays)
        {return 0;}
        private static readonly Dictionary<AircraftDefinition,int[][]> seatMaps=new Dictionary<AircraftDefinition,int[][]>();
        private static int[] SeatMap(Aircraft a,Bays bays){
            int[][] maps;if(!seatMaps.TryGetValue(a.definition,out maps)){
                var layout=Cabin.For(a);float middle=Boundary(a);
                maps=new[]{Enumerable.Range(0,layout.PackedSeats).Where(i=>layout.Seat(i).z<middle-.15f).ToArray(),Enumerable.Range(0,layout.PackedSeats).Where(i=>layout.Seat(i).z>middle+.15f).ToArray()};seatMaps[a.definition]=maps;
            }return maps[bays==Bays.Front?0:1];
        }
        internal static float Boundary(Aircraft a){
            float front=0,rear=0;bool f=false,r=false;
            foreach(var set in a.weaponManager.hardpointSets.Where(h=>!CargoConfiguration.Extra(h)))foreach(var h in set.hardpoints){if(h.transform==null)continue;var n=h.transform.name;float z=a.transform.InverseTransformPoint(h.transform.position).z;if(n=="cargoBayMount_F"||n=="cargoBayFrontMount"){front=z;f=true;}if(n=="cargoBayMount_R"||n=="cargoBayRearMount"){rear=z;r=true;}}
            return f&&r?(front+rear)*.5f:(Cabin.For(a).Front+Cabin.For(a).Rear)*.5f;
        }
        internal static bool TryPhysicalSeat(Aircraft a,int slot,out int seat)
        {
            seat=0;
            if(a==null||slot<0)return false;
            var bays=ForLoadout(a);
            if(bays==Bays.None)
            {
                if(slot>=Cabin.For(a).PackedSeats)return false;
                seat=slot;return true;
            }
            if(slot>=MaxInfantry(a,bays))return false;
            seat=PhysicalSeat(a,slot,bays);return true;
        }

        internal static int PhysicalSeat(Aircraft a,int slot)=>PhysicalSeat(a,slot,ForLoadout(a));
        // Presentation callers may reuse the verified loadout snapshot for one pose pass.
        internal static int PhysicalSeat(Aircraft a,int slot,Bays bays){
            if(bays==Bays.None||HelicopterTransport.Super(a.definition)&&bays==Bays.Front)return slot;
            if(slot<0||slot>=MaxInfantry(a,bays))throw new InvalidOperationException("Infantry seat exceeds the verified free cabin section.");
            if(bays==Bays.Port||bays==Bays.Starboard)return slot*2+(bays==Bays.Port?1:0);
            if(SharedCargo.Shared(bays))return SharedCargo.ReservedSeat(a,slot);
            return SeatMap(a,bays)[slot];
        }
        internal static int Doors(Aircraft a)
        {
            if(a==null)return 7;
            if(FieldCabin.BlocksTroopRamp(a))return 0;
            var bays=FieldCabin.HasLoad(a)||FieldCabin.RampBusy(a)?ForLoadout(a):NativeLoadout(a,a.loadout);
            if(FieldCabin.HasLoad(a))return FieldCabin.Passengers(a)?.Count>0?6:0;
            if(CompactAirTransport.Is(a.definition))return CompactAirTransport.Sides(a,bays);
            if(bays==Bays.SharedFront)return 1;
            if(bays==Bays.SharedRear)return 6;
            if(HelicopterTransport.RampOnly(a.definition))return bays==Bays.None||bays==Bays.Front?1:0;
            if(bays==Bays.Front)return 1; // free rear half: rear ramp
            if(bays==Bays.Rear)return DoorRouting.RearRampOnly(a.definition)?0:6; // free front: side doors
            if(!Supported(bays))return 0;
            return 7;
        }
        internal static string Description(Bays bays)
        {
            if(bays==Bays.None)return "Full infantry cabin";
            if(bays==Bays.SharedFront)return "Custom Cargo forward. Infantry use the rear ramp.";
            if(bays==Bays.SharedRear)return "Custom Cargo aft. Infantry use the side doors.";
            if(bays==Bays.Port)return "Left bay occupied. Right-side seats and exit only.";
            if(bays==Bays.Starboard)return "Right bay occupied. Left-side seats and exit only.";
            if(bays==Bays.Front)return "Front native cargo: rear-half infantry, ramp only";
            if(bays==Bays.Rear)return "Rear native cargo: front-half infantry, side doors only (if supported)";
            return "Cannot mix: both bays occupied or unrecognized native cargo selector";
        }
    }
}
