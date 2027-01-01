using System;
using System.IO;
using System.Collections.Generic;
using NuclearOption.SavedMission;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        // A quote is private to the requesting player and cannot move between
        // squads or aircraft. Only server catalogue indices ever cross the wire.
        internal sealed class SupplyFit
        {
            internal AircraftDefinition Type;
            internal SavedAirbase Origin;
            internal WeaponMount Mount;
            internal UnitDefinition Cargo;
            internal int Slot,Quantity;
            internal bool Glider=>SupplyGlideStore.IsStore(Mount.info);
            internal bool AirStore=>Glider||ReconDroneRack.IsStore(Mount.info);
            internal bool RequiresLanding
            {
                get
                {
                    if(AirStore)return false;
                    if(Cargo)return !HasCargoChute(Cargo);
                    var prefab=Mount.prefab;
                    var fixedUnit=prefab?prefab.GetComponentInChildren<MountedUnit>(true):null;
                    if(!fixedUnit&&Mount.info.weaponPrefab)fixedUnit=Mount.info.weaponPrefab.GetComponentInChildren<MountedUnit>(true);
                    if(fixedUnit)return !HasCargoChute(fixedUnit.definition);
                    return Mount.info.mountedUnit;
                }
            }
            internal string Label=>Glider?"Grasshopper":Cargo?Cargo.unitName:
                Mount==ReconDroneRack.PalletMount?"Drone Pallet ("+DronePallet.Capacity+" drones)":
                string.IsNullOrEmpty(Mount.info.shortName)?Mount.mountName:Mount.info.shortName;
            internal string Key=>Type.jsonKey+"|"+Slot+"|"+Mount.jsonKey+"|"+Cargo?.jsonKey;
        }
        sealed class SupplyOffer
        {
            internal Squad Team;
            internal uint Token,Id;
            internal float Expiry;
            internal AircraftDefinition Aircraft;
            internal readonly List<SupplyFit> Rows=new();
            internal Freight Approved;
        }
        // The manifest is resolved again before the charge. Never infer the
        // contents of a custom cargo container from the name of its parent.
        sealed class Freight
        {
            internal AircraftDefinition Type;
            internal SavedAirbase Origin;
            internal readonly List<SupplyFit> Lines=new();
            internal bool Marked,ForceAir,Land,Plane,Guided,Drop;
            internal GlobalPosition Point,Landing;
            internal DeliveryPrice Quote;
            internal string Summary;
            internal string Delivery=>Land?(Drop?"Drop + land":"Quick landing"):Guided?"Guided drop":"Airdrop";
        }
        // The customer hires the carrier. Only the carrier is discounted.
        // Fixed stores, empty racks and custom-cargo rounds use stock prices.
        internal const int DeliveryPercent=20;
        static float FlightFee(AircraftDefinition type)=>type.value*(DeliveryPercent/100f);
        readonly struct DeliveryPrice
        {
            internal readonly float Flight,Payload;
            internal float Total=>Flight+Payload;
            internal DeliveryPrice(AircraftDefinition type,double payload)
            {Flight=FlightFee(type);Payload=(float)payload;}
            internal bool Valid=>Flight>0&&Payload>=0&&Total<1e6f;
        }
        static string DescribeLoad(Freight plan)
        {
            var counts=new Dictionary<string,int>();
            foreach(var fit in plan.Lines)
            {
                string name=fit.Label;
                counts[name]=counts.TryGetValue(name,out var quantity)?quantity+fit.Quantity:fit.Quantity;
            }
            var result=new System.Text.StringBuilder();
            int shown=0,other=0;
            foreach(var group in counts)
            {
                if(shown>=3){other+=group.Value;continue;}
                if(shown++>0)result.Append(" · ");
                result.Append(group.Value).Append("× ").Append(Short(group.Key,28));
            }
            if(other>0)result.Append(" +").Append(other).Append(" more");
            return result.ToString();
        }
        static readonly Dictionary<Player,SupplyOffer> supplyOffers=new();
        static bool SupplyType(Player p,AircraftDefinition def,out Aircraft a)
        {
            a=null;
            return def&&def.value>0&&Finite(def.value)&&def.unitPrefab&&def.IsAllowed(MissionManager.AllowEventContent)&&
                p.HQ.restrictedAircraft?.Contains(def.jsonKey)!=true&&def.aircraftParameters!=null&&
                def.unitPrefab.TryGetComponent(out a)&&a.definition&&a.weaponManager&&a.weaponManager.hardpointSets!=null;
        }
        static bool SupplyStation(HardpointSet set)
        {
            if(set?.weaponOptions==null||set.hardpoints==null||set.hardpoints.Count==0)return false;
            foreach(var point in set.hardpoints)if(point==null||!point.transform)return false;
            return true;
        }
        static bool SupplyPayload(WeaponMount m)
        {
            if(!m||!m.info||!m.prefab||m.info.nuclear||Catalog.InfantryMount(m))return false;
            if(SupplyGlideStore.IsStore(m.info)||ReconDroneRack.IsStore(m.info))return true;
            // Native Hardpoint.SpawnMount looks for UnitCargo on the root
            // object. Skip an incomplete modded mount before charging for it.
            return m.Cargo?m.prefab.TryGetComponent<UnitCargo>(out _):m.info.mountedUnit||m.info.rearmGround;
        }
        static bool CargoDefinition(UnitDefinition unit)=>unit&&unit.unitPrefab&&unit.mass>0&&Finite(unit.mass)&&
            !string.IsNullOrEmpty(unit.jsonKey)&&!Catalog.Is(unit)&&
            Encyclopedia.Lookup.TryGetValue(unit.jsonKey,out var current)&&current==unit;
        static bool SupplyCheck(Player p,Freight plan,out Loadout load,out Dictionary<VehicleDefinition,FactionHQ.RuntimeSupply> stock,out DeliveryPrice price,out string problem)
        {
            // Pack parachute loads nearest the ramp first. Some combinations
            // only fit in the original order, in which case the physical rear
            // load determines the safe method for everything behind it.
            if(plan.Drop&&plan.Land&&CheckBays(p,plan,true,out load,out stock,out price,out problem))return true;
            return CheckBays(p,plan,false,out load,out stock,out price,out problem);
        }
        static bool CheckBays(Player p,Freight plan,bool airFirst,out Loadout load,
            out Dictionary<VehicleDefinition,FactionHQ.RuntimeSupply> stock,out DeliveryPrice price,out string problem)
        {
            stock=null;load=null;price=default;problem="Cargo or departure base unavailable";
            if(!SupplyType(p,plan.Type,out var a)||!Airfield(plan.Origin,p)||plan.Lines.Count==0)return false;
            var sets=a.weaponManager.hardpointSets;
            var baseUnit=plan.Origin.Airbase;
            var mounts=new WeaponMount[sets.Length];
            var keys=new List<string>[sets.Length];
            var dropCount=airFirst?new int[sets.Length]:null;
            foreach(var item in plan.Lines)
            {
                int i=item.Slot;
                if(item.Type!=plan.Type||(uint)i>=sets.Length||!SupplyPayload(item.Mount)||
                    !SupplyStation(sets[i])||!System.Linq.Enumerable.Contains(sets[i].weaponOptions,item.Mount))return false;
                var m=item.Mount;
                if(mounts[i]&&(mounts[i]!=m||!item.Cargo))
                {problem="Station "+(i+1)+" is already occupied";return false;}
                mounts[i]=m;
                if(m.Cargo&&!item.Glider)
                {
                    if(!CargoDefinition(item.Cargo)||!item.Cargo.IsAllowed(MissionManager.AllowEventContent))return false;
                    var manifest=keys[i]??=new List<string>();
                    if(airFirst&&!item.RequiresLanding)manifest.Insert(dropCount[i]++,item.Cargo.jsonKey);
                    else manifest.Add(item.Cargo.jsonKey);
                }
                else if(item.Cargo)return false;
            }
            var slots=new List<Loadout.Mount>(sets.Length);
            for(int i=0;i<sets.Length;i++)
                slots.Add(!mounts[i]?Loadout.Mount.Empty:keys[i]==null?new Loadout.Mount(mounts[i]):new Loadout.Mount(mounts[i],new CargoLoad(keys[i])));
            load=new Loadout(slots);
            if(!load.AllowedByHQ(a.weaponManager,p.HQ))return false;
            // A forward drone pallet must roll through the rear bay. Two
            // pallets work because DroneRackRelease empties the rear one first.
            for(int i=0;i<sets.Length;i++)
                if(mounts[i]&&mounts[i]==ReconDroneRack.PalletMount&&
                   CargoBayOccupancy.Bay(sets[i])==CargoBayOccupancy.Bays.Front)
                    for(int j=0;j<sets.Length;j++)
                        if(j!=i&&mounts[j]&&mounts[j]!=ReconDroneRack.PalletMount&&
                           CargoBayOccupancy.Native(sets[j],mounts[j])&&CargoBayOccupancy.Bay(sets[j])!=CargoBayOccupancy.Bays.Front)
                        {problem="Leave the rear bay clear for the forward drone pallet";return false;}
            // The checker validates inventory, conflicting mounts and packing.
            // Sum the native charges directly. Subtracting them from a large
            // float balance loses precision for small loads and modded prices.
            double payload=0;
            int drones=0;
            var res=new WeaponChecker.LoadoutResources(1e6f,0,new Dictionary<VehicleDefinition,FactionHQ.RuntimeSupply>());
            for(int i=0;i<sets.Length;i++)
            {
                var m=mounts[i];
                if(!m)continue;
                var set=sets[i];
                if(ReconDroneRack.IsStore(m.info))
                    drones+=Mathf.Max(1,m.ammo)*set.hardpoints.Count*(m==ReconDroneRack.PalletMount?DronePallet.Capacity:1);
                if(!WeaponChecker.VetWeapon(ref res,m,set,load,p,p.HQ,baseUnit,out problem,out _))return false;
                float rack=WeaponChecker.GetMountCost(m,set);
                if(!Finite(rack)||rack<0){problem="Invalid cargo station cost";return false;}
                payload+=rack;
                if(keys[i]==null)continue;
                float unitPrice=m.info.costPerRound;
                if(!Finite(unitPrice)||unitPrice<0){problem="Invalid custom cargo cost";return false;}
                // UnitCargo.SpawnFromLoadout consumes CarriedUnits in insertion order.
                // Match the native weight, footprint and shared depot reservations.
                var limits=new CargoLimits(set.dimensions,set.massLimit);
                // A modded mirrored station creates one complete UnitCargo
                // per hardpoint. Pack each physical bay, reserving against the
                // same depot so mirrored loads cannot duplicate stock.
                bool depot=baseUnit.HasVehicleDepot();
                foreach(var anchor in set.hardpoints)
                {
                    var packer=new RectPacker(set.dimensions.x,set.dimensions.z);
                    float mass=0;
                    foreach(var key in keys[i])
                        if(!WeaponChecker.VetCargo(limits,packer,ref mass,unitPrice,key,
                             depot,baseUnit,ref res,out problem,out _))return false;
                    payload+=(double)unitPrice*keys[i].Count;
                }
            }
            // Validate on quote and again before dispatch. The core retains
            // control of launch slots as concurrent patrols enter service.
            if(drones>0&&!ReconDrones.HasCapacity(p.HQ,drones))
            {problem="Insufficient recon drone slots. Reduce the load or wait for patrols to finish.";return false;}
            stock=res.VehicleSupply;
            price=new DeliveryPrice(plan.Type,payload);
            if(price.Valid)return true;
            problem="Invalid delivery price";
            return false;
        }
        static List<SavedAirbase> CargoBases(Player p,Squad s,AircraftDefinition def)
        {
            var sites=new List<SavedAirbase>();
            foreach(var field in MissionManager.CurrentMission.airbases)
                if(Airfield(field,p)&&Bay(field.Airbase,def))sites.Add(field);
            var here=s.transform.position;
            sites.Sort((left,right)=>(left.Center.ToLocalPosition()-here).sqrMagnitude.CompareTo(
                (right.Center.ToLocalPosition()-here).sqrMagnitude));
            return sites;
        }
        static void SupplyChoices(Player p,Squad s,AircraftDefinition def,SupplyOffer offer,SavedAirbase departure=null)
        {
            if(!SupplyType(p,def,out var a))return;
            var sets=a.weaponManager.hardpointSets;
            var sites=departure==null?CargoBases(p,s,def):new List<SavedAirbase>{departure};
            if(sites.Count==0)return;
            var seen=new HashSet<string>();
            var plan=new Freight{Type=def};

            for(int i=0;i<sets.Length;i++)
            {
                var set=sets[i];
                if(!SupplyStation(set))continue;
                foreach(var m in set.weaponOptions)
                {
                    if(!SupplyPayload(m))continue;
                    foreach(var site in sites)
                    {
                        bool Offer(UnitDefinition unit)
                        {
                            if(unit&&Catalog.Is(unit))return false;
                            var entry=new SupplyFit{Type=def,Origin=site,Mount=m,Slot=i,Cargo=unit,
                                Quantity=(unit?1:Mathf.Max(1,m.ammo))*set.hardpoints.Count};
                            string key=entry.Key;
                            if(string.IsNullOrEmpty(entry.Label)||seen.Contains(key))return false;
                            plan.Origin=site;plan.Lines.Clear();plan.Lines.Add(entry);
                            if(!SupplyCheck(p,plan,out _,out _,out _,out _))return false;
                            seen.Add(key);offer.Rows.Add(entry);return !offer.Aircraft;
                        }
                        if(m.Cargo&&!SupplyGlideStore.IsStore(m.info))
                        {
                            // Native Custom Cargo includes non-vehicle definitions,
                            // notably supply pallets. Only filter synthetic squads.
                            var limits=new CargoLimits(set.dimensions,set.massLimit);
                            foreach(var unit in Encyclopedia.Lookup.Values)
                                if(CargoDefinition(unit)&&CargoManagerUI.AllowedAndFits(limits,0,unit)&&Offer(unit))return;
                        }
                        else if(Offer(null))return;
                    }
                }
            }
        }
        static string SupplyText(string value)=>string.IsNullOrWhiteSpace(value)?"Airbase":Short(value,42);
        // Ground vehicles expose an airdrop flag. Native containers instead
        // need the actual canopy, since IsAirdroppable admits all non-vehicles.
        internal static bool HasCargoChute(UnitDefinition def)
        {
            if(!def||!def.unitPrefab)return false;
            if(def.unitPrefab.TryGetComponent<GroundVehicle>(out _))return def.IsAirdroppable;
            if(!def.unitPrefab.TryGetComponent<Container>(out var bin))return false;
            return F.Get<GameObject>(bin,"parachuteSystem");
        }
        static GlobalPosition CargoRequester(Squad team,Player p)
        {
            int member=VcsLink.ControlledMember(team);
            if(member>=0&&VcsLink.Controller(team)==p&&team.Members!=null&&member<team.Members.Length&&team.Members[member]?.Part)
                return VcsLink.MemberFeet(team,member).ToGlobalPosition();
            return team.Vehicle.GlobalPosition();
        }
        static bool CargoZone(Aircraft a,GlobalPosition mark,bool offset,out GlobalPosition site)
        {
            var center=mark.ToLocalPosition();
            for(int i=0;i<72;i++)
            {
                // Keep the landing footprint off the requesting squad and
                // clear of any parachutes from the first pass.
                float radius=offset?34f+i*1.35f:i==0?0:15f+i*1.25f,angle=i*2.39996323f;
                var sample=center+new Vector3(Mathf.Sin(angle),0f,Mathf.Cos(angle))*radius;
                if(!AIAircraftPolicy.TryLandSurface(sample,a,out var point)||VcsMedicalEvac.OccupiedPad(a,point)||
                   !AIAircraftPolicy.SiteSafe(a,point)||!PickupFootprint(a,point))continue;
                site=point.ToGlobalPosition();return true;
            }
            site=default;return false;
        }
        static Result QuoteCargo(Player p,Squad s,SupplyOffer offer,byte[] b,Result r)
        {
            int count=BitConverter.ToUInt16(b,22);
            if(count<1||count>MaxManifest||b.Length!=37+2*count||b[24]>3||
               !SupplyType(p,offer.Aircraft,out var a))return Reject(r,"Choose a valid cargo manifest");
            var plan=new Freight{Type=offer.Aircraft,Marked=(b[24]&1)!=0,ForceAir=(b[24]&2)!=0,Plane=AIAircraftPolicy.FixedWing(a)};
            var point=plan.Marked?new GlobalPosition(BitConverter.ToSingle(b,25),BitConverter.ToSingle(b,29),
                BitConverter.ToSingle(b,33)):CargoRequester(s,p);
            if(!Finite(point.x)||!Finite(point.y)||!Finite(point.z)||!SquadCommandUI.TryMapGround(point,out plan.Point))
                return Reject(r,"Select a clear cargo drop zone");
            for(int i=0;i<count;i++)
            {
                var index=BitConverter.ToUInt16(b,37+2*i);
                if(index>=offer.Rows.Count)return Reject(r,"Refresh cargo choices");
                var item=offer.Rows[index];plan.Lines.Add(item);
                plan.Guided|=item.Glider;
                if(item.RequiresLanding)
                {
                    if(plan.Plane)return Reject(r,SupplyText(item.Label)+" needs a landing. Choose a helicopter or tiltwing.");
                    if(plan.ForceAir)return Reject(r,SupplyText(item.Label)+" has no parachute. Choose Auto for landing.");
                    plan.Land=true;
                }
                else plan.Drop=true;
            }
            string issue="No compatible hangar";
            bool approved=false;
            foreach(var site in CargoBases(p,s,plan.Type))
            {
                plan.Origin=site;
                if(SupplyCheck(p,plan,out _,out _,out plan.Quote,out issue)){approved=true;break;}
            }
            if(!approved)return Reject(r,issue??"Aircraft cannot carry this combination");
            if(plan.Land)
            {
                if(!CargoZone(a,plan.Point,!plan.Marked||plan.Drop,out plan.Landing))
                    return Reject(r,"No safe landing for cargo without a chute. Move the drop zone.");
                if(!plan.Drop)plan.Point=plan.Landing;
            }
            plan.Summary=DescribeLoad(plan);
            offer.Approved=plan;offer.Id=r.Id;offer.Expiry=Time.unscaledTime+90;
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Supplies);w.Write(r.Id);w.Write((byte)2);w.Write(p.Allocation);
            w.Write(plan.Quote.Total);w.Write(SupplyText(plan.Origin.DisplayName??plan.Origin.UniqueName));
            w.Write(plan.Delivery);w.Write(plan.Point.x);w.Write(plan.Point.y);w.Write(plan.Point.z);
            w.Write(plan.Quote.Flight);w.Write(plan.Quote.Payload);
            SendTo(p,stream.ToArray());
            return OK(r,"Cargo quote ready");
        }
        static Result SupplyOrder(Player p,Squad s,byte[] b,Op op,Result r)
        {
            if(!Encyclopedia.i||Time.timeScale<=0||!s.Server||!s.Vehicle||s.Vehicle.disabled||
               s.Mode!=SquadMode.Ground||!s.Initialized||s.Vehicle.NetworkHQ!=p.HQ||s.AliveCount<1||
               !SquadOwnership.CanCommand(s,p))return Reject(r,"Control a friendly squad on the ground");
            foreach(var flight in supplyJobs.Values)
                if(flight.Customer==p||flight.Team==s)return Reject(r,"Cargo already inbound");
            SupplyFit choice=null;
            if(op!=Op.SupplyList)
            {
                if(!supplyOffers.TryGetValue(p,out var prior)||prior.Team!=s||prior.Token!=Id(b,6)||
                   prior.Id!=Id(b,18)||prior.Expiry<Time.unscaledTime)return Reject(r,"Flight options expired. Refresh cargo.");
                if(op==Op.SupplyBuy)
                {
                    if(prior.Approved==null||b[22]!=0)return Reject(r,"Review your manifest first");
                    supplyOffers.Remove(p);return DispatchSupply(p,s,prior.Approved,r);
                }
                if(prior.Aircraft)return QuoteCargo(p,s,prior,b,r);
                int row=BitConverter.ToUInt16(b,22);
                if(b.Length!=24||row>=prior.Rows.Count)return Reject(r,"Select a valid aircraft");
                choice=prior.Rows[row];
            }
            var offer=new SupplyOffer{Team=s,Token=Id(b,6),Id=r.Id,Aircraft=choice?.Type,Expiry=Time.unscaledTime+600};
            if(choice!=null)SupplyChoices(p,s,choice.Type,offer);
            else foreach(var def in Encyclopedia.i.aircraft)
            {
                try{SupplyChoices(p,s,def,offer);}
                catch(Exception e){Plugin.Log.LogWarning("Skipping cargo aircraft "+def?.unitName+" / "+e.Message);}
            }
            if(offer.Rows.Count==0)return Reject(r,"No cargo available from friendly airbases");
            offer.Rows.Sort((a,b)=>offer.Aircraft&&a.Glider!=b.Glider?a.Glider?-1:1:
                string.Compare(offer.Aircraft?a.Label:a.Type.unitName,offer.Aircraft?b.Label:b.Type.unitName,StringComparison.OrdinalIgnoreCase));
            supplyOffers[p]=offer;
            // Deliver the catalogue in bounded pieces so modded cargo lists are not cut off.
            int bound=Math.Min(offer.Rows.Count,ushort.MaxValue);
            for(int start=0;start<bound;start+=80)
            {
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                w.Write((byte)Wire.Supplies);w.Write(r.Id);w.Write((byte)(offer.Aircraft?1:0));w.Write(p.Allocation);
                w.Write((ushort)bound);w.Write((ushort)start);
                for(int i=start;i<Math.Min(start+80,bound);i++)
                {
                    var item=offer.Rows[i];
                    w.Write(SupplyText(offer.Aircraft?item.Label:item.Type.unitName));
                    w.Write(SupplyText(offer.Aircraft?item.Type.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets[item.Slot].name:item.Origin.DisplayName??item.Origin.UniqueName));
                    w.Write(FreightKey(offer.Aircraft?item.Key:item.Type.jsonKey));
                    w.Write(offer.Aircraft?item.Cargo?item.Cargo.mass*.001f*item.Quantity:0f:FlightFee(item.Type));
                    w.Write((ushort)item.Slot);w.Write((ushort)Math.Min(ushort.MaxValue,item.Quantity));
                    // Preserve bit 0 (custom load / fixed wing) and report
                    // the validated deployment method on each cargo row.
                    byte flags=(byte)((offer.Aircraft?(bool)item.Cargo:AIAircraftPolicy.FixedWing(item.Type.unitPrefab.GetComponent<Aircraft>()))?1:0);
                    if(offer.Aircraft&&item.RequiresLanding)flags|=2;
                    w.Write(flags);
                }
                SendTo(p,stream.ToArray());
            }
            return OK(r,"Flight options updated");
        }
        static Result DispatchSupply(Player p,Squad s,Freight plan,Result r)
        {
            if(!SupplyCheck(p,plan,out var load,out var stock,out var quote,out string reason)||
               quote.Flight!=plan.Quote.Flight||quote.Payload!=plan.Quote.Payload)
                return Reject(r,reason??"Cargo or cost changed. Refresh cargo.");
            float cost=quote.Total;
            if(!(p.Allocation>=cost))return Reject(r,"Insufficient personal funds");
            var bay=Bay(plan.Origin.Airbase,plan.Type);
            if(!bay)return Reject(r,"Hangar no longer available");
            var old=F.Get<GameObject>(bay,"spawnedObject");
            var before=p.HQ.GetUnitSupply(plan.Type);
            var outcome=bay.TrySpawnAircraft(null,plan.Type,default(LiveryKey),load,stock,1f);
            if(!outcome.Allowed)return Reject(r,"Cargo aircraft unavailable");
            if(p.HQ.GetUnitSupply(plan.Type)==before-1)p.HQ.ModifyUnitSupply(plan.Type,1);
            var go=F.Get<GameObject>(bay,"spawnedObject");
            if(!go||go==old||!go.TryGetComponent<Aircraft>(out var a)||a.definition!=plan.Type||a.Player||
               !a.IsServer||a.disabled||a.NetworkHQ!=p.HQ)return Reject(r,"Dispatch failed. No charge.");
            var job=new SupplyFlight{Customer=p,Side=p.HQ,Team=s,Fit=plan,Point=plan.Point,Start=Time.time,ID=r.Id};
            supplyJobs.Add(a,job);
            p.AddAllocation(-cost);
            SendCargoState(a,job,"STARTING",false);
            return OK(r,plan.Type.unitName+" inbound  /  Cargo delivery");
        }
    }
}
