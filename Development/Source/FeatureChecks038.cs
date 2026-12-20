using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class FeatureChecks038
    {
        private static readonly System.Collections.Generic.List<Missile> guidedRounds=new System.Collections.Generic.List<Missile>();
        private static void Spawned(Missile __result)
        {if(__result!=null&&__result.definition==LightGuidedLauncher.Projectile){guidedRounds.Add(__result);Record("GUIDED SPAWN "+__result.persistentID.Id+" pos="+__result.transform.position+" velocity="+F.Get<Vector3>(__result,"startingVelocity")+" seeker="+__result.GetComponent<MissileSeeker>()?.GetType().Name);}}
        private static void Detonated(Missile __instance,Vector3 __0)
        {if(__instance.definition==LightGuidedLauncher.Projectile)Record("GUIDED DETONATION pos="+__instance.transform.position+" normal="+__0+" armed="+__instance.IsArmed()+" target="+__instance.targetID.Id);}
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"features038.txt"),text+"\n");Plugin.Log.LogInfo("FEATURE038 "+text);}
        private static float Health(Unit unit)=>unit.GetAllParts().Where(p=>p!=null).Sum(p=>Mathf.Max(0,p.hitPoints));
        private static void Observe(FactionHQ hq,Unit unit)
        {TrackingInfo report;if(!hq.trackingDatabase.TryGetValue(unit.persistentID,out report))hq.trackingDatabase[unit.persistentID]=report=new TrackingInfo(unit);report.UpdateInfo(unit.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;}
        private static Squad Spawn(int index,Vector3 at,FactionHQ hq)
        {var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Feature038",1,true,null);unit.HQ.Value=hq;UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);var s=unit.GetComponent<Squad>();s.Initialize();NavigationPolicy.Hold(s);return s;}
        internal static async UniTask Run(SquadCommandUI f7,CommandMapView map,Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"features038.txt"),"Native queued movement and guided-light launcher emission/impact/rearm; ordinary player/remote acceptance separate.\n");
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.layer=PhysicsLayers.Statics;floor.transform.position=new Vector3(4000,y-.5f,250);floor.transform.localScale=new Vector3(1800,1,1800);Physics.SyncTransforms();
            var route=Spawn(6,new Vector3(3600,y+.1f,0),own);await UniTask.Delay(200);var a=new Vector3(3600,y+.1f,8).ToGlobalPosition();var b=new Vector3(3608,y+.1f,8).ToGlobalPosition();var c=new Vector3(3608,y+.1f,0).ToGlobalPosition();
            string first=MapRoutes.Apply(player,MapRoutes.Encode(new[]{route.Vehicle.persistentID.Id},a,false));MapRoutes.Apply(player,MapRoutes.Encode(new[]{route.Vehicle.persistentID.Id},b,true));MapRoutes.Apply(player,MapRoutes.Encode(new[]{route.Vehicle.persistentID.Id},c,true));
            Check(MapRoutes.Count(route)==3&&route.ManualDestination&&!route.AutonomousObjectives,"Three native movement waypoints were not accepted: "+first);
            float until=Time.time+30;while(MapRoutes.Count(route)>0&&Time.time<until)await UniTask.Yield();
            var delta=route.transform.position-c.ToLocalPosition();delta.y=0;Check(MapRoutes.Count(route)==0&&delta.magnitude<1.2f,"Native squad did not traverse the queued three-point route");
            MapRoutes.Apply(player,MapRoutes.Encode(new[]{route.Vehicle.persistentID.Id},a,false));MapRoutes.Apply(player,MapRoutes.Encode(new[]{route.Vehicle.persistentID.Id},b,true));NavigationPolicy.Hold(route);Check(MapRoutes.Count(route)==0&&!route.HasDestination,"HOLD retained queued movement");
            MapRoutes.Apply(player,MapRoutes.Encode(new[]{route.Vehicle.persistentID.Id},a,false));MapRoutes.Apply(player,MapRoutes.Encode(new[]{route.Vehicle.persistentID.Id},b,true));route.GetComponent<UnitCommand>().SetDestination(c,true);Check(MapRoutes.Count(route)==0,"Native right-click order failed to replace queued route");NavigationPolicy.Hold(route);
            var foreign=Spawn(6,new Vector3(3500,y+.1f,100),enemy);MapRoutes.Apply(player,MapRoutes.Encode(new[]{foreign.Vehicle.persistentID.Id},a,false));Check(MapRoutes.Count(foreign)==0&&!foreign.HasDestination,"Route command affected another faction");
            var malformed=MapRoutes.Encode(new[]{route.Vehicle.persistentID.Id},a,false);malformed[1]=0;malformed[2]=0;malformed[3]=192;malformed[4]=127;MapRoutes.Apply(player,malformed);Check(MapRoutes.Count(route)==0,"NaN route point accepted");Record("PASS three-point native ground route, native manual ownership, arrival progression, HOLD/native-order cancellation and foreign/NaN rejection.");
            var paratroopers=Spawn(10,new Vector3(4000,y+.1f,0),own);await UniTask.Delay(200);var guided=paratroopers.Members.Where(m=>LightGuidedLauncher.Is(m.Secondary)).ToArray();
            Check(paratroopers.Members.Length==10&&guided.Length==2&&guided.All(m=>m.Role==Role.Rifle&&m.Weapon is Gun&&m.Secondary is MissileLauncher),"Two guided launchers did not preserve ten soldiers and primary carbines");
            Check(guided.All(m=>((MissileLauncher)m.Secondary).missile==LightGuidedLauncher.Projectile&&m.Secondary.GetFullAmmo()==Plugin.ParaGuidedRounds.Value),"Guided launcher lost native custom missile or finite F1 inventory");
            foreach(var m in paratroopers.Members){m.Turret.enabled=false;m.Weapon.enabled=false;if(m.Secondary!=null&&!guided.Contains(m)){ShortAT.Restore(m.Secondary,0);m.SecondaryTurret.enabled=false;m.Secondary.enabled=false;}}
            var definition=Encyclopedia.i.vehicles.First(d=>d.unitName.IndexOf("Linebreaker",StringComparison.OrdinalIgnoreCase)>=0);
            var target=Spawner.i.SpawnVehicle(definition.unitPrefab,new Vector3(4000,y+.1f,300).ToGlobalPosition(),Quaternion.identity,Vector3.zero,enemy,"Light guided native target",1,true,null);target.HQ.Value=enemy;target.enabled=false;target.rb.isKinematic=true;foreach(var turret in target.GetComponentsInChildren<Turret>(true))turret.enabled=false;UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
            var shotProbe=new Harmony("NOInfantry.Guided038Probe");shotProbe.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),postfix:new HarmonyMethod(typeof(FeatureChecks038),nameof(Spawned)));shotProbe.Patch(AccessTools.Method(typeof(Missile),"Detonate"),prefix:new HarmonyMethod(typeof(FeatureChecks038),nameof(Detonated)));guidedRounds.Clear();
            Observe(own,target);NativeContacts.Reset();CombatIdleBudget.WakeNow(paratroopers);foreach(var m in paratroopers.Members){m.Turret.enabled=false;m.Weapon.enabled=false;}float hp=Health(target);Missile seen=null;until=Time.time+25;float nextProbe=0,closest=float.MaxValue,apex=0,terminal=0;
            while(Time.time<until&&!target.disabled&&Health(target)>=hp)
            {Observe(own,target);foreach(var missile in guidedRounds)if(missile!=null&&missile.targetID==target.persistentID){seen=missile;apex=Mathf.Max(apex,missile.transform.position.y-y);if(Vector3.Distance(missile.transform.position,target.transform.position)<45)terminal=Mathf.Min(terminal,missile.rb.velocity.y);closest=Mathf.Min(closest,Vector3.Distance(missile.transform.position,target.transform.position));if(Time.time>=nextProbe)Record("GUIDED FLIGHT pos="+missile.transform.position+" velocity="+missile.rb.velocity+" armed="+missile.IsArmed()+" target="+missile.targetID.Id+" top="+F.Get<float>(F.Get<TopAttack>(missile.GetComponent<OpticalSeeker>(),"topAttack"),"Amount")+" aim="+F.Get<GlobalPosition>(missile,"aimPoint").ToLocalPosition()+" input="+F.Get<Vector3>(missile,"inputs")+" torque="+F.Get<float>(missile,"torque")+" constraints="+missile.rb.constraints+" active="+F.Get<bool>(F.Get<TopAttack>(missile.GetComponent<OpticalSeeker>(),"topAttack"),"Active")+" known="+F.Get<GlobalPosition>(missile.GetComponent<OpticalSeeker>(),"knownPos").ToLocalPosition());}if(Time.time>=nextProbe)nextProbe=Time.time+.25f;await UniTask.Yield();}
            shotProbe.UnpatchSelf();Record("Guided rounds="+guidedRounds.Count+" closest="+closest+" apex="+apex+" terminal_vy="+terminal);
            Record("Light guided shot: targetHP "+hp+" -> "+Health(target)+" observed="+(seen!=null)+" roundsLeft="+guided.Sum(m=>m.Secondary.GetAmmoTotal()));
            foreach(var m in guided)Record("Guided state target="+(m.SecondaryTurret.GetTarget()?.unitName??"none")+" active="+m.SecondaryTurret.enabled+" stowed="+F.Get<bool>(m.SecondaryTurret,"stowed")+" CanFire="+paratroopers.CanFire(m.Secondary)+" clear="+LauncherLoadout.Clear(paratroopers,m,target)+" ammo="+m.Secondary.GetAmmoTotal());
            Check(apex>2.5f&&terminal< -3f,"Native top-attack round did not actually climb and descend");
            Check(target.disabled||Health(target)<hp,"Native lightweight guided launcher failed actual target damage");
            Check(guided.Sum(m=>m.Secondary.GetAmmoTotal())<2*Plugin.ParaGuidedRounds.Value,"Guided shot did not consume finite ammo");
            var launcher=(MissileLauncher)guided[0].Secondary;var station=F.Get<WeaponStation[]>(guided[0].SecondaryTurret,"weaponStations")[0];launcher.ammo=0;launcher.Rearm(1,station);launcher.Rearm(20,station);Check(launcher.ammo==launcher.GetFullAmmo(),"Native guided-launcher rearm exceeded or failed finite capacity");
            var mortar=Spawn(5,new Vector3(4200,y+.1f,0),own);var aa=mortar.Members.Single(m=>m.Role==Role.Manpads);Check(mortar.Members.Length==5&&aa.Weapon is Gun&&aa.Secondary is MissileLauncher&&aa.Secondary.GetFullAmmo()==Mathf.Min(2,Plugin.ParaMissiles.Value)&&!mortar.Members.Any(m=>InfantryProjectiles.IsRocket(m.Secondary?.info)),"Airborne mortar team did not replace fallback RPG with two-round MANPADS");
            var building=Spawner.i.SpawnUnit(Encyclopedia.i.buildings.First(d=>d.name=="Emplacement1_ATGM"),new Vector3(4300,y+.1f,300),Quaternion.identity,Vector3.zero,null,null);building.HQ.Value=enemy;Check(!LauncherLoadout.Appropriate(guided[0],building)&&!LauncherLoadout.Appropriate(guided[0],player.Aircraft),"Light guided launcher permits buildings/aircraft");
            Record("PASS actual native guided target damage, finite ammo/rearm, carbine+launcher roles, vehicle-only filtering and five-man mortar MANPADS loadout.");
            if(f7!=null){var selected=F.Get<System.Collections.Generic.HashSet<uint>>(f7,"selected");selected.Clear();selected.Add(route.Vehicle.persistentID.Id);MapRoutes.Apply(player,MapRoutes.Encode(new[]{route.Vehicle.persistentID.Id},a,false));MapRoutes.Apply(player,MapRoutes.Encode(new[]{route.Vehicle.persistentID.Id},b,true));AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);map.Fit();await CargoStyleChecks.Capture(F.Get<GameObject>(f7,"canvas").GetComponent<Canvas>(),"f7-route038.png");NavigationPolicy.Hold(route);}
        }
    }
}
