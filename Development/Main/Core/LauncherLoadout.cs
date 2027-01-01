using System.Runtime.CompilerServices;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class LauncherLoadout
    {
        private static readonly RaycastHit[] hits=new RaycastHit[48];
        private static readonly ConditionalWeakTable<GroundVehicle,Weapon[]> armaments=
            new ConditionalWeakTable<GroundVehicle,Weapon[]>();

        internal static bool Appropriate(Member member,Unit target,bool freshReport=false)
        {
            if (target==null || target.disabled || !BuildingDamage.CanDamage(member.Secondary,target)) return false;
            if (member.Secondary is DemolitionWeapon) return false;
            if(CannonRules.IsLauncher(member))return CannonRules.Direct(member,target);
            if (LightGuidedLauncher.Is(member.Secondary))return target is GroundVehicle&&target.GetComponent<Squad>()==null;
            if (member.Role==Role.Grenadier) return target is Building || target is GroundVehicle;
            if (member.Role==Role.Manpads) return !ReconDroneAirframe.IsFpv(target)&&(target is Aircraft||target is Missile);
            if (!InfantryProjectiles.IsLightRocket(member.Secondary?.info)) return ShortAT.Appropriate(target);
            if (target is GroundVehicle) return target.GetComponent<Squad>()==null;
            var owner=member.Owner;
            return target is Building && owner!=null && NativeContacts.KnownEnemy(owner.Vehicle.HQ.Value,target) &&
                !NearbyArmedVehicle(member,freshReport);
        }

        private static bool NearbyArmedVehicle(Member member,bool freshReport)
        {
            var own=member.Owner.Vehicle.HQ.Value as FactionHQ;
            if (own==null) return false;
            float range=member.Secondary.info.targetRequirements.maxRange;
            var point=member.Part.transform.position;
            if (freshReport)
            {
                foreach (var report in own.trackingDatabase.Values)
                    if (report!=null && report.Observed() && report.TryGetUnit(out var target) &&
                        ArmedInRange(own,target,point,range)) return true;
            }
            else
            {
                foreach (var target in NativeContacts.For(own))
                    if (ArmedInRange(own,target,point,range)) return true;
            }
            return false;
        }

        private static bool ArmedInRange(FactionHQ own,Unit target,Vector3 point,float range)
        {
            var vehicle=target as GroundVehicle;
            if (vehicle==null || vehicle.disabled || vehicle.HQ.Value==null || vehicle.HQ.Value==own ||
                (point-vehicle.transform.position).sqrMagnitude>range*range || vehicle.GetComponent<Squad>()!=null) return false;
            var weapons=armaments.GetValue(vehicle,v=>v.GetComponentsInChildren<Weapon>(true));
            foreach (var weapon in weapons)
            {
                if (weapon==null || weapon.info==null || !weapon.gameObject.activeInHierarchy) continue;
                if (weapon is Gun || weapon is MissileLauncher) return true;
            }
            return false;
        }
        internal static void Configure(MissileLauncher launcher,Role role,Transform elevation)
        {
            launcher.Rearmable=true;launcher.info=Object.Instantiate(launcher.info);
            var info=launcher.info;bool aa=role==Role.Manpads;
            info.name=info.weaponName=aa?"Infantry MANPADS":"Infantry AT-145";info.shortName=aa?"MANPADS":"AT-145";
            info.visibilityWhenFired=Plugin.FiringVisibility.Value;
            var requirements=info.targetRequirements;requirements.maxRange=aa?Plugin.AARange.Value:Plugin.ATRange.Value;launcher.info.targetRequirements=requirements;
            launcher.ammo=aa?Plugin.AAMissiles.Value:Plugin.ATMissiles.Value;
            F.Set(launcher,"maxAmmo",launcher.ammo);F.Set(launcher,"reloadTime",0f);F.Set(launcher,"fireInterval",8f);
            // The stationary AT emplacement can start its motor from rest. At
            // shoulder height the missile can sink into the ground before ignition.
            if(!aa)F.Set(launcher,"ejectionVelocity",new Vector3(0,3f,25f));
            var muzzle=new GameObject("Shoulder launcher muzzle").transform;muzzle.SetParent(elevation,false);muzzle.localPosition=new Vector3(.12f,0,.75f);
            F.Set(launcher,"launchTransforms",new[]{muzzle});F.Set(launcher,"launchTransform",muzzle);F.Set(launcher,"cellColumns",0);F.Set(launcher,"cellRows",0);
        }
        internal static bool PreferMortar(Member member)
        {
            if(member.Role!=Role.Mortar||member.Owner==null||!member.Owner.DugIn||member.Weapon.GetAmmoTotal()<=0)return false;
            if(MortarOrders.TryPoint(member.Owner,out _))return true;
            var target=MortarOrders.Target(member.Owner)??member.Turret.GetTarget();
            return target!=null&&!target.disabled&&MortarOrders.MayFire(member.Owner,target);
        }
        internal static bool SecondaryActive(Member member)
        {
            if(CannonRules.IsLauncher(member)||member.Owner!=null&&member.Owner.Mode!=SquadMode.Ground||PreferMortar(member))return false;
            if(member.Secondary==null||member.SecondaryTurret==null||ShortAT.Remaining(member.Secondary)<=0)return false;
            var target=member.SecondaryTurret.GetTarget();
            if(!Appropriate(member,target)||!InRange(member,target))return false;
            var gun=member.Secondary as Gun;
            return gun==null||gun.GetAmmoLoaded()>0||Time.timeSinceLevelLoad-F.Get<float>(gun,"lastFired")<1.2f;
        }
        internal static bool InRange(Member member,Unit target)
        {
            if(target==null||member.Secondary?.info==null)return false;
            var range=member.Secondary.info.targetRequirements;
            float minimum=Mathf.Max(0,range.minRange);
            float square=(target.transform.position-member.Part.transform.position).sqrMagnitude;
            return square>=minimum*minimum&&square<=range.maxRange*range.maxRange;
        }

        internal static bool Clear(Squad squad,Member member,Unit target)
        {
            if(squad.Mode!=SquadMode.Ground||target==null)return false;
            if(UrbanShelter.Inside(squad,member.RuntimeIndex))
                return squad.ShelterWindows?.CanTarget(squad,member,target)==true;
            var gun=member.Secondary as Gun;
            if(gun!=null&&!MortarFireControl.MotionReady(target))return false;
            var muzzles=gun!=null?F.Get<Transform[]>(gun,"muzzles"):F.Get<Transform[]>(member.Secondary,"launchTransforms");
            if(muzzles==null||muzzles.Length==0)return false;
            Vector3 start=muzzles[0].position;
            if(CannonRules.IsLauncher(member))
            {
                if(start.y<member.Part.transform.position.y+.55f||squad.LastTransport&&
                   (PhysicalRopes.Deployed(squad.LastTransport)||Vector3.Distance(start,squad.LastTransport.transform.position)<18f))return false;
            }
            else if(start.y<member.Part.transform.position.y+1.05f)return false;
            if(member.Role==Role.Grenadier)
            {
                float distance=Vector3.Distance(start,target.transform.position);
                return gun!=null&&distance>=gun.info.targetRequirements.minRange&&
                    ParatrooperKits.GrenadeAim(gun,target,start,out var arc)&&
                    ShotPath.Ballistic(start,arc,gun.info.muzzleVelocity,9.81f*gun.info.gravMult,squad.Vehicle,target);
            }
            var direction=RocketFireControl.TargetPoint(target)-start;
            if(member.Secondary is MissileLauncher launcher)
            {
                var ejection=F.Get<Vector3>(launcher,"ejectionVelocity");
                direction=ejection.sqrMagnitude>.01f?muzzles[0].TransformDirection(ejection):muzzles[0].forward;
            }
            if(gun!=null&&!RocketFireControl.DirectLead(RocketFireControl.TargetPoint(target)-start,MortarFireControl.EstimatedTargetVelocity(target),gun.info.muzzleVelocity,out direction))return false;
            direction.Normalize();
            return RocketTrajectory.Clear(squad,member.Secondary,target,start,direction);
        }
    }
}
