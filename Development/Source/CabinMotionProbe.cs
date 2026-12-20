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
        internal void Verify()
        {
            string text="Cabin motion: samples="+MovingSamples+", max excess="+WorstExcess+", offending step="+WorstStep+", member="+WorstMember+", minimum moving separation="+ClosestMoving;
            File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"insertion-validation.txt"),text+"\n");
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"cabin-motion-validation.txt"),text+"\n");
            if(MovingSamples<20||WorstExcess>.03f||ClosestMoving<.34f)throw new Exception(text);
        }
    }
}
