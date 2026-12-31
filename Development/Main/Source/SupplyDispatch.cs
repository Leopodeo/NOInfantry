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
        sealed class SupplyFit
        {
            internal AircraftDefinition Type;
            internal SavedAirbase Origin;
            internal WeaponMount Mount;
            internal VehicleDefinition Vehicle;
            internal int Slot;
            internal float Price;
            internal bool Glider=>SupplyGlideStore.IsStore(Mount.info);
            internal string Label=>Glider?"Grasshopper supplies":Vehicle?Vehicle.unitName:Mount.info.shortName;
        }
        sealed class SupplyOffer
        {
            internal Squad Team;
            internal uint Token,Id;
            internal float Expiry;
            internal bool Loads;
            internal readonly List<SupplyFit> Rows=new();
        }
        static readonly Dictionary<Player,SupplyOffer> supplyOffers=new();
        static bool SupplyType(Player p,AircraftDefinition def,out Aircraft a)
        {
            a=null;
            return def&&def.value>0&&def.unitPrefab&&def.IsAllowed(MissionManager.AllowEventContent)&&
                p.HQ.restrictedAircraft?.Contains(def.jsonKey)!=true&&def.aircraftParameters!=null&&
                def.unitPrefab.TryGetComponent(out a)&&a.definition&&a.weaponManager&&a.weaponManager.hardpointSets!=null;
        }
        static bool SupplyPayload(WeaponMount m)=>m&&m.info&&!m.info.nuclear&&!Catalog.InfantryMount(m)&&
            (SupplyGlideStore.IsStore(m.info)||m.Cargo||m.info.mountedUnit||m.info.rearmGround);
        static bool SupplyCheck(Player p,SupplyFit item,out Loadout load,out Dictionary<VehicleDefinition,FactionHQ.RuntimeSupply> stock,out float price)
        {
            stock=null;load=null;price=0;
            if(!SupplyType(p,item.Type,out var a)||!Airfield(item.Origin,p)||!SupplyPayload(item.Mount))return false;
            var sets=a.weaponManager.hardpointSets;
            if(item.Slot<0||item.Slot>=sets.Length)return false;
            var set=sets[item.Slot];
            var m=item.Mount;
            var baseUnit=item.Origin.Airbase;
            if(set==null||set.weaponOptions==null||!System.Linq.Enumerable.Contains(set.weaponOptions,m))return false;
            var slots=new List<Loadout.Mount>(sets.Length);
            for(int i=0;i<sets.Length;i++)slots.Add(Loadout.Mount.Empty);
            var vehicle=item.Vehicle;
            if(m.Cargo&&!item.Glider)
            {
                if(!vehicle||!vehicle.unitPrefab||!vehicle.IsAllowed(MissionManager.AllowEventContent)||Catalog.Is(vehicle))return false;
                slots[item.Slot]=new Loadout.Mount(m,new CargoLoad(new List<string>{vehicle.jsonKey}));
            }
            else slots[item.Slot]=new Loadout.Mount(m);
            load=new Loadout(slots);
            if(!load.AllowedByHQ(a.weaponManager,p.HQ))return false;
            var res=new WeaponChecker.LoadoutResources(1000f,0,new Dictionary<VehicleDefinition,FactionHQ.RuntimeSupply>());
            if(!WeaponChecker.VetWeapon(ref res,m,set,load,p,p.HQ,baseUnit,out _,out _))return false;
            if(vehicle)
            {
                var limits=new CargoLimits(set.dimensions,set.massLimit);
                float mass=0;
                if(!CargoManagerUI.AllowedAndFits(limits,0,vehicle)||
                   !WeaponChecker.VetCargo(limits,new RectPacker(set.dimensions.x,set.dimensions.z),ref mass,
                    m.info.costPerRound,vehicle.jsonKey,baseUnit.HasVehicleDepot(),baseUnit,ref res,out _,out _))return false;
            }
            stock=res.VehicleSupply;
            price=item.Type.value+(1000f-res.Budget);
            return price>0&&price<1e6f;
        }
        // Only enumerate the chosen aircraft's complete payload catalogue. Aircraft
        // selection needs just the first legal payload at an available base.
        static void SupplyChoices(Player p,Squad s,AircraftDefinition def,SupplyOffer offer)
        {
            if(!SupplyType(p,def,out var a))return;
            var sets=a.weaponManager.hardpointSets;
            var sites=new List<SavedAirbase>();
            foreach(var field in MissionManager.CurrentMission.airbases)
                if(Airfield(field,p)&&Bay(field.Airbase,def))sites.Add(field);
            if(sites.Count==0)return;
            var here=s.transform.position;
            sites.Sort((left,right)=>(left.Center.ToLocalPosition()-here).sqrMagnitude.CompareTo(
                (right.Center.ToLocalPosition()-here).sqrMagnitude));
            var seen=new HashSet<string>();
            for(int i=0;i<sets.Length;i++)
            {
                var set=sets[i];
                if(set?.weaponOptions==null)continue;
                foreach(var m in set.weaponOptions)
                {
                    if(!SupplyPayload(m))continue;
                    bool Offer(VehicleDefinition vehicle)
                    {
                        var entry=new SupplyFit{Type=def,Mount=m,Slot=i,Vehicle=vehicle};
                        string key=entry.Label;
                        if(string.IsNullOrEmpty(key)||seen.Contains(key))return false;
                        foreach(var site in sites)
                        {
                            entry.Origin=site;
                            if(!SupplyCheck(p,entry,out _,out _,out float price))continue;
                            entry.Price=price;seen.Add(key);offer.Rows.Add(entry);
                            return !offer.Loads||offer.Rows.Count>=250;
                        }
                        return false;
                    }
                    if(m.Cargo&&!SupplyGlideStore.IsStore(m.info))
                    {
                        foreach(var v in Encyclopedia.i.vehicles)if(v&&!Catalog.Is(v)&&Offer(v))return;
                    }
                    else if(Offer(null))return;
                }
            }
        }
        static string SupplyText(string value)=>string.IsNullOrWhiteSpace(value)?"Airbase":value.Length>32?value.Substring(0,32):value;
        static Result SupplyOrder(Player p,Squad s,byte[] b,Op op,Result r)
        {
            if(!Encyclopedia.i||Time.timeScale<=0)return Reject(r,"Air support unavailable");
            foreach(var flight in supplyJobs.Values)
                if(flight.Customer==p||flight.Team==s)return Reject(r,"Supplies already inbound");
            SupplyFit choice=null;
            if(op!=Op.SupplyList)
            {
                if(!supplyOffers.TryGetValue(p,out var prior)||prior.Team!=s||prior.Token!=Id(b,6)||
                   prior.Id!=Id(b,18)||prior.Loads!=(op==Op.SupplyBuy)||prior.Expiry<Time.unscaledTime||
                   b[22]>=prior.Rows.Count)return Reject(r,"Flight options expired. Refresh supplies.");
                choice=prior.Rows[b[22]];
                supplyOffers.Remove(p);
                if(op==Op.SupplyBuy)return DispatchSupply(p,s,choice,r);
            }
            var offer=new SupplyOffer{Team=s,Token=Id(b,6),Id=r.Id,Loads=choice!=null,Expiry=Time.unscaledTime+90};
            if(choice!=null)SupplyChoices(p,s,choice.Type,offer);
            else foreach(var def in Encyclopedia.i.aircraft)
            {
                if(offer.Rows.Count>=250)break;
                try{SupplyChoices(p,s,def,offer);}
                catch(Exception e){Plugin.Log.LogWarning("Skipping supply aircraft "+def?.unitName+" / "+e.Message);}
            }
            if(offer.Rows.Count==0)return Reject(r,"No cargo available from friendly airbases");
            offer.Rows.Sort((a,b)=>offer.Loads&&a.Glider!=b.Glider?a.Glider?-1:1:
                string.Compare(offer.Loads?a.Label:a.Type.unitName,offer.Loads?b.Label:b.Type.unitName,StringComparison.OrdinalIgnoreCase));
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Supplies);w.Write(r.Id);w.Write(p.Allocation);
            var countOffset=stream.Position;w.Write((byte)0);
            int sent=0;
            foreach(var entry in offer.Rows)
            {
                if(stream.Length>30500)break;
                w.Write(SupplyText(offer.Loads?entry.Label:entry.Type.unitName));
                w.Write(SupplyText(entry.Origin.DisplayName??entry.Origin.UniqueName));w.Write(entry.Price);
                sent++;
            }
            stream.Position=countOffset;w.Write((byte)sent);
            if(sent<offer.Rows.Count)offer.Rows.RemoveRange(sent,offer.Rows.Count-sent);
            supplyOffers[p]=offer;SendTo(p,stream.ToArray());
            return OK(r,"Flight options updated");
        }
        static Result DispatchSupply(Player p,Squad s,SupplyFit item,Result r)
        {
            if(!SupplyCheck(p,item,out var load,out var stock,out float cost)||Mathf.Abs(item.Price-cost)>.00001f)
                return Reject(r,"Cargo or cost changed. Refresh supplies.");
            if(!(p.Allocation>=cost))return Reject(r,"Insufficient personal funds");
            var bay=Bay(item.Origin.Airbase,item.Type);
            if(!bay)return Reject(r,"Hangar no longer available");
            if(!SquadCommandUI.TryMapGround(s.Vehicle.GlobalPosition(),out var target))return Reject(r,"No usable drop site");
            var old=F.Get<GameObject>(bay,"spawnedObject");
            var before=p.HQ.GetUnitSupply(item.Type);
            var outcome=bay.TrySpawnAircraft(null,item.Type,default(LiveryKey),load,stock,1f);
            if(!outcome.Allowed)return Reject(r,"Supply aircraft unavailable");
            if(p.HQ.GetUnitSupply(item.Type)==before-1)p.HQ.ModifyUnitSupply(item.Type,1);
            var go=F.Get<GameObject>(bay,"spawnedObject");
            if(!go||go==old||!go.TryGetComponent<Aircraft>(out var a)||a.definition!=item.Type||a.Player||
               !a.IsServer||a.disabled||a.NetworkHQ!=p.HQ)return Reject(r,"Dispatch failed. No charge.");
            bool hover=false;
            if(!item.Glider&&!AIAircraftPolicy.FixedWing(a))
            {
                if(AirPickupSite(a,s,out var pad))target=pad;
                else hover=true;
            }
            supplyJobs.Add(a,new SupplyFlight{Customer=p,Side=p.HQ,Team=s,Fit=item,Point=target,Hover=hover,Start=Time.time});
            p.AddAllocation(-cost);
            return OK(r,item.Type.unitName+" inbound  /  "+item.Label);
        }
    }
}
