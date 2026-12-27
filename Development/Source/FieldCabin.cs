using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class FieldCabin : MonoBehaviour
    {
        internal const byte UnloadAction = 38, UnloadOneAction = 40;
        private const float MaximumSpeed = 1.05f;
        private static readonly HashSet<FieldCabin> active = new HashSet<FieldCabin>();

        private sealed class Load
        {
            internal FieldWeapon Gun;
            internal float ParkedZ, Position, WheelPosition;
            internal float FloorOffset, Speed;
            internal Vector3 RemotePoint;
            internal Quaternion RemoteRotation;
            internal Quaternion Rotation = Quaternion.identity;
            internal RenderState State;
        }

        private float nextMirror;
        private enum RenderState : byte { Secured, Reversing, Returning }

        private Aircraft carrier;
        private readonly List<Load> loads = new List<Load>(4);
        private CargoBayOccupancy.Bays reserved;
        private FieldPassengerLayout passengers;
        private float doorDeadline, nextNotice, nextLaneCheck;
        private float spread,turnStart,turnEnd,rampTipOffset;
        private RampSurface ramp;
        private bool ordered, ready, unloadBatch;
        private static FieldCabin For(Aircraft a) => a == null ? null : a.GetComponent<FieldCabin>();

        internal static int Count(Aircraft a) => For(a)?.loads.Count ?? 0;
        internal static bool HasLoad(Aircraft a) => Count(a)>0;
        internal static UnitDefinition NextDefinition(Aircraft a)
        {
            var hold=For(a);
            if(hold==null||a.disabled)return null;
            for(int i=0;i<hold.loads.Count;i++)
            {
                var gun=hold.loads[i].Gun;
                if(gun!=null&&gun.Vehicle!=null&&!gun.Vehicle.disabled)return gun.Vehicle.definition;
            }
            return null;
        }
        internal const string BlockedTroopRampMessage = "Unload the internal emplacements before using the troop ramp.";
        internal static bool BlocksTroopRamp(Aircraft a) =>
            a!=null && MercatorCompatibility.Is(a.definition) && HasLoad(a);
        internal static bool RampBusy(Aircraft a) => For(a)?.ordered == true;
        internal static FieldPassengerLayout Passengers(Aircraft a) => For(a)?.passengers;
        internal static CargoBayOccupancy.Bays Reserved(Aircraft a) => For(a)?.reserved ?? CargoBayOccupancy.Bays.None;
        internal static IEnumerable<FieldWeapon> Guns(Aircraft a)
        {
            var hold = For(a);
            if (hold == null) yield break;
            foreach (var load in hold.loads)
                if (load.Gun != null && !load.Gun.Vehicle.disabled) yield return load.Gun;
        }

        internal static IEnumerable<(Aircraft Carrier, float Mass, Vector3 Position)> Payload()
        {
            foreach (var hold in active)
                if (hold != null && hold.carrier != null && !hold.carrier.disabled && hold.carrier.IsServer)
                    foreach (var load in hold.loads)
                        if (load.Gun != null && !load.Gun.Vehicle.disabled)
                            yield return (hold.carrier, load.Gun.Vehicle.definition.mass, load.Gun.transform.position);
        }

        internal static uint CarrierId(FieldWeapon field)
        {
            foreach (var hold in active)
                if (hold != null && hold.carrier != null && hold.loads.Any(load => load.Gun == field))
                    return hold.carrier.persistentID.Id;
            return 0;
        }

        internal static string Status(FieldWeapon gun)
        {
            foreach (var hold in active)
                foreach (var load in hold.loads)
                    if (load.Gun == gun)
                        return load.State==RenderState.Reversing ? "Rolling out" :
                            load.State==RenderState.Returning ? "Returning to the hold" : "Secured inside aircraft";
            return null;
        }

        internal static int Embark(Aircraft aircraft, FactionHQ hq, FieldCargoFit.Slot[] planned,
            CargoBayOccupancy.Bays reservation, Player owner=null)
        {
            if (aircraft == null || !aircraft.IsServer || hq == null || planned.Length==0 || HasLoad(aircraft)) return 0;
            var hold = For(aircraft) ?? aircraft.gameObject.AddComponent<FieldCabin>();
            hold.carrier = aircraft;
            hold.reserved = reservation;
            hold.passengers=FieldCargoFit.PassengerLayout(aircraft,CargoBayOccupancy.NativeLoadout(aircraft,aircraft.loadout),planned);
            var layout = Cabin.For(aircraft);
            foreach (var slot in planned)
            {
                var world = aircraft.transform.TransformPoint(new Vector3(0,layout.Floor-.025f,slot.Z));
                var gun = FieldEmplacements.Spawn(slot.Kind,hq,world,aircraft.transform.rotation,owner??aircraft.Player);
                if (gun == null) break;
                var load = new Load {Gun=gun, ParkedZ=slot.Z, Position=slot.Z, WheelPosition=slot.Z, FloorOffset=-.025f};
                hold.loads.Add(load);
                HoldPhysics(gun);
                hold.Pose(load,false);
            }
            if (hold.loads.Count==0){hold.reserved=CargoBayOccupancy.Bays.None;hold.passengers=null;}
            if(MenuFlightSafety.Local(aircraft))FieldCargoWeapon.Sync(aircraft);
            Transport.TrackCarrier(aircraft);
            Transport.UpdateMasses();
            SquadNet.Dirty = true;
            return hold.loads.Count;
        }

        internal static byte[] Snapshot()
        {
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                var carriers=active.Where(hold=>hold!=null&&hold.carrier!=null&&!hold.carrier.disabled&&
                    hold.carrier.IsServer&&hold.reserved!=CargoBayOccupancy.Bays.None).Take(64).ToArray();
                writer.Write((byte)carriers.Length);
                foreach(var hold in carriers)
                {
                    writer.Write(hold.carrier.persistentID.Id);
                    writer.Write((byte)hold.reserved);
                    writer.Write(hold.ordered);
                    writer.Write(hold.passengers?.Bulkhead??float.NaN);
                    var current=hold.loads.Where(load=>load.Gun!=null&&!load.Gun.Vehicle.disabled).ToArray();
                    writer.Write((byte)current.Length);
                    foreach(var load in current)
                    {
                        var point=hold.carrier.transform.InverseTransformPoint(load.Gun.transform.position);
                        writer.Write(load.Gun.Vehicle.persistentID.Id);
                        writer.Write(point.x);
                        writer.Write(point.y);
                        writer.Write(point.z);
                        writer.Write(load.Rotation.eulerAngles.x);
                        writer.Write(load.Rotation.eulerAngles.y);
                        writer.Write((byte)load.State);
                    }
                }
                return stream.ToArray();
            }
        }

        internal static void Mirror(byte[] bytes)
        {
            if(bytes==null || bytes.Length<1 || bytes.Length>1+64*(11+4*25)) return;
            // A snapshot can precede the native spawn message on a remote peer.
            // The next full snapshot will bind any units not yet registered.
            try
            {
                using(var stream=new MemoryStream(bytes))
                using(var reader=new BinaryReader(stream))
                {
                    int count=reader.ReadByte();
                    if(count>64)return;
                    var seen=new HashSet<FieldCabin>();
                    for(int i=0;i<count;i++)
                    {
                        uint aircraftId=reader.ReadUInt32();
                        var reservation=(CargoBayOccupancy.Bays)reader.ReadByte();
                        bool unloading=reader.ReadBoolean();
                        float bulkhead=reader.ReadSingle();
                        if(float.IsInfinity(bulkhead)||Mathf.Abs(bulkhead)>25f)return;
                        int gunCount=reader.ReadByte();
                        if(gunCount>4||(byte)reservation>3)return;
                        Aircraft a=new PersistentID{Id=aircraftId}.TryGetUnit(out var unit)?unit as Aircraft:null;
                        FieldCabin hold=a!=null&&!a.IsServer?(For(a)??a.gameObject.AddComponent<FieldCabin>()):null;
                        var previous=hold?.loads.ToArray();
                        if(hold!=null)
                        {
                            seen.Add(hold);
                            hold.reserved=reservation;
                            hold.ordered=unloading;
                            if(float.IsNaN(bulkhead))hold.passengers=null;
                            else if(hold.passengers==null||hold.passengers.Bulkhead!=bulkhead)
                                hold.passengers=new FieldPassengerLayout(a,bulkhead);
                            hold.loads.Clear();
                        }
                        for(int j=0;j<gunCount;j++)
                        {
                            uint gunId=reader.ReadUInt32();
                            float x=reader.ReadSingle(),y=reader.ReadSingle(),z=reader.ReadSingle();
                            float pitch=reader.ReadSingle(),yaw=reader.ReadSingle();
                            var state=(RenderState)reader.ReadByte();
                            if(hold==null||Mathf.Abs(x)>20||Mathf.Abs(y)>25||Mathf.Abs(z)>60||pitch<0||pitch>360||yaw<0||yaw>360||float.IsNaN(x)||float.IsNaN(yaw)||
                                float.IsNaN(y)||float.IsNaN(z)||float.IsNaN(pitch)||state>RenderState.Returning)continue;
                            if(!new PersistentID{Id=gunId}.TryGetUnit(out var gunUnit))continue;
                            var gun=gunUnit.GetComponent<FieldWeapon>();
                            if(gun==null||gunUnit.IsServer||gunUnit.HQ.Value!=a.HQ.Value)continue;
                            var load=previous.FirstOrDefault(item=>item.Gun==gun);
                            if(load==null)
                            {
                                load=new Load{Gun=gun,Position=z,WheelPosition=z};
                                HoldPhysics(gun);
                            }
                            load.RemotePoint=new Vector3(x,y,z);
                            load.RemoteRotation=Quaternion.Euler(pitch,yaw,0);
                            load.State=state;
                            hold.loads.Add(load);
                        }
                        if(previous!=null)foreach(var stale in previous)
                            if(!hold.loads.Contains(stale))RestorePhysics(stale.Gun);
                    }
                    if(stream.Position!=stream.Length)return;
                    foreach(var stale in active.Where(hold=>hold!=null&&hold.carrier!=null&&!hold.carrier.IsServer&&!seen.Contains(hold)).ToArray())
                    {
                        foreach(var load in stale.loads)RestorePhysics(load.Gun);
                        stale.loads.Clear();
                        stale.ordered=false;
                        stale.reserved=CargoBayOccupancy.Bays.None;
                        Destroy(stale);
                    }
                }
            }
            catch(EndOfStreamException) { }
        }

        private void LateUpdate()
        {
            if(carrier==null||carrier.IsServer)return;
            foreach(var load in loads)
            {
                if(load.Gun==null||load.Gun.Vehicle.disabled)continue;
                var point=load.RemotePoint;
                point.z=Mathf.MoveTowards(load.Position,point.z,1.4f*Time.deltaTime);
                var world=carrier.transform.TransformPoint(point);
                var rotation=carrier.transform.rotation*load.RemoteRotation;
                load.Gun.transform.SetPositionAndRotation(world,rotation);
                if(load.Gun.Vehicle.rb!=null)
                {
                    load.Gun.Vehicle.rb.position=world;
                    load.Gun.Vehicle.rb.rotation=rotation;
                }
                load.Gun.Mobility?.Roll(point.z-load.Position);
                load.Position=point.z;
            }
        }

        private void Awake()
        {
            carrier=GetComponent<Aircraft>();
            active.Add(this);
        }

        private void OnDestroy()
        {
            active.Remove(this);
            foreach (var load in loads) RestorePhysics(load.Gun);
        }

        private static void HoldPhysics(FieldWeapon gun)
        {
            if (gun == null || gun.Vehicle.rb == null) return;
            var body=gun.Vehicle.rb;
            if (!body.isKinematic)
            {
                body.velocity=Vector3.zero;
                body.angularVelocity=Vector3.zero;
            }
            body.isKinematic=true;
            body.detectCollisions=false;
        }

        private static void RestorePhysics(FieldWeapon gun)
        {
            if (gun == null || gun.Vehicle.rb == null) return;
            var body=gun.Vehicle.rb;
            body.detectCollisions=true;
            if (gun.Vehicle.IsServer && !gun.Vehicle.disabled)
            {
                body.isKinematic=false;
                body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                body.velocity=Vector3.zero;
                body.angularVelocity=Vector3.zero;
            }
        }

        internal static string Request(Aircraft a,bool all=true)
        {
            var hold=For(a);
            if (hold == null || hold.loads.Count == 0) return "No internally carried emplacement.";
            if (hold.ordered) return "The emplacement unload is already in progress.";
            if (!Safe(a)) return "Land and stop before unloading emplacements.";
            if (!Dismount.TryAnchors(a,out _,out _)) return "The aircraft ramp is unavailable.";
            hold.ordered = true;
            hold.unloadBatch = all;
            hold.ready = false;
            hold.doorDeadline=Time.time+15;
            hold.nextLaneCheck=0;
            Transport.OpenDoors(a);
            SquadNet.Dirty = true;
            return all?"Opening the ramp to unload the emplacements.":"Opening the ramp to unload one emplacement.";
        }

        private static bool Safe(Aircraft a) =>
            Transport.GroundSafe(a) && a.rb.velocity.sqrMagnitude < .35f &&
            Vector3.Angle(a.transform.up,Vector3.up) < 12;

        private void FixedUpdate()
        {
            if (carrier == null || !carrier.IsServer) return;
            for (int i=loads.Count-1;i>=0;i--)
                if (loads[i].Gun==null || loads[i].Gun.Vehicle.disabled)
                {
                    RestorePhysics(loads[i].Gun);
                    loads.RemoveAt(i);
                    SquadNet.Dirty=true;
                }
            if (carrier.disabled)
            {
                foreach (var load in loads) RestorePhysics(load.Gun);
                loads.Clear();
                reserved=CargoBayOccupancy.Bays.None;
                ordered=false;
                SquadNet.Dirty=true;
                Destroy(this);
                return;
            }
            foreach (var load in loads) Pose(load,load.State!=RenderState.Secured);
            if (loads.Count==0)
            {
                ordered=false;
                if (reserved!=CargoBayOccupancy.Bays.None && Transport.SeatsUsed(carrier)==0)
                {
                    reserved=CargoBayOccupancy.Bays.None;
                    passengers=null;
                    SquadNet.Dirty=true;
                }
                return;
            }
            if (!ordered) return;
            if (Time.time>=nextMirror){nextMirror=Time.time+.16f;SquadNet.Dirty=true;}

            var first=loads[0];
            if (!Safe(carrier))
            {
                Abort(first,"Aircraft moved. The gun is returning to its stowed position.");
                if(!ordered)return;
            }
            if (first.State==RenderState.Returning)
            {
                Move(first,first.ParkedZ);
                if (Mathf.Abs(first.Position-first.ParkedZ)<.01f)
                {
                    first.State=RenderState.Secured;
                    ordered=false;
                    SquadNet.Dirty=true;
                }
                return;
            }
            if (!DoorRouting.Ready(carrier,0))
            {
                if (Time.time>doorDeadline)
                    Abort(first,"The ramp did not open. Check the ramp before retrying.");
                return;
            }
            if (!Dismount.TryAnchors(carrier,out var entry,out var exit))
            {
                Abort(first,"Ramp geometry is unavailable.");
                return;
            }
            var shape=FieldCargoFit.Shape(first.Gun.Kind);
            float entryZ=carrier.transform.InverseTransformPoint(entry).z;
            float edge=carrier.transform.InverseTransformPoint(exit).z;
            if (!ready)
            {
                if(Time.time<nextLaneCheck)return;
                turnStart=edge-shape.Front-.85f;
                turnEnd=turnStart-(loads.Count>1?7.2f:0);
                spread=loads.Count>1?5.5f:0;
                ramp=RampSurface.For(carrier);
                if(!FindLane(first,entry,exit,edge))
                {
                    // IsOpen becomes true as the ramp crosses horizontal.
                    // Give the Mercator's long ramp time to reach the ground.
                    if(MercatorCompatibility.Is(carrier.definition)&&Time.time<doorDeadline)
                    {
                        nextLaneCheck=Time.time+.25f;
                        return;
                    }
                    Abort(first,"The ramp needs continuous ground and room to clear the emplacement.");
                    return;
                }
                ready=true;
                first.State=RenderState.Reversing;
                SquadNet.Dirty=true;
            }
            if (!ClearGround(first,Mathf.Max(turnEnd,first.Position-.45f),edge))
            {
                Abort(first,"The ground ahead is no longer clear. Returning the emplacement to the hold.");
                return;
            }
            Move(first,turnEnd);
            if (first.Position>=entryZ || Mathf.Abs(first.Position-turnEnd)>.015f) return;
            RestorePhysics(first.Gun);
            loads.RemoveAt(0);
            ordered=unloadBatch&&loads.Count>0;
            ready=false;
            doorDeadline=Time.time+15;
            Transport.UpdateMasses();
            SquadNet.Dirty=true;
            TransportUI.NoticeFor(carrier,ordered?"Emplacement unloaded. The next gun is lining up.":
                "Emplacement unloaded.");
        }

        private void Abort(Load load,string message)
        {
            if (load.State==RenderState.Returning) return;
            if (Mathf.Abs(load.Position-load.ParkedZ)<.01f)
            {
                load.State=RenderState.Secured;
                ordered=false;
            }
            else load.State=RenderState.Returning;
            if (Time.time>=nextNotice)
            {
                nextNotice=Time.time+1;
                TransportUI.NoticeFor(carrier,message);
            }
            SquadNet.Dirty=true;
        }

        private void Move(Load load,float destination)
        {
            float dt = Time.fixedDeltaTime;
            float gap=Mathf.Abs(destination-load.Position);
            load.Speed=Mathf.MoveTowards(load.Speed,Mathf.Min(MaximumSpeed,Mathf.Sqrt(2f*.8f*gap)),.8f*dt);
            load.Position=Mathf.MoveTowards(load.Position,destination,load.Speed*dt);
            Pose(load,true);
        }

        private float LaneX(float z)
        {
            return spread*Mathf.SmoothStep(0,1,Mathf.InverseLerp(turnStart,turnEnd,z));
        }

        private static readonly RaycastHit[] groundHits=new RaycastHit[24];

        private bool Ground(float z,float x,out RaycastHit ground)
        {
            ground=default;
            var origin=carrier.transform.TransformPoint(new Vector3(x,Cabin.For(carrier).Floor,z))+Vector3.up*1.2f;
            int count=Physics.RaycastNonAlloc(origin,Vector3.down,groundHits,7f,
                PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore);
            float best=float.PositiveInfinity;
            for(int i=0;i<count;i++)
            {
                var hit=groundHits[i];
                var owner=WalkSurface.Owner(hit.collider);
                if(owner is Aircraft||owner is GroundVehicle||owner is Missile||hit.distance>=best)continue;
                ground=hit;
                best=hit.distance;
            }
            return ground.collider!=null&&ground.point.y>=Datum.LocalSeaY-.05f&&ground.normal.y>=.77f;
        }

        private bool ClearGround(Load load,float z,float edge)
        {
            var shape=FieldCargoFit.Shape(load.Gun.Kind);
            // Check the rear-most part emerging from the ramp.
            if (z+shape.Back>=edge) return true;
            float lateral=LaneX(z);
            float cross=(LaneX(z+.4f)-LaneX(z-.4f))/.8f;
            var rotation=Quaternion.Euler(0,carrier.transform.eulerAngles.y+Mathf.Atan(cross)*Mathf.Rad2Deg,0);
            for (float offset=shape.Back;offset<=shape.Front;offset+=.5f)
            {
                var delta=Quaternion.Euler(0,Mathf.Atan(cross)*Mathf.Rad2Deg,0)*Vector3.forward*offset;
                if (z+delta.z>=edge) continue;
                if(!Ground(z+delta.z,lateral+delta.x,out var ground)||
                    !ClearAt(load.Gun,ground,rotation,shape.HalfWidth))return false;
            }
            return true;
        }

        private static readonly Collider[] obstacles=new Collider[48];

        private bool ClearAt(FieldWeapon gun,RaycastHit ground,Quaternion rotation,float halfWidth)
        {
            int count=Physics.OverlapBoxNonAlloc(ground.point+Vector3.up*.88f,new Vector3(halfWidth,.58f,.27f),
                obstacles,rotation,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            if(count>=obstacles.Length)return false;
            for(int i=0;i<count;i++)
            {
                var collider=obstacles[i];
                if(collider==ground.collider||collider is TerrainCollider)continue;
                var owner=WalkSurface.Owner(collider);
                if(owner==carrier||owner==gun.Vehicle||owner is Missile||owner!=null&&owner.GetComponent<Squad>()!=null)continue;
                if(owner!=null||collider.bounds.max.y>ground.point.y+.28f)return false;
            }
            return true;
        }

        private bool FindLane(Load load,Vector3 entry,Vector3 exit,float edge)
        {
            rampTipOffset=ramp!=null&&ramp.TryExit(entry,exit,out var sample)?sample.y-exit.y:0f;
            exit.y+=rampTipOffset;
            if(!Ground(edge-.35f,0,out var ground))return false;
            float step=ground.point.y-exit.y;
            if(step>1f||step< -1.5f)return false;
            if(ClearLane(load,edge))return true;
            if(spread==0)return false;
            spread=-spread;
            if(ClearLane(load,edge))return true;
            // A tighter turn can still leave the ramp clear on a small pad.
            spread*=.65f;
            turnEnd=turnStart-5.8f;
            if(ClearLane(load,edge))return true;
            spread=-spread;
            return ClearLane(load,edge);
        }

        private bool ClearLane(Load load,float edge)
        {
            float previous=float.NaN;
            int steps=Mathf.CeilToInt((edge-turnEnd)/.70f);
            for(int i=0;i<=steps;i++)
            {
                float z=Mathf.Lerp(edge,turnEnd,(float)i/steps);
                if(!ClearGround(load,z,edge))return false;
                if(z>=edge-.2f)continue;
                if(!Ground(z,LaneX(z),out var ground))return false;
                if(!float.IsNaN(previous)&&Mathf.Abs(previous-ground.point.y)>.90f)return false;
                previous=ground.point.y;
            }
            return true;
        }

        private Vector3 Support(float z,Vector3 entry,Vector3 exit)
        {
            float x=LaneX(z);
            var point=carrier.transform.TransformPoint(new Vector3(x,Cabin.For(carrier).Floor,z));
            float cabinZ=carrier.transform.InverseTransformPoint(entry).z;
            float edgeZ=carrier.transform.InverseTransformPoint(exit).z;
            if (z>=cabinZ) return point;
            if(z<edgeZ&&Ground(z,x,out var ground))
            {
                var p=ground.point;
                p.y=Mathf.Lerp(exit.y+rampTipOffset,p.y,Mathf.SmoothStep(0,1,(edgeZ-z)/1.1f));
                return p;
            }
            point.y=Mathf.Lerp(exit.y,entry.y,Mathf.InverseLerp(edgeZ,cabinZ,z));
            return ramp!=null&&ramp.TryFoot(point,out var foot) ? foot : point;
        }

        private void Pose(Load load,bool followRamp)
        {
            if (load.Gun==null) return;
            var point=carrier.transform.TransformPoint(new Vector3(0,Cabin.For(carrier).Floor+load.FloorOffset,load.Position));
            var rotation=carrier.transform.rotation*load.Rotation;
            if (followRamp && Dismount.TryAnchors(carrier,out var entry,out var exit))
            {
                float distanceFromRamp=carrier.transform.InverseTransformPoint(entry).z-load.Position;
                if (distanceFromRamp>-.6f)
                {
                    var axle=Support(load.Position,entry,exit);
                    var trail=Support(load.Position-1.1f,entry,exit);
                    point=axle+Vector3.up*Mathf.Lerp(load.FloorOffset,.018f,Mathf.Clamp01(distanceFromRamp/.8f));
                    rotation=Quaternion.LookRotation(axle-trail,Vector3.up);
                    load.Rotation=Quaternion.Inverse(carrier.transform.rotation)*rotation;
                }
                else load.Rotation=Quaternion.identity;
            }
            load.Gun.transform.SetPositionAndRotation(point,rotation);
            if (load.Gun.Vehicle.rb != null)
            {
                load.Gun.Vehicle.rb.position=point;
                load.Gun.Vehicle.rb.rotation=rotation;
            }
            float distance=load.Position-load.WheelPosition;
            if (Mathf.Abs(distance)>.001f && load.Gun.Mobility!=null) load.Gun.Mobility.Roll(distance);
            load.WheelPosition=load.Position;
        }
    }
}
