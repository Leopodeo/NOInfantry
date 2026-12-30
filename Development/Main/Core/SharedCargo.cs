using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
using Bays = NOInfantry.Squads.CargoBayOccupancy.Bays;

namespace NOInfantry.Squads
{
    // Stock Custom Cargo packs vehicles into a single rectangular hold. Leave
    // that manifest in charge of the vehicles. Only reserve seats on the clear
    // side of the packed footprint, with a way out on that same side.
    internal static class SharedCargo
    {
        const float Clearance=.45f;
        internal static bool Shared(Bays bays)=>(bays&Bays.Shared)!=0;
        sealed class Plan
        {
            internal HardpointSet Bay;
            internal string[] Keys;
            internal Bays Occupied;
            internal bool Arranged;
            internal int[] Free=Array.Empty<int>();
            internal bool Matches(HardpointSet set,List<string> keys,List<UnitDefinition> defs)
            {
                if(Bay!=set || Keys.Length!=(keys?.Count??defs.Count))return false;
                for(int i=0;i<Keys.Length;i++)
                    if(Keys[i]!=(keys!=null?keys[i]:defs[i]?.jsonKey))return false;
                return true;
            }
        }
        // The per-soldier pose path reads the same manifest many times. Cache
        // by contents, since the native editor modifies lists in place.
        static readonly ConditionalWeakTable<Aircraft,Plan> plans=new ConditionalWeakTable<Aircraft,Plan>();
        // A drop updates the live container, not the saved CargoLoad. Track
        // only actual drops. An empty preview during spawn is not a drop.
        static readonly ConditionalWeakTable<HardpointSet,UnitCargo> spent=new ConditionalWeakTable<HardpointSet,UnitCargo>();
        internal static bool Emptied(HardpointSet set)
        {
            if(set==null||!spent.TryGetValue(set,out var c)||c==null||c.GetAmmoLoaded()!=0||
               set.hardpoints[0].GetSpawnedPrefab()!=c.gameObject)return false;
            var leaving=F.Get<CarriedUnit>(c,"currentlyDeployingUnit");
            return leaving==null||!leaving.gameObject.activeSelf;
        }
        [HarmonyPatch(typeof(UnitCargo),"DeployNext")]
        static class Dropped
        {
            internal static void Postfix(UnitCargo __instance,UnitPart ___part)
            {
                if(___part==null||!(___part.parentUnit is Aircraft a)||a.weaponManager==null||
                   !Transport.Supported(a.definition)||__instance.GetAmmoLoaded()!=0)return;
                foreach(var set in a.weaponManager.hardpointSets)
                {
                    if(set?.hardpoints==null||set.hardpoints.Count!=1||set.hardpoints[0]?.GetSpawnedPrefab()!=__instance.gameObject)continue;
                    spent.Remove(set);spent.Add(set,__instance);
                    break;
                }
                CargoSelectionRefresh.Request(a);
            }
        }
        [HarmonyPatch(typeof(UnitCargo),"RemoveUnitsWithoutDeploy")]
        static class ReplicatedDrop
        {
            static void Postfix(UnitCargo __instance,UnitPart ___part)=>Dropped.Postfix(__instance,___part);
        }
        static bool Whole(Aircraft a,HardpointSet set)
        {
            if(a==null||set?.hardpoints==null||set.hardpoints.Count!=1)return false;
            var t=set.hardpoints[0]?.transform;
            return t!=null&&(t.name=="cargoBayMount"||MercatorCompatibility.MainBay(set))&&FieldCargoFit.Supported(a);
        }
        internal static Bays Resolve(Aircraft a,HardpointSet set,List<string> keys,List<UnitDefinition> defs=null)
        {
            var native=CargoBayOccupancy.Bay(set);
            if(native!=(Bays.Front|Bays.Rear)||!Whole(a,set))return native;
            int count=keys?.Count??defs?.Count??0;
            if(count==0)return Bays.None;
            if(plans.TryGetValue(a,out var previous)&&previous.Matches(set,keys,defs))return previous.Occupied;
            var size=set.dimensions;
            var pack=new RectPacker(size.x,size.z);
            var plan=new Plan{Bay=set,Keys=new string[count]};
            float remaining=set.massLimit,first=size.z,last=0;
            for(int i=0;i<count;i++)
            {
                string key=keys!=null?keys[i]:defs[i]?.jsonKey;
                if(string.IsNullOrEmpty(key)||!Encyclopedia.Lookup.TryGetValue(key,out var unit)||unit==null||
                   unit.width<=0||unit.length<=0||unit.height>size.y||unit.mass<0)return native;
                plan.Keys[i]=key;
                var placed=pack.Insert(unit.width,unit.length);
                if(!placed.HasValue)return native;
                remaining-=unit.mass;
                first=Math.Min(first,placed.Value.yMin);
                last=Math.Max(last,placed.Value.yMax);
            }
            if(remaining<95f)return native;
            bool front=MercatorCompatibility.MainBay(set);
            float z=a.transform.InverseTransformPoint(set.hardpoints[0].transform.position).z;
            float clearDepth=size.z*.5f-(last-first)-Clearance;
            var cabin=Cabin.For(a);
            var seats=new List<int>();
            int cap=Mathf.FloorToInt(remaining/95f);
            for(int i=0;i<cabin.PackedSeats && seats.Count<cap;i++)
            {
                float seat=cabin.Seat(i).z;
                if(front?seat<=z+clearDepth:seat>=z-clearDepth)seats.Add(i);
            }
            plan.Free=seats.ToArray();
            plan.Occupied=seats.Count==0?native:(front?Bays.SharedFront:Bays.SharedRear);
            plans.Remove(a);
            plans.Add(a,plan);
            return plan.Occupied;
        }
        internal static int[] Seats(Aircraft a,Bays bays)=>
            plans.TryGetValue(a,out var plan)&&plan.Occupied==bays?plan.Free:Array.Empty<int>();

