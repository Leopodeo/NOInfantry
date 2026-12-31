using HarmonyLib;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsCannon
    {
        static void Inform(Member m,string text)
        {
            if(VcsLink.Local==m.Owner)Vcs.Notify(text);
        }
        // Direct fire uses the same mounted gun, stock cartridge and spawn path as AI.
        // Capture the bore on the trigger edge so a slow frame can't swing a queued shot.
        static bool HasPendingOrder(Squad s)
        {
            bool history=false;
            foreach(var order in IndirectFire.missions)
            {
                if(!order.Crews.Contains(s.Vehicle.persistentID.Id))continue;
                if(order.Remaining>0)return true;
                history=true;
            }
            // A completed point shot stays on the native map until impact.
            // That marker is not a request for the next loaded shell.
            return !history&&MortarOrders.HasMission(s);
        }
        static void RequestShot(Member m,VcsMotor.Drive d,Cycle b)
        {
            var s=m.Owner;
            if(d.Station==null||!d.Muzzle||d.Gun.GetAmmoLoaded()==0||
                d.Gun.GetReloadProgress()>0||d.Input.Sprint||d.Input.Prone)return;
            if(d.Input.Pitch>5.1f||d.Input.Pitch< -70.1f)
            {Inform(m,"Outside gun travel");return;}
            if(HasPendingOrder(s))
            {Inform(m,"X   Cancel the assigned mission first");return;}
            var axis=Quaternion.Euler(d.Input.Pitch,d.Input.Yaw,0)*Vector3.forward;
            var pivot=m.Part.transform.TransformPoint(new Vector3(0,.9f,.75f));
            if(!ShotPath.Segment(pivot,pivot+axis*4f,s.Vehicle,null))
            {Inform(m,"Barrel obstructed");return;}
            if(Physics.Raycast(pivot+axis*1.9f,axis,out var hit,180f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)&&
                (hit.distance<12f||!CombatSafety.FriendlyImpactClear(s,hit.point.ToGlobalPosition())))
            {Inform(m,"Impact area unsafe");return;}
            b.Axis=axis;b.Direct=true;b.Deadline=Time.time+.22f;
            var gun=d.Gun;
            F.Set(m.Turret,"target",null);m.Turret.SetVector(axis);
            d.Muzzle.SetPositionAndRotation(pivot+axis*1.9f,Quaternion.LookRotation(axis));
            F.Set(gun,"muzzleVelocity",gun.info.muzzleVelocity);
            d.Station.AssessAmmo();gun.SetTarget(null);gun.Safety=false;
            gun.Fire(s.Vehicle,null,Vector3.zero,d.Station,(d.Muzzle.position+axis*1000f).ToGlobalPosition());
        }

        // The plot supplies coordinates only for the current operator's single
        // point shot. Tracked, observer and autonomous missions keep their rules.
        [HarmonyPatch(typeof(CannonRules),nameof(CannonRules.Observed))]
        static class PlotLocation
        {
            static void Postfix(Squad __0,Unit __1,GlobalPosition __2,ref bool __result)
            {
                if(__result||__1||!__0||!__0.Server)return;
                var m=CannonRules.Crew(__0);
                var b=For(m);
                if(b?.Plot==true&&VcsMotor.Driver(m)?.Slot==2&&
                   ParaFlight.Horizontal(b.PlotPoint-__2).sqrMagnitude<.25f)__result=true;
            }
        }
        static bool Manual(Member m,Cycle b)
        {
            var d=VcsMotor.Driver(m);
            return b!=null&&b.Direct&&Time.time<=b.Deadline&&d!=null&&d.Slot==2&&
                CanEmit(m,d,b)&&!HasPendingOrder(m.Owner);
        }
        internal static bool Direct(Member m)=>Is(m)&&Manual(m,For(m));
        internal static bool PointReady(Member m)
        {
            var d=VcsMotor.Driver(m);var b=For(m);
            return d!=null&&d.Slot==2&&CanEmit(m,d,b)&&!b.Direct&&!b.QueuedPoint;
        }
        internal static void Point(Member m,bool active)
        {
            var b=For(m);
            if(b==null)return;
            b.QueuedPoint=active;
            if(!active){b.Plot=b.Direct=false;CombatSafety.ReleaseTrigger(m.Weapon);}
        }
        internal static bool Missile(Member m)
        {
            var d=VcsMotor.Driver(m);var b=For(m);
            return d!=null&&d.Slot==1&&CanEmit(m,d,b)&&!b.Direct&&!b.QueuedPoint;
        }

        // Preserve the crew's existing automation on release. While the player
        // is on the gun, let stock AI process only the explicitly requested point.
        [HarmonyPatch(typeof(MortarFireControl),"Tick")]
        static class Operator
        {
            static bool Prefix(Squad __0)
            {
                if(!__0||__0.Spec==null||!SupportTeams.Cannon(__0.Spec))return true;
                var m=CannonRules.Crew(__0);var d=VcsMotor.Driver(m);
                if(d==null||FieldOperators.Detached(m))return true;
                var b=For(m);
                if(b==null||!b.QueuedPoint)return false;
                if(!MortarOrders.HasMission(__0)&&!IndirectFire.Owns(__0)){b.Plot=b.QueuedPoint=false;return false;}
                return d.Slot==2&&CanEmit(m,d,b)&&!b.Direct;
            }
        }
        [HarmonyPatch(typeof(CannonRules),"AllowedNow")]
        static class Permissions
        {
            static bool Prefix(Squad __0,Member __1,ref bool __result)
            {
                if(__1==null||__1.Owner!=__0||!Direct(__1))return true;
                __result=true;return false;
            }
        }
        [HarmonyPatch(typeof(Gun),"Fire")]
        static class Authorize
        {
            static bool Prefix(Gun __instance)
            {
                if(!CannonRules.IsGun(__instance))return true;
                var m=InfantryTurretIndex.Shooter(__instance);var d=VcsMotor.Driver(m);
                if(d==null||!Is(m)||FieldOperators.Detached(m))return true;
                var b=For(m);
                return d.Slot==2&&CanEmit(m,d,b)&&(Manual(m,b)||b.QueuedPoint);
            }
        }
        [HarmonyPatch(typeof(Gun),"FixedUpdate")]
        static class Emission
        {
            [HarmonyPriority(Priority.First)]
            static void Prefix(Gun __instance,out int __state)
            {
                __state=-1;
                if(!CannonRules.IsGun(__instance)||F.Get<int>(__instance,"ticksSinceTriggerPull")>=2)return;
                var m=InfantryTurretIndex.Shooter(__instance);var d=VcsMotor.Driver(m);
                if(d==null||!m.Owner.Server||FieldOperators.Detached(m))return;
                var b=For(m);
                if(!CanEmit(m,d,b)||d.Slot!=2||!b.QueuedPoint&&!Manual(m,b))
                {CombatSafety.ReleaseTrigger(__instance);return;}
                if(b.Direct)
                {
                    var p=m.Part.transform.TransformPoint(new Vector3(0,.9f,.75f));
                    if(!ShotPath.Segment(p,p+b.Axis*4f,m.Owner.Vehicle,null))
                    {b.Direct=false;CombatSafety.ReleaseTrigger(__instance);return;}
                    d.Muzzle.SetPositionAndRotation(p+b.Axis*1.9f,Quaternion.LookRotation(b.Axis));
                }
                __state=__instance.GetAmmoLoaded();
            }
            static void Postfix(Gun __instance,int __state)
            {
                if(__state<=0||__instance.GetAmmoLoaded()>=__state)return;
                var m=InfantryTurretIndex.Shooter(__instance);var d=VcsMotor.Driver(m);
                if(d==null||!m.Owner.Server)return;
                d.Shots++;
                if(For(m)?.QueuedPoint==true&&IndirectFire.assigned.TryGetValue(m.Owner,out var served)&&served.Remaining==0)
                {
                    IndirectFire.assigned.Remove(m.Owner);
                    MortarOrders.ClearActive(m.Owner);
                    MortarFireControl.OnDesignated(m.Owner);
                }
                CombatSafety.ReleaseTrigger(__instance);
                Spent(m,false);
            }
        }
        // Only a player-fired, unguided bore shot takes this path. Tagged
        // observer missions keep NOInfantry's stock seeker configuration.
        [HarmonyPatch(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)})]
        static class Bore
        {
            static readonly AnimationCurve noLift=AnimationCurve.Constant(-180,180,0);
            static readonly ConditionalWeakTable<Missile,object> free=new();
            static readonly object tag=new();
            static void Postfix(Missile __result,Unit __5)
            {
                if(!__result||!__5||__result.definition!=InfantryProjectiles.CannonShell||
                    !__5.TryGetComponent<Squad>(out var team)||!team.Server||!Direct(CannonRules.Crew(team)))return;
                free.GetValue(__result,_=>tag);
                Unguide(__result);
            }
            static void Unguide(Missile round)
            {
                // The donor shell assumes a live unit target when datalink is
                // enabled. A bore shot has none, including before seeker startup.
                var seeker=round.GetComponent<InertialSeekerShell>();
                if(seeker)
                {
                    F.Set(seeker,"useDatalink",false);
                    F.Set(seeker,"useLaser",false);
                    F.Set(seeker,"targetTransform",null);
                }
                F.Set(round,"finArea",0f);F.Set(round,"currentFinArea",0f);
                F.Set(round,"torque",0f);F.Set(round,"liftCurve",noLift);
            }
            [HarmonyPatch(typeof(InertialSeekerShell),"Initialize")]
            internal static class Init
            {
                [HarmonyPriority(Priority.Last)]
                static void Postfix(InertialSeekerShell __instance)
                {
                    var round=__instance.GetComponent<Missile>();
                    if(!round||round.definition!=InfantryProjectiles.CannonShell)return;
                    bool local=free.TryGetValue(round,out _);
                    if(!local)
                    {
                        // Never let a pooled free shot carry a disabled datalink
                        // into a subsequent, explicitly tracked mission.
                        var target=F.Get<Unit>(__instance,"targetUnit");
                        if(target)
                        {
                            F.Set(__instance,"useDatalink",true);
                            F.Set(__instance,"useLaser",true);
                        }
                        else F.Set(__instance,"useDatalink",false);
                        return;
                    }
                    Unguide(round);free.Remove(round);
                }
            }
        }
    }
}
