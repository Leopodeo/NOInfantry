using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // An AI transport keeps its real pilot and assignment. This bridge is only
    // for the one special case where the passenger owns the parked helicopter.
    // Keep PilotPlayerState and the aircraft's network authority throughout.
    internal static class VcsFerry
    {
        sealed class Trip
        {
            public RotorStyle Style;
            public Player Owner;
            public Squad Team;
            public Aircraft Aircraft;
            public GlobalPosition Goal;
            public float Deadline, ClearSince, Retry, CheckAt;
            public float Closest=float.PositiveInfinity;
            public bool Stopped,Direct,Rope,Parked,Overhead;
            public Trip Previous;
            public string Status;
        }

        internal static RotorStyle Style(Aircraft a)=>trips.TryGetValue(a,out var trip)?trip.Style:RotorStyle.Auto;
        static readonly Dictionary<Aircraft,Trip> trips=new Dictionary<Aircraft,Trip>();
        static readonly List<Aircraft> finished=new List<Aircraft>();
        static readonly HashSet<Squad> checkedSeats=new HashSet<Squad>();
        static Control local;
        static float next;
        internal static bool Steering(Aircraft a)=>local!=null&&a&&local.Aircraft==a&&local.Team==VcsLink.Local;
        internal static bool Assigned(Aircraft a)=>a&&trips.TryGetValue(a,out var trip)&&!trip.Stopped;
        internal static bool Roping(Aircraft a)=>a&&trips.TryGetValue(a,out var trip)&&trip.Rope&&!trip.Stopped;
        internal static bool HoldingOverhead=>local!=null&&local.Holding;
        internal static bool Covering(Player player,Squad s,Aircraft a)=>
            a&&trips.TryGetValue(a,out var trip)&&trip.Overhead&&trip.Owner==player&&trip.Team==s&&
            (s.Mode==SquadMode.Paradropping||s.Mode==SquadMode.Ground);
        // Include passenger flights in the same separation rule as ordinary
        // NOInfantry sorties. An abandoned or paused route reserves no space.
        internal static bool OtherApproach(Aircraft a,Vector3 position)
        {
            foreach(var pair in trips)
            {
                var other=pair.Key;
                var t=pair.Value;
                if(!other||other==a||other.disabled||t.Stopped||other.NetworkHQ!=a.NetworkHQ)continue;
                var delta=t.Goal.ToLocalPosition()-position;
                if(delta.x*delta.x+delta.z*delta.z<100f*100f)return true;
            }
            return false;
        }
        internal static bool Supports(Aircraft a)=>a&&Transport.IsIbis(a.definition)&&
            a.autopilot is AutopilotHelo;
        internal static RotorShaft Rotor(Aircraft a)
        {
            // Part lookup also includes folded or detached hierarchy roots.
            if(a.partLookup!=null)
                foreach(var part in a.partLookup)
                    if(part&&!part.IsDetached()&&part.GetComponent<IEngine>() is RotorShaft rotor&&rotor)return rotor;
            return a.GetComponentInChildren<RotorShaft>(true);
        }
        internal static float Range(Unit carrier,GlobalPosition mark)
        {
            var delta=mark.ToLocalPosition()-carrier.transform.position;
            return Mathf.Sqrt(delta.x*delta.x+delta.z*delta.z);
        }

        static bool ClearSite(Aircraft a,GlobalPosition mark,out GlobalPosition site)
        {
            site=default;
            if(!AIAircraftPolicy.TryLandSurface(mark.ToLocalPosition(),a,out var p)||
               !AIAircraftPolicy.GroundFootprint(a,p)||!AIAircraftPolicy.SiteSafe(a,p))return false;
            site=p.ToGlobalPosition();return true;
        }

        static bool DoorsBusy(Aircraft a,Squad s)=>Squad.Live.Any(o=>o&&o!=s&&
            (o.F7PickupAircraft==a||o.CarrierId==s.CarrierId&&
            (o.Mode==SquadMode.Boarding||o.Mode==SquadMode.Deploying||o.Mode==SquadMode.Paradropping)));

        internal static string Assign(Player p,Squad s,Aircraft a,GlobalPosition mark,out bool accepted,bool rope=false,RotorStyle style=RotorStyle.Auto)
        {
            accepted=false;
            if(!SquadNet.Controls(p,a)||!VcsLink.Controls(p,s)||s.Mode!=SquadMode.Carried||
                s.CarrierId!=a.persistentID.Id)return "Only your own pilot can start this flight.";
            if(!Supports(a))return "Automatic pilot available in a UH-90 Ibis.";
            if(a.HasEjected()||a.rb==null||a.GetFuelLevel()<.12f)return "Pilot or fuel unavailable.";
            bool retask=trips.TryGetValue(a,out var old)&&old.Owner==p&&old.Team==s;
            if(old!=null&&(!retask||old.Direct&&!old.Stopped))return "Wait for the current stop to finish.";
            if(!retask&&!Transport.GroundSafe(a))return "Land and stop before starting a passenger flight.";
            if(DoorsBusy(a,s))
                return "Wait for the other passengers to clear the doors.";
            if(FieldCabin.BlocksTroopRamp(a))return FieldCabin.BlockedTroopRampMessage;
            GlobalPosition site;
            if(rope)
            {
                if(!TransportPolicy.FastRopeEnabled||Motorbikes.Is(s.Spec)||Stabo.Attached(a)!=null||
                    DoorRouting.Mask(a,DoorOperation.Rope)==0||VcsMedicalEvac.Assigned(s))
                    return "Fast rope unavailable for this flight.";
                if(InfantryManifest.Conflict(a,Insertion.Rope) is string conflict)return conflict;
                if(!AircraftLandingZones.Surface(mark,out site)||
                    !AIAircraftPolicy.GroundFootprint(a,site.ToLocalPosition(),true)||
                    !AIAircraftPolicy.SiteSafe(a,site.ToLocalPosition()))
                    return "Choose clear ground below the hover point.";
                if(a.IsLanded()&&Range(a,site)<28f)return "Choose a rope site clear of the departure point.";
            }
            else if(!ClearSite(a,mark,out site))return "Unsafe LZ. Choose level, clear land away from contacts.";
            float distance=Range(a,site);
            if(distance>60000f)return "Landing zone is beyond the transport's service area.";
            bool arrived=!rope&&distance<28f&&Transport.GroundSafe(a);
            if(!arrived&&AIAircraftPolicy.SiteReserved(a,site.ToLocalPosition()))
                return "Another aircraft is using this landing zone.";
            trips[a]=new Trip{Owner=p,Team=s,Aircraft=a,Style=style,Goal=site,
                Deadline=Time.time+Mathf.Max(150f,110f+distance/28f),Parked=arrived,Rope=rope,
                Status=arrived?"TOUCHDOWN":retask?"DIVERTING":"STARTING"};
            checkedSeats.Add(s);
            accepted=true;
            if(rope)return "Pilot confirmed. Automatic fast rope at the marked LZ.";
            return arrived?"At the LZ. Preparing to dismount.":"Pilot confirmed. Automatic landing and dismount.";
        }

        internal static bool Plan(Player p,Aircraft a,Squad s,out GlobalPosition point,out string status,out bool fly)
        {
            fly=false;point=default;status=null;
            if(!SquadNet.Controls(p,a))return false;
            if(!trips.ContainsKey(a)&&!checkedSeats.Contains(s)&&Supports(a)&&Transport.GroundSafe(a)&&
                VcsAirPolicy.PassengerGroundOrder(a,out var planned)&&!DoorsBusy(a,s))
            {
                checkedSeats.Add(s);
                var result=Assign(p,s,a,planned,out bool ok);
                if(!ok)
                {
                    TransportUI.NoticeFor(a,result);
                    trips[a]=new Trip{Owner=p,Team=s,Aircraft=a,Goal=planned,Stopped=true,Status="FLIGHT PAUSED"};
                }
            }
            if(!trips.TryGetValue(a,out var t)||t.Team!=s||t.Owner!=p)return false;
            point=t.Goal;status=t.Status;fly=!t.Stopped&&!t.Parked;
            return true;
        }

        internal static string RequestExit(Player p,Squad s,Aircraft a,byte intent,out bool accepted)
        {
            accepted=false;
            if(!a||!s||!SquadNet.Controls(p,a)||!VcsLink.Controls(p,s)||s.Mode!=SquadMode.Carried||
                s.CarrierId!=a.persistentID.Id||!a.rb||a.HasEjected())return "No passenger crew available.";
            trips.TryGetValue(a,out var t);
            if(t!=null&&(t.Team!=s||t.Owner!=p))return "A different crew has this aircraft.";
            if(intent==VcsJourney.Cancel)
            {
                if(t==null||!t.Direct)return "No stop requested.";
                if(t.Previous!=null&&!t.Previous.Stopped)
                {
                    var old=t.Previous;
                    old.Deadline=Time.time+Mathf.Max(150f,110f+Range(a,old.Goal)/28f);
                    old.ClearSince=old.Retry=old.CheckAt=0;old.Closest=float.PositiveInfinity;old.Status="RESUMING";
                    trips[a]=old;
                }
                else trips.Remove(a);
                accepted=true;
                return "Stop cancelled.";
            }
            if(intent==VcsJourney.Confirm)
            {
                if(t==null||!t.Direct||t.Stopped||t.Status!=(t.Rope?"READY TO ROPE":"READY TO EXIT")||
                    !Stable(t))return "Wait until the aircraft is steady and the doors are clear.";
                return Release(t,out accepted);
            }
            if(t!=null&&t.Direct&&!t.Stopped)return "The crew is already preparing for exit.";
            bool parked=Transport.GroundSafe(a),rope=intent==VcsJourney.Rope;
            if(DoorsBusy(a,s))return "Other passengers are using the doors.";
            if(rope&&(parked||!Plugin.FastRopeEnabled.Value||DoorRouting.Mask(a,DoorOperation.Rope)==0||
                Motorbikes.Is(s.Spec)))return "Fast rope requires a compatible helicopter in flight.";
            var site=a.transform.position.ToGlobalPosition();
            if(!parked)
            {
                if(!Supports(a)||t==null||t.Stopped||a.GetFuelLevel()<.09f)return "No available flight crew.";
                if(!VcsAirMission.NearbySite(a,rope,out site,t.Goal))
                    return "No clear exit nearby. Continue to the LZ or try again.";
            }
            if(FieldCabin.BlocksTroopRamp(a))return FieldCabin.BlockedTroopRampMessage;
            trips[a]=new Trip{Owner=p,Team=s,Aircraft=a,Previous=t,Goal=site,
                Deadline=Time.time+Mathf.Max(180f,120f+Range(a,site)/28f),Direct=true,Rope=rope,Parked=parked,
                Status=parked?"OPENING DOORS":rope?"MOVING TO HOVER":"LANDING HERE"};
            checkedSeats.Add(s);
            accepted=true;
            return parked?"Opening doors.":rope?"Preparing a low hover.":"Landing at the nearest clear site.";
        }

        static string Release(Trip t,out bool accepted)
        {
            var a=t.Aircraft;
            var result=VcsAirMission.ReleaseTeam(t.Team,a,t.Rope,out accepted);
            if(accepted)
            {
                AircraftLandingZones.RememberRelease(a);
                // CarrierId clears on reaching the ground. Keep only the
                // existing pilot/squad association through the hover so
                // a soldier switch or succession still works after exit.
                if(t.Rope){t.Overhead=true;t.Previous=null;t.Status="HOLDING HOVER";}
                else trips.Remove(a);
            }
            return result;
        }

        static bool Stable(Trip t)
        {
            var a=t.Aircraft;
            if(Range(a,t.Goal)>=(t.Rope?12f:28f)||!a.rb||Mathf.Abs(a.rb.linearVelocity.y)>.6f||
                Vector3.ProjectOnPlane(a.rb.linearVelocity,Vector3.up).sqrMagnitude>1)return false;
            return t.Rope?!a.IsLanded()&&a.radarAlt<TransportPolicy.FastRopeMaxHeight+2f&&
                Vector3.Angle(a.transform.up,Vector3.up)<=TransportPolicy.FastRopeMaxTilt:
                Transport.GroundSafe(a);
        }
        static void DirectStop(Trip t)
        {
            if(!Stable(t))
            {
                t.ClearSince=0;
                t.Status=t.Rope?"MOVING TO HOVER":"LANDING HERE";
                return;
            }
            if(t.ClearSince==0)t.ClearSince=Time.time;
            if(Time.time<t.Retry)return;
            t.Retry=Time.time+.15f;
            string error=VcsAirMission.ExitCheck(t.Team,t.Aircraft,t.Rope,out bool opening);
            t.Status=opening||Time.time-t.ClearSince<.65f?"OPENING DOORS":error!=null?"EXIT BLOCKED":
                t.Rope?"READY TO ROPE":"READY TO EXIT";
        }

        static void Abort(Trip t,string reason){t.Stopped=true;t.Status=reason;}
        static void Advance(Trip t)
        {
            var a=t.Aircraft;
            if(t.Stopped)return;
            if(a.HasEjected()||!t.Parked&&a.GetFuelLevel()<.07f){Abort(t,"PILOT / FUEL");return;}
            float remaining=VcsAirMission.ApproachRemaining(a,t.Goal);
            if(remaining<t.Closest-1f||t.Direct&&t.ClearSince>0f)
            {
                t.Closest=Mathf.Min(t.Closest,remaining);
                t.Deadline=Mathf.Max(t.Deadline,Time.time+35f);
            }
            if(t.Direct)
            {
                if(!t.Parked&&Time.time>t.Deadline&&t.ClearSince==0){Abort(t,"LZ TIMEOUT");return;}
                DirectStop(t);return;
            }
            if(Time.time>t.Deadline){Abort(t,"LZ TIMEOUT");return;}
            float range=Range(a,t.Goal);
            if(t.Rope)
            {
                // Planned insertions release automatically. Only a nearby
                // Shift+E stop waits for a second, explicit confirmation.
                t.Status="FAST ROPE";
                if(!Stable(t)){t.ClearSince=0;return;}
                if(t.ClearSince==0)t.ClearSince=Time.time;
                if(Time.time<t.Retry)return;
                t.Retry=Time.time+.2f;
                string error=VcsAirMission.ExitCheck(t.Team,a,true,out bool opening);
                if(opening||Time.time-t.ClearSince<.65f)return;
                bool released=false;
                if(error==null)Release(t,out released);
                if(!released)
                {
                    t.Status="ROPE BLOCKED";
                    if(Time.time-t.ClearSince>20f)Abort(t,"ROPE BLOCKED");
                }
                return;
            }
            if(range<240f&&Time.time>=t.CheckAt&&!Transport.GroundSafe(a))
            {
                t.CheckAt=Time.time+1.25f;
                if(!ClearSite(a,t.Goal,out _)){Abort(t,"LZ OBSTRUCTED");return;}
            }
            if(range>=28f||!Transport.GroundSafe(a)||Mathf.Abs(a.rb.linearVelocity.y)>.6f||
                Vector3.ProjectOnPlane(a.rb.linearVelocity,Vector3.up).sqrMagnitude>1)
            {
                t.ClearSince=0;
                t.Status=a.IsLanded()?"LIFTING":range<45f?"LANDING":range<230f?"APPROACH":"IN TRANSIT";
                return;
            }
            if(t.ClearSince==0)t.ClearSince=Time.time;
            if(Time.time-t.ClearSince<.8f){t.Status="TOUCHDOWN";return;}
            if(Time.time<t.Retry)return;
            t.Retry=Time.time+1f;
            var result=VcsOrders.AirExitRequest(t.Team,a);
            t.Status=result.Accepted>0?"DISEMBARK":"RAMP BLOCKED";
            if(result.Accepted==0&&Time.time-t.ClearSince>20f)Abort(t,"RAMP BLOCKED");
            if(result.Accepted>0)AircraftLandingZones.RememberRelease(a);
        }

        internal static void ServerTick()
        {
            if(Time.time<next)return;
            next=Time.time+.1f;
            finished.Clear();
            foreach(var pair in trips)
            {
                var t=pair.Value;
                if(!t.Team||!t.Aircraft||t.Aircraft.disabled||t.Aircraft.HasEjected()||
                   !SquadNet.Controls(t.Owner,t.Aircraft)||!VcsLink.Controls(t.Owner,t.Team))
                {finished.Add(pair.Key);continue;}
                if(t.Overhead)
                {
                    if(!Covering(t.Owner,t.Team,t.Aircraft))finished.Add(pair.Key);
                    continue;
                }
                if(t.Team.Mode!=SquadMode.Carried||t.Team.CarrierId!=t.Aircraft.persistentID.Id)
                {finished.Add(pair.Key);continue;}
                Advance(t);
            }
            foreach(var a in finished)trips.Remove(a);
            checkedSeats.RemoveWhere(s=>!s||s.Mode!=SquadMode.Carried);
        }

        internal static void Clear()
        {
            Stop();trips.Clear();finished.Clear();checkedSeats.Clear();next=0;
        }
        internal static void Stop()
        {
            var previous=local;local=null;
            if(previous!=null)previous.Restore();
        }

        internal static void EndObservation()
        {
            // After a rope insertion the player is still the Ibis pilot.
            // Hold the helicopter steady until they return to the cockpit.
            if(local!=null&&!local.Holding)Stop();
        }

        internal static void Follow(Squad s,Aircraft a,GlobalPosition mark,bool rope,RotorStyle style)
        {
            if(!s||s!=VcsLink.Local||s.Mode!=SquadMode.Carried||!a||a.disabled||a.HasEjected()||
                !GameManager.IsLocalAircraft(a)||!a.LocalSim||a.persistentID.Id!=s.CarrierId||!Supports(a))return;
            if(local!=null&&(local.Aircraft!=a||local.Team!=s))Stop();
            if(local==null)local=new Control(a,s);
            local.Route(mark,rope,style);
        }
        internal static void Update()
        {
            if(local==null)return;
            if(!local.Team||local.Team!=VcsLink.Local||!local.Aircraft||local.Aircraft.disabled||
                !local.Holding&&(local.Team.Mode!=SquadMode.Carried||local.Team.CarrierId!=local.Aircraft.persistentID.Id)||
                !GameManager.IsLocalAircraft(local.Aircraft)||local.Aircraft.HasEjected())Stop();
            else if(local.Holding&&local.Aircraft.GetFuelLevel()<.07f)
            {
                Stop();VcsLink.Release();Vcs.Notify("Low fuel. Helicopter controls returned.");
            }
        }

        sealed class Control
        {
            internal readonly Aircraft Aircraft;
            internal readonly Squad Team;
            readonly RotorShaft shaft;
            readonly bool assist,hover;
            GlobalPosition start;
            float began;
            bool airborne,configured,started,rope;
            internal bool Holding=>rope&&Team&&Team.Mode!=SquadMode.Carried&&
                (Team.Mode==SquadMode.Paradropping||Team.Mode==SquadMode.Ground);
            GlobalPosition goal;
            VcsPilotRide flight;
            PilotPlayerState playerState;
            public Control(Aircraft a,Squad s)
            {
                Aircraft=a;Team=s;
                assist=a.flightAssist;hover=a.GetControlsFilter().IsAutoHoverEnabled();
                shaft=Rotor(a);
                start=a.transform.position.ToGlobalPosition();began=Time.time;
                airborne=!a.IsLanded()&&a.radarAlt>18;
            }
            RotorStyle approachStyle;
            public void Route(GlobalPosition mark,bool byRope,RotorStyle style)
            {
                if(configured&&approachStyle==style&&rope==byRope&&(mark-goal).sqrMagnitude<.01f)return;
                if(configured&&Aircraft.IsLanded())
                {airborne=false;start=Aircraft.transform.position.ToGlobalPosition();began=Time.time;}
                goal=mark;rope=byRope;approachStyle=style;flight=null;configured=true;
            }
            public void Restore()
            {
                if(!Aircraft||Aircraft.disabled||!Aircraft.LocalSim||!GameManager.IsLocalAircraft(Aircraft))return;
                var inputs=Aircraft.GetInputs();
                if(inputs==null)return;
                inputs.roll=inputs.yaw=inputs.pitch=0;
                if(Aircraft.IsLanded()){inputs.brake=1;inputs.throttle=0;}
                else inputs.brake=0;
                if(Aircraft.flightAssist!=assist)Aircraft.SetFlightAssist(assist);
                Aircraft.GetControlsFilter()?.SetAutoHover(hover&&!Aircraft.IsLanded());
                if(playerState!=null)
                {
                    float axis=PlayerSettings.invertCollective?1f-inputs.throttle:inputs.throttle;
                    F.Set(playerState,"simulatedThrottle",PlayerSettings.throttleUseNegative?axis*2-1:axis);
                }
            }
            public void Drive(Pilot pilot,PilotPlayerState state)
            {
                playerState=state;
                var a=Aircraft;
                var controls=a.GetInputs();
                if(!started)
                {
                    started=true;
                    if(!a.Ignition&&a.IsLanded())a.CmdToggleIgnition();
                    // This is the first collective input even if the user
                    // joined from a cold cockpit. Wake the native boot display.
                    if(!F.Get<bool>(state,"hasUsedThrottle"))
                    {
                        F.Set(state,"hasUsedThrottle",true);
                        F.Get<Action<bool>>(state,"OnFirstThrottleUse")?.Invoke(true);
                    }
                }
                // Native helicopter start sequence without the AI state's
                // automatic ejection or pilot replacement.
                if(!airborne&&a.radarAlt<20f)
                {
                    if(Time.time-began>46f)throw new InvalidOperationException("The helicopter could not lift off.");
                    controls.brake=1;
                    if(a.radarAlt>1f&&!a.IsLanded())
                    {
                        if(!a.GetControlsFilter().IsAutoHoverEnabled())a.GetControlsFilter().SetAutoHover(true);
                        if(a.flightAssist)a.SetFlightAssist(false);
                        a.autopilot.Hover(start,45f,a.transform.forward);
                    }
                    else
                    {
                        controls.roll=controls.yaw=controls.pitch=0;
                        if(!a.flightAssist)a.SetFlightAssist(true);
                        bool ready=a.Ignition&&shaft&&shaft.GetRPM()>=shaft.GetMaxRPM()*.9f;
                        controls.throttle=ready?Mathf.Lerp(controls.throttle,Mathf.Clamp01(.5f-(a.rb.linearVelocity.y-6f)*.1f),Time.fixedDeltaTime):.05f;
                        a.FilterInputs();
                    }
                    return;
                }
                airborne=true;
                if(flight==null)
                {
                    var plan=new InfantrySortiePlan{ArrivalStyle=approachStyle,Goal=goal,Site=goal,Authored=true,Method=rope?Insertion.Rope:Insertion.Ground};
                    var approach=new InfantryTransportPilotState(plan){PassengerAutopilot=true};
                    flight=VcsPilotRide.Attach(approach,pilot);
                    approach.EnterState(pilot);
                }
                // Only fly the shared approach. The host checks touchdown and
                // deploys this team. Do not execute AI crew or exit transitions.
                flight.RideFly(a.transform.position.ToGlobalPosition());
            }
        }

        [HarmonyPatch(typeof(PilotPlayerState),nameof(PilotPlayerState.FixedUpdateState))]
        static class PassengerPilot
        {
            static bool Prefix(PilotPlayerState __instance,Pilot __0)
            {
                if(local==null||!__0||__0.aircraft!=local.Aircraft||!local.Aircraft||
                    local.Aircraft.disabled||!local.Aircraft.LocalSim||local.Team!=VcsLink.Local||
                    !local.Team||local.Team.Mode!=SquadMode.Carried&&!local.Holding)return true;
                try{local.Drive(__0,__instance);return false;}
                catch(Exception error)
                {
                    Plugin.Log.LogWarning("Passenger flight stopped: "+error);
                    Stop();VcsLink.Release();Vcs.Notify("Flight interrupted. Pilot controls returned.");
                    return true;
                }
            }
        }
    }

    internal static partial class VcsAirPolicy
    {
        internal static bool PassengerGroundOrder(Aircraft carrier,out GlobalPosition point)
        {
            point=default;
            var order=Pending(carrier);
            if(order==null||order.Mode!=EditorInsertion.Automatic&&order.Mode!=EditorInsertion.Ground)return false;
            point=order.Point;return true;
        }
    }
}

