using System.IO;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        const byte DriveMark=15;
        static Vector2 driverFlag,sentPoint;
        static float flagUntil;
        static bool RouteModifier=>Held(KeyCode.LeftShift)||Held(KeyCode.RightShift);
        static bool FreeDriver(Station l)=>l!=null&&l.Role==VehicleSeat.Gunner&&
            !Occupied(l.Unit,VehicleSeat.Driver,l)&&!Occupied(l.Unit,VehicleSeat.Commander,l);
        static bool CanRoute=>mine!=null&&mine.Ground&&(mine.Helm||mine.Role==VehicleSeat.Gunner&&
            !Crewed(mine.Unit,VehicleSeat.Driver)&&!Crewed(mine.Unit,VehicleSeat.Commander));
        static bool BrakeAuthority=>CanRoute;
        // A gunner can also mark a destination for an AI driver under a
        // commander. Never take the wheel from a human driving or holding PARK.
        static bool CanMarkRoute=>CanRoute||mine?.Ground&&mine.Role==VehicleSeat.Gunner&&
            !Crewed(mine.Unit,VehicleSeat.Driver)&&!Driving(mine.Ground);
        // Focusing the console applies a temporary brake, not PARK.
        static bool ConsoleRouteBrake=>(console&&!reaching||VcsCommand.Busy)&&mine?.Ground&&mine.Helm&&
            !mine.Input.AutoDrive&&mine.Input.Brake&&!mine.ParkBrake&&!Handling(mine.Ground);
        static bool DriverMark
        {
            get
            {
                if(flagUntil<=Time.unscaledTime||mine==null)return false;
                if(mine.ParkBrake||!CanMarkRoute||mine.Input.Throttle!=0||
                    (driverFlag-HullXZ).sqrMagnitude<225)
                {flagUntil=0;return false;}
                return true;
            }
        }
        static void DrawDriverMark(Rect map,float bearing)
        {
            if(!DriverMark)return;
            var p=map.center+VcsHud.MapPoint(FlipNorth(driverFlag-MapOrigin),bearing)*(map.width/span);
            var border=map;
            border.xMin+=10;border.xMax-=10;border.yMin+=25;border.yMax-=11;
            if(!border.Contains(p))return;
            var ink=OpticActive?lit:deckGreen;
            // Keep the flag separate from the FCS brackets and target gate.
            Tile(p.x-3,p.y-10,4,19,deckInk);
            Tile(p.x-2,p.y-9,2,17,ink);
            Tile(p.x,p.y-9,9,6,deckInk);
            Tile(p.x,p.y-8,8,4,ink);
            Tile(p.x-5,p.y+6,9,2,ink);
        }
        static void DrivePick(Vector2 pixel)
        {
            if(!mine.Ground)return;
            var d=MapOffset(pixel);
            var pos=mine.Ground.transform.position+new Vector3(d.x,5000,d.y);
            if(!Physics.Raycast(pos,Vector3.down,out var hit,10000f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                hit.normal.y<.56f)
            {CrewFeedback(false,"Choose reachable ground");return;}
            Order(hit.point);
        }
        static void Order(Vector3 at)
        {
            var l=mine;
            if(!Active||!l.Ground||!l.Ground.UnitCommand||Time.unscaledTime<l.NextMove)return;
            if(!CanMarkRoute){CrewFeedback(false,"Driver or commander has the wheel");return;}
            if(l.ParkBrake){CrewFeedback(false,"PARK   /   Release brake before dispatch");return;}
            if(l.Waiting!=0&&Time.unscaledTime<l.ReplyBy){Vcs.Notify("Awaiting crew response");return;}
            if(l.Input.Brake&&!ConsoleRouteBrake){CrewFeedback(false,"Release brake before dispatch");return;}
            l.NextMove=Time.unscaledTime+.55f;
            var world=at.ToGlobalPosition();
            sentPoint=new Vector2(world.x,world.z);
            if(Host)
            {
                var response=DriverOrder(l,sentPoint,out bool accepted);
                if(accepted){driverFlag=sentPoint;flagUntil=Time.unscaledTime+120;}
                CrewFeedback(accepted,response);
                return;
            }
            l.Waiting=Next();l.WaitingAction=DriveMark;l.ReplyBy=Time.unscaledTime+2.5f;
            using var stream=new MemoryStream(17);using var w=new BinaryWriter(stream);
            w.Write(l.Token);w.Write(l.Waiting);w.Write(DriveMark);
            w.Write(world.x);w.Write(world.z);
            Send(CrewRequest,stream.ToArray());
        }
        static string DriverOrder(Station l,Vector2 point,out bool ok)
        {
            ok=false;
            var v=l.Ground;
            if(!Host||!v||!v.IsServer||!Usable(l)||!v.UnitCommand||!v.isActiveAndEnabled||
                !l.Player||l.Player.HQ!=v.HQ.Value||l.Peer!=null&&!SquadNet.VisibleTo(l.Peer,v)||
                !(Mathf.Abs(point.x)<1e7f&&Mathf.Abs(point.y)<1e7f))return "No driver link";
            bool driver=Occupied(v,VehicleSeat.Driver,l);
            if(!VehicleRules.CanDrive(l.Role,driver))
            {
                if(l.Role!=VehicleSeat.Gunner||driver)return "Driver has the wheel";
                foreach(var other in active)
                    if(other!=l&&other.Unit==v&&other.Role==VehicleSeat.Commander&&
                        (!other.Input.AutoDrive||other.Input.Brake||other.ParkBrake))
                        return "Commander has the wheel";
            }
            // Only a deliberate route request relinquishes the operator's
            // temporary console brake. Preserve PARK and transfer interlocks.
            if(l.ParkBrake)return "Release brake before dispatch";
            if(Handling(v)||v.IsSlung())return "Finish transfer and secure the ramp";
            if(l.Order?.Salvo?.Running==true)return "Cease fire before moving";
            var origin=v.transform.position.ToGlobalPosition();
            var d=new Vector2(point.x-origin.x,point.y-origin.z);
            if(!(d.sqrMagnitude>=16&&d.sqrMagnitude<=64000f*64000f)||
                !SquadCommandUI.TryMapGround(new GlobalPosition(point.x,origin.y,point.y),out var bay))
                return "Select reachable ground 4 m to 64 km away";
            if(!NativeDestinationApi.TrySend(v.UnitCommand,bay,l.Player)||v.UnitCommand.GetCommandCached().player!=l.Player||
                v.GetHoldOrderedByPlayer())return "Driver unable to take this route";
            ServiceDriver(l);
            StopDrive(l);
            ok=true;
            return "AI driver   /   Moving to mark";
        }
    }
}
