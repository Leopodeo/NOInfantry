using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Isolated owned-game fixture only; no native mesh data is exported.
    internal static class CombatRevisionChecks
    {
        static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"combat-revision.txt"),text+"\n");}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"combat-revision.txt"),"Native Ibis troop model inspection.\n");
            var pilot=GameAssets.i.pilotDismounted;var animator=pilot.GetComponentInChildren<Animator>(true);Record("Native pilot rig human="+(animator!=null&&animator.isHuman));
            Record("Native pilot bones: "+string.Join(",",pilot.GetComponentsInChildren<Transform>(true).Select(t=>t.name).Take(100)));
            foreach(var mount in Encyclopedia.i.weaponMounts.Where(m=>m.Troops&&m.prefab!=null&&m.name.Contains("UtilityHelo")))
            foreach(var filter in mount.prefab.GetComponentsInChildren<MeshFilter>(true).Where(f=>f.name.Contains("soldier")))
            {
                var mesh=filter.sharedMesh;
                Record(mount.name+" mesh="+mesh.name+" readable="+mesh.isReadable+" vertices="+mesh.vertexCount+" submeshes="+mesh.subMeshCount+" bounds="+mesh.bounds);
                var go=new GameObject("Native troop review");go.transform.position=new Vector3(0,250,0);
                var f=go.AddComponent<MeshFilter>();f.sharedMesh=mesh;
                var r=go.AddComponent<MeshRenderer>();r.sharedMaterials=filter.GetComponent<Renderer>().sharedMaterials;
                var cam=new GameObject("Native model inspection camera").AddComponent<Camera>();
                var centre=go.transform.TransformPoint(mesh.bounds.center);float size=Mathf.Max(2,mesh.bounds.size.magnitude);
                cam.transform.position=centre+new Vector3(1,.4f,1).normalized*size;cam.transform.LookAt(centre);
                cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.2f,.23f,.27f);cam.nearClipPlane=.03f;
                var rt=new RenderTexture(1000,800,24);cam.targetTexture=rt;await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);cam.Render();
                var old=RenderTexture.active;RenderTexture.active=rt;var image=new Texture2D(1000,800,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1000,800),0,0);image.Apply();RenderTexture.active=old;
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"native-ibis-troops.png"),image.EncodeToPNG());
                UnityEngine.Object.Destroy(image);UnityEngine.Object.Destroy(rt);UnityEngine.Object.Destroy(cam.gameObject);UnityEngine.Object.Destroy(go);
                if(mesh.isReadable){var vertices=mesh.vertices;Record("Vertex positions available for runtime splitting.");}
                else try{using(var buffer=mesh.GetVertexBuffer(0)){var bytes=new byte[buffer.count*buffer.stride];buffer.GetData(bytes);Record("GPU readback succeeded: bytes="+bytes.Length+" stride="+mesh.GetVertexBufferStride(0)+". Seated-body segmentation and skinning still required; no native geometry exported.");}}
                catch(Exception error){Record("GPU readback unavailable: "+error.GetType().Name+" "+error.Message);}
                return;
            }
            throw new Exception("Native Ibis troop renderer not found.");
        }
    }
}
