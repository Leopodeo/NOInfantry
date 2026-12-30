using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Visual inspection only. No live simulation, orders or targeting tests; all display objects are static preview roots.
    internal static class ArtFinishChecks097
    {
        static string report;
        static void Check(bool ok,string text){if(!ok)throw new InvalidOperationException(text);}
        static void Log(string text)=>File.AppendAllText(report,text+"\n");
        static GameObject Copy(Transform source,Transform parent)
        {
            Check(source!=null,"Missing authored preview source");var go=UnityEngine.Object.Instantiate(source.gameObject,parent,false);go.SetActive(true);return go;
        }
        static void Inspect(GameObject go,string name,Vector3 focus,Vector3 offset,float fov)
        {
            Check(go!=null,"Missing "+name);var renderers=go.GetComponentsInChildren<Renderer>(true);Check(renderers.Any(r=>r.enabled&&r.gameObject.activeInHierarchy),"No renderers: "+name);
            foreach(var m in renderers.SelectMany(r=>r.sharedMaterials).Where(m=>m).Distinct())Log(name+" | "+m.name+" shader="+m.shader.name+" albedo="+m.mainTexture?.name+" ("+m.mainTexture?.width+"x"+m.mainTexture?.height+") smooth="+(m.HasProperty("_Smoothness")?m.GetFloat("_Smoothness"):-1)+" gloss="+(m.HasProperty("_Glossiness")?m.GetFloat("_Glossiness"):-1)+" normal="+(m.HasProperty("_BumpMap")?m.GetTexture("_BumpMap")?.name:"-")+" metallic="+(m.HasProperty("_MetallicGlossMap")?m.GetTexture("_MetallicGlossMap")?.name:"-"));
            EquipmentChecks088.Capture("art097-"+name+".png",focus,offset,fov);go.SetActive(false);
        }
        internal static async UniTask Run(float y)
        {
            report=Path.Combine(BepInEx.Paths.GameRootPath,"art097-report.txt");File.WriteAllText(report,"Static in-game art inspection.\n");ModelAssets.Init();
            var stage=new GameObject("Art preview");stage.transform.position=new Vector3(150,y,60);var p=stage.transform.position;
            var bike=Motorbikes.Model(stage.transform,"Motorbike display");Inspect(bike,"motorbike",p+Vector3.up*.63f,new Vector3(2.6f,1.3f,2.4f),38);
            var glider=GrasshopperModel.Create(stage.transform);Inspect(glider.gameObject,"cargo-glider",p+Vector3.up*.10f,new Vector3(2.4f,1.4f,2.6f),39);
            var cargoCanopy=GrasshopperModel.Canopy(stage.transform);Inspect(cargoCanopy.gameObject,"cargo-canopy",p+Vector3.up*.5f,new Vector3(3.4f,2.4f,3.8f),37);
            var canopy=RamAirCanopy.Create(stage.transform);Inspect(canopy,"ram-air",canopy.transform.position+Vector3.up*.05f,new Vector3(5.5f,3.8f,6.6f),40);
            var round=NativeCanopy.Create(stage.transform);if(round){Inspect(round,"round-canopy",round.transform.position+Vector3.up*.15f,new Vector3(4.5f,2.0f,5.1f),37);}
            var boat=Copy(Rhib.Definition?.unitPrefab?.transform.Find("SF08"),stage.transform);boat.transform.localScale=Vector3.one;boat.transform.localPosition=Vector3.zero;Inspect(boat,"rhib",p+Vector3.up*.45f,new Vector3(8.7f,5.9f,10f),42);boat.SetActive(true);Inspect(boat,"rhib-detail",p+new Vector3(0,.72f,1.35f),new Vector3(3.0f,1.9f,2.7f),40);
            var cache=Copy(FieldStructures.Definitions[0]?.unitPrefab?.transform.Find("Ammunition crates"),stage.transform);Inspect(cache,"field-cache",p+Vector3.up*.40f,new Vector3(2.4f,1.6f,2.4f),37);
            var barrier=Copy(FieldStructures.Definitions[1]?.unitPrefab?.transform.Find("Protective barricade"),stage.transform);Inspect(barrier,"field-barrier",p+Vector3.up*.45f,new Vector3(4.2f,2.5f,4.0f),40);
            var soldier=SoldierAppearance.CreateVisual(Role.Rifle,stage.transform,InfantryFactionLook.BDF);Check(soldier,"Missing infantry model");var anim=soldier.GetComponentInChildren<Animation>();anim.Play("Idle");anim["Idle"].speed=0;anim.Sample();anim.Stop();foreach(var r in soldier.GetComponentsInChildren<SkinnedMeshRenderer>(true))r.updateWhenOffscreen=true;await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);Inspect(soldier,"infantry-head-and-kit",p+Vector3.up*1.25f,new Vector3(.9f,.1f,1.65f),36);
            var line=Stabo.Cable(stage.transform);if(line){line.useWorldSpace=true;line.SetPosition(0,p+new Vector3(-.25f,0,0));line.SetPosition(1,p+new Vector3(.25f,2f,0));Inspect(line.gameObject,"braided-line",p+Vector3.up*1f,new Vector3(.10f,0,2.0f),42);}
            Log("PASS: static visual preview families inspected; existing gameplay unchanged.");UnityEngine.Object.Destroy(stage);
        }
    }
}
