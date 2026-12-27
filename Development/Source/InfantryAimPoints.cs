using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Keep native lead, gravity, drag and observed-shot correction. Only replace
    // the target position: a squad root is empty space, not a damageable soldier.
    // Registered at startup by InfantryAimPointInstall (after Plugin's PatchAll),
    // only when the native AimSolver layout matches; otherwise the native
    // implementation stays in place and a warning is logged.
    internal static class InfantryAimPoints
    {
        internal static bool Enabled=true; // Isolated before/after damage fixture only.
        internal static bool CorrectObserved=true;
        private sealed class TrackedBody{internal Unit Target;internal Member Member;internal float VisibilityUntil;internal bool Clear,Prone;}
        private static readonly ConditionalWeakTable<AimSolver,TrackedBody> tracked=new ConditionalWeakTable<AimSolver,TrackedBody>();
        private static readonly string[] correctionFields={
            "aimCorrection","simCorrection","lastSimCorrection","simCorrectionRate","simCorrectionSmoothed","correctionSmoothingVel"
        };
        private static bool Alive(Member m)
        {return m!=null&&m.Part!=null&&m.Part.hitPoints>0&&m.Model!=null&&!m.Model.Dead&&m.Hitbox!=null&&m.Hitbox.enabled;}

        [HarmonyPriority(Priority.First)]
        internal static bool Prefix(AimSolver __instance,ref float __0,ref Vector3 __result)
        {
            // Native solvers on non-infantry weapons are never touched.
            var owner=F.Get<Unit>(__instance,"attachedUnit");
            if(owner==null||owner.GetComponent<Squad>()==null)return true;
            var muzzle=F.Get<Transform>(__instance,"firingTransform");
            var target=F.Get<Unit>(__instance,"currentTarget");
            if(muzzle!=null&&target!=null&&!target.disabled&&F.Get<Unit>(__instance,"attachedUnit")!=null&&
                F.Get<WeaponInfo>(__instance,"weaponInfo")!=null)return true;
            // A turret can keep its own target briefly after the solver's
            // target is cleared. Mark the shot out of range for this tick.
            __0=float.PositiveInfinity;
            __result=muzzle==null?Vector3.forward:muzzle.forward;
            return false;
        }
        internal static GlobalPosition TargetPosition(Unit unit,AimSolver solver)
        {
            if(AirDefense.AimPoint(unit,solver,true,out var airAim))return airAim.ToGlobalPosition();
            if(LightAttackGuidance.LaunchAim(unit,solver,out var launcherAim))return launcherAim;
            return MemberPosition(unit,solver);
        }

        // Cold Front changed the virtual Unit position lookup to a faction's
        // tracked position. Keep the native success/failure and tracked
        // position; only shift its in-game squad representation to the
        // relative member offset. No new knowledge of a Unit is introduced.
        internal static bool KnownMemberPosition(FactionHQ hq,Unit unit,out GlobalPosition position,AimSolver solver)
        {
            // During spawn, faction handover or despawn a turret may still
            // have a target while its owner has no contact database.
            if(hq==null||unit==null){position=default;return false;}
            if(!hq.TryGetKnownPosition(unit,out position))return false;
            if(!Enabled||unit==null||solver==null)return true;
            // Stock direct-fire guns were still tracking the empty centre of a
            // formation. Preserve the game's reported position and only shift
            // its offset for a known infantry target, never an indirect mission.
            if(!Catalog.Is(unit.definition)||unit.GetComponent<Squad>()==null)return true;
            var owner=F.Get<Unit>(solver,"attachedUnit");
            if(owner==null)return true;
            if(owner.GetComponent<Squad>()==null)
            {
                var weapon=F.Get<WeaponInfo>(solver,"weaponInfo");
                if(weapon==null||!weapon.gun||weapon.missile||F.Get<bool>(solver,"artillery"))return true;
            }
            var root=unit.transform.position.ToGlobalPosition();
            position=position+(MemberPosition(unit,solver)-root);
            return true;
        }

        private static GlobalPosition MemberPosition(Unit unit,AimSolver solver)
        {
            var root=unit.transform.position;
            var squad=Enabled?unit.GetComponent<Squad>():null;
            if(squad==null||!squad.Initialized||squad.Mode==SquadMode.Carried)return root.ToGlobalPosition();
            var info=F.Get<WeaponInfo>(solver,"weaponInfo");
            if(info==null||!info.gun)return root.ToGlobalPosition();
            var muzzle=F.Get<Transform>(solver,"firingTransform");
            if(muzzle==null)return root.ToGlobalPosition();
            var selected=tracked.GetValue(solver,_=>new TrackedBody());
            bool precision=info.shortName==".50"||info.shortName=="7.62 DMR";
            var owner=F.Get<Unit>(solver,"attachedUnit");
            if(selected.Target==unit&&Alive(selected.Member)&&selected.Prone==selected.Member.CombatProne)
            {
                var hitbox=selected.Member.Hitbox;
                var current=hitbox.transform.TransformPoint(hitbox.center);
                if(!precision)return current.ToGlobalPosition();
                if(Time.time>=selected.VisibilityUntil)
                {selected.Clear=ShotPath.Segment(muzzle.position,current,owner,unit);selected.VisibilityUntil=Time.time+.15f;}
                if(selected.Clear)return current.ToGlobalPosition();
            }
            Member next=null;float best=float.MaxValue;
            foreach(var member in squad.Members)
            {
                if(!Alive(member))continue;
                Vector3 point=member.Hitbox.transform.TransformPoint(member.Hitbox.center);
                if(precision&&!ShotPath.Segment(muzzle.position,point,owner,unit))continue;
                float distance=(point-muzzle.position).sqrMagnitude;
                if(distance<best){best=distance;next=member;}
            }
            selected.Target=unit;selected.Member=next;selected.Clear=next!=null;selected.VisibilityUntil=Time.time+.15f;
            selected.Prone=next!=null&&next.CombatProne;
            // A body change is a new aim point within the same native Unit. Discard
            // the previous body's observed-shot correction before it biases the next.
            F.Set(solver,"observedBullet",null);
            foreach(var name in correctionFields)F.Set(solver,name,Vector3.zero);
            F.Set(solver,"lastSim",-100f);
            return (next==null?root:next.Hitbox.transform.TransformPoint(next.Hitbox.center)).ToGlobalPosition();
        }
        internal static Vector3 TargetVelocity(Rigidbody body,AimSolver solver)
        {
            TrackedBody choice;
            if(tracked.TryGetValue(solver,out choice)&&choice.Target!=null&&choice.Target.rb==body&&Alive(choice.Member))
            {
                var s=choice.Member.Owner;int index=System.Array.IndexOf(s.Members,choice.Member);
                if(s.Mode==SquadMode.Paradropping&&s.Flight!=null&&index>=0)return s.transform.TransformDirection(s.Flight.Members[index].Velocity);
                if(s.MemberMotion!=null&&index>=0&&index<s.MemberMotion.Length&&s.MemberMotion[index]!=null)
                {var state=s.MemberMotion[index];return (state.GlobalWorld-state.PreviousGlobalWorld)/Mathf.Max(.001f,Time.fixedDeltaTime);}
            }
            return DroneWeaponVelocity.Read(body);
        }
        internal static float TargetSpeed(Unit unit,AimSolver solver)
        {
            TrackedBody choice;
            if(tracked.TryGetValue(solver,out choice)&&choice.Target==unit&&Alive(choice.Member))
            {
                // Native AimSolver skips velocity below root speed1m/s. A
                // soldier can be regrouping while that kinematic root is still.
                var velocity=TargetVelocity(unit.rb,solver);
                if(velocity.sqrMagnitude>.0001f)return Mathf.Max(1.01f,velocity.magnitude);
            }
            return unit.speed;
        }
        internal static GlobalPosition ObservedPosition(Unit unit,AimSolver solver)
        {
            if(AirDefense.AimPoint(unit,solver,false,out var airAim))return airAim.ToGlobalPosition();
            TrackedBody selected;
            if(Enabled&&CorrectObserved&&tracked.TryGetValue(solver,out selected)&&selected.Target==unit&&Alive(selected.Member)&&selected.Prone==selected.Member.CombatProne)
                return selected.Member.Hitbox.transform.TransformPoint(selected.Member.Hitbox.center).ToGlobalPosition();
            return unit.transform.position.ToGlobalPosition();
        }
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var velocity=AccessTools.PropertyGetter(typeof(Rigidbody),nameof(Rigidbody.linearVelocity));var speed=AccessTools.Field(typeof(Unit),"speed");bool first=true,firstSpeed=true;
            foreach(var code in RewriteVector(instructions))
            {
                if(firstSpeed&&code.LoadsField(speed))
                {
                    firstSpeed=false;var load=new CodeInstruction(OpCodes.Ldarg_0);load.labels.AddRange(code.labels);code.labels.Clear();load.blocks.AddRange(code.blocks);code.blocks.Clear();yield return load;
                    code.opcode=OpCodes.Call;code.operand=AccessTools.Method(typeof(InfantryAimPoints),nameof(TargetSpeed));
                }
                if(first&&code.Calls(velocity))
                {
                    first=false;var load=new CodeInstruction(OpCodes.Ldarg_0);load.labels.AddRange(code.labels);code.labels.Clear();load.blocks.AddRange(code.blocks);code.blocks.Clear();yield return load;
                    code.opcode=OpCodes.Call;code.operand=AccessTools.Method(typeof(InfantryAimPoints),nameof(TargetVelocity));
                }
                yield return code;
            }
            if(first||firstSpeed)throw new InvalidOperationException("Native target velocity read changed.");
        }
        private static IEnumerable<CodeInstruction> RewriteVector(IEnumerable<CodeInstruction> instructions)
        {
            var body=instructions.ToList();
            var old=AccessTools.Method(typeof(GlobalPositionExtensions),"GlobalPosition",new[]{typeof(Unit)});
            var known=AccessTools.Method(typeof(FactionHQ),"TryGetKnownPosition",new[]{typeof(Unit),typeof(GlobalPosition).MakeByRefType()});
            var oldReads=old==null?0:body.Count(c=>c.Calls(old));
            var knownReads=known==null?0:body.Count(c=>c.Calls(known));
            if(oldReads==1&&knownReads==0)return Rewrite(body,nameof(TargetPosition));
            if(oldReads==0&&knownReads==1)return ReplaceCall(body,known,nameof(KnownMemberPosition));
            throw new InvalidOperationException("Native AimSolver position layout changed; expected one supported lookup, found "+oldReads+" Unit position and "+knownReads+" faction position reads.");
        }

        private static IEnumerable<CodeInstruction> ReplaceCall(IEnumerable<CodeInstruction> instructions,MethodInfo original,string method)
        {
            var replacement=AccessTools.Method(typeof(InfantryAimPoints),method);
            int matches=0;
            foreach(var code in instructions)
            {
                if(code.Calls(original))
                {
                    var load=new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(code.labels);code.labels.Clear();
                    load.blocks.AddRange(code.blocks);code.blocks.Clear();
                    yield return load;code.opcode=OpCodes.Call;code.operand=replacement;matches++;
                }
                yield return code;
            }
            if(matches!=1)throw new InvalidOperationException("Native game position layout changed; expected one lookup, found "+matches);
        }

        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,string method)
        {
            var original=AccessTools.Method(typeof(GlobalPositionExtensions),"GlobalPosition",new[]{typeof(Unit)});
            var replacement=AccessTools.Method(typeof(InfantryAimPoints),method);
            int matches=0;
            foreach(var code in instructions)
            {
                if(code.Calls(original))
                {
                    var load=new CodeInstruction(OpCodes.Ldarg_0);
                    load.labels.AddRange(code.labels);code.labels.Clear();
                    load.blocks.AddRange(code.blocks);code.blocks.Clear();
                    yield return load;code.opcode=OpCodes.Call;code.operand=replacement;matches++;
                }
                yield return code;
            }
            if(matches!=1)throw new InvalidOperationException("Native AimSolver target-position layout changed; expected one Unit position read, found "+matches);
        }
    }
    // Registered by InfantryAimPointInstall when exactly one native AimSolver
    // method both reads the Unit position and touches observedBullet.
    internal static class InfantryObservedAimPoints
    {
        internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {return InfantryAimPoints.Rewrite(instructions,nameof(InfantryAimPoints.ObservedPosition));}
        internal static bool Prefix(AimSolver __instance)
        {
            var owner=F.Get<Unit>(__instance,"attachedUnit");
            if(owner==null||owner.GetComponent<Squad>()==null)return true;
            var target=F.Get<Unit>(__instance,"currentTarget");
            return target!=null&&!target.disabled&&F.Get<object>(__instance,"observedBullet")!=null;
        }
    }

    // Applies the per-soldier aim patches. Every step is validated against the
    // installed game before patching, so a changed AimSolver leaves the native
    // behaviour untouched instead of throwing during startup.
    internal static class InfantryAimPointInstall
    {
        private static readonly MethodInfo UnitPosition=AccessTools.Method(typeof(GlobalPositionExtensions),"GlobalPosition",new[]{typeof(Unit)});
        private static int Reads(List<CodeInstruction> body){int n=0;if(UnitPosition==null)return 0;foreach(var c in body)if(c.Calls(UnitPosition))n++;return n;}
        private static bool Touches(List<CodeInstruction> body,string field){foreach(var c in body){var f=c.operand as FieldInfo;if(f!=null&&f.Name==field)return true;}return false;}
        private static bool DryRun(Func<IEnumerable<CodeInstruction>,IEnumerable<CodeInstruction>> transpiler,List<CodeInstruction> body,out string why)
        {
            try{transpiler(body.Select(c=>new CodeInstruction(c)).ToList()).ToList();why=null;return true;}
            catch(Exception e){why=e.Message;return false;}
        }
        internal static void Install(Harmony harmony)
        {
            try
            {
                var native=AccessTools.Method(typeof(AimSolver),"GetAimVector");
                if(native==null||UnitPosition==null){Plugin.Log.LogWarning("Per-soldier aim points unavailable: AimSolver.GetAimVector or GlobalPosition(Unit) not found. Native aim kept.");return;}
                var body=PatchProcessor.GetOriginalInstructions(native);
                if(!DryRun(InfantryAimPoints.Transpiler,body,out var why))
                {Plugin.Log.LogWarning("Per-soldier aim points unavailable: "+why+" Native aim kept.");return;}
                harmony.Patch(native,prefix:new HarmonyMethod(typeof(InfantryAimPoints),"Prefix"){priority=Priority.First},
                    transpiler:new HarmonyMethod(typeof(InfantryAimPoints),"Transpiler"));
                Plugin.Log.LogInfo("Per-soldier aim points installed on AimSolver.GetAimVector.");
                InstallObserved(harmony,native);
            }
            catch(Exception ex){Plugin.Log.LogWarning("Per-soldier aim points failed to install; native aim kept: "+ex.Message);}
        }
        private static void InstallObserved(Harmony harmony,MethodBase vector)
        {
            try
            {
                MethodInfo found=null;int candidates=0;List<CodeInstruction> foundBody=null;
                foreach(var m in AccessTools.GetDeclaredMethods(typeof(AimSolver)))
                {
                    if(m==vector||m.IsAbstract||m.IsGenericMethod)continue;
                    List<CodeInstruction> b;try{b=PatchProcessor.GetOriginalInstructions(m);}catch{continue;}
                    if(Reads(b)==1&&Touches(b,"observedBullet")){found=m;foundBody=b;candidates++;}
                }
                if(candidates!=1){Plugin.Log.LogWarning("Observed-shot aim correction left native: "+candidates+" candidate AimSolver methods (expected 1).");return;}
                if(!DryRun(InfantryObservedAimPoints.Transpiler,foundBody,out var why))
                {Plugin.Log.LogWarning("Observed-shot aim correction left native: "+why);return;}
                harmony.Patch(found,prefix:new HarmonyMethod(typeof(InfantryObservedAimPoints),"Prefix"),
                    transpiler:new HarmonyMethod(typeof(InfantryObservedAimPoints),"Transpiler"));
                Plugin.Log.LogInfo("Per-soldier observed-shot correction installed on AimSolver."+found.Name+".");
            }
            catch(Exception ex){Plugin.Log.LogWarning("Observed-shot aim correction failed to install; native kept: "+ex.Message);}
        }
    }
}
