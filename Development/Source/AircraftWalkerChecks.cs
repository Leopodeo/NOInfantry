using NuclearOption.SavedMission;
using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Native offline host only. No replacement for GroundSafe, aircraft speed,
    // cargo, the chosen terrain, path checks or the mission's physics queries.
    internal static class AircraftWalkerChecks
    {
        private static string Log=>Path.Combine(BepInEx.Paths.GameRootPath,"path-observer.txt");
        private static void Trace(string message)=>File.AppendAllText(Log,message+"\n");
        private sealed class Site
        {
            internal string Name;
            internal Aircraft Aircraft;
            internal Squad Team;
            internal GlobalPosition Ground;
            internal int Index,Mode;
            internal Vector3 Normal;
            internal bool Done,Rejected,Unsafe;
            internal float Out,Collected,Began,NextPrint,LastSample;
            internal int Doors,Glitches,AirErrors;
            internal float MaxGap,MaxStep,MaxVelocity;
            internal GlobalPosition[] Feet;
            internal bool[] WasOutside;
            internal string Status;
        }

        private static bool Down(Vector3 p,out RaycastHit hit,float distance=30f)
        {
            return Physics.Raycast(p,Vector3.down,out hit,distance,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,
                QueryTriggerInteraction.Ignore)&&hit.point.y>Datum.LocalSeaY+.5f;
        }
        private static bool FindTerrain(List<Site> sites,Site place,bool mountain)
        {
            // Search the mission terrain by gradient and clearance. No stored
            // map locations, terrain names, hard-coded solutions or proxy floors.
            var rng=new System.Random(387+place.Index*37);
            int supported=0;
            for(int i=0;i<22000;i++)
            {
                float extent=i<2000?3800f:18000f;
                var start=new Vector3((float)(rng.NextDouble()*2-1)*extent,Datum.LocalSeaY+4200f,(float)(rng.NextDouble()*2-1)*extent);
                if(!Down(start,out var h,4800f))continue;
                supported++;
                if(h.collider.attachedRigidbody!=null||WalkSurface.Owner(h.collider)!=null)continue;
                float elevation=h.point.y-Datum.LocalSeaY;
                float angle=Vector3.Angle(h.normal,Vector3.up);
                if(mountain?(elevation<180f||angle<15f||angle>23f):(angle<3f||angle>8.5f))continue;
                if(sites.Any(s=>ParaFlight.Horizontal(s.Ground.ToLocalPosition()-h.point).sqrMagnitude<680f*680f))continue;
                bool ok=true;
                for(int j=0;j<12;j++)
                {
                    var q=h.point+Quaternion.AngleAxis(j*30f,Vector3.up)*Vector3.forward*(j%2==0?13f:27f);
                    if(!Down(q+Vector3.up*22f,out var e,50f)||e.normal.y<.76f||
                       Mathf.Abs(Vector3.Dot(e.point-h.point,h.normal))>(j%2==0?1.6f:4.7f))
                    {ok=false;break;}
                }
                if(!ok)continue;
                place.Normal=h.normal;
                place.Ground=h.point.ToGlobalPosition();
                Trace($"SURFACE {place.Name} {h.collider.name} h={elevation:F1} grade={angle:F1} at={h.point:F1}");
                return true;
            }
            Trace($"SEARCH {place.Name} no match, support count={supported} sea={Datum.LocalSeaY}");
            return false;
        }
        private static void Check(bool success,string error)
        {
            if(!success)throw new InvalidOperationException(error);
        }
        private static async UniTask Prepare(Site p,FactionHQ own,string model,float y)
        {
            bool ibis=model=="Ibis";
            var ground=p.Ground.ToLocalPosition();
            if(p.Name.EndsWith("pad"))
            {
                var pad=Encyclopedia.i.buildings.First(d=>d?.unitPrefab!=null&&
                    (d.unitName.IndexOf("helipad",StringComparison.OrdinalIgnoreCase)>=0||d.name.IndexOf("helipad",StringComparison.OrdinalIgnoreCase)>=0)&&
                    d.unitPrefab.GetComponentInChildren<Hangar>(true)!=null);
                var b=Spawner.i.SpawnBuilding(pad.unitPrefab,p.Ground,Quaternion.identity,own,null,"Test helipad",false,
                    default(NuclearOption.SavedMission.SavedBuilding.FactoryOptions));
                await UniTask.Delay(200);
                Physics.SyncTransforms();
                var hangar=b.GetComponentInChildren<Hangar>(true);
                var top=hangar.GetSpawnTransform().position;
                Check(Down(top+Vector3.up*5f,out var h),"No collision support on helipad");
                Trace($"PAD {model} def={pad.unitName} spawn={top:F2} hit={h.collider.name} dy={h.point.y-ground.y:F3}");
                ground=h.point;
                p.Ground=ground.ToGlobalPosition();
            }
            var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains(model));
            var loadout=new Loadout();
            foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var side=Vector3.Cross(p.Normal,Vector3.up);
            var axis=side.sqrMagnitude>.0001f?side.normalized:Vector3.forward;
            if(side.sqrMagnitude>.0001f&&Environment.GetCommandLineArgs().Contains("--infantry-grade030"))
                axis=Vector3.ProjectOnPlane(model=="Ibis"?Vector3.down:Vector3.up,p.Normal).normalized;
            var rotation=Quaternion.LookRotation(axis,p.Normal);
            var a=p.Aircraft=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),
                (ground+p.Normal*(ibis?2.45f:4.4f)).ToGlobalPosition(),rotation,Vector3.zero,null,null,"Ground transfer "+p.Name,1,1);
            a.HQ.Value=own;
            // Let the landing gear settle instead of parking a rotorcraft
            // while its suspension is rebounding from spawn.
            float settle=Time.time;
            await UniTask.Delay(600);
            while(Time.time-settle<6f&&(!Transport.GroundSafe(a)||a.rb.velocity.magnitude>.25f))
                await UniTask.Yield();
            // Stabilize an unattended transport in its parked attitude. Keep
            // the actual cargo ramp physical, and check the game's IsLanded().
            UnitRegistry.persistentUnitLookup[a.persistentID]=new PersistentUnit(a,a.persistentID);
            foreach(var rb in a.GetAllParts().Where(e=>e!=null&&e.rb!=null).Select(e=>e.rb).Distinct())rb.isKinematic=true;
            foreach(var ramp in Dismount.RampDoors(a).OfType<CargoRamp>())
            {
                var body=F.Get<AeroPart>(ramp,"rampPart").rb;
                body.isKinematic=false;body.useGravity=true;
            }
            if(!a.rb.isKinematic)
            {
                a.rb.isKinematic=true;
                Trace($"Root stabilized {p.Name}");
            }
            DoorRouting.Set(a,DoorOperation.Ground,p.Mode);
            DoorRouting.Set(a,DoorOperation.Pickup,p.Mode);
            int type=Array.FindIndex(Catalog.Specs,s=>s.Key=="STANDARD_SQUAD");
            p.Team=IndirectChecks068.Spawn(type,ground+Vector3.up*.15f-axis*18f,own);
            await UniTask.Delay(150);
            var s=p.Team;
            NavigationPolicy.Hold(s);
            s.HoldFire=true;
            s.SetMode(SquadMode.Carried,a.persistentID.Id,0);
            p.Feet=new GlobalPosition[s.Members.Length];p.WasOutside=new bool[s.Members.Length];
            Trace($"SPAWN {p.Name} mode={DoorRouting.Name(p.Mode)} landed={a.IsLanded()} radar={F.Get<float>(a,"radarAlt"):F2} speed={F.Get<float>(a,"speed"):F2} live={s.AliveCount} seats={Transport.SeatsUsed(a)}");
        }

        private static void Measure(Site p,float t)
        {
            var s=p.Team;
            var a=p.Aircraft;
            if(p.Done)return;
            if(!a||a.disabled||!s||s.Vehicle.disabled||s.AliveCount!=p.Feet.Length)
            {
                p.Status="lost carrier or passenger";p.Done=true;return;
            }
            p.MaxVelocity=Mathf.Max(p.MaxVelocity,a.rb.velocity.magnitude);
            if(!Transport.GroundSafe(a)&&!p.Unsafe)
            {
                Trace($"UNSAFE {p.Name} t={t:F2} landed={a.IsLanded()} speed={F.Get<float>(a,"speed"):F2} v={a.rb.velocity:F1} kin={a.rb.isKinematic} radar={F.Get<float>(a,"radarAlt"):F2}");
                p.Unsafe=true;
            }
            if(s.Mode==SquadMode.Deploying&&s.Deployment!=null)
                p.Doors|=DoorRouting.Bit(s.Deployment.Portal);
            if(p.Began>0f&&s.Mode!=SquadMode.Boarding&&s.Mode!=SquadMode.Carried)
            {
                Trace($"ABORT {p.Name} t={t:F2} state={s.Mode} speed={F.Get<float>(a,"speed"):F2} velocity={a.rb.velocity:F2} radar={F.Get<float>(a,"radarAlt"):F2}");
                p.Status="pickup cancelled";p.Done=true;return;
            }
            for(int i=0;i<s.Members.Length;i++)
            {
                bool outside=s.Mode==SquadMode.Ground||
                   s.Mode==SquadMode.Deploying&&s.Deployment!=null&&s.Deployment.Outside(i)||
                   s.Mode==SquadMode.Boarding&&s.Boarding!=null&&
                   (s.Boarding.Phases[i]==0||s.Boarding.Phases[i]>=6);
                var foot=s.Members[i].Part.transform.position;
                if(outside&&p.WasOutside[i])
                {
                    float d=ParaFlight.Horizontal(foot-p.Feet[i].ToLocalPosition()).magnitude;
                    p.MaxStep=Mathf.Max(p.MaxStep,d);
                    if(d>10f*(t-p.LastSample+Time.fixedDeltaTime)+.12f)
                    {
                        if(p.Glitches++<3)Trace($"JUMP {p.Name}/{i} {s.Mode} t={t:F2} d={d:F2} dt={t-p.LastSample:F3} pos={foot-a.transform.position:F2}");
                    }
                    if(Down(foot+Vector3.up*3f,out var floor,8f))
                    {
                        float gap=foot.y-floor.point.y;
                        p.MaxGap=Mathf.Max(p.MaxGap,Mathf.Abs(gap));
                        if((gap<-.18f||gap>.42f)&&s.Mode==SquadMode.Ground)
                        {
                            if(p.AirErrors++<3)Trace($"HEIGHT {p.Name}/{i} t={t:F2} error={gap:F2} collider={floor.collider.name}");
                        }
                    }
                }
                p.WasOutside[i]=outside;
                p.Feet[i]=foot.ToGlobalPosition();
            }
            p.LastSample=t;
            if(s.Mode==SquadMode.Ground&&p.Out==0)
            {
                p.Out=t;
                NavigationPolicy.Hold(s);
                Trace($"OUT {p.Name} t={t:F2} at={s.transform.position-a.transform.position:F2} alive={s.AliveCount} seats={Transport.SeatsUsed(a)}");
            }
            if(p.Out>0f&&t-p.Out>2f&&p.Began<=0f)
            {
                p.Began=t;
                string result=Transport.Execute(a,0);
                Trace($"PICKUP {p.Name} t={t:F2} {result} mode={s.Mode} portals="+(s.Boarding?.Portals==null?"-":string.Join(",",s.Boarding.Portals)));
                if(s.Mode!=SquadMode.Boarding){p.Status=result;p.Done=true;}
            }
            if(p.Began>0f&&s.Mode==SquadMode.Carried)
            {
                p.Collected=t;
                p.Done=true;
                if(s.CarrierId!=a.persistentID.Id||Transport.SeatsUsed(a)!=p.Feet.Length||Transport.Carried(a).Count(u=>u==s)!=1)
                    p.Status="cargo identity/count mismatch";
            }
            if(t>p.NextPrint)
            {
                if(t>=20f&&s.Deployment!=null)
                {
                    for(int i=0;i<s.Members.Length;i++)
                    {
                        var expected=s.transform.TransformPoint(GroundFormation.DeploymentSlot(s,i));
                        var actual=s.Members[i].Part.transform.position;
                        var d=ParaFlight.Horizontal(expected-actual).magnitude;
                        if(d<.28f)continue;
                        var free=WalkSurface.Free(actual,s.Vehicle,a);
                        var line=WalkSurface.Step(actual,expected,s.Vehicle,a,.04f,out _);
                        var obstacles=string.Join(",",Physics.OverlapSphere(actual+Vector3.up*.83f,.8f,WalkSurface.Mask,QueryTriggerInteraction.Ignore).Where(c=>!WalkSurface.Ignore(c,s.Vehicle,a)).Select(c=>c.name));
                        Trace($"MISS {p.Name}/{i} t={t:F2} off={d:F2} left={expected-actual:F2} free={free} line={line} hits={obstacles}");
                    }
                }
                p.NextPrint=t+10f;
                Trace($"STEP {p.Name} t={t:F1} mode={s.Mode} at={s.transform.position-a.transform.position:F1} ph="+
                    (s.Boarding==null?"-":string.Join(",",s.Boarding.Phases)));
            }
        }
        internal static async UniTask Run(FactionHQ own,float y)
        {
            File.WriteAllText(Log,"Aircraft transfers, native host, surface and identity checks.\n");
            var list=new List<Site>();
            int mode=Environment.GetCommandLineArgs().Contains("--infantry-both030")?3:
                Environment.GetCommandLineArgs().Contains("--infantry-all030")?4:0;
            foreach(string model in new[]{"Ibis","Tarantula"})
                foreach(string kind in new[]{"flat","terrain","mountain","helipad"})
                {
                    var p=new Site{Name=model+"-"+kind,Index=list.Count,Mode=mode,Normal=Vector3.up};
                    if(kind=="terrain"||kind=="mountain")
                    {
                        Check(FindTerrain(list,p,kind=="mountain"),"No qualifying terrain for "+p.Name);
                    }
                    else p.Ground=new Vector3(model=="Ibis"?-420:420,y,kind=="flat"?-420:420).ToGlobalPosition();
                    list.Add(p);
                    await Prepare(p,own,model,y);
                }
            await UniTask.Delay(2900);
            if(mode==0)
            {
                // Place a steep bank through every proposed ramp landing, then
                // clear it. A rejected request must not consume any passenger.
                foreach(var test in list.Where(e=>e.Name.EndsWith("-flat")))
                {
                    var a=test.Aircraft;
                    int seats=Transport.SeatsUsed(a);
                    var bank=GameObject.CreatePrimitive(PrimitiveType.Cube);
                    bank.name="Steep ramp approach";
                    bank.layer=PhysicsLayers.Statics;
                    var yaw=Quaternion.Euler(0,a.transform.eulerAngles.y,0);
                    var pos=a.transform.position+yaw*new Vector3(test.Name.StartsWith("Ibis")?-4.8f:-5.5f,0,-34f);
                    pos.y=test.Ground.ToLocalPosition().y+1.5f;
                    bank.transform.SetPositionAndRotation(pos,yaw*Quaternion.AngleAxis(61f,Vector3.forward));
                    bank.transform.localScale=new Vector3(8f,.3f,40f);
                    Physics.SyncTransforms();
                    string reason=Transport.Execute(a,1);
                    bank.SetActive(false);
                    UnityEngine.Object.Destroy(bank);
                    Physics.SyncTransforms();
                    Trace($"BANK {test.Name} before={seats} after={Transport.SeatsUsed(a)} mode={test.Team.Mode} result={reason}");
                    Check(test.Team.Mode==SquadMode.Carried&&seats==test.Team.AliveCount&&seats==Transport.SeatsUsed(a),
                        "Unsafe bank consumed a squad on "+test.Name);
                }
            }
            foreach(var p in list)
            {
                var a=p.Aircraft;
                string answer=Transport.Execute(a,1);
                Trace($"ORDER {p.Name} landed={a.IsLanded()} radar={F.Get<float>(a,"radarAlt"):F2} speed={F.Get<float>(a,"speed"):F2} result={answer} mode={p.Team.Mode}");
                if(p.Team.Mode!=SquadMode.Deploying){p.Status=answer;p.Done=true;p.Rejected=true;}
            }
            float start=Time.time;
            Time.timeScale=2f;
            var selected=Environment.GetCommandLineArgs().Contains("--infantry-heavy031")?list[5]:list[1];
            var deck=Cabin.For(selected.Aircraft);
            using var observer=MotionCamera031.Open(selected.Aircraft.transform,
                new Vector3(0,deck.Floor+.35f,deck.Rear-1.68f),
                new Vector3(2.42f,-.21f,-3.48f),"ramp");
            while(list.Any(p=>!p.Done)&&Time.time-start<120f)
            {
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                observer?.Tick(selected.Team);
                foreach(var p in list)Measure(p,Time.time-start);
            }
            int failures=0;
            foreach(var p in list)
            {
                bool pass=p.Done&&p.Status==null&&p.Collected>0f&&p.Out<40f&&p.Glitches==0&&p.AirErrors==0;
                Trace($"{(pass?"PASS":"FAIL")} {p.Name} out={p.Out:F2} in={Mathf.Max(0f,p.Collected-p.Began):F2} v={p.MaxVelocity:F2} mask={p.Doors} jumps={p.Glitches} maxStep={p.MaxStep:F2} unsupported={p.AirErrors} maxHeightError={p.MaxGap:F2} {p.Status}");
                if(!pass)failures++;
            }
            Check(failures==0,failures+" aircraft ground transfers failed");
        }
    }
}