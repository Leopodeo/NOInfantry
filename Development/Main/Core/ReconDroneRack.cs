using System;
using System.Linq;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal enum DroneReleaseStyle : byte { Tube,Bay,Pallet,Rail }

    public sealed class ReconDroneRack : Weapon
    {
        internal const string Key="LEO_RECON_DRONE_POD";
        internal const int Capacity=3;
        internal static WeaponMount Mount,BayMount,PalletMount;
        [SerializeField] private int capacity=Capacity;
        [SerializeField] private DroneReleaseStyle style;
        internal DroneReleaseStyle Style=>style;
        private static Aircraft lastTriggerAircraft;
        private static bool triggerConsumed;
        private static int catalogCount;

        internal static void Install(Encyclopedia encyclopedia)
        {
            if(Mount==null)
            {
                ModelAssets.Init();
                Mount=Create(DroneReleaseStyle.Tube,Key,"Recon Drone Pod (3)",Capacity,19f,.045f);
                BayMount=Create(DroneReleaseStyle.Bay,"LEO_RECON_DRONE_BAY","Internal Recon Drone (1)",1,8f,0);
                PalletMount=Create(DroneReleaseStyle.Pallet,"LEO_RECON_DRONE_PALLET","Recon Drone Pallet (12 drones)",1,0f,0);
            }
            foreach(var mount in new[]{Mount,BayMount,PalletMount})
                if(!encyclopedia.weaponMounts.Contains(mount))encyclopedia.weaponMounts.Add(mount);
            RegisterCarriers(encyclopedia);
        }

        internal static void RefreshCarriers()
        {
            if(Mount!=null&&Encyclopedia.i!=null&&catalogCount!=Encyclopedia.i.aircraft.Count)
                RegisterCarriers(Encyclopedia.i);
        }

        private static WeaponMount Create(DroneReleaseStyle mode,string key,string name,int capacity,float mass,float drag)
        {
            var mount=ScriptableObject.CreateInstance<WeaponMount>();
            mount.name=mount.jsonKey=key;
            mount.mountName=name;
            mount.ammo=capacity;
            mount.emptyMass=mass;
            mount.emptyDrag=drag;
            var info=ScriptableObject.CreateInstance<WeaponInfo>();
            info.name=key;
            info.weaponName=name;
            info.shortName=mode==DroneReleaseStyle.Pallet?"Drone Pallet":"Recon Drone";
            info.description=mode==DroneReleaseStyle.Pallet?"Each pallet releases twelve folding drones. Firing schedules the available pallets together.":
                "Launch reconnaissance drones and order them to patrol or strike from the tactical map.";
            info.weaponIcon=DronePresentation.Icon;
            info.fireInterval=1.1f;
            info.massPerRound=mode==DroneReleaseStyle.Pallet?136f+8f*DronePallet.Capacity:8f;
            info.rearmGround=info.rearmShip=true;
            info.costPerRound=Economy.Dollars(mode==DroneReleaseStyle.Pallet?16000*DronePallet.Capacity:16000);
            var prefab=new GameObject(key);
            prefab.transform.SetParent(Catalog.Templates.transform,false);
            mount.prefab=prefab;
            mount.info=info;
            var rack=prefab.AddComponent<ReconDroneRack>();
            if(mode!=DroneReleaseStyle.Pallet)prefab.AddComponent<AIReconStore>();
            rack.info=info;
            rack.ammo=rack.capacity=capacity;
            rack.style=mode;
            rack.Rearmable=true;
            if(mode==DroneReleaseStyle.Tube)DronePresentation.BuildRack(prefab.transform);
            else
            {
                var body=mode==DroneReleaseStyle.Pallet?new DronePallet(prefab.transform).Frame:
                    DroneModel.Part(name,prefab.transform,Vector3.zero,mode.ToString(),DroneModel.BayCradle);
                prefab.AddComponent<DroneRackDisplay>().Inserts=new[]{body};
            }
            return mount;
        }

        internal static bool IsStore(WeaponInfo info)=>
            info!=null&&(info==Mount?.info||info==BayMount?.info||info==PalletMount?.info);

        private static void RegisterCarriers(Encyclopedia encyclopedia)
        {
            catalogCount=encyclopedia.aircraft.Count;
            foreach(var definition in encyclopedia.aircraft)
            {
                var aircraft=definition?.unitPrefab?.GetComponent<Aircraft>();
                if(aircraft==null)continue;
                foreach(var set in aircraft.weaponManager.hardpointSets)
                {
                    if(set?.hardpoints==null||set.hardpoints.Count==0||
                        set.hardpoints.Any(p=>p?.transform==null))continue;
                    bool internalStore=set.hardpoints.All(h=>h.bayDoors!=null&&h.bayDoors.Any(d=>d!=null));
                    var mount=EligibleMount(definition.jsonKey,set,internalStore);
                    if(mount!=null&&!set.weaponOptions.Contains(mount))set.weaponOptions.Add(mount);
                }
            }
        }

        private static WeaponMount EligibleMount(string aircraft,HardpointSet set,bool internalStore)
        {
            string name=set.name;
            var bay=CargoBayOccupancy.Bay(set);
            if(aircraft=="UtilityHelo1"&&bay==CargoBayOccupancy.Bays.Rear)
                return PalletMount;
            if(aircraft=="QuadVTOL1"&&(bay==CargoBayOccupancy.Bays.Front||bay==CargoBayOccupancy.Bays.Rear))
                return PalletMount;
            if(internalStore)
            {
                if(aircraft=="Aryx_CargoPlane1"&&name=="Cargo Bay Rear")return PalletMount;
                switch(aircraft)
                {
                    case "trainer":case "EW1":return name=="Weapon Bay"?BayMount:null;
                    case "AttackHelo1":return name=="Internal Bays"?BayMount:null;
                    case "Fighter1":return name=="Internal Weapon Bays"?BayMount:null;
                    case "SmallFighter1":return name=="Weapon Bays (inner)"?BayMount:null;
                    case "Multirole1":case "FastBomber1":
                        return name=="Forward Weapon Bay"||name=="Rear Weapon Bay"?BayMount:null;
                    case "Darkreach":
                        if(name=="Inner Weapon Bays (Front)"||name=="Inner Weapon Bays (Rear)")return PalletMount;
                        return name=="Outer weapon bays"?BayMount:null;
                    case "P220Primrose":return name.IndexOf("bay",StringComparison.OrdinalIgnoreCase)>=0?BayMount:null;
                    default:return null;
                }
            }

            switch(aircraft)
            {
                case "UtilityHelo1":return name=="Left Fuselage Pylon"||name=="Right Fuselage Pylon"?Mount:null;
                case "AttackHelo1":return name=="Stub Pylons"?Mount:null;
                case "QuadVTOL1":return name=="Left Sponson Pylon"||name=="Right Sponson Pylon"?Mount:null;
                case "COIN":case "trainer":case "CAS1":case "Multirole1":case "EW1":case "VTOLTrainer1":case "SmallFighter1":
                    return string.Equals(name,"Inner Wing Pylons",StringComparison.OrdinalIgnoreCase)?Mount:null;
                case "Fighter1":case "FastBomber1":case "Aryx_CargoPlane1":return name=="Wing Pylons"?Mount:null;
                default:return null;
            }
        }

        public override int GetFullAmmo() => capacity;
        public override int GetAmmoLoaded() => ammo;
        public override int GetAmmoTotal() => ammo;
        public override void Rearm(int quantity, WeaponStation station)
        {
            ammo = Mathf.Clamp(ammo + quantity, 0, capacity);
            if (station == null) return;
            station.AccountAmmo();
            station.Updated();
            if (attachedUnit is Aircraft aircraft && aircraft.IsServer) DroneNetwork.SyncRack(aircraft, station);
        }

        internal Hardpoint Anchor=>F.Get<Hardpoint>(this,"hardpoint");
        internal Vector3 LaunchPoint => transform.TransformPoint(DronePresentation.TubeOffset(capacity - ammo) + Vector3.forward * .65f);

        internal bool TryTubeExit(Aircraft carrier,out Vector3 point,out Vector3 direction)
        {
            var outlet=LaunchPoint;
            float side=carrier.transform.InverseTransformPoint(outlet).x;
            var local=new Vector3(Mathf.Abs(side)>.3f?Mathf.Sign(side)*.32f:0f,-1f,.24f).normalized;
            direction=carrier.transform.TransformDirection(local);
            int mask=WalkSurface.Mask|PhysicsLayers.CockpitMask|PhysicsLayers.CockpitAndExternalMask;
            const float radius=.9f;
            for(int step=0;step<6;step++)
            {
                point=outlet+direction*(.68f+.55f*step);
                if(Physics.CheckSphere(point,radius,mask,QueryTriggerInteraction.Ignore))continue;
                if(Physics.SphereCast(point,radius,direction,out _,ReconDrones.TubeClearanceDistance,mask,QueryTriggerInteraction.Ignore))continue;
                return true;
            }
            point=outlet;
            return false;
        }

        internal void Consume(Aircraft owner, WeaponStation station)
        {
            ammo--;
            station.AccountAmmo();
            station.Updated();
            DroneNetwork.SyncRack(owner, station);
        }

        internal static void ReleaseTrigger(Aircraft aircraft)
        {
            if (lastTriggerAircraft == aircraft) triggerConsumed = false;
        }

        internal static string Launch(Aircraft aircraft,int index,Player launchPilot=null)
        {
            if (aircraft == null || !aircraft.IsServer || aircraft.disabled || !MissionManager.IsRunning ||
                aircraft.HQ.Value is not FactionHQ hq || index < 0 || index >= aircraft.weaponStations.Count)
                return "Recon drone launch unavailable.";
            var station = aircraft.weaponStations[index];
            if (!IsStore(station.WeaponInfo)) return "Select the recon drone station.";
            var racks=station.Weapons.OfType<ReconDroneRack>()
                .Where(w=>w!=null&&w.attachedUnit==aircraft&&w.ammo>0&&w.IsAttached()).ToArray();
            var rack=racks.FirstOrDefault();
            if (rack == null) return "Recon drone pod empty.";
            if (aircraft.IsLanded() || aircraft.rb == null) return "Climb clear of the ground before launching a recon drone.";
            launchPilot??=aircraft.Player;
            if(launchPilot!=null&&!SquadNet.Controls(launchPilot,aircraft))
                return "You must still be piloting the aircraft to release this drone.";
            if(rack.Style==DroneReleaseStyle.Pallet)return DroneRackRelease.QueuePallets(aircraft,station,racks,launchPilot);
            if(rack.Style==DroneReleaseStyle.Bay)return DroneRackRelease.QueueBay(aircraft,station,rack,launchPilot);
            if(!rack.TryTubeExit(aircraft,out var exit,out var direction))
                return "Recon drone launch blocked. Clear the space below the pod and try again.";
            if(!ReconDrones.Launch(aircraft,exit,hq,out string reason,launchPilot:launchPilot,tubeDirection:direction))return reason;
            rack.Consume(aircraft, station);
            return "Recon drone launched. Select it on the tactical map to set a patrol point.";
        }

        [HarmonyPatch(typeof(WeaponManager), nameof(WeaponManager.Fire))]
        private static class DroneLaunch
        {
            private static bool Prefix(WeaponManager __instance)
            {
                var station = F.Get<WeaponStation>(__instance, "currentWeaponStation");
                if(!IsStore(station?.WeaponInfo))return true;
                var aircraft = F.Get<Aircraft>(__instance, "aircraft");
                if (!MenuFlightSafety.Local(aircraft) || MenuFlightSafety.Blocked) return false;
                if (lastTriggerAircraft != aircraft)
                {
                    lastTriggerAircraft = aircraft;
                    triggerConsumed = false;
                }
                if (triggerConsumed) return false;
                triggerConsumed = true;
                MenuFlightSafety.ArmFor(aircraft);
                var net = NetworkManagerNuclearOption.i;
                byte index = station.Number;
                if(aircraft.IsServer)
                {
                    GameManager.GetLocalPlayer<Player>(out var pilot);
                    TransportUI.Notice(Launch(aircraft,index,pilot));
                }
                else if (net.Client.Active) net.Client.Send(new InfantryPacket { Kind = DroneNetwork.LaunchKind,
                    Data = new[] { index } }, Channel.Reliable);
                return false;
            }
        }
    }
}
