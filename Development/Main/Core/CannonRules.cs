using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One barrel shared by the gun and a four-round, separately accounted
    // native AT missile station. The 155 mm emplacement is not a 120 mm team.
    internal static class CannonRules
    {
        internal const string NeedsObserver="120 mm indirect fire needs a friendly Field Spotter with sight of this target";
        internal const int MissileCount=4;
        [ThreadStatic] private static MissileLauncher firing;
        [ThreadStatic] private static Unit playerMissileTarget;

        internal static bool IsGun(Weapon gun)=>gun&&gun.info&&gun.info.shortName=="120AT";
        internal static bool IsLauncher(Member m)=>m!=null&&m.Role==Role.Mortar&&m.Secondary is MissileLauncher&&IsGun(m.Weapon);
        internal static bool Issuing(Weapon weapon)=>firing&&firing==weapon;

        internal static void Configure(Member member,Transform muzzle)
        {
            if(!(member.Secondary is MissileLauncher launcher))
                throw new InvalidOperationException("The 120 mm AT gun needs a native AT missile station.");
            var info=launcher.info;
            info.name=info.weaponName="120 mm gun AT missile";
            info.shortName="120-ATGM";
            info.description="Four anti-vehicle missiles. Uses the deployed cannon's barrel for direct fire.";
            var req=info.targetRequirements;
            req.lineOfSight=true;
            req.maxRange=Mathf.Min(req.maxRange,Plugin.CannonDirectRange.Value);
            info.targetRequirements=req;
            launcher.ammo=MissileCount;
            F.Set(launcher,"maxAmmo",MissileCount);
            F.Set(launcher,"launchTransforms",new[]{muzzle});
            F.Set(launcher,"launchTransform",muzzle);
        }

        internal static Member Crew(Squad s)
        {
            if(!s||s.Members==null)return null;
            foreach(var m in s.Members)
                if(m!=null&&m.Role==Role.Mortar&&m.Part&&m.Part.hitPoints>0&&m.Model!=null&&
                   !m.Model.Dead&&!FieldOperators.Detached(m))return m;
            return null;
        }

        internal static bool Direct(Member m,Unit target)=>DirectTarget(m,target,false);
        private static bool DirectTarget(Member m,Unit target,bool playerMissile)
        {
            if(!target||target.disabled||!target.definition||m==null||!m.Part||!m.Owner||
               !m.Owner.Vehicle||target.HQ.Value==null||target.HQ.Value==m.Owner.Vehicle.HQ.Value)return false;
            if(target is GroundVehicle vehicle)
            {
                if(Catalog.Is(vehicle.definition)||vehicle.IsSlung())return false;
            }
            else if(!playerMissile||!(target is Aircraft))return false;
            var at=RocketFireControl.TargetPoint(target);
            var from=m.Part.transform.TransformPoint(new Vector3(0,.9f,.75f));
            var delta=at-from;
            float limit=Plugin.CannonDirectRange.Value;
            return delta.sqrMagnitude<=limit*limit&&delta.sqrMagnitude>=35f*35f&&
                   ShotPath.Segment(from,at,m.Owner.Vehicle,target);
        }

        private static readonly AnimationCurve NoLift=AnimationCurve.Constant(-180,180,0);
        internal static void ConfigureFlight(Missile round, InertialSeekerShell seeker, Unit target)
        {
            // The donor is a descending artillery round. Its steering lifts a
            // level direct shot above the hull before it reaches the target.
            // Keep the native fuse, collisions and damage. Use the launch arc
            // alone for direct rounds, never for a guided artillery mission.
            var stock=InfantryProjectiles.CannonShell.unitPrefab.GetComponent<Missile>();
            if(!stock||!round.rb)return;
            bool direct=target is GroundVehicle&&round.owner&&
                round.owner.TryGetComponent<Squad>(out var team)&&SupportTeams.Cannon(team.Spec)&&
                round.rb.velocity.sqrMagnitude>SupportTeams.CannonSpeed*SupportTeams.CannonSpeed*.95f&&
                Direct(Crew(team),target);
            float area=direct?0f:F.Get<float>(stock,"finArea");
            F.Set(round,"finArea",area);
            F.Set(round,"currentFinArea",area);
            F.Set(round,"torque",direct?0f:F.Get<float>(stock,"torque"));
            F.Set(round,"liftCurve",direct?NoLift:F.Get<AnimationCurve>(stock,"liftCurve"));
            if(!direct)return;
            var at=RocketFireControl.TargetPoint(target);
            F.Set(seeker,"knownPos",at.ToGlobalPosition());
            F.Set(seeker,"aimPos",at.ToGlobalPosition());
            F.Set(seeker,"timeToTarget",Vector3.Distance(at,round.transform.position)/SupportTeams.CannonSpeed);
        }

        internal static bool Observed(Squad s,Unit target,GlobalPosition point)
            =>s&&s.Vehicle&&FieldSpotter.Observed(s.Vehicle.HQ.Value as FactionHQ,target,point);

        internal static string Problem(Squad s,Unit target,GlobalPosition point)
        {
            if(!s||!SupportTeams.Cannon(s.Spec))return null;
            if(target&&Direct(Crew(s),target))return null;
            return Observed(s,target,point)?null:NeedsObserver;
        }

        // Do not hand autonomous control to the donor missile turret. It
        // would otherwise fire during transit and race the barrel controller.
        internal static bool ReadyMissile(Member m,Unit target)=>MissileReady(m,target,false);
        internal static bool PlayerMissileReady(Member m,Unit target)=>MissileReady(m,target,true);
        private static bool MissileReady(Member m,Unit target,bool player)
        {
            return IsLauncher(m)&&ShortAT.Remaining(m.Secondary)>0&&m.SecondaryTurret&&
                   LauncherLoadout.InRange(m,target)&&DirectTarget(m,target,player);
        }

        internal static bool TryMissile(Squad s,Member m,Unit target,int shells)
            =>LaunchMissile(s,m,target,shells,false);
        internal static bool TryPlayerMissile(Squad s,Member m,Unit target)
            =>LaunchMissile(s,m,target,0,true);
        private static bool LaunchMissile(Squad s,Member m,Unit target,int shells,bool player)
        {
            if(!s.Server||!s.DugIn||s.Mode!=SquadMode.Ground||s.HasDestination||s.HoldFire||
               s.WalkingSpeed>.02f||!target||!IsLauncher(m)||s.Vehicle.IsSlung()||
               Time.time<m.BreechReadyAt||IndirectFire.Owns(s)||MortarOrders.HasMission(s))return false;
            if(shells>0&&(m.Part.transform.position-target.transform.position).sqrMagnitude<600f*600f)return false;
            var launcher=(MissileLauncher)m.Secondary;
            // The operator already held a continuous reported lock. Mortar
            // motion sampling rejects fast aircraft as ground-unit teleports.
            if(!MissileReady(m,target,player)||Time.timeSinceLevelLoad-F.Get<float>(launcher,"lastFired")<F.Get<float>(launcher,"fireInterval")||
               !NativeContacts.KnownEnemy(s.Vehicle.HQ.Value,target)||!player&&!MortarFireControl.MotionReady(target))return false;
            var stations=F.Get<WeaponStation[]>(m.SecondaryTurret,"weaponStations");
            if(stations==null||stations.Length==0||stations[0]==null)return false;
            var barrel=(Gun)m.Weapon;
            var aim=RocketFireControl.TargetPoint(target)-m.Part.transform.TransformPoint(new Vector3(0,.9f,.75f));
            if(aim.sqrMagnitude<1f)return false;
            aim.Normalize();
            SupportTeams.PlaceCannonMuzzle(barrel,aim);
            if(!LauncherLoadout.Clear(s,m,target)||!CombatSafety.FriendlyImpactClear(s,target.transform.position.ToGlobalPosition())||
               !TargetReservations.Authorize(s,m,target))return false;
            CombatSafety.ReleaseTrigger(barrel);
            m.Turret.SetVector(aim);
            F.Set(m.SecondaryTurret,"target",target);
            m.SecondaryTurret.SetVector(aim);
            launcher.Safety=false;
            var count=ShortAT.Remaining(launcher);
            try
            {
                firing=launcher;
                playerMissileTarget=player?target:null;
                launcher.Fire(s.Vehicle,target,Vector3.zero,stations[0],target.transform.position.ToGlobalPosition());
            }
            finally
            {
                firing=null;
                playerMissileTarget=null;
                F.Set(m.SecondaryTurret,"target",null);
            }
            if(ShortAT.Remaining(launcher)>=count)return false;
            m.BreechReadyAt=Time.time+9f/Plugin.MortarRateMultiplier.Value;
            SquadNet.Dirty=true;
            InfantryDiagnostics.Event("cannon_at_missile",s,"remaining="+ShortAT.Remaining(launcher));
            return true;
        }

        internal static bool AuthorizeMissile(Squad s,Member m,Weapon w,Unit target)
        {
            return Issuing(w)&&s.Server&&s.Mode==SquadMode.Ground&&s.DugIn&&s.WalkingSpeed<=.02f&&
                   !s.HasDestination&&MissileReady(m,target,playerMissileTarget==target)&&LauncherLoadout.Clear(s,m,target);
        }

        internal static bool AllowedNow(Squad s,Member m)
        {
            if(!s||!s.Server||!s.Initialized||m==null||!s.Vehicle||s.Vehicle.disabled||s.Vehicle.IsSlung()||
               s.Mode!=SquadMode.Ground||s.HoldFire||Time.time<m.BreechReadyAt||!s.DugIn||
               s.WalkingSpeed>.02f||s.HasDestination)return false;
            if(MortarOrders.TryPoint(s,out var point))return Observed(s,null,point);
            var target=m.Turret.GetTarget();
            return target&&NativeContacts.KnownEnemy(s.Vehicle.HQ.Value,target)&&
                   (Direct(m,target)||Observed(s,target,default));
        }
    }
}
