using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        sealed class Purchase
        {
            internal UnitDefinition Definition;
            internal SavedAirbase Origin;
            internal string Package,BaseName;
            internal Loadout Fit;
            internal float Price,Fuel;
            internal bool Charged;
            internal int Seats;
        }
        static bool Airfield(SavedAirbase site,Player p)=>site!=null&&!site.Disabled&&site.Airbase&&
            !site.Airbase.disabled&&!site.Airbase.AttachedAirbase&&site.Airbase.CurrentHQ==p.HQ&&site.CaptureRange>=60f;

        // A paid vehicle comes from the same fleet as that faction's convoys
        // or logistics pool. Buying a vehicle doesn't withdraw the AI's cargo.
        static bool FleetVehicle(FactionHQ side,VehicleDefinition hull)
        {
            if(!side||!hull||!hull.unitPrefab||!hull.IsAllowed(MissionManager.AllowEventContent)||
               GroundTransport.Capacity(hull)<=0)return false;
            if(side.VehicleSupply.ContainsKey(hull))return true;
            var groups=side.faction?side.faction.GetConvoyGroups():null;
            if(groups!=null)foreach(var group in groups)
                if(group?.Constituents!=null)foreach(var member in group.Constituents)
                    if(member!=null&&member.Type==hull&&member.Count>0)return true;
            return false;
        }
        static bool FleetAircraft(FactionHQ side,AircraftDefinition type)
        {
            if(!side||!type||!type.unitPrefab||!type.IsAllowed(MissionManager.AllowEventContent)||
               !Plugin.AllowAIAircraftInfantry.Value||!Transport.Supported(type)||KarTransport.Is(type)||
               PrimroseCompatibility.Is(type)||side.restrictedAircraft?.Contains(type.jsonKey)==true||
               !type.unitPrefab.TryGetComponent<Aircraft>(out var prefab)||!prefab.definition||
               AIAircraftPolicy.FixedWing(prefab)||!prefab.weaponManager||
               prefab.weaponManager.hardpointSets==null||type.aircraftParameters==null)return false;
            return true;
        }

        // Standard land hangars spawn synchronously and debit an AI reserve.
        // Leave carrier elevators and their delayed queue to native operators.
        static Hangar Bay(Airbase b,AircraftDefinition type)
        {
            if(!b||b.disabled||b.AttachedAirbase||b.hangars==null)return null;
            foreach(var hangar in b.hangars)
                if(hangar&&!hangar.Disabled&&hangar.attachedUnit&&hangar.attachedUnit.NetworkHQ==b.CurrentHQ&&
                   hangar.CanSpawnAircraft(type)&&!F.Get<bool>(hangar,"waitForOpenBeforeSpawn"))return hangar;
            return null;
        }
        static bool NeedsDepot()
        {
            foreach(var field in MissionManager.CurrentMission.airbases)
                if(field!=null&&field.Airbase&&field.Airbase.depots?.Count>0)return true;
            return false;
        }
        static SavedAirbase Closest(Player p,Squad s,AircraftDefinition air,bool depot)
        {
            float best=float.PositiveInfinity;
            SavedAirbase result=null;
            foreach(var field in MissionManager.CurrentMission.airbases)
            {
                if(!Airfield(field,p))continue;
                float sq=(field.Center.ToLocalPosition()-s.transform.position).sqrMagnitude;
                if(sq>=best||(air?!Bay(field.Airbase,air):depot&&!field.Airbase.HasVehicleDepot()))continue;
                best=sq;result=field;
            }
            return result;
        }

        static bool Cost(Player p,Squad s,Purchase purchase,out int seats,out float price)
        {
            seats=0;price=0;
            var def=purchase.Definition;
            var site=purchase.Origin;
            if(!Airfield(site,p)||!def||!(def.value>0f&&def.value<1e6f))return false;
            price=def.value;
            if(def is VehicleDefinition hull)
            {
                seats=GroundTransport.Capacity(hull);
                return !Motorbikes.Is(s.Spec)&&seats>=s.AliveCount&&FleetVehicle(p.HQ,hull);
            }
            if(!(def is AircraftDefinition type)||!FleetAircraft(p.HQ,type)||purchase.Fit==null)return false;
            var a=type.unitPrefab.GetComponent<Aircraft>();
            if(!CompactAirTransport.Usable(a,s.Spec))return false;
            var layout=purchase.Fit;
            var sets=a.weaponManager.hardpointSets;
            if(sets.Length!=layout.mounts.Count||!layout.AllowedByHQ(a.weaponManager,p.HQ))return false;
            for(int i=0;i<sets.Length;i++)
            {
                var mount=layout.mounts[i].WeaponMount;
                if(!mount)continue;
                var set=sets[i];
                if(mount.Cargo||mount.Troops||mount.info&&mount.info.nuclear||set==null||
                   !WeaponChecker.MountAllowedHardpoint(mount,set)||
                   !WeaponChecker.MountAllowedHQ(mount,p.HQ)||
                   !WeaponChecker.MountAllowedAirbase(mount,site.Airbase)||
                   !WeaponChecker.MountAllowedConflict(set,layout))return false;
                var cost=WeaponChecker.GetMountCost(mount,set);
                if(!(cost>=0f&&cost<1e6f))return false;
                price+=cost;
            }
            seats=CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.NativeLoadout(a,layout))/
                Mathf.Max(1,Motorbikes.Stride(s.Spec));
            return seats>=s.AliveCount&&price<1e6f;
        }

        static void OfferPurchase(Quote q,Player p,Squad s,Purchase item)
        {
            if(q.Options.Count>=96||!Cost(p,s,item,out var seats,out var price))return;
            foreach(var other in q.Options)
            {
                if(!other.New||other.Sale.Definition!=item.Definition)continue;
                if(item.Fit==null)return;
                bool same=Mathf.Abs(item.Fuel-other.Sale.Fuel)<.01f;
                for(int i=0;same&&i<item.Fit.mounts.Count;i++)
                    same=item.Fit.mounts[i].WeaponMount==other.Sale.Fit.mounts[i].WeaponMount;
                if(same)return;
            }
            item.Price=price;
            item.BaseName=string.IsNullOrWhiteSpace(item.Origin.DisplayName)?item.Origin.UniqueName:item.Origin.DisplayName;
            if(string.IsNullOrWhiteSpace(item.BaseName))item.BaseName="Friendly airbase";
            q.Options.Add(new Option{Sale=item,Air=item.Definition is AircraftDefinition,Seats=seats,
                Distance=(item.Origin.Center.ToLocalPosition()-s.transform.position).magnitude});
        }

        static void SaleOptions(Quote q,Player p,Squad s)
        {
            if(!Encyclopedia.i||!Spawner.i||!LevelInfo.i||MissionManager.CurrentMission?.airbases==null)return;
            var baseSite=Closest(p,s,null,NeedsDepot());
            if(baseSite!=null&&!Motorbikes.Is(s.Spec))
                foreach(var hull in Encyclopedia.i.vehicles)
                {
                    if(!hull||GroundTransport.Capacity(hull)<s.AliveCount)continue;
                    string option=hull.jsonKey.EndsWith("_IFV",StringComparison.Ordinal)?"IFV   /   Factory armament":
                        hull.jsonKey.EndsWith("_APC",StringComparison.Ordinal)?"APC   /   Factory armament":"MRAP   /   Factory armament";
                    OfferPurchase(q,p,s,new Purchase{Origin=baseSite,Definition=hull,Package=option});
                }
            foreach(var type in Encyclopedia.i.aircraft)
            {
                if(!FleetAircraft(p.HQ,type))continue;
                var origin=Closest(p,s,type,false);
                if(origin==null)continue;
                var a=type.unitPrefab.GetComponent<Aircraft>();
                var parameters=type.aircraftParameters;
                void AddPackage(Loadout source,string name,float fuel)
                {
                    // Build a fresh loadout with empty troop stations. Buying a
                    // transport cannot spawn recon kits, supply crates or squads.
                    var list=new List<Loadout.Mount>(a.weaponManager.hardpointSets.Length);
                    for(int i=0;i<a.weaponManager.hardpointSets.Length;i++)
                    {
                        var mount=source?.mounts!=null&&i<source.mounts.Count?source.mounts[i].WeaponMount:null;
                        if(mount&&(mount.Cargo||mount.Troops||mount.info&&mount.info.nuclear||
                            Catalog.InfantryMount(mount)))mount=null;
                        list.Add(mount?new Loadout.Mount(mount):Loadout.Mount.Empty);
                    }
                    float ratio=Mathf.Clamp(fuel>.1f?fuel:1f,.5f,1f);
                    OfferPurchase(q,p,s,new Purchase{Definition=type,Origin=origin,Fit=new Loadout(list),
                        Package=(string.IsNullOrWhiteSpace(name)?"Transport":name)+"   /   "+Mathf.RoundToInt(ratio*100f)+"% fuel",Fuel=ratio});
                }
                AddPackage(null,"Clean lift",1f);
                AddPackage(parameters.DefaultPlayerLoadout,"Standard",parameters.DefaultFuelLevel);
                if(parameters.StandardLoadouts!=null)foreach(var standard in parameters.StandardLoadouts)
                    if(standard!=null&&!standard.disabled&&standard.loadout!=null)
                        AddPackage(standard.loadout,standard.Name,standard.FuelRatio);
            }
        }

        const float UndoSeconds=4f;

        // A quote is consumed before entering this method. The authoritative
        // debit and the cancellation window therefore have a single owner.
        static Result Buy(Player p,Squad s,Option option,Result r)
        {
            var sale=option.Sale;
            if(!Spawner.i||!LevelInfo.i||!Cost(p,s,sale,out int seats,out float price)||
               Mathf.Abs(price-sale.Price)>.000001f||seats!=option.Seats)
                return Reject(r,"Base, loadout or price changed   /   Refresh the list");
            if(!(p.Allocation>=price))return Reject(r,"Insufficient personal funds");
            if(sale.Definition is AircraftDefinition type&&!Bay(sale.Origin.Airbase,type))
                return Reject(r,"No hangar available at this base");
            if(sale.Definition is VehicleDefinition&&NeedsDepot()&&!sale.Origin.Airbase.HasVehicleDepot())
                return Reject(r,"Vehicle depot unavailable");
            sale.Seats=seats;
            var j=new Job{Original=r.Id,Side=p.HQ,Team=s,Customer=p,Kind=Task.Pickup,Count=s.AliveCount,Sale=sale,
                Name=sale.Definition.unitName,Captain=sale.BaseName,Point=sale.Origin.Center,
                State=Phase.Reserved,Status="PURCHASE RESERVED",Deadline=Time.unscaledTime+UndoSeconds};
            try
            {
                p.AddAllocation(-price);sale.Charged=true;
                Register(j);
                return OK(r,"Purchase reserved   /   U to cancel for a refund");
            }
            catch(Exception e)
            {
                Plugin.Log.LogWarning("Transport reservation failed: "+e);
                if(j.Running)End(j,"Unable to reserve transport");else Rollback(j);
                return Reject(r,"Could not reserve transport   /   Refresh the list");
            }
        }

        static void PreparePurchase(Job j)
        {
            var p=j.Customer;var s=j.Team;var sale=j.Sale;
            if(!Reachable(p)||p.HQ!=j.Side||!s||!s.Vehicle||s.Vehicle.disabled||
               s.Vehicle.NetId!=j.TeamNet||s.Vehicle.NetworkHQ!=j.Side||!VcsLink.Controls(p,s)||
               s.Mode!=SquadMode.Ground||s.AliveCount<1||s.F7PickupAircraft||s.GroundPickupCarrier)
            {End(j,"Squad no longer available");return;}
            if(Time.unscaledTime<j.Deadline||Time.timeScale<=0f){Publish(j);return;}

            // Revalidate the actual base, loadout, price and squad after the
            // hold. Failed checks refund the debit without spawning anything.
            if(!Spawner.i||!LevelInfo.i||!VcsFollow.TaskAvailable(s)||s.AfterShelterPickup||
               s.ChargeOrder!=null||FieldOperators.Count(s)>0||VcsMedicalEvac.Assigned(s)||
               !Cost(p,s,sale,out int seats,out float price)||Mathf.Abs(price-sale.Price)>.000001f||seats!=sale.Seats)
            {End(j,"Squad, base or loadout changed");return;}
            var site=sale.Origin;
            var type=sale.Definition as AircraftDefinition;
            if(type)
            {
                var hangar=Bay(site.Airbase,type);
                if(!hangar){End(j,"Hangar no longer available");return;}
                // Use the native AI hangar and spawn callbacks. Replace the
                // reserve it consumes with the customer's purchase, without
                // claiming the player's aircraft or their network authority.
                var previous=F.Get<GameObject>(hangar,"spawnedObject");
                int before=p.HQ.GetUnitSupply(type);
                var outcome=hangar.TrySpawnAircraft(null,type,default(LiveryKey),sale.Fit,null,sale.Fuel);
                if(!outcome.Allowed){End(j,"Hangar unavailable");return;}
                if(p.HQ.GetUnitSupply(type)==before-1)p.HQ.ModifyUnitSupply(type,1);
                var go=F.Get<GameObject>(hangar,"spawnedObject");
                if(!go||go==previous||!go.TryGetComponent<Aircraft>(out var aircraft)||aircraft.definition!=type)
                    throw new InvalidOperationException("The selected hangar did not create a new airframe");
                j.Vehicle=aircraft;
            }
            else
            {
                var hull=(VehicleDefinition)sale.Definition;
                if(NeedsDepot()&&!site.Airbase.HasVehicleDepot())
                {End(j,"Vehicle depot unavailable");return;}
                if(!VcsDeployment.StageTransport(site,hull,out var point,out var heading))
                {End(j,"No clear staging area");return;}
                var vehicle=Spawner.i.SpawnVehicle(hull.unitPrefab,point,heading,Vector3.zero,p.HQ,
                    "BattleSpace pickup "+j.Original,1f,false,null);
                j.Vehicle=vehicle;
                // Keep the new carrier empty for the player's actual squad.
                if(vehicle&&GroundTransportEditor.spawnTypes.ContainsKey(vehicle))
                    GroundTransportEditor.spawnTypes[vehicle]=GroundTransportEditor.Empty;
            }
            if(!j.Vehicle||!j.Vehicle.IsServer||j.Vehicle.disabled||j.Vehicle.NetId==0||
               j.Vehicle.definition!=sale.Definition||j.Vehicle.HQ.Value!=p.HQ||Operator(j.Vehicle))
                throw new InvalidOperationException("Native spawn did not produce an available carrier");
            if(!PickupSite(j.Vehicle,s,out j.Point)){End(j,"No accessible pickup site");return;}
            if(j.Vehicle is GroundVehicle v)VcsVehicle.AssignOwner(v,p);
            j.Net=j.Vehicle.NetId;
            j.Count=s.AliveCount;
            j.CheckAt=Time.time+.45f;
            j.Deadline=Time.time+(type?52f:15f);
            j.Status=type?"STARTING ENGINES":"PREPARING VEHICLE";
            j.Captain=null;
            // Keep the original customer, ticket and squad booking. Crew
            // authority and role changes now follow the normal live job.
            jobs.Add(j.Vehicle,j);
            preparing.Remove(p);
            j.State=Phase.Starting;
            Publish(j,true);
        }

        // This rolls back the pre-dispatch reservation only. Once the AI
        // accepts a route, the registered hull must return to a friendly base.
        static string Rollback(Job j)
        {
            var sale=j.Sale;j.Sale=null;
            if(sale==null)return "";
            if(!ReferenceEquals(j.Vehicle,null))
            {
                if(!j.Vehicle||j.Vehicle.disabled||j.Vehicle.HQ.Value!=j.Side||!j.Vehicle.IsServer||
                   j.Net!=0&&j.Vehicle.NetId!=j.Net||j.Vehicle.definition!=sale.Definition)
                    return "   /   Vehicle lost, no refund";
                if(Operator(j.Vehicle)||j.Vehicle is GroundVehicle v&&(VcsVehicle.HasCrew(v)||
                   GroundTransport.Passenger(v)||GroundTransport.active.ContainsKey(v.persistentID.Id))||
                   j.Vehicle is Aircraft a&&(a.Player||Transport.SeatsUsed(a)>0))
                    return "   /   Carrier in use, purchase retained";
                if(!Spawner.i)return "   /   Carrier retained";
                if(j.Vehicle is GroundVehicle ground)VcsVehicle.ForgetTransport(ground,j.Customer);
                Spawner.i.ServerObjectManager.Destroy(j.Vehicle.gameObject);
            }
            if(!sale.Charged||!j.Customer||j.Customer.HQ!=j.Side)return "";
            sale.Charged=false;
            j.Customer.AddAllocation(sale.Price);
            return "   /   Refunded";
        }

        static void Launch(Job j)
        {
            if(Time.time>=j.Deadline){End(j,"Crew unable to depart");return;}
            if(Time.time<j.CheckAt)return;
            j.CheckAt=Time.time+.55f;
            if(!Airfield(j.Sale.Origin,j.Customer)||j.Team.Mode!=SquadMode.Ground||
               j.Team.F7PickupAircraft||j.Team.GroundPickupCarrier)
            {End(j,"Base or squad unavailable");return;}
            if(j.Vehicle is Aircraft a)
            {
                if(!AirAvailable(a,j.Team,null,out _))return;
            }
            else if(!(j.Vehicle is GroundVehicle v)||!v.UnitCommand||!v.rb||!v.UnitCommand.IsServer)return;
            string issue=Dispatch(j);
            if(issue!=null){End(j,issue,true);return;}
            KeepPurchase(j);
            Publish(j,true);
            Message(j.Customer,WalkNotice(j));
        }
    }

    internal static partial class VcsVehicle
    {
        internal static void ForgetTransport(GroundVehicle v,Player owner)
        {
            if(owners.TryGetValue(v,out var assigned)&&assigned==owner)owners.Remove(v);
        }
    }

    internal static partial class VcsDeployment
    {
        // Use the normal formation footprint exclusions and the per-track
        // validation, including the native pivot offset on sloping terrain.
        internal static bool StageTransport(SavedAirbase site,VehicleDefinition hull,out GlobalPosition point,out Quaternion heading)
        {
            point=default;heading=default;
            var footprint=new AirfieldFootprint(MissionManager.CurrentMission,LevelInfo.i.roadNetwork);
            float radius=Mathf.Min(440f,site.CaptureRange*.92f);
            float clearance=Mathf.Max(8f,.5f*new Vector2(hull.width,hull.length).magnitude+1f);
            for(int k=0;k<110;k++)
            {
                float angle=k*137.508f*Mathf.Deg2Rad;
                var forward=new Vector3(Mathf.Sin(angle),0f,Mathf.Cos(angle));
                float offset=radius*(.29f+.68f*((k*19)%53)/52f);
                var pos=site.Center+forward*offset;
                var axis=Quaternion.LookRotation(forward);
                if(!footprint.Fit(pos,axis,1,clearance,out var ground)||!TryStageHull(hull,ground,axis,out var result))continue;
                point=result.Position;heading=result.Rotation;return true;
            }
            return false;
        }
    }
}
