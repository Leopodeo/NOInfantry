using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;
namespace NOInfantry.Squads
{
    // One bounded manifest is checked on the host. Selection indexes never
    // become prefab hashes or coordinates supplied by a client.
    [HarmonyPatch]
    internal static partial class VcsDeployment
    {
        internal const byte Action=119,Report=120;
        internal const CursorFlags Flag=(CursorFlags)(1<<25);
        internal const int Limit=4;
        internal const byte PersonalLift=4;
        // Transport choices 0-8 predate gun positions. The remaining values
        // are valid only with a full native crew team and an installed field.
        internal const byte PositionFirst=9;
        internal const byte PositionLast=13;
        static int FieldKindFor(int slot)=>slot==PositionFirst?VcsRecoilless.FieldKind:slot-PositionFirst-1;
        static string PositionName(int slot)=>slot==PositionFirst?"VR-96 Recoilless Rifle":FieldVariants.Names[FieldKindFor(slot)];
        static Sprite PositionIcon(int slot)=>slot==PositionFirst?ModelAssets.IconFor(VcsRecoilless.TeamIndex):
            FieldVariants.Get(FieldKindFor(slot))?.mapIcon;
        const int Capacity=12;
        const float Period=90;
        internal struct Item
        {
            internal byte Team,Seat,Carrier;
            internal bool Solo,Chutes;
            internal bool CanPack=>!Armor&&!Position&&Index>=0&&Index<Catalog.Specs.Length&&
                !SupportTeams.GroundOnly(Catalog.Specs[Index])&&!Motorbikes.Is(Catalog.Specs[Index])&&
                !ParachutePlan.Capable(Catalog.Specs[Index]);
            internal bool Issued=>!Armor&&Index>=0&&Index<Catalog.Specs.Length&&
                (ParachutePlan.Capable(Catalog.Specs[Index])||Air&&CanPack&&
                (directive.Set&&directive.Para||Type&&Type.unitPrefab&&Type.unitPrefab.TryGetComponent<Aircraft>(out var air)&&
                    AIAircraftPolicy.FixedWing(air)));
            internal AircraftDefinition Type;
            internal int Seats,Flight,Fare,Block;
            internal byte Section;
            internal bool Air=>!Armor&&Carrier==AirLift;
            internal bool Armor=>Team==255;
            internal bool Fly=>Carrier==PersonalLift;
            internal bool Position=>!Armor&&Carrier>=PositionFirst&&Carrier<=PositionLast;
            internal bool Mounted=>Carrier>0&&!Fly&&!Position&&!Air;
            internal int GunType=>FieldKindFor(Carrier);
            // Team 255 has no infantry seat. Its slot selects one host-approved
            // vehicle, including the two original tank entries.
            internal byte Hull=>Armor?PoolKind(Seat):Carrier;
            internal VehicleGroup Group=>Armor?pool[Seat].Group:null;
            internal string Name=>Armor?pool[Seat].Title:Position?PositionName(Carrier):Catalog.Specs[Team].Name;
            internal string RowName=>Armor?Group.Name:Name;
            internal string Badge=>Armor?Group.Code:Position?"GUN":Catalog.Specs[Team].Members.Length.ToString("00");
            internal Sprite Symbol=>Armor?VehicleBadge(Group):Position?PositionIcon(Carrier):ModelAssets.IconFor(Team);
            internal string Profile
            {
                get
                {
                    if(!Solo||Armor)return "";
                    return "SOLO_"+Catalog.Specs[Team].Members[Seat].ToString().ToUpperInvariant();
                }
            }
            internal int Index
            {
                get
                {
                    if(Armor)return -1;
                    if(!Solo)return Team;
                    var key=Profile;
                    return Array.FindIndex(Catalog.Specs,s=>s.Key==key);
                }
            }
            internal int Cost(int rank)
            {
                if(Armor)return rank>=Group.Price*3?0:Group.Price;
                if(Position)return rank>=9?0:3;
                int primary=Solo?1:Catalog.Specs[Team].Members.Length<=4?2:3;
                return (rank>=primary*3?0:primary)+(Mounted?1:0)+(Air?Fare:0);
            }
            internal bool Valid()
            {
                if(Section!=0&&!Air)return false;
                if(Armor)return !Solo&&!Chutes&&Seat<pool.Length&&Carrier==0&&Chassis(Hull);
                if(Team>=Catalog.Specs.Length||Team>=Catalog.Definitions.Count||Carrier>AirLift)return false;
                var spec=Catalog.Specs[Team];
                if(Seat>=spec.Members.Length||spec.Key.StartsWith("SOLO_",StringComparison.Ordinal)||Index<0||Index>=Catalog.Definitions.Count)return false;
                if(Chutes&&!CanPack)return false;
                if(Position)return !Solo&&FieldEmplacements.Crew(spec)&&FieldVariants.Get(GunType)&&
                    FieldWeapon.CrewRequirement(GunType)<=spec.Members.Length;
                if(Carrier==0)return true;
                if(Fly)return !Motorbikes.Is(spec);
                if(Air)return Type&&!string.IsNullOrEmpty(Type.jsonKey)&&System.Text.Encoding.UTF8.GetByteCount(Type.jsonKey)<=120&&
                    Seats>=Catalog.Specs[Index].Members.Length*Motorbikes.Stride(Catalog.Specs[Index])&&LegalSection(this);
                var def=Chassis(Carrier);
                return def&&GroundTransport.Capacity(def)>=Catalog.Specs[Index].Members.Length&&!Motorbikes.Is(spec);
            }
        }
        // Preserve the original wire choices 0-4, including personal lift.
        static readonly string[] carriers={"On foot","MRAP","AFV8 APC","AFV8 IFV","My aircraft",
            "AFV6 APC","AFV6 IFV","Linebreaker APC","Linebreaker IFV",
            "VR-96","23 mm","PIVADS","AT-145","155 mm"};
        static Aircraft LiftFor(Player p,SavedAirbase origin,Item entry)
        {
            if(!entry.Fly||!entry.Valid()||!Available(origin,p))return null;
            var a=p.Aircraft;
            if(!a||a.disabled||a.HQ.Value!=p.HQ||!a.definition||!a.rb||!NOInfantry.Squads.Transport.Supported(a.definition)||
                !NOInfantry.Squads.Transport.GroundSafe(a)||PrimroseCompatibility.Is(a.definition)||KarTransport.Is(a.definition)||
                FieldCabin.BlocksTroopRamp(a)||!CompactAirTransport.Usable(a,Catalog.Specs[entry.Index])||
                VcsMedicalEvac.Assigned(a)||VcsFerry.Assigned(a))return null;
            var at=a.transform.position.ToGlobalPosition();
            if((origin.Center-at).sqrMagnitude>origin.CaptureRange*origin.CaptureRange)return null;
            int free=CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))-NOInfantry.Squads.Transport.SeatsUsed(a);
            return free>=Catalog.Specs[entry.Index].Members.Length?a:null;
        }
        static string CarrierName(Player p)
        {
            if(carrier>=PositionFirst&&carrier<=PositionLast)return PositionName(carrier);
            if(carrier==AirLift)return airChoice?airChoice.unitName:"Unavailable";
            if(carrier==PersonalLift)return p&&p.Aircraft&&p.Aircraft.definition?"My "+p.Aircraft.definition.unitName:"My aircraft";
            return carrier==0?carriers[0]:Chassis((byte)carrier).unitName;
        }
        internal static VehicleDefinition Chassis(byte kind)
        {
            if(!Encyclopedia.i)return null;
            string key=kind switch
            {
                1=>"Truck2-MRAP",2=>"AFV8_APC",3=>"AFV8_IFV",
                5=>"6x6_1_APC",6=>"6x6_1_IFV",7=>"Linebreaker_APC",8=>"Linebreaker_IFV",
                _=>PoolKey(kind)
            };
            return key==null?null:Encyclopedia.i.vehicles.FirstOrDefault(d=>d&&d.unitPrefab&&d.jsonKey==key);
        }
        sealed class Account
        {
            internal int Balance=Capacity;
            internal float Last=Time.time,Next;
            internal uint Request;
            internal int Points()
            {
                if(Balance==Capacity){Last=Time.time;return Capacity;}
                int gain=(int)((Time.time-Last)/Period);
                if(gain>0){Last+=gain*Period;Balance=Math.Min(Capacity,Balance+gain);}
                return Balance;
            }
        }
        static readonly Dictionary<ulong,Account> accounts=new();
        static readonly List<Item> cart=new();
        static readonly List<uint> group=new();
        static uint pending,enterId,deployFrom;
        static int enterSeat,points=Capacity;
        static float expiration,readyAt,nextPoints;
        static bool join=true;
        static string status;
        static AircraftSelectionMenu menu;
        static SavedAirbase site;
        internal static bool Open{get;private set;}
        static void ToggleChutes(int index)
        {
            if(pending!=0||(uint)index>=cart.Count)return;
            var e=cart[index];
            if(!e.CanPack||e.Issued)return;
            e.Chutes=!e.Chutes;cart[index]=e;
            status=e.Chutes?"Parachutes packed. This squad carries half ammunition.":"Full ammunition restored.";
        }
        static Account Wallet(Player p)
        {
            ulong id=p.NetId!=0?(ulong)p.NetId:p.SteamID;
            if(!accounts.TryGetValue(id,out var a))accounts[id]=a=new Account();
            return a;
        }
        static bool Available(SavedAirbase s,Player p)=>s!=null&&!s.Disabled&&s.Airbase&&!s.Airbase.disabled&&
            !s.Airbase.AttachedAirbase&&p&&p.HQ&&s.Airbase.CurrentHQ==p.HQ&&s.CaptureRange>=60f;
        static int SiteIndex(SavedAirbase s)
        {
            int i=0;
            foreach(var entry in MissionManager.CurrentMission.airbases){if(entry==s)return i;i++;}
            return -1;
        }
        static bool CanBuy(Player player)=>player&&player.HQ&&VcsLink.CanEnter(player)&&!player.AircraftSpawnPending;
        static byte[] Packet(uint request,ushort siteIndex,bool joinNow,List<Item> items)
        {
            using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
            w.Write(request);w.Write(Action);w.Write(siteIndex);w.Write(joinNow);w.Write((byte)items.Count);
            foreach(var item in items){w.Write(item.Team);w.Write(item.Seat);w.Write(item.Carrier);w.Write((byte)((item.Solo?1:0)|(item.Chutes?2:0)));}
            WriteLifts(w,items);
            WriteFormation(w,items);
            if(directive.Set)directive.Write(w);
            return stream.ToArray();
        }
        // A passenger can choose a destination after boarding Alpha. Any
        // other aircraft would otherwise start with nobody aboard able to
        // issue it an order, including a mixed ground and air formation.
        static bool UnattendedFlight(List<Item> items,bool takingLead)
        {
            foreach(var e in items)if(e.Air&&(!takingLead||e.Flight!=0))return true;
            return false;
        }
        static void Send()
        {
            if(pending!=0||site==null||cart.Count==0)return;
            int index=SiteIndex(site);
            if(index<0||index>=65535)return;
            if(cart.Any(item=>!item.Valid())){status="Check squad and transport availability";return;}
            if(!directive.Set&&(UnattendedFlight(cart,join)||directive.Method!=Delivery.Land&&cart.Any(i=>i.Air)||
                directive.Post!=OnArrival.Reinforce&&cart.Any(i=>!i.Position&&!i.Fly)))
            {PickOrders();return;}
            if(!directive.Set&&compact&&cart.Any(i=>!i.Position&&!i.Fly))
            {
                var origin=VcsLink.Local?VcsLink.Local.Vehicle:VcsVehicle.Local;
                if(!origin||!SquadCommandUI.TryMapGround(origin.GlobalPosition(),out var here)){PickOrders();return;}
                directive.Site=here;directive.Set=true;directive.Method=Delivery.Land;
            }
            utility=false;
            if(directive.Set&&!DirectiveAllowed(cart,directive,out status))return;
            var request=MapOrderReceipt.NextId();
            var bytes=Packet(request,(ushort)index,join,cart);
            if(bytes.Length>509){status="Formation too large. Dispatch fewer aircraft together";return;}
            deployFrom=VcsLink.Assignment(VcsLink.Local);
            pending=request;expiration=Time.unscaledTime+8;status="Waiting for command";
            MapOrderReceipt.Send(bytes);
        }

        static bool Locate(SavedAirbase s,List<Item> items,Aircraft lift,out GlobalPosition[] roots,
            out Quaternion[] rotations,out HullPlacement[] hulls)
        {
            roots=new GlobalPosition[items.Count];rotations=new Quaternion[items.Count];
            hulls=new HullPlacement[items.Count];
            var footprint=new AirfieldFootprint(MissionManager.CurrentMission,LevelInfo.i.roadNetwork);
            float radius=Mathf.Min(440,s.CaptureRange*.92f);
            // The core's airport placement checks exclude runways, pads, taxiways,
            // occupied surfaces, buildings, water and steep slopes.
            for(int i=0;i<items.Count;i++)
            {
                var item=items[i];int size=item.Armor?1:Catalog.Specs[item.Index].Members.Length;
                float clearance=Mathf.Max(AirfieldFootprint.Extent(size),item.Armor&&item.Seat>=2?10:item.Armor||item.Mounted?7:3);
                if(item.Position)clearance=Mathf.Max(clearance,10f);
                bool needsHull=item.Armor||item.Mounted;
                var definition=needsHull?Chassis(item.Hull):null;
                if(needsHull)
                {
                    if(!definition)return false;
                    // The infantry footprint alone may not contain the ends of a long vehicle.
                    clearance=Mathf.Max(clearance,.5f*new Vector2(definition.width,definition.length).magnitude+1f);
                }
                bool found=false;
                for(int k=0;k<110;k++)
                {
                    float angle=(k*137.508f+i*47)*Mathf.Deg2Rad;
                    var d=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
                    // An assigned aircraft is already a live unit at this field.
                    // Find a walk-in staging point respecting native airfield exclusions.
                    var centre=item.Fly?lift.transform.position.ToGlobalPosition():s.Center;
                    float ratio=((k*19)%53)/52f;
                    float offset=item.Fly?22f+34f*ratio:radius*(.29f+.68f*ratio);
                    var pos=new GlobalPosition(centre.x+d.x*offset,centre.y,centre.z+d.z*offset);
                    if(item.Fly&&(s.Center-pos).sqrMagnitude>s.CaptureRange*s.CaptureRange)continue;
                    bool clear=true;
                    for(int j=0;j<i;j++)
                        if((AirfieldFootprint.Flat(roots[j])-AirfieldFootprint.Flat(pos)).sqrMagnitude<26*26)
                        {clear=false;break;}
                    if(!clear)continue;
                    rotations[i]=Quaternion.LookRotation(d);
                    if(!footprint.Fit(pos,rotations[i],size,clearance,out roots[i]))continue;
                    if(needsHull&&!TryStageHull(definition,roots[i],rotations[i],out hulls[i]))continue;
                    if(item.Position)
                    {
                        var gun=FieldVariants.Get(item.GunType);
                        var pad=roots[i]+d*5.2f;
                        if(!gun||!footprint.Fit(pad,rotations[i],1,3.8f,out var floor)||
                            !TryStageHull(gun,floor,rotations[i],out hulls[i]))continue;
                    }
                    found=true;break;
                }
                if(!found)return false;
            }
            return true;
        }

        internal static Result Apply(Player p,INetworkPlayer peer,byte[] b,Result r)
        {
            r.Requested=1;r.Text="Deployment unavailable";
            if(!NetworkManagerNuclearOption.i.Server.Active||!Catalog.Ready||!LevelInfo.i||!Spawner.i||MissionManager.CurrentMission?.airbases==null||
               !CanBuy(p)||b==null||b.Length<9||b[7]>4||b.Length>509||
               b[7]<2&&(b.Length<13||b[8]<1||b[8]>Limit||b.Length<9+4*b[8])||
               (peer!=null&&SquadNet.ResolvePlayer(peer)!=p))return r;
            var wallet=Wallet(p);
            // NextId is a per-player, wrapping sequence. A delayed repeat of
            // an older formation must not spend points after a newer request.
            if(r.Id==0||wallet.Request!=0&&unchecked((int)(r.Id-wallet.Request))<=0)
            {r.Text="Deployment request expired";return r;}
            wallet.Request=r.Id;
            if(b[7]==2)return Reroute(p,peer,b,r);
            if(Time.time<wallet.Next){r.Text="Deployment is cooling down";return r;}
            wallet.Next=Time.time+.75f;
            int index=BitConverter.ToUInt16(b,5);
            var baseSite=MissionManager.CurrentMission.airbases.ElementAtOrDefault(index);
            if(!Available(baseSite,p)){r.Text="Airbase lost or unavailable";return r;}
            if(b[7]==3)return BuySupport(p,peer,baseSite,b,wallet,r);
            if(b[7]==4)return BuyBayCargo(p,baseSite,b,wallet,r);
            var items=new List<Item>();int price=0;
            int trailer=9+4*b[8],cursor=trailer;
            for(int i=9;i<trailer;i+=4)
            {
                var item=new Item{Team=b[i],Seat=b[i+1],Carrier=b[i+2],Solo=(b[i+3]&1)!=0,Chutes=(b[i+3]&2)!=0};
                if(item.Air&&!ReadLift(p,baseSite,b,ref cursor,ref item))
                {r.Text="Aircraft unavailable at this base. Check hangars and seats";return r;}
                if(b[i+3]>3||!item.Valid()){r.Text="Check team or vehicle capacity";return r;}
                item=AssignLift(item,items,items.Count);price+=item.Cost(p.PlayerRank);items.Add(item);
            }
            if(!ReadFormation(b,ref cursor,items,out var formation))
            {r.Text="Formation or unit catalogue changed. Review the draft";return r;}
            Directive plan=default;
            if(cursor!=b.Length)
            {
                if(!Directive.Read(b,cursor,out plan))
                {r.Text="Check destination and insertion method";return r;}
                if(!DirectiveAllowed(items,plan,out var reason)){r.Text=reason;return r;}
                if(ParaFlight.Horizontal(plan.Site-baseSite.Center).sqrMagnitude>60000f*60000f)
                {r.Text="Choose an LZ within 60 km";return r;}
            }
            if(!plan.Set&&UnattendedFlight(items,b[7]==1)){r.Text="Select an LZ for the AI airlift";return r;}
            if(price>wallet.Points()){r.Text="Insufficient deployment points";return r;}
            Aircraft airframe=null;
            foreach(var order in items)
            {
                if(!order.Fly)continue;
                if(airframe){r.Text="One team per aircraft pickup";return r;}
                airframe=LiftFor(p,baseSite,order);
                if(!airframe||!SquadNet.Controls(p,airframe)){r.Text="Park your transport at this base with enough seats";return r;}
            }
            if(!Locate(baseSite,items,airframe,out var roots,out var rotations,out var hulls))
            {r.Text=airframe?"No walk-in space by your aircraft. Park clear of the runway":"No clear assembly area here. Try another base";return r;}
            var created=new List<GroundVehicle>();
            var vehicles=new List<GroundVehicle>(items.Count);
            var ids=new List<uint>();
            Squad waiting=null;
            string flightError=null;
            var flights=new FlightBatch[items.Count];
            var elements=new List<Reinforcement>();
            try
            {
                for(int i=0;i<items.Count;i++)
                {
                    var item=items[i];
                    GroundVehicle Spawn(VehicleDefinition definition,string name,GlobalPosition position,Quaternion rotation)
                    {
                        var unit=Spawner.i.SpawnVehicle(definition.unitPrefab,position,rotation,Vector3.zero,
                            p.HQ,name+" "+r.Id+"-"+(i+1),1f,false,null);
                        if(!unit)throw new InvalidOperationException("Native spawner refused unit");
                        created.Add(unit);return unit;
                    }
                    var hull=item.Armor||item.Mounted?
                        Spawn(hulls[i].Definition,"BattleSpace carrier",hulls[i].Position,hulls[i].Rotation):null;
                    if(hull){VcsVehicle.AssignOwner(hull,p);vehicles.Add(hull);}
                    if(item.Armor){elements.Add(new Reinforcement{Unit=hull,Armour=true,Slot=i});ids.Add(hull.persistentID.Id);continue;}
                    var infantry=Spawn(Catalog.Definitions[item.Index],"BattleSpace section",roots[i],rotations[i]);
                    var team=infantry.GetComponent<Squad>();
                    if(!team)throw new InvalidOperationException("Missing crew");
                    team.Initialize();
                    if(item.Chutes)ParachuteKit.Equip(team);
                    SquadOwnership.RecordDeployment(team,p);
                    deployed[team]=p;
                    if(item.Fly)waiting=team;
                    if(item.Air)
                    {
                        if(flights[item.Flight]==null)flights[item.Flight]=new FlightBatch{Type=item.Type};
                        flights[item.Flight].Teams.Add(team);
                        flights[item.Flight].Blocks.Add(item.Block);
                        flights[item.Flight].HasSelection|=item.Section!=0;
                        if(plan.Set&&plan.Para)ParachuteKit.Equip(team);
                    }
                    if(item.Position)
                    {
                        NavigationPolicy.Hold(team,false);
                        var field=FieldEmplacements.Spawn(item.GunType,p.HQ,hulls[i].Position.ToLocalPosition(),hulls[i].Rotation,p);
                        if(!field||!(field.Vehicle is GroundVehicle fieldUnit))throw new InvalidOperationException("Emplacement unavailable");
                        created.Add(fieldUnit);
                        field.Assign(team,p);
                        if(field.AssignedCrew!=field.RequiredCrew||field.Crew!=team||field.OperatorIndex!=2)
                            throw new InvalidOperationException("Crew could not reach the gun");
                    }
                    else if(b[7]==0&&!plan.Set&&!hull&&!item.Fly&&!item.Air)NavigationPolicy.SetSquad(team,true);
                    else NavigationPolicy.Hold(team,false);
                    if(hull&&!GroundTransport.Load(hull,team,true))throw new InvalidOperationException("Transport loading failed");
                    if(!item.Fly&&!item.Position)elements.Add(new Reinforcement{Unit=infantry,Team=team,Ground=hull,
                        Lift=item.Air?flights[item.Flight]:null,Slot=i});
                    ids.Add(infantry.persistentID.Id);
                }
                foreach(var batch in flights)
                {
                    if(batch==null)continue;
                    if(!VcsTransport.LaunchLift(p,peer,baseSite,batch.Type,batch.Teams,out batch.Aircraft,out flightError,batch.HasSelection?batch.Blocks:null))
                        throw new InvalidOperationException(flightError??"Transport could not launch");
                    flightError=null;
                }
                // Reserve the live airframe last. Reuse the ordinary NOInfantry
                // boarding order, crew, seat reservations and walk-in animation.
                if(waiting)
                {
                    string feedback=AircraftBoardingOrder.Apply(p,airframe.persistentID.Id,
                        new HashSet<uint>{waiting.Vehicle.persistentID.Id},out int granted);
                    if(granted!=1)throw new InvalidOperationException(feedback);
                }
            }
            catch(Exception e)
            {
                foreach(var batch in flights)
                {
                    if(batch==null||!batch.Aircraft)continue;
                    try{VcsTransport.RollbackLift(p,batch.Aircraft,batch.Teams);}
                    catch(Exception cleanup){Plugin.Log.LogWarning("Airlift rollback failed: "+cleanup.Message);}
                }
                for(int j=created.Count-1;j>=0;j--)if(created[j])
                {
                    if(created[j].TryGetComponent<FieldWeapon>(out var field))field.ReleaseCrew();
                    if(created[j].TryGetComponent<Squad>(out var team))deployed.Remove(team);
                    Spawner.i.ServerObjectManager.Destroy(created[j].gameObject);
                }
                Plugin.Log.LogWarning("NOInfantry: BattleSpace deployment rolled back: "+e.Message);
                r.Text=!string.IsNullOrEmpty(flightError)?flightError+" · No points spent":waiting?"Aircraft pickup unavailable. No points spent":"Could not stage formation. No points spent";return r;
            }
            wallet.Balance-=price;wallet.Next=Time.time+12;
            using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
            w.Write(r.Id);w.Write((byte)wallet.Balance);w.Write((byte)ids.Count);w.Write(b[7]);
            w.Write(items[0].Armor||items[0].Solo?(byte)0:items[0].Seat);
            foreach(var id in ids)w.Write(id);
            if(formation.Changed){w.Write((byte)formation.Layout);w.Write(formation.Gap);}
            if(peer==null)Receive(Report,stream.ToArray());else SquadNet.SendAuthenticated(peer,Report,stream.ToArray());
            // The deployment has committed. The purchase report must reach the
            // buyer before the first escort snapshot, even on a local host.
            if(!plan.Set)StartAirbasePlatoon(p,peer,r.Id,vehicles,formation.Layout,formation.Gap);
            if(plan.Set)Commission(p,peer,r.Id,elements,plan,b[7]==1,formation,baseSite.Center);
            r.Accepted=r.Requested=items.Count;r.Text="Formation deployed";return r;
        }

        internal static bool Receive(byte kind,byte[] b)
        {
            if(kind!=Report)return false;
            if(b!=null&&b.Length>8&&b[5]==0){MissionUpdate(b);return true;}
            if(b==null||b.Length<12||b[5]<1||b[5]>Limit||pending==0||BitConverter.ToUInt32(b,0)!=pending)return true;
            int rosterEnd=8+b[5]*4;
            if(b.Length!=rosterEnd&&(b.Length!=rosterEnd+2||b[rosterEnd]>=shapeNames.Length||b[rosterEnd+1]>=gaps.Length))return true;
            points=b[4];nextPoints=Time.time+Period;
            BeginRoster(pending);
            if(!Linked||b[6]==1)
            {
                shape=b.Length==rosterEnd?Shape.Wedge:(Shape)b[rosterEnd];
                interval=b.Length==rosterEnd?(byte)0:b[rosterEnd+1];
            }
            group.Clear();focus=0;
            for(int i=8;i<rosterEnd;i+=4)group.Add(BitConverter.ToUInt32(b,i));
            enterId=b[6]==1?group[0]:0;enterSeat=b[7];
            joiningInfantry=!directive.Set&&group.Count>1?enterId:0;
            joiningLift=joiningInfantry!=0&&cart.Count>0&&cart[0].Air;
            joinedFlight=false;airSlotMask=0;airRosterUntil=0;
            if(joiningLift)
            {
                for(int i=1;i<cart.Count;i++)
                    if(cart[i].Air&&cart[i].Flight==0)airSlotMask|=1<<i;
                if(airSlotMask==0)joiningInfantry=0;
            }
            pending=0;expiration=Time.unscaledTime+12;readyAt=Time.unscaledTime+.26f;status=null;
            bool requestedReinforcements=compact;
            hangar?.ResetDraft();
            Close();
            if(menu&&menu.gameObject.activeInHierarchy&&enterId!=0)menu.ReturnToMap();
            VcsSoundPack.Play("Deploy",Recording.Buckle,.64f);
            Vcs.Notify(enterId!=0?"Formation ready    /    Joining":requestedReinforcements?"Reinforcements dispatched":"Formation deployed");
            return true;
        }
        internal static bool Receipt(Result r)
        {
            if(UtilityReceipt(r))return true;
            if(pending==0||r.Id!=pending)return false;
            status=r.Text;
            if(r.Accepted==0){pending=0;Vcs.Notify(status);VcsAudio.Cue(3);}
            return true;
        }
        internal static void Tick()
        {
            if(Open&&VcsDeath.Blocked)Close();
            ReinforcementTick();
            PlatoonTick();
            // The assignment and spawn may arrive in different network ticks.
            // A client still has to finish a requested join without a camera.
            if(!GameManager.IsHeadless)HangarTick();
            else if(pending==0&&enterId==0)return;
            if(pending!=0&&Time.unscaledTime>expiration){pending=0;utility=false;status="No receipt from host. Check the tactical map";}
            if(points<Capacity&&Time.time>=nextPoints){nextPoints=Time.time+Period;points++;}
            if(enterId==0||Time.unscaledTime<readyAt)return;
            if(VcsVehicle.Pending||VcsVehicle.Active||VcsLink.Pending||VcsManifest.Pending||
                VcsLink.Assignment(VcsLink.Local)!=deployFrom||VcsDeath.Blocked)
            {
                // The player has since taken a different unit or is in a death transition.
                enterId=0;return;
            }
            if(Time.unscaledTime>expiration){enterId=0;Vcs.Notify("Formation on map. Select it to join");return;}
            // A parked aircraft can briefly lose wheel contact after purchase.
            // Keep the join queued until the same eligibility check passes again.
            if(!GameManager.GetLocalPlayer<Player>(out var player)||!CanBuy(player))return;
            if(!new PersistentID{Id=enterId}.TryGetUnit(out var unit)||!unit||unit.disabled)return;
            if(unit.TryGetComponent<Squad>(out var s))
            {
                if(!s.Initialized||!VcsRules.Eligible(s,enterSeat))return;
                VcsLink.Take(s,enterSeat);
            }
            else VcsVehicle.Take(unit);
            enterId=0;
            if(!GameManager.IsHeadless&&DynamicMap.mapMaximized&&DynamicMap.i)DynamicMap.i.Minimize();
        }
        internal static void Clear()
        {
            ReinforcementClear();
            PlatoonClear();
            Close();hangar?.Dispose();hangar=null;ReleaseBadges();group.Clear();focus=-1;deployed.Clear();accounts.Clear();cart.Clear();pending=enterId=deployFrom=0;site=null;menu=null;
            points=Capacity;status=null;
        }
    }
}
