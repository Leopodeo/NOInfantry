using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        const byte AirLift=14;
        const int LiftPrice=3;
        static AircraftDefinition airChoice;
        sealed class FlightBatch
        {
            internal AircraftDefinition Type;
            internal Aircraft Aircraft;
            internal readonly List<Squad> Teams=new(Limit);
            internal readonly List<int> Blocks=new(Limit);
            internal bool HasSelection;
        }

        // Entries use a bounded UTF-8 catalogue key, never an aircraft array
        // index. Client and host can load their aircraft packs in any order.
        static void WriteLifts(BinaryWriter w,List<Item> items)
        {
            foreach(var entry in items)
            {
                if(!entry.Air)continue;
                var key=Encoding.UTF8.GetBytes(entry.Type.jsonKey);
                // The high bit is unused by valid keys (maximum 120 bytes).
                // Auto seating keeps the original packet byte-for-byte.
                w.Write((byte)(key.Length|(entry.Section==0?0:128)));
                if(entry.Section!=0)w.Write(entry.Section);
                w.Write(key);
            }
        }
        static bool ReadLift(Player p,SavedAirbase field,byte[] b,ref int offset,ref Item entry)
        {
            if(entry.Team>=Catalog.Specs.Length||entry.Seat>=Catalog.Specs[entry.Team].Members.Length||
                entry.Index<0||entry.Index>=Catalog.Specs.Length||offset>=b.Length)return false;
            int n=b[offset++];
            if((n&128)!=0)
            {
                if(offset>=b.Length||b[offset]<1||b[offset]>2)return false;
                entry.Section=b[offset++];n&=127;
            }
            if(n<1||n>120||offset+n>b.Length)return false;
            string key=Encoding.UTF8.GetString(b,offset,n);
            offset+=n;
            foreach(var type in VcsTransport.DeploymentLifts(p,field,Catalog.Specs[entry.Index]))
                if(type&&type.jsonKey==key){entry.Type=type;entry.Seats=VcsTransport.LiftSeats(type);return true;}
            return false;
        }
        // First fit in visible row order. Recompute the fare when removing
        // a row, so one aircraft is always billed once even after edits.
        static Item AssignLift(Item item,List<Item> items,int count)
        {
            if(!item.Air||!item.Type||item.Index<0)return item;
            item.Flight=count;
            item.Block=ReserveBlock(item,null,0,count);
            for(int i=0;i<count;i++)
            {
                var prior=items[i];
                if(!prior.Air||prior.Flight!=i||prior.Type!=item.Type)continue;
                var block=ReserveBlock(item,items,count,i);
                if(block>=0){item.Flight=i;item.Block=block;break;}
            }
            item.Fare=item.Flight==count?LiftPrice:0;
            return item;
        }
        static void RemoveAt(int n)
        {
            cart.RemoveAt(n);
            for(int i=n;i<cart.Count;i++)cart[i]=AssignLift(cart[i],cart,i);
            status=null;
        }
        static string RideLabel(Item e)
        {
            if(!e.Air)return e.Armor?e.Group.Code:carriers[e.Carrier];
            string name=e.Type?e.Type.unitName:"Unavailable";
            if(name.Length>17)name=name.Substring(0,16)+"…";
            return name+"  "+(char)('A'+e.Flight)+(e.Section==0?"":e.Section==1?" F":" R");
        }
        static int availableSeats;
        static void CycleRide(int delta)
        {
            if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ)return;
            var baseItem=Choice;
            var lifts=baseItem.Index>=0&&baseItem.Index<Catalog.Specs.Length?
                VcsTransport.DeploymentLifts(p,site,Catalog.Specs[baseItem.Index]):new List<AircraftDefinition>();
            int count=PositionFirst+lifts.Count;
            int index=carrier==AirLift?PositionFirst+lifts.IndexOf(airChoice):carrier;
            for(int i=0;i<count;i++)
            {
                index=(index+delta+count)%count;
                carrier=index<PositionFirst?index:AirLift;
                airChoice=carrier==AirLift?lifts[index-PositionFirst]:null;
                availableSeats=airChoice?VcsTransport.LiftSeats(airChoice):0;
                var pick=Choice;
                if(!pick.Valid()||pick.Fly&&!LiftFor(p,site,pick))continue;
                status=null;return;
            }
            carrier=0;airChoice=null;availableSeats=0;
        }

        // Probe the same door geometry as vanilla boarding. Prefer the
        // centreline of the ramp, then try offset lanes and side portals.
        // Set the soldier pose, ground proxy and navigation cache together.
        internal static bool StageRiders(Aircraft a,List<Squad> teams)
        {
            if(!a||teams==null||teams.Count==0)return false;
            var rotation=Quaternion.Euler(0,a.transform.eulerAngles.y,0);
            var positions=new Vector3[teams.Count];
            var feet=new Vector3[teams.Count][];
            for(int i=0;i<teams.Count;i++)
            {
                var s=teams[i];
                if(!s||!s.Server||s.Mode!=SquadMode.Ground||!s.Initialized||!s.Vehicle.rb)return false;
                int size=s.Members.Length;
                feet[i]=new Vector3[size];
                bool found=false;
                foreach(int portal in DoorRouting.Options(a,DoorOperation.Pickup))
                {
                    if(!DoorRouting.Geometry(a,portal,true,out _,out _,out var step,s.Vehicle))continue;
                    var outward=rotation*(portal==0?Vector3.back:Vector3.right*portal);
                    var lateral=Vector3.Cross(Vector3.up,outward);
                    for(int j=0;j<20&&!found;j++)
                    {
                        int lane=j%5;
                        float dx=((lane+1)/2)*(lane%2==0?1:-1)*8;
                        var guess=step+outward*(7.5f+j/5*6.5f)+lateral*dx;
                        if(!WalkSurface.GroundNear(guess,s.Vehicle,a,Plugin.GroundHeight.Value,4,5,out var root)||
                            !WalkSurface.Free(root,s.Vehicle,a))continue;
                        bool clear=true;
                        for(int k=0;k<i;k++)if((positions[k]-root).sqrMagnitude<40){clear=false;break;}
                        if(!clear)continue;
                        foreach(var other in Squad.Live)
                        {
                            if(!other||other.Mode!=SquadMode.Ground||teams.Contains(other))continue;
                            if((other.transform.position-root).sqrMagnitude<42.25f){clear=false;break;}
                        }
                        if(!clear||!Dismount.ClearAssemblyFrom(a,step,root,size,portal))continue;
                        for(int k=0;k<size;k++)
                        {
                            var at=root+rotation*GroundFormation.CompactSlot(k,size);
                            if(!WalkSurface.GroundNear(at,s.Vehicle,a,0,1.4f,1.5f,out feet[i][k])||
                                !WalkSurface.Free(feet[i][k],s.Vehicle,a)){clear=false;break;}
                        }
                        if(clear){positions[i]=root;found=true;}
                    }
                    if(found)break;
                }
                if(!found)return false;
            }
            for(int i=0;i<teams.Count;i++)
            {
                var s=teams[i];
                s.Vehicle.rb.position=positions[i];s.Vehicle.rb.rotation=rotation;
                s.transform.SetPositionAndRotation(positions[i],rotation);
                for(int k=0;k<s.Members.Length;k++)s.Members[k].Part.transform.SetPositionAndRotation(feet[i][k],rotation);
                GroundPose.Capture(s);
                s.SafeDropPosition=positions[i].ToGlobalPosition();
                MemberNavigation.Reset(s);
                NavigationPolicy.Hold(s,false);
            }
            SquadNet.Dirty=true;
            return true;
        }
    }
}
