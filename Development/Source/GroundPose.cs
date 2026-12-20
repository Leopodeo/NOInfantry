using UnityEngine;using HarmonyLib;
namespace NOInfantry.Squads {
// The grounded proxy, like its members, owns a GLOBAL authoritative pose.
// Native interpolation/physics callbacks may present it but cannot advance it.
internal static class GroundPose {
internal static void Capture(Squad s){if(s.Server&&s.Mode==SquadMode.Ground){s.GroundRoot=s.transform.position.ToGlobalPosition();s.GroundRootRotation=s.transform.rotation;s.HasGroundPose=true;}}
internal static void Apply(Squad s,string stage){
            if (GameManager.gameState == GameState.Editor) return;
 if(!s.Server||s.Mode!=SquadMode.Ground||!s.HasGroundPose||s.Vehicle.rb==null)return;
 var rb=s.Vehicle.rb;var position=s.GroundRoot.ToLocalPosition();
 float error=Vector3.Distance(s.transform.position,position);bool dynamic=!rb.isKinematic;
 float rotationError=Quaternion.Angle(s.transform.rotation,s.GroundRootRotation);
 if((error>.1f||dynamic)&&Time.time>=s.NextPoseDiagnostic){s.NextPoseDiagnostic=Time.time+5;InfantryDiagnostics.Event("ground_pose_writer_conflict",s,"stage="+stage+" error_m="+error.ToString("F2")+" native_dynamic="+dynamic+" rb_delta="+Vector3.Distance(rb.position,position).ToString("F2"));}
 if(dynamic){rb.velocity=Vector3.zero;rb.angularVelocity=Vector3.zero;rb.isKinematic=true;}
 if(rb.useGravity)rb.useGravity=false;if(rb.interpolation!=RigidbodyInterpolation.None)rb.interpolation=RigidbodyInterpolation.None;
 // Global member feet are restored after moving their parent, including corpses.
 if(error>.0001f||rotationError>.001f||Vector3.Distance(rb.position,position)>.0001f||Quaternion.Angle(rb.rotation,s.GroundRootRotation)>.001f){
  if(s.GroundFacing==null||s.GroundFacing.Length!=s.Members.Length)s.GroundFacing=new Quaternion[s.Members.Length];
  for(int i=0;i<s.Members.Length;i++)s.GroundFacing[i]=s.Members[i].Part.transform.rotation;
  rb.position=position;rb.rotation=s.GroundRootRotation;s.transform.SetPositionAndRotation(position,s.GroundRootRotation);
  if(s.MemberMotion!=null)for(int i=0;i<s.Members.Length;i++)if(!FieldOperators.Detached(s.Members[i])&&s.MemberMotion[i]!=null)s.Members[i].Part.transform.SetPositionAndRotation(s.MemberMotion[i].GlobalWorld.ToLocalPosition(),s.GroundFacing[i]);
 }
}
}
// Native stationary hooks can otherwise toggle the kinematic mover back to UGV
// dynamics. Native commands/targeting remain intact; only pose ownership differs.
[HarmonyPatch(typeof(GroundVehicle),"OnStationaryChanged")]
internal static class InfantryStationaryPose {
static bool Prefix(GroundVehicle __instance){var s=__instance.GetComponent<Squad>();if(s==null||!s.Initialized||!s.Server||s.Mode!=SquadMode.Ground)return true;if(__instance.rb!=null){__instance.rb.isKinematic=true;__instance.rb.useGravity=false;__instance.rb.interpolation=RigidbodyInterpolation.None;}return false;}
}
}

namespace NOInfantry.Squads {
[HarmonyLib.HarmonyPatch(typeof(Spawner),"TrySpawnVehicle")]
internal static class SavedInfantryHold {
static void Postfix(NuclearOption.SavedMission.SavedVehicle __0,ref GroundVehicle __1)
{
    if(__1==null||__0==null)return;
    var s=__1.GetComponent<Squad>();if(s==null)return;
    s.EditorHold=__0.holdPosition;
    if(!s.Initialized||!s.Server||s.ManualDestination)return;
    if(s.EditorHold)
    {
        s.RememberHold();
        InfantryDiagnostics.Event("editor_hold_preserved",s,"saved mission hold-position");
    }
    else if(s.Spec.HasMortar&&__0.waypoints?.Count>0)NavigationPolicy.SetSquad(s,true);
}
}
}
