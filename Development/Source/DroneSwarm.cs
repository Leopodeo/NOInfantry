using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class DroneSwarm
    {
        internal const float MinimumRadius=150f, MaximumRadius=6000f, DefaultRadius=800f;
        private static readonly List<DroneSwarm> active=new List<DroneSwarm>();
        private static float nextAllocation;
        private FactionHQ faction;
        private GlobalPosition center;
        private float radius;
        private readonly List<DroneFlight> members=new List<DroneFlight>();

        internal bool Contains(Unit target)
        {
            if(target==null||target.disabled||target is Aircraft||target is Missile||
                target.HQ.Value==null||target.HQ.Value==faction)return false;
            var position=target.GlobalPosition();
            float x=position.x-center.x,z=position.z-center.z;
            return x*x+z*z<=radius*radius;
        }

        internal static string Start(FactionHQ hq,uint[] ids,GlobalPosition center,float radius)
        {
            if(!MissionManager.IsRunning||!ReconDrones.ValidPoint(center)||
                !(radius>=MinimumRadius&&radius<=MaximumRadius))return "Choose a valid swarm area.";
            var selection=ReconDrones.For(hq).Where(d=>!d.ReconOnly&&ids.Contains(d.Id)&&d.Airframe!=null&&
                !d.Airframe.Aircraft.disabled).ToArray();
            if(selection.Length<2)return "Select at least two active friendly drones.";
            var plan=new DroneSwarm{faction=hq,center=center,radius=radius};
            var contacts=plan.Contacts();
            if(contacts.Length==0)return "No reported hostile ground or naval targets in the swarm area.";
            int assigned=plan.Assign(selection,contacts);
            if(assigned==0)return "None of the selected drones could reach a target in the area.";
            active.Add(plan);
            return $"Swarm assigned {assigned} of {selection.Length} drones across {plan.members.Select(d=>d.StrikeTargetId).Distinct().Count()} targets.";
        }

        private Unit[] Contacts()=>NativeContacts.For(faction).Where(target=>
            Contains(target)&&DroneStrike.ReportedTarget(faction,target.persistentID.Id)!=null).ToArray();

        // Native unit data gives specialist defenses priority and gives more
        // slots to harder buildings after each available contact gets coverage.
        private static float Priority(Unit unit)
        {
            var definition=unit.definition;
            float extra=definition.roleIdentity.antiAir>=.7f?2f:0f;
            if(unit is Building)
                extra+=Mathf.Clamp(definition.damageTolerance*.035f+definition.armorTier*.25f,.5f,3f);
            return 1f+extra;
        }

        private int Assign(IEnumerable<DroneFlight> available,Unit[] targets)
        {
            int count=0;
            var inbound=members.Where(d=>d.Swarm==this&&d.StrikeTargetId!=0)
                .GroupBy(d=>d.StrikeTargetId).ToDictionary(group=>group.Key,group=>group.Count());
            int Inbound(Unit unit)=>inbound.TryGetValue(unit.persistentID.Id,out int n)?n:0;
            foreach(var drone in available.OrderBy(d=>d.Id))
            {
                var at=drone.Position.ToLocalPosition();
                foreach(var target in targets.OrderBy(t=>Inbound(t)>0)
                    .ThenByDescending(t=>Priority(t)/(1f+Inbound(t)))
                    .ThenBy(t=>(t.transform.position-at).sqrMagnitude).ThenBy(t=>t.persistentID.Id))
                {
                    uint previous=drone.StrikeTargetId;
                    if(!DroneStrike.AssignSwarm(drone,target))continue;
                    if(previous!=0&&previous!=target.persistentID.Id&&drone.Swarm==this&&inbound.TryGetValue(previous,out int old))
                        inbound[previous]=old-1;
                    inbound[target.persistentID.Id]=Inbound(target)+1;
                    if(drone.Swarm!=this)
                    {
                        drone.Automatic?.Release();
                        drone.Swarm=this;
                        members.Add(drone);
                    }
                    count++;
                    break;
                }
            }
            return count;
        }

        internal static void Tick()
        {
            if(active.Count==0||Time.time<nextAllocation)return;
            nextAllocation=Time.time+1f;
            for(int i=active.Count-1;i>=0;i--)
            {
                var plan=active[i];
                plan.members.RemoveAll(drone=>drone.Swarm!=plan||drone.Airframe==null||
                    drone.Age>=DroneFlight.Duration||drone.Airframe.Aircraft.disabled);
                if(plan.members.Count==0){active.RemoveAt(i);continue;}
                var contacts=plan.Contacts();
                plan.Assign(plan.members.Where(drone=>drone.StrikeTargetId==0).ToArray(),contacts);
                // Newly reported contacts can take a spare drone from a
                // redundant assignment. Leave committed runs alone.
                var uncovered=contacts.Where(target=>!plan.members.Any(drone=>
                    drone.StrikeTargetId==target.persistentID.Id)).ToList();
                foreach(var drone in plan.members)
                {
                    if(uncovered.Count==0)break;
                    if(drone.Committing||drone.StrikeTargetId==0||plan.members.Count(d=>d.StrikeTargetId==drone.StrikeTargetId)<2)continue;
                    if(plan.Assign(new[]{drone},uncovered.ToArray())>0)
                        uncovered.RemoveAll(target=>target.persistentID.Id==drone.StrikeTargetId);
                }
                if(plan.members.Any(drone=>drone.StrikeTargetId!=0))continue;
                foreach(var drone in plan.members)drone.Swarm=null;
                active.RemoveAt(i);
            }
        }

        internal static void Reset()
        {
            active.Clear();
            nextAllocation=0;
        }
    }
}
