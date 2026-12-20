using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class TransitionChecks
    {
        private static void Record(string value)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"transition-validation.txt"),value+"\n");Plugin.Log.LogInfo("TRANSITION "+value);}
        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"transition-validation.txt"),"Controlled handoff diagnostics. Injects a frozen held trigger and unsafe gun state to test resume defenses; not a recording of the user's audio.\n");
            RaycastHit floor;
            if(!Physics.Raycast(new Vector3(80,5000,0),Vector3.down,out floor,10000,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask))throw new Exception("Missing handoff fixture terrain.");
            var squad=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,(floor.point+Vector3.up*.2f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Transition diagnostic",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(200);GroundMovement.Snap(squad);
            foreach(var member in squad.Members){member.Turret.enabled=false;member.Weapon.Safety=true;}
            int animationEvents=0;
            foreach(var animation in squad.GetComponentsInChildren<Animation>(true))foreach(AnimationState state in animation)animationEvents+=state.clip.events.Length;
            Record("Loaded clip animation-event count="+animationEvents+"; native GV.enabled="+squad.Vehicle.enabled+", kinematic="+squad.Vehicle.rb.isKinematic);
            var first=squad.Members[0];var gun=(Gun)first.Weapon;
            squad.SetMode(SquadMode.Deploying,0,0);
            foreach(var member in squad.Members)member.Part.transform.localRotation=Quaternion.Euler(0,165,0);
            F.Set(gun,"ticksSinceTriggerPull",0);F.Set(gun,"queuedBullets",1f);F.Set(gun,"lastFired",Time.timeSinceLevelLoad-10);
            int before=gun.GetAmmoTotal();float yawBefore=first.Part.transform.eulerAngles.y,rootBefore=squad.transform.eulerAngles.y;
            Dismount.Finish(squad);float yawAfter=first.Part.transform.eulerAngles.y;
            first.Turret.enabled=false;F.Set(first.Turret,"target",null);gun.Safety=false;
            Record("Immediately after handoff: member yaw="+yawBefore+" -> "+yawAfter+", root yaw="+rootBefore+" -> "+squad.transform.eulerAngles.y+", trigger ticks="+F.Get<int>(gun,"ticksSinceTriggerPull")+", queued="+F.Get<float>(gun,"queuedBullets"));
            await UniTask.WaitForFixedUpdate();await UniTask.WaitForFixedUpdate();await UniTask.Yield();
            gun.Safety=true;
            Record("Without another Gun.Fire call: ammo="+before+" -> "+gun.GetAmmoTotal()+", native GV.enabled="+squad.Vehicle.enabled+", root yaw="+squad.transform.eulerAngles.y+", member yaw="+first.Part.transform.eulerAngles.y);
            if(Mathf.Abs(Mathf.DeltaAngle(yawBefore,yawAfter))>.01f)throw new Exception("Handoff still resets member orientation.");
            if(gun.GetAmmoTotal()!=before)throw new Exception("Frozen trigger fired without a new native Fire call after handoff.");
            if(squad.Vehicle.enabled||!squad.Vehicle.rb.isKinematic)throw new Exception("Wheeled native controller re-enabled during handoff.");
            Record("PASS: foot/facing pose retained at handoff; old native trigger cleared; no uncommanded shot; native wheeled controller stayed disabled. Broader moving-formation/guard transition tests remain.");
        }
    }
}
