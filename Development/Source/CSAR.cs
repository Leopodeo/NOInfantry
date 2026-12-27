using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class CSAR
    {
        internal sealed class Passenger
        {
            internal PilotDismounted Pilot;internal Aircraft Carrier;internal int Seat;
            internal byte Phase;internal float FootOffset;internal float Since;internal GlobalPosition Return;
            internal int Portal;internal readonly PilotWalking Walk=new PilotWalking();
            internal RampSurface Ramp;
            internal Squad ExternalTeam;
            internal GlobalPosition ExternalStart, ExternalLanding;
            internal LineRenderer ExternalCable;
        }
        // Native pilot visuals sit lower than our custom soldier models. Lift
        // the whole rescued pilot only while inside the cabin, rather than
        // changing the shared seat positions or the outside walking collider.
        private const float RescuedPilotSeatLift=.30f;
        private static Vector3 PilotSeat(Aircraft a,int seat)
        {return a.transform.TransformPoint(Cabin.Seat(a,seat)+Vector3.up*RescuedPilotSeatLift);}
        private static readonly Dictionary<uint,Passenger> passengers=new Dictionary<uint,Passenger>();
        private static readonly HashSet<uint> completing=new HashSet<uint>();
        internal static bool CompleteFieldRescue(Squad squad,PilotDismounted pilot)
        {
            if(!Plugin.CSAREnabled.Value||!SFRescue.Capable(squad)||!squad.Server||!squad.AutoRescue||!squad.FieldRescueCredit||squad.Mode!=SquadMode.Ground||squad.Vehicle.disabled||squad.AliveCount==0||
                pilot==null||!pilot.IsServer||pilot.disabled||pilot.IsOnEjectionRail||pilot.IsSlung()||pilot.HQ.Value==null||pilot.HQ.Value!=squad.Vehicle.HQ.Value||
                F.Get<bool>(pilot,"captured")||F.Get<float>(pilot,"hitPoints")<=0||Controlled(pilot)||MessageManager.i==null||!(pilot.HQ.Value is FactionHQ)||!((FactionHQ)pilot.HQ.Value).IsServer)return false;
            if((pilot.transform.position-squad.transform.position).sqrMagnitude>16f)return false;
            Vector3 ground;float height;
            // The pilot being rescued is the walk-query owner: its own capsule
            // must not count as a wall blocking arrival at that same pilot.
            if(!TryGround(pilot,null,out ground,out height)||!WalkSurface.Segment(squad.transform.position,ground-Vector3.up*height,pilot,null))return false;
            uint id=pilot.persistentID.Id;if(!completing.Add(id))return false;
            try
            {
                var player=squad.RescueController;
                if(player!=null&&player.HQ!=pilot.HQ.Value)player=null;
                Unit captor=squad.Vehicle;
                // Native Capture credits the aircraft's player when one exists.
                // Ground/spectator commanders use the native reward API below.
                if(player!=null&&player.Aircraft!=null&&!player.Aircraft.disabled&&player.Aircraft.HQ.Value==pilot.HQ.Value&&player.Aircraft.Player==player)captor=player.Aircraft;
                pilot.Capture(captor);
                if(player!=null&&!(captor is Aircraft))((FactionHQ)pilot.HQ.Value).ReportRescuePilotsAction(player,pilot);
                InfantryDiagnostics.Event("csar_field_rescue",squad,"pilot="+id+" player="+(player!=null));
                TransportUI.Notice(squad.Spec.Name+": pilot rescued in the field.");SquadNet.Dirty=true;return true;
            }
            catch(Exception e)
            {
                Plugin.Log.LogError("Field rescue completion failed for pilot "+id+": "+e);
                // Native Capture sets captured before rewards/messages. Never
                // retry a partially completed native reward and duplicate credit.
                return pilot==null||pilot.disabled||F.Get<bool>(pilot,"captured");
            }
            finally{completing.Remove(id);}
        }
        internal static int PassengerCount=>passengers.Count;
        internal static IEnumerable<Passenger> Passengers{get{return passengers.Values;}}
        internal static bool Controlled(PilotDismounted pilot){return pilot!=null&&passengers.ContainsKey(pilot.persistentID.Id);}
        internal static int Count(Aircraft a,bool aboard=false){return passengers.Values.Count(p=>p.Pilot!=null&&!p.Pilot.disabled&&p.Carrier==a&&p.Phase!=4&&(!aboard||p.Phase==3));}

        // The game uses Capture both for passive proximity and for explicit
        // winch recovery. Only the latter should bypass the CSAR handover.
        // Keep the stock joint, winch, message and server-side player credit.
        [HarmonyPatch(typeof(SlingloadHook),"RescuePilot")]
        private static class WinchRescue
        {
            private static bool Prefix(SlingloadHook __instance, Aircraft ___aircraft,
                PilotDismounted __0, out uint? __state)
            {
                __state=null;
                var pilot=__0;
                if(pilot==null||___aircraft==null)return false;
                if(!Plugin.CSAREnabled.Value||pilot.HQ.Value!=___aircraft.HQ.Value)return true;
                if(!___aircraft.IsServer||___aircraft.disabled||!pilot.IsServer||pilot.disabled||
                    pilot.HQ.Value==null||pilot.IsOnEjectionRail||Controlled(pilot)||
                    !pilot.IsSlung()||__instance.GetSuspendedUnit()!=pilot||
                    F.Get<bool>(pilot,"captured")||F.Get<float>(pilot,"hitPoints")<=0||
                    MessageManager.i==null)return false;
                uint id=pilot.persistentID.Id;
                if(!completing.Add(id))return false;
                __state=id;
                return true;
            }

            private static void Finalizer(uint? __state)
            {
                // Native Capture destroys the pilot. Release by saved ID even
                // when another plugin has interrupted the callback.
                if(__state.HasValue)completing.Remove(__state.Value);
            }
        }

        // A passenger walking up a ramp, seated, or already on STABO belongs
        // to that transport until released. Never give it a second carrier.
        [HarmonyPatch(typeof(Aircraft),"SetSlingLoadAttachment")]
        private static class PassengerHookGuard
        {
            private static bool Prefix(Unit __0,SlingloadHook.DeployState __1)
            {
                return !(__0 is PilotDismounted pilot)||
                    (__1!=SlingloadHook.DeployState.Connected&&__1!=SlingloadHook.DeployState.RescuePilot)||
                    !Controlled(pilot);
            }
        }

        internal static bool CanCapture(PilotDismounted pilot,Unit unit)
        {
            if(completing.Contains(pilot.persistentID.Id))return true;
            // Enemy capture is unchanged. Friendly automatic proximity rescue
            // must wait for boarding and safe delivery instead of deleting a pilot.
            return !Plugin.CSAREnabled.Value||unit==null||pilot.HQ.Value!=unit.HQ.Value;
        }
        internal static int Begin(Aircraft a,PilotDismounted requested=null,bool requireEscort=true)
        {
            if(!Plugin.CSAREnabled.Value||!a.IsServer||!Transport.GroundSafe(a)||DoorRouting.Options(a,DoorOperation.Pickup).Length==0)return 0;int started=0;
            foreach(var pilot in UnityEngine.Object.FindObjectsOfType<PilotDismounted>().OrderBy(p=>(p.transform.position-a.transform.position).sqrMagnitude))
            {
                if(requested!=null&&pilot!=requested||requireEscort&&!SFRescue.Ready(pilot,a))continue;
                if(pilot.disabled||pilot.IsSlung()||Controlled(pilot)||pilot.HQ.Value!=a.HQ.Value||pilot.IsOnEjectionRail||F.Get<bool>(pilot,"captured")||F.Get<float>(pilot,"hitPoints")<=0)continue;
                if((pilot.transform.position-a.transform.position).sqrMagnitude>Plugin.PickupRadius.Value*Plugin.PickupRadius.Value)continue;
                if(Transport.SeatsUsed(a)>=CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a)))break;
                Vector3 ground;float offset;if(!TryGround(pilot,a,out ground,out offset))continue;
                int seat=Transport.FindFreeSeats(a,1,null);if(seat<0)continue;
                int portal=DoorRouting.Nearest(a,DoorOperation.Pickup,ground,pilot);if(portal==99)continue;
                var record=new Passenger{Pilot=pilot,Carrier=a,Seat=seat,Portal=portal,Since=Time.time,Return=ground.ToGlobalPosition(),FootOffset=offset};
                passengers[pilot.persistentID.Id]=record;if(pilot.GetComponent<CSARPilotPose>()==null)pilot.gameObject.AddComponent<CSARPilotPose>();pilot.NetworkisKinematic=true;pilot.rb.isKinematic=true;pilot.rb.useGravity=false;
                Move(pilot,ground,Time.deltaTime);Pose(pilot,"Running");DoorRouting.Open(a,portal);started++;
            }
            return started;
        }
        private static void Pose(PilotDismounted pilot,string name)
        {
            var type=typeof(PilotDismounted).GetNestedType("PilotState");
            string value=Enum.GetNames(type).FirstOrDefault(n=>n.IndexOf(name,StringComparison.OrdinalIgnoreCase)>=0)??"landing";
            if(value!=null)AccessTools.Method(typeof(PilotDismounted),"SetPilotState").Invoke(pilot,new[]{Enum.Parse(type,value)});
        }
        internal static void Tick()
        {
            if(passengers.Count==0)return;
            foreach(var p in passengers.Values.ToArray())
            {
                var pilot=p.Pilot;var a=p.Carrier;
                if(pilot==null||pilot.disabled){Remove(p);continue;}
                if(p.Phase==4)
                {
                    if(pilot.IsServer && (p.ExternalTeam==null || p.ExternalTeam.Vehicle.disabled))
                    {
                        if(a!=null && !a.disabled && Transport.GroundSafe(a) && TryGround(pilot,a,out _,out _)) Restore(p);
                        else AccessTools.Method(typeof(PilotDismounted),"KillPilot").Invoke(pilot,null);
                        Remove(p);
                    }
                    else if(a!=null&&!a.disabled)DrawExternalCable(p);
                    continue;
                }
                if(a==null||a.disabled)
                {if(pilot.IsServer){if(p.Phase>=2)AccessTools.Method(typeof(PilotDismounted),"KillPilot").Invoke(pilot,null);else Restore(p);}Remove(p);continue;}
                if(!pilot.IsServer){if(p.Phase==3)pilot.transform.position=PilotSeat(a,p.Seat);continue;}
                if(p.Phase==3)
                {
                    pilot.transform.SetPositionAndRotation(PilotSeat(a,p.Seat),a.transform.rotation*Quaternion.Euler(0,Cabin.SeatYaw(a,p.Seat),0));
                    F.Set(pilot,"speed",0f);Pose(pilot,"Sitting");pilot.SetCollidable(false);
                    continue; // Landing alone never delivers a rescued pilot.
                }
                if(p.Phase>=7){DropoffTick(p);continue;}
                if(!Transport.GroundSafe(a)||Time.time-p.Since>180f){Restore(p);Remove(p);continue;}
                Vector3 entry,exit,step;
                if(!Geometry(p,out entry,out exit,out step))continue;
                DoorRouting.Open(a,p.Portal);
                var local=a.transform.InverseTransformPoint(pilot.transform.position);var aft=a.transform.InverseTransformPoint(exit);
                Vector3 target;
                if(p.Phase==0)
                {
                    // Ramp arrivals go around the hull; side arrivals approach
                    // from outside their chosen, permitted doorway.
                    if(p.Portal==0&&local.z>aft.z-.6f&&Mathf.Abs(local.x)>Cabin.For(a).HalfWidth)
                        target=a.transform.TransformPoint(new Vector3(Mathf.Sign(local.x)*(Cabin.For(a).HalfWidth+1.5f),local.y,aft.z-1.5f));
                    else if(p.Portal!=0&&local.x*p.Portal<Cabin.For(a).HalfWidth+.7f&&Mathf.Abs(local.z-aft.z)>2f)
                        target=a.transform.TransformPoint(new Vector3(p.Portal*(Cabin.For(a).HalfWidth+1.2f),local.y,local.z));
                    else target=step+Vector3.up*p.FootOffset;
                    var remaining=pilot.transform.position-target;remaining.y=0;
                    if(remaining.magnitude<.3f)
                    {
                        // A flank waypoint is not the doorway. Only begin the
                        // stair/cabin segment after reaching the actual foot.
                        var toStep=pilot.transform.position-step;toStep.y=0;
                        if(toStep.sqrMagnitude<.16f){p.Phase=1;p.Walk.Clear();}
                        continue;
                    }
                }
                else if(p.Phase==1){if(!DoorRouting.Ready(a,p.Portal))continue;pilot.SetCollidable(false);target=exit+Vector3.up*p.FootOffset;if(Vector3.Distance(pilot.transform.position,target)<.12f){p.Phase=2;continue;}}
                else if(p.Phase==2){target=entry+Vector3.up*p.FootOffset;if(Vector3.Distance(pilot.transform.position,target)<.12f){p.Phase=5;continue;}}
                else if(p.Phase==5){target=Cabin.Aisle(PilotSeat(a,p.Seat),entry,a.transform.right);if(Vector3.Distance(pilot.transform.position,target)<.12f){p.Phase=6;continue;}}
                else{target=PilotSeat(a,p.Seat);if(Vector3.Distance(pilot.transform.position,target)<.06f){p.Phase=3;p.Since=Time.time;RescuedPilotCargo.Sync(p);continue;}}
                Vector3 next;
                if(p.Phase==0)
                {
                    if(!p.Walk.Step(pilot,a,pilot.transform.position-Vector3.up*p.FootOffset,target-Vector3.up*p.FootOffset,DeploymentTempo.Walking,Time.deltaTime,out next))
                    {WalkPose(pilot,0);continue;}
                    next+=Vector3.up*p.FootOffset;
                }
                else next=Vector3.MoveTowards(pilot.transform.position,target,DeploymentTempo.Walking*Time.deltaTime);
                Move(pilot,next,Time.deltaTime);
            }
        }
        private static bool Geometry(Passenger p,out Vector3 entry,out Vector3 exit,out Vector3 step)
        {
            step=Vector3.zero;
            if(!DoorRouting.Geometry(p.Carrier,p.Portal,true,out entry,out exit,out step,p.Pilot))return false;
            if(p.Portal==0)
            {
                if(p.Ramp==null)p.Ramp=RampSurface.For(p.Carrier);
                Vector3 edge;if(p.Ramp!=null&&p.Ramp.TryExit(entry,exit,out edge))exit=edge;
                Transport.HoldDeploymentDoors(Dismount.RampDoors(p.Carrier));
            }
            return true;
        }
        internal static bool TryGround(PilotDismounted pilot,Aircraft carrier,out Vector3 root,out float offset)
        {
            var collider=F.Get<Collider>(pilot,"pilotCollider");
            offset=collider!=null&&collider.enabled?Mathf.Clamp(pilot.transform.position.y-collider.bounds.min.y,0,2.2f):0;
            var feet=pilot.transform.position-Vector3.up*offset;Vector3 floor;
            bool found=WalkSurface.GroundNear(feet,pilot,carrier,0,.6f,1.2f,out floor);
            root=floor+Vector3.up*offset;return found;
        }
        internal static void WalkPose(PilotDismounted pilot,float speed)
        {
            pilot.speed=speed;var pose=pilot.GetComponent<CSARPilotPose>()??pilot.gameObject.AddComponent<CSARPilotPose>();pose.WalkSpeed=speed;
        }
        internal static void Move(PilotDismounted pilot,Vector3 next,float dt)
        {
            var travel=next-pilot.transform.position;travel.y=0;
            if(travel.sqrMagnitude>.000001f)pilot.transform.rotation=Quaternion.RotateTowards(pilot.transform.rotation,Quaternion.LookRotation(travel),180*dt);
            pilot.rb.position=next;pilot.transform.position=next;Pose(pilot,"landing");WalkPose(pilot,travel.magnitude/Mathf.Max(.001f,dt));
        }
        private static void Remove(Passenger p){if(p.ExternalCable!=null)UnityEngine.Object.Destroy(p.ExternalCable.gameObject);if(p.Phase!=4)CargoSelectionRefresh.Request(p.Carrier);p.Walk.Clear();if(!ReferenceEquals(p.Pilot,null))passengers.Remove(p.Pilot.persistentID.Id);}
        private static void Restore(Passenger p)
        {
            if(p.Pilot==null)return;
            Vector3 root;float offset;var position=p.Phase<=1&&TryGround(p.Pilot,p.Carrier,out root,out offset)?root:p.Return.ToLocalPosition();
            p.Pilot.rb.position=position;p.Pilot.transform.position=position;p.Pilot.NetworkisKinematic=false;p.Pilot.rb.isKinematic=false;p.Pilot.rb.useGravity=true;p.Pilot.SetCollidable(true);WalkPose(p.Pilot,0);Pose(p.Pilot,"Standing");
        }
        private sealed class Handover {internal Airbase Base;internal GlobalPosition Parked;internal float Until;}
        private static readonly Dictionary<Aircraft,Handover> handovers=new Dictionary<Aircraft,Handover>();
        internal static void ResetHandover(){handovers.Clear();}
        internal static bool FriendlyBase(Aircraft a)
        {
            if(a==null||a.disabled||a.rb==null)return false;
            var baseAt=UnityEngine.Object.FindObjectsOfType<Airbase>().FirstOrDefault(b=>!b.disabled&&b.CurrentHQ==a.HQ.Value&&new Vector2((b.center==null?b.transform.position:b.center.position).x-a.transform.position.x,(b.center==null?b.transform.position:b.center.position).z-a.transform.position.z).magnitude<=b.GetRadius());
            if(baseAt==null){handovers.Remove(a);return false;}
            if(Transport.GroundSafe(a)){handovers[a]=new Handover{Base=baseAt,Parked=a.transform.position.ToGlobalPosition(),Until=Time.time+120};return true;}
            Handover h;
            // A brief speed/radar-altitude bounce while unloading one pilot
            // cannot invalidate the other passengers' parked handover.
            return handovers.TryGetValue(a,out h)&&h.Base==baseAt&&Time.time<h.Until&&Vector3.Distance(a.transform.position,h.Parked.ToLocalPosition())<.6f&&a.rb.velocity.sqrMagnitude<1f;
        }
        internal static string Unload(Aircraft a,uint id)
        {
            Passenger p;if(!passengers.TryGetValue(id,out p)||p.Carrier!=a||p.Phase!=3)return "That pilot is no longer aboard.";
            if(!a.IsServer||!FriendlyBase(a)){InfantryDiagnostics.Event("csar_handover_refused",null,"carrier="+a.persistentID.Id+" pilot="+id+" groundSafe="+Transport.GroundSafe(a)+" radarAlt="+F.Get<float>(a,"radarAlt")+" velocity="+a.rb.velocity+" passengers="+Count(a,true));return "Land at a friendly base before dropping off rescued pilots.";}
            int portal=DoorRouting.Nearest(a,DoorOperation.Ground,PilotSeat(a,p.Seat),p.Pilot);
            if(portal==99)return "No permitted doorway has a safe ground handover position.";
            p.Portal=portal;p.Phase=7;p.Since=Time.time;p.Walk.Clear();DoorRouting.Open(a,portal);return "CSAR: pilot walking out for base handover. Remain landed.";
        }
        internal static string Dropoff(Aircraft a)
        {
            if(!FriendlyBase(a))return "Land at a friendly base before dropping off rescued pilots.";
            var external=Stabo.Attached(a);
            string externalNotice=external!=null&&ExternalCount(a)>0?Stabo.SetDown(external,a,true):null;
            int count=0;foreach(var p in passengers.Values.ToArray())if(p.Carrier==a&&p.Phase==3){Unload(a,p.Pilot.persistentID.Id);if(p.Phase==7)count++;}
            if(externalNotice!=null)return count>0?externalNotice+" "+count+" cabin pilot(s) are also disembarking.":externalNotice;
            return count+" rescued pilot(s) ordered to disembark for handover.";
        }
        private static void DropoffTick(Passenger p)
        {
            var a=p.Carrier;var pilot=p.Pilot;
            if(!FriendlyBase(a)||Time.time-p.Since>90){p.Phase=3;WalkPose(pilot,0);return;}
            Vector3 entry,exit,step;if(!Geometry(p,out entry,out exit,out step))return;
            DoorRouting.Open(a,p.Portal);if(!DoorRouting.Ready(a,p.Portal))return;
            Vector3 target;
            if(p.Phase==7)target=Cabin.Aisle(PilotSeat(a,p.Seat),entry,a.transform.right)+Vector3.up*p.FootOffset;
            else if(p.Phase==8)target=entry+Vector3.up*p.FootOffset;
            else if(p.Phase==9)target=exit+Vector3.up*p.FootOffset;
            else target=step+Vector3.up*p.FootOffset;
            if(Vector3.Distance(pilot.transform.position,target)>.12f){Move(pilot,Vector3.MoveTowards(pilot.transform.position,target,DeploymentTempo.Walking*Time.deltaTime),Time.deltaTime);return;}
            if(p.Phase<10){p.Phase++;return;}
            if(MessageManager.i==null)return;
            if(CompleteBaseHandover(p,a))TransportUI.NoticeFor(a,"Rescued pilot handed over to the base.");
            else p.Phase=3;
        }
        private static bool CompleteBaseHandover(Passenger passenger, Aircraft aircraft)
        {
            var pilot=passenger.Pilot;
            uint id=pilot.persistentID.Id;
            if(!completing.Add(id))return false;
            try { pilot.Capture(aircraft); }
            catch(Exception error)
            {
                Plugin.Log.LogError("CSAR handover failed for pilot "+id+": "+error);
                if(!pilot.disabled&&!F.Get<bool>(pilot,"captured"))return false;
            }
            finally { completing.Remove(id); }
            if(!pilot.disabled&&!F.Get<bool>(pilot,"captured"))return false;
            Remove(passenger);
            return true;
        }

        internal static int ExternalCount(Aircraft aircraft) =>
            passengers.Values.Count(p=>p.Carrier==aircraft&&p.Phase==4&&p.Pilot!=null&&!p.Pilot.disabled);

        internal static void StaboAttach(Squad squad, Aircraft aircraft, PilotDismounted pilot, float footOffset)
        {
            var point=pilot.transform.position.ToGlobalPosition();
            var passenger=new Passenger {
                Pilot=pilot, Carrier=aircraft, Phase=4, ExternalTeam=squad, FootOffset=footOffset,
                ExternalStart=point, Return=point
            };
            passengers.Add(pilot.persistentID.Id,passenger);
            pilot.NetworkisKinematic=true;
            pilot.rb.isKinematic=true;
            pilot.rb.useGravity=false;
            pilot.SetCollidable(false);
            Pose(pilot,"landing");
            WalkPose(pilot,0f);
        }

        private static Vector3 EscortOffset(int index)
        {
            float side=index%2==0?-1:1;
            return new Vector3(side*(1.6f+index/2*.65f),0,1.35f);
        }

        internal static bool StaboPlanLanding(Squad squad,Aircraft aircraft,Vector3 center,Quaternion facing)
        {
            int index=0;
            foreach(var p in passengers.Values)
            {
                if(p.ExternalTeam!=squad||p.Pilot==null||p.Pilot.disabled)continue;
                var end=center+facing*(EscortOffset(index++)+Vector3.forward*3f)+Vector3.up*p.FootOffset;
                if(!WalkSurface.GroundNear(end,p.Pilot,aircraft,p.FootOffset,1.5f,2.5f,out var ground)||
                    !WalkSurface.Free(ground-Vector3.up*p.FootOffset,p.Pilot,null))return false;
                p.ExternalLanding=ground.ToGlobalPosition();
            }
            return true;
        }

        private static void DrawExternalCable(Passenger passenger)
        {
            if(passenger.ExternalCable==null)passenger.ExternalCable=Stabo.Cable(passenger.Pilot.transform);
            if(passenger.ExternalCable==null)return;
            passenger.ExternalCable.SetPosition(0,Stabo.LoadPoint(passenger.Carrier));
            passenger.ExternalCable.SetPosition(1,passenger.Pilot.transform.position+
                Vector3.up*(1.25f-passenger.FootOffset)-passenger.Pilot.transform.forward*.14f);
        }

        internal static void StaboLower(Squad squad)
        {
            foreach(var p in passengers.Values)
                if(p.ExternalTeam==squad&&p.Pilot!=null) p.ExternalStart=p.Pilot.transform.position.ToGlobalPosition();
        }

        internal static void StaboFollow(Squad squad, Aircraft aircraft, StaboFlight state)
        {
            int index=0;
            var facing=squad.transform.rotation;
            float blend=Mathf.SmoothStep(0,1,state.Progress);
            foreach(var p in passengers.Values)
            {
                if(p.ExternalTeam!=squad||p.Pilot==null||p.Pilot.disabled)continue;
                var target=squad.transform.position+facing*EscortOffset(index++);
                target.y+=p.FootOffset;
                if(state.Phase==StaboFlight.Stage.Lifting)target=Vector3.Lerp(p.ExternalStart.ToLocalPosition(),target,blend);
                if(state.Phase==StaboFlight.Stage.Lowering)
                    target=Vector3.Lerp(p.ExternalStart.ToLocalPosition(),p.ExternalLanding.ToLocalPosition(),blend);
                p.Pilot.rb.position=target;
                p.Pilot.transform.SetPositionAndRotation(target,facing);
            }
        }

        internal static int StaboReleased(Squad squad, Aircraft aircraft, bool handover, Vector3 center, bool abort=false)
        {
            int credit=0;
            foreach(var p in passengers.Values.Where(p=>p.ExternalTeam==squad).ToArray())
            {
                var pilot=p.Pilot;
                if(pilot==null||pilot.disabled){Remove(p);continue;}
                var feet=abort?p.Return.ToLocalPosition():pilot.transform.position;
                if(!abort&&WalkSurface.GroundNear(feet,pilot,aircraft,p.FootOffset,1,2.5f,out var ground))feet=ground;
                p.Return=feet.ToGlobalPosition();
                Restore(p);
                if(handover&&MessageManager.i!=null&&CompleteBaseHandover(p,aircraft)){credit++;continue;}
                Remove(p);
                SFRescue.RejoinEscort(squad,pilot,p.FootOffset,center);
            }
            Transport.UpdateMasses();
            return credit;
        }

        internal static void StaboCrash(Squad squad, Aircraft aircraft)
        {
            foreach(var p in passengers.Values.Where(p=>p.ExternalTeam==squad).ToArray())
            {
                if(p.Pilot!=null&&!p.Pilot.disabled)
                {
                    if(WalkSurface.GroundNear(p.Pilot.transform.position,p.Pilot,aircraft,p.FootOffset,1f,2f,out var ground))
                    {p.Return=ground.ToGlobalPosition();Restore(p);}
                    else AccessTools.Method(typeof(PilotDismounted),"KillPilot").Invoke(p.Pilot,null);
                }
                Remove(p);
            }
        }

        internal static void ClearExternal()
        {
            foreach(var p in passengers.Values.Where(p=>p.Phase==4).ToArray())
            {
                if(p.Pilot!=null&&!p.Pilot.disabled)
                {
                    if(p.Pilot.IsServer) Restore(p);
                    else p.Pilot.SetCollidable(true);
                }
                Remove(p);
            }
        }

        internal static byte[] Snapshot()
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
            {var list=passengers.Values.Where(p=>p.Pilot!=null&&p.Carrier!=null).Take(byte.MaxValue).ToArray();w.Write((byte)list.Length);foreach(var p in list){w.Write(p.Pilot.persistentID.Id);w.Write(p.Carrier.persistentID.Id);w.Write(p.Seat);w.Write(p.Phase);var v=p.Pilot.transform.position.ToGlobalPosition();w.Write(v.x);w.Write(v.y);w.Write(v.z);}return stream.ToArray();}
        }
        internal static void Receive(byte[] data)
        {
            using(var stream=new MemoryStream(data))using(var r=new BinaryReader(stream))
            {int count=r.ReadByte();if(data.Length!=1+count*25)return;var seen=new HashSet<uint>();for(int i=0;i<count;i++){uint id=r.ReadUInt32(),carrier=r.ReadUInt32();int seat=r.ReadInt32();byte phase=r.ReadByte();float x=r.ReadSingle(),y=r.ReadSingle(),z=r.ReadSingle();if(seat<0||seat>=CargoSlotLayout.MercatorMaximum||phase>10||float.IsNaN(x)||float.IsNaN(y)||float.IsNaN(z)||float.IsInfinity(x)||float.IsInfinity(y)||float.IsInfinity(z))continue;Unit u,a;if(!new PersistentID{Id=id}.TryGetUnit(out u)||!new PersistentID{Id=carrier}.TryGetUnit(out a)||!(u is PilotDismounted)||!(a is Aircraft))continue;seen.Add(id);Passenger p;if(!passengers.TryGetValue(id,out p))passengers[id]=p=new Passenger{Pilot=(PilotDismounted)u};if(u.GetComponent<CSARPilotPose>()==null)u.gameObject.AddComponent<CSARPilotPose>();p.Carrier=(Aircraft)a;p.Seat=seat;p.Phase=phase;u.transform.position=new GlobalPosition(x,y,z).ToLocalPosition();if(phase==3)RescuedPilotCargo.Sync(p);
                if(phase==4)((PilotDismounted)u).SetCollidable(false);
            }
            foreach(var id in passengers.Keys.Where(id=>!seen.Contains(id)).ToArray())
            {
                var prior=passengers[id];
                if(prior.Phase==4&&prior.Pilot!=null&&!prior.Pilot.disabled)prior.Pilot.SetCollidable(true);
                Remove(prior);
            }}
        }
    }
    [HarmonyPatch(typeof(PilotDismounted),"Capture")]
    internal static class CSARNativeCapture
    {static bool Prefix(PilotDismounted __instance,Unit __0){return CSAR.CanCapture(__instance,__0);}}
    [HarmonyPatch(typeof(PilotDismounted),"LocalFixedUpdate")]
    internal static class CSARControlledMotion
    {static bool Prefix(PilotDismounted __instance){return !CSAR.Controlled(__instance)&&!SFRescue.Controlled(__instance);}}
}
