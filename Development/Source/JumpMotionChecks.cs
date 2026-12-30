using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    // Controlled offline scene, actual embarking state, launch queue, loaded
    // soldier rigs and two canopy renderers. No changes to player settings.
    internal static class JumpMotionChecks
    {
        private static string Log=>Path.Combine(BepInEx.Paths.GameRootPath,"jump-motion.txt");
        private static void Record(string line)=>File.AppendAllText(Log,line+Environment.NewLine);
        private static void Check(bool v,string message){if(!v)throw new Exception(message);}
        internal static async UniTask Run()
        {
            File.WriteAllText(Log,"Aircraft exit and inflation checks\n");
            Record("Verified cabin paths on level and tilted decks: "+CabinMotionProbe.VerifyRoutes());
            var old=Time.timeScale;
            var light=new GameObject("QA sun").AddComponent<Light>();
            light.type=LightType.Directional;light.intensity=2.2f;
            light.transform.rotation=Quaternion.Euler(43f,37f,0f);
            try
            {
                Time.timeScale=.65f;
                await Drop("Ibis",false,-100);
                await Drop("Tarantula",true,100);
            }
            finally{Time.timeScale=old;Object.Destroy(light.gameObject);}
        }
        private static async UniTask Drop(string aircraft,bool wing,float x)
        {
            var def=Encyclopedia.i.aircraft.First(a=>a.unitName.IndexOf(aircraft,StringComparison.OrdinalIgnoreCase)>=0);
            var load=new Loadout();
            foreach(var set in def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
                load.WeaponSlots().Add(null);
            var location=new Vector3(x,600f,0f);
            var carrier=Spawner.i.SpawnAircraft(null,def.unitPrefab,load,1,default(LiveryKey),location.ToGlobalPosition(),
                 Quaternion.Euler(0,0,wing?8f:0f),Vector3.zero,null,null,"Exit check",1,1);
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            int type=Array.FindIndex(Catalog.Specs,s=>s.Key==(wing?"PARATROOPER":"STANDARD_SQUAD"));
            var unit=Spawner.i.SpawnVehicle(Catalog.Definitions[type].unitPrefab,(location+Vector3.left*22).ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,null,"Jumpers",1,true,null);
            UnitRegistry.persistentUnitLookup[unit.persistentID]=new PersistentUnit(unit,unit.persistentID);
            var squad=unit.GetComponent<Squad>();
            await UniTask.Delay(200);
            var ramps=Dismount.RampDoors(carrier).OfType<CargoRamp>().Select(r=>F.Get<AeroPart>(r,"rampPart").rb).ToArray();
            foreach(var rb in carrier.GetAllParts().Where(p=>p&&p.rb).Select(p=>p.rb).Distinct())rb.isKinematic=!ramps.Contains(rb);
            var mover=carrier.gameObject.AddComponent<AirDropCarrierMotion>();
            mover.Carrier=carrier;mover.Velocity=Vector3.forward*24f;
            F.Set(carrier,"radarAlt",500f);F.Set(carrier,"speed",24f);
            if(!wing)ParachuteKit.Equip(squad);
            squad.SetMode(SquadMode.Carried,carrier.persistentID.Id,squad.Members.Length);
            DoorRouting.Set(carrier,DoorOperation.Air,0);
            await UniTask.Delay(250);
            squad.Deploy(carrier,true,0);
            var flight=squad.Flight;
            Check(flight!=null,"No deployment for "+aircraft);
            flight.JumpMode=(byte)(wing?2:0);
            Record(aircraft+" passengers "+flight.Waiting+" mode "+flight.JumpMode);
            float start=Time.time,peak=0,previousTime=-1,step=0,span=0,firstWidth=1;
            int lead=-1,stage=0,samples=0;
            Quaternion prior=Quaternion.identity;
            bool mid=false,side=false;
            var hips=new Transform[flight.Members.Length];
            var boots=new Transform[hips.Length*2];
            var soles=new Vector3[boots.Length][];
            var ramp=RampSurface.For(carrier);
            float worst=1,exitGap=1;
            int measuredFeet=0;
            var priorHip=new float[hips.Length];
            var lastSample=new float[hips.Length];
            var crossed=new bool[hips.Length];
            float maxRise=0f;
            using var trace=new StreamWriter(Path.Combine(BepInEx.Paths.GameRootPath,"jump-trace-"+aircraft+".csv"));
            trace.WriteLine("time,index,phase,age,deckY,deckZ,hipY,hipZ,viewY,leftGap,rightGap");
            while(Time.time<start+25f&&squad.Flight!=null)
            {
                F.Set(carrier,"radarAlt",500f);F.Set(carrier,"speed",24f);
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                for(int j=0;j<flight.Members.Length;j++)
                {
                    var m=flight.Members[j];
                    if(m.Phase!=FlightPhase.Waiting&&(m.Phase!=FlightPhase.Falling||m.Age>.60f))continue;
                    var root=squad.Members[j].Part.transform.Find("Blueprinter soldier visual");
                    if(!root)continue;
                    if(!hips[j])
                    {
                        var rigBones=root.GetComponentsInChildren<Transform>();
                        hips[j]=rigBones.First(b=>b.name=="Pelvis");
                        boots[j*2]=rigBones.First(b=>b.name=="Foot_L");
                        boots[j*2+1]=rigBones.First(b=>b.name=="Foot_R");
                        BootContactShape.Get(root,boots[j*2],boots[j*2+1],out soles[j*2],out soles[j*2+1]);
                    }
                    var hip=carrier.transform.InverseTransformPoint(hips[j].position);
                    var foot=carrier.transform.InverseTransformPoint(root.position);
                    // The original jump was a step up off the final ramp triangle
                    // while still Waiting. Include the approach for every file.
                    if(lastSample[j]>0&&Time.time-lastSample[j]<.06f&&m.CabinStand>.99f&&
                        (m.Phase==FlightPhase.Waiting||m.Age<.15f)&&m.LastCabinDistance>.1f)
                        maxRise=Mathf.Max(maxRise,hip.y-priorHip[j]);
                    if(m.Phase==FlightPhase.Falling)crossed[j]=true;
                    lastSample[j]=Time.time;priorHip[j]=hip.y;
                    float l=1,r=1;
                    if(m.OnRampSurface&&(m.Phase==FlightPhase.Waiting||m.Age<.42f))
                    {
                        l=Clearance(ramp,boots[j*2],soles[j*2]);
                        r=Clearance(ramp,boots[j*2+1],soles[j*2+1]);
                        if(l<1||r<1)measuredFeet++;
                        worst=Mathf.Min(worst,Mathf.Min(l,r));
                        if(m.Phase==FlightPhase.Falling)exitGap=Mathf.Min(exitGap,Mathf.Min(l,r));
                    }
                    trace.WriteLine(FormattableString.Invariant($"{Time.time:F4},{j},{m.Phase},{m.Age:F4},{foot.y:F4},{foot.z:F4},{hip.y:F4},{hip.z:F4},{root.localPosition.y:F4},{l:F4},{r:F4}"));
                }
                if(lead<0)lead=Array.FindIndex(flight.Members,m=>m.Phase==FlightPhase.Falling);
                if(lead<0)continue;
                var member=flight.Members[lead];
                var view=flight.JumpView(lead);
                if(view==null)continue;
                var rig=squad.Members[lead].Part.transform.Find("Blueprinter soldier visual");
                Check(rig!=null,"Missing loaded rig");
                var q=rig.rotation;
                float t=Time.time;
                if(previousTime>=0&&t-previousTime<.06f)
                {
                    float angle=Quaternion.Angle(prior,q);
                    if(angle>20&&angle>peak)Record($"Step {member.Phase} age {view.Age:F3}, dt {t-previousTime:F3}, rotation {angle:F2}, local {rig.localEulerAngles}, expected {view.Tilt.eulerAngles}");
                    peak=Mathf.Max(peak,angle);
                }
                prior=q;previousTime=t;samples++;
                if(member.Phase==FlightPhase.Falling)
                {
                    step=Mathf.Max(step,view.Step);
                    if(stage==0&&view.Age>.14f||stage==1&&view.Age>.54f)
                        Capture(rig.parent.position,aircraft,stage++);
                    if(!side&&view.Age>.19f)
                    {
                        Capture(rig.position,aircraft,-1);
                        side=true;
                    }
                }
                if(member.Phase==FlightPhase.Chute)
                {
                    var canopy=flight.CanopyFor(lead);
                    Check(canopy!=null,"Missing canopy");
                    firstWidth=Mathf.Min(firstWidth,canopy.Spread);
                    span=Mathf.Max(span,canopy.Spread);
                    mid|=canopy.Spread>.20f&&canopy.Spread<.85f;
                    if(stage==2&&view.Age>.33f||stage==3&&view.Age>1.1f)
                        Capture(rig.parent.position,aircraft,stage++);
                    if(view.Age>1.2f&&flight.Waiting==0)break;
                }
            }
            Record($"{aircraft} samples={samples}, push={step:F2}, peak angle under 60ms={peak:F1}, spread={firstWidth:F2} to {span:F2}, frames={stage}, waiting={flight.Waiting}");
            Check(lead>=0&&step>.45f&&stage==4&&peak<33f&&mid&&firstWidth<.3f&&span>.96f&&flight.Waiting==0,
                "Incomplete exit, abrupt turn or missing inflation on "+aircraft);
            Record($"{aircraft} recorded {crossed.Count(v=>v)} departures, max upward step {maxRise:F3} m");
            Record($"Boot support samples {measuredFeet}, lowest clearance {worst:F3} m, departure {exitGap:F3} m");
            Check(crossed.All(v=>v)&&maxRise<.1f,"Ramp discontinuity or missed departure on "+aircraft);
            Check(measuredFeet>=hips.Length&&worst>-.01f&&exitGap>-.005f,"Boot intersects ramp on "+aircraft);
            Record("PASS "+aircraft);
        }
        private static float Clearance(RampSurface ramp,Transform ankle,Vector3[] shape)
        {
            if(shape==null)throw new Exception("Missing equipment boot shape");
            float gap=1;
            foreach(var v in shape)
            {
                var vertex=ankle.position+ankle.rotation*v;
                if(ramp.TryFoot(vertex,out var support))
                    gap=Mathf.Min(gap,vertex.y-support.y+.025f);
            }
            return gap;
        }
        private static void Capture(Vector3 feet,string aircraft,int stage)
        {
            var cam=new GameObject("Exit inspection").AddComponent<Camera>();
            cam.enabled=false;cam.fieldOfView=43;
            cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.39f,.64f,.82f);
            cam.transform.position=feet+(stage<=1?new Vector3(3.2f,.94f,-3.1f):new Vector3(7.7f,3.8f,-9));
            if(stage<0)cam.transform.position=feet+new Vector3(3.4f,.42f,-.35f);
            cam.transform.LookAt(feet+Vector3.up*(stage<=1?.92f:3.3f));
            var rt=RenderTexture.GetTemporary(848,624,24);
            var prev=RenderTexture.active;var image=new Texture2D(848,624,TextureFormat.RGB24,false);
            try
            {
                cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
                image.ReadPixels(new Rect(0,0,848,624),0,0);image.Apply();
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"jump-"+aircraft+"-"+stage+".png"),image.EncodeToPNG());
            }
            finally{RenderTexture.active=prev;cam.targetTexture=null;RenderTexture.ReleaseTemporary(rt);Object.Destroy(cam.gameObject);Object.Destroy(image);}
        }
    }
}
