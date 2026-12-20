using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
namespace NOInfantry.Squads
{
    internal static class FieldExpansionChecks073
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception("Field073: "+message);}
        private static void Record(string message){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"field073.txt"),message+"\n");Plugin.Log.LogInfo("FIELD073 "+message);}
        private static Squad Team(int index,Vector3 p,FactionHQ own)
        {var v=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,p.ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Expansion073",1,true,null);v.HQ.Value=own;UnitRegistry.persistentUnitLookup[v.persistentID]=new PersistentUnit(v,v.persistentID);var s=v.GetComponent<Squad>();s.Initialize();NavigationPolicy.Hold(s);return s;}
        private static Unit Target(Vector3 p,FactionHQ enemy,bool armored=false)
        {
            if(armored){var armor=IndirectChecks068.Target(p,enemy);armor.radarAlt=0;return armor;}
            var squad=Team(0,p,enemy);squad.HoldFire=true;var v=squad.Vehicle;v.enabled=false;v.radarAlt=0;foreach(var part in v.GetAllParts())if(part.rb!=null)part.rb.isKinematic=true;return v;
        }
        private static void Capture(FieldWeapon field,string name)
        {
            var go=new GameObject("Expansion review camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=55;camera.nearClipPlane=.05f;camera.transform.position=field.transform.position+new Vector3(4,2.4f,-4);camera.transform.LookAt(field.transform.position+Vector3.up*.8f);
            var texture=new Texture2D(1000,700,TextureFormat.RGB24,false);var target=new RenderTexture(1000,700,24);var old=RenderTexture.active;
            try{camera.targetTexture=target;camera.Render();RenderTexture.active=target;texture.ReadPixels(new Rect(0,0,1000,700),0,0);texture.Apply();File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,name),texture.EncodeToPNG());}finally{camera.targetTexture=null;RenderTexture.active=old;target.Release();UnityEngine.Object.Destroy(texture);UnityEngine.Object.Destroy(target);UnityEngine.Object.Destroy(go);}
        }
        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"field073.txt"),"New field weapons/crew/native acquisition, finite rearm, construction/material costs and equipment selection. Controlled host, not remote/player acceptance.\n");
            Check(Catalog.Specs.Length==23&&FieldVariants.Definitions.All(d=>d!=null)&&FieldStructures.Definitions.All(d=>d!=null),"New definitions unavailable or old squad catalogue changed");
            var definitions=FieldVariants.Definitions.Concat(FieldStructures.Definitions).ToArray();Check(definitions.Select(d=>d.unitPrefab.GetComponent<Mirage.NetworkIdentity>().PrefabHash).Distinct().Count()==5&&definitions.All(d=>Encyclopedia.Lookup.ContainsKey(d.jsonKey)),"Definitions/hashes not independently registered");
            var probe=FieldStructures.Spawn(1,own,new Vector3(550,y,-300),Quaternion.identity);await UniTask.Delay(250);var probeState=probe.GetComponent<FieldStructure>();Record("STRUCT probe shape="+(probeState.Shape!=null)+" colliders="+string.Join(",",probe.GetComponentsInChildren<Collider>(true).Select(c=>c.name+":"+c.GetType().Name).ToArray())+" prefabShape="+(FieldStructures.Definitions[1].unitPrefab.GetComponent<FieldStructure>().Shape!=null));Check(probeState.Shape!=null,"Barricade collider reference absent after native spawn");
            own.SetFunds(100);var work=new EngineeringWork[4];var before=new int[4];
            for(int i=0;i<4;i++){var team=Team(21,new Vector3(-300+i*100,y+.1f,-300),own);team.HoldFire=true;await UniTask.Yield();work[i]=team.GetComponent<EngineeringWork>();before[i]=SupportTeams.Materials(team);var answer=EngineeringWork.OrderBuild(team,i+2,(team.transform.position+Vector3.right*8).ToGlobalPosition());Check(answer.Contains("ordered"),answer);}
            float until=Time.time+32;while(work.Any(w=>w.LastStructure==null)&&Time.time<until)await UniTask.Yield();
            for(int i=0;i<4;i++){Check(work[i].LastStructure!=null,"Recipe "+(i+2)+" did not finish: "+work[i].Status);var team=work[i].GetComponent<Squad>();Check(before[i]-SupportTeams.Materials(team)==EngineerRecipes.Costs[i+2],"Wrong resource charge recipe="+(i+2)+" before="+before[i]+" after="+SupportTeams.Materials(team));Check(work[i].LastStructure.definition==(i<2?FieldVariants.Get(i+1):FieldStructures.Definitions[i-2]),"Wrong construction spawned");}
            Record("PASS real timed engineer HMG/AT145/cache/barricade construction, distinct native identities and exact finite material costs.");
            var hmg=FieldEmplacements.Spawn(1,own,new Vector3(-80,y+.1f,0),Quaternion.identity);var at=FieldEmplacements.Spawn(2,own,new Vector3(80,y+.1f,0),Quaternion.identity);await UniTask.Delay(200);
            Check(hmg.Gun.GetFullAmmo()==600&&hmg.Gun.GetAmmoTotal()==600&&hmg.Gun.info.blastDamage==0&&at.Launcher.GetFullAmmo()==4&&at.Launcher.GetAmmoTotal()==4,"Inventories or nonexplosive HMG incorrect");
            foreach(var field in new[]{hmg,at})
            {
                var station=F.Get<WeaponStation>(field.Armament,"weaponStation");int ammo=field.Armament.GetAmmoTotal();field.Armament.Fire(field.Vehicle,null,Vector3.zero,station,default(GlobalPosition));Check(field.Armament.GetAmmoTotal()==ammo,"Uncrewed weapon fired");
                var crew=Team(22,field.transform.position+Vector3.back*9,own);foreach(var m in crew.Members)if(m.Weapon is Gun g){F.Set(g,"bulletsLoaded",0);F.Set(g,"magazines",0);g.ammo=0;}Check(field.Assign(crew).Contains("moving"),"Crew approach rejected");
            }
            until=Time.time+25;while((!hmg.CanFire||!at.CanFire)&&Time.time<until)await UniTask.Yield();Check(hmg.CanFire&&at.CanFire,"New weapons cannot be manned");
            Capture(hmg,"field073-hmg.png");Capture(at,"field073-at145.png");
            at.Crew.HoldFire=true;
            var target=Target(hmg.transform.position+Vector3.forward*300,enemy);float hp=target.GetAllParts().Sum(p=>p.hitPoints);until=Time.time+15;
            while(Time.time<until&&!target.disabled&&target.GetAllParts().Sum(p=>p.hitPoints)>=hp){IndirectChecks068.Observe(own,target);await UniTask.Delay(150);}
            if(hmg.Gun.GetAmmoTotal()==600){var elevation=F.Get<Transform>(hmg.Turret,"elevationTransform");Record("ACQUIRE manual="+F.Get<bool>(hmg.Turret,"manual")+" bound="+(F.Get<Unit>(hmg.Turret,"attachedUnit")==hmg.Vehicle)+" hq="+AccessTools.Property(typeof(Unit),"NetworkHQ").GetValue(hmg.Vehicle,null)+" own="+own+" cones="+F.Get<FiringCone[]>(hmg.Turret,"firingCones").Length+" direct="+own.GetTargetsWithinCone(new List<Unit>(),elevation,F.Get<FiringCone[]>(hmg.Turret,"firingCones"),true).Count+" LOS="+target.LineOfSight(elevation.position,1000)+" visibility="+target.GetVisibility()+" accurate="+own.IsTargetPositionAccurate(target,10)+" crew="+hmg.CanFire+" enabled="+hmg.Turret.enabled+" stowed="+F.Get<bool>(hmg.Turret,"stowed")+" potentials="+F.Get<List<Unit>>(hmg.Turret,"potentialTargets").Count+" stationAmmo="+F.Get<WeaponStation>(hmg.Turret,"currentWeaponStation").Ammo);AccessTools.Method(typeof(Turret),"DatalinkTargetSearch").Invoke(hmg.Turret,null);Record("ACQUIRE after native search target="+hmg.Turret.GetTarget()+" potentials="+F.Get<List<Unit>>(hmg.Turret,"potentialTargets").Count);}
            Record("HMG AUTO ammo="+hmg.Gun.GetAmmoTotal()+" damage="+(hp-target.GetAllParts().Sum(p=>p.hitPoints))+" target="+hmg.Turret.GetTarget());Check(hmg.Gun.GetAmmoTotal()<600&&(target.disabled||target.GetAllParts().Sum(p=>p.hitPoints)<hp),"Native HMG autonomous acquisition/fire did not damage target");
            hmg.Crew.HoldFire=true;target.disabled=true;own.trackingDatabase.Remove(target.persistentID);
            at.Crew.HoldFire=false;var armor=Target(at.transform.position+Vector3.forward*650,enemy,true);until=Time.time+20;
            while(at.Launcher.GetAmmoTotal()==4&&Time.time<until){IndirectChecks068.Observe(own,armor);await UniTask.Delay(150);}
            Record("AT AUTO ammo="+at.Launcher.GetAmmoTotal()+" target="+at.Turret.GetTarget());Check(at.Launcher.GetAmmoTotal()<4,"Native AT145 autonomous acquisition/launch failed");at.Crew.HoldFire=true;
            var missile=UnityEngine.Object.FindObjectsOfType<Missile>().FirstOrDefault(m=>m.definition==F.Get<MissileDefinition>(at.Launcher,"missile"));Check(missile!=null,"No actual native AT145 projectile after launch");
            at.Launcher.ammo=0;await (UniTask)AccessTools.Method(typeof(MissileLauncher),"Reload").Invoke(at.Launcher,null);Check(at.Launcher.GetAmmoTotal()==0,"Launcher regenerated missiles");at.Launcher.Rearm(20,F.Get<WeaponStation>(at.Launcher,"weaponStation"));Check(at.Launcher.GetAmmoTotal()==4,"Finite launcher rearm cap wrong");
            Record("PASS both new weapons require physical crew, native HMG acquisition/bullet damage and native AT145 launch, no free missile reload and bounded rearm.");
            foreach(var crew in new[]{hmg.Crew,at.Crew})foreach(var member in crew.Members)member.Weapon.Rearm(member.Weapon.GetFullAmmo(),F.Get<WeaponStation>(member.Weapon,"weaponStation"));
            var cache=FieldStructures.Spawn(0,own,hmg.transform.position+Vector3.left*8,Quaternion.identity);await UniTask.Delay(350);var rearmer=cache.GetComponent<Rearmer>();Check(rearmer!=null&&rearmer.GetMaxCapacity()==100&&rearmer.Capacity>69&&rearmer.Capacity<=100,"Cache not native finite supply: "+(rearmer==null?"none":rearmer.Capacity.ToString()));F.Set(hmg.Gun,"bulletsLoaded",0);F.Set(hmg.Gun,"magazines",0);hmg.Gun.ammo=0;F.Get<WeaponStation>(hmg.Gun,"weaponStation").AccountAmmo();float stock=rearmer.Capacity;int supplied;Check(rearmer.ProcessRearmRequest(hmg.Vehicle,out supplied),"Cache refused HMG");await UniTask.Delay(150);Check(hmg.Gun.GetAmmoTotal()==600&&rearmer.Capacity<stock&&rearmer.Capacity>=0,"Cache rearm duplicated ammunition or failed finite consumption");
            var wall=work[3].LastStructure;var shape=wall.GetComponent<FieldStructure>().Shape;Record("STRUCT built shape="+(shape!=null)+" disabled="+wall.disabled+" colliders="+wall.GetComponentsInChildren<Collider>(true).Length);Check(shape!=null&&shape.enabled&&WalkSurface.Owner(shape)==wall,"Barricade has no damageable physical collision");RaycastHit hit;Check(shape.Raycast(new Ray(wall.transform.position+new Vector3(0,.6f,-4),Vector3.forward),out hit,8),"Barricade did not block direct line");wall.disabled=true;cache.disabled=true;await UniTask.Delay(650);Check(!shape.enabled&&rearmer.Range==0&&!rearmer.AvailableForMission,"Destroyed construction kept cover/supply active");Record("PASS native100kg cache replenishes600HMG rounds with finite stock consumption; damageable barricade blocks direct collision and disabled structures stop cover/supply.");
            var aircraft=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis")).unitPrefab.GetComponent<Aircraft>();FieldLoadout.Set(aircraft,0);FieldLoadout.Set(aircraft,0,1);FieldLoadout.Set(aircraft,0,2);FieldLoadout.Set(aircraft,1);FieldLoadout.Set(aircraft,1,1);FieldLoadout.Set(aircraft,1,2);Check(FieldLoadout.RequestedAll(player,aircraft.definition as AircraftDefinition).SequenceEqual(new[]{1,1,1}),"Mixed preset not accepted by host");
            var old=FieldEmplacements.Live.ToArray();var dummy=Spawner.i.SpawnAircraft(null,aircraft.gameObject,LoadoutWeaponSlots.Create(aircraft.weaponManager.hardpointSets.Select(_=>(WeaponMount)null).ToList()),1,default(LiveryKey),new Vector3(450,y+3,450).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Mixed departure073",1,1);dummy.HQ.Value=own;await UniTask.Delay(100);float funds=own.factionFunds;Check(FieldLoadout.Place(dummy,own,new Vector3(450,y,450),new[]{1,1,1})==3,"Mixed pad placement failed");float charged=funds-own.factionFunds;await UniTask.Yield();var added=FieldEmplacements.Live.Where(f=>f!=null&&!old.Contains(f)).ToArray();Check(added.Select(f=>f.Kind).OrderBy(k=>k).SequenceEqual(new[]{0,1,2})&&Mathf.Abs(charged-FieldVariants.Definitions.Sum(d=>d.value))<.001f,"Mixed placement duplicated kind or charged wrong funds");
            var donor=NativeTransportView.Donor();var c=new GameObject("Field073 UI",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));c.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var view=NativeCargoView.Build(c.transform,c.GetComponent<Canvas>(),donor,donor.GetComponentInChildren<TMP_Text>(true),null,(i,d)=>{},()=>{},()=>{},null,null,()=>FieldLoadout.Count(aircraft),n=>FieldLoadout.Set(aircraft,n),k=>FieldLoadout.Count(aircraft,k),(k,n)=>FieldLoadout.Set(aircraft,n,k));view.FieldPluses[1].onClick.Invoke();Check(FieldLoadout.Count(aircraft,1)==2&&view.FieldPluses.All(b=>!b.interactable),"Mixed page quantities/cap do not work");view.FieldMinuses[2].onClick.Invoke();Check(FieldLoadout.Count(aircraft,2)==0&&view.FieldPluses.All(b=>b.interactable),"Mixed page removal did not update cap");UnityEngine.Object.Destroy(c);for(int k=0;k<3;k++)FieldLoadout.Set(aircraft,0,k);
            Record("PASS mixed AA/HMG/AT per-aircraft preset, server selection, native pad placement/prices and UI quantity/cap callbacks; old AA row remains compatible.");
        }
    }
}
