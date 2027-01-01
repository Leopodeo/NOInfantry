using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One inventory-only station per drone rack. Native Rearmer prices the
    // missing aircraft, consumes its own finite stock, and sends RpcRearm.
    // The existing drone state packets remain authoritative on observers.
    public sealed class DroneReserve : Weapon
    {
        private GroundDroneLauncher rail;
        private FpvSquad fpv;
        private Squad team;
        private WeaponStation inventory;
        private static WeaponInfo scoutInfo,fpvInfo,wingInfo;

        private static WeaponInfo InventoryInfo(FpvSquad squad)
        {
            bool wing=squad!=null&&squad.Wing,small=squad!=null;
            var def=wing?wingInfo:small?fpvInfo:scoutInfo;
            if(def)return def;
            def=ScriptableObject.CreateInstance<WeaponInfo>();
            def.name=wing?"LEO_LANCET_RESERVE":small?"LEO_FPV_RESERVE":"LEO_UAS_RESERVE";
            def.weaponName=wing?"Kestrel drone":small?"FPV drone":"Rail drone";
            def.shortName=wing?"Kestrel":small?"FPV":"UAS";
            def.weaponIcon=DronePresentation.Icon;
            def.effectiveness=new RoleIdentity();
            def.targetRequirements=new TargetRequirements();
            def.hideInDisplay=true;
            def.rearmGround=true;
            // Use the same supply allowance as an NOInfantry aircraft
            // recon drone. The folding rail itself never needs replacing.
            def.massPerRound=8f;
            def.costPerRound=Economy.Dollars(16000);
            if(wing)wingInfo=def;else if(small)fpvInfo=def;else scoutInfo=def;
            return def;
        }

        internal static DroneReserve Attach(GroundVehicle vehicle,Squad squad,GroundDroneLauncher rack)
        {
            if(!vehicle||vehicle.weaponStations==null||(!rack&&squad?.Fpv==null))return null;
            if(!vehicle.TryGetComponent<DroneReserve>(out var reserve))
                reserve=vehicle.gameObject.AddComponent<DroneReserve>();
            reserve.team=squad;
            reserve.fpv=squad?.Fpv;
            reserve.rail=rack;
            reserve.attachedUnit=vehicle;
            reserve.Rearmable=true;
            reserve.info=InventoryInfo(reserve.fpv);
            if(rack)rack.Stock=reserve;
            if(reserve.fpv!=null)reserve.fpv.Stock=reserve;
            if(reserve.inventory==null||!vehicle.weaponStations.Contains(reserve.inventory))
            {
                var station=new WeaponStation(vehicle,false,false,false,false)
                {
                    Number=(byte)vehicle.weaponStations.Count,
                    Weapons=new List<Weapon>{reserve},
                    Turrets=new List<Turret>(),
                    WeaponInfo=reserve.info
                };
                reserve.inventory=station;
                vehicle.RegisterWeaponStation(station);
                station.AssessAmmo();
            }
            reserve.ammo=reserve.GetAmmoTotal();
            reserve.inventory.AccountAmmo();
            return reserve;
        }

        private bool Available=>attachedUnit&&!attachedUnit.disabled&&
            (!team||team.Mode==SquadMode.Ground&&team.AliveCount>0);
        public override int GetAmmoLoaded()=>GetAmmoTotal();
        public override int GetFullAmmo()=>fpv!=null?fpv.Maximum:rail?rail.Count:0;
        public override int GetAmmoTotal()
        {
            // Do not bill supplies for embarked or incapacitated teams.
            if(!Available)return GetFullAmmo();
            if(fpv!=null)return fpv.Left;
            int left=0;
            if(rail)for(int i=0;i<rail.Count;i++)if(!rail.Gone(i))left++;
            return left;
        }
        public override float GetMass()=>GetAmmoTotal()*8f;
        public override void Fire(Unit owner,Unit target,Vector3 velocity,WeaponStation station,GlobalPosition point){}
        public override void Rearm(int quantity,WeaponStation station)
        {
            // A delayed relative RPC cannot double-add a stock update already
            // applied from a newer absolute inventory packet.
            if(quantity<=0||!Available||!attachedUnit.IsServer||station!=inventory)return;
            int add=Mathf.Min(quantity,GetFullAmmo()-GetAmmoTotal());
            if(add<=0)return;
            if(fpv!=null)fpv.SetReserve(fpv.Left+add);
            else if(rail)rail.Restock(add);
            SquadNet.Dirty=true;
        }

        internal void Refresh()
        {
            if(!attachedUnit||inventory==null)return;
            int count=GetAmmoTotal();
            if(count==ammo)return;
            ammo=count;
            inventory.AccountAmmo();
            inventory.Updated();
        }
    }

    internal sealed partial class FpvSquad
    {
        internal DroneReserve Stock;
        internal void SetReserve(int count)
        {
            if(!team||!team.Server||count<0||count>Maximum||Left==count)return;
            Left=count;
            if(Stock)Stock.Refresh();
            Publish(true);
        }
    }
}
