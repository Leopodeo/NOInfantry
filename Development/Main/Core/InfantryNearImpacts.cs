using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    [HarmonyPatch]
    internal static class InfantryNearImpacts
    {
        private const float Radius=3f;
        private const int QueriesPerFrame=32;
        private static readonly Collider[] nearby=new Collider[32];
        private static int frame=-1,queries;
        private static readonly Squad[] affected=new Squad[nearby.Length];
        private static readonly MethodInfo trace=AccessTools.Method(AccessTools.Inner(typeof(BulletSim),"Bullet"),"TrajectoryTrace");
        private static readonly MethodInfo linecast=AccessTools.Method(typeof(Physics),nameof(Physics.Linecast),
            new[]{typeof(Vector3),typeof(Vector3),typeof(RaycastHit).MakeByRefType(),typeof(int)});
        private static readonly MethodInfo observe=AccessTools.Method(typeof(InfantryNearImpacts),nameof(TraceImpact));

        private static bool Prepare()=>trace!=null;
        private static MethodBase TargetMethod()=>trace;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach(var instruction in instructions)
            {
                if(instruction.Calls(linecast))
                {
                    // TrajectoryTrace arguments 3 and 6 are owner and visualOnly.
                    var owner=new CodeInstruction(OpCodes.Ldarg_3);
                    owner.labels.AddRange(instruction.labels);
                    owner.blocks.AddRange(instruction.blocks);
                    yield return owner;
                    yield return new CodeInstruction(OpCodes.Ldarg_S,(byte)6);
                    yield return new CodeInstruction(OpCodes.Call,observe);
                }
                else yield return instruction;
            }
        }

        private static bool TraceImpact(Vector3 from,Vector3 to,out RaycastHit hit,int layers,Unit owner,bool visualOnly)
        {
            bool infantryShot=owner!=null&&(Catalog.Is(owner.definition)||owner.GetComponent<FieldWeapon>()!=null);
            bool struck=infantryShot?ShotPath.Linecast(from,to,out hit,layers):Physics.Linecast(from,to,out hit,layers);
            if(!visualOnly&&owner!=null&&owner.IsServer&&FpvSquad.Airborne)FpvSquad.Intercept(from,struck?hit.point:to);
            if(struck&&!visualOnly&&Squad.Live.Count>0&&Plugin.CombatReactions.Value&&
               owner!=null&&owner.IsServer&&owner.HQ.Value is FactionHQ hostile)
                Observe(hit,hostile);
            return struck;
        }

        private static void Observe(RaycastHit hit,FactionHQ hostile)
        {
            if(frame!=Time.frameCount){frame=Time.frameCount;queries=0;}
            if(queries>=QueriesPerFrame)return;
            queries++;

            Vector3 position=hit.point;
            var directHit=hit.collider.GetComponentInParent<UnitPart>()?.parentUnit;
            int teams=0;
            int count=Physics.OverlapSphereNonAlloc(position,Radius,nearby,PhysicsLayers.DefaultMask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var collider=nearby[i];
                if(collider==hit.collider||!collider.TryGetComponent<UnitPart>(out var part))continue;
                var unit=part.parentUnit;
                if(unit==null||unit.HQ.Value==null||unit.HQ.Value==hostile||
                   unit.disabled||!Catalog.Is(unit.definition))continue;
                var squad=unit.GetComponent<Squad>();
                if(squad==null||!squad.Server||squad.Mode!=SquadMode.Ground||Time.time<squad.SafeDropUntil)continue;
                var member=squad.Find(part);
                if(member==null||member.Model.Dead||part.hitPoints<=0||FieldOperators.Detached(member))continue;

                var start=position+hit.normal*.05f;
                if(Physics.Linecast(start,collider.bounds.center,out var obstruction,WalkSurface.Mask,QueryTriggerInteraction.Ignore)&&
                   WalkSurface.Owner(obstruction.collider)!=unit)continue;
                member.Street.Notice(member,position,false);
                // One impact cannot count as a burst merely because four
                // soldiers are close together. Direct damage uses Hit instead.
                if(unit==directHit)continue;
                bool counted=false;
                for(int k=0;k<teams;k++)if(affected[k]==squad){counted=true;break;}
                if(counted)continue;
                affected[teams++]=squad;
                squad.Combat.NearImpact(squad);
            }
            if(teams>0)System.Array.Clear(affected,0,teams);
        }
    }
}