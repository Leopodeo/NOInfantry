using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One scoped laser contribution per observing squad. UpdateLasedState uses
    // reference counts. Removing one observer must not extinguish another.
    [HarmonyPatch]
    internal static partial class VcsRecon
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
            internal List<Unit> Selections;
            internal bool Searching,AreaCall;
            internal GlobalPosition Area;
            internal float NextScan,NextReport;
            internal INetworkPlayer Peer;
            internal Player Customer;
            internal uint Lease,Order;
            // A bound sortie never migrates to another crew, pilot, or store.
            internal Aircraft Bound;
            internal bool Pinned,Human,Offered;
            internal Player Crew;
            internal int WeaponIndex=-1;
            internal uint WeaponKey,Ticket;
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

        // Native AI retains release authority. Player flights only get an
        // invitation and targeting data, never an AI task or control input.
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
            if(VcsTransport.Assigned(a)||VcsFerry.Assigned(a)||VcsMedicalEvac.Assigned(a)||VcsAirPolicy.Pending(a)!=null||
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
        static bool Eligible(Aircraft a,Unit target,out Pilot pilot,out float separation,bool assigned=false)
        {
            pilot=null;separation=70f;
            if(!a||!a.IsServer||a.Player!=null||a.disabled||a.HasEjected()||a.IsLanded()||
               a.pilots==null||a.pilots.Length==0||a.GetFuelLevel()<.18f||!a.weaponManager||a.weaponStations==null||
               (!assigned&&Assigned(a))||OtherTask(a))return false;
            foreach(var p in a.pilots)
            {
                if(p==null)continue;
                if(p.currentState is PilotPlayerState)return false;
                if(p.currentState is AIPilotCombatModes||p.currentState is AIHeloCombatState)pilot=p;
            }
            if(pilot==null)return false;
            var track=target?a.NetworkHQ.GetTrackingData(target.persistentID):null;
            if(target&&track==null)return false;
            bool payload=false;
            float range=target?Vector3.Distance(a.transform.position,target.transform.position):0;
            foreach(var station in a.weaponStations)
            {
                if(station?.WeaponInfo==null||station.Ammo<=0)continue;
                if(station.Cargo||station.SalvoInProgress||station.WeaponInfo.nuclear||station.WeaponInfo.strategic)return false;
                if(!Conventional(station))continue;
                if(!target){if(station.WeaponInfo.effectiveness.antiSurface>0||station.WeaponInfo.effectiveness.antiRadar>0)payload=true;continue;}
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
        // Tracks are references to contacts the requesting faction already knows.
        // A terrain request nominates a search area, never a blind bomb impact.
        static bool Surface(FactionHQ h,Unit u)=>
            u&&u.definition&&!(u is Aircraft||u is Missile||u is Scenery)&&
            NativeContacts.KnownEnemy(h,u)&&(!u.TryGetComponent<Squad>(out var team)||team.Mode==SquadMode.Ground);
        static List<Unit> Threats(Squad s,Vector3 centre,Vector3 caller,INetworkPlayer peer)
        {
            var h=s.Vehicle.NetworkHQ;
            var scores=new List<(float score,Unit unit)>();
            foreach(var u in NativeContacts.For(h))
            {
                if(!Surface(h,u)||!h.TryGetKnownPosition(u,out var point))continue;
                var pos=point.ToLocalPosition();
                float dist=Vector3.Distance(centre,pos);
                if(dist>1500||peer!=null&&!SquadNet.VisibleTo(peer,u))continue;
                var role=u.definition.roleIdentity;
                float threat=.2f+Mathf.Max(0,role.antiSurface)*3f+Mathf.Max(0,role.antiAir)*.35f;
                float score=threat/((1+Vector3.Distance(caller,pos)/600f)*(1+dist/900f));
                scores.Add((score,u));
            }
            scores.Sort((a,b)=>b.score.CompareTo(a.score));
            var choices=new List<Unit>();
            for(int i=0;i<Math.Min(scores.Count,TacticalRules.MaxStrikeTracks);i++)choices.Add(scores[i].unit);
            return choices;
        }
        internal static string Support(Member m,VcsMotor.Drive d,Unit hovered,GlobalPosition mark,INetworkPlayer peer,byte[] data,out bool ok)
        {
            ok=false;
            var s=m.Owner;var side=s.Vehicle.NetworkHQ;
            if(!side||d.Slot!=3&&d.Slot!=4||Time.time<d.ReadyAt)return "Raise binoculars or a spotting scope";
            foreach(var entry in sorties.Values)
                if(entry.Caller==s)return "Air support busy   /   X to cancel";
            if(cooldowns.TryGetValue(s,out float until)&&Time.time<until)
                return "Air support busy   /   "+Mathf.CeilToInt(until-Time.time)+" s";
            var eye=m.Part.transform.position+Vector3.up*(1.62f-.48f*d.Low);
            eye+=VcsLean.Offset(eye,d.Input.Yaw,d.Input.Lean);
            bool named=data[18]==(byte)TacticalTask.RequestStrike;
            int end=named?TacticalRules.OrderSize+8*data[data.Length-2]:data.Length;
            bool area=!hovered&&end==TacticalRules.OrderSize;
            var candidates=new List<Unit>();
            if(area)
            {
                var point=mark.ToLocalPosition();
                var delta=point-eye;
                var axis=Quaternion.Euler(d.Input.Pitch,d.Input.Yaw,0)*Vector3.forward;
                if(delta.magnitude>TacticalRules.LaserRange+3||Vector3.Angle(axis,delta)>5f||
                    !Physics.Raycast(point+Vector3.up*2,Vector3.down,out var surface,4f,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)||
                    surface.normal.y<.5f||VcsGrenades.Blocked(eye,point)||
                    !ShotPath.Segment(eye,point+Vector3.up*.45f,s.Vehicle,null))
                    return "Aim at visible ground within 5 km";
                candidates=Threats(s,point,eye,peer);
            }
            else if(hovered)
            {
                if(!Surface(side,hovered))return "Select a surface target";
                candidates.Add(hovered);
            }
            else
            {
                for(int offset=TacticalRules.OrderSize;offset<end;offset+=8)
                {
                    if(!new PersistentID{Id=BitConverter.ToUInt32(data,offset)}.TryGetUnit(out var unit)||
                       !Surface(side,unit)||unit.NetId!=BitConverter.ToUInt32(data,offset+4)||
                       peer!=null&&!SquadNet.VisibleTo(peer,unit)||!side.TryGetKnownPosition(unit,out var known)||
                       (known.ToLocalPosition()-eye).magnitude>TacticalRules.LaserRange+25||
                       candidates.Contains(unit))return "Selection changed or beyond 5 km   /   Review marks";
                    candidates.Add(unit);
                }
            }
            // Both the immediate attack and the search pass keep the original
            // ground mark and request ID, even when the pilot changes target.
            var task=new Request{Side=side,Caller=s,Customer=VcsLink.Controller(s),Peer=peer,
                Order=BitConverter.ToUInt32(data,0),Lease=VcsLink.Assignment(s),AreaCall=area,Area=mark};
            if(!task.Customer||task.Lease==0)return "Squad control changed";
            if(named&&data[data.Length-1]>0)return RouteFlights(task,candidates,data,end,out ok);
            string message=Dispatch(task,candidates,out ok);
            if(!ok&&area)message=Search(task,out ok);
            if(ok){cooldowns[s]=Time.time+45;SendSupport(task);}
            return message;
        }
        static IEnumerable<Aircraft> Pool(Request task)
        {
            if(task.Pinned)
            {
                if(task.Bound&&task.Bound.NetworkHQ==task.Side)yield return task.Bound;
                yield break;
            }
            foreach(var id in task.Side.factionUnits)
                if(id.TryGetUnit(out var unit)&&unit is Aircraft a&&a&&a.NetworkHQ==task.Side)yield return a;
        }
        static string Search(Request task,out bool ok)
        {
            ok=false;
            var center=task.Area.ToLocalPosition();
            bool dedicated=false;
            float closest=30000f*30000f;
            foreach(var a in Pool(task))
            {
                float distance=(a.transform.position-center).sqrMagnitude;
                bool preferred=VcsDeployment.SupportPriority(task.Caller,a);
                if(!BetterFlight(a,preferred,dedicated,distance,closest)||!Eligible(a,null,out var pilot,out _))continue;
                dedicated=preferred;closest=distance;
                task.Aircraft=a;task.Pilot=pilot;
            }
            if(!task.Aircraft)return "No available AI aircraft with surface weapons";
            task.Searching=true;task.NextScan=Time.time+1;task.Expires=MissionWindow(task.Aircraft,dedicated,closest,120f);
            sorties.Add(task.Aircraft,task);
            Reassess(task.Pilot);
            ok=true;
            return task.Aircraft.definition.unitName+"   /   Searching 1.5 km around mark";
        }
        // Keep the native flight, obstacle, fuel and defensive logic. Substitute
        // the search waypoint only while the pilot has no actionable target.
        [HarmonyPostfix,HarmonyPatch(typeof(AIPilotCombatModes),"NoTarget")]
        static void SearchPlane(Aircraft ___aircraft,ref GlobalPosition ___destination,ref float ___timeWithoutTarget)=>
            SearchWaypoint(___aircraft,ref ___destination,ref ___timeWithoutTarget,false);
        [HarmonyPostfix,HarmonyPatch(typeof(AIHeloCombatState),"NoTarget")]
        static void SearchHelo(Aircraft ___aircraft,ref GlobalPosition ___destination,ref float ___timeWithoutTarget)=>
            SearchWaypoint(___aircraft,ref ___destination,ref ___timeWithoutTarget,true);
        static void SearchWaypoint(Aircraft a,ref GlobalPosition dest,ref float idle,bool helo)
        {
            if(sorties.Count==0||!a||!sorties.TryGetValue(a,out var r)||r.Human||!r.Searching||a.disabled||
               a.Player!=null||a.NetworkHQ!=r.Side||Time.time>=r.Expires)return;
            var p=r.Area.ToLocalPosition();
            p.y+=helo?110f:850f;
            float phase=Time.time*(helo?.08f:.12f);
            float radius=helo?320:1150;
            if((a.transform.position-p).sqrMagnitude<radius*radius*9)
                p+=new Vector3(Mathf.Cos(phase),0,Mathf.Sin(phase))*radius;
            dest=p.ToGlobalPosition();idle=0;
        }
        static Request assessing;
        static void Scan(Request task)
        {
            if(Time.time<task.NextScan)return;
            task.NextScan=Time.time+1.5f;
            var a=task.Aircraft;
            foreach(var u in Threats(task.Caller,task.Area.ToLocalPosition(),task.Caller.transform.position,task.Peer))
            {
                bool duplicate=false;
                foreach(var active in sorties.Values)
                    if(active.Side==task.Side&&active.Target==u){duplicate=true;break;}
                if(duplicate)continue;
                float separation;
                assessing=task;
                try
                {
                    if(!Eligible(a,u,out _,out separation,true)||!SupportStores.Compatible(a,task.WeaponIndex,u)||
                       !Clear(task.Side,u.transform.position,separation))continue;
                }
                finally{assessing=null;}
                task.Searching=false;task.Target=u;task.MinSeparation=separation;
                task.Expires=MissionWindow(a,VcsDeployment.SupportPriority(task.Caller,a),(a.transform.position-u.transform.position).sqrMagnitude,85f);task.NextReport=0;
                task.Side.RpcUpdateTrackingInfo(u.persistentID);
                Reassess(task.Pilot);
                VcsSquadTactics.Report(task.Caller,a.definition.unitName+"   /   Engaging "+u.unitName);
                break;
            }
        }
        // A purchased fixed-wing aircraft may have had to use a runway beyond
        // the ordinary search radius. Only its customer's orders get the extra
        // transit time. The native pilot must still accept the task and stores.
        static bool BetterFlight(Aircraft a,bool preferred,bool dedicated,float distance,float closest)
        {
            float radius=preferred&&AIAircraftPolicy.FixedWing(a)?60000f:30000f;
            return distance<radius*radius&&(preferred==dedicated?distance<closest:preferred);
        }
        static float MissionWindow(Aircraft a,bool preferred,float distance,float duration)
        {
            if(preferred&&AIAircraftPolicy.FixedWing(a))
                duration+=Mathf.Max(0,Mathf.Sqrt(distance)-8000f)/Mathf.Clamp(a.speed,110f,200f);
            return Time.time+duration;
        }
        static string Dispatch(Request task,List<Unit> choices,out bool ok)
        {
            ok=false;
            string message="No valid contacts remain";
            // Split explicit marks among requested aircraft first. If every
            // mark already has cover, another selected wingman can assist.
            if(task.Pinned&&!task.AreaCall&&choices.Count>1)
            {
                int first=choices.FindIndex(u=>!Covered(task,u));
                if(first>0){var next=choices[first];choices.RemoveAt(first);choices.Insert(0,next);}
            }
            for(int i=0;i<choices.Count;i++)
            {
                var target=choices[i];
                if(!Surface(task.Side,target))continue;
                message=Strike(task,target,out ok);
                if(!ok)continue;
                if(!task.AreaCall){choices.RemoveAt(i);task.Selections=choices;}
                return message+"   /   "+target.unitName+(task.AreaCall?"   AREA":choices.Count==0?"":"   +"+choices.Count);
            }
            return message;
        }
        static bool Covered(Request r,Unit target)
        {
            foreach(var other in sorties.Values)
                if(other.Side==r.Side&&other.Target==target&&!other.Human)return true;
            return false;
        }
        static string Strike(Request request,Unit target,out bool ok)
        {
            ok=false;
            var s=request.Caller;
            foreach(var entry in sorties.Values)
                if(entry.Target==target&&entry.Side==s.Vehicle.NetworkHQ&&
                   (!request.Pinned||request.AreaCall||entry.Caller!=s||entry.Order!=request.Order))
                    return "An aircraft is already assigned";
            var side=s.Vehicle.NetworkHQ;
            var aim=target.transform.position;
            if(!Clear(side,aim,70f))return "Air support denied   /   Friendlies close";
            bool dedicated=false;
            request.Aircraft=null;
            float closest=30000*30000;
            foreach(var a in Pool(request))
            {
                float distance=(aim-a.transform.position).sqrMagnitude;
                bool preferred=VcsDeployment.SupportPriority(s,a);
                if(!BetterFlight(a,preferred,dedicated,distance,closest)||!Eligible(a,target,out var pilot,out var separation))continue;
                if(!SupportStores.Compatible(a,request.WeaponIndex,target)||separation>70&&!Clear(side,aim,separation))continue;
                request.Aircraft=a;request.Pilot=pilot;request.Target=target;
                request.MinSeparation=separation;request.Expires=MissionWindow(a,preferred,distance,85f);
                dedicated=preferred;closest=distance;
            }
            if(!request.Aircraft)return "No available AI aircraft with a suitable loadout";
            sorties.Add(request.Aircraft,request);
            side.RpcUpdateTrackingInfo(target.persistentID);
            Reassess(request.Pilot);
            ok=true;
            return "Air support requested   /   "+request.Aircraft.definition.unitName;
        }
        internal static void Prioritize(Aircraft a,WeaponStation station,TrackingInfo track,ref OpportunityThreat result)
        {
            if(sorties.Count==0||!sorties.TryGetValue(a,out var r)||r==assessing||r.Human||a.Player!=null||a.NetworkHQ!=r.Side)return;
            bool chosen=r.Target&&!r.Target.disabled&&track.TryGetUnit(out var target)&&target==r.Target&&
                target.NetworkHQ!=a.NetworkHQ&&Conventional(station);
            // The native combat state still chooses stores, flies and authorizes release.
            // Retain threat for defensive manoeuvres without nominating unrelated targets.
            result=new OpportunityThreat(chosen?result.opportunity*48f*SupportStores.Preference(a,r.WeaponIndex,station):0f,result.threat);
        }
        static string EndReason(Aircraft a,Request r)
        {
            if(r.Human)return PilotEnd(r);
            if(!r.Caller||!r.Caller.Vehicle||r.Caller.Vehicle.disabled||r.Caller.Vehicle.NetworkHQ!=r.Side||
               r.Lease!=VcsLink.Assignment(r.Caller)||
               !a||a.disabled||a.Player!=null||!r.Side||a.NetworkHQ!=r.Side||a.HasEjected()||
               a.IsLanded()||a.GetFuelLevel()<.12f||r.Pilot==null||
               !(r.Pilot.currentState is AIPilotCombatModes||r.Pilot.currentState is AIHeloCombatState)||OtherTask(a))
                return "Air support   /   Aircraft diverted";
            if(r.Pinned&&!StoreRemaining(r))return "Air support   /   Requested stores depleted";
            if(r.Searching)return Time.time>=r.Expires?"Air support   /   Search complete":null;
            if(!r.Target||r.Target.disabled)return "Air support   /   Target gone";
            if(!NativeContacts.KnownEnemy(r.Side,r.Target))return "Air support   /   Contact lost";
            if(!Clear(r.Side,r.Target.transform.position,r.MinSeparation))return "Air support   /   Friendlies close";
            return Time.time>=r.Expires?"Air support   /   Window ended":null;
        }
        internal static void Tick(bool server)
        {
            RefreshSupport();
            RefreshDesk();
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
                if(!Owned(r)){completed.Add(a);continue;}
                string reason=EndReason(a,r);
                if(reason==null)
                {
                    if(!r.Human&&r.Searching)Scan(r);
                    if(Time.time>=r.NextReport)SendSupport(r);
                    continue;
                }
                completed.Add(a);
            }
            foreach(var a in completed)
            {
                var task=sorties[a];sorties.Remove(a);
                HandBack(task);
                if(!Owned(task))continue;
                string reason=EndReason(a,task);
                bool more=false;
                if(!task.Human&&task.Selections!=null&&task.Selections.Count>0&&task.Caller.AliveCount>0&&
                   (!task.Pinned||task.Aircraft&&StoreRemaining(task)))
                    reason=Dispatch(task,task.Selections,out more);
                SendSupport(task,!more);
                VcsSquadTactics.Report(task.Caller,reason);
            }
            lost.Clear();
            foreach(var pair in cooldowns)if(!pair.Key||Time.time>=pair.Value)lost.Add(pair.Key);
            foreach(var s in lost)cooldowns.Remove(s);
        }
        internal static void Clear()
        {
            ClearDesk();
            ClearSupport();
            lost.Clear();lost.AddRange(beams.Keys);
            foreach(var s in lost)End(s,false);
            lost.Clear();sorties.Clear();completed.Clear();cooldowns.Clear();next=0;
        }
    }
}
