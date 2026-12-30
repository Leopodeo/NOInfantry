using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One scoped laser contribution per observing squad. UpdateLasedState uses
    // reference counts. Removing one observer must not extinguish another.
    [HarmonyPatch]
    internal static class VcsRecon
    {
        sealed class Beam
        {
            internal Squad Team;
            internal FactionHQ Side;
            internal Member Observer;
            internal Unit Target;
            internal uint Token;
            internal float NextReport,Expires;
            internal bool Remote;
        }
        sealed class Request
        {
            internal Aircraft Aircraft;
            internal Pilot Pilot;
            internal Unit Target;
            internal FactionHQ Side;
            internal Squad Caller;
            internal float Expires;
            internal float MinSeparation;
        }
        static readonly Dictionary<Squad,Beam> beams=new();
        static readonly Dictionary<Aircraft,Request> sorties=new();
        static readonly List<Squad> lost=new();
        static readonly List<Aircraft> completed=new();
        static readonly Dictionary<Squad,float> cooldowns=new();
        static readonly Action<AIPilotCombatModes> fixedWing=(Action<AIPilotCombatModes>)
            Delegate.CreateDelegate(typeof(Action<AIPilotCombatModes>),AccessTools.Method(typeof(AIPilotCombatModes),"AssessHQTargets"));
        static readonly Action<AIHeloCombatState> rotaryWing=(Action<AIHeloCombatState>)
            Delegate.CreateDelegate(typeof(Action<AIHeloCombatState>),AccessTools.Method(typeof(AIHeloCombatState),"AssessHQTargets"));
        static float next;
        internal static bool Lasing(Squad s)=>s&&beams.TryGetValue(s,out var t)&&t.Target&&t.Side==s.Vehicle.NetworkHQ;
        internal static Unit Marked(Squad s)=>Lasing(s)?beams[s].Target:null;
        internal static bool Assigned(Aircraft a)=>a&&sorties.ContainsKey(a);
        internal static bool Sighted(Member m,VcsMotor.Drive d,Unit target,out GlobalPosition point)
        {
            point=default;var s=m.Owner;
            if(!target||target is Missile||target.disabled||!s||!s.Vehicle||!s.Vehicle.NetworkHQ||
               !NativeContacts.KnownEnemy(s.Vehicle.NetworkHQ,target)||
               !s.Vehicle.NetworkHQ.TryGetKnownPosition(target,out _)||
               target.GetVisibility()<=0||target.TryGetComponent<Squad>(out var team)&&team.Mode==SquadMode.Carried)return false;
            var eye=m.Part.transform.position+Vector3.up*(1.62f-.48f*d.Low);
            // The host applies the same swept lean as the soldier view.
            // A corner cannot silently block a legitimate peek or allow a
            // beam from the opposite shoulder through an obstruction.
            eye+=VcsLean.Offset(eye,d.Input.Yaw,d.Input.Lean);
            var axis=Quaternion.Euler(d.Input.Pitch,d.Input.Yaw,0)*Vector3.forward;
            var aim=RocketFireControl.TargetPoint(target);
            var delta=aim-eye;
            float radius=Mathf.Min(12f,target.maxRadius);
            float allowance=Mathf.Min(21f,4.5f+Mathf.Atan2(radius,delta.magnitude)*Mathf.Rad2Deg);
            if(!(delta.sqrMagnitude<=TacticalRules.LaserRange*TacticalRules.LaserRange)||
               Vector3.Angle(axis,delta)>allowance||VcsGrenades.Blocked(eye,aim)||
               !ShotPath.Segment(eye,aim,s.Vehicle,target))return false;
            point=aim.ToGlobalPosition();return true;
        }

        static void Send(Beam b,bool on)
        {
            if(!b.Side||!b.Team||!b.Team.Vehicle||!SquadNet.HasRemotePeers)return;
            using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
            w.Write(b.Team.Vehicle.persistentID.Id);w.Write(b.Team.Vehicle.NetId);
            w.Write(on&&b.Target?b.Target.persistentID.Id:0u);w.Write(on&&b.Target?b.Target.NetId:0u);
            SquadNet.BroadcastFaction(b.Side,VcsTactical.LaserReport,stream.ToArray());
        }
        static void End(Squad s,bool send=true)
        {
            if(!beams.TryGetValue(s,out var b))return;
            beams.Remove(s);
            if(b.Side&&!ReferenceEquals(b.Target,null))b.Side.UpdateLasedState(b.Target,false);
            if(send&&!b.Remote)Send(b,false);
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length!=16||!VcsTactical.Team(data,out var s))return;
            var id=BitConverter.ToUInt32(data,8);
            if(id==0){End(s,false);return;}
            var side=s.Vehicle.NetworkHQ;
            if(!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.disabled||unit.NetId!=BitConverter.ToUInt32(data,12)||
               !side||!unit.NetworkHQ||unit.NetworkHQ==side){End(s,false);return;}
            if(beams.TryGetValue(s,out var old)&&old.Target==unit&&old.Side==side)
            {old.Expires=Time.time+3.1f;return;}
            End(s,false);
            beams[s]=new Beam{Team=s,Side=side,Target=unit,Remote=true,Expires=Time.time+3.1f};
            side.UpdateLasedState(unit,true);
        }
        internal static string Order(Member m,VcsMotor.Drive d,TacticalTask kind,Unit target,out bool ok)
        {
            ok=false;
            var s=m.Owner;var side=s.Vehicle.NetworkHQ;
            if(kind==TacticalTask.StopLaser){End(s);ok=true;return "Laser off";}
            if(!side||!target||d.Slot!=3&&d.Slot!=4||Time.time<d.ReadyAt)return "Raise binoculars or a spotting scope";
            if(kind==TacticalTask.Strike)return Strike(s,target,out ok);
            if(kind!=TacticalTask.Laser)return "No optical command";
            End(s);
            var beam=new Beam{Team=s,Side=side,Observer=m,Token=VcsLink.Assignment(s),Target=target,NextReport=Time.time+1};
            beams.Add(s,beam);
            side.UpdateLasedState(target,true);
            side.RpcUpdateTrackingInfo(target.persistentID);
            Send(beam,true);
            ok=true;
            return "Laser on   /   Keep contact in view";
        }
        [HarmonyPostfix,HarmonyPatch(typeof(FieldSpotter),"Observed")]
        static void Observed(FactionHQ __0,Unit __1,ref bool __result)
        {
            if(__result||!__0||!__1||beams.Count==0)return;
            foreach(var b in beams.Values)
            {
                if(b.Side!=__0||b.Target!=__1||!b.Team||!b.Team.Vehicle||b.Team.Vehicle.NetworkHQ!=__0)continue;
                if(b.Remote||Active(b)){__result=true;return;}
            }
        }
        static bool Active(Beam b)
        {
            var s=b.Team;var m=b.Observer;
            if(!s||!s.Vehicle||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||s.Vehicle.NetworkHQ!=b.Side||
               VcsLink.Assignment(s)!=b.Token||!VcsLink.Active(s,m.RuntimeIndex)||VcsMedical.Down(m)||
               !m.Part||m.Part.hitPoints<=0||m.Model.Dead)return false;
            var d=VcsMotor.Driver(m);
            return d!=null&&(d.Slot==3||d.Slot==4)&&Sighted(m,d,b.Target,out _);
        }

        // Support is an invitation to one AI pilot. The same assessment used
        // by the aircraft chooses the weapon, attack mode and release. A pilot
        // may refuse a request. No extra projectile or damage is synthesized.
        static bool Conventional(WeaponStation station)
        {
            var info=station?.WeaponInfo;
            return info!=null&&station.Ammo>0&&!station.Cargo&&!station.Reloading&&!station.SalvoInProgress&&
                !info.cargo&&!info.troops&&!info.mountedUnit&&!info.nuclear&&!info.strategic&&!info.jammer&&
                (info.bomb||info.glideBomb||info.missile||info.gun);
        }
        static bool Clear(FactionHQ side,Vector3 aim,float radius)
        {
            foreach(var id in side.factionUnits)
            {
                if(!id.TryGetUnit(out var u)||!u||u.disabled||u.NetworkHQ!=side||u is Missile)continue;
                if(u.TryGetComponent<Squad>(out var s)&&s.Initialized&&s.Mode==SquadMode.Ground)
                {
                    foreach(var m in s.Members)
                        if(!m.Model.Dead&&m.Part.hitPoints>0&&(m.Part.transform.position-aim).sqrMagnitude<radius*radius)return false;
                }
                else
                {
                    float space=radius+Mathf.Min(u.maxRadius,45f);
                    if((u.transform.position-aim).sqrMagnitude<space*space)return false;
                }
            }
            return true;
        }
        static bool OtherTask(Aircraft a)
        {
            if(VcsFerry.Assigned(a)||VcsMedicalEvac.Assigned(a)||VcsAirPolicy.Pending(a)!=null||
               VcsAirPolicy.Trip(a,out _,out _,out _)||AIAircraftPolicy.NativeLogisticsNeeded(a,a.loadout))return true;
            if(!Transport.Supported(a.definition))return false;
            // A returned squad occupies cabin seats without a remaining
            // weapon-station mount. Never volunteer its pilot for a strike.
            foreach(var team in Squad.Live)
                if(team&&team.Vehicle&&!team.Vehicle.disabled&&(team.F7PickupAircraft==a||
                   team.CarrierId==a.persistentID.Id&&(team.Mode==SquadMode.Carried||team.Mode==SquadMode.Boarding||
                   team.Mode==SquadMode.Deploying||team.Mode==SquadMode.Paradropping)))return true;
            return false;
        }
        static bool Eligible(Aircraft a,Unit target,out Pilot pilot,out float separation)
        {
            pilot=null;separation=70f;
            if(!a||!a.IsServer||a.Player!=null||a.disabled||a.HasEjected()||a.IsLanded()||
               a.pilots==null||a.pilots.Length==0||a.GetFuelLevel()<.18f||!a.weaponManager||a.weaponStations==null||
               Assigned(a)||OtherTask(a))return false;
            foreach(var p in a.pilots)
            {
                if(p==null)continue;
                if(p.currentState is PilotPlayerState)return false;
                if(p.currentState is AIPilotCombatModes||p.currentState is AIHeloCombatState)pilot=p;
            }
            if(pilot==null)return false;
            var track=a.NetworkHQ.GetTrackingData(target.persistentID);
            if(track==null)return false;
            bool payload=false;
            float range=Vector3.Distance(a.transform.position,target.transform.position);
            foreach(var station in a.weaponStations)
            {
                if(station?.WeaponInfo==null||station.Ammo<=0)continue;
                if(station.Cargo||station.SalvoInProgress||station.WeaponInfo.nuclear||station.WeaponInfo.strategic)return false;
                if(!Conventional(station))continue;
                var assessment=CombatAI.AnalyzeTarget(station,a,track,out bool waiting,0,range,100f);
                if(waiting||assessment.opportunity<=0)continue;
                var info=station.WeaponInfo;
                if(info.weaponPrefab&&info.weaponPrefab.TryGetComponent<Missile>(out _))
                    separation=Mathf.Max(separation,CombatAI.GetExclusionRadius(info)+30f);
                payload=true;
            }
            return payload;
        }
        static void Reassess(Pilot pilot)
        {
            if(pilot?.currentState is AIPilotCombatModes fixedState)fixedWing(fixedState);
            else if(pilot?.currentState is AIHeloCombatState heloState)rotaryWing(heloState);
        }
        static string Strike(Squad s,Unit target,out bool ok)
        {
            ok=false;
            if(target is Aircraft||target is Missile)return "Select a surface target";
            if(cooldowns.TryGetValue(s,out float until)&&Time.time<until)
                return "Air support busy   /   "+Mathf.CeilToInt(until-Time.time)+" s";
            foreach(var entry in sorties.Values)
                if(entry.Target==target&&entry.Side==s.Vehicle.NetworkHQ)return "An aircraft is already assigned";
            var side=s.Vehicle.NetworkHQ;
            var aim=target.transform.position;
            if(!Clear(side,aim,70f))return "Air support denied   /   Friendlies close";
            Request request=null;
            float closest=30000*30000;
            foreach(var id in side.factionUnits)
            {
                if(!id.TryGetUnit(out var u)||!(u is Aircraft a)||!a||a.NetworkHQ!=side)continue;
                float distance=(aim-a.transform.position).sqrMagnitude;
                if(distance>=closest||!Eligible(a,target,out var pilot,out var separation))continue;
                if(separation>70&&!Clear(side,aim,separation))continue;
                request=new Request{Aircraft=a,Pilot=pilot,Side=side,Caller=s,Target=target,
                    MinSeparation=separation,Expires=Time.time+85};
                closest=distance;
            }
            if(request==null)return "No available AI aircraft with a suitable loadout";
            sorties.Add(request.Aircraft,request);
            side.RpcUpdateTrackingInfo(target.persistentID);
            Reassess(request.Pilot);
            cooldowns[s]=Time.time+45;
            ok=true;
            return "Air support requested   /   "+request.Aircraft.definition.unitName;
        }
        internal static void Prioritize(Aircraft a,WeaponStation station,TrackingInfo track,ref OpportunityThreat result)
        {
            if(sorties.Count==0||!sorties.TryGetValue(a,out var r)||!r.Target||r.Target.disabled||
               a.Player!=null||a.NetworkHQ!=r.Side||!Conventional(station)||
               !track.TryGetUnit(out var target)||target!=r.Target||target.NetworkHQ==a.NetworkHQ)return;
            result=new OpportunityThreat(result.opportunity*48f,result.threat);
        }
        static string EndReason(Aircraft a,Request r)
        {
            if(!r.Caller||!r.Caller.Vehicle||r.Caller.Vehicle.NetworkHQ!=r.Side||
               !a||a.disabled||a.Player!=null||!r.Side||a.NetworkHQ!=r.Side||a.HasEjected()||
               a.IsLanded()||a.GetFuelLevel()<.12f||r.Pilot==null||
               !(r.Pilot.currentState is AIPilotCombatModes||r.Pilot.currentState is AIHeloCombatState)||OtherTask(a))
                return "Air support   /   Aircraft diverted";
            if(!r.Target||r.Target.disabled)return "Air support   /   Target gone";
            if(!NativeContacts.KnownEnemy(r.Side,r.Target))return "Air support   /   Contact lost";
            if(!Clear(r.Side,r.Target.transform.position,r.MinSeparation))return "Air support   /   Friendlies close";
            return Time.time>=r.Expires?"Air support   /   Window ended":null;
        }
        internal static void Tick(bool server)
        {
            if(Time.time<next)return;
            next=Time.time+.18f;
            lost.Clear();
            foreach(var pair in beams)
            {
                var b=pair.Value;
                if(!b.Team||!b.Side||!b.Team.Vehicle||b.Team.Vehicle.NetworkHQ!=b.Side||!b.Target||b.Target.disabled||
                    (b.Remote?Time.time>b.Expires||b.Target.NetworkHQ==b.Side:!server||!Active(b)))
                {lost.Add(pair.Key);continue;}
                if(!b.Remote&&Time.time>=b.NextReport)
                {
                    b.NextReport=Time.time+1f;
                    b.Side.RpcUpdateTrackingInfo(b.Target.persistentID);Send(b,true);
                }
            }
            foreach(var s in lost)
            {
                if(server&&s&&beams.TryGetValue(s,out var b)&&!b.Remote&&s.Vehicle&&s.Vehicle.NetworkHQ==b.Side&&
                   VcsLink.Assignment(s)==b.Token&&VcsMotor.Driver(b.Observer) is VcsMotor.Drive observer&&
                   (observer.Slot==3||observer.Slot==4))
                    VcsSquadTactics.Report(s,"Laser   /   Contact lost");
                End(s);
            }
            if(!server)return;
            completed.Clear();
            foreach(var pair in sorties)
            {
                var a=pair.Key;var r=pair.Value;
                string reason=EndReason(a,r);
                if(reason==null)continue;
                completed.Add(a);
                if(r.Caller&&r.Caller.Vehicle&&r.Caller.Vehicle.NetworkHQ==r.Side)
                    VcsSquadTactics.Report(r.Caller,reason);
            }
            foreach(var a in completed)sorties.Remove(a);
            lost.Clear();
            foreach(var pair in cooldowns)if(!pair.Key||Time.time>=pair.Value)lost.Add(pair.Key);
            foreach(var s in lost)cooldowns.Remove(s);
        }
        internal static void Clear()
        {
            lost.Clear();lost.AddRange(beams.Keys);
            foreach(var s in lost)End(s,false);
            lost.Clear();sorties.Clear();completed.Clear();cooldowns.Clear();next=0;
        }
    }
}
