using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;
using BayLoad=NOInfantry.Squads.VcsTransport.SupplyFit;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        internal static bool DeliveryStore(WeaponMount m)=>SupplyPayload(m);
        internal static bool HasDeliveryBay(AircraftDefinition def)
        {
            if(!def||!def.unitPrefab||!def.unitPrefab.TryGetComponent<Aircraft>(out var a)||
                !a.weaponManager||a.weaponManager.hardpointSets==null)return false;
            foreach(var set in a.weaponManager.hardpointSets)
                if(SupplyStation(set))foreach(var m in set.weaponOptions)if(SupplyPayload(m))return true;
            return false;
        }
        // Exactly the same native stock, station, chute and custom footprint checks
        // as Cargo Delivery. A reinforcement sortie has a named base and a fixed DZ.
        internal static List<SupplyFit> BayOptions(Player p,SavedAirbase origin,AircraftDefinition def)
        {
            var offer=new SupplyOffer{Aircraft=def};
            if(!SupplyType(p,def,out var a)||!Airfield(origin,p)||!Bay(origin.Airbase,def))return offer.Rows;
            SupplyChoices(p,null,def,offer,origin);
            if(AIAircraftPolicy.FixedWing(a))offer.Rows.RemoveAll(i=>i.RequiresLanding);
            offer.Rows.Sort((l,r)=>l.Slot!=r.Slot?l.Slot.CompareTo(r.Slot):
                string.Compare(l.Label,r.Label,StringComparison.OrdinalIgnoreCase));
            return offer.Rows;
        }
        internal static uint BayKey(SupplyFit fit)=>FreightKey(fit.Key+"|"+fit.Quantity);
        static bool BayPlan(Player p,SavedAirbase origin,AircraftDefinition def,List<SupplyFit> lines,
            out Freight plan,out string error)
        {
            plan=null;error="Choose cargo";
            if(lines==null||lines.Count<1||lines.Count>MaxManifest||!SupplyType(p,def,out var a))return false;
            plan=new Freight{Type=def,Origin=origin,Marked=true,Plane=AIAircraftPolicy.FixedWing(a)};
            foreach(var line in lines)
            {
                if(line.Origin!=origin||line.Type!=def)return false;
                if(line.RequiresLanding)
                {
                    if(plan.Plane){error="This load needs a landing. Choose a helicopter.";return false;}
                    plan.Land=true;
                }
                else plan.Drop=true;
                plan.Guided|=line.Glider;
                plan.Lines.Add(line);
            }
            return SupplyCheck(p,plan,out _,out _,out plan.Quote,out error);
        }
        internal static bool QuoteBay(Player p,SavedAirbase origin,AircraftDefinition def,List<SupplyFit> lines,
            out float total,out string method,out string error)
        {
            total=0;method=null;
            if(!BayPlan(p,origin,def,lines,out var plan,out error))return false;
            total=plan.Quote.Total;method=plan.Delivery;return true;
        }
        internal static Result DispatchBay(Player p,SavedAirbase origin,AircraftDefinition def,List<SupplyFit> lines,
            GlobalPosition point,float expected,Result result)
        {
            foreach(var job in supplyJobs.Values)
                if(job.Customer==p)return Reject(result,"Cargo already inbound");
            if(!BayPlan(p,origin,def,lines,out var plan,out string error))return Reject(result,error??"Check cargo");
            if(!(Mathf.Abs(expected-plan.Quote.Total)<=.0001f))return Reject(result,"Cargo price changed. Review the load");
            plan.Point=point;
            if(plan.Land)
            {
                var a=def.unitPrefab.GetComponent<Aircraft>();
                if(!CargoZone(a,plan.Point,plan.Drop,out plan.Landing))return Reject(result,"Move the cargo zone to clear landing space");
                if(!plan.Drop)plan.Point=plan.Landing;
            }
            plan.Summary=DescribeLoad(plan);
            // No squad lease is needed to place a paid delivery on a fixed zone
            // from a tank. The flight remains owned by this verified player.
            return DispatchSupply(p,null,plan,result);
        }
    }

    internal static partial class VcsDeployment
    {
        enum BayTab { Stores, Troops, Cargo }
        static BayTab bayTab;
        static readonly List<Item> bayTeams=new();
        static readonly List<BayLoad> bayChoices=new(),bayManifest=new();
        static readonly List<int> baySlots=new();
        static AircraftDefinition bayAircraft;
        static int bayOffset,baySlot;
        static bool supportsCargo,supportsTroops,cargoPick;
        static float bayTotal;
        static string bayMethod;
        static Directive cargoZone;
        static bool HasBayOrder=>bayTab==BayTab.Cargo&&bayManifest.Count>0;
        static int ActiveBay=>baySlot<baySlots.Count?baySlots[baySlot]:-1;
        static void ResetBays()
        {
            bayTab=BayTab.Stores;bayAircraft=null;cargoZone=default;
            bayOffset=baySlot=0;bayTotal=0;bayMethod=null;
            bayTeams.Clear();bayChoices.Clear();bayManifest.Clear();baySlots.Clear();
        }
        static void InspectBays()
        {
            var def=PilotChoice;
            if(bayAircraft==def||!def)return;
            ResetBays();bayAircraft=def;
            supportsCargo=VcsTransport.HasDeliveryBay(def);
            supportsTroops=NOInfantry.Squads.Transport.Supported(def)&&VcsTransport.LiftSeats(def)>0&&Plugin.AllowAIAircraftInfantry.Value;
            NativeCompartments(def);
        }
        static void SelectBay(Player p,BayTab tab)
        {
            if(pending!=0||tab==bayTab||!PilotChoice)return;
            bayTab=tab;bayOffset=0;status=null;
            if(tab==BayTab.Cargo&&bayChoices.Count==0)
            {
                bayChoices.AddRange(VcsTransport.BayOptions(p,LaunchField,PilotChoice));
                // Always show compatible physical compartments, even if faction
                // stock is exhausted. Never infer the station from a shared store.
                baySlots.Clear();
                if(wholeBay>=0)baySlots.Add(wholeBay);
                if(noseBay>=0)baySlots.Add(noseBay);
                if(rampBay>=0)baySlots.Add(rampBay);
                foreach(var option in bayChoices)
                    if(!baySlots.Contains(option.Slot))baySlots.Add(option.Slot);
                if(baySlots.Count==0)status="No compatible cargo or stock at this airfield";
            }
            if(tab!=BayTab.Troops||bayTeams.Count!=0)return;
            int seats=VcsTransport.LiftSeats(PilotChoice);
            for(int i=0;i<Math.Min(255,Catalog.Specs.Length);i++)
            {
                var item=new Item{Team=(byte)i,Type=PilotChoice,Carrier=AirLift,Seats=seats};
                if(item.Valid()&&VcsTransport.DeploymentLifts(p,LaunchField,Catalog.Specs[i]).Contains(PilotChoice))
                    bayTeams.Add(item);
            }
            if(bayTeams.Count==0)status="No compatible teams can board this aircraft here";
        }
        static void AddBayTeam(int i)
        {
            if((uint)i>=bayTeams.Count||pending!=0)return;
            if(cart.Count>=Limit){status="Formation full. Remove one element first";return;}
            if(cart.Count!=0&&site!=LaunchField){status="Choose the same base as your formation or clear the existing draft";return;}
            if(!bayTeams[i].Valid()){status="This team needs more cabin space. Select Auto";return;}
            var item=AssignLift(bayTeams[i],cart,cart.Count);
            if(cart.Count==0)site=LaunchField;
            cart.Add(item);status=null;
            if(Plane(item.Type)&&!directive.Para){directive.Method=Delivery.Straight;directive.Set=false;}
            VcsAudio.Cue(2);
        }
        static bool HasBayTeam=>PilotChoice&&cart.Any(item=>item.Air&&item.Type==PilotChoice);
        // Keep insertion order, including repeated mixed loads on the same station.
        // Consecutive duplicates share a run, so a packed bay still fits one order.
        static int BayRuns(List<BayLoad> lines)
        {
            int runs=0;BayLoad last=null;
            foreach(var line in lines)if(line!=last){last=line;runs++;}
            return runs;
        }
        static bool AddBayLoad(Player p,int i)
        {
            if((uint)i>=bayChoices.Count||pending!=0)return false;
            if(bayManifest.Count>=VcsTransport.MaxManifest){status="Cargo manifest full";return false;}
            if(BayBlocked(bayChoices[i].Slot)){status="Remove cargo in the conflicting hold first";return false;}
            bayManifest.Add(bayChoices[i]);
            if(22+Encoding.UTF8.GetByteCount(PilotChoice.jsonKey)+6*BayRuns(bayManifest)>509)
                status="Manifest full. Group identical cargo together";
            else if(VcsTransport.QuoteBay(p,LaunchField,PilotChoice,bayManifest,out var fee,out var method,out status))
            {bayTotal=fee;bayMethod=method;status=null;return true;}
            bayManifest.RemoveAt(bayManifest.Count-1);
            status??="This item does not fit the selected bay";return false;
        }
        static void RemoveBayLoad(Player p,int index)
        {
            if((uint)index>=bayManifest.Count||pending!=0)return;
            bayManifest.RemoveAt(index);bayTotal=0;bayMethod=status=null;
            if(bayManifest.Count>0)VcsTransport.QuoteBay(p,LaunchField,PilotChoice,bayManifest,out bayTotal,out bayMethod,out status);
        }
        static void PurchaseCargo()
        {
            if(!HasBayOrder||!PilotChoice||pending!=0||!(bayTotal>0))return;
            if(!cargoZone.Set){PickCargoZone();return;}
            using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
            var key=Encoding.UTF8.GetBytes(PilotChoice.jsonKey);
            pending=MapOrderReceipt.NextId();
            w.Write(pending);w.Write(Action);w.Write((ushort)SiteIndex(LaunchField));w.Write((byte)4);w.Write((byte)key.Length);w.Write(key);
            w.Write((byte)BayRuns(bayManifest));
            w.Write(bayTotal);w.Write(cargoZone.Site.x);w.Write(cargoZone.Site.z);
            for(int i=0;i<bayManifest.Count;)
            {
                var first=bayManifest[i];int n=1;
                while(i+n<bayManifest.Count&&bayManifest[i+n]==first)n++;
                w.Write(VcsTransport.BayKey(first));w.Write((ushort)n);i+=n;
            }
            UtilitySend(stream.ToArray());
        }
        static Result BuyBayCargo(Player p,SavedAirbase field,byte[] b,Account wallet,Result r)
        {
            r.Text="Cargo manifest unavailable";
            int length=b[8];
            if(length<1||length>120||b.Length<28+length||b.Length!=22+length+6*b[9+length]||!Encyclopedia.i)return r;
            var key=Encoding.UTF8.GetString(b,9,length);
            var def=Encyclopedia.i.aircraft.FirstOrDefault(x=>x&&x.jsonKey==key);
            if(!SupportAircraft(p,field,def))return r;
            float cost=BitConverter.ToSingle(b,10+length);
            var mark=new GlobalPosition(BitConverter.ToSingle(b,14+length),0,BitConverter.ToSingle(b,18+length));
            if(!(cost>0&&cost<1e6f&&Mathf.Abs(mark.x)<1e7f&&Mathf.Abs(mark.z)<1e7f)||
                !SquadCommandUI.TryMapGround(mark,out var ground)||ParaFlight.Horizontal(ground-field.Center).sqrMagnitude>60000f*60000f)
            {r.Text="Choose a cargo zone within 60 km";return r;}
            var table=new Dictionary<uint,BayLoad>();
            foreach(var line in VcsTransport.BayOptions(p,field,def))
            {
                uint token=VcsTransport.BayKey(line);
                table[token]=table.ContainsKey(token)?null:line;
            }
            var lines=new List<BayLoad>();
            for(int offset=22+length;offset<b.Length;offset+=6)
            {
                int count=BitConverter.ToUInt16(b,offset+4);
                if(count==0||count>VcsTransport.MaxManifest-lines.Count||
                    !table.TryGetValue(BitConverter.ToUInt32(b,offset),out var line)||line==null)
                {r.Text="Cargo changed. Select the load again";return r;}
                for(int i=0;i<count;i++)lines.Add(line);
            }
            var receipt=VcsTransport.DispatchBay(p,field,def,lines,ground,cost,r);
            if(receipt.Accepted>0)wallet.Next=Time.time+12;
            return receipt;
        }
    }
}
