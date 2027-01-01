using System;
using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        sealed class Mount
        {
            internal Turret Turret;
            internal Weapon Weapon;
            internal WeaponStation Rack;
            internal Transform Muzzle,Elevation;
            internal LaserChannel Beam;
            internal bool Remote;
            // Each station builds its own mount list. A range belongs to this
            // operator's selected weapon and expires with the seat lease.
            internal int ZeroMetres;
            internal float NextServiceCheck;
            internal float ZeroAzimuth,ZeroElevation;
            internal string Label;
            internal bool Missile=>Weapon is MissileLauncher;
        }

        static readonly Action<Turret,Vector3> aimTurret=(Action<Turret,Vector3>)Delegate.CreateDelegate(
            typeof(Action<Turret,Vector3>),AccessTools.Method(typeof(Turret),"AimTurret",new[]{typeof(Vector3)}));

        static Mount Describe(Turret t,Weapon w,WeaponStation rack)
        {
            if(!t||!w||!w.info||rack==null||w.info.cargo||w.info.troops||w.info.nuclear||w.info.sling)return null;
            Transform muzzle=null;
            LaserChannel beam=null;
            if(w is Gun)
            {
                var origins=F.Get<Transform[]>(w,"muzzles");
                if(origins==null||origins.Length==0||!origins[0])return null;
                muzzle=origins[0];
            }
            else if(w is MissileLauncher)
            {
                var origins=F.Get<Transform[]>(w,"launchTransforms");
                muzzle=origins!=null&&origins.Length>0?origins[0]:w.transform;
                if(!muzzle)return null;
            }
            else if(w is Laser laser&&(beam=LaserChannel.Describe(laser,rack))!=null)
                muzzle=laser.transform;
            else return null;
            string label=string.IsNullOrEmpty(w.info.shortName)?w.info.weaponName:w.info.shortName;
            return new Mount{Turret=t,Weapon=w,Rack=rack,Muzzle=muzzle,Elevation=F.Get<Transform>(t,"elevationTransform"),Beam=beam,
                Label=string.IsNullOrEmpty(label)?(w is Gun?"CANNON":"LAUNCHER"):label.ToUpperInvariant()};
        }
        static Mount[] WeaponsOn(GroundVehicle vehicle)
        {
            if(!vehicle)return Array.Empty<Mount>();
            var list=new List<Mount>(4);
            var seen=new HashSet<Weapon>();
            foreach(var t in vehicle.GetComponentsInChildren<Turret>(true))
            {
                var racks=t.GetWeaponStations();
                if(racks==null)continue;
                foreach(var rack in racks)
                {
                    if(rack?.Weapons==null)continue;
                    foreach(var w in rack.Weapons)
                    {
                        if(!w||w.attachedUnit!=vehicle||!seen.Add(w)||!w.info||w.info.strategic)continue;
                        var mount=Describe(t,w,rack);
                        if(mount==null)continue;
                        list.Add(mount);
                    }
                }
            }
            return list.ToArray();
        }
        static Mount[] PersonalWeapon(Member m)
        {
            if(!EligibleDoor(m)||!m.Turret)return Array.Empty<Mount>();
            var station=F.Get<WeaponStation>(m.Weapon,"weaponStation");
            if(station==null)
            {
                var racks=m.Turret.GetWeaponStations();
                if(racks!=null)foreach(var rack in racks)
                    if(rack?.Weapons!=null&&rack.Weapons.Contains(m.Weapon)){station=rack;break;}
            }
            var mount=Describe(m.Turret,m.Weapon,station);
            return mount==null?Array.Empty<Mount>():new[]{mount};
        }
        static void StopFire(Station l)
        {
            if(l.Pulling&&l.Operated?.Weapon)
            {
                if(l.Operated.Beam!=null)StopBeam(l);
                else CombatSafety.ReleaseTrigger(l.Operated.Weapon);
            }
            l.Pulling=false;
        }
        static void Unarm(Station l)
        {
            var mount=l.Operated;
            if(mount==null)return;
            StopFire(l);
            l.Operated=null;l.PressUntil=0;l.Target=null;l.LockStart=l.NextLock=0;
            var t=mount.Turret;var w=mount.Weapon;
            if(!ReferenceEquals(t,null)&&reserved.TryGetValue(t,out var owner)&&owner==l)
            {
                reserved.Remove(t);
                if(t&&!l.Door&&l.Unit&&!l.Unit.disabled&&!F.Get<bool>(t,"disabled"))
                {
                    // A detector may have acquired a target while we owned
                    // the drive. Give that current target back to a live AI
                    // instead of restoring an obsolete sleeping state.
                    var native=t.GetTarget();
                    t.enabled=!F.Get<bool>(t,"stowed")&&(l.BeforeTurret||l.WasStowed||
                        native&&!native.disabled&&native.gameObject.activeInHierarchy);
                }
            }
            if(!ReferenceEquals(w,null)&&armed.TryGetValue(w,out owner)&&owner==l)
            {
                armed.Remove(w);
                if(w&&mount.Beam!=null)ReturnBeam(l,mount);
                if(w&&!mount.Remote)
                {
                    w.Safety=l.BeforeSafety;
                    if(!l.Door&&t&&w is Gun&&l.Unit&&!l.Unit.disabled)w.SetTarget(t.GetTarget());
                    if(l.Door&&w is Gun gun)
                    {
                        VcsShotFX.Restore(gun);
                        if(l.Passenger&&l.Passenger.Mode==SquadMode.Carried)gun.enabled=false;
                    }
                }
            }
        }
        // A late native target-clear can put FixedUpdate to sleep even
        // after control changed hands. Keep only the reserved manual ring
        // awake. Never clear a stow, damage flag or the original AI state.
        static void KeepDriveActive(Station l,Turret t)
        {
            if(l.Door||t.enabled||l.Input.AutoGun||!l.Weapons||!l.Unit||l.Unit.disabled||
                !t.gameObject.activeInHierarchy||!reserved.TryGetValue(t,out var owner)||owner!=l||
                F.Get<bool>(t,"disabled")||F.Get<bool>(t,"stowed"))return;
            t.enabled=true;
        }
        static bool Arm(Station l,Mount mount,bool remote)
        {
            if(l.Operated==mount&&mount!=null&&mount.Weapon&&mount.Turret&&mount.Muzzle)
            {
                KeepDriveActive(l,mount.Turret);
                return true;
            }
            Unarm(l);
            if(mount==null||!mount.Weapon||!mount.Turret||!mount.Muzzle)return false;
            var t=mount.Turret;var weapon=mount.Weapon;
            if(reserved.TryGetValue(t,out var previous)&&previous!=l)
            {
                if(l.Role==VehicleSeat.Commander&&previous.Role==VehicleSeat.Gunner&&previous.Unit==l.Unit)return false;
                if(remote||previous.Role==VehicleSeat.Commander&&l.Role==VehicleSeat.Gunner)Unarm(previous);
                else return false;
            }
            l.Operated=mount;mount.Remote=remote;l.BeforeTurret=t.enabled;
            l.WasStowed=F.Get<bool>(t,"stowed");
            reserved[t]=l;armed[weapon]=l;
            KeepDriveActive(l,t);
            if(mount.Beam!=null)AcquireBeam(l);
            if(remote)return true;
            l.BeforeSafety=weapon.Safety;l.SafeUntil=Time.time+.22f;
            CombatSafety.ReleaseTrigger(weapon);
            if(!l.Door)
            {
                if(mount.Beam==null)weapon.SetTarget(null);
            }
            else if(weapon is Gun gun)
            {
                gun.SetTarget(null);
                F.Set(gun,"weaponStation",mount.Rack);
                VcsShotFX.Arm(gun);
                gun.enabled=true;
            }
            mount.Rack.AssessAmmo();
            return true;
        }

        static bool DoorPoint(Station l,out Vector3 eye)
        {
            eye=default;
            if(!(l.Unit is Aircraft a)||!a)return false;
            int side=VehicleRules.Side(l.Role);
            if(!IbisDoors.Portal(a,side,out var portal))return false;
            float eyeHeight=CompactAirTransport.Is(a.definition)?.92f:1.22f;
            eye=portal+a.transform.up*eyeHeight-a.transform.right*(side*.10f);
            return true;
        }
        static bool ClearDoor(Station l,out Vector3 muzzle)
        {
            muzzle=default;
            if(!l.Hatch||!l.Door||!l.Unit||!l.Passenger||l.Passenger.HoldFire||
                !Riding(l.Passenger,l.Unit)||!VehicleRules.ValidAim(l.Role,l.Input.Azimuth,l.Input.Pitch)||
                !DoorPoint(l,out var eye))return false;
            // Keep the entire firing cone outside the cabin. The actor owns the
            // original rifle and its magazine. No proxy weapon is spawned here.
            var outboard=VehicleRules.Side(l.Role)*l.Unit.transform.right;
            if(Vector3.Dot(outboard,l.Axis)<.22f)return false;
            muzzle=eye+outboard*.26f+l.Axis*.53f;
            return ShotPath.Segment(eye,muzzle,l.Unit,null)&&
                ShotPath.Segment(muzzle,muzzle+l.Axis*.60f,l.Unit,null);
        }
        static void PlaceDoor(Station l)
        {
            if(!l.Hatch||!Riding(l.Passenger,l.Unit)||l.Soldier==null||!l.Soldier.Part||
                !(l.Unit is Aircraft a)||!a||!IbisDoors.Portal(a,VehicleRules.Side(l.Role),out var portal))return;
            var side=VehicleRules.Side(l.Role);
            l.Soldier.CabinStanding=false;
            l.Soldier.Part.transform.SetPositionAndRotation(portal-a.transform.right*(side*.33f),
                a.transform.rotation*Quaternion.Euler(0,side*90+l.Input.Azimuth*.7f,0));
        }

        static void Presentation(Station l)
        {
            if(l.Door&&l.Unit is Aircraft a)
            {
                IbisDoors.Hold(a,VehicleRules.Side(l.Role));
                PlaceDoor(l);
            }
            l.Selected=l.Input.Weapon<l.Mounts.Length?l.Mounts[l.Input.Weapon]:null;
            // A gunner takes priority even when a commander's preceding
            // unreliable pose still reports that it owns the same turret.
            bool dedicated=l.Role==VehicleSeat.Commander&&
                (mine!=null&&mine.Unit==l.Unit&&mine.Role==VehicleSeat.Gunner||Crewed(l.Unit,VehicleSeat.Gunner));
            if(!l.Weapons||dedicated||l.Input.AutoGun||l.Selected==null)Unarm(l);
            else Arm(l,l.Selected,true);
        }

        static bool TrackContact(Station l,Unit target,out float alignment)
        {
            alignment=-1;
            var mount=l.Operated;
            if(!target||target.disabled||target==l.Unit||!target.gameObject.activeInHierarchy||FpvDefence.Blocked(mount.Weapon,target))return false;
            if(target is Building)
            {
                if(!Report(l,target,out _,mount))return false;
            }
            else if(!target.definition||!NativeContacts.KnownEnemy(l.Unit.HQ.Value,target))return false;
            var info=mount.Weapon.info;
            if(target is Missile?l.Desk!=OperatorDesk.Air||!CanIntercept(mount):
                target is Aircraft?!SurfaceDirect(l,mount)&&!CanEngageAir(mount,target):
                info.effectiveness.antiSurface<=.001f)return false;
            var port=FiringPort(mount);
            if(!port)return false;
            Vector3 from=FiringOrigin(mount,port),point=RocketFireControl.TargetPoint(target);
            var delta=point-from;float distance=delta.magnitude;
            var limits=TrackLimits(l,mount,target);
            if(distance<Mathf.Max(5,limits.minRange)||limits.maxRange>0&&distance>limits.maxRange||
                TrackEnvelope(limits,target,distance)!=VehicleSignal.Ready)return false;
            alignment=Vector3.Dot(delta.normalized,l.Axis);
            return alignment>.9925f&&!VcsGrenades.Blocked(from,point)&&
                (!limits.lineOfSight||ShotPath.Segment(from,point,l.Unit,target));
        }
        static bool Track(Station l)
        {
            // Clearing a track parks the bore. Do not silently reacquire
            // that same return using the free-aim seeker before the next slew.
            if(!l.Input.Aim||l.HoldBearing){l.Target=null;l.LockStart=0;return false;}
            if(Time.time>=l.NextLock)
            {
                l.NextLock=Time.time+.13f;
                Unit winner=null;
                float best=.996f;
                foreach(var unit in NativeContacts.For(l.Unit.HQ.Value))
                {
                    if(!TrackContact(l,unit,out var dot))continue;
                    if(unit==l.Target)dot+=.004f;
                    if(dot<best)continue;
                    best=dot;winner=unit;
                }
                if(winner!=l.Target)l.LockStart=Time.time;
                l.Target=winner;
            }
            return l.Target&&Time.time-l.LockStart>=.72f;
        }
        static VehicleSignal Assess(Station l)
        {
            if(l.Order!=null&&!RefreshMark(l))return l.Order.Lost?VehicleSignal.Lost:VehicleSignal.Sensor;
            if(l.Door)
            {
                var a=(Aircraft)l.Unit;
                l.Hatch=IbisDoors.Hold(a,VehicleRules.Side(l.Role));
                if(!l.Hatch)return VehicleSignal.Opening;
                PlaceDoor(l);
            }
            else if(Handling(l.Ground))return VehicleSignal.Parked;
            if(!l.Weapons)return l.Role==VehicleSeat.Driver?VehicleSignal.Driver:VehicleSignal.Crew;
            if(!l.Door&&NeedsStationary(l)&&l.Selected?.Turret&&F.Get<bool>(l.Selected.Turret,"stowed")&&
                !F.Get<bool>(l.Selected.Turret,"disabled"))
                return l.Ground.rb&&l.Ground.rb.linearVelocity.sqrMagnitude>.09f?VehicleSignal.Halt:VehicleSignal.Deploying;
            if(l.Input.AutoGun)return VehicleSignal.Auto;
            var mount=l.Operated;
            if(mount==null||!mount.Weapon||!mount.Turret||!mount.Muzzle)return VehicleSignal.Waiting;
            var t=mount.Turret;
            var weapon=mount.Weapon;
            if(!l.Door&&NeedsStationary(l)&&l.Ground.rb&&l.Ground.rb.linearVelocity.sqrMagnitude>1.5f)return VehicleSignal.Halt;
            if(Time.time<l.SafeUntil||!weapon.gameObject.activeInHierarchy||F.Get<bool>(t,"disabled")||
                !l.Door&&F.Get<bool>(t,"stowed"))return VehicleSignal.Waiting;
            if(l.Door&&!ClearDoor(l,out _))return VehicleSignal.Blocked;
            // Compute a live lead during reload too. Return the mechanical
            // interlock before permitting fire, regardless of lead validity.
            bool reloading=l.CycleLeft>0||weapon.GetReloadProgress()>0;
            bool empty=weapon.GetAmmoLoaded()<=0;
            var tracked=l.Order==null?VehicleSignal.Waiting:AssessOrder(l,mount);
            if(reloading)return VehicleSignal.Reload;
            if(empty)return weapon.GetAmmoTotal()>0?VehicleSignal.Reload:VehicleSignal.Empty;
            if(l.Order!=null)return tracked;
            if(mount.Missile)
            {
                if(!Track(l))return l.Target?VehicleSignal.Tracking:VehicleSignal.Looking;
                var gate=RadarGate(l,mount,l.Target);
                if(gate!=VehicleSignal.Ready)return gate;
                var cell=FiringPort(mount);
                if(!cell)return VehicleSignal.Waiting;
                var origin=FiringOrigin(mount,cell);
                if(!ShotPath.Segment(origin,origin+cell.forward*10,l.Unit,l.Target))return VehicleSignal.Blocked;
            }
            if(!l.Door)
            {
                var alignment=Alignment(mount,l.Axis,mount.Missile?.975f:.99935f);
                if(alignment!=VehicleSignal.Ready)return alignment;
            }
            if(mount.Beam!=null)return BeamPermit(l,mount);
            return VehicleSignal.Ready;
        }
        static void Operate(Station l)
        {
            l.Selected=l.Input.Weapon<l.Mounts.Length?l.Mounts[l.Input.Weapon]:null;
            ServiceManualWeapons(l);
            if(!l.Weapons||l.Input.AutoGun){CancelOrder(l);Unarm(l);}
            else Arm(l,l.Selected,false);
            var w=l.Selected?.Weapon;
            l.SupplySlot=l.Input.Weapon;
            l.Loaded=w?Mathf.Max(0,w.GetAmmoLoaded()):0;
            l.Reserve=w?Mathf.Max(0,w.GetAmmoTotal()-l.Loaded):0;
            SampleCycle(l,w);
            l.Signal=l.Rejected==0?Assess(l):VehicleSignal.Lost;
            if(l.Operated?.Beam!=null)
            {
                // A beam follows held input only. Never replay a buffered tap.
                OperateBeam(l);
                return;
            }
            bool pressed=l.Input.Fire&&!l.Pressed;
            l.Pressed=l.Input.Fire;
            if(pressed)l.PressUntil=Time.time+.085f;
            if(l.Signal!=VehicleSignal.Ready||!w||!l.Input.Fire&&Time.time>=l.PressUntil)
            {
                StopFire(l);
                if(l.Signal!=VehicleSignal.Ready)l.PressUntil=0;
                return;
            }
            var rack=l.Operated.Rack;
            var source=l.Door?l.Passenger.Vehicle:l.Ground;
            if(!source||source.disabled||!source.IsServer){StopFire(l);return;}
            if(!l.Pulling)rack.AssessAmmo();
            l.Pulling=true;w.Safety=false;
            if(w is MissileLauncher launcher)
            {
                if(!pressed&&Time.time>=l.PressUntil)return;
                l.PressUntil=0;
                var op=l.Order;
                if(!l.Target||op==null&&!TrackContact(l,l.Target,out _)||op!=null&&
                    (op.Lost||op.Track!=l.Target||!Report(l,l.Target,out _)))return;
                var point=op!=null?op.Mark.ToLocalPosition():RocketFireControl.TargetPoint(l.Target);
                var port=FiringPort(l.Operated);
                if(!port)return;
                var origin=FiringOrigin(l.Operated,port);
                if(!ShotPath.Segment(origin,origin+port.forward*10,source,l.Target))return;
                if((op==null||l.Desk!=OperatorDesk.Artillery||!CanLoft(l.Operated)&&launcher.info.targetRequirements.lineOfSight)&&
                    !ShotPath.Segment(origin,point,source,l.Target))return;
                int before=launcher.GetAmmoTotal();
                launcher.Fire(source,l.Target,source.rb.linearVelocity,rack,point.ToGlobalPosition());
                if(launcher.GetAmmoTotal()<before)
                {
                    l.Shots++;l.SafeUntil=Time.time+.7f;l.LockStart=Time.time;
                    ServiceManualWeapons(l,l.Operated);
                    if(op!=null)op.Acquired=Time.time;
                }
                return;
            }
            if(l.Order!=null)w.SetTarget(l.Order.Track);
            w.Fire(source,l.Order?.Track,l.Unit.rb?l.Unit.rb.linearVelocity:Vector3.zero,rack,default);
        }

        [HarmonyPatch]
        static class GunHooks
        {
            // A linked FireControl can execute an already queued AI salvo
            // via WeaponStation.Fire without entering Turret.FixedUpdate.
            // VCS pulls its leased Weapon directly. Suppress only the stock
            // station trigger for that server lease until Auto or handback.
            [HarmonyPrefix,HarmonyPatch(typeof(WeaponStation),"Fire")]
            static bool StockTrigger(WeaponStation __instance)
            {
                if(armed.Count==0||__instance.Weapons==null||!(__instance.OwnerUnit is GroundVehicle))return true;
                foreach(var w in __instance.Weapons)
                    if(w&&armed.TryGetValue(w,out var seat)&&!seat.Door&&!seat.Input.AutoGun&&
                        seat.Operated?.Remote==false&&seat.Operated.Rack==__instance)return false;
                return true;
            }
            [HarmonyPrefix,HarmonyPatch(typeof(Turret),"FixedUpdate")]
            static bool Override(Turret __instance)
            {
                if(reserved.Count==0||!reserved.TryGetValue(__instance,out var l)||l.Door||!l.Unit)return true;
                if(l.Unit.disabled||F.Get<bool>(__instance,"disabled")||F.Get<bool>(__instance,"stowed"))return true;
                DriveRing(__instance,l);
                return false;
            }
            [HarmonyPrefix,HarmonyPatch(typeof(Squad),"CanFire"),HarmonyPriority(Priority.First)]
            static bool Authorize(Squad __instance,Weapon __0,ref bool __result)
            {
                if(armed.Count==0||!__0||__instance.Mode!=SquadMode.Carried||!armed.TryGetValue(__0,out var l)||
                    !l.Door||l.Passenger!=__instance)return true;
                __result=__instance.Server&&l.Pulling&&l.Soldier?.Weapon==__0&&Usable(l)&&ClearDoor(l,out _);
                return false;
            }
            [HarmonyPostfix,HarmonyPatch(typeof(Cabin),"Pose")]
            static void DoorMark(Squad __0)
            {
                if(armed.Count==0||__0.Mode!=SquadMode.Carried)return;
                foreach(var l in armed.Values)if(l.Door&&l.Passenger==__0)PlaceDoor(l);
            }
        }

        struct ShotPose
        {
            internal Station Lease;
            internal Transform Muzzle;
            internal Vector3 Position;
            internal Quaternion Rotation;
            internal Rigidbody Prior;
            internal ShellEmission Previous;
            internal bool Emitting;
        }
        [HarmonyPatch(typeof(Gun),"SpawnBullet")]
        static class Shot
        {
            [HarmonyPriority(Priority.Last)]
            static bool Prefix(Gun __instance,out ShotPose __state)
            {
                __state=default;
                if(armed.Count==0||!armed.TryGetValue(__instance,out var l)||l.Operated==null)return true;
                if(!l.Operated.Remote&&!l.Pulling)return false;
                if(l.Door)
                {
                    if(!ClearDoor(l,out var muzzle))return false;
                    var m=l.Operated.Muzzle;
                    if(!m)return false;
                    __state.Muzzle=m;__state.Position=m.localPosition;__state.Rotation=m.localRotation;
                    __state.Prior=F.Get<Rigidbody>(__instance,"velocityInherit");
                    F.Set(__instance,"velocityInherit",l.Unit.rb);
                    m.SetPositionAndRotation(muzzle,Quaternion.LookRotation(l.Axis,l.Unit.transform.up));
                }
                else if(l.Desk==OperatorDesk.Artillery&&!l.Operated.Remote&&l.Unit&&l.Unit.IsServer)
                {
                    // Gun.Fire only queues the trigger. Scope the shell binding
                    // to the actual synchronous SpawnBullet -> SpawnMissile.
                    __state.Previous=emission;
                    __state.Emitting=true;
                    emission=new ShellEmission(l,__instance);
                }
                __state.Lease=l;
                return true;
            }
            static void Postfix(Gun __instance,float ___fireInterval,ShotPose __state)
            {
                var l=__state.Lease;
                if(l==null||l.Operated?.Remote!=false)return;
                l.Shots++;
                l.PressUntil=0;
                if(l.Door&&l.Passenger)l.Passenger.PushWeaponState=true;

                // Manual control queues only the selected gun. That bypasses
                // WeaponStation.Fire's automatic-fire bit. Restore it on a
                // confirmed server shot for both local and remote gunners.
                // RemoteFireAuto then owns visual-only BulletSim, tracers,
                // muzzle particles, sound and recoil on every remote client.
                // SingleRemoteFire already covers slower guns. Never replay
                // those or synthesize another shot on the host.
                if(l.Door||___fireInterval>.2f||!l.Unit||!l.Unit.IsServer||
                    !SquadNet.HasRemotePeers||l.Operated.Weapon!=__instance)return;
                var rack=l.Operated.Rack;
                if(rack==null||rack.OwnerUnit!=l.Unit||rack.Number>=32||
                    l.Unit.weaponStations==null||rack.Number>=l.Unit.weaponStations.Count||
                    l.Unit.weaponStations[rack.Number]!=rack)return;
                // The native tracker clears this bit and reconciles ammunition
                // after the last shot, including on release or transfer to AI.
                l.Unit.SetFiringState(rack.Number,true);
            }
            static void Finalizer(Gun __instance,ShotPose __state)
            {
                if(__state.Emitting)emission=__state.Previous;
                if(!__state.Muzzle)return;
                __state.Muzzle.localPosition=__state.Position;
                __state.Muzzle.localRotation=__state.Rotation;
                F.Set(__instance,"velocityInherit",__state.Prior);
            }
        }
    }
}
