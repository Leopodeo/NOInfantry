using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static class DeckCrewChecks
    {
        private static string PathName=>Path.Combine(BepInEx.Paths.GameRootPath,"deck-crew-validation.txt");
        internal static async UniTask Run()
        {
            await UniTask.Yield();
            int count=0,total=0;
            var light=new GameObject("QA sun").AddComponent<Light>();
            light.type=LightType.Directional;light.intensity=2.1f;
            light.transform.rotation=Quaternion.Euler(53,15,0);
            using (var file = new StreamWriter(PathName,false))
            foreach(var d in Encyclopedia.i.ships)
            {
                if(!d || !d.unitPrefab) continue;
                var root=d.unitPrefab.transform;
                var air=root.GetComponentInChildren<Airbase>(true);
                if(!air)continue;
                int expected=DeckCrew.Profile(root).Length;
                file.WriteLine($"SHIP {d.unitName} profile={expected} mesh={root.GetComponent<MeshFilter>()?.sharedMesh?.name}");
                if(expected==0)continue;
                // The offline host has no mission. Instantiate the same hull as
                // SpawnShip without its mission airbase registration step.
                var ship=Object.Instantiate(d.unitPrefab,new Vector3(450*count,Datum.LocalSeaY+35,180),Quaternion.identity).GetComponent<Ship>();
                ship.gameObject.SetActive(true);
                var crew=ship.GetComponent<DeckCrew>();
                if(!crew)throw new Exception("Ship.OnEnable did not install the deck crew");
                if(ship.rb)ship.rb.constraints=RigidbodyConstraints.FreezeAll;
                if(!ship.GetAirbase())throw new Exception("Ship has no attached airbase");
                crew.enabled=false;
                var parent=new GameObject("QA crew").transform;parent.SetParent(ship.transform,false);
                var list=new List<DeckHand>();
                DeckCrew.Populate(ship.transform,ship.GetAirbase(),parent,list);
                file.WriteLine("Posts after safety checks "+list.Count);
                foreach(var hand in list)
                {
                    if(!DeckCrew.Clear(ship.transform,ship.GetAirbase(),hand.Post))throw new Exception("Aircraft lane obstructed");
                    var before=hand.Head.localRotation;
                    hand.Pose(1.7f,.1f);
                    if(Quaternion.Angle(before,hand.Head.localRotation)<.01f)throw new Exception("Head did not turn");
                    file.WriteLine(hand.Post.Job+" "+hand.Root.localPosition);
                }
                if(parent.GetComponentsInChildren<Collider>(true).Length!=0||parent.GetComponentsInChildren<Rigidbody>(true).Length!=0)throw new Exception("Unexpected physics objects");
                if(list.Count>0)
                {
                    var lead=list.First(h=>h.Post.Job==DeckJob.Director);
                    if(lead.Observe(lead.Root.forward*14,-lead.Root.forward*20,9)||
                        lead.Observe(Vector3.zero,Vector3.zero,9)||
                        !lead.Observe(lead.Root.forward*30,-lead.Root.forward*10,9))
                        throw new Exception("Aircraft proximity or swept envelope failed");
                    var rest=lead.Left.localRotation;
                    for(int i=1;i<=16;i++)lead.Pose(i*.1f,.1f);
                    if(Quaternion.Angle(rest,lead.Left.localRotation)<30)throw new Exception("Launch signal did not animate");
                    Capture(lead.Root,"deck-"+count);
                    var fuel=list.FirstOrDefault(h=>h.Post.Job==DeckJob.Fuel);
                    if(fuel!=null&&count==0)Capture(fuel.Root,"deck-service");
                    var rearm=list.FirstOrDefault(h=>h.Post.Job==DeckJob.Ordnance);
                    if(rearm!=null&&count==0)Capture(rearm.Root,"deck-rearm");
                    var watch=list.FirstOrDefault(h=>h.Post.Job==DeckJob.Watch);
                    if(watch!=null)Capture(watch.Root,"deck-watch-"+count);
                }
                if(list.Select(h=>h.Post.Job).Distinct().Count()!=4)file.WriteLine("MISSING JOB");
                total+=list.Count;count++;
            }
            Object.Destroy(light.gameObject);
            string report=File.ReadAllText(PathName);
            if(count<5||total<25||report.Contains("MISSING JOB"))throw new Exception("Incomplete deck population, see deck-crew-validation.txt");
            File.AppendAllText(PathName,$"PASS {count} stock flight decks, {total} decorative posts, all jobs, moving arm and head, no physics components.\n");
        }
        static void Capture(Transform root,string name)
        {
            var c=new GameObject("QA deck camera").AddComponent<Camera>();
            c.enabled=false;c.fieldOfView=45;c.farClipPlane=500;
            c.transform.position=root.TransformPoint(new Vector3(2.1f,2.1f,3.8f));c.transform.LookAt(root.position+Vector3.up);
            var rt=new RenderTexture(1056,594,24);
            var image=new Texture2D(1056,594,TextureFormat.RGB24,false);
            var old=RenderTexture.active;
            try
            {
                c.targetTexture=rt;c.Render();RenderTexture.active=rt;
                image.ReadPixels(new Rect(0,0,1056,594),0,0);image.Apply();
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,name+".png"),image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=old;c.targetTexture=null;rt.Release();
                Object.Destroy(rt);Object.Destroy(image);Object.Destroy(c.gameObject);
            }
        }
    }
}
