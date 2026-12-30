using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    [DefaultExecutionOrder(900)]
    internal sealed class CabinMotionProbe:MonoBehaviour
    {
        private sealed class Sample{internal Vector3 Position;internal float Time;}
        private readonly Dictionary<string,Sample> samples=new Dictionary<string,Sample>();
        internal float WorstStep,WorstExcess,ClosestMoving=1000f;internal string WorstMember="";internal int MovingSamples;
        private void LateUpdate()
        {
            foreach(var squad in Squad.Live)
            {
                if(squad==null||squad.Flight==null||squad.Mode!=SquadMode.Paradropping)continue;
                var waiting=squad.Flight.Members;
                for(int i=0;i<waiting.Length;i++)
                {
                    var m=waiting[i];if(m.Phase!=FlightPhase.Waiting)continue;
                    string key=squad.Vehicle.persistentID.Id+":"+i;Sample old;
                    if(samples.TryGetValue(key,out old))
                    {
                        float step=Vector3.Distance(old.Position,m.CarrierLocal),dt=Mathf.Max(.001f,Time.time-old.Time);float excess=step-DeploymentTempo.Walking*dt*1.5f-.10f;
                        if(excess>WorstExcess){WorstExcess=excess;WorstStep=step;WorstMember=key;}
                    }
                    samples[key]=new Sample{Position=m.CarrierLocal,Time=Time.time};
                    if(m.CabinSpeed>.2f)MovingSamples++;
                    foreach(var other in Squad.Live)
                    {
                        if(other==null||other.Flight==null||other.CarrierId!=squad.CarrierId)continue;
                        for(int j=0;j<other.Flight.Members.Length;j++)
                        {
                            if(other==squad&&j==i)continue;var n=other.Flight.Members[j];
                            if(n.Phase!=FlightPhase.Waiting||m.CabinStand<.99f||n.CabinStand<.99f||m.CabinSpeed<.2f&&n.CabinSpeed<.2f)continue;
                            if(Mathf.Abs(m.CarrierLocal.y-n.CarrierLocal.y)<.6f)ClosestMoving=Mathf.Min(ClosestMoving,Vector2.Distance(new Vector2(m.CarrierLocal.x,m.CarrierLocal.z),new Vector2(n.CarrierLocal.x,n.CarrierLocal.z)));
                        }
                    }
                }
            }
        }
        // Check the real cabin path independent of frame rate. Include both
        // window seats, near-door seats, centre standing slots, and tilted decks.
        internal static int VerifyRoutes()
        {
            int paths=0;
            foreach(var rotation in new[]{Quaternion.identity,Quaternion.Euler(12,115,-20)})
            foreach(float across in new[]{0f,.011f,.35f,1.42f,-1.15f})
            foreach(float along in new[]{0f,.011f,.12f,1.8f,-9.6f})
            {
                var start=rotation*new Vector3(across,.5f,along);
                var end=rotation*new Vector3(0,.5f,0);
                var route=new Cabin.WalkRoute(start,end,rotation*Vector3.right);
                if(Vector3.Distance(route.At(0,out _),start)>.0001f||
                    Vector3.Distance(route.At(route.Length,out _),end)>.0001f)
                    throw new Exception("Cabin walk does not reach both endpoints.");
                if(route.Length<.001f)continue;
                int count=Mathf.Max(80,Mathf.CeilToInt(route.Length/.005f));
                var increment=route.Length/count;
                var last=start;
                for(int i=1;i<=count;i++)
                {
                    var point=route.At(increment*i,out var forward);
                    var step=point-last;
                    if(!(step.magnitude<=increment*1.003f+.00001f)||
                       Vector3.Dot(step,forward)<-.00001f||forward.sqrMagnitude<.98f)
                        throw new Exception("Cabin walk speed or heading discontinuity.");
                    last=point;
                }
                paths++;
            }
            return paths;
        }
        internal void Verify()
        {
            string text="Cabin motion: samples="+MovingSamples+", max excess="+WorstExcess+", offending step="+WorstStep+", member="+WorstMember+", minimum moving separation="+ClosestMoving+", verified routes="+VerifyRoutes();
            File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"insertion-validation.txt"),text+"\n");
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"cabin-motion-validation.txt"),text+"\n");
            if(MovingSamples<20||WorstExcess>.03f||ClosestMoving<.34f)throw new Exception(text);
        }
    }
}
