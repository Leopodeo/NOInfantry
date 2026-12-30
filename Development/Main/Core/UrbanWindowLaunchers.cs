using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class UrbanWindowFire
    {
        private struct LaunchPose
        {
            internal Vector3 Origin,Direction,Point,Impact;
            internal Vector3 Facing;
        }
        private sealed class LauncherTrack
        {
            internal Unit Target,Skip;
            internal float Acquired,SkipUntil,Expires;
            internal Gun Queued;
            internal LaunchPose Pose;
        }
        private LauncherTrack[] launchers;
        private Weapon commandedLauncher;
        private static bool Portable(Member m)
        {
            if(m==null||!m.Part||m.Part.hitPoints<=0||m.Model.Dead||!m.SecondaryTurret||
                !m.Secondary||!m.Secondary.info||FieldOperators.Detached(m))return false;
            return m.Secondary is MissileLauncher&&!CannonRules.IsLauncher(m)||
                m.Secondary is Gun&&InfantryProjectiles.IsRocket(m.Secondary.info);
        }
        private static void ResetTrack(LauncherTrack track)
        {
            if(track==null)return;
            if(track.Queued)CombatSafety.ReleaseTrigger(track.Queued);
            track.Queued=null;
            track.Target=null;
        }
        private void ReleaseLaunchers()
        {
            if(launchers!=null)foreach(var track in launchers)ResetTrack(track);
        }

        // Use the member's assigned aperture, never the sheltered transform
        // inside the collision shell. Reuse the same smoke and facade checks
        // as a rifle, then test the actual native launch path.
        private bool TryLaunchPose(Squad s,Member m,int index,Unit target,out LaunchPose pose)
        {
            pose=default;
            if(!NativeContacts.KnownEnemy(s.Vehicle.HQ.Value,target)||!LauncherLoadout.Appropriate(m,target))return false;
            var weapon=m.Secondary;
            var limits=weapon.info.targetRequirements;
            var point=LightGuidedLauncher.Is(weapon)?LightAttackGuidance.HullPoint(target):RocketFireControl.TargetPoint(target);
            if(!SurfacePose(s,index,point-s.transform.TransformPoint(Line.Center),out var window,out var facing))return false;
            var origin=window+facing*.45f;
            var delta=point-origin;
            float minimum=Mathf.Max(0,limits.minRange);
            if(delta.sqrMagnitude<minimum*minimum||
                !Clear(origin,point,limits.maxRange,facing,s.Vehicle,target)||
                !ShotPath.Segment(window,origin,s.Vehicle,null))return false;
            Vector3 direction=delta.normalized,impact=point;
            if(weapon is Gun gun)
            {
                if(!MortarFireControl.MotionReady(target))return false;
                var velocity=MortarFireControl.EstimatedTargetVelocity(target);
                velocity.y=0;
                if(!RocketFireControl.DirectSolution(delta,velocity,gun.info.muzzleVelocity,out direction,out float flight)||
                    Vector3.Dot(direction,facing)<.55f||
                    !RocketFireControl.ClearFlight(origin,direction,gun.info.muzzleVelocity,flight,s.Vehicle,target))
                    return false;
                impact+=velocity*flight;
            }
            else
            {
                var kick=F.Get<Vector3>(weapon,"ejectionVelocity");
                var axis=kick.sqrMagnitude>.01f?Quaternion.LookRotation(direction)*kick.normalized:direction;
                if(Vector3.Dot(axis,facing)<=0||!ShotPath.Segment(origin,origin+axis*Mathf.Min(18f,delta.magnitude),s.Vehicle,target))
                    return false;
            }
            pose=new LaunchPose{Origin=origin,Direction=direction,Point=point,Impact=impact,Facing=facing};
            return true;
        }

        private static bool SafeImpact(Squad squad,LaunchPose pose)
            =>CombatSafety.FriendlyImpactClear(squad,pose.Point.ToGlobalPosition())&&
              ((pose.Impact-pose.Point).sqrMagnitude<.01f||
                CombatSafety.FriendlyImpactClear(squad,pose.Impact.ToGlobalPosition()));

        // Reservations and MANPADS coordination must assess alternatives from
        // this same window instead of discarding them at the interior wall.
        internal bool CanTarget(Squad squad,Member member,Unit target)
        {
            int index=member.RuntimeIndex;
            return Portable(member)&&HasWindow(index)&&UrbanShelter.Inside(squad,index)&&
                TryLaunchPose(squad,member,index,target,out _);
        }

        private bool LauncherTick(Squad s,int index,Member m,bool scan,ref Unit[] contacts)
        {
            var track=launchers?[index];
            if(!Portable(m)||m.Secondary.attachedUnit!=s.Vehicle||ShortAT.Remaining(m.Secondary)<=0||
               Demolition.Planting(s,m)||s.Passage!=null)
            {ResetTrack(track);return false;}
            var weapon=m.Secondary;
            if(track?.Queued)
            {
                if(Time.time<=track.Expires&&track.Queued.GetAmmoLoaded()>0)return true;
                ResetTrack(track);
            }
            if(!scan)return track?.Target!=null;
            if(weapon.GetAmmoLoaded()<=0||weapon.GetReloadProgress()>0||
                Time.timeSinceLevelLoad-F.Get<float>(weapon,"lastFired")<F.Get<float>(weapon,"fireInterval"))
            {ResetTrack(track);return false;}

            // Scan only the faction's reported contacts on the existing window
            // cadence. Keep the current track while its window remains clear.
            var target=track?.Target;
            if(!TryLaunchPose(s,m,index,target,out var pose))
            {
                target=null;
                float reach=weapon.info.targetRequirements.maxRange+32;
                float best=reach*reach;
                var center=s.transform.TransformPoint(Line.Center);
                contacts??=NativeContacts.For(s.Vehicle.HQ.Value);
                foreach(var candidate in contacts)
                {
                    if(!candidate||candidate.disabled||track!=null&&candidate==track.Skip&&Time.time<track.SkipUntil)continue;
                    float distance=(candidate.transform.position-center).sqrMagnitude;
                    if(distance>=best||!TryLaunchPose(s,m,index,candidate,out var found))continue;
                    best=distance;target=candidate;pose=found;
                }
            }
            if(!target){ResetTrack(track);return false;}
            launchers??=new LauncherTrack[targets.Length];
            track??=launchers[index]=new LauncherTrack();
            if(track.Target!=target||Vector3.Dot(track.Pose.Facing,pose.Facing)<.95f)
                track.Acquired=Time.time;
            track.Pose=pose;track.Target=target;
            if(CombatIdleBudget.Sleeping(s))CombatIdleBudget.WakeNow(s);
            float settle=m.Role==Role.Manpads?1.1f:weapon is MissileLauncher?.9f:.45f;
            if(Time.time-track.Acquired<settle)return true;
            if(!LauncherLoadout.Appropriate(m,target,true)||!SafeImpact(s,pose)||
               !TargetReservations.Authorize(s,m,target))
            {
                track.Skip=target;track.SkipUntil=Time.time+2f;
                ResetTrack(track);return false;
            }
            return IssueLauncher(s,m,track);
        }

        private bool IssueLauncher(Squad s,Member m,LauncherTrack track)
        {
            var weapon=m.Secondary;
            var turret=m.SecondaryTurret;
            var stations=F.Get<WeaponStation[]>(turret,"weaponStations");
            if(stations==null||stations.Length==0||stations[0]==null)return false;
            var station=stations[0];
            var points=F.Get<Transform[]>(weapon,weapon is Gun?"muzzles":"launchTransforms");
            if(points==null||points.Length!=1||!points[0])return false;
            var muzzle=points[0];
            var original=muzzle.localPosition;var rotation=muzzle.localRotation;
            var previous=turret.GetTarget();
            int before=ShortAT.Remaining(weapon);
            bool safety=weapon.Safety;
            try
            {
                F.Set(turret,"target",track.Target);
                muzzle.SetPositionAndRotation(track.Pose.Origin,Quaternion.LookRotation(track.Pose.Direction));
                station.AssessAmmo();
                // AssessAmmo binds weapons. A sleeping station can still
                // have a stale empty count after the squad was resupplied.
                if(station.Ammo<=0)station.AccountAmmo();
                weapon.Safety=false;
                commandedLauncher=weapon;
                if(weapon is Gun rocket)
                {
                    CombatSafety.ReleaseTrigger(rocket);
                    rocket.SetTarget(track.Target);
                    rocket.Fire(s.Vehicle,track.Target,Vector3.zero,station,track.Pose.Point.ToGlobalPosition());
                    if(F.Get<int>(rocket,"ticksSinceTriggerPull")>=2)return false;
                    track.Queued=rocket;track.Expires=Time.time+.2f;
                    return true;
                }
                ((MissileLauncher)weapon).Fire(s.Vehicle,track.Target,Vector3.zero,station,track.Pose.Point.ToGlobalPosition());
                if(ShortAT.Remaining(weapon)>=before)return false;
                // The fast snapshot includes this squad without rescanning
                // the entire force for an unrelated state change.
                s.PushWeaponState=true;
                return true;
            }
            finally
            {
                commandedLauncher=null;
                if(!track.Queued)track.Target=null;
                if(weapon)weapon.Safety=safety;
                if(turret)F.Set(turret,"target",previous);
                if(muzzle){muzzle.localPosition=original;muzzle.localRotation=rotation;}
            }
        }

        // Gun.Fire only pulls the trigger. Revalidate on the physics tick
        // BEFORE Gun spends the round, then let its normal muzzle hook emit it.
        internal bool AllowQueued(Squad s,Member member,Gun gun,Unit target)
        {
            int i=member.RuntimeIndex;
            if(!s.Server||s.HoldFire||s.Mode!=SquadMode.Ground||s.Passage!=null||!HasWindow(i)||
               !UrbanShelter.Inside(s,i)||!Portable(member)||member.Secondary!=gun||
               !UrbanShelter.IsCityBuilding(s.ShelterBuilding)||launchers?[i] is not LauncherTrack track||
               track.Queued!=gun||track.Target!=target||Time.time>track.Expires||
               !TryLaunchPose(s,member,i,target,out var pose)||Vector3.Dot(track.Pose.Facing,pose.Facing)<.95f||
               !LauncherLoadout.Appropriate(member,target,true)||!SafeImpact(s,pose)||
               !TargetReservations.Authorize(s,member,target))return false;
            track.Pose=pose;
            CommandedGun=gun;
            try{return s.CanFire(gun);}
            finally{CommandedGun=null;}
        }

        private bool TakeQueued(Squad s,int index,Gun gun,out Vector3 origin,out Vector3 direction)
        {
            origin=direction=default;
            var track=launchers?[index];
            if(!s.Server||track==null||track.Queued!=gun||!track.Target||Time.time>track.Expires)return false;
            origin=track.Pose.Origin;direction=track.Pose.Direction;
            track.Queued=null;track.Target=null;
            s.PushWeaponState=true;
            return true;
        }
    }
}
