using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class HahoApproachChecks028
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"haho028.txt");
        private static void Check(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
        private static void Log(string message)
        {
            File.AppendAllText(Report,message+Environment.NewLine);
            Plugin.Log.LogInfo("HAHO028 "+message);
        }

        private static Squad Drop(Vector3 lz,Vector3 start)
        {
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[10].unitPrefab,lz.ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,null,"HAHO approach fixture",1,true,null);
            var squad=unit.GetComponent<Squad>();
            NavigationPolicy.Hold(squad);
            squad.SetMode(SquadMode.Paradropping,0,0);
            squad.Flight=new AirDrop{Origin=lz.ToGlobalPosition(),Yaw=0,Started=Time.time,JumpMode=2,HasLZ=true,LZ=lz.ToGlobalPosition(),
                Members=Enumerable.Range(0,10).Select(i=>new FlightMember{
                    Phase=FlightPhase.Falling,Position=start-lz+Catalog.Formation(i,10),Velocity=new Vector3(0,-4f,17f)}).ToArray()};
            return squad;
        }

        private static void Capture(Transform soldier,string name,bool wing)
        {
            var go=new GameObject("HAHO visual review camera");
            var camera=go.AddComponent<Camera>();camera.enabled=false;camera.fieldOfView=42;
            var at=soldier.position;
            camera.transform.position=at+soldier.rotation*(wing?new Vector3(5.3f,3.7f,9.1f):new Vector3(1.9f,.2f,3.2f));
            camera.transform.LookAt(at+Vector3.up*(wing?3.6f:1.1f));
            var target=new RenderTexture(1320,920,24);
            camera.targetTexture=target;
            var old=RenderTexture.active;
            camera.Render();RenderTexture.active=target;
            var image=new Texture2D(1320,920,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,1320,920),0,0);
            image.Apply();
            File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,name),image.EncodeToPNG());
            RenderTexture.active=old;camera.targetTexture=null;target.Release();
            UnityEngine.Object.Destroy(target);UnityEngine.Object.Destroy(image);UnityEngine.Object.Destroy(go);
        }

        internal static async UniTask Run()
        {
            File.WriteAllText(Report,"Native ten-person HAHO approaches and rendered rig checks.\n");
            var ground=GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.layer=PhysicsLayers.Statics;
            ground.transform.position=new Vector3(0,899.75f,-20);
            ground.transform.localScale=new Vector3(1000,.5f,1000);
            ground.GetComponent<Renderer>().sharedMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit"))
                {color=new Color(.38f,.38f,.29f)};
            var ridge=GameObject.CreatePrimitive(PrimitiveType.Cube);
            ridge.layer=PhysicsLayers.Statics;
            ridge.transform.position=new Vector3(245,932f,-140);
            ridge.transform.localScale=new Vector3(30f,64f,16f);
            Physics.SyncTransforms();
            var mainCameras=Camera.allCameras.Where(c=>c.CompareTag("MainCamera")).ToArray();
            foreach(var camera in mainCameras)camera.tag="Untagged";
            var observer=new GameObject("HAHO rig fixture viewer").AddComponent<Camera>();
            observer.tag="MainCamera";observer.cullingMask=0;observer.depth=-100f;
            observer.transform.position=new Vector3(-220,1055f,10f);
            float distanceSetting=Plugin.AnimationDistance.Value;
            bool budget=Plugin.OffscreenAnimationBudget.Value;
            float scale=Time.timeScale;
            try
            {
                Plugin.AnimationDistance.Value=10000;
                Plugin.OffscreenAnimationBudget.Value=false;
                var lz=new Vector3(-220,900.05f,0);
                var high=Drop(lz,lz+Vector3.up*155f-Vector3.forward*16f);
                var farMark=new Vector3(245,900.05f,0);
                var far=Drop(farMark,farMark+Vector3.up*116f-Vector3.forward*320f);
                var overhead=Drop(lz+Vector3.forward*200f,lz+Vector3.forward*200f+Vector3.up*600f);
                for(int i=7;i<10;i++)overhead.Flight.Members[i].Position+=new Vector3(0,-180f,-120f);
                var overheadFlight=overhead.Flight;float turns=0;Vector3 previousHeading=Vector3.zero;
                var highFlight=high.Flight;
                var farFlight=far.Flight;
                var touchdown=new Vector3?[2,10];
                var finalSpeed=new float[2,10];
                bool body=false,gate=false,avoided=false,grip=false,wide=false;
                float shallowest=float.PositiveInfinity,steepest=0;
                float begin=Time.time;
                while(Time.time-begin<115f&&(high.Mode!=SquadMode.Ground||far.Mode!=SquadMode.Ground||overhead.Mode!=SquadMode.Ground))
                {
                    var lead=overheadFlight.Members[0];if(lead.Phase==FlightPhase.Chute){var heading=ParaFlight.Horizontal(lead.Velocity);if(heading.magnitude>1){heading.Normalize();if(previousHeading.sqrMagnitude>.1f)turns+=Vector3.Angle(previousHeading,heading);previousHeading=heading;}}
                    var member=highFlight.Members[0];
                    var soldier=high.Members[0].Part.transform;
                    if(!body&&member.Phase==FlightPhase.Falling&&member.Age>.6f)
                    {
                        Check(ParaFlight.Horizontal(member.Velocity).magnitude>18f,"HAHO body flight lost its forward speed.");
                        Capture(soldier,"haho-body-028.png",false);
                        body=true;
                    }
                    if(!grip&&member.Phase==FlightPhase.Chute&&member.Age>.85f)
                    {
                        var view=highFlight.CanopyFor(0);
                        var suspension=view==null?null:view.GetComponent<RamAirSuspension>();
                        var left=soldier.GetComponentsInChildren<Transform>().FirstOrDefault(t=>t.name=="Palm_L");
                        var right=soldier.GetComponentsInChildren<Transform>().FirstOrDefault(t=>t.name=="Palm_R");
                        if(suspension!=null&&left!=null&&right!=null&&
                            Vector3.Distance(suspension.LeftHand,left.position)<.025f&&
                            Vector3.Distance(suspension.RightHand,right.position)<.025f)
                        {
                            Capture(soldier,"haho-canopy-028.png",true);
                            Capture(soldier,"haho-grips-028.png",false);
                            grip=true;
                            Time.timeScale=4;
                        }
                    }
                    gate|=highFlight.Members.Any(m=>m.HasApproachGate);
                    avoided|=farFlight.Members.Any(m=>m.AvoidHeading.sqrMagnitude>.1f);
                    for(int group=0;group<2;group++)
                    {
                        var flight=group==0?highFlight:farFlight;
                        var squad=group==0?high:far;
                        for(int i=0;i<flight.Members.Length;i++)
                        {
                            var m=flight.Members[i];
                            if(m.Phase==FlightPhase.Chute)
                            {
                                var point=squad.transform.TransformPoint(m.Position);
                                float forward=ParaFlight.Horizontal(m.Velocity).magnitude;
                                if(m.Age>1.5f&&point.y>lz.y+14f&&forward>5f)
                                {
                                    float gradient=-m.Velocity.y/forward;
                                    shallowest=Mathf.Min(shallowest,gradient);
                                    steepest=Mathf.Max(steepest,gradient);
                                }
                                float height=point.y-900f;
                                if(height>0&&height<12f)
                                {
                                    float speed=ParaFlight.Horizontal(m.Velocity).magnitude;
                                    finalSpeed[group,i]=speed;
                                    wide|=speed>5f;
                                }
                            }
                            if(m.Landed&&!touchdown[group,i].HasValue)
                                touchdown[group,i]=m.LandingPoint.ToLocalPosition();
                        }
                    }
                    if(Time.time-begin>5f&&Time.timeScale<4f)Time.timeScale=4;
                    await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                }
                bool landingQuality=true;
                for(int group=0;group<2;group++)
                {
                    var squad=group==0?high:far;
                    var flight=group==0?highFlight:farFlight;
                    float nearest=1000f,maxMiss=0f,sumMiss=0f,slowest=1000f;
                    for(int i=0;i<flight.Members.Length;i++)
                    {
                        Check(touchdown[group,i].HasValue,"Missing touchdown for group "+group+", member "+i+" phase "+flight.Members[i].Phase);
                        var point=touchdown[group,i].Value;
                        float miss=ParaFlight.Horizontal(point-ParaFlight.AssignedLanding(flight,squad,i)).magnitude;
                        maxMiss=Mathf.Max(maxMiss,miss);sumMiss+=miss;
                        slowest=Mathf.Min(slowest,finalSpeed[group,i]);
                        for(int j=0;j<i;j++)
                            nearest=Mathf.Min(nearest,ParaFlight.Horizontal(point-touchdown[group,j].Value).magnitude);
                    }
                    Log("Group "+group+" survivors="+squad.AliveCount+" phase="+squad.Mode+
                        " minimum spacing="+nearest.ToString("F1")+" m mean/max LZ slot error="+(sumMiss/10f).ToString("F1")+
                        "/"+maxMiss.ToString("F1")+" m slowest measured final forward speed="+slowest.ToString("F1")+" m/s.");
                    Check(squad.AliveCount==10&&squad.Mode==SquadMode.Ground,"A full HAHO group failed to land and regroup.");
                    landingQuality&=nearest>=2.55f&&slowest>=0f&&slowest<=8f&&sumMiss/10f<24f&&maxMiss<49f;
                }
                Check(overhead.Mode==SquadMode.Ground&&overhead.AliveCount==10,"600m overhead / late-member group failed to land");
                float overheadMiss=0;for(int i=0;i<10;i++)overheadMiss=Mathf.Max(overheadMiss,ParaFlight.Horizontal(overheadFlight.Members[i].LandingPoint.ToLocalPosition()-ParaFlight.AssignedLanding(overheadFlight,overhead,i)).magnitude);
                Check(turns<540f&&overheadMiss<35f,"Overhead group circled excessively or late members landed isolated: "+turns+" deg / "+overheadMiss+"m");
                Log("600m overhead with3 lower/late members: all10 survivors, maximum slot error="+overheadMiss+"m, leader canopy turning="+turns+"deg, total simulated="+(Time.time-begin)+"s.");
                Check(landingQuality,"Landing dispersion, forward flare or marked approach accuracy outside fixture bounds.");
                Check(body&&gate&&avoided&&grip&&wide&&steepest-shallowest>.22f,
                    "Missing flight or rig evidence: body="+body+" outbound gate="+gate+" gradient variation="+(steepest-shallowest)+" avoidance="+avoided+" grip="+grip+" flare="+wide);
                Log("PASS: body glide, variable descent and single outbound leg, ridge avoidance, forward flare, distinct touchdown points and suspension attached to both live palms.");
            }
            finally
            {
                Plugin.AnimationDistance.Value=distanceSetting;
                Plugin.OffscreenAnimationBudget.Value=budget;
                Time.timeScale=scale;
                UnityEngine.Object.Destroy(observer.gameObject);
                foreach(var camera in mainCameras)if(camera!=null)camera.tag="MainCamera";
            }
        }
    }
}
