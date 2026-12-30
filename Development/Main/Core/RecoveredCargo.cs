using System;
using System.Linq;
using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // A native weapon station references the existing squad; it never spawns a
    // replacement Unit, serializes soldiers as aircraft, or replenishes weapons.
    public sealed class RecoveredCargo : Weapon
    {
        internal Squad Squad;
        internal Aircraft Carrier;
        internal WeaponStation Station;
        private float nextRequest;
        internal bool Available {get{return Squad!=null&&Squad.Vehicle!=null&&!Squad.Vehicle.disabled&&Squad.Mode==SquadMode.Carried&&Carrier!=null&&!Carrier.disabled&&Squad.CarrierId==Carrier.persistentID.Id;}}
        internal static void Sync()
        {
            foreach(var squad in NOInfantry.Squads.Squad.Live)
            {
                if(squad==null||!squad.Vehicle||squad.Vehicle.disabled||squad.Mode!=SquadMode.Carried)continue;
                Unit unit;if(!new PersistentID{Id=squad.CarrierId}.TryGetUnit(out unit))continue;
                var carrier=unit as Aircraft;if(carrier==null||carrier.disabled||carrier.weaponManager==null)continue;
                RecoveredCargo slot=null;
                foreach(var old in carrier.GetComponentsInChildren<RecoveredCargo>(true))
                {
                    if(!old||old.Squad!=squad)continue;
                    if(old.Station!=null&&carrier.weaponStations.Contains(old.Station))slot=old;
                    else UnityEngine.Object.Destroy(old.gameObject);
                }
                if(slot!=null){slot.Update();continue;}
                if(carrier.weaponStations.Count>=250)continue;
                // Empty aircraft need no mounted payload. Prefer an intact troop
                // anchor, even when the airframe has no stock cargo hardpoint.
                var hp=carrier.weaponManager.hardpointSets
                    .Where(s=>s?.hardpoints!=null&&(CargoConfiguration.Extra(s)||
                        s.weaponOptions!=null&&s.weaponOptions.Any(m=>m!=null&&(m.Cargo||m.Troops))))
                    .OrderByDescending(CargoConfiguration.Extra)
                    .SelectMany(s=>s.hardpoints).FirstOrDefault(p=>p?.part!=null&&!p.part.IsDetached());
                if(hp==null)continue;
                var go=new GameObject("Recovered squad cargo "+squad.Vehicle.persistentID.Id);go.transform.SetParent(carrier.transform,false);
                slot=go.AddComponent<RecoveredCargo>();slot.Squad=squad;slot.Carrier=carrier;slot.ammo=1;slot.Rearmable=false;
                var mount=Catalog.MountFor(squad.SpecIndex,squad.OptionalParachutes);slot.info=UnityEngine.Object.Instantiate(mount.prefab.GetComponent<MountedUnit>().info);
                slot.info.weaponName=squad.Spec.Name;slot.info.shortName=squad.Spec.Name;slot.info.troops=true;
                // The original living Unit already owns its economic value and
                // Transport adds survivor payload mass; never account either twice.
                slot.info.costPerRound=0;slot.info.massPerRound=0;
                var station=new WeaponStation(carrier,true,false,false,false);slot.Station=station;
                carrier.RegisterWeaponStation(station);station.RegisterWeapon(slot,carrier,mount,hp);
                station.TypeLookup=new Dictionary<UnitDefinition,OpportunityThreat>();station.Number=(byte)(carrier.weaponStations.Count-1);
                station.AccountAmmo();
                CargoSelectionRefresh.Boarded(carrier,station);
                Plugin.Log.LogInfo("Registered native survivor cargo selector: carrier="+squad.CarrierId+", squad="+squad.Vehicle.persistentID.Id+", alive="+squad.AliveCount);
            }
        }
        private void Update()
        {
            int value=Available?1:0;if(ammo==value)return;ammo=value;
            if(Station==null||!Carrier||!Carrier.weaponStations.Contains(Station))return;
            Station.AccountAmmo();Station.Updated();
            if(value>0)CargoSelectionRefresh.Boarded(Carrier,Station);
            else CargoSelectionRefresh.Request(Carrier);
        }
        public override int GetFullAmmo(){return 1;}
        public override void Fire(Unit owner,Unit target,Vector3 velocity,WeaponStation station,GlobalPosition aimpoint)
        {
            MenuFlightSafety.ArmFor(owner);
            if(!Available||Time.unscaledTime<nextRequest)return;nextRequest=Time.unscaledTime+.5f;
            SquadNet.RequestRecovered(Carrier,Squad.Vehicle.persistentID.Id);
        }
        public override int GetAmmoLoaded(){return Available?1:0;}
        public override int GetAmmoTotal(){return Available?1:0;}
        public override float GetMass(){return 0;} // Transport counts actual living passengers once.
        public override void Rearm(int quantity,WeaponStation station){}
        private void OnDestroy(){if(info!=null)UnityEngine.Object.Destroy(info);}
        internal static string Release(Aircraft carrier,uint id)
        {
            if(carrier==null||!carrier.IsServer||carrier.disabled||!Transport.Supported(carrier.definition))return "Transport unavailable.";
            var squad=NOInfantry.Squads.Squad.Live.FirstOrDefault(s=>s!=null&&s.Vehicle!=null&&s.Vehicle.persistentID.Id==id);
            if(squad==null||squad.Vehicle.disabled||squad.Mode!=SquadMode.Carried||squad.CarrierId!=carrier.persistentID.Id||squad.Vehicle.HQ.Value!=carrier.HQ.Value)return "That squad is no longer aboard this aircraft.";
            Insertion method;string reason;if(!AutomaticInsertion.Choose(carrier,squad,out method,out reason))return reason;
            MenuFlightSafety.ArmFor(carrier);
            try{if(method==Insertion.Rope)squad.BeginFastRope(carrier);else squad.Deploy(carrier,method==Insertion.Parachute,Transport.NextDropSlot(carrier));}
            catch(InvalidOperationException ex){return ex.Message;}
            CargoSelectionRefresh.Request(carrier);return squad.Spec.Name+(method==Insertion.Rope?" fast-roping.":method==Insertion.Parachute?" airdropping.":" unloading.");
        }
    }
}
