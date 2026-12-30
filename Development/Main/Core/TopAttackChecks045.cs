using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class TopAttackChecks045
    {
        private static Unit targetUnit;private static Vector3 contactNormal;private static bool contact;
        private static Missile active;private static Vector3 normal,impact;private static bool detonated;
        private static void Record(string s){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"top045.txt"),s+"\n");Plugin.Log.LogInfo("TOP045 "+s);}
        private static void Detonate(Missile __instance,Vector3 __0){if(__instance==active){normal=__0;impact=__instance.transform.position;detonated=true;}}
        private static void Contact(Missile __instance,IDamageable __0,Vector3 __1,Vector3 __2){if(__instance==active&&__0 is UnitPart p&&p.parentUnit==targetUnit){contact=true;contactNormal=__2;Record("Native armor contact part="+p.name+" point="+__1+" normal="+__2);}}
        private static void Check(bool ok,string s){if(!ok)throw new Exception(s);}
        private static float HP(Unit s)=>s.GetAllParts().Where(p=>p!=null).Sum(p=>Mathf.Max(0,p.hitPoints));
        private static void Observe(FactionHQ own,Unit target){var r=new TrackingInfo(target);r.UpdateInfo(target.transform.position.ToGlobalPosition());r.lastSpottedTime=Time.timeSinceLevelLoad;own.trackingDatabase[target.persistentID]=r;}
        internal static async UniTask Run(FactionHQ own,FactionHQ enemy,float y)
        {
            LightAttackGuidance.Trace=true;LightAttackGuidance.NativeTrial=Environment.GetCommandLineArgs().Contains("--infantry-top-native");
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"top045.txt"),"Actual native projectile contact and damage.\n");
            var owner=Spawner.i.SpawnVehicle(Catalog.Definitions[10].unitPrefab,new Vector3(-350,y+.1f,-350).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Top045 shooter",1,true,null);owner.HQ.Value=own;var squad=owner.GetComponent<Squad>();squad.enabled=false;foreach(var g in squad.GetComponentsInChildren<Weapon>(true)){g.Safety=true;g.enabled=false;}foreach(var t in squad.GetComponentsInChildren<Turret>(true))t.enabled=false;foreach(var d in squad.GetComponentsInChildren<TargetDetector>(true))d.enabled=false;
            var definition=Encyclopedia.i.vehicles.First(d=>d.unitName.IndexOf("Linebreaker",StringComparison.OrdinalIgnoreCase)>=0);
            var probe=new Harmony("NOInfantry.Top045Fixture");probe.Patch(AccessTools.Method(typeof(Missile),"Detonate"),prefix:new HarmonyMethod(typeof(TopAttackChecks045),nameof(Detonate)));
            probe.Patch(AccessTools.Method(typeof(Missile),"PenetrateObject"),prefix:new HarmonyMethod(typeof(TopAttackChecks045),nameof(Contact)));
            bool success=true;try
            {
                int shot=0;var tank=Encyclopedia.i.vehicles.Where(d=>d.armorTier>=6&&d.mass>10000).OrderByDescending(d=>d.armorTier).First();
                foreach(float distance in new[]{70f,120f,160f,220f,350f,850f,-350f,400f,-600f})
                {
                    bool moving=distance<0;float range=Mathf.Abs(distance);
                    var selected=shot++>=7?tank:definition;Record("TARGET "+selected.unitName+" armor="+selected.armorTier);var target=Spawner.i.SpawnVehicle(selected.unitPrefab,new Vector3(-350,y+.1f,-350+range).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Top045 native target",1,true,null);target.HQ.Value=enemy;targetUnit=target;contact=false;contactNormal=Vector3.zero;target.enabled=false;UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
                    foreach(var p in target.GetAllParts())if(p?.rb!=null){p.rb.isKinematic=true;p.rb.useGravity=false;}
                    foreach(var t in target.GetComponentsInChildren<Turret>(true))t.enabled=false;foreach(var d in target.GetComponentsInChildren<TargetDetector>(true))d.enabled=false;foreach(var w in target.GetComponentsInChildren<Weapon>(true))w.enabled=false;
                    if(moving){target.rb.isKinematic=false;target.rb.useGravity=false;target.rb.constraints=RigidbodyConstraints.FreezeRotation|RigidbodyConstraints.FreezePositionY;target.rb.velocity=Vector3.right*6f;}
                    Observe(own,target);float hp=HP(target);detonated=false;normal=Vector3.zero;impact=Vector3.zero;
                    var at=owner.transform.position+Vector3.up*1.65f;var aim=Quaternion.LookRotation(RocketFireControl.TargetPoint(target)-at);
                    active=Spawner.i.SpawnMissile(LightGuidedLauncher.Projectile,at,aim,aim*new Vector3(0,3f,35f),target,owner);
                    Check(active!=null,"Native projectile did not spawn");var factors=F.Get<PIDFactors>(active,"PIDFactors");var pid=F.Get<PID2D>(active,"pid");Record("CONTROL torque="+F.Get<float>(active,"torque")+" factors="+factors.P+"/"+factors.I+"/"+factors.D+" pidP="+F.Get<float>(pid,"pFactor")+" limit="+F.Get<float>(pid,"pLimit"));Record("Aim anchor="+F.Get<Transform>(active.GetComponent<OpticalSeeker>(),"targetTransform").position+" COM="+target.rb.worldCenterOfMass);float apex=0,vy=0,next=0;float until=Time.time+20;
                    while(active!=null&&!detonated&&Time.time<until)
                    {Observe(own,target);if(Time.time>next){next=Time.time+.2f;Record("FLIGHT range="+range+" pos="+active.transform.position+" vel="+active.rb.velocity+" forward="+active.transform.forward+" plan="+LightAttackGuidance.Debug(active.GetComponent<OpticalSeeker>())+" aim="+F.Get<GlobalPosition>(active,"aimPoint").ToLocalPosition());}apex=Mathf.Max(apex,active.transform.position.y-y);if(Vector3.Distance(active.transform.position,target.transform.position)<25)vy=Mathf.Min(vy,active.rb.velocity.y);await UniTask.Yield();}
                    Record("Range="+range+" moving="+moving+" detonated="+detonated+" normal="+normal+" impact="+impact+" apex="+apex+" terminal_y="+vy+" hp="+hp+" -> "+HP(target));
                    bool hit=contact&&HP(target)<hp;bool roof=range<120||contactNormal.y>.9f;Record("Actual contact="+contact+" roof="+roof+" normal="+contactNormal);success&=hit&&roof;
                    UnityEngine.Object.Destroy(target.gameObject);if(active!=null)UnityEngine.Object.Destroy(active.gameObject);active=null;await UniTask.Delay(200);
                }
                Check(success,"Native contact/range profile has failures; inspect per-shot evidence");
                Record("PASS native close direct, medium/long/moving roof-contact and actual damage.");
            }
            finally{probe.UnpatchSelf();}
        }
    }
}
