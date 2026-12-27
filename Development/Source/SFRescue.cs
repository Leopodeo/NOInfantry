using System;using System.Linq;using System.Collections.Generic;using HarmonyLib;using UnityEngine;
namespace NOInfantry.Squads {
internal static class SFRescue {
sealed class Escort {internal PilotDismounted Pilot;internal float Height;internal readonly PilotWalking Walk=new PilotWalking();}
sealed class Task {internal PilotDismounted Target;internal readonly List<Escort> Escorted=new List<Escort>();internal Aircraft Carrier;internal GlobalPosition Goal,Rally;internal bool HasGoal,Returning,Waiting,ManualEscort;internal float NextOrder,NextSearch,NextCarrier,NextField;}
static readonly Dictionary<Squad,Task> tasks=new Dictionary<Squad,Task>();static readonly Dictionary<Squad,float> searches=new Dictionary<Squad,float>();
static PilotDismounted[] pilots=new PilotDismounted[0];static float nextPilots;
internal static bool Owns(Squad s){return tasks.ContainsKey(s);}
internal static bool IsGoal(Squad s,GlobalPosition goal){Task t;return tasks.TryGetValue(s,out t)&&t.HasGoal&&t.Goal==goal;}
internal static bool Controlled(PilotDismounted p){foreach(var t in tasks.Values)foreach(var e in t.Escorted)if(e.Pilot==p)return true;return false;}
// Stop ground escorts from walking a pilot back under the helicopter while
// the native winch is lifting them. Other pilots remain with their escorts.
[HarmonyPatch(typeof(PilotDismounted),"AttachOrDetachSlingHook")]
private static class WinchTakeover
{
    private static void Postfix(PilotDismounted __instance,bool __1)
    {
        var pilot=__instance;
        if(!__1||!pilot.IsServer||tasks.Count==0)return;
        foreach(var task in tasks.Values)
        {
            if(task.Target==pilot)task.Target=null;
            for(int i=task.Escorted.Count-1;i>=0;i--)
            {
                var escort=task.Escorted[i];
                if(escort.Pilot!=pilot)continue;
                escort.Walk.Clear();
                task.Escorted.RemoveAt(i);
                if(pilot.rb!=null)pilot.rb.useGravity=true;
                CSAR.WalkPose(pilot,0);
            }
        }
    }
}
internal static bool Ready(PilotDismounted p,Aircraft a){foreach(var pair in tasks)if(pair.Key!=null&&pair.Key.AutoRescue&&pair.Key.Vehicle.HQ.Value==a.HQ.Value)foreach(var e in pair.Value.Escorted)if(e.Pilot==p)return true;return false;}
internal static bool EscortsInReach(Squad squad,Vector3 anchor,float radius)
{
    if(!tasks.TryGetValue(squad,out var task))return true;
    foreach(var e in task.Escorted)
    {
        if(e.Pilot==null||e.Pilot.disabled||CSAR.Controlled(e.Pilot))continue;
        var delta=e.Pilot.transform.position-anchor;
        if(delta.x*delta.x+delta.z*delta.z>radius*radius||delta.y>2f||delta.y< -30f||e.Pilot.IsSlung()||
            e.Pilot.HQ.Value!=squad.Vehicle.HQ.Value||F.Get<bool>(e.Pilot,"captured"))return false;
    }
    return true;
}
internal static void SuspendEscorts(Squad squad,Aircraft aircraft)
{
    if(!tasks.TryGetValue(squad,out var task))return;
    foreach(var e in task.Escorted)
        if(e.Pilot!=null&&!e.Pilot.disabled&&!CSAR.Controlled(e.Pilot))CSAR.StaboAttach(squad,aircraft,e.Pilot,e.Height);
    Cancel(squad,false);
}
internal static void RejoinEscort(Squad squad,PilotDismounted pilot,float height,Vector3 rally)
{
    if(!Capable(squad)||!squad.AutoRescue||squad.Vehicle.disabled||pilot.HQ.Value!=squad.Vehicle.HQ.Value)return;
    if(!tasks.TryGetValue(squad,out var task))
        tasks.Add(squad,task=new Task{Rally=rally.ToGlobalPosition()});
    pilot.NetworkisKinematic=true;
    pilot.rb.isKinematic=true;
    pilot.rb.useGravity=false;
    task.Escorted.Add(new Escort{Pilot=pilot,Height=height});
}
internal static int EscortedCount(Squad s){Task t;return tasks.TryGetValue(s,out t)?t.Escorted.Count:0;}
internal static bool Capable(Squad s){return s!=null&&(s.Spec.Key=="CSAR_SF"||s.Spec.Key=="SAR_TEAM");}
internal static void RecordController(Squad s,NuclearOption.Networking.Player player){if(Capable(s)&&s.Server&&player!=null&&player.HQ==s.Vehicle.HQ.Value)s.RescueController=player;}
internal static void Set(Squad s,bool active){if(!Capable(s))return;s.AutoRescue=active;if(!active)Cancel(s);searches.Remove(s);SquadNet.Dirty=true;}
internal static string SetFieldMode(Squad s,bool field,NuclearOption.Networking.Player player)
{
 if(!Capable(s))return "Select a SAR or Special Forces team.";
 RecordController(s,player);s.FieldRescueCredit=field;searches.Remove(s);SquadNet.Dirty=true;
 return s.Spec.Name+(field?": field rescue; reaching a pilot completes rescue.":": escort pilots aboard and explicitly drop them off at a friendly base.");
}
internal static void Cancel(Squad s,bool releasePilot=true){Task t;if(tasks.TryGetValue(s,out t)){foreach(var e in t.Escorted){e.Walk.Clear();if(releasePilot&&e.Pilot!=null&&!CSAR.Controlled(e.Pilot)){e.Pilot.NetworkisKinematic=false;e.Pilot.rb.isKinematic=false;e.Pilot.rb.useGravity=true;CSAR.WalkPose(e.Pilot,0);}}if(s!=null&&s.HasDestination&&!s.ManualDestination&&IsGoal(s,s.Destination))s.RememberHold();tasks.Remove(s);}searches.Remove(s);}
static void Order(Squad s,Task t,Vector3 goal){var global=goal.ToGlobalPosition();if(t.HasGoal&&(global.ToLocalPosition()-t.Goal.ToLocalPosition()).sqrMagnitude<9&&s.HasDestination)return;if(Time.time<t.NextOrder)return;t.NextOrder=Time.time+2;t.Goal=global;t.HasGoal=true;NativeDestinationApi.TrySend(s.GetComponent<UnitCommand>(),global,null);}
static PilotDismounted Nearest(Squad s,float radius){if(Time.time>=nextPilots){nextPilots=Time.time+2;pilots=UnityEngine.Object.FindObjectsOfType<PilotDismounted>();}PilotDismounted best=null;float distance=radius*radius;foreach(var p in pilots){if(p==null||p.disabled||p.IsOnEjectionRail||p.IsSlung()||F.Get<bool>(p,"captured")||F.Get<float>(p,"hitPoints")<=0||p.HQ.Value!=s.Vehicle.HQ.Value||CSAR.Controlled(p)||Controlled(p)||tasks.Values.Any(t=>t.Target==p))continue;Vector3 root;float height;if(!CSAR.TryGround(p,null,out root,out height))continue;float d=(p.transform.position-s.transform.position).sqrMagnitude;if(d<distance){best=p;distance=d;}}return best;}
static void Follow(Squad s,Task t){for(int i=0;i<t.Escorted.Count;i++){var e=t.Escorted[i];if(e.Pilot==null||e.Pilot.disabled||CSAR.Controlled(e.Pilot))continue;var from=e.Pilot.transform.position-Vector3.up*e.Height;var target=s.transform.position-s.transform.forward*(2.5f+i*.9f)+s.transform.right*((i%2==0?-1:1)*Mathf.Min(1.2f,i*.4f));var delta=target-from;delta.y=0;if(delta.magnitude<.35f){CSAR.WalkPose(e.Pilot,0);continue;}float speed=Mathf.Max(DeploymentTempo.Walking,s.WalkingSpeed)+Mathf.Clamp((delta.magnitude-2.5f)*.65f,0,2.5f);Vector3 next;if(e.Walk.Step(e.Pilot,null,from,target,speed,Time.deltaTime,out next))CSAR.Move(e.Pilot,next+Vector3.up*e.Height,Time.deltaTime);else CSAR.WalkPose(e.Pilot,0);}}
internal static void Tick(){foreach(var s in Squad.Live){
 if(s==null||!s.Initialized||!s.Server||!Capable(s))continue;if(!s.AutoRescue||!Plugin.CSAREnabled.Value||s.Vehicle.disabled||s.AliveCount==0){Cancel(s);continue;}Task t;tasks.TryGetValue(s,out t);
 if(s.Mode!=SquadMode.Ground){if(t!=null)Cancel(s);continue;}
 if(t!=null&&s.FieldRescueCredit&&Time.time>=t.NextField){t.NextField=Time.time+.5f;for(int i=t.Escorted.Count-1;i>=0;i--)if(CSAR.CompleteFieldRescue(s,t.Escorted[i].Pilot)){t.Escorted[i].Walk.Clear();t.Escorted.RemoveAt(i);}}
 if(s.ManualDestination){if(t!=null&&t.Escorted.Count>0){t.ManualEscort=true;t.HasGoal=false;Follow(s,t);}else if(t!=null)Cancel(s);continue;}
 if(t==null){float at;if(searches.TryGetValue(s,out at)&&Time.time<at)continue;searches[s]=Time.time+3;var p=Nearest(s,10000);if(p==null)continue;Vector3 rally;if(!AssemblyAreas.TryGetCenter(s,out rally))rally=s.transform.position;t=new Task{Target=p,Rally=rally.ToGlobalPosition()};tasks[s]=t;InfantryDiagnostics.Event("csar_assigned",s,"pilot="+p.persistentID.Id);}
 t.Escorted.RemoveAll(e=>e.Pilot==null||e.Pilot.disabled||e.Pilot.HQ.Value!=s.Vehicle.HQ.Value);Follow(s,t);
 // Explicit map orders retain the complete escorted group and pause autonomous rescue routing.
 if(t.ManualEscort)continue;
 if(t.Target!=null&&(t.Target.disabled||t.Target.HQ.Value!=s.Vehicle.HQ.Value))t.Target=null;
 if(t.Target!=null){if(Vector3.Distance(s.transform.position,t.Target.transform.position)>4){Order(s,t,t.Target.transform.position);continue;}
 if(s.FieldRescueCredit){if(Time.time<t.NextSearch)continue;t.NextSearch=Time.time+2;if(CSAR.CompleteFieldRescue(s,t.Target)){FieldReactions.Rescued(s);t.Target=null;s.RememberHold();t.HasGoal=false;if(t.Escorted.Count==0){Cancel(s);searches[s]=Time.time+1;continue;}}else continue;}
 else{Vector3 root;float height;if(!CSAR.TryGround(t.Target,null,out root,out height))continue;var p=t.Target;t.Target=null;t.Escorted.Add(new Escort{Pilot=p,Height=height});FieldReactions.Rescued(s);p.NetworkisKinematic=true;p.rb.isKinematic=true;p.rb.useGravity=false;CSAR.Move(p,root,Time.deltaTime);s.RememberHold();t.HasGoal=false;t.NextSearch=0;InfantryDiagnostics.Event("csar_secured",s,"pilot="+p.persistentID.Id+" escorted="+t.Escorted.Count);}}
 if(t.Escorted.Count==0){Cancel(s);continue;}
 if(Time.time>=t.NextSearch){t.NextSearch=Time.time+3;var p=Nearest(s,1000);if(p!=null){t.Target=p;t.Waiting=t.Returning=false;t.Carrier=null;continue;}}
 if(!t.Returning&&Time.time>=t.NextCarrier){t.NextCarrier=Time.time+3;t.Carrier=UnityEngine.Object.FindObjectsOfType<Aircraft>().Where(a=>a!=null&&!a.disabled&&Transport.Supported(a.definition)&&DoorRouting.Options(a,DoorOperation.Pickup).Length>0&&a.HQ.Value==s.Vehicle.HQ.Value&&Transport.GroundSafe(a)&&Transport.SeatsUsed(a)+s.AliveCount+t.Escorted.Count<=CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))&&Vector3.Distance(a.transform.position,s.transform.position)<=10000).OrderBy(a=>(a.transform.position-s.transform.position).sqrMagnitude).FirstOrDefault();if(t.Carrier==null)t.Returning=true;}
 if(!t.Returning&&t.Carrier!=null&&Transport.GroundSafe(t.Carrier)){var a=t.Carrier;var pilot=t.Escorted[0].Pilot;int portal=DoorRouting.Nearest(a,DoorOperation.Pickup,s.transform.position,pilot);Vector3 entry,exit,approach;if(portal!=99&&DoorRouting.Geometry(a,portal,true,out entry,out exit,out approach,pilot)){DoorRouting.Open(a,portal);var delta=s.transform.position-approach;delta.y=0;if(delta.magnitude>3)Order(s,t,approach);else{foreach(var e in t.Escorted)if(!CSAR.Controlled(e.Pilot)&&Vector3.Distance(e.Pilot.transform.position,approach)<12)CSAR.Begin(a,e.Pilot);if(t.Escorted.All(e=>CSAR.Controlled(e.Pilot))&&Embark.Begin(s,a)){Cancel(s,false);continue;}}}}else if(!t.Returning){t.Carrier=null;t.Returning=true;}
 if(t.Returning){var delta=s.transform.position-t.Rally.ToLocalPosition();delta.y=0;if(delta.magnitude>1.5f){if(!t.Waiting)Order(s,t,t.Rally.ToLocalPosition());}else if(!t.Waiting){s.RememberHold();t.HasGoal=false;t.Waiting=true;InfantryDiagnostics.Event("csar_waiting",s,"secured pilots="+t.Escorted.Count);}}
}}
}}
