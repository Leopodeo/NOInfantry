using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal enum EditorInsertion { Automatic, Ground, HotDrop, FastRope, Parachute, Halo, Haho }

    internal static partial class AircraftLandingZones
    {
        private const string Key="noInfantryAircraftLandingZones";

        internal sealed class Order
        {
            internal GlobalPosition Point;
            internal EditorInsertion Mode;
        }

        private sealed class Assignment
        {
            internal Order Order;
            internal bool Released;
        }

        private static readonly ConditionalWeakTable<SavedAircraft,Order> orders=new ConditionalWeakTable<SavedAircraft,Order>();
        private static readonly ConditionalWeakTable<Aircraft,Assignment> assigned=new ConditionalWeakTable<Aircraft,Assignment>();

        internal static Order Get(SavedAircraft saved) => saved!=null&&orders.TryGetValue(saved,out var order)?order:null;

        internal static AircraftDefinition Definition(SavedAircraft saved) => saved==null?null:saved.Unit?.definition as AircraftDefinition ??
            Encyclopedia.i?.aircraft.FirstOrDefault(d=>d.jsonKey==saved.type);

        internal static EditorInsertion[] Modes(AircraftDefinition definition) =>
            HelicopterTransport.RampOnly(definition)
                ? new[]{EditorInsertion.Automatic,EditorInsertion.Ground,EditorInsertion.HotDrop,EditorInsertion.Parachute,EditorInsertion.Halo,EditorInsertion.Haho}
                : DoorRouting.RearRampOnly(definition)||PrimroseCompatibility.Is(definition)
                ? new[]{EditorInsertion.Automatic,EditorInsertion.Parachute,EditorInsertion.Halo,EditorInsertion.Haho}
                : (EditorInsertion[])Enum.GetValues(typeof(EditorInsertion));

        internal static string Name(EditorInsertion mode)
        {
            switch(mode)
            {
                case EditorInsertion.Ground:return "Ground deploy";
                case EditorInsertion.HotDrop:return "Hot drop";
                case EditorInsertion.FastRope:return "Fast rope";
                case EditorInsertion.Parachute:return "Standard parachute";
                case EditorInsertion.Halo:return "HALO";
                case EditorInsertion.Haho:return "HAHO";
                default:return "Automatic";
            }
        }

        internal static bool SetPoint(SavedAircraft saved,GlobalPosition point)
        {
            if(saved==null||!Valid(point)||!Transport.Supported(Definition(saved)))return false;
            orders.GetOrCreateValue(saved).Point=point;
            return true;
        }

        internal static void Clear(SavedAircraft saved)
        {if(saved!=null)orders.Remove(saved);}

        private static bool Valid(GlobalPosition p) => Coordinate(p.x)&&Coordinate(p.y)&&Coordinate(p.z);
        private static bool Coordinate(float value) => !float.IsNaN(value)&&!float.IsInfinity(value)&&Mathf.Abs(value)<10000000f;

        internal static bool Surface(GlobalPosition point,out GlobalPosition supported)
        {
            supported=default;
            if(!Valid(point))return false;
            var at=point.ToLocalPosition();
            if(!Physics.Raycast(new Vector3(at.x,Datum.LocalSeaY+30000f,at.z),Vector3.down,out var hit,60000f,
                PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore)||
                hit.point.y<=Datum.LocalSeaY+.06f||hit.normal.y<Mathf.Cos(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad))
                return false;
            supported=(hit.point+Vector3.up*.04f).ToGlobalPosition();
            return true;
        }

        internal static void AttachSpawnOrder(Aircraft aircraft,Order order)
        {
            var a=assigned.GetOrCreateValue(aircraft);
            a.Order=new Order{Point=order.Point,Mode=order.Mode};
            a.Released=false;
        }

        internal static bool Assigned(Aircraft aircraft) => aircraft!=null&&assigned.TryGetValue(aircraft,out _);

        internal static void RememberRelease(Aircraft aircraft)
        {if(assigned.TryGetValue(aircraft,out var a))a.Released=true;}

        internal static bool Compatible(Aircraft a,Insertion method,MountedUnit[] cargo)
        {
            if(cargo.Length==0)return false;
            if(method==Insertion.Parachute)return Plugin.IndividualAirdrop.Value&&DoorRouting.Mask(a,DoorOperation.Air)!=0&&cargo.All(ParachuteKit.Available);
            if(method==Insertion.Rope)return Plugin.FastRopeEnabled.Value&&DoorRouting.Mask(a,DoorOperation.Rope)!=0&&
                cargo.All(c=>!Motorbikes.Is(c.definition.unitPrefab.GetComponent<Squad>().Spec));
            return DoorRouting.Mask(a,DoorOperation.Ground)!=0;
        }

        internal static bool TryPlan(Aircraft aircraft,MountedUnit[] cargo,out InfantrySortiePlan plan)
        {
            plan=null;
            if(!assigned.TryGetValue(aircraft,out var assignment)||assignment.Released||cargo.Length==0)return false;
            var order=assignment.Order;
            if(!Surface(order.Point,out var site))return false;
            Vector3 at=site.ToLocalPosition();
            bool fixedWing=AIAircraftPolicy.FixedWing(aircraft);
            bool ground=!fixedWing&&DoorRouting.Mask(aircraft,DoorOperation.Ground)!=0&&
                AIAircraftPolicy.TryLandSurface(at,aircraft,out var groundPoint)&&AIAircraftPolicy.GroundFootprint(aircraft,groundPoint);
            bool rope=!fixedWing&&Plugin.FastRopeEnabled.Value&&DoorRouting.Mask(aircraft,DoorOperation.Rope)!=0&&
                cargo.All(c=>!Motorbikes.Is(c.definition.unitPrefab.GetComponent<Squad>().Spec))&&
                AIAircraftPolicy.GroundFootprint(aircraft,at,true);
            bool air=Plugin.IndividualAirdrop.Value&&cargo.Any(ParachuteKit.Available)&&
                DoorRouting.Mask(aircraft,DoorOperation.Air)!=0&&ParachutePlan.LandingZone(site,out _);
            bool steer=cargo.Any(c=>ParachutePlan.Capable(c.definition.unitPrefab.GetComponent<Squad>().Spec));
            Insertion method;
            byte jump=0;
            switch(order.Mode)
            {
                case EditorInsertion.Ground:
                case EditorInsertion.HotDrop:
                    if(!ground)return false;
                    method=Insertion.Ground;
                    break;
                case EditorInsertion.FastRope:
                    if(!rope)return false;
                    method=Insertion.Rope;
                    break;
                case EditorInsertion.Parachute:
                case EditorInsertion.Halo:
                case EditorInsertion.Haho:
                    if(!air||(order.Mode!=EditorInsertion.Parachute&&!steer))return false;
                    method=Insertion.Parachute;
                    jump=order.Mode==EditorInsertion.Halo?(byte)1:order.Mode==EditorInsertion.Haho?(byte)2:(byte)0;
                    break;
                default:
                    bool safe=AIAircraftPolicy.SiteSafe(aircraft,at);
                    // Automatic orders can change the insertion site, never the
                    // team's destination. Exact methods stay pinned to the marker.
                    if(!fixedWing&&(!safe||!ground&&!rope)&&
                        AIAircraftPolicy.PlanAt(aircraft,site,InfantrySortiePlan.Intent.Reinforce,
                            air&&cargo.All(ParachuteKit.Available),out var nearby)&&
                        Compatible(aircraft,nearby.Method,cargo))
                    {
                        plan=nearby;
                        plan.Authored=plan.AutomaticMode=true;
                        plan.AuthoredJumpMode=steer?(byte)2:(byte)0;
                        return true;
                    }
                    if(safe&&ground)method=Insertion.Ground;
                    else if(safe&&rope)method=Insertion.Rope;
                    else if(air){method=Insertion.Parachute;jump=steer?(byte)2:(byte)0;}
                    else return false;
                    break;
            }
            plan=new InfantrySortiePlan{Method=method,Goal=site,Site=site,Authored=true,AuthoredJumpMode=jump,
                HotDrop=order.Mode==EditorInsertion.HotDrop,AutomaticMode=order.Mode==EditorInsertion.Automatic};
            return true;
        }

        private static IEnumerable<SavedAircraft> AircraftIn(Mission mission)
        {
            var units=new List<SavedUnit>();
            MissionManager.GetAllSavedUnitsNonAlloc(mission,units,true);
            return units.OfType<SavedAircraft>().Distinct();
        }

        [HarmonyPatch(typeof(NewtonsoftHelper),"ToJson")]
        private static class SaveMission
        {
            private static void Postfix(object __0,bool __1,ref string __result)
            {
                if(!(__0 is Mission mission)||string.IsNullOrEmpty(__result))return;
                var entries=new JObject();
                foreach(var aircraft in AircraftIn(mission))
                {
                    var order=Get(aircraft);
                    if(order==null||string.IsNullOrEmpty(aircraft.UniqueName))continue;
                    entries[aircraft.UniqueName]=new JObject
                    {
                        ["x"]=order.Point.x,["y"]=order.Point.y,["z"]=order.Point.z,["mode"]=order.Mode.ToString()
                    };
                }
                if(!entries.HasValues)return;
                var root=JObject.Parse(__result);
                root[Key]=entries;
                __result=root.ToString(__1?Formatting.Indented:Formatting.None);
            }
        }

        [HarmonyPatch(typeof(MissionSaveLoad),"TryReadJson")]
        private static class LoadMission
        {
            private static void Postfix(string __1,ref Mission __2,bool __result)
            {
                if(!__result||__2==null||string.IsNullOrEmpty(__1)||__1.IndexOf(Key,StringComparison.Ordinal)<0)return;
                try
                {
                    if(!(JObject.Parse(__1)[Key] is JObject entries))return;
                    foreach(var aircraft in AircraftIn(__2))
                    {
                        if(string.IsNullOrEmpty(aircraft.UniqueName)||!(entries[aircraft.UniqueName] is JObject row)||
                            !Number(row["x"],out var x)||!Number(row["y"],out var y)||!Number(row["z"],out var z)||
                            row["mode"]?.Type!=JTokenType.String||!Enum.TryParse(row["mode"].Value<string>(),out EditorInsertion mode)||
                            !Enum.IsDefined(typeof(EditorInsertion),mode))continue;
                        var order=orders.GetOrCreateValue(aircraft);
                        order.Point=new GlobalPosition(x,y,z);
                        order.Mode=mode;
                    }
                }
                catch(JsonException error){Plugin.Log.LogWarning("Aircraft landing zones ignored. "+error.Message);}
            }

            private static bool Number(JToken token,out float value)
            {
                value=0f;
                if(token==null||token.Type!=JTokenType.Float&&token.Type!=JTokenType.Integer)return false;
                value=token.Value<float>();
                return Coordinate(value);
            }
        }

        // A mission can predate the current number of hidden infantry selections.
        // The native manager replaces the ENTIRE loadout if the slot count differs.
        // Repair the newly created list only, before the first aircraft initialization.
        [HarmonyPatch(typeof(SavedLoadout),nameof(SavedLoadout.CreateLoadout),new[]{typeof(WeaponManager)})]
        private static class RestoreMissionSlots
        {
            private static void Postfix(WeaponManager __0,Loadout __result)
            {
                if(__0==null||__result==null)return;
                CompleteCargoSlots(__0.hardpointSets,__result);
            }
        }

        internal static bool CompleteCargoSlots(HardpointSet[] sets,Loadout loadout)
        {
            var mounts=loadout?.WeaponSlots();
            if(sets==null||sets.Length>TransportLoadoutBounds.Limit||mounts==null||mounts.Count==0||mounts.Count>=sets.Length)return false;
            for(int i=mounts.Count;i<sets.Length;i++)
                if(sets[i]==null||!CargoConfiguration.Extra(sets[i]))return false;
            if(!mounts.Any(Catalog.InfantryMount))return false;
            while(mounts.Count<sets.Length)mounts.Add(null);
            return true;
        }

        [HarmonyPatch(typeof(Spawner),"TrySpawnAircraft",new[]{typeof(SavedAircraft),typeof(Player),typeof(Aircraft)},
            new[]{ArgumentType.Normal,ArgumentType.Normal,ArgumentType.Ref})]
        private static class AssignAtSpawn
        {
            private static void Postfix(SavedAircraft __0,ref Aircraft __2,bool __result)
            {
                var order=Get(__0);
                if(!__result||order==null||__2==null||!__2.IsServer||GameManager.gameState==GameState.Editor||
                    !Transport.Supported(__2.definition)||!Modes(__2.definition).Contains(order.Mode))return;
                AttachSpawnOrder(__2,order);
                if(__2.Player!=null)
                {
                    if(order.Mode==EditorInsertion.Halo||order.Mode==EditorInsertion.Haho||
                        order.Mode==EditorInsertion.Automatic||order.Mode==EditorInsertion.Parachute)
                        ParachutePlan.Set(__2,order.Mode==EditorInsertion.Halo?(byte)1:
                            order.Mode==EditorInsertion.Parachute?(byte)0:(byte)2,
                            order.Mode!=EditorInsertion.Parachute,order.Point);
                    Transport.SetHotDrop(__2.persistentID.Id,order.Mode==EditorInsertion.HotDrop);
                }
                else AIAircraftPolicy.RefreshAuthoredOrder(__2);
            }
        }
    }
}
