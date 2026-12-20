using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class IbisBodyCalibration718
    {
        internal static void Run(float y)
        {
            if (!IbisHeadAssets.TryGetSeatedBody(out var mesh, out var material))
                throw new InvalidOperationException("The selected Ibis cargo body could not be separated.");
            var stage=new GameObject("Ibis rig calibration");
            stage.transform.position=new Vector3(150,y,60);
            var view=new GameObject("Native seated body");
            view.transform.SetParent(stage.transform,false);
            view.AddComponent<MeshFilter>().sharedMesh=mesh;
            view.AddComponent<MeshRenderer>().sharedMaterial=material;
            var donor=SoldierAppearance.CreateVisual(Role.Rifle,stage.transform);
            if(donor==null)throw new InvalidOperationException("Authored rifle rig missing.");
            donor.SetActive(false);

            var focus=stage.transform.position+Vector3.up*.70f;
            Capture("ibis718-source-front.png",focus,Vector3.forward);
            Capture("ibis718-source-side.png",focus,Vector3.right);
            Capture("ibis718-source-back.png",focus,Vector3.back);
            var skin=donor.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var bones=skin.bones.Select(b=>b.name+" "+stage.transform.InverseTransformPoint(b.position).ToString("F4"));
            File.WriteAllLines(Path.Combine(BepInEx.Paths.GameRootPath,"ibis718-calibration.txt"),
                new[]{"Native source body "+mesh.bounds,"Vertices "+mesh.vertexCount,"Ortho center (0,0.70,0), size 0.75."}.Concat(bones));
            UnityEngine.Object.Destroy(stage);
        }

        private static void Capture(string name,Vector3 focus,Vector3 direction)
        {
            var owner=new GameObject("Body alignment camera");
            var camera=owner.AddComponent<Camera>();
            camera.enabled=false;
            camera.orthographic=true;
            camera.orthographicSize=.75f;
            camera.nearClipPlane=.04f;
            camera.farClipPlane=8f;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.18f,.22f,.26f);
            camera.transform.position=focus+direction*3f;
            camera.transform.LookAt(focus);
            var target=new RenderTexture(768,768,24);
            var image=new Texture2D(768,768,TextureFormat.RGB24,false);
            var previous=RenderTexture.active;
            try
            {
                camera.targetTexture=target;
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,768,768),0,0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,name),image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=null;
                RenderTexture.active=previous;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(image);
                UnityEngine.Object.Destroy(owner);
            }
        }
    }
}