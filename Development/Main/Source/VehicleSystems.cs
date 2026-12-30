using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static bool systemsPage;
        static CabSystems systems;

        // Sample actual fittings on the selected vehicle. Faction, class, crew
        // access and the unit's turret list can all change independently.
        sealed partial class CabSystems
        {
            internal readonly CabSeries Series;
            internal readonly string[] Pages;
            internal readonly string Role,Name;
            internal readonly int Seats;
            internal readonly Rearmer Magazine;
            internal readonly Refueler Fuel;
            internal readonly Repairer Repairs;
            internal readonly Radar Array;
            internal readonly FireControl Director;
            internal readonly bool Strategic;
            internal Squad Section;
            internal int Riders;
            internal float Ramp;
            internal bool Interlock;
            internal string Service,Store;
            internal string Route;
            internal Radar Sensor;
            internal bool Scanning;
            internal float Next;
            internal CabSystems(Station l)
            {
                var v=l.Ground;
                var d=(VehicleDefinition)v.definition;
                Series=VcsVehicle.Series(d);
                string key=d.jsonKey??"";
                Seats=GroundTransport.Capacity(d);
                Magazine=v.GetComponentInChildren<Rearmer>(true);
                Fuel=v.GetComponentInChildren<Refueler>(true);
                Repairs=v.GetComponentInChildren<Repairer>(true);
                Array=v.GetComponentInChildren<Radar>(true);
                Director=v.GetComponentInChildren<FireControl>(true);
                Strategic=key.EndsWith("-TBM",StringComparison.Ordinal)||key.EndsWith("-TBM-N",StringComparison.Ordinal);
                Role=RoleLabel(d,key);
                Name=key=="AFV8_SAM"?"AFV8 SAM":Fit((d.unitName??key).ToUpperInvariant(),22);
                Sample(l);
                var pages=new System.Collections.Generic.List<string>(5);
                if(Seats>0)pages.Add("MANIFEST");
                if(l.Mounts.Length!=0)pages.Add("STORES");
                if(Sensor||Director||Role=="RADAR"||l.Desk==OperatorDesk.Air)pages.Add("TRACKS");
                if(Service!=null)pages.Add("SERVICE");
                if(Seats>0)pages.Add("PICKUP");
                pages.Add("PLATOON");
                pages.Add("CONDITION");
                Pages=pages.ToArray();
            }
            static string RoleLabel(VehicleDefinition d,string key)
            {
                if(key.EndsWith("_APC"))return "APC";
                if(key.EndsWith("_IFV"))return "IFV";
                if(key.EndsWith("_AT"))return "ANTI-TANK";
                if(key.EndsWith("_SAM"))return "SAM";
                if(key.EndsWith("_AA"))return "AIR DEFENCE";
                return key switch
                {
                    "Truck2-MRAP"=>"MRAP","UGVDozer1" or "HLT-E"=>"ENGINEER",
                    "LCV45"=>"RECON","UGV1_grenade"=>"GMG","Truck2-MLRS"=>"MLRS","HLT-MART"=>"ARTILLERY",
                    "Truck2-M" or "HLT-M"=>"MUNITIONS","Truck2-FT" or "HLT-FT"=>"TANKER",
                    "Truck2-FC" or "HLT-FC"=>"FIRE CONTROL","Truck2-R" or "HLT-R"=>"RADAR",
                    "Truck2-L" or "HLT-L"=>"FLATBED","Truck2-T" or "HLT-T"=>"TRACTOR",
                    "Truck2-CRAM"=>"C-RAM","Truck2-LADS"=>"LASER","Truck2-RSAM"=>"R-SAM",
                    "Truck2-TBM" or "HLT-TBM"=>"TBM","Truck2-TBM-N" or "HLT-TBM-N"=>"TBM-N",
                    _=>d.vehicleType switch
                    {
                        VehicleType.MBT=>"MBT",VehicleType.AAA=>"SPAAG",VehicleType.IR_SAM=>"IR-SAM",
                        VehicleType.R_SAM=>"R-SAM",VehicleType.RDR=>"RADAR",VehicleType.ART=>"ARTILLERY",
                        _=>d.vehicleType.ToString()
                    }
                };
            }

            internal void Sample(Station l)
            {
                if(Time.unscaledTime<Next)return;
                Next=Time.unscaledTime+(systemsPage?.085f:.20f);
                var v=l.Ground;
                Interlock=Handling(v);
                if(Seats>0)
                {
                    Section=GroundTransport.Passenger(v);
                    Riders=Section?Section.AliveCount:0;
                    if(Section&&Section.Members!=null)
                    {
                        if(Section.Mode==SquadMode.Deploying&&Section.Deployment?.Ready==true&&
                            Section.Deployment.ReleaseTimes?.Length==Section.Members.Length)
                            Riders=Section.Deployment.Inside(Section);
                        else if(Section.Mode==SquadMode.Boarding&&Section.Boarding?.Phases?.Length==Section.Members.Length)
                            Riders=Section.Boarding.InsideCount(Section);
                    }
                    Ramp=v.TryGetComponent<GroundTransportHatch>(out var hatch)?hatch.Fraction:0;
                }
                var weapon=FeedSeat(l).Selected;
                Sensor=l.Desk==OperatorDesk.Air?LinkedRadar(l,weapon):Array;
                if(!Sensor&&Director&&Director.TryGetRadar(out var linked))Sensor=linked;
                Scanning=LiveRadar(Sensor);
                Service=Store=null;
                if(Magazine&&Magazine.GetMaxCapacity()>0)
                {
                    Service="SUPPLY STOCK";
                    Store=Mathf.RoundToInt(Mathf.Clamp01(Magazine.Capacity/Magazine.GetMaxCapacity())*100)+" %";
                }
                else if(Fuel)
                {
                    Service="FUEL SERVICE";
                    Store=Fuel.isActiveAndEnabled?"ON LINE":"OFF LINE";
                }
                else if(Repairs)
                {
                    Service="REPAIR SERVICE";
                    Store=Repairs.isActiveAndEnabled?"ON LINE":"OFF LINE";
                }
                var destination=v.GetDestination();
                var delta=destination.ToLocalPosition()-v.transform.position;delta.y=0;
                Route=v.GetHoldPosition()?"HOLD":destination==default?"NO ORDER":delta.sqrMagnitude<25?
                    "ON STATION":Distance(delta.magnitude)+"   "+Bearing(Heading(delta));
                if(systemsPage&&systemsTab==2&&Pages!=null)
                {
                    if(DetailTitle=="PICKUP")SamplePickup(l);
                    else if(!SectionPage)SampleSupport(l);
                }
            }
            internal string Transfer=>Section?Section.Mode==SquadMode.Boarding?"BOARDING":
                Section.Mode==SquadMode.Deploying?(Section.Deployment?.AirframeClear==true?"ALL CLEAR":"DISEMBARKING"):
                "ABOARD":GateBusy?"TRANSFERRING":"VACANT";
            internal string RampText=>Ramp>.96f?"OPEN":Ramp>.03f?Mathf.RoundToInt(Ramp*100)+" %":"CLOSED";
            internal string RadarState=>!Sensor?"NO RADAR":!Scanning?"STANDBY":Sensor==Array?"LOCAL":"LINKED";
            internal string DriveNote(Station l)
            {
                if(Interlock)return "RAMP LOCK";
                if(Seats>0)return Riders+" / "+Seats+"    "+Transfer;
                if(Service!=null)return Role+"   "+Store;
                if(Sensor)return "RADAR   "+RadarState;
                return l.Manual?"INPUT   "+Mathf.RoundToInt(l.Input.Throttle*100)+" %":"AUTOMATIC";
            }
        }

        static void SystemRows()
        {
            var s=systems;
            var channel=FeedSeat(mine);
            var w=channel.Selected;
            var v=mine.Ground;
            bool arm=w!=null&&w.Weapon;
            string load=!arm?"N/A":channel!=mine?Title(channel.Role):mine.Weapons&&!mine.Input.AutoGun?StoreState():
                Mathf.Max(0,w.Weapon.GetAmmoLoaded()).ToString("00")+"  /  "+
                Mathf.Max(0,w.Weapon.GetAmmoTotal()-w.Weapon.GetAmmoLoaded()).ToString("00");
            DataRow(0,"PLATFORM",s.Name,phosphor,16);
            if(s.Seats>0)
            {
                DataRow(1,"PASSENGERS   /   CAPACITY",s.Riders+"   /   "+s.Seats,plotText,21);
                DataRow(2,s.Transfer,s.Section?Fit(s.Section.Spec.Name.ToUpperInvariant(),21):"NO SQUAD",s.Section?phosphor:deckGrey,15);
                DataRow(3,"HATCH   /   DRIVE",s.RampText+(s.Interlock?"   LOCK":"   CLEAR"),s.Interlock?deckOrange:phosphor,16);
            }
            else if(s.Sensor||s.Role=="RADAR"||s.Role=="FIRE CONTROL"||mine.Desk==OperatorDesk.Air)
            {
                DataRow(1,"SENSOR",s.RadarState,s.Scanning?phosphor:deckGrey);
                DataRow(2,"RADAR TRACKS",s.Scanning&&s.Sensor.detectedTargets!=null?s.Sensor.detectedTargets.Count.ToString("00"):"--",plotText,21);
                DataRow(3,"DATALINK",v.NetworkHQ?"CONNECTED":"OFF LINE",v.NetworkHQ?phosphor:deckOrange,16);
            }
            else
            {
                DataRow(1,"DRIVER",Driver(mine),phosphor);
                DataRow(2,"PITCH   /   ROLL",Pitch(v.transform.forward)+"    "+Pitch(v.transform.right),plotText);
                DataRow(3,"DESTINATION",s.Route,deckGreen,16);
            }
            if(arm)
            {
                DataRow(4,"MOUNT   "+(channel.Input.Weapon+1)+" / "+channel.Mounts.Length,Fit(Armament(channel),19),plotText,16);
                if(channel!=mine)DataRow(5,"CONTROL",load,phosphor,16);
                else if(LaserStation(mine))DataRow(5,"BEAM",LaserState(mine),phosphor);
                else DataRow(5,"LOADED   /   RESERVE",load,plotText);
            }
            else if(s.Strategic)
            {
                DataRow(4,"PAYLOAD",s.Role,plotText);
                DataRow(5,"AUTHORITY","NATIVE CONTROL",deckOrange,16);
            }
            else if(s.Service!=null)
            {
                DataRow(4,s.Service,s.Store,phosphor);
                DataRow(5,"SPEED",Speed(mine).ToString("0")+" KM/H",plotText);
            }
            else
            {
                DataRow(4,"SPEED",Speed(mine).ToString("0")+" KM/H",plotText);
                DataRow(5,"BEARING",Bearing(Heading(v.transform.forward)),phosphor);
            }
        }

        static string Pitch(Vector3 axis)=>(Mathf.Asin(Mathf.Clamp(axis.y,-1,1))*Mathf.Rad2Deg).ToString("+0.0;-0.0;0.0")+"°";
    }
}
