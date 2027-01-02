using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class VcsOrders
    {
        internal const byte AirEntry=31,AirExit=32;
        internal static Unit Nearby;
        internal static bool AskCrew=>Nearby&&(Nearby is GroundVehicle v?VcsVehicle.CrewedTransport(v):
            Nearby is Aircraft a&&a.Player&&(!GameManager.GetLocalPlayer<Player>(out var p)||a.Player!=p||p.Aircraft!=a));
        internal static string BoardHint=>VcsTransport.Booking(VcsLink.Local)?"Pickup status":
            AskCrew?"Request boarding":"Board";
        static uint pending;
        static string label;
        static float scan,deadline;
        static Squad rallySquad;
        static bool pendingZone,pendingDoor,pendingFollow,pendingGroup;
        static bool cancelling;
        static GlobalPosition rallyPoint;
        // HUD, bearing tape and map share one snapshot per repaint. The
        // live navigation and leader handoff always use the native queue.
        static GlobalPosition[] route=Array.Empty<GlobalPosition>();
        static int routeFrame=-1;
        static uint routeRevision;
        static Squad routeTeam;
        internal static GlobalPosition[] DisplayRoute(Squad s)
        {
            if(routeFrame!=Time.frameCount||s!=routeTeam||s.GroundOrderRevision!=routeRevision)
            {
                route=MapRoutes.Count(s)>0?MapRoutes.Pending(s):Array.Empty<GlobalPosition>();
                routeTeam=s;routeFrame=Time.frameCount;routeRevision=s.GroundOrderRevision;
            }
            return route;
        }
        internal static void Clear()
        {
            pending=0;scan=0;Nearby=null;rallySquad=routeTeam=null;
            route=Array.Empty<GlobalPosition>();routeFrame=-1;
        }
        internal static void Send(byte[] packet,string title)
        {
            label=title;pending=BitConverter.ToUInt32(packet,0);deadline=Time.unscaledTime+4;
            pendingZone=packet[4]==VcsJourney.Destination;
            pendingFollow=packet[4]==VcsFollow.Action;
            pendingGroup=packet[4]==VcsDeployment.GroupOrder||packet[4]==VcsDeployment.PlatoonAction;
            pendingDoor=VcsJourney.IsExit(packet[4]);
            cancelling=packet[4]==VcsJourney.Cancel;
            Vcs.Notify(title+"   /   Sending");
            MapOrderReceipt.Send(packet);
        }
        internal static void Forget(uint id){if(pending==id)pending=0;}
        internal static void Receipt(MapOrderReceipt.Result r)
        {
            if(VcsManifest.Receipt(r))return;
            // Another command can replace the notification before a reliable
            // platoon reply arrives. Always settle the roster by request ID.
            VcsCommand.ZoneReceipt(r);
            VcsDeployment.PlatoonReceipt(r);
            if(pending==0||r.Id!=pending)return;
            pending=0;
            if(cancelling&&r.Accepted>0)VcsJourney.Cancelled();
            Vcs.Notify(r.Accepted>0&&!pendingZone&&!pendingDoor&&!pendingFollow&&!pendingGroup?label+"   /   Confirmed":r.Text);
            if(r.Accepted<=0||!VcsSoundPack.Play("CommandSend"))VcsAudio.Cue(r.Accepted>0?(pendingZone?4:2):3);
        }
        internal static void Hold(Squad s)=>Send(MapOrderReceipt.Ground(MapOrderReceipt.NextId(),0,
            new[]{s.Vehicle.persistentID.Id}),"Hold position");
        internal static void Regroup(Squad s)
        {
            int lead=VcsRules.Leader(s);
            if(lead<0||s.Mode!=SquadMode.Ground){Vcs.Notify("No available rally point.");return;}
            var at=VcsLink.Local?VcsLink.Feet:s.Members[lead].Part.transform.position;
            rallyPoint=at.ToGlobalPosition();rallySquad=s;
            Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{s},rallyPoint,false),
                VcsLink.Local?"Regroup on me":"Regroup on leader");
        }
        internal static bool IsRally(Squad s,GlobalPosition goal)=>
            s==rallySquad&&(goal.ToLocalPosition()-rallyPoint.ToLocalPosition()).sqrMagnitude<9;
        internal static void Point(Squad s)
        {
            var c=VcsView.Camera;
            if(!c||!Physics.Raycast(c.transform.position,c.transform.forward,out var hit,850f,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||hit.normal.y<.56f)
            {Vcs.Notify("Aim at open ground within 850 m.");VcsAudio.Cue(3);return;}
            Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{s},hit.point.ToGlobalPosition(),false),"Move to mark");
        }
        internal static void Scan(Squad s)
        {
            if(pending!=0&&Time.unscaledTime>deadline){Vcs.Notify("Order unconfirmed");pending=0;}
            if(Time.unscaledTime<scan)return;
            scan=Time.unscaledTime+.3f;Nearby=null;
            if(s.Mode==SquadMode.Carried)
            {new PersistentID{Id=s.CarrierId}.TryGetUnit(out Nearby);return;}
            if(s.Mode!=SquadMode.Ground||!GameManager.GetLocalPlayer<Player>(out var p)||p?.HQ==null)return;
            float best=26*26;
            var feet=VcsLink.Feet;
            int alive=s.AliveCount;
            foreach(var id in p.HQ.factionUnits)
            {
                if(!id.TryGetUnit(out var unit)||!(unit is Aircraft||unit is GroundVehicle)||
                    !unit||unit.disabled||unit.HQ.Value!=p.HQ)continue;
                float d=(unit.transform.position-feet).sqrMagnitude;
                if(d>best)continue;
                if(unit is Aircraft a)
                {
                    if(!Transport.Supported(a.definition)||KarTransport.Is(a.definition)||
                        !Transport.GroundSafe(a)||FieldCabin.BlocksTroopRamp(a)||
                        !CompactAirTransport.Usable(a,s.Spec)||
                        (Motorbikes.Is(s.Spec)&&!Motorbikes.RampAvailable(a))||
                        !AircraftBoardingOrder.HasSeats(s,a)||Transport.ReturnSeat(a,s)<0)continue;
                }
                // A motorcycle squad can use a cargo ramp but can never
                // board a ground carrier. Keep Interact available to mount.
                else if(Motorbikes.Is(s.Spec)||!(unit is GroundVehicle v)||GroundTransport.Capacity(v.definition)<alive||
                        GroundTransport.Passenger(v)!=null)continue;
                best=d;Nearby=unit;
            }
        }
        internal static void Use(Squad s)
        {
            if(s&&s.Mode==SquadMode.Carried&&(!VcsJourney.OtherPilot||VcsJourney.AircraftSeat))
            {
                VcsJourney.Door(Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift));
                return;
            }
            if(s&&s.Mode==SquadMode.Carried&&!VcsJourney.AtRest)
            {Vcs.Notify("Wait for the driver to stop");return;}
            scan=0;Scan(s);
            if(!Nearby){Vcs.Notify("Approach a friendly transport with space for your squad.");return;}
            if(s.Mode!=SquadMode.Ground&&s.Mode!=SquadMode.Carried)return;
            bool enter=s.Mode==SquadMode.Ground;
            if(enter&&VcsTransport.Booking(s)){VcsTransport.RequestMenu(s);return;}
            if(enter&&AskCrew){VcsTransport.AskAtDoor(s,Nearby);return;}
            uint carrier=Nearby.persistentID.Id,id=MapOrderReceipt.NextId();
            uint[] team={s.Vehicle.persistentID.Id};
            byte[] data;
            if(Nearby is Aircraft)
            {
                data=MapOrderReceipt.BoardAircraft(id,carrier,team);
                data[4]=enter?AirEntry:AirExit;
            }
            else data=enter?MapOrderReceipt.BoardTransport(id,carrier,team):
                MapOrderReceipt.Ground(id,MapOrderReceipt.DismountTransport,new[]{carrier});
            Send(data,enter?"Board transport":"Dismount");
        }
        internal static MapOrderReceipt.Result AirRequest(Player player,byte[] b,MapOrderReceipt.Result r)
        {
            r.Requested=1;
            if(b.Length!=14||b[5]!=1||
                !new PersistentID{Id=BitConverter.ToUInt32(b,6)}.TryGetUnit(out var u)||!u||
                !u.TryGetComponent<Squad>(out var s)||!s.Server||!SquadOwnership.CanCommand(s,player)||
                !VcsLink.Controls(player,s)||
                !new PersistentID{Id=BitConverter.ToUInt32(b,10)}.TryGetUnit(out var unit)||
                !(unit is Aircraft a)||!a||a.HQ.Value!=player.HQ||!Transport.Supported(a.definition))return r;
            if(VcsJourney.Reserved(s,a))
            {
                r.Text=b[4]==AirEntry?"MEDEVAC reserved for casualties.":VcsJourney.MedicalNotice(s);
                return r;
            }
            if(!Transport.GroundSafe(a)){r.Text="Wait for a safe landing.";return r;}
            if(b[4]==AirEntry)
            {
                if(s.Mode!=SquadMode.Ground||(a.transform.position-s.transform.position).sqrMagnitude>3600)
                {r.Text="Regroup your squad within 60 m of the aircraft.";return r;}
                r.Text=VcsAirPolicy.Board(player,a.persistentID.Id,
                    new HashSet<uint>{s.Vehicle.persistentID.Id},out r.Accepted,a);
            }
            else if(s.Mode==SquadMode.Carried&&s.CarrierId==a.persistentID.Id)
            {
                if(VcsFerry.Assigned(a)||a.Player==null&&
                    (VcsAirPolicy.Pending(a)!=null||VcsAirPolicy.Trip(a,out _,out _,out _)))
                {r.Text="Flight in progress. Automatic exit on landing.";return r;}
                // A legacy one-step receipt cannot bypass another squad's
                // door reservation or the parked shared-cabin safety checks.
                if(a.Player==null&&(VcsTransport.ParkedDoor(a)||!VcsTransport.SharesCabin(a,s,player)))
                {r.Text="Use E from your seat to prepare a squad exit.";return r;}
                r=AirExitRequest(s,a,r);
            }
            return r;
        }
        internal static MapOrderReceipt.Result AirExitRequest(Squad s,Aircraft a,MapOrderReceipt.Result r=default)
        {
            r.Requested=1;
            if(!s||!a||!s.Server||!a.IsServer||s.Mode!=SquadMode.Carried||
                s.CarrierId!=a.persistentID.Id||!Transport.GroundSafe(a))
            {r.Text="Wait for a safe landing.";return r;}
            {
                // Use the ordinary insertion guards but leave other squads and cargo alone.
                var conflict=InfantryManifest.Conflict(a,Insertion.Ground);
                if(conflict!=null){r.Text=conflict;return r;}
                if(FieldCabin.BlocksTroopRamp(a)){r.Text=FieldCabin.BlockedTroopRampMessage;return r;}
                if(CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))==0)
                {r.Text="Cargo is blocking the troop compartment.";return r;}
                if(Motorbikes.Is(s.Spec)&&!Motorbikes.RampAvailable(a))
                {r.Text="Motorbike squad needs a clear rear ramp.";return r;}
                try
                {
                    s.Deploy(a,false,Transport.NextDropSlot(a));
                    AIAircraftPolicy.RecordDelivery(a,s);
                    CargoSelectionRefresh.Request(a);
                    r.Accepted=1;r.Text="Squad dismounting.";
                }
                catch(InvalidOperationException e){r.Text=e.Message;}
            }
            return r;
        }
    }
}
