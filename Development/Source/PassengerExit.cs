using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Resolve the exit before consuming a mount or moving the squad root. Previously
    // every order required a clear path behind the ramp, even for side-only airframes.
    internal static class PassengerExit
    {
        private static bool Reserved(Vector3 point, Squad owner)
        {
            foreach(var other in Squad.Live)
            {
                if(other==null||other==owner||other.Vehicle==null||other.Vehicle.disabled||
                    (other.Mode!=SquadMode.Ground&&other.Mode!=SquadMode.Deploying))continue;
                var d=point-other.transform.position;
                if(Mathf.Abs(d.y)<3f && d.x*d.x+d.z*d.z<42.25f)return true;
            }
            return false;
        }

        internal static Vector3 Position(Aircraft a,int slot,int seat,int count,bool bikes,Squad owner,out int portal)
        {
            portal=0;
            if(FieldCabin.BlocksTroopRamp(a))throw new InvalidOperationException(FieldCabin.BlockedTroopRampMessage);
            if(!Dismount.Enabled(a)&&!CompactAirTransport.Is(a.definition))
                return Transport.DropPosition(a,false,slot);
            var choices=DoorRouting.Options(a,DoorOperation.Ground);
            if(choices.Length==0)throw new InvalidOperationException("No permitted exit is free.");
            // The QS-46 has two sealed rows. Reserve a common destination
            // aft of the fuselage and check both paths, even for one squad.
            if(CompactAirTransport.Vandal(a.definition))
            {
                int first=Cabin.Seat(a,seat).x<0?-1:1;
                bool both=count>1&&choices.Length==2;
                if(both)
                {
                    if(!DoorRouting.Geometry(a,-1,true,out _,out _,out var left,owner?.Vehicle)||
                       !DoorRouting.Geometry(a,1,true,out _,out _,out var right,owner?.Vehicle))
                        throw new InvalidOperationException("Keep both troop bays clear for this squad.");
                    var forward=ParaFlight.Horizontal(a.transform.forward).normalized;
                    var lateral=Vector3.Cross(Vector3.up,forward);
                    if(!Dismount.ClearFirstLeg(a,left,-1,out var port)||
                       !Dismount.ClearFirstLeg(a,right,1,out var starboard))
                        throw new InvalidOperationException("Keep the paths around both landing legs clear.");
                    var center=(left+right)*.5f;
                    for(int i=0;i<9;i++)
                    {
                        var guess=center-forward*(14+6*(i/3))+lateral*((i%3==0?0:i%3==1?-1:1)*6f);
                        if(!WalkSurface.GroundNear(guess,owner?.Vehicle,a,Plugin.GroundHeight.Value,5,6,out var area)||
                            Reserved(area,owner)||!WalkSurface.Free(area,owner?.Vehicle,a))continue;
                        if(!Dismount.ClearAssemblyFrom(a,port,area,count,-1)||
                           !Dismount.ClearAssemblyFrom(a,starboard,area,count,1))continue;
                        portal=first;return area;
                    }
                    throw new InvalidOperationException("Leave a clear space behind the Vandal to assemble both rows.");
                }
            }
            int preferred=bikes?0:DoorAssignments.PickSeats(a,DoorOperation.Ground,owner,seat,count);
            if(CompactAirTransport.Vandal(a.definition))preferred=Cabin.Seat(a,seat).x<0?-1:1;
            for(int option=-1;option<choices.Length;option++)
            {
                int side=option<0?preferred:choices[option];
                if(option>=0&&(side==preferred||CompactAirTransport.Vandal(a.definition))||bikes&&side!=0||Array.IndexOf(choices,side)<0)continue;
                if(!DoorRouting.Geometry(a,side,true,out var entry,out var lip,out var start,owner?.Vehicle))continue;
                var outward=side==0?-a.transform.forward:a.transform.right*side;
                outward.y=0;outward.Normalize();
                var across=Vector3.Cross(Vector3.up,outward);
                float spread=1;
                for(int i=0;i<count;i++)spread=Mathf.Max(spread,GroundFormation.CompactSlot(i,count).magnitude);
                float distance=spread+(side==0?10:8);
                // The first location is straight ahead of the exit. Try offset lanes
                // and a second ring before considering a different permitted door.
                for(int attempt=0;attempt<15;attempt++)
                {
                    int lane=attempt%5;
                    float bias=lane==0?0:((lane+1)/2)*(((lane+slot)&1)==0?1:-1)*Mathf.Max(7f,spread*2);
                    // On a pad, a shorter lane can keep all the feet on the
                    // same surface. Do not force a squad off an otherwise clear edge.
                    float reach=attempt<5?distance:attempt<10?spread+4.4f:distance+7f;
                    var guess=start+outward*reach+across*bias;
                    if(!WalkSurface.GroundNear(guess,owner?.Vehicle,a,Plugin.GroundHeight.Value,5,6,out var point)||
                       Reserved(point,owner)||!WalkSurface.Free(point,owner?.Vehicle,a))continue;
                    if(!Dismount.ClearAssemblyFrom(a,start,point,count,side))continue;
                    portal=side;
                    return point;
                }
            }
            throw new InvalidOperationException("No clear path from the selected doors to a regrouping area. Clear the exit or reposition the aircraft.");
        }
    }
}
