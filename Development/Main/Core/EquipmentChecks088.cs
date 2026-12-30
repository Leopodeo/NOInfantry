using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static class EquipmentChecks088
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"models088.txt");

        private static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("Models088: "+reason);
        }

        private static void Note(string value)
        {
            File.AppendAllText(Report,value+Environment.NewLine);
            Plugin.Log.LogInfo("Models088 "+value);
        }

        private static Mesh Model(Transform part,string key)
        {
            Check(part!=null&&part.gameObject.activeInHierarchy,key+" is missing or hidden");
            var mesh=part.GetComponent<MeshFilter>()?.sharedMesh;
            Check(mesh!=null&&mesh.name=="NOInfantry_"+key&&mesh.GetIndexCount(0)>90,key+" did not load the authored mesh");
            var renderer=part.GetComponent<MeshRenderer>();
            Check(renderer!=null&&renderer.enabled&&renderer.sharedMaterial==ModelAssets.Material,key+" uses the wrong representation");
            return mesh;
        }

        private static FieldWeapon Field(FactionHQ faction,int kind,Vector3 at,Quaternion rotation)
        {
            var gun=FieldEmplacements.Spawn(kind,faction,at,rotation);
            Check(gun!=null,"native emplacement did not spawn: "+kind);
            return gun;
        }

        internal static async UniTask Run(FactionHQ own,float y,Renderer floor)
        {
            File.WriteAllText(Report,"Native equipment model renders, authored geometry and existing pose anchors."+Environment.NewLine);
            StyleFloor(floor);

            var howitzer=Field(own,3,new Vector3(-15,y+.06f,0),Quaternion.identity);
            var pivads=Field(own,1,new Vector3(0,y+.06f,0),Quaternion.identity);
            var aa=Field(own,0,new Vector3(14,y+.06f,0),Quaternion.identity);
            var at=Field(own,2,new Vector3(27,y+.06f,0),Quaternion.identity);
            var cannonIndex=Array.FindIndex(Catalog.Specs,x=>x.Key=="CANNON120");
            var cannon=IndirectChecks068.Spawn(cannonIndex,new Vector3(0,y+.1f,16),own);
            NavigationPolicy.Hold(cannon);
            var bikeIndex=Array.FindIndex(Catalog.Specs,x=>x.Key=="MOTORBIKE_4");
            var bike=IndirectChecks068.Spawn(bikeIndex,new Vector3(15,y+.1f,19),own);
            await UniTask.Delay(300);

            foreach(var field in new[]{howitzer,pivads,aa,at})
            {
                field.Vehicle.rb.isKinematic=true;
                var wheels=field.GetComponentsInChildren<Transform>().Where(t=>t.name=="Rolling wheel").ToArray();
                Check(wheels.Length==2,"running gear count changed");
                foreach(var wheel in wheels)Model(wheel.Find("Wheel tyre"),"Detailed field wheel");
                var rotation=wheels[0].localRotation;
                field.GetComponent<FieldMobility>().Roll(.31f);
                Check(Quaternion.Angle(rotation,wheels[0].localRotation)>40f,"field wheel stopped rotating on its existing pivot");
                Check(field.GetComponentsInChildren<CapsuleCollider>().Count(c=>c.name=="Wheel ground contact")==2,
                    "field wheel artwork altered the contact geometry");
            }

            foreach(var field in new[]{pivads,aa,at})
                Model(field.transform.Find("Field gun transport carriage"),"Detailed light field carriage");
            Check(howitzer.transform.Find("Field gun transport carriage")==null,"light carriage remained behind the howitzer model");
            Model(howitzer.transform.Find("155mm carriage and split trails"),"155mm detailed carriage");
            Model(howitzer.Turret.transform.Find("155mm rotating shield"),"155mm detailed shield");
            var howElevation=F.Get<Transform>(howitzer.Turret,"elevationTransform");
            var howMesh=Model(howElevation.Find("155mm breech and barrel"),"155mm detailed elevating tube");
            var howMuzzle=F.Get<Transform[]>(howitzer.Gun,"muzzles")[0];
            Check(howMuzzle.parent==howElevation&&Mathf.Abs(howMuzzle.localPosition.z-howMesh.bounds.max.z)<.12f,
                "howitzer bore no longer aligns with the native muzzle");
            howitzer.Turret.transform.localRotation=Quaternion.Euler(0,16,0);
            howElevation.localRotation=Quaternion.Euler(-16,0,0);
            Capture("models088-howitzer.png",howitzer.transform.position+new Vector3(0,.83f,.3f),new Vector3(6.8f,3.7f,6.4f),43);

            var aaElevation=F.Get<Transform>(pivads.Turret,"elevationTransform");
            // The receiver and the six spinning tubes are now separate. Validate both,
            // and keep measuring the actual muzzle envelope in the elevation frame.
            var receiver=Model(aaElevation.Find("PIVADS rotary cannon"),"PIVADS detailed mount");
            var rotor=aaElevation.Find("PIVADS rotor");
            var aaMesh=Model(rotor,"PIVADS rotor");
            Check(receiver.bounds.max.z>.30f&&receiver.bounds.max.z<.47f&&rotor.localPosition.sqrMagnitude<1e-6f
                &&(rotor.localScale-Vector3.one).sqrMagnitude<1e-6f&&Vector3.Dot(rotor.forward,aaElevation.forward)>.999f,
                "PIVADS receiver or barrel registration shifted");
            Check(aaMesh.bounds.max.z>1.5f&&aaMesh.bounds.max.z<=1.58f,"PIVADS cluster overran its original muzzle");
            aaElevation.localRotation=Quaternion.Euler(-12,0,0);
            Capture("models088-pivads.png",pivads.transform.position+new Vector3(0,.72f,.22f),new Vector3(3.5f,2.4f,3.9f),43);
            Capture("models088-field-carriage.png",aa.transform.position+new Vector3(0,.66f,-.17f),new Vector3(3.9f,2.35f,-3.8f),44);
            Note("PASS native PIVADS, howitzer, AA and AT carriage meshes, original wheel contacts, rolling pivots and muzzle alignment.");

            var operatorPart=cannon.Members.First(m=>m.Role==Role.Mortar).Part;
            var support=operatorPart.transform.Find("120mm field gun");
            Model(support?.Find("Split trail carriage"),"120mm detailed carriage");
            var tube=Model(support.Find("Elevating120mm barrel/120mm cannon"),"120mm detailed elevating tube");
            Check(Mathf.Abs(tube.bounds.max.z-1.9f)<.07f,"120mm barrel overran the original muzzle");
            Capture("models088-cannon.png",support.position+Vector3.up*.67f,new Vector3(-3.0f,1.9f,4.05f),42);
            cannon.SetDugIn(false);
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            Check(!support.gameObject.activeSelf,"portable cannon remained visible after stowing");

            var rider=bike.Members[0].Part.transform;
            var motor=rider.Find("Motorbike");
            var motorMesh=Model(motor,"Rider motorcycle");
            Check(motorMesh.bounds.size.x<.85f&&motorMesh.bounds.size.z<2.10f&&motorMesh.GetIndexCount(0)<17000,
                "motorbike exceeded the existing cabin footprint or triangle budget");
            Check(motor.GetComponentsInChildren<Collider>(true).Length==0&&motor.GetComponentInChildren<Rigidbody>(true)==null,
                "motorbike model introduced new vehicle physics");
            var parked=new GameObject("Parked equipment review");
            parked.transform.position=new Vector3(19,y+.018f,28);
            var display=Motorbikes.Model(parked.transform,"Parked motorcycle");
            Check(display.GetComponent<MeshFilter>().sharedMesh==motorMesh,"static and riding variants differ");
            Capture("models088-motorcycle.png",parked.transform.position+new Vector3(0,.56f,0),new Vector3(2.25f,1.32f,2.17f),41);
            Object.Destroy(parked);

            var aircraft=await MotorbikeChecks057.Carrier("Ibis",bikeIndex,new Vector3(-22,y+2.6f,-18),own);
            var cargo=Transport.Fresh(aircraft).Single();
            cargo.GetComponent<CabinPassengers>().Ensure(true);
            await UniTask.Delay(160);
            var built=cargo.GetComponentsInChildren<MeshFilter>(true).Where(m=>m.sharedMesh==motorMesh).ToArray();
            Check(built.Length==4&&Transport.SeatsUsed(aircraft)==16,"mounted cabin used the wrong artwork or capacity");
            Note("PASS exposed 120 mm model appears only when deployed. Four Ibis cabin bikes use the same updated collisionless mesh and sixteen seats.");
        }

        internal static void StyleFloor(Renderer floor)
        {
            var stage=new Material(ModelAssets.Material){name="Model check pavement",mainTexture=Texture2D.whiteTexture};
            if(stage.HasProperty("_BaseMap"))stage.SetTexture("_BaseMap",Texture2D.whiteTexture);
            stage.color=new Color(.22f,.235f,.225f);
            if(stage.HasProperty("_BaseColor"))stage.SetColor("_BaseColor",stage.color);
            floor.sharedMaterial=stage;
        }

        internal static void Capture(string filename,Vector3 focus,Vector3 offset,float fov)
        {
            var go=new GameObject("Equipment review camera");
            var camera=go.AddComponent<Camera>();
            camera.enabled=false;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.17f,.21f,.24f);
            camera.fieldOfView=fov;
            camera.nearClipPlane=.04f;
            camera.farClipPlane=38;
            camera.transform.position=focus+offset;
            camera.transform.LookAt(focus);
            var target=new RenderTexture(1152,768,24);
            var before=RenderTexture.active;
            var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;
                camera.Render();
                RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,filename),image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=null;
                RenderTexture.active=before;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(image);
                Object.Destroy(go);
            }
        }
    }
}
