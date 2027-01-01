using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Selection belongs to the menu. Persist a unit ID across a redraw, not
    // the row number, because late deployment reports can reorder the rows.
    internal static partial class VcsDeployment
    {
        internal const byte PlatoonHold=0,PlatoonAI=1,PlatoonMove=2,PlatoonControl=3,
            PlatoonDetach=4,PlatoonForm=5,PlatoonStop=6,PlatoonHoldFire=7,PlatoonWeaponsFree=8;
        internal static int ShapeIndex=>(int)shape;
        internal static int GapIndex=>interval;
        internal static int ShapeCount=>shapeNames.Length;
        internal static int GapCount=>gaps.Length;
        internal static string ShapeLabel(int index)=>(uint)index<shapeNames.Length?shapeNames[index]:"";
        internal static string GapLabel(int index)=>(uint)index<gaps.Length?gaps[index]+" M":"";
        internal static void SetShape(int index)
        {
            if((uint)index<shapeNames.Length&&index!=ShapeIndex)Respace(index-ShapeIndex,false);
        }
        internal static void SetGap(int index)
        {
            if((uint)index<gaps.Length&&index!=GapIndex)Respace(index-GapIndex,true);
        }

        // Zero always means the whole platoon. Never reinterpret a missing
        // individual as the whole group.
        internal static uint PlatoonId(int row)=>row>=0?
            row<group.Count?group[row]:0u:row>=-WingCount?trackedIds[-row-1]:0u;
        static Unit RosterUnit(Player p,uint id)=>
            id!=0&&(group.Contains(id)||WingIndex(id)>0)?ResolveId(id,p):null;

        // Select the native icon without requesting a new seat or changing orders.
        internal static void SelectElementOnMap(Player p,uint id)
        {
            var target=MapUnit(RosterUnit(p,id));
            if(!target||!DynamicMap.i){Vcs.Notify("No current map contact for that unit");return;}
            if(!DynamicMap.mapMaximized)DynamicMap.i.Maximize();
            VcsManifest.ClearSelection();
            DynamicMap.i.UnselectAll();
            DynamicMap.i.SelectIcon(target);
            int row=group.IndexOf(id);
            if(row>=0)focus=row;
            Vcs.Notify("Selected    /    "+target.definition.unitName);
        }

        static string ElementBlock(Player p,Unit entry,byte op,bool single)
        {
            if(!entry)return "Unit unavailable";
            var target=MapUnit(entry);
            var team=entry.GetComponent<Squad>();
            bool foot=team&&entry==target;
            if(op==PlatoonHoldFire||op==PlatoonWeaponsFree)
            {
                if(team)
                {
                    // A remote pose stays visible for up to 600 ms after a
                    // release. Keep all friendly squad IDs in platoon packets.
                    // FirePermit checks each live lease on the host. A cached
                    // pose must never silently drop one member of a group order.
                    if(!team.Initialized||team.AliveCount<1||!SquadOwnership.CanCommand(team,p)||
                        single&&VcsLink.Assignment(team)!=0&&team!=VcsLink.Local)return "Choose an available friendly squad";
                    // Even while a carrier owns movement, the squad still owns
                    // its fire discipline. No authority over the pilot is implied.
                    return null;
                }
                return target is GroundVehicle&&!target.disabled&&!target.IsSlung()&&!target.GetComponent<FieldWeapon>()&&
                    (target!=VcsVehicle.Local||VcsVehicle.CanLeadPlatoon)?null:"Choose a friendly ground vehicle";
            }
            if(op==PlatoonControl)
            {
                if(foot)
                {
                    if(team==VcsLink.Local)return "Already controlling this squad";
                    if(!VcsLink.CanEnter(p))return "Land before changing units";
                    if(!SquadOwnership.CanCommand(team,p)||VcsRules.Leader(team)<0)return "No soldier available";
                    if(VcsLink.Assignment(team)!=0)return "Another player controls this squad";
                    return null;
                }
                return target is GroundVehicle hull?VcsVehicle.PlatoonEntryBlock(hull,p):"Select a ground unit";
            }
            if(op==PlatoonDetach)return WingNumber(target)>0?null:"Select a following unit";
            if(op==PlatoonForm)
            {
                if(FootMode)
                {
                    if(!foot)return "Select a squad on foot";
                    if(team==VcsLink.Local)return "This is the lead squad";
                    if(WingNumber(target)>0)return single?"Already following":null;
                    return ElementBlock(p,entry,PlatoonHold,single);
                }
                if(foot||!(target is GroundVehicle driver))return "Select an AI ground vehicle";
                if(driver==PlatoonLead)return "This is the lead vehicle";
                if(WingNumber(driver)>0)return single?"Already following":null;
                return VcsVehicle.PlatoonDriverBlock(driver,p,true);
            }
            if(foot)
            {
                if(team.Mode!=SquadMode.Ground||!team.Initialized||team.AliveCount<1)return "Squad unavailable";
                if(!SquadOwnership.CanCommand(team,p)||VcsLink.Assignment(team)!=0&&team!=VcsLink.Local)
                    return "Another player controls this squad";
                if(team.GroundPickupCarrier||team.F7PickupAircraft||team.AfterShelterPickup||
                    VcsTransport.Assigned(team)||VcsMedicalEvac.Waiting(team))return "Squad awaiting pickup";
                return null;
            }
            if(!(target is GroundVehicle vehicle))return "Select a ground unit";
            if(single&&vehicle==VcsVehicle.Local)return VcsVehicle.PlatoonLocalBlock(op);
            return VcsVehicle.PlatoonDriverBlock(vehicle,p,false);
        }

        // These are immediate local hints. Only the server can accept an
        // order, reserve a vehicle or transfer a station.
        internal static string PlatoonBlock(Player p,uint id,byte op)
        {
            if(op>PlatoonWeaponsFree||!p||!p.HQ||!MissionManager.IsRunning)return "Platoon unavailable";
            if(PlatoonPending)return "Waiting for platoon confirmation";
            if(pending!=0||VcsVehicle.Pending||VcsLink.Pending||VcsManifest.Pending||VcsDeath.Blocked)
                return "Waiting for assignment";
            if(op==PlatoonStop||op==PlatoonForm||op==PlatoonDetach)
            {
                var leader=PlatoonLead;
                if(op==PlatoonStop&&!Linked)return "No active escort";
                if(!leader||CommandKey==0)return StagedLead?"Waiting for lead vehicle":"Take control of a squad or vehicle";
                if(!StagedLead&&!FootMode&&!VcsVehicle.CanLeadPlatoon)return "Lead commander or senior crew required";
                if(op==PlatoonStop)return null;
            }
            if(id!=0)return ElementBlock(p,RosterUnit(p,id),op,true);
            if(op==PlatoonControl||op==PlatoonDetach)return "Select one unit";
            if(op==PlatoonForm&&Linked)return null;
            for(int i=0;i<group.Count;i++)
                if(ElementBlock(p,ResolveAt(i,p),op,false)==null)return null;
            for(int i=0;i<WingCount;i++)
                if(ElementBlock(p,ResolveId(trackedIds[i],p),op,false)==null)return null;
            return op==PlatoonForm?"Add an available AI unit":"No available units";
        }

        internal static bool PlatoonCommand(Player p,uint id,byte op,GlobalPosition mark=default,bool append=false)
        {
            string reason=PlatoonBlock(p,id,op);
            if(reason!=null){Vcs.Notify(reason);return false;}
            if(op==PlatoonHoldFire||op==PlatoonWeaponsFree)
                return SendFireOrder(p,id,op==PlatoonHoldFire);
            if(op==PlatoonStop)return SendPlatoon(PlatoonOp.Halt);
            if(op==PlatoonForm&&id==0)return SendPlatoon(Linked?PlatoonOp.Rally:PlatoonOp.Form);
            if(op==PlatoonMove)
            {
                if(!(Mathf.Abs(mark.x)<1e7f&&Mathf.Abs(mark.y)<1e7f&&Mathf.Abs(mark.z)<1e7f)||
                    !SquadCommandUI.TryMapGround(mark,out var ground))
                {Vcs.Notify("Choose reachable ground");return false;}
                mark=ground;
            }
            if(id!=0)
            {
                var entry=RosterUnit(p,id);
                if(!entry)return false;
                var target=MapUnit(entry);
                var vehicle=target as GroundVehicle;
                if(op==PlatoonControl)
                {
                    if(entry==target&&entry.TryGetComponent<Squad>(out var team))
                    {
                        VcsLink.Take(team,VcsRules.Leader(team));
                        return VcsLink.Pending||VcsLink.Local==team;
                    }
                    VcsVehicle.Take(vehicle);
                    return VcsVehicle.Pending||VcsVehicle.Local==vehicle;
                }
                // A menu detach releases the driver only. Its local entry stays
                // available for a later order. Insert can remove the entry too.
                if(op==PlatoonDetach)return SendPlatoon(PlatoonOp.Detach,vehicle);
                if(op==PlatoonForm)return SendPlatoon(Linked?PlatoonOp.Attach:PlatoonOp.Form,vehicle,id);
                if(vehicle&&vehicle==VcsVehicle.Local)return VcsVehicle.PlatoonLocalOrder(op,mark);
                if(op==PlatoonAI&&entry==target&&VcsLink.Local&&entry==VcsLink.Local.Vehicle)VcsLink.Release();
                return SendElements(p,new[]{id},op,mark,append);
            }
            var rows=new int[OrderLimit];
            int count=PlatoonRows(p,rows);
            var ids=new uint[count];
            for(int i=0;i<count;i++)ids[i]=PlatoonId(rows[i]);
            return SendElements(p,ids,op,mark,append);
        }
    }

    internal static partial class VcsVehicle
    {
        internal static bool CanLeadPlatoon=>Active&&mine.Ground&&!mine.Door&&
            (mine.Role==VehicleSeat.Commander||!Crewed(mine.Ground,VehicleSeat.Commander)&&
                (mine.Role==VehicleSeat.Driver||mine.Role==VehicleSeat.Gunner&&!Crewed(mine.Ground,VehicleSeat.Driver)));
        internal static string PlatoonEntryBlock(GroundVehicle v,Player p)
        {
            if(v==Local)return "Already controlling this vehicle";
            if(!VcsLink.CanEnter(p)&&!Riding(VcsLink.Local,v))return "Land before changing units";
            if(!Eligible(v))return "Vehicle unavailable or reserved";
            if(Crewed(v,VehicleSeat.Driver)&&Crewed(v,VehicleSeat.Commander)&&Crewed(v,VehicleSeat.Gunner))
                return "All stations occupied";
            return null;
        }
        internal static string PlatoonDriverBlock(GroundVehicle v,Player p,bool follow)
        {
            if(!v||v.disabled||v.IsSlung())return "Vehicle unavailable";
            if(Handling(v)||VcsTransport.Assigned(v))return "Transport assigned";
            if(Driving(v)||Crewed(v,VehicleSeat.Driver))return "Driver has control";
            if(follow&&(Crewed(v,VehicleSeat.Commander)||Crewed(v,VehicleSeat.Gunner)))return "Crew aboard";
            if(v.IsServer&&!CanDirectGroup(v,p,null))return "Vehicle already tasked or reserved";
            return null;
        }
        internal static string PlatoonLocalBlock(byte op)
        {
            if(op==VcsDeployment.PlatoonAI)return null;
            if(!Active||!mine.Ground||!mine.Ground.UnitCommand)return "No driver link";
            if(op==VcsDeployment.PlatoonMove?!CanMarkRoute:!mine.Helm)return "Driver has control";
            if(Handling(mine.Ground))return "Complete the transfer first";
            if(mine.Waiting!=0&&Time.unscaledTime<mine.ReplyBy)return "Waiting for crew";
            if(op==VcsDeployment.PlatoonMove)
            {
                if(mine.ParkBrake)return "Release PARK first";
                if(mine.Input.Brake&&!ConsoleRouteBrake)return "Release brake before moving";
                if(Time.unscaledTime<mine.NextMove)return "Waiting for driver";
            }
            return null;
        }
        internal static bool PlatoonLocalOrder(byte op,GlobalPosition mark)
        {
            if(op==VcsDeployment.PlatoonAI)Release();
            else if(op==VcsDeployment.PlatoonHold)CrewAction(RouteHold);
            else if(op==VcsDeployment.PlatoonMove)Order(mark.ToLocalPosition());
            else return false;
            return true;
        }
    }
}
