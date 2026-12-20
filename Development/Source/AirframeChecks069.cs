using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class AirframeChecks069
    {
        private static string path;private static void Record(string s){File.AppendAllText(path,s+"\n");Plugin.Log.LogInfo("AIRFRAME069 "+s);}
        internal static async UniTask Run(FactionHQ own,float y)
        {
            path=Path.Combine(BepInEx.Paths.GameRootPath,"airframe069.txt");File.WriteAllText(path,"Native dynamic Tarantula payload/joint diagnostic; no frozen aircraft rigidbodies or modified joint strength.\n");
            var d=Encyclopedia.i.aircraft.First(a=>a.unitName.Contains("Tarantula"));var prefab=d.unitPrefab.GetComponent<Aircraft>();
            foreach(var set in prefab.weaponManager.hardpointSets)foreach(var hp in set.hardpoints)if(set.weaponOptions.Any(m=>m!=null&&m.Cargo))Record("ANCHOR "+set.name+" part="+hp.part.name+" body="+hp.part.rb?.name+" mass="+hp.part.mass);
            foreach(var p in prefab.GetAllParts().Where(p=>p!=null))Record("PREFAB PART "+p.name+" mass="+p.mass+" rb="+p.rb?.name+" joint="+string.Join(",",p.GetComponents<Joint>().Select(j=>j.GetType().Name+"->"+j.connectedBody?.name+" force="+j.breakForce)));
            var planes=new List<Aircraft>();var original=new Dictionary<Aircraft,float>();var baseCockpit=new Dictionary<Aircraft,float>();var nativeCenters=new Dictionary<Aircraft,Vector3>();
            var rows=new[]{new[]{-1,0},new[]{6,6},new[]{21,4},new[]{19,8}};
            for(int k=0;k<rows.Length;k++)
            {
                int type=rows[k][0],count=rows[k][1],used=0;var loadout=new Loadout();
                foreach(var set in prefab.weaponManager.hardpointSets){var mount=used<count&&type>=0&&CargoConfiguration.Extra(set)&&set.weaponOptions.Contains(Catalog.CargoMounts[type])?Catalog.CargoMounts[type]:null;loadout.WeaponSlots().Add(mount);if(mount!=null)used++;}
                if(used!=count)throw new Exception("Missing requested loadout slots");
                var a=Spawner.i.SpawnAircraft(null,d.unitPrefab,loadout,1,default(LiveryKey),new Vector3((k-1.5f)*250,y+1400,0).ToGlobalPosition(),Quaternion.identity,Vector3.forward*65,null,null,"Dynamic Tarantula "+type,1,1);a.HQ.Value=own;UnitRegistry.persistentUnitLookup[a.persistentID]=new PersistentUnit(a,a.persistentID);planes.Add(a);original[a]=Time.time;baseCockpit[a]=prefab.cockpit.mass;
                await UniTask.Delay(120);nativeCenters[a]=a.cockpit.rb.centerOfMass;
                foreach(var p in a.GetAllParts().Where(p=>p!=null))Record("RUNTIME PART "+p.name+" mass="+p.mass+" rb="+p.rb?.name+" root="+(p.rb==a.rb));
                Record("FLOOR MASS "+PayloadStructure.For(a).mass+" inertia="+PayloadStructure.For(a).rb.inertiaTensor+" solver="+a.rb.solverIterations+"/"+a.rb.solverVelocityIterations);
                foreach(var j in a.GetComponentsInChildren<Joint>(true))Record("JOINT "+j.name+"->"+j.connectedBody?.name+" F="+j.breakForce+" T="+j.breakTorque);
                Record("RECEIVER part="+PayloadStructure.For(a).name+" body="+PayloadStructure.For(a).rb?.name+" root="+(PayloadStructure.For(a).rb==a.rb));
                Record("SPAWN type="+type+" count="+Transport.Fresh(a).Length+" cockpit="+a.cockpit.name+" mass="+a.cockpit.rb.mass+" COM="+a.cockpit.rb.centerOfMass+" aircraftRB="+a.rb.name);
                foreach(var c in Transport.Fresh(a))Record("CARGO "+c.definition.unitName+" attached="+F.Get<UnitPart>(c,"attachedPart")?.name+" mass="+c.GetMass()+" RBs="+c.GetComponentsInChildren<Rigidbody>(true).Length);
            }
            foreach(var a in planes){if(Mathf.Abs(a.cockpit.mass-baseCockpit[a])>.1f)throw new Exception("Passenger weight remains on cockpit");foreach(var cargo in Transport.Fresh(a))if(F.Get<UnitPart>(cargo,"attachedPart")!=PayloadStructure.For(a))throw new Exception("Fresh manifest not on native floor");}
            float until=Time.time+24,next=0,started=Time.time;bool detached=false;
            while(Time.time<until)
            {
                // Repeatable manoeuvre stress load on the real main body. Native
                // connected parts/joints must transmit it; nothing is frozen.
                float age=Time.time-started;if(age>3&&age<20)foreach(var a in planes)a.rb.AddForce((Vector3.up*2.5f+Vector3.right*(Mathf.Sin(age*1.5f)*1.2f))*9.81f*Time.deltaTime/Time.fixedDeltaTime,ForceMode.Acceleration);
                if(Time.time>=next){next=Time.time+2;for(int k=0;k<planes.Count;k++){var a=planes[k];Record("FLIGHT k="+k+" t="+(Time.time-original[a])+" detached="+a.cockpit.IsDetached()+" HP="+a.cockpit.hitPoints+" cockpitMass="+a.cockpit.rb.mass+" COM="+a.cockpit.rb.centerOfMass+" v="+a.rb.velocity.magnitude+" angular="+a.rb.angularVelocity.magnitude);if(a.cockpit.IsDetached())detached=true;}}
                await UniTask.Yield();
            }
            foreach(var a in planes)
            {if(Mathf.Abs(a.cockpit.rb.mass-baseCockpit[a])>.1f)throw new Exception("Cockpit mass changed during flight");if(Vector3.Distance(a.cockpit.rb.centerOfMass,nativeCenters[a])>.01f)throw new Exception("Infantry displaced cockpitCOM");}
            if(detached)throw new Exception("Dynamic loaded Tarantula cockpit detached; see airframe069.txt");Record("PASS dynamic native empty/48standard/48engineer/48gun-crew loaded manoeuvre flight,cockpit mass/COM isolation without cockpit separation; no frozen bodies or changed joint strength.");
            var control=planes[0];var receiver=PayloadStructure.For(control);float emptyMass=receiver.mass;int originalSolver=control.rb.solverIterations;float cockpitMass=control.cockpit.mass;var recovered=new List<Squad>();
            for(int i=0;i<6;i++)
            {
                var u=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,control.transform.position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,own,"Payload recovery "+i,1,true,null);u.HQ.Value=own;UnitRegistry.persistentUnitLookup[u.persistentID]=new PersistentUnit(u,u.persistentID);var team=u.GetComponent<Squad>();team.Initialize();team.SetMode(SquadMode.Carried,control.persistentID.Id,i*8);recovered.Add(team);
            }
            Transport.UpdateMasses();float expected=48*95f;
            if(Mathf.Abs(receiver.mass-emptyMass-expected)>.2f||control.cockpit.mass!=cockpitMass)throw new Exception("Recovered48passenger mass not on main structure");
            for(int i=0;i<10;i++)Transport.UpdateMasses();if(Mathf.Abs(receiver.mass-emptyMass-expected)>.2f)throw new Exception("Repeated maintenance accumulated payload weight");
            foreach(var s in recovered)s.SetMode(SquadMode.Ground,0,0);Transport.UpdateMasses();
            if(Mathf.Abs(receiver.mass-emptyMass)>.2f||control.cockpit.mass!=cockpitMass||control.rb.solverIterations!=originalSolver)throw new Exception("Empty aircraft did not restore payload/solver baseline");
            Record("PASS recovered48passengers add4560kg exactly once to main structure; cockpit unchanged; unload restores mass and native solver settings.");
        }
    }
}
