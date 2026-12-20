using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class SupportVisualChecks062
    {
        private static void Capture(Vector3 at,string name)
        {
            var go=new GameObject("Support visual review camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=58;camera.nearClipPlane=.05f;
            camera.transform.position=at+new Vector3(4,2.4f,-4);camera.transform.LookAt(at+Vector3.up*.8f);
            var target=new RenderTexture(1100,750,24);var previous=RenderTexture.active;var texture=new Texture2D(1100,750,TextureFormat.RGB24,false);
            try{camera.targetTexture=target;camera.Render();RenderTexture.active=target;texture.ReadPixels(new Rect(0,0,1100,750),0,0);texture.Apply();File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,name+".png"),texture.EncodeToPNG());}
            finally{camera.targetTexture=null;RenderTexture.active=previous;target.Release();UnityEngine.Object.Destroy(target);UnityEngine.Object.Destroy(texture);UnityEngine.Object.Destroy(go);}
        }
        internal static async UniTask Run(Squad cannon,Aircraft aircraft,float y)
        {
            var member=cannon.Members.Single(m=>m.Role==Role.Mortar);await UniTask.Yield();
            var model=member.Part.transform.Find("120mm field gun");if(model==null||!model.gameObject.activeInHierarchy)throw new Exception("Deployed cannon carriage model is absent");
            Capture(model.position,"support062-cannon");
            var point=cannon.transform.position+Vector3.left*20;Vector3 supported;
            if(!WalkSurface.Ground(point,cannon.Vehicle,aircraft,0,out supported))
            {
                var platform=GameObject.CreatePrimitive(PrimitiveType.Cube);platform.name="Current-origin smoke fixture platform";platform.layer=PhysicsLayers.Statics;platform.transform.position=new Vector3(point.x,Mathf.Max(Datum.LocalSeaY+20,aircraft.transform.position.y+3),point.z);platform.transform.localScale=new Vector3(8,.4f,8);Physics.SyncTransforms();supported=platform.transform.position+Vector3.up*.2f;
            }
            point=supported+Vector3.up*.5f;
            var pilot=Spawner.i.SpawnPilot(GameAssets.i.pilotDismounted,point.ToGlobalPosition(),Quaternion.identity,cannon.Vehicle.HQ.Value as FactionHQ,"Signal062");await UniTask.Delay(200);
            pilot.NetworkisKinematic=true;pilot.rb.isKinematic=true;pilot.rb.position=point;pilot.transform.position=point;Physics.SyncTransforms();
            var signal=pilot.GetComponent<PilotSignalSmoke>()??pilot.gameObject.AddComponent<PilotSignalSmoke>();signal.enabled=false;
            if(!PilotSignalSmoke.Eligible(pilot,aircraft,true))
            {
                Vector3 floor;float offset;bool ground=CSAR.TryGround(pilot,null,out floor,out offset);
                throw new Exception("Pilot smoke eligibility: pilot="+pilot.transform.position+" aircraft="+aircraft.transform.position+" HQ="+(pilot.HQ.Value==aircraft.HQ.Value)+" ground="+ground+" hp="+F.Get<float>(pilot,"hitPoints")+" captured="+F.Get<bool>(pilot,"captured")+" rail="+pilot.IsOnEjectionRail+" slung="+pilot.IsSlung()+" controlled="+CSAR.Controlled(pilot)+" disabled="+pilot.disabled+"/"+aircraft.disabled);
            }
            signal.RefreshSignal(aircraft,true);await UniTask.Delay(2500);
            var smoke=F.Get<GameObject>(signal,"smoke");if(smoke==null)throw new Exception("SAR signal disappeared");
            if(smoke.GetComponent<MeshRenderer>()==null||signal.Tint.g<=signal.Tint.r)
                throw new Exception("Friendly signal plume is not ready.");
            Capture(point,"support062-smoke");signal.RefreshSignal(null,false);if(signal.Emitting)throw new Exception("Ineligible smoke did not stop");UnityEngine.Object.Destroy(pilot.gameObject);
        }
    }
}
