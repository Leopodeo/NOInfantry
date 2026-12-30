using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Inspection-only fixture, enabled only in the isolated offline host.
    internal static class ChimeraChecks
    {
        private static StreamWriter output;
        private static void Fields(object value,params string[] names)
        {foreach(string name in names){var f=HarmonyLib.AccessTools.Field(value.GetType(),name);output.WriteLine("    "+name+"="+(f==null?"<missing>":f.GetValue(value)));}}
        internal static async UniTask Load()
        {
            await UniTask.WaitUntil(()=>AssetBundle.GetAllLoadedAssetBundles().Any(b=>b.name.IndexOf("aryx",StringComparison.OrdinalIgnoreCase)>=0)).Timeout(TimeSpan.FromSeconds(120));
            HarmonyLib.AccessTools.Method(HarmonyLib.AccessTools.TypeByName("Blueprinter.EncyclopediaAfterLoadPatch"),"Postfix").Invoke(null,new object[]{Encyclopedia.i});
            ChimeraCompatibility.Tick();
        }
        internal static async UniTask Run()
        {
            await Load();
            using(output=new StreamWriter(Path.Combine(BepInEx.Paths.GameRootPath,"chimera-validation.txt")))
            {
                foreach(var d in Encyclopedia.i.aircraft.Where(a=>(a.unitName??"").IndexOf("Chimera",StringComparison.OrdinalIgnoreCase)>=0||Transport.IsIbis(a)))
                {
                    var a=d.unitPrefab.GetComponent<Aircraft>();output.WriteLine("AIRCRAFT "+d.unitName+" key="+d.jsonKey);
                    foreach(var h in a.weaponManager.hardpointSets)output.WriteLine("SET "+h.name+" cargo="+h.weaponOptions.Count(m=>m!=null&&(m.Cargo||m.Troops)));
                    foreach(var n in a.GetComponentsInChildren<Transform>(true).Where(n=>new[]{"floor","ramp","door","cargo","troop","soldier","pilot"}.Any(k=>n.name.IndexOf(k,StringComparison.OrdinalIgnoreCase)>=0)))
                    {var f=n.GetComponent<MeshFilter>();output.WriteLine(n.name+" pos="+a.transform.InverseTransformPoint(n.position)+" mesh="+(f==null?"none":f.sharedMesh.bounds.ToString())+" components="+string.Join(",",n.GetComponents<Component>().Select(c=>c==null?"null":c.GetType().Name)));}
                }
                foreach(var d in Encyclopedia.i.vehicles)
                {
                    var guns=d.unitPrefab.GetComponentsInChildren<Gun>(true);
                    if(guns.Length==0||Catalog.Is(d))continue;
                    output.WriteLine("VEHICLE "+d.unitName+" key="+d.jsonKey);
                    foreach(var g in guns){output.WriteLine("  GUN "+g.name+" info="+g.info.weaponName);Fields(g,"guidedProjectile","muzzleVelocity","aimHigh","bulletSelfDestruct","proximityTimer");Fields(g.info,"muzzleVelocity","dragCoef","gravMult","overHorizon","massPerRound","blastDamage","weaponPrefab");}
                }
                foreach(var m in Resources.FindObjectsOfTypeAll<MissileDefinition>().Where(m=>m.unitPrefab!=null))
                {
                    output.WriteLine("PROJECTILE "+m.jsonKey+" name="+m.unitName);
                    var p=m.unitPrefab.GetComponent<Missile>();if(p==null)continue;
                    Fields(p,"seekerMode","mass","finArea","uprightPreference","supersonicDrag","torque","gLimit","maxTurnRate","warhead","blastYield","pierceDamage","hitpoints");
                }
                foreach(var mount in Encyclopedia.i.weaponMounts.Where(m=>m.Troops&&m.prefab!=null))
                {
                    output.WriteLine("TROOP MOUNT "+mount.name);
                    foreach(var renderer in mount.prefab.GetComponentsInChildren<Renderer>(true))output.WriteLine("  RENDERER "+renderer.name+" "+renderer.GetType().Name+" parent="+renderer.transform.parent.name);
                }
            }
        }
    }
}
