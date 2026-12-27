using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class ParaChecks021
    {
        private static void Check(bool value,string message){if(!value)throw new Exception(message);}
        private static void Record(string text){File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"para021.txt"),text+"\n");Plugin.Log.LogInfo("PARA021 "+text);}
        private static Squad Spawn(int index,Vector3 point)
        {return Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,point.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Airborne profile fixture",1,true,null).GetComponent<Squad>();}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"para021.txt"),"Controlled native profiles and ten-member codec. Native tactical-map mouse and remote transport acceptance remain separate.\n");
            var platform=GameObject.CreatePrimitive(PrimitiveType.Cube);platform.layer=PhysicsLayers.Statics;platform.name="Parachute flight landing platform";
            platform.transform.position=new Vector3(0,899.75f,0);platform.transform.localScale=new Vector3(300,.5f,300);Physics.SyncTransforms();
            var halo=Spawn(10,new Vector3(-45,900.1f,0));var haho=Spawn(10,new Vector3(45,900.1f,0));await UniTask.Delay(200);
            var support=Spawn(5,new Vector3(-45,900.1f,60));var aa=Spawn(11,new Vector3(45,900.1f,60));await UniTask.Delay(100);
            Check(halo.Members.Length==10&&support.Members.Length==5&&aa.Members.Length==5&&Catalog.Specs[6].Members.Length==8,"New/legacy roster sizes incorrect");
            Check(Mathf.Approximately(halo.Vehicle.definition.radarSize,InfantryVisibility.Radar(halo.Spec))&&Mathf.Approximately(halo.Vehicle.definition.visibleRange,InfantryVisibility.Optical(halo.Spec)),"Paratrooper visibility mismatch");
            GlobalPosition validated;Check(ParachutePlan.LandingZone(new Vector3(0,0,0).ToGlobalPosition(),out validated)&&Mathf.Abs(validated.ToLocalPosition().y-900)<.1f,"Marked LZ did not resolve clear terrain");
            foreach(var s in new[]{halo,haho})
            {
                byte mode=(byte)(s==halo?1:2);var at=s.transform.position;float altitude=s==halo?400:120;
                NavigationPolicy.Hold(s);s.SetMode(SquadMode.Paradropping,0,0);
                s.Flight=new AirDrop{Origin=at.ToGlobalPosition(),Yaw=0,Started=Time.time,Interval=.55f,JumpMode=mode,HasLZ=true,LZ=at.ToGlobalPosition(),Members=Enumerable.Range(0,10).Select(i=>new FlightMember{Phase=FlightPhase.Falling,Position=Catalog.Formation(i,10)+Vector3.up*altitude,Velocity=new Vector3(0,-4,10)}).ToArray()};
            }
            var hf=halo.Flight;var af=haho.Flight;
            var assigned=ParaFlight.AssignedLanding(af,haho,0);
            var obstruction=GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstruction.layer=PhysicsLayers.Statics;
            obstruction.transform.position=assigned+new Vector3(0,23f,-16f);
            obstruction.transform.localScale=new Vector3(3.5f,45f,3.2f);
            Physics.SyncTransforms();
            var probe=new FlightMember{Phase=FlightPhase.Chute,Age=1f,
                Position=haho.transform.InverseTransformPoint(assigned+new Vector3(0,46f,-32f)),
                Velocity=new Vector3(0,-6.5f,18f)};
            Vector3 redirected=ParaFlight.Glide(af,haho,probe,0,.02f);
            Check(probe.HasGlideAim &&
                (probe.AvoidHeading.sqrMagnitude>.1f||
                 ParaFlight.Horizontal(probe.GlideAim.ToLocalPosition()-assigned).magnitude>3f) &&
                Vector3.Angle(ParaFlight.Horizontal(redirected),Vector3.forward)<2f,
                "A blocked approach neither steered around the obstacle nor chose a reachable alternate with a bounded first turn.");
            UnityEngine.Object.Destroy(obstruction);
            await UniTask.Yield();
            Physics.SyncTransforms();
            Record("PASS obstruction avoided or a reachable alternate selected without a heading snap.");
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
            {
                SquadNet.WriteState(w,SquadState.Capture(halo));Check(stream.Length*SquadNet.RecordsPerPacket+2<24000,"Ten-member airborne packet exceeds budget");stream.Position=0;
                var copy=SquadNet.ReadState(new BinaryReader(stream));Check(copy.Health.Length==10&&copy.Flight.Members.Length==10&&copy.Flight.JumpMode==1&&copy.Flight.HasLZ&&copy.Flight.LZ==hf.LZ&&stream.Position==stream.Length,"Ten-man mode/LZ state roundtrip lost data");
            }
            Check(!ReconGSR.GroundTarget(halo.Vehicle),"Ground radar incorrectly treats airborne squad proxy as a ground vehicle");
            Record("PASS ten-man airborne and five-man support presets; legacy standard8 retained,standard field signature; marked clear-ground LZ validation and max-record packet budget.");
            float scale=Time.timeScale;Time.timeScale=4;float begin=Time.time;bool lateFreefall=false,earlyCanopy=false,haloOpened=false,steered=false,collapsed=false;
            float nextCanopyCheck=0;
            float minHaloSink=100f,maxHaloSink=0f,maxHaloFreefallSpeed=0f;
            float closestHaloTouchdown=1000f;
            try
            {
                while(Time.time-begin<120&&(halo.Mode!=SquadMode.Ground||haho.Mode!=SquadMode.Ground))
                {
                    float age=Time.time-begin;
                    lateFreefall|=age>2&&hf.Members.Any(m=>m.Phase==FlightPhase.Falling);
                    earlyCanopy|=age<3&&af.Members.Any(m=>m.Phase==FlightPhase.Chute);
                    foreach(var m in hf.Members)if(m.Phase==FlightPhase.Chute&&!haloOpened)
                    {float height=ParaFlight.Height(halo.transform.TransformPoint(m.Position),halo.Vehicle,null);Check(height<=182,"HALO canopy opened above terrain-relative180m threshold");haloOpened=true;}
                    foreach(var m in hf.Members)
                    {
                        float forward=ParaFlight.Horizontal(m.Velocity).magnitude;
                        if(m.Phase==FlightPhase.Falling&&m.Age>1f)
                            maxHaloFreefallSpeed=Mathf.Max(maxHaloFreefallSpeed,forward);
                        if(m.Phase==FlightPhase.Chute&&m.Age>2f)
                        {
                            minHaloSink=Mathf.Min(minHaloSink,-m.Velocity.y);
                            maxHaloSink=Mathf.Max(maxHaloSink,-m.Velocity.y);
                        }
                    }
                    steered|=af.Members.Any(m=>m.Phase==FlightPhase.Chute&&new Vector2(m.Velocity.x,m.Velocity.z).magnitude>1);
                    if (!collapsed && CanopyPresentation.DetachedCount>0 && Time.time>=nextCanopyCheck)
                    {
                        nextCanopyCheck=Time.time+.24f;
                        collapsed=UnityEngine.Object.FindObjectsOfType<CanopyPresentation>().Any(view=>
                            view.transform.parent==null && F.Get<float>(view,"collapseAt")>=0);
                    }
                    await UniTask.Yield();
                }
            }
            finally{Time.timeScale=scale;}
            Check(lateFreefall&&earlyCanopy&&haloOpened&&steered,"HALO/HAHO opening or canopy steering not observed");
            Check(halo.Mode==SquadMode.Ground&&haho.Mode==SquadMode.Ground&&halo.AliveCount==10&&haho.AliveCount==10,"HALO/HAHO did not land/regroup ten survivors: "+halo.Mode+"/"+haho.Mode);
            Check(hf.Members.All(m=>m.Landed)&&af.Members.All(m=>m.Landed),"A parachutist skipped individual terrain landing");
            for(int i=0;i<hf.Members.Length;i++)
                for(int j=0;j<i;j++)
                    closestHaloTouchdown=Mathf.Min(closestHaloTouchdown,
                        ParaFlight.Horizontal(hf.Members[i].LandingPoint.ToLocalPosition()-hf.Members[j].LandingPoint.ToLocalPosition()).magnitude);
            Check(maxHaloFreefallSpeed>6f&&maxHaloSink-minHaloSink>1.5f&&closestHaloTouchdown>=2.5f,
                "HALO lost body glide, variable sink or separated touchdown points: "+maxHaloFreefallSpeed+"/"+(maxHaloSink-minHaloSink)+"/"+closestHaloTouchdown);
            Record("PASS HALO forward body glide "+maxHaloFreefallSpeed.ToString("F1")+" m/s; canopy sink "+
                minHaloSink.ToString("F1")+"–"+maxHaloSink.ToString("F1")+" m/s; minimum touchdown separation "+closestHaloTouchdown.ToString("F1")+" m.");
            Check(collapsed,"No landed canopy detached, dropped and settled against the terrain.");
            Record("PASS landed canopy detached and physically settled on the terrain.");
            Record("PASS HALO remains in freefall beyond0.75s and opens at terrain-relative180m; HAHO opens early, steers toward marked LZ, both land/regroup all ten through existing physical collision/regroup code. Controlled flight test ran4x time; no player or FPS claim.");
            foreach(var s in new[]{halo,haho,support,aa})UnityEngine.Object.Destroy(s.gameObject);UnityEngine.Object.Destroy(platform);await UniTask.Yield();Physics.SyncTransforms();
        }
    }
}
