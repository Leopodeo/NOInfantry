using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    public sealed class RescuedPilotCargo:Weapon
    {
        private CSAR.Passenger passenger;private WeaponStation station;
        internal UnitDefinition DisplayDefinition=>Available?passenger.Pilot.definition:null;
        private bool Available{get{return passenger!=null&&passenger.Pilot!=null&&!passenger.Pilot.disabled&&passenger.Carrier!=null&&!passenger.Carrier.disabled&&passenger.Phase==3;}}
        internal static void Sync(CSAR.Passenger p)
        {
            var a=p.Carrier;if(a==null||a.weaponStations.Count>=250||a.GetComponentsInChildren<RescuedPilotCargo>(true).Any(c=>c.passenger==p))return;
            var hp=a.weaponManager.hardpointSets.Where(s=>s.weaponOptions.Any(m=>m!=null&&(m.Cargo||m.Troops))).SelectMany(s=>s.hardpoints).FirstOrDefault();if(hp==null)return;
            var go=new GameObject("CSAR native pilot cargo");go.transform.SetParent(a.transform,false);var slot=go.AddComponent<RescuedPilotCargo>();slot.passenger=p;slot.ammo=1;slot.Rearmable=false;
            var mount=Catalog.CargoMounts[8];slot.info=UnityEngine.Object.Instantiate(mount.info);slot.info.weaponName=slot.info.shortName="Rescued Pilot";slot.info.description="Return this rescued pilot to a friendly base. Native pilot identity and rescue reward are preserved.";slot.info.massPerRound=slot.info.costPerRound=0;
            slot.station=new WeaponStation(a,true,false,false,false);a.RegisterWeaponStation(slot.station);slot.station.RegisterWeapon(slot,a,mount,hp);slot.station.TypeLookup=new Dictionary<UnitDefinition,OpportunityThreat>();slot.station.Number=(byte)(a.weaponStations.Count-1);slot.station.AccountAmmo();F.Get<Action>(a.weaponManager,"OnWeaponsLoaded")?.Invoke();
        }
        private void Update(){int desired=Available?1:0;if(ammo!=desired){ammo=desired;station.AccountAmmo();station.Updated();CargoSelectionRefresh.Request(passenger==null?null:passenger.Carrier);}}
        public override void Fire(Unit owner,Unit target,Vector3 velocity,WeaponStation station,GlobalPosition aimpoint){MenuFlightSafety.ArmFor(owner);TransportUI.NoticeFor(owner as Aircraft,passenger==null?"No pilot aboard.":CSAR.Unload(passenger.Carrier,passenger.Pilot.persistentID.Id));}
        public override int GetAmmoLoaded(){return Available?1:0;}
        public override int GetAmmoTotal(){return Available?1:0;}
        public override float GetMass(){return 0;}
        public override void Rearm(int quantity,WeaponStation station){}
        private void OnDestroy(){if(info!=null)Destroy(info);}
    }
}
