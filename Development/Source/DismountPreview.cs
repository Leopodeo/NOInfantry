using System.IO;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Real native-scene fixture render, enabled only by an explicit self-test argument.
    internal static class DismountPreview
    {
        internal static void Capture(Aircraft carrier,string name)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)return;
            var go=new GameObject("Dismount fixture camera");var camera=go.AddComponent<Camera>();
            camera.enabled=false;camera.fieldOfView=48;camera.farClipPlane=1000;
            float scale=Transport.IsIbis(carrier.definition)?.62f:1;
            camera.transform.position=carrier.transform.position+(carrier.transform.right*19-carrier.transform.forward*26+Vector3.up*9)*scale;
            camera.transform.LookAt(carrier.transform.position-carrier.transform.forward*(13*scale)-Vector3.up*2);
            var target=new RenderTexture(1600,900,24);camera.targetTexture=target;
            camera.Render();var previous=RenderTexture.active;RenderTexture.active=target;
            var image=new Texture2D(1600,900,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1600,900),0,0);image.Apply();RenderTexture.active=previous;
            File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,name+".png"),image.EncodeToPNG());
            camera.targetTexture=null;target.Release();Object.Destroy(target);Object.Destroy(image);Object.Destroy(go);
        }
    }
}
