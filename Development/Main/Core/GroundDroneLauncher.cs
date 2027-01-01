using System;
using System.Collections.Generic;
using System.Linq;
using Mirage;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal enum DroneLoad : byte { Strike, Mixed, Recon, Team }

    [DefaultExecutionOrder(110)]
    internal sealed class GroundDroneLauncher : MonoBehaviour
    {
        internal const string TeamKey="DRONE_TEAM";
        internal const byte StateKind=55;
        internal const int Capacity=5;
        private static readonly List<VehicleDefinition> trucks=new List<VehicleDefinition>();
        [SerializeField] internal DroneLoad Load=DroneLoad.Team;
        private GroundVehicle vehicle;
        private Squad squad;
        private DroneAssignment job;
        private float start,readyAt,nextSync;
        private byte fired;
        internal DroneReserve Stock;
        private float nextStockPoll;
        internal void Restock(int count)
        {
            if(!vehicle||!vehicle.IsServer||count<=0)return;
            for(int i=0;i<Count&&count>0;i++)
            {
                if(!Gone(i))continue;
                fired=(byte)(fired&~(1<<i));
                count--;
            }
            Sync();
        }
        private int preparing=-1;
        private bool initialized;
        private DroneRailArt art;
        internal bool SettingUp=>preparing>=0;
        internal bool Team=>Load==DroneLoad.Team;
        internal int Fired=>fired;
        internal float Elapsed=>SettingUp?Mathf.Max(0,Time.time-start):0;
        internal int Slot=>preparing;
        internal bool Gone(int slot)=>(fired&(1<<slot))!=0;
        internal bool Scout(int slot)=>Load==DroneLoad.Recon||Team||Load==DroneLoad.Mixed&&(slot==0||slot==3);
        internal int Count=>Team?1:Capacity;
        internal float SetupTime=>Team?13.5f:2.4f;

        internal static void Install(Encyclopedia e)
        {
            if(trucks.Count==0)
            {
                var chassis=e.vehicles.First(d=>d.jsonKey=="Truck2-T");
                foreach(var load in new[]{DroneLoad.Strike,DroneLoad.Mixed,DroneLoad.Recon})
                {
                    var d=Object.Instantiate(chassis);
                    d.name=d.jsonKey="LEO_MSV_DRONE_"+load.ToString().ToUpperInvariant();
                    d.unitName=d.bogeyName="MSV Drone Launcher ("+load+")";
                    d.code="MSV-D"+load.ToString()[0];
                    d.description=(load==DroneLoad.Mixed?"Three strike and two reconnaissance drones.":
                        load==DroneLoad.Strike?"Five strike drones.":"Five reconnaissance drones.")+
                        " Launches when stationary. Shares faction reports and assignments within 15 km.";
                    d.height=4.4f;
                    d.value=load==DroneLoad.Strike?3.5f:load==DroneLoad.Mixed?3.1f:2.6f;
                    d.roleIdentity=new RoleIdentity{antiSurface=load==DroneLoad.Recon?0:.85f};
                    d.vehicleType=load==DroneLoad.Recon?VehicleType.TRUCK:VehicleType.ART;
                    var prefab=Object.Instantiate(chassis.unitPrefab,Catalog.Templates.transform,false);
                    prefab.name=d.name;
                    d.unitPrefab=prefab;
                    var vehicle=prefab.GetComponent<GroundVehicle>();
                    vehicle.definition=d;vehicle.MapUniqueName="";vehicle.MapHQ=null;vehicle.MapAirbase=null;
                    prefab.GetComponent<NetworkIdentity>().PrefabHash=1280198400+(int)load;
                    var box=prefab.AddComponent<BoxCollider>();
                    box.center=new Vector3(0,1.42f,-1.62f);
                    box.size=new Vector3(2.42f,2.14f,4.52f);
                    var launcher=prefab.AddComponent<GroundDroneLauncher>();
                    launcher.Load=load;
                    DroneRailArt.BuildTruck(prefab.transform,launcher);
                    prefab.SetActive(true);
                    trucks.Add(d);
                }
            }
            foreach(var d in trucks)if(!e.vehicles.Contains(d))e.vehicles.Add(d);
        }

        private void OnEnable()
        {
            vehicle=GetComponent<GroundVehicle>();
            squad=GetComponent<Squad>();
            if(squad!=null)squad.DroneTeam=this;
            if(!initialized)
            {
                initialized=true;
                art=new DroneRailArt(this);
            }
            DroneDispatch.Ground.Add(this);
        }

        private void OnDisable()
        {
            DroneDispatch.Ground.Remove(this);
            job?.Release();
            job=null;preparing=-1;
            if(squad!=null)squad.DroneTeam=null;
        }

        private bool Available()
        {
            if(vehicle==null||!vehicle.IsServer||vehicle.disabled||!vehicle.persistentID.IsValid||
                vehicle.HQ.Value is not FactionHQ||transform.up.y<.92f||
                vehicle.rb!=null&&vehicle.rb.linearVelocity.sqrMagnitude>.36f)return false;
            if(!Team)return true;
            if(squad==null||!squad.Initialized||squad.Mode!=SquadMode.Ground||squad.HasDestination||
                squad.HoldFire||squad.AliveCount!=6||squad.WalkingSpeed>.1f||
                squad.ShelterSlots!=null||squad.ShelterApproachFeet!=null||squad.Passage!=null||
                squad.Combat.CoverFeet!=null||squad.Combat.CoverOffset.sqrMagnitude>.01f)return false;
            foreach(var member in squad.Members)
                if(FieldOperators.Detached(member)||member.CombatProne)return false;
            return true;
        }

        internal void Consider()
        {
            if(!Available()||SettingUp||Time.time<readyAt)return;
            int recon=-1,strike=-1;
            for(int i=0;i<Count;i++)
            {
                if(Gone(i))continue;
                if(Scout(i)){if(recon<0)recon=i;}
                else if(strike<0)strike=i;
            }
            if(recon<0&&strike<0)return;
            job=DroneDispatch.Reserve(vehicle.HQ.Value as FactionHQ,vehicle.GlobalPosition(),recon>=0,strike>=0);
            if(job==null)return;
            preparing=job.Scout?recon:strike;
            start=Time.time;
            if(Team)MemberNavigation.Wake(squad);
            Sync();
        }

        // Release the AI reservation before a rapid handoff can let a queued
        // launch finish. Cancelling leaves the drone on its rail.
        internal void CancelPreparation()
        {
            if(SettingUp&&vehicle&&vehicle.IsServer&&Team&&squad&&squad.HoldFire)End(false);
        }

        private void End(bool launched)
        {
            if(launched)fired|=(byte)(1<<preparing);
            else job?.Release();
            job=null;
            preparing=-1;
            readyAt=Time.time+(launched?2.8f:4f);
            if(Team)MemberNavigation.Wake(squad);
            Sync();
        }

        private void Update()
        {
            if(vehicle==null||!MissionManager.IsRunning)return;
            // MSV drone trucks have no Squad.Initialize or SquadSupply.Tick.
            if(!Team&&vehicle.persistentID.IsValid&&!Stock)
                DroneReserve.Attach(vehicle,null,this);
            if(!vehicle.IsServer)return;
            if(!Team&&Stock&&fired!=0&&!vehicle.disabled&&!vehicle.HasRequestedRearm&&Time.time>=nextStockPoll)
            {
                nextStockPoll=Time.time+2f;
                if(vehicle.NetworkHQ&&vehicle.NetworkHQ.RearmMissionController&&vehicle.NetworkHQ.RearmMissionController.IsServer)
                    vehicle.RequestRearm();
            }
            if(Time.time>=nextSync&&(fired!=0||SettingUp))Sync();
            if(!SettingUp)return;
            if(!Available()||job==null||job.HQ!=vehicle.HQ.Value||!job.Active)
            {End(false);return;}
            if(Elapsed<SetupTime)return;
            if(!DroneDispatch.StillNeeded(job,vehicle.GlobalPosition()))
            {End(false);return;}
            art.Present();
            var pose=art.ReadyDrone;
            var at=pose.position;
            var path=pose.forward;
            var mask=PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask;
            if(path.y<=.03f||ReconDrones.Clearance(at)<.35f||
                Physics.SphereCast(at,.33f,path,out _,28f,mask,QueryTriggerInteraction.Ignore))
            {End(false);return;}
            bool launched=ReconDrones.Launch(null,at,job.HQ,out _,DroneReleaseStyle.Rail,Vector3.zero,
                pose.eulerAngles.y,tubeDirection:path,assignment:job);
            End(launched);
        }

        private void LateUpdate()
        {
            if(vehicle==null||vehicle.disabled||art==null)return;
            art.Present();
        }

        internal Vector3 WorkStation(int i)=>art.Station(i);
        internal void Pose(int index,Transform model,WeaponAimPose weapon,Animation animation)
            =>art?.Pose(index,model,weapon,animation);

        // Only presentation, inventory and setup progress travel over the network.
        // Never put contact IDs or orders in the public vehicle appearance packet.
        private void Sync()
        {
            if(Stock)Stock.Refresh();
            nextSync=Time.time+(SettingUp?1f:8f);
            var data=new byte[8];
            BitConverter.GetBytes(vehicle.persistentID.Id).CopyTo(data,0);
            data[4]=fired;data[5]=(byte)(preparing+1);
            BitConverter.GetBytes((ushort)Mathf.Clamp(Elapsed*100,0,1500)).CopyTo(data,6);
            SquadNet.BroadcastAuthenticated(StateKind,data);
        }

        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length!=8)return;
            var key=new PersistentID{Id=BitConverter.ToUInt32(data,0)};
            if(!key.TryGetUnit(out var unit)||unit==null||unit.IsServer||
               !unit.TryGetComponent<GroundDroneLauncher>(out var launcher))return;
            int slot=data[5]-1;
            if(data[4]>=(1<<launcher.Count)||slot>=launcher.Count||slot>=0&&(data[4]&(1<<slot))!=0)return;
            launcher.fired=data[4];
            if(launcher.Stock)launcher.Stock.Refresh();
            launcher.preparing=slot;
            launcher.start=Time.time-Mathf.Min(launcher.SetupTime,BitConverter.ToUInt16(data,6)*.01f);
        }
    }
}
