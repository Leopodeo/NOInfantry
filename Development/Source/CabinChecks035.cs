using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class CabinChecks035
    {
        internal static async UniTask Run(Aircraft a)
        {
            await UniTask.Delay(900);
            Report(a,"start");
            Snapshot(a,"starboard",new Vector3(34,-1,6));
            Snapshot(a,"port",new Vector3(-35,-4,12));
            Snapshot(a,"below",new Vector3(15,-32,7));
            for(int i=0;i<60;i++)
            {
                RepairChecks.MoveAircraft(a,a.transform.forward*1.1f);
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            }
            Snapshot(a,"after",new Vector3(42,-3,9));
            Snapshot(a,"distant",new Vector3(184,-6,32));
            Report(a,"after");
            if(Environment.GetCommandLineArgs().Contains("--infantry-bay035"))
            {
                var rifle=Catalog.Definitions[Array.FindIndex(Catalog.Specs,s=>s.Key=="RIFLE_SQUAD")];
                var ordinary=Encyclopedia.i.vehicles.Single(d=>d.jsonKey=="Truck2-MRAP");
                await CheckBay(a,rifle,true);
                await CheckBay(a,ordinary,false);
            }
        }

        // Exercise the alternate stock 0.35 container path, including an
        // ordinary vehicle control. Do not edit the live loadout or any prefab.
        static async UniTask CheckBay(Aircraft a,UnitDefinition definition,bool infantry)
        {
            var root=new GameObject("0.35 native bay fixture");
            root.transform.SetParent(a.transform,false);
            var bay=root.AddComponent<UnitCargo>();
            bay.SetLimits(new CargoLimits(new Vector3(12,10,14),1000000f),a.GetAllParts().First(p=>p!=null&&p.parentUnit==a));
            try
            {
                if(!bay.TryAddUnit(definition))throw new InvalidOperationException("Native bay rejected "+definition.unitName);
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                var cargo=root.GetComponentsInChildren<CarriedUnit>().Single();
                var visible=cargo.GetComponentsInChildren<MeshRenderer>().Where(m=>m.enabled&&!m.forceRenderingOff&&m.GetComponent<MeshFilter>()?.sharedMesh!=null).ToArray();
                var outside=visible.Count(m=>Mathf.Abs(a.transform.InverseTransformPoint(m.transform.position).x)>Cabin.For(a).HalfWidth);
                Plugin.Log.LogInfo("CABIN035 native bay "+definition.unitName+" visible="+visible.Length+" outside="+outside+" mass="+bay.currentMass);
                if(infantry)
                {
                    Snapshot(a,"native",new Vector3(32,-3,10));
                    if(cargo.GetComponentsInChildren<MeshFilter>(true).Length!=0)
                        throw new InvalidOperationException("The native bay built an infantry formation.");
                }
                // TryAddUnit populates the manifest. The stock loadout then updates its weapon counter.
                HarmonyLib.AccessTools.Method(typeof(UnitCargo),"UpdateAmmo").Invoke(bay,null);
                if(!Mathf.Approximately(bay.currentMass,definition.mass)||bay.GetCargoDefinitions().Single()!=definition||bay.GetAmmoLoaded()!=1)
                    throw new InvalidOperationException("Native bay cargo accounting failed");
                if(!infantry&&visible.Length==0)throw new InvalidOperationException("Ordinary cargo lost its model");
            }
            finally{bay.Clear(false);UnityEngine.Object.Destroy(root);}
            await UniTask.Yield();
        }

        static void Report(Aircraft a,string when)
        {
            var cargo=Transport.Fresh(a);
            if(cargo.Length!=3)throw new InvalidOperationException("Fresh cargo count changed in flight.");
            var all=cargo.SelectMany(c=>c.GetComponentsInChildren<MeshFilter>(true)).ToArray();
            var own=all.Where(f=>f.sharedMesh!=null && f.transform.parent.GetComponent<MountedUnit>()!=null).ToArray();
            var low=Resources.FindObjectsOfTypeAll<MeshFilter>().Where(f=>f!=null&&f.gameObject.activeInHierarchy&&
                f.sharedMesh!=null&&f.sharedMesh.name.StartsWith("NOInfantry_distant_")&&(f.transform.position-a.transform.position).sqrMagnitude<1600).ToArray();
            Plugin.Log.LogInfo("CABIN035 "+when+" cargo="+cargo.Length+" direct="+own.Length+" active distant="+low.Length);
            if(own.Length!=0)throw new InvalidOperationException("Static soldier mesh remaining on the player aircraft.");
            var recovered=Squad.Live.Where(s=>s!=null&&s.Mode==SquadMode.Carried&&s.CarrierId==a.persistentID.Id)
                .SelectMany(s=>s.Members).ToArray();
            if(recovered.Length!=15||recovered.Any(m=>m.Model.LOD.GetLODs().Length<2||
                m.Model.LOD.GetLODs().Last().renderers.Any(r=>!r.forceRenderingOff)))
                throw new InvalidOperationException("Standing passenger LOD active during transport.");
            foreach(var f in low.Take(2))
            {
                var renderer=f.GetComponent<MeshRenderer>();
                Plugin.Log.LogInfo("CABIN035 "+f.sharedMesh.name+" on "+f.transform.parent.name+" at "+a.transform.InverseTransformPoint(f.transform.position)+" enabled="+renderer.enabled+" forceOff="+renderer.forceRenderingOff);
            }
        }

        static void Snapshot(Aircraft a,string label,Vector3 position)
        {
            var obj=new GameObject("Cabin exterior test");
            var camera=obj.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=33;
            camera.nearClipPlane=.1f;camera.farClipPlane=position.magnitude+100f;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.44f,.65f,.92f);
            camera.transform.position=a.transform.TransformPoint(position);
            camera.transform.LookAt(a.transform.position,a.transform.up);
            var rt=new RenderTexture(1440,810,24);var previous=RenderTexture.active;
            var tex=new Texture2D(1440,810,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=rt;camera.Render();RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,1440,810),0,0);tex.Apply();
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"cabin035-"+label+".png"),tex.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=null;RenderTexture.active=previous;rt.Release();
                UnityEngine.Object.Destroy(rt);UnityEngine.Object.Destroy(tex);UnityEngine.Object.Destroy(obj);
            }
        }
    }
}
