using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    // Bounded transition recorder. Never writes every frame and does not depend
    // on the Unity console being kept open. F6 EXPORT produces a standalone
    // report that a tester can attach alongside BepInEx/LogOutput.log.
    internal static class InfantryDiagnostics
    {
        private const int Capacity=1536;
        private sealed class Entry
        {
            internal float At;
            internal string Kind,Id,Text;
        }
        private static readonly Entry[] ring=new Entry[Capacity];
        private static int next,count;
        private static readonly Dictionary<string,float> throttles=new Dictionary<string,float>();
        private static float nextPrune;
        internal static void Reset()
        {
            Array.Clear(ring,0,ring.Length);next=count=0;
            throttles.Clear();nextPrune=0;
        }
        internal static void Event(string kind,Squad squad,string message)
        {
            GroundTransport.RecordPathEvent(kind);
            if(Plugin.DiagnosticRecorder!=null&&!Plugin.DiagnosticRecorder.Value)return;
            uint id=squad==null||squad.Vehicle==null?0:squad.Vehicle.persistentID.Id;
            string key=kind+"#"+id+"#"+message;
            float until;
            if(throttles.TryGetValue(key,out until)&&Time.unscaledTime<until)return;
            throttles[key]=Time.unscaledTime+2f;
            if(Time.unscaledTime>nextPrune)
            {
                nextPrune=Time.unscaledTime+60f;
                if(throttles.Count>800)throttles.Clear();
            }
            ring[next]=new Entry{At=Time.unscaledTime,Kind=kind,
                Id=id.ToString(),Text=message??""};
            next=(next+1)%Capacity;count=Math.Min(count+1,Capacity);
        }
        private static void DescribeAircraft(StringBuilder text,Aircraft carrier)
        {
            text.AppendLine("Aircraft "+carrier.persistentID.Id+" | "+carrier.definition.unitName+
                " | rescued pilots aboard="+CSAR.Count(carrier,true)+
                " | total attached CSAR pilots="+CSAR.Count(carrier,false)+
                " | used seats="+Transport.SeatsUsed(carrier));
            foreach(DoorOperation op in (DoorOperation[])Enum.GetValues(typeof(DoorOperation)))
                text.AppendLine("  "+op+" doors: "+(DoorRouting.RearRampOnly(carrier.definition)?"RAMP":DoorRouting.Name(DoorRouting.Choice(carrier,op)))+
                    " | mask="+DoorRouting.Mask(carrier,op));
            var ropes=PhysicalRopes.Current(carrier);
            text.AppendLine("  ropes attached="+(ropes!=null)+
                (ropes==null?"":" | portals="+string.Join(",",ropes.Portals)));
        }
        internal static string Export()
        {
            try
            {
                string directory=Path.Combine(Path.GetDirectoryName(Plugin.Instance.Info.Location),"Diagnostics");
                Directory.CreateDirectory(directory);
                string name="NOInfantry_"+DateTime.UtcNow.ToString("yyyyMMdd_HHmmss")+".txt";
                string target=Path.Combine(directory,name);
                var text=new StringBuilder(131072);
                text.AppendLine("NO INFANTRY DIAGNOSTICS — "+Plugin.Version);
                text.AppendLine("Created (UTC): "+DateTime.UtcNow.ToString("u"));
                text.AppendLine("Game: "+Application.version);
                text.AppendLine("Latest frame trace: "+(FrameHitchCapture.LastPath??"none; use F6 TRACE30S"));
                text.AppendLine("Unity time: "+Time.time.ToString("F1")+"s | frame "+Time.frameCount);
                text.AppendLine("Recorder: "+(Plugin.DiagnosticRecorder==null?"default":Plugin.DiagnosticRecorder.Value.ToString()));
                text.AppendLine("Navigation profiling: "+(Plugin.NavigationDiagnostics==null?"default":Plugin.NavigationDiagnostics.Value.ToString()));
                text.AppendLine("Infantry configuration:");
                text.AppendLine("  ground speed="+Plugin.MoveSpeed.Value+" m/s; formation spread="+Plugin.FormationSpread.Value+
                    "x, compact="+Plugin.GroundCompactScale.Value+"x, spread distance="+Plugin.GroundSpreadDistance.Value+" m");
                text.AppendLine("  straggler recovery="+Plugin.RecoverGroundStragglers.Value+
                    ", threshold="+Plugin.GroundStragglerDistance.Value+" m, delay="+Plugin.GroundStragglerDelay.Value+" s");
                text.AppendLine("  autonomous objectives="+Plugin.AutonomousObjectives.Value+
                    ", mission objective scanner="+Plugin.AutoMissionObjectives.Value);
                text.AppendLine("  idle combat budget="+Plugin.IdleCombatBudget.Value+
                    ", mortar poll="+Plugin.MortarIdlePoll.Value+" s");
                text.AppendLine("  crash passenger ejection="+Plugin.CrashPassengerEjection.Value+
                    ", critical threshold="+Plugin.CrashDamageThreshold.Value);
                text.AppendLine("  deployment tempo="+TransportPolicy.DeploymentTempo+
                    "x, rope enabled="+TransportPolicy.FastRopeEnabled);
                text.AppendLine();
                text.AppendLine(IdleMaintenance.Report());text.AppendLine("Deployment hierarchy discoveries="+DeploymentGeometry.HierarchyScans);text.AppendLine("--- CURRENT SQUADS ---");
                foreach(var s in Squad.Live)
                {
                    if(s==null||!s.Initialized||s.Vehicle==null)continue;
                    text.AppendLine("ID "+s.Vehicle.persistentID.Id+" | "+s.Spec.Name+
                        " | "+s.Mode+" | survivors="+s.AliveCount+"/"+s.Members.Length+
                        " | hasOrder="+s.HasDestination+" manual="+s.ManualDestination+
                        " | dugIn="+s.DugIn+" | speed="+s.WalkingSpeed.ToString("F2")+
                        " | vehicleDisabled="+s.Vehicle.disabled+
                        " | stalledMembers="+MemberNavigation.StalledCount(s)+
                        " | pos="+s.transform.position.ToString("F1"));
                    if(s.MemberMotion==null)continue;
                    for(int i=0;i<s.MemberMotion.Length;i++)
                    {
                        var m=s.MemberMotion[i];if(m==null)continue;
                        text.AppendLine("  "+(i+1)+": "+m.Motion+" at "+m.World.ToString("F1")+
                            " | speed="+m.Speed.ToString("F2")+
                            " | partHP="+s.Members[i].Part.hitPoints.ToString("F1")+
                            " dead="+s.Members[i].Model.Dead+
                            " | blocked="+(m.BlockedSince>0? (Time.time-m.BlockedSince).ToString("F1"):"0")+"s");
                    }
                }
                text.AppendLine();
                text.AppendLine("--- AIRCRAFT DOORS / CSAR ---");
                var aircraftSeen=new HashSet<uint>();
                foreach(var s in Squad.Live)
                {
                    if(s==null||!s.Initialized||s.Vehicle==null||s.CarrierId==0)continue;
                    Unit unit;
                    if(!new PersistentID{Id=s.CarrierId}.TryGetUnit(out unit))continue;
                    var carrier=unit as Aircraft;
                    if(carrier==null||!aircraftSeen.Add(s.CarrierId))continue;
                    DescribeAircraft(text,carrier);
                }
                foreach(var pilot in CSAR.Passengers)
                {
                    if(pilot.Carrier!=null&&aircraftSeen.Add(pilot.Carrier.persistentID.Id))
                        DescribeAircraft(text,pilot.Carrier);
                }
                if(aircraftSeen.Count==0)text.AppendLine("No carried infantry or rescued pilot aircraft found.");
                text.AppendLine();
                if(Plugin.CSARDiscoveryProbe!=null&&Plugin.CSARDiscoveryProbe.Value)
                {
                    text.AppendLine();
                    text.AppendLine(CSARNativeProbe.Report());
                }
                text.AppendLine("--- AGGREGATED PROFILER ---");
                text.AppendLine(NavigationProfiling.Report());
                text.AppendLine("--- RECENT TRANSITIONS (oldest to newest) ---");
                for(int i=0;i<count;i++)
                {
                    Entry e=ring[(next-count+i+Capacity)%Capacity];
                    if(e==null)continue;
                    text.AppendLine(e.At.ToString("F2")+"s | "+e.Kind+" | squad "+e.Id+" | "+e.Text);
                }
                File.WriteAllText(target,text.ToString());
                Plugin.Log.LogInfo("NOInfantry diagnostics exported: "+target);
                return target;
            }
            catch(Exception ex)
            {
                Plugin.Log.LogError("NOInfantry debug report export failed: "+ex);
                return "EXPORT FAILED: "+ex.Message;
            }
        }
    }
}
