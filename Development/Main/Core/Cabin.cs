using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One physical cabin layout shared by native fresh cargo and surviving squads.
    // Positions are aircraft-local and derived from the owned airframe's floor mesh.
    internal static class Cabin
    {
        internal sealed class Layout
        {
            internal float Floor,Rear,Front,HalfWidth,Pitch;
            internal int Rows {get{return Mathf.Max(1,Mathf.FloorToInt((Front-Rear-.2f)/Pitch)+1);}}
            internal bool DoubleBenches, Outboard;
            internal int Seats {get{return Rows*(DoubleBenches?4:2);}}
            internal int StandingColumns {get{return DoubleBenches?0:HalfWidth>1.6f?2:Mathf.Max(0,Mathf.FloorToInt((HalfWidth*2-.5f)/.52f)+1-2);}}
            // With a split hold the narrow Ibis needs one extra standing
            // pair behind the bay divider. Reserve at least 1.2 m at the ramp.
            internal bool SplitHoldOverflow;
            internal int MiddleRows {get{
                int rows=Mathf.Max(0,Rows-3);
                if(SplitHoldOverflow&&StandingColumns>=2&&Front-.12f-rows*Pitch>=Rear+1.2f)rows++;
                return rows;
            }}
            internal int PackedSeats {get{return Seats+MiddleRows*StandingColumns;}}
            internal Vector3 Seat(int seat)
            {
                // Keep left/right parity for the exit scheduler. Face the two
                // pairs of benches toward their respective aisle.
                if(Outboard)return new Vector3(seat%2==0?-.423f:.423f,Floor,Rear+.1f+(seat/2)*Pitch);
                if(DoubleBenches)
                {
                    float lateral=seat%4<2?.65f:Mathf.Min(2.85f,HalfWidth-.38f);
                    return new Vector3(seat%2==0?-lateral:lateral,Floor,Rear+.1f+(seat/4)*Pitch);
                }
                if(seat>=Seats&&StandingColumns>0)
                {
                    int extra=seat-Seats;
                    // Middle overflow starts at the cockpit side and fills back
                    // toward, but never all the way to, the rear ramp.
                    float x=HalfWidth>1.6f?(extra%2==0?-.92f:.92f):(extra%StandingColumns-(StandingColumns-1)*.5f)*.52f;
                    return new Vector3(x,Floor,Front-.12f-(extra/StandingColumns)*Pitch);
                }
                return new Vector3((seat%2==0?-1:1)*Mathf.Clamp(HalfWidth-.25f,.45f,1.5f),Floor,Rear+.1f+(seat/2)*Pitch);
            }
            internal float SeatYaw(int seat)
            {
                // Side benches face the aisle. Central overflow faces the REAR RAMP (-Z),
                // even though the overflow positions themselves begin near the cockpit.
                if(Outboard||DoubleBenches&&seat%4<2)return seat%2==0?270f:90f;
                return seat>=Seats?180f:seat%2==0?90f:270f;
            }
        }
        private static readonly Dictionary<AircraftDefinition,Layout> layouts=new Dictionary<AircraftDefinition,Layout>();
        // Preview and forecasting can run before the aircraft floor meshes
        // are registered. Until the deck can be measured, use the normal path.
        internal static bool TryLayout(Aircraft a,out Layout layout)
        {
            layout=null;
            if(a==null||a.definition==null)return false;
            try { layout=For(a); return layout!=null; }
            catch(InvalidOperationException) { return false; }
        }
        internal static Layout For(Aircraft a)
        {
            Layout layout;if(layouts.TryGetValue(a.definition,out layout))return layout;
            var helicopter=HelicopterTransport.Layout(a.definition);
            if(helicopter!=null)return layouts[a.definition]=helicopter;
            if(PrimroseCompatibility.Is(a.definition))return layouts[a.definition]=PrimroseCompatibility.PayloadLayout(a);
            if(MercatorCompatibility.Is(a.definition))return layouts[a.definition]=MercatorCompatibility.CabinLayout(a);
            if(CompactAirTransport.Is(a.definition))return layouts[a.definition]=CompactAirTransport.Layout(a);
            if(KarTransport.Is(a.definition))return layouts[a.definition]=KarTransport.CabinLayout();
            Vector3 min=new Vector3(float.MaxValue,float.MaxValue,float.MaxValue),max=-min;bool found=false;
            // Loadout previews may not have initialized the native part registry.
            // Use the same real mesh hierarchy there, including detached runtime parts.
            foreach(var mesh in a.GetComponentsInChildren<MeshFilter>(true).Concat((a.GetAllParts()??new List<UnitPart>()).Where(p=>p!=null).SelectMany(p=>p.GetComponentsInChildren<MeshFilter>(true))).Distinct())
            {
                if(mesh.sharedMesh==null||!ChimeraCompatibility.FloorMesh(a,mesh))continue;
                var bounds=mesh.sharedMesh.bounds;
                for(int i=0;i<8;i++)
                {
                    var p=a.transform.InverseTransformPoint(mesh.transform.TransformPoint(bounds.center+Vector3.Scale(bounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
                    min=Vector3.Min(min,p);max=Vector3.Max(max,p);found=true;
                }
            }
            if(!found)throw new InvalidOperationException("Aircraft cabin floor mesh unavailable: "+a.definition.unitName);
            // The Tarantula's floor mesh includes its rear ramp: using min.z as the
            // first row places seated and standing passengers on the ramp itself.
            // Begin the rows inside the measured ramp entrance, keeping a clear
            // vestibule for physical embark/dismount. Ibis keeps its original layout.
            float rear=min.z+.25f;
            if(!Transport.IsIbis(a.definition))
            {
                Vector3 entry,exit;
                rear=min.z+.95f;
                if(Dismount.TryAnchors(a,out entry,out exit))
                    rear=Mathf.Max(rear,a.transform.InverseTransformPoint(entry).z+.65f);
                if(rear>=max.z-1.0f)
                    throw new InvalidOperationException("Tarantula cabin has no safe seats forward of its ramp entrance.");
            }
            layout=new Layout{SplitHoldOverflow=Transport.IsIbis(a.definition),Floor=max.y+.025f,Rear=rear,Front=max.z-.35f,HalfWidth=Mathf.Min(Mathf.Abs(min.x),Mathf.Abs(max.x)),Pitch=.55f};
            layouts[a.definition]=layout;
            Plugin.Log.LogInfo(a.definition.unitName+" cabin floor: y="+layout.Floor+", z="+layout.Rear+".."+layout.Front+", half-width="+layout.HalfWidth+", spaced bench seats="+layout.Seats);
            return layout;
        }
        internal static Vector3 Seat(Aircraft a,int slot){return FieldCabin.Passengers(a)?.Seat(slot)??For(a).Seat(CargoBayOccupancy.PhysicalSeat(a,slot));}
        internal static float SeatYaw(Aircraft a,int slot){return FieldCabin.Passengers(a)?.Yaw(slot)??For(a).SeatYaw(CargoBayOccupancy.PhysicalSeat(a,slot));}
        internal static bool Standing(Aircraft a,int slot){return FieldCabin.Passengers(a)==null&&CargoBayOccupancy.PhysicalSeat(a,slot)>=For(a).Seats;}
        // This is a short-lived presentation snapshot: no caching of mutable cargo
        // eligibility across frames or calls. Reuse the same bay scan for each seat.
        internal readonly struct SeatPose
        {
            private readonly Aircraft a;
            private readonly Layout layout;
            private readonly FieldPassengerLayout arranged;
            private readonly CargoBayOccupancy.Bays bays;
            internal SeatPose(Aircraft aircraft)
            {
                a=aircraft;layout=For(a);arranged=FieldCabin.Passengers(a);
                bays=arranged==null?CargoBayOccupancy.ForLoadout(a):CargoBayOccupancy.Bays.None;
            }
            internal bool StandingAt(int slot)=>arranged==null&&CargoBayOccupancy.PhysicalSeat(a,slot,bays)>=layout.Seats;
            internal void At(TeamSpec spec,int slot,out Vector3 p,out float yaw,out bool standing)
            {
                int physical=arranged==null?CargoBayOccupancy.PhysicalSeat(a,slot,bays):slot;
                p=arranged?.Seat(physical)??layout.Seat(physical);
                yaw=arranged?.Yaw(physical)??layout.SeatYaw(physical);
                standing=arranged==null&&physical>=layout.Seats;
                if(Motorbikes.Is(spec)){
                    if(layout.DoubleBenches&&arranged==null)p.x=(slot%2==0?-1f:1f)*((slot/8)%2==0?.7f:2.05f);
                    p+=Motorbikes.Offset(a);yaw=180f;
                }
            }
        }
        internal static void Pose(Squad squad,Aircraft a)
        {
            bool controlled=CabinDefense.Controlled(squad);
            var seats=new SeatPose(a);var watch=controlled?null:CabinDefense.For(a);
            bool ready=controlled?TransportReadiness.Ordered(a)&&TransportReadiness.Progress(a)>=1f:
                TransportReadiness.Ready(a)||watch!=null&&watch.Rise>=.95f;
            int rank=0,alive=squad.AliveCount;
            foreach(var m in squad.Members)
            {
                if(m.Model.Dead||m.Part.hitPoints<=0)continue;
                int seat=Motorbikes.Slot(squad.Spec,squad.SeatOffset,alive-1-rank++);if(FieldOperators.Detached(m))continue;
                seats.At(squad.Spec,seat,out var local,out float yaw,out bool standing);
                m.CabinStanding=standing||ready;
                if(watch!=null)watch.Place(seat,ref local,ref yaw,null);
                m.Part.transform.SetPositionAndRotation(a.transform.TransformPoint(local),a.transform.rotation*Quaternion.Euler(0,yaw,0));
                Dismount.Visibility(m,true);m.Hitbox.enabled=false;
            }
        }
        // Project the seat onto the center aisle along the aircraft's LOCAL
        // right vector. Using entry.x in world coordinates made the walk bend
        // toward world east/west whenever the helicopter changed heading.
        internal static Vector3 Aisle(Vector3 seat,Vector3 entry,Vector3 cabinRight)
        {
            if(cabinRight.sqrMagnitude<.01f)cabinRight=Vector3.right;
            cabinRight.Normalize();
            return seat-cabinRight*Vector3.Dot(seat-entry,cabinRight);
        }
        // Distances on the queue clock include time to get moving and to turn.
        // Walking backwards along the same curve is the boarding route. The
        // actual path stays within the old seat / aisle / doorway rectangle.
        internal readonly struct WalkRoute
        {
            private readonly Vector3 start,entry,corner;
            private readonly float a,b,rise,radius,turn;
            internal readonly float Length;
            internal float SeatRow=>radius>0?rise+a-radius+.5f*turn:Mathf.Min(a+rise,Length);
            internal WalkRoute(Vector3 start,Vector3 entry,Vector3 right)
            {
                this.start=start;this.entry=entry;corner=Aisle(start,entry,right);
                a=Vector3.Distance(start,corner);b=Vector3.Distance(corner,entry);
                radius=Mathf.Min(.35f,Mathf.Min(a,b)*.45f);
                if(radius<.01f)radius=0f;
                turn=radius==0?0f:Mathf.Max(radius*1.623225f,DeploymentTempo.Walking*.70f);
                var span=radius==0?Vector3.Distance(start,entry):a+b-2f*radius+turn;
                rise=Mathf.Min(.16f,(radius==0?span:a-radius)*.4f);
                Length=span+rise;
            }
            // Integral of smoothstep. This gives continuous speed on both
            // sides of the bend, including very short rows in compact cabins.
            private static float Ramp(float elapsed,float duration,float from,float to)
            {
                var u=elapsed/duration;
                return elapsed*(from+(to-from)*u*u*(1f-.5f*u));
            }
            internal Vector3 At(float clock,out Vector3 direction)
            {
                float d=Mathf.Clamp(clock,0,Length);
                d=d<2f*rise?Ramp(d,2f*rise,0f,1f):d-rise;
                if(radius==0)
                {
                    direction=(entry-start).normalized;
                    return Vector3.MoveTowards(start,entry,d);
                }
                var into=(corner-start)/a;var along=(entry-corner)/b;
                float before=a-radius,after=b-radius;
                float brake=Mathf.Min(.32f,before-rise),accelerate=Mathf.Min(.32f,after);
                float blend=brake+accelerate,duration=turn+blend;
                float t=d-before+brake;
                if(t<=0){direction=into;return start+into*d;}
                if(t>=duration){direction=along;return entry-along*Mathf.Max(0f,Length-clock);}
                // Solve 2*blend/(1+v) + arc/v = duration. Slow before the
                // corner, roll through a tangent quarter circle, then resume.
                float arc=radius*Mathf.PI*.5f;
                float k=duration-2f*blend-arc;
                float v=2f*arc/(Mathf.Sqrt(k*k+4*duration*arc)+k);
                float decel=2f*brake/(1+v),accel=2f*accelerate/(1+v);
                if(t<decel)
                {
                    direction=into;
                    return start+into*(before-brake+Ramp(t,decel,1f,v));
                }
                if(t>=duration-accel)
                {
                    direction=along;
                    return corner+along*(radius+Ramp(t-duration+accel,accel,v,1f));
                }
                float angle=(t-decel)*v/radius,cos=Mathf.Cos(angle),sin=Mathf.Sin(angle);
                direction=into*cos+along*sin;
                return corner+radius*(into*(sin-1f)+along*(1f-cos));
            }
        }
        internal static float WalkLength(Vector3 start,Vector3 entry,Vector3 cabinRight)
        {return new WalkRoute(start,entry,cabinRight).Length;}
        internal static Vector3 Walk(Vector3 start,Vector3 entry,Vector3 cabinRight,float distance,out Vector3 direction)
        {return new WalkRoute(start,entry,cabinRight).At(distance,out direction);}
        // The aisle often meets a short side sill at a right angle. Lead
        // the turn with the shoulders, without sending feet through the wall.
        internal static Vector3 FaceExit(Vector3 heading,Vector3 outwards,float remaining,float speed)
        {
            float lead=Mathf.Clamp(speed*.32f,.22f,.95f);
            if(remaining>=lead)return heading;
            heading.y=outwards.y=0f;
            if(outwards.sqrMagnitude<.0001f)return heading;
            if(heading.sqrMagnitude<.0001f)return outwards;
            float turn=Vector3.SignedAngle(heading,outwards,Vector3.up);
            return Quaternion.AngleAxis(turn*Mathf.SmoothStep(0,.62f,1f-remaining/lead),Vector3.up)*heading;
        }
        // Legacy local-axis overloads remain for standalone source fixtures.
        internal static Vector3 Aisle(Vector3 seat,Vector3 entry){return Aisle(seat,entry,Vector3.right);}
        internal static float WalkLength(Vector3 start,Vector3 entry){return WalkLength(start,entry,Vector3.right);}
        internal static Vector3 Walk(Vector3 start,Vector3 entry,float distance,out Vector3 direction)
        {return Walk(start,entry,Vector3.right,distance,out direction);}
        internal static void PreserveWorldPoses(Squad s,Vector3[] positions,Quaternion[] rotations)
        {for(int i=0;i<s.Members.Length;i++)s.Members[i].Part.transform.SetPositionAndRotation(positions[i],rotations[i]);}
    }

    // Fresh native cargo retains ownership/value/accounting until normal Fire.
    // Only its authored visual is handed to the newly spawned native squad.
    public sealed class CabinPassengers : MonoBehaviour
    {
        private MountedUnit cargo;
        private GameObject[] views;
        private Animation[] animations;
        private CompactPassage[] confined;
        internal int SeatBase=-1;
        private Aircraft carrier;
        private TeamSpec spec;
        private Vector3 lastCarrierPosition;
        private Quaternion lastCarrierRotation;
        private int lastSeatBase=int.MinValue;
        private FieldPassengerLayout lastFieldLayout;
        private bool hasRendered;private float lastReadiness=-1;
        private object cachedDefinition;private InfantryFactionLook lastLook;private bool lastSpecial,haveLook;
        private readonly CabinPreviewOwnership previewOwnership=new CabinPreviewOwnership();
        private float nextHandoffCheck;
        private bool crashShown,wasGuarding;
        private WeaponAimPose[] gunPoses;
        private bool[] gunAtDoor;
        private void OnEnable(){previewOwnership.Reset();nextHandoffCheck=0;hasRendered=false;crashShown=false;}
        private void LateUpdate(){Ensure();}
        // Disable only untransferred cargo-preview rigs, never the adopted squad rigs.
        private void HidePreviews()
        {
            if(views!=null)foreach(var view in views)if(view!=null&&view.activeSelf)view.SetActive(false);
            hasRendered=false;
        }
        internal void Ensure(bool force=false)
        {
            if(crashShown){HidePreviews();return;}
            if(cargo==null)cargo=GetComponent<MountedUnit>();
            if(cargo==null||cargo.definition==null){HidePreviews();return;}
            if(!force&&(cargo.ammo<=0||F.Get<bool>(cargo,"fired")))
            {previewOwnership.Visible(false,false);nextHandoffCheck=0;HidePreviews();return;}
            carrier=cargo.attachedUnit as Aircraft;if(carrier==null)return;
            CabinPhysics.Fresh(cargo);
            if(PrimroseCompatibility.Is(carrier.definition)){PrimroseCompatibility.PayloadView(cargo);return;}
            if(KarTransport.Is(carrier.definition))return;
            if(!ReferenceEquals(cachedDefinition,cargo.definition)||spec==null)
            {
                int index=Catalog.Definitions.FindIndex(d=>d==cargo.definition);if(index<0)return;
                spec=Catalog.Specs[index];cachedDefinition=cargo.definition;haveLook=false;
            }
            if(SeatBase<0&&Transport.RailSeat(carrier,cargo)<0)return;
            if(!hasRendered)CompactBench.Attach(carrier);
            // On a remote aircraft, the native spent-cargo packet and the squad
            // snapshot may arrive out of order. An exact carrier, seat, and team
            // match means the real dismounting squad owns the presentation now.
            if(!force&&!carrier.IsServer)
            {
                bool realPassenger=false;
                if(Time.unscaledTime>=nextHandoffCheck)
                {
                    nextHandoffCheck=Time.unscaledTime+.1f;
                    realPassenger=Squad.Live.Any(s=>s!=null&&s.Vehicle!=null&&s.Mode==SquadMode.Deploying&&
                        s.CarrierId==carrier.persistentID.Id&&s.SeatOffset==SeatBase&&s.Spec.Key==spec.Key);
                }
                if(!previewOwnership.Visible(true,realPassenger)){HidePreviews();return;}
            }
            if(views==null){views=new GameObject[spec.Members.Length];animations=new Animation[views.Length];}
            else foreach(var view in views)if(view!=null&&!view.activeSelf)view.SetActive(true);
            var watch=CabinDefense.For(carrier);
            float readiness=Mathf.Max(TransportReadiness.Progress(carrier),watch?.Rise??0f);
            bool stoodDown=wasGuarding&&watch==null;
            wasGuarding=watch!=null;
            var layoutThisFrame=FieldCabin.Passengers(carrier);
            bool seatsChanged=stoodDown||layoutThisFrame!=lastFieldLayout;
            var look=FactionUniform.For(carrier);bool special=FactionUniform.Special(spec);
            if(!haveLook||look!=lastLook||special!=lastSpecial)
            {
                foreach(var view in views)if(view!=null)FactionUniform.Apply(view,look,special);
                lastLook=look;lastSpecial=special;haveLook=true;
            }
            if(watch==null&&!force&&hasRendered&&!seatsChanged&&Mathf.Abs(lastReadiness-readiness)<.0001f&&SeatBase==lastSeatBase&&
                (carrier.transform.position-lastCarrierPosition).sqrMagnitude<.000001f&&
                Quaternion.Angle(carrier.transform.rotation,lastCarrierRotation)<.02f&&
                Array.TrueForAll(views,v=>v!=null))return;
            var seats=new Cabin.SeatPose(carrier);
            for(int i=0;i<views.Length;i++)
            {
                int place=Motorbikes.Slot(spec,SeatBase,views.Length-1-i);
                seats.At(spec,place,out var local,out float yaw,out bool standing);
                bool created=views[i]==null;
                if(created)
                {
                    if(!CabinVisualBudget0910.Begin(force,out long visualMark))continue;
                    try{
                    views[i]=SoldierAppearance.SquadVisual(spec,spec.Members[i],transform,look,special);
                    if(views[i]==null)continue;
                    if(Motorbikes.Is(spec))Motorbikes.Preview(views[i]);
                    animations[i]=views[i].GetComponentInChildren<Animation>();
                    if(animations[i]!=null)
                    {
                        animations[i].cullingType=AnimationCullingType.BasedOnRenderers;
                        bool initialStanding=seats.StandingAt(SeatBase+views.Length-1-i);
                        // The old baked Sit clip folds the legs incorrectly.
                        // Sample Idle and freeze the preview before applying the
                        // verified runtime seated bone correction.
                        if(Plugin.SeatedIKCorrection.Value&&!initialStanding&&animations[i]["FastRope"]==null&&animations[i]["Idle"]!=null)
                        {
                            animations[i].Play("Idle");animations[i].Sample();animations[i].Stop();
                            SoldierAppearance.PoseCargoPreview(views[i]);
                        }
                        else
                        {
                            animations[i].Play(initialStanding?"Idle":animations[i]["Sit"]!=null?"Sit":"Crouch");
                            animations[i].Sample();animations[i].Stop();
                        }
                    }
                    }finally{CabinVisualBudget0910.End(visualMark);}
                }
                if(animations[i]!=null&&(seatsChanged||(readiness>0||lastReadiness>0)&&Mathf.Abs(lastReadiness-readiness)>.0001f)){var clip=animations[i];clip.Play("StandUp");clip["StandUp"].speed=0;clip["StandUp"].normalizedTime=readiness;clip.Sample();clip.Stop();if(readiness==0){clip.Play(standing?"Idle":"Sit");clip.Sample();clip.Stop();}}
                var post=watch?.Place(place,ref local,ref yaw,animations[i]);
                if(post==null&&gunAtDoor!=null&&gunAtDoor[i])
                {
                    gunAtDoor[i]=false;
                    gunPoses[i]?.Settle();
                    if(watch!=null&&animations[i]!=null){animations[i].Play("Idle");animations[i].Sample();animations[i].Stop();}
                }
                views[i].transform.SetPositionAndRotation(carrier.transform.TransformPoint(local),carrier.transform.rotation*Quaternion.Euler(0,yaw,0));
                if(post!=null&&post.Move>=.97f)
                {
                    if(gunPoses==null){gunPoses=new WeaponAimPose[views.Length];gunAtDoor=new bool[views.Length];}
                    if(gunPoses[i]==null||created)
                        gunPoses[i]=new WeaponAimPose(views[i],cargo.definition.unitPrefab.GetComponent<Squad>().Members[i]);
                    gunAtDoor[i]=true;
                }
                if(CompactAirTransport.Is(carrier.definition)&&
                   (post!=null||created||seatsChanged||(readiness>0||lastReadiness>0)&&Mathf.Abs(lastReadiness-readiness)>.0001f))
                {
                    if(confined==null||confined.Length!=views.Length)confined=new CompactPassage[views.Length];
                    if(confined[i]==null||!confined[i].Matches(views[i]))confined[i]=new CompactPassage(views[i]);
                    bool low=CompactAirTransport.Vepr(carrier.definition);
                    confined[i].Fit(low,1f,0f,local.y,carrier.transform.up,Mathf.Abs(local.x));
                    if(post==null||post.Move<.97f)confined[i].Tuck(low,1f);
                }
                if(post!=null&&post.Move>=.97f)post.Aim(gunPoses[i]);
            }
            lastFieldLayout=layoutThisFrame;lastReadiness=readiness;hasRendered=true;lastCarrierPosition=carrier.transform.position;
            lastCarrierRotation=carrier.transform.rotation;lastSeatBase=SeatBase;
        }
        internal void CrashVisuals(Aircraft aircraft)
        {
            if(crashShown||aircraft==null||!CrashRagdollVisual.Available)return;
            if(cargo==null)cargo=GetComponent<MountedUnit>();
            if(cargo==null||cargo.ammo<=0||F.Get<bool>(cargo,"fired"))return;
            if(spec==null)
            {
                int team=Catalog.Definitions.FindIndex(d=>d==cargo.definition);
                if(team<0)return;spec=Catalog.Specs[team];
            }
            if(SeatBase<0&&Transport.RailSeat(aircraft,cargo)<0)return;
            // Native spent-cargo packet and actual squad snapshot can be
            // reordered. A preview already handed off is not another squad.
            bool handedOff=Squad.Live.Any(s=>s!=null&&s.CarrierId==aircraft.persistentID.Id&&
                s.SeatOffset==SeatBase&&s.Spec.Key==spec.Key&&s.Mode==SquadMode.Deploying);
            crashShown=true;
            if(handedOff||!previewOwnership.Visible(true,false)){HidePreviews();return;}
            Cabin.SeatPose seats=default;bool hasSeats=false;
            try{seats=new Cabin.SeatPose(aircraft);hasSeats=true;}
            catch(InvalidOperationException){}
            for(int i=0;i<spec.Members.Length;i++)
            {
                int place=Motorbikes.Slot(spec,SeatBase,spec.Members.Length-1-i);
                GameObject rig=views!=null&&i<views.Length?views[i]:null;bool temporary=rig==null;
                try
                {
                    if(temporary)
                    {
                        // Crash effect is not conditional on preview budget or
                        // camera visibility. Instantiate the exact role/faction
                        // at its seat, or at the mounted cabin origin if hidden.
                        rig=SoldierAppearance.SquadVisual(spec,spec.Members[i],transform,FactionUniform.For(aircraft),FactionUniform.Special(spec));
                        if(rig==null)continue;
                        var clip=rig.GetComponentInChildren<Animation>();
                        if(clip!=null&&clip["Idle"]!=null){clip.Play("Idle");clip.Sample();clip.Stop();}
                        SoldierAppearance.PoseCargoPreview(rig);
                    }
                    if(hasSeats)
                    {
                        seats.At(spec,place,out var local,out float yaw,out bool standing);
                        rig.transform.SetPositionAndRotation(aircraft.transform.TransformPoint(local),aircraft.transform.rotation*Quaternion.Euler(0,yaw,0));
                    }
                    else if(temporary)
                        rig.transform.SetPositionAndRotation(transform.position+aircraft.transform.right*(i%2==0?-.3f:.3f)+aircraft.transform.forward*(i/2*.35f),aircraft.transform.rotation);
                    CrashRagdollVisual.Spawn(rig,aircraft,null,place);
                }
                catch(Exception ex){Plugin.Log.LogWarning("Infantry crash cargo member visual skipped: "+ex.Message);}
                finally{if(temporary&&rig!=null)Destroy(rig);}
            }
            HidePreviews();
        }
        internal void Transfer(Squad s)
        {
            Ensure(true);if(carrier==null)return;
            CabinDefense.Handoff(carrier,cargo,s);
            if(PrimroseCompatibility.Is(carrier.definition)){s.SeatOffset=0;return;}
            if(KarTransport.Is(carrier.definition)){s.SeatOffset=Mathf.Max(0,SeatBase);return;}
            var layout=Cabin.For(carrier);s.SeatOffset=Mathf.Max(0,SeatBase);
            for(int i=0;i<s.Members.Length;i++)
            {
                var member=s.Members[i];int place=Motorbikes.Slot(s.Spec,s.SeatOffset,s.Members.Length-1-i);
                member.Part.transform.SetPositionAndRotation(carrier.transform.TransformPoint(Motorbikes.Seat(carrier,spec,place)),carrier.transform.rotation*Quaternion.Euler(0,Motorbikes.SeatYaw(carrier,spec,place),0));
                member.CabinStanding=Cabin.Standing(carrier,place)||TransportReadiness.Ready(carrier);
                if(views==null||views[i]==null)continue;
                var appearance=member.Part.GetComponent<SoldierAppearance>();
                if(appearance!=null){appearance.AdoptFromCabin(views[i],gunPoses?[i]);views[i]=null;
                    if(gunPoses!=null){gunPoses[i]=null;gunAtDoor[i]=false;}}
            }
        }
    }
}
