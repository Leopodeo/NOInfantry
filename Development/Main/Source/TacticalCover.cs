using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace NOInfantry.Squads
{
    internal static partial class VcsSquadTactics
    {
        // SoldierCover computes a crouch/peek posture together with each
        // footprint. Preserve the pair when a player requested cover. Stock
        // combat cover and shelter jobs always have first use of the walker.
        static Team ManualCover(Squad s)
        {
            if(!s||!s.Server||s.Mode!=SquadMode.Ground||s.HasDestination||s.Combat.CoverFeet!=null||
               s.ShelterSlots!=null||s.ShelterApproachFeet!=null||s.Passage!=null||
               !teams.TryGetValue(s,out var t)||t.Revision!=s.GroundOrderRevision||t.Posture!=Form.Cover||
               t.WaitingForWalkers||t.Posts==null||t.Poses==null||s.Members==null||
               t.Posts.Length!=s.Members.Length||t.Poses.Length!=s.Members.Length)return null;
            return t;
        }
        static byte[] PosesFor(byte[] original,Squad s)=>original??ManualCover(s)?.Poses;
        static GlobalPosition[] FeetFor(GlobalPosition[] original,Squad s)=>original??ManualCover(s)?.Posts;

        [HarmonyPostfix,HarmonyPatch(typeof(SquadState),nameof(SquadState.Fill))]
        static void SendCover(Squad __0,SquadState __result)
        {
            if(__result.SoldierCoverFeet!=null||ManualCover(__0) is not Team t)return;
            __result.SoldierCoverFeet=t.Posts;
            __result.SoldierCoverPoses=t.Poses;
        }

        // Only project manual positions into the two consumers that render
        // a covered actor and select prone slots. The AI retains its real
        // attacker, pressure timer and navigation state throughout.
        [HarmonyPatch]
        static class Posture
        {
            static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(IndividualCoverPose),nameof(IndividualCoverPose.Update));
                yield return AccessTools.Method(typeof(CombatProne),nameof(CombatProne.Choose));
            }

            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
            {
                var poses=AccessTools.PropertyGetter(typeof(InfantryCombat),nameof(InfantryCombat.CoverPoses));
                var feet=AccessTools.PropertyGetter(typeof(InfantryCombat),nameof(InfantryCombat.CoverFeet));
                var projectPoses=AccessTools.Method(typeof(VcsSquadTactics),nameof(PosesFor));
                var projectFeet=AccessTools.Method(typeof(VcsSquadTactics),nameof(FeetFor));
                foreach(var op in code)
                {
                    yield return op;
                    var offer=op.Calls(poses)?projectPoses:op.Calls(feet)?projectFeet:null;
                    if(offer==null)continue;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call,offer);
                }
            }
        }
    }
}
