using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Use the mission's native score. The aircraft tracker is also consumed by
    // other systems, so change only the argument seen by DynamicMusic.Update.
    [HarmonyPatch]
    internal static class VcsInfantryMusic
    {
        static float fire,pressure,impact,lastHit,lastDamage;

        internal static void Clear()
        {
            fire=pressure=impact=0;
            lastHit=VcsFeedback.HitAt;
            lastDamage=VcsFeedback.DamageAt;
        }

        // These are the confirmed shot deltas used by recoil on both peers.
        // Decay in simulation time so opening a pause menu cannot build tension.
        internal static void Tick(Squad squad,int shots,bool hurt)
        {
            float dt=Time.deltaTime;
            if(dt<=0)return;
            fire=Mathf.MoveTowards(fire,0,dt*.185f);
            pressure=Mathf.MoveTowards(pressure,0,dt*.21f);
            impact=Mathf.MoveTowards(impact,0,dt*.16f);
            if(shots>0)fire=Mathf.Min(1.05f,Mathf.Max(.64f,fire)+.105f*shots);
            if(squad.Mode==SquadMode.Ground)
            {
                if(squad.Combat.UnderFire)pressure=Mathf.Max(pressure,.64f);
                if(VcsFeedback.Suppressed>0)
                    pressure=Mathf.Max(pressure,.46f+.58f*VcsFeedback.Suppressed);
            }
            if(lastHit!=VcsFeedback.HitAt)
            {
                lastHit=VcsFeedback.HitAt;
                if(VcsFeedback.Last==VcsFeedback.Kill)impact=Mathf.Max(impact,.95f);
                else if(VcsFeedback.Last==VcsFeedback.Hit)impact=Mathf.Max(impact,.68f);
            }
            if(hurt||lastDamage!=VcsFeedback.DamageAt)
            {
                lastDamage=VcsFeedback.DamageAt;
                impact=1.15f;
            }
        }

        static float Perspective(float aircraft)
        {
            if(!VcsLink.Local||VcsDeath.Blocked||!MissionManager.IsRunning)return aircraft;
            // Native rise rate uses the raw sum of squares. Native layer selection
            // clamps it, smooths it and gives mission music priority.
            return Mathf.Sqrt(fire*fire+pressure*pressure+impact*impact);
        }

        static IEnumerable<MethodBase> TargetMethods()
        {
            var type=typeof(Aircraft).Assembly.GetType("DynamicMusic");
            var update=type!=null?AccessTools.DeclaredMethod(type,"Update"):null;
            if(update!=null)yield return update;
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source)
        {
            var code=new List<CodeInstruction>(source);
            // The on-foot zero and the aircraft intensity merge at this store.
            // Move its branch labels too, so both paths pass through Perspective.
            for(int i=1;i+3<code.Count;i++)
            {
                var getter=code[i].operand as MethodInfo;
                if(getter==null||getter.DeclaringType?.FullName!="IntensityTracker"||
                   getter.Name!="get_Intensity"||getter.ReturnType!=typeof(float)||
                   !code[i+1].IsStloc()||!code[i+2].IsLdloc()||
                   !(code[i+3].operand is MethodInfo clamp)||clamp.Name!="Clamp01"||
                   clamp.DeclaringType!=typeof(Mathf))continue;
                var call=new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(VcsInfantryMusic),nameof(Perspective)));
                call.labels.AddRange(code[i+1].labels);
                code[i+1].labels.Clear();
                code.Insert(i+1,call);
                return code;
            }
            Debug.LogWarning("BattleSpace could not identify the native music input. Retaining default playback.");
            return code;
        }
    }
}
