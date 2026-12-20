using System;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class FieldChecks077
    {
        private static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("Field077: "+reason);
        }

        private static void Log(string text)=>File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"field076.txt"),text+"\n");

        internal static async UniTask Run(Aircraft carrier,FactionHQ own,FactionHQ enemy,float floor)
        {
            var native=CargoBayOccupancy.Bays.None;
            var counts=new[]{1,0,0,0};
            Check(FieldCargoFit.Plan(carrier,native,8,counts,1,out var guns,out _,out var reason),reason);
            var seats=FieldCargoFit.PassengerLayout(carrier,native,guns);
            var old=CargoBayOccupancy.MaxInfantry(carrier,CargoBayOccupancy.Bays.Rear);
            foreach(int side in new[]{-1,1})
                if(IbisDoors.Portal(carrier,side,out var door))
                    Log("Door "+side+" at "+carrier.transform.InverseTransformPoint(door));
            Check(seats.Count>old,"Mixed AA seating did not gain seats ("+seats.Count+" vs "+old+").");
            for(int i=0;i<seats.Count;i++)
                Check(seats.Seat(i).z>guns[0].Z+FieldCargoFit.Shape(0).Front+.5f,"Seat overlaps gun footprint.");
            Check(Mathf.Abs(seats.Seat(0).z-seats.Seat(1).z)>.2f,"Bench rows are not staggered.");
            foreach(int kind in new[]{0,1,2,3})
            {
                var selected=new int[4];selected[kind]=1;
                Check(FieldCargoFit.Plan(carrier,native,0,selected,15,out var plan,out _,out reason),reason);
                int capacity=FieldCargoFit.PassengerCapacity(carrier,native,plan);
                if(kind==3)Check(capacity>=4,"Howitzer cannot carry a four-person team.");
                Log(FieldVariants.Names[kind]+" passenger capacity "+capacity);
            }
            Log("PASS actual measured clearance and staggered mixed seat layout. AA seats "+old+" -> "+seats.Count+".");

            var at=new Vector3(106,floor+.5f,-75);
            var pilot=Spawner.i.SpawnPilot(GameAssets.i.pilotDismounted,at.ToGlobalPosition(),Quaternion.identity,enemy,"Smoke077");
            await UniTask.Delay(200);
            pilot.NetworkisKinematic=true;pilot.rb.isKinematic=true;pilot.rb.position=at;pilot.transform.position=at;
            Physics.SyncTransforms();
            var signal=pilot.GetComponent<PilotSignalSmoke>()??pilot.gameObject.AddComponent<PilotSignalSmoke>();
            signal.enabled=false;
            var cameraObject=new GameObject("Signal test camera");
            var camera=cameraObject.AddComponent<Camera>();
            camera.enabled=false;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=Color.black;
            cameraObject.transform.position=at+new Vector3(0,10,-31);
            cameraObject.transform.LookAt(at+Vector3.up*10);
            signal.RefreshSignal(own,cameraObject.transform.position,camera);
            Check(signal.Emitting&&signal.Tint.r>signal.Tint.g,"Enemy pilot signal is not red.");
            var original=F.Get<GameObject>(signal,"smoke");
            var renderer=original.GetComponent<MeshRenderer>();
            renderer.enabled=false;
            signal.RefreshSignal(own,cameraObject.transform.position,camera);
            Check(renderer.enabled,"Disabled smoke renderer did not recover.");
            original.SetActive(false);
            signal.RefreshSignal(own,cameraObject.transform.position,camera);
            Check(signal.Emitting&&original!=F.Get<GameObject>(signal,"smoke"),"Inactive smoke object did not recover.");
            await UniTask.Yield();
            Capture(camera);
            signal.RefreshSignal(enemy,cameraObject.transform.position,camera);
            Check(signal.Emitting&&signal.Tint.g>signal.Tint.r,"Friendly pilot signal is not green.");
            signal.RefreshSignal(own,cameraObject.transform.position+Vector3.right*6000,camera);
            Check(!signal.Emitting,"Signals did not clear outside the display distance.");
            UnityEngine.Object.Destroy(pilot.gameObject);
            UnityEngine.Object.Destroy(cameraObject);
            Log("PASS red enemy smoke rendered, friendly tint, recovery after renderer and object loss, and range cleanup.");
        }

        private static void Capture(Camera camera)
        {
            var target=new RenderTexture(320,320,24);
            var image=new Texture2D(320,320,TextureFormat.RGB24,false);
            var previous=RenderTexture.active;
            try
            {
                camera.targetTexture=target;
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,320,320),0,0);
                image.Apply();
                int red=0;
                foreach(var pixel in image.GetPixels32())
                    if(pixel.r>45&&pixel.r>pixel.g*1.5f&&pixel.r>pixel.b*1.5f)red++;
                Check(red>80,"Enemy plume had no red pixels in the camera output.");
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"field077-smoke.png"),image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous;
                camera.targetTexture=null;
                UnityEngine.Object.Destroy(image);
                UnityEngine.Object.Destroy(target);
            }
        }
    }
}
