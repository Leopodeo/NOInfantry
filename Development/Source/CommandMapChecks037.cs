using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class CommandMapChecks037
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"map037.txt"),text+"\n");Plugin.Log.LogInfo("MAP037 "+text);}
        private static void Refresh(SquadCommandUI f7)=>AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
        private static Squad Spawn(int index,Vector3 at,FactionHQ hq)
        {
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Map037 mortar",1,true,null);
            unit.HQ.Value=hq;UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
            var squad=unit.GetComponent<Squad>();squad.Initialize();NavigationPolicy.Hold(squad);return squad;
        }
        internal static async UniTask Run(SquadCommandUI f7,CommandMapView map,Player player,FactionHQ own,FactionHQ enemy,Squad first,Squad flight,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"map037.txt"),"Controlled real native mission: map ownership/scale/LZ, pose and native point/target mortars. Player/remote acceptance separate.\n");
            map.ChangeZoom(1f/map.Zoom);float small=map.IconScale;map.ChangeZoom(64);Check(map.IconScale>small*3f,"Map icons do not scale with zoom");Record("PASS overview-to-close icon scale "+small+" -> "+map.IconScale);
            var definition=Encyclopedia.i.buildings.First(d=>d.name=="Emplacement1_ATGM");
            var building=Spawner.i.SpawnUnit(definition,new Vector3(500,y+.2f,-250),Quaternion.identity,Vector3.zero,null,null);building.HQ.Value=enemy;
            UnitRegistry.persistentUnitLookup[building.persistentID]=new PersistentUnit(building,building.persistentID);
            foreach(var turret in building.GetComponentsInChildren<Turret>(true))turret.enabled=false;
            var report=new TrackingInfo(building);own.trackingDatabase[building.persistentID]=report;report.UpdateInfo(building.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;
            map.Refresh(own);var markers=(IDictionary)F.Get<object>(map,"markers");var marker=markers[building.persistentID.Id];Check(marker!=null&&!F.Get<bool>(marker,"Friendly"),"Reported hostile building missing");
            building.HQ.Value=null;map.Refresh(own);marker=markers[building.persistentID.Id];var neutralColor=F.Get<Image>(marker,"Icon").color;
            Check(F.Get<bool>(marker,"Neutral")&&!F.Get<bool>(marker,"Friendly")&&Mathf.Abs(neutralColor.r-neutralColor.b)<.15f,"Neutral building retained hostile red icon");
            building.HQ.Value=own;map.Refresh(own);marker=markers[building.persistentID.Id];Check(marker!=null&&F.Get<bool>(marker,"Friendly"),"Captured building retained enemy affiliation");
            var color=F.Get<Image>(marker,"Icon").color;Check(color.b>color.r,"Captured building retained red icon");
            Record("PASS existing reported building changes enemy -> friendly without reopening map.");
            flight.enabled=false;foreach(var m in flight.Flight.Members)m.Phase=FlightPhase.Ready;
            Refresh(f7);int zonesBefore=F.Get<int>(map,"zoneUsed");
            flight.SetMode(SquadMode.Ground,0,0);Refresh(f7);Check(!TeamLandingZones.Has(flight),"Completed flight retained team LZ");
            Check(F.Get<int>(map,"zoneUsed")==zonesBefore,"LZ remained visible after all members landed");flight.enabled=true;
            Record("PASS LZ pin hidden while landed members regroup; stored per-team plan cleared at Ground handoff.");
            NavigationPolicy.Hold(first);var member=first.Members[0];var appearance=member.Part.GetComponent<SoldierAppearance>();
            var visual=F.Get<GameObject>(appearance,"visual");Check(visual!=null,"Loaded soldier visual missing");
            bool budget=Plugin.OffscreenAnimationBudget.Value;float distance=Plugin.AnimationDistance.Value;
            Plugin.OffscreenAnimationBudget.Value=false;Plugin.AnimationDistance.Value=600;
            var reviewCamera=new GameObject("Pose037 nearby camera").AddComponent<Camera>();reviewCamera.enabled=false;reviewCamera.transform.position=member.Part.transform.position+Vector3.up*2-Vector3.forward*4;
            AccessTools.Field(typeof(SoldierAppearance),"animationCamera").SetValue(null,reviewCamera);AccessTools.Field(typeof(SoldierAppearance),"nextCameraRefresh").SetValue(null,Time.unscaledTime+20f);
            visual.transform.localRotation=Quaternion.Euler(82,25,17);float until=Time.time+1.2f;
            while(Time.time<until){AccessTools.Method(typeof(SoldierAppearance),"LateUpdate").Invoke(appearance,null);await UniTask.Yield();}
            Check(Vector3.Dot(visual.transform.up,Vector3.up)>.995f,"Landed idle soldier retained freefall pitch/roll");
            AccessTools.Method(typeof(WeaponsRevisionChecks),"Capture").Invoke(null,new object[]{member,"landed-upright037.png"});
            Plugin.OffscreenAnimationBudget.Value=budget;Plugin.AnimationDistance.Value=distance;
            UnityEngine.Object.Destroy(reviewCamera.gameObject);AccessTools.Field(typeof(SoldierAppearance),"nextCameraRefresh").SetValue(null,0f);
            Record("PASS culled-flight pitch/roll returns to upright ground stance without a target or movement.");
            var mortar=Spawn(5,new Vector3(-300,y+.2f,-350),own);await UniTask.Delay(250);
            var operatorMember=mortar.Members.First(m=>m.Role==Role.Mortar);var gun=(Gun)operatorMember.Weapon;
            var point=new Vector3(-300,y,350).ToGlobalPosition();
            string denied=MortarPointFire.Apply(player,MortarPointFire.Encode(first.Vehicle.persistentID.Id,point));Check(!MortarOrders.HasMission(first),"Point order accepted non-mortar team");
            var foreign=Spawn(5,new Vector3(500,y+.2f,550),enemy);string foreignDenied=MortarPointFire.Apply(player,MortarPointFire.Encode(foreign.Vehicle.persistentID.Id,point));Check(!MortarOrders.HasMission(foreign),"Point order accepted foreign squad");
            var malformed=MortarPointFire.Encode(mortar.Vehicle.persistentID.Id,point);malformed[16]=255;MortarPointFire.Apply(player,malformed);Check(!MortarOrders.HasMission(mortar),"Malformed salvo accepted");
            int ammo=gun.GetAmmoTotal();string accepted=MortarPointFire.Apply(player,MortarPointFire.Encode(mortar.Vehicle.persistentID.Id,point));Check(MortarOrders.PointRounds(mortar)==3,"Point mission rejected: "+accepted);
            float speed;Vector3 aim;Check(MortarTrajectory.Try(gun,point,Vector3.zero,null,out speed,out aim),"Flat-ground point trajectory unavailable: "+MortarTrajectory.Problem(gun));
            Record("Point aim: "+MortarTrajectory.Problem(gun));
            var seen=new HashSet<Missile>();until=Time.time+24f;
            while(Time.time<until&&MortarOrders.PointRounds(mortar)>0)
            {
                foreach(var shell in UnitRegistry.allUnits.OfType<Missile>().Where(s=>s.owner==mortar.Vehicle&&(s.definition==InfantryProjectiles.Mortar||s.definition==InfantryProjectiles.HeavyMortar)))
                {seen.Add(shell);var seeker=shell.GetComponent<InertialSeekerShell>();if(seeker!=null)Check(Vector3.Distance(F.Get<GlobalPosition>(seeker,"knownPos").ToLocalPosition(),point.ToLocalPosition())<1f,"Native point shell lost copied aimpoint");}
                await UniTask.Yield();
            }
            Record("Point mission: ammo="+ammo+" -> "+gun.GetAmmoTotal()+" observed shells="+seen.Count+" remaining="+MortarOrders.PointRounds(mortar)+" enabled="+gun.enabled+" trajectory="+MortarTrajectory.Problem(gun));
            Check(gun.GetAmmoTotal()==ammo-3&&MortarOrders.PointRounds(mortar)==0,"Point mission failed to emit exactly three finite native shells");
            await UniTask.Delay(3000);Check(gun.GetAmmoTotal()==ammo-3,"Completed point mission continued firing");
            Record("PASS native three-shell point salvo, finite ammo, copied native seeker aimpoint, automatic stop and foreign/malformed order rejection.");
            GlobalPosition terrainStart,terrainEnd;
            Check(SquadCommandUI.TryMapGround(new GlobalPosition(42140,0,-213),out terrainStart),"Native terrain at Opal Airport did not load");
            var terrainMortar=Spawn(5,terrainStart.ToLocalPosition(),own);await UniTask.Delay(300);var terrainMember=terrainMortar.Members.First(m=>m.Role==Role.Mortar);var terrainGun=(Gun)terrainMember.Weapon;
            var targetDefinition=Encyclopedia.i.vehicles.First(d=>d.unitName.IndexOf("Linebreaker",StringComparison.OrdinalIgnoreCase)>=0);Unit target=null;
            foreach(var offset in new[]{new Vector3(800,0,0),new Vector3(0,0,800),new Vector3(-800,0,0),new Vector3(0,0,-800)})
            {
                if(!SquadCommandUI.TryMapGround(terrainStart+offset,out terrainEnd))continue;
                target=Spawner.i.SpawnVehicle(targetDefinition.unitPrefab,terrainEnd,Quaternion.identity,Vector3.zero,enemy,"Real terrain automatic mortar target",1,true,null);target.HQ.Value=enemy;
                UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);var vehicle=(GroundVehicle)target;vehicle.enabled=false;vehicle.rb.isKinematic=true;
                foreach(var turret in target.GetComponentsInChildren<Turret>(true))turret.enabled=false;
                if(MortarTrajectory.Try(terrainGun,target,out speed,out aim))break;
                target.disabled=true;target=null;
            }
            Check(target!=null,"No physically clear mortar direction at native Opal terrain: "+MortarTrajectory.Problem(terrainGun));
            var terrainReport=new TrackingInfo(target);own.trackingDatabase[target.persistentID]=terrainReport;terrainReport.UpdateInfo(target.transform.position.ToGlobalPosition());terrainReport.lastSpottedTime=Time.timeSinceLevelLoad;NativeContacts.Reset();terrainMortar.MortarAutomatic=true;
            int terrainAmmo=terrainGun.GetAmmoTotal();until=Time.time+12;
            while(Time.time<until&&terrainGun.GetAmmoTotal()==terrainAmmo){terrainReport.UpdateInfo(target.transform.position.ToGlobalPosition());terrainReport.lastSpottedTime=Time.timeSinceLevelLoad;await UniTask.Yield();}
            Check(terrainGun.GetAmmoTotal()<terrainAmmo,"Automatic mortar did not fire on native terrain; "+MortarTrajectory.Problem(terrainGun));
            Record("PASS automatic mortar emits from actual Opal terrain at a reported vehicle; "+MortarTrajectory.Problem(terrainGun)+" ammo "+terrainAmmo+" -> "+terrainGun.GetAmmoTotal());
            var canvas=F.Get<GameObject>(f7,"canvas");Refresh(f7);map.Fit();await CargoStyleChecks.Capture(canvas.GetComponent<Canvas>(),"f7-command-map037.png");
        }
    }
}
