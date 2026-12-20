using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal static class Preview
    {
        internal static void Render()
        {
            var parent=new GameObject("Infantry preview stage");parent.SetActive(false);
            int[] types={0,1,2,3,4,5};Vector3[] positions={new Vector3(-19,0,12),new Vector3(0,0,12),new Vector3(19,0,12),new Vector3(-19,0,-12),new Vector3(0,0,-12),new Vector3(19,0,-12)};
            for(int t=0;t<types.Length;t++)
            {
                var template=Catalog.Definitions[types[t]].unitPrefab.GetComponent<Squad>();
                for(int i=0;i<template.Members.Length;i++)
                {
                    var visual=UnityEngine.Object.Instantiate(template.Members[i].Part.gameObject,parent.transform,false);
                    visual.transform.position=positions[t]+Catalog.Formation(i,template.Members.Length);
                    foreach(var script in visual.GetComponentsInChildren<MonoBehaviour>(true))UnityEngine.Object.DestroyImmediate(script);
                    foreach(var collider in visual.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(collider);
                    foreach(var body in visual.GetComponentsInChildren<Rigidbody>(true))UnityEngine.Object.DestroyImmediate(body);
                    foreach(var tr in visual.GetComponentsInChildren<Transform>(true))tr.gameObject.layer=16;
                }
            }
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.transform.SetParent(parent.transform,false);floor.transform.localPosition=new Vector3(0,-.15f,0);floor.transform.localScale=new Vector3(64,.2f,55);floor.layer=16;
            var mat=new Material(ModelAssets.Material);mat.color=new Color(.32f,.36f,.36f);mat.mainTexture=null;if(mat.HasProperty("_BaseMap"))mat.SetTexture("_BaseMap",null);if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",mat.color);floor.GetComponent<Renderer>().sharedMaterial=mat;
            var lightObject=new GameObject("Preview sun");var light=lightObject.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.5f;light.transform.rotation=Quaternion.Euler(45,-30,0);light.cullingMask=1<<16;
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.6f,.65f,.7f);
            var cameraObject=new GameObject("Preview camera");var camera=cameraObject.AddComponent<Camera>();camera.cullingMask=1<<16;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.10f,.14f,.17f);camera.fieldOfView=43;
            camera.transform.position=new Vector3(43,33,58);camera.transform.LookAt(new Vector3(0,.7f,0));
            var target=new RenderTexture(1440,1000,24);camera.targetTexture=target;parent.SetActive(true);
            camera.Render();var previous=RenderTexture.active;RenderTexture.active=target;
            var image=new Texture2D(1440,1000,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,1440,1000),0,0);image.Apply();RenderTexture.active=previous;
            File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"infantry-preview.png"),image.EncodeToPNG());
        }
    }
}
