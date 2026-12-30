using System.Collections.Generic;using System.Linq;using UnityEngine;
namespace NOInfantry.Squads {
internal static class PayloadBalance {
sealed class Load {internal float Mass;internal Vector3 Moment;internal UnitPart Part;}
static readonly Dictionary<Rigidbody,Vector3> originals=new Dictionary<Rigidbody,Vector3>();
static readonly HashSet<Aircraft> balanced=new HashSet<Aircraft>();
internal static void Reset(){originals.Clear();balanced.Clear();}
static Vector3 PassengerMassPoint(Aircraft a,UnitPart part,TeamSpec spec,int slot,float lift)
{
 // A rearm or view refresh can briefly leave a manifest with old seat indices.
 // Carry the mass at the native part center during that gap, never at an
 // unverified seat and never drop its contribution from the payload.
 var field=FieldCabin.Passengers(a);
 Vector3 local;
 if(field!=null && slot>=0 && slot<field.Count)local=field.Seat(slot);
 else if(field==null && CargoBayOccupancy.TryPhysicalSeat(a,slot,out var seat))local=Cabin.For(a).Seat(seat);
 else
 {
  if(part==null||part.rb==null)return a.transform.position;
  var center=F.Get<Transform>(part,"centerOfMass");
  if(center!=null)return center.position;
  return originals.TryGetValue(part.rb,out var stock) ? part.rb.transform.TransformPoint(stock) : part.rb.worldCenterOfMass;
 }
 return a.transform.TransformPoint(local+(Motorbikes.Is(spec)?Motorbikes.Offset(a):Vector3.zero)+Vector3.up*lift);
}
internal static void Apply(Aircraft a,MountedUnit[] fresh,bool hasPassengers)
{
 if(a==null||a.cockpit==null)return;
 PayloadJointStability.Set(a,fresh.Length>0||hasPassengers);
 if(fresh.Length==0&&!hasPassengers&&!balanced.Remove(a))return;
 var loads=new Dictionary<Rigidbody,Load>();
 System.Action<UnitPart,float,Vector3> add=(part,mass,point)=>{if(part==null||part.rb==null)return;Load l;if(!loads.TryGetValue(part.rb,out l))loads[part.rb]=l=new Load{Part=part};l.Mass+=mass;l.Moment+=part.rb.transform.InverseTransformPoint(point)*mass;};
 foreach(var c in fresh){if(c==null||c.definition==null||c.definition.unitPrefab==null)continue;var s=c.definition.unitPrefab.GetComponent<Squad>();if(s==null||s.Members==null)continue;var preview=c.GetComponent<CabinPassengers>();int start=preview==null?0:preview.SeatBase;var part=F.Get<UnitPart>(c,"attachedPart")??PayloadStructure.For(a);float mass=c.GetMass()/Mathf.Max(1,s.Members.Length);for(int i=0;i<s.Members.Length;i++)add(part,mass,PassengerMassPoint(a,part,s.Spec,Motorbikes.Slot(s.Spec,start,i),.7f));}
 foreach(var s in Squad.Live){if(s==null||s.CarrierId!=a.persistentID.Id||s.Vehicle.disabled)continue;float memberMass=SupportTeams.CarriedMemberMass(s);for(int i=0,rank=0;i<s.Members.Length;i++){if(s.Members[i].Model.Dead||s.Members[i].Part.hitPoints<=0)continue;bool inside=s.Mode==SquadMode.Carried||s.Mode==SquadMode.Boarding&&s.Boarding!=null&&s.Boarding.Phases[i]>=2&&s.Boarding.Phases[i]<=5||s.Mode==SquadMode.Deploying&&s.Deployment!=null&&!s.Deployment.Outside(i)||s.Mode==SquadMode.Paradropping&&s.Flight!=null&&(s.Flight.Members[i].Phase==FlightPhase.Waiting||s.Flight.Members[i].Phase==FlightPhase.Roping);if(inside)add(PayloadStructure.For(a),memberMass,PassengerMassPoint(a,PayloadStructure.For(a),s.Spec,Motorbikes.Slot(s.Spec,s.SeatOffset,rank),.7f));rank++;}}
 var external=Stabo.Attached(a);
 if(external!=null)add(PayloadStructure.For(a),external.AliveCount*SupportTeams.CarriedMemberMass(external)+CSAR.ExternalCount(a)*95f,Stabo.LoadPoint(a));
 foreach(var load in FieldCabin.Payload())if(load.Carrier==a)add(PayloadStructure.For(a),load.Mass,load.Position);
 foreach(var p in CSAR.Passengers)if(p.Carrier==a&&p.Pilot!=null&&p.Phase==3)add(PayloadStructure.For(a),95,PassengerMassPoint(a,PayloadStructure.For(a),null,p.Seat,.65f));
 if(loads.Count>0)balanced.Add(a);
 foreach(var group in a.GetAllParts().Where(p=>p!=null&&p.rb!=null).GroupBy(p=>p.rb)){var body=group.Key;Load l;bool has=loads.TryGetValue(body,out l);var part=has?l.Part:group.FirstOrDefault(p=>p==a.cockpit)??group.First();Vector3 native;var center=F.Get<Transform>(part,"centerOfMass");if(center!=null)native=center.localPosition;else if(!originals.TryGetValue(body,out native)){native=body.centerOfMass;if(has)originals[body]=native;}if(has){if(!originals.ContainsKey(body))originals[body]=native;float baseMass=Mathf.Max(1,body.mass-l.Mass);body.centerOfMass=(native*baseMass+l.Moment)/(baseMass+l.Mass);}else if(originals.ContainsKey(body)){body.centerOfMass=native;originals.Remove(body);}}
}
}}
