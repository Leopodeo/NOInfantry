using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The game's 155 mm gun emits a guided Missile even for direct fire.
        // Its native inertial seeker assumes that datalink implies a Unit.
        // A terrain mark has no Unit, so give this round its own immutable
        // global destination. Unit-targeted shots keep the stock seeker.
        readonly struct ShellEmission
        {
            internal readonly GroundVehicle Owner;
            internal readonly MissileDefinition Projectile;
            internal readonly GlobalPosition? Point;
            internal ShellEmission(Station l,Gun gun)
            {
                Owner=l.Ground;
                Projectile=F.Get<MissileDefinition>(gun,"guidedProjectile");
                Point=l.Order!=null&&l.Order.Contact==0?l.Order.Mark:(GlobalPosition?)null;
            }
        }
        [ThreadStatic] static ShellEmission emission;

        sealed class ShellMark
        {
            internal readonly GlobalPosition? Point;
            internal ShellMark(GlobalPosition? point)=>Point=point;

            internal void Bind(Missile round,InertialSeekerShell seeker)
            {
                F.Set(seeker,"useDatalink",false);
                F.Set(seeker,"targetTransform",null);
                F.Set(seeker,"knownVel",Vector3.zero);
                // Without a mark the stock direct-fire impact estimate stands.
                // Keep native dispersion, fins, trajectory, fuse and lifetime.
                if(!Point.HasValue)return;
                GlobalPosition point=Point.Value;
                round.SetAimpoint(point,Vector3.zero);
                F.Set(seeker,"knownPos",point);
                F.Set(seeker,"aimPos",point);
            }
        }

        // LocalStart may initialize a seeker during network spawn or later.
        // Only a weak link to the seeker survives the shot. No station, vehicle
        // or player references follow a round past release or a mission change.
        static readonly ConditionalWeakTable<InertialSeekerShell,ShellMark> shellMarks=new();

        [HarmonyPatch(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),
            typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)})]
        static class AttachVehicleMark
        {
            [HarmonyPostfix,HarmonyPriority(Priority.Last)]
            static void Spawned(MissileDefinition __0,Unit __4,Unit __5,Missile __result)
            {
                var shot=emission;
                if(!shot.Owner||shot.Owner!=__5||__4||!shot.Projectile||shot.Projectile!=__0||
                    !__result||!__result.IsServer||__result.disabled||
                    !__result.TryGetComponent<InertialSeekerShell>(out var seeker))return;
                var mark=new ShellMark(shot.Point);
                shellMarks.Add(seeker,mark);
                mark.Bind(__result,seeker);
            }
        }
        [HarmonyPatch(typeof(InertialSeekerShell),"Initialize")]
        static class RestoreVehicleMark
        {
            [HarmonyPostfix,HarmonyPriority(Priority.Last)]
            static void Initialized(InertialSeekerShell __instance,Unit __0)
            {
                if(__0||!shellMarks.TryGetValue(__instance,out var mark))return;
                var round=__instance.GetComponent<Missile>();
                if(round&&round.IsServer&&!round.disabled)mark.Bind(round,__instance);
            }
        }
    }
}
