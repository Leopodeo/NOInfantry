using System.Collections.Generic;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One loading action authorizes one native emission. NOInfantry still owns
    // target validation, the gun, the magazine, aiming, fuzes and airborne rounds.
    internal static partial class VcsIndirect
    {
        sealed class Breech
        {
            internal Member Gunner;
            internal VcsMotor.Drive Driver;
            internal FieldWeapon Field;
            internal Gun Gun;
            internal IndirectFire.Mission Mission;
            internal HowitzerCycle Mechanism;
            internal bool Ready,Loading,Seen,ResumeAutomatic;
            internal float Started,Duration;
            internal Unit Unit=>Field?(Unit)Field.Vehicle:Gunner.Owner.Vehicle;
            internal byte Phase=>Ready?(byte)255:!Loading?(byte)0:Mechanism!=null?Mechanism.Phase:
                (byte)(1+Mathf.RoundToInt(253*Mathf.Clamp01((Time.time-Started)/Duration)));
        }
        struct Readout
        {
            internal byte Remaining,Phase;
            internal HowitzerCycle Mechanism;
            internal float Received;
        }
        static readonly Dictionary<Member,Breech> seats=new();
        static readonly Dictionary<Gun,Breech> guns=new();
        static readonly List<Member> stale=new();
        static readonly Dictionary<Member,Readout> replicas=new();
        static float nextPrune;

        static Gun Resolve(Member m,out FieldWeapon field)
        {
            field=null;
            if(m==null||!m.Owner||!m.Owner.Vehicle||m.Owner.Vehicle.disabled||m.Owner.Mode!=SquadMode.Ground||
               !m.Part||m.Part.hitPoints<=0||m.Model==null||m.Model.Dead)return null;
            var a=FieldOperators.For(m);
            if(a==null)return m.Role==Role.Mortar&&!CannonRules.IsGun(m.Weapon)?m.Weapon as Gun:null;
            if(a.Returning||!a.Ready||a.Slot!=0||!a.Field||a.Field.Kind!=3||
                !a.Field.Vehicle||a.Field.Vehicle.disabled||a.Field.Vehicle.HQ.Value!=m.Owner.Vehicle.HQ.Value)return null;
            field=a.Field;
            return field.Gun;
        }
        internal static bool Eligible(Member m)=>Resolve(m,out _)!=null;
        internal static int Available(Member m)
        {
            var gun=Resolve(m,out _);
            if(!gun)return 0;
            if(!m.Owner.Server&&VcsLink.Local==m.Owner&&VcsLink.Index>=0&&VcsKit.Slot==2)
                return Mathf.Max(0,VcsLink.Ammo+VcsLink.Reserve);
            return SquadSupply.GunAmmo(gun);
        }

        // Phase 0 = empty, 1..254 = loading, 255 = loaded. The two bytes are
        // advisory on clients. An input packet can never set a loaded state.
        internal static void Status(Member m,out byte remaining,out byte phase)
        {
            remaining=phase=0;
            if(m==null)return;
            if(seats.TryGetValue(m,out var b))
            {
                remaining=(byte)Mathf.Clamp(b.Mission?.Remaining??0,0,byte.MaxValue);
                phase=b.Phase;
            }
            else if(replicas.TryGetValue(m,out var r)&&Time.unscaledTime-r.Received<2f)
            {remaining=r.Remaining;phase=r.Phase;}
        }
        internal static void Sync(Member m,byte remaining,byte phase)
        {
            if(m==null||!m.Owner||m.Owner.Server)return;
            if(remaining==0&&phase==0){replicas.Remove(m);return;}
            replicas.TryGetValue(m,out var record);
            record.Remaining=remaining;record.Phase=phase;record.Received=Time.unscaledTime;
            replicas[m]=record;
        }
        internal static int Remaining(Member m){Status(m,out var n,out _);return n;}
        internal static bool Active(Member m)=>Remaining(m)>0;
        internal static bool Loaded(Member m){Status(m,out _,out var n);return n==255;}
        internal static bool Loading(Member m){Status(m,out _,out var n);return n>0&&n<255;}
        internal static float Progress(Member m){Status(m,out _,out var n);return n/255f;}

        static Breech Observe(Member m)
        {
            var d=VcsMotor.Driver(m);
            if(d==null||!m.Owner||!m.Owner.Server)return null;
            var gun=Resolve(m,out var field);
            if(!gun)return null;
            if(seats.TryGetValue(m,out var b))
            {
                if(b.Gun==gun&&b.Driver==d){b.Seen=true;return b;}
                Release(m);
            }
            if(guns.TryGetValue(gun,out var previous))Release(previous.Gunner);
            CombatSafety.ReleaseTrigger(gun);
            b=new Breech{Gunner=m,Driver=d,Field=field,Gun=gun,Seen=true};
            if(field)b.Mechanism=new HowitzerCycle();
            seats[m]=guns[gun]=b;
            return b;
        }
        static void Visit(INetworkPlayer peer,Player p,Squad s)
        {
            if(s.Mode!=SquadMode.Ground||s.Members==null)return;
            for(int i=0;i<s.Members.Length;i++)
                if(VcsLink.Active(s,i)){Observe(s.Members[i]);break;}
        }
        internal static void Tick()
        {
            foreach(var b in seats.Values)b.Seen=false;
            VcsLink.ForControllers(Visit);
            stale.Clear();
            foreach(var b in seats.Values)
            {
                if(!b.Seen){stale.Add(b.Gunner);continue;}
                if(b.Mission!=null&&(!IndirectFire.missions.Contains(b.Mission)||
                    !b.Mission.Crews.Contains(b.Unit.persistentID.Id)))b.Mission=null;
                // A destroyed contact can finish the job while the next
                // round is being handled. A completed row still tracks
                // earlier impacts, but cannot reserve this gun's loader.
                if((b.Loading||b.Ready)&&(b.Mission==null||b.Mission.Remaining<=0))
                {
                    if(b.Gun)CombatSafety.ReleaseTrigger(b.Gun);
                    b.Ready=b.Loading=false;
                    b.Mechanism?.Begin();
                }
                if(b.Loading)
                {
                    if(!Deployed(b)||SquadSupply.GunAmmo(b.Gun)==0)b.Loading=false;
                    else if(b.Mission!=null&&LoadComplete(b))
                    {b.Loading=false;b.Ready=true;}
                }
                if(b.Ready&&(b.Gun.GetAmmoLoaded()<=0||!Deployed(b)||b.Mission==null))b.Ready=false;
                if(b.Mission==null)b.Loading=false;
                if(!b.Field&&b.Mission!=null)LimitStagedRounds(b);
            }
            foreach(var m in stale)Release(m);
            stale.Clear();
            if(replicas.Count!=0&&Time.unscaledTime>=nextPrune)
            {
                nextPrune=Time.unscaledTime+2;
                foreach(var pair in replicas)
                    if(Time.unscaledTime-pair.Value.Received>=2f)stale.Add(pair.Key);
                foreach(var m in stale)replicas.Remove(m);
                stale.Clear();
            }
        }
        static bool LoadComplete(Breech b)
        {
            // The hand-operated howitzer and timed portable mortar have
            // different loaders. Never run both on the same round.
            if(b.Mechanism!=null)return b.Mechanism.Work(b.Driver.Input)&&VcsSupply.FinishManualLoad(b.Gun);
            return Time.time>=b.Started+b.Duration&&b.Gun.GetAmmoLoaded()>0&&
                F.Get<float>(b.Gun,"timeUntilReload")<=0;
        }
        static bool Deployed(Breech b)
        {
            var s=b.Gunner.Owner;
            return b.Driver.Slot==2&&Time.time>=b.Driver.ReadyAt&&!s.HoldFire&&
                (b.Field?b.Field.CanFire:!s.HasDestination&&s.DugIn&&s.WalkingSpeed<=.02f&&Time.time>=b.Driver.SteadyAt);
        }
        static bool Assigned(Breech b)=>b.Field?
            IndirectFire.fieldAssignments.TryGetValue(b.Field,out var fm)&&fm==b.Mission:
            IndirectFire.assigned.TryGetValue(b.Gunner.Owner,out var sm)&&sm==b.Mission;

        // Stock stages a point order in batches of three, with a byte protocol
        // capped at three. The native mission counter holds the entire salvo.
        static void LimitStagedRounds(Breech b)
        {
            var s=b.Gunner.Owner;
            int n=b.Mission.Remaining;
            if(n<=0||n>=3||!Assigned(b)||MortarOrders.PointRounds(s)<=n||
                !MortarOrders.TryPoint(s,out var point))return;
            MortarOrders.MirrorPoint(s,point,(byte)n);
            MortarPointFire.Publish(s,point,(byte)n);
        }
        internal static string StartLoad(Member m,out int accepted)
        {
            accepted=0;
            var b=Observe(m);
            if(b==null||!Deployed(b))return "Weapon not ready";
            if(b.Mission==null||b.Mission.Remaining<=0)return "Select and confirm a mission first";
            if(b.Mission.TargetId!=0&&!IndirectFire.IsTarget(b.Mission.HQ,b.Mission.Target))return "Track lost";
            if(b.Loading)return "Loading in progress";
            if(b.Ready)return "Round already loaded";
            if(Available(m)<=0)return "Out of shells";
            CombatSafety.ReleaseTrigger(b.Gun);
            if(b.Mechanism==null)
            {
                float cycle=CannonRules.IsGun(b.Gun)?2.1f:2.05f;
                b.Started=Time.time;
                b.Duration=Mathf.Max(cycle,F.Get<float>(b.Gun,"timeUntilReload"));
            }
            b.Loading=true;
            b.Mechanism?.Begin();
            b.Gun.enabled=true;
            accepted=1;
            return b.Field?"155 MM    /    Work the breech":"Loading one round";
        }
        internal static string Order(Player p,Member m,GlobalPosition point,int rounds,out int accepted,uint target=0)
        {
            accepted=0;
            var b=Observe(m);
            if(b==null||!Deployed(b))return "Weapon not ready";
            if(Crockett.Is(m.Owner)&&!Crockett.Allowed)return Crockett.Locked;
            if(rounds<1||rounds>byte.MaxValue)return "Invalid round count";
            if(rounds>Available(m))return "Insufficient shells for this salvo";
            if(b.Loading||b.Ready)return "Cancel the loaded round before changing the mission";
            Unit unit=b.Unit;
            if(!unit||!unit.IsServer||unit.disabled||p==null||!p.HQ||unit.HQ.Value!=p.HQ||
               !VcsLink.Controls(p,m.Owner)||!SquadOwnership.CanCommand(m.Owner,p)||
               !IndirectFire.EligibleUnit(unit))return "Crew unavailable";
            uint id=unit.persistentID.Id;
            var previous=b.Mission;
            IndirectFire.Mission repeat=null;
            bool separate=false;
            if(target!=0)
            {
                if(!new PersistentID{Id=target}.TryGetUnit(out var marked)||!IndirectFire.IsTarget(p.HQ,marked))
                    return "Contact lost";
                // A normal map assignment joins the first matching queue. A
                // human loader must never consume another crew's remaining
                // shots, reset their counter, or cancel their assignment.
                point=marked.transform.position.ToGlobalPosition();
                foreach(var row in IndirectFire.missions)
                {
                    if(row.TargetId!=target||row.HQ!=p.HQ)continue;
                    if(!row.Crews.Contains(id)){separate=true;continue;}
                    if(row.Crews.Count!=1||row.Remaining>0&&row!=previous)
                        return "This gun is already assigned by command. Cancel that order first";
                    repeat=row;
                }
                if(repeat!=null||separate)
                {
                    string problem=IndirectFire.Problem(unit,point,marked);
                    if(problem!=null)return problem;
                }
            }
            if(!CombatSafety.FriendlyImpactClear(m.Owner,point))return "Friendly presence near target";
            bool automatic=!b.Field&&m.Owner.MortarAutomatic;
            // Keep each physical tube's program on the native ledger. Reuse
            // the normal Apply path unless it would toggle the current target
            // off or join a different gun's existing program.
            if(repeat!=null)
            {
                repeat.Point=point;repeat.Remaining=rounds;
                b.Mission=repeat;
            }
            else if(separate)
            {
                if(!RoomForHistory(p.HQ))return "Faction fire mission list full";
                b.Mission=new IndirectFire.Mission{Id=++IndirectFire.sequence,HQ=p.HQ,
                    TargetId=target,Point=point,Remaining=rounds};
                b.Mission.Crews.Add(id);
                IndirectFire.missions.Add(b.Mission);
            }
            else
            {
                // A stock point click detaches prior rows, even when their
                // projectiles are still flying. Retain those counts only for
                // this gun. In a full snapshot current commands take priority.
                var flying=IndirectFire.missions.FindAll(x=>x.HQ==p.HQ&&x.ActiveFlights>0&&
                    x.Crews.Count==1&&x.Crews.Contains(id)&&(target==0||x.TargetId==0));
                var result=IndirectFire.Apply(p,IndirectFire.EncodeUnits(new[]{unit},point,target),out accepted);
                if(accepted!=1)return result;
                b.Mission=IndirectFire.missions.FindLast(x=>x.TargetId==target&&x.HQ==p.HQ&&x.Crews.Contains(id));
                foreach(var history in flying)
                {
                    if(history.Crews.Count!=0||IndirectFire.missions.Contains(history)||!RoomForHistory(p.HQ))continue;
                    history.Remaining=0;history.Crews.Add(id);
                    IndirectFire.missions.Add(history);
                }
            }
            b.ResumeAutomatic|=automatic;
            CombatSafety.ReleaseTrigger(b.Gun);
            if(b.Mission==null){accepted=0;return "Fire mission unavailable";}
            accepted=1;
            b.Ready=b.Loading=false;
            b.Mission.Remaining=rounds;
            // A successful replacement retires only the unserved balance of
            // this gun's old manual designation. Its launched rounds keep
            // flying and remain on the native ledger. A rejected request
            // must never tear down the gun's valid order.
            if(previous!=null&&previous!=b.Mission&&previous.Remaining>0&&
                previous.Crews.Contains(id)&&IndirectFire.missions.Contains(previous))
            {
                if(previous.Crews.Count==1)previous.Remaining=0;
                else IndirectFire.Detach(unit,previous);
            }
            if(repeat!=null||separate)IndirectFire.Ordered(unit,p);
            if(!b.Field)
            {
                if(!Assigned(b))IndirectFire.Prepare(m.Owner);
                LimitStagedRounds(b);
            }
            IndirectFire.Publish();
            IndirectMapMarkers.Refresh(DynamicMap.i);
            SquadCommandUI.InvalidateMap();
            string count=rounds==1?"1 round":rounds+" rounds";
            return count+(b.Loading?"   /   Loading":b.Ready?"   /   Laying gun":"   /   R   Load first round");
        }

        internal static void Cancel(Member m)
        {
            if(!seats.TryGetValue(m,out var b))return;
            CombatSafety.ReleaseTrigger(b.Gun);
            if(b.Mission!=null&&b.Unit&&b.Mission.Crews.Contains(b.Unit.persistentID.Id))
                IndirectFire.Detach(b.Unit,b.Mission);
            b.Mission=null;
            b.Ready=b.Loading=false;
        }
        static void Release(Member m)
        {
            if(!seats.TryGetValue(m,out var b))return;
            seats.Remove(m);
            guns.Remove(b.Gun);
            if(b.Gun)CombatSafety.ReleaseTrigger(b.Gun);
            // Do not hand the unserved balance of a manual order to automation.
            // Other jobs and actual airborne rounds remain owned by the core.
            var s=b.Gunner.Owner;
            if(b.Mission!=null&&b.Mission.Remaining>0&&IndirectFire.missions.Contains(b.Mission))
            {
                if(b.Mission.Crews.Count<=1)b.Mission.Remaining=0;
                IndirectFire.dirty=true;
                if(s&&b.Gun&&b.Gun.attachedUnit)
                    IndirectFire.Detach(b.Gun.attachedUnit,b.Mission);
            }
            // A stock point order turns off automatic mortar fire. Only restore
            // the prior setting if there is no replacement order on this crew.
            if(!b.ResumeAutomatic||!s||!s.Server||!s.Vehicle||s.Vehicle.disabled||
                s.Mode!=SquadMode.Ground||s.HasDestination||s.HoldFire||s.MortarAutomatic||
                MortarOrders.HasMission(s))return;
            foreach(var mission in IndirectFire.missions)
                if(mission!=b.Mission&&mission.Remaining>0&&mission.Crews.Contains(s.Vehicle.persistentID.Id))return;
            s.MortarAutomatic=true;
            MortarFireControl.OnDesignated(s);
            SquadNet.Dirty=true;
        }
        internal static void Clear()
        {
            stale.Clear();stale.AddRange(seats.Keys);
            foreach(var m in stale)Release(m);
            stale.Clear();replicas.Clear();guns.Clear();mirroredFlights.Clear();nextPrune=0;
        }


        static bool Permitted(Breech b)
        {
            if(!b.Ready||b.Mission==null||b.Mission.Remaining<=0||
               VcsMotor.Driver(b.Gunner)!=b.Driver||Resolve(b.Gunner,out _)!=b.Gun||
               !Deployed(b)||!Assigned(b)||!b.Mission.Crews.Contains(b.Unit.persistentID.Id))return false;
            if(b.Mission.TargetId!=0)
            {
                var target=b.Mission.Target;
                return IndirectFire.IsTarget(b.Mission.HQ,target)&&(b.Field||MortarOrders.Target(b.Gunner.Owner)==target);
            }
            if(b.Field)return true;
            return MortarOrders.TryPoint(b.Gunner.Owner,out var point)&&
                (b.Mission.Point.ToLocalPosition()-point.ToLocalPosition()).sqrMagnitude<4f;
        }
        [HarmonyPatch(typeof(Gun),"Fire")]
        static class Trigger
        {
            static bool Prefix(Gun __instance)=>guns.Count==0||!guns.TryGetValue(__instance,out var b)||Permitted(b);
        }

        // Fire() is a trigger request. The round leaves on a later physics tick.
        // Never skip that tick, as the same method advances native reloads.
        [HarmonyPatch(typeof(Gun),"FixedUpdate")]
        static class Emission
        {
            static void Prefix(Gun __instance,out int __state)
            {
                __state=-1;
                if(guns.Count==0||!guns.TryGetValue(__instance,out var b)||
                    F.Get<int>(__instance,"ticksSinceTriggerPull")>=2)return;
                if(!Permitted(b)){CombatSafety.ReleaseTrigger(__instance);return;}
                __state=b.Mission.Fired;
            }
            static void Postfix(Gun __instance,int __state)
            {
                if(__state<0||!guns.TryGetValue(__instance,out var b)||b.Mission==null)return;
                if(__state==b.Mission.Fired&&__instance.GetAmmoLoaded()>0)return;
                b.Ready=false;
                b.Mechanism?.Fired();
                CombatSafety.ReleaseTrigger(__instance);
                b.Driver.Shots++;
                // Some core versions debit an unguided shell after SpawnBullet's
                // postfix. Only reconcile if the stock callback missed the debit.
                if(__state!=b.Mission.Fired||b.Field||!Assigned(b)||
                    F.Get<MissileDefinition>(__instance,"guidedProjectile")!=null)return;
                var s=b.Gunner.Owner;
                var muzzle=F.Get<Transform[]>(__instance,"muzzles")[0];
                var delta=b.Mission.Point.ToLocalPosition()-muzzle.position;
                float horizontal=new Vector2(delta.x,delta.z).magnitude;
                float speed=F.Get<float>(__instance,"muzzleVelocity")*new Vector2(muzzle.forward.x,muzzle.forward.z).magnitude;
                float flight=Mathf.Clamp(horizontal/Mathf.Max(1f,speed),1f,F.Get<float>(__instance,"bulletSelfDestruct"));
                IndirectFire.Ballistic(s,b.Mission.Target,Time.time+flight);
                if(MortarOrders.TryPoint(s,out var point))
                {
                    MortarOrders.PointFired(s);
                    MortarPointFire.Publish(s,point,(byte)MortarOrders.PointRounds(s));
                }
            }
        }
    }
}
