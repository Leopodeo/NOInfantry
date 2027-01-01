using System;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class EngineeringWork
    {
        // Reserved progress code, outside the construction recipe table.
        internal const byte RepairIndex=254;
        internal const float RepairSeconds=3f, RepairDistance=18f;
        private Unit repairTarget;
        private UnitPart repairPart;
        private GlobalPosition repairAnchor;
        private uint repairRevision,repairId,repairNet;
        private float repairTimeout;
        private ulong repairOwner;

        private static bool LivePart(Unit unit,UnitPart part)
        {
            if(!part||part.parentUnit!=unit||part.IsDetached()||!(part.hitPoints>0&&part.hitPoints<=100f)||
                !part.id.IsValid||unit.damageables==null||part.id.Index>=unit.damageables.Count)return false;
            var slot=unit.damageables[part.id.Index];
            return !slot.Removed&&ReferenceEquals(slot.Damageable,part);
        }

        // Do not repair a dead part, an already detached component, or the
        // infantry proxy. One native part at a time, most damaged first.
        private static UnitPart NextPart(Unit target)
        {
            UnitPart worst=null;
            if(target.partLookup==null)return null;
            foreach(var part in target.partLookup)
            {
                if(!LivePart(target,part))
                {
                    // Native building completion touches every part.
                    if(target is Building)return null;
                    continue;
                }
                if(part.hitPoints<100&&(!worst||part.hitPoints<worst.hitPoints))worst=part;
            }
            return worst;
        }
        internal static int RepairCost(UnitPart part)=>Mathf.Clamp(Mathf.CeilToInt((100f-part.hitPoints)/5f),1,20);
        private static GlobalPosition RepairPoint(Unit target)=>target is Building b?
            b.RepairPosition:target.transform.position.ToGlobalPosition();

        private static string RepairCheck(Squad s,Unit target,out UnitPart part)
        {
            part=null;
            if(!s||!s.Initialized||!s.Vehicle||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||
                !SupportTeams.Engineer(s.Spec)||s.AliveCount<1||s.Vehicle.IsSlung()||
                s.GroundPickupCarrier!=null||s.AfterShelterPickup!=null||s.ChargeOrder!=null||
                s.F7PickupAircraft&&s.F7PickupRevision==s.GroundOrderRevision||
                s.Passage!=null||s.ShelterSlots!=null||SFRescue.Owns(s)||FieldOperators.Count(s)>0)
                return "Select deployed engineers free of other duties.";
            if(!target||target.disabled||!target.gameObject.activeInHierarchy||
                !target.persistentID.IsValid||target.NetId==0||!s.Vehicle.NetworkHQ||
                target.NetworkHQ!=s.Vehicle.NetworkHQ||target==s.Vehicle||target.TryGetComponent<Squad>(out _))
                return "Choose an operational friendly vehicle, aircraft or structure.";
            if(!(target is GroundVehicle||target is Aircraft||target is Building))return "Cannot repair this unit.";
            if(!((RepairPoint(target)-s.transform.position.ToGlobalPosition()).sqrMagnitude<=500f*500f))
                return "Select a target within 500 m of the engineers.";
            if(target is Building structure)
            {
                if(!structure.NeedsRepair()||!structure.IsRepairable())return "This structure is not ready for repairs.";
            }
            else
            {
                if(target.IsSlung()||target.TryGetComponent<FieldWeapon>(out var field)&&
                    (field.Mobility?.Carried==true||FieldCabin.CarrierId(field)!=0))
                    return "Unload the vehicle or emplacement before repairing it.";
                if(target.rb&&!(target.rb.linearVelocity.sqrMagnitude<=.25f))
                    return "Stop the vehicle before repairs.";
                // IsLanded alone permits hovering just under 5 m. CheckRadarAlt
                // subtracts the spawn offset and marks touchdown at 0.2 m.
                if(target is Aircraft a&&(!a.IsLanded()||!(a.radarAlt<=.2f)))
                    return "Land and park the aircraft before repairs.";
            }
            part=NextPart(target);
            if(!part)return "No damaged, intact parts to repair.";
            int cost=RepairCost(part);
            if(SupportTeams.Materials(s)<cost)return "Repair needs "+cost+" supplies for the next part.";
            if(!(target is Building)&&!WalkSurface.GroundNear(target.transform.position,target,null,0,1.5f,
                target is Aircraft aircraft&&aircraft.definition?Mathf.Max(5f,aircraft.definition.spawnOffset.y+1f):5f,out _))
                return "Set the vehicle on solid ground before repairs.";
            return null;
        }
        internal static bool RepairEligible(Squad s,Unit target,out string reason)
        {
            reason=RepairCheck(s,target,out _);
            return reason==null;
        }

        private static bool RepairAccess(Vector3 from,Unit target)
        {
            var point=RepairPoint(target).ToLocalPosition();
            if(!((point-from).sqrMagnitude<=RepairDistance*RepairDistance))return false;
            // Do not work through an intervening hillside or wall.
            if(!Physics.Linecast(from+Vector3.up*1.35f,point+Vector3.up*1.35f,out var obstruction,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))return true;
            return WalkSurface.Owner(obstruction.collider)==target;
        }
        private static bool Approach(Squad s,Unit target,out GlobalPosition stop)
        {
            stop=default;
            var at=RepairPoint(target).ToLocalPosition();
            var toward=s.transform.position-at;toward.y=0;
            if(toward.sqrMagnitude<.01f)toward=Vector3.forward;
            toward.Normalize();
            // The route ends beside the vehicle, never beneath its chassis.
            for(int i=0;i<8;i++)
            {
                float turn=((i+1)/2)*(i%2==0?45:-45);
                var edge=at+Quaternion.Euler(0,turn,0)*toward*13f;
                if(!WalkSurface.GroundNear(edge,s.Vehicle,null,Plugin.GroundHeight.Value,4,6,out var foot)||
                    !WalkSurface.Free(foot,s.Vehicle,null)||!RepairAccess(foot,target))continue;
                stop=foot.ToGlobalPosition();return true;
            }
            return false;
        }

        internal static bool StartRepair(Squad s,Unit target,Player player,out string message)
        {
            message="Select engineers you can command.";
            if(!s||!s.Server||!SquadOwnership.CanCommand(s,player)||!target||!target.IsServer||
               !s.TryGetComponent<EngineeringWork>(out var work))return false;
            if(work.ordered){message="Engineers already have a project.";return false;}
            message=RepairCheck(s,target,out var part);
            if(message!=null)return false;
            bool ready=RepairAccess(s.transform.position,target);
            GlobalPosition stop=s.transform.position.ToGlobalPosition();
            if(!ready&&(!Approach(s,target,out stop)||!GroundMovement.SetDestination(s,stop,true)))
            {message="No accessible repair position. Move closer on open ground.";return false;}
            if(ready)NavigationPolicy.Hold(s);
            work.squad=s;work.builder=player;work.site=stop;work.recipe=RepairIndex;work.withdrawUntil=0;
            work.repairAnchor=RepairPoint(target);work.repairTarget=target;
            work.repairId=target.persistentID.Id;work.repairNet=target.NetId;
            work.repairRevision=s.GroundOrderRevision;work.repairOwner=s.CommandOwner;
            work.repairTimeout=Time.time+300f;
            work.repairPart=part;work.completes=ready?Time.time+RepairSeconds:0;
            work.ordered=true;
            message=(ready?"Repairing ":"Moving to repair ")+target.unitName+". Next part costs "+RepairCost(part)+" supplies.";
            return true;
        }

        private void FinishRepair(string reason)
        {
            bool halt=ordered&&completes==0&&squad&&squad.Vehicle&&!squad.Vehicle.disabled&&
                squad.Mode==SquadMode.Ground&&squad.GroundOrderRevision==repairRevision&&
                (squad.HasDestination||squad.BlockedRetryAt>0)&&(squad.Destination-site).sqrMagnitude<1;
            var issuer=builder;
            ordered=false;completes=0;repairTarget=null;repairPart=null;repairId=repairNet=0;builder=null;
            if(halt)NavigationPolicy.Hold(squad);
            if(reason!=null&&issuer&&squad&&squad.Vehicle&&issuer.HQ==squad.Vehicle.NetworkHQ)RepairNotice(issuer,reason);
        }

        private void TickRepair()
        {
            var target=repairTarget;
            if(!builder||!SquadOwnership.CanCommand(squad,builder)||squad.CommandOwner!=repairOwner||
               squad.GroundOrderRevision!=repairRevision||!target||!target.IsServer||
               target.NetId!=repairNet||target.persistentID.Id!=repairId)
            {FinishRepair("Repair cancelled. The order or target changed.");return;}
            if((RepairPoint(target)-repairAnchor).sqrMagnitude>2.25f)
            {FinishRepair("Repair stopped. Target moved.");return;}
            var reason=RepairCheck(squad,target,out var part);
            if(reason!=null){FinishRepair(reason);return;}
            bool near=RepairAccess(squad.transform.position,target);
            if(completes==0)
            {
                if(!near)
                {
                    if(Time.time>repairTimeout||!squad.HasDestination&&squad.BlockedRetryAt<=0)
                        FinishRepair("Repair stopped. Engineers could not reach the target.");
                    return;
                }
                NavigationPolicy.Hold(squad);repairRevision=squad.GroundOrderRevision;
                repairPart=part;completes=Time.time+RepairSeconds;
                return;
            }
            if(!near||squad.HasDestination||squad.WalkingSpeed>.1f)
            {FinishRepair("Repair stopped. Engineers left their work position.");return;}
            if(part!=repairPart)
            {repairPart=part;completes=Time.time+RepairSeconds;return;}
            if(Time.time<completes)return;
            int cost=RepairCost(part);
            float before=part.hitPoints;
            try
            {
                // All checks, the native part reset and payment share one host
                // tick. Another team completing the same part cannot bill twice.
                part.Repair();
                if(part.hitPoints!=100f||!SupportTeams.Spend(squad,cost))
                {
                    part.hitPoints=before;
                    FinishRepair("Repair stopped. Unable to complete this part.");return;
                }
            }
            catch(Exception e)
            {
                if(part)part.hitPoints=before;
                Plugin.Log.LogWarning("Field repair failed: "+e.Message);
                FinishRepair("Repair failed.");return;
            }
            var nextPart=NextPart(target);
            bool finishedBuilding=!nextPart&&target is Building;
            if(finishedBuilding&&!target.disabled)
            {
                try { ((Building)target).Repair(squad.Vehicle,1f); }
                catch(Exception e)
                {
                    finishedBuilding=false;
                    Plugin.Log.LogWarning("Field repair completion failed: "+e.Message);
                }
            }
            SendRepair(target,part,finishedBuilding);
            if(!nextPart){FinishRepair("Repairs complete on "+target.unitName+".");return;}
            if(SupportTeams.Materials(squad)<RepairCost(nextPart))
            {FinishRepair("Repair stopped. More construction supplies needed.");return;}
            repairPart=nextPart;completes=Time.time+RepairSeconds;
        }
    }
}
