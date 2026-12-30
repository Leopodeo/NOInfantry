using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // A native cargo station points at the existing internal hold. No gun
    // is cloned, priced, rearmed, or included in payload mass here.
    public sealed class FieldCargoWeapon:Weapon
    {
        private Aircraft carrier;
        private WeaponStation station;
        private float nextOrder;

        internal UnitDefinition DisplayDefinition => FieldCabin.NextDefinition(carrier);

        internal static void SyncLocal()
        {
            if(GameManager.GetLocalAircraft(out var aircraft)&&aircraft!=null)Sync(aircraft);
        }

        internal static void Sync(Aircraft aircraft)
        {
            if(aircraft==null||aircraft.disabled||aircraft.weaponManager==null)return;
            var slot=aircraft.GetComponentInChildren<FieldCargoWeapon>(true);
            if(slot!=null&&aircraft.weaponStations.Contains(slot.station))
            {
                slot.Refresh();
                return;
            }
            if(slot!=null)Destroy(slot.gameObject);
            if(!FieldCabin.HasLoad(aircraft)||aircraft.weaponStations.Count>=250)return;
            var hardpoint=aircraft.weaponManager.hardpointSets
                .Where(set=>MercatorCompatibility.Is(aircraft.definition)?MercatorCompatibility.MainBay(set):
                    set.weaponOptions.Any(mount=>mount!=null&&(mount.Cargo||mount.Troops)))
                .SelectMany(set=>set.hardpoints)
                .FirstOrDefault(point=>point!=null&&point.part!=null&&!point.part.IsDetached());
            if(hardpoint==null)return;

            var go=new GameObject("Internally carried emplacement cargo");
            go.transform.SetParent(aircraft.transform,false);
            slot=go.AddComponent<FieldCargoWeapon>();
            slot.carrier=aircraft;
            var mount=Catalog.MountFor(0,false);
            slot.info=Instantiate(mount.prefab.GetComponent<MountedUnit>().info);
            slot.info.weaponName="Internal Emplacements";
            slot.info.shortName="Emplacements";
            slot.info.weaponIcon=FieldVariants.Get(0).friendlyIcon;
            slot.info.cargo=true;
            slot.info.troops=false;
            slot.info.massPerRound=slot.info.costPerRound=0;
            slot.Rearmable=false;
            slot.station=new WeaponStation(aircraft,true,false,false,false)
            {
                TypeLookup=new Dictionary<UnitDefinition,OpportunityThreat>()
            };
            aircraft.RegisterWeaponStation(slot.station);
            slot.station.RegisterWeapon(slot,aircraft,mount,hardpoint);
            slot.station.Number=(byte)(aircraft.weaponStations.Count-1);
            slot.Refresh();
            if(F.Get<WeaponStation>(aircraft.weaponManager,"currentWeaponStation")==null)
                aircraft.weaponManager.SetActiveStation(slot.station.Number);
        }

        private void Refresh()
        {
            int count=GetAmmoTotal();
            if(ammo==count)return;
            ammo=count;
            station.AccountAmmo();
            station.Updated();
            CargoSelectionRefresh.Request(carrier);
        }

        private void Update()=>Refresh();

        public override void Fire(Unit owner,Unit target,Vector3 velocity,WeaponStation activeStation,GlobalPosition aimpoint)
        {
            MenuFlightSafety.ArmFor(owner);
            if(GetAmmoTotal()==0||FieldCabin.RampBusy(carrier)||Time.unscaledTime<nextOrder)return;
            nextOrder=Time.unscaledTime+1f;
            SquadNet.Request(carrier,FieldCabin.UnloadOneAction);
        }

        public override int GetAmmoLoaded()=>GetAmmoTotal();
        public override int GetAmmoTotal()=>FieldCabin.Count(carrier);
        public override float GetMass()=>0;
        public override void Rearm(int quantity,WeaponStation activeStation){}
        private void OnDestroy(){if(info!=null)Destroy(info);}
    }
}
