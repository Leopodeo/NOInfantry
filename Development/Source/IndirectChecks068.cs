using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;
namespace NOInfantry.Squads
{
    internal static class IndirectChecks068
    {
        private static string path;private static void Check(bool ok,string text){if(!ok)throw new Exception("IF068: "+text);}
        private static void Record(string s){File.AppendAllText(path,s+"\n");Plugin.Log.LogInfo("IF068 "+s);}
        internal static Squad Spawn(int type,Vector3 at,FactionHQ own)
        {var u=Spawner.i.SpawnVehicle(Catalog.Definitions[type].unitPrefab,at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Indirect068",1,true,null);u.HQ.Value=own;UnitRegistry.persistentUnitLookup[u.persistentID]=new PersistentUnit(u,u.persistentID);var s=u.GetComponent<Squad>();s.Initialize();NavigationPolicy.Hold(s);s.HoldFire=true;foreach(var m in s.Members){if(m.Role!=Role.Mortar&&m.Weapon is Gun g){F.Set(g,"bulletsLoaded",0);F.Set(g,"magazines",0);g.ammo=0;}if(m.Secondary!=null)ShortAT.Restore(m.Secondary,0);}return s;}
        internal static Unit Target(Vector3 at,FactionHQ enemy)
        {var d=Encyclopedia.i.vehicles.First(x=>x.unitName.Contains("Linebreaker"));var u=Spawner.i.SpawnVehicle(d.unitPrefab,at.ToGlobalPosition(),Quaternion.identity,Vector3.zero,enemy,"Indirect test target",1,true,null);u.HQ.Value=enemy;u.enabled=false;foreach(var p in u.GetAllParts())if(p?.rb!=null){p.rb.isKinematic=true;p.rb.useGravity=false;}foreach(var t in u.GetComponentsInChildren<Turret>(true))t.enabled=false;foreach(var w in u.GetComponentsInChildren<Weapon>(true)){w.enabled=false;w.Safety=true;w.ammo=0;w.Rearmable=false;if(w is Gun g){F.Set(g,"bulletsLoaded",0);F.Set(g,"magazines",0);}}UnitRegistry.persistentUnitLookup[u.persistentID]=new PersistentUnit(u,u.persistentID);return u;}
        internal static void Observe(FactionHQ hq,Unit u){var t=new TrackingInfo(u);hq.trackingDatabase[u.persistentID]=t;t.UpdateInfo(u.transform.position.ToGlobalPosition());t.lastSpottedTime=Time.timeSinceLevelLoad;NativeContacts.Reset();}
        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            path=Path.Combine(BepInEx.Paths.GameRootPath,"indirect068.txt");File.WriteAllText(path,"Native shared queue/deconfliction/cancellation and both-map marker lifecycle. Ordinary/remote acceptance separate.\n");
            var teams=Enumerable.Range(0,5).Select(i=>Spawn(12,new Vector3((i-2)*45,y+.1f,0),own)).ToArray();var targets=Enumerable.Range(0,5).Select(i=>Target(new Vector3((i-2)*65,y+.1f,650),enemy)).ToArray();foreach(var t in targets){foreach(var p in t.GetAllParts())p.hitPoints=100000;Observe(own,t);}await UniTask.Delay(250);
            var native=DynamicMap.i;F.Set(native,"HQ",own);var selection=F.Get<List<MapIcon>>(native,"selectedIcons");selection.Clear();foreach(var s in teams){if(!native.TryGetOrAddIcon(s.Vehicle,out var icon)||icon==null)throw new InvalidOperationException("The selected squad has no map icon.");selection.Add(icon);}
            Check(player.Aircraft==null&&IndirectMapInput.Selection(native).Length==5,"Native unspawned selection did not find5crews");
            foreach(var t in targets)Check(IndirectMapInput.Dispatch(native,t.transform.position.ToGlobalPosition(),t.persistentID.Id),"Native dispatch failed");
            Check(IndirectFire.Visible(own).Count()==5,"Enemy clicks replaced earlier queued targets");
            var image=F.Get<GameObject>(native,"mapImage");var before=F.Get<Dictionary<Unit,UnitMapIcon>>(native,"iconLookup").Count;IndirectMapMarkers.Refresh(native);Check(image.GetComponentsInChildren<TMPro.TMP_Text>(true).Count(t=>t.name=="Infantry strike indicator"&&t.gameObject.activeSelf)==5,"Native strike indicators missing");Check(F.Get<Dictionary<Unit,UnitMapIcon>>(native,"iconLookup").Count==before,"Indicators corrupted native icon lookup");
            var area=(teams[0].transform.position+new Vector3(-300,0,500)).ToGlobalPosition();IndirectMapInput.Dispatch(native,area,0);Check(IndirectFire.Visible(own).Count()==6,"Point not queued");IndirectMapInput.Dispatch(native,area,0);Check(IndirectFire.Visible(own).Count()==5,"Repeat point click did not cancel");
            var f7=UnityEngine.Object.FindObjectOfType<SquadCommandUI>()??new GameObject("IF068 F7").AddComponent<SquadCommandUI>();SquadCommandUI.Toggle();var selected=F.Get<HashSet<uint>>(f7,"selected");selected.UnionWith(teams.Select(s=>s.Vehicle.persistentID.Id));AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            var target=targets[4];AccessTools.Method(typeof(SquadCommandUI),"MapClick").Invoke(f7,new object[]{target.transform.position.ToGlobalPosition(),2,target.persistentID.Id});Check(IndirectFire.Visible(own).Count()==4,"F7 did not cancel native-map target");AccessTools.Method(typeof(SquadCommandUI),"MapClick").Invoke(f7,new object[]{target.transform.position.ToGlobalPosition(),2,target.persistentID.Id});Check(IndirectFire.Visible(own).Count()==5,"F7 did not enqueue target");
            Record("PASS unspawned native5crew selection,target queue,point toggle,F7shared target toggle and owned indicators preserving native icons.");
            foreach(var s in teams)s.HoldFire=false;float until=Time.time+60;bool coverage=false,multiple=false;var owners=new Dictionary<uint,HashSet<uint>>();
            while(Time.time<until&&IndirectFire.Visible(own).Any())
            {
                foreach(var t in targets)Observe(own,t);foreach(var s in teams)MortarFireControl.Tick(s);
                var rows=IndirectFire.Visible(own).ToArray();if(rows.Length==5&&rows.All(m=>m.Fired>=1))coverage=true;
                foreach(var m in rows){Check(MortarSalvos.Count(own,m.Target)<=3,"More than3shells in flight at a vehicle");if(m.Flights.Count>1)multiple=true;foreach(var f in m.Flights.Where(f=>f!=null&&f.owner!=null)){uint id=f.owner.persistentID.Id;if(!owners.ContainsKey(id))owners[id]=new HashSet<uint>();owners[id].Add(m.TargetId);}}
                await UniTask.Yield();
            }
            Check(coverage&&multiple,"No full convoy coverage or concurrent shells at a target");Check(!IndirectFire.Visible(own).Any(),"Completed queues/indicators did not expire");
            IndirectMapMarkers.Refresh(native);AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            Check(!image.GetComponentsInChildren<TMPro.TMP_Text>(true).Any(t=>t.name=="Infantry strike indicator"&&t.gameObject.activeSelf),"Completed native strike marker remained visible");
            Record("PASS actual5crew/5target salvos,coverage-first scheduling,concurrent live shells,three-in-flight limit,natural completion/native andF7marker cleanup. Cross-target crews="+owners.Count(p=>p.Value.Count>1));// One crew must also switch targets without waiting for the old impact.
            foreach(var s in teams)s.HoldFire=true;
            var single=teams[0];var pair=new[]{Target(new Vector3(-500,y+.1f,700),enemy),Target(new Vector3(500,y+.1f,700),enemy)};
            await UniTask.Delay(150);foreach(var t in pair){foreach(var part in t.GetAllParts())part.hitPoints=100000;Observe(own,t);string request=IndirectFire.Apply(player,IndirectFire.Encode(new[]{single},t.transform.position.ToGlobalPosition(),t.persistentID.Id));Record("Single crew order: "+request);Check(request.Contains("queued"),"Single crew queue rejected: "+request);}
            single.HoldFire=false;until=Time.time+35;bool overlap=false;
            while(IndirectFire.Visible(own).Any()&&Time.time<until){foreach(var t in pair)Observe(own,t);MortarFireControl.Tick(single);if(IndirectFire.Visible(own).Count(m=>m.Flights.Any(r=>r!=null&&!r.disabled))>=2)overlap=true;await UniTask.Yield();}
            Record("Single result overlap="+overlap+" status="+MortarFireControl.Status(single)+" mode="+single.Mode+" move="+single.HasDestination+" dug="+single.DugIn+" canFire="+single.CanFire(single.Members.First(m=>m.Role==Role.Mortar).Weapon)+" missions="+string.Join(";",IndirectFire.Visible(own).Select(m=>m.TargetId+" remain="+m.Remaining+" fired="+m.Fired+" flights="+m.ActiveFlights)));
            Check(overlap&&!IndirectFire.Visible(own).Any(),"Single crew did not service concurrent targets/complete");
            selected.Clear();selected.Add(single.Vehicle.persistentID.Id);area=(single.transform.position+new Vector3(-300,0,500)).ToGlobalPosition();
            AccessTools.Method(typeof(SquadCommandUI),"MapClick").Invoke(f7,new object[]{area,2,0u});Check(IndirectFire.Visible(own).Count()==1,"F7 area mission not queued");until=Time.time+30;
            while(IndirectFire.Visible(own).Any()&&Time.time<until){MortarFireControl.Tick(single);await UniTask.Yield();}
            Check(!IndirectFire.Visible(own).Any(),"Area salvo did not complete");AccessTools.Method(typeof(SquadCommandUI),"Refresh").Invoke(f7,null);
            var view=F.Get<CommandMapView>(f7,"commandMap");Check(!view.GetComponentsInChildren<TMPro.TMP_Text>(true).Any(t=>t.gameObject.activeInHierarchy&&t.text.StartsWith("FIRE")),"Stale F7 area marker survived completion");
            Record("PASS one crew simultaneously servicing2targets and actual F7area salvo/stale-point indicator cleanup.");
            SquadCommandUI.CloseMenu();
        }
    }
    internal static class ArtilleryChecks068
    {
        internal sealed class Shot{internal Missile Round;internal GlobalPosition Origin;internal Vector3 Velocity;internal float At;}
        internal static readonly List<Shot> Shots=new List<Shot>();
        private static void Check(bool ok,string s){if(!ok)throw new Exception("Artillery068: "+s);}
        internal static async UniTask Run(FactionHQ own,FactionHQ enemy,float y)
        {
            string path=Path.Combine(BepInEx.Paths.GameRootPath,"artillery068.txt");File.WriteAllText(path,"Isolated cannon only: barrel-tip launch,actual ballistic path/nose orientation and native impacts at300/1500/3000/10000m.\n");
            var team=IndirectChecks068.Spawn(19,new Vector3(0,y+.1f,0),own);await UniTask.Delay(250);var m=team.Members.First(x=>x.Role==Role.Mortar);var gun=(Gun)m.Weapon;
            foreach(float range in new[]{300f,1500f,3000f,10000f})
            {
                var target=IndirectChecks068.Target(new Vector3(0,y+.1f,range),enemy);IndirectChecks068.Observe(own,target);float hp=target.GetAllParts().Sum(p=>p.hitPoints);Shots.Clear();team.HoldFire=false;string result=MortarOrders.Designate(team,target);Check(MortarOrders.Target(team)==target,result);
                float until=Time.time+35,maxError=0,maxAngle=0;string worst="";bool seen=false;
                while(Time.time<until&&!target.disabled&&target.GetAllParts().Sum(p=>p.hitPoints)>=hp)
                {
                    IndirectChecks068.Observe(own,target);MortarFireControl.Tick(team);
                    foreach(var s in Shots.Where(s=>s.Round!=null&&!s.Round.disabled))
                    {seen=true;float dt=Time.fixedTime-s.At;if(dt<.06f)continue;var expected=s.Origin.ToLocalPosition()+s.Velocity*dt+Physics.gravity*(.5f*dt*(dt+3*Time.fixedDeltaTime));float error=Vector3.Distance(expected,s.Round.rb.position);if(error>maxError){maxError=error;worst=" delta="+(s.Round.rb.position-expected)+" t="+dt+" step="+Time.fixedDeltaTime+" scale="+Time.timeScale+" measuredG="+((s.Round.rb.velocity.y-s.Velocity.y)/dt);}maxAngle=Mathf.Max(maxAngle,Vector3.Angle(s.Round.transform.forward,s.Round.rb.velocity));}
                    await UniTask.Yield();
                }
                team.HoldFire=true;CombatSafety.ReleaseTriggers(team);MortarOrders.Clear(team);
                File.AppendAllText(path,"range="+range+" seen="+seen+" samples="+Shots.Count+" pathError="+maxError+" noseError="+maxAngle+worst+" damaged="+(target.disabled||target.GetAllParts().Sum(p=>p.hitPoints)<hp)+"\n");
                Check(seen&&(target.disabled||target.GetAllParts().Sum(p=>p.hitPoints)<hp),"Cannon alone failed actual impact at"+range+"m");Check(maxError<.4f&&maxAngle<5,"Actual shell flight/pose diverges from solver at"+range+"m");
                foreach(var s in Shots.Where(s=>s.Round!=null&&!s.Round.disabled))NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(s.Round.gameObject);
                await UniTask.Delay(100);
            }
            File.AppendAllText(path,"PASS isolated cannon native impacts,barrel-tip source,physical gravity path and velocity-aligned shell at all4ranges.\n");
        }
        [HarmonyPatch(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)})]
        private static class Trace
        {
            private static readonly bool enabled=Environment.GetCommandLineArgs().Contains("--infantry-artillery068");
            private static void Postfix(Missile __result,Vector3 __1,Vector3 __3,Unit __5)
            {
                if(!enabled||__result==null||__result.definition!=InfantryProjectiles.CannonShell)return;
                var s=__5.GetComponent<Squad>();var m=s.Members.First(x=>x.Role==Role.Mortar);var tip=m.Part.transform.TransformPoint(new Vector3(0,.9f,.75f))+__3.normalized*1.9f;
                Check(Vector3.Distance(tip,__1)<.02f,"Shot did not leave actual barrel tip");Shots.Add(new Shot{Round=__result,Origin=__1.ToGlobalPosition(),Velocity=__3,At=Time.fixedTime});
            }
        }
    }
}
