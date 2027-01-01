using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using Mirage;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        internal static Hangar ReinforcementBay(Airbase b,AircraftDefinition def)=>Bay(b,def);
    }
    internal static partial class VcsDeployment
    {
        sealed class SupportSortie
        {
            internal Aircraft Aircraft;
            internal Player Customer;
            internal INetworkPlayer Peer;
            internal uint Net,Id;
            internal float Spawned,Next;
            internal bool Airborne,Departed;
            internal string LastState;
            internal bool Valid=>Aircraft&&Aircraft.NetId==Net&&!Aircraft.disabled&&!Aircraft.Player&&!Aircraft.HasEjected()&&
                Customer&&Customer.HQ&&Customer.HQ==Aircraft.NetworkHQ&&
                (Peer==null||SquadNet.peers.Contains(Peer)&&SquadNet.ResolvePlayer(Peer)==Customer);
        }
        static readonly List<SupportSortie> supportFlights=new();
        internal static bool SupportPriority(Squad customer,Aircraft aircraft)
        {
            if(!customer||!aircraft)return false;
            foreach(var mission in supportFlights)
                if(mission.Aircraft==aircraft&&mission.Valid&&VcsLink.Controls(mission.Customer,customer))return true;
            return false;
        }
        static float nextSupport;
        static void SupportTicket(SupportSortie job,string state,bool done)
        {
            if(!job.Customer||job.Peer!=null&&(!SquadNet.peers.Contains(job.Peer)||SquadNet.ResolvePlayer(job.Peer)!=job.Customer))return;
            if(!done&&job.LastState==state&&job.Next>Time.time)return;
            job.Next=Time.time+3;job.LastState=state;
            var a=job.Aircraft;
            using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
            w.Write(job.Id);w.Write((byte)1);w.Write((byte)0);w.Write(done);w.Write(false);
            w.Write(state);
            string caption=done||!a?"Air support":a.unitName+"   "+Mathf.RoundToInt(a.speed*3.6f)+" km/h   "+
                Mathf.Max(0,Mathf.RoundToInt(a.radarAlt))+" m AGL";
            w.Write(caption.Length>76?caption.Substring(0,76):caption);
            w.Write(job.Customer.NetId);
            new Directive{Site=done||!a?default:a.GlobalPosition()}.Write(w);
            if(job.Peer==null)MissionUpdate(stream.ToArray());else SquadNet.SendAuthenticated(job.Peer,Report,stream.ToArray());
        }
        static void SupportTick()
        {
            if(supportFlights.Count==0||Time.time<nextSupport)return;
            nextSupport=Time.time+1;
            for(int i=supportFlights.Count-1;i>=0;i--)
            {
                var job=supportFlights[i];var a=job.Aircraft;
                if(!job.Valid)
                {
                    SupportTicket(job,a&&a.Player?"Pilot has control":"Support flight ended",true);
                    supportFlights.RemoveAt(i);continue;
                }
                var pilot=a.pilots?.FirstOrDefault(candidate=>candidate&&candidate.aircraft==a);
                var state=pilot?.currentState;
                // Hand off to the existing AI once. Never restart a parked
                // aircraft which has already returned from its sortie.
                if(!job.Departed&&state!=null)
                {
                    if(state is PilotParkedState&&Time.time-job.Spawned<80)
                    {
                        PilotBaseState launch=AIAircraftPolicy.FixedWing(a)?(PilotBaseState)F.Get<AIPilotTaxiState>(pilot,"AITaxiState"):
                            F.Get<AIHeloTakeoffState>(pilot,"AIHeloTakeoffState");
                        if(launch!=null){a.NetworkIgnition=true;pilot.SwitchState(launch);state=pilot.currentState;}
                    }
                    if(!(state is PilotParkedState))job.Departed=true;
                }
                if(!a.IsLanded()&&a.radarAlt>8)job.Airborne=true;
                if(job.Airborne&&a.IsLanded()&&state is PilotParkedState)
                {
                    SupportTicket(job,"Returned to base",true);supportFlights.RemoveAt(i);continue;
                }
                string label=state is AIPilotLandingState||state is AIHeloLandingState?"Returning":
                    state is AIPilotTaxiState?"Taxiing":state is AIPilotTakeoffState||state is AIHeloTakeoffState?"Taking off":
                    job.Airborne?"On station":a.NetworkIgnition?"Starting":"Parked";
                SupportTicket(job,label,false);
            }
        }
        static bool SupportAircraft(Player p,SavedAirbase where,AircraftDefinition def)
        {
            if(!Available(where,p)||!def||!def.unitPrefab||!def.aircraftParameters||!(def.value>0&&def.value<1e6f)||
               string.IsNullOrEmpty(def.jsonKey)||Encoding.UTF8.GetByteCount(def.jsonKey)>120||
               !def.IsAllowed(MissionManager.AllowEventContent)||p.HQ.restrictedAircraft?.Contains(def.jsonKey)==true||
               !def.unitPrefab.TryGetComponent<Aircraft>(out var prefab)||!prefab.weaponManager||
               prefab.weaponManager.hardpointSets==null||prefab.weaponManager.hardpointSets.Length>128||
               ReconDroneAirframe.Is(prefab))return false;
            return VcsTransport.ReinforcementBay(where.Airbase,def);
        }
        static bool CanMount(WeaponMount m,HardpointSet set,Player p,SavedAirbase where)=>
            m&&m.info&&!m.Cargo&&!m.Troops&&!Catalog.InfantryMount(m)&&!m.info.nuclear&&!VcsTransport.DeliveryStore(m)&&
            WeaponChecker.MountAllowedHardpoint(m,set)&&WeaponChecker.MountAllowedHQ(m,p.HQ)&&
            WeaponChecker.MountAllowedAirbase(m,where.Airbase);
        static bool AirQuote(Player p,SavedAirbase where,AircraftDefinition def,ushort[] indexes,out Loadout load,
            out Dictionary<VehicleDefinition,FactionHQ.RuntimeSupply> stock,out float price)
        {
            load=null;stock=null;price=0;
            if(!SupportAircraft(p,where,def))return false;
            var manager=def.unitPrefab.GetComponent<Aircraft>().weaponManager;
            var sets=manager.hardpointSets;
            if(indexes==null||sets.Length!=indexes.Length)return false;
            var list=new List<Loadout.Mount>(sets.Length);
            for(int i=0;i<sets.Length;i++)
            {
                if(indexes[i]==0){list.Add(Loadout.Mount.Empty);continue;}
                var set=sets[i];var n=indexes[i]-1;
                if(set?.weaponOptions==null||n>=set.weaponOptions.Count())return false;
                var m=set.weaponOptions[n];
                if(!CanMount(m,set,p,where))return false;
                list.Add(new Loadout.Mount(m));
            }
            load=new Loadout(list);
            if(!load.AllowedByHQ(manager,p.HQ))return false;
            var resources=new WeaponChecker.LoadoutResources(1e6f,0,new Dictionary<VehicleDefinition,FactionHQ.RuntimeSupply>());
            double stores=0;
            for(int i=0;i<sets.Length;i++)
            {
                var m=list[i].WeaponMount;
                if(m&&(!WeaponChecker.MountAllowedConflict(sets[i],load)||
                    !WeaponChecker.VetWeapon(ref resources,m,sets[i],load,p,p.HQ,where.Airbase,out _,out _)))return false;
                if(!m)continue;
                float stationPrice=WeaponChecker.GetMountCost(m,sets[i]);
                if(!(stationPrice>=0f&&stationPrice<1e6f))return false;
                stores+=stationPrice;
            }
            stock=resources.VehicleSupply;price=def.value+(float)stores;
            return price>=def.value&&price<1e6f;
        }
        // The catalogue can differ between machines. Never replace a requested
        // munition with another client's equal-price store at the same index.
        static uint FitKey(Loadout load)
        {
            uint tag=2166136261;
            foreach(var row in load.mounts)
            {
                var m=row.WeaponMount;
                foreach(char ch in m?m.jsonKey+"|"+m.info.shortName:"-")tag=unchecked((tag^ch)*16777619);
                tag=unchecked(tag*16777619);
            }
            return tag;
        }
        static Result BuySupport(Player p,INetworkPlayer peer,SavedAirbase where,byte[] b,Account wallet,Result r)
        {
            r.Text="Aircraft or loadout unavailable";
            int length=b[8];
            if(length<1||length>120||b.Length<18+length||b.Length!=18+length+2*b[9+length]||!Encyclopedia.i)return r;
            var key=Encoding.UTF8.GetString(b,9,length);
            var def=Encyclopedia.i.aircraft.FirstOrDefault(x=>x&&x.jsonKey==key);
            var indexes=new ushort[b[9+length]];
            for(int i=0;i<indexes.Length;i++)indexes[i]=BitConverter.ToUInt16(b,10+length+2*i);
            if(!AirQuote(p,where,def,indexes,out var load,out var stock,out float cost))return r;
            if(BitConverter.ToUInt32(b,b.Length-4)!=FitKey(load)||!(Mathf.Abs(BitConverter.ToSingle(b,b.Length-8)-cost)<=.0001f))
            {r.Text="Aircraft stores or cost changed. Select the loadout again";return r;}
            if(!(p.Allocation>=cost)){r.Text="Insufficient personal funds";return r;}
            var bay=VcsTransport.ReinforcementBay(where.Airbase,def);
            if(!bay){r.Text="Hangar no longer available";return r;}
            var previous=F.Get<GameObject>(bay,"spawnedObject");
            var count=p.HQ.GetUnitSupply(def);
            var purchase=bay.TrySpawnAircraft(null,def,default(LiveryKey),load,stock,1f);
            if(!purchase.Allowed)return r;
            if(p.HQ.GetUnitSupply(def)==count-1)p.HQ.ModifyUnitSupply(def,1);
            var go=F.Get<GameObject>(bay,"spawnedObject");
            if(!go||go==previous||!go.TryGetComponent<Aircraft>(out var a)||!a.IsServer||a.Player||
               a.disabled||a.NetworkHQ!=p.HQ||a.definition!=def)return r;
            supportFlights.Add(new SupportSortie{Aircraft=a,Customer=p,Peer=peer,Net=a.NetId,Spawned=Time.time,Id=r.Id});
            p.AddAllocation(-cost);wallet.Next=Time.time+12;
            r.Requested=r.Accepted=1;r.Text=def.unitName+" assigned  /  N with binoculars for priority support";return r;
        }

        static readonly List<AircraftDefinition> aircraftList=new();
        static readonly List<int> stations=new();
        static int planeRow,storeRow,package;
        static ushort[] arms;
        static string fitName;
        static float estimate;
        static uint fingerprint;
        static bool acceptable;
        static AircraftDefinition PilotChoice=>aircraftList.Count>0?aircraftList[planeRow]:null;
        enum FlightFilter { All, Fixed, Rotary }
        static FlightFilter filter;
        static readonly Dictionary<AircraftDefinition,SavedAirbase> departures=new();
        static SavedAirbase OriginFor(AircraftDefinition def)=>def&&departures.TryGetValue(def,out var origin)?origin:site;
        static SavedAirbase LaunchField=>OriginFor(PilotChoice);
        static bool Plane(AircraftDefinition def)=>def&&def.unitPrefab&&def.unitPrefab.TryGetComponent<Aircraft>(out var prefab)&&
            (AIAircraftPolicy.FixedWing(prefab)||!prefab.autopilot&&prefab.GetComponentInChildren<AutopilotPlane>(true));
        static void ListFlights(Player p)
        {
            planeRow=storeRow=package=0;aircraftList.Clear();departures.Clear();arms=null;acceptable=false;
            ResetBays();status=null;
            if(!Encyclopedia.i||site==null)return;
            // Keep the formation's departure base independent. A nearby FARP can
            // stage helicopters while a runway farther away supplies the jets.
            var fields=MissionManager.CurrentMission.airbases.Where(b=>Available(b,p))
                .OrderBy(b=>b==site?-1:(b.Center-site.Center).sqrMagnitude).ToArray();
            foreach(var def in Encyclopedia.i.aircraft)
            {
                if(!def||filter!=FlightFilter.All&&Plane(def)!=(filter==FlightFilter.Fixed))continue;
                foreach(var field in fields)
                {
                    if(!SupportAircraft(p,field,def))continue;
                    aircraftList.Add(def);departures[def]=field;break;
                }
            }
            aircraftList.Sort((a,b)=>string.Compare(a.unitName,b.unitName,StringComparison.OrdinalIgnoreCase));
            SetLoad(p,0);
        }
        static void SetLoad(Player p,int delta)
        {
            var def=PilotChoice;
            if(!def)return;
            InspectBays();
            var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            stations.Clear();
            for(int j=0;j<sets.Length;j++)
            {
                var set=sets[j];
                if(set?.weaponOptions==null)continue;
                foreach(var option in set.weaponOptions)
                    if(CanMount(option,set,p,LaunchField)){stations.Add(j);break;}
            }
            storeRow=Mathf.Clamp(storeRow,0,Math.Max(0,stations.Count-VisibleStores));
            var choices=def.aircraftParameters.StandardLoadouts;
            int n=2+(choices?.Count()??0);
            for(int i=0;i<n;i++)
            {
                package=(package+delta+n)%n;
                var preset=package>1?choices.ElementAt(package-2):null;
                if(package>1&&(preset==null||preset.disabled||preset.loadout==null)){delta=delta<0?-1:1;continue;}
                var fit=package==0?def.aircraftParameters.DefaultPlayerLoadout:preset?.loadout;
                fitName=package==0?"Standard":package==1?"Clean":preset.Name;
                arms=new ushort[sets.Length];
                for(int j=0;j<sets.Length;j++)
                {
                    var m=fit?.mounts!=null&&j<fit.mounts.Count?fit.mounts[j].WeaponMount:null;
                    var set=sets[j];
                    if(!m||set?.weaponOptions==null||!CanMount(m,set,p,LaunchField))continue;
                    int at=0;
                    foreach(var weapon in set.weaponOptions){at++;if(weapon==m){arms[j]=(ushort)at;break;}}
                }
                Quote(p);return;
            }
        }
        static void Quote(Player p)
        {
            acceptable=AirQuote(p,LaunchField,PilotChoice,arms,out var load,out _,out estimate);
            fingerprint=acceptable?FitKey(load):0;status=null;
        }
        static void ChangePlane(Player p,int delta)
        {
            if(aircraftList.Count==0)return;
            ResetBays();
            planeRow=(planeRow+delta+aircraftList.Count)%aircraftList.Count;
            package=storeRow=0;SetLoad(p,0);
        }
        static void ChangeStore(Player p,int line,int delta)
        {
            var set=PilotChoice.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets[line];
            int total=(set?.weaponOptions?.Count()??0)+1;
            int at=arms[line];
            for(int i=0;i<total;i++)
            {
                at=(at+total+delta)%total;
                if(at!=0&&!CanMount(set.weaponOptions[at-1],set,p,LaunchField))continue;
                arms[line]=(ushort)at;fitName="Custom";Quote(p);return;
            }
        }
        static void PurchaseFlight(Player p)
        {
            if(bayTab!=BayTab.Stores||!PilotChoice||!acceptable||p.Allocation<estimate||pending!=0)return;
            using var stream=new MemoryStream();using var w=new BinaryWriter(stream);
            var key=Encoding.UTF8.GetBytes(PilotChoice.jsonKey);
            pending=MapOrderReceipt.NextId();
            w.Write(pending);w.Write(Action);w.Write((ushort)SiteIndex(LaunchField));w.Write((byte)3);w.Write((byte)key.Length);w.Write(key);
            w.Write((byte)arms.Length);foreach(var slot in arms)w.Write(slot);
            w.Write(estimate);w.Write(fingerprint);UtilitySend(stream.ToArray());
        }
    }
}
