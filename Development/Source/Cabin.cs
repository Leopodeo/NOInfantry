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
            internal bool DoubleBenches;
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
                if(DoubleBenches&&seat%4<2)return seat%2==0?270f:90f;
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
            if(PrimroseCompatibility.Is(a.definition))return layouts[a.definition]=PrimroseCompatibility.PayloadLayout(a);
            if(MercatorCompatibility.Is(a.definition))return layouts[a.definition]=MercatorCompatibility.CabinLayout(a);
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
        internal static void Pose(Squad squad,Aircraft a)
        {
            var layout=For(a);int rank=0,alive=squad.AliveCount;
            foreach(var m in squad.Members)
            {
                if(m.Model.Dead||m.Part.hitPoints<=0)continue;
                int seat=Motorbikes.Slot(squad.Spec,squad.SeatOffset,alive-1-rank++);if(FieldOperators.Detached(m))continue;m.CabinStanding=Standing(a,seat)||TransportReadiness.Ready(a);
                m.Part.transform.SetPositionAndRotation(a.transform.TransformPoint(Motorbikes.Seat(a,squad.Spec,seat)),a.transform.rotation*Quaternion.Euler(0,Motorbikes.SeatYaw(a,squad.Spec,seat),0));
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
        internal static float WalkLength(Vector3 start,Vector3 entry,Vector3 cabinRight)
        {var aisle=Aisle(start,entry,cabinRight);float a=Vector3.Distance(start,aisle),b=Vector3.Distance(aisle,entry),r=Mathf.Min(.35f,Mathf.Min(a,b)*.45f);return a+b-2*r+(r<.01f?2*r:CornerTravel(r));}
        // Slow the tight aisle corner enough for a body to turn BEFORE the
        // next straight leg. Spatial rounding alone exceeded the yaw rate.
        private static float CornerTravel(float radius){return Mathf.Max(radius*1.623225f,DeploymentTempo.Walking*.70f);}
        internal static Vector3 Walk(Vector3 start,Vector3 entry,Vector3 cabinRight,float distance,out Vector3 direction)
        {
            var corner=Aisle(start,entry,cabinRight);float a=Vector3.Distance(start,corner),b=Vector3.Distance(corner,entry),r=Mathf.Min(.35f,Mathf.Min(a,b)*.45f);
            if(r<.01f)return Dismount.Point(start,corner,entry,distance,out direction);
            var before=corner+(start-corner)*(r/a);var after=corner+(entry-corner)*(r/b);float curve=CornerTravel(r);
            if(distance<a-r){direction=(corner-start).normalized;return Vector3.MoveTowards(start,before,Mathf.Max(0,distance));}
            if(distance<a-r+curve){float t=Mathf.Clamp01((distance-a+r)/curve);direction=((corner-before)*(1-t)+(after-corner)*t).normalized;return before*((1-t)*(1-t))+corner*(2*(1-t)*t)+after*(t*t);}
            direction=(entry-corner).normalized;return Vector3.MoveTowards(after,entry,distance-a+r-curve);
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
        internal int SeatBase=-1;
        private Aircraft carrier;
        private TeamSpec spec;
        private Vector3 lastCarrierPosition;
        private Quaternion lastCarrierRotation;
        private int lastSeatBase=int.MinValue;
        private FieldPassengerLayout lastFieldLayout;
        private bool hasRendered;private float lastReadiness=-1;
        private readonly CabinPreviewOwnership previewOwnership=new CabinPreviewOwnership();
        private float nextHandoffCheck;
        private void OnEnable(){previewOwnership.Reset();nextHandoffCheck=0;hasRendered=false;}
        private void LateUpdate(){Ensure();}
        // Disable only untransferred cargo-preview rigs, never the adopted squad rigs.
        private void HidePreviews()
        {
            if(views!=null)foreach(var view in views)if(view!=null&&view.activeSelf)view.SetActive(false);
            hasRendered=false;
        }
        internal void Ensure(bool force=false)
        {
            if(cargo==null)cargo=GetComponent<MountedUnit>();
            if(cargo==null||cargo.definition==null){HidePreviews();return;}
            if(!force&&(cargo.ammo<=0||F.Get<bool>(cargo,"fired")))
            {previewOwnership.Visible(false,false);nextHandoffCheck=0;HidePreviews();return;}
            carrier=cargo.attachedUnit as Aircraft;if(carrier==null)return;
            CabinPhysics.Fresh(cargo);
            if(PrimroseCompatibility.Is(carrier.definition)){PrimroseCompatibility.PayloadView(cargo);return;}
            if(KarTransport.Is(carrier.definition))return;
            int index=Catalog.Definitions.FindIndex(d=>d==cargo.definition);if(index<0)return;spec=Catalog.Specs[index];
            if(SeatBase<0)
            {
                var fresh=force?carrier.weaponStations.SelectMany(s=>s.Weapons).OfType<MountedUnit>().Where(c=>c!=null&&Catalog.Is(c.definition)&&c.gameObject.activeInHierarchy).Distinct().ToArray():Transport.Fresh(carrier);int found=Array.IndexOf(fresh,cargo);if(found<0)return;
                SeatBase=CargoBayOccupancy.FirstSeat(carrier,CargoBayOccupancy.ForLoadout(carrier));
                for(int i=0;i<found;i++)SeatBase+=Motorbikes.Spaces(fresh[i].definition.unitPrefab.GetComponent<Squad>().Spec);
            }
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
            float readiness=TransportReadiness.Progress(carrier);
            var layoutThisFrame=FieldCabin.Passengers(carrier);
            bool seatsChanged=layoutThisFrame!=lastFieldLayout;
            foreach(var view in views)if(view!=null)FactionUniform.Apply(view,FactionUniform.For(carrier),FactionUniform.Special(spec));
            if(!force&&hasRendered&&!seatsChanged&&Mathf.Abs(lastReadiness-readiness)<.0001f&&SeatBase==lastSeatBase&&
                (carrier.transform.position-lastCarrierPosition).sqrMagnitude<.000001f&&
                Quaternion.Angle(carrier.transform.rotation,lastCarrierRotation)<.02f&&
                Array.TrueForAll(views,v=>v!=null))return;
            var layout=Cabin.For(carrier);
            for(int i=0;i<views.Length;i++)
            {
                if(views[i]==null)
                {
                    views[i]=SoldierAppearance.CreateVisual(spec.Members[i]==Role.Sniper&&spec.Key!="SNIPER_TEAM"?Role.Rifle:spec.Members[i],transform,FactionUniform.For(carrier),FactionUniform.Special(spec));
                    if(views[i]==null)continue;
                    if(Motorbikes.Is(spec))Motorbikes.Preview(views[i]);
                    animations[i]=views[i].GetComponentInChildren<Animation>();
                    if(animations[i]!=null)
                    {
                        animations[i].cullingType=AnimationCullingType.BasedOnRenderers;
                        bool standing=Cabin.Standing(carrier,SeatBase+views.Length-1-i);
                        // The old baked Sit clip folds the legs incorrectly.
                        // Sample Idle and freeze the preview before applying the
                        // verified runtime seated bone correction.
                        if(Plugin.SeatedIKCorrection.Value&&!standing&&animations[i]["FastRope"]==null&&animations[i]["Idle"]!=null)
                        {
                            animations[i].Play("Idle");animations[i].Sample();animations[i].Stop();
                            SoldierAppearance.PoseCargoPreview(views[i]);
                        }
                        else
                        {
                            animations[i].Play(standing?"Idle":animations[i]["Sit"]!=null?"Sit":"Crouch");
                            animations[i].Sample();animations[i].Stop();
                        }
                    }
                }
                int place=Motorbikes.Slot(spec,SeatBase,views.Length-1-i);
                if(animations[i]!=null&&(seatsChanged||(readiness>0||lastReadiness>0)&&Mathf.Abs(lastReadiness-readiness)>.0001f)){var clip=animations[i];clip.Play("StandUp");clip["StandUp"].speed=0;clip["StandUp"].normalizedTime=readiness;clip.Sample();clip.Stop();if(readiness==0){clip.Play(Cabin.Standing(carrier,place)?"Idle":"Sit");clip.Sample();clip.Stop();}}
                views[i].transform.SetPositionAndRotation(carrier.transform.TransformPoint(Motorbikes.Seat(carrier,spec,place)),carrier.transform.rotation*Quaternion.Euler(0,Motorbikes.SeatYaw(carrier,spec,place),0));
            }
            lastFieldLayout=layoutThisFrame;lastReadiness=readiness;hasRendered=true;lastCarrierPosition=carrier.transform.position;
            lastCarrierRotation=carrier.transform.rotation;lastSeatBase=SeatBase;
        }
        internal void Transfer(Squad s)
        {
            Ensure(true);if(carrier==null)return;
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
                if(appearance!=null){appearance.Adopt(views[i]);views[i]=null;}
            }
        }
    }
}
