using UnityEngine;

namespace NOInfantry.Squads
{
    // One manually moving member can stay attached to the live boarding order.
    // The pilot, available seats, door interlocks and pickup deadlines all remain
    // authoritative. A timed lease covers interrupted input and a removed add-on.
    internal sealed partial class Embark
    {
        int voluntary=-1;
        float resumeAt;
        internal bool Independent(int i) => voluntary==i && Time.time<resumeAt;
        internal bool Steer(Squad s,int i,bool take)
        {
            if(!s||!s.Server||s.Boarding!=this||s.Mode!=SquadMode.Boarding||
                Phases==null||(uint)i>=Phases.Length)return false;
            if(!take){if(voluntary==i)voluntary=-1;return false;}
            if(voluntary!=i && voluntary>=0 && Independent(voluntary))return false;
            if(!Independent(i))
            {
                if(GroundCarrier)GroundTransport.ResetWalk(s,i);
                else
                {
                    if(paths[i]!=null){paths[i].Cancelled=true;paths[i]=null;}
                    pathIndices[i]=0;blocked[i]=0f;failures[i]=0;
                    if(seatApproaches!=null)seatApproaches[i]=default;
                }
            }
            voluntary=i;resumeAt=Time.time+.75f;
            if(!GroundCarrier){noProgress[i]=Time.time;progress[i]=s.transform.TransformPoint(Positions[i]).ToGlobalPosition();}
            return true;
        }

        // All coordinates are in the current local world, not saved Unity positions.
        internal bool Door(Squad s,int i,out Vector3 inside,out Vector3 lip,out Vector3 step)
        {
            inside=lip=step=default;
            if(!s||!s.Server||s.Boarding!=this||Phases==null||(uint)i>=Phases.Length)return false;
            if(GroundCarrier)return GroundTransport.WalkGate(s,out inside,out lip,out step);
            int side=Portals!=null?Portals[i]:0;
            return Time.time>=Started&&new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit)&&unit is Aircraft a&&
                DoorRouting.Ready(a,side)&&DoorRouting.Geometry(a,side,true,out inside,out lip,out step,s.Vehicle);
        }
    }

    internal static partial class GroundTransport
    {
        internal static bool WalkGate(Squad s,out Vector3 inside,out Vector3 lip,out Vector3 step)
        {
            inside=lip=step=default;
            if(!active.TryGetValue(s.CarrierId,out var order)||order.Squad!=s||!order.Boarding||
                Time.time<order.HatchReadyAt||!order.Vehicle||order.Vehicle.disabled)return false;
            inside=order.Gate.ToLocalPosition();
            step=order.Step.ToLocalPosition();
            lip=Vector3.Lerp(inside,step,.45f);
            return true;
        }
        internal static void ResetWalk(Squad s,int i)
        {
            if(active.TryGetValue(s.CarrierId,out var order)&&order.Squad==s)
            {
                order.BoardingRoutes?[i]?.Reset(i,float.PositiveInfinity);
                if(order.QueueLeader==i)order.QueueLeader=-1;
            }
        }
    }
}