        // A vehicle-only sortie retains stock centering. If the first troops
        // board later, arrange the existing container before using those seats.
        internal static int ReservedSeat(Aircraft a,int slot)
        {
            if(!plans.TryGetValue(a,out var plan)||slot<0||slot>=plan.Free.Length)
                throw new InvalidOperationException("No seat reserved in the shared cargo hold.");
            if(!plan.Arranged)
            {
                var mount=plan.Bay.hardpoints[0].GetSpawnedPrefab();
                var container=mount!=null?mount.GetComponent<UnitCargo>():null;
                if(container!=null&&container.GetAmmoLoaded()>0)
                {
                    var rects=F.Get<List<Rect>>(container,"placedCargo");
                    var units=F.Get<List<CarriedUnit>>(container,"carriedUnits");
                    var center=F.Get<Vector2>(container,"centeringOffset");
                    if(rects!=null&&units!=null&&rects.Count>0&&units.Count>0)
                    {
                        Arrange(plan,rects,units,ref center);
                        F.Set(container,"centeringOffset",center);
                    }
                }
            }
            return plan.Free[slot];
        }

        static void Arrange(Plan plan,List<Rect> rects,List<CarriedUnit> units,ref Vector2 center)
        {
            float length=plan.Bay.dimensions.z;
            float first=length,last=0;
            foreach(var rect in rects){first=Math.Min(first,rect.yMin);last=Math.Max(last,rect.yMax);}
            float offset=plan.Occupied==Bays.SharedFront?length-last:-first;
            for(int i=0;i<units.Count;i++)
            {
                if(!units[i])continue;
                var t=units[i].transform;
                var p=t.localPosition;
                p.z+=offset-center.y;
                t.localPosition=p;
            }
            center.y=offset;
            plan.Arranged=true;
        }

        // Use the same packing as the in-game editor. Only translate along
        // the hold, never change the lateral packing, load order or payload.
        [HarmonyPatch(typeof(UnitCargo),"RecalcCentering")]
        static class Stow
        {
            static void Postfix(UnitCargo __instance,UnitPart ___part,List<Rect> ___placedCargo,
                List<CarriedUnit> ___carriedUnits,ref Vector2 ___centeringOffset)
            {
                if(___part==null||!(___part.parentUnit is Aircraft a)||a.weaponManager==null||
                   ___placedCargo.Count==0||___placedCargo.Count!=___carriedUnits.Count)return;
                var dims=__instance.CargoLimits.dimensions;
                foreach(var set in a.weaponManager.hardpointSets)
                {
                    if(set==null||set.dimensions!=dims||!Whole(a,set))continue;
                    var bays=Resolve(a,set,null,__instance.GetCargoDefinitions());
                    if(!Shared(bays))return;
                    if(!plans.TryGetValue(a,out var plan))return;
                    plan.Arranged=false;
                    if(a.loadout!=null&&a.loadout.mounts.Exists(m=>Catalog.InfantryMount(m.WeaponMount))||
                       CargoRearmSafety.HasPassengers(a))
                        Arrange(plan,___placedCargo,___carriedUnits,ref ___centeringOffset);
                    return;
                }
            }
        }
    }
}
