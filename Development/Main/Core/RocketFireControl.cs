using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Primary and secondary unguided RPGs use the SAME
    // native WeaponStation fire path as the in-game assault validation fixture.
    // Neither subsystem creates damage, ammo, projectiles, or guided weapons.
    internal static class RocketFireControl
    {
        private sealed class State
        {
            internal Unit Target;
            internal float NextAcquire,NextFire,NextDebug;
            internal int LastAmmo=-1;
        }
        private static readonly Dictionary<Weapon,State> states=new Dictionary<Weapon,State>();
        internal static void Reset(){states.Clear();}
        internal static void Clear(Squad squad)
        {
            if(squad==null||squad.Members==null)return;
            foreach(var member in squad.Members)
            {
                if(member==null)continue;
                if(member.Weapon!=null&&member.Role==Role.AntiTank)states.Remove(member.Weapon);
                if(member.Secondary!=null)states.Remove(member.Secondary);
            }
        }
        private static bool Enemy(Squad squad,Member member,Unit target)
        {
            return target!=null&&!target.disabled&&target!=squad.Vehicle&&
                LauncherLoadout.Appropriate(member,target)&&target.HQ.Value!=null&&
                NativeContacts.KnownEnemy(squad.Vehicle.HQ.Value,target);
        }
        private static Unit Acquire(Squad squad,Member member,Weapon weapon,bool secondary)
        {
            Turret turret=secondary?member.SecondaryTurret:member.Turret;
            var directed=squad.Engagement?.Target;
            if(Enemy(squad,member,directed)&&LauncherLoadout.InRange(member,directed)&&LauncherLoadout.Clear(squad,member,directed))
                return directed;
            var native=turret==null?null:turret.GetTarget();
            float maximum=weapon.info.targetRequirements.maxRange;
            if(Enemy(squad,member,native)&&LauncherLoadout.InRange(member,native)&&LauncherLoadout.Clear(squad,member,native))
                return native;
            var contacts=NativeContacts.For(squad.Vehicle.HQ.Value);
            Unit best=null;float bestSquare=maximum*maximum;
            foreach(var unit in contacts)
            {
                if(!Enemy(squad,member,unit))continue;
                Vector3 delta=unit.transform.position-member.Part.transform.position;
                float square=delta.sqrMagnitude;
                if(square>bestSquare||!LauncherLoadout.InRange(member,unit))continue;
                // Do not shoot through hills and buildings. This check ignores
                // infantry triggers, and native weapon safety remains authoritative.
                RaycastHit obstacle;
                if(Physics.Linecast(member.Part.transform.position+Vector3.up*1.3f,
                    unit.transform.position+Vector3.up*.8f,out obstacle,
                    PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,
                    QueryTriggerInteraction.Ignore))
                {
                    var hitUnit=obstacle.collider==null?null:obstacle.collider.GetComponentInParent<Unit>();
                    if(hitUnit!=unit)continue; // A clear hit on the intended enemy is allowed.
                }
                best=unit;bestSquare=square;
            }
            return best;
        }
        internal static Vector3 TargetPoint(Unit target)
        {
            // Native ground roots may already be inside the hull. The old
            // unconditional +0.8m aimed over low vehicle bodies.
            var body=target.rb;
            return body!=null?body.worldCenterOfMass:target.transform.position+Vector3.up*.4f;
        }
        internal static bool DirectArc(Vector3 delta,float speed,out Vector3 direction)
        {return DirectLead(delta,Vector3.zero,speed,out direction);}
        private static float AxialDistance(float time,float speed)
        {
            // Match RPGPresentation's 80N / 4.5kg native motor, 25ms
            // ignition delay and 250ms burn, rather than a no-motor parabola.
            float burning=Mathf.Clamp(time-.025f,0,.25f),coasting=Mathf.Max(0,time-.275f);
            return speed*time+(80f/4.5f)*(.5f*burning*burning+.25f*coasting);
        }
        private static float InterceptError(Vector3 delta,Vector3 velocity,float speed,float time)
        {
            var needed=delta+velocity*time+Vector3.up*(.5f*9.81f*time*time);
            float distance=AxialDistance(time,speed);return needed.sqrMagnitude-distance*distance;
        }
        internal static bool DirectLead(Vector3 delta,Vector3 velocity,float speed,out Vector3 direction)
            =>DirectSolution(delta,velocity,speed,out direction,out _);
        internal static bool DirectSolution(Vector3 delta,Vector3 velocity,float speed,out Vector3 direction,out float flight)
        {
            flight=0;
            direction=delta.sqrMagnitude>.001f?delta.normalized:Vector3.forward;
            if(speed<1||delta.sqrMagnitude<1)return false;velocity.y=0;
            float low=0,high=Mathf.Max(.02f,delta.magnitude/speed);
            for(int i=0;i<16&&InterceptError(delta,velocity,speed,high)>0;i++)high*=1.2f;
            if(high>8f||InterceptError(delta,velocity,speed,high)>0)return false;
            for(int i=0;i<22;i++){float middle=(low+high)*.5f;if(InterceptError(delta,velocity,speed,middle)>0)low=middle;else high=middle;}
            flight=high;
            direction=(delta+velocity*high+Vector3.up*(.5f*9.81f*high*high)).normalized;return true;
        }

        // Match the exact aim solution including the rocket's short native
        // burn. A constant muzzle speed adds over a metre of false drop at
        // 600 m, and stopping at the current hull misses a moving intercept.
        internal static bool ClearFlight(Vector3 start,Vector3 direction,float speed,float flight,Unit owner,Unit target)
        {
            if(!(flight>0&&flight<=8f))return false;
            int samples=Mathf.Clamp(Mathf.CeilToInt(AxialDistance(flight,speed)/25f),12,240);
            var prior=start;
            for(int i=1;i<=samples;i++)
            {
                float t=flight*i/samples;
                var point=start+direction*AxialDistance(t,speed)+Vector3.down*(4.905f*t*t);
                if(!ShotPath.Segment(prior,point,owner,target))return false;
                prior=point;
            }
            return true;
        }
        internal static void Tick(Squad squad)
        {
            if(squad==null||!squad.Initialized||!squad.Server||squad.Vehicle.disabled||squad.HoldFire||
               squad.Mode!=SquadMode.Ground||CombatIdleBudget.Sleeping(squad))return;
            foreach(var member in squad.Members)
            {
                if(member==null||member.Part==null||member.Part.hitPoints<=0||member.Model.Dead)continue;
                if(member.Secondary is Gun || LightGuidedLauncher.Is(member.Secondary) ||
                    member.Role==Role.GuidedAntiTank&&member.Secondary is MissileLauncher&&(squad.HasDestination||squad.Engagement!=null))
                    Attempt(squad,member,member.Secondary,member.SecondaryTurret,true);
            }
        }
        private static void Attempt(Squad squad,Member member,Weapon weapon,Turret turret,bool secondary)
        {
            if(weapon==null||turret==null)return;
            State state;
            if(!states.TryGetValue(weapon,out state))states[weapon]=state=new State();
            if(Time.time<state.NextFire)return;
            int ammo=ShortAT.Remaining(weapon);
            if(ammo<=0)return;
            if(state.Target==null||!Enemy(squad,member,state.Target)||!LauncherLoadout.InRange(member,state.Target)||Time.time>=state.NextAcquire)
            {
                state.Target=Acquire(squad,member,weapon,secondary);
                state.NextAcquire=Time.time+1.5f;
            }
            if(state.Target==null)
            {
                state.NextFire=Time.time+.6f;
                Debug(squad,member,state,secondary?"SRAT no eligible line-of-sight target":"AT no eligible hostile target");
                return;
            }
            Transform launch=null;
            var gun=weapon as Gun;
            if(gun!=null)
            {
                var muzzles=F.Get<Transform[]>(gun,"muzzles");
                if(muzzles!=null&&muzzles.Length>0)launch=muzzles[0];
            }
            else
            {
                var launcher=weapon as MissileLauncher;
                if(launcher!=null)
                {
                    var transforms=F.Get<Transform[]>(launcher,"launchTransforms");
                    if(transforms!=null&&transforms.Length>0)launch=transforms[0];
                }
            }
            if(launch==null)return;
            var stations=F.Get<WeaponStation[]>(turret,"weaponStations");
            if(stations==null||stations.Length==0||stations[0]==null)return;
            var station=stations[0];
            if(turret.GetTarget()!=state.Target||F.Get<WeaponStation>(turret,"currentWeaponStation")!=station)
            {
                turret.SetTarget(state.Target.persistentID,station.Number);
                F.Set(turret,"timeOnTarget",0f);
            }
            var solver=F.Get<AimSolver>(turret,"aimSolver");
            if(solver!=null&&(gun!=null||F.Get<Transform>(solver,"firingTransform")!=launch))
                solver.SetTarget(squad.Vehicle,state.Target,launch,weapon.info);
            turret.SetStowed(false);turret.enabled=true;
            if(gun==null)
            {
                // Native Turret.FixedUpdate owns aiming, lock time and the
                // missile's shot. Waking it does not authorize a launch.
                state.NextFire=Time.time+.3f;
                return;
            }
            Vector3 toTarget=TargetPoint(state.Target)-launch.position;
            Vector3 aim=toTarget.normalized;
            if(gun!=null&&!(member.Role==Role.Grenadier
                ?ParatrooperKits.GrenadeAim(gun,state.Target,launch.position,out aim)
                :DirectLead(toTarget,MortarFireControl.EstimatedTargetVelocity(state.Target),gun.info.muzzleVelocity,out aim)))return;
            turret.SetVector(aim);
            // Native gun components deliberately sleep after one idle second.
            // A new native Fire call wakes them; enabled is not an ammo gate.
            if(Vector3.Angle(launch.forward,aim)>6f){state.NextFire=Time.time+.05f;return;}
            gun.SetTarget(state.Target);
            station.AssessAmmo();
            weapon.Safety=false;
            // The game can consume native queued fire on a later frame. Repeat
            // only at a bounded cadence until the round is really expended.
            station.Fire(squad.Vehicle,state.Target);
            int after=ShortAT.Remaining(weapon);
            if(state.LastAmmo>=0&&after<state.LastAmmo)
                InfantryDiagnostics.Event("rocket_shot",squad,
                    "unguided RPG"+" ammo "+state.LastAmmo+" -> "+after);
            state.LastAmmo=after;
            state.NextFire=Time.time+(after<ammo?Mathf.Max(.3f,weapon.info.fireInterval):.12f);
            Debug(squad,member,state,(secondary?"SRAT":"AT")+" target="+state.Target.unitName+
                " ammo="+after+" previous="+ammo+" station.Fire called");
        }
        private static void Debug(Squad squad,Member member,State state,string message)
        {
            if(Plugin.RocketFireDebug==null||!Plugin.RocketFireDebug.Value||Time.time<state.NextDebug)return;
            state.NextDebug=Time.time+4f;
            Plugin.Log.LogInfo("Infantry rocket ["+squad.Vehicle.persistentID.Id+"] "+member.Role+": "+message);
        }
    }
}
