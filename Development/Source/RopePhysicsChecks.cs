using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class RopePhysicsChecks
    {
        internal static async UniTask Run()
        {
            string path=Path.Combine(BepInEx.Paths.GameRootPath,"rope-physics-validation.txt");File.WriteAllText(path,"Ibis geometry and physical rope fixture.\n");
            var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains(Environment.GetCommandLineArgs().Contains("--infantry-tarantula-door-probe")?"Tarantula":"Ibis"));var loadout=new Loadout();foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            RaycastHit floor;Physics.Raycast(new Vector3(240,5000,0),Vector3.down,out floor,10000,WalkSurface.Mask);
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),(floor.point+Vector3.up*12).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Door geometry fixture",1,1);
            await UniTask.Delay(200);File.AppendAllText(path,"spawn="+(carrier==null?"null":carrier.name)+"\n");TransportOverhaulChecks.Register(carrier);File.AppendAllText(path,"registered\n");foreach(var p in carrier.GetAllParts().Where(p=>p!=null&&p.rb!=null))p.rb.isKinematic=true;F.Set(carrier,"radarAlt",12f);
            foreach(var part in carrier.GetAllParts().Where(p=>p!=null))foreach(var r in part.GetComponentsInChildren<MeshFilter>(true))
            {
                if(r==null)continue;var mesh=r.sharedMesh;if(mesh==null)continue;var renderer=r.GetComponent<Renderer>();
                var local=carrier.transform.InverseTransformPoint(r.transform.position);
                File.AppendAllText(path,r.name+" parent="+(r.transform.parent==null?"ROOT":r.transform.parent.name)+" part="+part.name+" pos="+local+" mesh="+mesh.name+" readable="+mesh.isReadable+" vertices="+mesh.vertexCount+" localBounds="+mesh.bounds+" materials="+(renderer==null?"none":string.Join(",",renderer.sharedMaterials.Select(m=>m==null?"null":m.name).ToArray()))+"\n");
            }
            File.AppendAllText(path,"FLOOR "+Cabin.For(carrier).Floor+"\nPASS: geometry dump.\n");
            if(Environment.GetCommandLineArgs().Contains("--infantry-tarantula-door-probe"))return;
            foreach(var old in Camera.allCameras.Where(c=>c.CompareTag("MainCamera")))old.tag="Untagged";
            var observer=new GameObject("Rope physics observer").AddComponent<Camera>();observer.tag="MainCamera";observer.depth=100;observer.transform.position=carrier.transform.position+new Vector3(15,4,-14);observer.transform.LookAt(floor.point+Vector3.up*5);
            var lower=carrier.GetAllParts().Where(p=>p!=null).SelectMany(p=>p.GetComponentsInChildren<Transform>(true)).Where(t=>t.name=="stairs_L"||t.name=="stairs_R").Distinct().ToArray();var closed=lower.Select(t=>t.localRotation).ToArray();
            var pair=PhysicalRopes.Ensure(carrier);float start=Time.time,next=Time.time+1;bool captured=false;
            while(Time.time-start<14f)
            {
                if(Time.time>=next){next=Time.time+1;for(int side=0;side<pair.Cables.Length;side++){var points=pair.Cables[side].Points;float length=0;for(int i=1;i<points.Length;i++)length+=Vector3.Distance(points[i-1],points[i]);File.AppendAllText(path,"t="+(Time.time-start).ToString("F1")+" side="+side+" material="+length.ToString("F2")+" min="+points.Min(p=>p.y).ToString("F2")+" ground="+floor.point.y+" end="+points.Last()+" ready="+pair.Ready+"\n");}}
                if(!captured&&Time.time-start>8){Capture(carrier,floor.point,"physical-rope-rest.png");captured=true;}
                await UniTask.Yield();
            }
            if(!pair.Ready)throw new Exception("Physical ropes never reached the ground.");
            if(lower.Length!=2||!lower.Select((t,i)=>Quaternion.Angle(closed[i],t.localRotation)>80f).All(v=>v))throw new Exception("Lower door/stair panels did not open.");
            for(int side=0;side<pair.Cables.Length;side++)
            {
                var points=pair.Cables[side].Points;float length=0;for(int i=1;i<points.Length;i++)length+=Vector3.Distance(points[i-1],points[i]);
                if(Mathf.Abs(length-pair.CableLength)>1.5f)throw new Exception("Simulated cable deviated from configured length: "+length);
                if(points.Min(p=>p.y)<floor.point.y-.12f)throw new Exception("Cable penetrated flat fixture ground.");
                int grounded=points.Count(p=>p.y<floor.point.y+.15f);if(grounded<12)throw new Exception("No excess cable slack settled on ground.");
            }
            File.AppendAllText(path,"PASS: configured exits and constrained cables, gravity, ground collision and excess material resting on ground.\n");
            var tail=pair.Cables[0].Points.Last();start=Time.time;
            while(Time.time-start<4){RepairChecks.MoveAircraft(carrier,Vector3.right*(Time.deltaTime*1.5f));await UniTask.Yield();}
            var expected=carrier.transform.TransformPoint(pair.Cables[0].Anchor);if(Vector3.Distance(expected,pair.Cables[0].Points[0])>.15f)throw new Exception("Cable detached from moving door-frame attachment.");
            var tailMotion=pair.Cables[0].Points.Last()-tail;if(tailMotion.x>5.8f)throw new Exception("Entire cable translated rigidly instead of dragging with inertia.");
            start=Time.time;
            while(Time.time-start<10){RepairChecks.MoveAircraft(carrier,Vector3.right*(Time.deltaTime*2.5f));await UniTask.Yield();}
            var taut=pair.Cables[0].Points;float tautLength=0;for(int i=1;i<taut.Length;i++)tautLength+=Vector3.Distance(taut[i-1],taut[i]);
            if(tautLength>pair.CableLength+1.5f||tautLength<pair.CableLength-1.5f||taut.Last().x-tail.x<2f)throw new Exception("Taut moving rope stretched or failed to drag its tail: length="+tautLength+", tail="+(taut.Last()-tail));
            File.AppendAllText(path,"PASS: after 31m of aircraft translation, slack was pulled out and tail dragged; material="+tautLength+", tail movement="+(taut.Last()-tail)+"\n");
            Capture(carrier,floor.point,"physical-rope-drag.png");var encoded=PhysicalRopes.Encode(pair);if(encoded.Length!=27+pair.Cables.Length*PhysicalRopes.Count*6)throw new Exception("Rope snapshot size invalid.");
            using(var stream=new MemoryStream(encoded))using(var reader=new BinaryReader(stream))
            {
                if(reader.ReadUInt32()!=pair.Id||reader.ReadUInt32()!=carrier.persistentID.Id||reader.ReadByte()!=1||reader.ReadByte()!=PhysicalRopes.Count)throw new Exception("Rope snapshot identity/state/count changed.");
                int mask=reader.ReadByte();
                int expectedMask=pair.Portals.Aggregate(0,(bits,portal)=>bits|DoorRouting.Bit(portal));
                if(mask!=expectedMask)throw new Exception("Rope snapshot portal mask changed.");
                if(Mathf.Abs(reader.ReadSingle()-pair.CableLength)>.001f)throw new Exception("Rope snapshot cable length changed.");
                var origin=new GlobalPosition(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                for(int side=0;side<pair.Cables.Length;side++)for(int i=0;i<PhysicalRopes.Count;i++){var decoded=origin.ToLocalPosition()+new Vector3(reader.ReadInt16()/100f,reader.ReadInt16()/100f,reader.ReadInt16()/100f);if(Vector3.Distance(decoded,pair.Cables[side].Points[i])>.012f)throw new Exception("Rope snapshot lost coordinate precision.");}
                if(stream.Position!=stream.Length)throw new Exception("Rope snapshot trailing bytes.");
            }
            File.AppendAllText(path,"PASS: moving aircraft attachment held, ground tail lagged with inertia; server rope snapshot bytes="+encoded.Length+"; tail motion="+tailMotion+"\n");
            var head=pair.Cables[0].Points[0];PhysicalRopes.Release(carrier);await UniTask.Delay(1800);if(pair.Cables[0].Points[0].y>head.y-1f)throw new Exception("Detached cable head did not fall under gravity.");if(PhysicalRopes.Deployed(carrier))throw new Exception("Stow left the simulation registered.");
            File.AppendAllText(path,"PASS: detached upper cable endpoints fell under gravity and the released ropes no longer held doors open.\n");
        }
        private static void Capture(Aircraft carrier,Vector3 floor,string name)
        {
            var go=new GameObject("Rope review camera");var camera=go.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=65;camera.transform.position=carrier.transform.position+new Vector3(13,3,-12);camera.transform.LookAt((carrier.transform.position+floor)*.5f);
            var rt=new RenderTexture(1400,900,24);camera.targetTexture=rt;camera.Render();var old=RenderTexture.active;RenderTexture.active=rt;var tex=new Texture2D(1400,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1400,900),0,0);tex.Apply();RenderTexture.active=old;File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,name),tex.EncodeToPNG());camera.targetTexture=null;rt.Release();UnityEngine.Object.Destroy(rt);UnityEngine.Object.Destroy(tex);UnityEngine.Object.Destroy(go);
        }
    }
}
