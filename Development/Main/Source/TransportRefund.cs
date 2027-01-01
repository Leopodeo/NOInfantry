using System;
using System.Collections.Generic;
using System.IO;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using static NOInfantry.Squads.AIAircraftPolicy;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        // A paid vehicle outlives the squad's pickup. The original, debited player
        // and this exact spawned object are the only valid pair for a return.
        sealed class Bill
        {
            internal Player Buyer;
            internal FactionHQ Side;
            internal Unit Unit;
            internal Purchase Sale;
            internal uint Id,Net,Revision;
            internal bool Requested;
            internal Airbase Field;
            internal GlobalPosition Home,LastAt;
            internal InfantrySortiePlan Plan;
            internal float LastMotion,NextReport,Deadline,TurnAt,Retry,Settled,CheckPad;
            internal int Attempts,Turns;
        }
        static readonly Dictionary<uint,Bill> bills=new();
        static readonly Dictionary<Unit,Bill> boundHome=new();
        static readonly List<Bill> reviewBills=new();
        static bool Returning(Unit unit)=>unit&&boundHome.ContainsKey(unit);

        static void KeepPurchase(Job j)
        {
            var b=new Bill{Buyer=j.Customer,Side=j.Side,Unit=j.Vehicle,Sale=j.Sale,Id=j.Id,Net=j.Net};
            bills.Add(b.Id,b);
            j.Sale=null;
            ReportBill(b);
        }
        static bool PaidHull(Bill b)
        {
            var u=b.Unit;
            return u&&u.IsServer&&!u.disabled&&u.NetId!=0&&u.NetId==b.Net&&u.definition==b.Sale.Definition&&
                u.NetworkHQ==b.Side&&u.HQ.Value==b.Side&&b.Sale.Charged&&(!(u is Aircraft a)||!a.HasEjected());
        }
        static bool FreeToReturn(Bill b)
        {
            var u=b.Unit;
            if(Operator(u)||CrewBusy(u)||jobs.TryGetValue(u,out var current)&&
                (current.Id!=b.Id||current.Customer!=b.Buyer||current.State==Phase.Boarding||Committed(current)))return false;
            if(u is GroundVehicle v)return v.rb&&v.UnitCommand&&v.UnitCommand.IsServer&&!v.IsSlung()&&
                !VcsVehicle.HasCrew(v)&&VcsVehicle.TransportFree(v,b.Buyer)&&!ModCompatibility.PlayerDriving(v)&&
                !GroundTransport.Passenger(v)&&!GroundTransport.active.ContainsKey(v.persistentID.Id)&&!GroundTransport.escorts.ContainsKey(v);
            if(!(u is Aircraft a)||a.Player||a.pilots==null||!a.rb||!a.autopilot||StartingLift(a)||
               VcsMedicalEvac.Assigned(a)||VcsFerry.Assigned(a)||VcsRecon.Assigned(a)||supplyJobs.ContainsKey(a)||
               Transport.SeatsUsed(a)>0||!CabinReleased(a,out bool loaded)||loaded)return false;
            if(a.weaponStations!=null)foreach(var mount in a.weaponStations)if(mount!=null&&mount.Cargo&&mount.Ammo>0)return false;
            return true;
        }

        static bool Friendly(Bill b,Airbase f)=>f&&!f.disabled&&!f.AttachedAirbase&&f.CurrentHQ==b.Side;
        static bool InField(Bill b,Airbase f)
        {
            if(!Friendly(b,f))return false;
            var center=f.center?f.center.position:f.transform.position;
            // Capture circles can cover a kilometre of battlefield. Returning
            // vehicles must actually park on the field or near their chosen bay.
            float radius=Mathf.Min(f.GetRadius(),290f);
            if(b.Requested&&b.Field==f&&
               ParaFlight.Horizontal(b.Home.ToLocalPosition()-b.Unit.transform.position).sqrMagnitude<65f*65f)
                radius=f.GetRadius();
            return radius>0&&ParaFlight.Horizontal(center-b.Unit.transform.position).sqrMagnitude<radius*radius;
        }
        static bool AtBase(Bill b)
        {
            if(b.Unit is Aircraft a)
            {
                if(!a.IsLanded()||!Transport.GroundSafe(a)||a.rb.linearVelocity.sqrMagnitude>2.25f)return false;
            }
            else if(!(b.Unit is GroundVehicle v)||v.rb.linearVelocity.sqrMagnitude>2.25f)return false;
            if(InField(b,b.Field))return true;
            if(MissionManager.CurrentMission?.airbases!=null)
                foreach(var field in MissionManager.CurrentMission.airbases)
                    if(field!=null&&!field.Disabled&&InField(b,field.Airbase)){b.Field=field.Airbase;return true;}
            return false;
        }
        static bool GroundHome(Bill b,GroundVehicle v)
        {
            var target=b.Sale.Origin;
            if(!Airfield(target,b.Buyer)||NeedsDepot()&&!target.Airbase.HasVehicleDepot())
            {
                target=null;float best=float.MaxValue;
                var sites=MissionManager.CurrentMission?.airbases;
                if(sites==null)return false;
                foreach(var s in sites)
                {
                    if(!Airfield(s,b.Buyer)||NeedsDepot()&&!s.Airbase.HasVehicleDepot())continue;
                    float distance=VcsFerry.Range(v,s.Center);
                    if(distance<best){best=distance;target=s;}
                }
            }
            if(target==null||!(v.definition is VehicleDefinition hull)||
                !VcsDeployment.StageTransport(target,hull,out var mark,out _))return false;
            var route=GroundTransport.destinations.GetOrCreateValue(v);
            uint prior=route.MapRevision;
            if(v.GetHoldOrderedByPlayer())return false;
            bool held=v.GetHoldPosition();
            if(held)v.SetHoldPosition(false);
            if(!NativeDestinationApi.TrySend(v.UnitCommand,mark,b.Buyer)||route.MapRevision==prior||
               v.UnitCommand.GetCommandCached().player!=b.Buyer||v.GetDestination()!=route.Target)
            {
                if(held)v.SetHoldPosition(true);
                return false;
            }
            b.Field=target.Airbase;b.Revision=route.MapRevision;b.Home=route.Target;
            b.TurnAt=0;b.Turns=0;
            return true;
        }
        static string RouteHome(Bill b)
        {
            b.Settled=0;
            b.LastMotion=Time.time;b.LastAt=b.Unit.transform.position.ToGlobalPosition();
            b.Retry=Time.time+4;
            if(AtBase(b))
            {
                b.Home=b.LastAt;b.Settled=Time.time;
                return null;
            }
            if(b.Unit is Aircraft a)
            {
                if(!VcsMedicalEvac.FindHome(a,a.transform.position,b.Sale.Origin.Airbase,out var field,out var point))
                    return "No clear pad at a friendly base";
                string msg=VcsAirPolicy.DispatchPassenger(a,point.ToLocalPosition(),out bool accepted);
                if(!accepted||!VcsAirPolicy.Trip(a,out var plan,out _,out _))return msg??"Pilot cannot accept the return";
                b.Plan=plan;b.Field=field;b.Home=point;
            }
            else if(!(b.Unit is GroundVehicle v)||!GroundHome(b,v))
                return "Driver cannot return yet. Release hold or choose a clear route.";
            return null;
        }
        static Result ReturnPurchase(Player p,uint ticket,Result r)
        {
            if(!bills.TryGetValue(ticket,out var b)||b.Buyer!=p||p.HQ!=b.Side||!PaidHull(b)||!Reachable(p))
                return Reject(r,"No active purchase for this vehicle");
            if(b.Requested)return Reject(r,"Already returning to base");
            if(!FreeToReturn(b))return Reject(r,"Finish unloading and release the crew before returning");
            if(Time.time<b.Retry)return Reject(r,"Wait a moment before retrying");
            string problem=RouteHome(b);
            if(problem!=null)return Reject(r,problem);
            b.Requested=true;
            b.Attempts=0;
            b.Deadline=Time.time+Mathf.Max(300f,VcsFerry.Range(b.Unit,b.Home)/(b.Unit is Aircraft?14f:3f)+200f);
            boundHome.Add(b.Unit,b);
            if(jobs.TryGetValue(b.Unit,out var j)&&j.Id==b.Id)
                End(j,"Pickup withdrawn");
            ReportBill(b);
            return OK(r,b.Unit.definition.unitName+" returning   /   Refund on arrival");
        }
        // Keep the existing transport flight controller, including terrain and
        // threat avoidance. An empty return has no squad to deploy at the pad.
        static bool ContinueReturn(Aircraft a,InfantryTransportPilotState state)
        {
            if(!boundHome.TryGetValue(a,out var b)||state.finished||state.plan!=b.Plan||a.Player||
               VcsAirPolicy.PickupOrder(a,b.Plan)==null||a.disabled||!a.rb||!a.autopilot)return false;
            var here=a.GlobalPosition();
            var delta=ParaFlight.Horizontal(b.Home-here);
            state.Fly(here,delta,delta.magnitude);
            return true;
        }
        static void StopReturn(Bill b,string reason)
        {
            if(!boundHome.Remove(b.Unit))return;
            b.Requested=false;b.Plan=null;b.Settled=0;
            ReportBill(b);
            Message(b.Buyer,reason+"   /   Purchase retained");
        }
        static void CloseBill(Bill b,string reason)
        {
            if(!bills.Remove(b.Id))return;
            boundHome.Remove(b.Unit);
            if(!Reachable(b.Buyer)||b.Buyer.HQ!=b.Side)return;
            ReportBill(b,true);
            if(reason!=null)Message(b.Buyer,reason);
        }
        static void Redeem(Bill b)
        {
            if(!Spawner.i||!PaidHull(b)||!FreeToReturn(b)||!AtBase(b)||!b.Requested||
               !bills.ContainsKey(b.Id)||!Reachable(b.Buyer)||b.Buyer.HQ!=b.Side)return;
            // Detach the receipt before the network despawn can call other hooks.
            // No simultaneous request can redeem the same hull or a replacement.
            var unit=b.Unit;
            var gameObject=unit.gameObject;
            if(unit is Aircraft a&&b.Plan!=null&&VcsAirPolicy.PickupOrder(a,b.Plan)!=null)
                SortieEnded(a,true,false);
            if(unit is GroundVehicle v)VcsVehicle.ForgetTransport(v,b.Buyer);
            var paid=b.Sale.Price;
            var name=b.Sale.Definition.unitName;
            b.Sale.Charged=false;
            try{Spawner.i.ServerObjectManager.Destroy(gameObject);}
            catch
            {
                b.Sale.Charged=true;
                throw;
            }
            CloseBill(b,null);
            b.Buyer.AddAllocation(paid);
            Message(b.Buyer,name+" returned   /   Refunded "+CostLabel(paid));
        }
        static void AdvanceReturn(Bill b)
        {
            if(!Reachable(b.Buyer)||b.Buyer.HQ!=b.Side){CloseBill(b,null);return;}
            if(!PaidHull(b)){CloseBill(b,b.Sale.Definition.unitName+" lost   /   No refund");return;}
            if(!b.Requested){if(Time.unscaledTime>=b.NextReport)ReportBill(b);return;}
            if(!FreeToReturn(b)){StopReturn(b,"Transport taken into use");return;}
            if(AtBase(b))
            {
                if(b.Settled<=0)b.Settled=Time.time;
                if(Time.time-b.Settled>=.6f)Redeem(b);
                return;
            }
            b.Settled=0;
            if(Time.time>b.Deadline){StopReturn(b,"Return delayed. Check the route");return;}
            bool changeBase=!Friendly(b,b.Field);
            if(b.Unit is GroundVehicle v)
            {
                if(v.GetHoldOrderedByPlayer()||!GroundTransport.destinations.TryGetValue(v,out var route)||
                   route.MapRevision!=b.Revision||v.UnitCommand.GetCommandCached().player!=b.Buyer)
                {StopReturn(b,"Driver orders changed");return;}
                if((v.transform.position.ToGlobalPosition()-b.LastAt).sqrMagnitude>9)
                {b.LastMotion=Time.time;b.LastAt=v.transform.position.ToGlobalPosition();}
                if(Time.time-b.LastMotion>65f)changeBase=true;
                else RecoverRoute(v,b.Home,ref b.TurnAt,ref b.Turns,b.LastMotion);
            }
            else if(b.Unit is Aircraft a)
            {
                if(VcsAirPolicy.Trip(a,out var other,out _,out _)&&other!=b.Plan)
                {StopReturn(b,"Flight orders changed");return;}
                if(VcsAirPolicy.PickupOrder(a,b.Plan)==null)changeBase=true;
                else if(Time.time>=b.CheckPad)
                {
                    b.CheckPad=Time.time+1f;
                    VcsAirPolicy.RenewSite(a);
                    if(a.radarAlt>8f&&VcsFerry.Range(a,b.Home)<250f&&
                       (!PickupFootprint(a,b.Home.ToLocalPosition())||!SiteSafe(a,b.Home.ToLocalPosition())))
                        changeBase=true;
                }
            }
            if(changeBase&&Time.time>=b.Retry)
            {
                if(b.Attempts++>=3){StopReturn(b,"No clear route home");return;}
                var problem=RouteHome(b);
                if(problem!=null)b.Retry=Time.time+10f;
            }
            if(Time.unscaledTime>=b.NextReport)ReportBill(b);
        }
        static void AdvanceReturns()
        {
            if(bills.Count==0)return;
            reviewBills.Clear();reviewBills.AddRange(bills.Values);
            foreach(var b in reviewBills)
            {
                try{AdvanceReturn(b);}
                catch(Exception e)
                {
                    Plugin.Log.LogWarning("Transport return interrupted: "+e);
                    if(b.Requested)StopReturn(b,"Return interrupted");
                    else CloseBill(b,"Transport no longer available");
                }
            }
            reviewBills.Clear();
        }
        static void ClearReturns()
        {
            bills.Clear();boundHome.Clear();reviewBills.Clear();purchases.Clear();nextExpiry=0;
            returnNote=null;returnUntil=0;
        }
    }
}
