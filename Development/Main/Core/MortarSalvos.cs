using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class MortarSalvos
    {
        private sealed class Flight{internal Missile Round;internal float Until;internal bool Ballistic;internal Unit Target;internal FactionHQ HQ;}
        private static readonly List<Flight> flights=new List<Flight>();
        internal static void Reset(){flights.Clear();}
        internal static int Count(FactionHQ hq,Unit target)
        {
            int count=0;
            for(int i=flights.Count-1;i>=0;i--)
            {
                var shot=flights[i];
                if((shot.Ballistic?Time.time>=shot.Until:shot.Round==null||shot.Round.disabled)||shot.Target==null||shot.Target.disabled){flights.RemoveAt(i);continue;}
                if(shot.HQ==hq&&shot.Target==target)count++;
            }
            return count;
        }
        internal static bool Allowed(Squad squad,Unit target)
        {
            return target!=null&&Count(squad.Vehicle.HQ.Value as FactionHQ,target)<3;
        }
        internal static void TrackBallistic(Squad s,Unit target,float until)
        {if(target!=null)flights.Add(new Flight{Ballistic=true,Until=until,Target=target,HQ=s.Vehicle.HQ.Value as FactionHQ});}
        internal static void Track(Missile round,Unit target,Unit owner)
        {
            if(round==null||owner==null||target==null||owner.GetComponent<Squad>()==null&&owner.GetComponent<FieldHowitzer>()==null)return;
            if(!InfantryProjectiles.IndirectShell(round.definition))return;
            flights.Add(new Flight{Round=round,Target=target,HQ=owner.HQ.Value as FactionHQ});
        }
    }
    [HarmonyPatch(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)})]
    internal static class MortarShotRegistration
    {private static void Postfix(Missile __result,Unit __4,Unit __5){MortarSalvos.Track(__result,__4,__5);IndirectFire.Spawned(__result,__5);}}
}
