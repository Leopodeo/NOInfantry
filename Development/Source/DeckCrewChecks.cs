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
            int count=0,total=0,moving=0;
            var roles=new HashSet<DeckJob>();
            var light=new GameObject("QA sun").AddComponent<Light>();
            light.type=LightType.Directional;light.intensity=2.1f;
            light.transform.rotation=Quaternion.Euler(53,15,0);
            using (var file = new StreamWriter(PathName,false))
            foreach(var d in Encyclopedia.i.ships)
            {
                if(!d || !d.unitPrefab) continue;
                var root=d.unitPrefab.transform;
                var air=root.GetComponentInChildren<Airbase>(true);
                int expected=DeckCrew.Profile(root).Length;
                file.WriteLine($"SHIP {d.unitName} profile={expected} mesh={root.GetComponent<MeshFilter>()?.sharedMesh?.name}");
                if(expected==0)continue;
                // The offline host has no mission. Instantiate the same hull as
                // SpawnShip without its mission airbase registration step.
                var ship=Object.Instantiate(d.unitPrefab,Vector3.zero,Quaternion.identity).GetComponent<Ship>();
                ship.gameObject.SetActive(true);
                var crew=ship.GetComponent<DeckCrew>();
                if(!crew)throw new Exception("Ship.OnEnable did not install the deck crew");
                if(ship.rb)ship.rb.constraints=RigidbodyConstraints.FreezeAll;
                if(air&&!ship.GetAirbase())throw new Exception("Ship has no attached airbase");
                crew.enabled=false;
                var parent=new GameObject("QA crew").transform;parent.SetParent(ship.transform,false);
                var list=new List<DeckHand>();
                DeckCrew.Populate(ship.transform,ship.GetAirbase(),parent,list);
                file.WriteLine("Posts after safety checks "+list.Count);
                foreach(var h in list)if(!DeckCrew.Clear(ship.transform,ship.GetAirbase(),h.Post))
                    throw new Exception("Aircraft lane obstructed");
                // In the menu scene the landscape intersects the origin.
                // Raise the display only after checking against native runway geometry.
                ship.transform.position=new Vector3(0,Datum.LocalSeaY+120,180);
                foreach(var hand in list)
                {

                    var before=hand.Head.localRotation;
                    hand.Pose(1.7f);
                    if(Quaternion.Angle(before,hand.Head.localRotation)<.01f)throw new Exception("Head did not turn");
                    file.WriteLine(hand.Post.Job+" "+hand.Root.localPosition);
                    roles.Add(hand.Post.Job);
                    if(!hand.Post.Mobile)continue;
                    moving++;
                    float nearest=float.MaxValue,furthest=0;
                    bool photographed=false;
                    var lift=hand.Post.Driving?hand.Root.Find("loader lift pallet"):null;
                    float low=100,high=0;
                    var last=hand.Root.localPosition;
                    for(int i=0;i<=720;i++)
                    {
                        float time=2+i*.1f;
                        hand.Request=CrewDuty.Routine;
                        if(i<360)hand.Assign(hand.Post.Driving?CrewDuty.Rearm:hand.Post.Job==DeckJob.Rescue?
                            CrewDuty.Respond:hand.Post.Job==DeckJob.Fuel?CrewDuty.Fuel:hand.Post.Job==DeckJob.Ordnance?
                            CrewDuty.Rearm:CrewDuty.Inspect,hand.Post.End);
                        hand.Commit(time);
                        hand.Pose(time);
                        if((hand.Root.localPosition-last).magnitude>.59f)throw new Exception("Route snapped "+hand.Post.Job);
                        last=hand.Root.localPosition;
                        if(lift)
                        {
                            low=Mathf.Min(low,lift.localPosition.y);
                            high=Mathf.Max(high,lift.localPosition.y);
                        }
                        var d0=Vector3.Distance(hand.Post.Local,hand.Root.localPosition);
                        nearest=Mathf.Min(d0,nearest);furthest=Mathf.Max(d0,furthest);
                        if(!photographed&&i==320&&count==0)
                        {
                            Capture(hand.Root,"deck-"+hand.Post.Job,hand.Post.Driving?2.1f:1f);
                            photographed=true;
                        }
                    }
                    if(nearest>.05f||Mathf.Abs(furthest-Vector3.Distance(hand.Post.Local,hand.Post.End))>.05f)
                        throw new Exception("Incomplete deck route: "+hand.Post.Job);
                    if(hand.Post.Driving&&(!lift||high-low<.5f))throw new Exception("Loader lift failed");

                }
                if(parent.GetComponentsInChildren<Collider>(true).Length!=0||parent.GetComponentsInChildren<Rigidbody>(true).Length!=0)throw new Exception("Unexpected physics objects");
                bool patrol=root.GetComponent<MeshFilter>()?.sharedMesh?.name=="patrolBoat1_main";
                if(patrol)
                {
                    if(list.Count!=2||list.Any(h=>h.Post.Job!=DeckJob.Watch))throw new Exception("Surf station count");
                    var watch=new CrewOperations(ship.transform,list,ship,null);
                    watch.Begin();watch.Alert(2);watch.Finish(2);
                    if(list.Any(h=>h.Duty!=CrewDuty.Shelter))throw new Exception("Watch missed alarm");
                    file.WriteLine("Surf watches and shelter PASS");
                }
                foreach(var h in list.Where(h=>h.Post.Job==DeckJob.Watch&&
                    (patrol||h.Post.Local.y>list[0].Post.Local.y+2f||h.Post.Local.z< -30&&count==5)))
                    Capture(h.Root,"gallery-"+count+"-"+list.IndexOf(h),1.75f);
                if(count==5&&list.Any(h=>h.Post.Job==DeckJob.Mechanic))
                    Capture(list.First(h=>h.Post.Job==DeckJob.Mechanic).Root,"cursor-port",3.9f);
                if(list.Count>0&&!patrol)
                {
                    var lead=list.First(h=>h.Post.Job==DeckJob.Director);
                    var job=new DeckTraffic.Station(lead);
                    var sample=new DeckTraffic.Contact { Ground=true,Throttle=.78f,Width=20,
                        Axis=Vector3.forward,Forward=Vector3.forward,End=Vector3.forward*130 };
                    void Expect(DeckCue desired,float at,bool blocked=false)
                    {
                        var cue=job.Decide(sample,blocked,at);
                        if(cue!=desired)throw new Exception("Expected "+desired+" at "+at+" got "+cue);
                        lead.Signal(cue,at,lead.Post.Yaw);lead.Pose(at+.44f);
                    }
                    if(air&&air.runways!=null&&air.runways.Any(r=>r.Takeoff))
                    {
                        sample.Position=new Vector3(5,0,-8);
                        Expect(DeckCue.Left,0);
                        sample.Position=new Vector3(0,0,-8);Expect(DeckCue.Ahead,.6f);
                        sample.Position=Vector3.zero;
                        bool occupied=DeckTraffic.Obstructs(sample,new Vector3(28,2,47),Vector3.left*16,6);
                        Expect(DeckCue.Stop,1.3f,occupied);
                        Expect(DeckCue.Ready,2);
                        var ready=lead.Left.localRotation;
                        if(count==0)Capture(lead.Root,"deck-ready");
                        Expect(DeckCue.Launch,3.4f);
                        if(Quaternion.Angle(ready,lead.Left.localRotation)<30)throw new Exception("Missing sweep");
                        Capture(lead.Root,"deck-"+count);
                        Expect(DeckCue.Idle,12);
                        sample.Velocity=Vector3.forward*9;Expect(DeckCue.Clear,13);
                        file.WriteLine("Runway alignment, crossing traffic hold, ready, single release, departure PASS");
                    }
                    if(air&&air.runways!=null&&air.runways.Any(r=>r.Landing))
                    {
                        job.Reset(13);
                        sample.Position=new Vector3(0,9,-100);sample.Recovery=true;sample.Ground=false;
                        Expect(DeckCue.OnSlope,13.1f);Expect(DeckCue.WaveOff,13.2f,true);
                        sample.Position+=Vector3.up*6;Expect(DeckCue.Lower,13.3f);
                        sample.Position-=Vector3.up*10;Expect(DeckCue.Lift,13.4f);
                        sample.Ground=true;Expect(DeckCue.Rollout,13.5f);
                        var follower=new DeckTraffic.Station(lead);
                        sample.Recovery=false;sample.Position=Vector3.zero;
                        job.Current=sample;sample.Position=Vector3.back*23;follower.Current=sample;
                        if(!DeckTraffic.Yields(follower,job,0,1)||DeckTraffic.Yields(job,follower,1,0))
                            throw new Exception("Departure queue reversed");
                        follower.Current.Recovery=true;
                        if(!DeckTraffic.Yields(job,follower,1,0))throw new Exception("Recovery did not take priority");
                        file.WriteLine("Recovery, wave-off, glide corrections, rollout, queue PASS");
                    }
                    job.Reset(14);
                    sample.Pad=true;sample.Ground=false;sample.Width=14;
                    sample.Position=new Vector3(-6,12,0);sample.Velocity=Vector3.zero;
                    Expect(DeckCue.Right,15);Expect(DeckCue.Hover,16,true);
                    sample.Position=Vector3.up*7;
                    Expect(DeckCue.Hover,17);Expect(DeckCue.Lower,18);
                    sample.Position=Vector3.up*2;Expect(DeckCue.Land,19);
                    if(!air)Capture(lead.Root,"deck-land");
                    sample.Ground=true;sample.Throttle=.1f;Expect(DeckCue.Land,20);Expect(DeckCue.Idle,23);
                    sample.Throttle=.6f;Expect(DeckCue.Stop,24,true);
                    Expect(DeckCue.Hover,25);Expect(DeckCue.Lift,26);
                    if(!air)Capture(lead.Root,"deck-shard",3.9f);
                    sample.Ground=false;sample.Position=Vector3.up*17;Expect(DeckCue.Clear,27);
                    file.WriteLine("Pad approach, hover, lower, touchdown, hold, lift, departure PASS");
                    var ops=new CrewOperations(ship.transform,list,ship,ship.GetAirbase());
                    var visit=new CrewOperations.Visit(null,100){Point=list[0].Post.Local};
                    visit.Observe(100,.3f,98,false,false,false);
                    visit.Observe(102,.7f,75,false,true,true);
                    ops.Begin();ops.Dispatch(visit,102);ops.Finish(102);
                    foreach(var role in new[]{DeckJob.Fuel,DeckJob.Ordnance,DeckJob.Mechanic,DeckJob.Tractor})
                        if(list.Any(h=>h.Post.Job==role)&&!list.Any(h=>h.Post.Job==role&&h.Duty!=CrewDuty.Routine))
                            throw new Exception("No service dispatch "+role);
                    ops.Begin();ops.Traffic(visit.Point,Vector3.forward,Vector3.up,12,true,true,true);ops.Finish(104);
                    if(!list.Any(h=>h.Duty==CrewDuty.Brace))throw new Exception("Missed downwash");
                    ops.Begin();ops.Alert(105);ops.Finish(105);
                    if(list.Any(h=>h.Post.Job!=DeckJob.Director&&h.Duty!=CrewDuty.Shelter))throw new Exception("No shelter");
                    visit.Observe(115,.2f,0,true,false,false);
                    ops.Begin();ops.Dispatch(visit,115);ops.Finish(115);
                    if(!list.Any(h=>h.Duty==CrewDuty.Respond))throw new Exception("No rescue response");
                    ops.Begin();ops.Finish(145);
                    if(list.Any(h=>h.Duty!=CrewDuty.Routine))throw new Exception("Emergency did not clear");
                    file.WriteLine("Service dispatch, wash, incoming alert, crash response and reset PASS");
                    var fuel=list.FirstOrDefault(h=>h.Post.Job==DeckJob.Fuel);
                    if(fuel!=null&&count==0)Capture(fuel.Root,"deck-service");
                    var rearm=list.FirstOrDefault(h=>h.Post.Job==DeckJob.Ordnance);
                    if(rearm!=null&&count==0)Capture(rearm.Root,"deck-rearm");
                    var watch=list.FirstOrDefault(h=>h.Post.Job==DeckJob.Watch);
                    if(watch!=null)Capture(watch.Root,"deck-watch-"+count);
                }
                if(list.Count!=expected||!patrol&&!list.Any(h=>h.Post.Mobile))file.WriteLine("MISSING JOB");
                total+=list.Count;count++;ship.transform.position=Vector3.down*(1500+count*400);
            }
            Object.Destroy(light.gameObject);
            string report=File.ReadAllText(PathName);
            if(count<7||roles.Count!=9||report.Contains("MISSING JOB"))throw new Exception("Incomplete deck population, see deck-crew-validation.txt");
            File.AppendAllText(PathName,$"PASS {count} stock ships, {total} decorative posts, {moving} full routes, {roles.Count} jobs, traffic-driven gestures, no physics components.\n");
        }
        internal static void Capture(Transform root,string name,float distance=1f)
        {
            CaptureAt(root.TransformPoint(new Vector3(2.1f,2.1f,3.8f)*distance),root.position+Vector3.up,name);
        }
        internal static void CaptureAt(Vector3 eye,Vector3 centre,string name)
        {
            var c=new GameObject("QA deck camera").AddComponent<Camera>();
            c.enabled=false;c.fieldOfView=45;c.farClipPlane=500;
            c.transform.position=eye;c.transform.LookAt(centre);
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


