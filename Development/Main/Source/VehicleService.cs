using System;
using System.Collections.Generic;
using System.IO;
using Mirage;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        const float ServiceReach=3000f;
        static bool ServicePage=>systemsPage&&systemsTab==2&&systems!=null&&DetailTitle=="SERVICE";

        // A service truck is still a stock vehicle. Give its driver an ordinary
        // destination. The game's own requests, stock, priorities and timers are
        // the authority for what happens once the vehicle is within range.
        readonly struct ServiceRig
        {
            internal readonly GroundVehicle Truck;
            internal readonly Rearmer Ammo;
            internal readonly Repairer Engineer;
            internal readonly Refueler Tank;
            internal readonly float Radius;
            internal readonly bool Online;
            internal ServiceRig(GroundVehicle v,Rearmer ammo,Refueler tank,Repairer engineer)
            {
                Truck=v;
                Ammo=ammo&&ammo.GetMaxCapacity()>0?ammo:null;
                Tank=Ammo?null:tank;
                Engineer=Ammo||Tank?null:engineer;
                Radius=Ammo?Ammo.Range:Tank?F.Get<float>(Tank,"range"):Engineer?F.Get<float>(Engineer,"radius"):0;
                Online=Radius>0&&(Ammo?Ammo.isActiveAndEnabled&&Ammo.attachedUnit==v&&F.Get<Transform>(Ammo,"accessTransform"):
                    Tank?Tank.isActiveAndEnabled&&F.Get<Unit>(Tank,"attachedUnit")==v:
                    Engineer&&Engineer.isActiveAndEnabled&&F.Get<Unit>(Engineer,"attachedUnit")==v);
            }
            internal ServiceRig(GroundVehicle v):this(v,v.GetComponentInChildren<Rearmer>(true),
                v.GetComponentInChildren<Refueler>(true),v.GetComponentInChildren<Repairer>(true)){}
            internal GlobalPosition Origin=>Online&&Ammo?Ammo.GetPosition():Tank?Tank.transform.position.ToGlobalPosition():
                Truck.transform.position.ToGlobalPosition();
            internal string Title=>Ammo?"MUNITIONS":Tank?"REFUEL":"ENGINEER";
            internal bool InService(Unit u)
            {
                if(!Engineer||!u)return false;
                return F.Get<Unit>(Engineer,"unitToRepair")==u&&ReferenceEquals(F.Get<IRepairable>(Engineer,"repairInProgress"),u);
            }
            internal bool Busy()
            {
                if(Engineer)
                {
                    var current=F.Get<Unit>(Engineer,"unitToRepair");
                    return current&&InService(current)&&current is Building site&&site.NeedsRepair();
                }
                if(!Ammo)return false;
                var crew=Truck.GetComponentInChildren<RearmVehicleAI>();
                if(!crew||!crew.isActiveAndEnabled)return false;
                return crew.GetTarget()||crew.GetStateName()=="Driving to Restock"||crew.GetStateName()=="Reloading from Rearmer";
            }
        }

        static GlobalPosition ServicePoint(Unit u)=>u is Building site?site.RepairPosition:u.transform.position.ToGlobalPosition();

        // Only these queues describe real service requests. Disabled buildings
        // leave factionUnits but remain in the native engineer's repair queue.
        static void ServiceQueue(Station l,ServiceRig rig,List<CabContact> entries)
        {
            entries.Clear();
            if(!rig.Online)return;
            var hq=rig.Truck.NetworkHQ;
            if(!hq||!l.Player||l.Player.HQ!=hq)return;
            var from=rig.Origin;
            void Consider(Unit u)
            {
                if(!u||!u.definition||u==rig.Truck||!u.IsServer||u.NetworkHQ!=hq||u.persistentID.Id==0||
                    l.Peer!=null&&!SquadNet.VisibleTo(l.Peer,u))return;
                if(rig.Ammo)
                {
                    if(!(u is GroundVehicle hull)||u.disabled||hull.IsSlung()||u.radarAlt>1||u.speed>1||
                        u.TryGetComponent<Squad>(out var s)&&s.Mode==SquadMode.Carried||!(u.GetAmmoValue().Missing>0))return;
                }
                else if(rig.Tank)
                {
                    if(u.disabled||!(u is Aircraft air)||!air.CanRefuel())return;
                }
                else if(!(u is Building site)||!(site.GetRepairPriority(from,rig.Radius)>0))return;
                var d=ServicePoint(u)-from;
                if(!(d.sqrMagnitude<=ServiceReach*ServiceReach))return;
                entries.Add(new CabContact(u,d,rig.InService(u)));
            }
            if(rig.Ammo)
            {
                var controller=hq.RearmMissionController;
                if(!controller||!controller.Rearmers.Contains(rig.Ammo))return;
                var jobs=controller.UnitsNeedingRearm;
                for(int i=0;i<jobs.Count;i++)Consider(jobs[i]);
            }
            else if(rig.Engineer)
            {
                var jobs=F.Get<List<Unit>>(hq,"unitsNeedingRepair");
                if(jobs!=null)foreach(var site in jobs)Consider(site);
            }
            else foreach(var id in hq.factionUnits)
                if(id.TryGetUnit(out var ally)&&ally is Aircraft)Consider(ally);
            entries.Sort((x,y)=>x.Range.CompareTo(y.Range));
        }

        static bool ServiceApproach(ServiceRig rig,Unit u,out GlobalPosition bay)
        {
            bay=default;
            var v=rig.Truck;
            var center=ServicePoint(u);
            var toward=v.transform.position-center.ToLocalPosition();
            toward.y=0;
            if(toward.sqrMagnitude<1)return false;
            toward.Normalize();
            // Bias to the near side and leave space inside the actual radius
            // for the stock pathfinder's arrival tolerance and service socket.
            float socket=(rig.Origin.ToLocalPosition()-v.transform.position).magnitude;
            float limit=rig.Radius-socket-Mathf.Min(5,rig.Radius*.14f);
            float clearance=Mathf.Max(4,v.maxRadius)+Mathf.Max(2,u.maxRadius)+1;
            if(!(limit>clearance))return false;
            float distance=Mathf.Max(clearance,limit*.68f);
            for(int j=0;j<12;j++)
            {
                float angle=(j+1)/2*(j%2==0?-30f:30f);
                var dir=Quaternion.Euler(0,angle,0)*toward;
                if(!SquadCommandUI.TryMapGround(center+dir*distance,out var ground)||
                    !((ground-center).sqrMagnitude<limit*limit))continue;
                if(!WalkSurface.GroundNear(ground.ToLocalPosition(),v,v,.04f,1f,1f,out var foot)||
                    !WalkSurface.Free(foot,v,v))continue;
                bay=ground;return true;
            }
            return false;
        }

        static string DispatchToService(Station l,uint target,out bool accepted)
        {
            accepted=false;
            var v=l.Ground;
            if(!l.Helm||!v||!v.IsServer||!v.UnitCommand||!v.isActiveAndEnabled||Handling(v)||
                !GroundEligible(v,l.Player)||drivers.TryGetValue(v,out var driver)&&driver!=l||
                owners.TryGetValue(v,out var owner)&&owner&&owner!=l.Player)return "Driver authority required";
            if(v.GetHoldOrderedByPlayer())return "Release HOLD on MOBILITY first";
            var previous=v.UnitCommand.GetCommandCached();
            var path=F.Get<PathfindingAgent>(v,"pathfinder");
            if(previous.isUnitGroupCommand||previous.player&&previous.player!=l.Player&&previous.player.HQ==l.Player.HQ||
                F.Get<List<VehicleWaypoint>>(v,"savedWaypoints")?.Count>0||path==null||F.Get<Transform>(path,"movingTarget")||
                !VcsGroundTransport.GroupAvailable(v,l.Player))return "Vehicle already tasked";
            var rig=new ServiceRig(v);
            if(!rig.Online)return "Service system offline";
            if(rig.Ammo&&!(rig.Ammo.Capacity>0))return "Out of stock";
            if(rig.Busy())return "Service team already assigned";
            if(target==0||!new PersistentID{Id=target}.TryGetUnit(out var u)||!u)return "Request unavailable";
            var jobs=new List<CabContact>(12);
            ServiceQueue(l,rig,jobs);
            foreach(var job in jobs)if(job.Unit==u)
            {
                if(job.Offset.sqrMagnitude<=rig.Radius*rig.Radius)return "Within radius   /   stop for automatic service";
                if(!ServiceApproach(rig,u,out var approach))return "No clear approach   /   drive manually";
                accepted=NativeDestinationApi.TrySend(v.UnitCommand,approach,l.Player)&&
                    v.UnitCommand.GetCommandCached().player==l.Player&&!v.GetHoldOrderedByPlayer();
                return accepted?"AI driving   /   stop in range for automatic service":"Destination not accepted";
            }
            return "Request expired or unavailable";
        }

        // Aircraft.needsFuel and Building.needsRepair are host state. Query
        // only for the current seat and send no positions or hidden identities.
        const int ServiceLimit=24;
        static int ServiceStock(ServiceRig rig)=>rig.Ammo?
            Mathf.CeilToInt(Mathf.Clamp01(rig.Ammo.Capacity/rig.Ammo.GetMaxCapacity())*100):100;
        static void ReceiveServiceScan(INetworkPlayer peer,Station l,byte[] b)
        {
            if(!Host||peer==null||l.Peer!=peer||b.Length!=8||BitConverter.ToUInt32(b,0)!=l.Token||
                l.Door||!l.Ground||Time.unscaledTime<l.ServiceScanAt||Time.unscaledTime-l.Last>VehicleRules.Grace||
                !Usable(l))return;
            uint serial=BitConverter.ToUInt32(b,4);
            if(serial==0)return;
            l.ServiceScanAt=Time.unscaledTime+1f;
            var rig=new ServiceRig(l.Ground);
            if(!rig.Ammo&&!rig.Engineer&&!rig.Tank)return;
            var jobs=new List<CabContact>(12);
            ServiceQueue(l,rig,jobs);
            int count=Math.Min(jobs.Count,ServiceLimit);
            using var stream=new MemoryStream(11+count*9);using var w=new BinaryWriter(stream);
            w.Write(l.Token);w.Write(serial);
            w.Write((byte)((rig.Online?1:0)|(rig.Busy()?2:0)|(jobs.Count>count?4:0)));
            w.Write((byte)ServiceStock(rig));w.Write((byte)count);
            for(int i=0;i<count;i++)
            {
                var job=jobs[i];
                w.Write(job.Unit.persistentID.Id);w.Write(job.Unit.NetId);w.Write(job.Local);
            }
            SquadNet.SendAuthenticated(peer,ServiceList,stream.ToArray());
        }
        static void ReceiveServiceList(byte[] b)
        {
            if(!Active||Host||!mine.Ground||!ServicePage||b.Length<11||b[8]>7||b[9]>100||
                b[10]>ServiceLimit||b.Length!=11+b[10]*9||BitConverter.ToUInt32(b,0)!=mine.Token||
                systems.ServicePending==0||BitConverter.ToUInt32(b,4)!=systems.ServicePending)return;
            var s=systems;
            s.ServicePending=0;
            s.ServiceOnline=(b[8]&1)!=0;s.ServiceBusy=(b[8]&2)!=0;s.MoreJobs=(b[8]&4)!=0;
            s.LoadPercent=b[9];
            s.Jobs.Clear();
            for(int i=11;i<b.Length;i+=9)
            {
                uint id=BitConverter.ToUInt32(b,i),net=BitConverter.ToUInt32(b,i+4);
                if(id==0||net==0||!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||
                    unit.NetId!=net||unit.NetworkHQ!=mine.Unit.NetworkHQ)continue;
                s.Jobs.Add(new CabContact(unit,default,b[i+8]==1));
            }
            s.ServiceUntil=Time.unscaledTime+4.5f;
            s.ScanAt=s.Next=nextPaint=0;
        }

        sealed partial class CabSystems
        {
            internal ServiceRig Rig;
            internal List<CabContact> Jobs;
            internal int LoadPercent;
            internal bool ServiceBusy,ServiceOnline,MoreJobs;
            internal uint ServicePending;
            internal float ServiceUntil;
            float nextQuery;
            internal bool HasReport=>Time.unscaledTime<ServiceUntil;
            internal bool ArmedService=>SelectedId!=0&&Time.unscaledTime<ConfirmUntil;
            internal CabContact SelectedJob=>rosterPage>=0&&rosterPage<Nearby.Count?Nearby[rosterPage]:default;
            internal bool InRadius=>SelectedJob.Unit&&SelectedJob.Offset.sqrMagnitude<=Rig.Radius*Rig.Radius;
            internal void ResetService()
            {
                ServicePending=0;ServiceUntil=nextQuery=0;
                Jobs?.Clear();
            }
            internal void SampleService(Station l)
            {
                Jobs??=new List<CabContact>(12);
                Rig=new ServiceRig(l.Ground,Magazine,Fuel,Repairs);
                float now=Time.unscaledTime;
                if(l.Ground.IsServer)
                {
                    ScanAt=now+.55f;
                    ServiceQueue(l,Rig,Jobs);
                    ServiceOnline=Rig.Online;ServiceBusy=Rig.Busy();
                    LoadPercent=ServiceStock(Rig);MoreJobs=false;
                    ServiceUntil=now+4.5f;
                }
                else if(now>=nextQuery)
                {
                    ServicePending=VcsVehicle.Next();
                    var b=new byte[8];
                    Buffer.BlockCopy(BitConverter.GetBytes(l.Token),0,b,0,4);
                    Buffer.BlockCopy(BitConverter.GetBytes(ServicePending),0,b,4,4);
                    nextQuery=now+1.5f;
                    Send(ServiceScan,b);
                }
                if(HasReport)
                {
                    float range=ScopeMetres;
                    var origin=Rig.Origin;
                    foreach(var job in Jobs)
                    {
                        var u=job.Unit;
                        if(!u||!u.definition||u.NetworkHQ!=l.Unit.NetworkHQ||u.disabled&&!(u is Building))continue;
                        var d=ServicePoint(u)-origin;
                        if(d.sqrMagnitude<=range*range)Nearby.Add(new CabContact(u,d,job.Local));
                    }
                }
                // Follow a stable request across sorting and resampling. A new
                // request that occupies its row must never inherit CONFIRM.
                for(int i=0;i<Nearby.Count;i++)
                    if(Nearby[i].Unit.persistentID.Id==SelectedId){rosterPage=i;return;}
                ConfirmUntil=0;rosterPage=0;
                SelectedId=Nearby.Count>0?Nearby[0].Unit.persistentID.Id:0;
            }
        }

        static string ServiceLock()
        {
            var s=systems;
            if(!mine.Helm)return "CREW";
            if(mine.Waiting!=0||!s.HasReport)return "WAIT";
            if(!s.ServiceOnline)return "OFF LINE";
            if(s.LoadPercent==0)return "EMPTY";
            if(s.ServiceBusy)return "TASKED";
            if(mine.Ground.GetHoldOrderedByPlayer())return "ON HOLD";
            if(s.Interlock)return "LOCKED";
            var target=s.SelectedJob.Unit;
            if(!target||target.persistentID.Id!=s.SelectedId||target.NetworkHQ!=mine.Unit.NetworkHQ)return "NO CALL";
            return s.InRadius?"IN RANGE":null;
        }
        static bool ServiceKey(int i)=>i==11?mine.Waiting==0:i==6?mine.Waiting==0&&systems.Nearby.Count>1:
            i==8&&ServiceLock()==null;

        static void ServiceLegend(int i,out string label,out string note,out bool live,ref Color32 tint)
        {
            live=false;
            if(i==11){label="RANGE";note=ScopeRangeLabel;return;}
            if(i==6){label="NEXT";note="REQUEST";return;}
            var reason=ServiceLock();
            live=reason==null&&systems.ArmedService;
            label=live?"CONFIRM":"DISPATCH";tint=deckOrange;
            note=reason??(live?"#"+systems.SelectedId:"AI DRIVE");
        }
        static void ServiceSwitch(int i)
        {
            var s=systems;
            if(i==11)
            {
                rangeStep=(rangeStep+1)%3;
                s.ConfirmUntil=0;s.ScanAt=s.Next=nextPaint=0;CabCue();return;
            }
            if(i==6)
            {
                if(s.Nearby.Count==0)return;
                rosterPage=(rosterPage+1)%s.Nearby.Count;
                var u=s.SelectedJob.Unit;
                s.SelectedId=u?u.persistentID.Id:0;
                s.ConfirmUntil=0;nextPaint=0;CabCue();return;
            }
            if(i!=8||ServiceLock()!=null)return;
            if(!s.ArmedService)
            {
                s.ConfirmUntil=Time.unscaledTime+4f;nextPaint=0;
                CrewFeedback(true,"Confirm AI drive to #"+s.SelectedId);
                return;
            }
            s.ConfirmUntil=0;
            CrewAction(DispatchService);
        }
        static string ServiceHint()
        {
            var s=systems;
            if(!s.HasReport)return "CHECKING FRIENDLY REQUESTS";
            if(!s.ServiceOnline)return "SERVICE EQUIPMENT OFF LINE";
            if(s.LoadPercent==0)return "OUT OF STOCK   /   RESTOCK FIRST";
            if(s.SelectedJob.Local)return "REPAIR IN PROGRESS   /   STAY HERE";
            if(s.InRadius)return "STOP HERE   /   AUTOMATIC SERVICE";
            if(s.ServiceBusy)return "SERVICE TEAM ALREADY ASSIGNED";
            if(!mine.Helm)return "DRIVER AUTHORITY REQUIRED";
            if(s.Interlock)return "COMPLETE TRANSFER FIRST";
            if(mine.Ground.GetHoldOrderedByPlayer())return "RELEASE HOLD ON MOBILITY FIRST";
            if(s.SelectedId==0)return "RANGE   /   SEARCH OTHER DISTANCES";
            return s.ArmedService?"CONFIRM   /   HAND DRIVE TO AI":"DISPATCH   /   SEND AI DRIVER";
        }
        static void ServiceDisplay()
        {
            var s=systems;
            var rig=s.Rig;
            var selected=s.SelectedJob;
            bool report=s.HasReport;
            bool ready=report&&s.ServiceOnline&&s.LoadPercent>0;
            bool confirm=s.ArmedService&&ServiceKey(8);
            TypeAt(138,60,220,rig.Title+"   /   TASKS",phosphor,16,TextAnchor.MiddleLeft,true);
            TypeAt(355,60,104,ScopeRangeLabel,plotText,16,TextAnchor.MiddleRight,true);
            Tile(137,79,323,1,plotLine);
            if(!report||s.Nearby.Count==0)
            {
                CenterAt(300,162,315,!report?"CHECKING HQ":!s.ServiceOnline?"OFF LINE":"NO REQUESTS",plotText,22);
                CenterAt(300,196,318,rig.Ammo?"STATIONARY GROUND UNITS":rig.Tank?"PARKED AIRCRAFT":"REPAIRABLE BUILDINGS",deckGrey,14);
                CenterAt(300,228,318,rig.Engineer?"HQ PRIORITY   /   AFTER DAMAGE":"AUTOMATIC WHEN IN RANGE",phosphor,14);
            }
            else
            {
                int first=rosterPage/4*4;
                for(int j=first;j<Math.Min(s.Nearby.Count,first+4);j++)
                {
                    var job=s.Nearby[j];var u=job.Unit;
                    if(!u||!u.definition||u.NetworkHQ!=mine.Unit.NetworkHQ)continue;
                    float y=86+55*(j-first);
                    bool chosen=rosterPage==j;
                    var tint=chosen?confirm?deckOrange:phosphor:plotText;
                    if(chosen){Tile(137,y,323,52,deckTile);Tile(137,y,3,52,tint);}
                    float distance=job.Offset.magnitude;
                    string kind=rig.Engineer?u.disabled?"DISABLED":"DAMAGED":rig.Tank?"AIRCRAFT":"REARM";
                    TypeAt(148,y+16,220,Fit((u.definition.unitName??"UNIT").ToUpperInvariant(),20),tint,15,TextAnchor.MiddleLeft,true);
                    TypeAt(369,y+16,82,Distance(distance),tint,15,TextAnchor.MiddleRight,true);
                    TypeAt(148,y+36,222,"#"+u.persistentID.Id+"    "+(job.Local?"REPAIRING":distance<=rig.Radius?"IN RANGE":kind),
                        job.Local||distance<=rig.Radius?deckGreen:deckGrey,13,TextAnchor.MiddleLeft,true);
                    TypeAt(369,y+36,82,Bearing(Heading(job.Offset)),deckGrey,13,TextAnchor.MiddleRight,true);
                }
                CenterAt(300,321,320,(rosterPage+1)+"  /  "+s.Nearby.Count+(s.MoreJobs&&ScopeMetres==ServiceReach?"+":"")+"    FRIENDLY REQUESTS",deckGrey,14);
            }
            Tile(137,341,323,1,plotLine);
            CenterAt(300,364,320,rig.Engineer?"STOP IN RANGE   /   HQ REPAIR":rig.Tank?"STOP IN RANGE   /   AUTO FUEL":
                "STOP IN RANGE   /   AUTO REARM",phosphor,14);
            DataRow(0,rig.Ammo?"SUPPLY STOCK":"EQUIPMENT",!report?"--":!s.ServiceOnline?"OFF LINE":rig.Ammo?s.LoadPercent+" %":"ON LINE",
                ready?phosphor:deckOrange,18);
            DataRow(1,"SERVICE RADIUS",rig.Radius>0?Distance(rig.Radius):"--",plotText,18);
            DataRow(2,"SELECTED",report&&selected.Unit?"#"+s.SelectedId:"--",phosphor,16);
            DataRow(3,"DRIVER",PowerLabel(),mine.Manual?plotText:phosphor,16);
            DataRow(4,"DESTINATION",s.Route,plotText,16);
            string status=!report?"UPDATING":selected.Local?"REPAIRING":s.InRadius?"IN RANGE":s.ServiceBusy?"ASSIGNED":
                confirm?"CONFIRM   "+Mathf.CeilToInt(s.ConfirmUntil-Time.unscaledTime)+" S":ServiceLock()??"READY";
            DataRow(5,"DISPATCH",status,confirm||!ready?deckOrange:phosphor,16);
        }
    }
}

