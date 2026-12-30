using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class MotorbikeChecks057
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception("Motor057: "+text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"motor057.txt"),text+"\n");Plugin.Log.LogInfo("MOTOR057 "+text);}
        internal static async UniTask<Aircraft> Carrier(string name,int index,Vector3 position,FactionHQ hq)
        {
            var d=Encyclopedia.i.aircraft.First(a=>a.unitName.IndexOf(name,StringComparison.OrdinalIgnoreCase)>=0);var loadout=new Loadout();bool found=false;
            foreach(var set in d.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
            {var mount=!found&&set.weaponOptions.Contains(Catalog.CargoMounts[index])?Catalog.CargoMounts[index]:null;loadout.WeaponSlots().Add(mount);found|=mount!=null;}
            Check(found,"Missing native cargo mount");
            var a=Spawner.i.SpawnAircraft(null,d.unitPrefab,loadout,1,default(LiveryKey),position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Motor057",1,1);
            a.HQ.Value=hq;UnitRegistry.persistentUnitLookup[a.persistentID]=new PersistentUnit(a,a.persistentID);await UniTask.Delay(150);
            try{a.weaponManager.InitializeWeaponManager();}catch(NullReferenceException e){if(!e.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            a.enabled=false;foreach(var part in a.GetAllParts())if(part?.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
            a.rb.isKinematic=false;a.rb.useGravity=false;foreach(var aero in a.GetComponentsInChildren<AeroPart>(true))aero.enabled=false;a.rb.velocity=Vector3.zero;a.rb.isKinematic=true;return a;
        }
        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"motor057.txt"),"Native motorbike cargo, riding/dismount, codec and low-hover AUTO.\n");
            Check(Catalog.Specs.Length==17&&Catalog.Specs[15].Key=="MOTORBIKE"&&Catalog.Specs[15].Members.Length==6,"Append-only six-rider roster missing");
            var a=await Carrier("Tarantula",15,new Vector3(0,y+4.7f,0),own);TransportOverhaulChecks.Landed(a);DoorRouting.Set(a,DoorOperation.Ground,4);
            foreach(var ramp in Dismount.RampDoors(a).OfType<CargoRamp>()){var part=F.Get<AeroPart>(ramp,"rampPart");part.rb.isKinematic=false;part.rb.useGravity=true;}
            var cargo=Transport.Fresh(a).Single();var preview=cargo.GetComponent<CabinPassengers>();preview.Ensure(true);await UniTask.Delay(150);
            Record("Cabin dimensions: "+Cabin.For(a).Rear+".."+Cabin.For(a).Front+" bench slots="+Cabin.For(a).Seats+" packed="+Cabin.For(a).PackedSeats);
            var visuals=cargo.GetComponentsInChildren<BikeRiderVisual>(true);Check(visuals.Length==6,"Fresh cargo does not show six mounted riders");
            foreach(var v in visuals)
            {
                var local=a.transform.InverseTransformPoint(v.transform.position);
                Check(local.z>Cabin.For(a).Rear&&local.z<Cabin.For(a).Front,"Rider outside cabin floor: "+local);
                Check(Vector3.Dot(v.transform.forward,-a.transform.forward)>.99f,"Fresh bike not facing ramp");
                Check(v.transform.Find("Motorbike preview")!=null&&v.transform.Find("Motorbike preview").GetComponentsInChildren<Collider>().Length==0,"Preview bike absent or has physics");
            }
            Check(Transport.SeatsUsed(a)==24&&CargoConfiguration.Seats(a.loadout)==24,"Bike floor-space accounting incorrect");
            Check(!ParachuteKit.Available(cargo),"Bikes unexpectedly get optional parachutes");
            TransportOverhaulChecks.Capture(a,"motor057-cabin");
            var before=Squad.Live.ToArray();string result=InfantryManifest.ReleaseFresh(a,cargo,Insertion.Ground);Record(result);await UniTask.Delay(100);
            var s=Squad.Live.Single(t=>t!=null&&!before.Contains(t)&&t.SpecIndex==15);
            Check(cargo.ammo==0&&s.Deployment!=null&&s.Deployment.Portal==0,"Native cargo did not begin ramp dismount");
            Check(s.GetComponentsInChildren<MotorbikeView>(true).Length==6,"Bikes did not transfer to deployed identity");
            float until=Time.time+100;bool sawMoving=false;
            while(s.Mode!=SquadMode.Ground&&Time.time<until)
            {TransportOverhaulChecks.Landed(a);sawMoving|=s.Deployment!=null&&s.Deployment.ReleaseTimes!=null&&s.Deployment.ReleaseTimes.Any(t=>t>0&&Time.time>t);await UniTask.Yield();}
            Check(s.Mode==SquadMode.Ground&&sawMoving,"Bike squad did not clear ramp and regroup");NavigationPolicy.Hold(s);await UniTask.Delay(200);
            Check(!s.BikeRiding&&s.AliveCount==6,"Stopped riders did not dismount or casualties invented");
            Check(s.Vehicle.definition.mass>=1260,"Cargo omitted bike mass");
            Record("PASS real six-rider native cargo, mounted ramp-facing previews,24-space/1260kg accounting, rear-ramp deployment, six survivors and stationary dismount.");
            var start=s.transform.position;Check(GroundMovement.SetDestination(s,(start+Vector3.right*700).ToGlobalPosition(),true),"Long order rejected");Motorbikes.Tick(s);Check(s.BikeRiding,"Long order did not remount riders");
            float maxSpeed=0;until=Time.time+8;while(Time.time<until){maxSpeed=Mathf.Max(maxSpeed,s.WalkingSpeed);await UniTask.Yield();}
            Check(maxSpeed>6f&&Vector3.Distance(start,s.transform.position)>10f,"Bikes did not physically move faster than walking: "+maxSpeed);
            var state=SquadState.Capture(s);using(var stream=new MemoryStream()){using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true))SquadNet.WriteState(writer,state);stream.Position=0;using(var reader=new BinaryReader(stream))Check(SquadNet.ReadState(reader).BikeRiding,"Riding state lost in wire codec");}
            NavigationPolicy.Hold(s);Motorbikes.Tick(s);Check(!s.BikeRiding,"HOLD did not instantly dismount");
            GroundMovement.SetDestination(s,(s.transform.position+Vector3.right*100).ToGlobalPosition(),true);Motorbikes.Tick(s);Check(!s.BikeRiding,"Short order mounted bikes");NavigationPolicy.Hold(s);
            Record("PASS native long-order movement exceeds walking, rider state wire round-trip, immediate HOLD dismount and short-order walking. peak_mps="+maxSpeed);
            s.HoldFire=true;
            GroundMovement.SetDestination(s,(s.transform.position+Vector3.right*700).ToGlobalPosition(),true);Motorbikes.Tick(s);Check(s.BikeRiding,"Remount before combat failed");
            var enemyUnit=Spawner.i.SpawnVehicle(Catalog.Definitions[0].unitPrefab,(s.transform.position+Vector3.forward*150).ToGlobalPosition(),Quaternion.identity,Vector3.zero,enemy,"Motor057 contact",1,true,null);UnitRegistry.persistentUnitLookup[enemyUnit.persistentID]=new PersistentUnit(enemyUnit,enemyUnit.persistentID);enemyUnit.GetComponent<Squad>().Initialize();enemyUnit.GetComponent<Squad>().HoldFire=true;
            var report=new TrackingInfo(enemyUnit);report.UpdateInfo(enemyUnit.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;own.trackingDatabase[enemyUnit.persistentID]=report;
            F.Set(s.Members[0].Turret,"target",enemyUnit);Motorbikes.Tick(s);Check(!s.BikeRiding,"Combat did not dismount riders");
            foreach(var m in s.Members){F.Set(m.Turret,"target",null);if(m.SecondaryTurret!=null)F.Set(m.SecondaryTurret,"target",null);}
            NavigationPolicy.Hold(s);Check(Embark.Begin(s,a),"Native bike pickup rejected");until=Time.time+80;
            while(s.Mode==SquadMode.Boarding&&Time.time<until){TransportOverhaulChecks.Landed(a);await UniTask.Yield();}
            Check(s.Mode==SquadMode.Carried&&s.AliveCount==6&&Transport.SeatsUsed(a)==24,"Bike pickup did not complete or corrupted space accounting");
            Check(s.GetComponentsInChildren<MotorbikeView>(true).Length==6,"Bike pickup duplicated bikes");
            Record("PASS combat dismount and actual ramp reboarding preserve six soldiers, six bikes and24 spaces.");
            var ibis=await Carrier("Ibis",10,new Vector3(-300,y+15,-200),own);F.Set(ibis,"radarAlt",15f);DoorRouting.Set(ibis,DoorOperation.Rope,3);
            var para=Transport.Fresh(ibis).Single();Check(AutomaticInsertion.Choose(ibis,para,out var method,out var reason)&&method==Insertion.Rope,"Paratroopers not AUTO-rope eligible at15m: "+reason);
            before=Squad.Live.ToArray();result=InfantryManifest.ReleaseFresh(ibis,para,Insertion.Auto);await UniTask.Delay(100);var roping=Squad.Live.FirstOrDefault(t=>t!=null&&!before.Contains(t)&&t.SpecIndex==10);
            Check(para.ammo==0&&roping?.Flight!=null&&roping.Flight.RopeMode,"Native AUTO consumed cargo without fast-rope sequence: "+result);
            var secondVehicle=Spawner.i.SpawnVehicle(Catalog.Definitions[10].unitPrefab,new Vector3(-350,y+.1f,-200).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Second para",1,true,null);UnitRegistry.persistentUnitLookup[secondVehicle.persistentID]=new PersistentUnit(secondVehicle,secondVehicle.persistentID);var second=secondVehicle.GetComponent<Squad>();second.Initialize();second.SetMode(SquadMode.Carried,ibis.persistentID.Id,10);Cabin.Pose(second,ibis);
            result=InfantryManifest.Release(ibis,Insertion.Auto);Check(second.Flight!=null&&second.Flight.RopeMode,"Batch AUTO did not fast-rope returning paratroopers: "+result);
            Record("PASS actual fresh and returning paratrooper squads at15m stationary use fast rope despite carrying parachutes.");
        }
    }
}
