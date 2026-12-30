using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class CannonShellChecks063
    {
        private static void Check(bool value,string text){if(!value)throw new Exception(text);}
        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            string path=Path.Combine(BepInEx.Paths.GameRootPath,"cannon063.txt");File.WriteAllText(path,"Native artillery identity/model/physics, impact and shared point-order fixture. Ordinary missions/remote acceptance separate.\n");
            var definition=InfantryProjectiles.CannonShell;Check(definition!=null&&definition!=InfantryProjectiles.HeavyMortar,"Cannon still shares mortar definition");
            var native=Encyclopedia.i.missiles.First(d=>d.jsonKey=="Shell_155mm_guided");
            var nativeMeshes=native.unitPrefab.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).Where(m=>m!=null).ToArray();
            var meshes=definition.unitPrefab.GetComponentsInChildren<MeshFilter>(true).Select(f=>f.sharedMesh).Where(m=>m!=null).ToArray();
            Check(meshes.Intersect(nativeMeshes).Any()&&!meshes.Any(m=>m.name.Contains("custom mortar bomb")),"Cannon did not retain the native artillery model");
            Check(!definition.unitName.ToLowerInvariant().Contains("mortar")&&Mathf.Abs(definition.mass-15.5f)<.01f,"Artillery metadata invalid");
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[19].unitPrefab,new Vector3(0,y+.1f,0).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Cannon063",1,true,null);unit.HQ.Value=own;UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
            var team=unit.GetComponent<Squad>();team.Initialize();await UniTask.Delay(200);NavigationPolicy.Hold(team);var member=team.Members.First(m=>m.Role==Role.Mortar);var gun=(Gun)member.Weapon;
            Check(F.Get<MissileDefinition>(gun,"guidedProjectile")==definition&&gun.GetFullAmmo()==25&&gun.GetAmmoTotal()==25,"Gun does not use its25 artillery rounds");
            foreach(int index in new[]{19,20})
            {var cg=(Gun)Catalog.Definitions[index].unitPrefab.GetComponent<Squad>().Members.First(m=>m.Role==Role.Mortar).Weapon;Check(cg.info.targetRequirements.maxRange==30000,"Cannon range not30km for type"+index);}
            float savedRange=Plugin.MortarRange.Value;
            try
            {
                Plugin.MortarRange.Value=5000;MortarSettings.Tick();Check(gun.info.targetRequirements.maxRange==30000&&gun.info.muzzleVelocity==650,"Mortar setting overwrote artillery profile");
                var mg=(Gun)Catalog.Definitions[12].unitPrefab.GetComponent<Squad>().Members.First(m=>m.Role==Role.Mortar).Weapon;Check(mg.info.targetRequirements.maxRange==5000,"Mortar no longer respects its separate range");
            }
            finally{Plugin.MortarRange.Value=savedRange;MortarSettings.Tick();}
            var start=F.Get<Transform[]>(gun,"muzzles")[0].position;var far=(start+Vector3.forward*30000).ToGlobalPosition();float longSpeed;Vector3 longAim;
            Check(!MortarTrajectory.Try(gun,far,Vector3.zero,null,out longSpeed,out longAim)&&MortarTrajectory.Problem(gun).Contains("Field Spotter"),"Unobserved artillery point permitted");
            Check(CannonRules.IsLauncher(member)&&member.Secondary.GetFullAmmo()==4,"Missing AT missile station");
            longSpeed=SupportTeams.CannonSpeed;
            Check(MortarBallistics.SolveBranch(far.ToLocalPosition()-start,longSpeed,9.81f,false,out longAim),"30km shell branch unavailable");
            float flight=30000/(longSpeed*new Vector2(longAim.x,longAim.z).magnitude);var end=start+longAim*(longSpeed*flight)+Vector3.down*(.5f*9.81f*flight*flight);
            Check(Vector3.Distance(end,far.ToLocalPosition())<2&&flight<180,"30km trajectory falls short or exceeds shared flight window");
            File.AppendAllText(path,"PASS both gun types30km range,independent mortar setting,unobserved point blocked, 30km reach calculation at "+longSpeed+"m/s,flight="+flight+"s. Full-distance live impact not exercised.\n");
            var targetDefinition=Encyclopedia.i.vehicles.First(d=>!Catalog.Is(d)&&d.jsonKey=="MBT1");
            var target=Spawner.i.SpawnVehicle(targetDefinition.unitPrefab,new Vector3(0,y+.1f+targetDefinition.spawnOffset.y,300).ToGlobalPosition(),Quaternion.identity,Vector3.zero,enemy,"Artillery impact target",1,true,null);target.HQ.Value=enemy;target.rb.isKinematic=true;target.enabled=false;foreach(var t in target.GetComponentsInChildren<Turret>(true))t.enabled=false;
            UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);var report=new TrackingInfo(target);own.trackingDatabase[target.persistentID]=report;report.UpdateInfo(target.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;NativeContacts.Reset();
            float speed;Vector3 aim;Check(MortarTrajectory.Try(gun,target,out speed,out aim)&&speed>=600,"Clear AT shot still uses a low mortar charge: "+MortarTrajectory.Problem(gun));
            string result=MortarOrders.Designate(team,target);Check(MortarOrders.Target(team)==target,"Artillery target rejected: "+result);
            float health=target.GetAllParts().Sum(p=>p.hitPoints),until=Time.time+20,next=0;int beforeTarget=gun.GetAmmoTotal();Missile seen=null;float measured=0;
            while(Time.time<until&&(seen==null||!target.disabled&&target.GetAllParts().Sum(p=>p.hitPoints)>=health-.01f))
            {
                report.UpdateInfo(target.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;
                var shot=UnitRegistry.allUnits.OfType<Missile>().FirstOrDefault(m=>m.owner==unit&&m.definition==definition&&!m.disabled);
                if(shot!=null&&seen==null){seen=shot;measured=shot.rb.velocity.magnitude;}
                MortarFireControl.Tick(team);
                if(Time.time>=next){next=Time.time+3;File.AppendAllText(path,"STATE "+MortarFireControl.Status(team)+" fire="+team.CanFire(gun)+" hold="+team.HoldFire+" motion="+team.WalkingSpeed+" dest="+team.HasDestination+" target="+member.Turret.GetTarget()?.unitName+" health="+target.GetAllParts().Sum(p=>p.hitPoints)+" original="+health+" ammo="+gun.GetAmmoTotal()+" initial="+beforeTarget+"\n");}
                await UniTask.Yield();
            }
            Check(seen!=null&&measured>500,"No actual high-speed native artillery projectile: speed="+measured+" ammo="+gun.GetAmmoTotal()+" status="+MortarFireControl.Status(team));
            Check(target.disabled||target.GetAllParts().Sum(p=>p.hitPoints)<health-.01f,"Artillery projectile did not damage its vehicle target");
            File.AppendAllText(path,"PASS dedicated native artillery model/definition,25-round inventory, clear full-charge AT trajectory, actual flight speed="+measured+"m/s and native vehicle impact damage.\n");
            MortarOrders.Clear(team);team.HoldFire=true;CombatSafety.ReleaseTriggers(team);await UniTask.Delay(200);
            var point=(team.transform.position+Vector3.right*350).ToGlobalPosition();
            var observer=Spawner.i.SpawnVehicle(Catalog.Definitions.First(d=>d.jsonKey==Catalog.Prefix+FieldSpotter.Key).unitPrefab,
                (team.transform.position+Vector3.right*290+Vector3.forward*24).ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Cannon observer",1,true,null);
            observer.HQ.Value=own;
            UnitRegistry.persistentUnitLookup[observer.persistentID]=new PersistentUnit(observer,observer.persistentID);
            var observers=observer.GetComponent<Squad>();observers.Initialize();NavigationPolicy.Hold(observers);
            await UniTask.Delay(900);
            Check(FieldSpotter.Observed(own,null,point),"Independent observer missing from the test area");
            int before=gun.GetAmmoTotal();result=MortarPointFire.Apply(player,MortarPointFire.Encode(unit.persistentID.Id,point));team.HoldFire=false;Check(MortarOrders.PointRounds(team)==3,"Artillery point mission rejected: "+result);
            until=Time.time+22;while(MortarOrders.PointRounds(team)>0&&Time.time<until)await UniTask.Yield();
            Check(MortarOrders.PointRounds(team)==0&&before-gun.GetAmmoTotal()==3,"Artillery point orders no longer count exactly3 actual shots");
            File.AppendAllText(path,"PASS shared three-shell point salvo and finite ammunition; existing mortar definitions/models remain separate.\n");
        }
    }
}
