using System;using System.Linq;using System.Collections.Generic;using UnityEngine;
namespace NOInfantry.Squads {
internal static class DoorAssignments {
static readonly Dictionary<uint,Dictionary<int,int>> plans=new Dictionary<uint,Dictionary<int,int>>();
internal static void Clear(Aircraft a){plans.Remove(a.persistentID.Id);}
static float Distance(Aircraft a,int seat,int count,int portal){Vector3 inside;if(!DoorRouting.Frame(a,portal,out inside))return float.MaxValue;float sum=0;for(int i=0;i<count;i++)sum+=Cabin.WalkLength(a.transform.TransformPoint(Cabin.Seat(a,seat+i)),inside,a.transform.right);return sum/Mathf.Max(1,count);}
internal static void Plan(Aircraft a,DoorOperation op,IEnumerable<KeyValuePair<int,int>> manifest){
 var result=Preview(a,op,manifest);
 if(result!=null)plans[a.persistentID.Id]=result;
}
// The pilot must forecast the exact seat-to-door policy without reserving
// a door or changing a pilot's active ground or airborne release.
internal static Dictionary<int,int> Preview(Aircraft a,DoorOperation op,IEnumerable<KeyValuePair<int,int>> manifest){
 var rows=manifest.ToList();var doors=DoorRouting.Options(a,op);if(doors.Length==0)return null;
 var loads=doors.ToDictionary(p=>p,p=>0);var result=new Dictionary<int,int>();
 if(op==DoorOperation.Ground&&loads.ContainsKey(0)){
  var fresh=Transport.Fresh(a);var carried=Transport.Carried(a);
  foreach(var row in rows.ToArray()){
   bool bike=fresh.Any(c=>Motorbikes.Is(c.definition.unitPrefab.GetComponent<Squad>().Spec)&&c.GetComponent<CabinPassengers>()?.SeatBase==row.Key)||carried.Any(s=>Motorbikes.Is(s.Spec)&&s.SeatOffset==row.Key);
   if(bike){result[row.Key]=0;loads[0]+=row.Value;rows.Remove(row);}
  }
 }

 // Choose the closest remaining squad/entrance pair among equally loaded
 // doors. Six equal squads give exactly two squads per entrance.
 while(rows.Count>0){int least=loads.Values.Min(),winner=0,door=doors[0];float score=float.MaxValue;
  for(int i=0;i<rows.Count;i++)foreach(int p in doors)if(loads[p]==least){float d=Distance(a,rows[i].Key,rows[i].Value,p);if(d<score){score=d;winner=i;door=p;}}
  var row=rows[winner];result[row.Key]=door;loads[door]+=row.Value;rows.RemoveAt(winner);
 }return result;
}
internal static int Pick(Aircraft a,DoorOperation op,Squad s){return PickSeats(a,op,s,s.SeatOffset,s.AliveCount);}
internal static int PickSeats(Aircraft a,DoorOperation op,Squad s,int seat,int count){Dictionary<int,int> plan;int p;if(plans.TryGetValue(a.persistentID.Id,out plan)&&plan.TryGetValue(seat,out p))return p;
 var doors=DoorRouting.Options(a,op);if(doors.Length==0)throw new InvalidOperationException("No permitted deployment entrance.");
 var load=doors.ToDictionary(d=>d,d=>Squad.Live.Where(t=>t!=null&&t!=s&&t.CarrierId==a.persistentID.Id).Sum(t=>op==DoorOperation.Ground&&t.Mode==SquadMode.Deploying&&t.Deployment!=null&&t.Deployment.Portal==d?t.AliveCount:op==DoorOperation.Air&&t.Mode==SquadMode.Paradropping&&t.Flight!=null&&t.Flight.Portal==d?t.Flight.Waiting:0));
 return doors.OrderBy(d=>load[d]).ThenBy(d=>Distance(a,seat,count,d)).First();
}
internal static int Pickup(Aircraft aircraft,Squad squad)
{
 var loads=new Dictionary<int,int>();
 foreach(int portal in DoorRouting.Options(aircraft,DoorOperation.Pickup))loads[portal]=0;
 foreach(var other in Squad.Live)
 {
  if(other==null||other==squad||other.CarrierId!=aircraft.persistentID.Id||other.Mode!=SquadMode.Boarding||other.Boarding==null)continue;
  var boarding=other.Boarding;
  for(int i=0;i<other.Members.Length;i++)
   if(boarding.Phases[i]<2||boarding.Phases[i]>=6)
    if(other.Members[i].Part.hitPoints>0&&loads.ContainsKey(boarding.Portals[i]))loads[boarding.Portals[i]]++;
 }
 var living=squad.Members.Where(m=>!m.Model.Dead&&m.Part.hitPoints>0).ToArray();
 if(living.Length==0)return 99;
 int best=99,load=int.MaxValue;float cost=float.PositiveInfinity;
 foreach(var door in loads)
 {
  if(door.Value>load||!DoorRouting.Geometry(aircraft,door.Key,true,out _,out _,out var approach,squad.Vehicle))continue;
  float distance=living.Sum(m=>(m.Part.transform.position-approach).sqrMagnitude);
  if(door.Value==load&&distance>=cost)continue;
  best=door.Key;load=door.Value;cost=distance;
 }
 return best;
}
internal static int Rope(Aircraft a,AirDrop current,int index,Dictionary<int,FastRope.Lane> lanes,Vector3 start){
 var loads=lanes.Keys.ToDictionary(p=>p,p=>0);
 for(int j=0;j<index;j++){var m=current.Members[j];if(m.Phase==FlightPhase.Waiting&&loads.ContainsKey(m.ExitLane))loads[m.ExitLane]++;}
 foreach(var s in Squad.Live){if(s==null||s.CarrierId!=a.persistentID.Id||s.Flight==null||s.Flight==current||!s.Flight.RopeMode)continue;var f=s.Flight;
  for(int j=0;j<f.Members.Length;j++){if(f==current&&j>=index)break;var m=f.Members[j];if(m.Phase==FlightPhase.Waiting&&loads.ContainsKey(m.ExitLane))loads[m.ExitLane]++;}}
 return lanes.Keys.OrderBy(p=>loads[p]).ThenBy(p=>Cabin.WalkLength(start,lanes[p].Inside,a.transform.right)).First();
}
}}
