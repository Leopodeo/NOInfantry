using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Server-side stop-and-fire control for existing native Gun mortars.
    // The previous AimSolver patch computed an arc, but nothing guaranteed a
    // target or held the gun trigger through a render update. This class does
    // both without creating independent projectiles or extra infantry units.
    internal static class MortarFireControl
    {
        private sealed class State
        {
            internal Unit Target;
            internal float NextTargetSearch,NextAimSetup,NextDiagnostic,NextIdleCheck,NextAttemptEvent,NextMissileTry;
            internal int LastTotal=-1;
        }
        private static readonly Dictionary<Squad,State> states=new Dictionary<Squad,State>();
        // A missing target must not trigger FindObjectsOfType once per mortar
        // per physics frame. Share one bounded native-unit snapshot instead.
        private static float nextPrune;
        internal static void OnDesignated(Squad squad)
        {
            State state;
            if(states.TryGetValue(squad,out state))
            {
                state.Target=null;
                state.NextTargetSearch=state.NextAimSetup=state.NextIdleCheck=0;
            }
        }
        internal static void Reset()
        {states.Clear();targetMotion.Clear();nextPrune=0;}
        internal static string Status(Squad squad)
        {
            var member=squad.Members.FirstOrDefault(m=>m.Role==Role.Mortar&&m.Part.hitPoints>0&&!m.Model.Dead);
            var gun=member?.Weapon as Gun;if(gun==null)return "No living mortar operator";
            State state;states.TryGetValue(squad,out state);
            if(Crockett.Is(squad))return SquadSupply.GunAmmo(gun)==0?"Davy Crockett | Spent":!Crockett.Allowed?Crockett.Locked:"Davy Crockett | 1 round | Manual";
            return (squad.MortarAutomatic?"Auto":"Manual")+" | "+SquadSupply.GunAmmo(gun)+" shells"+
                (CannonRules.IsLauncher(member)?" | "+ShortAT.Remaining(member.Secondary)+" AT missiles | Direct AT / spotted artillery":"")+
                (MortarOrders.PointRounds(squad)>0?" | point salvo: "+MortarOrders.PointRounds(squad)+" left":state?.Target!=null?" | "+state.Target.unitName:"")+" | "+MortarTrajectory.Problem(gun);
        }
        private static bool Hostile(Squad source,Unit unit)
        {
            return unit!=null&&!unit.disabled&&unit!=source.Vehicle&&
                   !(unit is Aircraft)&&!(unit is Missile)&&
                   NativeContacts.KnownEnemy(source.Vehicle.HQ.Value,unit);
        }
        private static bool InRange(Member member,Unit target)
        {
            if(member==null||target==null||member.Weapon==null||!BuildingDamage.CanDamage(member.Weapon,target))return false;
            var info=member.Weapon.info;
            var gun=member.Weapon as Gun;
            if(gun==null)return false;
            var muzzles=F.Get<Transform[]>(gun,"muzzles");
            if(muzzles==null||muzzles.Length==0||muzzles[0]==null)return false;
            Vector3 delta=target.transform.position-muzzles[0].position;
            float flat=new Vector2(delta.x,delta.z).magnitude;
            if(flat<35f||flat>info.targetRequirements.maxRange)return false;
            if(CannonRules.IsGun(gun))
            {
                if(gun.GetAmmoTotal()<=0)return CannonRules.ReadyMissile(member,target);
                if(CannonRules.Problem(member.Owner,target,default)!=null)return false;
            }
            Vector3 direction;
            // At gun velocity the high branch can exceed89 degrees even for
            // a clear nearby AT target. Do not reject its valid low branch.
            return SupportTeams.Cannon(info)?MortarBallistics.SolveBranch(delta,info.muzzleVelocity,9.81f*info.gravMult,false,out direction):
                MortarBallistics.Solve(delta,info.muzzleVelocity,9.81f*info.gravMult,out direction);
        }
        private static Unit Acquire(Squad squad,Member member)
        {
            var designated=MortarOrders.Target(squad);
            if(Hostile(squad,designated)&&InRange(member,designated))return designated;
            if(Crockett.Is(squad)||!squad.MortarAutomatic)return null;
            if(!Plugin.MortarAutoAcquire.Value)return null;
            Unit best=null;float score=float.MaxValue;
            foreach(var unit in NativeContacts.For(squad.Vehicle.HQ.Value))
            {
                if(!Hostile(squad,unit)||!InRange(member,unit)||!MortarSalvos.Allowed(squad,unit))continue;
                int coverage=MortarSalvos.Count(squad.Vehicle.HQ.Value as FactionHQ,unit)+states.Count(p=>p.Key!=squad&&p.Key!=null&&p.Key.Vehicle.HQ.Value==squad.Vehicle.HQ.Value&&p.Value.Target==unit);
                float value=coverage*1000000f+Vector3.Distance(unit.transform.position,squad.transform.position);
                if(value<score){best=unit;score=value;}
            }
            return best;
        }
        private static void Diagnose(Squad squad,State state,string message)
        {
            if(Time.time<state.NextDiagnostic)return;
            state.NextDiagnostic=Time.time+5f;
            // Visible in an ordinary F6 export even with MortarDebugLogs OFF.
            // Record only manually assigned missions to avoid idle spam.
            if(MortarOrders.HasMission(squad))InfantryDiagnostics.Event("mortar_wait",squad,message);
            if(Plugin.MortarDebug.Value)Plugin.Log.LogInfo("Mortar ["+squad.Vehicle.persistentID.Id+"] "+message);
        }
        // Native kinematic ground units often have a zero Rigidbody velocity;
        // infer velocity from periodic transform samples and reject origin rebases.
        private sealed class VelocitySample
        {
            internal GlobalPosition Position;
            internal Vector3 Velocity;
            internal float SampledAt,FirstSeen;internal bool Measured;
        }
        private static readonly Dictionary<Unit,VelocitySample> targetMotion=new Dictionary<Unit,VelocitySample>();
        internal static Vector3 EstimatedTargetVelocity(Unit target)
        {
            if(target==null||target.disabled)return Vector3.zero;
            var rigidbody=target.GetComponent<Rigidbody>();
            if(rigidbody==null)rigidbody=target.GetComponentInChildren<Rigidbody>();
            Vector3 nativeVelocity=rigidbody!=null?rigidbody.velocity:Vector3.zero;
            VelocitySample sample;
            if(!targetMotion.TryGetValue(target,out sample))
            {
                targetMotion[target]=new VelocitySample{Position=target.transform.position.ToGlobalPosition(),SampledAt=Time.time,FirstSeen=Time.time};
                return nativeVelocity;
            }
            float dt=Time.time-sample.SampledAt;
            if(dt>=.04f)
            {
                Vector3 movement=target.transform.position-sample.Position.ToLocalPosition();
                if(dt<4f&&movement.magnitude/dt<=65f)
                    {sample.Velocity=sample.Measured?Vector3.Lerp(sample.Velocity,movement/dt,.7f):movement/dt;sample.Measured=true;}
                else {sample.Velocity=Vector3.zero;sample.Measured=false;sample.FirstSeen=Time.time;} // Large origin shift / teleport.
                sample.Position=target.transform.position.ToGlobalPosition();sample.SampledAt=Time.time;
            }
            if(nativeVelocity.sqrMagnitude>.25f)return nativeVelocity;
            return sample.Velocity;
        }
        internal static bool MotionReady(Unit target)
        {
            if(target==null)return false;EstimatedTargetVelocity(target);VelocitySample sample;
            return targetMotion.TryGetValue(target,out sample)&&sample.Measured&&Time.time-sample.FirstSeen>=.12f;
        }
        private static float nextError;
        internal static void Tick(Squad squad)
        {
            try{TickCore(squad);}
            catch(Exception error)
            {
                if(Time.time>=nextError)
                {
                    nextError=Time.time+5f;
                    Plugin.Log.LogError("Infantry mortar control exception: "+error);
                }
            }
        }
        private static void TickCore(Squad squad)
        {
            if(squad==null||!squad.Server||!squad.Initialized||squad.Vehicle.disabled||squad.Mode!=SquadMode.Ground)return;
            if(Crockett.Is(squad)&&!Crockett.Allowed)return;
            if(CombatIdleBudget.Sleeping(squad))return;
            bool queued=IndirectFire.Prepare(squad);
            // Cache "no mortar" specs and don't perform role/ammo/aim work
            // on every physics step when the squad has no target.
            State state;if(!states.TryGetValue(squad,out state))states[squad]=state=new State();
            GlobalPosition point;bool pointMission=MortarOrders.TryPoint(squad,out point);
            if(!queued&&!pointMission&&state.Target==null&&Time.time<state.NextIdleCheck)return;
            Member member=squad.Members.FirstOrDefault(m=>m.Role==Role.Mortar&&!m.Model.Dead&&m.Part.hitPoints>0);
            if(member==null){state.NextIdleCheck=Time.time+8f;return;}
            if(Time.time>=nextPrune)
            {
                nextPrune=Time.time+15f;
                foreach(var old in states.Keys.Where(s=>s==null||s.Vehicle==null||s.Vehicle.disabled).ToArray())states.Remove(old);
                foreach(var old in targetMotion.Keys.Where(u=>u==null||u.disabled).ToArray())targetMotion.Remove(old);
            }
            // Kinematic infantry controllers report zero Rigidbody velocity even
            // when walking. GroundMovement.WalkingSpeed is the actual last step.
            if(!squad.DugIn||squad.WalkingSpeed>.02f||squad.HasDestination)
            {state.Target=null;Diagnose(squad,state,"waiting for stationary dug-in state");return;}
            var gun=member.Weapon as Gun;
            if(gun==null){Diagnose(squad,state,"no Gun component bound to mortar member");return;}
            // A native Gun sleeps after idle time. Fire wakes it; repeatedly
            // toggling dig-in here obscured the actual obstruction diagnostics.
            if(F.Get<bool>(member.Turret,"stowed"))member.Turret.SetStowed(false);
            int total=gun.GetAmmoTotal();
            if(state.LastTotal>=0&&total<state.LastTotal)
            {
                if(CannonRules.IsGun(gun))member.BreechReadyAt=Time.time+9f/Plugin.MortarRateMultiplier.Value;
                InfantryDiagnostics.Event("mortar_round_fired",squad,"ammo "+state.LastTotal+" -> "+total);
            }
            state.LastTotal=total;
            bool cannon=CannonRules.IsGun(gun);
            if(cannon&&(Time.time<member.BreechReadyAt||squad.HoldFire||squad.Vehicle.IsSlung()))
            {CombatSafety.ReleaseTrigger(gun);return;}
            if(total<=0&&(!cannon||pointMission||queued||ShortAT.Remaining(member.Secondary)==0))
            {Diagnose(squad,state,"out of shells");return;}
            // Missing target is a NORMAL idle state, not an invalid-target
            // event requiring an expensive whole-scene scan each fixed tick.
            // A live target going invalid may request immediate reacquisition.
            if(pointMission)state.Target=null;
            else if(Time.time>=state.NextTargetSearch||state.Target!=null&&
               (!Hostile(squad,state.Target)||!InRange(member,state.Target)||!MortarOrders.MayFire(squad,state.Target)))
            {
                state.NextTargetSearch=Time.time+1.5f;
                state.Target=Acquire(squad,member);
                state.NextAimSetup=0;
            }
            if(!pointMission&&state.Target==null)
            {
                state.NextIdleCheck=Time.time+Mathf.Max(1f,Plugin.MortarIdlePoll.Value);
                Diagnose(squad,state,"no eligible opposing-HQ ground target in ballistic range");
                return;
            }
            state.NextIdleCheck=0;
            var muzzleList=F.Get<Transform[]>(gun,"muzzles");
            if(muzzleList==null||muzzleList.Length==0||muzzleList[0]==null)return;
            var muzzle=muzzleList[0];Vector3 aim;
            Vector3 targetVelocity=EstimatedTargetVelocity(state.Target);
            if(cannon&&!pointMission&&!queued&&Time.time>=state.NextMissileTry)
            {
                // Both rounds share a barrel. Wait for the first motion sample
                // before committing the gun to a shell instead of a missile.
                if(!MotionReady(state.Target))return;
                state.NextMissileTry=Time.time+.32f;
                if(CannonRules.TryMissile(squad,member,state.Target,total))
                {state.NextTargetSearch=0;return;}
            }
            if(total<=0)return;
            float shotSpeed;
            if(!(pointMission?MortarTrajectory.Try(gun,point,Vector3.zero,null,out shotSpeed,out aim):MortarTrajectory.Try(gun,state.Target,out shotSpeed,out aim)))
            {Diagnose(squad,state,"target ballistic arc unavailable: "+MortarTrajectory.Problem(gun));state.NextTargetSearch=0;return;}
            SupportTeams.PlaceCannonMuzzle(gun,aim);
            F.Set(gun,"muzzleVelocity",shotSpeed);
            if(!IndirectFire.Authorize(squad))return;
            if(!pointMission&&!MortarSalvos.Allowed(squad,state.Target))return;
            if(pointMission&&!CombatSafety.MortarPointClear(squad,member,point)){Diagnose(squad,state,"point mission held for transport/friendly safety");return;}
            WeaponStation[] stations=F.Get<WeaponStation[]>(member.Turret,"weaponStations");
            if(stations==null||stations.Length==0||stations[0]==null)
            {Diagnose(squad,state,"native weapon station missing");return;}
            var station=stations[0];
            if(Time.time>=state.NextAimSetup)
            {
                state.NextAimSetup=Time.time+1f;
                F.Set(member.Turret,"target",state.Target);
                var solver=F.Get<AimSolver>(member.Turret,"aimSolver");
                if(solver!=null&&!pointMission)solver.SetTarget(squad.Vehicle,state.Target,muzzle,gun.info);
                station.AssessAmmo();
            }
            // Native turret targeting may clear an acquired target between
            // fixed ticks. Reassert this *after* the autonomous selector runs.
            if(member.Turret.GetTarget()!=state.Target)F.Set(member.Turret,"target",state.Target);
            member.Turret.SetVector(aim);
            muzzle.rotation=Quaternion.LookRotation(aim);
            gun.SetTarget(state.Target);
            gun.Safety=false;
            // Native Gun.Fire queues a held-trigger input, which must be
            // refreshed over several frames for Gun.Update to consume it.
            // Reload, ballistics and damage remain handled by Nuclear Option.
            gun.Fire(squad.Vehicle,state.Target,Vector3.zero,station,pointMission?point:state.Target.transform.position.ToGlobalPosition());
            if(MortarOrders.HasMission(squad)&&Time.time>=state.NextAttemptEvent)
            {
                state.NextAttemptEvent=Time.time+5f;
                InfantryDiagnostics.Event("mortar_trigger_attempt",squad,"target="+(pointMission?"map point":state.Target.unitName)+" ammo="+total+"; actual shot requires ammo decrease");
            }
            Diagnose(squad,state,"engaging "+(pointMission?"map point":state.Target.unitName)+"; ammo="+gun.GetAmmoTotal()+
                " loaded="+gun.GetAmmoLoaded()+" targetSpeed="+targetVelocity.magnitude.ToString("F1")+"m/s");
        }
    }
}
