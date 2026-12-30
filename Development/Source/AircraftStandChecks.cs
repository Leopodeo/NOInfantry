using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;
using NuclearOption.SavedMission;

namespace NOInfantry.Squads
{
    internal sealed partial class AirfieldCrew
    {
        internal static async UniTask AuditCustom(FactionHQ own,float surface)
        {
            using(var log=new StreamWriter(Path.Combine(BepInEx.Paths.GameRootPath,"custom-ground-crews.txt")){AutoFlush=true})
            {
                var def=Encyclopedia.i.aircraft.First(x=>x&&x.unitName.Contains("Ibis"));
                var floor=new Vector3(100,surface,125);
                Aircraft Spawn(Vector3 p)
                {
                    var load=new Loadout();
                    foreach(var set in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)load.WeaponSlots().Add(null);
                    var plane=Spawner.i.SpawnAircraft(null,def.unitPrefab,load,1,default(LiveryKey),
                        (p+Vector3.up*def.spawnOffset.y).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Mission aircraft start",1,1);
                    if(!plane)throw new Exception("Custom Ibis did not spawn");
                    plane.HQ.Value=own;
                    return plane;
                }
                Physics.SyncTransforms();
                // Observe the actual automatic creation and range culling.
                // This first phase never calls the site builder or planner.
                var originals=Camera.allCameras.Where(c=>c.CompareTag("MainCamera")).ToArray();
                foreach(var c in originals)c.tag="Untagged";
                var camera=new GameObject("Ground crew test camera").AddComponent<Camera>();
                camera.tag="MainCamera";
                camera.transform.position=floor+new Vector3(23,7,23);
                camera.transform.LookAt(floor);
                var start=Spawn(floor);
                var flying=Spawn(floor+new Vector3(0,200,125));
                await UniTask.Delay(900);
                var crew=sites.Find(c=>c&&c.detached&&c.custom.Exists(t=>SameStand(t,floor)));
                log.WriteLine($"Ibis {start.transform.position} initial {floor} offset={def.spawnOffset.y} AGL={start.radarAlt} sites={sites.Count}");
                if(!crew||crew.custom.Count!=1)throw new Exception("Missing parked aircraft start or airborne plane registered");
                float until=Time.time+4;
                while(Time.time<until&&(!crew.group||crew.hands.Count<2))await UniTask.Yield();
                if(!crew.group||crew.hands.Count<2)throw new Exception("The nearby ground start did not create an automatic service team");
                var f=crew.work.First(x=>SameStand(x.Spawn,floor));
                if(crew.NeedsCrew(f)||!f.Group.gameObject.activeInHierarchy)throw new Exception("No visible service team for the custom mission Ibis");
                DeckCrewChecks.Capture(f.Team[0].Root,"custom-stand",1.3f);
                var worker=f.Team[0].Root.position;
                var point=f.Spawn.position;
                var radial=Vector3.ProjectOnPlane(worker-point,Vector3.up).normalized;
                var side=Vector3.Cross(Vector3.up,radial);
                DeckCrewChecks.CaptureAt(worker+radial*6.6f+Vector3.up*3f-side*3.1f,
                    worker+Vector3.up*1.35f-radial*4.6f,"custom-ibis-crew");
                DeckCrewChecks.CaptureAt(point+Vector3.up*24f+new Vector3(4,0,38),
                    point+Vector3.up*1.5f,"custom-ibis-overview");
                int assigned=f.Team.Count;
                if(RegisterStand(floor+Vector3.forward*.6f,Vector3.forward)!=crew||crew.custom.Count!=1||f.Team.Count!=assigned)
                    throw new Exception("A repeated aircraft start created duplicate crews");
                log.WriteLine($"PASS custom ground spawn staffed ({assigned}), air start ignored, repeated spawn idempotent");
                for(int i=1;i<10;i++)RegisterStand(floor+Vector3.right*(25*i),Vector3.forward);
                until=Time.time+9;
                while(Time.time<until&&(crew.work.Count!=10||crew.work.Exists(crew.NeedsCrew)))await UniTask.Yield();
                if(crew.work.Count!=10||crew.work.Exists(crew.NeedsCrew))
                    throw new Exception("Initial bank of ten starts incomplete");
                // Place a delayed mission start directly in the path of a
                // trolley and ensure it moves, but a distant team is retained.
                var old=f.Group;
                var control=crew.work.OrderByDescending(w=>(w.Spawn.position-point).sqrMagnitude).First();
                var distant=control.Group;
                var cart=f.Team.Where(h=>h.Post.Cart).OrderBy(h=>h.Post.Gear.x).First();
                var late=crew.group.TransformPoint(cart.Post.Gear);
                if(RegisterStand(late,Vector3.forward)!=crew||crew.custom.Count!=11)
                    throw new Exception("Overlapping late start was not registered");
                if(old&&old.gameObject.activeInHierarchy||!distant||control.Group!=distant)
                    throw new Exception("Late spawn cleanup missed or removed the wrong team");
                until=Time.time+10;
                while(Time.time<until&&crew.work.Exists(crew.NeedsCrew))await UniTask.Yield();
                if(!f.Group||f.Group==old||!distant||control.Group!=distant)
                    throw new Exception("A displaced service strip did not recover independently");
                log.WriteLine("PASS late aircraft marker on a cart clears and repopulates the affected team only");
                float smallest=float.MaxValue;
                int total=0;
                foreach(var stand in crew.work)
                {
                    log.WriteLine($"stand at {stand.Spawn.position} crew={stand.Team.Count}");
                    if(crew.NeedsCrew(stand))throw new Exception("One or more quiet stands lost a team");
                    foreach(var h in stand.Team)
                    {
                        h.Pose(Time.time);
                        total++;
                        if(h.Stand!=stand.Spawn)throw new Exception("Mixed team");
                        WorkingStrip(h.Post,out var a,out var b);
                        int n=1+Mathf.CeilToInt((b-a).magnitude*4);
                        for(int k=0;k<=n;k++)
                        {
                            var p=Vector3.Lerp(a,b,k/(float)n);
                            if(crew.Reserved(crew.group.TransformPoint(p),.5f))throw new Exception("Late stand overlaps walkway");
                            foreach(var other in crew.hands)if(h!=other)
                            {
                                smallest=Mathf.Min(smallest,Mathf.Sqrt(DistanceToStrip(other.Post,p)));
                                if(other.Post.Cart)smallest=Mathf.Min(smallest,(other.Post.Gear-p).magnitude);
                            }
                        }
                    }
                }
                if(smallest<1.25f||total<=Limit||crew.work.Count!=11)throw new Exception($"Stand spacing or capacity failed {smallest} {total}");
                if(crew.group.GetComponentInChildren<Collider>(true))throw new Exception("Crew collision");
                log.WriteLine($"PASS eleven separate aircraft positions, {total} crew, minimum path / cart clearance {smallest:F2} m");
                camera.transform.position=floor+Vector3.up*2800;
                await UniTask.Delay(1000);
                if(crew.group||crew.hands.Count>0)throw new Exception("Off-camera custom teams not retired");
                camera.transform.position=floor+new Vector3(23,7,23);
                until=Time.time+6;
                while(Time.time<until&&(!crew.group||crew.hands.Count<2))await UniTask.Yield();
                if(!crew.group||crew.hands.Count<2||crew.custom.Count!=11)throw new Exception("Returning to the site lost stands or people");
                log.WriteLine("PASS camera departure released rigs and a return rebuilt them with the same eleven starts");
                camera.gameObject.SetActive(false);
                Destroy(camera.gameObject);
                foreach(var c in originals)if(c)c.tag="MainCamera";
                start.DisableUnit();flying.DisableUnit();
                crew.gameObject.SetActive(false);
            }
        }
    }
}
