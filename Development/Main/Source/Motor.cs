using HarmonyLib;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One driver lives on the existing member for the duration of a ground lease.
    // Never allocate another Unit, collider, inventory, weapon or network identity.
    internal static class VcsMotor
    {
        static readonly ConditionalWeakTable<Member,Drive> operators=new ConditionalWeakTable<Member,Drive>();
        internal static Drive Driver(Member m)=>m!=null&&operators.TryGetValue(m,out var d)?d:null;

        internal static float PlayerSpread(Drive d)=>d.Input.Aim?.20f:.40f;
        internal sealed class Drive
        {
            internal VcsInput Input;
            internal byte Slot;
            internal float ReadyAt, SteadyAt;
            internal FieldWeapon Mount;
            internal VcsFortification.Seat Fort;
            internal VcsBore.Station Bore;
            internal bool Pulling, Held, ReloadHeld, TurretEnabled, SecondaryEnabled, Safety;
            internal int Shots, UprightAxis;
            internal float Low, WakeAt, PressUntil, Height, Spread;
            internal Vector3 Center, Velocity, TurretHome, MuzzleHome;
            internal Quaternion MuzzleRest;
            internal Gun Gun;
            internal Transform Muzzle;
            internal WeaponStation Station;
        }

        internal static bool Eligible(Squad s, int index)
        {
            if(s==null || s.Members==null || (uint)index>=s.Members.Length ||
                s.Vehicle==null || s.Vehicle.disabled) return false;
            var m=s.Members[index];
            return m!=null && !VcsMedical.Down(m) && m.Part!=null && m.Part.hitPoints>0 && m.Model!=null && !m.Model.Dead &&
                m.Hitbox!=null && m.Turret!=null && m.Weapon is Gun && m.Weapon!=null &&
                (!FieldOperators.Detached(m)||FieldOperators.For(m)?.Squad==s);
        }

        internal static bool Driven(Squad s)
        {
            if(s?.Members!=null)
                foreach(var m in s.Members) if(Driver(m)!=null) return true;
            return false;
        }

        private static bool OnFoot(Squad s,int i)
        {
            // Approach, transfer and dismount are consecutive phases of one native order.
            return VcsTransit.OnFoot(s,i) && s.GroundPickupCarrier==null && s.F7PickupAircraft==null &&
                Eligible(s,i) && s.ShelterSlots==null && s.Passage==null &&
                !UrbanShelter.IsApproaching(s) && !Demolition.Planting(s,s.Members[i]);
        }

        private static Drive Start(Squad s,int i)
        {
            var m=s.Members[i];
            var gun=(Gun)m.Weapon;
            var muzzles=F.Get<Transform[]>(gun,"muzzles");
            if(muzzles==null || muzzles.Length==0 || muzzles[0]==null) return null;
            if(s.Server)
            {
                CombatIdleBudget.WakeNow(s);
                CombatSafety.ReleaseTrigger(gun);
                CombatSafety.ReleaseTrigger(m.Secondary);
                if(s.MemberMotion==null) MemberNavigation.Reset(s);
                var state=s.MemberMotion[i];
                if(state==null) return null;
                if(!FieldOperators.Detached(m))
                    MemberNavigation.Reseed(s,i,s.Mode==SquadMode.Ground?state.GlobalWorld.ToLocalPosition():m.Part.transform.position);
                state.HasCoverGoal=false;
                state.YieldUntil=0;
                state.YieldSlot=false;
                state.CheckProgressAt=0;
            }
            IndividualCoverPose.Release(m);
            if(m.CombatProne) CombatProne.Apply(s,(ushort)(s.Combat.ProneMask & ~(1<<i)));
            var stations=F.Get<WeaponStation[]>(m.Turret,"weaponStations");
            var drive=new Drive
            {
                Gun=gun, Muzzle=muzzles[0], MuzzleHome=muzzles[0].localPosition,
                MuzzleRest=muzzles[0].localRotation, TurretEnabled=m.Turret.enabled,
                SecondaryEnabled=m.SecondaryTurret!=null && m.SecondaryTurret.enabled,
                Safety=gun.Safety, UprightAxis=m.Hitbox.direction, Height=m.Hitbox.height, Center=m.Hitbox.center,
                TurretHome=m.Turret.transform.localPosition,
                Station=F.Get<WeaponStation>(gun,"weaponStation") ??
                    (stations!=null && stations.Length>0 ? stations[0] : null)
            };
            drive.Slot=VcsKit.Default(m);
            if(!Emplacements.CrewServed(s,m))VcsShotFX.Arm(gun);
            operators.Add(m,drive);return drive;
        }

        internal static void LeaveGround(Squad s)
        {
            for(int i=0;i<s.Members.Length;i++) if(Driver(s.Members[i])!=null) Stop(s,i);
        }

        internal static void Stop(Squad s,int index)
        {
            if(s==null || s.Members==null || (uint)index>=s.Members.Length) return;
            var m=s.Members[index];
            VcsFortification.Forget(m);
            var d=Driver(m);
            if(d==null) return;
            VcsLauncher.Release(m);
            VcsStation.Release(d);
            VcsBore.Release(d);
            VcsCannon.Leave(m);
            VcsDirect.Release(m);
            VcsShotFX.Restore(d.Gun);
            operators.Remove(m);
            bool live=m.Part!=null && m.Part.hitPoints>0 && !m.Model.Dead;
            if(s.Server)
            {
                CombatSafety.ReleaseTrigger(d.Gun);
                CombatSafety.ReleaseTrigger(m.Secondary);
                if(d.Gun!=null) d.Gun.Safety=d.Safety;
                if(live && VcsTransit.OnFoot(s,index) && s.MemberMotion!=null &&
                    s.MemberMotion[index]!=null && !FieldOperators.Detached(m))
                {
                    var state=s.MemberMotion[index];
                    var foot=state.GlobalWorld.ToLocalPosition();
                    MemberNavigation.Reseed(s,index,foot);
                    // A detached walker rejoins using the normal trailing-member path.
                    // Keep the squad's actual order, including a hold, untouched.
                    state.CatchingUp=(foot-s.transform.position).sqrMagnitude>36f;
                    state.HasCoverGoal=false;
                }
            }
            if(m.Hitbox!=null) { m.Hitbox.direction=d.UprightAxis; m.Hitbox.height=d.Height; m.Hitbox.center=d.Center; }
            if(d.Muzzle!=null)
            {
                d.Muzzle.localPosition=d.MuzzleHome;
                d.Muzzle.localRotation=d.MuzzleRest;
            }
            if(m.Turret!=null)
            {
                m.Turret.transform.localPosition=d.TurretHome;
                if(live && s.Server) m.Turret.enabled=d.TurretEnabled;
            }
            if(live && s.Server && m.SecondaryTurret!=null) m.SecondaryTurret.enabled=d.SecondaryEnabled;
        }

        // Axis slides preserve the component of a diagonal stride parallel to a wall.
        // Every candidate, including the slide, has to pass NOInfantry's complete
        // slope, terrain support, step-height, aircraft and obstruction test.
        internal static bool TryWalk(Squad s, Member m, Vector3 start, Vector3 delta,out Vector3 next)
        {
            next=start;
            if(delta.sqrMagnitude<1e-10f ||
                !WalkSurface.Step(start,start+delta,s.Vehicle,null,0f,out var floor)) return false;
            foreach(var peer in s.Members)
            {
                if(peer==m || peer?.Part==null || peer.Model.Dead || peer.Part.hitPoints<=0) continue;
                var at=peer.Part.transform.position;
                float gap=(at-floor).sqrMagnitude;
                if(gap<.15f && gap<(at-start).sqrMagnitude) return false;
            }
            next=floor;
            return true;
        }

        private static void Walk(Squad s,int i,Drive d,bool sprint,float dt)
        {
            var m=s.Members[i];
            var state=s.MemberMotion?[i];
            if(state==null) return;
            var input=d.Input;
            var axes=Vector3.ClampMagnitude(new Vector3(input.X,0,input.Y),1f);
            float top=sprint?5.8f:input.Prone?.76f:input.Crouch?1.68f:input.Aim?2.08f:3.58f;
            if(input.Y<0f) top*=.78f;
            if(VcsMedical.Dragging(m))top=Mathf.Min(top,1.65f);
            var wanted=Quaternion.Euler(0,input.Yaw,0)*axes*top;
            d.Velocity=Vector3.MoveTowards(d.Velocity,wanted,(axes.sqrMagnitude<.01f?32:22)*dt);
            var from=state.GlobalWorld.ToLocalPosition();
            var step=d.Velocity*dt;
            if(!TryWalk(s,m,from,step,out var next) && step.sqrMagnitude>1e-10f)
            {
                Vector3 first=Mathf.Abs(step.x)>Mathf.Abs(step.z)?
                    new Vector3(step.x,0,0):new Vector3(0,0,step.z);
                if(!TryWalk(s,m,from,first,out next)) TryWalk(s,m,from,step-first,out next);
            }
            var travel=next-from;
            travel.y=0f;
            state.PreviousGlobalWorld=state.GlobalWorld;
            state.GlobalWorld=next.ToGlobalPosition();
            state.World=next;
            state.PreviousPhase=state.Phase;
            state.Phase+=travel.magnitude*3.8f;
            state.Speed=travel.magnitude/Mathf.Max(.001f,dt);
            state.Motion=state.Speed>.05f?MemberNavigation.Motion.Follow:MemberNavigation.Motion.Hold;
            state.LastStep=state.LastMoved=Time.time;
            m.Part.transform.position=next;
        }

        internal static void Step(Squad s,int index,VcsInput input,float dt)
        {
            if(s==null || !s.Server) return;
            if(!OnFoot(s,index)) { Stop(s,index); return; }
            var m=s.Members[index];
            var d=Driver(m) ?? Start(s,index);
            if(d==null) return;
            if(Time.time>=d.WakeAt)
            {
                CombatIdleBudget.WakeNow(s);
                d.WakeAt=Time.time+2f;
            }
            m.Turret.enabled=false;
            if(m.SecondaryTurret!=null) m.SecondaryTurret.enabled=false;
            dt=Mathf.Clamp(dt,0f,.1f);
            if(!VcsKit.Available(m,input.Slot))
            {
                input.Slot=VcsKit.Default(m);
                input.Fire=input.Reload=false;
            }
            if(input.Slot!=d.Slot)
            {
                VcsLauncher.Release(m);VcsStation.Release(d);
                if(d.Pulling)CombatSafety.ReleaseTrigger(d.Gun);
                d.Pulling=d.Held=d.ReloadHeld=false;d.PressUntil=0;
                d.Slot=input.Slot;d.ReadyAt=Time.time+.22f;
            }
            if(Time.time<d.ReadyAt)input.Fire=input.Reload=false;
            if(s.DroneTeam&&s.DroneTeam.SettingUp)VcsScout.RailStation(s,index,ref input);
            d.Input=input;
            if(VcsMotorcycle.Drive(s,index,d,input,dt))return;
            bool direct=VcsDirect.Tick(m,d,dt);
            VcsBore.Sync(m,d);
            if(direct)
            {
                // Servicing a real belt cannot also invoke the portable gun's
                // tactical magazine discard path.
                d.Input.Reload=false;input=d.Input;
            }
            if(FieldOperators.Detached(m))
            {
                if(VcsCannon.Is(m))VcsCannon.Leave(m);
                if(d.Pulling){CombatSafety.ReleaseTrigger(d.Gun);d.Pulling=false;}
                d.Velocity=Vector3.zero;
                VcsStation.Tick(m,d);
                return;
            }
            if(d.Mount||d.Fort!=null){VcsStation.Release(d);VcsLauncher.Release(m);}
            bool sprint=input.Sprint && input.Y>.2f && !input.Crouch;
            if(dt>0f) Walk(s,index,d,sprint,dt);
            d.Low=Mathf.MoveTowards(d.Low,input.Prone?2.5f:input.Crouch?1:0,dt*7f);
            Pose(m,d);

            bool crew=Emplacements.CrewServed(s,m);
            if(crew&&s.Mode!=SquadMode.Ground)
            {
                CombatSafety.ReleaseTrigger(d.Gun);
                d.Pulling=false;
                return;
            }
            if(crew&&(s.HasDestination||s.WalkingSpeed>.02f||d.Velocity.sqrMagnitude>.015f||!s.DugIn))
                d.SteadyAt=Time.time+.55f;
            if(VcsCannon.Is(m))VcsCannon.Tick(m,d,dt);
            if(d.Slot==1)
            {
                if(crew&&Time.time<d.SteadyAt)d.Input.Fire=false;
                VcsLauncher.Tick(s,index,d,m.Part.transform.position+Vector3.up*(1.62f-.48f*d.Low),
                    Quaternion.Euler(input.Pitch,input.Yaw,0)*Vector3.forward,dt);
                return;
            }
            if(m.Role==Role.Mortar||d.Slot!=0&&d.Slot!=2)return;

            var gun=d.Gun;
            var station=d.Station;
            if(station==null) return;
            int loaded=F.Get<int>(gun,"bulletsLoaded");
            bool early=input.Reload && !d.ReloadHeld && loaded>0 &&
                loaded<F.Get<int>(gun,"magazineCapacity") && F.Get<int>(gun,"magazines")>0 &&
                gun.GetReloadProgress()<=0 && dt>0;
            d.ReloadHeld=input.Reload;
            if(early)
            {
                // Drop the partial magazine. Gun.FixedUpdate reserves the next
                // one, times the reload and updates the normal station and peers.
                CombatSafety.ReleaseTrigger(gun);
                F.Set(gun,"weaponStation",station);
                F.Set(gun,"bulletsLoaded",0);
                gun.ammo=SquadSupply.GunAmmo(gun);
                station.AssessAmmo();
                gun.enabled=true;
                s.PushWeaponState=true;
            }
            // Gun.FixedUpdate sleeps an idle weapon. Fire wakes it, so enabled
            // cannot be a deployment requirement for the first shot of a burst.
            bool ready=dt>0 && !early && !sprint && loaded>0 && gun.GetReloadProgress()<=0f &&
                (!crew||Time.time>=d.SteadyAt&&!s.HoldFire&&s.DugIn&&!s.HasDestination);
            if(ready&&crew&&(input.Fire||d.Pulling)&&!VcsBore.Clear(d))ready=false;
            if(!ready) d.PressUntil=0;
            // Keep a short press until a physics step can consume it. A release
            // cannot leave an automatic gun latched past the first emission.
            if(ready && input.Fire && !d.Held) d.PressUntil=Time.time+.075f;
            d.Held=input.Fire;
            if(!ready || (!input.Fire && Time.time>=d.PressUntil))
            {
                if(d.Pulling) CombatSafety.ReleaseTrigger(gun);
                d.Pulling=false;
                return;
            }
            if(!d.Pulling) station.AssessAmmo();
            d.Pulling=true;
            gun.Safety=false;
            gun.Fire(s.Vehicle,null,Vector3.zero,station,default(GlobalPosition));
        }

        private static void Pose(Member m,Drive d)
        {
            if(VcsMotorcycle.Pose(m,d))return;
            m.Part.transform.rotation=Quaternion.Euler(0,d.Input.Yaw,0);
            bool prone=d.Low>1.8f;
            m.Hitbox.direction=prone?2:d.UprightAxis;
            m.Hitbox.height=prone?1.72f:d.Height-.48f*d.Low;
            m.Hitbox.center=prone?new Vector3(0,.29f,.81f):d.Center-Vector3.up*(.24f*d.Low);
            if(m.Role!=Role.Mortar)
            {
                var aim=Quaternion.Euler(d.Input.Pitch,d.Input.Yaw,0);
                bool mounted=VcsBore.Pose(d,aim);
                m.Turret.transform.localPosition=mounted?d.TurretHome:d.TurretHome-Vector3.up*(.48f*d.Low);
                d.Muzzle.rotation=aim;
            }
        }

        internal static void Present(Squad s)
        {
            bool server=s.Server;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];
                var d=Driver(m);
                if(!server)
                {
                    if(!VcsLink.TryInput(s,i,out var input) || !OnFoot(s,i))
                    {
                        if(d!=null) Stop(s,i);
                        continue;
                    }
                    if(d==null) d=Start(s,i);
                    if(d==null) continue;
                    d.Input=input;
                    d.Slot=input.Slot;
                    VcsBore.Sync(m,d);
                    if(FieldOperators.Detached(m))continue;
                    d.Low=Mathf.MoveTowards(d.Low,input.Prone?2.5f:input.Crouch?1:0,Time.deltaTime*7);
                    m.Part.transform.position=VcsLink.MemberFeet(s,i);
                }
                else
                {
                    if(d==null || m.Part==null || m.Model.Dead || FieldOperators.Detached(m)) continue;
                    var state=s.MemberMotion?[i];
                    if(state!=null) m.Part.transform.position=state.GlobalWorld.ToLocalPosition();
                }
                Pose(m,d);
            }
        }

        internal static void Read(Squad s,int index,out int ammo,out int reserve,out bool reloading,out int shots)
        {
            ammo=reserve=shots=0; reloading=false;
            if(s==null || s.Members==null || (uint)index>=s.Members.Length) return;
            var m=s.Members[index];
            if(!(m?.Weapon is Gun gun) || gun==null) return;
            var d=Driver(m);
            shots=d?.Shots ?? 0;
            if(d!=null&&d.Slot==1)
            {
                if(m.Secondary is DemolitionWeapon demo)ammo=demo.GetAmmoTotal();
                else VcsLauncher.Read(m,out ammo,out reserve,out reloading);
                return;
            }
            if(d!=null&&d.Slot==2&&FieldOperators.For(m)?.Field is FieldWeapon field&&field&&field.Armament)
            {
                var armament=VcsFortification.Is(field)?VcsFortification.Selected(m):field.Armament;
                if(!armament)return;
                ammo=Mathf.Max(0,armament.GetAmmoLoaded());
                reserve=Mathf.Max(0,armament.GetAmmoTotal()-ammo);
                reloading=armament.GetReloadProgress()>0||ammo==0&&reserve>0;
                return;
            }
            ammo=Mathf.Max(0,F.Get<int>(gun,"bulletsLoaded"));
            reserve=Mathf.Max(0,SquadSupply.GunAmmo(gun)-ammo);
            reloading=gun.GetReloadProgress()>0 || ammo==0 && reserve>0;
        }

        // The long-range sight and emitted round share this eye-relative datum.
        internal static readonly Vector3 RifleOffset=new(.026f,-.062f,.37f);
        internal const float RifleConvergence=75f;
        internal static void ShotLine(Member m,Drive d,out Vector3 muzzle,out Vector3 bore)
        {
            if(d.Bore!=null&&VcsBore.Solution(m,d.Shots+1,out muzzle,out bore))return;
            var aim=Quaternion.Euler(d.Input.Pitch,d.Input.Yaw,0);
            var direction=aim*Vector3.forward;
            var origin=m.Part.transform.position+Vector3.up*(1.62f-.48f*d.Low);
            origin+=VcsLean.Offset(origin,d.Input.Yaw,d.Input.Lean);
            muzzle=origin+aim*RifleOffset;
            if(ShotPath.Linecast(origin,muzzle,out var obstruction,ShotPath.PhysicalMask))
                muzzle=Vector3.Lerp(origin,obstruction.point,.5f);
            var target=origin+direction*RifleConvergence;
            if(Physics.Raycast(origin,direction,out var hit,RifleConvergence,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
                target=origin+direction*Mathf.Max(hit.distance,.6f);
            bore=(target-muzzle).normalized;
        }

        // Gun.Fire only requests a shot. The stock gun creates its projectile on
        // a later fixed tick. Align at that tick, then restore the visual muzzle.
        // Start just under the sight and pull back behind any nearby obstruction.
        [HarmonyPatch(typeof(Gun),"SpawnBullet")]
        private static class Emission
        {
            [HarmonyPriority(Priority.Last)]
            private static void Prefix(Gun __instance,out Drive __state)
            {
                __state=null;
                if(!(__instance.attachedUnit is GroundVehicle)) return;
                var m=InfantryTurretIndex.Shooter(__instance);
                var d=Driver(m);
                if(d==null || !d.Pulling || d.Gun!=__instance || !m.Owner.Server) return;
                __state=d;
                if(d.Bore==null)
                {
                    ShotLine(m,d,out var muzzle,out var direction);
                    d.Muzzle.SetPositionAndRotation(muzzle,Quaternion.LookRotation(direction));
                }
                __state.PressUntil=0f;
                __state.Shots++;
                float shake=d.Input.Aim?.74f:2.65f;
                shake*=Mathf.Lerp(1f,.77f,d.Low)*(d.Input.Prone?.78f:1f)*(1f+.23f*d.Velocity.magnitude);
                d.Spread=F.Get<float>(__instance,"bulletSpread");
                F.Set(__instance,"bulletSpread",d.Spread*shake*PlayerSpread(d));
            }

            private static void Finalizer(Gun __instance,Drive __state)
            {
                if(__state==null) return;
                if(__state.Bore==null)
                {
                    __state.Muzzle.localPosition=__state.MuzzleHome;
                    __state.Muzzle.rotation=Quaternion.Euler(__state.Input.Pitch,__state.Input.Yaw,0);
                }
                F.Set(__instance,"bulletSpread",__state.Spread);
            }
        }
    }
}
